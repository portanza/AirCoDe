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
