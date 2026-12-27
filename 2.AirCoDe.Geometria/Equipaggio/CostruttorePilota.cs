using AirCoDe.Aeronautica.Equipaggio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Masse;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Equipaggio;

/// <summary>Una parte del disegno di una persona: pelle, maglia, pantaloni, scarpe, occhi, o tutta intera.</summary>
public sealed record ParteDisegnata(TipoParteFigura Tipo, Mesh Forma);

/// <summary>Una persona seduta ai comandi: figura, punto dell'occhio, baricentro e massa, e il suo posto. Metri, terna Rhino.</summary>
public sealed record PilotaSeduto(IReadOnlyList<ParteDisegnata> Figura, Point3d Occhio, Point3d Baricentro, ElementoMassa Dati, PostoPilota Posto);

/// <summary>
/// Dove e come sta seduta una persona: basta a disegnare il sedile e a controllare lo spazio, senza la figura.
/// </summary>
/// <remarks>
/// Input: punto fra le anche [m, terna Rhino], statura [m], inclinazione dello schienale [rad], distanza fra i piedi [m], 0 = quella
/// normale, distanza in avanti dalle anche alle caviglie [m], 0 = gambe quasi distese, e altezza delle caviglie sopra le anche [m].
/// I punti si ricavano dalle stesse proporzioni della figura.
/// </remarks>
public sealed record PostoPilota(Point3d Anche, double Statura, double Inclinazione, double DistanzaPiedi = 0.0, double DistanzaPedali = 0.0, double AltezzaPedali = PostoPilota.AltezzaPedaliNormale)
{
    /// <summary>Altezza normale delle caviglie sopra le anche [m]: gambe un poco in salita.</summary>
    public const double AltezzaPedaliNormale = 0.08;

    /// <summary>
    /// Quanto il corpo sporge verso il sedile [frazione della statura], dalle cosce alle spalle, nei punti di <see cref="CostruttorePilota.LineaSedile"/>.
    /// </summary>
    /// <remarks>Questi valgono per il corpo medio; con una figura disegnata si misurano su di lei, cosi il sedile la segue.</remarks>
    public IReadOnlyList<double> Sporgenze { get; init; } = [0.054, 0.060, 0.076, 0.070, 0.070, 0.070];

    /// <summary>Quanto la nuca, capelli compresi, sta dietro il centro della testa [m]. Con una figura disegnata si misura su di lei.</summary>
    public double SporgenzaNuca { get => _nuca ?? RaggioTesta; init => _nuca = value; }

    /// <summary>Direzione dalla fronte alla nuca.</summary>
    public Vector3d DietroTesta => new(0.0, Nuca.Z, -Nuca.Y);

    private readonly double? _nuca;
    private readonly Point3d? _barra, _leva;

    /// <summary>Centro del pugno destro, sulla barra. Con una figura disegnata e dove la sua mano arriva davvero.</summary>
    public Point3d PresaBarra { get => _barra ?? Anche + new Vector3d(0.0, -0.120, 0.130) * Statura; init => _barra = value; }

    /// <summary>Centro del pugno sinistro, sulla leva dei diruttori.</summary>
    public Point3d PresaLeva { get => _leva ?? Anche + new Vector3d(0.125, -0.120, 0.075) * Statura; init => _leva = value; }

    /// <summary>Direzione dell'impugnatura, dal mignolo al pollice: in alto, un poco verso il pilota.</summary>
    public static Vector3d AsseImpugnatura { get { Vector3d asse = new(0.0, 0.25, 1.0); asse.Unitize(); return asse; } }

    /// <summary>Di quanto ogni caviglia sta di fianco al piano di simmetria.</summary>
    public double MezzaDistanzaPiedi => CostruttorePilota.MezzaDistanzaPiedi(Statura, DistanzaPiedi);

    /// <summary>Direzione del busto, dalle anche alle spalle.</summary>
    public Vector3d Dorso => new(0.0, Math.Sin(Inclinazione), Math.Cos(Inclinazione));

    /// <summary>Direzione dal petto alla schiena.</summary>
    public Vector3d Dietro => new(0.0, Math.Cos(Inclinazione), -Math.Sin(Inclinazione));

    /// <summary>Direzione del collo: la testa resta quasi dritta.</summary>
    public Vector3d Nuca => new(0.0, Math.Sin(Inclinazione / 3.0), Math.Cos(Inclinazione / 3.0));

    /// <summary>Punto a meta fra le spalle.</summary>
    public Point3d Spalle => Anche + Dorso * (CostruttorePilota.Busto * Statura);

    /// <summary>Centro della testa.</summary>
    public Point3d Testa => Spalle + Nuca * (CostruttorePilota.AltezzaTesta * Statura) - Vector3d.YAxis * (0.010 * Statura);

    /// <summary>Raggio che contiene la testa, cuffia compresa.</summary>
    public double RaggioTesta => 0.066 * Statura;

    /// <summary>Mezza larghezza alle spalle.</summary>
    public double MezzaLarghezza => 0.146 * Statura;

    /// <summary>Caviglie, nel piano di simmetria.</summary>
    public Point3d Caviglie
    {
        get
        {
            double gamba = (CostruttorePilota.Coscia + CostruttorePilota.Gamba) * Statura, lunga = CostruttorePilota.Distensione * gamba;
            double alto = Math.Clamp(AltezzaPedali, -0.9 * lunga, 0.9 * lunga), avanti = DistanzaPedali > 0.0 ? DistanzaPedali : Math.Sqrt(lunga * lunga - alto * alto);
            Vector3d verso = new(0.0, -avanti, alto);
            double distanza = Math.Clamp(verso.Length, PosaSeduta.DistensioneMinima * gamba, PosaSeduta.DistensioneMassima * gamba);
            verso.Unitize();
            return Anche + verso * distanza;
        }
    }

    /// <summary>Ginocchia, nel piano di simmetria.</summary>
    public Point3d Ginocchia => CostruttorePilota.Piega(Anche, Caviglie, CostruttorePilota.Coscia * Statura, CostruttorePilota.Gamba * Statura, Vector3d.ZAxis);

    /// <inheritdoc />
    public override string ToString() => $"Seat: hips {Anche.Y:0.00} m aft, {Anche.Z:0.00} m up, back {Inclinazione * 180.0 / Math.PI:0} deg";
}

/// <summary>
/// Costruisce un pilota seduto e reclinato, con le gambe distese verso i pedali, come in un aliante.
/// </summary>
/// <remarks>
/// Input: punto fra le due anche in metri (terna Rhino: naso verso Y negative, Z in alto), statura, massa, inclinazione dello
/// schienale dalla verticale. Output: <see cref="PilotaSeduto"/>.
/// Lunghezze dei segmenti in frazione della statura (Drillis e Contini) e masse in frazione di quella totale, con il baricentro di
/// ogni segmento in frazione della sua lunghezza (Dempster), come le riporta D. A. Winter, Biomechanics and Motor Control of Human
/// Movement. Gomiti e ginocchia si trovano dalle lunghezze: il punto a distanza data dai due capi, dalla parte in cui si piegano.
/// Con una <see cref="FiguraArticolata"/> si disegna lei, seduta da <see cref="PosaSeduta"/>; senza, segmenti arrotondati uniti in una mesh
/// sola e chiusa. Massa e baricentro sono gli stessi nei due casi.
/// </remarks>
public static class CostruttorePilota
{
    #region Proporzioni del corpo, in frazione della statura

    internal const double Busto = 0.288, Coscia = 0.245, Gamba = 0.246, AltezzaTesta = 0.117;
    private const double MezzeSpalle = 0.116, MezzeAnche = 0.050;
    /// <summary>Quanto i gomiti vanno in fuori mentre scendono: poco, in un abitacolo stretto stanno vicino al busto.</summary>
    private const double AperturaGomiti = 0.15;
    private const double Braccio = 0.186, Avambraccio = 0.146, Mano = 0.108, Piede = 0.152;

    /// <summary>Distanza anca-caviglia in frazione della gamba tutta distesa: ginocchia appena piegate.</summary>
    internal const double Distensione = 0.93;

    /// <summary>Mezza distanza fra le caviglie [m]: quella data, o quella normale in proporzione alla statura.</summary>
    internal static double MezzaDistanzaPiedi(double statura, double distanzaPiedi) => distanzaPiedi > 0.0 ? 0.5 * distanzaPiedi : (MezzeAnche + 0.012) * statura;


    #endregion

    #region Costruzione del pilota

    /// <summary>Costruisce il pilota al suo posto, con la figura data o con quella semplice.</summary>
    public static PilotaSeduto Costruisci(PostoPilota posto, double massa, FiguraArticolata? figura = null)
    {
        Point3d anche = posto.Anche;
        double h = posto.Statura, inclinazione = posto.Inclinazione;
        Vector3d avanti = -Vector3d.YAxis, alto = Vector3d.ZAxis, sinistra = Vector3d.XAxis;
        Vector3d dorso = Math.Sin(inclinazione) * Vector3d.YAxis + Math.Cos(inclinazione) * alto, petto = Vector3d.CrossProduct(dorso, sinistra);
        if (petto * avanti < 0.0) petto = -petto;
        /* La testa resta quasi dritta, per guardare avanti: si piega solo di un terzo dello schienale. */
        Vector3d nuca = Math.Sin(inclinazione / 3.0) * Vector3d.YAxis + Math.Cos(inclinazione / 3.0) * alto;

        Point3d Su(double frazione) => anche + dorso * (frazione * h);
        Point3d spalle = Su(Busto), testa = spalle + nuca * (AltezzaTesta * h) + avanti * (0.010 * h);
        List<Mesh> segmenti =
        [
            Capsula(anche - sinistra * (MezzeAnche * h), 0.052 * h, anche + sinistra * (MezzeAnche * h), 0.052 * h, alto, 1.0, 1.0),
            Capsula(Su(0.02), 0.058 * h, Su(0.17), 0.060 * h, sinistra, 1.45, 1.0),
            Capsula(Su(0.13), 0.060 * h, Su(0.235), 0.062 * h, sinistra, 1.55, 1.05),
            Capsula(spalle - sinistra * (0.95 * MezzeSpalle * h), 0.032 * h, spalle + sinistra * (0.95 * MezzeSpalle * h), 0.032 * h, alto, 1.0, 1.0),
            Capsula(Su(0.26), 0.036 * h, spalle + nuca * (0.075 * h), 0.030 * h, sinistra, 1.0, 1.0),
            Capsula(testa - nuca * (0.018 * h), 0.042 * h, testa + nuca * (0.016 * h), 0.047 * h, sinistra, 0.96, 1.18),
        ];
        /* Baricentro come somma di massa per posizione: testa, poi busto. */
        List<(double Quota, Point3d Dove)> masse = [(0.081, testa), (0.497, Su(0.5 * Busto))];

        #region Braccia: destra sulla barra, sinistra sulla leva di fianco

        foreach ((double lato, Point3d presa) in new[]
        {
            (-1.0, posto.PresaBarra),
            (1.0, posto.PresaLeva),
        })
        {
            Point3d spalla = spalle + sinistra * (lato * MezzeSpalle * h);
            Vector3d verso = presa - spalla;
            double distanza = Math.Min(verso.Length - 0.4 * Mano * h, 0.97 * (Braccio + Avambraccio) * h);
            verso.Unitize();
            Point3d polso = spalla + verso * distanza;
            Point3d gomito = Piega(spalla, polso, Braccio * h, Avambraccio * h, -alto + sinistra * (AperturaGomiti * lato));
            Vector3d palmo = polso - gomito;
            palmo.Unitize();
            Point3d dita = polso + palmo * (0.65 * Mano * h);
            segmenti.Add(Capsula(spalla, 0.034 * h, gomito, 0.027 * h, sinistra, 1.0, 1.0));
            segmenti.Add(Capsula(gomito, 0.027 * h, polso, 0.020 * h, sinistra, 1.0, 1.0));
            segmenti.Add(Capsula(polso, 0.021 * h, dita, 0.025 * h, sinistra, 0.9, 1.2));
            masse.Add((0.028, spalla + (gomito - spalla) * 0.436));
            masse.Add((0.016, gomito + (polso - gomito) * 0.430));
            masse.Add((0.006, polso + palmo * (0.506 * Mano * h)));
        }

        #endregion

        #region Gambe, distese verso i pedali

        Vector3d pianta = avanti * 0.35 + alto * 0.94;
        pianta.Unitize();
        foreach (double lato in new[] { -1.0, 1.0 })
        {
            Point3d anca = anche + sinistra * (lato * MezzeAnche * h);
            Vector3d tesa = posto.Caviglie + sinistra * (lato * posto.MezzaDistanzaPiedi) - anca;
            double lunga = Math.Min(tesa.Length, PosaSeduta.DistensioneMassima * (Coscia + Gamba) * h);
            tesa.Unitize();
            Point3d caviglia = anca + tesa * lunga;
            Point3d ginocchio = Piega(anca, caviglia, Coscia * h, Gamba * h, alto + sinistra * (0.25 * lato));
            Point3d tallone = caviglia - pianta * (0.025 * h) + avanti * (0.012 * h), punta = tallone + pianta * ((Piede - 0.040) * h);
            segmenti.Add(Capsula(anca, 0.053 * h, ginocchio, 0.037 * h, sinistra, 1.0, 1.0));
            segmenti.Add(Capsula(ginocchio, 0.037 * h, caviglia, 0.025 * h, sinistra, 1.0, 1.0));
            segmenti.Add(Capsula(tallone, 0.028 * h, punta, 0.026 * h, sinistra, 1.15, 0.95));
            masse.Add((0.100, anca + (ginocchio - anca) * 0.433));
            masse.Add((0.0465, ginocchio + (caviglia - ginocchio) * 0.433));
            masse.Add((0.0145, tallone + (punta - tallone) * 0.5));
        }

        #endregion

        Point3d baricentro = Point3d.Origin;
        foreach ((double quota, Point3d dove) in masse) baricentro += quota * (Vector3d)dove;
        ElementoMassa dati = new("Pilot", "Pilot", "", massa, MassaPezzo.InTernaVsp(baricentro)) { Gruppo = "Pilot" };
        return figura is null
            ? new PilotaSeduto([new ParteDisegnata(TipoParteFigura.Altro, Unisci(segmenti, 0.010 * h))], testa + avanti * (0.050 * h) + nuca * (0.004 * h), baricentro, dati, posto)
            : Disegnata(figura, posto, baricentro, dati);
    }

    #endregion

    #region Figura disegnata

    /// <summary>La figura data, seduta al suo posto: una mesh per parte, e le sporgenze del suo corpo verso il sedile.</summary>
    private static PilotaSeduto Disegnata(FiguraArticolata figura, PostoPilota posto, Point3d baricentro, ElementoMassa dati)
    {
        FiguraSeduta seduta = PosaSeduta.Applica(figura, new DatiPosa(posto.Anche.AlDominio(), posto.Statura, posto.Inclinazione, posto.MezzaDistanzaPiedi,
            posto.Caviglie.AlDominio(), posto.PresaBarra.AlDominio(), posto.PresaLeva.AlDominio()));

        List<ParteDisegnata> parti = [];
        List<Point3d> vestiti = [], capo = [];
        for (int i = 0; i < figura.Parti.Count; i++)
        {
            Mesh mesh = new();
            foreach (Punto3D punto in seduta.Vertici[i]) mesh.Vertices.Add(punto.X, punto.Y, punto.Z);
            foreach (int[] faccia in figura.Parti[i].Facce)
                if (faccia.Length == 4) mesh.Faces.AddFace(faccia[0], faccia[1], faccia[2], faccia[3]);
                else for (int k = 1; k + 1 < faccia.Length; k++) mesh.Faces.AddFace(faccia[0], faccia[k], faccia[k + 1]);
            mesh.Normals.ComputeNormals();
            mesh.Compact();
            parti.Add(new ParteDisegnata(figura.Parti[i].Tipo, mesh));
            if (figura.Parti[i].Tipo is TipoParteFigura.Maglia or TipoParteFigura.Pantaloni) vestiti.AddRange(seduta.Vertici[i].Select(punto => new Point3d(punto.X, punto.Y, punto.Z)));
            if (figura.Parti[i].Tipo is TipoParteFigura.Pelle or TipoParteFigura.Capelli) capo.AddRange(seduta.Vertici[i].Select(punto => new Point3d(punto.X, punto.Y, punto.Z)));
        }
        return new PilotaSeduto(parti, new Point3d(seduta.Occhi.X, seduta.Occhi.Y, seduta.Occhi.Z), baricentro, dati, posto with
        {
            Sporgenze = Misura(posto, vestiti),
            SporgenzaNuca = MisuraNuca(posto, capo),
            PresaBarra = new Point3d(seduta.PresaBarra.X, seduta.PresaBarra.Y, seduta.PresaBarra.Z),
            PresaLeva = new Point3d(seduta.PresaLeva.X, seduta.PresaLeva.Y, seduta.PresaLeva.Z),
        });
    }

    /// <summary>
    /// Punti del sedile visto di lato, dalle cosce alle spalle: da dove partono, sulle ossa, e verso dove sporge il corpo.
    /// </summary>
    internal static (Point3d Da, Vector3d Verso)[] LineaSedile(PostoPilota posto)
    {
        double h = posto.Statura;
        Vector3d coscia = posto.Ginocchia - posto.Anche;
        coscia.Unitize();
        Vector3d giu = Vector3d.CrossProduct(coscia, Vector3d.XAxis);
        if (giu.Z > 0.0) giu = -giu;
        Vector3d angolo = giu + posto.Dietro;
        angolo.Unitize();
        return [(posto.Anche + coscia * (0.105 * h), giu), (posto.Anche + coscia * (0.045 * h), giu), (posto.Anche, angolo),
            (posto.Anche + posto.Dorso * (0.070 * h), posto.Dietro), (posto.Anche + posto.Dorso * (0.180 * h), posto.Dietro), (posto.Anche + posto.Dorso * (0.300 * h), posto.Dietro)];
    }

    /// <summary>Quanto la nuca sta dietro il centro della testa, all'altezza del cuscino del poggiatesta [m].</summary>
    private static double MisuraNuca(PostoPilota posto, List<Point3d> capo)
    {
        const double MezzoCuscino = 0.07;
        return capo.Select(punto => punto - posto.Testa)
            .Where(da => Math.Abs(da.X) < MezzoCuscino && Math.Abs(da * posto.Nuca) < MezzoCuscino)
            .Select(da => da * posto.DietroTesta).Where(quanto => quanto > 0.0).DefaultIfEmpty(posto.RaggioTesta).Max();
    }

    /// <summary>Quanto il corpo, senza le braccia, sporge in ogni punto della linea del sedile, in frazione della statura.</summary>
    private static double[] Misura(PostoPilota posto, List<Point3d> vestiti)
    {
        /* Piu lontano di cosi non e la coscia: a ginocchia piegate e il polpaccio che le torna sotto. */
        const double SporgenzaMassima = 0.12;
        double h = posto.Statura;
        return [.. LineaSedile(posto).Select((punto, i) =>
        {
            Vector3d lungo = Vector3d.CrossProduct(Vector3d.XAxis, punto.Verso);
            double sporge = 0.0;
            foreach (Point3d vertice in vestiti)
            {
                Vector3d da = vertice - punto.Da;
                if (Math.Abs(da.X) < 0.10 * h && Math.Abs(da * lungo) < 0.025 * h && da * punto.Verso is var quanto && quanto < SporgenzaMassima * h) sporge = Math.Max(sporge, quanto);
            }
            return sporge > 0.0 ? sporge / h : posto.Sporgenze[i];
        })];
    }

    #endregion

    #region Forme elementari

    /// <summary>Il gomito o il ginocchio: punto a distanza prima da un capo e seconda dall'altro, dalla parte di verso.</summary>
    internal static Point3d Piega(Point3d da, Point3d a, double prima, double seconda, Vector3d verso)
    {
        Vector3d asse = a - da;
        double distanza = asse.Length;
        asse.Unitize();
        double lungo = (distanza * distanza + prima * prima - seconda * seconda) / (2.0 * distanza), fianco = Math.Sqrt(Math.Max(0.0, prima * prima - lungo * lungo));
        verso -= asse * (verso * asse);
        verso.Unitize();
        return da + asse * lungo + verso * fianco;
    }

    /// <summary>
    /// Segmento arrotondato fra due punti con raggi diversi.
    /// </summary>
    /// <remarks>Largo e la direzione della larghezza; le due scale allargano la sezione in quella direzione e nell'altra. Output: mesh chiusa.</remarks>
    private static Mesh Capsula(Point3d da, double raggioDa, Point3d a, double raggioA, Vector3d largo, double scalaLargo, double scalaFondo)
    {
        const int giro = 24, calotta = 6;
        Vector3d asse = a - da;
        asse.Unitize();
        Vector3d primo = largo - asse * (largo * asse);
        if (!primo.Unitize()) primo.PerpendicularTo(asse);
        Vector3d secondo = Vector3d.CrossProduct(asse, primo);

        List<(Point3d Centro, double Raggio)> anelli = [];
        for (int i = 1; i <= calotta; i++)
        {
            double angolo = 0.5 * Math.PI * i / calotta;
            anelli.Add((da - asse * (raggioDa * Math.Cos(angolo)), raggioDa * Math.Sin(angolo)));
        }
        for (int i = calotta; i >= 1; i--)
        {
            double angolo = 0.5 * Math.PI * i / calotta;
            anelli.Add((a + asse * (raggioA * Math.Cos(angolo)), raggioA * Math.Sin(angolo)));
        }

        Mesh mesh = new();
        mesh.Vertices.Add(da - asse * raggioDa);
        foreach ((Point3d centro, double raggio) in anelli)
            for (int k = 0; k < giro; k++)
            {
                double angolo = 2.0 * Math.PI * k / giro;
                mesh.Vertices.Add(centro + primo * (raggio * scalaLargo * Math.Cos(angolo)) + secondo * (raggio * scalaFondo * Math.Sin(angolo)));
            }
        int ultimo = mesh.Vertices.Add(a + asse * raggioA), inizioFondo = 1 + (anelli.Count - 1) * giro;
        for (int k = 0; k < giro; k++)
        {
            int dopo = (k + 1) % giro;
            mesh.Faces.AddFace(0, 1 + dopo, 1 + k);
            for (int j = 0; j + 1 < anelli.Count; j++)
                mesh.Faces.AddFace(1 + j * giro + k, 1 + j * giro + dopo, 1 + (j + 1) * giro + dopo, 1 + (j + 1) * giro + k);
            mesh.Faces.AddFace(ultimo, inizioFondo + k, inizioFondo + dopo);
        }
        return mesh;
    }

    /// <summary>I segmenti fusi in una mesh sola, chiusa e liscia; se Rhino non ci riesce restano accostati.</summary>
    private static Mesh Unisci(List<Mesh> segmenti, double lato)
    {
        Mesh? unita = Mesh.ShrinkWrap(segmenti, new ShrinkWrapParameters { TargetEdgeLength = lato, SmoothingIterations = 2, PolygonOptimization = 0 });
        if (unita is not { IsValid: true })
        {
            unita = new Mesh();
            foreach (Mesh segmento in segmenti) unita.Append(segmento);
        }
        unita.Normals.ComputeNormals();
        return unita;
    }

    #endregion
}
