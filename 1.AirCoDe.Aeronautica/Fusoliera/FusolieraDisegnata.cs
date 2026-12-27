using System.Globalization;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>
/// Una fusoliera disegnata per sezioni su piani verticali, dal naso alla coda.
/// </summary>
/// <remarks>
/// Input: sezioni a stazioni crescenti. Output: valore immutabile; ogni modifica da una fusoliera nuova e valida.
/// Serve al componente Fuselage Sections, che la mostra sul canvas e la fa modificare trascinando i punti.
/// </remarks>
public sealed record FusolieraDisegnata(IReadOnlyList<SezioneDisegnata> Sezioni)
{
    #region Limiti e fusoliera di partenza

    /// <summary>Sotto le tre sezioni non c'e una forma da raccordare; sopra le quaranta e un disegno, non un progetto.</summary>
    public const int SezioniMinime = 3, SezioniMassime = 40;

    /// <summary>Distanza minima fra due sezioni [m]: piu vicine la superficie si increspa.</summary>
    public const double PassoMinimo = 0.02;

    /// <summary>Fusoliera di un componente nuovo: l'aliante biposto MDM-01, dieci sezioni, da cambiare a piacere.</summary>
    public static FusolieraDisegnata Predefinita { get; } = new(
    [
        new(0.1900, -0.1428, new(0.0192, -0.1508), new(0.0272, -0.1699), new(0.0192, -0.1890), -0.1969),
        new(0.3730, -0.0508, new(0.0783, -0.0879), new(0.1106, -0.1754), new(0.0773, -0.2466), -0.2763),
        new(0.7660, 0.0700, new(0.1588, -0.0008), new(0.2221, -0.1752), new(0.1567, -0.3181), -0.3760),
        new(1.3280, 0.2750, new(0.2149, 0.1661), new(0.2986, -0.1145), new(0.2147, -0.3585), -0.4523),
        new(2.1140, 0.4500, new(0.2455, 0.3177), new(0.3310, -0.0344), new(0.2456, -0.3696), -0.4777),
        new(2.8990, 0.4680, new(0.2277, 0.3433), new(0.2992, -0.0214), new(0.2272, -0.3484), -0.4426),
        new(3.7490, 0.3850, new(0.1698, 0.2874), new(0.2159, -0.0372), new(0.1700, -0.3148), -0.3816),
        new(5.1890, 0.2577, new(0.1010, 0.1795), new(0.1316, -0.0604), new(0.0988, -0.2586), -0.3174),
        new(6.5620, 0.0714, new(0.0528, 0.0309), new(0.0699, -0.0903), new(0.0516, -0.1997), -0.2368),
        new(7.2170, -0.0873, new(0.0155, -0.0962), new(0.0220, -0.1175), new(0.0156, -0.1387), -0.1474),
    ]);

    /// <summary>true se le sezioni bastano, sono valide e in ordine dal naso alla coda.</summary>
    public bool Valida => Sezioni.Count is >= SezioniMinime and <= SezioniMassime && Sezioni.All(sezione => sezione.Valida)
        && Enumerable.Range(1, Sezioni.Count - 1).All(i => Sezioni[i].Stazione > Sezioni[i - 1].Stazione);

    #endregion

    #region Modifiche

    /// <summary>Cambia una sezione sola.</summary>
    private FusolieraDisegnata Con(int indice, SezioneDisegnata nuova) => new([.. Sezioni.Select((sezione, i) => i == indice ? nuova : sezione)]);

    /// <summary>Porta un punto di una sezione in una posizione nuova: vedi <see cref="SezioneDisegnata.Con"/>.</summary>
    public FusolieraDisegnata Con(int indice, PuntoSezione punto, Punto2D dove) => Con(indice, Sezioni[indice].Con(punto, dove));

    /// <summary>Sposta una sezione lungo la fusoliera; si ferma prima di toccare le vicine.</summary>
    public FusolieraDisegnata Sposta(int indice, double stazione)
    {
        double minima = indice == 0 ? double.NegativeInfinity : Sezioni[indice - 1].Stazione + PassoMinimo;
        double massima = indice == Sezioni.Count - 1 ? double.PositiveInfinity : Sezioni[indice + 1].Stazione - PassoMinimo;
        return minima > massima ? this : Con(indice, Sezioni[indice] with { Stazione = Math.Clamp(stazione, minima, massima) });
    }

    /// <summary>
    /// Aggiunge una sezione a meta strada fra quella data e la successiva (o la precedente, se e l'ultima), di forma intermedia.
    /// </summary>
    /// <remarks>Output: fusoliera e indice della sezione nuova; la stessa fusoliera se non c'e posto.</remarks>
    public (FusolieraDisegnata Fusoliera, int Indice) Aggiungi(int indice)
    {
        int prima = Math.Min(indice, Sezioni.Count - 2);
        if (Sezioni.Count >= SezioniMassime || Sezioni[prima + 1].Stazione - Sezioni[prima].Stazione < 2.0 * PassoMinimo)
            return (this, indice);
        SezioneDisegnata nuova = SezioneDisegnata.Fra(Sezioni[prima], Sezioni[prima + 1], 0.5);
        return (new([.. Sezioni.Take(prima + 1), nuova, .. Sezioni.Skip(prima + 1)]), prima + 1);
    }

    /// <summary>Toglie una sezione; la stessa fusoliera se ne resterebbero troppo poche.</summary>
    public FusolieraDisegnata Togli(int indice) => Sezioni.Count <= SezioniMinime ? this : new([.. Sezioni.Where((_, i) => i != indice)]);

    /// <summary>
    /// Rimette le sezioni alle distanze date, a partire dalla prima, che resta ferma. Le forme non cambiano.
    /// </summary>
    /// <remarks>Input: passi [m]; se sono meno degli intervalli vale l'ultimo, quindi uno solo = tutti uguali. Vuoto = nessuna modifica.</remarks>
    public FusolieraDisegnata ConPassi(IReadOnlyList<double> passi)
    {
        if (passi.Count == 0) return this;
        double stazione = Sezioni[0].Stazione;
        return new([.. Sezioni.Select((sezione, i) => sezione with { Stazione = i == 0 ? stazione : stazione += passi[Math.Min(i, passi.Count) - 1] })]);
    }

    #endregion

    #region Linea fra le sezioni, per disegnarla

    /// <summary>
    /// Una linea liscia per un punto di ogni sezione, dal naso alla coda: spline cubica naturale.
    /// </summary>
    /// <remarks>
    /// Input: quale valore leggere da ogni sezione [m], punti per tratto. Output: (stazione, valore). Serve alle viste sul canvas
    /// mentre si trascina: la superficie vera la fa il loft, che fra le sezioni puo scostarsi di poco.
    /// </remarks>
    public IReadOnlyList<Punto2D> Linea(Func<SezioneDisegnata, double> valore, int puntiPerTratto = 10)
    {
        double[] x = [.. Sezioni.Select(sezione => sezione.Stazione)], y = [.. Sezioni.Select(valore)];
        int ultimo = x.Length - 1;
        double[] curvatura = new double[x.Length], sopra = new double[x.Length];
        for (int i = 1; i < ultimo; i++)
        {
            double prima = x[i] - x[i - 1], dopo = x[i + 1] - x[i], perno = 2.0 * (prima + dopo) - prima * sopra[i - 1];
            sopra[i] = dopo / perno;
            curvatura[i] = (6.0 * ((y[i + 1] - y[i]) / dopo - (y[i] - y[i - 1]) / prima) - prima * curvatura[i - 1]) / perno;
        }
        for (int i = ultimo - 1; i > 0; i--)
            curvatura[i] -= sopra[i] * curvatura[i + 1];

        List<Punto2D> linea = [];
        for (int i = 0; i < ultimo; i++)
            for (int k = 0; k < puntiPerTratto; k++)
            {
                double b = (double)k / puntiPerTratto, a = 1.0 - b, passo = x[i + 1] - x[i];
                linea.Add(new Punto2D(x[i] + b * passo, a * y[i] + b * y[i + 1] + ((a * a * a - a) * curvatura[i] + (b * b * b - b) * curvatura[i + 1]) * passo * passo / 6.0));
            }
        linea.Add(new Punto2D(x[ultimo], y[ultimo]));
        return linea;
    }

    #endregion

    #region Testo da salvare nel file

    /// <summary>Una riga per sezione: stazione, poi larghezza e quota dei cinque punti [m].</summary>
    public string Testo() => string.Join("\n", Sezioni.Select(sezione => string.Join(" ",
        sezione.Punti.SelectMany(punto => new[] { punto.X, punto.Y }).Prepend(sezione.Stazione).Select(numero => numero.ToString("0.######", CultureInfo.InvariantCulture)))));

    /// <summary>Legge cio che scrive <see cref="Testo"/>; null se il testo non e una fusoliera valida.</summary>
    public static FusolieraDisegnata? DaTesto(string? testo)
    {
        List<SezioneDisegnata> sezioni = [];
        foreach (string riga in (testo ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            List<double> numeri = [];
            foreach (string parola in riga.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (double.TryParse(parola, NumberStyles.Float, CultureInfo.InvariantCulture, out double numero))
                    numeri.Add(numero);
            if (numeri.Count != 1 + 2 * SezioneDisegnata.NumeroPunti) return null;
            sezioni.Add(new SezioneDisegnata(numeri[0], [.. Enumerable.Range(0, SezioneDisegnata.NumeroPunti).Select(i => new Punto2D(numeri[1 + 2 * i], numeri[2 + 2 * i]))]));
        }
        FusolieraDisegnata fusoliera = new(sezioni);
        return fusoliera.Valida ? fusoliera : null;
    }

    #endregion
}
