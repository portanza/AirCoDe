using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Aeronautica.Xfoil;

/// <summary>
/// Polari di un profilo calcolate da XFOIL.
/// </summary>
/// <remarks>
/// Polari: una per Reynolds riuscito, nell'ordine chiesto. Testi: i file scritti da XFOIL, da conservare. Diario: cosa e
/// successo. Errore: null se c'e almeno una polare. Completo: vero se tutti i Reynolds sono arrivati in fondo.
/// </remarks>
public sealed record EsitoPolariProfilo(
    IReadOnlyList<PolareProfilo> Polari, IReadOnlyList<string> Testi, IReadOnlyList<string> Diario, string? Errore, bool Completo);

/// <summary>
/// Esegue xfoil.exe (Mark Drela, MIT, licenza GPL) senza aprire finestre, una volta per numero di Reynolds.
/// </summary>
/// <remarks>
/// XFOIL resta un prerequisito che installa l'utente: AirCoDe non lo ridistribuisce. Riceve i comandi al posto della
/// tastiera (<see cref="EsecutoreProcesso"/>) e lascia i risultati nel file della polare.
/// </remarks>
public static class EsecutoreXfoil
{
    #region Ricerca del programma

    /// <summary>Nome del programma su Windows.</summary>
    public const string NomeEseguibile = "xfoil.exe";

    /// <summary>
    /// Trova xfoil.exe nella cartella data o in una sua sottocartella diretta (lo zip si apre spesso cosi).
    /// </summary>
    /// <remarks>Input: cartella, o percorso del programma stesso. Output: percorso completo, o null se non c'e.</remarks>
    public static string? Trova(string? cartella)
    {
        if (string.IsNullOrWhiteSpace(cartella))
            return null;
        cartella = cartella.Trim().Trim('"');
        try
        {
            if (File.Exists(cartella))
                return string.Equals(Path.GetFileName(cartella), NomeEseguibile, StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(cartella) : null;
            if (!Directory.Exists(cartella))
                return null;
            return new[] { cartella }.Concat(Directory.EnumerateDirectories(cartella).Order(StringComparer.OrdinalIgnoreCase))
                .Select(candidata => Path.GetFullPath(Path.Combine(candidata, NomeEseguibile)))
                .FirstOrDefault(File.Exists);
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    #endregion

    #region Calcolo delle polari

    /// <summary>Secondi massimi per una polare: di solito ne bastano pochi.</summary>
    private const int SecondiMassimi = 180;

    /// <summary>Parole con cui XFOIL segnala un file non letto o un profilo non caricato (aread.f, xfoil.f).</summary>
    private static readonly string[] SegniErrore = ["OPEN error", "READ error", "NOT COMPLETED", "size exceeded", "not available", "No airfoil", "forrtl", "runtime error"];

    /// <summary>Polari calcolate insieme: ognuna occupa un processore.</summary>
    private static int PolariInsieme => Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    /// <summary>
    /// Calcola una polare per ogni Reynolds.
    /// </summary>
    /// <remarks>
    /// Input: richiesta valida, percorso di xfoil.exe, cartella dei file (creata se manca), gettone di annullamento.
    /// Output: <see cref="EsitoPolariProfilo"/>. Con l'annullamento XFOIL viene chiuso e si lancia OperationCanceledException.
    /// La cartella e riservata per tutto il calcolo (<see cref="CartellaEsclusiva"/>).
    /// </remarks>
    public static EsitoPolariProfilo Calcola(RichiestaPolareProfilo richiesta, string eseguibile, string cartella, CancellationToken annullamento = default)
    {
        const string FileProfilo = "profilo.dat";
        int numero = richiesta.Reynolds.Count;
        string?[] testi = new string?[numero];
        PolareProfilo?[] polari = new PolareProfilo?[numero];
        string[] note = new string[numero];
        bool[] finiti = new bool[numero];

        try
        {
            using IDisposable riserva = CartellaEsclusiva.Riserva(Path.Combine(cartella, FileProfilo), annullamento);
            Directory.CreateDirectory(cartella);
            File.WriteAllText(Path.Combine(cartella, FileProfilo), richiesta.FileProfilo());

            Parallel.For(0, numero, new ParallelOptions { MaxDegreeOfParallelism = PolariInsieme, CancellationToken = annullamento }, i =>
            {
                double reynolds = richiesta.Reynolds[i];
                string nomePolare = $"polare{i + 1}.txt", percorsoPolare = Path.Combine(cartella, nomePolare);
                /* XFOIL aggiunge i punti a un file che esiste gia: quello vecchio va tolto. */
                CartellaEsclusiva.Elimina(percorsoPolare);

                EsitoVspScript esito = EsecutoreProcesso.Esegui(eseguibile, [], cartella, SecondiMassimi, annullamento,
                    richiesta.Comandi(reynolds, FileProfilo, nomePolare));

                testi[i] = File.Exists(percorsoPolare) ? File.ReadAllText(percorsoPolare) : null;
                polari[i] = testi[i] is string testo ? Leggi(testo, richiesta, i) : null;
                finiti[i] = esito.Riuscita && polari[i] is not null;
                note[i] = Nota(richiesta, reynolds, polari[i], esito);
            });
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or NotSupportedException or AggregateException)
        {
            /* Durante un annullamento puo fallire anche la lettura di un file: resta un annullamento. */
            annullamento.ThrowIfCancellationRequested();
            string motivo = eccezione is AggregateException insieme ? insieme.Flatten().InnerExceptions[0].Message : eccezione.Message;
            return new EsitoPolariProfilo([], [], [$"Folder: {cartella}", motivo], $"File di XFOIL: {motivo}", false);
        }

        PolareProfilo[] riuscite = [.. polari.OfType<PolareProfilo>()];
        return new EsitoPolariProfilo(riuscite, [.. testi.OfType<string>()], [$"XFOIL: {eseguibile}", $"Folder: {cartella}", .. note],
            riuscite.Length > 0 ? null : "XFOIL non ha dato nessun punto: vedi Log.", finiti.All(finito => finito));
    }

    /// <summary>Rilegge le polari di una richiesta da testi gia scritti da XFOIL, uno per Reynolds. Output: null se uno non si legge.</summary>
    public static IReadOnlyList<PolareProfilo>? Rileggi(IReadOnlyList<string> testi, RichiestaPolareProfilo richiesta)
    {
        if (testi.Count != richiesta.Reynolds.Count)
            return null;
        PolareProfilo?[] polari = [.. testi.Select((testo, i) => Leggi(testo, richiesta, i))];
        return polari.All(polare => polare is not null) ? [.. polari.OfType<PolareProfilo>()] : null;
    }

    /// <summary>Polare con Reynolds e Ncrit chiesti: nel file XFOIL arrotonda il Reynolds alle migliaia.</summary>
    private static PolareProfilo? Leggi(string testo, RichiestaPolareProfilo richiesta, int indice)
        => LettorePolareXfoil.Leggi(testo, richiesta.Profilo.Codice) is PolareProfilo polare
            ? polare with { Reynolds = richiesta.Reynolds[indice], Ncrit = richiesta.Ncrit }
            : null;

    /// <summary>Riga del diario per un Reynolds: punti ottenuti e, se qualcosa non va, le ultime righe di XFOIL.</summary>
    private static string Nota(RichiestaPolareProfilo richiesta, double reynolds, PolareProfilo? polare, EsitoVspScript esito)
    {
        string nota = FormattableString.Invariant($"Re {reynolds:0}: {polare?.Punti.Count ?? 0} of {richiesta.NumeroIncidenze} angles converged");
        if (esito.Riuscita && polare is not null)
            return nota;
        /* Se il profilo non si carica XFOIL rifiuta tutti i comandi seguenti: conta il primo errore, non le ultime righe. */
        string[] righe = [.. esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        string[] errori = [.. righe.Where(riga => SegniErrore.Any(segno => riga.Contains(segno, StringComparison.OrdinalIgnoreCase))).Distinct().Take(4)];
        string ultime = string.Join(" | ", errori.Concat(righe.TakeLast(4)).Distinct());
        return $"{nota}; exit code {esito.CodiceUscita}. XFOIL: {ultime}";
    }

    #endregion
}
