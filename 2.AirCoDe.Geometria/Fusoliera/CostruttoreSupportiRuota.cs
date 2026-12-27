using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Strutture;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Fusoliera;

/// <summary>Dove le ruote si appoggiano alla fusoliera, per le sue ordinate. Metri, terna Rhino.</summary>
/// <remarks>Appoggi: le ordinate rinforzate a cui si fissano le fiancate. Passaggi: lo spazio di vani e fiancate, da lasciare libero da ordinate e correnti.</remarks>
public sealed record AppoggiRuote(IReadOnlyList<AppoggioAttacco> Appoggi, IReadOnlyList<BoundingBox> Passaggi)
{
    /// <inheritdoc />
    public override string ToString() => $"Wheel supports: {Appoggi.Count} reinforced frames";
}

/// <summary>Cio che regge una ruota: asse passante, distanziali fra mozzo e fiancate, fiancate con le loro squadrette. Solidi chiusi.</summary>
public sealed record SupportoRuota(Brep Asse, IReadOnlyList<Brep> Distanziali, IReadOnlyList<Brep> Fiancate, IReadOnlyList<AppoggioAttacco> Appoggi, BoundingBox Passaggio);

/// <summary>
/// Costruisce l'appoggio di una ruota fissa: l'asse poggia su due fiancate, e le fiancate su due ordinate della fusoliera.
/// </summary>
/// <remarks>
/// Input: fusoliera liscia e fusoliera con bozzo e vano (<see cref="CostruttoreRuote"/>), chiuse, in metri, terna Rhino; ruota; semiassi del
/// suo foro e quota da cui la ruota esce. Output: <see cref="SupportoRuota"/>, o null con l'avviso se la fiancata non passa dal foro.
///
/// Metodo: una fiancata per lato, piana e verticale, dentro il vano, accanto al mozzo. Il suo contorno e l'inviluppo convesso del bordo attorno
/// all'asse e dei due tratti che toccano le ordinate, una davanti e una dietro al vano, appena sopra la pancia; poi si tiene solo la parte sotto
/// la pelle, e sotto il foro quella che ci passa. Ne viene una V: la spinta della ruota va dall'asse alle due ordinate.
/// L'asse puo quindi stare al bordo della carenatura, o poco sotto, come sul vero MDM-1 Fox: la fiancata esce dal foro e lo regge li.
/// Le misure crescono con il diametro della ruota e sono di primo tentativo: non c'e ancora una verifica con i carichi di atterraggio.
/// </remarks>
public static class CostruttoreSupportiRuota
{
    #region Proporzioni e distanze

    /// <summary>Spessore della fiancata, altezza del suo contatto con le ordinate e larghezza delle squadrette, in diametri della ruota.</summary>
    private const double Spessore = 0.010, Contatto = 0.10, Squadretta = 0.06;

    /// <summary>Materiale attorno al foro dell'asse, e raggio e spessore delle sue teste, in raggi dell'asse.</summary>
    private const double Bordo = 2.0, RaggioTesta = 1.6, SpessoreTesta = 0.4;

    /// <summary>Raggio esterno dei distanziali, in raggi dell'asse.</summary>
    private const double Distanziale = 1.5;

    /// <summary>Distanza fra mozzo e fiancata: parte della larghezza della gomma, e minimo [m].</summary>
    private const double AriaMozzo = 0.05, AriaMozzoMinima = 0.003;

    /// <summary>Aria attorno al passaggio, fra vano e ordinate, e fra la fiancata e la superficie esterna o il bordo del foro [m].</summary>
    private const double Luce = 0.001, LuceOrdinate = 0.005, SottoLaPelle = 0.002;

    private const double Tolleranza = 1e-5;

    /// <summary>Faccia interna ed esterna della fiancata, distanza dal piano di simmetria [m].</summary>
    private static double Interno(RuotaFissa ruota) => ruota.MezzoMozzo + Math.Max(AriaMozzoMinima, AriaMozzo * ruota.Larghezza);

    private static double Esterno(RuotaFissa ruota) => Interno(ruota) + Spessore * ruota.Diametro;

    /// <summary>Meta della lunghezza libera del foro nel piano della fiancata [m]; 0 se il foro e piu stretto.</summary>
    private static double MezzoPassaggio(RuotaFissa ruota, (double Lungo, double Largo) foro)
        => Esterno(ruota) / foro.Largo is var stretta && stretta < 1.0 ? foro.Lungo * Math.Sqrt(1.0 - stretta * stretta) : 0.0;

    /// <summary>Vero se accanto alla ruota la fiancata, con il materiale attorno all'asse, passa dal foro.</summary>
    public static bool PassaDalForo(RuotaFissa ruota, (double Lungo, double Largo) foro) => MezzoPassaggio(ruota, foro) >= Bordo * ruota.RaggioAsse + SottoLaPelle;

    #endregion

    #region Asse, distanziali, fiancate

    /// <summary>L'appoggio di una ruota; null con l'avviso se non si puo fare.</summary>
    public static SupportoRuota? Costruisci(Brep liscia, Brep corpo, RuotaFissa ruota, (double Lungo, double Largo) foro, IDiagnostica diagnostica)
    {
        double spessore = Spessore * ruota.Diametro, contatto = Contatto * ruota.Diametro, bordo = Bordo * ruota.RaggioAsse;
        double interno = Interno(ruota), esterno = Esterno(ruota), y = ruota.Asse.Y, z = ruota.Asse.Z;
        double davanti = y - foro.Lungo - LuceOrdinate, dietro = y + foro.Lungo + LuceOrdinate;
        if (CostruttoreRuote.Pancia(liscia, esterno, davanti) is not { } primo || CostruttoreRuote.Pancia(liscia, esterno, dietro) is not { } secondo)
        {
            diagnostica.Avviso(ruota.Nome, "La fusoliera e troppo stretta per le fiancate che reggono la ruota: l'asse resta senza appoggio. Usa una ruota piu piccola o spostala.");
            return null;
        }

        #region Contorno della fiancata

        Point3d centro = new(esterno, y, z);
        /* Meta lunghezza del foro in questo piano: da li la fiancata esce accanto alla ruota. */
        double mezzoForo = MezzoPassaggio(ruota, foro);
        if (!PassaDalForo(ruota, foro))
        {
            diagnostica.Avviso(ruota.Nome, "Il foro della carenatura e troppo stretto per le fiancate che reggono l'asse, e la ruota resta senza appoggio. Diminuisci Exposed.");
            return null;
        }
        Curve? contorno = Contorno(corpo, esterno, ruota, mezzoForo - SottoLaPelle,
            [new(davanti, primo.Z), new(davanti, primo.Z + contatto), new(dietro, secondo.Z), new(dietro, secondo.Z + contatto),
             new(y - bordo, z - bordo), new(y + bordo, z - bordo), new(y - bordo, z + bordo), new(y + bordo, z + bordo)]);

        #endregion

        #region Solidi

        Brep? fiancata = contorno is null ? null
            : SolidiElementari.Estruso([contorno, new Circle(new Plane(centro, Vector3d.YAxis, Vector3d.ZAxis), ruota.RaggioAsse).ToNurbsCurve()], Vector3d.XAxis * -spessore, Tolleranza);
        double ala = Math.Min(Squadretta * ruota.Diametro, 0.8 * interno);
        /* Le squadrette stanno verso la mezzeria: davanti e dietro al vano li c'e posto anche in una coda stretta. */
        Brep?[] squadrette = [.. new[] { (Da: davanti, primo.Z), (Da: dietro - spessore, secondo.Z) }.Select(capo =>
            new BoundingBox(new Point3d(interno - ala, capo.Da, capo.Z + SottoLaPelle), new Point3d(interno, capo.Da + spessore, capo.Z + contatto)).ToBrep()?.InFuori())];
        double testa = SpessoreTesta * ruota.RaggioAsse, mezzo = esterno + testa, raggio = ruota.RaggioAsse, largo = RaggioTesta * raggio;
        Brep? asse = SolidiElementari.Tornito(ruota.Asse - Vector3d.XAxis * mezzo, Vector3d.XAxis,
            [(0.0, 0.0), (0.0, largo), (testa, largo), (testa, raggio), (2.0 * mezzo - testa, raggio), (2.0 * mezzo - testa, largo), (2.0 * mezzo, largo), (2.0 * mezzo, 0.0)]);
        double mozzo = ruota.MezzoMozzo;
        Brep? distanziale = interno - mozzo > Luce
            ? SolidiElementari.Tubo(new Line(ruota.Asse + Vector3d.XAxis * mozzo, ruota.Asse + Vector3d.XAxis * interno), Distanziale * raggio, raggio, Tolleranza) : null;
        if (fiancata is null || asse is null || squadrette.Any(pezzo => pezzo is null))
        {
            diagnostica.Avviso(ruota.Nome, "Le fiancate che reggono la ruota non si costruiscono, e l'asse resta senza appoggio: cambia di poco Exposed o Fairing Size.");
            return null;
        }
        BoundingBox posto = fiancata.GetBoundingBox(true);
        if (posto.Min.Y > davanti + LuceOrdinate || posto.Max.Y < dietro - LuceOrdinate)
        {
            diagnostica.Avviso(ruota.Nome, "Le fiancate che reggono la ruota non arrivano alle ordinate: la carenatura e troppo corta. Aumenta Fairing Size.");
            return null;
        }

        #endregion

        Brep[] destra = [fiancata, .. squadrette.OfType<Brep>()], distanziali = distanziale is null ? [] : [distanziale];
        double tetto = Math.Max(posto.Max.Z, z + (1.0 + CostruttoreRuote.AriaSopra) * ruota.Raggio);
        double fianco = Math.Max(foro.Largo, esterno) + Luce;
        return new SupportoRuota(asse, [.. distanziali, .. distanziali.Select(Specchiato)], [.. destra, .. destra.Select(Specchiato)],
            [new($"{ruota.Etichetta} frame 1", davanti, -1), new($"{ruota.Etichetta} frame 2", dietro, 1)],
            new BoundingBox(new Point3d(-fianco, davanti, posto.Min.Z - Luce), new Point3d(fianco, dietro, tetto + Luce)));
    }

    /// <summary>
    /// Il contorno della fiancata, chiuso, nel piano verticale alla distanza data dalla mezzeria; null se la pelle lo interrompe.
    /// </summary>
    /// <remarks>
    /// Input: fusoliera con bozzo e vano, ruota, meta lunghezza del passaggio nel foro, punti (Y, Z) di cui la fiancata e l'inviluppo convesso.
    /// Metodo: stazione per stazione il bordo di sotto e il piu alto fra l'inviluppo e la pelle piu SottoLaPelle, misurato di traverso; dove la
    /// fiancata passa dal foro resta l'inviluppo. Niente unioni di curve: accanto al bordo del foro Rhino ogni tanto non le risolve.
    /// </remarks>
    private static Curve? Contorno(Brep corpo, double esterno, RuotaFissa ruota, double passaggio, Point2d[] vertici)
    {
        const int Passi = 160;
        const double Semplificazione = 5e-5, Passo = 1e-3;
        double y = ruota.Asse.Y, inizio = vertici.Min(vertice => vertice.X), fine = vertici.Max(vertice => vertice.X), accanto = passaggio + 2.0 * SottoLaPelle;
        Point3d[] convesso = [.. PolylineCurve.CreateConvexHull2d(vertici, out _).ToPolyline()];

        (double Sotto, double Sopra) Inviluppo(double posto)
        {
            double[] quote = [.. convesso.Zip(convesso.Skip(1)).Where(lato => posto >= Math.Min(lato.First.X, lato.Second.X) - 1e-9 && posto <= Math.Max(lato.First.X, lato.Second.X) + 1e-9)
                .SelectMany(lato => Math.Abs(lato.Second.X - lato.First.X) < 1e-9 ? [lato.First.Y, lato.Second.Y]
                    : new[] { lato.First.Y + (posto - lato.First.X) / (lato.Second.X - lato.First.X) * (lato.Second.Y - lato.First.Y) })];
            return (quote.Min(), quote.Max());
        }

        /* La fusoliera nel piano della fiancata, in segmenti corti: la pancia si legge da qui. Proiettando i punti uno per uno Rhino ogni tanto ne perde qualcuno. */
        if (!Intersection.BrepPlane(corpo, new Plane(new Point3d(esterno, 0.0, 0.0), Vector3d.YAxis, Vector3d.ZAxis), Tolleranza, out Curve[] tagli, out _))
            return null;
        Line[] pezzi = [.. tagli.SelectMany(taglio => taglio.ToPolyline(Semplificazione, 0.0, 0.0, 0.0)?.ToPolyline().GetSegments() ?? [])
            .Where(pezzo => Math.Max(pezzo.FromY, pezzo.ToY) > inizio - 2.0 * accanto && Math.Min(pezzo.FromY, pezzo.ToY) < fine + 2.0 * accanto)];
        (double Sotto, double Sopra)? Estremi(double posto)
        {
            double[] quote = [.. pezzi.Where(pezzo => (pezzo.FromY - posto) * (pezzo.ToY - posto) <= 0.0 && Math.Abs(pezzo.ToY - pezzo.FromY) > 1e-9)
                .Select(pezzo => pezzo.FromZ + (posto - pezzo.FromY) / (pezzo.ToY - pezzo.FromY) * (pezzo.ToZ - pezzo.FromZ))];
            return quote.Length < 2 ? null : (quote.Min(), quote.Max());
        }

        /* Sul bordo del foro la pancia si legge appena fuori: dentro ci sono il vano e la ruota. */
        (double Sotto, double Sopra)? Pelle(double posto)
        {
            double scarto = posto - y, verso = scarto < 0.0 ? -1.0 : 1.0, qui = y + verso * Math.Max(Math.Abs(scarto), accanto);
            if (Estremi(qui) is not { } estremi || Estremi(qui + verso * Passo) is not { } oltre)
                return null;
            double Traverso(double prima, double dopo) => SottoLaPelle * Math.Sqrt(1.0 + (dopo - prima) * (dopo - prima) / (Passo * Passo));
            return (estremi.Sotto + Traverso(estremi.Sotto, oltre.Sotto), estremi.Sopra - Traverso(estremi.Sopra, oltre.Sopra));
        }

        /* Ai due lati del foro il bordo di sotto fa un gradino: li le stazioni sono due, una dentro e una fuori. */
        List<(double Posto, bool Dentro)> stazioni = [.. Enumerable.Range(0, Passi + 1).Select(i => inizio + (fine - inizio) * i / Passi).Concat(convesso.Select(vertice => vertice.X))
            .Select(posto => (posto, Math.Abs(posto - y) < passaggio)), (y - passaggio, false), (y - passaggio, true), (y + passaggio, true), (y + passaggio, false)];
        List<Point3d> sotto = [], sopra = [];
        foreach ((double posto, bool dentro) in stazioni.OrderBy(stazione => stazione.Posto).ThenBy(stazione => stazione.Posto < y == stazione.Dentro))
        {
            if (Pelle(posto) is not { } pelle)
                return null;
            (double basso, double alto) = Inviluppo(posto);
            (basso, alto) = (dentro ? basso : Math.Max(basso, pelle.Sotto), Math.Min(alto, pelle.Sopra));
            if (alto - basso < SottoLaPelle)
                return null;
            sotto.Add(new Point3d(esterno, posto, basso));
            sopra.Add(new Point3d(esterno, posto, alto));
        }

        sopra.Reverse();
        Polyline contorno = [.. sotto, .. sopra, sotto[0]];
        contorno.DeleteShortSegments(Tolleranza);
        contorno.ReduceSegments(Semplificazione);
        return contorno is { IsClosed: true, Count: > 3 } ? contorno.ToPolylineCurve() : null;
    }

    /// <summary>Lo stesso pezzo sull'altro fianco.</summary>
    private static Brep Specchiato(Brep pezzo)
    {
        Brep altro = pezzo.DuplicateBrep();
        altro.Transform(Transform.Mirror(Plane.WorldYZ));
        return altro.InFuori();
    }

    #endregion
}
