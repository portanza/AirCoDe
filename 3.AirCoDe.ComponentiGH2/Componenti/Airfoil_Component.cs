using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Geometria.Profili;
using AirCoDe2.ComponentiGH2.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe2.ComponentiGH2.Componenti;

/// <summary>
/// Importa un profilo aerodinamico da file DAT o AF e lo ricostruisce in geometria Rhino.
/// </summary>
/// <remarks>
/// Input: cartella dei profili e indice del file, parametri della sezione (corda, beccheggio,
/// centro di beccheggio) e parametri della ricostruzione (tagli ai bordi, fair, bulge dei
/// raccordi, modalita di chiusura, tolleranza di scostamento).
/// Output: elenco profili, curve originale e ricostruita, punti sulla curva, corda e punti
/// notevoli, piu il diario della pipeline. Le curve portano con se nome del profilo e corda
/// come metadati. Gli algoritmi stanno in <see cref="RicostruttoreProfilo"/>: qui c'e solo il
/// cablaggio dei parametri.
/// </remarks>
[IoId("e34baf40-9b12-4acc-b820-68850b728c0f")]
public sealed class Airfoil_Component : ComponenteAirCoDe
{
    public Airfoil_Component()
        : base("Airfoil From File", "Costruisce un profilo aerodinamico da un file .dat o .af.", "Draw")
    {
        // La ricostruzione e deterministica e non tocca stato condiviso: le iterazioni
        // possono essere risolte in parallelo da Grasshopper 2.
        Threading = ThreadingState.MultiThreaded;
    }

    public Airfoil_Component(IReader reader) : base(reader)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "profilo.png";

    /// <inheritdoc />
    /// <remarks>
    /// Gli hint UiInteger e UiNumber portano valore predefinito e intervallo dentro al
    /// parametro, cosi il componente si regola dal suo pannello senza cablare slider.
    /// Non sostituiscono la validazione: un filo da monte puo sempre portare valori fuori
    /// scala, e di quelli si occupa <see cref="RicostruttoreProfilo"/>.
    /// </remarks>
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddText("Folder Path", "Folder", "Cartella che contiene i file dei profili.");
        /* 1 */
        inputs.AddInteger("Airfoil Index", "Index", "Indice del file di profilo selezionato.").Set(0);
        /* 2 */
        inputs.AddInteger("Cut Rows", "Cut", "Righe iniziali da ignorare nel file.", new UiInteger(1, 0, 20));
        /* 3 */
        inputs.AddInteger("Points", "Pts", "Punti estratti sulla curva finale.", new UiInteger(70, 8, 400));
        /* 4 */
        inputs.AddInteger("Degree", "Deg", "Grado della curva di profilo ricostruita.", new UiInteger(3, 1, 11));
        /* 5 */
        inputs.AddNumber("Chord Length", "Chord", "Lunghezza della corda del profilo.", new UiNumber(3, 1.0m, 0.001m, 1000m));
        /* 6 */
        inputs.AddAngle("Pitch Angle", "Pitch", "Angolo di beccheggio del profilo.").Set(Angle.Zero);
        /* 7 */
        inputs.AddNumber("Pitch Center", "PCen", "Posizione normalizzata sulla corda usata come centro di rotazione.", new UiNumber(3, 0.25m, 0m, 1m));
        /* 8 */
        inputs.AddEnum("Chiudi Curva", "Close", "Come chiudere il profilo al bordo d'uscita.", ModalitaChiusuraProfilo.Aperta);
        /* 9 */
        inputs.AddInteger("Punti Da Togliere Bordo Entrata", "CutLE", "Punti tolti vicino al bordo d'entrata su ogni ramo. 0 per scelta automatica.", new UiInteger(0, 0, 20));
        /* 10 */
        inputs.AddInteger("Punti Da Togliere Bordo Uscita", "CutTE", "Punti tolti vicino al bordo d'uscita su ogni ramo.", new UiInteger(2, 0, 20));
        /* 11 */
        inputs.AddNumber("Fair Tolerance", "Fair", "Tolleranza del fair in frazione di corda: 0.01 vale un per cento. 0 disattiva il fair.", new UiNumber(4, 0.01m, 0m, 0.1m));
        /* 12 */
        inputs.AddNumber("Bulge Bordo Uscita A", "BgTeA", "Bulge del blend sull'intradosso alla chiusura del bordo d'uscita. 0 per scelta automatica.", new UiNumber(3, 0m, 0m, 2m));
        /* 13 */
        inputs.AddNumber("Bulge Bordo Uscita B", "BgTeB", "Bulge del blend sull'estradosso alla chiusura del bordo d'uscita. 0 per scelta automatica.", new UiNumber(3, 0m, 0m, 2m));
        /* 14 */
        inputs.AddNumber("Bulge Bordo Entrata A", "BgLeA", "Bulge del raccordo sull'estradosso al bordo d'entrata. 0 per scelta automatica.", new UiNumber(3, 0m, 0m, 2m));
        /* 15 */
        inputs.AddNumber("Bulge Bordo Entrata B", "BgLeB", "Bulge del raccordo sull'intradosso al bordo d'entrata. 0 per scelta automatica.", new UiNumber(3, 0m, 0m, 2m));
        /* 16 */
        inputs.AddNumber("Tolleranza Ricostruzione", "RTol", "Scostamento massimo dalla curva originale, in frazione di corda. 0 disattiva il controllo.", new UiNumber(4, 0.005m, 0m, 0.1m));
        /* 17 */
        inputs.AddInteger("Punti Controllo Ricostruzione", "RCP", "Punti di controllo per ricostruire ogni ramo.", new UiInteger(30, 4, 120));
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0  */ outputs.AddText("Airfoils List", "List", "Profili disponibili nella cartella.", Access.Twig);
        /* 1  */ outputs.AddText("Selected Airfoil", "Name", "Nome del profilo selezionato.");
        /* 2  */ outputs.AddText("Original Points Text", "Txt", "Righe di coordinate lette dal file.", Access.Twig);
        /* 3  */ outputs.AddPoint("Original Points", "OPts", "Punti originali dopo le trasformazioni di sezione.", Access.Twig);
        /* 4  */ outputs.AddCurve("Original Airfoil Curve", "OCrv", "Curva che interpola i punti importati.");
        /* 5  */ outputs.AddCurve("Rebuild Airfoil Curve", "RCrv", "Curva di profilo ricostruita e vincolata ai bordi.");
        /* 6  */ outputs.AddPoint("Rebuild Curve Points", "RPts", "Punti che giacciono sulla curva ricostruita.", Access.Twig);
        /* 7  */ outputs.AddCurve("Chord Geometry", "Chord", "Linea di corda dal bordo d'entrata al bordo d'uscita.");
        /* 8  */ outputs.AddPoint("Pitch Center", "PCen", "Centro di rotazione del beccheggio sulla corda.");
        /* 9  */ outputs.AddPoint("Quarter-Chord Point", "QC", "Punto al quarto di corda.");
        /* 10 */ outputs.AddNumber("Chord Length", "Len", "Lunghezza della corda.");
        /* 11 */ outputs.AddPoint("Leading Edge", "LE", "Bordo d'entrata vincolato sulla curva ricostruita.");
        /* 12 */ outputs.AddPoint("Trailing Edge", "TE", "Bordo d'uscita vincolato sulla curva ricostruita.");
        /* 13 */ outputs.AddText("Log", "Log", "Descrizione passo per passo della ricostruzione.", Access.Twig);
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string percorsoCartella)) return;
        if (!accesso.GetItem(1, out int indiceProfilo)) return;
        if (!accesso.GetItem(2, out int righeDaTagliare)) return;
        if (!accesso.GetItem(3, out int numeroPuntiRebuild)) return;
        if (!accesso.GetItem(4, out int gradoCurva)) return;
        if (!accesso.GetItem(5, out double lunghezzaCorda)) return;
        if (!accesso.GetItem(6, out Angle angoloBeccheggio)) return;
        if (!accesso.GetItem(7, out double posizioneCentroBeccheggio)) return;

        // Il parametro dichiarato con AddEnum si rilegge direttamente come enum.
        accesso.GetItem(8, out ModalitaChiusuraProfilo chiusura);

        accesso.GetItem(9, out int puntiDaTogliereBordoEntrata);
        accesso.GetItem(10, out int puntiDaTogliereBordoUscita);
        accesso.GetItem(11, out double tolleranzaFair);
        accesso.GetItem(12, out double bulgeBordoUscitaA);
        accesso.GetItem(13, out double bulgeBordoUscitaB);
        accesso.GetItem(14, out double bulgeBordoEntrataA);
        accesso.GetItem(15, out double bulgeBordoEntrataB);
        accesso.GetItem(16, out double tolleranzaRicostruzione);
        accesso.GetItem(17, out int puntiControlloRicostruzione);

        OpzioniProfilo opzioni = new(
            percorsoCartella,
            indiceProfilo,
            righeDaTagliare,
            numeroPuntiRebuild,
            gradoCurva,
            lunghezzaCorda,
            angoloBeccheggio.Radians,
            posizioneCentroBeccheggio,
            chiusura,
            puntiDaTogliereBordoEntrata,
            puntiDaTogliereBordoUscita,
            tolleranzaFair,
            bulgeBordoUscitaA,
            bulgeBordoUscitaB,
            bulgeBordoEntrataA,
            bulgeBordoEntrataB,
            tolleranzaRicostruzione,
            puntiControlloRicostruzione);

        RisultatoProfilo? risultato = RicostruttoreProfilo.Costruisci(
            opzioni,
            diagnostica,
            new AvanzamentoGrasshopper(accesso),
            annullamento);

        if (risultato is null)
            return;

        Label = risultato.Etichetta;

        // Nome del profilo e corda viaggiano insieme alla geometria: a valle si leggono
        // senza doverli ricablare dal componente.
        MetaData identita = DatiAggiuntivi.Da(
            ("profilo", risultato.NomeSelezionato),
            ("corda", risultato.LunghezzaCorda));

        accesso.SetTwig(0, [.. risultato.NomiProfili], null, null);
        accesso.SetItem(1, risultato.NomeSelezionato);
        accesso.SetTwig(2, [.. risultato.TestoPuntiOriginali], null, null);
        accesso.SetTwig(3, [.. risultato.PuntiOriginali], DatiAggiuntivi.Ripeti(risultato.PuntiOriginali.Count, identita), null);
        accesso.SetItem(4, risultato.CurvaOriginale, identita);
        accesso.SetItem(5, risultato.CurvaRicostruita, identita);
        accesso.SetTwig(6, [.. risultato.PuntiRicostruzione], DatiAggiuntivi.Ripeti(risultato.PuntiRicostruzione.Count, identita), null);
        accesso.SetItem(7, risultato.Corda, identita);
        accesso.SetItem(8, risultato.CentroBeccheggio);
        accesso.SetItem(9, risultato.QuartoCorda);
        accesso.SetItem(10, risultato.LunghezzaCorda);
        accesso.SetItem(11, risultato.BordoEntrata);
        accesso.SetItem(12, risultato.BordoUscita);
        accesso.SetTwig(13, [.. risultato.Diario], null, null);
    }
}
