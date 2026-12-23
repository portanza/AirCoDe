
namespace AirCoDe.Aeronautica.Geometria;

/// <summary>
/// Rappresenta un punto bidimensionale indipendente da RhinoCommon e Grasshopper.
/// </summary>
/// <param name="X">Coordinata lungo l'asse orizzontale del sistema locale.</param>
/// <param name="Y">Coordinata lungo l'asse verticale del sistema locale.</param>
/// <remarks>
/// Input: coordinate numeriche X e Y. Output: valore immutabile usato dagli algoritmi del nucleo aeronautico.
/// </remarks>
public readonly record struct Punto2D(double X, double Y)
{
    /// <summary>
    /// Calcola la distanza euclidea da un altro punto.
    /// </summary>
    public double DistanzaDa(Punto2D altro)
    {
        double differenzaX = X - altro.X;
        double differenzaY = Y - altro.Y;
        return Math.Sqrt(differenzaX * differenzaX + differenzaY * differenzaY);
    }
}
