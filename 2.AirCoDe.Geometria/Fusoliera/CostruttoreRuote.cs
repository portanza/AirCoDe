using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Raccordi;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Fusoliera;

/// <summary>
/// Una ruota fissa che esce dalla pancia: centro dell'asse nel piano di simmetria, diametro e larghezza della gomma. Metri, terna Rhino.
/// </summary>
/// <remarks>Sporgenza: parte del diametro che resta fuori dalla carenatura; 0.5 = la carenatura arriva all'altezza dell'asse.</remarks>
public sealed record RuotaFissa(string Nome, Point3d Asse, double Diametro, double Larghezza, double Sporgenza)
{
    /// <summary>Raggio della gomma.</summary>
    public double Raggio => 0.5 * Diametro;

    /// <summary>Nome del pezzo, per ordinate, masse e testi: Main wheel, Tail wheel.</summary>
    public string Etichetta => Nome.Replace("Axle", "wheel");

    /// <summary>Raggio dell'asse passante: 20 mm di diametro per una ruota da 300.</summary>
    public double RaggioAsse => Diametro / 30.0;

    /// <summary>Quanto il mozzo sporge dal piano di simmetria, per lato: un poco piu della gomma.</summary>
    public double MezzoMozzo => 1.05 * 0.5 * Larghezza;

    /// <summary>Quota del foro, il piano da cui la ruota esce.</summary>
    public double QuotaForo => Asse.Z - Raggio + Sporgenza * Diametro;

    /// <summary>
    /// Semiassi del foro ellittico: la ruota ci passa tutta, con l'aria intorno.
    /// </summary>
    /// <remarks>
    /// Input: quota da cui la ruota esce davvero, larghezza massima del foro (semiasse) [m].
    /// In pianta la gomma e quasi un rettangolo, e un'ellisse grande quanto lei le taglia gli angoli: il lato lungo e il 18% piu della corda,
    /// quello largo il piu piccolo che contiene ogni punto della gomma e del mozzo piu l'aria. Le pareti del vano sono verticali: conta la
    /// corda piu lunga da qui in su, quella all'altezza dell'asse se il foro sta piu in basso. Dove la fusoliera e stretta il foro si allunga,
    /// e cosi si stringe, fino al 70% piu della corda.
    /// </remarks>
    public (double Lungo, double Largo) Foro(double quota, double larghezzaMassima)
    {
        double alto = Math.Max(0.0, quota - Asse.Z), aria = Math.Max(0.006, 0.05 * Larghezza);
        double corda = Math.Sqrt(Math.Max(0.0, Raggio * Raggio - alto * alto)), lungo = 0.0, largo = 0.0;
        for (double allungo = 1.18; allungo < 1.71; allungo += 0.04)
        {
            lungo = Math.Max(allungo * corda, 0.3 * Raggio);
            largo = CostruttoreRuote.Profilo(this).Where(punto => punto.R > alto)
                .Select(punto => (punto.X + aria) / Math.Sqrt(1.0 - (punto.R * punto.R - alto * alto) / (lungo * lungo))).DefaultIfEmpty(0.5 * Larghezza + aria).Max();
            if (largo <= larghezzaMassima) break;
        }
        return (lungo, largo);
    }
}

/// <summary>Fusoliera con le ruote: corpo chiuso con bozzi, fori e vani, solo i bozzi, gomme e cerchi, semiassi dei fori.</summary>
public sealed record CorpoConRuote(Brep Corpo, IReadOnlyList<Brep> Bozzi, IReadOnlyList<Brep> Gomme, IReadOnlyList<Brep> Cerchi, IReadOnlyList<(double Lungo, double Largo)> Fori)
{
    /// <summary>L'appoggio di ogni ruota, nello stesso ordine; null dove non si puo fare.</summary>
    public required IReadOnlyList<SupportoRuota?> Supporti { get; init; }

    /// <summary>La fusoliera e le ruote come le vede l'aria.</summary>
    public required RuoteEsposte Esposte { get; init; }
}

/// <summary>
/// La fusoliera con i bozzi e i fori chiusi, senza vani, e la parte di ogni ruota che resta nell'aria: cio che serve a OpenVSP. Metri.
/// </summary>
/// <remarks>
/// Corpo e Bozzi in terna Rhino: Bozzi = da dove a dove, lungo Y, la fusoliera cambia forma e vuole sezioni piu fitte. I vani non ci sono
/// perche le loro pareti stanno al riparo, e contate come superficie bagnata darebbero attrito che non c'e.
/// </remarks>
public sealed record RuoteEsposte(Brep Corpo, IReadOnlyList<Interval> Bozzi, IReadOnlyList<RuotaEsposta> Ruote)
{
    /// <summary>Riassunto leggibile, mostrato da Grasshopper quando si guarda il dato.</summary>
    public override string ToString() => $"Fuselage with {Bozzi.Count} wheel fairing(s); " + string.Join("; ", Ruote);
}

/// <summary>
/// Aggiunge alla fusoliera le ruote fisse carenate: bozzo sotto la pancia, foro ellittico, vano della ruota.
/// </summary>
/// <remarks>
/// Input: fusoliera chiusa in metri, terna Rhino (naso a Y minima, Z in alto), simmetrica rispetto a X = 0; ruote; grandezza del bozzo,
/// 1 = proporzioni di un aliante con ruota fissa; davanti = lunghezza del bozzo davanti al foro, in altezze del bozzo.
/// Output: <see cref="CorpoConRuote"/>, o null con l'errore.
///
/// Metodo, lo stesso di <see cref="CostruttoreKarman"/>:
/// 1. attorno alla ruota, in pianta, un contorno a goccia piu lungo verso la coda; si proietta sulla pancia;
/// 2. da ogni suo punto una Bezier cubica parte tangente alla pancia e scende fino al bordo del foro;
/// 3. le Bezier si interpolano in una superficie sola, liscia tutto attorno;
/// 4. si toglie la pancia coperta e si uniscono bozzo, labbro piano, parete e tetto del vano: il corpo resta un solido chiuso;
/// 5. lo stesso con un piano che chiude il foro al posto del vano: e il corpo per OpenVSP (<see cref="RuoteEsposte"/>).
/// Se il foro sta gia dentro la pancia il bozzo non serve: si fa solo il vano.
/// </remarks>
public static class CostruttoreRuote
{
    #region Proporzioni del bozzo e tolleranze

    /// <summary>Quanto il bozzo si allunga davanti, dietro e di fianco al foro, in altezze del bozzo. Davanti e il valore di partenza di chi non lo sceglie.</summary>
    public const double Davanti = 1.8;
    private const double Dietro = 2.4, DiFianco = 0.6;

    /// <summary>Larghezza massima del bozzo sulla pancia, in frazione della semilarghezza della fusoliera.</summary>
    private const double LarghezzaMassima = 0.85;

    /// <summary>Spessore del labbro attorno al foro [m].</summary>
    private const double Labbro = 0.010;

    /// <summary>Aria sopra la ruota, in raggi.</summary>
    internal const double AriaSopra = 0.15;

    /// <summary>Pendenza del bozzo al bordo del foro: tante volte quella media fra pancia e foro, e la massima. Un bozzo lungo scende piu dolce.</summary>
    private const double PendenzaSuMedia = 1.5, PendenzaMassima = 55.0 * Math.PI / 180.0;

    /// <summary>Stazioni attorno al foro, e quante se ne ripetono ai due capi: cosi la superficie si richiude liscia.</summary>
    private const int Stazioni = 72, Ripetute = 12;

    private const double Tolleranza = 1e-4;

    /// <summary>Distanza massima [m] fra due bordi uniti: anche i tagli del corpo con i bozzi si uniscono con questa.</summary>
    internal const double TolleranzaUnione = 5e-4;

    #endregion

    #region Tutte le ruote

    /// <summary>Aggiunge le ruote una dopo l'altra.</summary>
    public static CorpoConRuote? Costruisci(Brep fusoliera, IReadOnlyList<RuotaFissa> ruote, double grandezza, IDiagnostica diagnostica, double davanti = Davanti)
    {
        Brep corpo = fusoliera.DuplicateBrep();
        if (!corpo.IsSolid)
        {
            diagnostica.Errore("Body", "La fusoliera deve essere un solido chiuso.");
            return null;
        }
        corpo.InFuori();
        Brep carenato = corpo.DuplicateBrep();

        List<Brep> bozzi = [], gomme = [], cerchi = [];
        List<(double Lungo, double Largo)> fori = [];
        foreach (RuotaFissa ruota in ruote)
        {
            if (Aggiungi(corpo, ref carenato, ruota, grandezza, davanti, out Brep? bozzo, out (double Lungo, double Largo) foro, diagnostica) is not { } nuovo) return null;
            corpo = nuovo;
            fori.Add(foro);
            if (bozzo is not null) bozzi.Add(bozzo);
            gomme.Add(Gomma(ruota));
            cerchi.Add(Cerchio(ruota));
        }
        return new CorpoConRuote(corpo, bozzi, gomme, cerchi, fori)
        {
            Supporti = [.. ruote.Zip(fori, (ruota, foro) => CostruttoreSupportiRuota.Costruisci(fusoliera, corpo, ruota, foro, diagnostica))],
            Esposte = new RuoteEsposte(carenato, [.. bozzi.Select(bozzo => bozzo.GetBoundingBox(true)).Select(zona => new Interval(zona.Min.Y, zona.Max.Y))], [.. ruote.Select(NellAria)])
        };

        /* La ruota esce dal foro o, se il foro sta gia dentro, dalla pancia. */
        RuotaEsposta NellAria(RuotaFissa ruota) => new(ruota.Etichetta, TerneVelivolo.DaRhinoAVsp(new Punto3D(ruota.Asse.X, ruota.Asse.Y, ruota.Asse.Z)), ruota.Diametro, ruota.Larghezza,
            Math.Max(0.0, Math.Min(ruota.QuotaForo, Pancia(fusoliera, 0.0, ruota.Asse.Y)?.Z ?? ruota.QuotaForo) - (ruota.Asse.Z - ruota.Raggio)));
    }

    #endregion

    #region Bozzo, foro e vano di una ruota

    /// <summary>Il corpo con il bozzo e il vano di una ruota; null con l'errore se non riesce. Carenato riceve lo stesso bozzo, con il foro chiuso.</summary>
    private static Brep? Aggiungi(Brep corpo, ref Brep carenato, RuotaFissa ruota, double grandezza, double allungo, out Brep? bozzo, out (double Lungo, double Largo) semiassi, IDiagnostica diagnostica)
    {
        bozzo = null;
        semiassi = default;
        if (Pancia(corpo, 0.0, ruota.Asse.Y) is not { } pancia || MezzaLarghezza(corpo, ruota.Asse.Y) is not { } mezza)
        {
            diagnostica.Errore(ruota.Nome, "Sopra la ruota non c'e la fusoliera: controlla la posizione dell'asse, in metri.");
            return null;
        }
        /* La ruota esce dal bordo del bozzo o, se il foro sta gia dentro, dalla pancia. */
        double foro = ruota.QuotaForo;
        semiassi = ruota.Foro(Math.Min(foro, pancia.Z), LarghezzaMassima * mezza / 1.05 - Labbro);
        (double lungo, double largo) = semiassi;
        double tetto = ruota.Asse.Z + (1.0 + AriaSopra) * ruota.Raggio, alto = pancia.Z - foro;
        if (tetto >= CimaCorpo(corpo, ruota.Asse.Y))
        {
            diagnostica.Errore(ruota.Nome, "La ruota esce sopra la fusoliera: abbassa l'asse o riduci il diametro.");
            return null;
        }

        #region Foro gia dentro la pancia: solo il vano

        if (alto < 0.005)
        {
            double sotto = corpo.GetBoundingBox(true).Min.Z - 0.1;
            Brep? fresa = Parete(ruota, lungo, largo, sotto, tetto)?.CapPlanarHoles(Tolleranza)?.InFuori();
            if (fresa is not null && Brep.CreateBooleanDifference(corpo, fresa, Tolleranza) is [{ IsSolid: true } forato]) return forato;
            diagnostica.Errore(ruota.Nome, "Il foro nella pancia non riesce: sposta di poco l'asse.");
            return null;
        }

        #endregion

        #region Contorno del bozzo sulla pancia

        double labbroLungo = lungo + Labbro, labbroLargo = largo + Labbro;
        double davanti = labbroLungo + allungo * grandezza * alto, dietro = labbroLungo + Dietro * grandezza * alto;
        double fianco = Math.Min(labbroLargo + DiFianco * grandezza * alto, LarghezzaMassima * mezza);
        if (fianco < 1.05 * labbroLargo)
        {
            diagnostica.Errore(ruota.Nome, $"La ruota e troppo larga per la fusoliera in quel punto: servono almeno {2000.0 * 1.05 * labbroLargo / LarghezzaMassima:0} mm di fusoliera, ce ne sono {2000.0 * mezza:0}.");
            return null;
        }

        int totale = Stazioni + 2 * Ripetute + 1;
        Point3d[][] file = [new Point3d[totale], new Point3d[totale], new Point3d[totale], new Point3d[totale]];
        for (int i = 0; i < totale; i++)
        {
            double giro = 2.0 * Math.PI * ((i - Ripetute + Stazioni) % Stazioni) / Stazioni, coseno = Math.Cos(giro), seno = Math.Sin(giro);
            double x = fianco * seno, y = ruota.Asse.Y - (coseno > 0.0 ? davanti : dietro) * coseno;
            if (Pancia(corpo, x, y) is not { } sopra)
            {
                diagnostica.Errore(ruota.Nome, "Il bozzo esce dalla fusoliera: riduci Fairing Size o sposta l'asse.");
                return null;
            }
            Point3d bordo = new(labbroLargo * seno, ruota.Asse.Y - labbroLungo * coseno, foro);
            Vector3d normale = Normale(corpo, sopra), scende = bordo - sopra, fuori = new(sopra.X - bordo.X, sopra.Y - bordo.Y, 0.0);
            double distanza = scende.Length, pendenza = Math.Min(PendenzaMassima, PendenzaSuMedia * Math.Atan2(sopra.Z - bordo.Z, fuori.Length));
            scende -= scende * normale * normale;
            if (!scende.Unitize() || !fuori.Unitize())
            {
                diagnostica.Errore(ruota.Nome, "Il bozzo non si costruisce: aumenta Fairing Size.");
                return null;
            }
            file[0][i] = sopra;
            file[1][i] = sopra + scende * (0.45 * distanza);
            file[2][i] = bordo + (fuori * Math.Cos(pendenza) + Vector3d.ZAxis * Math.Sin(pendenza)) * (0.35 * distanza);
            file[3][i] = bordo;
        }

        #endregion

        #region Superficie, taglio della pancia e unione

        NurbsSurface? intera = SuperficieInterpolata.DaFileDiControllo(file);
        /* Il nodo della stazione i sta al posto i + 2: si tiene un giro solo. */
        Brep? superficie = intera?.Trim(new Interval(intera.KnotsU[2 + Ripetute], intera.KnotsU[2 + Ripetute + Stazioni]), intera.Domain(1))?.ToBrep();
        superficie?.JoinNakedEdges(Tolleranza);
        Curve[] bordi = superficie is null ? [] : Curve.JoinCurves(superficie.DuplicateNakedEdgeCurves(true, true), TolleranzaUnione);
        if (superficie is not { IsValid: true } || bordi.Length != 2 || bordi.Any(curva => !curva.IsClosed))
        {
            diagnostica.Errore(ruota.Nome, "La superficie del bozzo non si chiude: cambia di poco Fairing Size.");
            return null;
        }
        Curve bordoForo = bordi.MinBy(curva => curva.GetBoundingBox(true).Max.Z)!, bordoPancia = bordi.First(curva => !ReferenceEquals(curva, bordoForo));

        Brep[] parti = corpo.Split([bordoPancia], TolleranzaUnione) ?? [];
        Curve pianta = Curve.ProjectToPlane(bordoPancia, Plane.WorldXY);
        Brep[] tenute = [.. parti.Where(parte => !Coperta(parte, pianta))];
        Brep? parete = Parete(ruota, lungo, largo, foro, tetto);
        Brep[]? labbro = Brep.CreatePlanarBreps([bordoForo, Ellisse(ruota, lungo, largo, foro)], TolleranzaUnione);
        Brep[]? cielo = Brep.CreatePlanarBreps(Ellisse(ruota, lungo, largo, tetto), Tolleranza);
        if (tenute.Length == 0 || tenute.Length == parti.Length || parete is null || labbro is not { Length: 1 } || cielo is not { Length: 1 })
        {
            diagnostica.Errore(ruota.Nome, "Il taglio della pancia attorno al bozzo non riesce: cambia di poco Fairing Size.");
            return null;
        }

        Brep[] uniti = Brep.JoinBreps([.. tenute, superficie, labbro[0], parete, cielo[0]], TolleranzaUnione) ?? [];
        if (uniti is not [{ IsSolid: true } intero])
        {
            diagnostica.Errore(ruota.Nome, $"Bozzo e fusoliera non si uniscono in un solido ({uniti.Length} pezzi): cambia di poco Fairing Size.");
            return null;
        }
        /* Lo stesso bozzo sul corpo per OpenVSP, con un piano al posto del vano. */
        Brep[]? tappo = Brep.CreatePlanarBreps(bordoForo, TolleranzaUnione);
        Brep[] fuoriBozzo = [.. (carenato.Split([bordoPancia], TolleranzaUnione) ?? []).Where(parte => !Coperta(parte, pianta))];
        if (tappo is not { Length: 1 } || Brep.JoinBreps([.. fuoriBozzo, superficie, tappo[0]], TolleranzaUnione) is not [{ IsSolid: true } chiuso])
        {
            diagnostica.Errore(ruota.Nome, "Bozzo e fusoliera senza vano, per OpenVSP, non si uniscono in un solido: cambia di poco Fairing Size.");
            return null;
        }
        carenato = chiuso.InFuori();
        bozzo = superficie;
        return intero.InFuori();

        #endregion
    }

    /// <summary>Vero se il pezzo di pancia sta sotto il contorno del bozzo: si guardano i centri delle facce della sua mesh.</summary>
    private static bool Coperta(Brep parte, Curve pianta)
    {
        int dentro = 0, fuori = 0;
        foreach (Mesh mesh in Mesh.CreateFromBrep(parte, MeshingParameters.FastRenderMesh) ?? [])
            for (int faccia = 0; faccia < mesh.Faces.Count; faccia++)
            {
                Point3d centro = mesh.Faces.GetFaceCenter(faccia);
                if (pianta.Contains(new Point3d(centro.X, centro.Y, 0.0), Plane.WorldXY, Tolleranza) == PointContainment.Inside) dentro++;
                else fuori++;
            }
        return dentro > fuori;
    }

    /// <summary>Ellisse del foro a una quota, con il lato lungo secondo la fusoliera.</summary>
    private static Curve Ellisse(RuotaFissa ruota, double lungo, double largo, double quota)
        => new Ellipse(new Plane(new Point3d(0.0, ruota.Asse.Y, quota), Vector3d.YAxis, Vector3d.XAxis), lungo, largo).ToNurbsCurve();

    /// <summary>Parete verticale del vano, dal foro al tetto.</summary>
    private static Brep? Parete(RuotaFissa ruota, double lungo, double largo, double sotto, double sopra)
        => Surface.CreateExtrusion(Ellisse(ruota, lungo, largo, sotto), Vector3d.ZAxis * (sopra - sotto))?.ToBrep();

    #endregion

    #region Misure sulla fusoliera

    /// <summary>Punto piu basso della fusoliera sopra o sotto un punto in pianta; null se li non c'e.</summary>
    internal static Point3d? Pancia(Brep corpo, double x, double y)
    {
        Point3d[] colpiti = Intersection.ProjectPointsToBreps([corpo], [new Point3d(x, y, 0.0)], Vector3d.ZAxis, Tolleranza) ?? [];
        return colpiti.Length == 0 ? null : colpiti.MinBy(punto => punto.Z);
    }

    /// <summary>Quota piu alta della fusoliera a una stazione, nel piano di simmetria.</summary>
    private static double CimaCorpo(Brep corpo, double y)
        => (Intersection.ProjectPointsToBreps([corpo], [new Point3d(0.0, y, 0.0)], Vector3d.ZAxis, Tolleranza) ?? []).Select(punto => punto.Z).DefaultIfEmpty(double.NegativeInfinity).Max();

    /// <summary>Semilarghezza della fusoliera a una stazione.</summary>
    private static double? MezzaLarghezza(Brep corpo, double y)
    {
        if (!Intersection.BrepPlane(corpo, new Plane(new Point3d(0.0, y, 0.0), Vector3d.YAxis), Tolleranza, out Curve[] curve, out _) || curve.Length == 0) return null;
        return curve.Max(curva => curva.GetBoundingBox(true).Max.X);
    }

    /// <summary>Normale della fusoliera nel suo punto piu vicino; su uno spigolo quella di una delle due facce.</summary>
    private static Vector3d Normale(Brep corpo, Point3d punto)
    {
        corpo.ClosestPoint(punto, out Point3d vicino, out ComponentIndex dove, out _, out _, 0.0, out Vector3d normale);
        if (dove.ComponentIndexType != ComponentIndexType.BrepFace)
        {
            int spigolo = dove.ComponentIndexType == ComponentIndexType.BrepEdge ? dove.Index : corpo.Vertices[dove.Index].EdgeIndices()[0];
            BrepFace faccia = corpo.Faces[corpo.Edges[spigolo].AdjacentFaces()[0]];
            faccia.ClosestPoint(vicino, out double u, out double v);
            normale = faccia.NormalAt(u, v);
        }
        normale.Unitize();
        return normale;
    }

    #endregion

    #region Gomma e cerchio

    /// <summary>Raggio del cerchio, in raggi della ruota: misurato sulla foto di fianco del vero MDM-1 Fox.</summary>
    private const double RaggioCerchio = 0.46;

    /// <summary>La gomma: anello con il battistrada bombato.</summary>
    private static Brep Gomma(RuotaFissa ruota) => Tornito(ruota, Fianchi(ruota));

    /// <summary>Punti di gomma e mozzo: distanza dal piano di simmetria e dall'asse della ruota.</summary>
    internal static IEnumerable<(double X, double R)> Profilo(RuotaFissa ruota)
    {
        Curve fianchi = Fianchi(ruota);
        double[] parametri = fianchi.DivideByCount(120, true) ?? [];
        return parametri.Select(parametro => fianchi.PointAt(parametro) - ruota.Asse).Select(punto => (Math.Abs(punto.X), punto.Y))
            .Append((ruota.MezzoMozzo, 0.22 * RaggioCerchio * ruota.Raggio));
    }

    /// <summary>Profilo della gomma da un fianco all'altro, aperto verso il cerchio.</summary>
    private static Curve Fianchi(RuotaFissa ruota)
    {
        double raggio = ruota.Raggio, interno = RaggioCerchio * raggio, mezza = 0.5 * ruota.Larghezza, medio = 0.5 * (raggio + interno);
        Point3d Punto(double x, double r) => ruota.Asse + new Vector3d(x, r, 0.0);
        return Curve.CreateInterpolatedCurve([Punto(-0.70 * mezza, interno), Punto(-mezza, medio), Punto(-0.72 * mezza, 0.5 * (medio + raggio) + 0.20 * (raggio - medio)), Punto(0.0, raggio),
            Punto(0.72 * mezza, 0.5 * (medio + raggio) + 0.20 * (raggio - medio)), Punto(mezza, medio), Punto(0.70 * mezza, interno)], 3);
    }

    /// <summary>Il cerchio con il mozzo, forato per l'asse.</summary>
    private static Brep Cerchio(RuotaFissa ruota)
    {
        double raggio = RaggioCerchio * ruota.Raggio, mezza = 0.5 * ruota.Larghezza, mozzo = ruota.MezzoMozzo;
        (double X, double R)[] profilo = [(-mozzo, ruota.RaggioAsse), (-mozzo, 0.22 * raggio), (-0.45 * mezza, 0.30 * raggio), (-0.45 * mezza, 0.82 * raggio), (-0.70 * mezza, raggio),
            (0.70 * mezza, raggio), (0.45 * mezza, 0.82 * raggio), (0.45 * mezza, 0.30 * raggio), (mozzo, 0.22 * raggio), (mozzo, ruota.RaggioAsse)];
        return Tornito(ruota, new PolylineCurve(profilo.Select(voce => ruota.Asse + new Vector3d(voce.X, voce.R, 0.0))));
    }

    /// <summary>Solido di rivoluzione attorno all'asse della ruota.</summary>
    private static Brep Tornito(RuotaFissa ruota, Curve profilo)
    {
        /* Il profilo e aperto verso l'asse: si chiude con un segmento, l'interno dell'anello. */
        Curve chiuso = profilo.PointAtStart.Y - ruota.Asse.Y > Tolleranza
            ? Curve.JoinCurves([profilo, new LineCurve(profilo.PointAtEnd, profilo.PointAtStart)], Tolleranza)[0] : profilo;
        Brep solido = RevSurface.Create(chiuso, new Line(ruota.Asse, Vector3d.XAxis, 1.0)).ToBrep();
        solido.JoinNakedEdges(Tolleranza);
        return solido.InFuori();
    }

    #endregion
}
