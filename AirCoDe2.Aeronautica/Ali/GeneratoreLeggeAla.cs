using AirCoDe2.Aeronautica.Geometria;

namespace AirCoDe2.Aeronautica.Ali;

/// <summary>
/// Genera una legge geometrica di semiala a partire da apertura, freccia, diedro, corde e twist.
/// </summary>
/// <remarks>
/// Input: grandezze globali della semiala e numero di stazioni da distribuire sulla semiapertura.
/// Output: <see cref="LeggeAla"/> con punti di quarto di corda, corde locali, twist, piani impliciti e bordi d'entrata/uscita.
/// </remarks>
public sealed class GeneratoreLeggeAla
{
    /// <summary>
    /// Costruisce la distribuzione lineare di corda e twist lungo la linea del quarto di corda.
    /// </summary>
    /// <remarks>
    /// Input: apertura alare totale, freccia al quarto di corda, diedro, corda radice, corda estremita, twist radice/estremita e numero stazioni.
    /// Output: legge di semiala coerente con il riferimento al quarto di corda e pronta per essere convertita in geometria CAD.
    /// </remarks>
    public LeggeAla Genera(
        double aperturaAlare,
        double frecciaQuartiRadianti,
        double diedroRadianti,
        double cordaRadice,
        double cordaEstremita,
        double twistRadiceRadianti,
        double twistEstremitaRadianti,
        int numeroStazioni)
    {
        if (aperturaAlare <= CostantiNumeriche.TolleranzaGeometrica)
            throw new ArgumentOutOfRangeException(nameof(aperturaAlare), "L'apertura alare deve essere maggiore di zero.");

        if (cordaRadice <= CostantiNumeriche.TolleranzaGeometrica)
            throw new ArgumentOutOfRangeException(nameof(cordaRadice), "La corda di radice deve essere maggiore di zero.");

        if (cordaEstremita <= CostantiNumeriche.TolleranzaGeometrica)
            throw new ArgumentOutOfRangeException(nameof(cordaEstremita), "La corda di estremita deve essere maggiore di zero.");

        if (numeroStazioni < 2)
            throw new ArgumentOutOfRangeException(nameof(numeroStazioni), "La legge d'ala richiede almeno due stazioni.");

        double semiapertura = 0.5 * aperturaAlare;
        Punto3D puntoQuartoCordaRadice = new(0.0, 0.0, 0.0);
        Punto3D puntoQuartoCordaEstremita = new(
            semiapertura * Math.Tan(frecciaQuartiRadianti),
            semiapertura,
            semiapertura * Math.Tan(diedroRadianti));

        Vettore3D direzioneApertura = new Vettore3D(
            puntoQuartoCordaEstremita.X - puntoQuartoCordaRadice.X,
            puntoQuartoCordaEstremita.Y - puntoQuartoCordaRadice.Y,
            puntoQuartoCordaEstremita.Z - puntoQuartoCordaRadice.Z).Normalizza();

        List<StazioneAla> stazioni = new(numeroStazioni);

        for (int i = 0; i < numeroStazioni; i++)
        {
            double eta = (double)i / (numeroStazioni - 1);
            double coordinataApertura = eta * semiapertura;
            double cordaLocale = cordaRadice + eta * (cordaEstremita - cordaRadice);
            double twistLocale = twistRadiceRadianti + eta * (twistEstremitaRadianti - twistRadiceRadianti);

            Punto3D puntoQuartoCorda = new(
                puntoQuartoCordaRadice.X + eta * (puntoQuartoCordaEstremita.X - puntoQuartoCordaRadice.X),
                puntoQuartoCordaRadice.Y + eta * (puntoQuartoCordaEstremita.Y - puntoQuartoCordaRadice.Y),
                puntoQuartoCordaRadice.Z + eta * (puntoQuartoCordaEstremita.Z - puntoQuartoCordaRadice.Z));

            Vettore3D direzioneCorda = Vettore3D.AsseX.RuotaAttorno(direzioneApertura, twistLocale).Normalizza();
            Punto3D bordoEntrata = puntoQuartoCorda.Trasla(direzioneCorda, -0.25 * cordaLocale);
            Punto3D bordoUscita = puntoQuartoCorda.Trasla(direzioneCorda, 0.75 * cordaLocale);

            stazioni.Add(new StazioneAla(
                eta,
                coordinataApertura,
                puntoQuartoCorda,
                cordaLocale,
                twistLocale,
                direzioneCorda,
                direzioneApertura,
                bordoEntrata,
                bordoUscita));
        }

        return new LeggeAla(stazioni);
    }
}
