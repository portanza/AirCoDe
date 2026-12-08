namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Grandezze di pianta di un'ala: superficie, apertura, allungamento, corda media aerodinamica.
/// </summary>
/// <remarks>
/// Input: prodotte da <see cref="Calcola"/>.
/// Output: valori dell'ala intera se simmetrica, della sola semiala altrimenti.
/// Superficie e apertura sono proiettate in pianta (piano XY), come la superficie di
/// riferimento del Raymer; la parte di ala dentro la fusoliera e compresa.
/// </remarks>
public sealed record CaratteristicheAla(
    /* S: superficie in pianta. */
    double Superficie,
    /* b: apertura proiettata in pianta. */
    double Apertura,
    /* AR = b^2 / S. */
    double Allungamento,
    /* MAC = (1/S) integrale di c^2 dy. */
    double CordaMediaAerodinamica,
    /* lambda = corda di estremita / corda di radice. */
    double Rastremazione)
{
    /// <summary>
    /// Calcola le grandezze di pianta, pannello per pannello.
    /// </summary>
    /// <remarks>
    /// Input: definizione dell'ala valida.
    /// Output: le caratteristiche. Per un trapezio con corde c0 e c1 e apertura in pianta
    /// bp = b cos(diedro):
    ///   S_i = bp (c0 + c1) / 2
    ///   integrale di c^2 dy = bp (c0^2 + c0 c1 + c1^2) / 3
    /// e la MAC dell'ala e il rapporto fra le somme dei due integrali.
    /// </remarks>
    public static CaratteristicheAla Calcola(DefinizioneAla ala)
    {
        double superficie = 0.0;
        double integraleCordaQuadra = 0.0;
        double apertura = 0.0;

        for (int i = 1; i < ala.NumeroSezioni; i++)
        {
            PannelloAla pannello = ala.Pannelli[i - 1];
            double c0 = ala.Corda(i - 1);
            double c1 = ala.Corda(i);
            double aperturaPianta = pannello.Apertura * Math.Cos(CalcolatoreSezioniAla.Radianti(pannello.DiedroGradi));

            superficie += aperturaPianta * (c0 + c1) / 2.0;
            integraleCordaQuadra += aperturaPianta * (c0 * c0 + c0 * c1 + c1 * c1) / 3.0;
            apertura += aperturaPianta;
        }

        /* Ala simmetrica: due semiali uguali. La MAC non cambia. */
        double fattore = ala.Simmetrica ? 2.0 : 1.0;
        superficie *= fattore;
        apertura *= fattore;

        return new CaratteristicheAla(
            superficie,
            apertura,
            apertura * apertura / superficie,
            fattore * integraleCordaQuadra / superficie,
            ala.Corda(ala.NumeroSezioni - 1) / ala.CordaRadice);
    }
}
