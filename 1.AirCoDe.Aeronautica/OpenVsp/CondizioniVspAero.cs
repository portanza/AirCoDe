namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Condizioni di volo di un calcolo VSPAERO a un solo punto.
/// </summary>
/// <remarks>
/// Input: incidenza in gradi (angolo d'attacco della corrente rispetto agli assi del
/// modello, AlphaStart di VSPAERO) e numero di Mach (MachStart).
/// Output: valore immutabile, usato da <see cref="ScrittoreScriptVspAero"/>.
/// Il Mach entra nella correzione di compressibilita del solutore; per un aliante
/// (V circa 30 m/s) vale circa 0.1, il valore di default degli esempi OpenVSP.
/// </remarks>
public sealed record CondizioniVspAero(
    /* Alpha: angolo d'attacco in gradi, positivo cabra. */
    double IncidenzaGradi,
    /* Mach della corrente indisturbata. */
    double Mach);
