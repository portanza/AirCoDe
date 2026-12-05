namespace AirCoDe2.Aeronautica;

/// <summary>
/// Raccoglie le tolleranze numeriche condivise dagli algoritmi aeronautici.
/// </summary>
/// <remarks>
/// Input: nessuno, espone solo costanti. Output: valori di tolleranza centralizzati per confronti geometrici e riconoscimento dei bordi.
/// </remarks>
public static class CostantiNumeriche
{
    /// <summary>
    /// Tolleranza geometrica predefinita per confronti tra coordinate normalizzate.
    /// </summary>
    public const double TolleranzaGeometrica = 1e-9;

    /// <summary>
    /// Tolleranza piu ampia per il riconoscimento dei bordi su dati rumorosi.
    /// </summary>
    public const double TolleranzaBordi = 1e-7;
}
