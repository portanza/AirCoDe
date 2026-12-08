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

        Curve distribuzione = new PolylineCurve(punte);
        Curve? ellittica = punteEllittiche.Count > 1 ? new PolylineCurve(punteEllittiche) : null;
        Mesh nastro = Nastro(vettori, caricoNormalizzato);

        return new DisegnoCaricoApertura(vettori, distribuzione, nastro, ellittica, caricoNormalizzato);
    }

    #region Nastro colorato

    /// <summary>
    /// Mesh a nastro fra le basi e le punte dei vettori, con un colore per vertice.
    /// </summary>
    /// <remarks>
    /// Input: vettori ordinati in apertura, carico di ciascuno.
    /// Output: mesh di quadrilateri, uno fra ogni coppia di vettori consecutivi. Base e punta
    /// di un vettore hanno lo stesso colore: il colore dice il carico della striscia, l'altezza
    /// lo ripete. Scala dei colori lineare fra il carico minimo e il massimo.
    /// </remarks>
    private static Mesh Nastro(IReadOnlyList<Line> vettori, IReadOnlyList<double> carichi)
    {
        Mesh nastro = new();
        if (vettori.Count < 2)
            return nastro;

        double minimo = carichi.Min();
        double intervallo = carichi.Max() - minimo;

        for (int i = 0; i < vettori.Count; i++)
        {
            double frazione = intervallo > 0.0 ? (carichi[i] - minimo) / intervallo : 0.5;
            Color colore = ColoreScala(frazione);

            nastro.Vertices.Add(vettori[i].From);
            nastro.Vertices.Add(vettori[i].To);
            nastro.VertexColors.Add(colore);
            nastro.VertexColors.Add(colore);
        }

        /* Vertici 2i = base, 2i+1 = punta della striscia i. */
        for (int i = 0; i < vettori.Count - 1; i++)
            nastro.Faces.AddFace(2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1);

        nastro.Normals.ComputeNormals();
        return nastro;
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
