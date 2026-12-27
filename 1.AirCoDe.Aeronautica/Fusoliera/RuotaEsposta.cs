using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>
/// La parte di una ruota fissa che sta nell'aria, fuori dalla sua carenatura, e la resistenza che da.
/// </summary>
/// <remarks>
/// Input: nome; centro dell'asse in terna OpenVSP [m]; diametro e larghezza della gomma [m]; altezza della parte che resta fuori [m].
/// Output: area frontale esposta e area di resistenza D/q = CD * area frontale.
/// </remarks>
public sealed record RuotaEsposta(string Nome, Punto3D Centro, double Diametro, double Larghezza, double AltezzaEsposta)
{
    #region Resistenza

    /// <summary>CD della ruota sulla sua area frontale (larghezza per altezza).</summary>
    /// <remarks>
    /// 0.25 = ruota e gomma normali nella tabella di Raymer (component build-up); non si trova in letteratura una misura su una ruota mezza fuori
    /// dalla carenatura. Valori vicini: 0.13 con una carenatura intera, 0.31-0.35 per le ruote a disco del NACA 485. Il bozzo davanti non chiude
    /// la scia dietro la ruota, quindi non si prende il valore della ruota carenata. Intervallo plausibile 0.15-0.35: sull'MDM-01 sono +-0.00016
    /// di CD0. L'aria che entra ed esce dal vano non e compresa.
    /// </remarks>
    public const double CoefficienteFrontale = 0.25;

    /// <summary>Area frontale della parte esposta [m2].</summary>
    public double AreaFrontale => Larghezza * AltezzaEsposta;

    /// <summary>Area di resistenza D/q [m2]: divisa per Sref da il CD0 della ruota.</summary>
    public double AreaResistenza => CoefficienteFrontale * AreaFrontale;

    #endregion

    /// <summary>Riassunto leggibile.</summary>
    public override string ToString()
        => $"{Nome}: {AltezzaEsposta * 1000.0:0} mm out of the fairing, frontal area {AreaFrontale:0.0000} m2, D/q {AreaResistenza:0.00000} m2 (CD {CoefficienteFrontale})";
}
