using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Xfoil;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Ali;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using AirCoDe.Aeronautica.Riferimenti;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Trova l'assetto e i comandi in equilibrio per il volo impostato sul canvas e, a richiesta, li scrive negli slider.
/// </summary>
/// <remarks>
/// Input: superfici (la prima e l'ala), condizione di volo (corrente, baricentro, derapata), terna terra (rollio), massa, strisce,
/// cartelle, Apply, nomi degli slider.
/// Rollio e derapata non si danno una seconda volta: sono quelli di Earth Frame e Wind Frame, e decidono il volo come in tutta la
/// definizione. Derapata diversa da zero: scivolata rettilinea, e il rollio lo trova l'equilibrio. Derapata nulla e rollio: virata
/// coordinata. Tutti e due nulli: planata diritta.
/// Output: nomi e valori degli slider, sintesi dell'equilibrio, diario.
/// Il procedimento e in <see cref="SolutoreAssetto"/>; VSPAERO da le derivate, comprese quelle rispetto ai comandi. Ogni calcolo della
/// ricerca resta su disco (<see cref="ArchivioCalcolo"/>): riaprendo il file si rilegge. Le deflessioni
/// scritte nelle superfici collegate non contano: il risultato non cambia quando si muovono gli slider.
/// Apply scrive negli slider per nome (<see cref="ScritturaSlider"/>), senza fili: un filo chiuderebbe un anello. Dopo, le piccole
/// modifiche si fanno sugli slider; VSPAERO Span Load mostra quanto ci si allontana dall'equilibrio.
/// </remarks>
[IoId("5d0f3b9a-71c4-4e2e-a6b8-94c2e1d7f035")]
public sealed class FlightAttitudes_Component : ComponenteAirCoDe
{
    #region Calcoli di VSPAERO in secondo piano

    /// <summary>Radice dei file nella cartella di lavoro, diversa da quella di Span Load e Polar.</summary>
    private const string NomeFile = "AirCoDe_Attitude";

    /// <summary>Un assetto cercato: il risultato o il motivo per cui manca, il diario e come e andata con le polari di XFOIL nell'ultimo calcolo.</summary>
    private sealed record CasoCalcolato(AssettoTrovato? Trovato, string? Errore, string[] Diario, RapportoResistenza? Resistenza, bool ContattoGrande = false);

    /// <summary>Calcoli in secondo piano e memoria degli assetti gia trovati.</summary>
    private readonly GestoreCalcoli<CasoCalcolato> _calcoli = new(caso => caso.Trovato is not null);

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _calcoli.ApriGiro(gettone, iterazioni);

    /// <inheritdoc />
    protected override void ChiudiGiro(CancellationToken gettone) => _calcoli.ChiudiGiro(gettone);

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcoli.Ferma();

    #endregion

    #region Nome, descrizione e icona del componente

    public FlightAttitudes_Component()
        : base("Flight Attitudes",
            "Finds the attitude and the control deflections that keep the aircraft in steady flight (glide, coordinated turn, sideslip) with VSPAERO, and writes them into the sliders of the canvas, without wires.\n(Trova con VSPAERO l'assetto e le deflessioni dei comandi che tengono il velivolo in volo stazionario, planata, virata coordinata o scivolata, e li scrive negli slider del canvas, senza fili.)",
            "Analysis") { }

    public FlightAttitudes_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "assetti-volo.png";

    /// <inheritdoc />
    internal override bool Analisi => true;

    /// <summary>Ingresso Air Motion: con una raffica dice qual era il volo di prima.</summary>
    private const int IngressoAria = 11;

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(1, Voci.CondizioneVolo), new(9, Voci.Fusoliera), new(10, Voci.TernaTerra), new(IngressoAria, Voci.MotoAria)];

    /// <inheritdoc />
    internal override IReadOnlyList<string> IngressiTolti => ["Run", "Attitude", "Bank", "Sideslip", "Speed"];

    #endregion

    #region Ingressi e uscite del componente

    /// <summary>Nomi degli slider, nell'ordine dei valori: alfa, beta, rollio, beccheggio, alettone, equilibratore, timone.</summary>
    private static readonly string[] NomiPredefiniti =
        ["Alpha", "Beta", "Earth Frame Roll", "Earth Frame Pitch", "Aileron Deflection", "Elevator Deflection", "Rudder Deflection"];

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Surfaces", "Srf",
            "Lifting surfaces from Wing Definition, Horizontal Tail, Vertical Tail; the FIRST is the wing. They need one Aileron, one Elevator and one Rudder. Their present deflections do not matter.\n(Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail; la PRIMA e l'ala. Servono un Aileron, un Elevator e un Rudder. Le loro deflessioni attuali non contano.)",
            Access.Twig);
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: air density, speed, CG and Beta. Beta not zero asks for a straight sideslip with that Beta; the balance finds the roll. AoA does not matter.\n(Condizione di volo dal Wind Frame: densita dell'aria, velocita, baricentro e Beta. Beta diversa da zero chiede una scivolata rettilinea con quella derapata; il rollio lo trova l'equilibrio. AoA non conta.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddNumber("Mass", "m", "Aircraft mass in kg.\n(Massa del velivolo in kg.)");
        /* 3 */ inputs.AddInteger("Span Strips", "N",
            "VSPAERO strips along each half wing: use the same number as VSPAERO Span Load, to find there the same balance.\n(Strisce di VSPAERO lungo ogni semiala: serve lo stesso numero di VSPAERO Span Load, per ritrovare lo stesso equilibrio.)").Set(24);
        /* 4 */ IngressoOpenVsp.Aggiungi(inputs);
        /* 5 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)", Access.Item, Requirement.MayBeMissing);
        /* 6 */ inputs.AddBoolean("Apply", "Apply",
            "Writes the values into the sliders once, when the button is released: use a button. Then fine-tune by hand on the sliders.\n(Scrive i valori negli slider una volta, quando il pulsante si rilascia: serve un pulsante. Poi le piccole modifiche si fanno a mano sugli slider.)").Set(false);
        /* 7 */ inputs.AddText("Slider Names", "Names",
            "Optional: the names of the seven sliders, in the order of Names. What follows a bracket does not count: Alpha = Alpha [deg].\n(Facoltativo: i nomi dei sette slider, nell'ordine di Names. Quello che segue una parentesi non conta: Alpha = Alpha [deg].)",
            Access.Twig, Requirement.MayBeMissing);
        /* 8 */ IngressoPolariProfili.Aggiungi(inputs);
        /* 9 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional: output Fuselage of Fuselage, the same given to VSPAERO Span Load. Its moment changes the elevator and rudder that balance the aircraft.\n(Facoltativa: uscita Fuselage di Fuselage, la stessa data a VSPAERO Span Load. Il suo momento cambia l'equilibratore e il timone che tengono il velivolo in equilibrio.)",
            Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddPlane("Earth Frame", "EF",
            "Output Frame of Earth Frame: its Roll is the bank of the turn to find, when Beta is zero. Roll and Beta both zero = straight glide.\n(Uscita Frame di Earth Frame: il suo Roll e il rollio della virata da trovare, quando Beta e zero. Roll e Beta nulli = planata diritta.)",
            Access.Item, Requirement.MayBeMissing);
        /* 11 */ inputs.AddGeneric("Air Motion", "Air",
            "Optional: output Air Motion of Earth Frame, found without a wire. With Gust on, the attitude is that of the flight before the gust, and Apply waits for Gust off.\n(Facoltativa: uscita Air Motion di Earth Frame, trovata senza filo. Con Gust acceso l'assetto e quello del volo prima della raffica, e Apply aspetta che Gust sia spento.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Names", "Names", "Names of the sliders.\n(Nomi degli slider.)", Access.Twig);
        /* 1 */ outputs.AddNumber("Values", "Val", "Values found, in the order of Names, in degrees.\n(Valori trovati, nell'ordine di Names, in gradi.)", Access.Twig);
        /* 2 */ outputs.AddText("Summary", "Sum", "The attitude and its balance.\n(L'assetto e il suo equilibrio.)");
        /* 3 */ outputs.AddText("Log", "Log", "Every VSPAERO run of the search.\n(Ogni calcolo di VSPAERO della ricerca.)", Access.Twig);
    }

    #endregion

    #region Ricerca dell'assetto e uscite

    /// <summary>Il pulsante Apply: si rilascia prima che VSPAERO finisca, e il comando aspetta il risultato.</summary>
    private readonly ComandoPulsante _pulsante = new();

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        accesso.GetItem(6, out bool applica);
        bool scrivi = _pulsante.DaEseguire(applica);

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
        if (superfici.Count == 0) return;

        if (LeggiCondizione(accesso, 1, diagnostica) is not { } condizione) return;
        MotoAria? aria = LeggiMotoAria(accesso, IngressoAria);
        condizione = aria?.SenzaRaffica(condizione) ?? condizione;
        if (!accesso.GetItem(2, out double massa)) return;
        accesso.GetItem(3, out int strisce);
        if (IngressoOpenVsp.Leggi(accesso, 4, diagnostica) is not { } cartellaOpenVsp)
        {
            /* Il clic su Apply e consumato: corretta la cartella, gli slider non si scrivono senza un altro clic. */
            _pulsante.Fatto();
            return;
        }
        string cartellaLavoro = LeggiCartellaLavoro(accesso, 5, "VSPAERO");
        string[] nomi = LeggiLista<string>(accesso, 7) is { Length: > 0 } nomiDati ? nomiDati : NomiPredefiniti;
        /* Prima della 2.0.87 c'era un ottavo nome, la velocita: un elenco salvato allora vale ancora. */
        if (nomi.Length == NomiPredefiniti.Length + 1)
            nomi = nomi[..^1];
        if (nomi.Length != NomiPredefiniti.Length)
        {
            diagnostica.Errore("Slider Names", $"Servono {NomiPredefiniti.Length} nomi, in questo ordine: {string.Join(", ", NomiPredefiniti)}.");
            return;
        }

        string? Comando(TipoSuperficieMobile cercato) => superfici.SelectMany(superficie => superficie.Mobili).FirstOrDefault(mobile => mobile.Tipo == cercato)?.Nome;
        if (Comando(TipoSuperficieMobile.Aileron) is not string alettone || Comando(TipoSuperficieMobile.Elevator) is not string equilibratore || Comando(TipoSuperficieMobile.Rudder) is not string timone)
        {
            string[] mancanti = [.. new[] { (TipoSuperficieMobile.Aileron, "Wing Definition"), (TipoSuperficieMobile.Elevator, "Horizontal Tail"), (TipoSuperficieMobile.Rudder, "Vertical Tail") }
                .Where(voce => Comando(voce.Item1) is null)
                .Select(voce => $"Manca {voce.Item1}: collega Control Surface (Type = {voce.Item1}) a Control Surfaces di {voce.Item2}, e {voce.Item2} a Surfaces.")];
            diagnostica.Errore("Surfaces", string.Join(" ", mancanti) + " Senza deriva o alettoni la planata diritta la trova gia Glide Trim.");
            return;
        }

        /* Le stesse polari di VSPAERO Span Load, per ritrovare lo stesso equilibrio: la resistenza decide la discesa. */
        PolariProfili? polari = IngressoPolariProfili.Leggi(accesso, 8, diagnostica);

        if (!LeggiFacoltativo(accesso, 9, "Fuselage", "Fuselage del componente Fuselage", diagnostica, out DefinizioneFusoliera? fusoliera)) return;
        MomentoFusoliera? momentoFusoliera = fusoliera is null ? null : MomentoFusoliera.Da(fusoliera);

        #endregion

        #region Ricerca con VSPAERO (o assetto gia trovato)

        /* La stessa regola di VSPAERO Span Load e della traiettoria: con derapata il volo e rettilineo, senza il rollio fa la virata. */
        double velocita = condizione.Corrente.Vinf, derapataGradi = condizione.DerapataGradi, rollioGradi = 0.0;
        if (Math.Abs(derapataGradi) < Traiettoria.DerapataNullaGradi)
        {
            derapataGradi = 0.0;
            if (!LeggiOAscolta(accesso, 10, diagnostica, out object datoTerra) || datoTerra is not Plane { IsValid: true } pianoTerra)
            {
                diagnostica.Errore("Earth Frame", "Manca Earth Frame: il suo Roll dice se cercare una virata o una planata diritta.");
                return;
            }
            Aeronautica.Geometria.Vettore3D giu = TerneVelivolo.DaRhinoACorpo(pianoTerra.ZAxis.AlDominio());
            /* Arrotondato: il beccheggio cambia le ultime cifre, e l'assetto gia trovato non si riconoscerebbe piu. */
            rollioGradi = Math.Round(Math.Atan2(giu.Y, giu.Z) * 180.0 / Math.PI, 3);
            if (Math.Abs(rollioGradi) < VirataStazionaria.RollioMinimoGradi)
                rollioGradi = 0.0;
        }
        AssettoVolo chiesto = new(velocita, 0.0, Math.Round(derapataGradi, 3), rollioGradi);
        VelivoloDaEquilibrare velivolo = new(RiferimentiVspAero.Da(superfici[0], condizione.PoloMomenti), condizione.Corrente with { Vinf = velocita }, massa, alettone, equilibratore, timone, InerziaVelivolo.Stima(massa, superfici));

        string modello = System.IO.Path.Combine(cartellaLavoro, NomeFile + ".vsp3");
        CondizioneVolo Condizione(AssettoVolo assetto) => new(assetto.IncidenzaGradi, assetto.DerapataGradi, velivolo.Corrente, condizione.PoloMomenti);
        ScriptVspAero Script(AssettoVolo assetto)
        {
            IReadOnlyList<DefinizioneAla> comandate = SolutoreAssetto.ConComandi(superfici, velivolo, assetto);
            return ScrittoreScriptVspAero.ScriviCalcoli(comandate[0], Condizione(assetto),
                modello, Math.Max(strisce, 2), calcolaDerivate: true, altreSuperfici: [.. comandate.Skip(1)], senzaRotazioni: true);
        }

        /* La chiave e lo script del primo calcolo, con i comandi a zero: geometria, corrente, baricentro. */
        string chiave, impronta = EsecutoreVspScript.Impronta(cartellaOpenVsp, superfici);
        try
        {
            chiave = string.Join("\n", polari?.Impronta, impronta, massa.ToString("R", CultureInfo.InvariantCulture), chiesto, momentoFusoliera, Script(chiesto).Testo);
        }
        catch (ArgumentException eccezione)
        {
            diagnostica.Errore("Surfaces", eccezione.Message);
            return;
        }

        CasoCalcolato caso = _calcoli.Chiedi(chiave, arresto =>
        {
            List<string> diario = [$"Model: {modello}"];
            RapportoResistenza? rapporto = null;
            bool contattoGrande = false;
            int numero = 0;
            (AssettoTrovato? trovato, string? errore) = SolutoreAssetto.Cerca(chiesto, velivolo, assetto =>
            {
                /* Ogni calcolo si salva: riaprendo il file la ricerca rifa gli stessi passi e li ritrova tutti, anche se l'equilibrio non c'e. */
                ScriptVspAero script = Script(assetto);
                EsitoVspScript esito = ArchivioCalcolo.RiprendiOEsegui(System.IO.Path.ChangeExtension(modello, $".{++numero}.saved.txt"), string.Join("\n", impronta, script.Testo),
                    calcolato => LettoreUscitaVspAero.Leggi(calcolato.Uscita) is not null && DerivateStabilitaVspAero.Leggi(calcolato.Uscita) is { } lette
                        && SolutoreAssetto.Mancanti(lette, velivolo, rettilineo: chiesto.DerapataGradi != 0.0).Length == 0,
                    () => EsecutoreVspScript.EseguiParti(cartellaOpenVsp, script, 600, arresto));
                diario.Add($"VSPAERO: {Riga(assetto)}{(esito.Riletto ? " (stored result / risultato salvato)" : "")}");
                if (esito.Riuscita)
                {
                    RisultatoCaricoApertura? letto = LettoreUscitaVspAero.Leggi(esito.Uscita);
                    /* Senza il picco locale dove deriva e piano di coda si toccano, come in VSPAERO Span Load. */
                    CaricoSenzaContatto? contatto = ContattoSuperfici.Applica(letto, superfici, velivolo.Riferimenti.Polo, assetto.IncidenzaGradi);
                    letto = contatto?.Carico ?? letto;
                    contattoGrande = contatto?.Grande ?? false;
                    DerivateStabilitaVspAero? derivate = DerivateStabilitaVspAero.Leggi(esito.Uscita)?.SenzaRumore(velivolo.Riferimenti, assetto.Velocita, assetto.IncidenzaGradi, assetto.DerapataGradi, [alettone, timone], DerivateStabilitaVspAero.VelivoloSimmetrico(superfici)).ConStrisce(letto, velivolo.Riferimenti.Sref, assetto.IncidenzaGradi, assetto.DerapataGradi);
                    if (contatto is not null && derivate is not null)
                        derivate = contatto.Derivate(derivate, velivolo.Riferimenti);
                    if (momentoFusoliera is not null)
                        derivate = derivate?.ConFusoliera(momentoFusoliera, assetto.IncidenzaGradi, assetto.DerapataGradi, velivolo.Riferimenti);
                    if (derivate is null || polari is null)
                        return derivate;
                    /* La resistenza di profilo di XFOIL, come in VSPAERO Span Load. */
                    CaricoConResistenza? corretto = letto is { } carico ? ResistenzaProfilo.Applica(carico, superfici, Condizione(assetto), polari) : null;
                    rapporto = corretto?.Rapporto;
                    return corretto is null ? derivate
                        : derivate.ConVariazione(corretto.DeltaCD(velivolo.Riferimenti), corretto.DeltaCF(velivolo.Riferimenti), corretto.DeltaCM(velivolo.Riferimenti));
                }
                diario.AddRange(esito.Righe.TakeLast(15));
                return null;
            });
            return new CasoCalcolato(trovato, errore, [.. diario], rapporto, contattoGrande);
        }, annullamento);

        accesso.SetTwig(0, nomi, null, null);
        accesso.SetTwig(3, caso.Diario, null, null);
        if (caso.Trovato is not { } soluzione)
        {
            _pulsante.Fatto();
            diagnostica.Errore("Flight Attitudes", caso.Errore ?? "Assetto non trovato: vedi Log.");
            return;
        }

        #endregion

        #region Uscite e scrittura negli slider

        AssettoVolo a = soluzione.Assetto;
        double[] valori = [a.IncidenzaGradi, a.DerapataGradi, a.RollioGradi, a.BeccheggioGradi, a.AlettoneGradi, a.EquilibratoreGradi, a.TimoneGradi];
        accesso.SetTwig(1, valori, null, null);
        if (polari is not null)
            IngressoPolariProfili.Segnala(caso.Resistenza, diagnostica);
        if (caso.ContattoGrande)
            diagnostica.Avviso(CaricoSenzaContatto.TitoloAvviso, CaricoSenzaContatto.TestoAvviso);
        accesso.SetItem(2, Sintesi(Nome(chiesto), soluzione) + (caso.Resistenza is { ConPolare: > 0 } resistenza
            ? "\r\nPROFILE DRAG FROM XFOIL / RESISTENZA DI PROFILO DA XFOIL\r\n" + resistenza.Testo() : ""));
        Label = Etichetta(chiesto);
        foreach ((TipoSuperficieMobile mobile, double gradi) in new[] { (TipoSuperficieMobile.Aileron, a.AlettoneGradi), (TipoSuperficieMobile.Elevator, a.EquilibratoreGradi), (TipoSuperficieMobile.Rudder, a.TimoneGradi) })
            if (superfici.SelectMany(superficie => superficie.Mobili).First(comando => comando.Tipo == mobile) is { DeflessioneMassimaGradi: > 0.0 } comando && Math.Abs(gradi) > comando.DeflessioneMassimaGradi)
                diagnostica.Avviso(chiesto.DerapataGradi != 0.0 ? "Flight Condition" : "Earth Frame", $"{comando.Nome}: per questo assetto servono {gradi:0.0} gradi e la corsa e {comando.DeflessioneMassimaGradi:0}. Il velivolo non puo volare cosi: meno rollio o derapata, o un comando piu grande.");

        if (a.IncidenzaGradi > IncidenzaDiAvviso)
            diagnostica.Avviso("Flight Condition", $"Incidenza {a.IncidenzaGradi:0.#} gradi: vicina o oltre lo stallo, che VSPAERO non vede. Serve piu velocita o meno rollio.");

        if (!scrivi)
            return;
        _pulsante.Fatto();
        /* Alpha e Beta sono adesso quelli della raffica: scrivendoci l'assetto di prima si sposterebbe il vento. */
        if (aria is { Raffica: true, Trascinamento: not null })
        {
            diagnostica.Avviso("Apply", "Nessuno slider cambiato: con Gust acceso Alpha, Beta e Vinf sono quelli della raffica. Spegni Gust in Earth Frame, e ripremi Apply.");
            return;
        }

        if (Document is not { } documento)
            return;
        (var slider, string[] problemi) = ScritturaSlider.Trova(documento, nomi);
        if (problemi.Length > 0)
        {
            diagnostica.Errore("Apply", $"Nessuno slider cambiato: {string.Join("; ", problemi)}. Rinominali, o scrivi i nomi in Slider Names.");
            return;
        }
        var daScrivere = slider.Select((elemento, i) => (elemento!, valori[i])).ToArray();
        /* Gli slider si toccano solo dal thread dell'interfaccia; cambiarli fa ripartire la soluzione da se. */
        RhinoApp.InvokeOnUiThread(new Action(() =>
        {
            string[] righe = ScritturaSlider.Scrivi(documento, daScrivere);
            RhinoApp.WriteLine($"AirCoDe {Nome(chiesto)}: " + (righe.Length == 0 ? "slider gia su questi valori." : string.Join("; ", righe)));
        }));

        #endregion
    }

    /// <summary>Oltre questa incidenza [gradi] si avvisa che lo stallo e vicino.</summary>
    private const double IncidenzaDiAvviso = 10.0;

    #endregion

    #region Testo di sintesi

    /// <summary>Il volo chiesto, dal segno di derapata e rollio.</summary>
    private static string Nome(AssettoVolo chiesto) => chiesto switch
    {
        { DerapataGradi: > 0.0 } => "Right sideslip",
        { DerapataGradi: < 0.0 } => "Left sideslip",
        { RollioGradi: > 0.0 } => "Right turn",
        { RollioGradi: < 0.0 } => "Left turn",
        _ => "Straight glide",
    };

    /// <summary>Il volo chiesto con l'angolo che lo decide; in scivolata si ricorda che il rollio lo trova l'equilibrio.</summary>
    private static string Etichetta(AssettoVolo chiesto) => Nome(chiesto) + (chiesto.DerapataGradi != 0.0
        ? string.Format(CultureInfo.InvariantCulture, ", Beta {0:0.#} deg (roll from the balance)", chiesto.DerapataGradi)
        : chiesto.RollioGradi != 0.0 ? string.Format(CultureInfo.InvariantCulture, ", Roll {0:0.#} deg", chiesto.RollioGradi) : string.Empty);

    /// <summary>Un assetto su una riga, per il diario.</summary>
    private static string Riga(AssettoVolo a) => string.Format(CultureInfo.InvariantCulture,
        "alpha {0:0.00}, beta {1:0.00}, aileron {2:0.00}, elevator {3:0.00}, rudder {4:0.00}", a.IncidenzaGradi, a.DerapataGradi, a.AlettoneGradi, a.EquilibratoreGradi, a.TimoneGradi);

    /// <summary>Assetto, traiettoria, virata e cio che resta di forze e momenti.</summary>
    private static string Sintesi(string volo, AssettoTrovato soluzione)
    {
        AssettoVolo a = soluzione.Assetto;
        CultureInfo formato = CultureInfo.InvariantCulture;
        List<string> righe =
        [
            $"{volo} - STEADY FLIGHT / VOLO STAZIONARIO",
            string.Format(formato, "  V {0:0.0} m/s ({1:0} km/h)   alpha {2:0.00}   beta {3:0.00}   roll / rollio {4:0.00}   pitch / beccheggio {5:0.00} deg", a.Velocita, a.Velocita * 3.6, a.IncidenzaGradi, a.DerapataGradi, a.RollioGradi, a.BeccheggioGradi),
            string.Format(formato, "  aileron / alettone {0:0.00}   elevator / equilibratore {1:0.00}   rudder / timone {2:0.00} deg", a.AlettoneGradi, a.EquilibratoreGradi, a.TimoneGradi),
            string.Format(formato, "  flight path / traiettoria {0:0.00} deg, sink / discesa {1:0.00} m/s (no fuselage drag, as in VSPAERO Span Load / senza la resistenza della fusoliera)", soluzione.Bilancio.RampaGradi, -a.Velocita * Math.Sin(soluzione.Bilancio.RampaGradi * Math.PI / 180.0)),
        ];
        if (soluzione.Condizione is { InVirata: true, Virata: { } virata } condizione)
            righe.Add(string.Format(formato, "  turn / virata: n {0:0.000}, radius / raggio {1:0} m, 360 deg in {2:0.0} s", virata.FattoreCarico(condizione.VelocitaCorpo),
                Math.Abs(virata.Raggio(virata.VelocitaOrizzontale(condizione.VelocitaCorpo))), virata.Periodo));
        righe.Add(string.Format(formato, "  left over / resto: forces / forze ({0:0.0}, {1:0.0}, {2:0.0}) N wind axes / assi vento, moments / momenti ({3:0.0}, {4:0.0}, {5:0.0}) N m",
            soluzione.Bilancio.Residuo.X, soluzione.Bilancio.Residuo.Y, soluzione.Bilancio.Residuo.Z, soluzione.Momento.X, soluzione.Momento.Y, soluzione.Momento.Z));
        if (soluzione.Mediato)
            righe.Add(string.Format(formato, "  mean of the last runs, all within {0:0.00} deg of it: numerical noise of VSPAERO / media degli ultimi calcoli, tutti entro {0:0.00} gradi dalla media: rumore numerico di VSPAERO", soluzione.Correzione));
        righe.Add($"  VSPAERO runs / calcoli: {soluzione.Calcoli}. The sliders round the values: a few N and N m remain. / Gli slider arrotondano: restano pochi N e N m.");
        return string.Join("\r\n", righe);
    }

    #endregion
}
