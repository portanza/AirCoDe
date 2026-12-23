using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Masse;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Strutture;

/// <summary>
/// Ordinate della fusoliera: quante, spessore, larghezza dell'anello, materiale. Misure in metri.
/// </summary>
public sealed record ParametriOrdinate(
    int Numero,
    double Spessore,
    /* Larghezza dell'anello verso l'interno; 0 = ordinata piena. */
    double LarghezzaAnello,
    Materiale Materiale);

/// <summary>
/// Costruisce le ordinate di una fusoliera in legno: anelli, o piastre piene, normali all'asse.
/// </summary>
/// <remarks>
/// Input: superficie della fusoliera come Brep in metri, terna Rhino, lunghezza lungo Y (naso a Y
/// minima), come per <see cref="CostruttoreFusoliera"/>. Output: un pezzo solido per ordinata, con massa
/// e baricentro. Posizioni a passo costante: <see cref="RipartizioneStruttura.Ordinate"/>.
/// Ipotesi: l'ordinata e una lastra piana di spessore costante, col contorno esterno sulla
/// superficie data; se la fusoliera ha un rivestimento, la superficie da dare e quella interna.
/// Sotto la capottina le ordinate sono aperte: si toglie il vano (<see cref="CostruttoreCapottina.Vano"/>).
/// </remarks>
public static class CostruttoreOrdinate
{
    #region Ordinate dal naso alla coda

    /// <summary>Le ordinate dal naso alla coda, o null se la superficie non va bene (spiegato in diagnostica).</summary>
    /// <remarks>Input: corpo intero, senza tagli; vano = solido della capottina, null se non c'e.</remarks>
    public static IReadOnlyList<PezzoStrutturale>? Costruisci(Brep corpo, ParametriOrdinate ordinate, double tolleranza, IDiagnostica diagnostica, Brep? vano = null)
    {
        BoundingBox riquadro = corpo.GetBoundingBox(true);
        double yNaso = riquadro.Min.Y, lunghezza = riquadro.Max.Y - yNaso;
        if (!corpo.IsValid || !(lunghezza > 2.0 * ordinate.Spessore))
        {
            diagnostica.Errore("Body", "La superficie non e valida o non ha lunghezza lungo l'asse Y di Rhino (asse della fusoliera).");
            return null;
        }

        /* Mai piu grossa di un centesimo dello spessore: in un documento in metri la tolleranza puo superare l'ordinata. */
        tolleranza = Math.Min(tolleranza, 0.01 * ordinate.Spessore);

        (bool nasoAperto, bool codaAperta) = CostruttoreFusoliera.EstremiAperti(corpo);
        double[] posizioni = RipartizioneStruttura.Ordinate(lunghezza, ordinate.Numero, ordinate.Spessore, nasoAperto, codaAperta);
        if (posizioni.Length > 1 && posizioni[1] - posizioni[0] <= ordinate.Spessore)
        {
            diagnostica.Errore("Frame Count", $"{posizioni.Length} ordinate spesse {ordinate.Spessore * 1000.0:0.#} mm non stanno in {lunghezza:0.###} m: si toccano.");
            return null;
        }

        List<PezzoStrutturale> pezzi = [];
        List<string> mancate = [], piene = [], senzaForo = [], tolte = [], intere = [];

        for (int i = 0; i < posizioni.Length; i++)
        {
            string nome = $"Frame {i + 1:00}";
            Brep? solido = Ordinata(corpo, yNaso + posizioni[i], ordinate, tolleranza, diagnostica, out bool piena, out bool stretta);
            Brep[] parti = solido is null ? [] : [solido];
            if (solido is not null && vano is not null)
            {
                if (Aperta(solido, vano, tolleranza) is not { } aperta)
                    intere.Add(nome);
                else if (aperta.Length == 0)
                {
                    tolte.Add(nome);
                    continue;
                }
                else
                    parti = aperta;
            }
            ElementoMassa? dati = solido is null ? null : MassaPezzo.DaSolidi(nome, "Frame", ordinate.Materiale, parti, diagnostica);
            if (solido is null || dati is null)
            {
                mancate.Add(nome);
                continue;
            }

            if (piena && ordinate.LarghezzaAnello > 0.0)
                (stretta ? piene : senzaForo).Add(nome);
            pezzi.Add(new PezzoStrutturale(dati, parti, ordinate.Materiale));
        }

        if (mancate.Count > 0)
            diagnostica.Avviso("Ordinata non costruita", $"{string.Join(", ", mancate)}: il taglio della superficie non da un contorno chiuso o il solido non si chiude.");
        if (piene.Count > 0)
            diagnostica.Avviso("Ring Width", $"{string.Join(", ", piene)}: l'anello e largo quanto la sezione, l'ordinata e piena.");
        if (senzaForo.Count > 0)
            diagnostica.Avviso("Ring Width", $"{string.Join(", ", senzaForo)}: il foro dell'anello non si puo costruire su questo contorno, l'ordinata e piena e la sua massa e quella piena. Prova un altro valore.");

        if (tolte.Count > 0)
            diagnostica.Avviso("Canopy Cut", $"{string.Join(", ", tolte)}: tutta dentro il vano della capottina, non si costruisce.");
        if (intere.Count > 0)
            diagnostica.Avviso("Canopy Cut", $"{string.Join(", ", intere)}: il taglio della capottina non e riuscito, l'ordinata resta intera. Sposta di poco la curva.");

        return pezzi;
    }

    /// <summary>
    /// L'ordinata senza la parte che sta nel vano della capottina.
    /// </summary>
    /// <remarks>
    /// Output: i solidi che restano (l'ordinata stessa se il vano non la tocca, nessuno se la contiene tutta), o null se
    /// l'operazione booleana non riesce. Se le due superfici non si incrociano l'ordinata e tutta dentro o tutta fuori: lo
    /// dice un suo punto qualsiasi.
    /// </remarks>
    private static Brep[]? Aperta(Brep ordinata, Brep vano, double tolleranza)
    {
        BoundingBox zona = vano.GetBoundingBox(true), ingombro = ordinata.GetBoundingBox(true);
        if (ingombro.Max.Y < zona.Min.Y || ingombro.Min.Y > zona.Max.Y || ingombro.Max.Z < zona.Min.Z)
            return [ordinata];

        if (!Intersection.BrepBrep(ordinata, vano, tolleranza, out Curve[] incroci, out _) || incroci.Length == 0)
            return vano.IsPointInside(ordinata.Vertices[0].Location, tolleranza, true) ? [] : [ordinata];

        Brep[]? resto = Brep.CreateBooleanDifference([ordinata], [vano], tolleranza);
        return resto is { Length: > 0 } && resto.All(parte => parte.IsSolid) ? resto : null;
    }

    #endregion

    #region Solido di una ordinata: contorno e foro dell'anello

    /// <summary>
    /// Il solido di una ordinata con il piano medio a quota y.
    /// </summary>
    /// <remarks>
    /// Il contorno e il taglio della superficie sulla piu piccola delle due facce: dove la fusoliera si
    /// restringe la lastra resta cosi tutta dentro. I tagli stanno un ventesimo di spessore dentro le
    /// facce, perche sul bordo libero della superficie l'intersezione e incerta.
    /// Output: solido chiuso con le normali verso l'esterno, o null; piena = true senza foro; stretta = true se la
    /// sezione non e piu larga di due volte l'anello, quindi il foro non ci puo stare.
    /// </remarks>
    private static Brep? Ordinata(Brep corpo, double y, ParametriOrdinate ordinate, double tolleranza, IDiagnostica diagnostica, out bool piena, out bool stretta)
    {
        piena = true;
        stretta = false;
        double mezzaDistanza = 0.45 * ordinate.Spessore;
        Curve? davanti = CostruttoreFusoliera.Taglio(corpo, y - mezzaDistanza, tolleranza, diagnostica);
        Curve? dietro = CostruttoreFusoliera.Taglio(corpo, y + mezzaDistanza, tolleranza, diagnostica);
        if (davanti is null || dietro is null)
            return null;

        (Curve contorno, double quota) = Area(davanti) <= Area(dietro) ? (davanti, y - mezzaDistanza) : (dietro, y + mezzaDistanza);
        double inizio = y - 0.5 * ordinate.Spessore;
        contorno.Translate(0.0, inizio - quota, 0.0);

        BoundingBox ingombro = contorno.GetBoundingBox(true);
        stretta = Math.Min(ingombro.Max.X - ingombro.Min.X, ingombro.Max.Z - ingombro.Min.Z) <= 2.0 * ordinate.LarghezzaAnello;

        List<Curve> bordi = [contorno, .. Interni(contorno, inizio, ordinate.LarghezzaAnello, tolleranza)];
        piena = bordi.Count == 1;

        Brep[]? piane = Brep.CreatePlanarBreps(bordi, tolleranza);
        if (piane is not [{ Faces.Count: 1 } lastra])
            return null;

        Point3d puntoBase = new(0.0, inizio, 0.0);
        Brep? solido = lastra.Faces[0].CreateExtrusion(new LineCurve(puntoBase, puntoBase + Vector3d.YAxis * ordinate.Spessore), true);
        if (solido is null || !solido.IsSolid)
            return null;
        if (solido.SolidOrientation == BrepSolidOrientation.Inward)
            solido.Flip();
        return solido;
    }

    /// <summary>
    /// Bordi interni dell'anello: di solito uno, piu di uno se la sezione ha una strozzatura; nessuno se l'anello
    /// riempie la sezione (o larghezza 0).
    /// </summary>
    /// <remarks>
    /// Il verso positivo di Curve.Offset dipende da quello della curva: si provano i due. Con un contorno a
    /// spigoli Offset da pezzi separati, che si uniscono, e a volte anelli falsi nati dagli incroci: si tengono
    /// solo le curve chiuse dentro il contorno che ne stanno ovunque alla distanza chiesta.
    /// </remarks>
    private static List<Curve> Interni(Curve contorno, double quota, double larghezza, double tolleranza)
    {
        if (!(larghezza > 0.0))
            return [];

        Plane piano = new(new Point3d(0.0, quota, 0.0), Vector3d.YAxis);
        double area = Area(contorno);
        foreach (double distanza in new[] { larghezza, -larghezza })
        {
            if (contorno.Offset(piano, distanza, tolleranza, CurveOffsetCornerStyle.Sharp) is not { Length: > 0 } pezzi)
                continue;

            List<Curve> interni = [.. Curve.JoinCurves(pezzi, 2.0 * tolleranza).Where(curva => curva.IsClosed && Area(curva) < area
                && Curve.PlanarClosedCurveRelationship(curva, contorno, piano, tolleranza) == RegionContainment.AInsideB
                && Distante(curva))];
            if (interni.Count > 0)
                return interni;
        }

        return [];

        bool Distante(Curve curva) => curva.DivideByCount(24, true) is { } parametri && parametri.All(parametro =>
            contorno.ClosestPoint(curva.PointAt(parametro), out double vicino) && contorno.PointAt(vicino).DistanceTo(curva.PointAt(parametro)) > 0.95 * larghezza - tolleranza);
    }

    /// <summary>Area racchiusa da una curva piana e chiusa; 0 se non si puo calcolare.</summary>
    private static double Area(Curve curva) => AreaMassProperties.Compute(curva)?.Area ?? 0.0;

    #endregion
}
