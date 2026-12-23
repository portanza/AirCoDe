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
        Mesh cono = Punta(punta, -asseX, lunghezzaPunta);

        return (new Line(inizio, basePunta), cono, inizio + asseX * (FrazioneDistanzaEtichetta * lunghezza));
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

        Line[] segmenti = [new(origine, punta), new(origine, puntaSuAsseX), new(puntaSuAsseX, puntaSuPianoSimmetria), new(puntaSuPianoSimmetria, punta)];

        double raggio = FrazioneRaggioArchi * lunghezza;
        Vector3d direzioneNelPianoSimmetria = puntaSuPianoSimmetria - origine;
        List<Curve> archi = [];
        if (Arco(origine, asseXCorpo, direzioneNelPianoSimmetria, raggio) is { } arcoAlfa) archi.Add(new ArcCurve(arcoAlfa));
        if (Arco(origine, direzioneNelPianoSimmetria, versoreVelocita, raggio) is { } arcoBeta) archi.Add(new ArcCurve(arcoBeta));

        Mesh[] triangoli = [Triangolo(origine, puntaSuAsseX, puntaSuPianoSimmetria), Triangolo(origine, puntaSuPianoSimmetria, punta)];

        TextDot[] etichette =
        [
            Etichetta("V", punta + versoreVelocita * (0.06 * lunghezza)),
            Etichetta("u", origine + (puntaSuAsseX - origine) * 0.5),
            Etichetta("w", puntaSuAsseX + (puntaSuPianoSimmetria - puntaSuAsseX) * 0.5),
            Etichetta("v", puntaSuPianoSimmetria + (punta - puntaSuPianoSimmetria) * 0.5),
            Etichetta($"\u03b1 = {alfa * 180.0 / Math.PI:0.#}\u00b0", PuntoSuBisettrice(origine, asseXCorpo, direzioneNelPianoSimmetria, 1.15 * raggio)),
            Etichetta($"\u03b2 = {beta * 180.0 / Math.PI:0.#}\u00b0", PuntoSuBisettrice(origine, direzioneNelPianoSimmetria, versoreVelocita, 1.15 * raggio)),
        ];

        return new DiagrammaVento(segmenti, [.. archi], triangoli, etichette);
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
        Vector3d asseXTerra = terra.AsseX.AlVettore3d(), asseYTerra = terra.AsseY.AlVettore3d(), asseZTerra = terra.AsseZ.AlVettore3d();

        // Assi intermedi della sequenza: psi attorno a z terra, theta attorno a y', phi attorno a x''.
        Vector3d asseXDopoPsi = Ruotato(asseXTerra, psi, asseZTerra), asseYDopoPsi = Ruotato(asseYTerra, psi, asseZTerra);
        Vector3d asseXDopoTheta = Ruotato(asseXDopoPsi, theta, asseYDopoPsi), asseZDopoTheta = Ruotato(asseZTerra, theta, asseYDopoPsi);
        Vector3d asseYCorpo = Ruotato(asseYDopoPsi, phi, asseXDopoTheta), asseZCorpo = Ruotato(asseZDopoTheta, phi, asseXDopoTheta);

        // Per ogni angolo: coppie (asse prima, asse dopo) e nomi degli assi dopo la rotazione.
        (Vector3d AssePrima, Vector3d AsseDopo, string Nome)[][] rotazioni =
        [
            [(asseXTerra, asseXDopoPsi, "x'"), (asseYTerra, asseYDopoPsi, "y'")],
            [(asseXDopoPsi, asseXDopoTheta, "x''"), (asseZTerra, asseZDopoTheta, "z''")],
            [(asseYDopoPsi, asseYCorpo, "y Body"), (asseZDopoTheta, asseZCorpo, "z Body")],
        ];
        string[] simboli = ["\u03c8", "\u03b8", "\u03c6"];
        double[] angoli = [psi, theta, phi];

        List<(Curve, int)> linee = [];
        List<(Mesh, int)> settori = [];
        List<(TextDot, int)> etichette = [];

        for (int indice = 0; indice < rotazioni.Length; indice++)
        {
            double raggio = FrazioniRaggioEulero[indice] * lunghezza;
            foreach ((Vector3d assePrima, Vector3d asseDopo, string nome) in rotazioni[indice])
            {
                foreach (Line tratto in Tratteggio(origine, origine + asseDopo * lunghezza, TrattiPerAsse))
                    linee.Add((new LineCurve(tratto), indice));
                etichette.Add((Etichetta(nome, origine + asseDopo * (lunghezza * (1.0 + FrazioneDistanzaEtichetta))), indice));

                if (Arco(origine, assePrima, asseDopo, raggio) is not { } arco) continue;
                foreach (Curve tratto in Tratteggio(new ArcCurve(arco), TrattiPerAsse / 2))
                    linee.Add((tratto, indice));
                settori.Add((Settore(origine, arco), indice));
            }

            Point3d posto = PuntoSuBisettrice(origine, rotazioni[indice][0].AssePrima, rotazioni[indice][0].AsseDopo, 1.15 * raggio);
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
