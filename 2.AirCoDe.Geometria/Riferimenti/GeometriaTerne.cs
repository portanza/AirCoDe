using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Unita;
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
    #region Terna come piano Rhino

    /// <summary>
    /// Piano Rhino con gli assi X e Y della terna; la Z del piano (X x Y) e la Z della terna.
    /// </summary>
    public static Plane AlPiano(this TernaRiferimento terna, Point3d origine)
        => new(origine, terna.AsseX.AlVettore3d(), terna.AsseY.AlVettore3d());

    #endregion

    #region Proporzioni della freccia

    /// <summary>Lunghezza predefinita della punta (cono), in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneLunghezzaPunta = 0.15;

    /// <summary>Raggio di base della punta, in frazione della lunghezza della punta (cono snello 3:1).</summary>
    public const double RapportoRaggioPunta = 1.0 / 3.0;

    /// <summary>Distanza dell'etichetta oltre la punta, in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneDistanzaEtichetta = 0.08;

    /// <summary>Facce attorno al cono: 24 bastano perche sembri tondo anche da vicino.</summary>
    private const int FacceAttornoPunta = 24;

    /// <summary>Nomi degli assi, nell'ordine X, Y, Z.</summary>
    private static readonly string[] NomiAssi = ["X", "Y", "Z"];

    #endregion

    #region Fusti, punte ed etichette degli assi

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

    /// <summary>Una freccia piena, gambo cilindrico e punta, in una mesh sola: si vede anche se una linea sottile passa sullo stesso asse.</summary>
    /// <remarks>Input: inizio, vettore, raggio del gambo, lunghezza della punta. Output: mesh; vuota se il vettore e nullo.</remarks>
    public static Mesh FrecciaPiena(Point3d inizio, Vector3d vettore, double raggio, double punta)
    {
        double lunga = vettore.Length;
        if (!(lunga > 0.0)) return new Mesh();
        punta = Math.Min(punta, 0.5 * lunga);
        Mesh freccia = Punta(inizio + vettore, vettore, punta);
        Cylinder gambo = new(new Circle(new Plane(inizio, vettore), raggio), lunga - punta);
        if (Mesh.CreateFromCylinder(gambo, 1, FacceAttornoPunta) is { } tubo) freccia.Append(tubo);
        return freccia;
    }

    /// <summary>
    /// Simbolo del baricentro: il cerchio diviso in quattro, bianco e nero, fatto in tre dimensioni.
    /// </summary>
    /// <remarks>
    /// Input: terna su cui allineare gli spicchi, centro, raggio. Output: una sfera (mesh) con gli otto ottanti bianchi e
    /// neri alternati: di lato, di fronte e dall'alto si vede sempre il simbolo classico a quattro quarti.
    /// Ogni ottante ha i suoi vertici, cosi il confine fra i colori e netto. Un ottante e nero se il prodotto dei segni
    /// delle tre coordinate e positivo: due ottanti vicini hanno sempre colori diversi.
    /// </remarks>
    public static Mesh SimboloBaricentro(TernaRiferimento terna, Point3d centro, double raggio)
    {
        const int Divisioni = 10;
        Vector3d[] assi = Direzioni(terna);
        Mesh simbolo = new();
        foreach (int segnoX in new[] { 1, -1 })
            foreach (int segnoY in new[] { 1, -1 })
                foreach (int segnoZ in new[] { 1, -1 })
                {
                    System.Drawing.Color colore = segnoX * segnoY * segnoZ > 0 ? System.Drawing.Color.Black : System.Drawing.Color.White;
                    int primo = simbolo.Vertices.Count;
                    for (int i = 0; i <= Divisioni; i++)
                        for (int j = 0; j <= Divisioni; j++)
                        {
                            double longitudine = 0.5 * Math.PI * i / Divisioni, latitudine = 0.5 * Math.PI * j / Divisioni;
                            Vector3d raggioVettore = assi[0] * (segnoX * Math.Cos(latitudine) * Math.Cos(longitudine))
                                + assi[1] * (segnoY * Math.Cos(latitudine) * Math.Sin(longitudine)) + assi[2] * (segnoZ * Math.Sin(latitudine));
                            simbolo.Vertices.Add(centro + raggioVettore * raggio);
                            simbolo.VertexColors.Add(colore);
                        }
                    for (int i = 0; i < Divisioni; i++)
                        for (int j = 0; j < Divisioni; j++)
                        {
                            int a = primo + i * (Divisioni + 1) + j, b = a + Divisioni + 1;
                            bool dritto = segnoX * segnoY * segnoZ > 0;
                            /* Al polo i due vertici in alto coincidono: triangolo. */
                            if (j == Divisioni - 1)
                                simbolo.Faces.AddFace(dritto ? new MeshFace(a, b, a + 1) : new MeshFace(a, a + 1, b));
                            else
                                simbolo.Faces.AddFace(dritto ? new MeshFace(a, b, b + 1, a + 1) : new MeshFace(a, a + 1, b + 1, b));
                        }
                }
        simbolo.Normals.ComputeNormals();
        return simbolo;
    }

    /// <summary>
    /// Punta doppia: due coni in fila sulla stessa freccia, il simbolo del vettore momento.
    /// </summary>
    /// <remarks>
    /// Input: vertice, direzione, lunghezza di ognuno dei due coni. Output: una mesh sola. Il momento gira attorno alla
    /// freccia con la regola della mano destra: pollice lungo la freccia, dita nel verso di rotazione.
    /// </remarks>
    public static Mesh PuntaDoppia(Point3d vertice, Vector3d direzione, double lunghezza)
    {
        Vector3d versore = direzione;
        versore.Unitize();
        Mesh doppia = Punta(vertice, versore, lunghezza);
        doppia.Append(Punta(vertice - versore * lunghezza, versore, lunghezza));
        return doppia;
    }

    /// <summary>Lunghezza minima [m] di un vettore momento disegnato: piu corto, le due punte non si distinguono.</summary>
    private const double MomentoPiuCorto = 0.40;

    /// <summary>Lunghezza di ognuna delle due punte: frazione della freccia e limite [m].</summary>
    private const double FrazionePuntaMomento = 0.30, PuntaMomentoMassima = 0.15;

    /// <summary>Distanza [m] dell'etichetta sopra la punta di un momento e passo con cui si alza se il posto e occupato.</summary>
    private const double AltezzaEtichettaMomento = 0.35;

    /// <summary>Distanza orizzontale [m] sotto cui le etichette di due momenti, alla stessa quota, si coprono.</summary>
    private const double LarghezzaEtichettaMomento = 1.0;

    /// <summary>
    /// Vettore momento: linea e doppia punta, sempre abbastanza lungo da mostrare le due punte.
    /// </summary>
    /// <remarks>
    /// Input: origine, freccia gia in scala, lunghezza della freccia piu grande del disegno, quanto vale un metro nelle unita
    /// del documento. Una freccia corta si allunga fino a <see cref="MomentoPiuCorto"/>, mai oltre la piu grande: la direzione
    /// resta giusta, il valore si legge nell'etichetta.
    /// </remarks>
    public static (Line Linea, Mesh Punte) FrecciaMomento(Point3d origine, Vector3d freccia, double lunghezzaMassima, double unMetro)
    {
        Vector3d versore = freccia;
        versore.Unitize();
        double lunghezza = Math.Max(freccia.Length, Math.Min(MomentoPiuCorto * unMetro, lunghezzaMassima));
        Point3d vertice = origine + versore * lunghezza;
        return (new Line(origine, vertice), PuntaDoppia(vertice, versore, Math.Min(FrazionePuntaMomento * lunghezza, PuntaMomentoMassima * unMetro)));
    }

    /// <summary>
    /// Posto dell'etichetta di un momento: sopra la punta e ancora piu su se li c'e gia l'etichetta di un altro momento.
    /// </summary>
    /// <remarks>Input: punta della freccia, etichette dei momenti gia messe, quanto vale un metro nelle unita del documento.</remarks>
    public static Point3d PostoEtichettaMomento(Point3d vertice, IReadOnlyCollection<Point3d> occupati, double unMetro)
    {
        Vector3d passo = Vector3d.ZAxis * (AltezzaEtichettaMomento * unMetro);
        Point3d posto = vertice + passo;
        /* Un po meno di un passo: le frecce non stanno tutte alla stessa quota e pochi millimetri farebbero saltare un posto. */
        while (occupati.Any(altro => Math.Abs(altro.Z - posto.Z) < 0.8 * passo.Length
            && new Vector2d(altro.X - posto.X, altro.Y - posto.Y).Length < LarghezzaEtichettaMomento * unMetro))
            posto += passo;
        return posto;
    }

    /// <summary>Distanza [m] dell'etichetta di una forza dalla punta della freccia.</summary>
    private const double DistanzaEtichettaForza = 0.20;

    /// <summary>Posto dell'etichetta di una forza: oltre la punta, nel verso della freccia, cosi la punta resta scoperta.</summary>
    public static Point3d PostoEtichettaForza(Point3d vertice, Vector3d freccia, double unMetro)
    {
        Vector3d versore = freccia;
        return versore.Unitize() ? vertice + versore * (DistanzaEtichettaForza * unMetro) : vertice;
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

    #endregion

    #region Freccia del vento relativo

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
    /// davanti lungo -X vento. La freccia sta a monte oltre la punta di X vento e punta verso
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
        Mesh cono = Punta(punta, -asseX, lunghezzaPunta);

        return (new Line(inizio, basePunta), cono, inizio + asseX * (FrazioneDistanzaEtichetta * lunghezza));
    }

    #endregion

    #region Diagramma di incidenza e derapata

    /// <summary>Raggio degli archi di alfa e beta, in frazione della lunghezza del vettore V.</summary>
    public const double FrazioneRaggioArchi = 0.45;

    /// <summary>Componenti di V sotto questa frazione di V (0.06 gradi) non si disegnano.</summary>
    private const double ComponenteMinima = 1e-3;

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
    /// Una componente nulla (v con derapata zero, w con incidenza zero) non ha segmento, piano ne etichetta: cadrebbero su V.
    /// </remarks>
    public static DiagrammaVento DiagrammaAngoliVento(TernaRiferimento corpo, TernaRiferimento vento,
        Point3d origine, double lunghezza)
    {
        Vector3d asseXCorpo = corpo.AsseX.AlVettore3d(), asseYCorpo = corpo.AsseY.AlVettore3d(), asseZCorpo = corpo.AsseZ.AlVettore3d();
        Vector3d versoreVelocita = vento.AsseX.AlVettore3d();

        // Componenti del versore di V negli assi corpo (cos a cos b, sin b, sin a cos b).
        double componenteU = versoreVelocita * asseXCorpo, componenteV = versoreVelocita * asseYCorpo, componenteW = versoreVelocita * asseZCorpo;
        double alfa = Math.Atan2(componenteW, componenteU);
        double beta = Math.Asin(Math.Clamp(componenteV, -1.0, 1.0));

        // Punti P, Pu e Pxz della costruzione descritta sopra.
        Point3d punta = origine + versoreVelocita * lunghezza;
        Point3d puntaSuAsseX = origine + asseXCorpo * (componenteU * lunghezza);
        Point3d puntaSuPianoSimmetria = puntaSuAsseX + asseZCorpo * (componenteW * lunghezza);

        bool conW = Math.Abs(componenteW) > ComponenteMinima, conV = Math.Abs(componenteV) > ComponenteMinima;
        List<Line> segmenti = [new(origine, punta), new(origine, puntaSuAsseX)];
        if (conW) segmenti.Add(new(puntaSuAsseX, puntaSuPianoSimmetria));
        if (conV) segmenti.Add(new(puntaSuPianoSimmetria, punta));

        double raggio = FrazioneRaggioArchi * lunghezza;
        Vector3d direzioneNelPianoSimmetria = puntaSuPianoSimmetria - origine;
        List<Curve> archi = [];
        if (Arco(origine, asseXCorpo, direzioneNelPianoSimmetria, raggio) is { } arcoAlfa) archi.Add(new ArcCurve(arcoAlfa));
        if (Arco(origine, direzioneNelPianoSimmetria, versoreVelocita, raggio) is { } arcoBeta) archi.Add(new ArcCurve(arcoBeta));

        List<Mesh> triangoli = [];
        if (conW) triangoli.Add(Triangolo(origine, puntaSuAsseX, puntaSuPianoSimmetria));
        if (conV) triangoli.Add(Triangolo(origine, puntaSuPianoSimmetria, punta));

        List<TextDot> etichette =
        [
            Etichetta("V", punta + versoreVelocita * (0.06 * lunghezza)),
            Etichetta("u", origine + (puntaSuAsseX - origine) * 0.5),
            Etichetta(FormattableString.Invariant($"\u03b1 = {alfa * 180.0 / Math.PI:0.#}\u00b0"), PuntoSuBisettrice(origine, asseXCorpo, direzioneNelPianoSimmetria, 1.15 * raggio)),
            Etichetta(FormattableString.Invariant($"\u03b2 = {beta * 180.0 / Math.PI:0.#}\u00b0"), PuntoSuBisettrice(origine, direzioneNelPianoSimmetria, versoreVelocita, 1.15 * raggio)),
        ];
        if (conW) etichette.Add(Etichetta("w", puntaSuAsseX + (puntaSuPianoSimmetria - puntaSuAsseX) * 0.5));
        if (conV) etichette.Add(Etichetta("v", puntaSuPianoSimmetria + (punta - puntaSuPianoSimmetria) * 0.5));

        return new DiagrammaVento([.. segmenti], [.. archi], [.. triangoli], [.. etichette]);
    }

    /// <summary>Arco di centro <paramref name="centro"/> tra due direzioni; null se l'angolo e quasi nullo.</summary>
    private static Arc? Arco(Point3d centro, Vector3d direzioneIniziale, Vector3d direzioneFinale, double raggio)
    {
        if (!direzioneIniziale.Unitize() || !direzioneFinale.Unitize()) return null;
        if (Vector3d.VectorAngle(direzioneIniziale, direzioneFinale) < 1e-3) return null;

        Vector3d medio = direzioneIniziale + direzioneFinale;
        if (!medio.Unitize()) return null;
        return new Arc(centro + direzioneIniziale * raggio, centro + medio * raggio, centro + direzioneFinale * raggio);
    }

    /// <summary>Punto sulla bisettrice tra due direzioni, alla distanza data: posto per l'etichetta dell'angolo.</summary>
    private static Point3d PuntoSuBisettrice(Point3d centro, Vector3d direzioneIniziale, Vector3d direzioneFinale, double distanza)
    {
        direzioneIniziale.Unitize(); direzioneFinale.Unitize();
        Vector3d medio = direzioneIniziale + direzioneFinale;
        return medio.Unitize() ? centro + medio * distanza : centro + direzioneIniziale * distanza;
    }

    /// <summary>Triangolo come mesh a una faccia (vuota se degenere).</summary>
    private static Mesh Triangolo(Point3d primoVertice, Point3d secondoVertice, Point3d terzoVertice)
    {
        Mesh triangolo = new();
        triangolo.Vertices.Add(primoVertice); triangolo.Vertices.Add(secondoVertice); triangolo.Vertices.Add(terzoVertice);
        triangolo.Faces.AddFace(0, 1, 2);
        triangolo.Normals.ComputeNormals();
        return triangolo;
    }

    #endregion

    #region Diagramma degli angoli di Eulero

    /// <summary>Raggi dei settori di psi, theta e phi, in frazione della lunghezza degli assi (diversi per non sovrapporsi).</summary>
    private static readonly double[] FrazioniRaggioEulero = [0.40, 0.55, 0.70];

    /// <summary>Numero di tratti (pieni + vuoti) di una linea tratteggiata lunga quanto un asse.</summary>
    private const int TrattiPerAsse = 16;

    /// <summary>Angolo [rad] sotto cui due assi a schermo sembrano lo stesso: 1 grado.</summary>
    private const double DistanzaMinimaAssi = Math.PI / 180.0;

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
    /// Output: assi intermedi tratteggiati, archi tratteggiati e settori pieni di ogni angolo, etichette degli assi intermedi
    /// e degli angoli. Ogni elemento porta l'indice dell'angolo (0 psi, 1 theta, 2 phi) per il colore.
    /// Nessun asse si disegna due volte: quelli dopo phi (compreso x'') sono gli assi corpo, che disegna Body Frame; un asse
    /// intermedio che non si distingue (<see cref="DistanzaMinimaAssi"/>) da uno terra, corpo o gia disegnato si salta. Con
    /// psi = 0, per esempio, x' e y' sono gli assi terra.
    /// Gli assi corpo ricostruiti coincidono con quelli della terna corpo: e la definizione di <c>Terra</c>.
    /// </remarks>
    public static DiagrammaEulero DiagrammaAngoliEulero(TernaRiferimento terra, double phi, double theta, double psi,
        Point3d origine, double lunghezza)
    {
        Vector3d asseXTerra = terra.AsseX.AlVettore3d(), asseYTerra = terra.AsseY.AlVettore3d(), asseZTerra = terra.AsseZ.AlVettore3d();

        // Assi intermedi della sequenza: psi attorno a z terra, theta attorno a y', phi attorno a x''.
        Vector3d asseXDopoPsi = Ruotato(asseXTerra, psi, asseZTerra), asseYDopoPsi = Ruotato(asseYTerra, psi, asseZTerra);
        Vector3d asseXDopoTheta = Ruotato(asseXDopoPsi, theta, asseYDopoPsi), asseZDopoTheta = Ruotato(asseZTerra, theta, asseYDopoPsi);
        Vector3d asseYCorpo = Ruotato(asseYDopoPsi, phi, asseXDopoTheta), asseZCorpo = Ruotato(asseZDopoTheta, phi, asseXDopoTheta);

        // Per ogni angolo: coppie (asse prima, asse dopo) e nomi degli assi dopo la rotazione; null = asse corpo.
        (Vector3d AssePrima, Vector3d AsseDopo, string? Nome)[][] rotazioni =
        [
            [(asseXTerra, asseXDopoPsi, "x'"), (asseYTerra, asseYDopoPsi, "y'")],
            [(asseXDopoPsi, asseXDopoTheta, "x''"), (asseZTerra, asseZDopoTheta, "z''")],
            [(asseYDopoPsi, asseYCorpo, null), (asseZDopoTheta, asseZCorpo, null)],
        ];
        string[] simboli = ["\u03c8", "\u03b8", "\u03c6"];
        double[] angoli = [psi, theta, phi];

        List<(Curve, int)> linee = [];
        List<(Mesh, int)> settori = [];
        List<(TextDot, int)> etichette = [];
        List<Vector3d> disegnati = [asseXTerra, asseYTerra, asseZTerra, asseXDopoTheta, asseYCorpo, asseZCorpo];

        for (int indice = 0; indice < rotazioni.Length; indice++)
        {
            double raggio = FrazioniRaggioEulero[indice] * lunghezza;
            foreach ((Vector3d assePrima, Vector3d asseDopo, string? nome) in rotazioni[indice])
            {
                if (nome is not null && disegnati.All(altro => Vector3d.VectorAngle(altro, asseDopo) > DistanzaMinimaAssi))
                {
                    foreach (Line tratto in Tratteggio(origine, origine + asseDopo * lunghezza, TrattiPerAsse))
                        linee.Add((new LineCurve(tratto), indice));
                    etichette.Add((Etichetta(nome, origine + asseDopo * (lunghezza * (1.0 + FrazioneDistanzaEtichetta))), indice));
                    disegnati.Add(asseDopo);
                }

                if (Arco(origine, assePrima, asseDopo, raggio) is not { } arco) continue;
                foreach (Curve tratto in Tratteggio(new ArcCurve(arco), TrattiPerAsse / 2))
                    linee.Add((tratto, indice));
                settori.Add((Settore(origine, arco), indice));
            }

            Point3d posto = PuntoSuBisettrice(origine, rotazioni[indice][0].AssePrima, rotazioni[indice][0].AsseDopo, 1.15 * raggio);
            etichette.Add((Etichetta(FormattableString.Invariant($"{simboli[indice]} = {angoli[indice] * 180.0 / Math.PI:0.#}\u00b0"), posto), indice));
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

    /// <summary>Tratti pieni piu numerosi di cosi rallentano il disegno: con traiettorie lunghe i tratti si allungano.</summary>
    private const int TrattiPieniMassimi = 300;

    /// <summary>
    /// Traiettoria del baricentro, tratteggiata, prima e dopo la posizione attuale.
    /// </summary>
    /// <remarks>
    /// Input: traiettoria in assi corpo, posizione del baricentro e lunghezza di un tratto nelle unita del documento, durata [s]
    /// avanti e indietro. Output: i tratti pieni, simmetrici rispetto al velivolo, che sta al centro di uno di loro.
    /// </remarks>
    public static Curve[] TraiettoriaTratteggiata(Traiettoria traiettoria, Point3d origine, double durata, double tratto)
    {
        double unMetro = UnitaDocumento.UnMetro(), strada = traiettoria.Velocita.Modulo * unMetro * durata;
        if (!(strada > 0.0))
            return [];

        /* Velocita costante: tempi uguali, tratti uguali. Mezzo tratto pieno al centro, poi vuoto, pieno... */
        double passo = durata * Math.Max(tratto / strada, 1.0 / TrattiPieniMassimi);
        Point3d Posizione(double tempo) => origine + TerneVelivolo.DaCorpoARhino(traiettoria.Spostamento(tempo)).AlVettore3d() * unMetro;
        Curve Pezzo(double da, double a)
        {
            /* Un punto ogni 2 gradi di virata al massimo: la spezzata non si distingue dall'elica. */
            int parti = Math.Max(1, (int)Math.Ceiling(Math.Abs(traiettoria.VelocitaAngolare) * (a - da) / (Math.PI / 90.0)));
            return parti == 1 ? new LineCurve(Posizione(da), Posizione(a))
                : new PolylineCurve(Enumerable.Range(0, parti + 1).Select(i => Posizione(da + (a - da) * i / parti)));
        }

        List<Curve> tratti = [Pezzo(-Math.Min(0.5 * passo, durata), Math.Min(0.5 * passo, durata))];
        for (double inizio = 1.5 * passo; inizio < durata * (1.0 - 1e-9); inizio += 2.0 * passo)
        {
            double fine = Math.Min(inizio + passo, durata);
            tratti.Insert(0, Pezzo(-fine, -inizio));
            tratti.Add(Pezzo(inizio, fine));
        }
        return [.. tratti];
    }

    /// <summary>
    /// Il cerchio osculatore della traiettoria, in scala vera, con il posto della sua etichetta.
    /// </summary>
    /// <remarks>
    /// Input: cerchio in assi corpo e in metri, posizione del baricentro nelle unita del documento, a che distanza lungo il cerchio, davanti al velivolo,
    /// va l'etichetta. Output: cerchio che passa per il baricentro, tangente alla velocita; poi un suo punto.
    /// </remarks>
    public static (Curve Cerchio, Point3d Posto) Osculatore(CerchioOsculatore osculatore, Point3d origine, double distanzaEtichetta)
    {
        double unMetro = UnitaDocumento.UnMetro(), raggio = osculatore.Raggio * unMetro;
        Vector3d versoCentro = TerneVelivolo.DaCorpoARhino(osculatore.Centro).AlVettore3d() * unMetro, tangente = TerneVelivolo.DaCorpoARhino(osculatore.Tangente).AlVettore3d();
        /* Asse X dal centro al baricentro e asse Y lungo la velocita: l'angolo zero e il velivolo e cresce nel verso del volo. */
        Circle cerchio = new(new Plane(origine + versoCentro, -versoCentro, tangente), raggio);
        return (cerchio.ToNurbsCurve(), cerchio.PointAt(Math.Min(distanzaEtichetta / raggio, 0.5 * Math.PI)));
    }

    /// <summary>Caselle del terreno lungo ogni lato e quante al centro sono la pista.</summary>
    private const int CaselleTerreno = 10, CasellePista = 4;

    /// <summary>
    /// Un pezzo di terreno quadrato sotto il velivolo, con una pista: si vede subito quanto il velivolo e inclinato.
    /// </summary>
    /// <remarks>
    /// Input: terna terra; baricentro e misure nelle unita del documento: distanza del terreno sotto il baricentro, lungo la verticale, e
    /// lato del quadrato. Il piano e quello X Y della terna terra; la pista corre lungo il suo asse X, il nord.
    /// Output: quattro mesh leggere, una per colore: erba chiara, erba scura (a scacchi), asfalto, strisce bianche della mezzeria.
    /// </remarks>
    public static (Mesh ErbaChiara, Mesh ErbaScura, Mesh Asfalto, Mesh Strisce) Terreno(TernaRiferimento terra, Point3d baricentro, double distanza, double lato)
    {
        Vector3d nord = terra.AsseX.AlVettore3d(), est = terra.AsseY.AlVettore3d(), giu = terra.AsseZ.AlVettore3d();
        Point3d centro = baricentro + giu * distanza;
        /* Rettangolo del terreno, con le coordinate in frazioni del lato, da -0.5 a 0.5; la normale guarda in alto. */
        void Rettangolo(Mesh mesh, double daNord, double aNord, double daEst, double aEst, double sopra)
        {
            Point3d Punto(double n, double e) => centro + nord * (n * lato) + est * (e * lato) - giu * (sopra * lato);
            int primo = mesh.Vertices.Count;
            mesh.Vertices.Add(Punto(daNord, daEst));
            mesh.Vertices.Add(Punto(daNord, aEst));
            mesh.Vertices.Add(Punto(aNord, aEst));
            mesh.Vertices.Add(Punto(aNord, daEst));
            mesh.Faces.AddFace(primo, primo + 1, primo + 2, primo + 3);
        }

        Mesh chiara = new(), scura = new(), asfalto = new(), strisce = new();
        const double Casella = 1.0 / CaselleTerreno;
        int primaPista = (CaselleTerreno - CasellePista) / 2;
        for (int e = 0; e < CaselleTerreno; e++)
        {
            if (e >= primaPista && e < primaPista + CasellePista) continue;
            for (int n = 0; n < CaselleTerreno; n++)
                Rettangolo((n + e) % 2 == 0 ? chiara : scura, n * Casella - 0.5, (n + 1) * Casella - 0.5, e * Casella - 0.5, (e + 1) * Casella - 0.5, 0.0);
        }
        Rettangolo(asfalto, -0.5, 0.5, -0.5 * CasellePista * Casella, 0.5 * CasellePista * Casella, 0.0);
        /* Le strisce stanno un millesimo di lato sopra l'asfalto: sullo stesso piano sfarfallerebbero. */
        for (int n = 0; n < CaselleTerreno; n += 2)
            Rettangolo(strisce, (n + 0.5) * Casella - 0.5, (n + 1.5) * Casella - 0.5, -0.1 * Casella, 0.1 * Casella, 0.001);

        foreach (Mesh mesh in new[] { chiara, scura, asfalto, strisce })
        {
            mesh.FaceNormals.ComputeFaceNormals();
            mesh.Normals.ComputeNormals();
        }
        return (chiara, scura, asfalto, strisce);
    }

    /// <summary>Settore circolare pieno (ventaglio di triangoli) tra il centro dell'arco e l'arco.</summary>
    private static Mesh Settore(Point3d centro, Arc arco)
    {
        Mesh ventaglio = new();
        ventaglio.Vertices.Add(centro);
        for (int i = 0; i <= SpicchiSettore; i++)
            ventaglio.Vertices.Add(arco.PointAt(arco.AngleDomain.ParameterAt((double)i / SpicchiSettore)));
        for (int i = 1; i <= SpicchiSettore; i++)
            ventaglio.Faces.AddFace(0, i, i + 1);
        ventaglio.Normals.ComputeNormals();
        return ventaglio;
    }

    #endregion

    #region Etichetta e versori della terna

    /// <summary>Etichetta (TextDot); l'altezza dei caratteri la decide chi la disegna.</summary>
    public static TextDot Etichetta(string testo, Point3d posizione) => new(testo, posizione);

    /// <summary>Versori X, Y, Z della terna come vettori Rhino.</summary>
    private static Vector3d[] Direzioni(TernaRiferimento terna) =>
        [terna.AsseX.AlVettore3d(), terna.AsseY.AlVettore3d(), terna.AsseZ.AlVettore3d()];

    #endregion
}

#region Parti dei diagrammi da disegnare

/// <summary>Parti del diagramma di incidenza e derapata: segmenti (V, u, w, v), archi, triangoli, etichette.</summary>
public sealed record DiagrammaVento(Line[] Segmenti, Curve[] Archi, Mesh[] Triangoli, TextDot[] Etichette);

/// <summary>
/// Parti del diagramma degli angoli di Eulero; ogni elemento porta l'indice dell'angolo (0 psi, 1 theta, 2 phi).
/// </summary>
public sealed record DiagrammaEulero((Curve Curva, int Angolo)[] Linee, (Mesh Settore, int Angolo)[] Settori,
    (TextDot Etichetta, int Angolo)[] Etichette);

#endregion
