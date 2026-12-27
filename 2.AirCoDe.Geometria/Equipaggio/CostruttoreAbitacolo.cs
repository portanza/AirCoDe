using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Masse;
using AirCoDe.Geometria.Strutture;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Equipaggio;

/// <summary>Spazio attorno a una persona [m]: da testa, spalle e piedi alla superficie della fusoliera intera, negativo = esce. SedileSotto: di quanto il sedile affonda nella vasca.</summary>
public readonly record struct SpazioPilota(double Testa, double Spalle, double Piedi, double SedileSotto);

/// <summary>Guscio interno, sedili e spazio di ogni pilota. Metri, terna Rhino.</summary>
public sealed record Abitacolo(PezzoStrutturale Guscio, IReadOnlyList<PezzoStrutturale> Sedili, IReadOnlyList<SpazioPilota> Spazi, double Inizio, double Fine);

/// <summary>
/// Costruisce il guscio interno dell'abitacolo: la vasca che accoglie i piloti, con i sedili.
/// </summary>
/// <remarks>
/// Input: fusoliera intera e curva di taglio della capottina in metri, posti dei piloti, distanza dalla superficie esterna, spessore,
/// materiale. Output: <see cref="Abitacolo"/>.
/// La vasca va dai pedali del primo pilota allo schienale dell'ultimo. In ogni sezione segue la fusoliera, piu in dentro della distanza
/// data, dove stanno le ordinate; negli ultimi centimetri in alto si avvicina al guscio esterno e lo raggiunge sul bordo della capottina:
/// li si incolla. Il sedile segue la schiena e le cosce: largo sotto, stretto e arrotondato in alto, per lasciare posto a chi sta dietro.
/// </remarks>
public static class CostruttoreAbitacolo
{
    /// <summary>Distanza dal guscio esterno lungo il bordo, e altezza della fascia in cui la vasca ci arriva [m].</summary>
    private const double DistanzaBordo = 0.003, AltezzaBordo = 0.10;

    #region Costruzione

    /// <summary>Spazio lasciato all'ordinata che sta davanti ai monconi dell'ala [m].</summary>
    private const double PostoOrdinata = 0.02;

    /// <summary>Costruisce vasca e sedili; null se la vasca non riesce, spiegato in diagnostica.</summary>
    /// <remarks>Con l'attacco dell'ala dietro la schiena dell'ultimo pilota, vasca e sedili si fermano davanti a lui e continuano solo sopra i monconi. Vani = lo spazio
    /// delle ruote (<see cref="Fusoliera.AppoggiRuote"/>): dove uno sale oltre il fondo, la vasca si apre attorno a lui.</remarks>
    public static Abitacolo? Costruisci(Brep corpo, Curve taglio, IReadOnlyList<PostoPilota> posti, double distanza, double spessore, Materiale materiale, double tolleranza, IDiagnostica diagnostica, AttaccoAla? attacco = null, IReadOnlyList<BoundingBox>? vani = null)
    {
        PostoPilota primo = posti.MinBy(posto => posto.Anche.Y)!, ultimo = posti.MaxBy(posto => posto.Anche.Y)!;
        BoundingBox ingombro = corpo.GetBoundingBox(true);
        double lungo = ingombro.Max.Y - ingombro.Min.Y;
        double inizio = Math.Max(primo.Caviglie.Y - 0.07 * primo.Statura, ingombro.Min.Y + 0.02 * lungo);
        double fine = Math.Min(FineVasca(ultimo), ingombro.Max.Y - 0.02 * lungo);
        if (!(fine - inizio > 0.5))
        {
            diagnostica.Errore("Pilots", "I piloti non stanno nella fusoliera: controlla Seat Point, in metri, con la distanza dal naso in Y.");
            return null;
        }

        #region Punti della vasca

        Curve laterale = Curve.ProjectToPlane(taglio, Plane.WorldYZ);
        int stazioni = Math.Max(10, (int)Math.Ceiling((fine - inizio) / 0.08) + 1);
        double[] bordo = [0.0, 0.2, 0.4, 0.6, 0.8, 1.0];
        const int inMezzo = 14;
        List<Point3d> punti = [];
        int perSezione = 0;
        for (int i = 0; i < stazioni; i++)
        {
            double y = inizio + (fine - inizio) * i / (stazioni - 1);
            if (Sotto(corpo, y, Orlo(laterale, y), tolleranza, diagnostica) is not { } sotto || !(sotto.GetLength() > 4.0 * AltezzaBordo))
            {
                diagnostica.Errore("Body", $"A y = {y:0.##} m la fusoliera non da una sezione abbastanza grande per la vasca. Sposta il pilota piu indietro.");
                return null;
            }
            double totale = sotto.GetLength();
            double[] lunghezze = [.. bordo.Select(parte => parte * AltezzaBordo),
                .. Enumerable.Range(1, inMezzo).Select(k => AltezzaBordo + (totale - 2.0 * AltezzaBordo) * k / (inMezzo + 1)),
                .. bordo.Reverse().Select(parte => totale - parte * AltezzaBordo)];
            perSezione = lunghezze.Length;
            double mezzo = sotto.GetBoundingBox(true).Max.Z;
            foreach (double lunghezza in lunghezze)
            {
                sotto.LengthParameter(Math.Clamp(lunghezza, 0.0, totale), out double t);
                Point3d punto = sotto.PointAt(t);
                Vector3d dentro = Vector3d.CrossProduct(sotto.TangentAt(t), Vector3d.YAxis);
                dentro.Unitize();
                if (dentro * (new Point3d(0.0, y, mezzo) - punto) < 0.0) dentro = -dentro;
                punti.Add(punto + dentro * DistanzaVasca(Math.Min(lunghezza, totale - lunghezza), distanza));
            }
        }

        #endregion

        #region Guscio e sedili

        /* Il posto dei monconi e della loro ordinata, da un fianco all'altro e fino in basso. L'ordinata torna stretta un poco sopra i monconi, al massimo di quanto e larga. */
        Brep? monconi = null;
        if (attacco is { Appoggi.Count: > 0, Passaggi.Count: > 0 } && attacco.Appoggi.Min(appoggio => appoggio.Y) - PostoOrdinata is var davanti && davanti > ultimo.Anche.Y)
        {
            double larga = attacco.Spinotti.Count == 0 ? attacco.Diametro
                : ingombro.Max.X - attacco.Spinotti.Min(asse => Math.Abs(asse.FromX)) + AttaccoAla.OltreSpinotto * attacco.Diametro;
            monconi = new BoundingBox(new Point3d(ingombro.Min.X - 1.0, davanti, ingombro.Min.Z - 1.0), new Point3d(ingombro.Max.X + 1.0, ingombro.Max.Y + 1.0, attacco.Passaggi.Max(passaggio => passaggio.Max.Z) + larga)).ToBrep();
        }
        double precisa = Math.Min(tolleranza, 0.01 * spessore);
        bool Tocca(Brep pezzo, Brep altro) => Intersection.BrepBrep(pezzo, altro, precisa, out Curve[] incroci, out _) && incroci.Length > 0;
        Brep? Senza(Brep? pezzo, Brep? altro) => pezzo is null || altro is null || !Tocca(pezzo, altro) ? pezzo
            : Brep.CreateBooleanDifference([pezzo], [altro], precisa)?.Where(parte => parte.IsSolid).MaxBy(parte => parte.GetVolume());
        Brep? Libero(Brep pezzo) => Senza(pezzo, monconi);
        /* Le fiancate finiscono contro le ordinate: un poco di aria anche li. */
        Brep[] ruote = [.. (vani ?? []).Select(vano => { vano.Inflate(0.0, spessore, 0.0); return vano.ToBrep(); })];

        if (NurbsSurface.CreateThroughPoints(punti, stazioni, perSezione, 3, 3, false, false)?.ToBrep() is not { IsValid: true } vasca
            || Spessa(vasca, spessore, new Point3d(0.0, 0.5 * (inizio + fine), ingombro.Center.Z), tolleranza) is not { } intero
            || ruote.Aggregate(Libero(intero), Senza) is not { } guscio
            || MassaPezzo.DaSolidi("Cockpit shell", "Cockpit", materiale, [guscio], diagnostica) is not { } dati)
        {
            diagnostica.Errore("Thickness", "Il guscio interno non si chiude con questo spessore: cambia di poco Thickness o Clearance.");
            return null;
        }

        List<PezzoStrutturale> sedili = [];
        List<SpazioPilota> spazi = [];
        for (int i = 0; i < posti.Count; i++)
        {
            PostoPilota posto = posti[i];
            string nome = posti.Count > 1 ? $"Seat {i + 1}" : "Seat";
            if (Sedile(corpo, posto, distanza + spessore + 0.003, spessore, tolleranza, diagnostica, out double affonda) is { } sedileIntero && Libero(sedileIntero) is { } sedile
                && MassaPezzo.DaSolidi(nome, "Cockpit", materiale, [sedile], diagnostica) is { } suoi)
                sedili.Add(new PezzoStrutturale(suoi, [sedile], materiale));
            else
                diagnostica.Avviso("Pilots", $"{nome}: il sedile non si costruisce, la persona sta troppo in basso o fuori dalla fusoliera. Sposta Seat Point.");
            if (Pedana(corpo, posto, distanza + spessore, spessore, tolleranza, diagnostica) is { Pezzi: { } pedana }
                && MassaPezzo.DaSolidi(posti.Count > 1 ? $"Seat step {i + 1}" : "Seat step", "Cockpit", materiale, pedana, diagnostica) is { } suaMassa)
                sedili.Add(new PezzoStrutturale(suaMassa, pedana, materiale));
            else if (Gradino(corpo, posto, distanza + spessore, spessore, tolleranza, diagnostica) is not null)
                diagnostica.Avviso("Pilots", $"{nome}: il gradino sotto il sedile non ci sta, la fusoliera li e troppo stretta. Sposta Seat Point.");
            spazi.Add(new SpazioPilota(DentroDi(corpo, posto.Testa, tolleranza) - posto.RaggioTesta,
                new[] { -1.0, 1.0 }.Min(lato => DentroDi(corpo, posto.Spalle + Vector3d.XAxis * (lato * posto.MezzaLarghezza), tolleranza)),
                new[] { -1.0, 1.0 }.Min(lato => DentroDi(corpo, posto.Caviglie + Vector3d.XAxis * (lato * posto.MezzaDistanzaPiedi), tolleranza)) - 0.032 * posto.Statura, affonda));
        }

        foreach (PezzoStrutturale pezzo in sedili.Where(pezzo => pezzo.Geometria.OfType<Brep>().Any(forma => ruote.Any(vano => Tocca(forma, vano)))))
            diagnostica.Avviso("Wheel Supports", $"{pezzo.Dati.Nome}: il vano della ruota gli passa attraverso. Abbassa l'asse della ruota o alza Seat Point.");

        #endregion

        return new Abitacolo(new PezzoStrutturale(dati, [guscio], materiale), sedili, spazi, inizio, fine);
    }

    /// <summary>
    /// Quanto un ingombro della struttura si avvicina al corpo di un pilota [m]: dalla linea del busto, della testa e delle gambe, tolto il loro mezzo spessore.
    /// </summary>
    public static double DistanzaDaPilota(PostoPilota posto, BoundingBox passaggio)
    {
        double minima = double.PositiveInfinity;
        void Prova(Point3d da, Point3d a, double raggio)
        {
            for (int i = 0; i <= 20; i++)
            {
                Point3d punto = da + (a - da) * (i / 20.0);
                minima = Math.Min(minima, passaggio.ClosestPoint(punto).DistanceTo(punto) - raggio);
            }
        }
        double h = posto.Statura;
        Prova(posto.Anche, posto.Spalle, 0.065 * h);
        Prova(posto.Spalle, posto.Testa, 0.050 * h);
        Prova(posto.Anche, posto.Ginocchia, 0.055 * h);
        Prova(posto.Ginocchia, posto.Caviglie, 0.040 * h);
        return minima;
    }

    #endregion

    #region Sezioni della fusoliera

    /// <summary>Distanza della vasca dalla superficie esterna [m], a una certa distanza sotto il suo bordo: cresce dolcemente fino a quella chiesta.</summary>
    internal static double DistanzaVasca(double sottoIlBordo, double distanza)
    {
        double frazione = Math.Clamp(sottoIlBordo / AltezzaBordo, 0.0, 1.0), dolce = frazione * frazione * (3.0 - 2.0 * frazione);
        return DistanzaBordo + (Math.Max(distanza, DistanzaBordo) - DistanzaBordo) * dolce;
    }

    /// <summary>Dove finisce la vasca verso la coda [m]: poco dietro lo schienale dell'ultimo pilota.</summary>
    internal static double FineVasca(PostoPilota ultimo) => PuntiSedile(ultimo, 0.0)[^1].Y + 0.03;

    /// <summary>Quota del bordo della capottina a una distanza dal naso; null dove la capottina non c'e.</summary>
    internal static double? Orlo(Curve laterale, double y)
        => Intersection.CurvePlane(laterale, new Plane(new Point3d(0.0, y, 0.0), Vector3d.YAxis), 1e-6) is { Count: > 0 } incroci ? incroci.Min(incrocio => incrocio.PointA.Z) : null;

    /// <summary>
    /// La parte bassa della sezione, dal bordo della capottina di un lato a quello dell'altro.
    /// </summary>
    /// <remarks>Dove la capottina non c'e o il bordo e troppo in alto, ci si ferma a tre quarti dell'altezza: la vasca resta aperta sopra.</remarks>
    private static Curve? Sotto(Brep corpo, double y, double? orlo, double tolleranza, IDiagnostica diagnostica)
    {
        if (CostruttoreFusoliera.Taglio(corpo, y, tolleranza, diagnostica) is not { } contorno) return null;
        BoundingBox ingombro = contorno.GetBoundingBox(true);
        double quota = QuotaBordo(ingombro, orlo);
        if (Intersection.CurvePlane(contorno, new Plane(new Point3d(0.0, 0.0, quota), Vector3d.ZAxis), tolleranza) is not { Count: >= 2 } incroci) return null;
        double[] tagli = [incroci.MinBy(incrocio => incrocio.PointA.X)!.ParameterA, incroci.MaxBy(incrocio => incrocio.PointA.X)!.ParameterA];
        Curve? bassa = contorno.Split(tagli)?.MinBy(parte => parte.GetBoundingBox(true).Min.Z);
        /* Sempre dallo stesso lato, se no la superficie si attorciglia. */
        if (bassa is not null && bassa.PointAtStart.X > bassa.PointAtEnd.X) bassa.Reverse();
        return bassa;
    }

    /// <summary>Quota del bordo della vasca: quello della capottina, ma non oltre tre quarti dell'altezza della sezione.</summary>
    internal static double QuotaBordo(BoundingBox sezione, double? orlo)
    {
        double massima = sezione.Min.Z + 0.75 * (sezione.Max.Z - sezione.Min.Z);
        return Math.Min(orlo ?? massima, massima);
    }

    /// <summary>Distanza di un punto dalla superficie; negativa se sta fuori.</summary>
    private static double DentroDi(Brep corpo, Point3d punto, double tolleranza)
        => corpo.ClosestPoint(punto).DistanceTo(punto) * (corpo.IsPointInside(punto, tolleranza, true) ? 1.0 : -1.0);

    #endregion

    #region Sedile

    /// <summary>Mezza larghezza del sedile sotto le cosce, in frazione della statura.</summary>
    internal const double MezzoSedile = 0.130;

    /// <summary>Linea del sedile vista di lato, dalle cosce alle spalle, scostata dal corpo.</summary>
    internal static Point3d[] PuntiSedile(PostoPilota posto, double scosto)
        => [.. CostruttorePilota.LineaSedile(posto).Select((punto, i) => punto.Da + punto.Verso * (posto.Sporgenze[i] * posto.Statura + scosto))];

    /// <summary>Sedile come solido; null se non riesce. Affonda = di quanto il suo punto piu basso supera la vasca [m].</summary>
    private static Brep? Sedile(Brep corpo, PostoPilota posto, double rientro, double spessore, double tolleranza, IDiagnostica diagnostica, out double affonda)
    {
        affonda = 0.0;
        const int campioni = 18;
        Curve linea = Curve.CreateInterpolatedCurve(PuntiSedile(posto, 0.004), 3);
        List<Point3d> punti = [];
        double[] parametri = linea.DivideByCount(campioni - 1, true);
        for (int i = 0; i < campioni; i++)
        {
            Point3d centro = linea.PointAt(parametri[i]);
            double mezza = 0.0, salita = i / (campioni - 1.0), tondo = Math.Clamp((salita - 0.80) / 0.20, 0.0, 1.0);
            if (CostruttoreFusoliera.Taglio(corpo, centro.Y, tolleranza, diagnostica) is { } contorno
                && Intersection.CurvePlane(contorno, new Plane(centro, Vector3d.ZAxis), tolleranza) is { Count: >= 2 } incroci)
            {
                mezza = incroci.Max(incrocio => Math.Abs(incrocio.PointA.X)) - rientro;
                affonda = Math.Max(affonda, contorno.GetBoundingBox(true).Min.Z + rientro + spessore - centro.Z);
            }
            if (!(mezza > 0.03 * posto.Statura)) return null;
            /* Largo sotto le cosce, stretto dietro la schiena: di fianco allo schienale passano i piedi di chi sta dietro. */
            double stretto = Math.Clamp((salita - 0.25) / 0.20, 0.0, 1.0);
            stretto *= stretto * (3.0 - 2.0 * stretto);
            mezza = Math.Min(mezza, (MezzoSedile - 0.042 * stretto) * posto.Statura) * Math.Sqrt(1.0 - 0.7 * tondo * tondo);
            punti.Add(centro - Vector3d.XAxis * mezza);
            punti.Add(centro + Vector3d.XAxis * mezza);
        }
        /* Lo spessore cresce dalla parte opposta al corpo della persona. */
        return NurbsSurface.CreateThroughPoints(punti, campioni, 2, 3, 1, false, false)?.ToBrep() is { IsValid: true } faccia
            ? Spessa(faccia, spessore, posto.Anche + posto.Dorso * (0.2 * posto.Statura), tolleranza, versoIlPunto: false) : null;
    }

    #region Gradino sotto il sedile

    /// <summary>Altezza minima del sedile sul fondo della vasca perche serva un gradino [m].</summary>
    private const double GradinoMinimo = 0.04;

    /// <summary>Dove il piede della barra sta rispetto alle anche [m], in Y: davanti al bordo del sedile.</summary>
    internal static double PiedeBarra(PostoPilota posto)
    {
        (Point3d bordo, Vector3d verso) = CostruttorePilota.LineaSedile(posto)[0];
        return Math.Min(posto.PresaBarra.Y - 0.03, bordo.Y + verso.Y * posto.Sporgenze[0] * posto.Statura - 0.070);
    }

    /// <summary>
    /// Il gradino che regge il sedile: quota del suo piano, inizio davanti alla barra, fine sotto le anche; null se il sedile sta gia sul fondo.
    /// </summary>
    /// <remarks>Come negli alianti veri: un piano su cui poggia il sedile e da cui esce la barra; davanti scende, e ai lati della barra passano le gambe.</remarks>
    private static (double Quota, double Davanti, double Dietro)? Gradino(Brep corpo, PostoPilota posto, double rientro, double spessore, double tolleranza, IDiagnostica diagnostica)
    {
        Point3d sotto = PuntiSedile(posto, 0.004 + spessore).MinBy(punto => punto.Z);
        double quota = sotto.Z - 0.003, davanti = PiedeBarra(posto) - 0.075;
        return CostruttoreFusoliera.Taglio(corpo, davanti, tolleranza, diagnostica) is { } sezione && quota - spessore - (sezione.GetBoundingBox(true).Min.Z + rientro) > GradinoMinimo
            ? (quota, davanti, posto.Anche.Y + 0.06 * posto.Statura) : null;
    }

    /// <summary>Piano e alzata del gradino, due solidi larghi quanto la vasca, con la quota del piano; null se non serve o se uno dei due non riesce.</summary>
    /// <remarks>Rientro: distanza della faccia interna della vasca dalla fusoliera.</remarks>
    internal static (double Quota, Brep[] Pezzi)? Pedana(Brep corpo, PostoPilota posto, double rientro, double spessore, double tolleranza, IDiagnostica diagnostica)
    {
        if (Gradino(corpo, posto, rientro, spessore, tolleranza, diagnostica) is not { } gradino) return null;
        rientro += 0.003;
        /* La vasca e scostata in perpendicolare: dove la parete e inclinata, in orizzontale serve piu spazio. Si stringe finche la distanza vera basta. */
        double? Mezza(double y, double z)
        {
            if (CostruttoreFusoliera.Taglio(corpo, y, tolleranza, diagnostica) is not { } sezione
                || Intersection.CurvePlane(sezione, new Plane(new Point3d(0.0, y, z), Vector3d.ZAxis), tolleranza) is not { Count: >= 2 } incroci) return null;
            double mezza = incroci.Max(incrocio => Math.Abs(incrocio.PointA.X)) - rientro;
            for (; mezza > 0.02; mezza -= 0.002)
                if (new[] { -spessore, spessore }.All(scosto => new Point3d(mezza, y, z + scosto) is var spigolo && sezione.ClosestPoint(spigolo, out double t) && sezione.PointAt(t).DistanceTo(spigolo) >= rientro)) return mezza;
            return null;
        }

        const int file = 8;
        double fondo = CostruttoreFusoliera.Taglio(corpo, gradino.Davanti, tolleranza, diagnostica)!.GetBoundingBox(true).Min.Z + rientro + spessore + 0.008;
        /* Dove la pancia e stretta l'alzata parte piu in alto. */
        while (Mezza(gradino.Davanti, fondo) is null)
            if ((fondo += 0.004) > gradino.Quota - spessore - 0.02) return null;
        List<Point3d> piano = [], alzata = [];
        for (int i = 0; i < file; i++)
        {
            double parte = i / (file - 1.0), y = gradino.Davanti + parte * (gradino.Dietro - gradino.Davanti), z = fondo + parte * parte * (gradino.Quota - spessore - fondo);
            if (Mezza(y, gradino.Quota) is not { } largo || Mezza(gradino.Davanti, z) is not { } basso) return null;
            foreach (double lato in new[] { -1.0, 1.0 })
            {
                piano.Add(new Point3d(lato * largo, y, gradino.Quota));
                alzata.Add(new Point3d(lato * basso, gradino.Davanti, z));
            }
        }
        Point3d dentro = new(0.0, 0.5 * (gradino.Davanti + gradino.Dietro), 0.5 * (fondo + gradino.Quota));
        Brep?[] pezzi = [.. new[] { piano, alzata }.Select(punti => NurbsSurface.CreateThroughPoints(punti, file, 2, 3, 1, false, false)?.ToBrep() is { IsValid: true } faccia
            ? Spessa(faccia, spessore, dentro, tolleranza) : null)];
        return pezzi.All(pezzo => pezzo is { IsSolid: true }) ? (gradino.Quota, [.. pezzi.Select(pezzo => pezzo!)]) : null;
    }

    #endregion

    /// <summary>Da una superficie a un solido, ingrossandola verso un punto o dalla parte opposta.</summary>
    private static Brep? Spessa(Brep superficie, double spessore, Point3d dentro, double tolleranza, bool versoIlPunto = true)
    {
        BrepFace faccia = superficie.Faces[0];
        Point3d mezzo = faccia.PointAt(faccia.Domain(0).Mid, faccia.Domain(1).Mid);
        Vector3d normale = faccia.NormalAt(faccia.Domain(0).Mid, faccia.Domain(1).Mid);
        /* Guscio ingrossa dalla parte opposta alla normale. */
        if (normale * (dentro - mezzo) > 0.0 == versoIlPunto) superficie.Flip();
        return CostruttoreCapottina.Guscio(superficie, spessore, Math.Min(tolleranza, 0.1 * spessore));
    }

    #endregion
}
