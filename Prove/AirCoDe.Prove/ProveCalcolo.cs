using System.Diagnostics;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Prove dei calcoli lunghi: un programma esterno si ferma con l'annullamento o a tempo scaduto, e il
/// pulsante Run premuto e rilasciato non perde il calcolo. Usa cmd e ping di Windows, non OpenVSP.
/// </summary>
internal static class ProveCalcolo
{
    private static readonly string Sistema = Environment.GetFolderPath(Environment.SpecialFolder.System);
    private static readonly string Cmd = Path.Combine(Sistema, "cmd.exe");

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Calcoli lunghi: annullamento, tempo massimo, pulsante Run");
        ProvaProcesso(esito);
        ProvaCalcolo(esito);
    }

    private static void ProvaProcesso(Esito esito)
    {
        EsitoVspScript normale = EsecutoreProcesso.Esegui(Cmd, ["/c", "echo uno& echo due 1>&2& exit 3"], Sistema, 20);
        esito.Verifica("uscita, errori e codice", !normale.Riuscita && normale.CodiceUscita == 3 && normale.Uscita.Contains("uno") && normale.Uscita.Contains("due"),
            $"codice {normale.CodiceUscita}");

        EsitoVspScript lunga = EsecutoreProcesso.Esegui(Cmd, ["/c", "for /L %i in (1,1,3000) do @echo riga numero %i di una uscita lunga"], Sistema, 30);
        esito.Verifica("uscita lunga letta per intero, senza blocchi", lunga.Riuscita && lunga.Uscita.Contains("numero 3000 "), $"{lunga.Uscita.Length} caratteri");

        /* cmd avvia ping, come vspscript avvia vspaero: devono finire tutti e due. */
        HashSet<int> pingPrima = Ping();
        using CancellationTokenSource arresto = new(1000);
        Stopwatch orologio = Stopwatch.StartNew();
        bool annullato = false;
        try { EsecutoreProcesso.Esegui(Cmd, ["/c", "ping -n 40 127.0.0.1"], Sistema, 60, arresto.Token); }
        catch (OperationCanceledException) { annullato = true; }
        double secondi = orologio.Elapsed.TotalSeconds;
        esito.Verifica("annullamento: ritorna subito e chiude anche il programma figlio",
            annullato && secondi < 5 && !Ping().Except(pingPrima).Any(), $"{secondi:0.0} s invece di 40");

        orologio.Restart();
        EsitoVspScript scaduto = EsecutoreProcesso.Esegui(Cmd, ["/c", "echo inizio& ping -n 40 127.0.0.1"], Sistema, 1);
        esito.Verifica("tempo scaduto: fermato, con quello che aveva stampato",
            !scaduto.Riuscita && orologio.Elapsed.TotalSeconds < 6 && scaduto.Uscita.Contains("inizio") && scaduto.Uscita.Contains("fermato"), $"{orologio.Elapsed.TotalSeconds:0.0} s");

        /* Il programma finisce ma un figlio tiene aperta l'uscita: prima si aspettava il figlio. */
        orologio.Restart();
        EsitoVspScript figlio = EsecutoreProcesso.Esegui(Cmd, ["/c", "echo fatto& start /b ping -n 13 127.0.0.1"], Sistema, 60);
        esito.Verifica("figlio che tiene aperta l'uscita: non si resta ad aspettarlo",
            figlio.Riuscita && figlio.Uscita.Contains("fatto") && orologio.Elapsed.TotalSeconds < EsecutoreProcesso.SecondiUscita + 3, $"{orologio.Elapsed.TotalSeconds:0.0} s");
    }

    private static HashSet<int> Ping() => [.. Process.GetProcessesByName("PING").Select(p => p.Id)];

    private static void ProvaCalcolo(Esito esito)
    {
        CalcoloInCorso<int> calcolo = new();
        int avviati = 0, insieme = 0, massimoInsieme = 0;
        int Lavoro(int valore, CancellationToken arresto)
        {
            Interlocked.Increment(ref avviati);
            massimoInsieme = Math.Max(massimoInsieme, Interlocked.Increment(ref insieme));
            try
            {
                arresto.WaitHandle.WaitOne(600);
                /* Come un programma vero, ci mette un poco a chiudersi. */
                if (arresto.IsCancellationRequested) Thread.Sleep(150);
                arresto.ThrowIfCancellationRequested();
                return valore;
            }
            finally { Interlocked.Decrement(ref insieme); }
        }

        /* Pulsante: la prima soluzione parte con Run e viene annullata al rilascio. */
        using CancellationTokenSource rilascio = new(100);
        Stopwatch orologio = Stopwatch.StartNew();
        bool libero = false;
        try { calcolo.Attendi("A", t => Lavoro(1, t), rilascio.Token); }
        catch (OperationCanceledException) { libero = orologio.ElapsedMilliseconds < 400; }
        esito.Verifica("soluzione annullata: il componente si libera subito, il calcolo continua", libero && calcolo.Contiene("A"), $"{orologio.ElapsedMilliseconds} ms");
        int risultato = calcolo.Attendi("A", t => Lavoro(-1, t), CancellationToken.None);
        esito.Verifica("soluzione dopo, stessi ingressi: riceve quel calcolo, senza rifarlo", risultato == 1 && avviati == 1 && !calcolo.Contiene("A"), $"{avviati} avvio");

        /* Cursore: ingressi diversi mentre il calcolo gira. */
        using CancellationTokenSource cursore = new(100);
        try { calcolo.Attendi("B", t => Lavoro(2, t), cursore.Token); } catch (OperationCanceledException) { }
        risultato = calcolo.Attendi("C", t => Lavoro(3, t), CancellationToken.None);
        esito.Verifica("ingressi cambiati: il vecchio si ferma, il nuovo parte solo dopo", risultato == 3 && massimoInsieme == 1 && !calcolo.Contiene("B"),
            $"al massimo {massimoInsieme} calcolo per volta");

        /* Componente tolto dal documento. */
        Task<bool> tolto = Task.Run(() =>
        {
            try { calcolo.Attendi("D", t => Lavoro(4, t), CancellationToken.None); return false; }
            catch (OperationCanceledException) { return true; }
        });
        SpinWait.SpinUntil(() => calcolo.Contiene("D"), 2000);
        calcolo.Ferma();
        esito.Verifica("Ferma: chi aspettava si libera, nessun risultato", tolto.Result && !calcolo.Contiene("D"), "annullato");

        string messaggio = "";
        try { calcolo.Attendi("E", _ => throw new IOException("disco pieno"), CancellationToken.None); }
        catch (IOException eccezione) { messaggio = eccezione.Message; }
        esito.Verifica("errore del calcolo: risale com'e e si puo riprovare",
            messaggio == "disco pieno" && calcolo.Attendi("E", _ => 5, CancellationToken.None) == 5, messaggio);
    }
}
