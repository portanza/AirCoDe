namespace AirCoDe.Aeronautica.Geometria;

/// <summary>
/// Rappresenta un punto tridimensionale usato dai modelli geometrici aeronautici del dominio.
/// </summary>
/// <remarks>
/// Input: coordinate cartesiane X, Y e Z espresse nel sistema di riferimento del velivolo.
/// Output: valore immutabile che puo essere passato ai calcoli di ala, sezioni e trasformazioni senza dipendere da Rhino o Grasshopper.
/// </remarks>
public readonly record struct Punto3D(double X, double Y, double Z)
{
    /// <summary>
    /// Calcola la distanza euclidea tra questo punto e un altro punto tridimensionale.
    /// </summary>
    /// <remarks>
    /// Input: punto di confronto. Output: distanza scalare tra i due punti.
    /// </remarks>
    public double DistanzaDa(Punto3D altro)
    {
        double differenzaX = X - altro.X;
        double differenzaY = Y - altro.Y;
        double differenzaZ = Z - altro.Z;
        return Math.Sqrt(differenzaX * differenzaX + differenzaY * differenzaY + differenzaZ * differenzaZ);
    }

    /// <summary>Il vettore che va dall'altro punto a questo.</summary>
    public Vettore3D Meno(Punto3D altro) => new(X - altro.X, Y - altro.Y, Z - altro.Z);

    /// <summary>
    /// Trasla il punto lungo un vettore scalato.
    /// </summary>
    /// <remarks>
    /// Input: vettore di direzione e fattore moltiplicativo. Output: nuovo punto traslato.
    /// </remarks>
    public Punto3D Trasla(Vettore3D direzione, double scala)
    {
        return new Punto3D(
            X + scala * direzione.X,
            Y + scala * direzione.Y,
            Z + scala * direzione.Z);
    }
}
