using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Polare equilibrata: parabola CD(CL) interpolata ai minimi quadrati sui punti di planata in trim.
/// </summary>
/// <remarks>
/// Input: coppie (CL, CD) delle planate equilibrate (delta_e di trim a ogni velocita), almeno 3
/// con CL diversi. Output: coefficienti di CD = c0 + c1 CL + c2 CL^2 e i dati della polare
/// parabolica equivalente (Raymer cap. 12.5, polare asimmetrica):
///   k = c2,   CLmd = -c1 / (2 c2),   CDmin = c0 - c1^2 / (4 c2)
/// perche c0 + c1 CL + c2 CL^2 = CDmin + k (CL - CLmd)^2.
/// Diversamente dalla polare a comandi fissi, questa comprende la resistenza di equilibramento
/// (coda e equilibratore cambiano con CL): e la polare che il velivolo vola davvero.
///
/// Metodo: minimi quadrati ordinari su CD, con CL centrato sulla media (x = CL - media) per
/// non peggiorare il condizionamento delle equazioni normali; poi si torna a CL:
///   c2 = d2,  c1 = d1 - 2 d2 m,  c0 = d0 - d1 m + d2 m^2   (CD = d0 + d1 x + d2 x^2).
/// Il fit vale nell'intervallo di CL dei punti (<see cref="CLMinimo"/> - <see cref="CLMassimo"/>):
/// fuori e un'estrapolazione.
/// </remarks>
public sealed record PolareEquilibrata(
    /* Coefficiente c0 di CD = c0 + c1 CL + c2 CL^2. */
    double C0,
    /* Coefficiente c1. */
    double C1,
    /* Coefficiente c2. */
    double C2,
    /* Numero dei punti interpolati. */
    int NumeroPunti,
    /* Scarto quadratico medio del fit su CD. */
    double ScartoQuadraticoMedio,
    /* CL minimo dei punti interpolati. */
    double CLMinimo,
    /* CL massimo dei punti interpolati. */
    double CLMassimo)
{
    #region Grandezze della polare parabolica

    /// <summary>Coefficiente di resistenza indotta (e di equilibramento) k = c2.</summary>
    public double K => C2;

    /// <summary>CL di resistenza minima CLmd = -c1 / (2 c2).</summary>
    public double CLResistenzaMinima => -C1 / (2.0 * C2);

    /// <summary>Resistenza minima CDmin = c0 - c1^2 / (4 c2).</summary>
    public double CDmin => C0 - C1 * C1 / (4.0 * C2);

    /// <summary>CD del fit al CL dato.</summary>
    public double CD(double cl) => C0 + C1 * cl + C2 * cl * cl;

    #endregion

    #region Fit ai minimi quadrati sui punti in trim

    /// <summary>
    /// Interpola la parabola sulle coppie (CL, CD).
    /// </summary>
    /// <remarks>
    /// Input: coppie (CL, CD) finite. Output: il fit. Lancia ArgumentException se ci sono meno di
    /// 3 punti o se i CL non bastano a definire una parabola (equazioni normali singolari).
    /// Il senso fisico (c2 &gt; 0, CDmin &gt; 0) lo controlla <see cref="Valida"/>.
    /// </remarks>
    public static PolareEquilibrata Interpola(IEnumerable<(double CL, double CD)> punti)
    {
        ArgumentNullException.ThrowIfNull(punti);
        (double CL, double CD)[] elenco = [.. punti.Where(punto => double.IsFinite(punto.CL) && double.IsFinite(punto.CD))];
        if (elenco.Length < 3)
            throw new ArgumentException($"Servono almeno 3 punti in trim per la polare equilibrata (ce ne sono {elenco.Length}).", nameof(punti));

        double media = elenco.Average(punto => punto.CL);
        /* Somme delle equazioni normali: s_n = somma di x^n, t_n = somma di x^n CD, con x = CL - media, x2 = x^2. */
        double s0 = elenco.Length, s1 = 0, s2 = 0, s3 = 0, s4 = 0, t0 = 0, t1 = 0, t2 = 0;
        foreach (var (cl, cd) in elenco)
        {
            double x = cl - media, x2 = x * x;
            s1 += x; s2 += x2; s3 += x2 * x; s4 += x2 * x2;
            t0 += cd; t1 += x * cd; t2 += x2 * cd;
        }

        /* Equazioni normali [s0 s1 s2; s1 s2 s3; s2 s3 s4] d = [t0 t1 t2], regola di Cramer.
           Determinante della matrice 3x3 [a b c; d e f; g h i]. */
        double Determinante(double a, double b, double c, double d, double e, double f, double g, double h, double i)
            => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        double determinante = Determinante(s0, s1, s2, s1, s2, s3, s2, s3, s4);
        double scala = s0 * s2 * s4;
        if (!(Math.Abs(determinante) > 1e-12 * scala) || !double.IsFinite(determinante))
            throw new ArgumentException("I CL dei punti in trim non bastano a definire una parabola (servono almeno 3 CL diversi).", nameof(punti));

        double d0 = Determinante(t0, s1, s2, t1, s2, s3, t2, s3, s4) / determinante;
        double d1 = Determinante(s0, t0, s2, s1, t1, s3, s2, t2, s4) / determinante;
        double d2 = Determinante(s0, s1, t0, s1, s2, t1, s2, s3, t2) / determinante;

        double c2 = d2, c1 = d1 - 2.0 * d2 * media, c0 = d0 - d1 * media + d2 * media * media;
        double scarto = Math.Sqrt(elenco.Average(punto =>
        {
            double residuo = punto.CD - (c0 + c1 * punto.CL + c2 * punto.CL * punto.CL);
            return residuo * residuo;
        }));
        return new PolareEquilibrata(c0, c1, c2, elenco.Length, scarto, elenco.Min(punto => punto.CL), elenco.Max(punto => punto.CL));
    }

    /// <summary>
    /// Interpola la parabola sui punti AMMISSIBILI di una curva di planate equilibrate.
    /// </summary>
    /// <remarks>Input: punti della curva (i non ammissibili si scartano). Output e eccezioni come <see cref="Interpola"/>.</remarks>
    public static PolareEquilibrata DaPlanate(IEnumerable<PuntoPlanata> punti)
    {
        ArgumentNullException.ThrowIfNull(punti);
        return Interpola(punti.Where(punto => punto.Ammissibile).Select(punto => (punto.CL, punto.CD)));
    }

    #endregion

    #region Controllo del fit e polare parabolica equivalente

    /// <summary>Controlla il senso fisico del fit. Output: problemi in italiano, vuoto se la polare e usabile.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (NumeroPunti < 3) problemi.Add("Servono almeno 3 punti in trim.");
        if (!(C2 > 0.0)) problemi.Add($"c2 = {C2:0.#####e+0} non positivo: CD non cresce con CL^2, la polare non e una parabola utilizzabile.");
        else if (!(CDmin > 0.0)) problemi.Add($"CDmin = {CDmin:0.#####} non positivo: il fit non ha senso fisico.");
        return problemi;
    }

    /// <summary>
    /// Polare parabolica equivalente al fit, per i diagrammi.
    /// </summary>
    /// <remarks>
    /// Input: CLmax (stallo, dato assegnato), carico alare W/S [N/m2], densita [kg/m3], allungamento
    /// facoltativo (solo per il fattore di Oswald equivalente). Output:
    /// <see cref="PolareParabolica.DaCoefficienti"/> con CDmin, k e CLmd del fit.
    /// Lancia ArgumentException se il fit non ha senso fisico (<see cref="Valida"/>) o se CLmax non
    /// supera CLmd.
    /// </remarks>
    public PolareParabolica Polare(double clMax, double caricoAlare, double densita, double allungamento = double.NaN)
    {
        IReadOnlyList<string> problemi = Valida();
        if (problemi.Count > 0) throw new ArgumentException("Polare equilibrata non valida: " + string.Join(" ", problemi));
        return PolareParabolica.DaCoefficienti(CDmin, K, clMax, CLResistenzaMinima, caricoAlare, densita, allungamento);
    }

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => FormattableString.Invariant($"Trimmed polar fit on {NumeroPunti} points (CL {CLMinimo:0.###} - {CLMassimo:0.###}): CD = {C0:0.000000} {C1:+0.000000;-0.000000} CL {C2:+0.000000;-0.000000} CL^2; ")
           + FormattableString.Invariant($"CDmin {CDmin:0.000000} at CL {CLResistenzaMinima:0.####}, k {K:0.000000}, rms {ScartoQuadraticoMedio:0.0e+0}");
}
