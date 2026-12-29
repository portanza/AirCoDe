using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Virata stazionaria: il velivolo ruota attorno alla verticale con velocita angolare costante.
/// </summary>
/// <remarks>
/// Input: velocita angolare di virata Omega [rad/s] attorno alla verticale terrestre (positiva = virata a
/// destra, come psi crescente), rollio phi e beccheggio theta dell'assetto [rad]. Di solito nasce
/// dall'assetto: <see cref="DaAssetto"/>.
/// Output: velocita angolari in assi corpo p, q, r; accelerazione del baricentro e fattore di carico;
/// raggio; velocita di un punto qualunque del velivolo (corpo rigido).
///
/// Fisica (Etkin, "Dynamics of Flight", cap. 4; Stevens-Lewis, "Aircraft Control and Simulation", cap. 1-2):
/// - la velocita angolare e omega = psi_punto k_terra (phi_punto = theta_punto = 0); scritta in assi
///   corpo con gli angoli di Eulero 3-2-1:
///     p = -Omega sin(theta),  q = Omega sin(phi) cos(theta),  r = Omega cos(phi) cos(theta);
/// - la velocita ha modulo e pendenza costanti: il baricentro accelera di omega x V, orizzontale;
/// - virata coordinata (pallina al centro: nessuna forza laterale aerodinamica in assi corpo):
///     r u - p w = g sin(phi) cos(theta).
///   In volo livellato con alfa piccolo si riduce a tan(phi) = V Omega / g e n = 1 / cos(phi).
///
/// VSPAERO usa le stesse p, q, r: nel solutore (VSP_Solver.C, Calculate_FreeStream_Velocity_From_RotationRates)
/// sono rotazioni attorno agli assi corpo con centro in Xcg, Ycg, Zcg, verificato sul sorgente (21 dic 2026).
/// </remarks>
public sealed record VirataStazionaria(double VelocitaAngolare, double RollioRadianti, double BeccheggioRadianti)
{
    /// <summary>Accelerazione di gravita standard [m/s^2] (ISO 80000-3).</summary>
    public const double Gravita = 9.80665;

    #region Virata coordinata ricavata dall'assetto

    /// <summary>Sotto questo rollio, in gradi, il volo e considerato rettilineo.</summary>
    public const double RollioMinimoGradi = 0.05;

    /// <summary>Oltre questo rollio, in gradi, la virata coordinata non si calcola (n = 5.8 a 80 gradi).</summary>
    public const double RollioMassimoGradi = 80.0;

    /// <summary>Rollio [gradi] dalla verticale verso il basso in assi corpo: positivo con l'ala destra in basso.</summary>
    public static double RollioGradi(Vettore3D giuCorpo) => Math.Atan2(giuCorpo.Y, giuCorpo.Z) * 180.0 / Math.PI;

    /// <summary>
    /// Virata coordinata che corrisponde a un assetto: il rollio decide la velocita angolare.
    /// </summary>
    /// <remarks>
    /// Input: verticale verso il basso in assi corpo (asse Z della terna terra; si normalizza), velocita del
    /// baricentro in assi corpo [m/s]. Con giu = (-sin(theta), sin(phi) cos(theta), cos(phi) cos(theta)) la
    /// condizione di coordinamento da Omega = g giu_y / (u giu_z - w giu_x).
    /// Output: null se il rollio e quasi nullo, se supera <see cref="RollioMassimoGradi"/> o se l'assetto non
    /// definisce una virata (velocita nulla, traiettoria quasi verticale).
    /// </remarks>
    public static VirataStazionaria? DaAssetto(Vettore3D giuCorpo, Vettore3D velocitaCorpo)
    {
        double modulo = giuCorpo.Modulo, velocita = velocitaCorpo.Modulo;
        if (!(modulo > 1e-9 && velocita > 1e-9 && double.IsFinite(modulo) && double.IsFinite(velocita)))
            return null;

        Vettore3D giu = giuCorpo * (1.0 / modulo);
        double rollio = Math.Atan2(giu.Y, giu.Z);
        double rollioGradi = Math.Abs(rollio) * 180.0 / Math.PI;
        double divisore = velocitaCorpo.X * giu.Z - velocitaCorpo.Z * giu.X;
        if (rollioGradi < RollioMinimoGradi || rollioGradi > RollioMassimoGradi || divisore < 0.1 * velocita)
            return null;

        return new VirataStazionaria(Gravita * giu.Y / divisore, rollio, Math.Asin(Math.Clamp(-giu.X, -1.0, 1.0)));
    }

    #endregion

    #region Velocita angolari, accelerazione e raggio della virata

    /// <summary>
    /// Velocita angolare del velivolo in assi corpo (p, q, r) [rad/s].
    /// </summary>
    /// <remarks>
    /// E Omega per il versore della verticale terrestre (asse Z NED, verso il basso) scritto in assi corpo:
    /// (-sin theta, sin phi cos theta, cos phi cos theta), la terza colonna della matrice da terra a corpo.
    /// </remarks>
    public Vettore3D VelocitaAngolareCorpo => Verticale * VelocitaAngolare;

    /// <summary>Versore della verticale verso il basso, in assi corpo.</summary>
    private Vettore3D Verticale => new(
        -Math.Sin(BeccheggioRadianti),
        Math.Sin(RollioRadianti) * Math.Cos(BeccheggioRadianti),
        Math.Cos(RollioRadianti) * Math.Cos(BeccheggioRadianti));

    /// <summary>
    /// Velocita angolari adimensionali di VSPAERO: p b/2V, q c/2V, r b/2V.
    /// </summary>
    /// <remarks>
    /// Input: velocita [m/s], apertura di riferimento b e corda di riferimento c [m] (Bref e Cref di VSPAERO).
    /// Output: (p^, q^, r^), le variabili rispetto a cui VSPAERO scrive le derivate nel file .stab
    /// (vspaero.C: Delta = Delta_P Bref / 2 Vinf).
    /// </remarks>
    public Vettore3D VelocitaAngolariAdimensionali(double velocita, double apertura, double corda)
    {
        Vettore3D omega = VelocitaAngolareCorpo;
        return new Vettore3D(
            omega.X * apertura / (2.0 * velocita),
            omega.Y * corda / (2.0 * velocita),
            omega.Z * apertura / (2.0 * velocita));
    }

    /// <summary>
    /// Velocita di un punto del velivolo in assi corpo: V_P = V_CG + omega x r (corpo rigido).
    /// </summary>
    /// <remarks>
    /// Input: velocita del baricentro in assi corpo [m/s], posizione del punto rispetto al baricentro in
    /// assi corpo [m]. Output: velocita del punto [m/s]. In virata a destra la semiala sinistra (esterna)
    /// va piu veloce della destra (interna).
    /// </remarks>
    public Vettore3D VelocitaPunto(Vettore3D velocitaBaricentro, Vettore3D posizioneDalBaricentro)
        => velocitaBaricentro + VelocitaAngolareCorpo.Vettoriale(posizioneDalBaricentro);

    /// <summary>Accelerazione del baricentro in assi corpo [m/s^2]: omega x V, orizzontale, verso il centro della virata.</summary>
    public Vettore3D AccelerazioneBaricentro(Vettore3D velocitaBaricentro) => VelocitaAngolareCorpo.Vettoriale(velocitaBaricentro);

    /// <summary>
    /// Fattore di carico: forza aerodinamica che serve alla virata, divisa per il peso, |omega x V - g| / g.
    /// </summary>
    /// <remarks>Input: velocita del baricentro in assi corpo [m/s]. In volo livellato e 1 / cos(phi).</remarks>
    public double FattoreCarico(Vettore3D velocitaBaricentro)
        => (AccelerazioneBaricentro(velocitaBaricentro) * (1.0 / Gravita) - Verticale).Modulo;

    /// <summary>Raggio di virata [m] dalla velocita orizzontale; infinito se Omega e nulla. Positivo = virata a destra.</summary>
    public double Raggio(double velocitaOrizzontale) => VelocitaAngolare == 0.0 ? double.PositiveInfinity : velocitaOrizzontale / VelocitaAngolare;

    /// <summary>Velocita orizzontale del baricentro [m/s], dalla velocita in assi corpo.</summary>
    public double VelocitaOrizzontale(Vettore3D velocitaBaricentro) => velocitaBaricentro.Vettoriale(Verticale).Modulo;

    /// <summary>Durata di un giro completo [s].</summary>
    public double Periodo => 2.0 * Math.PI / Math.Abs(VelocitaAngolare);

    #endregion
}
