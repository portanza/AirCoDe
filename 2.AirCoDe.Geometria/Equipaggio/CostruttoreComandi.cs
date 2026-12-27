using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Fusoliera;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Equipaggio;

/// <summary>Un pezzo dell'arredo dell'abitacolo: nome, solido, colore. Solo forma, senza massa.</summary>
public sealed record PezzoArredo(string Nome, Brep Forma, ColoreMateriale Colore);

/// <summary>
/// Disegna quello che il pilota ha intorno: barra, leva dei diruttori, cruscotto, poggiatesta con il suo tubo di traverso.
/// </summary>
/// <remarks>
/// Input: fusoliera intera e curva della capottina in metri, posti dei piloti dal naso alla coda, distanza fra la superficie esterna e la
/// vasca, spessore della vasca. Output: elenco di <see cref="PezzoArredo"/>, metri, terna Rhino.
/// Barra e leva stanno nelle mani della figura: i punti sono quelli di <see cref="PostoPilota"/>. Il cruscotto del primo pilota sta su una
/// colonna fra le gambe, stretto quanto la fusoliera permette in quel punto; quello di chi sta dietro e basso, sul poggiatesta davanti.
/// </remarks>
public static class CostruttoreComandi
{
    #region Colori e misure

    private static readonly ColoreMateriale Legno = new(156, 98, 52), Azzurro = new(48, 98, 158), Metallo = new(172, 176, 180), Gomma = new(66, 68, 72), Nero = new(30, 31, 34),
        Quadrante = new(12, 12, 14), Schermo = new(38, 84, 110), Bianco = new(238, 238, 234);

    /// <summary>Raggio della ghiera di uno strumento da 57 mm, e passo fra due strumenti [m].</summary>
    private const double RaggioStrumento = 0.0285, PassoStrumenti = 0.063;

    #endregion

    #region Costruzione

    /// <summary>Disegna l'arredo di tutti i posti; un pezzo che non si costruisce si salta, e lo si dice.</summary>
    public static IReadOnlyList<PezzoArredo> Costruisci(Brep corpo, Curve taglio, IReadOnlyList<PostoPilota> posti, double distanza, double spessore, double tolleranza, IDiagnostica diagnostica)
    {
        double rientro = distanza + spessore;
        List<PezzoArredo> pezzi = [];
        void Metti(string nome, Brep? forma, ColoreMateriale colore)
        {
            if (forma is not { IsValid: true, IsSolid: true }) { diagnostica.Avviso("Pilots", $"{nome}: il pezzo non si costruisce."); return; }
            pezzi.Add(new PezzoArredo(nome, forma.InFuori(), colore));
        }
        Curve? Sezione(double y) => CostruttoreFusoliera.Taglio(corpo, y, tolleranza, diagnostica);
        Curve laterale = Curve.ProjectToPlane(taglio, Plane.WorldYZ);

        for (int i = 0; i < posti.Count; i++)
        {
            PostoPilota posto = posti[i];
            string di = posti.Count > 1 ? $" {i + 1}" : "";
            Vector3d asse = PostoPilota.AsseImpugnatura;

            #region Barra, con la cuffia alla base

            Point3d presa = posto.PresaBarra;
            /* Il piede sta davanti al bordo del sedile, con la sua cuffia: la barra passa fra le gambe senza attraversarlo. */
            double yBase = CostruttoreAbitacolo.PiedeBarra(posto);
            if (Sezione(yBase) is { } sottoBarra)
            {
                /* Con il sedile alto la barra esce dal gradino, come negli alianti veri. */
                Point3d piede = new(posto.Anche.X, yBase, CostruttoreAbitacolo.Pedana(corpo, posto, rientro, spessore, tolleranza, diagnostica)?.Quota ?? sottoBarra.GetBoundingBox(true).Min.Z + rientro);
                Metti("Stick grip" + di, Tornito(presa - asse * 0.060, asse, [(0.0, 0.012), (0.010, 0.016), (0.045, 0.014), (0.080, 0.017), (0.112, 0.015), (0.122, 0.008)], true), Legno);
                Vector3d stelo = presa - asse * 0.060 - piede;
                double lungo = stelo.Length;
                stelo.Unitize();
                Metti("Stick" + di, Tornito(piede, stelo, [(0.0, 0.009), (lungo, 0.009)], false), Metallo);
                Metti("Stick boot" + di, Tornito(piede, Vector3d.ZAxis, [(0.0, 0.055), (0.018, 0.046), (0.024, 0.050), (0.040, 0.036), (0.046, 0.040), (0.062, 0.024), (0.068, 0.027), (0.090, 0.013)], false), Gomma);
            }

            #endregion

            #region Leva dei diruttori, sulla parete sinistra

            Point3d mano = posto.PresaLeva, sotto = mano - asse * 0.055;
            Point3d perno = new(0.0, mano.Y - 0.17, mano.Z - 0.05);
            if (Sezione(perno.Y) is { } parete && MezzaLarghezza(parete, perno, tolleranza) is double mezza)
            {
                perno.X = mezza - rientro - 0.012;
                Metti("Airbrake grip" + di, Tornito(sotto, asse, [(0.0, 0.010), (0.012, 0.014), (0.090, 0.014), (0.104, 0.009)], true), Azzurro);
                Vector3d leva = perno - sotto;
                double lungo = leva.Length;
                leva.Unitize();
                Metti("Airbrake lever" + di, Tornito(sotto, leva, [(0.0, 0.007), (lungo, 0.007)], false), Metallo);
                Metti("Airbrake pivot" + di, Tornito(perno - Vector3d.XAxis * 0.010, Vector3d.XAxis, [(0.0, 0.020), (0.020, 0.020)], false), Metallo);
            }

            #endregion

            #region Poggiatesta e tubo di traverso

            Vector3d dietroTesta = posto.DietroTesta;
            Point3d cuscino = posto.Testa + dietroTesta * (posto.SporgenzaNuca + 0.004);
            Metti("Headrest" + di, Piastra(new Plane(cuscino, Vector3d.XAxis, posto.Nuca), 0.17, 0.17, 0.12, 0.030, dietroTesta * 0.040, tolleranza), Nero);
            Point3d traverso = cuscino + dietroTesta * 0.052;
            double bordo = double.NaN;
            if (Sezione(traverso.Y) is { } dove)
            {
                bordo = CostruttoreAbitacolo.QuotaBordo(dove.GetBoundingBox(true), CostruttoreAbitacolo.Orlo(laterale, traverso.Y));
                traverso.Z = Math.Min(traverso.Z, bordo - 0.030);
            }
            /* Il tubo arriva alla vasca, che vicino al bordo si accosta al guscio esterno; dietro l'ultimo pilota la vasca non c'e e arriva al guscio. */
            double scostoTubo = traverso.Y > CostruttoreAbitacolo.FineVasca(posti[^1]) ? 0.004 : CostruttoreAbitacolo.DistanzaVasca(bordo - traverso.Z, distanza) + spessore;
            if (!double.IsNaN(bordo) && MezzaLarghezza(Sezione(traverso.Y)!, traverso, tolleranza) is double apertura && apertura - scostoTubo > 0.10)
            {
                double mezzo = apertura - scostoTubo;
                Metti("Headrest tube" + di, Tornito(traverso - Vector3d.XAxis * mezzo, Vector3d.XAxis, [(0.0, 0.011), (2.0 * mezzo, 0.011)], false), Metallo);
                foreach (double lato in new[] { -0.045, 0.045 })
                {
                    Point3d da = traverso + Vector3d.XAxis * lato;
                    Vector3d sostegno = cuscino + dietroTesta * 0.030 + Vector3d.XAxis * lato - da;
                    double lungo = sostegno.Length;
                    sostegno.Unitize();
                    Metti("Headrest support" + di, Tornito(da, sostegno, [(0.0, 0.006), (lungo, 0.006)], false), Metallo);
                }
            }

            #endregion

            #region Cruscotto

            if (i == 0)
            {
                Point3d stinco = posto.Ginocchia + (posto.Caviglie - posto.Ginocchia) * 0.55;
                if (Sezione(stinco.Y) is not { } sezione) continue;
                BoundingBox ingombro = sezione.GetBoundingBox(true);
                double basso = stinco.Z + 0.050 * posto.Statura, alto = Math.Min(ingombro.Max.Z - 0.045, basso + 0.21);
                if (alto - basso < 2.0 * RaggioStrumento + 0.02)
                {
                    diagnostica.Avviso("Pilots", "Fra le gambe del primo pilota e la capottina non c'e posto per il cruscotto: abbassa Pedal Height o sposta Seat Point piu indietro.");
                    continue;
                }
                double Largo(double z, double margine) => MezzaLarghezza(sezione, new Point3d(0.0, stinco.Y, z), tolleranza) is double meta ? 2.0 * Math.Clamp(meta - margine, 0.05, 0.19) : 0.10;
                double largo = Largo(0.5 * (basso + alto), 0.035), cima = Math.Min(largo, Largo(alto, 0.020));
                Vector3d su = new(0.0, -0.18, 1.0);
                su.Unitize();
                Plane faccia = new(new Point3d(0.0, stinco.Y, 0.5 * (basso + alto)), Vector3d.XAxis, su);
                Pannello(faccia, largo, cima, alto - basso, di, true);
                double fondo = ingombro.Min.Z + rientro;
                Metti("Panel column" + di, Piastra(new Plane(new Point3d(0.0, stinco.Y - 0.020, 0.5 * (fondo + basso + 0.02)), Vector3d.XAxis, Vector3d.ZAxis), 0.045, 0.045, basso + 0.02 - fondo, 0.010, -Vector3d.YAxis * 0.050, tolleranza), Bianco);
            }
            else
            {
                PostoPilota davanti = posti[i - 1];
                Vector3d su = new(0.0, -0.15, 1.0);
                su.Unitize();
                Point3d centro = new(0.0, davanti.Testa.Y + davanti.SporgenzaNuca + 0.135, davanti.Testa.Z - 0.050);
                Pannello(new Plane(centro, Vector3d.XAxis, su), 0.29, 0.25, 0.085, di, false);
            }

            void Pannello(Plane faccia, double largo, double cima, double alto, string quale, bool schermo)
            {
                Vector3d avanti = faccia.ZAxis;
                if (avanti.Y > 0.0) avanti = -avanti;
                Metti("Instrument panel" + quale, Piastra(faccia, largo, cima, alto, 0.030, avanti * 0.055, tolleranza), Nero);
                int file = Math.Max(1, (int)((alto - 0.010) / PassoStrumenti));
                if (schermo) Metti("Panel screen" + quale, Piastra(faccia, 0.062, 0.062, Math.Min(0.095, alto - 0.03), 0.004, -avanti * 0.003, tolleranza), Schermo);
                for (int fila = 0; fila < file; fila++)
                {
                    double v = (fila - 0.5 * (file - 1)) * PassoStrumenti, spazio = largo + (cima - largo) * Math.Clamp((v + RaggioStrumento + 0.5 * alto) / alto, 0.0, 1.0);
                    List<double> posizioni = [];
                    if (schermo)
                        for (double u = 0.038 + RaggioStrumento; u + RaggioStrumento + 0.004 <= 0.5 * spazio; u += PassoStrumenti) { posizioni.Add(u); posizioni.Add(-u); }
                    else
                    {
                        int quanti = Math.Clamp((int)((spazio - 0.008) / PassoStrumenti), 1, 4);
                        for (int k = 0; k < quanti; k++) posizioni.Add((k - 0.5 * (quanti - 1)) * PassoStrumenti);
                    }
                    foreach (double u in posizioni)
                    {
                        Point3d centro = faccia.PointAt(u, v);
                        Metti("Instrument" + quale, Tornito(centro, -avanti, [(0.0, RaggioStrumento), (0.004, RaggioStrumento), (0.005, RaggioStrumento - 0.002)], false), Metallo);
                        Metti("Dial" + quale, Tornito(centro, -avanti, [(0.0, RaggioStrumento - 0.004), (0.0058, RaggioStrumento - 0.004)], false), Quadrante);
                        double angolo = 2.1 - 9.0 * u + 7.0 * v;
                        Vector3d lancetta = faccia.XAxis * Math.Cos(angolo) + faccia.YAxis * Math.Sin(angolo);
                        Metti("Needle" + quale, Piastra(new Plane(centro - avanti * 0.0056 + lancetta * 0.007, Vector3d.CrossProduct(lancetta, avanti), lancetta), 0.0022, 0.0012, 0.024, 0.0, -avanti * 0.0010, tolleranza), Bianco);
                    }
                }
            }

            #endregion
        }
        return pezzi;
    }

    #endregion

    #region Forme elementari

    /// <summary>Mezza larghezza della sezione alla quota del punto; null se la sezione li non c'e.</summary>
    private static double? MezzaLarghezza(Curve sezione, Point3d punto, double tolleranza)
        => Intersection.CurvePlane(sezione, new Plane(punto, Vector3d.ZAxis), tolleranza) is { Count: >= 2 } incroci ? incroci.Min(incrocio => Math.Abs(incrocio.PointA.X)) : null;

    /// <summary>Solido di rivoluzione: raggi a varie distanze lungo l'asse, uniti da segmenti o da una curva morbida.</summary>
    private static Brep? Tornito(Point3d da, Vector3d asse, (double Lungo, double Raggio)[] profilo, bool morbido)
    {
        Plane piano = new(da, asse);
        Point3d[] punti = [.. profilo.Select(voce => da + asse * voce.Lungo + piano.XAxis * voce.Raggio)];
        Curve curva = morbido ? Curve.CreateInterpolatedCurve(punti, 3) : new PolylineCurve(punti);
        return RevSurface.Create(curva, new Line(da, asse, 1.0))?.ToBrep()?.CapPlanarHoles(1e-6);
    }

    /// <summary>Piastra a trapezio con gli angoli raccordati, centrata sul piano, spessa lungo il vettore.</summary>
    private static Brep? Piastra(Plane piano, double largo, double cima, double alto, double raccordo, Vector3d spessore, double tolleranza)
    {
        Curve contorno = new PolylineCurve([piano.PointAt(-0.5 * largo, -0.5 * alto), piano.PointAt(0.5 * largo, -0.5 * alto), piano.PointAt(0.5 * cima, 0.5 * alto), piano.PointAt(-0.5 * cima, 0.5 * alto), piano.PointAt(-0.5 * largo, -0.5 * alto)]);
        if (raccordo > 0.0) contorno = Curve.CreateFilletCornersCurve(contorno, Math.Min(raccordo, 0.45 * Math.Min(alto, cima)), 1e-5, 0.01) ?? contorno;
        return Surface.CreateExtrusion(contorno, spessore)?.ToBrep()?.CapPlanarHoles(1e-6);
    }

    #endregion
}
