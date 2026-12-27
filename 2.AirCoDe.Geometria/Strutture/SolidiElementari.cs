using Rhino.Geometry;

namespace AirCoDe.Geometria.Strutture;

/// <summary>
/// Le forme semplici di cui sono fatti i pezzi: cilindro, tubo, prisma, estrusione, solido forato.
/// </summary>
/// <remarks>Misure in metri. Ogni metodo rende un solido chiuso, o null se Rhino non lo costruisce.</remarks>
internal static class SolidiElementari
{
    #region Cilindro e tubo

    /// <summary>Cilindro pieno attorno a un asse; null se non riesce.</summary>
    internal static Brep? Cilindro(Line asse, double raggio)
        => new Cylinder(new Circle(new Plane(asse.From, asse.Direction), raggio), asse.Length).ToBrep(true, true) is { IsSolid: true } solido ? solido.InFuori() : null;

    /// <summary>Tubo attorno a un asse, dati i due raggi; null se non riesce.</summary>
    internal static Brep? Tubo(Line asse, double esterno, double interno, double tolleranza)
    {
        /* Il vuoto va oltre i due capi, se no le sue facce coincidono con quelle del pieno. */
        Line lungo = new(asse.From - asse.UnitTangent * esterno, asse.To + asse.UnitTangent * esterno);
        if (Cilindro(asse, esterno) is not { } pieno || Cilindro(lungo, interno) is not { } vuoto) return null;
        return Brep.CreateBooleanDifference([pieno], [vuoto], tolleranza) is [{ IsSolid: true, IsValid: true } tubo] ? tubo : null;
    }

    /// <summary>Solido di rivoluzione a segmenti diritti; null se non riesce.</summary>
    /// <remarks>Input: origine e verso unitario dell'asse; distanze lungo l'asse e raggi [m]: il profilo comincia e finisce sull'asse, cioe con raggio zero.</remarks>
    internal static Brep? Tornito(Point3d da, Vector3d asse, IReadOnlyList<(double Lungo, double Raggio)> profilo)
    {
        Plane piano = new(da, asse);
        Polyline contorno = new(profilo.Select(voce => da + piano.ZAxis * voce.Lungo + piano.XAxis * voce.Raggio));
        if (RevSurface.Create(contorno, new Line(da, asse, 1.0)) is not { } giro || Brep.CreateFromRevSurface(giro, false, false) is not { } solido)
            return null;
        solido.Faces.SplitKinkyFaces(0.01, true);
        return solido is { IsSolid: true, IsValid: true } ? solido.InFuori() : null;
    }

    #endregion

    #region Estrusioni e fori

    /// <summary>Prisma verticale. Input: pianta (x, y), quota del centro e altezza [m]. Output: solido chiuso, o null.</summary>
    internal static Brep? Prisma(Point2d[] pianta, double z, double altezza, double tolleranza)
    {
        Point3d[] punti = [.. pianta.Select(punto => new Point3d(punto.X, punto.Y, z - 0.5 * altezza))];
        return Estruso([new PolylineCurve([.. punti, punti[0]])], Vector3d.ZAxis * altezza, tolleranza);
    }

    /// <summary>Solido estruso da contorni piani e chiusi, prima quello esterno e poi i fori; null se non riesce.</summary>
    internal static Brep? Estruso(Curve[] contorni, Vector3d direzione, double tolleranza)
    {
        if (Brep.CreatePlanarBreps(contorni, tolleranza) is not [{ Faces.Count: 1 } lastra])
            return null;
        Point3d inizio = contorni[0].PointAtStart;
        Brep? solido = lastra.Faces[0].CreateExtrusion(new LineCurve(inizio, inizio + direzione), true);
        if (solido is not { IsSolid: true })
            return null;
        /* L'estrusione tiene unito il contorno in una faccia sola con spigoli vivi: Rhino la vuole divisa. */
        solido.Faces.SplitKinkyFaces(0.01, true);
        return solido.InFuori();
    }

    /// <summary>Un solido con i fori che lo toccano; null se il taglio non da un solido solo.</summary>
    internal static Brep? Forato(Brep pieno, Brep?[] fori, double tolleranza)
    {
        BoundingBox posto = pieno.GetBoundingBox(true);
        Brep[] suoi = [.. fori.OfType<Brep>().Where(foro => BoundingBox.Intersection(foro.GetBoundingBox(true), posto).IsValid)];
        return Brep.CreateBooleanDifference([pieno], suoi, tolleranza) is [{ IsSolid: true, IsValid: true } forato] ? forato : null;
    }

    #endregion
}
