using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Quanto comando serve per annullare il momento residuo, e se la corsa basta.
/// </summary>
/// <remarks>Angoli in gradi, positivi con il bordo d'uscita in basso (alettone: quello destro).</remarks>
public sealed record ComandoVerificato(string Nome, TipoSuperficieMobile Tipo, double AttualeGradi, double NecessariaGradi, double MassimaGradi)
{
    /// <summary>Parte della corsa che serve: oltre 1 il comando non basta.</summary>
    public double Impegno => Math.Abs(NecessariaGradi) / MassimaGradi;

    /// <summary>
    /// Di quante volte deve crescere almeno il prodotto superficie mobile per braccio.
    /// </summary>
    /// <remarks>Il momento di un comando va con superficie, braccio e deflessione: cio che manca alla corsa lo danno le altre due.</remarks>
    public double Ingrandimento => Math.Max(1.0, Impegno);

    public bool Basta => Impegno <= 1.0;
}

/// <summary>
/// Verifica dei comandi in un assetto: alettone per il rollio, equilibratore per il beccheggio, timone per l'imbardata.
/// </summary>
public static class VerificaComandi
{
    #region Deflessioni che annullano il momento residuo

    private const double GradiPerRadiante = 180.0 / Math.PI;

    /// <summary>
    /// Deflessioni dei comandi che annullano il momento residuo attorno al baricentro, ad assetto fermo.
    /// </summary>
    /// <remarks>
    /// Input: momento residuo [N m] in assi corpo (rollio, beccheggio, imbardata), inerzia compresa; derivate di VSPAERO, che hanno
    /// una colonna per comando [1/rad]; comandi con la deflessione attuale; q S [N], bref e cref [m].
    /// Equazioni: per ogni asse, somma dC/d(delta) (delta - delta attuale) q S l = - residuo. I comandi si influenzano (l'alettone
    /// imbarda, il timone rolla), quindi si risolvono insieme.
    /// Output: un comando per tipo, il primo che si trova; vuoto se mancano le derivate o se i comandi non bastano a decidere gli assi.
    /// Ipotesi: effetti lineari con la deflessione (buona fin verso 15-20 gradi; oltre, il comando vero rende meno).
    /// </remarks>
    public static IReadOnlyList<ComandoVerificato> Calcola(Vettore3D momentoResiduo, DerivateStabilitaVspAero derivate, IEnumerable<SuperficieMobile> comandi,
        double pressionePerSuperficie, double apertura, double corda)
    {
        /* Coefficienti attorno agli assi di OpenVSP (x verso coda, z in alto): in assi corpo rollio e imbardata cambiano segno. */
        (TipoSuperficieMobile Tipo, string Coefficiente, double Lunghezza, double Residuo)[] assi =
        [
            (TipoSuperficieMobile.Aileron, "CMx", -apertura, momentoResiduo.X),
            (TipoSuperficieMobile.Elevator, "CMy", corda, momentoResiduo.Y),
            (TipoSuperficieMobile.Rudder, "CMz", -apertura, momentoResiduo.Z),
        ];
        SuperficieMobile[] tutti = [.. comandi];
        var presenti = assi.Select(asse => (Asse: asse, Comando: tutti.FirstOrDefault(comando => comando.Tipo == asse.Tipo)))
            .Where(coppia => coppia.Comando is not null).Select(coppia => (coppia.Asse, Comando: coppia.Comando!)).ToArray();
        if (presenti.Length == 0)
            return [];

        double[,] effetti = new double[presenti.Length, presenti.Length];
        for (int riga = 0; riga < presenti.Length; riga++)
            for (int colonna = 0; colonna < presenti.Length; colonna++)
            {
                if (derivate.Valore(presenti[riga].Asse.Coefficiente, presenti[colonna].Comando.Nome) is not double derivata)
                    return [];
                effetti[riga, colonna] = derivata * pressionePerSuperficie * presenti[riga].Asse.Lunghezza;
            }
        if (SolutoreAssetto.SistemaLineare(effetti, [.. presenti.Select(coppia => -coppia.Asse.Residuo)]) is not { } variazioni)
            return [];

        return [.. presenti.Select((coppia, i) => new ComandoVerificato(coppia.Comando.Nome, coppia.Comando.Tipo, coppia.Comando.DeflessioneGradi,
            coppia.Comando.DeflessioneGradi + variazioni[i] * GradiPerRadiante, coppia.Comando.DeflessioneMassimaGradi))];
    }

    #endregion
}
