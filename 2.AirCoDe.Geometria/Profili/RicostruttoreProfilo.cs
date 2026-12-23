using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Profili;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Profili;

#region Opzioni e risultato della ricostruzione del profilo

/// <summary>
/// Parametri di ricostruzione di un profilo aerodinamico a partire da un file DAT o AF.
/// </summary>
/// <remarks>
/// Input: cartella dei profili e indice del file, parametri geometrici della sezione
/// (corda, incidenza, centro di incidenza) e parametri della ricostruzione.
/// Output: valore immutabile passato a <see cref="RicostruttoreProfilo.Costruisci"/>.
/// La tolleranza di fit e una frazione della corda, non una lunghezza in unita modello:
/// cosi la forma del profilo non cambia al variare della corda.
/// </remarks>
/// <param name="PuntiTaglioBordoEntrata">Punti tolti vicino al bordo d'entrata su ogni ramo; 0 = scelta automatica.</param>
/// <param name="BulgeBordoEntrataEstradosso">Bulge lato ramo della meta superiore del naso; 0 = scelta automatica.</param>
/// <param name="BulgeBordoEntrataIntradosso">Bulge lato ramo della meta inferiore del naso; 0 = scelta automatica.</param>
/// <param name="PuntiTaglioBordoUscita">Punti interni tolti subito prima del bordo d'uscita su ogni ramo; il punto del bordo d'uscita resta sempre.</param>
/// <param name="TolleranzaFitRami">Scostamento ammesso nel fit di ogni ramo, in frazione di corda.</param>
/// <param name="PuntiEsportazioneDat">Punti campionati sulla curva finale per scrivere un nuovo .dat.</param>
public sealed record OpzioniProfilo(
    string PercorsoCartella,
    int IndiceProfilo,
    double LunghezzaCorda,
    double AngoloIncidenzaRadianti,
    double PosizioneCentroIncidenza,
    int PuntiTaglioBordoEntrata,
    double BulgeBordoEntrataEstradosso,
    double BulgeBordoEntrataIntradosso,
    int PuntiTaglioBordoUscita,
    ModalitaChiusuraProfilo ModalitaChiusura,
    double BulgeBordoUscitaEstradosso,
    double BulgeBordoUscitaIntradosso,
    double TolleranzaFitRami,
    int PuntiEsportazioneDat);

/// <summary>
/// Geometria prodotta dalla ricostruzione di un profilo aerodinamico.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="RicostruttoreProfilo.Costruisci"/>.
/// Output: elenco dei profili disponibili, curve originale e ricostruita, punti notevoli
/// della corda, misure di qualita e diario della pipeline.
/// Gli scostamenti sono in percento di corda (%c): 0.1 vuol dire 1 mm su 1 m di corda.
/// </remarks>
public sealed record RisultatoProfilo(
    IReadOnlyList<string> NomiProfili,
    string NomeSelezionato,
    IReadOnlyList<string> TestoPuntiOriginali,
    IReadOnlyList<Point3d> PuntiOriginali,
    Curve CurvaOriginale,
    Curve CurvaRicostruita,
    IReadOnlyList<Point3d> PuntiEsportazioneDat,
    Curve Corda,
    Point3d CentroIncidenza,
    Point3d QuartoCorda,
    double LunghezzaCorda,
    Point3d BordoEntrata,
    Point3d BordoUscita,
    IReadOnlyList<string> Diario,
    string Etichetta,
    double ScostamentoMassimoPercento,
    double ScostamentoBordoEntrataPercento,
    int Ondulazioni,
    /* Percorso completo del file .dat letto: serve a OpenVSP (ReadFileAirfoil). */
    string PercorsoFile);

#endregion

/// <summary>
/// Importa un profilo aerodinamico da file e ne ricostruisce la geometria Rhino.
/// </summary>
/// <remarks>
/// Input: una <see cref="OpzioniProfilo"/> e un canale di diagnostica.
/// Output: un <see cref="RisultatoProfilo"/>, oppure null se la ricostruzione non riesce.
///
/// La pipeline, dall'alto:
///   1. importazione del file (asse x del file conservato se gia a corda unitaria);
///   2. trasformazione di sezione (corda, incidenza) e separazione dei due rami;
///   3. taglio di k punti al bordo d'entrata e m punti al bordo d'uscita, su ogni ramo;
///   4. fit di ogni ramo: cubica ai minimi quadrati, pochi punti di controllo;
///   5. naso: due mezze Bezier G3 che si incontrano nel LE del file con la curvatura del cerchio del LE;
///   6. chiusura del bordo d'uscita;
///   7. misure: scostamento dai punti del file, al bordo d'entrata, ondulazioni della curvatura.
/// Questa meta della classe contiene validazione e sequenza; gli algoritmi geometrici
/// stanno in RicostruttoreProfilo.Algoritmi.cs.
/// </remarks>
public static partial class RicostruttoreProfilo
{
    #region Limiti e tolleranze della ricostruzione

    /// <summary>Tagli provati al bordo d'entrata quando l'utente sceglie 0 (automatico).</summary>
    private const int TaglioBordoEntrataMassimoAutomatico = 5;

    /// <summary>Tolleranza di fit predefinita: 0.001 di corda (0.1 %c, scelta di Luca), cioe 1 mm su 1 m.</summary>
    public const double TolleranzaFitPredefinita = 1e-3;

    /// <summary>Punti minimi per un ramo: sotto i 4 punti una cubica non ha senso.</summary>
    private const int PuntiMinimiRamo = 4;

    #endregion

    #region Sequenza della ricostruzione, dal file alla curva finale

    /// <summary>
    /// Importa il profilo selezionato e ne ricostruisce curve, punti notevoli e misure.
    /// </summary>
    /// <remarks>
    /// Input: opzioni di ricostruzione e canale di diagnostica su cui finiscono avvisi ed errori.
    /// Output: risultato completo, oppure null se la cartella non e valida, l'indice e fuori
    /// intervallo, il file non e leggibile o le curve prodotte non sono valide.
    /// </remarks>
    public static RisultatoProfilo? Costruisci(
        OpzioniProfilo opzioni,
        IDiagnostica diagnostica,
        IProgress<int>? avanzamento = null,
        CancellationToken annullamento = default)
    {
        // --- 0. Validazione degli ingressi --------------------------------------------
        OpzioniProfilo valide = Normalizza(opzioni, diagnostica);

        if (string.IsNullOrWhiteSpace(valide.PercorsoCartella) || !Directory.Exists(valide.PercorsoCartella))
        {
            diagnostica.Errore("Cartella non valida", $"La cartella dei profili non esiste: {valide.PercorsoCartella}");
            return null;
        }

        if (valide.LunghezzaCorda <= RhinoMath.ZeroTolerance)
        {
            diagnostica.Errore("Corda non valida", "La lunghezza della corda deve essere maggiore di zero.");
            return null;
        }

        string[] percorsiFile = CatalogoProfili.Elenca(valide.PercorsoCartella);

        if (percorsiFile.Length == 0)
        {
            diagnostica.Errore("Nessun profilo", "Nella cartella selezionata non ci sono file .dat o .af.");
            return null;
        }

        if (valide.IndiceProfilo < 0 || valide.IndiceProfilo >= percorsiFile.Length)
        {
            diagnostica.Errore(
                "Indice fuori intervallo",
                $"L'indice {valide.IndiceProfilo} non rientra fra 0 e {percorsiFile.Length - 1}.");
            return null;
        }

        string[] nomiProfili =
        [
            .. percorsiFile.Select(CatalogoProfili.NomeProfilo)
        ];

        string percorsoSelezionato = percorsiFile[valide.IndiceProfilo];
        string nomeSelezionato = nomiProfili[valide.IndiceProfilo];

        List<string> diario = [];
        RegistraLog(diario, $"Profilo selezionato: {nomeSelezionato} (indice {valide.IndiceProfilo} su {percorsiFile.Length} file)");

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(10);

        // --- 1. Importazione -----------------------------------------------------------
        // L'importatore salta da solo le righe di intestazione non numeriche: per questo
        // l'ingresso "righe da tagliare" non serve piu.
        ProfiloAerodinamico profilo;

        try
        {
            profilo = new ImportatoreProfiloAerodinamico().ImportaDaFile(percorsoSelezionato, nomeSelezionato, nomeSelezionato);
        }
        catch (Exception eccezione) when (eccezione is IOException or InvalidDataException or ArgumentException)
        {
            diagnostica.Errore("Importazione non riuscita", eccezione.Message);
            return null;
        }

        RegistraLog(diario,
            $"Punti importati: {profilo.PuntiSorgente.Count} (estradosso {profilo.EstradossoNormalizzato.Count}, intradosso {profilo.IntradossoNormalizzato.Count})");
        RegistraLog(diario, profilo.Metadati.RiferimentoDelFile
            ? "Riferimento: asse x del file conservato come corda (nessuna rotazione)"
            : "Riferimento: profilo ruotato e scalato con LE in (0,0) e TE in (1,0)");

        // --- 2. Sezione e rami ----------------------------------------------------------
        SezioneProfiloAerodinamico sezione = new(
            corda: valide.LunghezzaCorda,
            incidenzaRadianti: valide.AngoloIncidenzaRadianti,
            posizioneCentroSvergolamento: valide.PosizioneCentroIncidenza);

        RegistraLog(diario,
            $"Sezione: corda {FormattaNumero(valide.LunghezzaCorda)}, incidenza {FormattaNumero(RhinoMath.ToDegrees(valide.AngoloIncidenzaRadianti))} gradi, centro incidenza {FormattaNumero(valide.PosizioneCentroIncidenza)}");

        List<Point3d> puntiOriginali = ConvertiPuntiRhino(sezione.TrasformaProfilo(profilo));
        List<PuntoDiControllo> puntiMisura = CostruisciPuntiMisura(profilo, sezione);
        RamiProfilo rami = CostruisciRamiProfilo(profilo, sezione);

        Curve? curvaOriginale = CostruisciCurvaInterpolata(UnisciPuntiRami(rami));
        if (curvaOriginale is null || !curvaOriginale.IsValid)
        {
            diagnostica.Errore("Curva originale non valida", "Non e stato possibile interpolare i punti importati.");
            return null;
        }

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(30);

        // --- 3-5. Taglio, fit dei rami, naso al bordo d'entrata ------------------------------------
        // Taglio e bulge a 0 vogliono dire "scegli tu": la ricerca prova le combinazioni e
        // tiene quella che sta piu vicina ai punti del file nella zona del bordo d'entrata.
        double tolleranzaAssoluta = valide.TolleranzaFitRami * valide.LunghezzaCorda;

        SceltaBordoEntrata? scelta = ScegliBordoEntrata(
            rami,
            valide.PuntiTaglioBordoEntrata,
            valide.BulgeBordoEntrataEstradosso,
            valide.BulgeBordoEntrataIntradosso,
            valide.PuntiTaglioBordoUscita,
            tolleranzaAssoluta,
            puntiMisura,
            valide.LunghezzaCorda,
            annullamento);

        // PARACADUTE (come AirCoDe GH1): se nessun raccordo al naso e accettabile (senza flessi
        // ne cappi), il profilo aperto e la curva che passa per tutti i punti del file.
        bool paracadute = scelta is null;
        if (scelta is null)
        {
            diagnostica.Avviso(
                "Naso non ricostruibile: curva sui punti del file",
                "Nessun raccordo al bordo d'entrata senza flessi o cappi (di solito: pochi punti o un punto sbagliato nel file). E stata usata la curva che passa per tutti i punti del file.");
            scelta = new SceltaBordoEntrata(
                0, null, null,
                MisuraScostamenti(curvaOriginale, puntiMisura, valide.LunghezzaCorda).BordoEntrata,
                curvaOriginale.ToNurbsCurve(), double.NaN, false, []);
        }

        Curve profiloAperto = scelta.ProfiloAperto;
        foreach (string riga in scelta.RigheDiario)
            RegistraLog(diario, riga);

        if (scelta.BulgeManualeScartato)
        {
            // Si dice quali valori manuali erano attivi: anche LE Points Removed > 0 e una scelta
            // manuale, e spesso e proprio il taglio (non i bulge) a dare il naso non valido.
            List<string> manuali = [];
            if (valide.PuntiTaglioBordoEntrata > 0)
                manuali.Add($"LE Points Removed = {valide.PuntiTaglioBordoEntrata}");
            if (valide.BulgeBordoEntrataEstradosso > 0.0)
                manuali.Add($"LE Blend Bulge Upper = {FormattaNumero(valide.BulgeBordoEntrataEstradosso)}");
            if (valide.BulgeBordoEntrataIntradosso > 0.0)
                manuali.Add($"LE Blend Bulge Lower = {FormattaNumero(valide.BulgeBordoEntrataIntradosso)}");

            diagnostica.Avviso(
                "Valori manuali al bordo d'entrata sostituiti",
                $"Con {string.Join(", ", manuali)} il raccordo al naso avrebbe un flesso, un tratto piatto, un picco di curvatura o un cappio: "
                + $"usata la scelta automatica (taglio {scelta.Taglio} punti, bulge automatici). Metti questi ingressi a 0 per la scelta automatica senza avviso.");
        }

        string Origine(bool automatico) => automatico ? "automatico" : "manuale";
        string DescriviMezzo(MezzoNaso mezzo) =>
            $"bulge ramo {FormattaNumero(mezzo.BulgeRamo)}, bulge LE {FormattaNumero(mezzo.BulgeNaso)}, picco di curvatura {FormattaNumero(mezzo.PiccoRelativo)} x quella del LE";
        RegistraLog(diario,
            $"Taglio al bordo d'entrata: {scelta.Taglio} punti per ramo ({Origine(valide.PuntiTaglioBordoEntrata == 0 || scelta.Taglio != valide.PuntiTaglioBordoEntrata)})");

        if (scelta.Superiore is MezzoNaso superiore && scelta.Inferiore is MezzoNaso inferiore)
        {
            RegistraLog(diario,
                $"Naso tondo G3: raggio del bordo d'entrata {FormattaNumero(scelta.RaggioBordoEntrata / valide.LunghezzaCorda)} c");
            RegistraLog(diario, $"  meta estradosso: {DescriviMezzo(superiore)} ({Origine(valide.BulgeBordoEntrataEstradosso == 0.0)})");
            RegistraLog(diario, $"  meta intradosso: {DescriviMezzo(inferiore)} ({Origine(valide.BulgeBordoEntrataIntradosso == 0.0)})");
        }
        else if (paracadute)
        {
            RegistraLog(diario, "Naso: curva sui punti del file (nessun raccordo senza flessi o cappi)");
        }
        else
        {
            RegistraLog(diario,
                $"Raccordo G3 fra i rami: bulge estradosso {FormattaNumero(scelta.BulgeRipiegoEstradosso)} ({Origine(scelta.BulgeManualeScartato || valide.BulgeBordoEntrataEstradosso == 0.0)}), intradosso {FormattaNumero(scelta.BulgeRipiegoIntradosso)} ({Origine(scelta.BulgeManualeScartato || valide.BulgeBordoEntrataIntradosso == 0.0)})");
        }
        RegistraLog(diario, $"Taglio al bordo d'uscita: {valide.PuntiTaglioBordoUscita} punti per ramo");

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(70);

        // --- 6. Chiusura del bordo d'uscita ---------------------------------------------------
        Curve curvaRicostruita = ChiudiBordoUscita(
            profiloAperto,
            valide.ModalitaChiusura,
            valide.BulgeBordoUscitaEstradosso,
            valide.BulgeBordoUscitaIntradosso,
            valide.LunghezzaCorda,
            diario);

        RegistraLog(diario,
            $"Curva finale: {(curvaRicostruita.IsClosed ? "chiusa" : "aperta")}, lunghezza {FormattaNumero(curvaRicostruita.GetLength())}");

        avanzamento?.Report(85);

        // --- 7. Misure e punti notevoli ----------------------------------------------------
        // TE: quello del file trasformato. LE (decisione di Luca, dic 2026): il punto della
        // curva RICOSTRUITA piu lontano dal TE, cosi corda, c, LE e quarto di corda in uscita
        // sono quelli del profilo disegnato e non del file (il raccordo al naso non passa
        // esattamente per il LE del file). Non x minima: con l'incidenza non e piu il LE.
        Point3d bordoEntrataFile = ConvertiPuntoRhino(sezione.TrasformaPunto(profilo.BordoEntrata));
        Point3d bordoUscita = ConvertiPuntoRhino(sezione.TrasformaPunto(profilo.BordoUscita));
        Point3d bordoEntrata = PuntoPiuLontano(profiloAperto, bordoUscita);
        Line lineaCorda = new(bordoEntrata, bordoUscita);
        RegistraLog(diario,
            $"Bordo d'entrata della curva ricostruita: a {FormattaNumero(100.0 * bordoEntrata.DistanceTo(bordoEntrataFile) / valide.LunghezzaCorda)} %c dal LE del file; corda {FormattaNumero(lineaCorda.Length)}");

        (double scostamentoMassimo, double scostamentoBordoEntrata) = MisuraScostamenti(curvaRicostruita, puntiMisura, valide.LunghezzaCorda);
        int ondulazioni = ContaOndulazioni(profiloAperto);

        RegistraLog(diario, $"Scostamento massimo dai punti del file: {FormattaNumero(scostamentoMassimo)} %c");
        RegistraLog(diario, $"Scostamento al bordo d'entrata (x < {FormattaNumero(AscissaZonaBordoEntrata)} c): {FormattaNumero(scostamentoBordoEntrata)} %c");
        RegistraLog(diario, $"Ondulazioni (cambi di segno di dk/ds sul profilo aperto): {ondulazioni}");

        List<Point3d> puntiDat = CampionaPerDat(profiloAperto, bordoEntrata, valide.PuntiEsportazioneDat);

        List<string> testoPuntiOriginali =
        [
            .. profilo.PuntiSorgente.Select(punto =>
                string.Format(CultureInfo.InvariantCulture, "{0:G17} {1:G17}", punto.X, punto.Y))
        ];

        string etichetta = $"{nomeSelezionato} {scostamentoMassimo.ToString("0.###", CultureInfo.InvariantCulture)} %c";

        avanzamento?.Report(100);

        return new RisultatoProfilo(
            nomiProfili,
            nomeSelezionato,
            testoPuntiOriginali,
            puntiOriginali,
            curvaOriginale,
            curvaRicostruita,
            puntiDat,
            new LineCurve(lineaCorda),
            PuntoSuCorda(bordoEntrata, bordoUscita, valide.PosizioneCentroIncidenza),
            PuntoSuCorda(bordoEntrata, bordoUscita, 0.25),
            lineaCorda.Length,
            bordoEntrata,
            bordoUscita,
            diario,
            etichetta,
            scostamentoMassimo,
            scostamentoBordoEntrata,
            ondulazioni,
            percorsoSelezionato);
    }

    #endregion

    #region Correzione delle opzioni fuori scala

    /// <summary>
    /// Corregge i valori fuori scala e avvisa l'utente di ogni correzione.
    /// </summary>
    /// <remarks>
    /// Input: opzioni cosi come arrivano dal componente e canale di diagnostica.
    /// Output: copia delle opzioni con i valori riportati nei loro intervalli.
    /// Gli hint dell'interfaccia (UiInteger, UiNumber) limitano solo il pannello: un filo
    /// da monte puo portare qualunque valore, per questo il controllo vive qui.
    /// </remarks>
    private static OpzioniProfilo Normalizza(OpzioniProfilo opzioni, IDiagnostica diagnostica)
    {
        int taglioEntrata = opzioni.PuntiTaglioBordoEntrata;
        int taglioUscita = opzioni.PuntiTaglioBordoUscita;
        double bulgeEntrataEstradosso = opzioni.BulgeBordoEntrataEstradosso;
        double bulgeEntrataIntradosso = opzioni.BulgeBordoEntrataIntradosso;
        double bulgeUscitaEstradosso = opzioni.BulgeBordoUscitaEstradosso;
        double bulgeUscitaIntradosso = opzioni.BulgeBordoUscitaIntradosso;
        double tolleranza = opzioni.TolleranzaFitRami;
        int puntiDat = opzioni.PuntiEsportazioneDat;
        ModalitaChiusuraProfilo chiusura = opzioni.ModalitaChiusura;

        if (opzioni.PosizioneCentroIncidenza < 0.0 || opzioni.PosizioneCentroIncidenza > 1.0)
        {
            diagnostica.Avviso(
                "Centro incidenza fuori corda",
                "Il centro di incidenza e fuori dall'intervallo normalizzato [0, 1] della corda.");
        }

        if (taglioEntrata < 0)
        {
            diagnostica.Avviso("Taglio al bordo d'entrata negativo", "Il valore e stato riportato a 0, cioe scelta automatica.");
            taglioEntrata = 0;
        }

        if (taglioUscita < 0)
        {
            diagnostica.Avviso("Taglio al bordo d'uscita negativo", "Il valore e stato riportato a 0.");
            taglioUscita = 0;
        }

        // Bulge al bordo d'entrata: 0 = scelta automatica, un negativo non ha senso.
        if (bulgeEntrataEstradosso < 0.0 || bulgeEntrataIntradosso < 0.0)
        {
            diagnostica.Avviso("Bulge al bordo d'entrata negativo", "Il valore negativo e stato riportato a 0, cioe scelta automatica.");
            bulgeEntrataEstradosso = Math.Max(0.0, bulgeEntrataEstradosso);
            bulgeEntrataIntradosso = Math.Max(0.0, bulgeEntrataIntradosso);
        }

        // Bulge al bordo d'uscita: un valore nullo o negativo schiaccerebbe il raccordo su
        // un punto, si usa 1, il valore neutro di Rhino.
        if (bulgeUscitaEstradosso <= 0.0) bulgeUscitaEstradosso = 1.0;
        if (bulgeUscitaIntradosso <= 0.0) bulgeUscitaIntradosso = 1.0;

        if (tolleranza <= 0.0)
        {
            diagnostica.Avviso(
                "Tolleranza di fit non valida",
                $"La tolleranza deve essere positiva: impostata a {TolleranzaFitPredefinita.ToString("0.####", CultureInfo.InvariantCulture)} di corda.");
            tolleranza = TolleranzaFitPredefinita;
        }

        if (puntiDat < 8)
        {
            diagnostica.Avviso("Pochi punti di esportazione", "Il numero di punti per il .dat era troppo basso ed e stato portato a 8.");
            puntiDat = 8;
        }

        if (!Enum.IsDefined(chiusura))
        {
            diagnostica.Avviso(
                "Modalita di chiusura non valida",
                $"La modalita di chiusura {(int)chiusura} non esiste. Impostata a {ModalitaChiusuraProfilo.None}.");
            chiusura = ModalitaChiusuraProfilo.None;
        }

        return opzioni with
        {
            PuntiTaglioBordoEntrata = taglioEntrata,
            PuntiTaglioBordoUscita = taglioUscita,
            BulgeBordoEntrataEstradosso = bulgeEntrataEstradosso,
            BulgeBordoEntrataIntradosso = bulgeEntrataIntradosso,
            BulgeBordoUscitaEstradosso = bulgeUscitaEstradosso,
            BulgeBordoUscitaIntradosso = bulgeUscitaIntradosso,
            TolleranzaFitRami = tolleranza,
            PuntiEsportazioneDat = puntiDat,
            ModalitaChiusura = chiusura,
        };
    }

    #endregion
}
