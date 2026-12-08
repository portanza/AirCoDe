using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Geometria.Aerodinamica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Calcola con VSPAERO il carico in apertura dell'ala e lo disegna sopra l'ala in Rhino.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala (Wing Definition), alfa, Mach, cartella di OpenVSP, cartella
/// di lavoro, scala del disegno, strisce per semiala, Run.
/// Output: vettori del carico, curva della distribuzione, nastro colorato, ellisse di confronto, CL (di
/// VSPAERO e integrato), dati per striscia, diario.
/// Funzionamento: scrive lo script (<see cref="ScrittoreScriptVspAero"/>), lo esegue con
/// vspscript.exe (<see cref="EsecutoreVspScript"/>) senza aprire finestre, legge le righe di
/// risultato stampate (<see cref="LettoreUscitaVspAero"/>) e disegna
/// (<see cref="GeometriaCaricoApertura"/>). Qui c'e solo il cablaggio.
/// L'ultimo calcolo resta in memoria: se l'ala e le condizioni non cambiano (per esempio
/// cambia solo Scale) VSPAERO non riparte.
/// </remarks>
[IoId("5e8b2a47-93c1-4f0d-a6e2-7b14c9d03f58")]
public sealed class VspAeroSpanLoad_Component : ComponenteAirCoDe
{
    #region Ultimo calcolo

    /* Script dell'ultimo calcolo riuscito e suoi risultati: chiave e valore della memoria. */
    private string? _scriptCalcolato;
    private RisultatoCaricoApertura? _risultatoCalcolato;
    private string[] _diarioCalcolo = [];

    #endregion

    public VspAeroSpanLoad_Component()
        : base(
            "VSPAERO Span Load",
            "Runs VSPAERO (vortex lattice) on the wing in the background and draws the spanwise lift distribution on it.\n(Esegue VSPAERO, vortex lattice, sull'ala in sottofondo e disegna sopra l'ala la distribuzione della portanza in apertura.)",
            "VSP")
    {
    }

    public VspAeroSpanLoad_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition.\n(Dati dell'ala da Wing Definition.)");
        /* 1 */ inputs.AddAngle("Alpha", "AoA",
            "Angle of attack of the free stream, positive nose up (VSPAERO AlphaStart).\n(Angolo d'attacco della corrente, positivo cabra.)").Set(Angle.FromDegrees(2.0));
        /* 2 */ inputs.AddNumber("Mach", "M",
            "Free stream Mach number (compressibility correction); about 0.1 for a sailplane.\n(Numero di Mach della corrente, correzione di compressibilita; circa 0.1 per un aliante.)").Set(0.1);
        /* 3 */ inputs.AddText("OpenVSP Folder", "VspDir",
            "Folder of the OpenVSP installation, containing vspscript.exe and vspaero.exe.\n(Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe.)");
        /* 4 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the script, the .vsp3 and the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)",
            Access.Item, Requirement.MayBeMissing);
        /* 5 */ inputs.AddNumber("Scale", "Scl",
            "Drawn length, in metres, of a load cl*c/cref = 1.\n(Lunghezza disegnata, in metri, di un carico cl*c/cref = 1.)").Set(1.0);
        /* 6 */ inputs.AddInteger("Span Strips", "N",
            "Number of VSPAERO strips along each half wing, shared among the segments by span. More strips: smoother load, longer run.\n(Numero di strisce VSPAERO lungo ogni semiala, ripartite fra i tratti secondo l'apertura. Piu strisce: carico piu liscio, calcolo piu lungo.)").Set(24);
        /* 7 */ inputs.AddBoolean("Run", "Run",
            "Run VSPAERO. With a toggle left on, it reruns at every change of wing or flight condition (a few seconds each); with a button, on demand.\n(Esegue VSPAERO. Con un interruttore acceso riparte a ogni modifica dell'ala o delle condizioni, qualche secondo ciascuna; con un pulsante, a richiesta.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        #region Disegno

        /* 0 */ outputs.AddLine("Load Vectors", "Vec",
            "One line per VSPAERO strip, from the section quarter chord upwards, length Scale * cl*c/cref.\n(Una linea per striscia, dal quarto di corda verso l'alto, lunga Scale * cl*c/cref.)", Access.Twig);
        /* 1 */ outputs.AddCurve("Lift Distribution", "Dist",
            "Polyline through the tips of the load vectors.\n(Polilinea per le punte dei vettori del carico.)");
        /* 2 */ outputs.AddMesh("Load Ribbon", "Rib",
            "Ribbon between the quarter chord line and the lift distribution, coloured blue (lowest load) to red (highest).\n(Nastro fra la linea dei fuochi e la distribuzione, colorato dal blu, carico minimo, al rosso, massimo.)");
        /* 3 */ outputs.AddCurve("Elliptic Distribution", "Ell",
            "Elliptic load with the same CL (minimum induced drag), for comparison; empty if the wing is not symmetric.\n(Carico ellittico di pari CL, minima resistenza indotta, per confronto; vuoto se l'ala non e simmetrica.)");

        #endregion

        #region Numeri

        /* 4 */ outputs.AddNumber("CL", "CL",
            "Wing lift coefficient from VSPAERO (CLtot), referred to the wing area.\n(Coefficiente di portanza dell'ala calcolato da VSPAERO, riferito alla superficie alare.)");
        /* 5 */ outputs.AddNumber("CL Integrated", "CLi",
            "CL from summing cl*c over the strips: a consistency check, it should match CL.\n(CL dalla somma di cl*c sulle strisce: controllo di coerenza, deve coincidere con CL.)");
        /* 6 */ outputs.AddNumber("Station Y", "Y",
            "Spanwise position of each strip in metres, OpenVSP axes (positive right wing).\n(Posizione in apertura di ogni striscia in metri, assi OpenVSP, positiva ala destra.)", Access.Twig);
        /* 7 */ outputs.AddNumber("Section cl", "cl",
            "Section lift coefficient of each strip, on the local chord.\n(Coefficiente di portanza di ogni striscia, sulla corda locale.)", Access.Twig);
        /* 8 */ outputs.AddNumber("Section cdi", "cdi",
            "Section induced drag coefficient of each strip, on the local chord.\n(Coefficiente di resistenza indotta di ogni striscia, sulla corda locale.)", Access.Twig);
        /* 9 */ outputs.AddNumber("Span Load", "ccl",
            "cl*c/cref of each strip: the shape of the lift distribution.\n(cl*c/cref di ogni striscia: la forma della distribuzione di portanza.)", Access.Twig);
        /* 10 */ outputs.AddText("Log", "Log",
            "Files written and what OpenVSP / VSPAERO printed.\n(File scritti e cosa hanno stampato OpenVSP e VSPAERO.)", Access.Twig);

        #endregion
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        if (!accesso.GetItem(0, out object dato)) return;
        if (!AlaConProfili.Prova(dato, out AlaConProfili alaConProfili))
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition.");
            return;
        }

        DefinizioneAla ala = alaConProfili.Definizione;
        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Wing Definition", string.Join(" ", problemi));
            return;
        }

        accesso.GetItem(1, out Angle alfa);
        accesso.GetItem(2, out double mach);
        accesso.GetItem(3, out string cartellaOpenVsp);
        if (!accesso.GetItem(4, out string cartellaLavoro) || string.IsNullOrWhiteSpace(cartellaLavoro))
            cartellaLavoro = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", "VSPAERO");
        accesso.GetItem(5, out double scala);
        accesso.GetItem(6, out int strisce);
        accesso.GetItem(7, out bool esegui);

        #endregion

        #region Calcolo (o ultimo calcolo, se nulla e cambiato)

        string percorsoVsp3 = System.IO.Path.Combine(cartellaLavoro, "AirCoDe_VSPAERO.vsp3");
        string script = ScrittoreScriptVspAero.ScriviCaricoApertura(ala, new CondizioniVspAero(alfa.Degrees, mach), percorsoVsp3, Math.Max(strisce, 2));

        if (script != _scriptCalcolato)
        {
            if (!esegui)
            {
                diagnostica.Avviso("Run", "Ala o condizioni cambiate: attiva Run per calcolare con VSPAERO.");
                return;
            }

            if (string.IsNullOrWhiteSpace(cartellaOpenVsp))
            {
                diagnostica.Errore("OpenVSP Folder", "Serve la cartella di installazione di OpenVSP.");
                return;
            }

            if (!Calcola(script, cartellaOpenVsp, cartellaLavoro, diagnostica))
                return;
        }

        RisultatoCaricoApertura risultato = _risultatoCalcolato!;

        #endregion

        #region Disegno e uscite

        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala);
        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(ala);

        DisegnoCaricoApertura disegno = GeometriaCaricoApertura.Costruisci(
            sezioni,
            risultato,
            caratteristiche.CordaMediaAerodinamica,
            caratteristiche.Superficie,
            caratteristiche.Apertura,
            ala.Simmetrica,
            scala);

        /* Controllo: CL dalla somma di cl c sulle strisce, a partire dalla radice. */
        double clIntegrato = CaricoApertura.CoefficienteIntegrato(
            [.. risultato.Stazioni.Select((stazione, i) => (stazione.Y, disegno.CaricoNormalizzato[i] * caratteristiche.CordaMediaAerodinamica))],
            sezioni[0].BordoEntrata.Y,
            caratteristiche.Superficie);

        /* Il disegno e in metri: si porta nelle unita del documento. */
        Transform daMetri = UnitaDocumento.DaMetri();
        Line[] vettori = [.. disegno.Vettori.Select(linea => { linea.Transform(daMetri); return linea; })];
        Curve distribuzione = disegno.Distribuzione.DuplicateCurve();
        distribuzione.Transform(daMetri);
        Curve? ellittica = disegno.Ellittica?.DuplicateCurve();
        ellittica?.Transform(daMetri);

        accesso.SetTwig(0, vettori, null, null);
        accesso.SetItem(1, distribuzione);
        Mesh nastro = disegno.Nastro.DuplicateMesh();
        nastro.Transform(daMetri);
        accesso.SetItem(2, nastro);
        if (ellittica is not null)
            accesso.SetItem(3, ellittica);
        accesso.SetItem(4, risultato.CL);
        accesso.SetItem(5, clIntegrato);
        accesso.SetTwig(6, [.. risultato.Stazioni.Select(stazione => stazione.Y)], null, null);
        accesso.SetTwig(7, [.. risultato.Stazioni.Select(stazione => stazione.Cl)], null, null);
        accesso.SetTwig(8, [.. risultato.Stazioni.Select(stazione => stazione.Cdi)], null, null);
        accesso.SetTwig(9, [.. disegno.CaricoNormalizzato], null, null);
        accesso.SetTwig(10, _diarioCalcolo, null, null);

        if (Math.Abs(clIntegrato - risultato.CL) > 0.02 * Math.Abs(risultato.CL))
            diagnostica.Avviso("CL Integrated", $"CL integrato {clIntegrato:F4} e CL di VSPAERO {risultato.CL:F4} differiscono piu del 2%: controllare.");

        #endregion
    }

    #region Esecuzione di VSPAERO

    /// <summary>
    /// Scrive lo script, lo esegue e conserva il risultato come ultimo calcolo.
    /// </summary>
    /// <remarks>
    /// Input: testo dello script, cartella di OpenVSP, cartella di lavoro, diagnostica.
    /// Output: true se ci sono risultati leggibili; altrimenti false con errore e diario.
    /// </remarks>
    private bool Calcola(string script, string cartellaOpenVsp, string cartellaLavoro, IDiagnostica diagnostica)
    {
        Directory.CreateDirectory(cartellaLavoro);
        string percorsoScript = System.IO.Path.Combine(cartellaLavoro, "AirCoDe_VSPAERO.vspscript");
        File.WriteAllText(percorsoScript, script);

        EsitoVspScript esito = EsecutoreVspScript.Esegui(cartellaOpenVsp, percorsoScript, secondiMassimi: 600);

        List<string> diario = [$"Script: {percorsoScript}"];
        diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        RisultatoCaricoApertura? risultato = esito.Riuscita ? LettoreUscitaVspAero.Leggi(esito.Uscita) : null;
        if (risultato is null)
        {
            /* Il diario resta visibile anche quando il calcolo non riesce. */
            _scriptCalcolato = null;
            _risultatoCalcolato = null;
            _diarioCalcolo = [.. diario];
            diagnostica.Errore("VSPAERO", esito.Riuscita
                ? "VSPAERO non ha restituito CL e carico: vedi il diario nel file dello script e nella cartella di lavoro."
                : $"vspscript terminato con codice {esito.CodiceUscita}: {diario.LastOrDefault()}");
            return false;
        }

        _scriptCalcolato = script;
        _risultatoCalcolato = risultato;
        _diarioCalcolo = [.. diario];
        return true;
    }

    #endregion
}
