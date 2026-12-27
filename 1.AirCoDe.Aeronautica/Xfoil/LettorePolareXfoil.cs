using System.Globalization;
using System.Text.RegularExpressions;

namespace AirCoDe.Aeronautica.Xfoil;

/// <summary>
/// Legge il file di una polare scritto da XFOIL (comando PACC).
/// </summary>
/// <remarks>
/// Input: testo del file e nome del profilo. Output: polare con i punti in ordine di incidenza, o null se non c'e
/// nessun punto valido. Colonne: alpha CL CD CDp CM Top_Xtr Bot_Xtr. Si scartano le righe con asterischi (numeri che
/// non stanno nella colonna) e i punti con resistenza nulla o negativa, soluzioni false che XFOIL a volte accetta.
/// </remarks>
public static class LettorePolareXfoil
{
    private static readonly Regex Condizioni = new(@"Re\s*=\s*([\d.]+)\s*e\s*(\d+)\s+Ncrit\s*=\s*([\d.]+)", RegexOptions.Compiled);

    /// <summary>Legge la polare; null se il testo non ha intestazione o punti validi.</summary>
    public static PolareProfilo? Leggi(string testo, string nome)
    {
        Match condizioni = Condizioni.Match(testo);
        if (!condizioni.Success)
            return null;
        double reynolds = Numero(condizioni.Groups[1].Value) * Math.Pow(10.0, Numero(condizioni.Groups[2].Value));
        double ncrit = Numero(condizioni.Groups[3].Value);

        List<PuntoPolareProfilo> punti = [];
        foreach (string riga in testo.Split('\n'))
        {
            string[] campi = riga.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (campi.Length < 7)
                continue;
            double[] valori = [.. campi.Take(7).Select(Numero)];
            if (valori.All(double.IsFinite) && valori[2] > 0.0)
                punti.Add(new PuntoPolareProfilo(valori[0], valori[1], valori[2], valori[3], valori[4], valori[5], valori[6]));
        }

        /* Un'incidenza ripetuta vale una volta sola: l'ultima calcolata. */
        PuntoPolareProfilo[] ordinati = [.. punti.GroupBy(punto => Math.Round(punto.AlfaGradi, 3)).Select(gruppo => gruppo.Last()).OrderBy(punto => punto.AlfaGradi)];
        return ordinati.Length == 0 ? null : new PolareProfilo(nome, reynolds, ncrit, ordinati);
    }

    /// <summary>Numero del file, o NaN se la riga contiene altro.</summary>
    private static double Numero(string testo)
        => double.TryParse(testo, NumberStyles.Float, CultureInfo.InvariantCulture, out double valore) ? valore : double.NaN;
}
