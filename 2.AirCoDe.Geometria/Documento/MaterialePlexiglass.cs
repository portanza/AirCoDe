using Rhino;
using Rhino.Display;
using Rhino.Render;

namespace AirCoDe.Geometria.Documento;

/// <summary>
/// Il plexiglass delle capottine come materiale di rendering di Rhino.
/// </summary>
/// <remarks>
/// Le capottine degli alianti sono di plexiglass (PMMA), non di vetro: indice di rifrazione 1.49 invece di 1.52, limpido, con una
/// leggerissima tinta. E il materiale Vetro di Rhino con questi valori; si ritocca dal pannello Materiali e i bake successivi lo
/// riusano com'e.
/// </remarks>
public static class MaterialePlexiglass
{
    /// <summary>Nome del materiale, nei metadati dei pezzi e nel documento Rhino.</summary>
    public const string Nome = "Plexiglass";

    /// <summary>Indice di rifrazione del PMMA.</summary>
    public const double IndiceRifrazione = 1.49;

    /// <summary>Densita del PMMA [kg/m3].</summary>
    public const double Densita = 1190.0;

    /// <summary>
    /// Il materiale nel documento: quello che c'e gia con questo nome, altrimenti uno nuovo.
    /// </summary>
    /// <remarks>Va chiamato dal thread dell'interfaccia. Output: null se Rhino non lo crea.</remarks>
    public static RenderMaterial? Prendi(RhinoDoc documento)
    {
        if (documento.RenderMaterials.FirstOrDefault(materiale => materiale.Name == Nome) is { } presente)
            return presente;
        if (RenderContent.Create(ContentUuids.GlassMaterialType, RenderContent.ShowContentChooserFlags.None, documento) is not RenderMaterial nuovo)
            return null;

        nuovo.BeginChange(RenderContent.ChangeContexts.Program);
        nuovo.Name = Nome;
        nuovo.SetParameter("color", new Color4f(0.94f, 0.97f, 0.98f, 1.0f));
        nuovo.SetParameter("clarity-amount", 1.0);
        nuovo.SetParameter("ior", IndiceRifrazione);
        nuovo.EndChange();
        /* Create puo averlo gia messo nel documento: allora Add risponde di no, e si cerca per nome. */
        documento.RenderMaterials.Add(nuovo);
        return documento.RenderMaterials.FirstOrDefault(materiale => materiale.Name == Nome);
    }
}
