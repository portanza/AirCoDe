using AirCoDe2.Aeronautica.Geometria;
using Rhino.Geometry;

namespace AirCoDe2.Geometria;

/// <summary>
/// Converte i tipi geometrici del dominio aeronautico nei corrispondenti tipi RhinoCommon.
/// </summary>
/// <remarks>
/// Input: punti e vettori del progetto AirCoDe2.Aeronautica, che non conosce Rhino.
/// Output: i corrispondenti Point3d, Point2d e Vector3d. E l'unico punto di passaggio fra
/// il modello di dominio e la geometria di Rhino, cosi la conversione non viene riscritta
/// dentro ogni componente.
/// </remarks>
public static class Conversioni
{
    /// <summary>Converte un punto tridimensionale del dominio in un Point3d di Rhino.</summary>
    /// <remarks>Input: punto del dominio. Output: punto Rhino con le stesse coordinate.</remarks>
    public static Point3d AlPunto3d(this Punto3D punto) => new(punto.X, punto.Y, punto.Z);

    /// <summary>Converte un punto bidimensionale del dominio in un Point2d di Rhino.</summary>
    /// <remarks>Input: punto del dominio. Output: punto Rhino con le stesse coordinate.</remarks>
    public static Point2d AlPunto2d(this Punto2D punto) => new(punto.X, punto.Y);

    /// <summary>Converte un vettore del dominio in un Vector3d di Rhino.</summary>
    /// <remarks>Input: vettore del dominio. Output: vettore Rhino con le stesse componenti.</remarks>
    public static Vector3d AlVettore3d(this Vettore3D vettore) => new(vettore.X, vettore.Y, vettore.Z);

    /// <summary>Converte un Point3d di Rhino nel punto tridimensionale del dominio.</summary>
    /// <remarks>Input: punto Rhino. Output: punto del dominio con le stesse coordinate.</remarks>
    public static Punto3D AlPunto3D(this Point3d punto) => new(punto.X, punto.Y, punto.Z);

    /// <summary>Converte un Vector3d di Rhino nel vettore del dominio.</summary>
    /// <remarks>Input: vettore Rhino. Output: vettore del dominio con le stesse componenti.</remarks>
    public static Vettore3D AlVettore3D(this Vector3d vettore) => new(vettore.X, vettore.Y, vettore.Z);
}
