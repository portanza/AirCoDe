using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Confronto fra la risultante aerodinamica e il peso, con l'assetto dato dalla terna terra.
/// </summary>
/// <remarks>
/// Input di <see cref="Calcola"/>: risultante aerodinamica [N] e verticale verso il basso (asse Z della terna
/// terra), tutte e due con le componenti nella terna di Rhino; massa [kg]; condizione di volo.
/// Output: valore immutabile.
///   Peso [N] = m g0;
///   Residuo [N] = R + W in assi vento (X lungo la velocita, Y destra, Z in basso): sono le equazioni di
///     equilibrio, X: -D - W sin(gamma), Z: -L + W cos(gamma) ad ali livellate. Zero = volo rettilineo uniforme;
///     in virata (condizione di volo con velocita angolare) si toglie la forza centripeta m omega x V:
///     zero = virata stazionaria;
///   RampaGradi = gamma, inclinazione della traiettoria sull'orizzonte, positiva in salita:
///     sin(gamma) = -V . Z terra.
/// Senza motore l'equilibrio vuole R opposta al peso. Allora, con r = R / |R| in assi corpo e
/// Z terra in assi corpo = (-sin(theta), sin(phi) cos(theta), cos(phi) cos(theta)) = -r (Eulero 3-2-1):
///   BeccheggioEquilibrioGradi: sin(theta) = r_x;   RollioEquilibrioGradi: phi = atan2(-r_y, -r_z);
///   RampaEquilibrioGradi: sin(gamma) = V . r = -D / |R|;
///   VelocitaEquilibrio [m/s] = V radice(W / |R|): a pari incidenza i coefficienti non cambiano e |R| va
///     con V^2 (trascura l'effetto di Reynolds e Mach, piccolo per piccole variazioni di V).
/// Gli angoli si riferiscono alla terna corpo con il datum orizzontale, come quelli di Earth Frame.
/// Vale per le forze: l'equilibrio completo chiede anche momenti nulli attorno al baricentro.
/// Con una raffica (<see cref="CondizioneVolo.PrimaDellaRaffica"/>) rampa, forza centripeta e assi del residuo sono quelli del moto di prima,
/// che per inerzia continua: il residuo e la forza che comincia a cambiarlo.
/// </remarks>
public sealed record BilancioForze(
    double Peso,
    double Risultante,
    Vettore3D Residuo,
    double RampaGradi,
    double BeccheggioEquilibrioGradi,
    double RollioEquilibrioGradi,
    double RampaEquilibrioGradi,
    double VelocitaEquilibrio,
    /* Forza centripeta m omega x V, con le componenti nella terna di Rhino; nulla in volo rettilineo. */
    Vettore3D Centripeta)
{
    #region Accelerazione e forza d'inerzia

    /// <summary>
    /// Massa per accelerazione tangenziale [N], lungo la velocita, con le componenti nella terna di Rhino.
    /// </summary>
    /// <remarks>
    /// L'accelerazione del baricentro e la somma di due parti: radiale, omega x V, che curva la traiettoria; tangenziale, dV/dt, che cambia la
    /// velocita. La radiale e perpendicolare a V, quindi la tangenziale e tutta la componente X vento di R + W, cioe il residuo X.
    /// In equilibrio e nulla: la velocita e costante.
    /// </remarks>
    public Vettore3D Tangenziale { get; init; }

    /// <summary>Forza d'inerzia [N]: massa per accelerazione, radiale piu tangenziale, con il verso opposto. Componenti nella terna di Rhino.</summary>
    public Vettore3D ForzaInerzia => (Centripeta + Tangenziale) * -1.0;

    /// <summary>Accelerazione radiale e tangenziale [m/s^2]; la tangenziale e positiva se il velivolo accelera.</summary>
    public (double Radiale, double Tangenziale) Accelerazioni
        => (Centripeta.Modulo * AtmosferaIsa.GravitaStandard / Peso, Residuo.X * AtmosferaIsa.GravitaStandard / Peso);

    #endregion

    #region Calcolo del bilancio e dell'assetto di equilibrio

    /// <summary>
    /// Calcola il bilancio.
    /// </summary>
    /// <remarks>
    /// Input: vedi la classe; la verticale si normalizza. Output: null se la massa non e positiva o se risultante
    /// o verticale sono nulle o non finite.
    /// </remarks>
    public static BilancioForze? Calcola(Vettore3D risultante, Vettore3D giu, double massa, CondizioneVolo condizione)
    {
        double moduloRisultante = risultante.Modulo, moduloVerticale = giu.Modulo;
        if (!(massa > 0.0 && moduloRisultante > 1e-9 && moduloVerticale > 1e-9 && double.IsFinite(massa) && double.IsFinite(moduloRisultante) && double.IsFinite(moduloVerticale)))
            return null;

        double peso = massa * AtmosferaIsa.GravitaStandard;
        Vettore3D verticale = giu * (1.0 / moduloVerticale), verso = risultante * (1.0 / moduloRisultante);
        /* In virata il baricentro accelera di omega x V (assi corpo): e la parte di R + W che curva la traiettoria. */
        Vettore3D centripeta = condizione.InVirata
            ? TerneVelivolo.DaCorpoARhino(condizione.Virata!.AccelerazioneBaricentro(condizione.VelocitaInerziale)) * massa : default;
        Vettore3D totale = risultante + verticale * peso - centripeta;

        TernaRiferimento vento = TerneVelivolo.Vento(condizione.IncidenzaGradi * Math.PI / 180.0, condizione.DerapataGradi * Math.PI / 180.0);
        TernaRiferimento moto = condizione.PrimaDellaRaffica is { } prima ? TerneVelivolo.Vento(prima.IncidenzaGradi * Math.PI / 180.0, prima.DerapataGradi * Math.PI / 180.0) : vento;
        Vettore3D corpo = TerneVelivolo.DaRhinoACorpo(verso);
        double lungoVelocita = Scalare(totale, moto.AsseX);

        return new BilancioForze(peso, moduloRisultante,
            new Vettore3D(lungoVelocita, Scalare(totale, moto.AsseY), Scalare(totale, moto.AsseZ)),
            -ArcoSeno(Scalare(moto.AsseX, verticale)),
            ArcoSeno(corpo.X),
            Math.Atan2(-corpo.Y, -corpo.Z) * 180.0 / Math.PI,
            ArcoSeno(Scalare(vento.AsseX, verso)),
            condizione.Corrente.Vinf * Math.Sqrt(peso / moduloRisultante), centripeta)
        {
            Tangenziale = moto.AsseX * lungoVelocita,
        };
    }

    #endregion

    #region Prodotto scalare e arcoseno in gradi

    /// <summary>Prodotto scalare.</summary>
    private static double Scalare(Vettore3D primo, Vettore3D secondo) => primo.X * secondo.X + primo.Y * secondo.Y + primo.Z * secondo.Z;

    /// <summary>Arcoseno in gradi, protetto dagli arrotondamenti oltre 1.</summary>
    private static double ArcoSeno(double seno) => Math.Asin(Math.Clamp(seno, -1.0, 1.0)) * 180.0 / Math.PI;

    #endregion
}
