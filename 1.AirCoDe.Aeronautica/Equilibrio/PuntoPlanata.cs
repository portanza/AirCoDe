namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Limiti di ammissibilita di una planata equilibrata.
/// </summary>
/// <remarks>
/// Input: CLmax del velivolo (dato assegnato: il VLM non lo da, decisione di Luca), campo di
/// alfa_B e di delta_e in cui il modello aerodinamico vale [gradi], tolleranza sulla norma dei
/// residui adimensionali (portanza e resistenza divise per W, Cm).
/// Output: valore immutabile usato da <see cref="SolutorePlanata"/>.
/// <see cref="Appunti"/> riproduce i limiti di solve_trim degli appunti R19:
///   |delta_e| &lt;= 25, -8 &lt;= alfa_B &lt;= 12, 0 &lt;= gamma &lt; pi/2, 0 &lt; CL &lt;= 1.5, |residui| &lt; 1e-6.
/// </remarks>
public sealed record LimitiPlanata(
    double CLmax,
    double AlfaMinimaGradi = -8.0,
    double AlfaMassimaGradi = 12.0,
    double DeflessioneMinimaGradi = -25.0,
    double DeflessioneMassimaGradi = 25.0,
    double TolleranzaResidui = 1e-6)
{
    /// <summary>Limiti di solve_trim degli appunti R19 (CLmax = 1.5).</summary>
    public static LimitiPlanata Appunti { get; } = new(1.5);

    /// <summary>Controlla i limiti. Output: problemi in italiano, vuoto se validi.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!(CLmax > 0.0)) problemi.Add("CLmax deve essere maggiore di zero.");
        if (!(AlfaMassimaGradi > AlfaMinimaGradi)) problemi.Add("L'alfa_B massima deve superare la minima.");
        if (!(DeflessioneMassimaGradi > DeflessioneMinimaGradi)) problemi.Add("La delta_e massima deve superare la minima.");
        if (!(TolleranzaResidui > 0.0)) problemi.Add("La tolleranza sui residui deve essere maggiore di zero.");
        return problemi;
    }
}

/// <summary>
/// Una planata equilibrata (o il tentativo di trovarla): incognite, prestazioni, residui.
/// </summary>
/// <remarks>
/// Terna degli appunti (x verso poppa, y a destra, z in alto, come OpenVSP); gamma positivo in
/// discesa (appunti r. 549). Equazioni risolte (sezione 6.3 degli appunti):
///   q S CL = W cos(gamma),   q S CD = W sin(gamma),   Cm = 0   (momenti al baricentro)
/// Grandezze derivate: theta = alfa_B - gamma,  Vz = V sin(gamma),  E = CL / CD = 1 / tan(gamma).
/// Unita: velocita [m/s], massa [kg], densita [kg/m3], angoli alfa, delta_e e theta in gradi,
/// gamma in radianti (anche in gradi con <see cref="GammaGradi"/>), residui in N, N, Nm.
/// <see cref="Ammissibile"/> e falso se il solutore non converge o se la radice esce dai
/// limiti: <see cref="Motivi"/> dice perche. Un punto non ammissibile e solo un tentativo
/// numerico, non una condizione di volo.
/// </remarks>
public sealed record PuntoPlanata(
    /* Velocita vera (TAS) [m/s]. */
    double VelocitaVera,
    /* Massa [kg]. */
    double Massa,
    /* Densita dell'aria [kg/m3]. */
    double Densita,
    /* Incidenza del corpo alfa_B [gradi]. */
    double AlfaGradi,
    /* Deflessione dell'equilibratore delta_e [gradi]. */
    double DeflessioneGradi,
    /* Angolo di discesa gamma [rad], positivo in discesa. */
    double GammaRadianti,
    double CL,
    double CD,
    double Cm,
    /* q S CL - W cos(gamma) [N]. */
    double ResiduoPortanza,
    /* q S CD - W sin(gamma) [N]. */
    double ResiduoResistenza,
    /* q S cref Cm [Nm]. */
    double ResiduoMomento,
    int Iterazioni,
    bool Convergente,
    bool Ammissibile,
    IReadOnlyList<string> Motivi)
{
    #region Assetto, velocita ed efficienza ricavati dalla planata

    /// <summary>Angolo di discesa gamma [gradi], positivo in discesa.</summary>
    public double GammaGradi => GammaRadianti * 180.0 / Math.PI;

    /// <summary>Assetto longitudinale theta = alfa_B - gamma [gradi].</summary>
    public double ThetaGradi => AlfaGradi - GammaGradi;

    /// <summary>Velocita di discesa Vz = V sin(gamma) [m/s], positiva verso il basso.</summary>
    public double VelocitaDiscesa => VelocitaVera * Math.Sin(GammaRadianti);

    /// <summary>Velocita orizzontale V cos(gamma) [m/s].</summary>
    public double VelocitaOrizzontale => VelocitaVera * Math.Cos(GammaRadianti);

    /// <summary>Efficienza E = CL / CD.</summary>
    public double Efficienza => CL / CD;

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Glide {(Ammissibile ? "trimmed" : "NOT admissible")} at V {VelocitaVera * 3.6:0.#} km/h: AoA {AlfaGradi:0.###} deg, "
           + $"elevator {DeflessioneGradi:0.###} deg, gamma {GammaGradi:0.###} deg, theta {ThetaGradi:0.###} deg, "
           + $"Vz {VelocitaDiscesa:0.###} m/s, E {Efficienza:0.##}, CL {CL:0.####}, CD {CD:0.#####}"
           + (Motivi.Count > 0 ? " - " + string.Join(" ", Motivi) : "");
}

/// <summary>
/// Curva delle planate equilibrate su una lista di velocita, con i suoi punti notevoli.
/// </summary>
/// <remarks>
/// Input: punti prodotti da <see cref="SolutorePlanata.Curva"/>, nell'ordine delle velocita.
/// Output: punti ammissibili, efficienza massima e discesa minima cercate fra i punti della
/// lista (come l'esperimento 7.3 degli appunti, che cerca i massimi sulla griglia di velocita);
/// per il valore fra un punto e l'altro si usa <see cref="SolutorePlanata.EfficienzaMassima"/>
/// o <see cref="SolutorePlanata.DiscesaMinima"/>.
/// </remarks>
public sealed record CurvaPlanata(IReadOnlyList<PuntoPlanata> Punti)
{
    /// <summary>Solo i punti ammissibili.</summary>
    public IReadOnlyList<PuntoPlanata> Ammissibili => [.. Punti.Where(punto => punto.Ammissibile)];

    /// <summary>Punto ammissibile di efficienza massima della lista; null se nessuno e ammissibile.</summary>
    public PuntoPlanata? EfficienzaMassima => Ammissibili.MaxBy(punto => punto.Efficienza);

    /// <summary>Punto ammissibile di velocita di discesa minima della lista; null se nessuno e ammissibile.</summary>
    public PuntoPlanata? DiscesaMinima => Ammissibili.MinBy(punto => punto.VelocitaDiscesa);
}
