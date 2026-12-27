using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Riferimenti;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// I piani delle centine (<see cref="PianiCentine"/>) nella terna di Rhino.
/// </summary>
/// <remarks>
/// Input: i piani del dominio. Output: piani di Rhino della semiala destra, sempre in metri; <see cref="Specchiato"/> da quelli della sinistra.
/// </remarks>
public sealed class GiacituraCentine(PianiCentine piani)
{
    /// <summary>Distanza di ogni sezione dalla radice, lungo l'apertura.</summary>
    public IReadOnlyList<double> Distanze => piani.Distanze;

    /// <summary>Il piano della centina a una distanza dalla radice: origine sulla linea dei fuochi, Z verso l'estremita.</summary>
    public Plane A(double distanza)
    {
        PianoCentina piano = piani.A(distanza);
        return new Plane(CostruttoreAla.PuntoRhino(piano.Punto), TerneVelivolo.DaVspARhino(piano.Normale).AlVettore3d());
    }

    /// <summary>Distanza della centina che passa per un punto della semiala destra.</summary>
    public double Distanza(Point3d punto) => piani.Distanza(TerneVelivolo.DaRhinoAVsp(punto.AlDominio()));

    /// <summary>Lo stesso piano sulla semiala sinistra, con Z ancora verso l'estremita.</summary>
    /// <remarks>Si specchiano punto e normale: specchiando l'intera terna la sua Z si girerebbe verso la radice.</remarks>
    public static Plane Specchiato(Plane piano)
        => new(new Point3d(-piano.OriginX, piano.OriginY, piano.OriginZ), new Vector3d(-piano.ZAxis.X, piano.ZAxis.Y, piano.ZAxis.Z));

    /// <summary>A che distanza dal piano di simmetria una retta orizzontale, lungo l'apertura, incontra un piano di centina.</summary>
    /// <remarks>Input: piano, quote della retta lungo Y e Z di Rhino, in metri. Vale per un'ala non ruotata; e la stessa sulle due semiali.</remarks>
    public static double IncontroOrizzontale(Plane piano, double y, double z)
        => Math.Abs(piano.OriginX - ((y - piano.OriginY) * piano.ZAxis.Y + (z - piano.OriginZ) * piano.ZAxis.Z) / piano.ZAxis.X);
}
