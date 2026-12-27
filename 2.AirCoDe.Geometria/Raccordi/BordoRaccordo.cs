using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Raccordi;

/// <summary>Un raccordo come serve alle ordinate: la sua superficie e la portante da cui esce. Metri, terna Rhino.</summary>
public sealed record RaccordoPerOrdinate(Brep Superficie, Brep Portante);

/// <summary>I raccordi di un Karman Fairing, da passare alla struttura della fusoliera con un solo filo.</summary>
public sealed record RaccordiPerOrdinate(IReadOnlyList<RaccordoPerOrdinate> Raccordi)
{
    public override string ToString() => $"Fairing Data: {Raccordi.Count} fairings";
}

/// <summary>
/// Allarga il contorno di un'ordinata fino alla pelle dei raccordi di Karman.
/// </summary>
/// <remarks>
/// Input: contorno chiuso della fusoliera a una quota y, raccordi. Output: contorno unico che dove c'e un raccordo ne segue la curva
/// fino all'ala e torna alla fusoliera lungo il dorso, o il ventre, dell'ala. Tutto nel piano normale a Y.
/// Metodo, per ogni raccordo:
/// 1. la sua sezione da uno o piu archi. Un arco che tocca la fusoliera da tutti e due i capi e davanti o dietro all'ala; uno con un
///    capo solo finisce sull'ala, e fa coppia con quello dall'altra parte dell'ala;
/// 2. arco, o coppia, si chiudono dentro la fusoliera: e la zona da aggiungere, a cui si toglie la sezione dell'ala;
/// 3. la zona si unisce al contorno.
/// L'ordinata ha uno spessore e l'ala cambia da una faccia all'altra: si toglie la sezione della faccia che lascia meno legno.
/// Il raccordo e tangente all'ala e alla fusoliera, quindi ai capi finirebbe in una lama: l'arco si ferma dove il legno sarebbe piu
/// sottile di <see cref="SpessoreMinimo"/>.
/// </remarks>
public static class BordoRaccordo
{
    #region Misure

    /// <summary>Spessore del legno a cui si ferma la punta verso l'ala [m].</summary>
    public const double SpessoreMinimo = 0.002;

    /// <summary>Quanto la zona aggiunta entra nella fusoliera, per unirsi al contorno [m].</summary>
    private const double Ingresso = 0.005;

    /// <summary>Punti in cui si misura ogni arco.</summary>
    private const int Passi = 240;

    #endregion

    #region Contorno allargato

    /// <summary>
    /// Il contorno allargato; quello di partenza se nessun raccordo passa di li.
    /// </summary>
    /// <remarks>Input: y del contorno e yAltra dell'altra faccia dell'ordinata. Riuscito = falso se un raccordo c'e ma non si unisce.
    /// Con una pelle la punta del legno resta piu spessa: poi il contorno va in dentro da tutte e due le parti.</remarks>
    public static Curve Allarga(Curve contorno, double y, double yAltra, IReadOnlyList<RaccordoPerOrdinate> raccordi, double pelle, double tolleranza, out bool riuscito)
    {
        riuscito = true;
        Plane piano = new(new Point3d(0.0, y, 0.0), Vector3d.YAxis);
        foreach (RaccordoPerOrdinate raccordo in raccordi)
        {
            BoundingBox ingombro = raccordo.Superficie.GetBoundingBox(true);
            if (y <= ingombro.Min.Y || y >= ingombro.Max.Y) continue;

            Curve[] archi = Sezione(raccordo.Superficie, piano, tolleranza), ala = [.. Sezione(raccordo.Portante, piano, tolleranza).Select(Chiusa).OfType<Curve>()];
            Curve[] alaDietro = [.. Sezione(raccordo.Portante, new Plane(new Point3d(0.0, yAltra, 0.0), Vector3d.YAxis), tolleranza).Select(Chiusa).OfType<Curve>()];
            foreach (Curve sezione in alaDietro) sezione.Translate(0.0, y - yAltra, 0.0);
            if (Zone(archi, contorno, ala, SpessoreMinimo + 2.0 * pelle, tolleranza) is not { } zone)
            {
                riuscito = false;
                continue;
            }
            foreach (Curve zona in zone)
            {
                /* Fra le parti possono esserci schegge staccate, oltre la punta: contano quelle che toccano la fusoliera. */
                Curve[]? parti = new[] { ala, alaDietro }
                    .Select(sezioni => Senza(zona, sezioni, tolleranza).Where(parte => Area(parte) > 1e-6 && Intersection.CurveCurve(parte, contorno, tolleranza, tolleranza) is { Count: > 1 }).ToArray())
                    .Where(resto => resto.Length > 0).MinBy(resto => resto.Sum(Area));
                if (parti is null) continue;

                double prima = Area(contorno), aggiunta = parti.Sum(Area);
                Curve? unito = (Curve.CreateBooleanUnion([contorno, .. parti], tolleranza) ?? []).Where(curva => curva.IsClosed).MaxBy(Area);
                if (unito is not null && Area(unito) > prima && Area(unito) < prima + aggiunta)
                    contorno = unito;
                else
                    riuscito = false;
            }
        }
        return contorno;
    }

    /// <summary>La zona senza le sezioni dell'ala.</summary>
    private static Curve[] Senza(Curve zona, Curve[] ala, double tolleranza)
        => ala.Length == 0 ? [zona] : Curve.CreateBooleanDifference(zona, ala, tolleranza) ?? [];

    #endregion

    #region Zone fra raccordo e fusoliera

    /// <summary>Le zone da aggiungere, chiuse dentro la fusoliera; null se un arco finisce sull'ala senza il suo compagno.</summary>
    private static List<Curve>? Zone(Curve[] archi, Curve contorno, Curve[] ala, double sottile, double tolleranza)
    {
        List<Curve> zone = [];
        List<Curve> versoAla = [];
        foreach (Curve arco in archi.Where(arco => !arco.IsClosed))
        {
            double inizio = Distanza(contorno, arco.PointAtStart), fine = Distanza(contorno, arco.PointAtEnd);
            bool inizioSulCorpo = inizio < SpessoreMinimo, fineSulCorpo = fine < SpessoreMinimo;
            if (!inizioSulCorpo && !fineSulCorpo) continue;

            Curve verso = arco.DuplicateCurve();
            if (!inizioSulCorpo) verso.Reverse();
            /* Staccato dalla fusoliera di poche tolleranze: li il contorno si attraversa di netto invece di sfiorarlo. */
            if (Accorcia(verso, punto => Distanza(contorno, punto) > 3.0 * tolleranza, dallInizio: true) is not { } staccato) continue;
            if (inizioSulCorpo && fineSulCorpo)
            {
                if (Accorcia(staccato, punto => Distanza(contorno, punto) > 3.0 * tolleranza, dallInizio: false) is { } intero
                    && Chiudi([intero], contorno) is { } zona)
                    zone.Add(zona);
            }
            else if (ala.Length > 0 && Accorcia(staccato, punto => ala.Min(sezione => Distanza(sezione, punto)) > sottile, dallInizio: false) is { } ramo)
                versoAla.Add(ramo);
        }

        if (versoAla.Count == 0) return zone;
        /* Con la punta piu sottile del minimo da una parte sola la zona non si chiude attorno all'ala. */
        if (versoAla.Count != 2) return null;
        versoAla[1].Reverse();
        if (Chiudi(versoAla, contorno) is { } attornoAllAla) zone.Add(attornoAllAla);
        return zone;
    }

    /// <summary>Unisce i rami in fila con segmenti e chiude la zona passando dentro la fusoliera.</summary>
    private static Curve? Chiudi(IReadOnlyList<Curve> rami, Curve contorno)
    {
        Point3d Dentro(Point3d punto)
        {
            contorno.ClosestPoint(punto, out double parametro);
            Vector3d verso = contorno.PointAt(parametro) - punto;
            return verso.Unitize() ? contorno.PointAt(parametro) + verso * Ingresso : punto;
        }

        PolyCurve zona = new();
        Point3d primo = Dentro(rami[0].PointAtStart), ultimo = Dentro(rami[^1].PointAtEnd), qui = primo;
        foreach (Curve ramo in rami)
        {
            zona.Append(new Line(qui, ramo.PointAtStart));
            zona.Append(ramo);
            qui = ramo.PointAtEnd;
        }
        zona.Append(new Line(qui, ultimo));
        zona.Append(new Line(ultimo, primo));
        return zona.IsClosed ? zona : null;
    }

    /// <summary>La curva da quando la condizione comincia a valere, contando da un capo; null se non vale mai.</summary>
    private static Curve? Accorcia(Curve curva, Func<Point3d, bool> vale, bool dallInizio)
    {
        Interval dominio = curva.Domain;
        for (int i = 0; i <= Passi; i++)
        {
            double parametro = dominio.ParameterAt(dallInizio ? i / (double)Passi : 1.0 - i / (double)Passi);
            if (vale(curva.PointAt(parametro)))
                return i == 0 ? curva : i >= Passi ? null : dallInizio ? curva.Trim(parametro, dominio.T1) : curva.Trim(dominio.T0, parametro);
        }
        return null;
    }

    #endregion

    #region Sezioni e distanze

    private static Curve[] Sezione(Brep superficie, Plane piano, double tolleranza)
        => Intersection.BrepPlane(superficie, piano, 0.1 * tolleranza, out Curve[] tratti, out _) && tratti is not null ? Curve.JoinCurves(tratti, 0.001) : [];

    /// <summary>La sezione dell'ala chiusa: con la radice aperta la chiude un segmento, che sta dentro la fusoliera.</summary>
    private static Curve? Chiusa(Curve sezione)
    {
        if (sezione.IsClosed) return sezione;
        return Curve.JoinCurves([sezione, new LineCurve(sezione.PointAtEnd, sezione.PointAtStart)], 0.001) is [{ IsClosed: true } chiusa] ? chiusa : null;
    }

    private static double Distanza(Curve curva, Point3d punto) => curva.ClosestPoint(punto, out double parametro) ? curva.PointAt(parametro).DistanceTo(punto) : double.PositiveInfinity;

    /// <summary>Area racchiusa da una curva piana e chiusa nel piano normale a Y; 0 se non e chiusa.</summary>
    /// <remarks>AreaMassProperties a volte non da niente anche su un contorno buono, con tratti molto corti: allora l'area si somma per punti, con un errore sotto un millesimo.</remarks>
    internal static double Area(Curve curva)
    {
        if (!curva.IsClosed) return 0.0;
        if (AreaMassProperties.Compute(curva) is { } misura) return misura.Area;
        if (curva.DivideByCount(4000, true) is not { Length: > 2 } parametri) return 0.0;
        Point3d[] punti = [.. parametri.Select(curva.PointAt)];
        return 0.5 * Math.Abs(punti.Select((punto, i) => (punto, dopo: punti[(i + 1) % punti.Length])).Sum(lato => lato.punto.X * lato.dopo.Z - lato.dopo.X * lato.punto.Z));
    }

    #endregion
}
