using System.Collections.Generic;

namespace AirCoDe2.Aeronautica.Diagnostica;

/// <summary>
/// Implementazione di <see cref="IDiagnostica"/> che accumula i messaggi in memoria.
/// </summary>
/// <remarks>
/// Input: le chiamate ad Avviso, Errore e Nota fatte dagli algoritmi.
/// Output: le tre liste di messaggi raccolti, piu la segnalazione se sono presenti errori.
/// Serve per collaudare gli algoritmi geometrici senza avviare Rhino e senza Grasshopper.
/// </remarks>
public sealed class DiagnosticaRaccolta : IDiagnostica
{
    private readonly List<(string Titolo, string Messaggio)> avvisi = new();

    private readonly List<(string Titolo, string Messaggio)> errori = new();

    private readonly List<(string Titolo, string Messaggio)> note = new();

    /// <summary>Avvisi raccolti, nell'ordine in cui sono stati segnalati.</summary>
    public IReadOnlyList<(string Titolo, string Messaggio)> Avvisi => avvisi;

    /// <summary>Errori raccolti, nell'ordine in cui sono stati segnalati.</summary>
    public IReadOnlyList<(string Titolo, string Messaggio)> Errori => errori;

    /// <summary>Note raccolte, nell'ordine in cui sono state segnalate.</summary>
    public IReadOnlyList<(string Titolo, string Messaggio)> Note => note;

    /// <summary>Indica se durante il calcolo e stato segnalato almeno un errore.</summary>
    public bool HaErrori => errori.Count > 0;

    /// <inheritdoc />
    public void Avviso(string titolo, string messaggio) => avvisi.Add((titolo, messaggio));

    /// <inheritdoc />
    public void Errore(string titolo, string messaggio) => errori.Add((titolo, messaggio));

    /// <inheritdoc />
    public void Nota(string titolo, string messaggio) => note.Add((titolo, messaggio));
}
