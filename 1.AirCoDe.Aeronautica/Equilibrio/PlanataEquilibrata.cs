using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Planata equilibrata su una lista di velocita: curva in trim, punti notevoli, punto neutro a ogni velocita.
/// </summary>
/// <remarks>
/// E il risultato del componente Glide Trim e l'ingresso dei diagrammi equilibrati.
/// Input (<see cref="Calcola"/>): solutore (modello aerodinamico, limiti, gravita), massa [kg],
/// velocita vere [m/s], densita [kg/m3], ascissa del baricentro x_G [m, terna OpenVSP] facoltativa.
/// Output:
///   <see cref="Curva"/>: un <see cref="PuntoPlanata"/> per velocita, nell'ordine dato
///     (equazioni della sezione 6.3 degli appunti R19, gamma positivo in discesa);
///   <see cref="EfficienzaMassima"/>, <see cref="DiscesaMinima"/>: ottimi affinati fra la velocita
///     minima e la massima della lista (<see cref="SolutorePlanata.EfficienzaMassima"/>,
///     <see cref="SolutorePlanata.DiscesaMinima"/>), o della lista sola se le velocita sono meno di due;
///   <see cref="PuntiNeutri"/>: punto neutro e margine statico al delta_e di trim di ogni velocita
///     (<see cref="PuntoNeutro"/>, appunti 9.2-9.3), null dove il solutore non converge;
///   <see cref="Polare"/>: polare equilibrata interpolata sui punti ammissibili (<see cref="PolareEquilibrata"/>).
/// Tutto in SI; angoli in gradi tranne gamma, in radianti come in <see cref="PuntoPlanata"/>.
/// </remarks>
public sealed record PlanataEquilibrata(
    CurvaPlanata Curva,
    /* Massa [kg]. */
    double Massa,
    /* Densita dell'aria [kg/m3]. */
    double Densita,
    /* Accelerazione di gravita [m/s2] usata dal solutore. */
    double Gravita,
    /* Superficie di riferimento Sref [m2] del modello. */
    double SuperficieRiferimento,
    /* Corda di riferimento cref [m] del modello. */
    double CordaRiferimento,
    /* Limiti di ammissibilita usati (CLmax compreso). */
    LimitiPlanata Limiti,
    PuntoPlanata? EfficienzaMassima,
    PuntoPlanata? DiscesaMinima,
    /* Punto neutro per velocita, stesso ordine della curva; null dove il trim non converge. */
    IReadOnlyList<PuntoNeutro?> PuntiNeutri,
    /* Ascissa del baricentro x_G [m], terna OpenVSP; null se non data. */
    double? BaricentroX)
{
    /// <summary>Peso W = m g [N].</summary>
    public double Peso => Massa * Gravita;

    /// <summary>Carico alare W/S [N/m2] sulla superficie di riferimento.</summary>
    public double CaricoAlare => Peso / SuperficieRiferimento;

    /// <summary>
    /// Polare equilibrata interpolata sui punti ammissibili; null se sono meno di 3 o non bastano.
    /// </summary>
    public PolareEquilibrata? Polare
    {
        get
        {
            try
            {
                return PolareEquilibrata.DaPlanate(Curva.Punti);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Calcola la planata equilibrata alle velocita date.
    /// </summary>
    /// <remarks>
    /// Input: solutore, massa [kg] &gt; 0, velocita vere [m/s] tutte &gt; 0 (almeno una), densita
    /// [kg/m3] &gt; 0, x_G [m] facoltativo. Output: il risultato; lancia ArgumentException
    /// (problemi in italiano) se gli ingressi non vanno.
    /// </remarks>
    public static PlanataEquilibrata Calcola(SolutorePlanata solutore, double massa, IEnumerable<double> velocita,
        double densita, double? baricentroX = null)
    {
        ArgumentNullException.ThrowIfNull(solutore);
        ArgumentNullException.ThrowIfNull(velocita);
        double[] elenco = [.. velocita];
        List<string> problemi = [];
        if (!(massa > 0.0)) problemi.Add("La massa deve essere maggiore di zero.");
        if (!(densita > 0.0)) problemi.Add("La densita deve essere maggiore di zero.");
        if (elenco.Length == 0) problemi.Add("Serve almeno una velocita.");
        if (elenco.Any(v => !(v > 0.0) || !double.IsFinite(v))) problemi.Add("Le velocita devono essere numeri maggiori di zero.");
        if (baricentroX is double x && !double.IsFinite(x)) problemi.Add("L'ascissa del baricentro deve essere un numero.");
        if (problemi.Count > 0) throw new ArgumentException(string.Join(" ", problemi));

        CurvaPlanata curva = solutore.Curva(massa, elenco, densita);
        PuntoNeutro?[] puntiNeutri = [.. curva.Punti.Select(p => p.Convergente ? PuntoNeutro.AlTrim(solutore.Modello, p, baricentroX) : null)];

        PuntoPlanata? efficienzaMassima = curva.EfficienzaMassima, discesaMinima = curva.DiscesaMinima;
        double minima = elenco.Min(), massima = elenco.Max();
        if (massima > minima)
        {
            efficienzaMassima = Migliore(efficienzaMassima, solutore.EfficienzaMassima(massa, densita, minima, massima), p => -p.Efficienza);
            discesaMinima = Migliore(discesaMinima, solutore.DiscesaMinima(massa, densita, minima, massima), p => p.VelocitaDiscesa);
        }

        return new PlanataEquilibrata(curva, massa, densita, solutore.Gravita, solutore.Modello.SuperficieRiferimento,
            solutore.Modello.CordaRiferimento, solutore.Limiti, efficienzaMassima, discesaMinima, puntiNeutri, baricentroX);
    }

    /// <summary>Il migliore (obiettivo minimo) fra due punti ammissibili, ciascuno dei quali puo mancare.</summary>
    private static PuntoPlanata? Migliore(PuntoPlanata? a, PuntoPlanata? b, Func<PuntoPlanata, double> obiettivo)
    {
        if (a is null || !a.Ammissibile) return b is { Ammissibile: true } ? b : null;
        if (b is null || !b.Ammissibile) return a;
        return obiettivo(b) <= obiettivo(a) ? b : a;
    }

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Glide trim: {Curva.Ammissibili.Count}/{Curva.Punti.Count} admissible, m {Massa:0.#} kg, rho {Densita:0.#####} kg/m3"
           + (EfficienzaMassima is PuntoPlanata e ? $", E max {e.Efficienza:0.##} at {e.VelocitaVera * 3.6:0.#} km/h" : "")
           + (DiscesaMinima is PuntoPlanata z ? $", min sink {z.VelocitaDiscesa:0.###} m/s at {z.VelocitaVera * 3.6:0.#} km/h" : "");
}
