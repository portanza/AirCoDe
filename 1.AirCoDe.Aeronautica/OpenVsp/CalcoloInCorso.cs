namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Un calcolo lungo che continua in secondo piano anche se chi lo aspetta viene annullato.
/// </summary>
/// <remarks>
/// Serve ai componenti che lanciano VSPAERO. Grasshopper annulla la soluzione in corso ogni volta
/// che ne parte un'altra: succede anche rilasciando il pulsante Run. Se l'annullamento fermasse il
/// calcolo, con il pulsante non finirebbe mai; se il componente non lo ascoltasse, la tela
/// resterebbe ferma per minuti. Qui:
///   chi aspetta si libera subito quando la sua soluzione e annullata (<see cref="Attendi"/>);
///   la soluzione dopo, con la stessa chiave (stesso script), ritrova il calcolo e ne riceve il risultato;
///   con una chiave diversa il calcolo vecchio viene fermato e, solo quando e finito, parte il nuovo:
///   due calcoli non scrivono mai insieme gli stessi file.
/// Un risultato consegnato si dimentica: lo conserva il componente, e uno fallito si puo ripetere.
/// </remarks>
public sealed class CalcoloInCorso<T>
{
    private readonly object serratura = new();
    private string? chiaveAttuale;
    private Task<T>? lavoro;
    private CancellationTokenSource? arresto;

    /// <summary>Vero se il calcolo con questa chiave e in corso, o finito e non ancora consegnato.</summary>
    public bool Contiene(string chiave)
    {
        lock (serratura) return lavoro is not null && chiaveAttuale == chiave;
    }

    /// <summary>
    /// Aspetta il risultato del calcolo con questa chiave, avviandolo se non c'e.
    /// </summary>
    /// <remarks>
    /// Input: chiave che identifica gli ingressi, calcolo da eseguire (riceve il gettone che lo
    /// ferma), gettone di chi aspetta. Output: il risultato. Lancia OperationCanceledException se
    /// chi aspetta e annullato (il calcolo continua) o se il calcolo e stato fermato da
    /// <see cref="Ferma"/> o sostituito; ogni altra eccezione del calcolo risale com'e.
    /// </remarks>
    public T Attendi(string chiave, Func<CancellationToken, T> calcolo, CancellationToken attesa)
    {
        attesa.ThrowIfCancellationRequested();

        Task<T> mio;
        lock (serratura)
        {
            if (lavoro is null || chiaveAttuale != chiave)
            {
                Task<T>? precedente = lavoro;
                arresto?.Cancel();
                CancellationTokenSource nuovo = new();
                arresto = nuovo;
                chiaveAttuale = chiave;
                lavoro = Task.Run(() =>
                {
                    /* Il precedente e stato fermato: si aspetta che abbia lasciato i file. */
                    if (precedente is not null)
                        Task.WaitAny(precedente);
                    nuovo.Token.ThrowIfCancellationRequested();
                    return calcolo(nuovo.Token);
                });
            }

            mio = lavoro;
        }

        /* WaitAny e non Wait: le eccezioni del calcolo si leggono dopo, senza AggregateException. */
        Task.WaitAny([mio], attesa);

        lock (serratura)
        {
            if (ReferenceEquals(lavoro, mio))
            {
                lavoro = null;
                chiaveAttuale = null;
                arresto = null;
            }
        }

        return mio.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Ferma il calcolo in corso, se c'e; il suo risultato non verra consegnato.
    /// </summary>
    /// <remarks>Ritorna subito: un calcolo successivo aspetta comunque che questo sia finito.</remarks>
    public void Ferma()
    {
        lock (serratura)
        {
            arresto?.Cancel();
            chiaveAttuale = null;
        }
    }
}
