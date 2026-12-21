using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Masse;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Strutture;

#region Dati di ingresso e di uscita

/// <summary>
/// Centine: quante campate per tratto, spessore, materiale.
/// </summary>
/// <remarks>
/// Campate = spazi fra centine. Un tratto con 4 campate ha 5 centine, le due di testa in
/// comune con i tratti vicini. Centine parallele al piano di simmetria, come le sezioni di
/// Wing e di OpenVSP.
/// </remarks>
public sealed record ParametriCentine(
    /* 1 valore per tutti i tratti, oppure uno per tratto. */
    IReadOnlyList<int> CampatePerTratto,
    /* Spessore della centina in metri. */
    double Spessore,
    Materiale Materiale);

/// <summary>Un pezzo della struttura: i suoi dati di massa e la sua geometria (metri, terna Rhino).</summary>
public sealed record PezzoStrutturale(ElementoMassa Dati, IReadOnlyList<Brep> Geometria);

/// <summary>
/// Struttura di un'ala: pezzi per tipo e controlli di gioco.
/// </summary>
/// <remarks>Tutta la geometria e in metri, terna Rhino; le due semiali se l'ala e simmetrica.</remarks>
public sealed record RisultatoStruttura(
    IReadOnlyList<PezzoStrutturale> Centine,
    IReadOnlyList<PezzoStrutturale> Longheroni,
    IReadOnlyList<PezzoStrutturale> Rivestimenti,
    IReadOnlyList<GiocoLongherone> Giochi);

#endregion

/// <summary>
/// Costruisce la struttura di un'ala in legno: centine, longheroni, rivestimenti.
/// </summary>
/// <remarks>
/// Input: l'ala costruita da <see cref="CostruttoreAla"/> in metri (con la superficie), le
/// centine, i longheroni, i rivestimenti, il gioco minimo, la tolleranza in metri.
/// Output: <see cref="RisultatoStruttura"/>, con massa e baricentro di ogni pezzo.
///
/// Ispirato ad AutoWing (wingcad, A. Khmad, licenza Apache 2.0): disposizione dei
/// longheroni in frazione di corda, asse a meta spessore, controllo dei giochi. Rispetto a
/// wingcad: profili qualsiasi (non solo NACA), ala a piu tratti, centine tagliate dalla
/// superficie vera dell'ala, massa e baricentro di ogni pezzo.
///
/// Ipotesi, scritte qui perche chi legge i numeri le conosca:
/// - le centine sono lastre piane parallele al piano di simmetria; il contorno e quello
///   della superficie nel piano medio della centina (lo spessore e di pochi millimetri);
/// - le centine hanno l'asola del longherone (il volume del longherone non si conta due
///   volte); il rivestimento invece si sovrappone al bordo delle centine (errore pari a
///   spessore rivestimento x perimetro x spessore centina, trascurabile);
/// - i longheroni sono dritti su ogni tratto; nei cambi di tratto i due pezzi si
///   incontrano sul piano della sezione.
/// </remarks>
public static class CostruttoreStrutturaLegno
{
    #region Costruzione

    /// <summary>
    /// Costruisce la semiala destra e, se l'ala e simmetrica, la specchia.
    /// </summary>
    /// <remarks>
    /// Input: vedi la classe. Output: il risultato, o null se manca la superficie dell'ala o
    /// le centine non si possono fare (spiegato in diagnostica).
    /// </remarks>
    public static RisultatoStruttura? Costruisci(
        RisultatoAla alaMetri,
        IReadOnlyList<double> corde,
        ParametriCentine centine,
        IReadOnlyList<Longherone> longheroni,
        IReadOnlyList<Rivestimento> rivestimenti,
        double giocoMinimo,
        bool simmetrica,
        double tolleranza,
        IDiagnostica diagnostica)
    {
        if (alaMetri.Superfici.Count == 0)
        {
            diagnostica.Errore("Superficie dell'ala", "Serve la superficie dell'ala per tagliare le centine.");
            return null;
        }

        int numeroTratti = alaMetri.PianiSezione.Count - 1;
        if (centine.CampatePerTratto.Count != 1 && centine.CampatePerTratto.Count != numeroTratti)
        {
            diagnostica.Errore("Bays per Segment", $"Servono 1 valore oppure {numeroTratti} (uno per tratto).");
            return null;
        }

        /* La prima superficie e quella della semiala destra. */
        Brep superficieDestra = alaMetri.Superfici[0];
        Curve[] profiliChiusi = [.. alaMetri.ProfiliDestra.Select(profilo => ProfiloInSezione.Chiuso(profilo, tolleranza))];

        List<StazioneCentina> stazioni = Stazioni(alaMetri, corde, profiliChiusi, superficieDestra, centine, tolleranza, diagnostica);

        List<AsseLongherone> assi = [];
        foreach (Longherone longherone in longheroni)
        {
            AsseLongherone? asse = Asse(longherone, alaMetri, corde, profiliChiusi, tolleranza, diagnostica);
            if (asse is not null)
                assi.Add(asse);
        }

        List<PezzoStrutturale> pezziCentine = Centine(stazioni, centine, assi, tolleranza, diagnostica);
        List<PezzoStrutturale> pezziLongheroni = Longheroni(assi, tolleranza, diagnostica);
        List<PezzoStrutturale> pezziRivestimenti = Rivestimenti(rivestimenti, alaMetri, corde, profiliChiusi, tolleranza, diagnostica);
        List<GiocoLongherone> giochi = Giochi(stazioni, assi, giocoMinimo, tolleranza);

        return new RisultatoStruttura(
            ConSimmetria(pezziCentine, simmetrica),
            ConSimmetria(pezziLongheroni, simmetrica),
            ConSimmetria(pezziRivestimenti, simmetrica),
            giochi);
    }

    #endregion

    #region Stazioni delle centine

    /// <summary>Una centina: nome, piano (origine nel LE, X corda, Y spessore), contorno chiuso, corda.</summary>
    private sealed record StazioneCentina(string Nome, Plane Piano, Curve Contorno, double Corda, bool Radice, bool Estremita);

    /// <summary>
    /// Posizioni e contorni delle centine, dalla radice all'estremita.
    /// </summary>
    /// <remarks>
    /// Le sezioni di Wing stanno su piani verticali paralleli al piano di simmetria: nella
    /// terna Rhino sono piani X = costante. Una centina fra due sezioni sta su un piano X
    /// intermedio; il suo contorno e il taglio della superficie con quel piano. Sulle sezioni
    /// si usa direttamente il profilo (il taglio sul bordo della superficie e incerto).
    /// Piano e corda della centina si interpolano linearmente: sul tratto rigato bordo
    /// d'entrata e corda variano proprio in modo lineare.
    /// </remarks>
    private static List<StazioneCentina> Stazioni(
        RisultatoAla ala, IReadOnlyList<double> corde, Curve[] profiliChiusi, Brep superficie,
        ParametriCentine centine, double tolleranza, IDiagnostica diagnostica)
    {
        List<StazioneCentina> stazioni = [];
        int numeroTratti = ala.PianiSezione.Count - 1;

        for (int tratto = 0; tratto < numeroTratti; tratto++)
        {
            int campate = Math.Max(1, centine.CampatePerTratto.Count == 1 ? centine.CampatePerTratto[0] : centine.CampatePerTratto[tratto]);
            Plane pianoInterno = ala.PianiSezione[tratto];
            Plane pianoEsterno = ala.PianiSezione[tratto + 1];

            /* La centina 0 di un tratto e l'ultima del tratto prima: si salta, tranne alla radice. */
            for (int j = tratto == 0 ? 0 : 1; j <= campate; j++)
            {
                double t = (double)j / campate;
                Plane piano = Interpola(pianoInterno, pianoEsterno, t);
                double corda = corde[tratto] + t * (corde[tratto + 1] - corde[tratto]);

                Curve? contorno = j == 0 ? profiliChiusi[tratto]
                                : j == campate ? profiliChiusi[tratto + 1]
                                : Taglio(superficie, piano, tolleranza);

                string nome = $"Rib {stazioni.Count + 1:00}";

                if (contorno is null)
                {
                    diagnostica.Avviso("Centina non tagliata", $"{nome}: il piano non taglia la superficie in un contorno chiuso; centina saltata.");
                    continue;
                }

                stazioni.Add(new StazioneCentina(nome, piano, contorno, corda, tratto == 0 && j == 0, tratto == numeroTratti - 1 && j == campate));
            }
        }

        return stazioni;
    }

    /// <summary>Piano a meta strada fra due piani di sezione (t = 0 interno, 1 esterno).</summary>
    private static Plane Interpola(Plane interno, Plane esterno, double t)
    {
        Point3d origine = interno.Origin + t * (esterno.Origin - interno.Origin);
        Vector3d asseX = interno.XAxis + t * (esterno.XAxis - interno.XAxis);
        Vector3d asseY = interno.YAxis + t * (esterno.YAxis - interno.YAxis);
        return new Plane(origine, asseX, asseY);
    }

    /// <summary>Contorno chiuso della superficie sul piano della centina, o null.</summary>
    private static Curve? Taglio(Brep superficie, Plane piano, double tolleranza)
    {
        if (!Intersection.BrepPlane(superficie, piano, tolleranza, out Curve[] curve, out _) || curve.Length == 0)
            return null;

        Curve piuLunga = Curve.JoinCurves(curve, 10.0 * tolleranza).OrderByDescending(curva => curva.GetLength()).First();
        Curve chiusa = ProfiloInSezione.Chiuso(piuLunga, 10.0 * tolleranza);
        return chiusa.IsClosed ? chiusa : null;
    }

    #endregion

    #region Centine

    /// <summary>
    /// Le centine come solidi, con l'asola dei longheroni, e la loro massa.
    /// </summary>
    /// <remarks>
    /// Le centine di radice e d'estremita stanno tutte dentro l'ala (dal piano verso
    /// l'interno); le altre sono centrate sul loro piano.
    /// </remarks>
    private static List<PezzoStrutturale> Centine(
        List<StazioneCentina> stazioni, ParametriCentine centine, List<AsseLongherone> assi, double tolleranza, IDiagnostica diagnostica)
    {
        List<PezzoStrutturale> pezzi = [];
        if (stazioni.Count < 2)
            return pezzi;

        /* Verso dell'apertura nella terna Rhino: dalla radice all'estremita lungo X. */
        Vector3d versoEstremita = new(Math.Sign(stazioni[^1].Piano.Origin.X - stazioni[0].Piano.Origin.X), 0.0, 0.0);
        double spessore = centine.Spessore;

        foreach (StazioneCentina stazione in stazioni)
        {
            /* Da dove parte l'estrusione, lungo l'apertura: -s/2 se centrata, 0 alla radice, -s all'estremita. */
            double inizio = stazione.Radice ? 0.0 : stazione.Estremita ? -spessore : -0.5 * spessore;

            Curve contorno = stazione.Contorno.DuplicateCurve();
            contorno.Translate(versoEstremita * inizio);

            Brep? lastra = Surface.CreateExtrusion(contorno, versoEstremita * spessore)?.ToBrep()?.CapPlanarHoles(tolleranza);
            if (lastra is null || !lastra.IsSolid)
            {
                diagnostica.Avviso("Centina non costruita", $"{stazione.Nome}: estrusione non chiusa; centina saltata.");
                continue;
            }

            List<Brep> parti = Asole(lastra, stazione, assi, tolleranza, diagnostica);
            ElementoMassa? dati = MassaPezzo.DaSolidi(stazione.Nome, "Rib", centine.Materiale, parti, diagnostica);
            if (dati is not null)
                pezzi.Add(new PezzoStrutturale(dati, parti));
        }

        return pezzi;
    }

    /// <summary>
    /// Toglie dalla centina il volume dei longheroni che la attraversano.
    /// </summary>
    /// <remarks>
    /// Output: le parti della centina (piu di una se un longherone la taglia in due). Se la
    /// differenza booleana non riesce si tiene la centina intera e lo si dice: la sua massa
    /// comprende allora anche il volume del longherone che la attraversa.
    /// </remarks>
    private static List<Brep> Asole(Brep lastra, StazioneCentina stazione, List<AsseLongherone> assi, double tolleranza, IDiagnostica diagnostica)
    {
        double x = stazione.Piano.Origin.X;
        Brep[] taglienti = [.. assi.SelectMany(asse => asse.Taglienti).Where(tagliente =>
        {
            BoundingBox scatola = tagliente.GetBoundingBox(false);
            return scatola.Min.X <= x && x <= scatola.Max.X;
        })];

        if (taglienti.Length == 0)
            return [lastra];

        Brep[]? risultato = Brep.CreateBooleanDifference([lastra], taglienti, tolleranza);
        if (risultato is null || risultato.Length == 0)
        {
            diagnostica.Avviso("Asola non tagliata",
                $"{stazione.Nome}: la differenza booleana con il longherone non e riuscita; la centina resta piena e la sua massa include il volume del longherone.");
            return [lastra];
        }

        return [.. risultato];
    }

    #endregion

    #region Longheroni

    /// <summary>
    /// Un longherone gia collocato: punti dell'asse sulle sezioni, solidi dei tratti,
    /// solidi allungati per tagliare le asole.
    /// </summary>
    private sealed record AsseLongherone(
        Longherone Dati,
        /* Centro dell'asse su ogni sezione. */
        IReadOnlyList<Point3d> Centri,
        /* Per ogni tratto: piano della sezione perpendicolare all'asse (X lungo la corda, Y in alto). */
        IReadOnlyList<Plane> PianiPerpendicolari,
        IReadOnlyList<Brep> Solidi,
        IReadOnlyList<Brep> Taglienti);

    /// <summary>
    /// Asse e solidi di un longherone.
    /// </summary>
    /// <remarks>
    /// Il centro su ogni sezione e il punto a meta spessore alla frazione di corda data.
    /// Su ogni tratto il longherone e un prisma dritto: la sua sezione PERPENDICOLARE
    /// all'asse e quella data (listello o tubo vero), e le due facce di testa stanno sui
    /// piani delle sezioni. Si ottiene proiettando la sezione perpendicolare sui due piani
    /// lungo l'asse e unendo le due curve con un loft rigato: e un cilindro obliquo esatto,
    /// quindi il volume e quello vero anche con freccia e diedro.
    /// </remarks>
    private static AsseLongherone? Asse(
        Longherone longherone, RisultatoAla ala, IReadOnlyList<double> corde, Curve[] profiliChiusi, double tolleranza, IDiagnostica diagnostica)
    {
        List<Point3d> centri = [];
        for (int i = 0; i < profiliChiusi.Length; i++)
        {
            if (!ProfiloInSezione.ProvaMetaSpessore(profiliChiusi[i], ala.PianiSezione[i], longherone.PosizioneCorda(i), corde[i], tolleranza, out Point3d centro, out _))
            {
                diagnostica.Errore("Longherone fuori dal profilo", $"{longherone.Nome}: alla sezione {i} la posizione in corda non taglia il profilo.");
                return null;
            }

            centri.Add(centro);
        }

        List<Plane> piani = [];
        List<Brep> solidi = [];
        List<Brep> taglienti = [];

        for (int i = 0; i < centri.Count - 1; i++)
        {
            Vector3d asse = centri[i + 1] - centri[i];
            /* "Alto" della sezione: la direzione dello spessore media del tratto. */
            Vector3d alto = ala.PianiSezione[i].YAxis + ala.PianiSezione[i + 1].YAxis;
            Plane pianoSezione = PianoPerpendicolare(0.5 * (centri[i] + centri[i + 1]), asse, alto);
            piani.Add(pianoSezione);

            Plane testaInterna = new(centri[i], Vector3d.XAxis);
            Plane testaEsterna = new(centri[i + 1], Vector3d.XAxis);

            Brep? solido = Prisma(longherone, pianoSezione, asse, testaInterna, testaEsterna, tolleranza, cavo: true);

            /* Per le asole: stesso prisma allungato oltre le teste, pieno. */
            double margine = 0.02 * asse.Length + 0.01;
            Brep? tagliente = Prisma(longherone, pianoSezione, asse,
                new Plane(centri[i] - Unitario(asse) * margine, Vector3d.XAxis),
                new Plane(centri[i + 1] + Unitario(asse) * margine, Vector3d.XAxis),
                tolleranza, cavo: false);

            if (solido is null || tagliente is null)
            {
                diagnostica.Errore("Longherone non costruito", $"{longherone.Nome}: il tratto {i + 1} non e un solido chiuso.");
                return null;
            }

            solidi.Add(solido);
            taglienti.Add(tagliente);
        }

        return new AsseLongherone(longherone, centri, piani, solidi, taglienti);
    }

    /// <summary>
    /// Piano della sezione perpendicolare all'asse: X lungo la corda (verso il bordo d'uscita),
    /// Y verso il dorso, normale lungo l'asse.
    /// </summary>
    /// <remarks>
    /// La direzione "alto" si rende prima perpendicolare all'asse (si toglie la sua
    /// componente lungo l'asse), poi X = asse x alto: cosi X, Y e asse sono una terna destra.
    /// </remarks>
    private static Plane PianoPerpendicolare(Point3d origine, Vector3d asse, Vector3d alto)
    {
        Vector3d versoreAsse = Unitario(asse);
        Vector3d altoPerpendicolare = alto - (alto * versoreAsse) * versoreAsse;
        Vector3d lungoCorda = Vector3d.CrossProduct(versoreAsse, altoPerpendicolare);
        return new Plane(origine, lungoCorda, altoPerpendicolare);
    }

    /// <summary>Vettore di lunghezza 1 nella stessa direzione.</summary>
    private static Vector3d Unitario(Vector3d vettore)
    {
        vettore.Unitize();
        return vettore;
    }

    /// <summary>
    /// Le curve della sezione perpendicolare all'asse: rettangolo, oppure cerchio esterno e
    /// (tubo cavo) cerchio interno.
    /// </summary>
    private static List<Curve> CurveSezione(Longherone longherone, Plane pianoSezione, bool cavo)
    {
        if (longherone.Sezione == SezioneLongherone.Tube)
        {
            double raggio = 0.5 * longherone.Larghezza;
            List<Curve> cerchi = [new Circle(pianoSezione, raggio).ToNurbsCurve()];
            if (cavo && longherone.SpessoreParete > 0.0)
                cerchi.Add(new Circle(pianoSezione, raggio - longherone.SpessoreParete).ToNurbsCurve());
            return cerchi;
        }

        Rectangle3d rettangolo = new(pianoSezione,
            new Interval(-0.5 * longherone.Larghezza, 0.5 * longherone.Larghezza),
            new Interval(-0.5 * longherone.Altezza, 0.5 * longherone.Altezza));
        return [rettangolo.ToNurbsCurve()];
    }

    /// <summary>
    /// Prisma (o tubo) obliquo fra due piani di testa.
    /// </summary>
    /// <remarks>
    /// Ogni curva della sezione si proietta sui due piani lungo l'asse (trasformazione affine:
    /// un cerchio diventa un'ellisse esatta) e si unisce con un loft rigato; le teste si
    /// chiudono con superfici piane. Output: solido chiuso, o null.
    /// </remarks>
    private static Brep? Prisma(Longherone longherone, Plane pianoSezione, Vector3d asse, Plane testaInterna, Plane testaEsterna, double tolleranza, bool cavo)
    {
        List<Curve> sezione = CurveSezione(longherone, pianoSezione, cavo);
        Transform suInterna = Transform.ProjectAlong(testaInterna, asse);
        Transform suEsterna = Transform.ProjectAlong(testaEsterna, asse);

        List<Brep> facce = [];
        List<Curve> curveInterne = [];
        List<Curve> curveEsterne = [];

        foreach (Curve curva in sezione)
        {
            Curve interna = curva.DuplicateCurve();
            interna.Transform(suInterna);
            Curve esterna = curva.DuplicateCurve();
            esterna.Transform(suEsterna);
            curveInterne.Add(interna);
            curveEsterne.Add(esterna);

            Brep[] fianco = Brep.CreateFromLoft([interna, esterna], Point3d.Unset, Point3d.Unset, LoftType.Straight, false);
            if (fianco is null || fianco.Length == 0)
                return null;
            facce.AddRange(fianco);
        }

        /* Teste: una superficie piana per estremo (con il foro, se il tubo e cavo). */
        foreach (List<Curve> testa in new[] { curveInterne, curveEsterne })
        {
            Brep[]? piana = Brep.CreatePlanarBreps(testa, tolleranza);
            if (piana is null || piana.Length == 0)
                return null;
            facce.AddRange(piana);
        }

        Brep[] uniti = Brep.JoinBreps(facce, tolleranza);
        if (uniti is null || uniti.Length != 1 || !uniti[0].IsSolid)
            return null;

        Brep solido = uniti[0];
        /* Normali verso l'esterno, cosi il volume esce positivo. */
        if (solido.SolidOrientation == BrepSolidOrientation.Inward)
            solido.Flip();
        return solido;
    }

    /// <summary>Un pezzo per longherone (tutti i suoi tratti), con la sua massa.</summary>
    private static List<PezzoStrutturale> Longheroni(List<AsseLongherone> assi, double tolleranza, IDiagnostica diagnostica)
    {
        List<PezzoStrutturale> pezzi = [];

        foreach (AsseLongherone asse in assi)
        {
            ElementoMassa? dati = MassaPezzo.DaSolidi(asse.Dati.Nome, "Spar", asse.Dati.Materiale, asse.Solidi, diagnostica);
            if (dati is not null)
                pezzi.Add(new PezzoStrutturale(dati, asse.Solidi));
        }

        return pezzi;
    }

    #endregion

    #region Rivestimenti

    /// <summary>
    /// I rivestimenti come superfici rigate fra le sezioni, e la loro massa.
    /// </summary>
    /// <remarks>
    /// Su ogni sezione si prende la parte di profilo dal bordo d'entrata fino alla frazione
    /// di corda del rivestimento (tutto il profilo se e 1), poi si fa un loft rigato come
    /// quello di Wing.
    /// </remarks>
    private static List<PezzoStrutturale> Rivestimenti(
        IReadOnlyList<Rivestimento> rivestimenti, RisultatoAla ala, IReadOnlyList<double> corde, Curve[] profiliChiusi, double tolleranza, IDiagnostica diagnostica)
    {
        List<PezzoStrutturale> pezzi = [];

        foreach (Rivestimento rivestimento in rivestimenti)
        {
            List<Curve> parti = [];
            for (int i = 0; i < profiliChiusi.Length; i++)
            {
                Curve? parte = ProfiloInSezione.ParteAnteriore(profiliChiusi[i], ala.PianiSezione[i], rivestimento.EstensioneCorda, corde[i], tolleranza);
                if (parte is null)
                {
                    diagnostica.Avviso("Rivestimento non costruito", $"{rivestimento.Nome}: alla sezione {i} il limite in corda non taglia il profilo.");
                    break;
                }

                parti.Add(parte);
            }

            if (parti.Count != profiliChiusi.Length)
                continue;

            Brep[] superfici = Brep.CreateFromLoft(parti, Point3d.Unset, Point3d.Unset, LoftType.Straight, false);
            if (superfici is null || superfici.Length == 0)
            {
                diagnostica.Avviso("Rivestimento non costruito", $"{rivestimento.Nome}: loft non riuscito.");
                continue;
            }

            ElementoMassa? dati = MassaPezzo.DaSuperfici(rivestimento.Nome, "Skin", rivestimento.Materiale, rivestimento.MassaAreale, superfici, diagnostica);
            if (dati is not null)
                pezzi.Add(new PezzoStrutturale(dati, superfici));
        }

        return pezzi;
    }

    #endregion

    #region Giochi

    /// <summary>
    /// Giochi fra ogni longherone e il profilo, su ogni centina.
    /// </summary>
    /// <remarks>
    /// Sulla centina si guarda la sezione vera del longherone (quella perpendicolare
    /// proiettata sul piano della centina lungo l'asse) e la si confronta con dorso e
    /// ventre in cinque punti lungo la sua larghezza: si tiene il gioco minimo.
    /// </remarks>
    private static List<GiocoLongherone> Giochi(List<StazioneCentina> stazioni, List<AsseLongherone> assi, double giocoMinimo, double tolleranza)
    {
        List<GiocoLongherone> giochi = [];
        const int Campioni = 5;

        foreach (StazioneCentina stazione in stazioni)
        {
            double x = stazione.Piano.Origin.X;

            foreach (AsseLongherone asse in assi)
            {
                if (!ProvaCentroSuPiano(asse, x, out Point3d centro, out Vector3d direzione, out Plane pianoPerpendicolare))
                    continue;

                /* Sezione del longherone vista sul piano della centina. */
                Plane pianoCentina = new(centro, stazione.Piano.XAxis, stazione.Piano.YAxis);
                Transform proiezione = Transform.ProjectAlong(pianoCentina, direzione);
                BoundingBox ingombro = BoundingBox.Empty;
                foreach (Curve curva in CurveSezione(asse.Dati, pianoPerpendicolare, cavo: false))
                {
                    Curve proiettata = curva.DuplicateCurve();
                    proiettata.Transform(proiezione);
                    ingombro.Union(proiettata.GetBoundingBox(stazione.Piano));
                }

                double giocoSopra = double.PositiveInfinity;
                double giocoSotto = double.PositiveInfinity;

                for (int k = 0; k < Campioni; k++)
                {
                    double xCorda = ingombro.Min.X + (ingombro.Max.X - ingombro.Min.X) * k / (Campioni - 1);
                    if (!ProfiloInSezione.ProvaDorsoVentre(stazione.Contorno, stazione.Piano, xCorda, stazione.Corda, tolleranza, out double yDorso, out double yVentre))
                    {
                        /* Fuori dal profilo: il longherone sporge. */
                        giocoSopra = giocoSotto = double.NegativeInfinity;
                        break;
                    }

                    giocoSopra = Math.Min(giocoSopra, yDorso - ingombro.Max.Y);
                    giocoSotto = Math.Min(giocoSotto, ingombro.Min.Y - yVentre);
                }

                EsitoGioco esito = (EsitoGioco)Math.Max(
                    (int)GiocoLongherone.Classifica(giocoSopra, giocoMinimo),
                    (int)GiocoLongherone.Classifica(giocoSotto, giocoMinimo));

                giochi.Add(new GiocoLongherone(stazione.Nome, asse.Dati.Nome, giocoSopra, giocoSotto, esito));
            }
        }

        return giochi;
    }

    /// <summary>
    /// Punto dell'asse del longherone sul piano X = x, con direzione dell'asse e piano della
    /// sezione perpendicolare in quel punto.
    /// </summary>
    private static bool ProvaCentroSuPiano(AsseLongherone asse, double x, out Point3d centro, out Vector3d direzione, out Plane pianoPerpendicolare)
    {
        centro = Point3d.Unset;
        direzione = Vector3d.Unset;
        pianoPerpendicolare = Plane.Unset;

        for (int i = 0; i < asse.Centri.Count - 1; i++)
        {
            Point3d a = asse.Centri[i];
            Point3d b = asse.Centri[i + 1];
            double minimo = Math.Min(a.X, b.X) - 1e-9;
            double massimo = Math.Max(a.X, b.X) + 1e-9;
            if (x < minimo || x > massimo || Math.Abs(b.X - a.X) < 1e-12)
                continue;

            double t = (x - a.X) / (b.X - a.X);
            centro = a + t * (b - a);
            direzione = b - a;

            /* Stesso orientamento della sezione usato per il solido del tratto, portato nel centro. */
            pianoPerpendicolare = asse.PianiPerpendicolari[i];
            pianoPerpendicolare.Origin = centro;
            return true;
        }

        return false;
    }

    #endregion

    #region Simmetria

    /// <summary>
    /// Aggiunge i pezzi della semiala sinistra, specchiati sul piano di simmetria.
    /// </summary>
    /// <remarks>
    /// Il piano XZ di OpenVSP e, nella terna Rhino, il piano YZ (X = 0). I nomi prendono
    /// " R" (destra) e " L" (sinistra).
    /// </remarks>
    private static List<PezzoStrutturale> ConSimmetria(List<PezzoStrutturale> destra, bool simmetrica)
    {
        if (!simmetrica)
            return destra;

        Transform specchio = Transform.Mirror(Plane.WorldYZ);
        List<PezzoStrutturale> tutti = [];

        foreach (PezzoStrutturale pezzo in destra)
            tutti.Add(pezzo with { Dati = pezzo.Dati with { Nome = pezzo.Dati.Nome + " R" } });

        foreach (PezzoStrutturale pezzo in destra)
        {
            List<Brep> specchiati = [.. pezzo.Geometria.Select(brep =>
            {
                Brep copia = brep.DuplicateBrep();
                copia.Transform(specchio);
                return copia;
            })];
            tutti.Add(new PezzoStrutturale(pezzo.Dati.Specchiato(pezzo.Dati.Nome + " L"), specchiati));
        }

        return tutti;
    }

    #endregion
}
