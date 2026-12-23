using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Punto neutro a comandi bloccati e margine statico del velivolo in una condizione (alfa_B, delta_e).
/// </summary>
/// <remarks>
/// Input: pendenze dCL/dalfa e dCm/dalfa [1/grado] a delta_e fisso, prese dal modello aerodinamico
/// nel punto di equilibrio (<see cref="Calcola"/>), corda di riferimento cref [m] dei momenti
/// (cref = S/b degli appunti), ascissa del baricentro x_G [m] facoltativa.
/// Output: margine statico SM in frazione di cref e, se x_G e dato, ascissa del punto neutro x_PN [m].
///
/// Formule (appunti R19, 9.2 e 9.3; Etkin e Reid, Dynamics of Flight, par. 2.3):
///   Cm_alfa = -CL_alfa SM        ->   SM = -(dCm/dalfa) / (dCL/dalfa)
///   SM = (x_PN - x_G) / cref      ->   x_PN = x_G + SM cref
/// Terna degli appunti e di OpenVSP: x verso poppa. Cm e positivo cabrante, attorno al baricentro
/// (il polo dei momenti della tabella): con SM &gt; 0 il punto neutro sta dietro il baricentro e il
/// velivolo e staticamente stabile; con SM &lt; 0 e instabile.
/// x_G deve essere il baricentro a cui sono riferiti i Cm del modello (per VSPAERO: X_cg della corsa),
/// nella stessa terna: il punto neutro non dipende dal baricentro, ma la sua ascissa si ricava da li.
///
/// Derivate: differenze finite centrate in alfa_B a delta_e fisso, passo 0.01 gradi come il pannello
/// 9.2 degli appunti. Differenza voluta con il 9.2: il notebook divide per la derivata della forza
/// verticale in assi corpo (fwz + fhz), qui si usa CL in assi vento come chiede la formula 9.2-9.3
/// (Cm_alfa = -CL_alfa SM). Sul modello degli appunti la differenza su SM vale 0.0006 di cref a
/// 120 km/h e 0.013 a 80 km/h (alfa 11 gradi): e l'effetto della rotazione degli assi, che cresce con alfa.
/// </remarks>
public sealed record PuntoNeutro(
    /* Incidenza del corpo alfa_B del punto [gradi]. */
    double AlfaGradi,
    /* Deflessione dell'equilibratore delta_e del punto [gradi]. */
    double DeflessioneGradi,
    /* dCL/dalfa a delta_e fisso [1/grado]. */
    double PendenzaPortanza,
    /* dCm/dalfa a delta_e fisso, attorno al baricentro [1/grado]. */
    double PendenzaMomento,
    /* Corda di riferimento cref [m]. */
    double CordaRiferimento,
    /* Ascissa del baricentro x_G [m], terna OpenVSP (x verso poppa); null se non data. */
    double? BaricentroX,
    /* Falso se le derivate hanno usato punti fuori dai dati del modello (valori estrapolati). */
    bool NelCampo)
{
    #region Margine statico e posizione del punto neutro

    /// <summary>Passo delle differenze finite [gradi]: quello del pannello 9.2 degli appunti.</summary>
    public const double PassoDerivataGradi = 0.01;

    /// <summary>Margine statico SM = -(dCm/dalfa) / (dCL/dalfa), in frazione di cref (positivo = stabile).</summary>
    public double MargineStatico => -PendenzaMomento / PendenzaPortanza;

    /// <summary>Distanza del punto neutro dal baricentro x_PN - x_G = SM cref [m], positiva verso poppa.</summary>
    public double DistanzaDalBaricentro => MargineStatico * CordaRiferimento;

    /// <summary>Ascissa del punto neutro x_PN = x_G + SM cref [m], terna OpenVSP; null senza baricentro.</summary>
    public double? PosizioneX => BaricentroX + DistanzaDalBaricentro;

    #endregion

    #region Calcolo dal modello aerodinamico

    /// <summary>
    /// Punto neutro dal modello aerodinamico nel punto (alfa_B, delta_e).
    /// </summary>
    /// <remarks>
    /// Input: modello (Cm al baricentro, cref del modello), alfa_B e delta_e [gradi], x_G [m] facoltativo,
    /// passo delle differenze centrate [gradi] (default <see cref="PassoDerivataGradi"/>).
    /// Output: il punto neutro; i problemi (CL_alfa nullo, dati estrapolati) li dice <see cref="Valida"/>.
    /// Lancia ArgumentOutOfRangeException se il passo non e positivo.
    /// </remarks>
    public static PuntoNeutro Calcola(IModelloAerodinamico modello, double alfaGradi, double deflessioneGradi,
        double? baricentroX = null, double passoGradi = PassoDerivataGradi)
    {
        ArgumentNullException.ThrowIfNull(modello);
        if (!(passoGradi > 0.0)) throw new ArgumentOutOfRangeException(nameof(passoGradi), "Il passo deve essere maggiore di zero.");

        CoefficientiAerodinamici avanti = modello.Coefficienti(alfaGradi + passoGradi, deflessioneGradi);
        CoefficientiAerodinamici indietro = modello.Coefficienti(alfaGradi - passoGradi, deflessioneGradi);
        double pendenzaPortanza = (avanti.CL - indietro.CL) / (2.0 * passoGradi);
        double pendenzaMomento = (avanti.Cm - indietro.Cm) / (2.0 * passoGradi);

        return new PuntoNeutro(alfaGradi, deflessioneGradi, pendenzaPortanza, pendenzaMomento,
            modello.CordaRiferimento, baricentroX, avanti.NelCampo && indietro.NelCampo);
    }

    /// <summary>
    /// Punto neutro alla condizione di una planata equilibrata (alfa_B e delta_e di trim).
    /// </summary>
    /// <remarks>Input: modello, punto della planata, x_G [m] facoltativo. Output: come <see cref="Calcola"/>.</remarks>
    public static PuntoNeutro AlTrim(IModelloAerodinamico modello, PuntoPlanata punto, double? baricentroX = null)
    {
        ArgumentNullException.ThrowIfNull(punto);
        return Calcola(modello, punto.AlfaGradi, punto.DeflessioneGradi, baricentroX);
    }

    #endregion

    #region Controllo e riassunto del risultato

    /// <summary>Controlla il risultato. Output: problemi in italiano, vuoto se il punto neutro e affidabile.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!(Math.Abs(PendenzaPortanza) > 1e-9) || !double.IsFinite(PendenzaPortanza))
            problemi.Add("dCL/dalfa e nullo: il punto neutro non e definito.");
        if (!double.IsFinite(PendenzaMomento))
            problemi.Add("dCm/dalfa non e un numero.");
        if (!NelCampo)
            problemi.Add($"Le derivate in alfa_B = {AlfaGradi:0.##} gradi usano valori estrapolati fuori dai dati della tabella.");
        if (BaricentroX is double x && !double.IsFinite(x))
            problemi.Add("L'ascissa del baricentro non e un numero.");
        return problemi;
    }

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Neutral point at AoA {AlfaGradi:0.###} deg, elevator {DeflessioneGradi:0.###} deg: SM {MargineStatico * 100.0:0.##}% cref "
           + $"(x_NP - x_CG = {DistanzaDalBaricentro:0.####} m), CL_alpha {PendenzaPortanza:0.#####}/deg, Cm_alpha {PendenzaMomento:0.#####}/deg"
           + (PosizioneX is double x ? $", x_NP {x:0.####} m" : "");

    #endregion
}
