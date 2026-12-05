using System.Collections.Concurrent;
using System.Reflection;
using Grasshopper2.UI.Icon;

namespace AirCoDe2.ComponentiGH2.Infrastruttura;

/// <summary>
/// Carica le icone dei componenti AirCoDe dai PNG incorporati nell'assembly.
/// </summary>
/// <remarks>
/// Input: nome del file PNG incorporato sotto Icons/png, estensione compresa.
/// Output: istanza IIcon costruita una sola volta per nome e poi tenuta in cache.
/// Di ogni icona vengono cercate anche le varianti a risoluzione maggiore, con suffisso
/// "@48" e "@96", e consegnate insieme a Grasshopper 2 perche scelga la piu adatta allo
/// zoom corrente. La sorgente di verita sono gli SVG in Icons/svg, rasterizzati a queste
/// tre dimensioni. Se nessun PNG e leggibile restituisce null e Grasshopper 2 mostra le
/// iniziali del componente al posto dell'icona.
/// </remarks>
internal static class Icone
{
    private const string PrefissoRisorsa = "AirCoDe2.ComponentiGH2.Icons.png.";

    /// <summary>Suffissi delle varianti ad alta risoluzione, in ordine crescente.</summary>
    private static readonly string[] Varianti = ["", "@48", "@96"];

    private static readonly ConcurrentDictionary<string, IIcon?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Restituisce l'icona corrispondente al PNG incorporato indicato.
    /// </summary>
    /// <remarks>
    /// Input: nome del file di base, per esempio "profilo.png".
    /// Output: icona pronta per la proprieta IconInternal di un componente, oppure null
    /// se nessuna variante della risorsa esiste.
    /// </remarks>
    internal static IIcon? Carica(string? nomeFile)
    {
        if (string.IsNullOrWhiteSpace(nomeFile))
            return null;

        return Cache.GetOrAdd(nomeFile, CostruisciIcona);
    }

    /// <summary>
    /// Legge le varianti del PNG incorporato e le trasforma in una icona Grasshopper 2.
    /// </summary>
    /// <remarks>
    /// Input: nome del file di base. Output: icona costruita dai bitmap Eto disponibili,
    /// oppure null se nessuna variante esiste o se la decodifica fallisce.
    /// Ogni risorsa viene letta per intero in memoria prima di costruire il bitmap: su
    /// Windows un bitmap creato da uno stream lo rilegge in modo pigro al momento del
    /// disegno, e uno stream gia chiuso produce un'icona vuota senza sollevare eccezioni.
    /// </remarks>
    private static IIcon? CostruisciIcona(string nomeFile)
    {
        string radice = Path.GetFileNameWithoutExtension(nomeFile);
        string estensione = Path.GetExtension(nomeFile);
        Assembly assembly = typeof(Icone).Assembly;

        List<Eto.Drawing.Bitmap> bitmap = [];

        foreach (string variante in Varianti)
        {
            byte[]? contenuto = LeggiRisorsa(assembly, $"{PrefissoRisorsa}{radice}{variante}{estensione}");

            if (contenuto is null)
                continue;

            try
            {
                bitmap.Add(new Eto.Drawing.Bitmap(contenuto));
            }
            catch (Exception)
            {
                // Una variante illeggibile non deve impedire l'uso delle altre.
            }
        }

        return bitmap.Count == 0 ? null : AbstractIcon.FromBitmap([.. bitmap]);
    }

    /// <summary>
    /// Legge per intero una risorsa incorporata.
    /// </summary>
    /// <remarks>
    /// Input: assembly e nome completo della risorsa.
    /// Output: il contenuto in memoria, oppure null se la risorsa non esiste.
    /// </remarks>
    private static byte[]? LeggiRisorsa(Assembly assembly, string nomeRisorsa)
    {
        using Stream? flusso = assembly.GetManifestResourceStream(nomeRisorsa);

        if (flusso is null)
            return null;

        using MemoryStream memoria = new();
        flusso.CopyTo(memoria);
        return memoria.ToArray();
    }
}
