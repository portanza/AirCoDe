using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Esegue un programma a riga di comando senza finestra, con tempo massimo e annullamento.
/// </summary>
/// <remarks>
/// Input: eseguibile, argomenti, cartella di lavoro, secondi massimi, gettone di annullamento e, per i programmi
/// che leggono i comandi dalla tastiera (XFOIL), il testo da dare al loro posto.
/// Output: <see cref="EsitoVspScript"/> con il testo stampato.
/// Garanzie, perche chi chiama non resti mai fermo:
///   annullamento: il programma e i suoi figli vengono chiusi e si lancia OperationCanceledException;
///   tempo scaduto: vengono chiusi e l'esito e non riuscito, con quello che era gia stato stampato;
///   file dei risultati fermo da troppo tempo: come sopra, con codice <see cref="CodiceFermo"/>;
///   programma finito ma un figlio tiene aperta l'uscita: si aspetta <see cref="SecondiUscita"/> e si prosegue;
///   chiusura di Rhino durante il calcolo: vengono chiusi anche loro.
/// </remarks>
public static class EsecutoreProcesso
{
    #region Ricerca dei programmi

    /// <summary>
    /// La cartella che contiene tutti i programmi dati: quella indicata o una sua sottocartella diretta (gli zip si aprono spesso cosi).
    /// </summary>
    /// <remarks>Input: cartella, o percorso di uno dei programmi. Output: percorso completo della cartella, o null se manca anche un programma solo.</remarks>
    public static string? CartellaDi(string? cartella, params string[] programmi)
    {
        if (string.IsNullOrWhiteSpace(cartella))
            return null;
        cartella = cartella.Trim().Trim('"');
        try
        {
            if (File.Exists(cartella))
            {
                if (!programmi.Contains(Path.GetFileName(cartella), StringComparer.OrdinalIgnoreCase))
                    return null;
                cartella = Path.GetDirectoryName(Path.GetFullPath(cartella))!;
            }
            if (!Directory.Exists(cartella))
                return null;
            return new[] { cartella }.Concat(Directory.EnumerateDirectories(cartella).Order(StringComparer.OrdinalIgnoreCase)).Select(Path.GetFullPath)
                .FirstOrDefault(candidata => programmi.All(programma => File.Exists(Path.Combine(candidata, programma))));
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    #endregion

    #region Tempi di attesa

    /// <summary>Attesa massima, a programma finito, delle ultime righe stampate [s].</summary>
    public const double SecondiUscita = 5.0;

    /// <summary>Codice di uscita quando il programma e stato chiuso perche il suo file dei risultati non cresceva piu.</summary>
    public const int CodiceFermo = -2;

    /// <summary>Codice di uscita quando il programma non finisce nel tempo dato.</summary>
    public const int CodiceTempo = -3;

    /// <summary>Intervallo fra due controlli dell'annullamento [ms].</summary>
    private const int PassoControllo = 100;

    #endregion

    #region Chiusura di Rhino

    /// <summary>Vero da quando Rhino comincia a chiudersi: nessun programma deve piu partire.</summary>
    private static volatile bool _inChiusura;

    /* Iscritto prima di ogni calcolo, quindi chiamato per primo: quando i programmi in corso vengono chiusi, quelli
       in coda trovano gia il segnale. */
    static EsecutoreProcesso() => AppDomain.CurrentDomain.ProcessExit += (_, _) => _inChiusura = true;

    #endregion

    #region Esecuzione con tempo massimo e annullamento

    /// <summary>Esegue il programma e aspetta che finisca, scada il tempo o arrivi l'annullamento.</summary>
    /// <remarks>
    /// Input facoltativi: fileRisultati (un file che il programma allunga mentre lavora) e secondiFermo, per quanto puo
    /// restare della stessa lunghezza prima di considerare il programma bloccato.
    /// </remarks>
    public static EsitoVspScript Esegui(string eseguibile, IEnumerable<string> argomenti, string cartellaLavoro,
        double secondiMassimi, CancellationToken annullamento = default, string? comandi = null,
        string? fileRisultati = null, double secondiFermo = double.PositiveInfinity)
    {
        annullamento.ThrowIfCancellationRequested();

        ProcessStartInfo avvio = new(eseguibile)
        {
            WorkingDirectory = cartellaLavoro,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (comandi is not null)
        {
            avvio.RedirectStandardInput = true;
            avvio.StandardInputEncoding = Encoding.ASCII;
        }
        foreach (string argomento in argomenti)
            avvio.ArgumentList.Add(argomento);

        /* Le due uscite si raccolgono a righe mentre il programma gira: leggendone una sola, un'uscita
           lunga sull'altra riempirebbe il canale e il programma si bloccherebbe. */
        StringBuilder uscita = new(), errori = new();
        using ManualResetEventSlim fineUscita = new(), fineErrori = new();
        using Process processo = new() { StartInfo = avvio };
        processo.OutputDataReceived += (_, riga) => Raccogli(uscita, riga.Data, fineUscita);
        processo.ErrorDataReceived += (_, riga) => Raccogli(errori, riga.Data, fineErrori);

        /* Rhino si chiude: un calcolo in coda che parte adesso resterebbe acceso da solo. */
        if (_inChiusura)
            return new EsitoVspScript(false, -1, $"{Path.GetFileName(eseguibile)} non avviato: Rhino si sta chiudendo.");

        try
        {
            processo.Start();
        }
        catch (Win32Exception eccezione)
        {
            return new EsitoVspScript(false, -1, $"{Path.GetFileName(eseguibile)} non si avvia: {eccezione.Message}");
        }

        void ChiudiConRhino(object? mittente, EventArgs evento) => Chiudi(processo);
        AppDomain.CurrentDomain.ProcessExit += ChiudiConRhino;

        /* L'uscita si chiude quando l'ultimo dei figli e finito: solo allora i file sono liberi. */
        void AspettaUscita()
        {
            TimeSpan attesa = TimeSpan.FromSeconds(SecondiUscita);
            if (fineUscita.Wait(attesa))
                fineErrori.Wait(attesa);
        }

        try
        {
            processo.BeginOutputReadLine();
            processo.BeginErrorReadLine();
            if (comandi is not null)
                ScriviComandi(processo, comandi);

            Stopwatch orologio = Stopwatch.StartNew(), daUltimoRisultato = Stopwatch.StartNew();
            long lunghezza = 0;
            while (!processo.WaitForExit(PassoControllo))
            {
                if (annullamento.IsCancellationRequested)
                {
                    Chiudi(processo);
                    AspettaUscita();
                    throw new OperationCanceledException(annullamento);
                }

                if (fileRisultati is not null && Lunghezza(fileRisultati) is long attuale && attuale != lunghezza)
                {
                    lunghezza = attuale;
                    daUltimoRisultato.Restart();
                }

                if (fileRisultati is not null && daUltimoRisultato.Elapsed.TotalSeconds > secondiFermo)
                {
                    Chiudi(processo);
                    AspettaUscita();
                    return new EsitoVspScript(false, CodiceFermo, Testo(uscita, errori));
                }

                if (orologio.Elapsed.TotalSeconds > secondiMassimi)
                {
                    Chiudi(processo);
                    AspettaUscita();
                    string parziale = Testo(uscita, errori);
                    string motivo = $"{Path.GetFileNameWithoutExtension(eseguibile)} non ha finito entro {secondiMassimi:0.#} s ed e stato fermato.";
                    return new EsitoVspScript(false, CodiceTempo, parziale.Length > 0 ? parziale + Environment.NewLine + motivo : motivo);
                }
            }

            AspettaUscita();
            return new EsitoVspScript(processo.ExitCode == 0, processo.ExitCode, Testo(uscita, errori));
        }
        finally
        {
            AppDomain.CurrentDomain.ProcessExit -= ChiudiConRhino;
        }
    }

    #endregion

    #region Avanzamento letto dal file dei risultati

    /// <summary>Lunghezza del file, 0 se ancora non c'e.</summary>
    private static long Lunghezza(string percorso)
    {
        FileInfo file = new(percorso);
        return file.Exists ? file.Length : 0;
    }

    #endregion

    #region Comandi al posto della tastiera

    /// <summary>Consegna i comandi e chiude il canale: un programma che ne chiede altri trova la fine, non resta ad aspettare.</summary>
    private static void ScriviComandi(Process processo, string comandi)
    {
        try
        {
            processo.StandardInput.Write(comandi);
            processo.StandardInput.Close();
        }
        catch (IOException)
        {
            // Il programma e finito prima di leggere tutto: lo dice il suo esito.
        }
    }

    #endregion

    #region Raccolta del testo stampato

    /// <summary>Aggiunge una riga stampata; riga nulla = canale chiuso.</summary>
    private static void Raccogli(StringBuilder testo, string? riga, ManualResetEventSlim fine)
    {
        if (riga is null)
        {
            try { fine.Set(); }
            catch (ObjectDisposedException) { /* il canale si e chiuso dopo che si era smesso di aspettarlo */ }
            return;
        }

        lock (testo) testo.AppendLine(riga);
    }

    /// <summary>Uscita e poi errori, in un solo testo.</summary>
    private static string Testo(StringBuilder uscita, StringBuilder errori)
    {
        string prima, seconda;
        lock (uscita) prima = uscita.ToString();
        lock (errori) seconda = errori.ToString();
        return (prima + Environment.NewLine + seconda).Trim();
    }

    #endregion

    #region Chiusura del programma e dei suoi figli

    /// <summary>Chiude il programma e i suoi figli (vspscript avvia vspaero) e aspetta che siano finiti.</summary>
    private static void Chiudi(Process processo)
    {
        try
        {
            processo.Kill(entireProcessTree: true);
            processo.WaitForExit(5000);
        }
        catch (Exception eccezione) when (eccezione is InvalidOperationException or Win32Exception or AggregateException or NotSupportedException)
        {
            // Gia finito, o in chiusura: non c'e altro da fermare.
        }
    }

    #endregion
}
