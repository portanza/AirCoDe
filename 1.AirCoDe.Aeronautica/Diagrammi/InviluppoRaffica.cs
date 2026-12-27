using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Fattori di carico da raffica della norma degli alianti, per il diagramma V-n.
/// </summary>
/// <remarks>
/// CS-22 Amendment 3 (EASA, ED Decision 2021/013/R):
///   22.333(c): raffiche verso l'alto e verso il basso, perpendicolari alla traiettoria, di 15 m/s a VB e 7.5 m/s a VD;
///   22.335(c): VB non minore di VA; qui VB = VA, il minimo;
///   22.341(a): n = 1 +/- k rho0 U V a / (2 m g / S), V equivalente, a pendenza della portanza [1/rad];
///     k = 0.96 x / (0.475 + x), x = mu lm / H, mu = 2 (m/S) / (rho lm a), H = (12.17 + 0.191 mu) lm.
///     Con questa H il risultato e quello della formula classica 0.88 mu / (5.3 + mu), usata fino all'Amendment 2;
///   22.341(b): n non serve piu grande di 1.25 (V / VS1)^2: oltre l'ala stalla.
/// Input: carico alare W/S [N/m2], densita [kg/m3], corda media geometrica S/b [m], pendenza della portanza [1/rad], velocita vere di manovra,
/// massima di progetto e di stallo [m/s]. La norma chiede la pendenza della sola ala; con quella del velivolo intero, coda compresa, n e un
/// po' piu grande, a favore di sicurezza.
/// </remarks>
public sealed record InviluppoRaffica(double CaricoAlare, double Densita, double CordaMedia, double PendenzaPortanza, double VelocitaManovra, double VelocitaProgetto, double VelocitaStallo)
{
    /// <summary>Raffiche di progetto [m/s] a VB e a VD.</summary>
    public const double RafficaVB = 15.0, RafficaVD = 7.5;

    #region Attenuazione

    /// <summary>Rapporto di massa mu = 2 (m/S) / (rho lm a).</summary>
    public double RapportoMassa => 2.0 * CaricoAlare / AtmosferaIsa.GravitaStandard / (Densita * CordaMedia * PendenzaPortanza);

    /// <summary>Fattore di attenuazione k: la raffica cresce in qualche corda e intanto il velivolo comincia a salire.</summary>
    public double Attenuazione
    {
        get
        {
            double x = RapportoMassa / (12.17 + 0.191 * RapportoMassa);
            return 0.96 * x / (0.475 + x);
        }
    }

    #endregion

    #region Fattori di carico

    /// <summary>Fattore di carico alla velocita vera data [m/s] con la raffica data [m/s, positiva verso l'alto].</summary>
    public double FattoreCarico(double velocita, double raffica)
    {
        double equivalente = velocita * Math.Sqrt(Densita / CorrenteAsintotica.RhoLivelloMare);
        double n = 1.0 + Attenuazione * CorrenteAsintotica.RhoLivelloMare * raffica * equivalente * PendenzaPortanza / (2.0 * CaricoAlare);
        double stallo = 1.25 * velocita * velocita / (VelocitaStallo * VelocitaStallo);
        return Math.Min(n, stallo);
    }

    /// <summary>I quattro vertici: raffica positiva a VB e a VD, negativa a VD e a VB.</summary>
    public (double Velocita, double Raffica, double FattoreCarico)[] Vertici =>
        [.. new[] { (VelocitaManovra, RafficaVB), (VelocitaProgetto, RafficaVD), (VelocitaProgetto, -RafficaVD), (VelocitaManovra, -RafficaVB) }
            .Select(vertice => (vertice.Item1, vertice.Item2, FattoreCarico(vertice.Item1, vertice.Item2)))];

    #endregion
}
