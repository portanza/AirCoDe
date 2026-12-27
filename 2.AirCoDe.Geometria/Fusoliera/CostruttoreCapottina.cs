using AirCoDe.Aeronautica.Diagnostica;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Fusoliera;

/// <summary>
/// La fusoliera divisa dalla capottina: vetro, corpo senza vetro, bordo fra i due. Metri, terna Rhino.
/// </summary>
public sealed record CorpoConCapottina(IReadOnlyList<Brep> Vetro, IReadOnlyList<Brep> Corpo, IReadOnlyList<Curve> Bordo);

/// <summary>
/// Ricava la capottina dalla superficie della fusoliera e da una curva disegnata in vista laterale.
/// </summary>
/// <remarks>
/// Input: superficie in metri, terna Rhino (lunghezza lungo Y, naso a Y minima, Z in alto) e la curva del taglio, ovunque sia:
/// conta solo la sua proiezione sul piano di simmetria. Curva aperta: e vetro tutto cio che le sta sopra, fra i suoi
/// estremi. Curva chiusa: e vetro cio che sta dentro. La curva passa da parte a parte, uguale sui due fianchi.
/// Output: <see cref="CorpoConCapottina"/>; <see cref="Vano"/> da il solido del vano, con cui si aprono anche le ordinate.
/// </remarks>
public static class CostruttoreCapottina
{
    #region Vano: il solido sopra la curva

    /// <summary>
    /// Solido che attraversa la fusoliera e contiene tutto cio che sta sopra la curva (o dentro, se e chiusa).
    /// </summary>
    /// <remarks>
    /// Input: curva e ingombro della fusoliera, in metri. La curva aperta si chiude salendo in verticale dai suoi estremi fin
    /// sopra la fusoliera. Output: solido chiuso con le normali verso l'esterno, o null con l'errore.
    /// </remarks>
    public static Brep? Vano(Curve curva, BoundingBox ingombro, double tolleranza, IDiagnostica diagnostica)
    {
        double margine = 0.1 * ingombro.Diagonal.Length;
        Curve laterale = Curve.ProjectToPlane(curva, Plane.WorldYZ);
        if (laterale is null || !laterale.IsValid)
        {
            diagnostica.Errore("Cut Curve", "La curva non si proietta sul piano di simmetria: disegnala in vista laterale.");
            return null;
        }

        if (!laterale.IsClosed)
        {
            Point3d inizio = laterale.PointAtStart, fine = laterale.PointAtEnd;
            if (Math.Abs(fine.Y - inizio.Y) <= 10.0 * tolleranza)
            {
                diagnostica.Errore("Cut Curve", "La curva deve andare da un punto all'altro lungo la fusoliera, oppure essere chiusa.");
                return null;
            }
            double alto = Math.Max(ingombro.Max.Z, laterale.GetBoundingBox(true).Max.Z) + margine;
            Polyline sopra = [fine, new Point3d(0.0, fine.Y, alto), new Point3d(0.0, inizio.Y, alto), inizio];
            laterale = Curve.JoinCurves([laterale, sopra.ToPolylineCurve()], tolleranza) is [{ IsClosed: true } unita] ? unita : laterale;
        }

        double larghezza = ingombro.Max.X - ingombro.Min.X + 2.0 * margine;
        laterale.Translate(ingombro.Min.X - margine, 0.0, 0.0);
        Brep? solido = laterale.IsClosed ? Surface.CreateExtrusion(laterale, larghezza * Vector3d.XAxis)?.ToBrep().Chiuso(tolleranza) : null;
        if (solido is null)
        {
            diagnostica.Errore("Cut Curve", "La curva non chiude una zona: controlla che non si incroci e, se e aperta, che i suoi estremi siano i punti piu avanti e piu indietro.");
            return null;
        }
        return solido;
    }

    #endregion

    #region Vetro e corpo

    /// <summary>
    /// Divide la superficie della fusoliera in vetro e corpo.
    /// </summary>
    /// <remarks>Input: superficie e curva in metri, tolleranza in metri. Output: le due parti e il loro bordo comune, o null con l'errore.</remarks>
    public static CorpoConCapottina? Dividi(Brep fusoliera, Curve curva, double tolleranza, IDiagnostica diagnostica)
    {
        if (Vano(curva, fusoliera.GetBoundingBox(true), tolleranza, diagnostica) is not Brep vano)
            return null;

        /* Una copia: la fusoliera di chi chiama non si tocca. */
        fusoliera = fusoliera.DuplicateBrep().InFuori();
        Brep[] pezzi = fusoliera.Split(vano, tolleranza) ?? [];
        if (pezzi.Length < 2)
        {
            diagnostica.Errore("Cut Curve", "La curva non taglia la fusoliera: in vista laterale deve attraversarne il profilo, con gli estremi sul bordo superiore o oltre.");
            return null;
        }

        List<Brep> vetro = [], corpo = [];
        foreach (Brep pezzo in pezzi)
            (Dentro(pezzo, vano, tolleranza) ? vetro : corpo).Add(pezzo);
        if (vetro.Count == 0 || corpo.Count == 0)
        {
            diagnostica.Errore("Cut Curve", "Il taglio non separa un vetro dal resto della fusoliera: controlla la curva in vista laterale.");
            return null;
        }

        /* Una superficie aperta non ha un dentro: il verso delle normali si legge dalla forma, lontano dall'asse della fusoliera. */
        double mezzo = fusoliera.GetBoundingBox(true).Center.Z;
        foreach (Brep pezzo in vetro.Where(pezzo => !VersoFuori(pezzo, mezzo)))
            pezzo.Flip();

        Curve[] bordo = Curve.JoinCurves(vetro.SelectMany(pezzo => pezzo.DuplicateNakedEdgeCurves(true, true) ?? []), 10.0 * tolleranza);
        return new CorpoConCapottina(vetro, corpo, bordo);
    }

    /// <summary>
    /// Il vetro con il suo spessore, verso l'interno: un solido chiuso, che si puo stampare e che rifrange come quello vero.
    /// </summary>
    /// <remarks>
    /// Input: pezzo di vetro con le normali verso l'esterno, spessore in metri. Output: null se Rhino non lo costruisce con tre
    /// tolleranze; il volume deve essere area per spessore, entro il 5%.
    /// </remarks>
    public static Brep? Guscio(Brep vetro, double spessore, double tolleranza)
    {
        double atteso = vetro.GetArea() * spessore;
        foreach (double prova in new[] { tolleranza, 0.3 * tolleranza, 0.1 * tolleranza })
            if (Brep.CreateOffsetBrep(vetro, -spessore, true, false, prova, out _, out _) is [{ IsSolid: true, IsValid: true } solido]
                && Math.Abs(solido.InFuori().GetVolume() - atteso) < 0.05 * atteso)
                return solido;
        return null;
    }

    /// <summary>
    /// Un raccordo di Karman senza la parte che sta nel vano della capottina: il resto appartiene alla superficie della fusoliera.
    /// </summary>
    /// <remarks>Output: i pezzi che restano (il raccordo intero se il vano non lo tocca, nessuno se lo contiene tutto), o null se il taglio non riesce.</remarks>
    public static Brep[]? SenzaVano(Brep raccordo, Brep vano, double tolleranza)
    {
        if (!BoundingBox.Intersection(raccordo.GetBoundingBox(true), vano.GetBoundingBox(true)).IsValid
            || !Rhino.Geometry.Intersect.Intersection.BrepBrep(raccordo, vano, tolleranza, out Curve[] incroci, out _) || incroci.Length == 0)
            return Dentro(raccordo, vano, tolleranza) ? [] : [raccordo];
        foreach (double prova in new[] { tolleranza, 0.3 * tolleranza, 0.1 * tolleranza })
            if (raccordo.Split(vano, prova) is { Length: > 1 } pezzi)
                return [.. pezzi.Where(pezzo => !Dentro(pezzo, vano, tolleranza))];
        return null;
    }

    /// <summary>Vero se le normali del pezzo si allontanano dall'asse della fusoliera, che sta in x = 0 alla quota data.</summary>
    private static bool VersoFuori(Brep pezzo, double quotaAsse)
    {
        double somma = 0.0;
        foreach (Mesh mesh in Mesh.CreateFromBrep(pezzo, MeshingParameters.FastRenderMesh) ?? [])
        {
            mesh.FaceNormals.ComputeFaceNormals();
            for (int faccia = 0; faccia < mesh.Faces.Count; faccia++)
            {
                Point3d centro = mesh.Faces.GetFaceCenter(faccia);
                Vector3d verso = new(centro.X, 0.0, centro.Z - quotaAsse);
                if (verso.Unitize()) somma += verso * (Vector3d)mesh.FaceNormals[faccia];
            }
        }
        return somma >= 0.0;
    }

    /// <summary>
    /// Vero se il pezzo sta dentro il vano.
    /// </summary>
    /// <remarks>Il pezzo e gia tagliato dal vano, quindi sta tutto da una parte: si guardano i vertici della sua mesh, contando quelli non sul bordo.</remarks>
    private static bool Dentro(Brep pezzo, Brep vano, double tolleranza)
    {
        int dentro = 0, fuori = 0;
        foreach (Mesh mesh in Mesh.CreateFromBrep(pezzo, MeshingParameters.FastRenderMesh) ?? [])
            for (int faccia = 0; faccia < mesh.Faces.Count; faccia++)
                if (vano.IsPointInside(mesh.Faces.GetFaceCenter(faccia), tolleranza, true)) dentro++;
                else fuori++;
        return dentro > fuori;
    }

    #endregion
}
