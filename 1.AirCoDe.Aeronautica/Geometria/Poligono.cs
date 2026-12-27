namespace AirCoDe.Aeronautica.Geometria;

/// <summary>Misure sui poligoni piani.</summary>
internal static class Poligono
{
    /// <summary>
    /// Area con segno: positiva se i punti girano in verso antiorario.
    /// </summary>
    /// <remarks>
    /// Input: vertici in fila; il poligono si chiude da solo, e il primo punto ripetuto in fondo non cambia niente. Formula di Gauss:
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
}
