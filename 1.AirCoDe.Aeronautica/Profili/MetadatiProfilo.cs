namespace AirCoDe.Aeronautica.Profili;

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

    /// <summary>
    /// Vero se il file era gia a corda unitaria e il suo asse x e stato conservato come corda di riferimento.
    /// </summary>
    /// <remarks>
    /// Falso se il profilo e stato ruotato e scalato per portare LE in (0,0) e TE in (1,0).
    /// </remarks>
    public bool RiferimentoDelFile { get; init; }
}
