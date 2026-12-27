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
/// chiara dove il carico e piccolo, piena dove e grande, in su o in giu.
/// CaricoNormalizzato: cl c / cref per striscia, nello stesso ordine.
/// FuoriScala: strisce con un carico troppo diverso dalle altre per essere vero. Distribuzione e nastro
/// si fermano a CaricoMassimo; vettori e CaricoNormalizzato tengono il valore di VSPAERO.
/// </remarks>
public sealed record DisegnoCaricoApertura(
    IReadOnlyList<Line> Vettori,
    Curve Distribuzione,
    Mesh Nastro,
    Curve? Ellittica,
    IReadOnlyList<double> CaricoNormalizzato,
    double CaricoMassimo)
{
    /// <summary>Posizione in CaricoNormalizzato delle strisce fuori scala.</summary>
    public IReadOnlyList<int> FuoriScala { get; } = [.. Enumerable.Range(0, CaricoNormalizzato.Count).Where(i => Math.Abs(CaricoNormalizzato[i]) > CaricoMassimo)];
}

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
        IReadOnlyList<double> caricoNormalizzato = CaricoApertura.CarichiNormalizzati(sezioni, risultato, cordaRiferimento);
        double caricoMassimo = CaricoApertura.CaricoMassimoDisegnato(caricoNormalizzato);
        double Disegnato(double carico) => Math.Clamp(carico, -caricoMassimo, caricoMassimo);

        foreach ((StazioneCarico stazione, double carico) in risultato.Stazioni.Zip(caricoNormalizzato))
        {
            StazioneAla puntoAla = CaricoApertura.Stazione(sezioni, stazione.Y);
            Point3d puntoFuoco = CostruttoreAla.PuntoRhino(puntoAla.QuartoCorda);

            vettori.Add(new Line(puntoFuoco, puntoFuoco + Vector3d.ZAxis * (scala * carico)));
            punte.Add(puntoFuoco + Vector3d.ZAxis * (scala * Disegnato(carico)));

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
        List<double> carichiNastro = [.. caricoNormalizzato.Select(Disegnato)];

        double yEstremita = sezioni[^1].BordoEntrata.Y;
        bool semialaSinistra = risultato.Stazioni.Count > 0 && risultato.Stazioni[0].Y < 0.0;
        if (semialaSinistra)
            AggiungiEstremita(sezioni, -yEstremita, 0, punte, basiNastro, carichiNastro, simmetrica ? punteEllittiche : null);
        AggiungiEstremita(sezioni, yEstremita, punte.Count, punte, basiNastro, carichiNastro, simmetrica ? punteEllittiche : null);

        #endregion

        Curve distribuzione = new PolylineCurve(punte);
        Curve? ellittica = punteEllittiche.Count > 1 ? new PolylineCurve(punteEllittiche) : null;
        Mesh nastro = Nastro(basiNastro, punte, carichiNastro);

        return new DisegnoCaricoApertura(vettori, distribuzione, nastro, ellittica, caricoNormalizzato, caricoMassimo);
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
    /// fra il carico nullo e il piu grande, senza segno: una coda che spinge in giu e piena dove spinge di piu.
    /// </remarks>
    private static Mesh Nastro(IReadOnlyList<Point3d> basi, IReadOnlyList<Point3d> punte, IReadOnlyList<double> carichi)
    {
        Mesh nastro = new();
        if (basi.Count < 2)
            return nastro;

        double massimo = carichi.Max(Math.Abs);

        for (int i = 0; i < basi.Count; i++)
        {
            double frazione = massimo > 0.0 ? Math.Abs(carichi[i]) / massimo : 0.0;
            Color colore = ColoreScala(frazione, ColoreAria);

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
    /// Input: uno o piu nastri in una mesh, con i colori di <see cref="ColoreScala"/> ai vertici, e il colore pieno della loro scala. Output: al massimo 24 mesh, dal
    /// carico minimo al massimo; ogni faccia prende il colore medio dei suoi vertici.
    /// </remarks>
    public static IReadOnlyList<(Color Colore, Mesh Mesh)> PerColore(Mesh nastro, Color pieno)
    {
        int Livello(MeshFace faccia)
        {
            int[] vertici = faccia.IsQuad ? [faccia.A, faccia.B, faccia.C, faccia.D] : [faccia.A, faccia.B, faccia.C];
            return (int)Math.Round(Math.Clamp(vertici.Average(vertice => FrazioneScala(nastro.VertexColors[vertice], pieno)), 0.0, 1.0) * (NumeroColori - 1));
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
            pezzi.Add((ColoreScala(gruppo.Key / (double)(NumeroColori - 1), pieno), pezzo));
        }
        return pezzi;
    }

    /// <summary>Blu di cio che fa l'aria: portanza, risultanti e bande del carico.</summary>
    public static readonly Color ColoreAria = Color.FromArgb(46, 92, 140);

    /// <summary>Viola di cio che sente la struttura: flussi di taglio e sollecitazioni.</summary>
    public static readonly Color ColoreStruttura = Color.FromArgb(98, 76, 116);

    /// <summary>Quanto bianco c'e nel colore piu chiaro della scala.</summary>
    private const double Chiarezza = 0.6;

    /// <summary>
    /// Colore della scala: una tinta sola, chiara dove il valore e piccolo e piena dove e grande.
    /// </summary>
    /// <remarks>
    /// Input: frazione da 0 a 1, colore pieno. La tinta dice di che grandezza si tratta, il chiaro e lo scuro quanto vale. Niente arcobaleno:
    /// il rosso del massimo copriva la struttura e sembrava un allarme anche quando non lo era.
    /// </remarks>
    public static Color ColoreScala(double frazione, Color pieno)
    {
        double bianco = Chiarezza * (1.0 - Math.Clamp(frazione, 0.0, 1.0));
        int Misto(byte canale) => (int)Math.Round(canale + bianco * (255 - canale));
        return Color.FromArgb(Misto(pieno.R), Misto(pieno.G), Misto(pieno.B));
    }

    /// <summary>Frazione della scala a cui corrisponde un colore: l'inverso di <see cref="ColoreScala"/>.</summary>
    public static double FrazioneScala(Color colore, Color pieno)
    {
        double lontananza = 3.0 * 255.0 - pieno.R - pieno.G - pieno.B;
        double bianco = lontananza > 0.0 ? (colore.R + colore.G + colore.B - pieno.R - pieno.G - pieno.B) / lontananza : 0.0;
        return Math.Clamp(1.0 - bianco / Chiarezza, 0.0, 1.0);
    }

    #endregion
}
