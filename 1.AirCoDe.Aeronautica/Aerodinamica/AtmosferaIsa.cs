namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Stato dell'aria a una quota: temperatura, pressione, densita, velocita del suono, viscosita.
/// </summary>
/// <remarks>
/// Output di <see cref="AtmosferaIsa.Da"/>, in SI: quota geopotenziale [m], temperatura [K],
/// pressione [Pa], densita [kg/m3], velocita del suono [m/s], viscosita dinamica [Pa s].
/// <see cref="NelCampo"/> e falso quando la quota esce dalla troposfera (0 - 11 000 m):
/// i valori sono allora l'estrapolazione della legge troposferica, non l'ISA vera,
/// e <see cref="Valida"/> lo dice.
/// </remarks>
public sealed record StatoAtmosfera(
    double Quota,
    double Temperatura,
    double Pressione,
    double Densita,
    double VelocitaSuono,
    double Viscosita,
    bool NelCampo)
{
    #region Rapporto delle densita, Mach, Reynolds e corrente

    /// <summary>Rapporto delle densita sigma = rho / rho0.</summary>
    public double RapportoDensita => Densita / AtmosferaIsa.DensitaLivelloMare;

    /// <summary>Numero di Mach della velocita vera data [m/s].</summary>
    public double Mach(double velocitaVera) => velocitaVera / VelocitaSuono;

    /// <summary>
    /// Numero di Reynolds Re = rho V L / mu.
    /// </summary>
    /// <remarks>Input: velocita vera [m/s], lunghezza di riferimento [m]. Output: Re (adimensionale).</remarks>
    public double Reynolds(double velocitaVera, double lunghezza) => Densita * velocitaVera * lunghezza / Viscosita;

    /// <summary>
    /// Corrente asintotica per VSPAERO alla velocita vera data [m/s].
    /// </summary>
    /// <remarks>
    /// Output: corrente con Rho, velocita del suono, viscosita e quota di questo stato: Mach e
    /// Reynolds della corrente sono quelli della quota, non del livello del mare.
    /// </remarks>
    public CorrenteAsintotica Corrente(double velocitaVera) => new(velocitaVera, Densita, VelocitaSuono, Viscosita, Quota);

    #endregion

    #region Controllo del campo di validita e riassunto

    /// <summary>Controlla il campo di validita. Output: problemi in italiano, vuoto se la quota e nella troposfera.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!NelCampo)
            problemi.Add($"Quota {Quota:0.#} m fuori dalla troposfera (0 - {AtmosferaIsa.QuotaTropopausa:0} m): "
                         + "i valori sono estrapolati dalla legge troposferica, non sono l'ISA.");
        return problemi;
    }

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"ISA h {Quota:0.#} m: T {Temperatura:0.##} K, p {Pressione:0.#} Pa, rho {Densita:0.#####} kg/m3, a {VelocitaSuono:0.##} m/s, mu {Viscosita:0.####e+0} Pa s"
           + (NelCampo ? "" : " (fuori campo)");

    #endregion
}

/// <summary>
/// Atmosfera tipo internazionale (ISA) nella troposfera.
/// </summary>
/// <remarks>
/// Input: quota geopotenziale h [m]. Output: <see cref="StatoAtmosfera"/>.
/// Formule (ISO 2533:1975, ICAO Doc 7488; le stesse di isa(h) negli appunti R19):
///   T = T0 - L h
///   p = p0 (T / T0)^(g0 / (R L))
///   rho = p / (R T)
///   a = sqrt(gamma R T)
///   mu = beta T^(3/2) / (T + S)          (legge di Sutherland)
/// con T0 = 288.15 K, p0 = 101 325 Pa, L = 0.0065 K/m, R = 287.05287 J/(kg K),
/// g0 = 9.80665 m/s2, gamma = 1.4, beta = 1.458e-6 kg/(m s K^0.5), S = 110.4 K.
/// Gli appunti usano g = 9.81 e R = 287.05: a 1000 m la densita differisce di circa 1e-4
/// in valore relativo (confronto nel progetto Prove).
/// Campo di validita: 0 - 11 000 m. Fuori campo si estrapola la stessa legge e lo stato
/// lo segnala (<see cref="StatoAtmosfera.NelCampo"/> falso, <see cref="StatoAtmosfera.Valida"/>).
/// </remarks>
public static class AtmosferaIsa
{
    #region Costanti dell'atmosfera tipo

    /// <summary>Temperatura al livello del mare T0 [K].</summary>
    public const double TemperaturaLivelloMare = 288.15;

    /// <summary>Pressione al livello del mare p0 [Pa].</summary>
    public const double PressioneLivelloMare = 101325.0;

    /// <summary>Gradiente termico della troposfera L [K/m].</summary>
    public const double GradienteTermico = 0.0065;

    /// <summary>Costante dei gas dell'aria secca R [J/(kg K)].</summary>
    public const double CostanteGas = 287.05287;

    /// <summary>Accelerazione di gravita standard g0 [m/s2].</summary>
    public const double GravitaStandard = 9.80665;

    /// <summary>Rapporto dei calori specifici gamma dell'aria.</summary>
    public const double RapportoCaloriSpecifici = 1.4;

    /// <summary>Costante di Sutherland beta [kg/(m s K^0.5)].</summary>
    public const double CostanteSutherland = 1.458e-6;

    /// <summary>Temperatura di Sutherland S [K].</summary>
    public const double TemperaturaSutherland = 110.4;

    /// <summary>Quota della tropopausa [m]: limite superiore del campo di validita.</summary>
    public const double QuotaTropopausa = 11000.0;

    /// <summary>Densita al livello del mare rho0 = p0 / (R T0) [kg/m3] (1.225).</summary>
    public static double DensitaLivelloMare => PressioneLivelloMare / (CostanteGas * TemperaturaLivelloMare);

    #endregion

    #region Stato dell'aria alla quota

    /// <summary>
    /// Stato dell'aria alla quota data.
    /// </summary>
    /// <remarks>
    /// Input: quota geopotenziale [m]. Output: stato ISA; fuori da 0 - 11 000 m valori estrapolati
    /// con <see cref="StatoAtmosfera.NelCampo"/> falso. Lancia ArgumentOutOfRangeException se la
    /// quota non e un numero o porta la temperatura estrapolata a zero o sotto (oltre 44 km).
    /// </remarks>
    public static StatoAtmosfera Da(double quota)
    {
        if (!double.IsFinite(quota))
            throw new ArgumentOutOfRangeException(nameof(quota), "La quota deve essere un numero finito.");

        double temperatura = TemperaturaLivelloMare - GradienteTermico * quota;
        if (!(temperatura > 0.0))
            throw new ArgumentOutOfRangeException(nameof(quota), $"Quota {quota:0} m: la legge troposferica da una temperatura non positiva.");

        double esponente = GravitaStandard / (CostanteGas * GradienteTermico);
        double pressione = PressioneLivelloMare * Math.Pow(temperatura / TemperaturaLivelloMare, esponente);
        double densita = pressione / (CostanteGas * temperatura);
        double velocitaSuono = Math.Sqrt(RapportoCaloriSpecifici * CostanteGas * temperatura);
        double viscosita = CostanteSutherland * Math.Pow(temperatura, 1.5) / (temperatura + TemperaturaSutherland);
        bool nelCampo = quota >= 0.0 && quota <= QuotaTropopausa;

        return new StatoAtmosfera(quota, temperatura, pressione, densita, velocitaSuono, viscosita, nelCampo);
    }

    #endregion
}
