namespace AirCoDe2.Aeronautica.Ali;

/// <summary>
/// Contiene la distribuzione geometrica di una semiala.
/// </summary>
/// <remarks>
/// Input: elenco ordinato di stazioni generate dalla radice all'estremita.
/// Output: oggetto di dominio riutilizzabile per costruzione CAD, verifiche geometriche e futuri calcoli aerodinamici.
/// </remarks>
public sealed class LeggeAla
{
    /// <summary>
    /// Inizializza una legge d'ala con le stazioni gia calcolate.
    /// </summary>
    /// <remarks>
    /// Input: sequenza di stazioni. Output: legge validata con almeno due sezioni.
    /// </remarks>
    public LeggeAla(IReadOnlyList<StazioneAla> stazioni)
    {
        if (stazioni.Count < 2)
            throw new ArgumentException("La legge d'ala richiede almeno due stazioni.", nameof(stazioni));

        Stazioni = stazioni;
    }

    /// <summary>
    /// Stazioni della semiala ordinate da radice a estremita.
    /// </summary>
    public IReadOnlyList<StazioneAla> Stazioni { get; }
}
