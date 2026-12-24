using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Xfoil;
using AirCoDe.Geometria.Ali;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Polare aerodinamica del velivolo con VSPAERO: sweep in alfa per ogni deflessione dell'equilibratore,
/// e la tabella aerodinamica pronta per il solutore della planata.
/// </summary>
/// <remarks>
/// Input: superfici (Wing Definition; la prima e l'ala di riferimento: Sref = S, bref = b, cref = S/b),
/// condizione di volo (Wind Frame: Vinf, Rho, Mach e Reynolds della quota, polo dei momenti = baricentro),
/// incidenze da/a e numero, deflessioni del gruppo di comando (vuote = nessuno sweep in deflessione),
/// nome del gruppo (vuoto = il primo Elevator), Stability, cartella di OpenVSP, cartella di lavoro, Run;
/// in coda (aggiunta dopo, per non rompere i canvas salvati) la fusoliera (componente Fuselage).
/// Output: tabella aerodinamica (<see cref="TabellaAerodinamica"/>, alfa_B = Alpha di VSPAERO, delta_e,
/// CL = CLtot, CD = CDtot + CD0 della fusoliera, Cm = CMytot al baricentro), polare
/// (<see cref="PolareVspAero"/>), alberi di Alpha, CL, CD (di VSPAERO), Cm con un ramo per deflessione,
/// riferimenti, punto neutro X_np e margine statico SM del .stab (solo con Stability), diario, sintesi;
/// in coda il CD0 parassita della fusoliera e il CD0 di ogni componente (analisi ParasiteDrag).
///
/// Resistenza: VSPAERO stima nel CDo l'attrito delle sole superfici portanti; con Airfoil Polars quella stima diventa la
/// resistenza di profilo di XFOIL, striscia per striscia (<see cref="ResistenzaProfilo"/>), in tutte le uscite. Lo stesso script esegue
/// ParasiteDrag di OpenVSP (unita SI esplicite, <see cref="ResistenzaParassitaVsp"/>) su tutti i Geom:
/// alla tabella si aggiunge il CD dei componenti che non sono superfici portanti (la fusoliera), mai
/// quello delle superfici, gia nel CDo di VSPAERO.
/// La fusoliera non entra nel calcolo di VSPAERO: portanza e momento restano quelli delle superfici
/// portanti. Come corpo spesso insieme alle superfici sottili VSPAERO la accetta, ma il margine
/// statico non regge (prova nel remarks di ScrittoreScriptVspAero.AggiungiModello): non supportato.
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
            "Aircraft aerodynamic polar with VSPAERO (vortex lattice) in the background: an alpha sweep for each elevator deflection, and the aero table for the glide trim.\n(Polare aerodinamica del velivolo con VSPAERO, vortex lattice, in sottofondo: uno sweep in alfa per ogni deflessione dell'equilibratore, e la tabella aerodinamica per l'equilibrio della planata.)",
            "VSP")
    {
    }

    public VspAeroPolar_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "polare-vspaero.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Surfaces", "Srf",
            "Lifting surfaces from Wing Definition, Horizontal Tail, Vertical Tail. The FIRST is the reference wing: Sref = S, bref = b, cref = S/b. Names must differ.\n(Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail. La PRIMA e l'ala di riferimento: Sref = S, bref = b, cref = S/b. I nomi devono essere diversi.)",
            Access.Twig);
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: Vinf, Rho, Mach and Reynolds (from Altitude if given), the frame Origin (CG) is the moment reference. Its AoA is not used: the sweep sets alpha.\n(Condizione di volo dal Wind Frame: Vinf, Rho, Mach e Reynolds, dalla quota se data; l'origine della terna, il baricentro, e il polo dei momenti. La sua incidenza non si usa: l'alfa la da lo sweep.)");
        /* 2 */ inputs.AddAngle("Alpha From", "A0",
            "First angle of attack of the sweep (AlphaStart).\n(Prima incidenza dello sweep, AlphaStart.)").Set(Angle.FromDegrees(-2.0));
        /* 3 */ inputs.AddAngle("Alpha To", "A1",
            "Last angle of attack of the sweep (AlphaEnd), included.\n(Ultima incidenza dello sweep, AlphaEnd, compresa.)").Set(Angle.FromDegrees(12.0));
        /* 4 */ inputs.AddInteger("Alpha Count", "An",
            "Number of angles of attack, equally spaced, ends included (AlphaNpts).\n(Numero di incidenze, a passo costante, estremi compresi, AlphaNpts.)").Set(8);
        /* 5 */ inputs.AddAngle("Elevator Deflections", "De",
            "Deflections of the control group, positive trailing edge down: one alpha sweep each. Empty = one sweep with the deflections written in the control surfaces (no Aero Table: it needs at least two).\n(Deflessioni del gruppo di comando, positive con il bordo d'uscita in basso: uno sweep in alfa per ciascuna. Vuoto = un solo sweep con le deflessioni scritte nelle superfici mobili; niente Aero Table, che ne vuole almeno due.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 6 */ inputs.AddText("Control Group", "Grp",
            "Name of the control surface (VSPAERO control group) to deflect. Empty = the first Elevator.\n(Nome della superficie mobile, gruppo di comando VSPAERO, da deflettere. Vuoto = il primo Elevator.)",
            Access.Item, Requirement.MayBeMissing);
        /* 7 */ inputs.AddBoolean("Stability", "Stab",
            "Also compute the stability derivatives (-stab) at every point: neutral point X_np and static margin SM. Much slower: one extra VSPAERO case per derivative (alpha, beta, p, q, r, Mach, U) at every point.\n(Calcola anche le derivate di stabilita, -stab, in ogni punto: punto neutro X_np e margine statico SM. Molto piu lento: in ogni punto VSPAERO risolve un caso in piu per derivata, alfa, beta, p, q, r, Mach, U.)").Set(false);
        /* 8 */ inputs.AddText("OpenVSP Folder", "VspDir",
            "Folder of the OpenVSP installation, containing vspscript.exe and vspaero.exe.\n(Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe.)");
        /* 9 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the script, the .vsp3 and the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)",
            Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddBoolean("Run", "Run",
            "Run VSPAERO. A polar takes from tens of seconds to minutes (with Stability): use a button, or a toggle you switch off after the run.\n(Esegue VSPAERO. Una polare richiede da decine di secondi a minuti, con Stability: usa un pulsante, o un interruttore da spegnere dopo il calcolo.)").Set(false);
        /* 11 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional fuselage from Fuselage. It goes into the OpenVSP model only for the parasite drag analysis (ParasiteDrag, SI units): its CD0, which VSPAERO lacks, is added to the Aero Table. Lift and moment stay those of the lifting surfaces (fuselage as a VSPAERO thick body: not supported).\n(Fusoliera facoltativa dal componente Fuselage. Entra nel modello OpenVSP solo per l'analisi della resistenza parassita, ParasiteDrag in unita SI: il suo CD0, che a VSPAERO manca, si aggiunge alla Aero Table. Portanza e momento restano quelli delle superfici portanti; la fusoliera come corpo spesso in VSPAERO non e supportata.)",
            Access.Item, Requirement.MayBeMissing);
        /* 12 */ IngressoPolariProfili.Aggiungi(inputs);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Aero Table", "Aero",
            "Aerodynamic table CL, CD, Cm (alpha_B, delta_e) about the CG, Sref and cref = S/b, for the glide trim solver; CD includes Parasite CD0 as DeltaCD0. Empty with fewer than two deflections.\n(Tabella aerodinamica CL, CD, Cm in funzione di alfa_B e delta_e, al baricentro, con Sref e cref = S/b, per il solutore della planata; il CD comprende Parasite CD0 come DeltaCD0. Vuota con meno di due deflessioni.)");
        /* 1 */ outputs.AddGeneric("Polar", "Pol",
            "The VSPAERO polar: every point (deflection, alpha, CL, CDo, CDi, CD, CMy), the references and, with Stability, the derivatives.\n(La polare di VSPAERO: ogni punto, deflessione, alfa, CL, CDo, CDi, CD, CMy, i riferimenti e, con Stability, le derivate.)");
        /* 2 */ outputs.AddNumber("Alpha", "A",
            "Angle of attack in degrees: one branch per deflection, in the order of Deflections (ascending).\n(Incidenza in gradi: un ramo per deflessione, in ordine crescente di deflessione.)", Access.Tree);
        /* 3 */ outputs.AddNumber("CL", "CL",
            "Lift coefficient CLtot on Sref, same tree as Alpha.\n(Coefficiente di portanza CLtot su Sref, stesso albero di Alpha.)", Access.Tree);
        /* 4 */ outputs.AddNumber("CD", "CD",
            "VSPAERO drag coefficient CDtot = CDo + CDi on Sref, same tree as Alpha; with Airfoil Polars CDo is that of XFOIL. The fuselage CD0 (Parasite CD0) is not included here; the Aero Table includes it.\n(Coefficiente di resistenza di VSPAERO CDtot = CDo + CDi su Sref, stesso albero di Alpha; con Airfoil Polars il CDo e quello di XFOIL. Il CD0 della fusoliera, Parasite CD0, qui non c'e; la Aero Table lo comprende.)", Access.Tree);
        /* 5 */ outputs.AddNumber("Cm", "Cm",
            "Pitching moment coefficient CMytot about the CG (moment reference), on Sref and cref, positive nose up; same tree as Alpha.\n(Coefficiente di momento di beccheggio CMytot attorno al baricentro, su Sref e cref, positivo cabrante; stesso albero di Alpha.)", Access.Tree);
        /* 6 */ outputs.AddNumber("Sref", "Sref", "Reference area in m2: area of the first surface.\n(Superficie di riferimento in m2: quella della prima superficie.)");
        /* 7 */ outputs.AddNumber("bref", "bref", "Reference span in m: span of the first surface.\n(Apertura di riferimento in m: quella della prima superficie.)");
        /* 8 */ outputs.AddNumber("cref", "cref", "Reference chord in m: S/b of the first surface (not the MAC).\n(Corda di riferimento in m: S/b della prima superficie, non la MAC.)");
        /* 9 */ outputs.AddNumber("Neutral Point X", "Xnp",
            "Neutral point X_np in metres, OpenVSP axes (X aft, from the model origin), from the VSPAERO .stab; one branch per deflection, one value per alpha. Only with Stability.\n(Punto neutro X_np in metri, terna OpenVSP, X verso coda dall'origine del modello, dal .stab di VSPAERO; un ramo per deflessione, un valore per alfa. Solo con Stability.)", Access.Tree);
        /* 10 */ outputs.AddNumber("Static Margin", "SM",
            "Static margin SM = (X_np - X_cg) / cref, fraction of cref, from the VSPAERO .stab; same tree as Neutral Point X. Only with Stability.\n(Margine statico SM = (X_np - X_cg) / cref, in frazione di cref, dal .stab di VSPAERO; stesso albero di Neutral Point X. Solo con Stability.)", Access.Tree);
        /* 11 */ outputs.AddText("Log", "Log",
            "Files written and what OpenVSP / VSPAERO printed.\n(File scritti e cosa hanno stampato OpenVSP e VSPAERO.)", Access.Twig);
        /* 12 */ outputs.AddText("Summary", "Sum",
            "Short summary: references, flight condition, per deflection CL_alpha, maximum L/D (VSPAERO, and with the fuselage CD0) and -dCm/dCL (static margin from the polar), and which drag is included.\n(Sintesi: riferimenti, condizione di volo, per deflessione CL_alfa, efficienza massima, di VSPAERO e con il CD0 della fusoliera, e -dCm/dCL, margine statico dalla polare, e quale resistenza e compresa.)");
        /* 13 */ outputs.AddNumber("Parasite CD0", "CD0p",
            "Drag coefficient on Sref added to the Aero Table: fuselage parasite drag from OpenVSP ParasiteDrag, minus the friction VSPAERO counts on the part of the surfaces inside the fuselage (see Summary). 0 without a fuselage.\n(Coefficiente di resistenza su Sref aggiunto alla Aero Table: resistenza parassita della fusoliera dall'analisi ParasiteDrag di OpenVSP, meno l'attrito che VSPAERO conta sulla parte delle superfici dentro la fusoliera; vedi Summary. 0 senza fusoliera.)");
        /* 14 */ outputs.AddText("Parasite Components", "CD0c",
            "ParasiteDrag of every component: CD0 on Sref, Swet, reference length, fineness, form factor, Reynolds, Cf; and whether it is added (fuselage) or already in the VSPAERO CDo (lifting surfaces).\n(ParasiteDrag di ogni componente: CD0 su Sref, Swet, lunghezza di riferimento, snellezza, fattore di forma, Reynolds, Cf; e se si aggiunge, la fusoliera, o se e gia nel CDo di VSPAERO, le superfici portanti.)", Access.Twig);
    }

    #endregion

    #region Polare del velivolo: dagli ingressi alle uscite

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura di superfici, condizione di volo e sweep

        if (!accesso.GetIPears(0, out IPear[] datiSuperfici)) return;
        List<DefinizioneAla> superfici = [];
        foreach (IPear dato in datiSuperfici)
        {
            if (!AlaConProfili.Prova(dato?.Item, out AlaConProfili superficie))
            {
                diagnostica.Errore("Surfaces", "Un elemento non e una definizione di superficie: collega Wing Definition, Horizontal Tail o Vertical Tail.");
                return;
            }
            superfici.Add(superficie.Definizione);
        }

        if (!accesso.GetItem(1, out object datoCondizione)) return;
        if (datoCondizione is not CondizioneVolo condizione)
        {
            diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame (con Vinf).");
            return;
        }

        accesso.GetItem(2, out Angle alfaIniziale);
        accesso.GetItem(3, out Angle alfaFinale);
        accesso.GetItem(4, out int numeroAlfa);
        double[] deflessioni = [.. LeggiLista<Angle>(accesso, 5).Select(angolo => angolo.Degrees)];
        string? gruppo = accesso.GetItem(6, out string testoGruppo) && !string.IsNullOrWhiteSpace(testoGruppo) ? testoGruppo.Trim() : null;
        accesso.GetItem(7, out bool stabilita);
        accesso.GetItem(8, out string cartellaOpenVsp);
        if (!accesso.GetItem(9, out string cartellaLavoro) || string.IsNullOrWhiteSpace(cartellaLavoro))
            cartellaLavoro = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", "VSPAERO");
        accesso.GetItem(10, out bool esegui);

        DefinizioneFusoliera? fusoliera = null;
        if (accesso.GetItem(11, out object datoFusoliera) && datoFusoliera is not null)
        {
            fusoliera = datoFusoliera as DefinizioneFusoliera;
            if (fusoliera is null)
            {
                diagnostica.Errore("Fuselage", "Collega l'uscita Fuselage del componente Fuselage.");
                return;
            }
        }

        #endregion

        #region Script e calcolo (o ultimo calcolo, se nulla e cambiato)

        ScriptPolareVspAero script;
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
        string chiave = string.Join("\n", cartellaOpenVsp, EsecutoreVspScript.ImprontaProgrammi(cartellaOpenVsp), EsecutoreVspScript.ImprontaProfili(superfici), script.PercorsoScript, script.Testo);
        string archivio = System.IO.Path.ChangeExtension(script.PercorsoScript, ".saved.txt");
        if (!_calcoli.Conosce(chiave) && ArchivioCalcolo.Leggi(archivio, chiave) is string uscitaSalvata
            && LeggiUscita(script, new EsitoVspScript(true, 0, uscitaSalvata)) is { Polare: not null } salvato)
            _calcoli.Ricorda(chiave, salvato);

        (StatoCalcolo stato, CasoCalcolato? caso) = _calcoli.Chiedi(chiave, esegui, arresto => Calcola(script, cartellaOpenVsp, archivio, chiave,
            Math.Max(1, deflessioni.Distinct().Count()), numeroAlfa, fusoliera is not null, arresto), annullamento);

        if (caso is null)
        {
            diagnostica.Avviso("Run", stato == StatoCalcolo.Fermato
                ? "Calcolo VSPAERO fermato: Run e stato spento."
                : "Superfici, condizione o sweep cambiati: attiva Run per calcolare la polare con VSPAERO.");
            return;
        }

        if (caso.Polare is not PolareVspAero polare)
        {
            /* Il diario resta visibile anche quando il calcolo non riesce. */
            accesso.SetTwig(11, caso.Diario, null, null);
            diagnostica.Errore("VSPAERO", caso.Errore ?? "Calcolo non riuscito: vedi Log.");
            return;
        }

        #endregion

        #region Resistenza di profilo di XFOIL

        string sintesiProfili = string.Empty;
        bool conXfoil = false;
        if (IngressoPolariProfili.Leggi(accesso, 12, diagnostica) is { } polariProfili)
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

        #region Tabella aerodinamica, curve, stabilita e sintesi in uscita

        /* Resistenza dei componenti che VSPAERO non vede: la fusoliera, da ParasiteDrag. */
        double cd0Corpi = polare.CD0Aggiunto;
        if (fusoliera is not null)
        {
            if (polare.Parassita is not ResistenzaParassitaVsp parassita || parassita.Voci.All(voce => voce.SuperficiePortante))
                diagnostica.Avviso("Parasite CD0", "OpenVSP non ha dato la resistenza parassita della fusoliera: la Aero Table non la contiene. Vedi il diario.");
            else if (parassita.SoleSuperfici is null)
                diagnostica.Avviso("Parasite CD0", "Manca il calcolo delle superfici senza fusoliera (righe AIRCODE;PARASITE_ALONE): l'attrito delle parti dentro la fusoliera resta contato. Vedi il diario.");
        }
        if (polare.Parassita is { RigheScartate: > 0 } incompleta)
            diagnostica.Avviso("Parasite CD0", $"{incompleta.RigheScartate} componenti con valori non numerici in ParasiteDrag: la loro resistenza manca. Vedi il diario.");

        IReadOnlyList<string> problemiTabella = polare.ValidaTabella();
        if (problemiTabella.Count == 0)
            accesso.SetItem(0, polare.Tabella(cd0Corpi, "VSPAERO" + (conXfoil ? " + XFOIL (profile drag)" : "") + (cd0Corpi != 0.0 ? " + ParasiteDrag (fuselage CD0)" : "")));
        else
            diagnostica.Avviso("Aero Table", "Tabella non costruita: " + string.Join(" ", problemiTabella) + " Servono almeno due Elevator Deflections.");

        accesso.SetItem(1, polare);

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

        if (stabilita)
        {
            PuntoDerivateVspAero[][] punti = [.. valoriDeflessione.Select(deflessione => polare.Derivate
                .Where(punto => Math.Abs(punto.DeflessioneGradi - deflessione) < 1e-9).OrderBy(punto => punto.IncidenzaGradi).ToArray())];
            accesso.SetTree(9, Garden.TreeFromArrays(punti.Select(serie => serie.Select(punto => punto.PuntoNeutroX ?? double.NaN).ToArray()).ToArray(), null, null));
            accesso.SetTree(10, Garden.TreeFromArrays(punti.Select(serie => serie.Select(punto => punto.MargineStatico ?? double.NaN).ToArray()).ToArray(), null, null));
            if (punti.Any(serie => serie.Length == 0 || serie.Any(punto => punto.PuntoNeutroX is null || punto.MargineStatico is null)))
                diagnostica.Avviso("Stability", "VSPAERO non ha restituito X_np e SM in tutti i punti: vedi il diario (righe AIRCODE;DERIV).");
        }

        accesso.SetTwig(11, caso.Diario, null, null);
        accesso.SetItem(12, Sintesi(polare, condizione, curve, cd0Corpi, conXfoil) + sintesiProfili);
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
    private static CasoCalcolato Calcola(ScriptPolareVspAero script, string cartellaOpenVsp, string archivio, string chiave,
        int numeroDeflessioni, int numeroIncidenze, bool conFusoliera, CancellationToken arresto)
    {
        /* Una polare con le derivate fa decine di casi VSPAERO: un'ora come limite. */
        EsitoVspScript esito = EsecutoreVspScript.EseguiPolare(cartellaOpenVsp, script, 3600, arresto);
        CasoCalcolato caso = LeggiUscita(script, esito);
        if (caso.Polare is PolareVspAero polare && polare.Completa(numeroDeflessioni, numeroIncidenze, conFusoliera))
            ArchivioCalcolo.Salva(archivio, chiave, esito.Uscita);
        return caso;
    }

    /// <summary>Legge la polare dal testo stampato da OpenVSP, appena calcolato o salvato.</summary>
    private static CasoCalcolato LeggiUscita(ScriptPolareVspAero script, EsitoVspScript esito)
    {
        List<string> diario = [.. (script.Parti.Count > 0 ? script.Parti : [script]).SelectMany(parte => new[] { $"Script: {parte.PercorsoScript}", $"Model: {parte.PercorsoVsp3}" })];
        diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        IReadOnlyList<string> problemi = [];
        PolareVspAero? polare = esito.Riuscita ? PolareVspAero.Leggi(esito.Uscita, out problemi) : null;
        string? errore = polare is not null ? null
            : esito.Riuscita ? string.Join(" ", problemi)
            : $"vspscript non e riuscito (codice {esito.CodiceUscita}): {diario.LastOrDefault()}";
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
    /// aggiunto alla tabella, vero se il CDo delle superfici e quello di XFOIL.
    /// Output: righe di testo. Per ogni deflessione: CL_alfa [1/grado] e -dCm/dCL dalla retta dei
    /// minimi quadrati sui punti della curva (per un velivolo lineare -dCm/dCL = (X_np - X_cg)/cref,
    /// il margine statico), efficienza massima CL/CD fra i punti (di VSPAERO e con il CD0 dei corpi)
    /// e la sua incidenza; con Stability, X_np e SM medi di VSPAERO. Poi la resistenza: cosa c'e
    /// nella tabella, ParasiteDrag per componente, e il confronto fra il CDo di VSPAERO e il CD0 che
    /// ParasiteDrag da alle superfici portanti (non sommato).
    /// </remarks>
    private static string Sintesi(PolareVspAero polare, CondizioneVolo condizione, RigaPolareVspAero[][] curve, double cd0Corpi, bool conXfoil)
    {
        string origine = conXfoil ? "XFOIL" : "VSPAERO";
        System.Text.StringBuilder testo = new();
        RiferimentiVspAero riferimenti = polare.Riferimenti;
        CorrenteAsintotica corrente = condizione.Corrente;

        testo.AppendLine("VSPAERO POLAR / POLARE (VLM, thin surfaces / superfici sottili)");
        testo.AppendLine($"  Sref {riferimenti.Sref:F3} m2   bref {riferimenti.Bref:F3} m   cref {riferimenti.Cref:F4} m (S/b)");
        testo.AppendLine($"  Moment ref. / polo (CG): ({riferimenti.Polo.X:F3}, {riferimenti.Polo.Y:F3}, {riferimenti.Polo.Z:F3}) m, VSP axes");
        testo.AppendLine($"  Vinf {corrente.Vinf:F2} m/s   Rho {corrente.Rho:F5} kg/m3   Mach {corrente.Mach:F4}   Re(cref) {corrente.Reynolds(riferimenti.Cref):0}"
                         + (corrente.Quota is double quota ? $"   ISA h {quota:0} m" : "   (sea level a, mu / a, mu al livello del mare)"));
        testo.AppendLine();
        testo.AppendLine("  de [deg]  CL_alpha [1/deg]  -dCm/dCL   (L/D)max  at alpha   +CD0 fus" + (polare.Derivate.Count > 0 ? "   X_np [m]   SM" : ""));

        foreach (RigaPolareVspAero[] curva in curve)
        {
            if (curva.Length == 0) continue;
            double deflessione = curva[0].DeflessioneGradi;
            double pendenzaCL = curva.Length > 1 ? Pendenza(curva.Select(rigaPolare => rigaPolare.IncidenzaGradi), curva.Select(rigaPolare => rigaPolare.CL)) : double.NaN;
            double pendenzaCm = curva.Length > 1 ? Pendenza(curva.Select(rigaPolare => rigaPolare.CL), curva.Select(rigaPolare => rigaPolare.CMy)) : double.NaN;
            RigaPolareVspAero migliore = curva.Where(rigaPolare => rigaPolare.CD > 0).MaxBy(rigaPolare => rigaPolare.CL / rigaPolare.CD) ?? curva[0];
            double efficienzaConCorpi = curva.Where(rigaPolare => rigaPolare.CD + cd0Corpi > 0).Select(rigaPolare => rigaPolare.CL / (rigaPolare.CD + cd0Corpi)).DefaultIfEmpty(double.NaN).Max();

            string riga = $"  {deflessione,7:0.##}   {pendenzaCL,12:F5}     {-pendenzaCm,8:F4}   {migliore.CL / migliore.CD,8:F2}  {migliore.IncidenzaGradi,6:0.##}   {efficienzaConCorpi,8:F2}";
            PuntoDerivateVspAero[] punti = [.. polare.Derivate.Where(punto => Math.Abs(punto.DeflessioneGradi - deflessione) < 1e-9 && punto.PuntoNeutroX is not null && punto.MargineStatico is not null)];
            if (punti.Length > 0)
                riga += $"   {punti.Average(punto => punto.PuntoNeutroX!.Value),8:F4}   {punti.Average(punto => punto.MargineStatico!.Value),6:F4}";
            testo.AppendLine(riga);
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
            testo.AppendLine($"    {(voce.SuperficiePortante ? "not added" : "ADDED    ")}  {voce.Nome}: CD0 {voce.CD:F6}, Swet {voce.SuperficieBagnata:F3} m2, f = CD0 Sref {voce.CD * parassita.Sref:F4} m2");
        double cdoMinimo = polare.Righe.Min(rigaPolare => rigaPolare.CDo);
        testo.AppendLine($"  Lifting surfaces / superfici portanti: {origine} CDo min {cdoMinimo:F6} vs ParasiteDrag {parassita.CDSuperficiPortanti:F6} (comparison only / solo confronto)");
        testo.Append(parassita.CDCorpi > 0.0
            ? "  Fuselage: drag only; its lift and pitching moment are NOT in CL, Cm (not supported as a VSPAERO thick body) / fusoliera: solo resistenza, portanza e momento NON in CL, Cm"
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
