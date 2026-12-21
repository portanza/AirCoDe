using AirCoDe.Aeronautica.Riferimenti;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Riferimenti;

/// <summary>
/// Rappresentazione Rhino di una terna di riferimento.
/// </summary>
/// <remarks>
/// Input: una <see cref="TernaRiferimento"/> (componenti nella terna di Rhino), un'origine e una
/// lunghezza degli assi. Output: piano Rhino, fusti e punte (coni) delle frecce, etichette.
/// Le componenti sono gia nella terna di Rhino, quindi si copiano direttamente.
/// </remarks>
public static class GeometriaTerne
{
    /// <summary>
    /// Piano Rhino con gli assi X e Y della terna; la Z del piano (X x Y) e la Z della terna.
    /// </summary>
    public static Plane AlPiano(this TernaRiferimento terna, Point3d origine)
        => new(origine, terna.AsseX.AlVettore3d(), terna.AsseY.AlVettore3d());

    #region Proporzioni della freccia

    /// <summary>Lunghezza predefinita della punta (cono), in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneLunghezzaPunta = 0.15;

    /// <summary>Raggio di base della punta, in frazione della lunghezza della punta (cono snello 3:1).</summary>
    public const double RapportoRaggioPunta = 1.0 / 3.0;

    /// <summary>Distanza dell'etichetta oltre la punta, in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneDistanzaEtichetta = 0.08;

    /// <summary>Facce attorno al cono: 24 bastano perche sembri tondo anche da vicino.</summary>
    private const int FacceAttornoPunta = 24;

    /// <summary>
    /// Altezza dei caratteri delle etichette, in pixel dello schermo (Rhino usa 14 come predefinita:
    /// troppo piccola per leggere u, v, w e gli angoli).
    /// </summary>
    public const int AltezzaCaratteriEtichette = 24;

    /// <summary>Nomi degli assi, nell'ordine X, Y, Z.</summary>
    private static readonly string[] NomiAssi = ["X", "Y", "Z"];

    #endregion

    /// <summary>
    /// I tre fusti delle frecce, nell'ordine X, Y, Z: dall'origine alla base della punta.
    /// </summary>
    /// <remarks>
    /// Il fusto si ferma dove comincia il cono, cosi la linea non attraversa la punta.
    /// Fusto + punta = lunghezza dell'asse.
    /// </remarks>
    public static Line[] Assi(this TernaRiferimento terna, Point3d origine, double lunghezza, double lunghezzaPunta) =>
    [
        .. Direzioni(terna).Select(direzione =>
            new Line(origine, origine + direzione * (lunghezza - lunghezzaPunta))),
    ];

    /// <summary>Lunghezza della punta quando l'utente non la sceglie: una frazione dell'asse.</summary>
    public static double LunghezzaPuntaPredefinita(double lunghezza) => FrazioneLunghezzaPunta * lunghezza;

    /// <summary>
    /// Le tre punte delle frecce come coni chiusi (mesh), nell'ordine X, Y, Z.
    /// La punta del cono sta in fondo all'asse; il cono e lungo <paramref name="lunghezzaPunta"/>.
    /// </summary>
    /// <remarks>
    /// Ogni cono e costruito da <see cref="Punta"/>: la base cade dove finisce il fusto.
    /// </remarks>
    public static Mesh[] PunteFrecce(this TernaRiferimento terna, Point3d origine, double lunghezza, double lunghezzaPunta)
    {
        return
        [
            .. Direzioni(terna).Select(direzione => Punta(origine + direzione * lunghezza, direzione, lunghezzaPunta)),
        ];
    }

    /// <summary>
    /// Una punta di freccia: cono chiuso (mesh) con il vertice in <paramref name="vertice"/>,
    /// rivolto nella direzione <paramref name="direzione"/>, lungo <paramref name="lunghezza"/>.
    /// </summary>
    /// <remarks>
    /// In RhinoCommon il piano di un <see cref="Cone"/> ha l'origine nel VERTICE e l'asse Z
    /// che va verso la base: quindi Z = -direzione. Raggio = un terzo della lunghezza.
    /// Usata dalle terne e dalle quote (Moment Arms): una sola definizione di freccia (DRY).
    /// </remarks>
    public static Mesh Punta(Point3d vertice, Vector3d direzione, double lunghezza)
    {
        Cone cono = new(new Plane(vertice, -direzione), lunghezza, RapportoRaggioPunta * lunghezza);
        return Mesh.CreateFromCone(cono, 1, FacceAttornoPunta, true) ?? new Mesh();
    }

    /// <summary>
    /// Etichette degli assi, nell'ordine X, Y, Z: "X Body", "Y Body", "Z Body" e cosi via.
    /// </summary>
    /// <remarks>
    /// Sono TextDot: restano leggibili e rivolti verso chi guarda da qualunque vista.
    /// Il nome dell'asse e della terna stanno insieme perche corpo, terra e vento hanno
    /// tutte l'origine nel baricentro: un'etichetta della terna sola si sovrapporrebbe.
    /// </remarks>
    public static TextDot[] Etichette(this TernaRiferimento terna, Point3d origine, double lunghezza)
    {
        Vector3d[] direzioni = Direzioni(terna);
        double distanza = lunghezza * (1.0 + FrazioneDistanzaEtichetta);

        return
        [
            .. direzioni.Select((direzione, indice) =>
                Etichetta($"{NomiAssi[indice]} {terna.Nome}", origine + direzione * distanza)),
        ];
    }

    #region Vento relativo

    /// <summary>Inizio della freccia del vento relativo, in frazione della lunghezza dell'asse (a monte).</summary>
    public const double FrazioneInizioVento = 2.0;

    /// <summary>Punta della freccia del vento relativo, in frazione della lunghezza dell'asse (oltre la punta di X).</summary>
    public const double FrazionePuntaVento = 1.2;

    /// <summary>
    /// Freccia del vento relativo: fusto, punta (cono) e punto per l'etichetta.
    /// </summary>
    /// <remarks>
    /// Input: terna vento, origine (baricentro), lunghezza dell'asse e della punta, nelle unita
    /// del documento. Il vento relativo e la velocita del velivolo cambiata di segno: viene da
    /// davanti lungo -X vento. La freccia sta a monte, oltre la punta di X vento, e punta verso
    /// il velivolo, cosi non si sovrappone all'asse.
    /// </remarks>
    public static (Line Fusto, Mesh Punta, Point3d PuntoEtichetta) FrecciaVentoRelativo(
        this TernaRiferimento terna, Point3d origine, double lunghezza, double lunghezzaPunta)
    {
        Vector3d asseX = terna.AsseX.AlVettore3d();
        Point3d inizio = origine + asseX * (FrazioneInizioVento * lunghezza);
        Point3d punta = origine + asseX * (FrazionePuntaVento * lunghezza);
        Point3d basePunta = punta + asseX * lunghezzaPunta;

        // Cono con il vertice verso il velivolo: punta in direzione -X vento.
        Mesh punte = Punta(punta, -asseX, lunghezzaPunta);

        return (new Line(inizio, basePunta), punte, inizio + asseX * (FrazioneDistanzaEtichetta * lunghezza));
    }

    #endregion

    #region Diagramma di incidenza e derapata

    /// <summary>Raggio degli archi di alfa e beta, in frazione della lunghezza del vettore V.</summary>
    public const double FrazioneRaggioArchi = 0.45;

    /// <summary>
    /// Disegno di V, delle sue componenti u, v, w negli assi corpo, dei due triangoli e degli archi di alfa e beta.
    /// </summary>
    /// <remarks>
    /// Input: terna corpo e terna vento (nella terna di Rhino), origine, lunghezza del vettore V
    /// nelle unita del documento.
    /// Output: segmenti (V, u, w, v), archi (alfa, beta), triangoli (piano di alfa, piano di beta),
    /// etichette. Convenzione standard: in assi corpo V = |V| (cos a cos b, sin b, sin a cos b).
    /// Costruzione: P = punta di V; Pxz = proiezione di P sul piano di simmetria (X-Z corpo);
    /// Pu = proiezione su X corpo. Allora u = O-Pu, w = Pu-Pxz, v = Pxz-P; alfa sta tra X corpo
    /// e O-Pxz (nel piano di simmetria), beta tra O-Pxz e V.
    /// Gli angoli si ricavano dai versori, quindi il disegno resta giusto qualunque sia la terna.
    /// </remarks>
    public static DiagrammaVento DiagrammaAngoliVento(TernaRiferimento corpo, TernaRiferimento vento,
        Point3d origine, double lunghezza)
    {
        Vector3d xb = corpo.AsseX.AlVettore3d(), yb = corpo.AsseY.AlVettore3d(), zb = corpo.AsseZ.AlVettore3d();
        Vector3d xw = vento.AsseX.AlVettore3d();

        // Componenti del versore di V negli assi corpo (cos a cos b, sin b, sin a cos b).
        double cu = xw * xb, cv = xw * yb, cw = xw * zb;
        double alfa = Math.Atan2(cw, cu);
        double beta = Math.Asin(Math.Clamp(cv, -1.0, 1.0));

        Point3d punta = origine + xw * lunghezza;
        Point3d pu = origine + xb * (cu * lunghezza);
        Point3d pxz = pu + zb * (cw * lunghezza);

        Line[] segmenti = [new(origine, punta), new(origine, pu), new(pu, pxz), new(pxz, punta)];

        double raggio = FrazioneRaggioArchi * lunghezza;
        Vector3d dirXz = pxz - origine;
        List<Curve> archi = [];
        if (Arco(origine, xb, dirXz, raggio) is { } arcoAlfa) archi.Add(new ArcCurve(arcoAlfa));
        if (Arco(origine, dirXz, xw, raggio) is { } arcoBeta) archi.Add(new ArcCurve(arcoBeta));

        Mesh[] triangoli = [Triangolo(origine, pu, pxz), Triangolo(origine, pxz, punta)];

        TextDot[] etichette =
        [
            Etichetta("V", punta + xw * (0.06 * lunghezza)),
            Etichetta("u", origine + (pu - origine) * 0.5),
            Etichetta("w", pu + (pxz - pu) * 0.5),
            Etichetta("v", pxz + (punta - pxz) * 0.5),
            Etichetta($"\u03b1 = {alfa * 180.0 / Math.PI:0.#}\u00b0", PuntoSuBisettrice(origine, xb, dirXz, 1.15 * raggio)),
            Etichetta($"\u03b2 = {beta * 180.0 / Math.PI:0.#}\u00b0", PuntoSuBisettrice(origine, dirXz, xw, 1.15 * raggio)),
        ];

        return new DiagrammaVento(segmenti, [.. archi], triangoli, etichette);
    }

    /// <summary>Arco di centro <paramref name="centro"/> tra due direzioni; null se l'angolo e quasi nullo.</summary>
    private static Arc? Arco(Point3d centro, Vector3d da, Vector3d a, double raggio)
    {
        if (!da.Unitize() || !a.Unitize()) return null;
        if (Vector3d.VectorAngle(da, a) < 1e-3) return null;

        Vector3d medio = da + a;
        if (!medio.Unitize()) return null;
        return new Arc(centro + da * raggio, centro + medio * raggio, centro + a * raggio);
    }

    /// <summary>Punto sulla bisettrice tra due direzioni, alla distanza data: posto per l'etichetta dell'angolo.</summary>
    private static Point3d PuntoSuBisettrice(Point3d centro, Vector3d da, Vector3d a, double distanza)
    {
        da.Unitize(); a.Unitize();
        Vector3d medio = da + a;
        return medio.Unitize() ? centro + medio * distanza : centro + da * distanza;
    }

    /// <summary>Triangolo come mesh a una faccia (vuota se degenere).</summary>
    private static Mesh Triangolo(Point3d a, Point3d b, Point3d c)
    {
        Mesh mesh = new();
        mesh.Vertices.Add(a); mesh.Vertices.Add(b); mesh.Vertices.Add(c);
        mesh.Faces.AddFace(0, 1, 2);
        mesh.Normals.ComputeNormals();
        return mesh;
    }

    #endregion

    #region Diagramma degli angoli di Eulero

    /// <summary>Raggi dei settori di psi, theta e phi, in frazione della lunghezza degli assi (diversi per non sovrapporsi).</summary>
    private static readonly double[] FrazioniRaggioEulero = [0.40, 0.55, 0.70];

    /// <summary>Numero di tratti (pieni + vuoti) di una linea tratteggiata lunga quanto un asse.</summary>
    private const int TrattiPerAsse = 16;

    /// <summary>Spicchi dei settori angolari: bastano perche il bordo sembri un arco.</summary>
    private const int SpicchiSettore = 24;

    /// <summary>
    /// Disegno degli angoli di Eulero 3-2-1 dalla terna terra (NED) alla terna corpo, con le terne intermedie.
    /// </summary>
    /// <remarks>
    /// Input: terna terra (nella terna di Rhino), angoli phi, theta, psi in radianti, origine, lunghezza
    /// degli assi nelle unita del documento.
    /// Sequenza: psi attorno a z terra (x terra, y terra -> x', y'); theta attorno a y' (x', z terra -> x'', z'');
    /// phi attorno a x'' (y', z'' -> y corpo, z corpo). Rotazioni destrorse: psi positivo muso a destra,
    /// theta positivo muso in alto, phi positivo ala destra in basso.
    /// Output: assi intermedi e assi corpo tratteggiati, archi tratteggiati e settori pieni di ogni angolo,
    /// etichette. Ogni elemento porta l'indice dell'angolo (0 psi, 1 theta, 2 phi) per il colore.
    /// Gli assi corpo ricostruiti coincidono con quelli della terna corpo: e la definizione di <c>Terra</c>.
    /// </remarks>
    public static DiagrammaEulero DiagrammaAngoliEulero(TernaRiferimento terra, double phi, double theta, double psi,
        Point3d origine, double lunghezza)
    {
        Vector3d xt = terra.AsseX.AlVettore3d(), yt = terra.AsseY.AlVettore3d(), zt = terra.AsseZ.AlVettore3d();

        Vector3d x1 = Ruotato(xt, psi, zt), y1 = Ruotato(yt, psi, zt);
        Vector3d x2 = Ruotato(x1, theta, y1), z2 = Ruotato(zt, theta, y1);
        Vector3d yb = Ruotato(y1, phi, x2), zb = Ruotato(z2, phi, x2);

        // Per ogni angolo: coppie (asse prima, asse dopo) e nomi degli assi dopo la rotazione.
        (Vector3d Da, Vector3d A, string Nome)[][] rotazioni =
        [
            [(xt, x1, "x'"), (yt, y1, "y'")],
            [(x1, x2, "x''"), (zt, z2, "z''")],
            [(y1, yb, "y Body"), (z2, zb, "z Body")],
        ];
        string[] simboli = ["\u03c8", "\u03b8", "\u03c6"];
        double[] angoli = [psi, theta, phi];

        List<(Curve, int)> linee = [];
        List<(Mesh, int)> settori = [];
        List<(TextDot, int)> etichette = [];

        for (int indice = 0; indice < rotazioni.Length; indice++)
        {
            double raggio = FrazioniRaggioEulero[indice] * lunghezza;
            foreach ((Vector3d da, Vector3d a, string nome) in rotazioni[indice])
            {
                foreach (Line tratto in Tratteggio(origine, origine + a * lunghezza, TrattiPerAsse))
                    linee.Add((new LineCurve(tratto), indice));
                etichette.Add((Etichetta(nome, origine + a * (lunghezza * (1.0 + FrazioneDistanzaEtichetta))), indice));

                if (Arco(origine, da, a, raggio) is not { } arco) continue;
                foreach (Curve tratto in Tratteggio(new ArcCurve(arco), TrattiPerAsse / 2))
                    linee.Add((tratto, indice));
                settori.Add((Settore(origine, arco), indice));
            }

            Point3d posto = PuntoSuBisettrice(origine, rotazioni[indice][0].Da, rotazioni[indice][0].A, 1.15 * raggio);
            etichette.Add((Etichetta($"{simboli[indice]} = {angoli[indice] * 180.0 / Math.PI:0.#}\u00b0", posto), indice));
        }

        return new DiagrammaEulero([.. linee], [.. settori], [.. etichette]);
    }

    /// <summary>Vettore ruotato di un angolo (destrorso) attorno a un asse.</summary>
    private static Vector3d Ruotato(Vector3d vettore, double angolo, Vector3d asse)
    {
        Vector3d ruotato = vettore;
        ruotato.Rotate(angolo, asse);
        return ruotato;
    }

    /// <summary>Segmento tratteggiato: <paramref name="tratti"/> tratti alterni, si tengono quelli pari.</summary>
    private static IEnumerable<Line> Tratteggio(Point3d inizio, Point3d fine, int tratti)
    {
        Vector3d passo = (fine - inizio) / tratti;
        for (int i = 0; i < tratti; i += 2)
            yield return new Line(inizio + passo * i, inizio + passo * (i + 1));
    }

    /// <summary>Curva tratteggiata: la curva divisa in <paramref name="tratti"/> parti uguali, si tengono quelle pari.</summary>
    private static IEnumerable<Curve> Tratteggio(Curve curva, int tratti)
    {
        double[]? parametri = curva.DivideByCount(tratti, true);
        if (parametri is null) { yield return curva; yield break; }
        for (int i = 0; i + 1 < parametri.Length; i += 2)
            if (curva.Trim(parametri[i], parametri[i + 1]) is { } pezzo) yield return pezzo;
    }

    /// <summary>Settore circolare pieno (ventaglio di triangoli) tra il centro dell'arco e l'arco.</summary>
    private static Mesh Settore(Point3d centro, Arc arco)
    {
        Mesh mesh = new();
        mesh.Vertices.Add(centro);
        for (int i = 0; i <= SpicchiSettore; i++)
            mesh.Vertices.Add(arco.PointAt(arco.AngleDomain.ParameterAt((double)i / SpicchiSettore)));
        for (int i = 1; i <= SpicchiSettore; i++)
            mesh.Faces.AddFace(0, i, i + 1);
        mesh.Normals.ComputeNormals();
        return mesh;
    }

    #endregion

    /// <summary>Etichetta (TextDot) con i caratteri grandi delle terne.</summary>
    public static TextDot Etichetta(string testo, Point3d posizione)
        => new(testo, posizione) { FontHeight = AltezzaCaratteriEtichette };

    /// <summary>Versori X, Y, Z della terna come vettori Rhino.</summary>
    private static Vector3d[] Direzioni(TernaRiferimento terna) =>
        [terna.AsseX.AlVettore3d(), terna.AsseY.AlVettore3d(), terna.AsseZ.AlVettore3d()];
}

/// <summary>Parti del diagramma di incidenza e derapata: segmenti (V, u, w, v), archi, triangoli, etichette.</summary>
public sealed record DiagrammaVento(Line[] Segmenti, Curve[] Archi, Mesh[] Triangoli, TextDot[] Etichette);

/// <summary>
/// Parti del diagramma degli angoli di Eulero; ogni elemento porta l'indice dell'angolo (0 psi, 1 theta, 2 phi).
/// </summary>
public sealed record DiagrammaEulero((Curve Curva, int Angolo)[] Linee, (Mesh Settore, int Angolo)[] Settori,
    (TextDot Etichetta, int Angolo)[] Etichette);
