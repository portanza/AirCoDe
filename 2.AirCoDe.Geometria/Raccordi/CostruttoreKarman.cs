using System.Threading;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Raccordi;

/// <summary>
/// Un raccordo di Karman: superficie fra una portante e il corpo, con i suoi bordi e le misure usate (metri).
/// </summary>
/// <remarks>
/// ScartoAla e ScartoCorpo: distanza massima dei due bordi dal profilo dell'ala e dal corpo.
/// Pos e Apertura: il piano della centina dove il raccordo lascia l'ala, normale ad Apertura.
/// </remarks>
public sealed record RaccordoKarman(
    Brep Superficie, Curve Giunzione, Curve BordoAla, Curve BordoCorpo,
    double Corda, double Raggio, double Coda, double ScartoAla, double ScartoCorpo,
    Vector3d Apertura, double Pos, int IndicePortante);

/// <summary>Raccordi costruiti, corpo unico (o i pezzi, se non si uniscono) e problemi trovati.</summary>
public sealed record RisultatoKarman(
    IReadOnlyList<RaccordoKarman> Raccordi, IReadOnlyList<Brep> Uniti, IReadOnlyList<(bool Errore, string Testo)> Problemi);

/// <summary>
/// Raccordo di Karman fra una superficie portante (ala, stabilizzatore, deriva) e un corpo (fusoliera o deriva).
/// </summary>
/// <remarks>
/// Input: portanti e corpo come Brep, in metri e nella terna di Rhino (lunghezza lungo Y, naso a Y minima);
/// raggio del raccordo e lunghezza della coda dietro il bordo d'uscita, in metri, facoltativi.
/// Output: <see cref="RisultatoKarman"/>.
///
/// Metodo (costruzione diretta, senza lisciare: la lisciatura mangiava i bordi d'entrata e d'uscita):
/// 1. giunzione J = intersezione fra portante e corpo, un anello chiuso per lato;
/// 2. lato ala: profilo W della centina a distanza "raggio" fuori dal punto piu sporgente di J; oltre quella
///    centina la portante non cambia;
/// 3. lato corpo: da ogni punto di J si cammina sul corpo per una lunghezza "raggio" allontanandosi dal
///    profilo; verso il bordo d'uscita la direzione diventa quella di poppa e la lunghezza quella della coda;
/// 4. fra W e il corpo, a pari frazione d'arco del profilo, una Bezier cubica tangente alle generatrici
///    dell'ala e al corpo; le quattro file di punti di controllo si interpolano lungo il profilo con una
///    B-spline cubica: una superficie sola, C2 lungo il profilo, con lo spigolo vivo solo al bordo d'uscita;
/// 5. si toglie la parte di ala e di corpo coperta dal raccordo e si uniscono i pezzi.
/// </remarks>
public static class CostruttoreKarman
{
    #region Proporzioni del raccordo e tolleranze

    /// <summary>Raggio predefinito, in frazione della corda alla giunzione.</summary>
    public const double FrazioneRaggio = 0.10;

    /// <summary>Coda predefinita, in raggi.</summary>
    public const double CodaInRaggi = 2.5;

    /// <summary>Stazioni per ramo del profilo (dorso e ventre), piu fitte ai due bordi.</summary>
    private const int StazioniPerRamo = 60;

    /// <summary>Passi della camminata sul corpo.</summary>
    private const int PassiCammino = 14;

    /// <summary>Manico delle Bezier in frazione della distanza dalla giunzione (0.55 = arco di cerchio).</summary>
    private const double Manico = 0.6;

    /// <summary>Frazione d'arco del ramo, dal bordo d'uscita, in cui la direzione passa da poppa alla normale.</summary>
    private const double TransizioneCoda = 0.25;

    /// <summary>Spessore massimo del bordo d'uscita, in corde: oltre, manca la parte mobile.</summary>
    private const double SpessoreMassimoUscita = 0.05;

    private const double Tolleranza = 1e-4, TolleranzaUnione = 1e-3;

    #endregion

    #region Raccordi di tutte le portanti

    /// <summary>Costruisce i raccordi di tutte le portanti e unisce il risultato.</summary>
    /// <remarks>
    /// Coda non data: si accorcia finche i raccordi stanno sul corpo e non si toccano fra loro (per
    /// esempio i due lati di uno stabilizzatore sulla deriva).
    /// </remarks>
    public static RisultatoKarman Costruisci(IReadOnlyList<Brep> portanti, Brep corpo, double? raggio, double? coda, CancellationToken annullamento)
    {
        List<(bool, string)> problemiGiunzioni = [];
        List<(int Indice, string Nome, Curve Anello)> anelli = [];
        for (int indice = 0; indice < portanti.Count; indice++)
        {
            string nome = portanti.Count == 1 ? "La superficie" : $"La superficie {indice + 1}";
            if (!Intersection.BrepBrep(portanti[indice], corpo, Tolleranza, out Curve[] tratti, out _) || tratti.Length == 0)
            {
                problemiGiunzioni.Add((true, $"{nome} non interseca il corpo: la radice deve entrare nel corpo."));
                continue;
            }

            foreach (Curve anello in Curve.JoinCurves(tratti, TolleranzaUnione))
                if (anello.IsClosed) anelli.Add((indice, nome, anello));
                else problemiGiunzioni.Add((true, MotivoAperta(nome, anello)));
        }

        double[] frazioni = coda is null ? [CodaInRaggi, 1.5, 1.0, 0.5] : [0.0];
        for (int tentativo = 0; ; tentativo++)
        {
            List<RaccordoKarman> raccordi = [];
            List<(bool, string)> problemi = [.. problemiGiunzioni];
            foreach ((int indice, string nome, Curve anello) in anelli)
            {
                RaccordoKarman? raccordo = null;
                string? motivo = null;
                foreach (double frazione in frazioni.Skip(tentativo))
                {
                    annullamento.ThrowIfCancellationRequested();
                    raccordo = Raccorda(portanti[indice], corpo, anello, raggio, coda, frazione, indice, out motivo, out bool codaLunga);
                    if (raccordo is not null || !codaLunga) break;
                }

                if (raccordo is null) problemi.Add((true, $"{nome}: {motivo}"));
                else raccordi.Add(raccordo);
            }

            if (raccordi.Count == 0) return new RisultatoKarman(raccordi, [], problemi);

            if (SiToccano(raccordi))
            {
                if (tentativo + 1 < frazioni.Length) continue;
                problemi.Add((false, "Due raccordi si toccano sul corpo: riduci Radius o Tail Length. Do i raccordi, senza unirli."));
                return new RisultatoKarman(raccordi, [], problemi);
            }

            /* Con una giunzione senza raccordo il corpo unico sarebbe senza quella superficie. */
            if (problemi.Count > 0)
            {
                problemi.Add((false, "Una giunzione e senza raccordo: do gli altri raccordi, senza unirli."));
                return new RisultatoKarman(raccordi, [], problemi);
            }

            return new RisultatoKarman(raccordi, Unisci(portanti, corpo, raccordi, problemi), problemi);
        }
    }

    /// <summary>Vero se due raccordi si incontrano sul corpo.</summary>
    private static bool SiToccano(List<RaccordoKarman> raccordi)
    {
        for (int i = 0; i < raccordi.Count; i++)
            for (int j = i + 1; j < raccordi.Count; j++)
                if (Intersection.CurveCurve(raccordi[i].BordoCorpo, raccordi[j].BordoCorpo, Tolleranza, Tolleranza) is { Count: > 0 })
                    return true;
        return false;
    }

    /// <summary>Perche la giunzione non e un anello: bordo d'uscita aperto, oppure radice in parte fuori dal corpo.</summary>
    private static string MotivoAperta(string nome, Curve giunzione)
    {
        BoundingBox ingombro = giunzione.GetBoundingBox(true);
        double lunghezza = ingombro.Max.Y - ingombro.Min.Y;
        bool fessura = giunzione.PointAtStart.DistanceTo(giunzione.PointAtEnd) < SpessoreMassimoUscita * lunghezza
            && Math.Min(giunzione.PointAtStart.Y, giunzione.PointAtEnd.Y) > ingombro.Max.Y - 0.06 * lunghezza;
        return fessura
            ? $"{nome} ha il bordo d'uscita aperto: chiudi il profilo con TE Close di Airfoil From File."
            : $"{nome} esce in parte dal corpo: la giunzione non e un anello chiuso. Abbassa o sposta la radice, tutta dentro il corpo.";
    }

    #endregion

    #region Costruzione di un raccordo dal suo anello di giunzione

    /// <summary>
    /// Raccordo di un anello di giunzione; null con il motivo se non si puo costruire.
    /// </summary>
    /// <remarks>CodaLunga: la camminata sul corpo e finita su un bordo, con una coda piu corta si puo riprovare.</remarks>
    private static RaccordoKarman? Raccorda(Brep portante, Brep corpo, Curve anello, double? raggioDato, double? codaData,
        double codaInRaggi, int indice, out string? motivo, out bool codaLunga)
    {
        motivo = null;
        codaLunga = false;

        /* Direzione dell'apertura: quella, normale a Y, piu perpendicolare alle normali della portante. */
        double sommaXX = 0.0, sommaXZ = 0.0, sommaZZ = 0.0;
        Point3d centro = Point3d.Origin;
        for (int i = 0; i < 100; i++)
        {
            Point3d punto = anello.PointAt(anello.Domain.ParameterAt(i / 100.0));
            Vector3d normale = NormaleVicina(portante, punto, out _);
            sommaXX += normale.X * normale.X;
            sommaXZ += normale.X * normale.Z;
            sommaZZ += normale.Z * normale.Z;
            centro += (Vector3d)punto / 100.0;
        }
        /* Asse principale della somma dei prodotti delle normali: angolo dal suo doppio. */
        double angolo = 0.5 * Math.Atan2(2.0 * sommaXZ, sommaXX - sommaZZ);
        Vector3d apertura = new(-Math.Sin(angolo), 0.0, Math.Cos(angolo));
        if (!VersoEsterno(corpo, anello, centro, apertura)) apertura = -apertura;
        Vector3d alto = Vector3d.CrossProduct(Vector3d.YAxis, apertura);

        if (Profilo.Da(anello, alto) is not Profilo giunzione)
        {
            motivo = "la giunzione con il corpo non ha la forma di un profilo.";
            return null;
        }
        double corda = giunzione.Corda;
        double raggio = raggioDato ?? FrazioneRaggio * corda;
        double coda = codaData ?? codaInRaggi * raggio;

        double posizione = giunzione.Punti.Max(punto => (Vector3d)punto * apertura) + raggio;
        Curve? sezione = Sezione(portante, apertura, posizione), sezioneEsterna = Sezione(portante, apertura, posizione + 0.03 * corda);
        if (sezione is null || sezioneEsterna is null || Profilo.Da(sezione, alto) is not Profilo ala || Profilo.Da(sezioneEsterna, alto) is not Profilo alaEsterna)
        {
            motivo = $"alla distanza del raggio ({raggio:0.###} m dalla giunzione) la superficie non ha un profilo chiuso: riduci Radius.";
            return null;
        }
        if (new[] { giunzione, ala, alaEsterna }.Any(profilo => profilo.SpessoreUscita / profilo.Corda > SpessoreMassimoUscita)
            || alaEsterna.Corda < 0.9 * ala.Corda)
        {
            motivo = "il profilo alla radice e tagliato dalla superficie mobile: serve l'ala intera, senza Control Surfaces che arrivano alla radice.";
            return null;
        }

        #region Direzioni di cammino sul corpo

        int stazioni = giunzione.Punti.Length, bordoEntrata = StazioniPerRamo;
        Vector3d[] fuori = new Vector3d[stazioni], poppa = new Vector3d[stazioni];
        for (int i = 0; i < stazioni; i++)
        {
            Vector3d normale = NormaleVicina(corpo, giunzione.Punti[i], out _);
            fuori[i] = Vector3d.CrossProduct(normale, giunzione.Tangenti[i]);
            poppa[i] = Vector3d.YAxis - Vector3d.YAxis * normale * normale;
            if (!fuori[i].Unitize() || !poppa[i].Unitize())
            {
                motivo = "la superficie e tangente al corpo lungo la giunzione.";
                return null;
            }
        }
        /* Verso: al bordo d'entrata verso il naso, poi per continuita lungo i due rami. */
        if (fuori[bordoEntrata] * Vector3d.YAxis > 0.0) fuori[bordoEntrata] = -fuori[bordoEntrata];
        for (int i = bordoEntrata - 1; i >= 0; i--) if (fuori[i] * fuori[i + 1] < 0.0) fuori[i] = -fuori[i];
        for (int i = bordoEntrata + 1; i < stazioni; i++) if (fuori[i] * fuori[i - 1] < 0.0) fuori[i] = -fuori[i];

        #endregion

        #region Punti di controllo delle Bezier fra ala e corpo

        Point3d[][] fileControllo = [new Point3d[stazioni], new Point3d[stazioni], new Point3d[stazioni], new Point3d[stazioni]];
        for (int i = 0; i < stazioni; i++)
        {
            double peso = Math.Min(1.0, giunzione.Frazioni[i] / TransizioneCoda);
            peso = peso * peso * (3.0 - 2.0 * peso);
            Vector3d laterale = fuori[i];
            Vector3d passo = peso * raggio * laterale + (1.0 - peso) * coda * poppa[i];
            double lunghezza = passo.Length;
            Vector3d direzione = passo / lunghezza;
            Point3d punto = giunzione.Punti[i];
            double percorsa = 0.0;
            bool fermo = false;
            for (int k = 0; k < PassiCammino; k++)
            {
                Vector3d normale = NormaleVicina(corpo, punto + direzione * (lunghezza / PassiCammino), out Point3d vicino);
                /* Un passo quasi nullo vuol dire che il punto e fermo su un bordo del corpo. */
                fermo |= vicino.DistanceTo(punto) < 0.5 * lunghezza / PassiCammino;
                percorsa += vicino.DistanceTo(punto);
                punto = vicino;
                /* La parte verso poppa si rilegge a ogni passo: seguendo le stesse linee del corpo i due lati della
                   coda non si incrociano. Andando dritti si incrocerebbero dove il corpo si stringe, di pochi
                   micron: basta a non poter piu unire il raccordo al corpo. */
                laterale -= laterale * normale * normale;
                Vector3d versoPoppa = Vector3d.YAxis - Vector3d.YAxis * normale * normale;
                direzione = laterale.Unitize() && versoPoppa.Unitize()
                    ? peso * raggio * laterale + (1.0 - peso) * coda * versoPoppa : Vector3d.Zero;
                if (!direzione.Unitize()) break;
            }
            if (fermo || Math.Abs(percorsa - lunghezza) > 0.1 * lunghezza || !direzione.IsValid || direzione.IsZero)
            {
                codaLunga = peso < 0.5;
                motivo = codaLunga
                    ? $"la coda del raccordo ({coda:0.###} m) esce dal corpo: riduci Tail Length."
                    : $"il raccordo di raggio {raggio:0.###} m esce dal corpo: riduci Radius.";
                return null;
            }

            Vector3d generatrice = ala.Punti[i] - alaEsterna.Punti[i];
            generatrice.Unitize();
            fileControllo[0][i] = ala.Punti[i];
            fileControllo[1][i] = ala.Punti[i] + generatrice * (Manico * ala.Punti[i].DistanceTo(giunzione.Punti[i]));
            fileControllo[2][i] = punto - direzione * (Manico * lunghezza);
            fileControllo[3][i] = punto;
        }

        #endregion

        #region Superficie del raccordo e scarto dei suoi bordi

        int ultimo = stazioni - 1;
        bool vivo = fileControllo.All(fila => fila[0].DistanceTo(fila[ultimo]) < 0.1 * Tolleranza);
        if (vivo)
            foreach (Point3d[] fila in fileControllo) fila[ultimo] = fila[0];

        Brep? superficie = SuperficieInterpolata.DaFileDiControllo(fileControllo)?.ToBrep();
        if (superficie is not null && !vivo)
        {
            /* Bordo d'uscita spesso: una striscia fra le due curve estreme. */
            Curve Estrema(int k) => new BezierCurve(fileControllo.Select(fila => fila[k])).ToNurbsCurve();
            Brep? striscia = NurbsSurface.CreateRuledSurface(Estrema(ultimo), Estrema(0))?.ToBrep();
            superficie = striscia is not null && Brep.JoinBreps([superficie, striscia], Tolleranza) is { Length: 1 } unite ? unite[0] : null;
            superficie?.JoinNakedEdges(Tolleranza);
        }

        Curve[] bordi = superficie is null ? [] : Curve.JoinCurves(superficie.DuplicateNakedEdgeCurves(true, true), TolleranzaUnione);
        if (superficie is not { IsValid: true } || bordi.Length != 2 || bordi.Any(bordo => !bordo.IsClosed))
        {
            motivo = "la superficie del raccordo non si chiude attorno al profilo.";
            return null;
        }

        double DistanzaDallaCentina(Curve curva) => Math.Abs((Vector3d)curva.PointAtNormalizedLength(0.37) * apertura - posizione);
        Curve bordoAla = DistanzaDallaCentina(bordi[0]) < DistanzaDallaCentina(bordi[1]) ? bordi[0] : bordi[1];
        Curve bordoCorpo = ReferenceEquals(bordoAla, bordi[0]) ? bordi[1] : bordi[0];

        double scartoAla = Scarto(bordoAla, punto => sezione.ClosestPoint(punto, out double parametro) ? sezione.PointAt(parametro) : punto);
        double scartoCorpo = Scarto(bordoCorpo, corpo.ClosestPoint);
        if (scartoCorpo > TolleranzaUnione)
        {
            codaLunga = true;
            motivo = $"il raccordo si stacca dal corpo di {scartoCorpo * 1000.0:0.0} mm: riduci Tail Length ({coda:0.###} m) o Radius ({raggio:0.###} m).";
            return null;
        }

        #endregion

        return new RaccordoKarman(superficie, anello, bordoAla, bordoCorpo, corda, raggio, coda, scartoAla, scartoCorpo, apertura, posizione, indice);
    }

    #endregion

    #region Verso dell'apertura, sezioni e punti piu vicini

    /// <summary>
    /// Vero se la direzione, dalla giunzione, esce dal corpo; falso se ci entra.
    /// </summary>
    /// <remarks>
    /// Si guarda la sezione del corpo alla Y del centro della giunzione: a distanze crescenti dai due lati,
    /// la prima volta che un punto e dentro e l'altro fuori decide. Il centro dell'ingombro del corpo non
    /// basta (deriva su un trave di coda basso): serve solo se la sezione non e chiusa.
    /// </remarks>
    private static bool VersoEsterno(Brep corpo, Curve anello, Point3d centro, Vector3d direzione)
    {
        Plane piano = new(centro, Vector3d.YAxis);
        BoundingBox ingombro = anello.GetBoundingBox(true);
        if (Intersection.BrepPlane(corpo, piano, 0.1 * Tolleranza, out Curve[] tratti, out _))
        {
            Curve[] contorni = [.. Curve.JoinCurves(tratti, TolleranzaUnione).Where(curva => curva.IsClosed)];
            bool Dentro(Point3d punto) => contorni.Count(contorno => contorno.Contains(punto, piano, 0.1 * Tolleranza) == PointContainment.Inside) % 2 == 1;
            foreach (double frazione in new[] { 0.005, 0.01, 0.02, 0.04, 0.07, 0.1, 0.15, 0.2, 0.3 })
            {
                Vector3d passo = direzione * (frazione * (ingombro.Max.Y - ingombro.Min.Y));
                bool avanti = Dentro(centro + passo), indietro = Dentro(centro - passo);
                if (avanti != indietro) return indietro;
            }
        }
        return (centro - corpo.GetBoundingBox(true).Center) * direzione >= 0.0;
    }

    /// <summary>Distanza massima fra una curva e il punto piu vicino dato dalla funzione.</summary>
    private static double Scarto(Curve curva, Func<Point3d, Point3d> vicino)
        => Enumerable.Range(0, 300).Max(i =>
        {
            Point3d punto = curva.PointAt(curva.Domain.ParameterAt(i / 300.0));
            return punto.DistanceTo(vicino(punto));
        });

    /// <summary>Profilo della portante nel piano normale all'apertura; null se non e chiuso.</summary>
    private static Curve? Sezione(Brep portante, Vector3d apertura, double posizione)
        => Intersection.BrepPlane(portante, new Plane(Point3d.Origin + apertura * posizione, apertura), 0.1 * Tolleranza, out Curve[] tratti, out _)
            ? Curve.JoinCurves(tratti, TolleranzaUnione).Where(curva => curva.IsClosed).MaxBy(curva => curva.GetLength())
            : null;

    /// <summary>
    /// Punto del Brep piu vicino e normale unitaria li; su uno spigolo la normale di una delle due facce.
    /// </summary>
    private static Vector3d NormaleVicina(Brep solido, Point3d punto, out Point3d vicino)
    {
        solido.ClosestPoint(punto, out vicino, out ComponentIndex dove, out _, out _, 0.0, out Vector3d normale);
        if (dove.ComponentIndexType != ComponentIndexType.BrepFace)
        {
            int spigolo = dove.ComponentIndexType == ComponentIndexType.BrepEdge ? dove.Index : solido.Vertices[dove.Index].EdgeIndices()[0];
            BrepFace faccia = solido.Faces[solido.Edges[spigolo].AdjacentFaces()[0]];
            faccia.ClosestPoint(vicino, out double parametroU, out double parametroV);
            normale = faccia.NormalAt(parametroU, parametroV);
        }
        normale.Unitize();
        return normale;
    }

    #endregion

    #region Taglio delle parti coperte e unione con ala e corpo

    /// <summary>
    /// Toglie dall'ala e dal corpo le parti coperte dai raccordi e unisce tutto.
    /// </summary>
    /// <remarks>Output: un solo Brep se tutto combacia; altrimenti i pezzi, con un avviso.</remarks>
    private static List<Brep> Unisci(IReadOnlyList<Brep> portanti, Brep corpo, List<RaccordoKarman> raccordi, List<(bool, string)> problemi)
    {
        List<Brep> pezzi = [];
        foreach (RaccordoKarman raccordo in raccordi)
        {
            Brep[]? esterna = portanti[raccordo.IndicePortante].Trim(
                new Plane(Point3d.Origin + raccordo.Apertura * raccordo.Pos, -raccordo.Apertura), 0.1 * Tolleranza);
            if (esterna is not { Length: > 0 })
            {
                problemi.Add((false, "Il taglio della superficie alla centina del raccordo non e riuscito: do i raccordi, senza unirli."));
                return [];
            }
            pezzi.AddRange(esterna);
            pezzi.Add(raccordo.Superficie);
        }

        /* Del corpo si toglie la zona sotto i raccordi: i pezzi toccati dalle giunzioni e quelli che
           confinano con loro senza passare dal bordo di un raccordo (la cucitura del corpo puo dividerla). */
        Brep[]? parti = corpo.Split(raccordi.Select(raccordo => raccordo.BordoCorpo), TolleranzaUnione);
        Point3d[] sotto = [.. raccordi.SelectMany(raccordo => Enumerable.Range(0, 40)
            .Select(i => raccordo.Giunzione.PointAt(raccordo.Giunzione.Domain.ParameterAt((i + 0.5) / 40.0))))];
        static bool Tocca(Brep parte, Point3d punto) => parte.ClosestPoint(punto).DistanceTo(punto) < TolleranzaUnione;
        bool SulBordo(Point3d punto) => raccordi.Any(raccordo =>
            raccordo.BordoCorpo.ClosestPoint(punto, out double parametro, 2.0 * TolleranzaUnione) && parametro >= raccordo.BordoCorpo.Domain.T0);

        List<Brep> tenute = [.. parti ?? []];
        Queue<Brep> tolte = new(tenute.Where(parte => sotto.Any(punto => Tocca(parte, punto))));
        tenute.RemoveAll(tolte.Contains);
        while (tolte.TryDequeue(out Brep? tolta))
        {
            Point3d[] confini = [.. tolta.Edges.Where(spigolo => spigolo.Valence == EdgeAdjacency.Naked)
                .SelectMany(spigolo => new[] { 0.21, 0.5, 0.83 }.Select(frazione => spigolo.PointAt(spigolo.Domain.ParameterAt(frazione))))
                .Where(punto => !SulBordo(punto))];
            foreach (Brep vicina in tenute.Where(parte => confini.Any(punto => Tocca(parte, punto))).ToArray())
            {
                tenute.Remove(vicina);
                tolte.Enqueue(vicina);
            }
        }
        if (tenute.Count == 0 || parti!.Length <= raccordi.Count)
        {
            problemi.Add((false, "Il taglio del corpo lungo il raccordo non e riuscito: do i raccordi, senza unirli."));
            return [];
        }
        pezzi.AddRange(tenute);

        List<Brep> uniti = [.. Brep.JoinBreps(pezzi, TolleranzaUnione) ?? []];
        foreach (Brep unito in uniti)
            if (unito.IsSolid && unito.SolidOrientation == BrepSolidOrientation.Inward) unito.Flip();
        if (uniti.Count != 1)
            problemi.Add((false, $"Ala, raccordo e corpo restano in {uniti.Count} pezzi: i bordi non combaciano ovunque."));
        return uniti;
    }

    #endregion

    #region Lettura del profilo da un anello, aperto al bordo d'uscita

    /// <summary>
    /// Anello di profilo campionato da bordo d'uscita, dorso, bordo d'entrata, ventre, bordo d'uscita.
    /// </summary>
    /// <remarks>
    /// Frazioni: frazione d'arco dal bordo d'uscita lungo il proprio ramo (0 al bordo d'uscita, 1 a quello
    /// d'entrata), uguale per tutti i profili: i punti con lo stesso indice si corrispondono.
    /// </remarks>
    private sealed record Profilo(Point3d[] Punti, Vector3d[] Tangenti, double[] Frazioni, double Corda, double SpessoreUscita)
    {
        /// <summary>Legge l'anello; null se degenere. Alto: verso del primo ramo.</summary>
        public static Profilo? Da(Curve anello, Vector3d alto)
        {
            Curve curva = anello.DuplicateCurve();
            BoundingBox ingombro = curva.GetBoundingBox(true);
            double lunghezzaY = ingombro.Max.Y - ingombro.Min.Y;
            if (lunghezzaY < 10.0 * TolleranzaUnione) return null;

            /* Spigoli vivi vicino al bordo d'uscita: uno (aguzzo) o due (spesso). */
            double inizio = curva.Domain.T0, fine = curva.Domain.T1, scostamento = 1e-7 * curva.Domain.Length;
            List<double> spigoli = [inizio];
            double partenzaRicerca = inizio;
            while (spigoli.Count < 500 && curva.GetNextDiscontinuity(Continuity.G1_continuous, partenzaRicerca, fine, out double trovato))
            {
                spigoli.Add(trovato);
                partenzaRicerca = trovato;
            }
            List<double> uscita = [];
            foreach (double parametro in spigoli)
            {
                double prima = parametro - scostamento < inizio ? fine - scostamento : parametro - scostamento, dopo = parametro + scostamento > fine ? inizio + scostamento : parametro + scostamento;
                if (Vector3d.VectorAngle(curva.TangentAt(prima), curva.TangentAt(dopo)) > 0.7
                    && curva.PointAt(parametro).Y > ingombro.Max.Y - 0.06 * lunghezzaY
                    && !uscita.Any(altro => curva.PointAt(altro).DistanceTo(curva.PointAt(parametro)) < 1e-5 * lunghezzaY))
                    uscita.Add(parametro);
            }

            double spessore = 0.0;
            if (uscita.Count >= 2)
            {
                double sopra = uscita.MaxBy(parametro => (Vector3d)curva.PointAt(parametro) * alto), sotto = uscita.MinBy(parametro => (Vector3d)curva.PointAt(parametro) * alto);
                Point3d puntoSotto = curva.PointAt(sotto);
                spessore = curva.PointAt(sopra).DistanceTo(puntoSotto);
                curva.ChangeClosedCurveSeam(sopra);
                curva.ClosestPoint(puntoSotto, out double taglio);
                if (curva.Split(taglio) is not { Length: 2 } parti) return null;
                curva = parti[0].GetLength() > parti[1].GetLength() ? parti[0] : parti[1];
            }
            else
            {
                double partenza = uscita.Count == 1 ? uscita[0]
                    : Enumerable.Range(0, 4000).Select(i => curva.Domain.ParameterAt(i / 4000.0)).MaxBy(parametro => curva.PointAt(parametro).Y);
                curva.ChangeClosedCurveSeam(partenza);
            }

            if ((curva.PointAtNormalizedLength(0.25) - curva.PointAtNormalizedLength(0.75)) * alto < 0.0) curva.Reverse();

            Point3d bordoUscita = 0.5 * (curva.PointAtStart + curva.PointAtEnd);
            double parametroEntrata = Enumerable.Range(1, 3999).Select(i => curva.Domain.ParameterAt(i / 4000.0)).MaxBy(parametro => curva.PointAt(parametro).DistanceToSquared(bordoUscita));
            double corda = curva.PointAt(parametroEntrata).DistanceTo(bordoUscita);
            Curve? dorso = curva.Trim(curva.Domain.T0, parametroEntrata), ventre = curva.Trim(parametroEntrata, curva.Domain.T1);
            if (dorso is null || ventre is null) return null;

            int totale = 2 * StazioniPerRamo + 1;
            Point3d[] punti = new Point3d[totale];
            Vector3d[] tangenti = new Vector3d[totale];
            double[] frazioni = new double[totale];
            for (int i = 0; i < totale; i++)
            {
                bool primo = i <= StazioniPerRamo;
                frazioni[i] = 0.5 * (1.0 - Math.Cos(Math.PI * (primo ? i : totale - 1 - i) / StazioniPerRamo));
                Curve ramo = primo ? dorso : ventre;
                double frazione = primo ? frazioni[i] : 1.0 - frazioni[i];
                if (!ramo.NormalizedLengthParameter(frazione, out double parametro)) parametro = ramo.Domain.ParameterAt(frazione);
                punti[i] = ramo.PointAt(parametro);
                tangenti[i] = ramo.TangentAt(parametro);
            }
            return new Profilo(punti, tangenti, frazioni, corda, spessore);
        }
    }

    #endregion
}
