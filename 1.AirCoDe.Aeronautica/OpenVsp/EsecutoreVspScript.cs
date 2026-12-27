using AirCoDe.Aeronautica.Ali;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Esito dell'esecuzione di uno script OpenVSP.
/// </summary>
/// <remarks>
/// Riuscita: true se il processo e terminato con codice 0 entro il tempo e VSPAERO, se chiamato, ha dato i suoi risultati. Uscita: testo stampato. FileLetto: testo del file chiesto alla fine
/// del calcolo (il .polar), null se non chiesto o mancante. Riletto: vero se viene dall'archivio (<see cref="ArchivioCalcolo"/>), senza calcolo.
/// </remarks>
public sealed record EsitoVspScript(bool Riuscita, int CodiceUscita, string Uscita)
{
    /// <summary>Testo del file scritto da VSPAERO e chiesto da chi ha lanciato il calcolo.</summary>
    public string? FileLetto { get; init; }

    /// <summary>Vero se il risultato era salvato e VSPAERO non e partito.</summary>
    public bool Riletto { get; init; }

    /// <summary>Righe non vuote del testo stampato, senza spazi ai bordi: quelle del diario dei componenti.</summary>
    public string[] Righe => Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Che cosa dire quando il calcolo non e riuscito: codice di uscita e ultima riga stampata.</summary>
    public string Problema => $"vspscript non e riuscito (codice {CodiceUscita}): {Righe.LastOrDefault()}";
}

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
    #region Dove sta OpenVSP

    /// <summary>I programmi di OpenVSP che servono su Windows: quello che esegue gli script e quello che calcola l'aerodinamica.</summary>
    public const string NomeEseguibile = "vspscript.exe", NomeVspAero = "vspaero.exe";

    /// <summary>La cartella con tutti e due i programmi, a partire da quella scritta dall'utente; null se OpenVSP non e li.</summary>
    public static string? Trova(string? cartella) => EsecutoreProcesso.CartellaDi(cartella, NomeEseguibile, NomeVspAero);

    /// <summary>Cosa dire quando <see cref="Trova"/> non trova OpenVSP: se manca del tutto o se la cartella e sbagliata, e come rimediare.</summary>
    public static string TestoMancante(string? cartella)
    {
        bool vuota = string.IsNullOrWhiteSpace(cartella);
        return (vuota ? "OpenVSP is needed here, and its folder is empty." : $"OpenVSP not found in \"{cartella!.Trim()}\".")
            + $" It is free and installed apart: download it from openvsp.org, unzip it and write in OpenVSP Folder the folder with {NomeEseguibile} and {NomeVspAero}. / "
            + (vuota ? "Qui serve OpenVSP, e la sua cartella e vuota." : "OpenVSP non trovato in questa cartella.")
            + $" E gratuito e si installa a parte: si scarica da openvsp.org, si estrae lo zip e si scrive in OpenVSP Folder la cartella con {NomeEseguibile} e {NomeVspAero}.";
    }

    #endregion

    #region Esecuzione di vspscript

    /// <summary>
    /// Riga di OpenVSP quando si cerca un risultato di VSPAERO che non c'e. Lo script va avanti lo stesso, con zeri al posto dei numeri, ed esce con codice 0.
    /// </summary>
    private const string SenzaRisultati = "Can't Find Name VSPAERO_";

    /// <summary>
    /// Esegue lo script e aspetta che finisca.
    /// </summary>
    /// <remarks>
    /// Input: cartella che contiene vspscript.exe, script da eseguire, secondi massimi, gettone di
    /// annullamento. Output: esito con il testo stampato da OpenVSP. La cartella di lavoro e quella
    /// dello script, cosi i percorsi relativi scritti nello script partono da li.
    /// Se VSPAERO si e fermato senza risultati (<see cref="SenzaRisultati"/>) l'esito e non riuscito: gli zeri stampati sembrerebbero numeri veri.
    /// Con l'annullamento chiude vspscript e il vspaero che ha avviato, e lancia
    /// OperationCanceledException (<see cref="EsecutoreProcesso"/>).
    /// </remarks>
    public static EsitoVspScript Esegui(string cartellaOpenVsp, string percorsoScript, int secondiMassimi = 120,
        CancellationToken annullamento = default)
    {
        if (Trova(cartellaOpenVsp) is not { } trovata)
            return new EsitoVspScript(false, -1, TestoMancante(cartellaOpenVsp));

        return ConRisultati(EsecutoreProcesso.Esegui(Path.Combine(trovata, NomeEseguibile), ["-script", percorsoScript],
            Path.GetDirectoryName(Path.GetFullPath(percorsoScript)) ?? "", secondiMassimi, annullamento));
    }

    /// <summary>Lo stesso esito, ma non riuscito se VSPAERO si e fermato senza risultati (<see cref="SenzaRisultati"/>).</summary>
    public static EsitoVspScript ConRisultati(EsitoVspScript esito)
        => !esito.Uscita.Contains(SenzaRisultati, StringComparison.Ordinal) ? esito
            : esito with { Riuscita = false, Uscita = $"{esito.Uscita}{Environment.NewLine}VSPAERO stopped without results / VSPAERO si e fermato senza dare risultati." };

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
    /// Esegue insieme gli sweep di un calcolo diviso in parti (le deflessioni di una polare, i passi delle derivate), ognuno con il suo script e i suoi file.
    /// </summary>
    /// <remarks>
    /// Input: cartella di OpenVSP, script con le sue parti, secondi massimi per ogni sweep, gettone, sweep contemporanei (null = quanti ne
    /// stanno nei processori del computer, a gruppi di <see cref="ProcessoriPerCalcolo"/>), file da leggere alla fine dell'ultima parte (o null). Output: esito con il testo di
    /// tutti gli sweep nell'ordine delle parti, quelli non riusciti in fondo; non riuscito, con il codice del primo errore, se uno non e riuscito.
    /// Ogni parte ha la sua cartella (<see cref="CartellaEsclusiva.ModelloDiParte"/>). Uno sweep caduto si ripete una volta, da solo, prima di dirlo. Non si ripete quello
    /// fermato per il tempo, e dopo una ripetizione caduta non si provano le altre: li il motivo e un altro.
    /// VSPAERO risolve gli stessi casi con gli stessi dati, un processo per sweep come farebbe uno script solo: i
    /// risultati non cambiano, cambia l'attesa.
    /// </remarks>
    public static EsitoVspScript EseguiParti(string cartellaOpenVsp, ScriptVspAero script, int secondiMassimi,
        CancellationToken annullamento, int? contemporanei = null, string? daLeggere = null)
    {
        IReadOnlyList<ScriptVspAero> parti = script.DaEseguire;
        EsitoVspScript EseguiParte(int i)
        {
            (EsitoVspScript esito, string? letto) = ScriviEdEsegui(cartellaOpenVsp, parti[i].PercorsoScript, parti[i].Testo, parti[i].PercorsoVsp3,
                i == parti.Count - 1 ? daLeggere : null, secondiMassimi, annullamento);
            return esito with { FileLetto = letto };
        }
        if (parti.Count == 1)
            return EseguiParte(0);

        int insieme = Math.Clamp(contemporanei ?? Environment.ProcessorCount / ProcessoriPerCalcolo, 1, parti.Count);
        EsitoVspScript[] esiti = new EsitoVspScript[parti.Count];
        /* Un filo per sweep, non il gruppo di fili comune: aspettano un programma e lo terrebbero occupato. */
        using SemaphoreSlim posti = new(insieme);
        Task[] lavori = [.. parti.Select((_, i) => Task.Factory.StartNew(() =>
        {
            posti.Wait(annullamento);
            try { esiti[i] = EseguiParte(i); }
            finally { posti.Release(); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];

        try { Task.WaitAll(lavori); }
        catch (AggregateException eccezione)
        {
            annullamento.ThrowIfCancellationRequested();
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(eccezione.InnerExceptions[0]).Throw();
        }

        for (int i = 0; i < esiti.Length; i++)
            if (!esiti[i].Riuscita && esiti[i].CodiceUscita != EsecutoreProcesso.CodiceTempo)
            {
                esiti[i] = EseguiParte(i);
                if (!esiti[i].Riuscita) break;
            }

        return new EsitoVspScript(esiti.All(esito => esito.Riuscita), esiti.FirstOrDefault(esito => !esito.Riuscita)?.CodiceUscita ?? 0,
            string.Join(Environment.NewLine, esiti.OrderByDescending(esito => esito.Riuscita).Select(esito => esito.Uscita))) { FileLetto = esiti[^1].FileLetto };
    }

    #endregion

    #region Impronte dei programmi e dei profili

    /// <summary>
    /// Impronta di tutto cio che lo script non contiene e che cambia il risultato: cartella e versione di OpenVSP, file dei profili.
    /// </summary>
    /// <remarks>Input: cartella di OpenVSP, superfici. Output: il testo da mettere nella chiave di un calcolo, accanto allo script.</remarks>
    public static string Impronta(string cartellaOpenVsp, IEnumerable<DefinizioneAla> superfici)
        => string.Join("\n", cartellaOpenVsp, ImprontaProgrammi(cartellaOpenVsp), ImprontaProfili(superfici));

    /// <summary>
    /// Impronta dei programmi di OpenVSP: cambia quando OpenVSP viene aggiornato nella stessa cartella.
    /// </summary>
    /// <remarks>Input: cartella di OpenVSP. Output: nome, ora di scrittura e lunghezza di vspscript e vspaero, una riga ciascuno.</remarks>
    private static string ImprontaProgrammi(string cartellaOpenVsp)
        => string.Join("\n", new[] { NomeEseguibile, NomeVspAero }.Select(nome => ImprontaFile(Path.Combine(cartellaOpenVsp ?? "", nome))));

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
