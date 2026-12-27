namespace AirCoDe.Aeronautica.Geometria;

/// <summary>
/// Rappresenta un vettore tridimensionale per direzioni, assi e operazioni geometriche aeronautiche.
/// </summary>
/// <remarks>
/// Input: componenti cartesiane X, Y e Z. Output: valore immutabile normalizzabile, scalabile e ruotabile senza dipendenze CAD.
/// </remarks>
public readonly record struct Vettore3D(double X, double Y, double Z)
{
    #region Versori degli assi di riferimento

    /// <summary>
    /// Versore dell'asse longitudinale positivo del velivolo.
    /// </summary>
    public static Vettore3D AsseX => new(1.0, 0.0, 0.0);

    /// <summary>
    /// Versore dell'asse verticale positivo.
    /// </summary>
    public static Vettore3D AsseZ => new(0.0, 0.0, 1.0);

    #endregion

    #region Modulo, versore e rotazione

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
    /// Formula: v cos(angolo) + (k x v) sin(angolo) + k (k . v) (1 - cos(angolo)), con k versore dell'asse.
    /// </remarks>
    public Vettore3D RuotaAttorno(Vettore3D asse, double angoloRadianti)
    {
        Vettore3D versore = asse.Normalizza();
        double coseno = Math.Cos(angoloRadianti);
        double seno = Math.Sin(angoloRadianti);
        double prodottoScalare = X * versore.X + Y * versore.Y + Z * versore.Z;

        return new Vettore3D(
            X * coseno + (versore.Y * Z - versore.Z * Y) * seno + versore.X * prodottoScalare * (1.0 - coseno),
            Y * coseno + (versore.Z * X - versore.X * Z) * seno + versore.Y * prodottoScalare * (1.0 - coseno),
            Z * coseno + (versore.X * Y - versore.Y * X) * seno + versore.Z * prodottoScalare * (1.0 - coseno));
    }

    #endregion

    #region Somma, differenza e prodotti fra vettori

    /// <summary>Somma componente per componente.</summary>
    public static Vettore3D operator +(Vettore3D primo, Vettore3D secondo) => new(primo.X + secondo.X, primo.Y + secondo.Y, primo.Z + secondo.Z);

    /// <summary>Differenza componente per componente.</summary>
    public static Vettore3D operator -(Vettore3D primo, Vettore3D secondo) => new(primo.X - secondo.X, primo.Y - secondo.Y, primo.Z - secondo.Z);

    /// <summary>Prodotto per uno scalare.</summary>
    public static Vettore3D operator *(Vettore3D vettore, double scalare) => new(vettore.X * scalare, vettore.Y * scalare, vettore.Z * scalare);

    /// <summary>Prodotto scalare.</summary>
    public double Scalare(Vettore3D altro) => X * altro.X + Y * altro.Y + Z * altro.Z;

    /// <summary>
    /// Prodotto vettoriale this x altro (regola della mano destra).
    /// </summary>
    /// <remarks>
    /// Input: secondo vettore. Output: vettore perpendicolare a entrambi, di modulo |this| |altro| sin(angolo).
    /// Serve per esempio per la velocita di un punto di un corpo rigido che ruota: omega x r.
    /// </remarks>
    public Vettore3D Vettoriale(Vettore3D altro) => new(
        Y * altro.Z - Z * altro.Y,
        Z * altro.X - X * altro.Z,
        X * altro.Y - Y * altro.X);

    #endregion
}
