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
    Materiale Materiale,
    /* Centine di una semiala, radice ed estremita comprese; se c'e prevale su CampatePerTratto. */
    int? NumeroPerSemiala = null);

/// <summary>Un pezzo della struttura: i suoi dati di massa, la sua geometria (metri, terna Rhino) e il materiale, se noto.</summary>
public sealed record PezzoStrutturale(ElementoMassa Dati, IReadOnlyList<Brep> Geometria, Materiale? Materiale = null);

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
/// - vale per qualunque superficie portante. Il calcolo lavora con l'apertura lungo X di Rhino: una
///   superficie ruotata attorno all'asse longitudinale (la deriva) si da prima della rotazione, e i pezzi finiti si portano
///   al loro posto;
/// - le centine sono lastre piane parallele al piano di simmetria; il contorno e quello
///   della superficie nel piano medio della centina (lo spessore e di pochi millimetri);
/// - le centine hanno l'asola del longherone (il volume del longherone non si conta due
///   volte); il rivestimento invece si sovrappone al bordo delle centine (errore pari a
///   spessore rivestimento x perimetro x spessore centina, trascurabile);
/// - i longheroni sono dritti su ogni tratto; nei cambi di tratto i due pezzi si
///   incontrano sul piano della sezione;
/// - solette e anime sono solidi separati, a contatto; nel cassone le centine si fermano ai due
///   lati (niente diaframmi interni), negli altri longheroni arrivano fino all'anima.
/// </remarks>
public static class CostruttoreStrutturaLegno
{
    #region Costruzione

    /// <summary>
    /// Costruisce la semiala destra e, se l'ala e simmetrica, la specchia.
    /// </summary>
    /// <remarks>
    /// Input: vedi la classe; inPosizione = movimento da applicare ai pezzi prima della simmetria, null se la
    /// superficie non e ruotata. Output: il risultato, o null se manca la superficie dell'ala o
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
        IDiagnostica diagnostica,
        Transform? inPosizione = null)
    {
        if (alaMetri.Superfici.Count == 0)
        {
            diagnostica.Errore("Superficie dell'ala", "Serve la superficie dell'ala per tagliare le centine.");
            return null;
        }

        int numeroTratti = alaMetri.PianiSezione.Count - 1;
        if (centine.NumeroPerSemiala is int numero)
        {
            double[] lunghezze = [.. Enumerable.Range(0, numeroTratti).Select(i => alaMetri.PianiSezione[i].Origin.DistanceTo(alaMetri.PianiSezione[i + 1].Origin))];
            centine = centine with { CampatePerTratto = RipartizioneStruttura.CampatePerTratto(numero, lunghezze) };
            if (numero < numeroTratti + 1)
                diagnostica.Avviso("Rib Count", $"Servono almeno {numeroTratti + 1} centine per semiala, una per sezione dell'ala: se ne usano {numeroTratti + 1}.");
        }

        if (centine.CampatePerTratto.Count != 1 && centine.CampatePerTratto.Count != numeroTratti)
        {
            diagnostica.Errore("Bays per Segment", $"Servono 1 valore oppure {numeroTratti} (uno per tratto).");
            return null;
        }

        /* Tolleranza dei solidi: quella del documento, ma mai piu grossa di un centesimo del
           pezzo piu sottile. In un documento in metri la tolleranza tipica e 1 mm, un terzo di
           una centina da 3 mm: con quella le differenze booleane delle asole e la chiusura
           delle centine falliscono. */
        tolleranza = Math.Min(tolleranza, 0.01 * SpessoreMinimo(centine, longheroni));

        /* La prima superficie e quella della semiala destra. */
        Brep superficieDestra = alaMetri.Superfici[0];
        Curve[] profiliChiusi = [.. alaMetri.ProfiliDestra.Select(profilo => ProfiloInSezione.Chiuso(profilo, tolleranza))];

        List<StazioneCentina> stazioni = Stazioni(alaMetri, corde, profiliChiusi, superficieDestra, centine, tolleranza, diagnostica);

        List<AsseLongherone> assi = [];
        foreach (Longherone longherone in longheroni)
        {
            AsseLongherone? asse = Asse(longherone, alaMetri, corde, profiliChiusi, Math.Max(0.0, giocoMinimo), tolleranza, diagnostica);
            if (asse is not null)
                assi.Add(asse);
        }

        List<PezzoStrutturale> pezziCentine = Centine(stazioni, centine, assi, tolleranza, diagnostica);
        List<PezzoStrutturale> pezziLongheroni = Longheroni(assi, diagnostica);
        List<PezzoStrutturale> pezziRivestimenti = Rivestimenti(rivestimenti, alaMetri, corde, profiliChiusi, tolleranza, diagnostica);
        List<GiocoLongherone> giochi = Giochi(stazioni, assi, giocoMinimo, tolleranza);

        return new RisultatoStruttura(
            ConSimmetria(Spostati(pezziCentine, inPosizione), simmetrica),
            ConSimmetria(Spostati(pezziLongheroni, inPosizione), simmetrica),
            ConSimmetria(Spostati(pezziRivestimenti, inPosizione), simmetrica),
            giochi);
    }

    /// <summary>
    /// La misura piu piccola dei pezzi, in metri: spessore delle centine, larghezza e
    /// altezza dei listelli, anime e solette, diametro e parete dei tubi.
    /// </summary>
    /// <remarks>Serve a scegliere una tolleranza adatta ai pezzi, non solo al documento.</remarks>
    private static double SpessoreMinimo(ParametriCentine centine, IReadOnlyList<Longherone> longheroni)
    {
        double minimo = centine.Spessore;

        foreach (Longherone longherone in longheroni)
        {
            minimo = Math.Min(minimo, longherone.Larghezza);
            if (longherone.Composto)
                minimo = Math.Min(minimo, Math.Min(longherone.SpessoreAnima, longherone.SpessoreSoletta));
            if (longherone.Sezione != SezioneLongherone.Tube && longherone.Altezza > 0.0)
                minimo = Math.Min(minimo, longherone.Altezza);
            if (longherone.Sezione == SezioneLongherone.Tube && longherone.SpessoreParete > 0.0)
                minimo = Math.Min(minimo, longherone.SpessoreParete);
        }

        return minimo;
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

            /* Con le normali verso l'interno la differenza booleana darebbe il complemento. */
            if (lastra.SolidOrientation == BrepSolidOrientation.Inward)
                lastra.Flip();

            List<Brep> parti = Asole(lastra, stazione, assi, tolleranza, diagnostica);
            ElementoMassa? dati = MassaPezzo.DaSolidi(stazione.Nome, "Rib", centine.Materiale, parti, diagnostica);
            if (dati is not null)
                pezzi.Add(new PezzoStrutturale(dati, parti, centine.Materiale));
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
        Brep[][] perLongherone = [.. assi.Select(asse => asse.Taglienti.Where(tagliente =>
        {
            BoundingBox scatola = tagliente.GetBoundingBox(false);
            return scatola.Min.X <= x && x <= scatola.Max.X;
        }).ToArray()).Where(taglienti => taglienti.Length > 0)];

        if (perLongherone.Length == 0)
            return [lastra];

        /* Sulla sezione fra due tratti passano due pezzi dello stesso longherone, con facce quasi
           coincidenti: se insieme non riescono si prova uno alla volta, poi con uno solo per longherone. */
        Brep[] tutti = [.. perLongherone.SelectMany(taglienti => taglienti)];
        List<Brep>? parti = Togli(lastra, [tutti], tolleranza)
            ?? Togli(lastra, [.. tutti.Select(tagliente => (Brep[])[tagliente])], tolleranza)
            ?? Togli(lastra, [.. perLongherone.Select(taglienti => (Brep[])[taglienti[0]])], tolleranza);

        if (parti is not null)
        {
            /* Solo dove il longherone cambia direzione resta una striscia fra le facce dei due tratti: si butta. */
            if (tutti.Length == perLongherone.Length)
                return parti;
            double minimo = FrazioneScheggia * lastra.GetVolume();
            return [.. parti.Where(parte => parte.GetVolume() > minimo)];
        }

        diagnostica.Avviso("Asola non tagliata",
            $"{stazione.Nome}: la differenza booleana con il longherone non e riuscita; la centina resta piena e la sua massa include il volume del longherone.");
        return [lastra];
    }

    /// <summary>Sotto questa frazione del volume della centina un pezzo e una scheggia del taglio.</summary>
    private const double FrazioneScheggia = 0.01;

    /// <summary>
    /// Differenze booleane una dopo l'altra; null se una non riesce, lascia un pezzo aperto o non toglie volume.
    /// </summary>
    private static List<Brep>? Togli(Brep lastra, IReadOnlyList<Brep[]> gruppi, double tolleranza)
    {
        Brep[] parti = [lastra];
        foreach (Brep[] taglienti in gruppi)
        {
            Brep[]? risultato = Brep.CreateBooleanDifference(parti, taglienti, tolleranza);
            if (risultato is null || risultato.Length == 0 || risultato.Any(parte => !parte.IsSolid))
                return null;
            foreach (Brep parte in risultato)
                if (parte.SolidOrientation == BrepSolidOrientation.Inward) parte.Flip();
            if (!(risultato.Sum(parte => parte.GetVolume()) < parti.Sum(parte => parte.GetVolume())))
                return null;
            parti = risultato;
        }

        return [.. parti];
    }

    #endregion

    #region Longheroni

    /// <summary>Luce fra le solette e la superficie dell'ala se l'altezza segue il profilo, in metri: colla e tolleranze.</summary>
    private const double LuceSottoRivestimento = 0.0005;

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
        /* Per ogni tratto: altezza della sezione perpendicolare ai due estremi. */
        IReadOnlyList<(double Inizio, double Fine)> Altezze,
        IReadOnlyList<(ParteLongherone Parte, Brep Solido)> Solidi,
        IReadOnlyList<Brep> Taglienti);

    /// <summary>
    /// Asse e solidi di un longherone.
    /// </summary>
    /// <remarks>
    /// Il centro su ogni sezione e il punto a meta spessore alla frazione di corda data.
    /// Su ogni tratto il longherone e un prisma dritto: la sua sezione PERPENDICOLARE
    /// all'asse e quella data, e le due facce di testa stanno sui piani delle sezioni. Si
    /// ottiene proiettando la sezione perpendicolare sui due piani lungo l'asse e unendo i
    /// due contorni con facce rigate: il volume e quello vero anche con freccia e diedro.
    /// Se l'altezza segue il profilo cambia linearmente lungo il tratto, come lo spessore dell'ala
    /// rigata: le facce restano piane.
    /// </remarks>
    private static AsseLongherone? Asse(
        Longherone longherone, RisultatoAla ala, IReadOnlyList<double> corde, Curve[] profiliChiusi, double giocoMinimo, double tolleranza, IDiagnostica diagnostica)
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

        double[]? nelProfilo = null;
        if (longherone.AltezzaDalProfilo)
        {
            nelProfilo = AltezzeNelProfilo(longherone, ala, corde, profiliChiusi, centri, giocoMinimo + LuceSottoRivestimento, tolleranza, diagnostica);
            if (nelProfilo is null)
                return null;
        }

        List<Plane> piani = [];
        List<(double Inizio, double Fine)> altezze = [];
        List<(ParteLongherone, Brep)> solidi = [];
        List<Brep> taglienti = [];

        for (int i = 0; i < centri.Count - 1; i++)
        {
            Vector3d asse = centri[i + 1] - centri[i];
            /* "Alto" della sezione: la direzione dello spessore media del tratto. */
            Vector3d alto = ala.PianiSezione[i].YAxis + ala.PianiSezione[i + 1].YAxis;
            Plane pianoSezione = PianoPerpendicolare(0.5 * (centri[i] + centri[i + 1]), asse, alto);
            piani.Add(pianoSezione);

            /* Lo spessore del profilo e misurato sul piano della sezione dell'ala: sul piano perpendicolare
               all'asse e piu corto, per il diedro. */
            double Perpendicolare(int sezione) => nelProfilo is null
                ? longherone.Sezione == SezioneLongherone.Tube ? longherone.Larghezza : longherone.Altezza
                : nelProfilo[sezione] / Math.Abs(LungoAsse(pianoSezione.YAxis, asse) * ala.PianiSezione[sezione].YAxis);
            (double Inizio, double Fine) altezza = (Perpendicolare(i), Perpendicolare(i + 1));
            altezze.Add(altezza);

            Plane testaInterna = new(centri[i], Vector3d.XAxis);
            Plane testaEsterna = new(centri[i + 1], Vector3d.XAxis);

            /* Per le asole: stesso prisma allungato oltre le teste, pieno. */
            double margine = 0.02 * asse.Length + 0.01;
            Plane primaDellaTesta = new(centri[i] - Unitario(asse) * margine, Vector3d.XAxis);
            Plane dopoLaTesta = new(centri[i + 1] + Unitario(asse) * margine, Vector3d.XAxis);

            List<(ParteLongherone Parte, Brep? Solido)> parti = [];
            Brep? tagliente;
            if (longherone.Sezione == SezioneLongherone.Tube)
            {
                parti.Add((ParteLongherone.Intero, Tubo(longherone, pianoSezione, asse, testaInterna, testaEsterna, tolleranza, cavo: true)));
                tagliente = Tubo(longherone, pianoSezione, asse, primaDellaTesta, dopoLaTesta, tolleranza, cavo: false);
            }
            else
            {
                (double Inizio, double Fine) soletta = (longherone.SolettaPer(altezza.Inizio), longherone.SolettaPer(altezza.Fine));
                static (double X, double Y)[] Vertici(RettangoloSezione r) => [(r.X0, r.Y0), (r.X1, r.Y0), (r.X1, r.Y1), (r.X0, r.Y1)];

                IReadOnlyList<RettangoloSezione> interni = longherone.Rettangoli(altezza.Inizio, soletta.Inizio), esterni = longherone.Rettangoli(altezza.Fine, soletta.Fine);
                for (int k = 0; k < interni.Count; k++)
                    parti.Add((interni[k].Parte, Prisma(Vertici(interni[k]), Vertici(esterni[k]), pianoSezione, asse, testaInterna, testaEsterna, tolleranza)));

                /* Le facce del tagliente sono i prolungamenti di quelle del longherone. Alto quanto il profilo e senza
                   materiale da lasciare: il tagliente esce da dorso e ventre e la centina resta divisa in due,
                   naso e coda, incollati al longherone. */
                double passo = margine / asse.Length;
                static double Oltre(double da, double verso, double passo) => Math.Max(da + (da - verso) * passo, 0.1 * da);
                double sporgenza = longherone.AltezzaDalProfilo && giocoMinimo == 0.0 ? 0.005 + 0.1 * Math.Max(altezza.Inizio, altezza.Fine) : 0.0;
                tagliente = Prisma(
                    longherone.Contorno(Oltre(altezza.Inizio, altezza.Fine, passo), Oltre(soletta.Inizio, soletta.Fine, passo), sporgenza),
                    longherone.Contorno(Oltre(altezza.Fine, altezza.Inizio, passo), Oltre(soletta.Fine, soletta.Inizio, passo), sporgenza),
                    pianoSezione, asse, primaDellaTesta, dopoLaTesta, tolleranza);
            }

            if (tagliente is null || parti.Any(parte => parte.Solido is null))
            {
                diagnostica.Errore("Longherone non costruito", $"{longherone.Nome}: il tratto {i + 1} non e un solido chiuso.");
                return null;
            }

            solidi.AddRange(parti.Select(parte => (parte.Parte, parte.Solido!)));
            taglienti.Add(tagliente);
        }

        double minima = altezze.Min(altezza => Math.Min(altezza.Inizio, altezza.Fine));
        if (longherone.Composto && longherone.SolettaPer(minima) < longherone.SpessoreSoletta)
            diagnostica.Avviso("Cap Thickness",
                $"{longherone.Nome}: verso l'estremita il profilo lascia {minima * 1000.0:0.#} mm di altezza e le solette si assottigliano fino a {longherone.SolettaPer(minima) * 1000.0:0.#} mm.");

        return new AsseLongherone(longherone, centri, piani, altezze, solidi, taglienti);
    }

    /// <summary>
    /// Altezza disponibile dentro il profilo su ogni sezione, sul piano della sezione; sposta i centri a meta.
    /// </summary>
    /// <remarks>
    /// Input: luce da lasciare sopra e sotto. Su tutta la larghezza del longherone si prendono il punto piu basso del dorso
    /// e il piu alto del ventre. Il longherone di un tratto ha un piano solo, medio fra le due sezioni: con lo svergolamento,
    /// o con freccia e diedro insieme, sulla sezione dell'ala le solette sono inclinate, e si toglie quanto si alza il loro
    /// spigolo. Output: le altezze, o null con errore se non c'e posto.
    /// </remarks>
    private static double[]? AltezzeNelProfilo(
        Longherone longherone, RisultatoAla ala, IReadOnlyList<double> corde, Curve[] profiliChiusi, List<Point3d> centri, double luce, double tolleranza, IDiagnostica diagnostica)
    {
        const int Campioni = 9;
        double[] altezze = new double[centri.Count];
        Point3d[] medi = [.. centri];

        for (int i = 0; i < medi.Length; i++)
        {
            /* Con la freccia la larghezza vista lungo la corda e maggiore: si usa quella del tratto piu a freccia. */
            double mezza = 0.0, spigolo = 0.0;
            for (int tratto = Math.Max(0, i - 1); tratto <= Math.Min(i, medi.Length - 2); tratto++)
            {
                Vector3d asse = medi[tratto + 1] - medi[tratto];
                Plane perpendicolare = PianoPerpendicolare(medi[i], asse, ala.PianiSezione[tratto].YAxis + ala.PianiSezione[tratto + 1].YAxis);
                Vector3d largo = LungoAsse(perpendicolare.XAxis, asse), alto = LungoAsse(perpendicolare.YAxis, asse);

                /* Anche il fianco puo essere inclinato: lo spigolo si sposta un poco lungo la corda. */
                double fianco = ProfiloInSezione.ProvaDorsoVentre(profiliChiusi[i], ala.PianiSezione[i], longherone.PosizioneCorda(i) * corde[i], corde[i], tolleranza, out double dorso, out double ventre)
                    ? 0.5 * (dorso - ventre) * Math.Abs(alto * ala.PianiSezione[i].XAxis) : 0.0;
                mezza = Math.Max(mezza, 0.5 * longherone.Larghezza * Math.Abs(largo * ala.PianiSezione[i].XAxis) + fianco);
                spigolo = Math.Max(spigolo, 0.5 * longherone.Larghezza * Math.Abs(largo * ala.PianiSezione[i].YAxis));
            }

            double x = longherone.PosizioneCorda(i) * corde[i], sopra = double.PositiveInfinity, sotto = double.NegativeInfinity;
            for (int k = 0; k < Campioni; k++)
            {
                if (!ProfiloInSezione.ProvaDorsoVentre(profiliChiusi[i], ala.PianiSezione[i], x + mezza * (2.0 * k / (Campioni - 1) - 1.0), corde[i], tolleranza, out double yDorso, out double yVentre))
                {
                    sopra = double.NegativeInfinity;
                    break;
                }

                sopra = Math.Min(sopra, yDorso);
                sotto = Math.Max(sotto, yVentre);
            }

            altezze[i] = sopra - sotto - 2.0 * (luce + spigolo);
            if (!(altezze[i] > 0.0))
            {
                diagnostica.Errore("Longherone fuori dal profilo", $"{longherone.Nome}: alla sezione {i} un longherone largo {longherone.Larghezza * 1000.0:0.#} mm non sta nel profilo. Riduci Width o sposta Chord Position.");
                return null;
            }

            centri[i] = ala.PianiSezione[i].PointAt(x, 0.5 * (sopra + sotto));
        }

        return altezze;
    }

    /// <summary>Vettore portato lungo l'asse del longherone sul piano X = costante, quello delle sezioni dell'ala.</summary>
    private static Vector3d LungoAsse(Vector3d vettore, Vector3d asse) => vettore - asse * (vettore.X / asse.X);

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
    /// Prisma obliquo fra due piani di testa, con sezione poligonale che puo cambiare da una testa all'altra.
    /// </summary>
    /// <remarks>
    /// Input: vertici delle due sezioni nel piano perpendicolare all'asse, stesso numero e ordine, senza ripetere il
    /// primo; i punti si portano sui piani di testa lungo l'asse. Una faccia rigata per lato, due facce piane di testa.
    /// Output: solido chiuso con le normali verso l'esterno, o null.
    /// </remarks>
    private static Brep? Prisma(
        IReadOnlyList<(double X, double Y)> interna, IReadOnlyList<(double X, double Y)> esterna,
        Plane pianoSezione, Vector3d asse, Plane testaInterna, Plane testaEsterna, double tolleranza)
    {
        Point3d[] Vertici(IReadOnlyList<(double X, double Y)> sezione, Plane testa)
        {
            Transform suTesta = Transform.ProjectAlong(testa, asse);
            return [.. sezione.Select(vertice => suTesta * pianoSezione.PointAt(vertice.X, vertice.Y))];
        }

        Point3d[] a = Vertici(interna, testaInterna), b = Vertici(esterna, testaEsterna);
        List<Brep> facce = [];
        for (int i = 0; i < a.Length; i++)
        {
            int j = (i + 1) % a.Length;
            if (NurbsSurface.CreateFromCorners(a[i], a[j], b[j], b[i])?.ToBrep() is not { } lato)
                return null;
            facce.Add(lato);
        }

        foreach (Point3d[] testa in new[] { a, b })
        {
            if (Brep.CreatePlanarBreps(new PolylineCurve([.. testa, testa[0]]), tolleranza) is not [{ } piana])
                return null;
            facce.Add(piana);
        }

        return Solido(facce, tolleranza);
    }

    /// <summary>
    /// Tubo o tondino obliquo fra due piani di testa.
    /// </summary>
    /// <remarks>
    /// Ogni cerchio della sezione si proietta sui due piani lungo l'asse (trasformazione affine:
    /// un cerchio diventa un'ellisse esatta) e si unisce con un loft rigato: e un cilindro obliquo
    /// esatto; le teste si chiudono con superfici piane. Output: solido chiuso, o null.
    /// </remarks>
    private static Brep? Tubo(Longherone longherone, Plane pianoSezione, Vector3d asse, Plane testaInterna, Plane testaEsterna, double tolleranza, bool cavo)
    {
        double raggio = 0.5 * longherone.Larghezza;
        List<Curve> sezione = [new Circle(pianoSezione, raggio).ToNurbsCurve()];
        if (cavo && longherone.SpessoreParete > 0.0)
            sezione.Add(new Circle(pianoSezione, raggio - longherone.SpessoreParete).ToNurbsCurve());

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

        return Solido(facce, tolleranza);
    }

    /// <summary>Unisce le facce in un solido chiuso con le normali verso l'esterno, cosi il volume esce positivo; null se resta aperto.</summary>
    private static Brep? Solido(List<Brep> facce, double tolleranza)
    {
        if (Brep.JoinBreps(facce, tolleranza) is not [{ IsSolid: true } solido])
            return null;
        if (solido.SolidOrientation == BrepSolidOrientation.Inward)
            solido.Flip();
        return solido;
    }

    /// <summary>
    /// I pezzi dei longheroni, con tutti i loro tratti e la loro massa: uno per longherone, due (solette e
    /// anime, che possono avere materiali diversi) per I, C, T e cassone.
    /// </summary>
    private static List<PezzoStrutturale> Longheroni(List<AsseLongherone> assi, IDiagnostica diagnostica)
    {
        List<PezzoStrutturale> pezzi = [];

        foreach (AsseLongherone asse in assi)
        {
            foreach (IGrouping<ParteLongherone, Brep> gruppo in asse.Solidi.GroupBy(solido => solido.Parte, solido => solido.Solido))
            {
                string nome = asse.Dati.Nome + gruppo.Key switch { ParteLongherone.Soletta => " caps", ParteLongherone.Anima => " web", _ => "" };
                Materiale materiale = gruppo.Key == ParteLongherone.Anima ? asse.Dati.MaterialeAnima ?? asse.Dati.Materiale : asse.Dati.Materiale;
                Brep[] solidi = [.. gruppo];
                ElementoMassa? dati = MassaPezzo.DaSolidi(nome, "Spar", materiale, solidi, diagnostica);
                if (dati is not null)
                    pezzi.Add(new PezzoStrutturale(dati, solidi, materiale));
            }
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
                pezzi.Add(new PezzoStrutturale(dati, superfici, rivestimento.DatiMateriale));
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
                if (!ProvaCentroSuPiano(asse, x, out Point3d centro, out Vector3d direzione, out Plane pianoPerpendicolare, out double altezza))
                    continue;

                /* Sezione del longherone vista sul piano della centina. */
                Plane pianoCentina = new(centro, stazione.Piano.XAxis, stazione.Piano.YAxis);
                Transform proiezione = Transform.ProjectAlong(pianoCentina, direzione);
                Curve sezione = asse.Dati.Sezione == SezioneLongherone.Tube
                    ? new Circle(pianoPerpendicolare, 0.5 * asse.Dati.Larghezza).ToNurbsCurve()
                    : new Rectangle3d(pianoPerpendicolare,
                        new Interval(-0.5 * asse.Dati.Larghezza, 0.5 * asse.Dati.Larghezza), new Interval(-0.5 * altezza, 0.5 * altezza)).ToNurbsCurve();
                sezione.Transform(proiezione);
                BoundingBox ingombro = sezione.GetBoundingBox(stazione.Piano);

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
    /// Punto dell'asse del longherone sul piano X = x, con direzione dell'asse, piano e altezza della
    /// sezione perpendicolare in quel punto.
    /// </summary>
    private static bool ProvaCentroSuPiano(AsseLongherone asse, double x, out Point3d centro, out Vector3d direzione, out Plane pianoPerpendicolare, out double altezza)
    {
        centro = Point3d.Unset;
        direzione = Vector3d.Unset;
        pianoPerpendicolare = Plane.Unset;
        altezza = 0.0;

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
            altezza = asse.Altezze[i].Inizio + t * (asse.Altezze[i].Fine - asse.Altezze[i].Inizio);
            return true;
        }

        return false;
    }

    #endregion

    #region Posizione e simmetria

    /// <summary>I pezzi portati al loro posto con un movimento rigido, baricentri compresi.</summary>
    private static List<PezzoStrutturale> Spostati(List<PezzoStrutturale> pezzi, Transform? movimento)
    {
        if (movimento is not { } trasformazione)
            return pezzi;

        return [.. pezzi.Select(pezzo =>
        {
            Brep[] geometria = [.. pezzo.Geometria.Select(brep =>
            {
                Brep copia = brep.DuplicateBrep();
                copia.Transform(trasformazione);
                return copia;
            })];
            Point3d baricentro = trasformazione * CostruttoreAla.PuntoRhino(pezzo.Dati.Baricentro);
            return pezzo with { Geometria = geometria, Dati = pezzo.Dati with { Baricentro = MassaPezzo.InTernaVsp(baricentro) } };
        })];
    }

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
                /* Lo specchio rovescia le normali: devono restare verso l'esterno. */
                if (copia.SolidOrientation == BrepSolidOrientation.Inward) copia.Flip();
                return copia;
            })];
            tutti.Add(pezzo with { Dati = pezzo.Dati.Specchiato(pezzo.Dati.Nome + " L"), Geometria = specchiati });
        }

        return tutti;
    }

    #endregion
}
