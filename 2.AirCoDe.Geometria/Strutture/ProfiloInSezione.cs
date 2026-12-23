using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Strutture;

/// <summary>
/// Misure su un profilo gia collocato in una sezione dell'ala (o in una centina).
/// </summary>
/// <remarks>
/// Input: curva del profilo e piano della sezione con origine nel bordo d'entrata, X lungo
/// la corda, Y verso il dorso (come <c>PianiSezione</c> di Wing). Tutto in metri.
/// Output: punti e misure che servono a disporre la struttura: dorso e ventre a una data
/// frazione di corda, punto a meta spessore, parte di profilo dal bordo d'entrata in poi.
/// </remarks>
public static class ProfiloInSezione
{
    #region Chiusura del bordo d'uscita

    /// <summary>
    /// Il profilo come curva chiusa: se il bordo d'uscita e aperto (spessore al TE) lo si
    /// chiude con un segmento.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo. Output: curva chiusa (una copia; l'originale non cambia).
    /// Serve per fare le centine, che sono regioni piane chiuse.
    /// </remarks>
    public static Curve Chiuso(Curve profilo, double tolleranza)
    {
        if (profilo.IsClosed)
            return profilo.DuplicateCurve();

        Curve chiusura = new LineCurve(profilo.PointAtEnd, profilo.PointAtStart);
        Curve[] unite = Curve.JoinCurves([profilo, chiusura], tolleranza);
        return unite.Length == 1 ? unite[0] : profilo.DuplicateCurve();
    }

    #endregion

    #region Quote di dorso e ventre e punto a meta spessore

    /// <summary>
    /// Quote del dorso e del ventre a una posizione lungo la corda.
    /// </summary>
    /// <remarks>
    /// Input: profilo chiuso, piano della sezione, posizione x lungo la corda (metri, misurata
    /// dal bordo d'entrata), corda di riferimento per la lunghezza della retta di taglio.
    /// Output: y del dorso (massima) e del ventre (minima) nel piano; false se la retta
    /// perpendicolare alla corda in x non taglia il profilo in almeno due punti.
    /// </remarks>
    public static bool ProvaDorsoVentre(Curve profiloChiuso, Plane piano, double x, double corda, double tolleranza, out double yDorso, out double yVentre)
    {
        yDorso = double.NegativeInfinity;
        yVentre = double.PositiveInfinity;

        /* Retta di taglio perpendicolare alla corda, lunga quanto la corda sopra e sotto. */
        Point3d puntoCorda = piano.PointAt(x, 0.0);
        Line taglio = new(puntoCorda - piano.YAxis * corda, puntoCorda + piano.YAxis * corda);

        CurveIntersections? intersezioni = Intersection.CurveLine(profiloChiuso, taglio, tolleranza, tolleranza);
        if (intersezioni is null || intersezioni.Count < 2)
            return false;

        foreach (IntersectionEvent evento in intersezioni)
        {
            piano.ClosestParameter(evento.PointA, out _, out double y);
            yDorso = Math.Max(yDorso, y);
            yVentre = Math.Min(yVentre, y);
        }

        return yDorso > yVentre;
    }

    /// <summary>
    /// Punto a meta spessore del profilo a una frazione di corda (dove si mette l'asse del longherone).
    /// </summary>
    /// <remarks>
    /// Input: profilo chiuso, piano, frazione di corda x/c, corda. Output: il punto e lo
    /// spessore locale; false se la frazione cade fuori dal profilo.
    /// Idea presa da AutoWing (wingcad, A. Khmad, Apache 2.0): longherone centrato sulla
    /// linea di meta spessore.
    /// </remarks>
    public static bool ProvaMetaSpessore(Curve profiloChiuso, Plane piano, double frazioneCorda, double corda, double tolleranza, out Point3d punto, out double spessore)
    {
        punto = Point3d.Unset;
        spessore = 0.0;

        double x = frazioneCorda * corda;
        if (!ProvaDorsoVentre(profiloChiuso, piano, x, corda, tolleranza, out double yDorso, out double yVentre))
            return false;

        punto = piano.PointAt(x, 0.5 * (yDorso + yVentre));
        spessore = yDorso - yVentre;
        return true;
    }

    #endregion

    #region Contorno dal bordo d'entrata a una frazione di corda

    /// <summary>
    /// La parte di profilo che va dal dorso al ventre passando per il bordo d'entrata, fino a
    /// una frazione di corda (il contorno del rivestimento del cassone, per esempio).
    /// </summary>
    /// <remarks>
    /// Input: profilo chiuso, piano, frazione di corda (0, 1], corda.
    /// Output: la curva aperta (o il profilo intero se la frazione e 1); null se la frazione
    /// non taglia il profilo in due punti.
    /// Il bordo d'entrata e l'origine del piano: dei due tratti fra i tagli si tiene quello
    /// che gli passa piu vicino.
    /// </remarks>
    public static Curve? ParteAnteriore(Curve profiloChiuso, Plane piano, double frazioneCorda, double corda, double tolleranza)
    {
        if (frazioneCorda >= 1.0)
            return profiloChiuso.DuplicateCurve();

        Point3d puntoCorda = piano.PointAt(frazioneCorda * corda, 0.0);
        Line taglio = new(puntoCorda - piano.YAxis * corda, puntoCorda + piano.YAxis * corda);

        CurveIntersections? intersezioni = Intersection.CurveLine(profiloChiuso, taglio, tolleranza, tolleranza);
        if (intersezioni is null || intersezioni.Count != 2)
            return null;

        double primoTaglio = Math.Min(intersezioni[0].ParameterA, intersezioni[1].ParameterA);
        double secondoTaglio = Math.Max(intersezioni[0].ParameterA, intersezioni[1].ParameterA);

        /* Su una curva chiusa i due tratti sono [primoTaglio, secondoTaglio] e quello che attraversa la cucitura
           (Trim con intervallo decrescente). */
        Curve? interno = profiloChiuso.Trim(primoTaglio, secondoTaglio);
        Curve? esterno = profiloChiuso.Trim(secondoTaglio, primoTaglio);

        if (interno is null || esterno is null)
            return interno ?? esterno;

        interno.ClosestPoint(piano.Origin, out double parametroInterno);
        esterno.ClosestPoint(piano.Origin, out double parametroEsterno);

        return interno.PointAt(parametroInterno).DistanceTo(piano.Origin) <= esterno.PointAt(parametroEsterno).DistanceTo(piano.Origin)
            ? interno
            : esterno;
    }

    #endregion
}
