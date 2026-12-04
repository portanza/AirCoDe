using System.IO;
using AirCoDe2.Aeronautica.Diagnostica;

namespace AirCoDe2.Aeronautica.MasterDati;

/// <summary>
/// Controlli di validita condivisi da chi accede al master dati Excel.
/// </summary>
/// <remarks>
/// Input: percorso del workbook e codice del parametro, piu il canale di diagnostica.
/// Output: true se l'accesso puo procedere, false con l'errore gia segnalato. Esiste per
/// non ripetere gli stessi controlli nella lettura e nella scrittura del master.
/// </remarks>
public static class GuardiaMasterDati
{
    /// <summary>
    /// Verifica che il workbook esista e che il codice parametro sia valorizzato.
    /// </summary>
    /// <remarks>
    /// Input: percorso del file, codice del parametro e canale di diagnostica.
    /// Output: true se entrambi sono utilizzabili, false con l'errore segnalato.
    /// </remarks>
    public static bool ProvaValidaAccesso(string? percorsoWorkbook, string? codiceParametro, IDiagnostica diagnostica)
    {
        if (string.IsNullOrWhiteSpace(percorsoWorkbook) || !File.Exists(percorsoWorkbook))
        {
            diagnostica.Errore("Percorso non valido", $"Il file master non esiste: {percorsoWorkbook}");
            return false;
        }

        if (string.IsNullOrWhiteSpace(codiceParametro))
        {
            diagnostica.Errore("Codice mancante", "Il codice parametro non puo essere vuoto.");
            return false;
        }

        return true;
    }
}
