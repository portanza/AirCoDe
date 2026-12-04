namespace AirCoDe2.Aeronautica.Diagnostica;

/// <summary>
/// Raccoglie i messaggi prodotti da un algoritmo geometrico durante l'esecuzione.
/// </summary>
/// <remarks>
/// Input: titolo breve e messaggio esteso per ogni segnalazione.
/// Output: nessun valore di ritorno, i messaggi vengono consegnati a chi implementa
/// l'interfaccia. Esiste per tenere gli algoritmi di AirCoDe2.Geometria indipendenti
/// da Grasshopper: in un componente l'implementazione inoltra a IDataAccess, in un
/// test raccoglie i messaggi in memoria.
/// </remarks>
public interface IDiagnostica
{
    /// <summary>
    /// Segnala una condizione che non impedisce il calcolo ma merita attenzione.
    /// </summary>
    /// <remarks>
    /// Input: titolo e messaggio. Output: nessuno.
    /// </remarks>
    void Avviso(string titolo, string messaggio);

    /// <summary>
    /// Segnala una condizione che impedisce di produrre un risultato valido.
    /// </summary>
    /// <remarks>
    /// Input: titolo e messaggio. Output: nessuno.
    /// </remarks>
    void Errore(string titolo, string messaggio);

    /// <summary>
    /// Segnala una informazione puramente descrittiva sull'esito del calcolo.
    /// </summary>
    /// <remarks>
    /// Input: titolo e messaggio. Output: nessuno.
    /// </remarks>
    void Nota(string titolo, string messaggio);
}
