using System.Drawing;
using Rhino;
using Rhino.Display;
using Rhino.Render;

namespace AirCoDe.Geometria.Documento;

/// <summary>
/// Il materiale di rendering di un pezzo della struttura, con lo stesso nome del materiale di costruzione.
/// </summary>
/// <remarks>
/// Un materiale che nel documento c'e gia si riusa com'e: ritoccato dal pannello Materiali, resta cosi anche dopo i bake successivi.
/// </remarks>
public static class MaterialePezzo
{
    /// <summary>Ruvidita di un materiale nuovo: opaco, come legno e schiuma.</summary>
    private const double Ruvidita = 0.6;

    /// <summary>
    /// Il materiale con quel nome: quello del documento, altrimenti uno nuovo del colore dato.
    /// </summary>
    /// <remarks>Va chiamato dal thread dell'interfaccia. Output: null se non c'e e manca il colore, o se Rhino non lo crea.</remarks>
    public static RenderMaterial? Prendi(RhinoDoc documento, string nome, Color? colore)
    {
        if (documento.RenderMaterials.FirstOrDefault(materiale => materiale.Name == nome) is { } presente)
            return presente;
        if (colore is not { } tinta
            || RenderContent.Create(ContentUuids.PhysicallyBasedMaterialType, RenderContent.ShowContentChooserFlags.None, documento) is not RenderMaterial nuovo)
            return null;

        nuovo.BeginChange(RenderContent.ChangeContexts.Program);
        nuovo.Name = nome;
        nuovo.SetParameter("pbr-base-color", new Color4f(tinta));
        nuovo.SetParameter("pbr-roughness", Ruvidita);
        nuovo.EndChange();
        /* Create puo averlo gia messo nel documento: allora Add risponde di no, e si cerca per nome. */
        documento.RenderMaterials.Add(nuovo);
        return documento.RenderMaterials.FirstOrDefault(materiale => materiale.Name == nome);
    }
}
