using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Velocita massima di progetto e velocita da non superare degli alianti, secondo la norma CS-22.
/// </summary>
/// <remarks>
/// Input: carico alare W/S in N/m2, CD minimo, fattore di carico limite positivo, densita dell'aria. Output: velocita in m/s.
/// CS 22.335(f), valore minimo di VD in km/h (EAS), con W/S in daN/m2:
///   categoria U, da veleggiamento: VD = 18 radice cubica di ((W/S) / CDmin);
///   categoria A, acrobatica: VD = 3.5 (W/S) + 200.
/// CS 22.1505: VNE non supera 0.9 VDF, la velocita dimostrata in volo, che a sua volta non supera VD. Qui VDF = VD, quindi VNE = 0.9 VD.
/// E la formula del progetto preliminare: per un velivolo che esiste vale il manuale di volo.
/// Non e la velocita della picchiata in candela, sqrt(2 (W/S) / (rho CD0)): quella non tiene conto della struttura.
/// </remarks>
public static class VelocitaMassime
{
    #region Categoria e velocita secondo la CS-22

    /// <summary>Fattore di carico limite positivo da cui un aliante e in categoria A (CS 22.337).</summary>
    public const double FattoreCaricoAcrobatico = 7.0;

    /// <summary>Rapporto massimo fra VNE e la velocita dimostrata in volo (CS 22.1505).</summary>
    public const double RapportoVneVdf = 0.9;

    /// <summary>true = categoria A, acrobatica; false = categoria U.</summary>
    public static bool Acrobatico(double fattoreCaricoPositivo) => fattoreCaricoPositivo >= FattoreCaricoAcrobatico;

    /// <summary>Velocita massima di progetto VD [m/s, EAS]: il minimo che la norma chiede.</summary>
    public static double Progetto(double caricoAlare, double cdMinimo, double fattoreCaricoPositivo)
    {
        double caricoDaN = caricoAlare / 10.0;
        double chilometriOra = Acrobatico(fattoreCaricoPositivo) ? 3.5 * caricoDaN + 200.0 : 18.0 * Math.Cbrt(caricoDaN / cdMinimo);
        return chilometriOra / 3.6;
    }

    /// <summary>VNE [m/s] alla densita data (TAS), come le altre velocita dei diagrammi.</summary>
    public static double DaNonSuperare(double caricoAlare, double cdMinimo, double fattoreCaricoPositivo, double densita)
        => RapportoVneVdf * Progetto(caricoAlare, cdMinimo, fattoreCaricoPositivo) * Math.Sqrt(CorrenteAsintotica.RhoLivelloMare / densita);

    #endregion
}
