using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>
/// Momento aerodinamico della fusoliera, che VSPAERO non calcola.
/// </summary>
/// <remarks>
/// Teoria di Munk dei corpi allungati (M. Munk, "The Aerodynamic Forces on Airship Hulls", NACA Report 184, 1924): in un fluido senza
/// attrito un corpo chiuso inclinato rispetto alla corrente non porta, ma riceve una coppia che lo inclina ancora di piu:
///   beccheggio  M = q k V sin(2 alfa),     imbardata  N = - q k V sin(2 beta),     k = k2 - k1.
/// q pressione dinamica; alfa e beta incidenza e derapata dell'asse longitudinale del velivolo; k2 e k1 masse aggiunte dell'ellissoide di
/// rivoluzione con la stessa snellezza (H. Lamb), trasversale e longitudinale.
/// V: con sezioni non rotonde conta la larghezza vista dalla corrente trasversale (la massa aggiunta di un'ellisse dipende solo dalla
/// larghezza che offre: H. Multhopp, NACA TM 1036). VolumePianta = integrale di pi w^2 / 4 per il beccheggio, con w larghezza;
/// VolumeFianco = integrale di pi h^2 / 4 per l'imbardata, con h altezza. Per un corpo rotondo sono il volume vero.
/// Ipotesi: fusoliera isolata, simmetrica rispetto al suo asse. Non compresi: la corrente deviata dall'ala, la portanza dovuta
/// all'attrito in coda, le velocita angolari in virata, l'effetto della fusoliera sulla portanza dell'ala.
/// </remarks>
public sealed record MomentoFusoliera(double VolumePianta, double VolumeFianco, double FattoreMunk)
{
    #region Dalle sezioni della fusoliera

    /// <summary>Volumi e fattore di Munk dalle sezioni.</summary>
    /// <remarks>Input: fusoliera valida. Output: volumi in m3; fra due sezioni larghezza e altezza variano in modo lineare.</remarks>
    public static MomentoFusoliera Da(DefinizioneFusoliera fusoliera)
    {
        double Integrale(Func<SezioneFusoliera, double> misura) => Enumerable.Range(1, fusoliera.Sezioni.Count - 1).Sum(i =>
        {
            double prima = misura(fusoliera.Sezioni[i - 1]), dopo = misura(fusoliera.Sezioni[i]);
            return Math.PI / 12.0 * (prima * prima + prima * dopo + dopo * dopo) * (fusoliera.Sezioni[i].Stazione - fusoliera.Sezioni[i - 1].Stazione);
        });
        return new MomentoFusoliera(Integrale(sezione => sezione.Larghezza), Integrale(sezione => sezione.Altezza), Munk(CaratteristicheFusoliera.Calcola(fusoliera).Snellezza));
    }

    /// <summary>
    /// Fattore k2 - k1 di un ellissoide di rivoluzione allungato.
    /// </summary>
    /// <remarks>
    /// Input: snellezza l / d. Output: da 0, la sfera, a 1, il corpo infinitamente allungato. Con e = radice(1 - (d / l)^2):
    ///   A = 2 (1 - e^2) / e^3 (ln((1 + e) / (1 - e)) / 2 - e),     k1 = A / (2 - A);
    ///   B = 1 / e^2 - (1 - e^2) / (2 e^3) ln((1 + e) / (1 - e)),   k2 = B / (2 - B).
    /// </remarks>
    public static double Munk(double snellezza)
    {
        /* Vicino alla sfera le due formule diventano 0 / 0: il fattore e comunque trascurabile. */
        if (!(snellezza > 1.01)) return 0.0;
        if (double.IsInfinity(snellezza)) return 1.0;
        double quadrato = 1.0 - 1.0 / (snellezza * snellezza), e = Math.Sqrt(quadrato), logaritmo = Math.Log((1.0 + e) / (1.0 - e));
        double a = 2.0 * (1.0 - quadrato) / (e * quadrato) * (0.5 * logaritmo - e);
        double b = 1.0 / quadrato - (1.0 - quadrato) / (2.0 * e * quadrato) * logaritmo;
        return b / (2.0 - b) - a / (2.0 - a);
    }

    #endregion

    #region Momento e derivate

    /// <summary>Momento [N m] in assi corpo: rollio nullo, beccheggio positivo cabrante, imbardata positiva a destra.</summary>
    /// <remarks>Input: pressione dinamica [Pa], incidenza e derapata [gradi]. E una coppia: non dipende dal polo.</remarks>
    public Vettore3D Momento(double pressioneDinamica, double incidenzaGradi, double derapataGradi) => new(0.0,
        pressioneDinamica * FattoreMunk * VolumePianta * Math.Sin(2.0 * Radianti(incidenzaGradi)),
        -pressioneDinamica * FattoreMunk * VolumeFianco * Math.Sin(2.0 * Radianti(derapataGradi)));

    /// <summary>Derivata del momento di beccheggio rispetto all'incidenza, divisa per la pressione dinamica [m3/rad].</summary>
    public double PendenzaBeccheggio(double incidenzaGradi) => 2.0 * FattoreMunk * VolumePianta * Math.Cos(2.0 * Radianti(incidenzaGradi));

    /// <summary>Derivata del momento di imbardata rispetto alla derapata, divisa per la pressione dinamica [m3/rad].</summary>
    public double PendenzaImbardata(double derapataGradi) => -2.0 * FattoreMunk * VolumeFianco * Math.Cos(2.0 * Radianti(derapataGradi));

    private static double Radianti(double gradi) => gradi * Math.PI / 180.0;

    #endregion
}
