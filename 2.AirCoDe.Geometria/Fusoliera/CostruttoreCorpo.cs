using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Fusoliera;

/// <summary>
/// Le curve che danno la forma alla fusoliera. Metri, terna Rhino (lunghezza lungo Y, naso a Y minima, Z in alto).
/// </summary>
public sealed record ContorniFusoliera(
    /* Vista laterale: linea superiore, capottina compresa. */
    Curve Sopra,
    /* Vista laterale: linea inferiore. */
    Curve Sotto,
    /* Vista in pianta: meta larghezza, un fianco solo; vale la distanza dal piano di simmetria. */
    Curve Fianco,
    /* Vista laterale, facoltativa: a che altezza sta la larghezza massima; null = a meta. */
    Curve? LineaLarghezza = null);

/// <summary>
/// Costruisce la superficie della fusoliera da tre curve (sopra, sotto, fianco) o da sezioni disegnate per punti.
/// </summary>
/// <remarks>
/// Input: <see cref="ContorniFusoliera"/>, numero di sezioni, pienezza n delle sezioni. Output: un solido chiuso da dare a
/// <see cref="CostruttoreFusoliera"/>, alla capottina e alle ordinate.
///
/// Ogni sezione e fatta di due mezze superellissi, sopra e sotto la linea di larghezza massima:
///   |x / a|^n + |z / h|^n = 1,   a = meta larghezza, h = altezza della meta superiore o inferiore;
/// n = 2 da due mezze ellissi, n maggiore una sezione piu squadrata. Alla larghezza massima il fianco e verticale in tutte e
/// due le meta, quindi si uniscono senza spigolo.
/// Sezioni a coseno come in <see cref="CostruttoreFusoliera"/>, fitte a naso e coda. Dove sopra e sotto si incontrano la
/// fusoliera finisce a punta; dove no, con una faccia piana (una lama, se il fianco li arriva al piano di simmetria).
/// </remarks>
public static class CostruttoreCorpo
{
    #region Superficie dalle tre curve

    /// <summary>Sezioni predefinite: poche, cosi la superficie fra una e l'altra non oscilla.</summary>
    public const int SezioniPredefinite = 15;

    /// <summary>Punti di ogni sezione.</summary>
    private const int PuntiSezione = 32;

    /// <summary>Costruisce il corpo; null con l'errore se le curve non bastano. Lunghezze e tolleranza in metri.</summary>
    public static Brep? DaContorni(ContorniFusoliera contorni, int sezioni, double pienezza, double tolleranza, IDiagnostica diagnostica)
    {
        #region Tratto comune alle curve

        List<(string Nome, Curve Curva)> curve = [("Top", contorni.Sopra), ("Bottom", contorni.Sotto), ("Side", contorni.Fianco)];
        if (contorni.LineaLarghezza is { } linea)
            curve.Add(("Widest Line", linea));
        BoundingBox[] ingombri = [.. curve.Select(voce => voce.Curva.GetBoundingBox(true))];
        double naso = ingombri.Max(ingombro => ingombro.Min.Y), coda = ingombri.Min(ingombro => ingombro.Max.Y), lunghezza = coda - naso;
        if (!(lunghezza > 100.0 * tolleranza))
        {
            diagnostica.Errore("Curves", "Le curve non hanno un tratto in comune lungo l'asse Y di Rhino, l'asse della fusoliera.");
            return null;
        }
        for (int i = 0; i < curve.Count; i++)
            if (naso - ingombri[i].Min.Y > 0.01 * lunghezza || ingombri[i].Max.Y - coda > 0.01 * lunghezza)
                diagnostica.Avviso(curve[i].Nome, $"La curva e piu lunga delle altre: si usa solo il tratto comune, da y = {naso:0.###} a {coda:0.###} m.");

        #endregion

        #region Sezioni

        sezioni = Math.Max(5, sezioni);
        List<Curve> contorniSezione = [];
        Point3d puntaNaso = Point3d.Unset, puntaCoda = Point3d.Unset;
        for (int i = 0; i < sezioni; i++)
        {
            /* Agli estremi si legge un soffio dentro: li il piano sfiora le curve. */
            double y = naso + lunghezza / 2.0 * (1.0 - Math.Cos(Math.PI * i / (sezioni - 1)));
            double lettura = Math.Clamp(y, naso + 1e-6 * lunghezza, coda - 1e-6 * lunghezza);
            if (Altezza(contorni.Sopra, lettura, tolleranza, true) is not double sopra || Altezza(contorni.Sotto, lettura, tolleranza, false) is not double sotto
                || Larghezza(contorni.Fianco, lettura, tolleranza) is not double larghezza)
            {
                diagnostica.Errore("Curves", $"A y = {y:0.###} m manca una delle curve: ognuna deve andare dal naso alla coda senza interruzioni.");
                return null;
            }

            bool estremo = i == 0 || i == sezioni - 1;
            double minimo = 0.002 * lunghezza;
            if (estremo && sopra - sotto < minimo)
            {
                Point3d punta = new(0.0, y, 0.5 * (sopra + sotto));
                (puntaNaso, puntaCoda) = i == 0 ? (punta, puntaCoda) : (puntaNaso, punta);
                continue;
            }
            if (estremo && larghezza < 0.5 * minimo)
            {
                diagnostica.Avviso("Side", $"A y = {y:0.###} m la larghezza e nulla ma l'altezza no: li la fusoliera e una lama alta {sopra - sotto:0.###} m, larga {minimo * 1000.0:0} mm.");
                larghezza = 0.5 * minimo;
            }
            if (!(sopra - sotto > 1e-6 * lunghezza) || !(larghezza > 1e-6 * lunghezza))
            {
                diagnostica.Errore("Curves", $"A y = {y:0.###} m la sezione e nulla o rovesciata: sopra {sopra:0.###} m, sotto {sotto:0.###} m, meta larghezza {larghezza:0.###} m.");
                return null;
            }

            double centro = contorni.LineaLarghezza is { } altezza && Altezza(altezza, lettura, tolleranza, true) is double letta ? letta : 0.5 * (sopra + sotto);
            if (centro >= sopra || centro <= sotto)
            {
                diagnostica.Avviso("Widest Line", $"A y = {y:0.###} m la linea sta fuori dalla fusoliera: qui uso la meta.");
                centro = 0.5 * (sopra + sotto);
            }
            contorniSezione.Add(Sezione(y, larghezza, sopra, sotto, centro, pienezza));
        }

        #endregion

        return Solido(contorniSezione, puntaNaso, puntaCoda, tolleranza, diagnostica);
    }

    #endregion

    #region Superficie dalle sezioni disegnate

    /// <summary>Costruisce il corpo per le sezioni date, dal naso alla coda; estremita piatte. Lunghezze e tolleranza in metri.</summary>
    public static Brep? DaSezioni(IReadOnlyList<Curve> sezioni, double tolleranza, IDiagnostica diagnostica)
        => Solido(sezioni, Point3d.Unset, Point3d.Unset, tolleranza, diagnostica);

    /// <summary>Contorno chiuso di una sezione disegnata, sul piano verticale alla sua stazione. Metri, terna Rhino.</summary>
    public static Curve Contorno(SezioneDisegnata sezione)
        => NurbsCurve.Create(true, 3, sezione.PuntiControllo().Select(punto => new Point3d(punto.X, sezione.Stazione, punto.Y)));

    /// <summary>Superficie liscia per tutte le sezioni, chiusa alle estremita in un solido; null con l'errore se non si chiude.</summary>
    private static Brep? Solido(IReadOnlyList<Curve> sezioni, Point3d puntaNaso, Point3d puntaCoda, double tolleranza, IDiagnostica diagnostica)
    {
        Brep? corpo = Brep.CreateFromLoft(sezioni, puntaNaso, puntaCoda, LoftType.Normal, false) is [{ } unico] ? unico : null;
        corpo = corpo?.Chiuso(tolleranza);
        if (corpo is null || !corpo.IsValid)
        {
            diagnostica.Errore("Body", "La superficie della fusoliera non si chiude in un solido: prova un altro numero di sezioni.");
            return null;
        }
        return corpo;
    }

    #endregion

    #region Lettura delle curve e forma di una sezione

    /// <summary>Punti di una curva sul piano normale all'asse alla quota y.</summary>
    private static IEnumerable<Point3d> Punti(Curve curva, double y, double tolleranza)
        => (Intersection.CurvePlane(curva, new Plane(new Point3d(0.0, y, 0.0), Vector3d.YAxis), tolleranza) ?? Enumerable.Empty<IntersectionEvent>())
            .SelectMany(evento => new[] { evento.PointA, evento.PointA2 });

    /// <summary>Altezza della curva laterale a quota y: la piu alta o la piu bassa se la passa piu volte; null se non ci arriva.</summary>
    private static double? Altezza(Curve curva, double y, double tolleranza, bool massima)
    {
        double[] altezze = [.. Punti(curva, y, tolleranza).Select(punto => punto.Z)];
        return altezze.Length == 0 ? null : massima ? altezze.Max() : altezze.Min();
    }

    /// <summary>Meta larghezza a quota y: distanza della curva in pianta dal piano di simmetria; null se non ci arriva.</summary>
    private static double? Larghezza(Curve curva, double y, double tolleranza)
    {
        double[] distanze = [.. Punti(curva, y, tolleranza).Select(punto => Math.Abs(punto.X))];
        return distanze.Length == 0 ? null : distanze.Max();
    }

    /// <summary>
    /// Contorno chiuso di una sezione: due mezze superellissi unite alla larghezza massima.
    /// </summary>
    /// <remarks>
    /// x = a sgn(cos t) |cos t|^(2/n), z = h sgn(sin t) |sin t|^(2/n). Parte dalla sommita, per tutte le sezioni con gli stessi
    /// parametri: il loft unisce punti che si corrispondono.
    /// </remarks>
    private static Curve Sezione(double y, double larghezza, double sopra, double sotto, double centro, double pienezza)
    {
        static double Potenza(double valore, double esponente) => Math.Sign(valore) * Math.Pow(Math.Abs(valore), esponente);

        List<Point3d> punti = [];
        for (int k = 0; k < PuntiSezione; k++)
        {
            double angolo = Math.PI / 2.0 + 2.0 * Math.PI * k / PuntiSezione;
            double coseno = Math.Abs(Math.Cos(angolo)) < 1e-12 ? 0.0 : Math.Cos(angolo), seno = Math.Abs(Math.Sin(angolo)) < 1e-12 ? 0.0 : Math.Sin(angolo);
            punti.Add(new Point3d(larghezza * Potenza(coseno, 2.0 / pienezza), y, centro + (seno >= 0.0 ? sopra - centro : centro - sotto) * Potenza(seno, 2.0 / pienezza)));
        }
        punti.Add(punti[0]);
        return Curve.CreateInterpolatedCurve(punti, 3, CurveKnotStyle.UniformPeriodic);
    }

    #endregion
}
