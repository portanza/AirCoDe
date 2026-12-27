using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Documento;

/// <summary>
/// Le curve disegnate in un livello di Rhino, pronte per un loft.
/// </summary>
/// <remarks>
/// Input: documento e percorso completo del livello, per esempio Velivolo::Fusoliera::Curve. Output: copie delle curve, in ordine
/// lungo la direzione in cui sono distanziate e tutte girate nello stesso verso; una firma che cambia quando nel livello si
/// aggiunge, si toglie o si modifica una curva.
/// Contano anche le curve nascoste e i livelli spenti: spegnere il livello serve solo a non vederle.
/// </remarks>
public static class CurveLivello
{
    #region Lettura dal documento

    /// <summary>Le curve del livello, in ordine; vuoto se il livello non c'e o non ne contiene.</summary>
    public static IReadOnlyList<Curve> Leggi(RhinoDoc documento, string livello)
        => InOrdine([.. Oggetti(documento, livello).Select(oggetto => oggetto.CurveGeometry?.DuplicateCurve()).OfType<Curve>().Where(curva => curva.IsValid)]);

    /// <summary>Identifica il contenuto del livello: Rhino da un numero nuovo a ogni oggetto modificato.</summary>
    public static string Firma(RhinoDoc documento, string livello)
        => string.Join(",", Oggetti(documento, livello).Select(oggetto => oggetto.RuntimeSerialNumber).Order());

    /// <summary>Gli oggetti curva che stanno proprio in quel livello, non nei suoi sottolivelli.</summary>
    private static IEnumerable<CurveObject> Oggetti(RhinoDoc documento, string livello)
    {
        int indice = documento.Layers.FindByFullPath(livello, -1);
        return indice < 0 ? [] : (documento.Objects.FindByLayer(documento.Layers[indice]) ?? []).OfType<CurveObject>().Where(oggetto => !oggetto.IsDeleted);
    }

    #endregion

    #region Ordine e verso delle curve

    /// <summary>
    /// Mette le curve in fila e le gira tutte come la prima.
    /// </summary>
    /// <remarks>
    /// La fila segue l'asse di Rhino lungo cui i centri sono piu distanti, da minimo a massimo. Una curva chiusa disegnata al
    /// contrario, o che comincia da un'altra parte, attorciglierebbe il loft: si inverte, e si sposta il suo inizio.
    /// </remarks>
    public static IReadOnlyList<Curve> InOrdine(IReadOnlyList<Curve> curve)
    {
        if (curve.Count < 2) return curve;

        Point3d[] centri = [.. curve.Select(curva => curva.GetBoundingBox(true).Center)];
        Vector3d diagonale = new BoundingBox(centri).Diagonal;
        int asse = diagonale.Y >= diagonale.X && diagonale.Y >= diagonale.Z ? 1 : diagonale.X >= diagonale.Z ? 0 : 2;
        (Curve Curva, Point3d Centro)[] fila = [.. curve.Zip(centri).OrderBy(coppia => coppia.Second[asse])];

        Vector3d normale = asse == 1 ? Vector3d.YAxis : asse == 0 ? Vector3d.XAxis : Vector3d.ZAxis;
        Plane frontale = new(Point3d.Origin, normale);
        Curve guida = fila[0].Curva;
        CurveOrientation verso = guida.ClosedCurveOrientation(frontale);
        Vector3d inizio = DalCentro(guida, fila[0].Centro, normale);
        foreach ((Curve curva, Point3d centro) in fila.Skip(1).Where(coppia => coppia.Curva.IsClosed && guida.IsClosed))
        {
            CurveOrientation suo = curva.ClosedCurveOrientation(frontale);
            if (suo != verso && suo != CurveOrientation.Undefined && verso != CurveOrientation.Undefined)
                curva.Reverse();
            if (Vector3d.VectorAngle(DalCentro(curva, centro, normale), inizio) > AngoloInizio)
                SpostaInizio(curva, centro, inizio);
        }
        return [.. fila.Select(coppia => coppia.Curva)];
    }

    /// <summary>Oltre questo angolo fra gli inizi di due sezioni il loft si torce: 20 gradi.</summary>
    private const double AngoloInizio = 20.0 * Math.PI / 180.0;

    /// <summary>Direzione dal centro della sezione al punto in cui la curva comincia, nel piano della sezione.</summary>
    private static Vector3d DalCentro(Curve curva, Point3d centro, Vector3d normale)
    {
        Vector3d direzione = curva.PointAtStart - centro;
        direzione -= direzione * normale * normale;
        direzione.Unitize();
        return direzione;
    }

    /// <summary>Fa cominciare una curva chiusa dove la incontra la semiretta che esce dal centro in quella direzione.</summary>
    private static void SpostaInizio(Curve curva, Point3d centro, Vector3d direzione)
    {
        Line raggio = new(centro, centro + direzione * curva.GetBoundingBox(true).Diagonal.Length);
        if (curva.ClosestPoints(raggio.ToNurbsCurve(), out Point3d incontro, out _) && curva.ClosestPoint(incontro, out double parametro))
            curva.ChangeClosedCurveSeam(parametro);
    }

    #endregion
}
