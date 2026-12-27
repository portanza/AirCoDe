using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Corda media aerodinamica (MAC) collocata nello spazio e centro aerodinamico stimato dell'ala.
/// </summary>
/// <remarks>
/// Input: prodotta da <see cref="Calcola"/> a partire dalle sezioni della semiala destra.
/// Output: valori in terna OpenVSP (X verso coda, Y verso l'ala destra, Z in alto), in metri.
///
/// Definizioni (Raymer cap. 4.3; Etkin), con y misurata in pianta e S la superficie della semiala:
///   c_MAC   = (1/S) integrale di c^2 dy            lunghezza della MAC
///   P_LE    = (1/S) integrale di c P_LE(y) dy       bordo d'entrata della MAC
///   y_MAC   = (1/S) integrale di c y dy             stazione in apertura della MAC
/// Per un trapezio queste formule danno la costruzione grafica classica, e la corda dell'ala
/// alla stazione y_MAC e proprio c_MAC. Per un'ala a piu tratti sono la media pesata
/// con la superficie, che e la regola del Raymer per le ali composte.
///
/// Centro aerodinamico: al quarto della MAC. E la stima della teoria dei profili sottili e
/// dell'ala ad alto allungamento in regime subsonico (Raymer 4.3); non tiene conto della
/// fusoliera, della comprimibilita o di frecce forti. Il valore vero si ricava da VSPAERO.
/// Il centro di pressione NON e qui: dipende da incidenza e curvatura del profilo
/// (x_cp = x_ac - Cm_ac / CL * c), quindi serve un calcolo aerodinamico.
/// </remarks>
public sealed record CordaMediaAerodinamica(
    /* Bordo d'entrata della MAC sulla semiala destra. */
    Punto3D BordoEntrata,
    /* Versore dal bordo d'entrata al bordo d'uscita della MAC. */
    Vettore3D Direzione,
    /* Lunghezza della MAC. */
    double Lunghezza,
    /* Distanza in pianta della MAC dalla sezione di radice, lungo l'apertura. */
    double StazioneApertura)
{
    #region Bordo d'uscita, quarto di corda e centro aerodinamico

    /// <summary>Bordo d'uscita della MAC.</summary>
    public Punto3D BordoUscita => BordoEntrata.Trasla(Direzione, Lunghezza);

    /// <summary>Quarto di corda della MAC: il centro aerodinamico stimato della semiala.</summary>
    public Punto3D QuartoCorda => BordoEntrata.Trasla(Direzione, 0.25 * Lunghezza);

    /// <summary>
    /// Centro aerodinamico stimato dell'ala intera.
    /// </summary>
    /// <remarks>
    /// Input: simmetria dell'ala. Output: il quarto di corda della MAC; per un'ala simmetrica
    /// le due semiali danno lo stesso X e Z, quindi il centro sta sul piano di simmetria (Y = 0).
    /// </remarks>
    public Punto3D CentroAerodinamico(bool simmetrica)
        => simmetrica ? QuartoCorda with { Y = 0.0 } : QuartoCorda;

    #endregion

    #region Calcolo della corda media per integrazione sui tratti

    /// <summary>
    /// Calcola la MAC integrando tratto per tratto.
    /// </summary>
    /// <remarks>
    /// Input: sezioni della semiala destra, dalla radice (almeno due), e direzione dell'apertura
    /// della superficie (<see cref="DefinizioneAla.AsseApertura"/>: Y per un'ala, Z per una deriva).
    /// Output: la MAC collocata. L'apertura "in pianta" di ogni tratto e la sua proiezione
    /// sull'asse dell'apertura: per l'ala e la proiezione su Y, per la deriva l'altezza. Su ogni tratto
    /// corda, bordo d'entrata e vettore corda variano in modo lineare con y, quindi gli integrali sono esatti:
    ///   integrale di c f dy = bp [c0 f0 / 3 + (c0 f1 + c1 f0) / 6 + c1 f1 / 3]
    /// con bp apertura del tratto in pianta.
    /// </remarks>
    public static CordaMediaAerodinamica Calcola(IReadOnlyList<SezioneAla> sezioni, Vettore3D asseApertura)
    {
        if (sezioni.Count < 2)
            throw new ArgumentException("Servono almeno due sezioni.", nameof(sezioni));

        double superficie = 0.0;
        double integraleCordaQuadra = 0.0;
        Vettore3D integraleBordoEntrata = new(0.0, 0.0, 0.0);
        Vettore3D integraleVettoreCorda = new(0.0, 0.0, 0.0);

        for (int i = 1; i < sezioni.Count; i++)
        {
            SezioneAla interna = sezioni[i - 1];
            SezioneAla esterna = sezioni[i];
            double c0 = interna.Corda;
            double c1 = esterna.Corda;
            double aperturaPianta = Math.Abs(Proiezione(esterna.BordoEntrata, interna.BordoEntrata, asseApertura));

            superficie += aperturaPianta * (c0 + c1) / 2.0;
            integraleCordaQuadra += aperturaPianta * (c0 * c0 + c0 * c1 + c1 * c1) / 3.0;

            integraleBordoEntrata = Somma(integraleBordoEntrata,
                IntegralePesato(c0, c1, AVettore(interna.BordoEntrata), AVettore(esterna.BordoEntrata), aperturaPianta));
            integraleVettoreCorda = Somma(integraleVettoreCorda,
                IntegralePesato(c0, c1, Scala(interna.DirezioneCorda, c0), Scala(esterna.DirezioneCorda, c1), aperturaPianta));
        }

        if (superficie <= 0.0)
            throw new ArgumentException("La semiala non ha superficie in pianta.", nameof(sezioni));

        Vettore3D bordoEntrata = Scala(integraleBordoEntrata, 1.0 / superficie);
        Punto3D bordoEntrataCordaMedia = new(bordoEntrata.X, bordoEntrata.Y, bordoEntrata.Z);

        return new CordaMediaAerodinamica(
            bordoEntrataCordaMedia,
            integraleVettoreCorda.Normalizza(),
            integraleCordaQuadra / superficie,
            Math.Abs(Proiezione(bordoEntrataCordaMedia, sezioni[0].BordoEntrata, asseApertura)));
    }

    #endregion

    #region Integrali sul tratto e operazioni sui vettori

    /// <summary>Integrale su un tratto di c(t) f(t), con c e f lineari fra gli estremi.</summary>
    private static Vettore3D IntegralePesato(double c0, double c1, Vettore3D f0, Vettore3D f1, double aperturaPianta)
    {
        double peso00 = aperturaPianta * c0 / 3.0 + aperturaPianta * c1 / 6.0;
        double peso11 = aperturaPianta * c0 / 6.0 + aperturaPianta * c1 / 3.0;
        // c0 f0/3 + (c0 f1 + c1 f0)/6 + c1 f1/3 = f0 (c0/3 + c1/6) + f1 (c0/6 + c1/3)
        return Somma(Scala(f0, peso00), Scala(f1, peso11));
    }

    /// <summary>Componente del segmento da <paramref name="partenza"/> ad <paramref name="arrivo"/> lungo l'asse (versore).</summary>
    private static double Proiezione(Punto3D arrivo, Punto3D partenza, Vettore3D asse)
    {
        Vettore3D versore = asse.Normalizza();
        return (arrivo.X - partenza.X) * versore.X + (arrivo.Y - partenza.Y) * versore.Y + (arrivo.Z - partenza.Z) * versore.Z;
    }

    private static Vettore3D AVettore(Punto3D punto) => new(punto.X, punto.Y, punto.Z);

    private static Vettore3D Somma(Vettore3D primo, Vettore3D secondo) => new(primo.X + secondo.X, primo.Y + secondo.Y, primo.Z + secondo.Z);

    private static Vettore3D Scala(Vettore3D vettore, double fattore) => new(vettore.X * fattore, vettore.Y * fattore, vettore.Z * fattore);

    #endregion
}
