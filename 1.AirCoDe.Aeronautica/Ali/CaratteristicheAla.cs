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
    /// Calcola le grandezze di pianta, tratto per tratto.
    /// </summary>
    /// <remarks>
    /// Input: definizione dell'ala valida.
    /// Output: le caratteristiche. Per un trapezio con corde c0 (interna) e c1 (esterna) e apertura in pianta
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
            TrattoAla tratto = ala.Tratti[i - 1];
            double cordaInterna = ala.Corda(i - 1);
            double cordaEsterna = ala.Corda(i);
            double aperturaPianta = tratto.Apertura * Math.Cos(CalcolatoreSezioniAla.Radianti(tratto.DiedroGradi));

            superficie += aperturaPianta * (cordaInterna + cordaEsterna) / 2.0;
            integraleCordaQuadra += aperturaPianta * (cordaInterna * cordaInterna + cordaInterna * cordaEsterna + cordaEsterna * cordaEsterna) / 3.0;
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
