using AirCoDe.Aeronautica.Strutture;
using Grasshopper2.Data.Meta;
using Grasshopper2.Types.Colour;

namespace AirCoDe.Infrastruttura;

/// <summary>Colore dei materiali: passaggio da e verso Grasshopper 2.</summary>
internal static class Colori
{
    /// <summary>Colore di Grasshopper come colore del materiale (sRGB, 0-255; la trasparenza si ignora).</summary>
    internal static ColoreMateriale DaGrasshopper(Colour colore)
    {
        Eto.Drawing.Color coloreEto = colore.ToEto();
        return new ColoreMateriale((byte)coloreEto.Rb, (byte)coloreEto.Gb, (byte)coloreEto.Bb);
    }

    /// <summary>
    /// Metadati di un disegno colorato, anche trasparente.
    /// </summary>
    /// <remarks>
    /// Input: colore, opacita da 0 a 1. Vale per linee e mesh senza colori ai vertici: su quelli la trasparenza non si applica.
    /// Un Assign Display a valle puo cambiarli.
    /// </remarks>
    internal static MetaData ConColore(this MetaData dati, System.Drawing.Color colore, double opacita = 1.0)
    {
        Eto.Drawing.Color tinta = Eto.Drawing.Color.FromArgb(colore.R, colore.G, colore.B, (int)Math.Round(255.0 * Math.Clamp(opacita, 0.0, 1.0)));
        return dati.Add(StandardNames.Display.Colour, tinta).Add(StandardNames.Display.Diffuse, Colour.FromEto(tinta));
    }

    /// <summary>
    /// Metadati di una banda colorata: tinta, trasparenza e nessun bordo.
    /// </summary>
    /// <remarks>
    /// Input: colore, opacita da 0 a 1. Senza lo spessore zero Grasshopper disegna in nero il bordo di ogni faccia: su bande fatte
    /// di tante strisce sottili si vedono solo righe e il colore sparisce.
    /// </remarks>
    internal static MetaData Banda(System.Drawing.Color colore, double opacita) => MetaData.Empty.ConColore(colore, opacita)
        .Add(StandardNames.Display.WeldedThickness, 0.0)
        .Add(StandardNames.Display.UnweldedThickness, 0.0)
        .Add(StandardNames.Display.NakedThickness, 0.0);

    /// <summary>
    /// Metadati con cui Grasshopper disegna la geometria del colore del materiale, e Rhino la colora al bake.
    /// </summary>
    /// <remarks>Sono quelli di Assign Display: un componente a valle puo cambiarli. Senza colore non cambia nulla.</remarks>
    internal static MetaData ConColore(this MetaData dati, ColoreMateriale? colore)
    {
        if (colore is not { } coloreMateriale) return dati;
        Colour tinta = Colour.FromEto(Eto.Drawing.Color.FromArgb(coloreMateriale.R, coloreMateriale.G, coloreMateriale.B));
        return dati.Add(StandardNames.Display.Diffuse, tinta).Add(StandardNames.Rhino.Colour, tinta);
    }
}
