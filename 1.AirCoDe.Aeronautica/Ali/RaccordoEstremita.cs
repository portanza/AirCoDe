namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Raccorda l'ultimo tratto di un'ala, la punta, con quello prima: i bordi diventano curvi, senza spigolo in pianta.
/// </summary>
/// <remarks>
/// Un'ala di OpenVSP e fatta di tratti dritti: la curva si ottiene dividendo l'ultimo tratto in tratti piu corti. Cosi
/// geometria, struttura e VSPAERO vedono la stessa ala, e l'estremita resta dove la mette il progettista.
///
/// Per ogni grandezza (bordo d'entrata, corda, posizione in apertura e in altezza, svergolamento), con s da 0 a 1 lungo la punta:
///   f(s) = f0 + t s + (f1 - f0 - t) s^2,
/// f0 e f1 i valori ai due estremi, t la pendenza del tratto prima riportata alla lunghezza della punta. E la parabola che
/// parte tangente al tratto prima e arriva al valore voluto; bordo d'entrata e bordo d'uscita sono quindi due parabole.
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
    /// Input: tratti dell'ala dalla radice, corda e svergolamento [gradi] della radice, numero di pezzi. Output: i tratti nuovi;
    /// quelli dati se il tratto e uno solo (non c'e a cosa raccordarsi) o i pezzi sono meno di 2. Le sezioni dentro la
    /// punta tengono il profilo del tratto prima; l'ultima il suo.
    /// </remarks>
    public static IReadOnlyList<TrattoAla> Applica(IReadOnlyList<TrattoAla> tratti, double cordaRadice, double twistRadiceGradi, int pezzi)
    {
        if (tratti.Count < 2 || pezzi < 2)
            return tratti;

        pezzi = Math.Min(pezzi, PezziMassimi);
        TrattoAla prima = tratti[^2], punta = tratti[^1];
        (double cordaPrima, double twistPrima) = tratti.Count == 2 ? (cordaRadice, twistRadiceGradi) : (tratti[^3].CordaEstremita, tratti[^3].TwistEstremitaGradi);
        double rapporto = punta.Apertura / prima.Apertura;
        double diedroPrima = CalcolatoreSezioniAla.Radianti(prima.DiedroGradi), diedroPunta = CalcolatoreSezioniAla.Radianti(punta.DiedroGradi);
        double accorciamento = Math.Min(1.0, TangenteMassima * Math.Cos(diedroPunta) / Math.Cos(diedroPrima));

        /* Valore a s = 0, pendenza del tratto prima, valore a s = 1. */
        double Curva(double s, double inizio, double pendenza, double fine)
            => inizio + accorciamento * pendenza * s + (fine - inizio - accorciamento * pendenza) * s * s;

        double BordoEntrata(double s) => Curva(s, 0.0, AvanzamentoBordo(prima, cordaPrima) * rapporto, AvanzamentoBordo(punta, prima.CordaEstremita));
        double Corda(double s) => Curva(s, prima.CordaEstremita, (prima.CordaEstremita - cordaPrima) * rapporto, punta.CordaEstremita);
        double Twist(double s) => Curva(s, prima.TwistEstremitaGradi, (prima.TwistEstremitaGradi - twistPrima) * rapporto, punta.TwistEstremitaGradi);
        double Largo(double s) => punta.Apertura * Curva(s, 0.0, Math.Cos(diedroPrima), Math.Cos(diedroPunta));
        double Alto(double s) => punta.Apertura * Curva(s, 0.0, Math.Sin(diedroPrima), Math.Sin(diedroPunta));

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
            });
        }

        return nuovi;
    }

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
    public static IReadOnlyList<double> PerSezione(IReadOnlyList<TrattoAla> tratti, IReadOnlyList<double> valori)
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

    #endregion
}
