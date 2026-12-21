using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Virata stazionaria in volo livellato: il velivolo ruota attorno alla verticale con velocita angolare costante.
/// </summary>
/// <remarks>
/// Input: velocita angolare di virata Omega [rad/s] attorno alla verticale terrestre (positiva = virata a
/// destra, come psi crescente), rollio phi e beccheggio theta dell'assetto [rad], massa facoltativa [kg].
/// Output: velocita angolari in assi corpo p, q, r; raggio; banco e fattore di carico della virata
/// coordinata; velocita di un punto qualunque del velivolo (corpo rigido).
///
/// Fisica (Etkin, "Dynamics of Flight", cap. 4; Stevens-Lewis, "Aircraft Control and Simulation", cap. 1-2):
/// - la velocita angolare e omega = psi_punto k_terra (phi_punto = theta_punto = 0); scritta in assi
///   corpo con gli angoli di Eulero 3-2-1:
///     p = -Omega sin(theta),  q = Omega sin(phi) cos(theta),  r = Omega cos(phi) cos(theta);
/// - in volo livellato la velocita e orizzontale: Omega = V / R;
/// - virata coordinata (risultante di peso e forza centrifuga nel piano di simmetria):
///     tan(phi_c) = V Omega / g = V^2 / (g R),   n = 1 / cos(phi_c) = sqrt(1 + (V Omega / g)^2).
/// Se il rollio dato e diverso da phi_c la virata non e coordinata (scivolata o derapata).
///
/// VSPAERO usa le stesse p, q, r: nel solutore (VSP_Solver.C, Calculate_FreeStream_Velocity_From_RotationRates)
/// sono rotazioni attorno agli assi corpo con centro in Xcg, Ycg, Zcg, verificato sul sorgente (21 dic 2026).
/// </remarks>
public sealed record VirataStazionaria(double VelocitaAngolare, double RollioRadianti, double BeccheggioRadianti, double? Massa = null)
{
    /// <summary>Accelerazione di gravita standard [m/s^2] (ISO 80000-3).</summary>
    public const double Gravita = 9.80665;

    #region Cinematica

    /// <summary>
    /// Velocita angolare del velivolo in assi corpo (p, q, r) [rad/s].
    /// </summary>
    /// <remarks>
    /// E Omega per il versore della verticale terrestre (asse Z NED, verso il basso) scritto in assi corpo:
    /// (-sin theta, sin phi cos theta, cos phi cos theta), la terza colonna della matrice da terra a corpo.
    /// </remarks>
    public Vettore3D VelocitaAngolareCorpo => new(
        -VelocitaAngolare * Math.Sin(BeccheggioRadianti),
        VelocitaAngolare * Math.Sin(RollioRadianti) * Math.Cos(BeccheggioRadianti),
        VelocitaAngolare * Math.Cos(RollioRadianti) * Math.Cos(BeccheggioRadianti));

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

    /// <summary>Raggio di virata [m] a velocita data; infinito se Omega e nulla. Positivo = virata a destra.</summary>
    public double Raggio(double velocita) => VelocitaAngolare == 0.0 ? double.PositiveInfinity : velocita / VelocitaAngolare;

    #endregion

    #region Virata coordinata

    /// <summary>
    /// Angolo di banco della virata coordinata [rad]: tan(phi_c) = V Omega / g.
    /// </summary>
    public double BancoCoordinato(double velocita) => Math.Atan(velocita * VelocitaAngolare / Gravita);

    /// <summary>
    /// Fattore di carico della virata coordinata livellata: n = 1 / cos(phi_c) = sqrt(1 + (V Omega / g)^2).
    /// </summary>
    public double FattoreCaricoCoordinato(double velocita)
    {
        double rapporto = velocita * VelocitaAngolare / Gravita;
        return Math.Sqrt(1.0 + rapporto * rapporto);
    }

    /// <summary>
    /// Portanza richiesta dalla virata coordinata [N]: L = n m g; null senza massa.
    /// </summary>
    public double? PortanzaRichiesta(double velocita) => Massa is double massa ? FattoreCaricoCoordinato(velocita) * massa * Gravita : null;

    #endregion

    #region Costruzione

    /// <summary>
    /// Velocita angolare di virata dal raggio: Omega = V / R.
    /// </summary>
    /// <remarks>
    /// Input: velocita [m/s] e raggio [m], positivo per virare a destra. Output: Omega [rad/s].
    /// Raggio nullo non ha senso fisico: errore.
    /// </remarks>
    public static double VelocitaAngolareDaRaggio(double velocita, double raggio)
    {
        if (raggio == 0.0)
            throw new ArgumentOutOfRangeException(nameof(raggio), "Il raggio di virata non puo essere nullo.");
        return velocita / raggio;
    }

    /// <summary>
    /// Beccheggio theta che rende il volo livellato (angolo di salita gamma = 0) con alfa, beta e phi dati.
    /// </summary>
    /// <remarks>
    /// Dalla componente verticale della velocita in assi terra (relazione cinematica fra gamma, alfa, beta, phi, theta):
    ///   sin(gamma) = cos(a) cos(b) sin(theta) - (sin(b) sin(phi) + sin(a) cos(b) cos(phi)) cos(theta) = 0
    /// quindi tan(theta) = (sin(b) sin(phi) + sin(a) cos(b) cos(phi)) / (cos(a) cos(b)).
    /// Con ali livellate e beta = 0 si ritrova theta = alfa.
    /// </remarks>
    public static double BeccheggioVoloLivellato(double incidenzaRadianti, double derapataRadianti, double rollioRadianti)
    {
        double ca = Math.Cos(incidenzaRadianti), sa = Math.Sin(incidenzaRadianti);
        double cb = Math.Cos(derapataRadianti), sb = Math.Sin(derapataRadianti);
        double numeratore = sb * Math.Sin(rollioRadianti) + sa * cb * Math.Cos(rollioRadianti);
        return Math.Atan2(numeratore, ca * cb);
    }

    #endregion
}
