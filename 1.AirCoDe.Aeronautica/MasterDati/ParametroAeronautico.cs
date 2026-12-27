namespace AirCoDe.Aeronautica.MasterDati;

/// <summary>
/// Rappresenta una riga del foglio 02_PARAMETRI del master dati AirCoDe.
/// </summary>
/// <remarks>
/// Input: valori letti dal workbook master, identificati tramite la colonna Codice.
/// Output: parametro aeronautico consultabile dal nucleo, dai componenti Grasshopper o da futuri adattatori.
/// </remarks>
public sealed class ParametroAeronautico
{
    #region Identificazione del parametro

    /// <summary>
    /// Riga del foglio da cui il parametro e stato letto, a base uno.
    /// </summary>
    /// <remarks>
    /// Serve a riscrivere il valore nella stessa riga senza doverla ricalcolare contando gli elementi,
    /// conteggio che si romperebbe in presenza di righe vuote nel foglio.
    /// </remarks>
    public int Riga { get; init; }

    public string Codice { get; init; } = string.Empty;

    public string? Sistema { get; init; }

    public string? Gruppo { get; init; }

    public string? Descrizione { get; init; }

    public string? Simbolo { get; init; }

    #endregion

    #region Valore e unita di misura

    public string? ValoreTesto { get; init; }

    public double? ValoreNumerico { get; init; }

    public string? Formula { get; init; }

    public string? Unita { get; init; }

    public string? Tipo { get; init; }

    #endregion

    #region Provenienza e uso

    public string? Fonte { get; init; }

    public string? Affidabilita { get; init; }

    public string? Revisione { get; init; }

    public string? UsatoDa { get; init; }

    public string? Note { get; init; }

    #endregion
}
