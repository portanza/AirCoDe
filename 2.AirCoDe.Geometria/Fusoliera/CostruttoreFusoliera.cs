using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Ali;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Fusoliera;

/// <summary>
/// Ricava la definizione della fusoliera (<see cref="DefinizioneFusoliera"/>) da una superficie o da curve di sezione.
/// </summary>
/// <remarks>
/// Input: geometria in METRI nella terna di Rhino (il componente la porta in metri con
/// UnitaDocumento.AMetri): una superficie gia convertita da Grasshopper (Brep chiuso o aperto,
/// per esempio da una SubD), oppure curve di sezione piane, chiuse, normali all'asse.
/// Output: definizione in terna OpenVSP, metri; le curve delle sezioni per il disegno con
/// <see cref="CurveSezioni"/>.
///
/// Asse longitudinale: +Y di Rhino (verso coda), cioe X di OpenVSP (TerneVelivolo: X_vsp = Y_rhino,
/// Y_vsp = -X_rhino, Z_vsp = Z_rhino). Le sezioni sono tagli con piani normali a Y.
/// Le conversioni geometriche (SubD, mesh) restano a Grasshopper: qui arrivano solo Brep e curve.
/// </remarks>
public static class CostruttoreFusoliera
{
    #region Suddivisione predefinita della fusoliera

    /// <summary>Stazioni predefinite lungo l'asse, naso e coda compresi.</summary>
    public const int StazioniPredefinite = 25;

    /// <summary>Punti predefiniti per sezione.</summary>
    public const int PuntiPredefiniti = 40;

    /// <summary>Distanza dal naso e dalla coda del taglio che trova la punta, in frazione della lunghezza.</summary>
    public const double FrazionePunta = 1e-3;

    /// <summary>Stazioni in piu su ogni tratto da infittire, e distanza minima [m] fra due stazioni.</summary>
    private const int StazioniTratto = 9;
    private const double DistanzaMinima = 0.005;

    /// <summary>Quanto la prima e l'ultima stazione di un tratto stanno dentro i suoi estremi, in frazione: li il piano sarebbe tangente al bordo del bozzo.</summary>
    private const double MargineTratto = 0.01;

    /// <summary>
    /// Precisione dei tagli [m], quella di un documento in millimetri: con 1 mm, vicino a dove comincia una faccia piana, Rhino ne perde un pezzo e
    /// la sezione resta aperta (sul foro della ruota dell'MDM-01, a 0.66 mm dal bordo, mancavano 15.6 mm).
    /// </summary>
    private const double PrecisioneTaglio = 1e-5;

    #endregion

    #region Fusoliera dalla superficie

    /// <summary>
    /// Taglia la superficie con N piani normali all'asse e campiona ogni sezione in M punti.
    /// </summary>
    /// <remarks>
    /// Input: nome; superficie in metri, terna di Rhino; N stazioni (almeno 3, naso e coda compresi);
    /// M punti per sezione (almeno 8); tolleranza in metri; diagnostica; fitti = tratti lungo Y dove la forma cambia in fretta, come i bozzi
    /// delle ruote, che prendono <see cref="StazioniTratto"/> stazioni in piu.
    /// Output: definizione, oppure null con l'errore se una sezione intermedia non e una curva chiusa.
    ///
    /// Lunghezza ed estremi: dal riquadro della superficie lungo Y (naso = Y minimo, coda = Y massimo).
    /// Stazioni a coseno, x_i = L/2 (1 - cos(pi i / (N-1))): fitte vicino al naso e alla coda, dove la
    /// sezione cambia in fretta (stesso criterio dei punti di Chebyshev-Lobatto).
    /// Estremi: se la superficie e chiusa a quell'estremo (nessun bordo libero li vicino) la sezione
    /// e un punto, la punta, preso nel centro dell'area del taglio a <see cref="FrazionePunta"/> L
    /// dall'estremo; se e aperta (bordo libero), la sezione e il taglio stesso, assegnato all'estremo.
    /// Ogni sezione intermedia: curve del taglio unite; se i contorni chiusi sono piu di uno si tiene
    /// il piu grande (avviso). Campionamento a passo d'arco costante (DivideByCount).
    /// L'asse passa per il centro della punta del naso (o della prima sezione se il naso e aperto).
    /// </remarks>
    public static DefinizioneFusoliera? DaCorpo(string nome, Brep corpo, int stazioni, int puntiSezione, double tolleranza, IDiagnostica diagnostica, IReadOnlyList<Interval>? fitti = null)
    {
        if (corpo is null || !corpo.IsValid)
        {
            diagnostica.Errore("Body", "La superficie non e valida.");
            return null;
        }

        BoundingBox riquadro = corpo.GetBoundingBox(true);
        double yNaso = riquadro.Min.Y, lunghezza = riquadro.Max.Y - riquadro.Min.Y;
        if (!(lunghezza > 10.0 * tolleranza))
        {
            diagnostica.Errore("Body", "La superficie non ha lunghezza lungo l'asse Y di Rhino (asse della fusoliera).");
            return null;
        }

        stazioni = Math.Max(3, stazioni);
        puntiSezione = Math.Max(8, puntiSezione);

        double vicino = FrazionePunta * lunghezza;
        (bool nasoAperto, bool codaAperta) = EstremiAperti(corpo);

        #region Posizione delle stazioni

        List<double> posizioni = [.. Enumerable.Range(0, stazioni).Select(i => i == stazioni - 1 ? lunghezza : lunghezza / 2.0 * (1.0 - Math.Cos(Math.PI * i / (stazioni - 1))))];
        foreach (double x in (fitti ?? []).SelectMany(tratto => Enumerable.Range(0, StazioniTratto).Select(i => tratto.ParameterAt(MargineTratto + (1.0 - 2.0 * MargineTratto) * i / (StazioniTratto - 1.0)) - yNaso)))
            if (x > 0.0 && x < lunghezza && posizioni.All(altra => Math.Abs(altra - x) > DistanzaMinima)) posizioni.Add(x);
        posizioni.Sort();

        #endregion

        #region Tagli in coordinate di Rhino

        /* I bozzi delle ruote sono uniti alla fusoliera con la loro tolleranza: i pezzi di un taglio possono distare altrettanto. */
        double unione = fitti is null ? 2.0 * tolleranza : Math.Max(2.0 * tolleranza, 2.0 * CostruttoreRuote.TolleranzaUnione);
        /* Per ogni stazione: il contorno (null = punta) e il centro (punta o centro del contorno). */
        List<(double X, Curve? Contorno, Point3d Centro)> tagli = [];
        for (int i = 0; i < posizioni.Count; i++)
        {
            bool estremo = i == 0 || i == posizioni.Count - 1;
            double x = posizioni[i];
            double xTaglio = !estremo ? x : (i == 0 ? vicino : lunghezza - vicino);

            Curve? contorno = Taglio(corpo, yNaso + xTaglio, Math.Min(tolleranza, PrecisioneTaglio), diagnostica, unione);
            if (contorno is null)
            {
                diagnostica.Errore("Body", $"Il taglio a {xTaglio:0.###} m dal naso non da una curva chiusa: la superficie deve essere un corpo intero (non una meta) attorno all'asse Y.");
                return null;
            }

            Point3d centro = AreaMassProperties.Compute(contorno)?.Centroid ?? contorno.GetBoundingBox(true).Center;
            bool punta = estremo && !(i == 0 ? nasoAperto : codaAperta);
            tagli.Add((x, punta ? null : contorno, new Point3d(centro.X, yNaso + x, centro.Z)));
        }

        #endregion

        #region Terna OpenVSP: naso, sezioni

        Punto3D naso = TerneVelivolo.DaRhinoAVsp(new Punto3D(tagli[0].Centro.X, yNaso, tagli[0].Centro.Z));
        List<SezioneFusoliera> sezioni = [];
        foreach ((double x, Curve? contorno, Point3d centro) in tagli)
        {
            IEnumerable<Point3d> puntiRhino = contorno is null ? [centro] : Campiona(contorno, puntiSezione);
            sezioni.Add(new SezioneFusoliera(x, [.. puntiRhino.Select(punto => PuntoSezione(punto, naso))]));
        }

        #endregion

        DefinizioneFusoliera fusoliera = new(nome, naso, lunghezza, sezioni);
        return Controlla(fusoliera, diagnostica);
    }

    /// <summary>Una faccia piana all'estremo conta se e almeno questa frazione della sezione piu grande; piu piccola e una punta smussata.</summary>
    private const double FrazioneFacciaPiana = 0.1;

    /// <summary>Dice se la superficie finisce tronca al naso (Y minima) e alla coda (Y massima): con un bordo libero o con una faccia piana.</summary>
    /// <remarks>
    /// Input: corpo; latoMinimo [m] = quanto deve essere larga almeno la faccia piana, dal lato stretto. Null = si confronta con la sezione
    /// piu grande, come serve a OpenVSP; la struttura da invece la misura con cui un'ordinata di chiusura si puo costruire.
    /// </remarks>
    internal static (bool Naso, bool Coda) EstremiAperti(Brep corpo, double? latoMinimo = null)
    {
        BoundingBox riquadro = corpo.GetBoundingBox(true);
        double vicino = FrazionePunta * (riquadro.Max.Y - riquadro.Min.Y);
        BoundingBox[] bordi = [.. (corpo.DuplicateNakedEdgeCurves(true, false) ?? []).Select(bordo => bordo.GetBoundingBox(true))];

        static double Lato(BoundingBox zona) => Math.Max(zona.Max.X - zona.Min.X, zona.Max.Z - zona.Min.Z);
        static double LatoStretto(BoundingBox zona) => Math.Min(zona.Max.X - zona.Min.X, zona.Max.Z - zona.Min.Z);
        BoundingBox[] piane = [.. corpo.Faces.Where(faccia => faccia.IsPlanar()).Select(faccia => faccia.DuplicateFace(false).GetBoundingBox(true))
            .Where(faccia => latoMinimo is double minimo ? LatoStretto(faccia) >= minimo : Lato(faccia) >= FrazioneFacciaPiana * Lato(riquadro))];
        return (bordi.Any(bordo => bordo.Min.Y < riquadro.Min.Y + vicino) || piane.Any(faccia => faccia.Max.Y < riquadro.Min.Y + vicino),
            bordi.Any(bordo => bordo.Max.Y > riquadro.Max.Y - vicino) || piane.Any(faccia => faccia.Min.Y > riquadro.Max.Y - vicino));
    }

    /// <summary>
    /// Contorno chiuso del taglio della superficie con il piano normale a Y passante per y.
    /// </summary>
    /// <remarks>
    /// Input: superficie, quota y del piano, tolleranza, diagnostica, distanza massima fra due pezzi da unire (se manca, il doppio della
    /// tolleranza). Output: la curva chiusa piu grande (per area) fra quelle del taglio unite, oppure null se non ce n'e nessuna chiusa.
    /// </remarks>
    internal static Curve? Taglio(Brep corpo, double y, double tolleranza, IDiagnostica diagnostica, double? unione = null)
    {
        double distanza = unione ?? 2.0 * tolleranza;
        Plane piano = new(new Point3d(0.0, y, 0.0), Vector3d.YAxis);
        if (!Intersection.BrepPlane(corpo, piano, tolleranza, out Curve[] curve, out _) || curve is null || curve.Length == 0)
            return null;

        Curve[] unite = Curve.JoinCurves(curve, distanza);
        Curve[] chiuse = [.. unite.Where(curva => curva.IsClosed || curva.PointAtStart.DistanceTo(curva.PointAtEnd) <= distanza)];
        if (chiuse.Length == 0)
            return null;

        if (chiuse.Length > 1)
            diagnostica.Avviso("Body", $"Il taglio a y = {y:0.###} m ha {chiuse.Length} contorni chiusi: si tiene il piu grande.");

        return chiuse.MaxBy(curva => AreaMassProperties.Compute(curva)?.Area ?? 0.0);
    }

    #endregion

    #region Fusoliera dalle curve di sezione

    /// <summary>
    /// Definizione della fusoliera da curve di sezione gia fatte.
    /// </summary>
    /// <remarks>
    /// Input: nome; curve in metri, terna di Rhino, piane, chiuse, normali all'asse Y (in qualunque
    /// ordine: si ordinano per Y); M punti per sezione; tolleranza; diagnostica.
    /// Output: definizione, oppure null con l'errore. Naso alla prima curva, coda all'ultima: le
    /// estremita sono quelle delle curve (piatte); per un naso a punta si usa una superficie
    /// (<see cref="DaCorpo"/>). L'asse passa per il centro dell'area della prima curva.
    /// </remarks>
    public static DefinizioneFusoliera? DaSezioni(string nome, IReadOnlyList<Curve> curve, int puntiSezione, double tolleranza, IDiagnostica diagnostica)
    {
        puntiSezione = Math.Max(8, puntiSezione);
        List<(double Y, Curve Curva)> ordinate = [];

        for (int i = 0; i < curve.Count; i++)
        {
            Curve curva = curve[i];
            if (curva is null || !curva.IsValid)
            {
                diagnostica.Errore("Sections", $"La curva {i} non e valida.");
                return null;
            }
            if (!curva.IsClosed)
            {
                diagnostica.Errore("Sections", $"La curva {i} non e chiusa.");
                return null;
            }
            if (!curva.TryGetPlane(out Plane piano, tolleranza))
            {
                diagnostica.Errore("Sections", $"La curva {i} non e piana.");
                return null;
            }
            /* Normale parallela all'asse Y entro un grado. */
            if (Math.Abs(piano.Normal * Vector3d.YAxis) < Math.Cos(Math.PI / 180.0))
            {
                diagnostica.Errore("Sections", $"La curva {i} non e normale all'asse Y di Rhino (asse della fusoliera): il suo piano e inclinato di piu di un grado.");
                return null;
            }

            ordinate.Add((curva.GetBoundingBox(true).Center.Y, curva));
        }

        if (ordinate.Count < 3)
        {
            diagnostica.Errore("Sections", "Servono almeno tre curve di sezione.");
            return null;
        }

        ordinate.Sort((prima, seconda) => prima.Y.CompareTo(seconda.Y));
        double yNaso = ordinate[0].Y, lunghezza = ordinate[^1].Y - yNaso;
        Point3d centroNaso = AreaMassProperties.Compute(ordinate[0].Curva)?.Centroid ?? ordinate[0].Curva.GetBoundingBox(true).Center;
        Punto3D naso = TerneVelivolo.DaRhinoAVsp(new Punto3D(centroNaso.X, yNaso, centroNaso.Z));

        List<SezioneFusoliera> sezioni = [.. ordinate.Select(sezione => new SezioneFusoliera(
            sezione.Y - yNaso,
            [.. Campiona(sezione.Curva, puntiSezione).Select(punto => PuntoSezione(punto, naso))]))];

        return Controlla(new DefinizioneFusoliera(nome, naso, lunghezza, sezioni), diagnostica);
    }

    #endregion

    #region Curve delle sezioni per il disegno

    /// <summary>
    /// Curve delle sezioni come le riceve OpenVSP, per il disegno.
    /// </summary>
    /// <remarks>
    /// Input: definizione. Output: una polilinea chiusa per sezione non degenere, in metri, terna di
    /// Rhino (i punti campionati, nell'ordine della definizione). Le punte non si disegnano.
    /// </remarks>
    public static IReadOnlyList<Curve> CurveSezioni(DefinizioneFusoliera fusoliera)
        => [.. fusoliera.Sezioni.Where(sezione => !sezione.Degenere).Select(sezione => (Curve)new PolylineCurve(
            sezione.Punti.Select(punto => CostruttoreAla.PuntoRhino(new Punto3D(
                fusoliera.PosizioneNaso.X + sezione.Stazione, fusoliera.PosizioneNaso.Y + punto.X, fusoliera.PosizioneNaso.Z + punto.Y)))))];

    #endregion

    #region Campionamento e controllo delle sezioni

    /// <summary>M punti a passo d'arco costante su una curva chiusa, piu il primo ripetuto in fondo (contorno chiuso).</summary>
    private static IEnumerable<Point3d> Campiona(Curve contorno, int punti)
    {
        double[] parametri = contorno.DivideByCount(punti, true) ?? [];
        List<Point3d> campioni = [.. parametri.Select(contorno.PointAt)];
        if (campioni.Count > 0)
            campioni.Add(campioni[0]);
        return campioni;
    }

    /// <summary>Punto di Rhino come punto della sezione: (Y, Z) di OpenVSP misurati dall'asse per il naso.</summary>
    private static Punto2D PuntoSezione(Point3d puntoRhino, Punto3D naso)
    {
        Punto3D puntoVsp = TerneVelivolo.DaRhinoAVsp(puntoRhino.AlDominio());
        return new Punto2D(puntoVsp.Y - naso.Y, puntoVsp.Z - naso.Z);
    }

    /// <summary>Restituisce la fusoliera se valida, altrimenti null con i problemi come errore.</summary>
    private static DefinizioneFusoliera? Controlla(DefinizioneFusoliera fusoliera, IDiagnostica diagnostica)
    {
        IReadOnlyList<string> problemi = fusoliera.Valida();
        if (problemi.Count == 0)
            return fusoliera;

        diagnostica.Errore("Fuselage", string.Join(" ", problemi));
        return null;
    }

    #endregion
}
