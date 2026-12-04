using System.Collections.Generic;

namespace AirCoDe2.Aeronautica.MasterDati;

/// <summary>
/// Descrive la scrittura di un singolo parametro nel master dati Excel.
/// </summary>
/// <remarks>
/// Input: percorso del workbook, codice del parametro, valore nelle unita del modello
/// e metadati di tracciabilita. <see cref="Scrivi"/> a false richiede la sola anteprima.
/// Output: valore immutabile passato a <see cref="ServizioScritturaParametro"/>.
/// </remarks>
public sealed record RichiestaScritturaParametro(
    string PercorsoWorkbook,
    string CodiceParametro,
    double Valore,
    string UnitaModello,
    string CodiceFonte,
    string Affidabilita,
    string? Revisione,
    string? Nota,
    bool Scrivi);

/// <summary>
/// Stato finale di una richiesta di scrittura sul master dati.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="ServizioScritturaParametro"/>.
/// Output: diario riga per riga dell'operazione, valore presente prima della scrittura,
/// indicazione se il file e stato davvero modificato ed etichetta sintetica di stato.
/// </remarks>
public sealed record EsitoScritturaParametro(
    IReadOnlyList<string> Diario,
    string? ValorePrecedente,
    bool Scritto,
    string Stato)
{
    /// <summary>Esito di una richiesta che non ha potuto nemmeno iniziare.</summary>
    /// <remarks>Input: nessuno. Output: esito vuoto con stato "errore".</remarks>
    public static EsitoScritturaParametro Fallito() =>
        new([], null, false, "errore");
}
