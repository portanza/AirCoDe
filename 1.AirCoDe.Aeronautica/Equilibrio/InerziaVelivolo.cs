using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Momenti principali d'inerzia del velivolo attorno al baricentro [kg m2], in assi corpo: X rollio, Y beccheggio, Z imbardata.
/// </summary>
/// <remarks>Stimata: vero se vengono da <see cref="Stima"/>. I prodotti d'inerzia si trascurano.</remarks>
public sealed record InerziaVelivolo(double Ixx, double Iyy, double Izz, bool Stimata = false)
{
    #region Stima dai raggi d'inerzia

    /* Raggi d'inerzia adimensionali di un monomotore a elica (Raymer, tab. 16.1): il velivolo piu vicino a un aliante. */
    private const double RaggioRollio = 0.25, RaggioBeccheggio = 0.38, RaggioImbardata = 0.39;

    /// <summary>
    /// Stima di primo progetto (Raymer 16.4).
    /// </summary>
    /// <remarks>
    /// Input: massa [kg], apertura alare b e lunghezza L [m]. Formule:
    ///   Ixx = m (b Rx / 2)^2   Iyy = m (L Ry / 2)^2   Izz = m ((b + L) / 2 Rz / 2)^2.
    /// </remarks>
    public static InerziaVelivolo Stima(double massa, double apertura, double lunghezza)
    {
        static double Quadrato(double valore) => valore * valore;
        return new InerziaVelivolo(massa * Quadrato(0.5 * apertura * RaggioRollio), massa * Quadrato(0.5 * lunghezza * RaggioBeccheggio),
            massa * Quadrato(0.25 * (apertura + lunghezza) * RaggioImbardata), true);
    }

    /// <summary>
    /// Stima dalle superfici del velivolo.
    /// </summary>
    /// <remarks>Input: massa [kg], superfici (la prima e l'ala). La lunghezza va dall'origine del progetto, il muso, al bordo piu arretrato.</remarks>
    public static InerziaVelivolo Stima(double massa, IReadOnlyList<DefinizioneAla> superfici)
    {
        Ingombro ingombro = Ingombro.Di(superfici, null);
        return Stima(massa, CaratteristicheAla.Calcola(superfici[0]).Apertura, ingombro.XMassimo - Math.Min(0.0, ingombro.XMinimo));
    }

    #endregion

    #region Momento delle forze d'inerzia

    /// <summary>Vero se i tre valori sono positivi e possibili: ognuno non supera la somma degli altri due.</summary>
    public bool Valida => Ixx > 0.0 && Iyy > 0.0 && Izz > 0.0 && double.IsFinite(Ixx + Iyy + Izz)
        && Ixx <= Iyy + Izz && Iyy <= Ixx + Izz && Izz <= Ixx + Iyy;

    /// <summary>
    /// Momento delle forze d'inerzia in un moto a velocita angolare costante: - omega x (I omega).
    /// </summary>
    /// <remarks>Input: velocita angolare in assi corpo [rad/s]. Output: rollio, beccheggio, imbardata [N m], in assi corpo.</remarks>
    public Vettore3D Momento(Vettore3D velocitaAngolare)
        => velocitaAngolare.Vettoriale(new Vettore3D(Ixx * velocitaAngolare.X, Iyy * velocitaAngolare.Y, Izz * velocitaAngolare.Z)) * -1.0;

    #endregion
}
