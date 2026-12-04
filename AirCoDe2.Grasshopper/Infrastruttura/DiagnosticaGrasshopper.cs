using AirCoDe2.Aeronautica.Diagnostica;
using Grasshopper2.Components;

namespace AirCoDe2.Infrastruttura;

/// <summary>
/// Inoltra i messaggi degli algoritmi geometrici ai canali di segnalazione di Grasshopper 2.
/// </summary>
/// <remarks>
/// Input: l'oggetto IDataAccess della soluzione in corso.
/// Output: ogni avviso, errore o nota diventa rispettivamente AddWarning, AddError o
/// AddRemark sul componente. E l'unico punto in cui lo strato geometrico incontra
/// Grasshopper, cosi gli algoritmi restano riutilizzabili e collaudabili altrove.
/// </remarks>
internal sealed class DiagnosticaGrasshopper : IDiagnostica
{
    private readonly IDataAccess accesso;

    /// <summary>
    /// Crea l'adattatore sopra l'accesso ai dati di una soluzione Grasshopper 2.
    /// </summary>
    /// <remarks>
    /// Input: accesso ai dati del componente. Output: istanza pronta all'uso.
    /// </remarks>
    internal DiagnosticaGrasshopper(IDataAccess accesso) => this.accesso = accesso;

    /// <inheritdoc />
    public void Avviso(string titolo, string messaggio) => accesso.AddWarning(titolo, messaggio);

    /// <inheritdoc />
    public void Errore(string titolo, string messaggio) => accesso.AddError(titolo, messaggio);

    /// <inheritdoc />
    public void Nota(string titolo, string messaggio) => accesso.AddRemark(titolo, messaggio);
}
