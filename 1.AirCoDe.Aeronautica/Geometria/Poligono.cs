namespace AirCoDe.Aeronautica.Geometria;

/// <summary>Misure sui poligoni piani e spezzate con meno punti.</summary>
internal static class Poligono
{
    #region Area

    /// <summary>
    /// Area con segno: positiva se i punti girano in verso antiorario.
    /// </summary>
    /// <remarks>
    /// Input: vertici in fila; il poligono si chiude da solo e il primo punto ripetuto in fondo non cambia niente. Formula di Gauss:
    /// A = somma(x_i y_i+1 - x_i+1 y_i) / 2.
    /// </remarks>
    internal static double AreaConSegno(IReadOnlyList<Punto2D> vertici)
    {
        double somma = 0.0;
        for (int i = 0; i < vertici.Count; i++)
        {
            (Punto2D uno, Punto2D due) = (vertici[i], vertici[(i + 1) % vertici.Count]);
            somma += uno.X * due.Y - due.X * uno.Y;
        }
        return 0.5 * somma;
    }

    #endregion

    #region Spezzate con meno punti

    /// <summary>La spezzata senza i punti che distano dalla corda meno dello scarto; gli estremi restano. Servono almeno due punti.</summary>
    internal static List<Punto2D> Semplice(IReadOnlyList<Punto2D> spezzata, double scarto)
    {
        bool[] tenuto = new bool[spezzata.Count];
        tenuto[0] = tenuto[^1] = true;
        Stack<(int Da, int A)> tratti = new([(0, spezzata.Count - 1)]);
        while (tratti.TryPop(out (int Da, int A) tratto))
        {
            (Punto2D inizio, Punto2D fine) = (spezzata[tratto.Da], spezzata[tratto.A]);
            double lungo = inizio.DistanzaDa(fine), massimo = scarto;
            int lontano = -1;
            for (int i = tratto.Da + 1; i < tratto.A; i++)
            {
                double distanza = lungo > 0.0 ? Math.Abs((fine.X - inizio.X) * (spezzata[i].Y - inizio.Y) - (fine.Y - inizio.Y) * (spezzata[i].X - inizio.X)) / lungo : inizio.DistanzaDa(spezzata[i]);
                if (distanza > massimo) (massimo, lontano) = (distanza, i);
            }
            if (lontano < 0) continue;
            tenuto[lontano] = true;
            tratti.Push((tratto.Da, lontano));
            tratti.Push((lontano, tratto.A));
        }
        return [.. spezzata.Where((_, i) => tenuto[i])];
    }

    #endregion
}
