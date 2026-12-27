using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della sella: lo stabilizzatore ci sta con il suo gioco, e si sfila verso coda.
/// </summary>
internal static class ProveSella
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Sella dello stabilizzatore");
        const double Corda = 0.70, Cerniera = 0.45, Fine = 1.2;
        double Mezzo(double x) => 0.6 * Corda * (0.2969 * Math.Sqrt(x) - 0.126 * x - 0.3516 * x * x + 0.2843 * x * x * x - 0.1036 * x * x * x * x);

        /* Profilo simmetrico al 12%, con la parte dietro la cerniera girata in piu posizioni. */
        List<Punto2D> punti = [];
        foreach (double gradi in Enumerable.Range(-25, 51))
            for (int i = 0; i <= 1400; i++)
                foreach (double lato in new[] { 1.0, -1.0 })
                {
                    double x = Corda * i / 1400.0, y = lato * Mezzo(i / 1400.0);
                    if (x <= Cerniera) { punti.Add(new(x, y)); continue; }
                    (double seno, double coseno) = Math.SinCos(gradi * Math.PI / 180.0);
                    punti.Add(new(Cerniera + (x - Cerniera) * coseno - y * seno, (x - Cerniera) * seno + y * coseno));
                }

        foreach (double gioco in new[] { 0.001, 0.003, 0.02 })
        {
            IReadOnlyList<Punto2D> vano = SagomaSella.Calcola(punti, gioco, Fine) ?? [];
            double minimo = vano.Count == 0 ? double.NaN : punti.Min(punto => Enumerable.Range(0, vano.Count).Min(i => Distanza(punto, vano[i], vano[(i + 1) % vano.Count])));
            esito.Verifica($"gioco {gioco * 1000.0:0} mm: rispettato ovunque, con pochi punti", minimo >= gioco && minimo < gioco + 0.0006 && vano.Count is > 6 and < 80, $"minimo {minimo * 1000.0:0.00} mm, {vano.Count} punti");

            bool fuori = false;
            foreach (double passo in new[] { 0.0, 0.05, 0.2, 0.4 })
                fuori |= punti.Any(punto => punto.X + passo < Fine && !(SagomaSella.A(vano, punto.X + passo) is { } quote && punto.Y > quote.Fondo && punto.Y < quote.Tetto));
            esito.Verifica($"gioco {gioco * 1000.0:0} mm: sfilandosi verso coda non tocca", !fuori, "");
        }

        IReadOnlyList<Punto2D> uno = SagomaSella.Calcola([new(0.0, 0.0)], 0.01, 0.5) ?? [];
        esito.Verifica("un punto solo: un corridoio largo due volte il gioco", SagomaSella.A(uno, 0.3) is { } corridoio && Math.Abs(corridoio.Tetto - corridoio.Fondo - 0.0202) < 0.0003, $"{uno.Count} punti");
        esito.Verifica("senza punti, o con la fine davanti a loro, niente vano", SagomaSella.Calcola([], 0.003, 1.0) is null && SagomaSella.Calcola(punti, 0.003, 0.5) is null, "");
    }

    /// <summary>Distanza di un punto da un segmento.</summary>
    private static double Distanza(Punto2D punto, Punto2D a, Punto2D b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, quadrato = dx * dx + dy * dy;
        double t = quadrato > 0.0 ? Math.Clamp(((punto.X - a.X) * dx + (punto.Y - a.Y) * dy) / quadrato, 0.0, 1.0) : 0.0;
        return punto.DistanzaDa(new Punto2D(a.X + t * dx, a.Y + t * dy));
    }
}
