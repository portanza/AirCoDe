using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// La sagoma, vista di lato, del vano in cui si infila uno stabilizzatore: la sella.
/// </summary>
/// <remarks>
/// Input: punti dello stabilizzatore visti di lato, con l'equilibratore in tutte le sue posizioni, a non piu di mezzo gioco l'uno dall'altro: X verso coda, Y in alto; gioco e fine del vano; metri.
/// Output: il contorno del vano, che verso coda si allarga soltanto: cosi lo stabilizzatore si infila e si sfila da dietro.
/// </remarks>
public static class SagomaSella
{
    #region Misure della sagoma

    /// <summary>Distanza fra due stazioni in cui si misurano tetto e fondo [m].</summary>
    private const double Passo = 2e-4;

    /// <summary>Il gioco piu piccolo [m]: con meno il pezzo non si infila.</summary>
    public const double GiocoMinimo = 1e-3;

    /// <summary>Quanto si possono allontanare i punti tolti dal contorno [m]. Si aggiunge al gioco, che cosi resta almeno quello voluto.</summary>
    private const double Scarto = 1e-4;

    #endregion

    #region Contorno del vano

    /// <summary>Il contorno del vano; null se non ci sono punti o se il vano finisce prima di loro.</summary>
    /// <remarks>Output: poligono aperto (il primo punto non si ripete): il fondo dal naso alla fine, poi il tetto dalla fine al naso.</remarks>
    public static IReadOnlyList<Punto2D>? Calcola(IReadOnlyList<Punto2D> punti, double gioco, double fine)
    {
        if (punti.Count == 0 || !(gioco >= GiocoMinimo)) return null;

        double raggio = gioco + Scarto, inizio = punti.Min(punto => punto.X) - raggio - Passo;
        if (punti.Max(punto => punto.X) + raggio >= fine) return null;

        /* Attorno a ogni punto un cerchio: a ogni stazione la quota piu alta e la piu bassa di tutti. */
        int stazioni = (int)Math.Ceiling((punti.Max(punto => punto.X) + raggio - inizio) / Passo) + 1;
        double[] alte = new double[stazioni], basse = new double[stazioni];
        Array.Fill(alte, double.NegativeInfinity);
        Array.Fill(basse, double.PositiveInfinity);
        foreach (Punto2D punto in punti)
            for (int i = Math.Max(0, (int)Math.Ceiling((punto.X - raggio - inizio) / Passo)), ultima = Math.Min(stazioni - 1, (int)Math.Floor((punto.X + raggio - inizio) / Passo)); i <= ultima; i++)
            {
                double lontano = inizio + i * Passo - punto.X, mezza = Math.Sqrt(Math.Max(0.0, raggio * raggio - lontano * lontano));
                (alte[i], basse[i]) = (Math.Max(alte[i], punto.Y + mezza), Math.Min(basse[i], punto.Y - mezza));
            }

        /* Verso coda il tetto non scende e il fondo non risale. Ogni quota si mette una stazione piu avanti: fra due stazioni il contorno sta sempre fuori dai cerchi. */
        Punto2D naso = punti.MinBy(punto => punto.X);
        List<Punto2D> tetto = [new(inizio - Passo, naso.Y)], fondo = [new(inizio - Passo, naso.Y)];
        for (int i = 0; i < stazioni; i++)
        {
            double x = inizio + (i - 1) * Passo;
            if (alte[i] > tetto[^1].Y) { if (x > tetto[^1].X + Passo) tetto.Add(new(x - Passo, tetto[^1].Y)); tetto.Add(new(x, alte[i])); }
            if (basse[i] < fondo[^1].Y) { if (x > fondo[^1].X + Passo) fondo.Add(new(x - Passo, fondo[^1].Y)); fondo.Add(new(x, basse[i])); }
        }
        tetto.Add(new Punto2D(fine, tetto[^1].Y));
        fondo.Add(new Punto2D(fine, fondo[^1].Y));

        return [.. Poligono.Semplice(fondo, Scarto), .. Poligono.Semplice(tetto, Scarto).Skip(1).Reverse()];
    }

    #endregion

    #region Quota del fondo

    /// <summary>Quota di fondo e tetto del vano a una distanza; null fuori dal vano.</summary>
    public static (double Fondo, double Tetto)? A(IReadOnlyList<Punto2D> contorno, double x)
    {
        List<double> quote = [];
        for (int i = 0; i < contorno.Count; i++)
        {
            (Punto2D a, Punto2D b) = (contorno[i], contorno[(i + 1) % contorno.Count]);
            if (a.X == b.X || x < Math.Min(a.X, b.X) || x > Math.Max(a.X, b.X)) continue;
            quote.Add(a.Y + (x - a.X) / (b.X - a.X) * (b.Y - a.Y));
        }
        return quote.Count == 0 ? null : (quote.Min(), quote.Max());
    }

    #endregion
}
