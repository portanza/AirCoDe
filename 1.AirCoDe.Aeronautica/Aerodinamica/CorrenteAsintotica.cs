namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Corrente asintotica (freestream) con le stesse grandezze di VSPAERO: Vinf e Rho.
/// </summary>
/// <remarks>
/// Input: velocita della corrente Vinf [m/s] e densita Rho [kg/m^3], in SI.
/// Output: pressione dinamica q = 1/2 Rho Vinf^2 [Pa] e numero di Mach.
/// VSPAERO usa gli stessi nomi (Vinf, Rho, Mach) nel file .vspaero; gli angoli AoA e Beta
/// restano nella terna vento. Il Mach usa la velocita del suono ISA al livello del mare,
/// perche qui non si da la temperatura: e una stima, adatta ai velivoli lenti.
/// </remarks>
public sealed record CorrenteAsintotica(double Vinf, double Rho)
{
    /// <summary>Densita ISA al livello del mare [kg/m^3], usata quando Rho non e dato.</summary>
    public const double RhoLivelloMare = 1.225;

    /// <summary>Velocita del suono ISA al livello del mare [m/s].</summary>
    public const double VelocitaSuonoLivelloMare = 340.294;

    /// <summary>Pressione dinamica q = 1/2 Rho Vinf^2 [Pa].</summary>
    public double PressioneDinamica => 0.5 * Rho * Vinf * Vinf;

    /// <summary>Numero di Mach con la velocita del suono ISA al livello del mare.</summary>
    public double Mach => Vinf / VelocitaSuonoLivelloMare;
}
