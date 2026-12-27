using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Unita;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Geometria Rhino di un'ala: profili collocati, piani di sezione, bordi, superficie facoltativa.
/// </summary>
/// <remarks>
/// Tutto e nella terna di Rhino. Le liste per sezione vanno dalla radice all'estremita della
/// semiala destra; i profili della semiala sinistra (se l'ala e simmetrica) sono a parte,
/// cosi chi costruisce la propria superficie sceglie cosa usare.
/// </remarks>
public sealed record RisultatoAla(
    IReadOnlyList<Curve> ProfiliDestra,
    IReadOnlyList<Curve> ProfiliSinistra,
    IReadOnlyList<Plane> PianiSezione,
    IReadOnlyList<Line> Corde,
    Curve BordoEntrata,
    Curve BordoUscita,
    Curve LineaQuartiCorda,
    IReadOnlyList<Brep> Superfici)
{
    /// <summary>I piani delle centine della semiala destra, sempre in metri.</summary>
    public required GiacituraCentine Centine { get; init; }

    /// <summary>Spessore della pelle, sempre in metri: la struttura sta piu in dentro (<see cref="DefinizioneAla.SpessorePelle"/>).</summary>
    public double SpessorePelle { get; init; }
}

/// <summary>
/// Costruisce la geometria Rhino di un'ala dalle sezioni calcolate nel dominio e dalle curve dei profili.
/// </summary>
/// <remarks>
/// Input: sezioni di <see cref="CalcolatoreSezioniAla"/> (terna OpenVSP), curve dei profili
/// con la loro linea di corda (come escono da Airfoil From File), simmetria, scelta della superficie.
/// Output: <see cref="RisultatoAla"/>.
/// Le curve dei profili NON vengono ricampionate: ogni curva viene solo scalata in modo
/// uniforme e spostata rigidamente, quindi conserva la sua qualita (continuita, naso) e i
/// suoi punti di controllo.
/// </remarks>
public static class CostruttoreAla
{
    #region Collocazione dei profili e costruzione dell'ala

    /// <summary>
    /// Colloca i profili sulle sezioni e, se richiesto, costruisce la superficie.
    /// </summary>
    /// <remarks>
    /// Input: sezioni (NumeroSezioni), profili e corde (una coppia per sezione, oppure una
    /// sola coppia valida per tutte), simmetria, superficie si/no, tolleranza del documento; tratti dell'ala, null se
    /// sono tutti dritti: una punta raccordata (<see cref="RaccordoEstremita"/>) diventa una superficie
    /// curva sola, e le sue sezioni intermedie si prendono da li.
    /// Output: risultato, o null se un dato impedisce di costruire (spiegato in diagnostica).
    /// </remarks>
    public static RisultatoAla? Costruisci(
        IReadOnlyList<SezioneAla> sezioni,
        IReadOnlyList<Curve> profili,
        IReadOnlyList<Line> lineeCorda,
        bool simmetrica,
        bool costruisciSuperficie,
        double tolleranza,
        IDiagnostica diagnostica,
        IReadOnlyList<TrattoAla>? tratti = null,
        bool centineSullaCorrente = false)
    {
        if (profili.Count != lineeCorda.Count)
        {
            diagnostica.Errore("Profili e corde", "Serve una linea di corda per ogni curva di profilo.");
            return null;
        }

        if (profili.Count != 1 && profili.Count != sezioni.Count)
        {
            diagnostica.Errore("Numero di profili",
                $"Servono 1 profilo (uguale per tutte le sezioni) oppure {sezioni.Count} (radice + uno per tratto); ne sono arrivati {profili.Count}.");
            return null;
        }

        List<Curve> profiliDestra = new(sezioni.Count);
        List<Plane> piani = new(sezioni.Count);
        List<Line> corde = new(sezioni.Count);

        for (int i = 0; i < sezioni.Count; i++)
        {
            /* Un profilo solo: vale per tutte le sezioni. */
            int indiceProfilo = profili.Count == 1 ? 0 : i;

            if (!ProvaPianoProfilo(profili[indiceProfilo], lineeCorda[indiceProfilo], tolleranza, out Plane pianoOrigine))
            {
                diagnostica.Errore("Profilo non piano",
                    $"Il profilo {indiceProfilo} non sta in un piano o la sua corda e nulla: non si sa come orientarlo.");
                return null;
            }

            Plane pianoSezione = PianoSezione(sezioni[i]);
            double scala = sezioni[i].Corda / lineeCorda[indiceProfilo].Length;

            /* Prima la scala attorno al bordo d'entrata del profilo, poi lo spostamento
               (rotazione + traslazione) dal piano del profilo al piano della sezione.
               Nel prodotto di trasformazioni si applica per prima quella a destra. */
            Transform collocazione = Transform.PlaneToPlane(pianoOrigine, pianoSezione) * Transform.Scale(pianoOrigine.Origin, scala);

            Curve profilo = profili[indiceProfilo].DuplicateCurve();
            profilo.Transform(collocazione);

            profiliDestra.Add(profilo);
            piani.Add(pianoSezione);
            corde.Add(new Line(pianoSezione.Origin, pianoSezione.Origin + pianoSezione.XAxis * sezioni[i].Corda));
        }

        Dictionary<int, PuntaCurva> punte = Punte(profiliDestra, corde, tratti ?? [], diagnostica);

        /* Rettilinei su ogni tratto, curvi sulle punte raccordate. */
        Curve bordoEntrata = LineaApertura([.. corde.Select(corda => corda.From)], punte);
        Curve bordoUscita = LineaApertura([.. corde.Select(corda => corda.To)], punte);

        /* Linea dei fuochi dei profili: il quarto di corda di ogni sezione (teoria dei profili
           sottili, subsonico). */
        Curve lineaQuartiCorda = LineaApertura([.. corde.Select(corda => corda.PointAt(PianiCentine.LineaDeiFuochi))], punte);

        List<Curve> profiliSinistra = simmetrica ? [.. profiliDestra.Select(Specchia)] : [];

        List<Brep> superfici = costruisciSuperficie
            ? CostruisciSuperfici(profiliDestra, profiliSinistra, corde, punte, diagnostica)
            : [];

        return new RisultatoAla(profiliDestra, profiliSinistra, piani, corde, bordoEntrata, bordoUscita, lineaQuartiCorda, superfici)
        {
            Centine = new GiacituraCentine(new PianiCentine(sezioni, tratti, centineSullaCorrente))
        };
    }

    /// <summary>
    /// Costruisce l'ala in metri partendo dai dati di Wing Definition e dai profili scelti.
    /// </summary>
    /// <remarks>
    /// Input: ala con profili, un profilo per sezione (curve nelle unita del documento),
    /// superficie si/no, tolleranza del documento, diagnostica.
    /// Output: risultato in metri, terna Rhino (o null), e le sezioni del dominio usate.
    /// Le curve arrivano nelle unita del documento: si portano in metri come la definizione,
    /// si costruisce, e chi chiama riporta il risultato nel documento con <see cref="Trasforma"/>
    /// quando deve disegnarlo. Lo usano Wing e i componenti della struttura: cosi la stessa
    /// definizione da sempre la stessa ala.
    /// </remarks>
    public static RisultatoAla? CostruisciInMetri(
        AlaConProfili ala,
        IReadOnlyList<ProfiloAla> profiliSezioni,
        bool costruisciSuperficie,
        double tolleranzaDocumento,
        IDiagnostica diagnostica,
        out IReadOnlyList<SezioneAla> sezioni)
    {
        double unMetro = UnitaDocumento.UnMetro();
        Transform aMetri = UnitaDocumento.AMetri();

        Curve[] profiliMetri = [.. profiliSezioni.Select(profilo =>
        {
            Curve copia = profilo.Curva.DuplicateCurve();
            copia.Transform(aMetri);
            return copia;
        })];

        /* Le corde dei profili, portate in metri come le curve. */
        Line[] lineeCorda = [.. profiliSezioni.Select(profilo => new Line(profilo.Corda.From / unMetro, profilo.Corda.To / unMetro))];

        sezioni = CalcolatoreSezioniAla.Calcola(ala.Definizione);

        return Costruisci(sezioni, profiliMetri, lineeCorda, ala.Definizione.Simmetrica, costruisciSuperficie, tolleranzaDocumento / unMetro, diagnostica,
            ala.Definizione.Tratti, ala.Definizione.CentineSullaCorrente) is { } risultato ? risultato with { SpessorePelle = ala.Definizione.SpessorePelle } : null;
    }

    #endregion

    #region Piani di profilo e sezione, corda media

    /// <summary>
    /// Piano del profilo come e stato disegnato: origine nel bordo d'entrata, X lungo la
    /// corda, Y verso l'estradosso.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo, sua linea di corda (dal LE al TE), tolleranza.
    /// Output: il piano, false se la curva non e piana o la corda e nulla.
    /// L'estradosso e il lato verso +Z di Rhino: e cosi che Airfoil From File disegna i
    /// profili. L'incidenza data al profilo in Airfoil From File non conta: il piano segue
    /// la corda, e l'orientamento finale lo decidono solo twist e incidenza dell'ala.
    /// </remarks>
    private static bool ProvaPianoProfilo(Curve profilo, Line lineaCorda, double tolleranza, out Plane piano)
    {
        piano = Plane.Unset;

        Vector3d direzioneCorda = lineaCorda.Direction;
        if (!direzioneCorda.Unitize())
            return false;

        if (!profilo.TryGetPlane(out Plane pianoCurva, tolleranza))
            return false;

        Vector3d direzioneSpessore = Vector3d.CrossProduct(pianoCurva.Normal, direzioneCorda);
        if (!direzioneSpessore.Unitize())
            return false;

        if (direzioneSpessore.Z < 0.0)
            direzioneSpessore.Reverse();

        piano = new Plane(lineaCorda.From, direzioneCorda, direzioneSpessore);
        return piano.IsValid;
    }

    /// <summary>
    /// Piano della sezione dell'ala nella terna di Rhino: origine nel bordo d'entrata,
    /// X lungo la corda, Y verso l'estradosso.
    /// </summary>
    public static Plane PianoSezione(SezioneAla sezione)
        => new(
            TerneVelivolo.DaVspARhino(sezione.BordoEntrata).AlPunto3d(),
            TerneVelivolo.DaVspARhino(sezione.DirezioneCorda).AlVettore3d(),
            TerneVelivolo.DaVspARhino(sezione.DirezioneSpessore).AlVettore3d());

    /// <summary>
    /// Corda media aerodinamica come segmento nella terna di Rhino, dal bordo d'entrata al bordo d'uscita.
    /// </summary>
    /// <remarks>Input: MAC calcolata nel dominio (terna OpenVSP). Output: linea in metri, terna Rhino.</remarks>
    public static Line LineaCordaMedia(CordaMediaAerodinamica cordaMedia)
        => new(
            TerneVelivolo.DaVspARhino(cordaMedia.BordoEntrata).AlPunto3d(),
            TerneVelivolo.DaVspARhino(cordaMedia.BordoUscita).AlPunto3d());

    /// <summary>Un punto del dominio (terna OpenVSP) come punto della terna di Rhino.</summary>
    public static Point3d PuntoRhino(Punto3D puntoVsp) => TerneVelivolo.DaVspARhino(puntoVsp).AlPunto3d();

    #endregion

    #region Specchio della semiala e superficie fra le sezioni

    /// <summary>
    /// Specchia una curva rispetto al piano di simmetria del velivolo.
    /// </summary>
    /// <remarks>
    /// Il piano di simmetria XZ di OpenVSP e, nella terna di Rhino, il piano YZ (X = 0).
    /// </remarks>
    private static Curve Specchia(Curve curva)
    {
        Curve specchiata = curva.DuplicateCurve();
        specchiata.Transform(Transform.Mirror(Plane.WorldYZ));
        return specchiata;
    }

    /// <summary>
    /// Superficie di ogni semiala: rigata fra le sezioni.
    /// </summary>
    /// <remarks>
    /// Rigata (<see cref="Rigata"/>) o, se le curve non sono confrontabili, loft "Straight": fra due
    /// sezioni consecutive la superficie e rigata, cioe varia in modo lineare come un tratto trapezio di OpenVSP. Serve da controllo: per la
    /// superficie di dettaglio si usano i profili in uscita con i propri loft. Le punte raccordate (<see cref="Punte"/>) sono
    /// una superficie curva sola, specchiata a sinistra.
    /// </remarks>
    private static List<Brep> CostruisciSuperfici(
        List<Curve> profiliDestra, List<Curve> profiliSinistra, IReadOnlyList<Line> corde, IReadOnlyDictionary<int, PuntaCurva> punte, IDiagnostica diagnostica)
    {
        List<Brep> superfici = [];

        /* La rigata unisce i punti allo stesso parametro: oltre il 2% di corda di scarto si avvisa. */
        if (ScartoCorda(profiliDestra, corde) is double scarto and > 0.02)
            diagnostica.Avviso("Superficie", $"A pari parametro i profili delle sezioni differiscono fino al {scarto * 100.0:0.#}% della corda: fra le sezioni la forma e approssimata. Dai a tutti gli Airfoil From File gli stessi punti tolti al bordo d'entrata (LE Points Removed).");

        foreach (List<Curve> semiala in new[] { profiliDestra, profiliSinistra })
        {
            if (semiala.Count < 2)
                continue;

            if (Rigata(semiala, punte, semiala == profiliSinistra) is Brep rigata)
            {
                superfici.Add(rigata);
                continue;
            }

            /* Domini diversi: un profilo chiuso al bordo d'uscita e uno aguzzo o aperto, o una curva di altra origine. */
            diagnostica.Avviso("Superficie", "I profili delle sezioni non sono confrontabili punto per punto (per esempio bordo d'uscita chiuso su uno e aguzzo o aperto sull'altro): uso il loft di Rhino, che puo spostare il bordo d'entrata. Usa la stessa chiusura del bordo d'uscita per tutti i profili.");

            Brep[] superficiLoft = Brep.CreateFromLoft(semiala, Point3d.Unset, Point3d.Unset, LoftType.Straight, false);

            if (superficiLoft is null || superficiLoft.Length == 0)
                diagnostica.Avviso("Loft non riuscito", "Non e stato possibile costruire la superficie fra le sezioni.");
            else
                superfici.AddRange(superficiLoft);
        }

        return superfici;
    }

    /// <summary>
    /// Massima differenza di frazione di corda fra sezioni consecutive allo stesso parametro.
    /// </summary>
    /// <remarks>
    /// Input: sezioni e corde (da bordo d'entrata a bordo d'uscita) nello stesso ordine.
    /// Output: 0-1; zero se i domini sono diversi (la rigata non si usa e c'e gia il suo avviso).
    /// Sui profili dell'MDM-01 vale al massimo 0.7% (22 dic 2026); arriva al 15% se il ricostruttore toglie
    /// un numero di punti molto diverso al bordo d'entrata dei due profili.
    /// </remarks>
    private static double ScartoCorda(List<Curve> sezioni, IReadOnlyList<Line> corde)
    {
        double massimo = 0.0;
        for (int i = 0; i + 1 < Math.Min(sezioni.Count, corde.Count); i++)
        {
            if (!sezioni[i].Domain.EpsilonEquals(sezioni[i + 1].Domain, 1e-9))
                continue;
            for (int k = 0; k <= 60; k++)
            {
                double parametro = sezioni[i].Domain.ParameterAt(k / 60.0);
                massimo = Math.Max(massimo, Math.Abs(
                    corde[i].ClosestParameter(sezioni[i].PointAt(parametro)) - corde[i + 1].ClosestParameter(sezioni[i + 1].PointAt(parametro))));
            }
        }
        return massimo;
    }

    /// <summary>
    /// Superficie rigata che unisce i punti allo stesso parametro di sezioni consecutive.
    /// </summary>
    /// <remarks>
    /// Input: sezioni dalla radice all'estremita; punte raccordate della semiala destra, con la sezione da cui partono; vero se
    /// le sezioni sono della sinistra. Output: una superficie sola, oppure null se le curve non hanno
    /// tutte lo stesso dominio o se i pezzi non si uniscono (allora si usa il loft).
    /// I profili di Airfoil From File sono costruiti tutti allo stesso modo (dorso 0-1, naso 1-2, ventre 2-3): a
    /// pari parametro stanno a pari frazione di corda, entro lo 0.7%. Il loft di Rhino invece, con profili diversi
    /// a radice ed estremita, abbina male i punti: sulla deriva dell'MDM-01 (63(2)-015 e 63(1)-012, 22 dic 2026) il
    /// bordo d'entrata usciva di 117 mm dalla retta; con la rigata 0.06 mm.
    /// </remarks>
    private static Brep? Rigata(List<Curve> sezioni, IReadOnlyDictionary<int, PuntaCurva> punte, bool sinistra)
    {
        if (sezioni.Any(curva => !curva.Domain.EpsilonEquals(sezioni[0].Domain, 1e-9)))
            return null;

        List<Brep> pezzi = [];
        for (int i = 0; i + 1 < sezioni.Count; i++)
        {
            if (punte.TryGetValue(i, out PuntaCurva? punta))
            {
                Brep curva = punta.Superficie.ToBrep();
                if (sinistra)
                    curva.Transform(Transform.Mirror(Plane.WorldYZ));
                pezzi.Add(curva);
                i += punta.Pezzi - 1;
                continue;
            }
            if (NurbsSurface.CreateRuledSurface(sezioni[i], sezioni[i + 1])?.ToBrep() is not { IsValid: true } pezzo)
                return null;
            pezzi.Add(pezzo);
        }

        if (pezzi.Count == 1)
            return pezzi[0];
        return Brep.JoinBreps(pezzi, 1e-6) is { Length: 1 } uniti ? uniti[0] : null;
    }

    #endregion

    #region Punta raccordata: superficie curva tangente al tratto prima

    /// <summary>
    /// Una punta raccordata: superficie, pezzi dritti che sostituisce, tangente al giunto.
    /// </summary>
    private sealed record PuntaCurva(NurbsSurface Superficie, int Pezzi, TangentePunta Tangente);

    /// <summary>
    /// Tangente al giunto di ogni punto della punta, con la morbidezza dei due bordi.
    /// </summary>
    /// <remarks>
    /// A, B, C le corde all'inizio del tratto prima, al giunto e all'estremita; a, b, c lo stesso punto del profilo sulle tre.
    /// Le due tangenti estreme sono: morbida rho (b - a), quella del tratto prima; dritta (c - b). La differenza D = dritta -
    /// morbida si aggiunge in parte: lungo la corda (1 - m) con la m del bordo d'entrata e di quello d'uscita, in modo
    /// lineare fra i due; tutto il resto (altezza, apertura, svergolamento, forma del profilo) con la m della sezione. Lo
    /// spessore segue la corda. Con le due m a 1 resta la tangente morbida, a 0 quella dritta.
    /// </remarks>
    private readonly record struct TangentePunta(Line A, Line B, Line C, FormaPunta Forma)
    {
        public Vector3d In(Point3d a, Point3d b, Point3d c)
        {
            Vector3d Differenza(Point3d prima, Point3d giunto, Point3d fine, double rapporto) => (fine - giunto) - rapporto * (giunto - prima);

            Vector3d corda = B.Direction, morbida = Forma.Rapporto * (b - a), differenza = Differenza(a, b, c, Forma.Rapporto);
            double lunghezza = corda.Length, frazione = (b - B.From) * corda / corda.SquareLength;
            corda.Unitize();
            Vector3d spessore = b - B.PointAt(frazione);
            double entrata = Differenza(A.From, B.From, C.From, Forma.Rapporto) * corda, uscita = Differenza(A.To, B.To, C.To, Forma.Rapporto) * corda;

            /* Spostamento del punto se i due bordi si spostano lungo la corda: lineare fra loro, spessore in scala. */
            Vector3d LungoCorda(double bordoEntrata, double bordoUscita)
                => ((1.0 - frazione) * bordoEntrata + frazione * bordoUscita) * corda + (bordoUscita - bordoEntrata) / lunghezza * spessore;

            return morbida
                + LungoCorda((1.0 - Forma.MorbidezzaEntrata) * entrata, (1.0 - Forma.MorbidezzaUscita) * uscita)
                + (1.0 - Forma.MorbidezzaSezione) * (differenza - LungoCorda(entrata, uscita));
        }
    }

    /// <summary>
    /// Superfici delle punte raccordate, e loro sezioni intermedie al posto di quelle a tratti.
    /// </summary>
    /// <remarks>
    /// Input: sezioni e corde della semiala destra; tratti del progettista. Le sezioni intermedie della punta vengono
    /// sostituite con le curve della superficie, cosi centine e rivestimenti la seguono.
    /// Output: le superfici, con l'indice della sezione da cui partono; vuoto se non c'e raccordo o se le curve non hanno la
    /// stessa parametrizzazione (allora la punta resta a tratti dritti, con un avviso). Di solito e una sola; sono di piu se
    /// un'ala gia raccordata viene proseguita con un altro tratto.
    ///
    /// Con B la sezione del giunto e C l'estremita, a pari parametro:
    ///   S(s) = B + T s + (C - B - T) s^2,   T da <see cref="TangentePunta"/>,
    /// la stessa parabola di <see cref="RaccordoEstremita"/> scritta per ogni punto del profilo. E una NURBS di grado 2 in
    /// apertura, con le tre file di punti di controllo B, B + T / 2, C. Con morbidezza 1 al giunto ha la tangente della rigata
    /// del tratto prima, quindi non c'e spigolo.
    /// </remarks>
    private static Dictionary<int, PuntaCurva> Punte(List<Curve> sezioni, IReadOnlyList<Line> corde, IReadOnlyList<TrattoAla> tratti, IDiagnostica diagnostica)
    {
        Dictionary<int, PuntaCurva> punte = [];
        foreach ((int giunto, int pezzi) in RaccordoEstremita.Gruppi(tratti))
            if (pezzi > 1 && giunto > 0 && tratti[giunto].Forma is { } forma && Punta(sezioni, corde, giunto, pezzi, forma, diagnostica) is { } punta)
                punte[giunto] = punta;
        return punte;
    }

    /// <summary>La punta che parte dalla sezione del giunto; null se resta a tratti dritti. Vedi <see cref="Punte"/>.</summary>
    private static PuntaCurva? Punta(List<Curve> sezioni, IReadOnlyList<Line> corde, int giunto, int pezzi, FormaPunta forma, IDiagnostica diagnostica)
    {
        /* Il tratto prima parte dalla sua prima sezione, o dall'ultimo pezzo se e raccordato anche lui. */
        int inizio = giunto - 1, fine = giunto + pezzi;
        TangentePunta tangente = new(corde[inizio], corde[giunto], corde[fine], forma);

        if (Compatibili([sezioni[inizio], sezioni[giunto], sezioni[fine]]) is not { } curve)
        {
            diagnostica.Avviso("Tip Blend", "I profili della punta non sono confrontabili punto per punto: la punta resta a tratti dritti. Usa la stessa chiusura del bordo d'uscita per tutti i profili.");
            return null;
        }

        NurbsCurve prima = curve[0], centro = curve[1], estremita = curve[2];
        NurbsSurface superficie = NurbsSurface.Create(3, false, centro.Order, 3, centro.Points.Count, 3);
        for (int i = 0; i < centro.Points.Count; i++)
        {
            Point3d punto = centro.Points[i].Location, ultimo = estremita.Points[i].Location;
            superficie.Points.SetPoint(i, 0, punto);
            superficie.Points.SetPoint(i, 1, punto + 0.5 * tangente.In(prima.Points[i].Location, punto, ultimo));
            superficie.Points.SetPoint(i, 2, ultimo);
        }
        for (int i = 0; i < centro.Knots.Count; i++)
            superficie.KnotsU[i] = centro.Knots[i];
        (superficie.KnotsV[0], superficie.KnotsV[1], superficie.KnotsV[2], superficie.KnotsV[3]) = (0.0, 0.0, 1.0, 1.0);
        if (!superficie.IsValid)
        {
            diagnostica.Avviso("Tip Blend", "La superficie curva della punta non e valida: resta a tratti dritti.");
            return null;
        }

        for (int i = 1; i < pezzi; i++)
            if (superficie.IsoCurve(0, (double)i / pezzi) is { } sezione)
                sezioni[giunto + i] = sezione;

        return new PuntaCurva(superficie, pezzi, tangente);
    }

    /// <summary>
    /// Linea lungo l'apertura per un punto di ogni corda: spezzata fra le sezioni, parabola sulle punte raccordate.
    /// </summary>
    /// <remarks>Input: un punto per sezione. La parabola e quella della superficie: punti di controllo B, B + T / 2, C.</remarks>
    private static Curve LineaApertura(IReadOnlyList<Point3d> punti, IReadOnlyDictionary<int, PuntaCurva> punte)
    {
        if (punte.Count == 0)
            return new PolylineCurve(punti);

        PolyCurve linea = new();
        List<Point3d> dritti = [punti[0]];
        for (int i = 0; i + 1 < punti.Count; i++)
        {
            if (!punte.TryGetValue(i, out PuntaCurva? punta))
            {
                dritti.Add(punti[i + 1]);
                continue;
            }
            if (dritti.Count > 1)
                linea.Append(new PolylineCurve(dritti));
            Point3d fine = punti[i + punta.Pezzi];
            linea.Append(NurbsCurve.Create(false, 2, [punti[i], punti[i] + 0.5 * punta.Tangente.In(punti[i - 1], punti[i], fine), fine]));
            dritti = [fine];
            i += punta.Pezzi - 1;
        }
        if (dritti.Count > 1)
            linea.Append(new PolylineCurve(dritti));
        return linea;
    }

    /// <summary>
    /// Copie delle curve con lo stesso grado e gli stessi nodi, senza cambiarne la forma; null se non si puo.
    /// </summary>
    /// <remarks>Input: curve con lo stesso dominio. I nodi che mancano a una curva si inseriscono (algoritmo di Boehm), il grado si alza.</remarks>
    private static NurbsCurve[]? Compatibili(IReadOnlyList<Curve> curve)
    {
        const double UgualiEntro = 1e-9;
        NurbsCurve[] copie = [.. curve.Select(curva => curva.ToNurbsCurve())];
        if (copie.Any(copia => copia is null || copia.IsRational || !copia.Domain.EpsilonEquals(copie[0].Domain, UgualiEntro)))
            return null;

        int grado = copie.Max(copia => copia.Degree);
        if (copie.Any(copia => copia.Degree < grado && !copia.IncreaseDegree(grado)))
            return null;

        /* I nodi si leggono uno per uno: copiando la lista intera RhinoCommon va oltre l'ultimo. */
        static IEnumerable<double> Nodi(NurbsCurve curva) => Enumerable.Range(0, curva.Knots.Count).Select(i => curva.Knots[i]);
        static int Molteplicita(NurbsCurve curva, double nodo) => Nodi(curva).Count(altro => Math.Abs(altro - nodo) <= UgualiEntro);
        List<double> nodi = [];
        foreach (double nodo in copie.SelectMany(Nodi).Order())
            if (nodi.Count == 0 || nodo - nodi[^1] > UgualiEntro)
                nodi.Add(nodo);

        foreach (double nodo in nodi)
        {
            int volute = copie.Max(copia => Molteplicita(copia, nodo));
            foreach (NurbsCurve copia in copie)
                if (Molteplicita(copia, nodo) < volute && !copia.Knots.InsertKnot(nodo, volute))
                    return null;
        }

        return copie.All(copia => copia.Points.Count == copie[0].Points.Count && copia.Knots.Count == copie[0].Knots.Count) ? copie : null;
    }

    #endregion

    #region Passaggio alle unita del documento

    /// <summary>
    /// Copia del risultato con tutta la geometria trasformata (di solito la scala metri -> unita del documento).
    /// </summary>
    /// <remarks>
    /// La costruzione lavora in metri come il dominio; il componente poi chiama questo metodo con
    /// <c>UnitaDocumento.DaMetri()</c>. Curve e superfici si duplicano prima di trasformarle,
    /// piani e linee sono strutture e si trasformano sulla copia. I piani delle centine restano in metri.
    /// </remarks>
    public static RisultatoAla Trasforma(RisultatoAla risultato, Transform trasformazione)
    {
        Curve CopiaCurva(Curve curva)
        {
            Curve copia = curva.DuplicateCurve();
            copia.Transform(trasformazione);
            return copia;
        }

        Plane CopiaPiano(Plane piano)
        {
            piano.Transform(trasformazione);
            return piano;
        }

        Line CopiaLinea(Line linea)
        {
            linea.Transform(trasformazione);
            return linea;
        }

        Brep CopiaSuperficie(Brep superficie)
        {
            Brep copia = superficie.DuplicateBrep();
            copia.Transform(trasformazione);
            return copia;
        }

        return new RisultatoAla(
            [.. risultato.ProfiliDestra.Select(CopiaCurva)],
            [.. risultato.ProfiliSinistra.Select(CopiaCurva)],
            [.. risultato.PianiSezione.Select(CopiaPiano)],
            [.. risultato.Corde.Select(CopiaLinea)],
            CopiaCurva(risultato.BordoEntrata),
            CopiaCurva(risultato.BordoUscita),
            CopiaCurva(risultato.LineaQuartiCorda),
            [.. risultato.Superfici.Select(CopiaSuperficie)]) { Centine = risultato.Centine, SpessorePelle = risultato.SpessorePelle };
    }

    #endregion
}
