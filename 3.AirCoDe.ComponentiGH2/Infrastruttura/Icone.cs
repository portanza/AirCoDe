using System.Collections.Concurrent;
using System.Reflection;
using Grasshopper2.UI.Icon;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Carica le icone dei componenti dai PNG incorporati nell'assembly.
/// </summary>
/// <remarks>
/// Input: nome del file PNG incorporato sotto Icons/png, estensione compresa.
/// Output: istanza IIcon costruita una sola volta per nome e poi tenuta in cache, oppure
/// null se la risorsa manca o non e decodificabile. Con null Grasshopper 2 mostra le
/// iniziali del componente al posto dell'icona.
///
/// Di ogni icona si incorpora un solo PNG a 96 pixel, che Grasshopper riscala secondo lo
/// zoom. La via delle piu risoluzioni non e percorribile: AbstractIcon.FromBitmap accetta
/// un array, ma in questa beta rifiuta qualunque insieme di due o piu bitmap con
/// "All bitmaps must have the same width/height ratio", anche quando sono tutti quadrati.
/// Verificato dentro Rhino 9 con 24, 48 e 96 pixel, in ogni ordine e combinazione: uno
/// solo passa, due falliscono sempre.
///
/// La sorgente di verita restano gli SVG in Icons/svg.
/// </remarks>
internal static class Icone
{
    #region Prefisso delle risorse e icone gia costruite

    private const string PrefissoRisorsa = "AirCoDe.Icons.png.";

    private static readonly ConcurrentDictionary<string, IIcon?> Cache = new(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region Caricamento dei PNG incorporati

    /// <summary>
    /// Restituisce l'icona corrispondente al PNG incorporato indicato.
    /// </summary>
    /// <remarks>
    /// Input: nome del file, per esempio "profilo.png".
    /// Output: icona pronta per la proprieta IconInternal di un componente, oppure null.
    /// </remarks>
    internal static IIcon? Carica(string? nomeFile)
    {
        if (string.IsNullOrWhiteSpace(nomeFile))
            return null;

        return Cache.GetOrAdd(nomeFile, CostruisciIcona);
    }

    /// <summary>
    /// Legge il PNG incorporato e lo trasforma in una icona Grasshopper 2.
    /// </summary>
    /// <remarks>
    /// Input: nome del file incorporato. Output: icona costruita dal bitmap Eto, oppure
    /// null in caso di risorsa mancante o di errore. Tutto il percorso, lettura, decodifica
    /// e costruzione dell'icona, sta dentro un solo try: un'eccezione sollevata qui
    /// verrebbe altrimenti inghiottita da Grasshopper, che si limiterebbe a mostrare le
    /// iniziali senza dire cosa e andato storto.
    /// </remarks>
    private static IIcon? CostruisciIcona(string nomeFile)
    {
        try
        {
            Assembly assembly = typeof(Icone).Assembly;

            using Stream? flusso = assembly.GetManifestResourceStream(PrefissoRisorsa + nomeFile);

            if (flusso is null)
                return null;

            // La risorsa viene letta per intero: un bitmap costruito su uno stream lo
            // rilegge in modo pigro al momento del disegno, e lo stream sarebbe gia chiuso.
            using MemoryStream memoria = new();
            flusso.CopyTo(memoria);

            return AbstractIcon.FromBitmap(new Eto.Drawing.Bitmap(memoria.ToArray()));
        }
        catch (Exception)
        {
            return null;
        }
    }

    #endregion
}
