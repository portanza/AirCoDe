using System.Globalization;
using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Aeronautica.Profili;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe2.Geometria.Profili;

/// <summary>
/// Parametri di ricostruzione di un profilo aerodinamico a partire da un file DAT o AF.
/// </summary>
/// <remarks>
/// Input: cartella dei profili e indice del file, piu i parametri geometrici della sezione
/// e quelli della ricostruzione delle curve.
/// Output: valore immutabile passato a <see cref="RicostruttoreProfilo.Costruisci"/>.
/// La tolleranza del fair e quella di ricostruzione sono frazioni della corda, non unita
/// modello, cosi la forma del profilo non cambia al variare della corda.
/// </remarks>
public sealed record OpzioniProfilo(
    string PercorsoCartella,
    int IndiceProfilo,
    int RigheDaTagliare,
    int NumeroPuntiRebuild,
    int GradoCurva,
    double LunghezzaCorda,
    double AngoloBeccheggioRadianti,
    double PosizioneCentroBeccheggio,
    ModalitaChiusuraProfilo ModalitaChiusura,
    int PuntiDaTogliereBordoEntrata,
    int PuntiDaTogliereBordoUscita,
    double TolleranzaFair,
    double BulgeBordoUscitaA,
    double BulgeBordoUscitaB,
    double BulgeBordoEntrataA,
    double BulgeBordoEntrataB,
    double TolleranzaRicostruzione,
    int PuntiControlloRicostruzione);

/// <summary>
/// Geometria prodotta dalla ricostruzione di un profilo aerodinamico.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="RicostruttoreProfilo.Costruisci"/>.
/// Output: elenco dei profili disponibili, curve originale e ricostruita, punti notevoli
/// della corda e diario della pipeline. <see cref="Etichetta"/> riassume la scelta fatta
/// fra profilo ricostruito e profilo costruttivo.
/// </remarks>
public sealed record RisultatoProfilo(
    IReadOnlyList<string> NomiProfili,
    string NomeSelezionato,
    IReadOnlyList<string> TestoPuntiOriginali,
    IReadOnlyList<Point3d> PuntiOriginali,
    Curve CurvaOriginale,
    Curve CurvaRicostruita,
    IReadOnlyList<Point3d> PuntiRicostruzione,
    Curve Corda,
    Point3d CentroBeccheggio,
    Point3d QuartoCorda,
    double LunghezzaCorda,
    Point3d BordoEntrata,
    Point3d BordoUscita,
    IReadOnlyList<string> Diario,
    string Etichetta);

/// <summary>
/// Importa un profilo aerodinamico da file e ne ricostruisce la geometria Rhino.
/// </summary>
/// <remarks>
/// Input: una <see cref="OpzioniProfilo"/> e un canale di diagnostica.
/// Output: un <see cref="RisultatoProfilo"/>, oppure null se la ricostruzione non riesce.
/// Questa meta della classe contiene validazione e sequenza delle operazioni; gli algoritmi
/// geometrici veri stanno in RicostruttoreProfilo.Algoritmi.cs, portati senza modifiche dal
/// componente Grasshopper 1 perche la forma delle curve resti identica.
/// </remarks>
public static partial class RicostruttoreProfilo
{
    /// <summary>Tolleranza del fair predefinita, in frazione di corda.</summary>
    public const double TolleranzaFairPredefinita = 0.01;

    /// <summary>Tolleranza del fair massima accettata, oltre la quale il valore viene dalla vecchia scala in unita modello.</summary>
    public const double TolleranzaFairMassima = 0.1;

    /// <summary>
    /// Elenca i file di profilo presenti in una cartella, in ordine alfabetico.
    /// </summary>
    /// <remarks>
    /// Input: cartella da esplorare, inclusa ogni sottocartella.
    /// Output: percorsi dei file con estensione .dat o .af, ordinati; array vuoto se la
    /// cartella non esiste.
    /// </remarks>
    public static string[] ElencaFileProfilo(string percorsoCartella)
    {
        if (string.IsNullOrWhiteSpace(percorsoCartella) || !Directory.Exists(percorsoCartella))
            return [];

        return [.. Directory.GetFiles(percorsoCartella, "*", SearchOption.AllDirectories)
                            .Where(EstensioneProfiloSupportata)
                            .OrderBy(percorso => percorso, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Importa il profilo selezionato e ne ricostruisce curve e punti notevoli.
    /// </summary>
    /// <remarks>
    /// Input: opzioni di ricostruzione e canale di diagnostica su cui finiscono avvisi ed errori.
    /// Output: risultato completo, oppure null se la cartella non e valida, l'indice e fuori
    /// intervallo, il file non e leggibile o le curve prodotte non sono valide.
    /// I valori fuori intervallo vengono corretti con un avviso, come faceva il componente
    /// Grasshopper 1.
    /// </remarks>
    public static RisultatoProfilo? Costruisci(
        OpzioniProfilo opzioni,
        IDiagnostica diagnostica,
        IProgress<int>? avanzamento = null,
        CancellationToken annullamento = default)
    {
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

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(5);

        string[] percorsiFile = ElencaFileProfilo(valide.PercorsoCartella);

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
            .. percorsiFile.Select(percorso => Path.GetFileNameWithoutExtension(percorso) ?? Path.GetFileName(percorso))
        ];

        string percorsoSelezionato = percorsiFile[valide.IndiceProfilo];
        string nomeSelezionato = nomiProfili[valide.IndiceProfilo];

        List<string> diario = [];
        RegistraLog(diario, $"Profilo selezionato: {nomeSelezionato} (indice {valide.IndiceProfilo} su {percorsiFile.Length} file)");
        RegistraLog(diario, $"Righe iniziali ignorate: {valide.RigheDaTagliare}");

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(15);

        ProfiloAerodinamico profilo;

        try
        {
            profilo = new ImportatoreProfiloAerodinamico().ImportaDaFile(
                percorsoSelezionato,
                nomeSelezionato,
                nomeSelezionato,
                valide.RigheDaTagliare);
        }
        catch (Exception eccezione) when (eccezione is IOException or InvalidDataException or ArgumentException)
        {
            diagnostica.Errore("Importazione non riuscita", eccezione.Message);
            return null;
        }

        RegistraLog(diario,
            $"Punti importati: {profilo.PuntiSorgente.Count()} (estradosso {profilo.EstradossoNormalizzato.Count()}, intradosso {profilo.IntradossoNormalizzato.Count()})");

        SezioneProfiloAerodinamico sezione = new(
            corda: valide.LunghezzaCorda,
            incidenzaRadianti: valide.AngoloBeccheggioRadianti,
            posizioneCentroSvergolamento: valide.PosizioneCentroBeccheggio);

        List<Point3d> puntiOriginali = ConvertiPuntiRhino(sezione.TrasformaProfilo(profilo));
        RegistraLog(diario,
            $"Sezione: corda {FormattaNumero(valide.LunghezzaCorda)}, beccheggio {FormattaNumero(RhinoMath.ToDegrees(valide.AngoloBeccheggioRadianti))} gradi, centro beccheggio {FormattaNumero(valide.PosizioneCentroBeccheggio)}");

        // Il fair lavora in unita modello: la frazione va riportata alla corda,
        // cosi il profilo mantiene la stessa forma a qualunque corda.
        double tolleranzaFairAssoluta = valide.TolleranzaFair * valide.LunghezzaCorda;

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(30);

        RamiProfilo rami = CostruisciRamiProfilo(profilo, sezione);
        List<Point3d> puntiCurvaOriginale = UnisciPuntiRami(rami);

        Curve curvaOriginale = CostruisciCurvaInterpolata(puntiCurvaOriginale, valide.GradoCurva);

        if (curvaOriginale == null || !curvaOriginale.IsValid)
        {
            diagnostica.Errore("Curva originale non valida", "Non e stato possibile interpolare i punti importati.");
            return null;
        }

        RegistraLog(diario, $"Curva originale: interpolazione di {puntiCurvaOriginale.Count} punti, grado {valide.GradoCurva}");

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(45);

        int puntiBordoEntrataEffettivi = valide.PuntiDaTogliereBordoEntrata == 0
            ? ScegliPuntiDaTogliereBordoEntrata(
                rami, curvaOriginale, valide.GradoCurva, valide.PuntiDaTogliereBordoUscita,
                valide.BulgeBordoEntrataA, valide.BulgeBordoEntrataB, valide.PuntiControlloRicostruzione)
            : valide.PuntiDaTogliereBordoEntrata;

        RegistraLog(diario, valide.PuntiDaTogliereBordoEntrata == 0
            ? $"Taglio bordo entrata: automatico, {puntiBordoEntrataEffettivi} punti per ramo"
            : $"Taglio bordo entrata: manuale, {puntiBordoEntrataEffettivi} punti per ramo");
        RegistraLog(diario, $"Taglio bordo uscita: {valide.PuntiDaTogliereBordoUscita} punti per ramo");

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(60);

        Curve curvaRicostruita = RicostruisciProfilo(
            rami, curvaOriginale, valide.GradoCurva,
            puntiBordoEntrataEffettivi, valide.PuntiDaTogliereBordoUscita,
            tolleranzaFairAssoluta, valide.BulgeBordoEntrataA, valide.BulgeBordoEntrataB,
            valide.PuntiControlloRicostruzione, diario);

        if (curvaRicostruita == null || !curvaRicostruita.IsValid)
        {
            diagnostica.Errore("Curva finale non valida", "La ricostruzione non ha prodotto una curva utilizzabile.");
            return null;
        }

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(80);

        curvaRicostruita = ScegliProfiloFinale(
            curvaOriginale,
            CostruisciProfiloOriginaleCostruttivo(
                rami, curvaOriginale, valide.GradoCurva,
                puntiBordoEntrataEffettivi, valide.PuntiDaTogliereBordoUscita,
                tolleranzaFairAssoluta, diario),
            curvaRicostruita,
            (int)valide.ModalitaChiusura,
            valide.BulgeBordoUscitaA,
            valide.BulgeBordoUscitaB,
            valide.TolleranzaRicostruzione,
            valide.LunghezzaCorda,
            diario,
            out string etichetta);

        RegistraLog(diario,
            $"Curva finale: {(curvaRicostruita.IsClosed ? "chiusa" : "aperta")}, lunghezza {FormattaNumero(curvaRicostruita.GetLength())}");

        (Point3d bordoEntrata, Point3d bordoUscita) = TrovaBordiSuCurva(curvaRicostruita);
        Line lineaCorda = new(bordoEntrata, bordoUscita);

        avanzamento?.Report(95);

        List<string> testoPuntiOriginali =
        [
            .. profilo.PuntiSorgente.Select(punto =>
                string.Format(CultureInfo.InvariantCulture, "{0:G17} {1:G17}", punto.X, punto.Y))
        ];

        avanzamento?.Report(100);

        return new RisultatoProfilo(
            nomiProfili,
            nomeSelezionato,
            testoPuntiOriginali,
            puntiOriginali,
            curvaOriginale,
            curvaRicostruita,
            EstraiPuntiPassantiSuCurva(curvaRicostruita, valide.NumeroPuntiRebuild),
            new LineCurve(lineaCorda),
            PuntoSuCorda(bordoEntrata, bordoUscita, valide.PosizioneCentroBeccheggio),
            PuntoSuCorda(bordoEntrata, bordoUscita, 0.25),
            lineaCorda.Length,
            bordoEntrata,
            bordoUscita,
            diario,
            etichetta);
    }

    /// <summary>
    /// Riporta nei loro intervalli i valori fuori scala, segnalando ogni correzione.
    /// </summary>
    /// <remarks>
    /// Input: opzioni cosi come arrivano dal componente e canale di diagnostica.
    /// Output: copia delle opzioni con i valori corretti. Riproduce le stesse correzioni e
    /// gli stessi messaggi del componente Grasshopper 1.
    /// </remarks>
    private static OpzioniProfilo Normalizza(OpzioniProfilo opzioni, IDiagnostica diagnostica)
    {
        int numeroPunti = opzioni.NumeroPuntiRebuild;
        int grado = opzioni.GradoCurva;
        ModalitaChiusuraProfilo chiusura = opzioni.ModalitaChiusura;
        int tagliaEntrata = opzioni.PuntiDaTogliereBordoEntrata;
        int tagliaUscita = opzioni.PuntiDaTogliereBordoUscita;
        double fair = opzioni.TolleranzaFair;
        double bulgeUscitaA = opzioni.BulgeBordoUscitaA;
        double bulgeUscitaB = opzioni.BulgeBordoUscitaB;
        double bulgeEntrataA = opzioni.BulgeBordoEntrataA;
        double bulgeEntrataB = opzioni.BulgeBordoEntrataB;
        double tolleranzaRicostruzione = opzioni.TolleranzaRicostruzione;
        int puntiControllo = opzioni.PuntiControlloRicostruzione;

        if (numeroPunti < 8)
        {
            diagnostica.Avviso("Pochi punti estratti", "Il numero di punti estratti era troppo basso ed e stato portato a 8.");
            numeroPunti = 8;
        }

        if (grado < 1)
        {
            diagnostica.Avviso("Grado troppo basso", "Il grado della curva era troppo basso ed e stato portato a 1.");
            grado = 1;
        }

        if (grado > 11)
        {
            diagnostica.Avviso("Grado troppo alto", "Il grado della curva era troppo alto ed e stato portato a 11.");
            grado = 11;
        }

        if (opzioni.PosizioneCentroBeccheggio < 0.0 || opzioni.PosizioneCentroBeccheggio > 1.0)
        {
            diagnostica.Avviso(
                "Centro beccheggio fuori corda",
                "Il centro di beccheggio e fuori dall'intervallo normalizzato [0, 1] della corda.");
        }

        if (!Enum.IsDefined(chiusura))
        {
            diagnostica.Avviso(
                "Modalita di chiusura non valida",
                $"La modalita di chiusura {(int)chiusura} non esiste. Impostata a {ModalitaChiusuraProfilo.Aperta}.");
            chiusura = ModalitaChiusuraProfilo.Aperta;
        }

        if (tagliaEntrata < 0)
        {
            diagnostica.Avviso("Taglio bordo entrata negativo", "Il valore e stato riportato a 0, cioe selezione automatica.");
            tagliaEntrata = 0;
        }

        if (tagliaUscita < 0)
        {
            diagnostica.Avviso("Taglio bordo uscita negativo", "Il valore e stato riportato a 0.");
            tagliaUscita = 0;
        }

        if (fair < 0.0)
        {
            diagnostica.Avviso("Fair negativo", "La tolleranza del fair era negativa: il fair e stato disattivato.");
            fair = 0.0;
        }

        // La tolleranza era espressa in unita modello: un valore alto viene da una
        // definizione salvata prima del cambio e deformerebbe il profilo.
        if (fair > TolleranzaFairMassima)
        {
            diagnostica.Avviso(
                "Fair in unita modello",
                $"La tolleranza del fair ora e una frazione della corda, non unita modello. Il valore {fair.ToString("0.###", CultureInfo.InvariantCulture)} e stato limitato a {TolleranzaFairMassima.ToString("0.###", CultureInfo.InvariantCulture)}. Dividi il vecchio valore per la lunghezza della corda: {TolleranzaFairPredefinita.ToString("0.###", CultureInfo.InvariantCulture)} e l'impostazione abituale.");
            fair = TolleranzaFairMassima;
        }

        if (bulgeUscitaA < 0.0)
        {
            diagnostica.Avviso("Bulge bordo uscita A negativo", "Il valore e stato riportato a 0, cioe selezione automatica.");
            bulgeUscitaA = 0.0;
        }

        if (bulgeUscitaB < 0.0)
        {
            diagnostica.Avviso("Bulge bordo uscita B negativo", "Il valore e stato riportato a 0, cioe selezione automatica.");
            bulgeUscitaB = 0.0;
        }

        if (bulgeEntrataA < 0.0)
        {
            diagnostica.Avviso("Bulge bordo entrata A negativo", "Il valore e stato riportato a 0, cioe selezione automatica.");
            bulgeEntrataA = 0.0;
        }

        if (bulgeEntrataB < 0.0)
        {
            diagnostica.Avviso("Bulge bordo entrata B negativo", "Il valore e stato riportato a 0, cioe selezione automatica.");
            bulgeEntrataB = 0.0;
        }

        if (tolleranzaRicostruzione < 0.0)
        {
            diagnostica.Avviso("Tolleranza ricostruzione negativa", "Il controllo di scostamento e stato disattivato.");
            tolleranzaRicostruzione = 0.0;
        }

        if (puntiControllo < 4)
        {
            diagnostica.Avviso("Pochi punti di controllo", "Il numero di punti di controllo era troppo basso ed e stato portato a 4.");
            puntiControllo = 4;
        }

        return opzioni with
        {
            NumeroPuntiRebuild = numeroPunti,
            GradoCurva = grado,
            ModalitaChiusura = chiusura,
            PuntiDaTogliereBordoEntrata = tagliaEntrata,
            PuntiDaTogliereBordoUscita = tagliaUscita,
            TolleranzaFair = fair,
            BulgeBordoUscitaA = bulgeUscitaA,
            BulgeBordoUscitaB = bulgeUscitaB,
            BulgeBordoEntrataA = bulgeEntrataA,
            BulgeBordoEntrataB = bulgeEntrataB,
            TolleranzaRicostruzione = tolleranzaRicostruzione,
            PuntiControlloRicostruzione = puntiControllo,
        };
    }
}
