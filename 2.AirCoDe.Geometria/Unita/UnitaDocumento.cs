using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Unita;

/// <summary>
/// Passaggio fra i metri (unita dei dati e del dominio) e le unita del documento Rhino.
/// </summary>
/// <remarks>
/// Regola del plugin: gli ingressi di lunghezza si danno in metri, i calcoli (superfici,
/// allungamento, export OpenVSP) restano in metri, la geometria si disegna nelle unita del
/// documento moltiplicando per <see cref="UnMetro"/>. Cosi lo stesso file .ghz da la stessa
/// ala in un documento in metri e in uno in millimetri.
/// </remarks>
public static class UnitaDocumento
{
    /// <summary>
    /// Un metro espresso nelle unita del documento Rhino attivo (1000 in mm, 1 in m).
    /// Senza documento attivo vale 1.
    /// </summary>
    public static double UnMetro()
    {
        UnitSystem unitaModello = RhinoDoc.ActiveDoc?.ModelUnitSystem ?? UnitSystem.Meters;
        // UnitScale(da, a): fattore che converte una lunghezza dalle unita "da" alle unita "a".
        return RhinoMath.UnitScale(UnitSystem.Meters, unitaModello);
    }

    /// <summary>Scala attorno all'origine che porta la geometria dai metri alle unita del documento.</summary>
    public static Transform DaMetri() => Transform.Scale(Point3d.Origin, UnMetro());

    /// <summary>Scala attorno all'origine che porta la geometria dalle unita del documento ai metri.</summary>
    public static Transform AMetri() => Transform.Scale(Point3d.Origin, 1.0 / UnMetro());

    /// <summary>Copia di una geometria gia trasformata, per esempio portata in metri; l'originale non cambia.</summary>
    public static T CopiaTrasformata<T>(this T geometria, Transform scala) where T : GeometryBase
    {
        T copia = (T)geometria.Duplicate();
        copia.Transform(scala);
        return copia;
    }
}
