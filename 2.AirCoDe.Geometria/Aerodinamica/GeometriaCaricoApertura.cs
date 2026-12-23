using AirCoDe.Aeronautica;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Geometria.Ali;
using System.Drawing;
using Rhino.Display;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Aerodinamica;

/// <summary>
/// Disegno del carico in apertura, in terna Rhino e in metri.
/// </summary>
/// <remarks>
/// Vettori: una linea per striscia, dal fuoco (c/4) della sezione verso l'alto, lunga
/// Scala * cl c / cref. Distribuzione: la polilinea che unisce le punte dei vettori.
/// Distribuzione, ellittica e nastro chiudono a zero sulle estremita.
/// Ellittica: stessa costruzione con il carico ellittico di pari CL (vuota se l'ala non e
/// simmetrica). Nastro: superficie (mesh) fra la linea dei fuochi e la distribuzione,
/// colorata dal blu (carico minimo) al rosso (carico massimo).
/// CaricoNormalizzato: cl c / cref per striscia, nello stesso ordine.
/// </remarks>
public sealed record DisegnoCaricoApertura(
    IReadOnlyList<Line> Vettori,
    Curve Distribuzione,
    Mesh Nastro,
    Curve? Ellittica,
    IReadOnlyList<double> CaricoNormalizzato);

/// <summary>
/// Costruisce il disegno del carico in apertura sopra l'ala.
/// </summary>
/// <remarks>
/// Input: sezioni dell'ala (terna OpenVSP, metri), risultato VSPAERO, corda di riferimento,
/// superficie e apertura dell'ala intera, simmetria, scala del disegno.
/// Output: <see cref="DisegnoCaricoApertura"/> in metri, terna Rhino.
/// Il carico si disegna lungo Z (verticale del modello): la portanza e perpendicolare alla
/// corrente, che con alfa piccolo e quasi parallela a X; e una rappresentazione del valore,
/// non la direzione esatta della forza.
/// </remarks>
public static class GeometriaCaricoApertura
{
    #region Vettori, distribuzione ed ellisse di confronto

    /// <summary>Costruisce vettori, distribuzione, nastro colorato ed ellisse di confronto.</summary>
    public static DisegnoCaricoApertura Costruisci(
        IReadOnlyList<SezioneAla> sezioni,
        RisultatoCaricoApertura risultato,
        double cordaRiferimento,
        double superficie,
        double apertura,
        bool simmetrica,
        double scala)
    {
        List<Line> vettori = [];
        List<Point3d> punte = [];
        List<Point3d> punteEllittiche = [];
        List<double> caricoNormalizzato = [];

        foreach (StazioneCarico stazione in risultato.Stazioni)
        {
            StazioneAla puntoAla = CaricoApertura.Stazione(sezioni, stazione.Y);
            Point3d puntoFuoco = CostruttoreAla.PuntoRhino(puntoAla.QuartoCorda);

            /* Carico della striscia, adimensionale: cl c / cref. */
            double carico = stazione.Cl * puntoAla.Corda / cordaRiferimento;
            caricoNormalizzato.Add(carico);

            Point3d punta = puntoFuoco + Vector3d.ZAxis * (scala * carico);
            vettori.Add(new Line(puntoFuoco, punta));
            punte.Add(punta);

            if (simmetrica)
            {
                double ellittico = CaricoApertura.CaricoEllittico(stazione.Y, superficie, apertura, risultato.CL) / cordaRiferimento;
                punteEllittiche.Add(puntoFuoco + Vector3d.ZAxis * (scala * ellittico));
            }
        }

        #region Estremita alari: carico nullo

        /* All'estremita la circolazione va a zero: la pressione di sotto e quella di sopra si
           equalizzano. VSPAERO da il carico al centro di ogni striscia e l'ultima striscia ha il
           centro mezza striscia prima dell'estremita: senza un punto in piu la curva si fermerebbe li.
           Si aggiunge quindi il punto (estremita, carico 0) a ogni estremita presente nei risultati:
           a destra sempre, a sinistra solo se VSPAERO ha calcolato anche la semiala sinistra.
           I vettori NON cambiano: restano uno per striscia, paralleli alle uscite y, cl, cdi. */
        List<Point3d> basiNastro = [.. vettori.Select(vettore => vettore.From)];
        List<double> carichiNastro = [.. caricoNormalizzato];

        double yEstremita = sezioni[^1].BordoEntrata.Y;
        bool semialaSinistra = risultato.Stazioni.Count > 0 && risultato.Stazioni[0].Y < 0.0;
        if (semialaSinistra)
            AggiungiEstremita(sezioni, -yEstremita, 0, punte, basiNastro, carichiNastro, simmetrica ? punteEllittiche : null);
        AggiungiEstremita(sezioni, yEstremita, punte.Count, punte, basiNastro, carichiNastro, simmetrica ? punteEllittiche : null);

        #endregion

        Curve distribuzione = new PolylineCurve(punte);
        Curve? ellittica = punteEllittiche.Count > 1 ? new PolylineCurve(punteEllittiche) : null;
        Mesh nastro = Nastro(basiNastro, punte, carichiNastro);

        return new DisegnoCaricoApertura(vettori, distribuzione, nastro, ellittica, caricoNormalizzato);
    }

    /// <summary>
    /// Inserisce il punto di estremita (fuoco della sezione di estremita, carico zero) nelle liste.
    /// </summary>
    /// <remarks>
    /// Input: sezioni, Y dell'estremita (negativa = sinistra), posizione di inserimento (0 = inizio,
    /// Count = fine; le liste vanno da -y a +y), liste da completare; ellittiche null se l'ala
    /// non e simmetrica. Output: nessuno, le liste vengono modificate.
    /// Base e punta coincidono perche il carico e nullo: il nastro finisce a punta.
    /// </remarks>
    private static void AggiungiEstremita(
        IReadOnlyList<SezioneAla> sezioni,
        double yEstremita,
        int posizione,
        List<Point3d> punte,
        List<Point3d> basiNastro,
        List<double> carichiNastro,
        List<Point3d>? punteEllittiche)
    {
        Point3d fuocoEstremita = CostruttoreAla.PuntoRhino(CaricoApertura.Stazione(sezioni, yEstremita).QuartoCorda);

        /* L'ellisse si inserisce nella sua lista con lo stesso criterio (inizio o fine). */
        int posizioneEllittica = posizione == 0 ? 0 : punteEllittiche?.Count ?? 0;

        punte.Insert(posizione, fuocoEstremita);
        basiNastro.Insert(posizione, fuocoEstremita);
        carichiNastro.Insert(posizione, 0.0);
        punteEllittiche?.Insert(posizioneEllittica, fuocoEstremita);
    }

    #endregion

    #region Nastro colorato

    /// <summary>
    /// Mesh a nastro fra le basi (linea dei fuochi) e le punte (distribuzione), con un colore per vertice.
    /// </summary>
    /// <remarks>
    /// Input: basi e punte ordinate in apertura (stesso numero), carico di ciascuna coppia.
    /// Output: mesh con una faccia fra ogni coppia di punti consecutivi: quadrilatero, oppure
    /// triangolo dove base e punta coincidono (carico nullo all'estremita). Base e punta hanno
    /// lo stesso colore: il colore dice il carico, l'altezza lo ripete. Scala dei colori lineare
    /// fra il carico minimo e il massimo; con le estremita a zero il blu e il carico nullo.
    /// </remarks>
    private static Mesh Nastro(IReadOnlyList<Point3d> basi, IReadOnlyList<Point3d> punte, IReadOnlyList<double> carichi)
    {
        Mesh nastro = new();
        if (basi.Count < 2)
            return nastro;

        double minimo = carichi.Min();
        double intervallo = carichi.Max() - minimo;

        for (int i = 0; i < basi.Count; i++)
        {
            double frazione = intervallo > 0.0 ? (carichi[i] - minimo) / intervallo : 0.5;
            Color colore = ColoreScala(frazione);

            nastro.Vertices.Add(basi[i]);
            nastro.Vertices.Add(punte[i]);
            nastro.VertexColors.Add(colore);
            nastro.VertexColors.Add(colore);
        }

        /* Vertici 2i = base, 2i+1 = punta della coppia i. Dove base e punta coincidono
           (estremita) un quadrilatero sarebbe degenere: si usa un triangolo. */
        for (int i = 0; i < basi.Count - 1; i++)
        {
            if (basi[i].DistanceTo(punte[i]) < CostantiNumeriche.TolleranzaGeometrica)
                nastro.Faces.AddFace(2 * i, 2 * i + 2, 2 * i + 3);
            else if (basi[i + 1].DistanceTo(punte[i + 1]) < CostantiNumeriche.TolleranzaGeometrica)
                nastro.Faces.AddFace(2 * i, 2 * i + 2, 2 * i + 1);
            else
                nastro.Faces.AddFace(2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1);
        }

        nastro.Normals.ComputeNormals();
        return nastro;
    }

    /// <summary>Colori diversi in cui si divide il nastro.</summary>
    private const int NumeroColori = 24;

    /// <summary>
    /// Divide il nastro in mesh di un colore solo, senza colori ai vertici: solo cosi si puo disegnare trasparente.
    /// </summary>
    /// <remarks>
    /// Input: uno o piu nastri in una mesh, con i colori di <see cref="ColoreScala"/> ai vertici. Output: al massimo 24 mesh, dal
    /// carico minimo al massimo; ogni faccia prende il colore medio dei suoi vertici.
    /// </remarks>
    public static IReadOnlyList<(Color Colore, Mesh Mesh)> PerColore(Mesh nastro)
    {
        static double Frazione(Color colore) => 1.0 - new ColorHSL(colore).H * 1.5;
        int Livello(MeshFace faccia)
        {
            int[] vertici = faccia.IsQuad ? [faccia.A, faccia.B, faccia.C, faccia.D] : [faccia.A, faccia.B, faccia.C];
            return (int)Math.Round(Math.Clamp(vertici.Average(vertice => Frazione(nastro.VertexColors[vertice])), 0.0, 1.0) * (NumeroColori - 1));
        }

        List<(Color, Mesh)> pezzi = [];
        foreach (IGrouping<int, MeshFace> gruppo in nastro.Faces.GroupBy(Livello).OrderBy(gruppo => gruppo.Key))
        {
            Mesh pezzo = new();
            foreach (MeshFace faccia in gruppo)
            {
                int primo = pezzo.Vertices.Count;
                pezzo.Vertices.Add(nastro.Vertices[faccia.A]);
                pezzo.Vertices.Add(nastro.Vertices[faccia.B]);
                pezzo.Vertices.Add(nastro.Vertices[faccia.C]);
                if (faccia.IsQuad)
                {
                    pezzo.Vertices.Add(nastro.Vertices[faccia.D]);
                    pezzo.Faces.AddFace(primo, primo + 1, primo + 2, primo + 3);
                }
                else
                    pezzo.Faces.AddFace(primo, primo + 1, primo + 2);
            }
            pezzo.Normals.ComputeNormals();
            pezzi.Add((ColoreScala(gruppo.Key / (double)(NumeroColori - 1)), pezzo));
        }
        return pezzi;
    }

    /// <summary>
    /// Colore della scala: 0 = blu, 0.5 = verde, 1 = rosso (tinta HSL da 240 a 0 gradi).
    /// </summary>
    public static Color ColoreScala(double frazione)
    {
        double tinta = (1.0 - Math.Clamp(frazione, 0.0, 1.0)) * (2.0 / 3.0);
        return new ColorHSL(tinta, 1.0, 0.5).ToArgbColor();
    }

    #endregion
}
