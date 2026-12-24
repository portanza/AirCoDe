using AirCoDe.Aeronautica.Ali;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Esito dell'esecuzione di uno script OpenVSP.
/// </summary>
/// <remarks>Riuscita: true se il processo e terminato con codice 0 entro il tempo. Uscita: testo stampato.</remarks>
public sealed record EsitoVspScript(bool Riuscita, int CodiceUscita, string Uscita);

/// <summary>
/// Esegue uno script con vspscript.exe, il programma a riga di comando di OpenVSP.
/// </summary>
/// <remarks>
/// Input: cartella di installazione di OpenVSP, percorso dello script, tempo massimo.
/// Output: <see cref="EsitoVspScript"/>. Comando: vspscript -script file.vspscript
/// (Rob McDonald, gruppo openvsp). Non apre finestre: OpenVSP resta un prerequisito che
/// l'utente installa, AirCoDe non lo ridistribuisce (licenza NOSA 1.3).
/// </remarks>
public static class EsecutoreVspScript
{
    #region Esecuzione di vspscript

    /// <summary>Nome del programma a riga di comando di OpenVSP su Windows.</summary>
    public const string NomeEseguibile = "vspscript.exe";

    /// <summary>
    /// Esegue lo script e aspetta che finisca.
    /// </summary>
    /// <remarks>
    /// Input: cartella che contiene vspscript.exe, script da eseguire, secondi massimi, gettone di
    /// annullamento. Output: esito con il testo stampato da OpenVSP. La cartella di lavoro e quella
    /// dello script, cosi i percorsi relativi scritti nello script partono da li.
    /// Con l'annullamento chiude vspscript e il vspaero che ha avviato, e lancia
    /// OperationCanceledException (<see cref="EsecutoreProcesso"/>).
    /// </remarks>
    public static EsitoVspScript Esegui(string cartellaOpenVsp, string percorsoScript, int secondiMassimi = 120,
        CancellationToken annullamento = default)
    {
        if (string.IsNullOrWhiteSpace(cartellaOpenVsp))
            return new EsitoVspScript(false, -1, "Serve la cartella di installazione di OpenVSP (ingresso OpenVSP Folder).");

        string eseguibile = Path.Combine(cartellaOpenVsp, NomeEseguibile);
        if (!File.Exists(eseguibile))
            return new EsitoVspScript(false, -1, $"{NomeEseguibile} non trovato in {cartellaOpenVsp}.");

        return EsecutoreProcesso.Esegui(eseguibile, ["-script", percorsoScript],
            Path.GetDirectoryName(Path.GetFullPath(percorsoScript)) ?? "", secondiMassimi, annullamento);
    }

    /// <summary>
    /// Scrive lo script e lo esegue, da solo sui file del modello.
    /// </summary>
    /// <remarks>
    /// Input: cartella di OpenVSP, percorso e testo dello script, percorso del modello (.vsp3) che lo script
    /// scrive, file di un calcolo precedente da cancellare e file da leggere alla fine (o null), secondi
    /// massimi, gettone. Output: esito e testo del file da leggere (null se non c'e o se il calcolo non e riuscito). Tutto
    /// avviene con la riserva di <see cref="CartellaEsclusiva"/>: un altro componente non puo sovrascrivere i file prima
    /// che siano letti. I problemi di disco diventano un esito non riuscito, con il messaggio.
    /// </remarks>
    public static (EsitoVspScript Esito, string? Letto) ScriviEdEsegui(string cartellaOpenVsp, string percorsoScript, string testo,
        string percorsoModello, string? daLeggere, int secondiMassimi, CancellationToken annullamento)
    {
        try
        {
            using IDisposable riserva = CartellaEsclusiva.Riserva(percorsoModello, annullamento);
            foreach (string percorso in new[] { percorsoScript, percorsoModello })
                if (Path.GetDirectoryName(Path.GetFullPath(percorso)) is string cartella)
                    Directory.CreateDirectory(cartella);
            File.WriteAllText(percorsoScript, testo);
            /* Via il file del calcolo precedente: se questo non lo scrive, non si legge quello vecchio. */
            if (daLeggere is not null)
                CartellaEsclusiva.Elimina(daLeggere);
            EsitoVspScript esito = Esegui(cartellaOpenVsp, percorsoScript, secondiMassimi, annullamento);
            if (!esito.Riuscita || daLeggere is null || !File.Exists(daLeggere))
                return (esito, null);

            /* Un file che non si legge non deve nascondere l'esito e il diario del calcolo. */
            try { return (esito, File.ReadAllText(daLeggere)); }
            catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException)
            {
                return (esito with { Uscita = $"{esito.Uscita}{Environment.NewLine}{Path.GetFileName(daLeggere)} non letto: {eccezione.Message}" }, null);
            }
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return (new EsitoVspScript(false, -1, $"File del calcolo: {eccezione.Message}"), null);
        }
    }

    /// <summary>
    /// Processori contati per ogni calcolo VSPAERO. Ne usa 4 (NCPU di VSPAEROSweep) ma non sempre tutti: misurato su 16
    /// processori, 5 calcoli insieme finiscono prima (45 s) di 4 e poi 1 (56 s); uno alla volta 98 s.
    /// </summary>
    private const int ProcessoriPerCalcolo = 3;

    /// <summary>
    /// Esegue la polare: gli sweep delle deflessioni insieme, ognuno con il suo script e i suoi file.
    /// </summary>
    /// <remarks>
    /// Input: cartella di OpenVSP, script della polare, secondi massimi per ogni sweep, gettone, sweep contemporanei (null = quanti ne
    /// stanno nei processori del computer, a gruppi di <see cref="ProcessoriPerCalcolo"/>). Output: esito con il testo di
    /// tutti gli sweep, quelli non riusciti in fondo; non riuscito, con il codice del primo errore, se uno non e riuscito.
    /// VSPAERO risolve gli stessi casi con gli stessi dati, un processo per sweep come farebbe uno script solo: i
    /// risultati non cambiano, cambia l'attesa.
    /// </remarks>
    public static EsitoVspScript EseguiPolare(string cartellaOpenVsp, ScriptPolareVspAero polare, int secondiMassimi,
        CancellationToken annullamento, int? contemporanei = null)
    {
        if (polare.Parti.Count == 0)
            return ScriviEdEsegui(cartellaOpenVsp, polare.PercorsoScript, polare.Testo, polare.PercorsoVsp3, null, secondiMassimi, annullamento).Esito;

        int insieme = Math.Clamp(contemporanei ?? Environment.ProcessorCount / ProcessoriPerCalcolo, 1, polare.Parti.Count);
        EsitoVspScript[] esiti = new EsitoVspScript[polare.Parti.Count];
        /* Un filo per sweep, non il gruppo di fili comune: aspettano un programma e lo terrebbero occupato. */
        using SemaphoreSlim posti = new(insieme);
        Task[] lavori = [.. polare.Parti.Select((parte, i) => Task.Factory.StartNew(() =>
        {
            posti.Wait(annullamento);
            try { esiti[i] = ScriviEdEsegui(cartellaOpenVsp, parte.PercorsoScript, parte.Testo, parte.PercorsoVsp3, null, secondiMassimi, annullamento).Esito; }
            finally { posti.Release(); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];

        try { Task.WaitAll(lavori); }
        catch (AggregateException eccezione)
        {
            annullamento.ThrowIfCancellationRequested();
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(eccezione.InnerExceptions[0]).Throw();
        }

        return new EsitoVspScript(esiti.All(esito => esito.Riuscita), esiti.FirstOrDefault(esito => !esito.Riuscita)?.CodiceUscita ?? 0,
            string.Join(Environment.NewLine, esiti.OrderByDescending(esito => esito.Riuscita).Select(esito => esito.Uscita)));
    }

    #endregion

    #region Impronte dei programmi e dei profili

    /// <summary>
    /// Impronta dei programmi di OpenVSP: cambia quando OpenVSP viene aggiornato nella stessa cartella.
    /// </summary>
    /// <remarks>Input: cartella di OpenVSP. Output: nome, ora di scrittura e lunghezza di vspscript e vspaero, una riga ciascuno.</remarks>
    public static string ImprontaProgrammi(string cartellaOpenVsp)
        => string.Join("\n", new[] { NomeEseguibile, "vspaero.exe" }.Select(nome => ImprontaFile(Path.Combine(cartellaOpenVsp ?? "", nome))));

    /// <summary>Percorso, ora di scrittura e lunghezza di un file; "manca" se non c'e.</summary>
    private static string ImprontaFile(string percorso)
    {
        FileInfo file = new(percorso);
        return file.Exists ? $"{percorso}|{file.LastWriteTimeUtc.Ticks}|{file.Length}" : $"{percorso}|manca";
    }

    /// <summary>
    /// Impronta dei file dei profili: cambia quando un file viene modificato, anche con lo stesso nome.
    /// </summary>
    /// <remarks>
    /// Input: superfici. Output: percorso, ora di scrittura e lunghezza di ogni file, una riga ciascuno. Lo
    /// script contiene solo il percorso: senza l'impronta un profilo corretto darebbe il risultato vecchio.
    /// </remarks>
    public static string ImprontaProfili(IEnumerable<DefinizioneAla> superfici)
        => string.Join("\n", superfici
            .SelectMany(superficie => Enumerable.Range(0, superficie.NumeroSezioni).Select(superficie.Profilo))
            .Where(profilo => !string.IsNullOrWhiteSpace(profilo))
            .Distinct()
            .Select(profilo => ImprontaFile(profilo!)));

    #endregion
}
