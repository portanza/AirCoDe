namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Incidenze di una scansione VSPAERO: da, a, numero di punti (passo costante, estremi compresi).
/// </summary>
/// <remarks>
/// Input: AlphaStart e AlphaEnd in gradi, AlphaNpts (ingressi di VSPAEROSweep, OpenVSP 3.57.1).
/// Output: valore immutabile. Con un solo punto conta solo DaGradi (VSPAERO usa AlphaStart).
/// </remarks>
public sealed record IntervalloIncidenze(double DaGradi, double AGradi, int Numero)
{
    /// <summary>
    /// Controlla che l'intervallo sia calcolabile.
    /// </summary>
    /// <remarks>Input: nessuno. Output: problemi in italiano, vuoti se l'intervallo e valido.</remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!double.IsFinite(DaGradi) || !double.IsFinite(AGradi))
            problemi.Add("Le incidenze devono essere numeri finiti.");
        if (Numero < 1)
            problemi.Add("Serve almeno un'incidenza.");
        else if (Numero > 1 && !(AGradi > DaGradi))
            problemi.Add("Con piu incidenze, l'incidenza finale deve superare quella iniziale.");
        return problemi;
    }
}
