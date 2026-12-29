using System.Globalization;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Legge i risultati che lo script di <see cref="ScrittoreScriptVspAero"/> stampa.
/// </summary>
/// <remarks>
/// Input: tutto il testo stampato da vspscript (anche le righe di OpenVSP e di VSPAERO).
/// Output: <see cref="RisultatoCaricoApertura"/>, oppure null se mancano CL o le stazioni.
/// Si considerano solo le righe che iniziano con il prefisso: il resto e il diario del solutore.
/// I numeri hanno il punto decimale (AngelScript), quindi si leggono con la cultura invariante.
/// </remarks>
public static class LettoreUscitaVspAero
{
    #region Lettura del carico in apertura dall'uscita di VSPAERO

    /// <summary>
    /// Estrae CL e stazioni dall'uscita.
    /// </summary>
    /// <remarks>
    /// Input: uscita di vspscript. Righe "AIRCODE;LOAD;Yavg;cl;cdi" oppure estese
    /// "AIRCODE;LOAD;Yavg;cl;cdi;VortexSheet;Xavg;Zavg;dSpan;dArea;cd", seguite da ";cx;cy;cz" e
    /// da ";cmx;cmy;cmz" e ";cdo" se VSPAERO le da.
    /// Output: risultato con le stazioni ordinate per Y crescente,
    /// oppure null. Le righe illeggibili (per esempio "nan") si saltano.
    /// </remarks>
    public static RisultatoCaricoApertura? Leggi(string uscita)
    {
        double? coefficientePortanza = null;
        double? cordaRiferimento = null;
        List<StazioneCarico> stazioni = [];

        foreach (string riga in uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            /* Riga stampata da VSPAERO all'avvio: "Setting Cref to: 0.881500". */
            const string RigaCref = "Setting Cref to:";
            if (riga.StartsWith(RigaCref, StringComparison.Ordinal) && Numero(riga[RigaCref.Length..].Trim(), out double cordaLetta))
                cordaRiferimento = cordaLetta;

            string[] campi = riga.Split(';');
            if (campi.Length < 3 || campi[0] != ScrittoreScriptVspAero.Prefisso)
                continue;

            switch (campi[1])
            {
                case "CL" when Numero(campi[2], out double portanzaLetta):
                    coefficientePortanza = portanzaLetta;
                    break;

                case "LOAD" when LeggiStriscia(campi.AsSpan(2)) is { } striscia:
                    stazioni.Add(striscia);
                    break;
            }
        }

        if (coefficientePortanza is null || stazioni.Count == 0)
            return null;

        return new RisultatoCaricoApertura(coefficientePortanza.Value, [.. stazioni.OrderBy(stazione => stazione.Y)], cordaRiferimento);
    }

    #endregion

    #region Lettura di una striscia

    /// <summary>
    /// Legge una striscia dai campi stampati dallo script.
    /// </summary>
    /// <remarks>
    /// Input: campi "Yavg;cl;cdi", facoltativi ";VortexSheet;Xavg;Zavg;dSpan;dArea;cd", ";cx;cy;cz", ";cmx;cmy;cmz", ";cdo".
    /// Output: striscia, con i soli campi che ci sono; null se i primi tre non sono numeri.
    /// </remarks>
    internal static StazioneCarico? LeggiStriscia(ReadOnlySpan<string> campi)
    {
        if (campi.Length < 3 || !Numero(campi[0], out double y) || !Numero(campi[1], out double cl) || !Numero(campi[2], out double cdi))
            return null;
        if (campi.Length < 9
            || !Numero(campi[3], out double foglio) || !Numero(campi[4], out double x) || !Numero(campi[5], out double z)
            || !Numero(campi[6], out double larghezza) || !Numero(campi[7], out double area) || !Numero(campi[8], out double cd))
            return new StazioneCarico(y, cl, cdi);

        return new StazioneCarico(y, cl, cdi, (int)Math.Round(foglio), x, z, larghezza, area, cd,
            campi.Length >= 12 && Numero(campi[9], out double cx) && Numero(campi[10], out double cy) && Numero(campi[11], out double cz)
                ? new Vettore3D(cx, cy, cz) : null,
            /* VSPAERO divide il momento per la corda della striscia (area / larghezza), non per cref. */
            campi.Length >= 15 && larghezza > 0.0
                && Numero(campi[12], out double cmx) && Numero(campi[13], out double cmy) && Numero(campi[14], out double cmz)
                ? new Vettore3D(cmx, cmy, cmz) * (area * area / larghezza) : null,
            campi.Length >= 16 && Numero(campi[15], out double cdo) ? cdo : null);
    }

    #endregion

    #region Lettura dei numeri di una riga, comune a tutti i lettori dell'uscita

    /// <summary>Legge un numero con il punto decimale; false se non e un numero finito.</summary>
    internal static bool Numero(string testo, out double valore)
        => double.TryParse(testo, NumberStyles.Float, CultureInfo.InvariantCulture, out valore) && double.IsFinite(valore);

    /// <summary>Legge <paramref name="quanti"/> numeri a partire dal campo <paramref name="primo"/>; null se uno non e un numero finito.</summary>
    internal static double[]? Numeri(string[] campi, int primo, int quanti)
    {
        double[] valori = new double[quanti];
        for (int i = 0; i < quanti; i++)
            if (!Numero(campi[primo + i], out valori[i]))
                return null;
        return valori;
    }

    #endregion
}
