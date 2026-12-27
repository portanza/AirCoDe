namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Come curva una punta raccordata: tangente al giunto e morbidezza dei due bordi.
/// </summary>
/// <remarks>
/// Rapporto: quante volte il tratto prima sta nella tangente al giunto (lunghezza della punta su quella del tratto prima,
/// accorciata per i winglet). MorbidezzaEntrata e MorbidezzaUscita: 0 = bordo dritto fino all'estremita, con lo spigolo al
/// giunto; 1 = bordo che parte tangente al tratto prima. MorbidezzaSezione: quella di cio che i due bordi hanno in comune
/// (altezza, apertura, svergolamento), la maggiore delle due.
/// </remarks>
public readonly record struct FormaPunta(double Rapporto, double MorbidezzaEntrata, double MorbidezzaUscita)
{
    public double MorbidezzaSezione => Math.Max(MorbidezzaEntrata, MorbidezzaUscita);
}

/// <summary>
/// Raccorda l'ultimo tratto di un'ala, la punta, con quello prima: i bordi diventano curvi, senza spigolo in pianta.
/// </summary>
/// <remarks>
/// Un'ala di OpenVSP e fatta di tratti dritti: la curva si ottiene dividendo l'ultimo tratto in tratti piu corti. Cosi
/// geometria, struttura e VSPAERO vedono la stessa ala, e l'estremita resta dove la mette il progettista.
///
/// Per ogni grandezza (bordo d'entrata, bordo d'uscita, posizione in apertura e in altezza, svergolamento), con s da 0 a 1 lungo la punta:
///   f(s) = f0 + t s + (f1 - f0 - t) s^2,   t = m t1 + (1 - m) (f1 - f0),
/// f0 e f1 i valori ai due estremi, t1 la pendenza del tratto prima riportata alla lunghezza della punta, m la morbidezza.
/// Con m = 1 e la parabola che parte tangente al tratto prima e arriva al valore voluto; con m = 0 e la retta fra i due
/// estremi. Bordo d'entrata e bordo d'uscita hanno ognuno la sua morbidezza (<see cref="FormaPunta"/>).
/// Con una punta molto rialzata (winglet) la tangente intera passerebbe oltre l'estremita per poi tornare indietro: si accorcia
/// t di tutte le grandezze dello stesso fattore, cosi la partenza resta tangente e la punta va sempre verso l'esterno.
/// </remarks>
public static class RaccordoEstremita
{
    #region Divisione della punta in tratti corti

    /// <summary>Oltre questo numero di pezzi la curva non migliora e l'analisi rallenta.</summary>
    public const int PezziMassimi = 20;

    /// <summary>Tangente piu lunga ammessa, in larghezze della punta in pianta: a 2 l'estremita sarebbe verticale.</summary>
    private const double TangenteMassima = 1.5;

    /// <summary>
    /// Sostituisce l'ultimo tratto con pezzi corti che seguono il raccordo.
    /// </summary>
    /// <remarks>
    /// Input: tratti dell'ala dalla radice, corda e svergolamento [gradi] della radice, numero di pezzi, morbidezza da 0 a 1 di
    /// bordo d'entrata e d'uscita. Output: i tratti nuovi; quelli dati se il tratto e uno solo (non c'e a cosa raccordarsi),
    /// se i pezzi sono meno di 2 o se le due morbidezze sono zero. Le sezioni dentro la punta tengono il profilo del
    /// tratto prima; l'ultima il suo.
    /// </remarks>
    public static IReadOnlyList<TrattoAla> Applica(IReadOnlyList<TrattoAla> tratti, double cordaRadice, double twistRadiceGradi, int pezzi,
        double morbidezzaEntrata = 1.0, double morbidezzaUscita = 1.0)
    {
        if (tratti.Count < 2 || pezzi < 2 || !(morbidezzaEntrata > 0.0 || morbidezzaUscita > 0.0))
            return tratti;

        pezzi = Math.Min(pezzi, PezziMassimi);
        TrattoAla prima = tratti[^2], punta = tratti[^1];
        (double cordaPrima, double twistPrima) = tratti.Count == 2 ? (cordaRadice, twistRadiceGradi) : (tratti[^3].CordaEstremita, tratti[^3].TwistEstremitaGradi);
        double rapporto = punta.Apertura / prima.Apertura;
        double diedroPrima = CalcolatoreSezioniAla.Radianti(prima.DiedroGradi), diedroPunta = CalcolatoreSezioniAla.Radianti(punta.DiedroGradi);
        double accorciamento = Math.Min(1.0, TangenteMassima * Math.Cos(diedroPunta) / Math.Cos(diedroPrima));

        FormaPunta forma = new(rapporto * accorciamento, Math.Clamp(morbidezzaEntrata, 0.0, 1.0), Math.Clamp(morbidezzaUscita, 0.0, 1.0));

        /* Valore a s = 0, pendenza del tratto prima, valore a s = 1, morbidezza. */
        double Curva(double s, double inizio, double pendenza, double fine, double morbidezza)
        {
            double tangente = morbidezza * accorciamento * pendenza + (1.0 - morbidezza) * (fine - inizio);
            return inizio + tangente * s + (fine - inizio - tangente) * s * s;
        }

        double entrataPrima = AvanzamentoBordo(prima, cordaPrima), entrataPunta = AvanzamentoBordo(punta, prima.CordaEstremita), sezione = forma.MorbidezzaSezione;
        double BordoEntrata(double s) => Curva(s, 0.0, entrataPrima * rapporto, entrataPunta, forma.MorbidezzaEntrata);
        double BordoUscita(double s) => Curva(s, prima.CordaEstremita, (entrataPrima + prima.CordaEstremita - cordaPrima) * rapporto, entrataPunta + punta.CordaEstremita, forma.MorbidezzaUscita);
        double Corda(double s) => BordoUscita(s) - BordoEntrata(s);
        double Twist(double s) => Curva(s, prima.TwistEstremitaGradi, (prima.TwistEstremitaGradi - twistPrima) * rapporto, punta.TwistEstremitaGradi, sezione);
        double Largo(double s) => punta.Apertura * Curva(s, 0.0, Math.Cos(diedroPrima), Math.Cos(diedroPunta), sezione);
        double Alto(double s) => punta.Apertura * Curva(s, 0.0, Math.Sin(diedroPrima), Math.Sin(diedroPunta), sezione);

        List<TrattoAla> nuovi = [.. tratti.Take(tratti.Count - 1)];
        for (int i = 1; i <= pezzi; i++)
        {
            double da = (i - 1.0) / pezzi, a = (double)i / pezzi;
            double largo = Largo(a) - Largo(da), alto = Alto(a) - Alto(da);
            double apertura = Math.Sqrt(largo * largo + alto * alto);
            bool ultimo = i == pezzi;

            nuovi.Add(new TrattoAla(
                apertura,
                ultimo ? punta.CordaEstremita : Corda(a),
                Math.Atan((BordoEntrata(a) - BordoEntrata(da)) / apertura) * 180.0 / Math.PI,
                0.0,
                Math.Atan2(alto, largo) * 180.0 / Math.PI,
                ultimo ? punta.TwistEstremitaGradi : Twist(a),
                ultimo ? punta.ProfiloEstremita : prima.ProfiloEstremita)
            {
                Intermedio = !ultimo,
                Forma = forma,
            });
        }

        return nuovi;
    }

    /// <summary>
    /// Vero se dentro la punta raccordata i due bordi si incrociano, anche fra una sezione e l'altra.
    /// </summary>
    /// <remarks>
    /// Input: gli stessi di <see cref="Applica"/>. Con morbidezze diverse una punta molto rastremata puo stringersi a zero prima
    /// dell'estremita, e con pochi pezzi nessuna sezione cade in quel punto: si guarda la divisione piu fitta.
    /// </remarks>
    public static bool BordiIncrociati(IReadOnlyList<TrattoAla> tratti, double cordaRadice, double twistRadiceGradi, double morbidezzaEntrata, double morbidezzaUscita)
        => Applica(tratti, cordaRadice, twistRadiceGradi, PezziMassimi, morbidezzaEntrata, morbidezzaUscita).Any(tratto => !(tratto.CordaEstremita > 0.0));

    /// <summary>Di quanto il bordo d'entrata, senza svergolamento, va verso coda lungo un tratto.</summary>
    private static double AvanzamentoBordo(TrattoAla tratto, double cordaInterna)
        => tratto.Apertura * Math.Tan(CalcolatoreSezioniAla.Radianti(tratto.FrecciaGradi)) + tratto.PosizioneFreccia * (cordaInterna - tratto.CordaEstremita);

    #endregion

    #region Tratti come li ha dati il progettista

    /// <summary>
    /// Riunisce i pezzi di una punta raccordata: ogni gruppo e un tratto del progettista.
    /// </summary>
    /// <remarks>Input: tratti dell'ala. Output: per ogni gruppo il primo tratto e quanti sono; senza raccordi, uno per tratto.</remarks>
    public static IReadOnlyList<(int Primo, int Numero)> Gruppi(IReadOnlyList<TrattoAla> tratti)
    {
        List<(int, int)> gruppi = [];
        int primo = 0;
        for (int i = 0; i < tratti.Count; i++)
        {
            if (tratti[i].Intermedio && i < tratti.Count - 1)
                continue;
            gruppi.Add((primo, i - primo + 1));
            primo = i + 1;
        }
        return gruppi;
    }

    /// <summary>
    /// Porta sulle sezioni dell'ala valori dati sulle sezioni del progettista.
    /// </summary>
    /// <remarks>
    /// Input: tratti dell'ala; un valore per tutte le sezioni, oppure radice piu uno per gruppo (<see cref="Gruppi"/>).
    /// Output: un valore solo, oppure uno per sezione, lineari lungo l'apertura dentro la punta raccordata.
    /// </remarks>
    private static IReadOnlyList<double> PerSezione(IReadOnlyList<TrattoAla> tratti, IReadOnlyList<double> valori)
    {
        IReadOnlyList<(int Primo, int Numero)> gruppi = Gruppi(tratti);
        if (valori.Count != gruppi.Count + 1 || gruppi.Count == tratti.Count)
            return valori;

        List<double> sezioni = [valori[0]];
        for (int gruppo = 0; gruppo < gruppi.Count; gruppo++)
        {
            TrattoAla[] pezzi = [.. tratti.Skip(gruppi[gruppo].Primo).Take(gruppi[gruppo].Numero)];
            double totale = pezzi.Sum(pezzo => pezzo.Apertura), percorso = 0.0;
            foreach (TrattoAla pezzo in pezzi)
            {
                percorso += pezzo.Apertura;
                sezioni.Add(valori[gruppo] + percorso / totale * (valori[gruppo + 1] - valori[gruppo]));
            }
        }
        return sezioni;
    }

    /// <summary>
    /// Posizione in corda di un longherone su ogni sezione, diritto anche dentro la punta raccordata.
    /// </summary>
    /// <remarks>
    /// Input: tratti dell'ala, corda di radice, posizioni date dal progettista (una per tutte le sezioni, oppure radice piu una
    /// per gruppo, <see cref="Gruppi"/>).
    /// A frazione di corda costante dentro la punta il longherone seguirebbe la curva dei bordi. Qui invece prosegue in linea
    /// retta: con una posizione sola nella direzione del tratto prima, con una per sezione verso quella data all'estremita.
    /// La retta puo uscire dal profilo prima dell'estremita (frazione fuori da 0 e 1): li il longherone finisce.
    /// Output: posizioni e indice della sezione in cui comincia la punta; senza raccordo quelle date e null.
    /// </remarks>
    public static (IReadOnlyList<double> Posizioni, int? InizioPunta) LongheroneDiritto(IReadOnlyList<TrattoAla> tratti, double cordaRadice, IReadOnlyList<double> posizioni)
    {
        IReadOnlyList<double> date = PerSezione(tratti, posizioni);
        (int primo, int numero) = Gruppi(tratti)[^1];
        if (numero < 2 || primo == 0)
            return (date, null);

        /* Pianta dell'ala distesa: distanza dalla radice, bordo d'entrata e corda di ogni sezione. */
        double[] distanze = new double[tratti.Count + 1], entrata = new double[tratti.Count + 1], corde = [cordaRadice, .. tratti.Select(tratto => tratto.CordaEstremita)];
        for (int i = 0; i < tratti.Count; i++)
            (distanze[i + 1], entrata[i + 1]) = (distanze[i] + tratti[i].Apertura, entrata[i] + AvanzamentoBordo(tratti[i], corde[i]));

        double[] frazioni = [.. Enumerable.Range(0, corde.Length).Select(i => date.Count == 1 ? date[0] : date[i])];
        double Asse(int sezione) => entrata[sezione] + frazioni[sezione] * corde[sezione];
        (int da, int a) = date.Count == 1 ? (primo - 1, primo) : (primo, tratti.Count);
        double pendenza = (Asse(a) - Asse(da)) / (distanze[a] - distanze[da]), giunto = Asse(primo);
        for (int i = primo + 1; i < corde.Length; i++)
            frazioni[i] = (giunto + pendenza * (distanze[i] - distanze[primo]) - entrata[i]) / corde[i];
        return (frazioni, primo);
    }

    #endregion
}
