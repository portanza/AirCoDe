namespace AirCoDe2.Aeronautica.Diagnostica;

/// <summary>
/// Raccoglie i messaggi prodotti da un algoritmo durante l'esecuzione.
/// </summary>
/// <remarks>
/// Input: titolo breve e messaggio esteso per ogni segnalazione.
/// Output: nessun valore di ritorno, i messaggi vengono consegnati a chi implementa
/// l'interfaccia. Esiste per tenere il dominio e gli algoritmi geometrici indipendenti da
/// Grasshopper: senza di lei questi progetti dovrebbero referenziare Grasshopper2 solo per
/// segnalare un avviso.
/// </remarks>
public interface IDiagnostica
{
    /// <summary>
    /// Segnala una condizione che non impedisce il calcolo ma merita attenzione.
    /// </summary>
    /// <remarks>Input: titolo e messaggio. Output: nessuno.</remarks>
    void Avviso(string titolo, string messaggio);

    /// <summary>
    /// Segnala una condizione che impedisce di produrre un risultato valido.
    /// </summary>
    /// <remarks>Input: titolo e messaggio. Output: nessuno.</remarks>
    void Errore(string titolo, string messaggio);
}
