namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Corrente asintotica (freestream) con le stesse grandezze di VSPAERO, Vinf e Rho, piu la
/// velocita del suono e la viscosita dell'aria che servono per Mach e Reynolds.
/// </summary>
/// <remarks>
/// Input: velocita della corrente Vinf [m/s] e densita Rho [kg/m^3], in SI; facoltativi la
/// velocita del suono a [m/s], la viscosita dinamica mu [Pa s] e la quota ISA [m] da cui vengono.
/// Output: pressione dinamica q = 1/2 Rho Vinf^2 [Pa], Mach = Vinf / a, Reynolds = Rho Vinf L / mu.
/// VSPAERO usa gli stessi nomi (Vinf, Rho, Mach, ReCref) nel file .vspaero; gli angoli AoA e
/// Beta restano nella terna vento.
/// Creata con (Vinf, Rho) soltanto, a e mu sono quelli ISA al livello del mare: con una Rho di
/// quota e una stima (a e mu dipendono dalla temperatura, non dalla densita). Creata da
/// <see cref="StatoAtmosfera.Corrente"/> porta a, mu e quota dell'ISA (<see cref="AtmosferaIsa"/>),
/// e Mach e Reynolds sono quelli della quota.
/// </remarks>
public sealed record CorrenteAsintotica(
    double Vinf,
    double Rho,
    double VelocitaSuono = CorrenteAsintotica.VelocitaSuonoLivelloMare,
    double Viscosita = CorrenteAsintotica.ViscositaLivelloMare,
    /* Quota ISA [m] da cui vengono a e mu (e Rho, se non data a mano); null = nessuna quota. */
    double? Quota = null)
{
    #region Aria ISA al livello del mare

    /// <summary>Densita ISA al livello del mare [kg/m^3], usata quando Rho non e dato.</summary>
    public const double RhoLivelloMare = 1.225;

    /// <summary>Velocita del suono ISA al livello del mare [m/s].</summary>
    public const double VelocitaSuonoLivelloMare = 340.294;

    /// <summary>Viscosita dinamica dell'aria ISA al livello del mare [Pa s] (15 gradi C).</summary>
    public const double ViscositaLivelloMare = 1.7894e-5;

    #endregion

    #region Pressione dinamica, Mach e Reynolds

    /// <summary>Pressione dinamica q = 1/2 Rho Vinf^2 [Pa].</summary>
    public double PressioneDinamica => 0.5 * Rho * Vinf * Vinf;

    /// <summary>Numero di Mach Vinf / a, con la velocita del suono della corrente.</summary>
    public double Mach => Vinf / VelocitaSuono;

    /// <summary>
    /// Numero di Reynolds riferito alla lunghezza indicata: Re = Rho Vinf L / mu.
    /// </summary>
    /// <remarks>Input: lunghezza di riferimento in metri (per VSPAERO la cref). Output: Re.</remarks>
    public double Reynolds(double lunghezza) => Rho * Vinf * lunghezza / Viscosita;

    #endregion

    #region Controllo e riassunto della corrente

    /// <summary>
    /// Controlla che la corrente sia usabile.
    /// </summary>
    /// <remarks>Output: problemi in italiano, vuoto se Vinf &gt;= 0 e Rho, a, mu sono numeri positivi.</remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!double.IsFinite(Vinf) || Vinf < 0.0) problemi.Add("Vinf deve essere un numero non negativo.");
        if (!double.IsFinite(Rho) || Rho <= 0.0) problemi.Add("La densita Rho deve essere maggiore di zero.");
        if (!double.IsFinite(VelocitaSuono) || VelocitaSuono <= 0.0) problemi.Add("La velocita del suono deve essere maggiore di zero.");
        if (!double.IsFinite(Viscosita) || Viscosita <= 0.0) problemi.Add("La viscosita dell'aria deve essere maggiore di zero.");
        return problemi;
    }

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Freestream: Vinf {Vinf:0.##} m/s, Rho {Rho:0.#####} kg/m3, a {VelocitaSuono:0.##} m/s, mu {Viscosita:0.####e+0} Pa s, Mach {Mach:0.####}"
           + (Quota is double quota ? $", ISA h {quota:0.#} m" : "");

    #endregion
}
