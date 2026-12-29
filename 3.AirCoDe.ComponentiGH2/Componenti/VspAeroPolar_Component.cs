using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Xfoil;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Polare aerodinamica del velivolo con VSPAERO: sweep in alfa per ogni deflessione dell'equilibratore
/// e la tabella aerodinamica pronta per il solutore della planata.
/// </summary>
/// <remarks>
/// Input: superfici (Wing Definition; la prima e l'ala di riferimento: Sref = S, bref = b, cref = S/b),
/// condizione di volo (Wind Frame: Vinf, Rho, Mach e Reynolds della quota, polo dei momenti = baricentro),
/// incidenze da/a e numero, deflessioni del gruppo di comando (vuote = nessuno sweep in deflessione),
/// nome del gruppo (vuoto = il primo Elevator), Stability, cartella di OpenVSP, cartella di lavoro;
/// in coda (aggiunta dopo, per non rompere i canvas salvati) la fusoliera (componente Fuselage).
/// Output: tabella aerodinamica (<see cref="TabellaAerodinamica"/>, alfa_B = Alpha di VSPAERO, delta_e,
/// CL = CLtot, CD = CDtot + CD0 della fusoliera, Cm = CMytot al baricentro), polare
/// (<see cref="PolareVspAero"/>), alberi di Alpha, CL, CD (di VSPAERO), Cm con un ramo per deflessione,
/// riferimenti, punto neutro X_np e margine statico SM del .stab (solo con Stability), diario, sintesi;
/// in coda il CD0 parassita di fusoliera e ruote e il CD0 di ogni componente (analisi ParasiteDrag).
///
/// Resistenza: VSPAERO stima nel CDo l'attrito delle sole superfici portanti; con Airfoil Polars quella stima diventa la
/// resistenza di profilo di XFOIL, striscia per striscia (<see cref="ResistenzaProfilo"/>), in tutte le uscite. Lo stesso script esegue
/// ParasiteDrag di OpenVSP (unita SI esplicite, <see cref="ResistenzaParassitaVsp"/>) su tutti i Geom:
/// alla tabella si aggiunge il CD dei componenti che non sono superfici portanti (la fusoliera), mai
/// quello delle superfici, gia nel CDo di VSPAERO.
/// La fusoliera non entra nel calcolo di VSPAERO: come corpo spesso insieme alle superfici sottili VSPAERO la accetta, ma il margine
/// statico non regge (prova nel remarks di ScrittoreScriptVspAero.AggiungiModello). Il suo momento si aggiunge qui con la teoria
/// di Munk (<see cref="MomentoFusoliera"/>), in Cm, punto neutro, margine statico e tabella; la portanza resta quella delle superfici.
/// Funzionamento, come VSPAERO Span Load: scrive lo script (<see cref="ScrittoreScriptVspAero.ScriviPolare"/>),
/// lo esegue con vspscript.exe (<see cref="EsecutoreVspScript"/>) senza aprire finestre e legge le righe
/// stampate (<see cref="PolareVspAero.Leggi"/>, che rifiuta l'uscita se lo script ha segnalato un
/// gruppo di comando non trovato o copie sbagliate). Qui c'e solo il cablaggio.
/// I casi calcolati restano in memoria: se superfici, condizione e sweep non cambiano VSPAERO non riparte
/// (il nome dei file e fisso, cosi lo script e uguale a parita di dati). L'ultimo calcolo riuscito resta
/// anche su disco (<see cref="ArchivioCalcolo"/>): riaprendo il file la polare c'e subito, se nulla e cambiato.
/// </remarks>
[IoId("b9ef6b2e-0f58-4816-9d18-0aefe021378b")]
public sealed class VspAeroPolar_Component : ComponenteAirCoDe
{
    #region Calcoli di VSPAERO in secondo piano e casi gia calcolati

    /// <summary>Radice fissa dei file nella cartella di lavoro: lo script resta uguale a parita di dati.</summary>
    private const string NomeFile = "AirCoDe_VSPAERO_Polar";

    /// <summary>Un caso calcolato: polare e diario; Errore se non e riuscito.</summary>
    private sealed record CasoCalcolato(PolareVspAero? Polare, string[] Diario, string? Errore);

    /// <summary>Calcoli in secondo piano e memoria dei casi gia calcolati (<see cref="GestoreCalcoli{T}"/>).</summary>
    private readonly GestoreCalcoli<CasoCalcolato> _calcoli = new(caso => caso.Polare is not null);

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _calcoli.ApriGiro(gettone, iterazioni);

    /// <inheritdoc />
    protected override void ChiudiGiro(CancellationToken gettone) => _calcoli.ChiudiGiro(gettone);

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcoli.Ferma();

    #endregion

    #region Nome, descrizione e icona del componente

    public VspAeroPolar_Component()
        : base(
            "VSPAERO Polar",
            "Aircraft aerodynamic polar with VSPAERO (vortex lattice) in the background: an alpha sweep for each elevator deflection, and the aero table for the glide trim.\n(Polare aerodinamica del velivolo con VSPAERO, vortex lattice, in sottofondo: uno sweep in alfa per ogni deflessione dell'equilibratore, piu la tabella aerodinamica per l'equilibrio della planata.)",
            "VSP")
    {
    }

    public VspAeroPolar_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "polare-vspaero.png";

    /// <inheritdoc />
    internal override bool Analisi => true;

    /// <inheritdoc />
    internal override IReadOnlyList<string> IngressiTolti => ["Run"];

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.TabellaAerodinamica, 0), (Voci.Polare, 1)];

    /// <summary>Ingresso Air Motion: con una raffica dice qual era il volo di prima.</summary>
    private const int IngressoAria = 12;

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(1, Voci.CondizioneVolo), new(10, Voci.Fusoliera), new(IngressoAria, Voci.MotoAria)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Surfaces", "Srf",
            "Lifting surfaces from Wing Definition, Horizontal Tail, Vertical Tail. The FIRST is the reference wing: Sref = S, bref = b, cref = S/b. Names must differ.\n(Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail. La PRIMA e l'ala di riferimento: Sref = S, bref = b, cref = S/b. I nomi devono essere diversi.)",
            Access.Twig);
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: Vinf, Rho, Mach and Reynolds (from Altitude if given), the frame Origin (CG) is the moment reference. Its AoA is not used: the sweep sets alpha. The polar is that of the straight glide: sideslip, ailerons and rudder are taken as zero.\n(Condizione di volo dal Wind Frame: Vinf, Rho, Mach e Reynolds, dalla quota se data; l'origine della terna (il baricentro) e il polo dei momenti. La sua incidenza non si usa: l'alfa la da lo sweep. La polare e quella della planata diritta: derapata, alettoni e timone contano come zero.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddAngle("Alpha From", "A0",
            "First angle of attack of the sweep (AlphaStart).\n(Prima incidenza dello sweep, AlphaStart.)").Set(Angle.FromDegrees(-2.0));
        /* 3 */ inputs.AddAngle("Alpha To", "A1",
            "Last angle of attack of the sweep (AlphaEnd), included.\n(Ultima incidenza dello sweep, AlphaEnd, compresa.)").Set(Angle.FromDegrees(12.0));
        /* 4 */ inputs.AddInteger("Alpha Count", "An",
            "Number of angles of attack, equally spaced, ends included (AlphaNpts).\n(Numero di incidenze, a passo costante, estremi compresi, AlphaNpts.)").Set(8);
        /* 5 */ inputs.AddAngle("Elevator Deflections", "De",
            "A list of angles for the elevator, or for the control surface named in Control Group: for each angle VSPAERO computes the aircraft at all the angles of attack from Alpha From to Alpha To. An angle is positive when the trailing edge goes down; the angle that the surface has at the moment does not count. At least two different angles are needed to build Aero Table, the table with which Glide Trim finds, for each speed, the elevator angle that keeps the aircraft in balance. Glide Trim marks as not admissible a glide that needs an angle smaller than the smallest or larger than the largest of this list, so they must be far enough apart to contain the angles that are needed. Every extra angle adds one more run of VSPAERO. If the list is empty only one run is made, with the angle that the elevator already has and with ailerons and rudder at zero, and Aero Table is not produced.\n(Un elenco di angoli per l'equilibratore, o per la superficie mobile scritta in Control Group: per ogni angolo VSPAERO calcola il velivolo a tutte le incidenze da Alpha From ad Alpha To. Un angolo vale come positivo quando il bordo d'uscita va in basso; l'angolo che la superficie ha in quel momento non conta. Servono almeno due angoli diversi per costruire Aero Table, la tabella con cui Glide Trim trova, per ogni velocita, l'angolo dell'equilibratore che tiene il velivolo in equilibrio. Glide Trim segna come non ammissibile una planata che chiede un angolo piu piccolo del minimo o piu grande del massimo di questo elenco, quindi gli angoli devono essere abbastanza lontani fra loro da comprendere quelli che servono. Ogni angolo in piu aggiunge un calcolo di VSPAERO. Se l'elenco resta vuoto si fa un calcolo solo, con l'angolo che l'equilibratore ha gia e con alettoni e timone a zero. Aero Table non si produce.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 6 */ inputs.AddText("Control Group", "Grp",
            "Name of the control surface (VSPAERO control group) to deflect. Empty = the first Elevator.\n(Nome della superficie mobile, gruppo di comando VSPAERO, da deflettere. Vuoto = il primo Elevator.)",
            Access.Item, Requirement.MayBeMissing);
        /* 7 */ inputs.AddBoolean("Stability", "Stab",
            "Also compute the VSPAERO stability derivatives (-stab) at every point, for the output Polar. Not needed for the neutral point and the static margin, which come from the slope of the polar. Much slower: at every point one extra case each for alpha, beta, p, q, r, Mach and for every control surface.\n(Calcola anche le derivate di stabilita di VSPAERO, -stab, in ogni punto, per l'uscita Polar. Non serve per il punto neutro e il margine statico, che vengono dalla pendenza della polare. Molto piu lento: in ogni punto un caso in piu ciascuno per alfa, beta, p, q, r, Mach e per ogni superficie mobile.)").Set(false);
        /* 8 */ IngressoOpenVsp.Aggiungi(inputs);
        /* 9 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the script, the .vsp3 and the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)",
            Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional fuselage from Fuselage. It goes into the OpenVSP model only for the parasite drag analysis (ParasiteDrag, SI units): its CD0, which VSPAERO lacks, is added to the Aero Table. Its pitching moment, which takes some stability away, is computed from its shape (Munk) and added to Cm, neutral point, static margin and Aero Table. The lift stays that of the lifting surfaces.\n(Fusoliera facoltativa dal componente Fuselage. Entra nel modello OpenVSP solo per l'analisi della resistenza parassita, ParasiteDrag in unita SI: il suo CD0, che a VSPAERO manca, si aggiunge alla Aero Table. Il suo momento di beccheggio, che toglie un po' di stabilita, si calcola dalla sua forma, con la teoria di Munk. Poi si aggiunge a Cm, punto neutro, margine statico e Aero Table. La portanza resta quella delle superfici portanti.)",
            Access.Item, Requirement.MayBeMissing);
        /* 11 */ IngressoPolariProfili.Aggiungi(inputs);
        /* 12 */ inputs.AddGeneric("Air Motion", "Air",
            "Optional: output Air Motion of Earth Frame, found without a wire. With Gust on, the polar keeps the speed of the flight before the gust, and does not run again.\n(Facoltativa: uscita Air Motion di Earth Frame, trovata senza filo. Con Gust acceso la polare tiene la velocita del volo prima della raffica e non si ricalcola.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Aero Table", "Aero",
            "Aerodynamic table CL, CD, Cm (alpha_B, delta_e) about the CG, Sref and cref = S/b, for the glide trim solver; CD includes Parasite CD0 as DeltaCD0. Empty with fewer than two deflections.\n(Tabella aerodinamica CL, CD, Cm in funzione di alfa_B e delta_e, al baricentro, con Sref e cref = S/b, per il solutore della planata; il CD comprende Parasite CD0 come DeltaCD0. Vuota con meno di due deflessioni.)");
        /* 1 */ outputs.AddGeneric("Polar", "Pol",
            "The VSPAERO polar: every point (deflection, alpha, CL, CDo, CDi, CD, CMy), the references, the forces of every strip and, with Stability, the derivatives. Wing Loads (in AirCoDe Pro) finds it without a wire and takes from it the loads of every load case.\n(La polare di VSPAERO: ogni punto, deflessione, alfa, CL, CDo, CDi, CD, CMy, i riferimenti, le forze di ogni striscia e, con Stability, le derivate. Wing Loads (in AirCoDe Pro) la trova senza filo e ne ricava i carichi di ogni caso di carico.)");
        /* 2 */ outputs.AddNumber("Alpha", "A",
            "Angle of attack in degrees: one branch per deflection, in the order of Deflections (ascending).\n(Incidenza in gradi: un ramo per deflessione, in ordine crescente di deflessione.)", Access.Tree);
        /* 3 */ outputs.AddNumber("CL", "CL",
            "Lift coefficient CLtot on Sref, same tree as Alpha.\n(Coefficiente di portanza CLtot su Sref, stesso albero di Alpha.)", Access.Tree);
        /* 4 */ outputs.AddNumber("CD", "CD",
            "VSPAERO drag coefficient CDtot = CDo + CDi on Sref, same tree as Alpha; with Airfoil Polars CDo is that of XFOIL. The fuselage CD0 (Parasite CD0) is not included here; the Aero Table includes it.\n(Coefficiente di resistenza di VSPAERO CDtot = CDo + CDi su Sref, stesso albero di Alpha; con Airfoil Polars il CDo e quello di XFOIL. Il CD0 della fusoliera, Parasite CD0, qui non c'e; la Aero Table lo comprende.)", Access.Tree);
        /* 5 */ outputs.AddNumber("Cm", "Cm",
            "Pitching moment coefficient CMytot about the CG (moment reference), on Sref and cref, positive nose up; same tree as Alpha. With Fuselage it includes the moment of the fuselage.\n(Coefficiente di momento di beccheggio CMytot attorno al baricentro, su Sref e cref, positivo cabrante; stesso albero di Alpha. Con Fuselage comprende il momento della fusoliera.)", Access.Tree);
        /* 6 */ outputs.AddNumber("Sref", "Sref", "Reference area in m2: area of the first surface.\n(Superficie di riferimento in m2: quella della prima superficie.)");
        /* 7 */ outputs.AddNumber("bref", "bref", "Reference span in m: span of the first surface.\n(Apertura di riferimento in m: quella della prima superficie.)");
        /* 8 */ outputs.AddNumber("cref", "cref", "Reference chord in m: S/b of the first surface (not the MAC).\n(Corda di riferimento in m: S/b della prima superficie, non la MAC.)");
        /* 9 */ outputs.AddNumber("Neutral Point X", "Xnp",
            "Neutral point X_np in metres, OpenVSP axes (X aft, from the model origin), from the slope of the polar, with the fuselage if connected; one branch per deflection, one value per alpha. It needs at least two angles of attack.\n(Punto neutro X_np in metri, terna OpenVSP, X verso coda dall'origine del modello, dalla pendenza della polare, con la fusoliera se e collegata; un ramo per deflessione, un valore per alfa. Servono almeno due incidenze.)", Access.Tree);
        /* 10 */ outputs.AddNumber("Static Margin", "SM",
            "Static margin SM = (X_np - X_cg) / cref, fraction of cref, from the slope of the polar: - dCm/dCL; same tree as Neutral Point X.\n(Margine statico SM = (X_np - X_cg) / cref, in frazione di cref, dalla pendenza della polare: - dCm/dCL; stesso albero di Neutral Point X.)", Access.Tree);
        /* 11 */ outputs.AddText("Log", "Log",
            "Files written and what OpenVSP / VSPAERO printed.\n(File scritti e cosa hanno stampato OpenVSP e VSPAERO.)", Access.Twig);
        /* 12 */ outputs.AddText("Summary", "Sum",
            "Short summary: references, flight condition, per deflection CL_alpha, maximum L/D (VSPAERO, and with the fuselage CD0) and -dCm/dCL (static margin from the polar), and which drag is included.\n(Sintesi: riferimenti, condizione di volo, per deflessione CL_alfa, efficienza massima (di VSPAERO e con il CD0 della fusoliera), -dCm/dCL, margine statico dalla polare. Dice anche quale resistenza e compresa.)");
        /* 13 */ outputs.AddNumber("Parasite CD0", "CD0p",
            "Drag coefficient on Sref added to the Aero Table: parasite drag of fuselage and wheels from OpenVSP ParasiteDrag, minus the friction VSPAERO counts on the part of the surfaces inside the fuselage (see Summary). 0 without a fuselage.\n(Coefficiente di resistenza su Sref aggiunto alla Aero Table: resistenza parassita di fusoliera e ruote dall'analisi ParasiteDrag di OpenVSP, meno l'attrito che VSPAERO conta sulla parte delle superfici dentro la fusoliera; vedi Summary. 0 senza fusoliera.)");
        /* 14 */ outputs.AddText("Parasite Components", "CD0c",
            "ParasiteDrag of every component: CD0 on Sref, Swet, reference length, fineness, form factor, Reynolds, Cf; and whether it is added (fuselage, wheels) or already in the VSPAERO CDo (lifting surfaces).\n(ParasiteDrag di ogni componente: CD0 su Sref, Swet, lunghezza di riferimento, snellezza, fattore di forma, Reynolds, Cf; e se si aggiunge, fusoliera e ruote, o se e gia nel CDo di VSPAERO, le superfici portanti.)", Access.Twig);
        /* 15 */ outputs.AddMesh("Neutral Point Symbol", "NP",
            "A small red ball at the neutral point, which is the aerodynamic centre of the whole aircraft: wing, tail and, if connected, fuselage. When the angle of attack changes, the change of lift acts there. The aircraft is stable in pitch when the ball is behind the centre of gravity, and the distance between the two is the static margin. The ball is placed at the angle of attack of Flight Condition, at the height of the centre of gravity, because only its position along the aircraft is computed. It needs at least two angles of attack.\n(Una piccola sfera rossa nel punto neutro, che e il fuoco del velivolo intero: ala, coda e, se collegata, fusoliera. Quando cambia l'incidenza, la variazione di portanza agisce li. Il velivolo e stabile in beccheggio quando la sfera sta dietro il baricentro; la distanza fra i due e il margine statico. La sfera si mette all'incidenza di Flight Condition, all'altezza del baricentro, perche si calcola solo la sua posizione lungo il velivolo. Servono almeno due incidenze.)");
        /* 16 */ outputs.AddDot("Labels", "Lbl", "Name of the neutral point, NP, for the viewport.\n(Nome del punto neutro, NP, per il viewport.)", Access.Twig);
    }

    /// <inheritdoc />
    internal override IReadOnlyList<int> UsciteEtichette => [16];

    /// <inheritdoc />
    internal override TipoEtichetta TipoEtichette(int uscita) => TipoEtichetta.Forze;

    /// <inheritdoc />
    internal override bool EtichetteAccanto => true;

    /// <summary>Diametro della sfera del punto neutro [m]: meta di quello di partenza del simbolo del baricentro.</summary>
    private const double DiametroPuntoNeutro = 0.06;

    #endregion

    #region Polare del velivolo: dagli ingressi alle uscite

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura di superfici, condizione di volo e sweep

        if (!accesso.GetIPears(0, out IPear[] datiSuperfici)) return;
        if (ComeSuperfici(datiSuperfici.Select(dato => dato?.Item), "Surfaces", "Wing Definition, Horizontal Tail o Vertical Tail", diagnostica) is not { } superfici) return;

        if (LeggiCondizione(accesso, 1, diagnostica) is not { } condizione) return;

        accesso.GetItem(2, out Angle alfaIniziale);
        accesso.GetItem(3, out Angle alfaFinale);
        accesso.GetItem(4, out int numeroAlfa);
        double[] deflessioni = [.. LeggiLista<Angle>(accesso, 5).Select(angolo => angolo.Degrees)];
        string? gruppo = accesso.GetItem(6, out string testoGruppo) && !string.IsNullOrWhiteSpace(testoGruppo) ? testoGruppo.Trim() : null;
        /* Senza equilibratore le deflessioni non hanno niente da muovere: si fa lo stesso la polare con la sola incidenza. */
        bool senzaEquilibratore = gruppo is null && !superfici.Any(superficie => superficie.Mobili.Any(mobile => mobile.Tipo == TipoSuperficieMobile.Elevator));
        if (senzaEquilibratore) deflessioni = [];
        accesso.GetItem(7, out bool stabilita);
        if (IngressoOpenVsp.Leggi(accesso, 8, diagnostica) is not { } cartellaOpenVsp) return;
        string cartellaLavoro = LeggiCartellaLavoro(accesso, 9, "VSPAERO");

        if (!LeggiFacoltativo(accesso, 10, "Fuselage", "Fuselage del componente Fuselage", diagnostica, out DefinizioneFusoliera? fusoliera)) return;

        #endregion

        #region Script e calcolo (o ultimo calcolo, se nulla e cambiato)

        /* Polare della planata diritta: niente derapata, alettoni e timone in centro. Cosi vale per ogni assetto e cambiare gli
           slider della virata non la fa ricalcolare. Con Elevator Deflections anche l'equilibratore attuale non conta. */
        condizione = (LeggiMotoAria(accesso, IngressoAria)?.SenzaRaffica(condizione) ?? condizione) with { DerapataGradi = 0.0, Virata = null };
        superfici = [.. superfici.Select(superficie => superficie with
        {
            SuperficiMobili = [.. superficie.Mobili.Select(mobile => mobile.Tipo is TipoSuperficieMobile.Aileron or TipoSuperficieMobile.Rudder
                || deflessioni.Length > 0 && mobile.Tipo == TipoSuperficieMobile.Elevator && string.IsNullOrWhiteSpace(gruppo) ? mobile with { DeflessioneGradi = 0.0 } : mobile)],
        })];

        ScriptVspAero script;
        try
        {
            script = ScrittoreScriptVspAero.ScriviPolare(superfici, condizione, alfaIniziale.Degrees, alfaFinale.Degrees, numeroAlfa,
                deflessioni, gruppo, cartellaLavoro, calcolaDerivate: stabilita, nomeFile: NomeFile, fusoliera: fusoliera);
        }
        catch (ArgumentException eccezione)
        {
            diagnostica.Errore("Dati della polare", eccezione.Message);
            return;
        }

        /* La chiave comprende la cartella e la versione di OpenVSP (un errore dipende da quelle) e i file dei profili. */
        string chiave = string.Join("\n", EsecutoreVspScript.Impronta(cartellaOpenVsp, superfici), script.PercorsoScript, script.Testo);
        string archivio = System.IO.Path.ChangeExtension(script.PercorsoScript, ".saved.txt");

        CasoCalcolato caso = _calcoli.Chiedi(chiave, arresto => Calcola(script, cartellaOpenVsp, archivio, chiave,
            Math.Max(1, deflessioni.Distinct().Count()), numeroAlfa, fusoliera is not null, arresto), annullamento);

        if (caso.Polare is not PolareVspAero polare)
        {
            /* Il diario resta visibile anche quando il calcolo non riesce. */
            accesso.SetTwig(11, caso.Diario, null, null);
            diagnostica.Errore("VSPAERO", caso.Errore ?? "Calcolo non riuscito: vedi Log.");
            return;
        }

        /* Senza i picchi locali dove due superfici si toccano, come in VSPAERO Span Load. */
        (polare, int corretteContatto, bool contattoGrande) = polare.SenzaContatto(superfici);
        if (contattoGrande)
            diagnostica.Avviso(CaricoSenzaContatto.TitoloAvviso, CaricoSenzaContatto.TestoAvviso);

        #endregion

        #region Resistenza di profilo di XFOIL

        string sintesiContatto = corretteContatto == 0 ? string.Empty
            : $"\r\n\r\nSURFACES IN CONTACT / SUPERFICI A CONTATTO: {corretteContatto} of {polare.Righe.Count} points, the strips where two surfaces touch take the load of the next strips / {corretteContatto} punti su {polare.Righe.Count}, le strisce dove due superfici si toccano prendono il carico delle vicine";
        string sintesiProfili = string.Empty;
        bool conXfoil = false;
        if (IngressoPolariProfili.Leggi(accesso, 11, diagnostica) is { } polariProfili)
        {
            var corretta = ResistenzaProfilo.Applica(polare, superfici, condizione, polariProfili);
            IngressoPolariProfili.Segnala(corretta?.Rapporto, diagnostica);
            if (corretta is { Rapporto.ConPolare: > 0 } finale)
            {
                sintesiProfili = SintesiProfili(polare, finale.Polare, finale.Rapporto);
                polare = finale.Polare;
                conXfoil = true;
            }
        }

        #endregion

        /* Il momento della fusoliera entra in tutto cio che segue: curve, stabilita, tabella, diagrammi. */
        MomentoFusoliera? momentoFusoliera = fusoliera is null ? null : MomentoFusoliera.Da(fusoliera);
        if (momentoFusoliera is not null)
            polare = polare.ConFusoliera(momentoFusoliera, condizione.DerapataGradi);

        #region Tabella aerodinamica, curve, stabilita e sintesi in uscita

        /* Resistenza dei componenti che VSPAERO non vede: la fusoliera, da ParasiteDrag. */
        double cd0Corpi = polare.CD0Aggiunto;
        if (fusoliera is not null)
        {
            if (polare.Parassita is not { ConFusoliera: true } parassita)
                diagnostica.Avviso("Parasite CD0", "OpenVSP non ha dato la resistenza parassita della fusoliera: la Aero Table non la contiene. Vedi il diario.");
            else if (parassita.SoleSuperfici is null)
                diagnostica.Avviso("Parasite CD0", "Manca il calcolo delle superfici senza fusoliera (righe AIRCODE;PARASITE_ALONE): l'attrito delle parti dentro la fusoliera resta contato. Vedi il diario.");
        }
        if (polare.Parassita is { RigheScartate: > 0 } incompleta)
            diagnostica.Avviso("Parasite CD0", $"{incompleta.RigheScartate} componenti con valori non numerici in ParasiteDrag: la loro resistenza manca. Vedi il diario.");

        IReadOnlyList<string> problemiTabella = polare.ValidaTabella();
        if (problemiTabella.Count == 0)
            accesso.SetItem(0, polare.Tabella(cd0Corpi, "VSPAERO" + (conXfoil ? " + XFOIL (profile drag)" : "") + (cd0Corpi != 0.0 ? $" + ParasiteDrag ({polare.Parassita!.NomeCorpi} CD0)" : "") + (momentoFusoliera is not null ? " + Munk (fuselage moment)" : "")));
        else if (senzaEquilibratore)
            diagnostica.Avviso("Aero Table", "La Aero Table, che serve a Glide Trim, si fa quando c'e un equilibratore: collega Control Surface (Type = Elevator) a Control Surfaces di Horizontal Tail e Horizontal Tail a Surfaces. Polar, CL, CD e Cm valgono gia.");
        else
            diagnostica.Avviso("Aero Table", "Tabella non costruita: " + string.Join(" ", problemiTabella) + " Servono almeno due Elevator Deflections.");

        accesso.SetItem(1, polare with { Superfici = superfici });

        IReadOnlyList<double> valoriDeflessione = polare.Deflessioni;
        RigaPolareVspAero[][] curve = [.. valoriDeflessione.Select(deflessione => polare.Curva(deflessione).ToArray())];
        accesso.SetTree(2, Garden.TreeFromArrays(curve.Select(curva => curva.Select(rigaPolare => rigaPolare.IncidenzaGradi).ToArray()).ToArray(), null, null));
        accesso.SetTree(3, Garden.TreeFromArrays(curve.Select(curva => curva.Select(rigaPolare => rigaPolare.CL).ToArray()).ToArray(), null, null));
        accesso.SetTree(4, Garden.TreeFromArrays(curve.Select(curva => curva.Select(rigaPolare => rigaPolare.CD).ToArray()).ToArray(), null, null));
        accesso.SetTree(5, Garden.TreeFromArrays(curve.Select(curva => curva.Select(rigaPolare => rigaPolare.CMy).ToArray()).ToArray(), null, null));
        accesso.SetItem(6, polare.Riferimenti.Sref);
        accesso.SetItem(7, polare.Riferimenti.Bref);
        accesso.SetItem(8, polare.Riferimenti.Cref);

        /* Curve con meno incidenze di quelle chieste: punti che VSPAERO non ha restituito (righe "nan" saltate). */
        int incompleti = curve.Count(curva => curva.Length != numeroAlfa);
        if (incompleti > 0)
            diagnostica.Avviso("Polar", $"{incompleti} curve su {curve.Length} non hanno tutte le {numeroAlfa} incidenze: vedi il diario.");
        int deflessioniChieste = Math.Max(1, deflessioni.Distinct().Count());
        if (curve.Length < deflessioniChieste)
            diagnostica.Avviso("Polar", $"VSPAERO ha restituito {curve.Length} deflessioni su {deflessioniChieste}: la tabella e incompleta, vedi il diario.");

        /* Dalla pendenza della polare, che c'e sempre: i passi di -stab sono piu piccoli del rumore di VSPAERO. */
        var puntiNeutri = valoriDeflessione.Select(polare.PuntiNeutri).ToArray();
        accesso.SetTree(9, Garden.TreeFromArrays(puntiNeutri.Select(serie => serie.Select(punto => punto.X).ToArray()).ToArray(), null, null));
        accesso.SetTree(10, Garden.TreeFromArrays(puntiNeutri.Select(serie => serie.Select(punto => punto.Margine).ToArray()).ToArray(), null, null));

        /* Il fuoco del velivolo intero: una sfera rossa, grande meta del baricentro, con il suo nome. */
        if (polare.PuntoNeutro(condizione.IncidenzaGradi) is { } neutro)
        {
            Point3d dove = CostruttoreAla.PuntoRhino(neutro);
            dove.Transform(UnitaDocumento.DaMetri());
            accesso.SetItem(15, Mesh.CreateFromSphere(new Sphere(dove, 0.5 * DiametroPuntoNeutro * UnitaDocumento.UnMetro()), 24, 16), Colori.Banda(Tavolozza.Attenzione, 1.0));
            Etichette.Scrivi(accesso, 16, [new EtichettaColorata("NP", dove, Tavolozza.Attenzione)]);
        }

        if (stabilita && polare.Derivate.Count == 0)
            diagnostica.Avviso("Stability", "VSPAERO non ha restituito le derivate di stabilita: vedi il diario (righe AIRCODE;DERIV).");

        accesso.SetTwig(11, caso.Diario, null, null);
        accesso.SetItem(12, Sintesi(polare, condizione, curve, cd0Corpi, conXfoil, momentoFusoliera) + sintesiContatto + sintesiProfili);
        accesso.SetItem(13, cd0Corpi);
        string[] componenti = polare.Parassita is null ? [] : [.. polare.Parassita.Voci.Select(voce =>
            (voce.SuperficiePortante ? "[already in CDo, not added] " : "[added to Aero Table] ") + voce)];
        accesso.SetTwig(14, componenti, null, null);

        #endregion
    }

    #endregion

    #region Esecuzione di VSPAERO

    /// <summary>
    /// Scrive lo script, lo esegue e legge la polare.
    /// </summary>
    /// <remarks>
    /// Input: script della polare, cartella di OpenVSP, file e chiave con cui salvare il risultato, deflessioni e
    /// incidenze chieste, presenza della fusoliera, gettone che ferma il calcolo. Si salva solo una polare completa:
    /// una con punti mancanti si puo rifare riaprendo Rhino. Output: il caso calcolato, con Errore (anche i problemi di
    /// <see cref="PolareVspAero.Leggi"/>) e diario se non e riuscito. Gira in secondo piano
    /// (<see cref="GestoreCalcoli{T}"/>): non tocca il componente.
    /// </remarks>
    private static CasoCalcolato Calcola(ScriptVspAero script, string cartellaOpenVsp, string archivio, string chiave,
        int numeroDeflessioni, int numeroIncidenze, bool conFusoliera, CancellationToken arresto)
    {
        /* Una polare con le derivate fa decine di casi VSPAERO: un'ora come limite. */
        return LeggiUscita(script, ArchivioCalcolo.RiprendiOEsegui(archivio, chiave,
            calcolato => LeggiUscita(script, calcolato).Polare?.Completa(numeroDeflessioni, numeroIncidenze, conFusoliera) == true,
            () => EsecutoreVspScript.EseguiParti(cartellaOpenVsp, script, 3600, arresto)));
    }

    /// <summary>Legge la polare dal testo stampato da OpenVSP, appena calcolato o salvato.</summary>
    private static CasoCalcolato LeggiUscita(ScriptVspAero script, EsitoVspScript esito)
    {
        List<string> diario = [.. script.DaEseguire.SelectMany(parte => new[] { $"Script: {parte.PercorsoScript}", $"Model: {parte.PercorsoVsp3}" })];
        diario.AddRange(esito.Righe);

        IReadOnlyList<string> problemi = [];
        PolareVspAero? polare = esito.Riuscita ? PolareVspAero.Leggi(esito.Uscita, out problemi) : null;
        string? errore = polare is not null ? null
            : esito.Riuscita ? string.Join(" ", problemi)
            : esito.Problema;
        return new CasoCalcolato(polare, [.. diario], errore);
    }

    #endregion

    #region Testo di sintesi della polare

    /// <summary>Resistenza di profilo prima e dopo XFOIL, per la sintesi.</summary>
    private static string SintesiProfili(PolareVspAero prima, PolareVspAero dopo, RapportoResistenza rapporto)
    {
        static string Massima(PolareVspAero polare) => polare.Righe.Where(riga => riga.CD > 0).Select(riga => riga.CL / riga.CD).DefaultIfEmpty(double.NaN).Max().ToString("F1");
        return $"\r\n\r\nPROFILE DRAG FROM XFOIL / RESISTENZA DI PROFILO DA XFOIL (strip by strip / striscia per striscia)\r\n"
            + $"  VSPAERO -> XFOIL:  CDo min {prima.Righe.Min(riga => riga.CDo):F5} -> {dopo.Righe.Min(riga => riga.CDo):F5}   (L/D)max {Massima(prima)} -> {Massima(dopo)}   (no fuselage / senza fusoliera)\r\n"
            + rapporto.Testo();
    }

    /// <summary>
    /// Testo di sintesi: riferimenti, condizione di volo e una riga per deflessione.
    /// </summary>
    /// <remarks>
    /// Input: polare, condizione di volo, curve per deflessione (incidenza crescente), CD0 dei corpi
    /// aggiunto alla tabella, vero se il CDo delle superfici e quello di XFOIL, momento della fusoliera (gia nella polare; null senza).
    /// Output: righe di testo. Per ogni deflessione: CL_alfa [1/grado] e -dCm/dCL dalla retta dei
    /// minimi quadrati sui punti della curva (per un velivolo lineare -dCm/dCL = (X_np - X_cg)/cref,
    /// il margine statico), efficienza massima CL/CD fra i punti (di VSPAERO e con il CD0 dei corpi)
    /// e la sua incidenza; X_np e SM medi dalla pendenza della polare. Poi la resistenza: cosa c'e
    /// nella tabella, ParasiteDrag per componente e il confronto fra il CDo di VSPAERO e il CD0 che
    /// ParasiteDrag da alle superfici portanti (non sommato).
    /// </remarks>
    private static string Sintesi(PolareVspAero polare, CondizioneVolo condizione, RigaPolareVspAero[][] curve, double cd0Corpi, bool conXfoil, MomentoFusoliera? momentoFusoliera)
    {
        string origine = conXfoil ? "XFOIL" : "VSPAERO";
        System.Text.StringBuilder testo = new();
        RiferimentiVspAero riferimenti = polare.Riferimenti;
        CorrenteAsintotica corrente = condizione.Corrente;

        testo.AppendLine("VSPAERO POLAR / POLARE (VLM, thin surfaces / superfici sottili)");
        testo.AppendLine($"  Sref {riferimenti.Sref:F3} m2   bref {riferimenti.Bref:F3} m   cref {riferimenti.Cref:F4} m (S/b)");
        testo.AppendLine($"  Moment ref. / polo ({(condizione.PoloNelDatum ? "Rhino origin / origine di Rhino" : "CG / baricentro")}): ({riferimenti.Polo.X:F3}, {riferimenti.Polo.Y:F3}, {riferimenti.Polo.Z:F3}) m, VSP axes");
        testo.AppendLine($"  Vinf {corrente.Vinf:F2} m/s   Rho {corrente.Rho:F5} kg/m3   Mach {corrente.Mach:F4}   Re(cref) {corrente.Reynolds(riferimenti.Cref):0}"
                         + (corrente.Quota is double quota ? $"   ISA h {quota:0} m" : "   (sea level a, mu / a, mu al livello del mare)"));
        testo.AppendLine();
        testo.AppendLine("  de [deg]  CL_alpha [1/deg]  -dCm/dCL   (L/D)max  at alpha   +CD0 fus   X_np [m]   SM (mean / medio)");

        foreach (RigaPolareVspAero[] curva in curve)
        {
            if (curva.Length == 0) continue;
            double deflessione = curva[0].DeflessioneGradi;
            double pendenzaCL = curva.Length > 1 ? Pendenza(curva.Select(rigaPolare => rigaPolare.IncidenzaGradi), curva.Select(rigaPolare => rigaPolare.CL)) : double.NaN;
            double pendenzaCm = curva.Length > 1 ? Pendenza(curva.Select(rigaPolare => rigaPolare.CL), curva.Select(rigaPolare => rigaPolare.CMy)) : double.NaN;
            RigaPolareVspAero migliore = curva.Where(rigaPolare => rigaPolare.CD > 0).MaxBy(rigaPolare => rigaPolare.CL / rigaPolare.CD) ?? curva[0];
            double efficienzaConCorpi = curva.Where(rigaPolare => rigaPolare.CD + cd0Corpi > 0).Select(rigaPolare => rigaPolare.CL / (rigaPolare.CD + cd0Corpi)).DefaultIfEmpty(double.NaN).Max();

            string riga = $"  {deflessione,7:0.##}   {pendenzaCL,12:F5}     {-pendenzaCm,8:F4}   {migliore.CL / migliore.CD,8:F2}  {migliore.IncidenzaGradi,6:0.##}   {efficienzaConCorpi,8:F2}";
            var punti = polare.PuntiNeutri(deflessione);
            if (punti.Count > 1)
                riga += $"   {punti.Average(punto => punto.X),8:F4}   {punti.Average(punto => punto.Margine),6:F4}";
            testo.AppendLine(riga);
        }

        if (momentoFusoliera is not null)
        {
            double pendenzaFusoliera = momentoFusoliera.PendenzaBeccheggio(0.0) / (riferimenti.Sref * riferimenti.Cref);
            testo.AppendLine($"  FUSELAGE MOMENT, included in Cm, SM, X_np / MOMENTO DELLA FUSOLIERA, compreso: dCm/dalpha {pendenzaFusoliera:+0.0000;-0.0000} /rad (Munk k {momentoFusoliera.FattoreMunk:F3}, volume {momentoFusoliera.VolumePianta:F3} m3)");
            if (curve.FirstOrDefault(curva => curva.Length > 1) is { } prima && Pendenza(prima.Select(rigaPolare => rigaPolare.IncidenzaGradi), prima.Select(rigaPolare => rigaPolare.CL)) * 180.0 / Math.PI is var pendenzaPortanza and > 0.0)
                testo.AppendLine($"    static margin / margine statico {-pendenzaFusoliera / pendenzaPortanza * 100.0:+0.0;-0.0} points / punti, neutral point / punto neutro {pendenzaFusoliera / pendenzaPortanza * riferimenti.Cref * 1000.0:0} mm forward / piu avanti");
        }

        #region Resistenza: cosa e compreso

        testo.AppendLine();
        ResistenzaParassitaVsp? parassita = polare.Parassita;
        if (parassita is null)
        {
            testo.Append("  DRAG / RESISTENZA: VSPAERO CDtot only (no ParasiteDrag result) / solo CDtot di VSPAERO");
            return testo.ToString();
        }

        testo.AppendLine($"  DRAG in the Aero Table / RESISTENZA nella tabella: VSPAERO CDtot (CDo of the lifting surfaces{(conXfoil ? " from XFOIL" : "")} + CDi) + {cd0Corpi:F6}");
        testo.AppendLine($"    = bodies CD0 {parassita.CDCorpi:F6} - friction of the surfaces inside the fuselage {polare.CDNascosto:F6} ({parassita.FrazioneNascosta * 100.0:F1}% of CDo) / corpi meno attrito delle superfici dentro la fusoliera");
        testo.AppendLine($"  ParasiteDrag (OpenVSP, SI): rho {parassita.Densita:F5} kg/m3, T {parassita.Temperatura:F2} K, Vinf {parassita.Vinf:F2} m/s, Mach {parassita.Mach:F4}, Sref {parassita.Sref:F3} m2; Cf turbulent unless PercLam > 0");
        foreach (VoceResistenzaParassita voce in parassita.Voci)
            testo.AppendLine($"    {(voce.SuperficiePortante ? "not added" : "ADDED    ")}  {voce.Nome}: CD0 {voce.CD:F6}, {(voce.Aggiunta ? "drag area of the part in the air / area di resistenza della parte nell'aria" : $"Swet {voce.SuperficieBagnata:F3} m2")}, f = CD0 Sref {voce.CD * parassita.Sref:F4} m2");
        double cdoMinimo = polare.Righe.Min(rigaPolare => rigaPolare.CDo);
        testo.AppendLine($"  Lifting surfaces / superfici portanti: {origine} CDo min {cdoMinimo:F6} vs ParasiteDrag {parassita.CDSuperficiPortanti:F6} (comparison only / solo confronto)");
        testo.AppendLine($"  CD0 OF THE WHOLE AIRCRAFT / CD0 DEL VELIVOLO INTERO (Sref {parassita.Sref:F3} m2)");
        testo.AppendLine($"    in the Aero Table / nella tabella: {polare.CD0Velivolo:F6} = surfaces / superfici {cdoMinimo - polare.CDNascosto:F6} ({origine}) + bodies / corpi {parassita.CDCorpi:F6} (OpenVSP)");
        testo.AppendLine($"    all OpenVSP, turbulent flow everywhere / tutto OpenVSP, strato limite tutto turbolento: {parassita.CDTotale:F6} {(conXfoil && parassita.CDTotale >= polare.CD0Velivolo ? "(upper limit / limite superiore)" : "(comparison only / solo confronto)")}");
        testo.Append(parassita.ConFusoliera
            ? "  Fuselage: drag and pitching moment are included, its small lift is not / fusoliera: resistenza e momento di beccheggio compresi, la sua piccola portanza no"
            : momentoFusoliera is not null
                ? "  Fuselage: pitching moment included, drag not available, see Log / fusoliera: momento compreso, resistenza non disponibile, vedi Log"
                : "  No fuselage / nessuna fusoliera: CD0 of the bodies = 0");

        #endregion

        return testo.ToString();
    }

    /// <summary>Pendenza della retta dei minimi quadrati y = a + b x; NaN se le x coincidono.</summary>
    private static double Pendenza(IEnumerable<double> x, IEnumerable<double> y)
    {
        double[] valoriX = [.. x], valoriY = [.. y];
        double mediaX = valoriX.Average(), mediaY = valoriY.Average();
        double sommaScartiXX = valoriX.Sum(valore => (valore - mediaX) * (valore - mediaX));
        double sommaScartiXY = valoriX.Zip(valoriY, (valoreX, valoreY) => (valoreX - mediaX) * (valoreY - mediaY)).Sum();
        return sommaScartiXX > 0.0 ? sommaScartiXY / sommaScartiXX : double.NaN;
    }

    #endregion
}
