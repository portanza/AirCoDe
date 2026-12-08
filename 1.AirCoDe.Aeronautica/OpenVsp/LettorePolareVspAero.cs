using System.Globalization;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Coefficienti globali di un caso VSPAERO, letti dal file .polar.
/// </summary>
/// <remarks>
/// Riferiti a Sref, cref, bref di VSPAERO; momenti attorno al punto Xcg, Ycg, Zcg del calcolo.
/// CDo e la stima di resistenza parassita di VSPAERO, CDi la resistenza indotta (dalla scia),
/// E il fattore di Oswald dell'ala, L/D = CLtot / CDtot.
/// </remarks>
public sealed record CoefficientiVspAero(
    double IncidenzaGradi,
    double Mach,
    double CL,
    double CDo,
    double CDi,
    double CD,
    double Efficienza,
    double FattoreOswald,
    double Cm);

/// <summary>
/// Legge il file .polar che VSPAERO scrive accanto al modello.
/// </summary>
/// <remarks>
/// Formato verificato su OpenVSP 3.57.1 (prova sull'MDM, 8 dic 2026): due righe di titolo,
/// poi la riga di intestazione che comincia con "Beta" (Beta Mach AoA Re/1e6 CLo CLi CLtot
/// CDo CDi CDtot ... L/D E ... CMytot ...), poi una riga di numeri per caso.
/// Le colonne si cercano per nome, non per posizione: se una versione futura ne aggiunge,
/// la lettura non si sposta.
/// </remarks>
public static class LettorePolareVspAero
{
    /// <summary>
    /// Legge l'ultimo caso del file.
    /// </summary>
    /// <remarks>
    /// Input: testo del file .polar. Output: coefficienti, oppure null se manca l'intestazione,
    /// una riga di dati o una delle colonne usate.
    /// </remarks>
    public static CoefficientiVspAero? Leggi(string testo)
    {
        string[] righe = testo.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        int indiceIntestazione = Array.FindIndex(righe, riga => riga.StartsWith("Beta ", StringComparison.Ordinal));
        if (indiceIntestazione < 0 || indiceIntestazione == righe.Length - 1)
            return null;

        string[] nomi = Campi(righe[indiceIntestazione]);
        string[] valori = Campi(righe[^1]);
        if (valori.Length != nomi.Length)
            return null;

        /* Nome della colonna -> valore. */
        Dictionary<string, double> colonne = [];
        for (int i = 0; i < nomi.Length; i++)
            if (double.TryParse(valori[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double valore))
                colonne[nomi[i]] = valore;

        string[] servono = ["AoA", "Mach", "CLtot", "CDo", "CDi", "CDtot", "L/D", "E", "CMytot"];
        if (servono.Any(nome => !colonne.ContainsKey(nome)))
            return null;

        return new CoefficientiVspAero(
            colonne["AoA"], colonne["Mach"], colonne["CLtot"], colonne["CDo"], colonne["CDi"],
            colonne["CDtot"], colonne["L/D"], colonne["E"], colonne["CMytot"]);
    }

    /// <summary>Divide una riga in campi separati da spazi (anche multipli).</summary>
    private static string[] Campi(string riga) => riga.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
