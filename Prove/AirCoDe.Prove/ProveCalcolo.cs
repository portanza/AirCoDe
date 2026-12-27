using System.Diagnostics;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Prove dei calcoli lunghi: un programma esterno si ferma con l'annullamento o a tempo scaduto, e il
/// pulsante Run premuto e rilasciato non perde il calcolo. Usa cmd e ping di Windows, non OpenVSP.
/// </summary>
internal static class ProveCalcolo
{
    private static readonly string CartellaSistema = Environment.GetFolderPath(Environment.SpecialFolder.System);
    private static readonly string PercorsoCmd = Path.Combine(CartellaSistema, "cmd.exe");

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Calcoli lunghi: annullamento, tempo massimo, pulsante Run");
        ProvaProcesso(esito);
        ProvaCalcolo(esito);
        ProvaGestore(esito);
        ProvaFile(esito);
    }

    #region Pulsante Run, memoria dei casi e arresto (GestoreCalcoli)

    /// <summary>Pulsante, interruttore, piu condizioni di volo, errori: le regole di GestoreCalcoli.</summary>
    private static void ProvaGestore(Esito esito)
    {
        int avviati = 0;
        string Lavoro(string valore, int millisecondi, CancellationToken arresto)
        {
            Interlocked.Increment(ref avviati);
            arresto.WaitHandle.WaitOne(millisecondi);
            arresto.ThrowIfCancellationRequested();
            return valore;
        }

        /* Un giro come lo fa un componente: un caso dopo l'altro, si ferma se annullato. */
        static List<(StatoCalcolo Stato, string? Valore)>? Giro(GestoreCalcoli<string> gestore, bool esegui, CancellationToken gettone, Func<string, CancellationToken, string> lavoro, params string[] chiavi)
        {
            List<(StatoCalcolo, string?)> esiti = [];
            gestore.ApriGiro(gettone, chiavi.Length);
            try { foreach (string chiave in chiavi) esiti.Add(gestore.Chiedi(chiave, esegui, arresto => lavoro(chiave, arresto), gettone)); }
            catch (OperationCanceledException) { return null; }
            gestore.ChiudiGiro(gettone);
            return esiti;
        }

        GestoreCalcoli<string> gestore = new(valore => !valore.StartsWith("errore"));
        string Lungo(string chiave, CancellationToken arresto) => Lavoro(chiave, 300, arresto);
        using CancellationTokenSource maiAnnullato = new();
        CancellationToken giro = maiAnnullato.Token;

        esito.Verifica("Run spento, niente in memoria: non parte nulla", Giro(gestore, false, giro, Lungo, "A", "B")!.All(risposta => risposta.Stato == StatoCalcolo.DaAvviare) && avviati == 0, "0 avvii");

        using CancellationTokenSource premuto = new(100), rilasciato = new();
        bool annullato = Giro(gestore, true, premuto.Token, Lungo, "A", "B") is null;
        var esiti = Giro(gestore, false, rilasciato.Token, Lungo, "A", "B");
        esito.Verifica("pulsante con due condizioni di volo: si calcolano tutte e due, una volta sola",
            annullato && esiti is { Count: 2 } && esiti[0].Valore == "A" && esiti[1].Valore == "B" && avviati == 2, $"{avviati} avvii");
        esiti = Giro(gestore, false, giro, Lungo, "B", "A");
        esito.Verifica("le due condizioni restano in memoria", esiti!.All(risposta => risposta.Stato == StatoCalcolo.Pronto) && avviati == 2, "nessun nuovo avvio");
        Giro(gestore, true, giro, Lungo, "A", "B");
        esito.Verifica("Run lasciato acceso: casi gia calcolati non si rifanno", avviati == 2, $"{avviati} avvii");

        using CancellationTokenSource cursore = new(100);
        Giro(gestore, true, cursore.Token, Lungo, "C");
        using CancellationTokenSource spento = new();
        esiti = Giro(gestore, false, spento.Token, Lungo, "D");
        esito.Verifica("ingressi cambiati e Run spento: il calcolo vecchio non continua", esiti![0].Stato == StatoCalcolo.DaAvviare
            && Giro(gestore, false, giro, Lungo, "C")![0].Stato == StatoCalcolo.DaAvviare, "fermato");

        GestoreCalcoli<string> interruttore = new(_ => true, secondiPulsante: 0.05);
        using CancellationTokenSource acceso = new(200), dopo = new();
        Giro(interruttore, true, acceso.Token, (chiave, arresto) => Lavoro(chiave, 5000, arresto), "E");
        Stopwatch orologio = Stopwatch.StartNew();
        esiti = Giro(interruttore, false, dopo.Token, Lungo, "E");
        esito.Verifica("interruttore spento durante il calcolo: il calcolo si ferma", esiti![0].Stato == StatoCalcolo.Fermato && orologio.ElapsedMilliseconds < 1000, $"{orologio.ElapsedMilliseconds} ms");

        /* Run acceso da tempo; cambia un ingresso, parte un calcolo nuovo e Run viene spento subito. */
        GestoreCalcoli<string> daTempo = new(_ => true, secondiPulsante: 0.3);
        using CancellationTokenSource primoGiro = new(), terzoGiro = new();
        Giro(daTempo, true, primoGiro.Token, (chiave, arresto) => Lavoro(chiave, 10, arresto), "G");
        Thread.Sleep(350);
        using CancellationTokenSource secondoGiro = new(100);
        Giro(daTempo, true, secondoGiro.Token, (chiave, arresto) => Lavoro(chiave, 5000, arresto), "H", "I");
        esiti = Giro(daTempo, false, terzoGiro.Token, Lungo, "H", "I");
        esito.Verifica("interruttore acceso da tempo, spento subito dopo un cambio: fermati tutti i casi", esiti!.All(risposta => risposta.Stato == StatoCalcolo.Fermato), "2 fermati");

        /* Soluzione annullata che arriva in ritardo, dopo che la nuova ha cominciato. */
        GestoreCalcoli<string> ritardo = new(_ => true);
        using CancellationTokenSource vecchia = new(50), nuova = new();
        Giro(ritardo, true, vecchia.Token, Lungo, "L", "M");
        ritardo.ApriGiro(nuova.Token, 2);
        ritardo.ApriGiro(vecchia.Token, 2);
        string? primoCaso = ritardo.Chiedi("L", false, arresto => Lungo("L", arresto), nuova.Token).Valore, secondoCaso = ritardo.Chiedi("M", false, arresto => Lungo("M", arresto), nuova.Token).Valore;
        esito.Verifica("soluzione annullata in ritardo: non disturba quella nuova", primoCaso == "L" && secondoCaso == "M", "2 casi calcolati");

        /* Componente tolto mentre calcola il primo di due casi. */
        GestoreCalcoli<string> tolto = new(_ => true);
        int iniziati = 0;
        string Conta(string chiave, CancellationToken arresto) { Interlocked.Increment(ref iniziati); return Lavoro(chiave, 5000, arresto); }
        tolto.ApriGiro(giro, 2);
        Task<bool> primoFermo = Task.Run(() => { try { tolto.Chiedi("N", true, arresto => Conta("N", arresto), giro); return false; } catch (OperationCanceledException) { return true; } });
        SpinWait.SpinUntil(() => Volatile.Read(ref iniziati) == 1, 2000);
        tolto.Ferma();
        bool secondoFermo = false;
        bool fermato = primoFermo.Result;
        try { tolto.Chiedi("O", true, arresto => Conta("O", arresto), giro); } catch (OperationCanceledException) { secondoFermo = true; }
        esito.Verifica("componente tolto: si ferma il caso in corso e gli altri non partono", fermato && secondoFermo && iniziati == 1, $"{iniziati} iniziato");

        /* Piu casi della capienza normale. */
        GestoreCalcoli<string> tanti = new(_ => true);
        string[] cento = [.. Enumerable.Range(0, 100).Select(i => "P" + i)];
        Giro(tanti, true, giro, (chiave, _) => chiave, cento);
        esito.Verifica("cento casi: restano tutti in memoria", Giro(tanti, false, giro, Lungo, cento)!.All(risposta => risposta.Stato == StatoCalcolo.Pronto), "100");

        /* Caso riletto da un file: si trova senza Run, e non cambia quello gia in memoria. */
        GestoreCalcoli<string> riletto = new(_ => true);
        riletto.Ricorda("Q", "salvato");
        riletto.Ricorda("Q", "altro");
        int avviatiPrima = avviati;
        esito.Verifica("caso salvato: pronto senza Run e senza calcolo", riletto.Conosce("Q") && !riletto.Conosce("Z")
            && Giro(riletto, false, giro, Lungo, "Q")![0] == (StatoCalcolo.Pronto, "salvato")
            && Giro(riletto, true, giro, Lungo, "Q")![0] == (StatoCalcolo.Pronto, "salvato") && avviati == avviatiPrima, "0 avvii");

        int prima = avviati;
        string Fallito(string chiave, CancellationToken arresto) => Lavoro("errore di " + chiave, 10, arresto);
        Giro(gestore, true, giro, Fallito, "F");
        esiti = Giro(gestore, false, giro, Fallito, "F");
        esito.Verifica("calcolo non riuscito: rilasciando Run l'errore resta visibile", esiti![0] == (StatoCalcolo.Pronto, "errore di F") && avviati == prima + 1, esiti[0].Valore ?? "");
        esiti = Giro(gestore, true, giro, Lungo, "F");
        esito.Verifica("calcolo non riuscito: Run lo riprova", esiti![0].Valore == "F" && avviati == prima + 2, "riuscito");
    }

    #endregion

    #region File condivisi, archivio su disco e impronta dei profili

    /// <summary>File del calcolo usati da due componenti, profilo modificato con lo stesso nome.</summary>
    private static void ProvaFile(Esito esito)
    {
        string cartella = Directory.CreateTempSubdirectory("AirCoDeProve").FullName;
        try
        {
            string archivio = Path.Combine(cartella, "prova.saved.txt"), uscita = " AIRCODE;REF;1\n AIRCODE;POLAR;0;1\r\nfine";
            bool assente = ArchivioCalcolo.Leggi(archivio, "chiave") is null;
            bool scritto = ArchivioCalcolo.Salva(archivio, "chiave", "vecchio") && ArchivioCalcolo.Salva(archivio, "chiave", uscita);
            esito.Verifica("ultimo calcolo su disco: si rilegge uguale solo con gli stessi ingressi",
                assente && scritto && ArchivioCalcolo.Leggi(archivio, "chiave") == uscita && ArchivioCalcolo.Leggi(archivio, "chiave2") is null
                && Directory.GetFiles(cartella, "*.tmp").Length == 0, $"{uscita.Length} caratteri");
            esito.Verifica("ultimo calcolo su disco: cartella inesistente, nessuna eccezione",
                !ArchivioCalcolo.Salva(Path.Combine(cartella, "manca", "x.txt"), "chiave", uscita), "non salvato");

            /* Ripreso dall'archivio, o eseguito e salvato: si salva solo un calcolo riuscito e completo, e il file letto (.polar) torna con lui. */
            string ripreso = Path.Combine(cartella, "ripreso.saved.txt");
            int eseguiti = 0;
            EsitoVspScript Chiedi(string chiave, bool completo, EsitoVspScript calcolato) => ArchivioCalcolo.RiprendiOEsegui(ripreso, chiave, _ => completo, () => { eseguiti++; return calcolato; });
            EsitoVspScript pieno = new(true, 0, uscita) { FileLetto = "Mach AoA\n0.1 4" };
            Chiedi("a", false, pieno);
            Chiedi("a", true, pieno with { Riuscita = false });
            bool nienteSalvato = !File.Exists(ripreso);
            EsitoVspScript primo = Chiedi("a", true, pieno), secondo = Chiedi("a", true, pieno with { Uscita = "altro" });
            esito.Verifica("calcolo incompleto o caduto: non si salva; completo: la seconda volta si rilegge senza eseguirlo",
                nienteSalvato && eseguiti == 3 && !primo.Riletto && secondo.Riletto && secondo.Riuscita && secondo.Uscita == uscita && secondo.FileLetto == pieno.FileLetto, $"{eseguiti} esecuzioni su 4 richieste");
            esito.Verifica("ingressi cambiati: si riesegue", !Chiedi("b", true, pieno).Riletto && eseguiti == 4, $"{eseguiti} esecuzioni");

            /* VSPAERO fermo a meta: vspscript stampa zeri ed esce con codice 0 (27 dic 2026). */
            EsitoVspScript fermo = EsecutoreVspScript.ConRisultati(new(true, 0, "Error Code: 5, Desc: FindLatestResultsID::Can't Find Name VSPAERO_Polar\nAIRCODE;PASSO;Alpha;1;0;0;0;0;0;0"));
            esito.Verifica("VSPAERO fermo senza risultati: calcolo caduto, anche con codice 0", !fermo.Riuscita && fermo.Problema.Contains("senza dare risultati") && EsecutoreVspScript.ConRisultati(pieno) == pieno, fermo.Problema);

            string modello = Path.Combine(cartella, "prova.vsp3");
            using (CartellaEsclusiva.Riserva(modello, CancellationToken.None))
            {
                using CancellationTokenSource annullamentoAttesa = new(300);
                bool aspettato = false;
                try { CartellaEsclusiva.Riserva(modello.ToUpperInvariant(), annullamentoAttesa.Token).Dispose(); }
                catch (OperationCanceledException) { aspettato = true; }
                esito.Verifica("stessi file: il secondo calcolo aspetta, e si puo annullare", aspettato, "300 ms");
                CartellaEsclusiva.Riserva(Path.Combine(cartella, "altro.vsp3"), CancellationToken.None).Dispose();
                esito.Verifica("file diversi: nessuna attesa", true, "subito");
            }
            CartellaEsclusiva.Riserva(modello, CancellationToken.None).Dispose();
            esito.Verifica("finito il primo, il secondo parte", true, "libero");

            string polare = Path.Combine(cartella, "prova.polar");
            FileStream aperto = new(polare, FileMode.Create, FileAccess.Write, FileShare.None);
            Task chiusura = Task.Run(() => { Thread.Sleep(400); aperto.Dispose(); });
            CartellaEsclusiva.Elimina(polare);
            chiusura.Wait();
            esito.Verifica("file vecchio ancora aperto per un attimo: si aspetta e si cancella", !File.Exists(polare), "400 ms");

            (EsitoVspScript senza, string? letto) = EsecutoreVspScript.ScriviEdEsegui("", Path.Combine(cartella, "a", "s.vspscript"), "testo", modello, polare, 5, CancellationToken.None);
            esito.Verifica("cartella di OpenVSP vuota: errore chiaro, nessun programma avviato", !senza.Riuscita && letto is null && senza.Uscita.Contains("OpenVSP Folder"), senza.Uscita);

            string profilo = Path.Combine(cartella, "profilo.dat");
            File.WriteAllText(profilo, "1 0\n0 0\n1 0\n");
            DefinizioneAla ala = new("ala", 1.0, 0.0, profilo, 0.25, [new TrattoAla(2.0, 0.6, 0.0, 0.25, 0.0, 0.0, null)], new Punto3D(0, 0, 0), 0.0, true);
            string originale = EsecutoreVspScript.ImprontaProfili([ala]), uguale = EsecutoreVspScript.ImprontaProfili([ala]);
            File.WriteAllText(profilo, "1 0\n0.5 0.1\n0 0\n1 0\n");
            esito.Verifica("profilo modificato con lo stesso nome: il risultato vecchio non vale piu", originale == uguale && EsecutoreVspScript.ImprontaProfili([ala]) != originale, "impronta diversa");
        }
        finally { Directory.Delete(cartella, true); }
    }

    #endregion

    #region Programmi esterni: uscita, annullamento e tempo massimo

    /// <summary>Uscita letta per intero, annullamento, tempo scaduto, figlio che tiene aperta l'uscita.</summary>
    private static void ProvaProcesso(Esito esito)
    {
        EsitoVspScript normale = EsecutoreProcesso.Esegui(PercorsoCmd, ["/c", "echo uno& echo due 1>&2& exit 3"], CartellaSistema, 20);
        esito.Verifica("uscita, errori e codice", !normale.Riuscita && normale.CodiceUscita == 3 && normale.Uscita.Contains("uno") && normale.Uscita.Contains("due"),
            $"codice {normale.CodiceUscita}");

        EsitoVspScript lunga = EsecutoreProcesso.Esegui(PercorsoCmd, ["/c", "for /L %i in (1,1,3000) do @echo riga numero %i di una uscita lunga"], CartellaSistema, 30);
        esito.Verifica("uscita lunga letta per intero, senza blocchi", lunga.Riuscita && lunga.Uscita.Contains("numero 3000 "), $"{lunga.Uscita.Length} caratteri");

        /* cmd avvia ping, come vspscript avvia vspaero: devono finire tutti e due. */
        HashSet<int> pingPrima = ProcessiPing();
        using CancellationTokenSource arresto = new(1000);
        Stopwatch orologio = Stopwatch.StartNew();
        bool annullato = false;
        try { EsecutoreProcesso.Esegui(PercorsoCmd, ["/c", "ping -n 40 127.0.0.1"], CartellaSistema, 60, arresto.Token); }
        catch (OperationCanceledException) { annullato = true; }
        double secondi = orologio.Elapsed.TotalSeconds;
        esito.Verifica("annullamento: ritorna subito e chiude anche il programma figlio",
            annullato && secondi < 5 && !ProcessiPing().Except(pingPrima).Any(), $"{secondi:0.0} s invece di 40");

        orologio.Restart();
        EsitoVspScript scaduto = EsecutoreProcesso.Esegui(PercorsoCmd, ["/c", "echo inizio& ping -n 40 127.0.0.1"], CartellaSistema, 1);
        esito.Verifica("tempo scaduto: fermato, con quello che aveva stampato",
            !scaduto.Riuscita && orologio.Elapsed.TotalSeconds < 6 && scaduto.Uscita.Contains("inizio") && scaduto.Uscita.Contains("fermato"), $"{orologio.Elapsed.TotalSeconds:0.0} s");

        /* Il programma finisce ma un figlio tiene aperta l'uscita: prima si aspettava il figlio. */
        orologio.Restart();
        EsitoVspScript figlio = EsecutoreProcesso.Esegui(PercorsoCmd, ["/c", "echo fatto& start /b ping -n 13 127.0.0.1"], CartellaSistema, 60);
        esito.Verifica("figlio che tiene aperta l'uscita: non si resta ad aspettarlo",
            figlio.Riuscita && figlio.Uscita.Contains("fatto") && orologio.Elapsed.TotalSeconds < EsecutoreProcesso.SecondiUscita + 3, $"{orologio.Elapsed.TotalSeconds:0.0} s");
    }

    /// <summary>Numeri dei processi ping in corso: servono a vedere se il figlio e stato chiuso.</summary>
    private static HashSet<int> ProcessiPing() => [.. Process.GetProcessesByName("PING").Select(processo => processo.Id)];

    #endregion

    #region Un calcolo alla volta, ripreso dalla soluzione successiva (CalcoloInCorso)

    /// <summary>Soluzione annullata, ingressi cambiati, componente tolto, errore: le regole di CalcoloInCorso.</summary>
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
        try { calcolo.Attendi("A", arresto => Lavoro(1, arresto), rilascio.Token); }
        catch (OperationCanceledException) { libero = orologio.ElapsedMilliseconds < 400; }
        esito.Verifica("soluzione annullata: il componente si libera subito, il calcolo continua", libero && calcolo.Contiene("A"), $"{orologio.ElapsedMilliseconds} ms");
        int risultato = calcolo.Attendi("A", arresto => Lavoro(-1, arresto), CancellationToken.None);
        esito.Verifica("soluzione dopo, stessi ingressi: riceve quel calcolo, senza rifarlo", risultato == 1 && avviati == 1 && !calcolo.Contiene("A"), $"{avviati} avvio");

        /* Cursore: ingressi diversi mentre il calcolo gira. */
        using CancellationTokenSource cursore = new(100);
        try { calcolo.Attendi("B", arresto => Lavoro(2, arresto), cursore.Token); } catch (OperationCanceledException) { }
        risultato = calcolo.Attendi("C", arresto => Lavoro(3, arresto), CancellationToken.None);
        esito.Verifica("ingressi cambiati: il vecchio si ferma, il nuovo parte solo dopo", risultato == 3 && massimoInsieme == 1 && !calcolo.Contiene("B"),
            $"al massimo {massimoInsieme} calcolo per volta");

        /* Componente tolto dal documento. */
        Task<bool> tolto = Task.Run(() =>
        {
            try { calcolo.Attendi("D", arresto => Lavoro(4, arresto), CancellationToken.None); return false; }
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

    #endregion
}
