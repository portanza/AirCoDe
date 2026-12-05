namespace AirCoDe2.Aeronautica.Profili;

/// <summary>
/// Conserva le informazioni accessorie prodotte durante l'importazione di un profilo aerodinamico.
/// </summary>
/// <remarks>
/// Input: percorso, nome file, intestazione e conteggi raccolti dall'importatore. Output: metadati consultabili insieme al profilo importato.
/// </remarks>
public sealed class MetadatiProfilo
{
    public string? PercorsoFile { get; init; }

    public string? NomeFile { get; init; }

    public string? Intestazione { get; init; }

    public int RigheLette { get; init; }

    public int RigheCoordinate { get; init; }
}
