namespace AirCoDe.Aeronautica.Geometria;

/// <summary>
/// Rappresenta un vettore tridimensionale per direzioni, assi e operazioni geometriche aeronautiche.
/// </summary>
/// <remarks>
/// Input: componenti cartesiane X, Y e Z. Output: valore immutabile normalizzabile, scalabile e ruotabile senza dipendenze CAD.
/// </remarks>
public readonly record struct Vettore3D(double X, double Y, double Z)
{
    /// <summary>
    /// Versore dell'asse longitudinale positivo del velivolo.
    /// </summary>
    public static Vettore3D AsseX => new(1.0, 0.0, 0.0);

    /// <summary>
    /// Versore dell'asse verticale positivo.
    /// </summary>
    public static Vettore3D AsseZ => new(0.0, 0.0, 1.0);

    /// <summary>
    /// Calcola il modulo del vettore.
    /// </summary>
    /// <remarks>
    /// Input: componenti del vettore corrente. Output: lunghezza euclidea.
    /// </remarks>
    public double Modulo => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>
    /// Restituisce il vettore normalizzato.
    /// </summary>
    /// <remarks>
    /// Input: vettore corrente. Output: vettore unitario con la stessa direzione.
    /// </remarks>
    public Vettore3D Normalizza()
    {
        double modulo = Modulo;
        if (modulo <= CostantiNumeriche.TolleranzaGeometrica)
            throw new InvalidOperationException("Impossibile normalizzare un vettore nullo.");

        return new Vettore3D(X / modulo, Y / modulo, Z / modulo);
    }

    /// <summary>
    /// Ruota il vettore attorno a un asse usando la formula di Rodrigues.
    /// </summary>
    /// <remarks>
    /// Input: angolo in radianti e asse di rotazione. Output: vettore ruotato attorno all'asse normalizzato.
    /// </remarks>
    public Vettore3D RuotaAttorno(Vettore3D asse, double angoloRadianti)
    {
        Vettore3D k = asse.Normalizza();
        double coseno = Math.Cos(angoloRadianti);
        double seno = Math.Sin(angoloRadianti);
        double prodottoScalare = X * k.X + Y * k.Y + Z * k.Z;

        return new Vettore3D(
            X * coseno + (k.Y * Z - k.Z * Y) * seno + k.X * prodottoScalare * (1.0 - coseno),
            Y * coseno + (k.Z * X - k.X * Z) * seno + k.Y * prodottoScalare * (1.0 - coseno),
            Z * coseno + (k.X * Y - k.Y * X) * seno + k.Z * prodottoScalare * (1.0 - coseno));
    }
}
