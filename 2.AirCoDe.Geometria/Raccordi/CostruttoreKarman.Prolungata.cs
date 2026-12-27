using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Raccordi;

/// <summary>
/// Giunzione di una portante la cui radice, in parte, non entra nel corpo.
/// </summary>
/// <remarks>
/// Succede con una deriva piu larga della fusoliera, o con la radice sospesa sopra un dorso che scende. L'intersezione gira allora attorno alla
/// base della portante, e il raccordo ne copia gli spigoli: fa un'onda.
/// Qui la portante si prolunga verso il corpo lungo le sue generatrici, come se la radice fosse piu lunga. Dove la generatrice entra nel corpo
/// c'e la giunzione; dove gli passa di fianco la profondita e libera, perche il raccordo scende comunque sul fianco. Li la giunzione farebbe
/// una valle, fino al punto piu largo del corpo e ritorno: si riempie al livello del suo lato piu basso. Poi la profondita si liscia lungo il
/// profilo, con i due bordi fermi e senza entrare nel corpo.
/// </remarks>
public static partial class CostruttoreKarman
{
    #region Misure

    /// <summary>Lunghezza su cui si liscia la profondita della giunzione, in corde: le onde piu corte spariscono.</summary>
    private const double LunghezzaLisciatura = 0.12;

    /// <summary>Quante volte si ripete la lisciatura per restare fuori dal corpo.</summary>
    private const int GiriLisciatura = 8;

    /// <summary>Quanto una generatrice puo passare di fianco al corpo, in corde: oltre, la portante non e larga, e fuori posto.</summary>
    private const double PassaggioMassimo = 0.10;

    /// <summary>Punti di ogni generatrice in cui si cerca il piu vicino al corpo.</summary>
    private const int PuntiGeneratrice = 60;

    #endregion

    #region Giunzione lungo le generatrici

    /// <summary>
    /// La giunzione della portante prolungata, sui punti del corpo; null se una generatrice non trova il corpo.
    /// </summary>
    /// <remarks>
    /// Input: corpo; profilo della portante dove comincia il raccordo e il suo vicino piu in fuori, che danno le generatrici; verso dell'apertura.
    /// Output: un punto per ogni punto del profilo, con le stesse frazioni d'arco.
    /// </remarks>
    private static Profilo? Prolungata(Brep corpo, Profilo ala, Profilo alaEsterna, Vector3d apertura)
    {
        int stazioni = ala.Punti.Length;
        BoundingBox ingombro = corpo.GetBoundingBox(true);
        double portata = ingombro.Diagonal.Length;

        #region Profondita di ogni generatrice

        Vector3d[] versi = new Vector3d[stazioni];
        double[] profondita = new double[stazioni], arco = new double[stazioni];
        for (int i = 0; i < stazioni; i++)
        {
            versi[i] = ala.Punti[i] - alaEsterna.Punti[i];
            /* Le profondita si contano lungo l'apertura: con la freccia le generatrici hanno pendenze diverse. */
            double pendenza = -versi[i] * apertura;
            if (pendenza < 1e-9) return null;
            versi[i] /= pendenza;
            if (i > 0) arco[i] = arco[i - 1] + ala.Punti[i].DistanceTo(ala.Punti[i - 1]);

            LineCurve generatrice = new(ala.Punti[i], ala.Punti[i] + versi[i] * portata);
            if (Intersection.CurveBrep(generatrice, corpo, 0.1 * Tolleranza, out _, out Point3d[] incontri) && incontri.Length > 0)
                profondita[i] = incontri.Min(punto => (ala.Punti[i] - punto) * apertura);
            else if (PiuVicina(corpo, ala.Punti[i], versi[i], portata) is var (vicina, distanza) && distanza < PassaggioMassimo * ala.Corda)
                profondita[i] = vicina;
            else
                return null;
        }

        #endregion

        #region Valli riempite, profondita lisciata

        double[] limite = [.. Riempita(profondita[..(StazioniPerRamo + 1)]), .. Riempita(profondita[StazioniPerRamo..]).Skip(1)];
        double[] voluta = [.. limite], lisce = limite;
        for (int giro = 0; giro < GiriLisciatura; giro++)
        {
            if (Lisciata(arco, voluta, LunghezzaLisciatura * ala.Corda) is not { } provata) return null;
            lisce = provata;
            /* Piu giu del limite si entra nel corpo: li si chiede di stare piu su. */
            for (int i = 1; i < stazioni - 1; i++)
                voluta[i] -= Math.Max(0.0, lisce[i] - limite[i]);
        }

        #endregion

        Point3d[] punti = [.. Enumerable.Range(0, stazioni).Select(i => corpo.ClosestPoint(ala.Punti[i] + versi[i] * lisce[i]))];
        Vector3d[] tangenti = [.. Enumerable.Range(0, stazioni).Select(i => punti[Math.Min(i + 1, stazioni - 1)] - punti[Math.Max(i - 1, 0)])];
        foreach (ref Vector3d tangente in tangenti.AsSpan())
            if (!tangente.Unitize()) return null;

        Point3d uscita = 0.5 * (punti[0] + punti[^1]);
        return new Profilo(punti, tangenti, ala.Frazioni, punti[StazioniPerRamo].DistanceTo(uscita), punti[0].DistanceTo(punti[^1]));
    }

    /// <summary>Dove una generatrice che non incontra il corpo gli passa piu vicina: profondita e distanza.</summary>
    private static (double Profondita, double Distanza) PiuVicina(Brep corpo, Point3d origine, Vector3d verso, double portata)
    {
        double Distanza(double t) => (origine + verso * t) is var punto ? punto.DistanceTo(corpo.ClosestPoint(punto)) : 0.0;

        double passo = portata / PuntiGeneratrice;
        double centro = passo * Enumerable.Range(0, PuntiGeneratrice + 1).MinBy(i => Distanza(i * passo));
        double inizio = Math.Max(0.0, centro - passo), fine = centro + passo;
        while (fine - inizio > Tolleranza)
        {
            double terzo = (fine - inizio) / 3.0;
            if (Distanza(inizio + terzo) < Distanza(fine - terzo)) fine -= terzo;
            else inizio += terzo;
        }
        return (0.5 * (inizio + fine), Distanza(0.5 * (inizio + fine)));
    }

    /// <summary>Le profondita di un ramo senza valli: nessuna e maggiore della minima dal suo lato, fra i due, dove la minima e maggiore.</summary>
    private static double[] Riempita(double[] profondita) => [.. profondita.Select((valore, i) =>
        Math.Min(valore, Math.Max(profondita[..(i + 1)].Min(), profondita[i..].Min())))];

    /// <summary>
    /// Valori lisciati lungo un arco, con gli estremi fermi; null se il sistema e singolare.
    /// </summary>
    /// <remarks>
    /// Minimo di: somma di peso (y - valore)^2 + lunghezza^4 per l'integrale della derivata seconda al quadrato. Un'onda piu corta di circa sei
    /// lunghezze si smorza, una piu lunga resta.
    /// </remarks>
    private static double[]? Lisciata(double[] arco, double[] valori, double lunghezza)
    {
        int numero = valori.Length;
        double[,] matrice = new double[numero, numero], noti = new double[numero, 1];
        for (int i = 0; i < numero; i++)
        {
            double peso = 0.5 * (arco[Math.Min(i + 1, numero - 1)] - arco[Math.Max(i - 1, 0)]);
            matrice[i, i] = peso;
            noti[i, 0] = peso * valori[i];
        }
        double rigidezza = Math.Pow(lunghezza, 4.0);
        for (int i = 1; i < numero - 1; i++)
        {
            double prima = arco[i] - arco[i - 1], dopo = arco[i + 1] - arco[i], mezzo = 0.5 * (prima + dopo);
            double[] derivata = [1.0 / (prima * mezzo), -(1.0 / prima + 1.0 / dopo) / mezzo, 1.0 / (dopo * mezzo)];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    matrice[i - 1 + r, i - 1 + c] += rigidezza * mezzo * derivata[r] * derivata[c];
        }
        foreach (int estremo in new[] { 0, numero - 1 })
        {
            for (int c = 0; c < numero; c++) matrice[estremo, c] = c == estremo ? 1.0 : 0.0;
            noti[estremo, 0] = valori[estremo];
        }
        return SuperficieInterpolata.Risolvi(matrice, noti) ? [.. Enumerable.Range(0, numero).Select(i => noti[i, 0])] : null;
    }

    #endregion
}
