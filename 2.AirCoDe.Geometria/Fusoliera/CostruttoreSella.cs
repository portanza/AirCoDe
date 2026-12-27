using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Fusoliera;

/// <summary>
/// La sella di uno stabilizzatore: il vano in cui si infila da dietro. Metri, terna Rhino.
/// </summary>
/// <remarks>
/// Ala = nome della superficie. Vano = solido da togliere a fusoliera, deriva e struttura. Contorno = lo stesso visto di lato: X = distanza verso coda, Y = quota.
/// Fondo = altezza di fusoliera che resta sotto il vano dove e piu bassa, con il posto in cui sta.
/// </remarks>
public sealed record SellaStabilizzatore(string Ala, Brep Vano, IReadOnlyList<Punto2D> Contorno, double Fondo, double PostoFondo);

/// <summary>
/// Scava nella coda della fusoliera il posto per uno stabilizzatore fatto in un pezzo solo.
/// </summary>
/// <remarks>
/// Input: definizione dello stabilizzatore e pezzi del corpo, in metri e terna Rhino. Il vano segue lo stabilizzatore visto di lato, con
/// l'equilibratore in tutta la sua corsa, piu il gioco; verso coda si allarga soltanto (<see cref="SagomaSella"/>) e resta aperto dietro.
/// Output: <see cref="SellaStabilizzatore"/>, con cui <see cref="Scava"/> apre un pezzo alla volta.
/// </remarks>
public static class CostruttoreSella
{
    #region Misure

    /// <summary>Sezioni dello stabilizzatore attraverso mezza fusoliera, passo piu largo dei punti lungo ognuna [m], passo dell'equilibratore nella sua corsa [gradi].</summary>
    private const int Sezioni = 7;
    private const double PassoPunti = 0.001, PassoCorsa = 2.0;

    /// <summary>Passo dei punti lungo le sezioni della fusoliera [m].</summary>
    private const double PassoCorpo = 0.004;

    /// <summary>Altezza di fusoliera sotto cui si avvisa: sotto il vano deve passare tutta la forza della coda [m].</summary>
    private const double FondoMinimo = 0.02;

    /// <summary>Quanto il vano esce di lato e dietro, perche nessuna sua faccia coincida con quelle del corpo [m].</summary>
    private const double Oltre = 0.05;

    #endregion

    #region Il vano

    /// <summary>Costruisce il vano; null se lo stabilizzatore non incontra la fusoliera o non si puo infilare, spiegato in diagnostica.</summary>
    public static SellaStabilizzatore? Costruisci(AlaConProfili coda, IReadOnlyList<Brep> corpo, double gioco, double tolleranza, IDiagnostica diagnostica)
    {
        #region Lo stabilizzatore visto di lato

        DefinizioneAla ala = coda.Definizione;
        if (!ala.RadiceSulPianoDiSimmetria || Math.Abs(ala.RotazioneXGradi) > 0.01)
        {
            diagnostica.Errore("Tailplane", $"{ala.Nome}: la sella serve a uno stabilizzatore orizzontale, simmetrico e con la radice sul piano di simmetria. Qui va l'uscita di Horizontal Tail.");
            return null;
        }
        if (!coda.ProvaProfiliSezioni([], diagnostica, out ProfiloAla[] profili)
            || CostruttoreAla.CostruisciInMetri(coda, profili, true, tolleranza * UnitaDocumento.UnMetro(), diagnostica, out _) is not { Superfici.Count: > 0 } risultato)
            return null;
        Brep semiala = risultato.Superfici[0];
        IReadOnlyList<LineaCerniera> cerniere = CostruttoreSuperficiMobili.LineeDistese(ala, risultato, diagnostica);

        BoundingBox posto = semiala.GetBoundingBox(true);
        double passo = Math.Min(PassoPunti, 0.5 * gioco);
        List<Punto2D> allaRadice = Corsa(semiala, cerniere, -0.002, passo);
        if (allaRadice.Count == 0)
        {
            diagnostica.Errore("Tailplane", $"{ala.Nome}: non si riesce a sezionare la superficie alla radice.");
            return null;
        }

        #endregion

        #region Quanto e larga la fusoliera alle sue quote

        (double davanti, double dietro) = (allaRadice.Min(punto => punto.X) - gioco, allaRadice.Max(punto => punto.X) + gioco);
        (double basso, double alto) = (allaRadice.Min(punto => punto.Y) - gioco, allaRadice.Max(punto => punto.Y) + gioco);
        BoundingBox tutto = corpo.Aggregate(BoundingBox.Empty, (somma, pezzo) => BoundingBox.Union(somma, pezzo.GetBoundingBox(true)));
        double largo = 0.0, finisce = double.NegativeInfinity;
        for (int i = 0; i <= 24; i++)
        {
            double y = davanti + (Math.Max(dietro, tutto.Max.Y) - davanti) * i / 24.0;
            foreach (Point3d punto in Taglio(corpo, new Plane(new Point3d(0.0, y, 0.0), Vector3d.YAxis)).Where(punto => punto.Z >= basso && punto.Z <= alto))
                (largo, finisce) = (Math.Max(largo, Math.Abs(punto.X)), Math.Max(finisce, y));
        }
        if (!(largo > 0.0))
        {
            diagnostica.Avviso("Tailplane", $"{ala.Nome}: non incontra la fusoliera, quindi non serve una sella. Se deve entrarci, si sposta con Root LE Position.");
            return null;
        }
        /* Se la fusoliera continua a lungo dietro lo stabilizzatore, questo non si puo sfilare e il vano taglierebbe via la coda. */
        if (finisce - dietro > dietro - davanti)
        {
            diagnostica.Errore("Tailplane", $"{ala.Nome}: alle sue quote la fusoliera continua per altri {finisce - dietro:0.00} m verso coda, quindi non si infila da dietro. La sella vale per uno stabilizzatore in fondo alla fusoliera.");
            return null;
        }

        #endregion

        #region Contorno e solido

        List<Punto2D> punti = [.. allaRadice];
        for (int i = 1; i < Sezioni; i++)
        {
            double x = -largo * i / (Sezioni - 1);
            if (x > posto.Min.X) punti.AddRange(Corsa(semiala, cerniere, x, passo));
        }
        double fine = Math.Max(tutto.Max.Y, punti.Max(punto => punto.X) + gioco) + Oltre;
        if (SagomaSella.Calcola(punti, gioco, fine) is not { } contorno) return null;

        double lato = largo + Oltre;
        Point3d[] vertici = [.. contorno.Select(punto => new Point3d(-lato, punto.X, punto.Y))];
        if (SolidiElementari.Estruso([new PolylineCurve([.. vertici, vertici[0]])], Vector3d.XAxis * 2.0 * lato, tolleranza) is not { } vano)
        {
            diagnostica.Errore("Tailplane", $"{ala.Nome}: il solido del vano non riesce.");
            return null;
        }

        #endregion

        #region Che cosa resta sotto

        (double fondo, double postoFondo) = (double.PositiveInfinity, 0.0);
        for (int i = 1; i < 60; i++)
        {
            double y = davanti + (tutto.Max.Y - davanti) * i / 60.0;
            if (SagomaSella.A(contorno, y) is not { } quote) continue;
            double[] centrali = [.. Taglio(corpo, new Plane(new Point3d(0.0, y, 0.0), Vector3d.YAxis)).Where(punto => Math.Abs(punto.X) < 0.25 * largo).Select(punto => punto.Z)];
            /* Dove il corpo e gia tutto sotto il vano, o tutto sopra come il piede della deriva dietro la fusoliera, non si toglie niente al fondo. */
            if (centrali.Length == 0 || centrali.Max() <= quote.Fondo || centrali.Min() >= quote.Fondo) continue;
            if (quote.Fondo - centrali.Min() < fondo) (fondo, postoFondo) = (quote.Fondo - centrali.Min(), y);
        }
        if (double.IsPositiveInfinity(fondo)) (fondo, postoFondo) = (0.0, davanti);
        if (fondo < FondoMinimo)
            diagnostica.Avviso("Tailplane", $"{ala.Nome}: sotto la sella restano solo {fondo * 1000.0:0} mm di fusoliera, a {postoFondo:0.00} m. Lo stabilizzatore va alzato, o la coda della fusoliera fatta piu alta.");

        #endregion

        return new SellaStabilizzatore(ala.Nome, vano, contorno, fondo, postoFondo);
    }

    /// <summary>I punti di una sezione dello stabilizzatore, con l'equilibratore in tutta la sua corsa.</summary>
    private static List<Punto2D> Corsa(Brep semiala, IReadOnlyList<LineaCerniera> cerniere, double x, double passo)
    {
        Point3d[] sezione = [.. Taglio([semiala], new Plane(new Point3d(x, 0.0, 0.0), Vector3d.XAxis), passo)];
        List<Punto2D> punti = [.. sezione.Select(punto => new Punto2D(punto.Y, punto.Z))];
        foreach (LineaCerniera linea in cerniere)
        {
            (double da, double a) = (Math.Min(linea.Asse.From.X, linea.Asse.To.X), Math.Max(linea.Asse.From.X, linea.Asse.To.X));
            if (x < da - 0.01 || x > a + 0.01) continue;
            Point3d[] mobili = [.. sezione.Where(punto => (punto - linea.Asse.From) * linea.Indietro > 0.0)];
            double massima = linea.Mobile.DeflessioneMassimaGradi;
            for (int i = 0, passi = (int)Math.Ceiling(2.0 * massima / PassoCorsa); i <= passi; i++)
            {
                Transform giro = linea.Rotazione(-massima + 2.0 * massima * i / passi);
                punti.AddRange(mobili.Select(punto => giro * punto).Select(punto => new Punto2D(punto.Y, punto.Z)));
            }
        }
        return punti;
    }

    /// <summary>I punti dove un piano taglia delle superfici, a passo fitto.</summary>
    private static IEnumerable<Point3d> Taglio(IReadOnlyList<Brep> forme, Plane piano, double passo = PassoCorpo)
    {
        foreach (Brep forma in forme)
        {
            if (!Intersection.BrepPlane(forma, piano, 1e-5, out Curve[] curve, out _)) continue;
            foreach (Curve curva in curve)
            {
                yield return curva.PointAtStart;
                yield return curva.PointAtEnd;
                foreach (double parametro in curva.DivideByLength(passo, false) ?? [])
                    yield return curva.PointAt(parametro);
            }
        }
    }

    #endregion

    #region Il taglio di un pezzo

    /// <summary>Toglie il vano a un pezzo della fusoliera o della deriva.</summary>
    /// <remarks>
    /// Un solido resta un solido. Una superficie aperta, come la fusoliera con l'apertura dell'abitacolo, riceve le pareti del vano: se non si uniscono
    /// resta aperta e lo si dice. Output: i pezzi che restano; il pezzo di partenza, con un avviso, se il taglio non riesce.
    /// </remarks>
    public static IReadOnlyList<Brep> Scava(Brep pezzo, Brep vano, string nome, double tolleranza, IDiagnostica diagnostica)
    {
        if (!BoundingBox.Intersection(pezzo.GetBoundingBox(true), vano.GetBoundingBox(true)).IsValid)
            return [pezzo];
        if (pezzo.IsSolid)
        {
            if (CostruttoreSuperficiMobili.Divisore.Parte(pezzo, Math.Abs(pezzo.GetVolume()), vano, false) is { } resto) return resto;
            diagnostica.Avviso(nome, "Il taglio della sella non riesce: il pezzo resta intero. Basta cambiare di poco Clearance.");
            return [pezzo];
        }

        if (CostruttoreCapottina.SenzaVano(pezzo, vano, tolleranza) is not { } aperti)
        {
            diagnostica.Avviso(nome, "Il taglio della sella non riesce: la superficie resta intera. Basta cambiare di poco Clearance.");
            return [pezzo];
        }
        if (aperti.Length == 0) return [];

        #region Pareti del vano, dentro il corpo

        /* Una parete interna finisce contro il corpo: non arriva ai fianchi del vano, ne alla sua fine, che stanno fuori. */
        BoundingBox confini = vano.GetBoundingBox(true);
        bool Interna(Brep parete)
        {
            BoundingBox suoi = parete.GetBoundingBox(true);
            return suoi.Min.X > confini.Min.X + 0.5 * Oltre && suoi.Max.X < confini.Max.X - 0.5 * Oltre && suoi.Max.Y < confini.Max.Y - 0.5 * Oltre;
        }
        foreach (double prova in new[] { 0.1 * tolleranza, 0.01 * tolleranza, tolleranza })
        {
            Brep[] pareti = [.. (vano.Split(pezzo, prova) ?? []).Where(Interna)];
            if (pareti.Length == 0) continue;
            /* Il vano ha le normali verso l'esterno; per il corpo l'esterno e dentro il vano. */
            foreach (Brep parete in pareti)
                parete.Flip();
            foreach (double unione in new[] { 1e-4, 1e-3 })
                if (Brep.JoinBreps([.. aperti, .. pareti], unione) is { } uniti && uniti.Length <= aperti.Length && uniti.All(unito => unito.IsValid))
                    return uniti;
        }

        #endregion

        diagnostica.Avviso(nome, "Le pareti della sella non si uniscono: la superficie resta aperta attorno allo stabilizzatore. Basta cambiare di poco Clearance.");
        return aperti;
    }

    #endregion
}
