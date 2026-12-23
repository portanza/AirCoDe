namespace AirCoDe.Aeronautica.Profili;

/// <summary>
/// Raccolta dei file di profilo di una cartella: elenco, nomi e filtro per nome.
/// </summary>
/// <remarks>
/// Input: percorso di una cartella (con le sue sottocartelle) e, per il filtro, un testo.
/// Output: percorsi dei file .dat e .af in ordine alfabetico, il nome di ogni profilo
/// (il nome del file senza estensione) e gli indici dei profili che passano il filtro.
/// Dominio puro: niente Rhino e niente Grasshopper, solo file system. Lo usano il
/// componente Airfoil Library (per il menu) e chiunque debba scegliere un profilo.
/// </remarks>
public static class CatalogoProfili
{
    #region Elenco e nomi dei file di profilo

    /// <summary>
    /// Elenca i file di profilo presenti in una cartella, in ordine alfabetico.
    /// </summary>
    /// <remarks>
    /// Input: cartella da esplorare, inclusa ogni sottocartella.
    /// Output: percorsi dei file con estensione .dat o .af, ordinati; array vuoto se la
    /// cartella non esiste. L'ordine e quello ordinale (byte per byte), cosi l'indice di
    /// un profilo non cambia da un computer all'altro.
    /// </remarks>
    public static string[] Elenca(string? percorsoCartella)
    {
        if (string.IsNullOrWhiteSpace(percorsoCartella) || !Directory.Exists(percorsoCartella))
            return [];

        return [.. Directory.GetFiles(percorsoCartella, "*", SearchOption.AllDirectories)
                            .Where(EstensioneSupportata)
                            .OrderBy(percorso => percorso, StringComparer.Ordinal)];
    }

    /// <summary>Vero per i file .dat (Selig o Lednicer) e .af (OpenVSP).</summary>
    public static bool EstensioneSupportata(string percorsoFile)
    {
        string estensione = Path.GetExtension(percorsoFile);
        return estensione.Equals(".dat", StringComparison.OrdinalIgnoreCase)
            || estensione.Equals(".af", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Nome del profilo: il nome del file senza estensione.</summary>
    public static string NomeProfilo(string percorsoFile) =>
        Path.GetFileNameWithoutExtension(percorsoFile) is { Length: > 0 } nome ? nome : Path.GetFileName(percorsoFile);

    #endregion

    #region Filtro dei profili per nome

    /// <summary>
    /// Indici dei profili il cui nome contiene il testo del filtro.
    /// </summary>
    /// <remarks>
    /// Input: nomi di tutti i profili, nell'ordine della cartella; testo del filtro.
    /// Output: indici (nella lista completa) dei nomi che contengono il testo, senza
    /// distinguere maiuscole e minuscole. Filtro vuoto o solo spazi: tutti gli indici.
    /// Si restituiscono indici e non nomi perche l'indice nella cartella intera e la
    /// "chiave" del profilo: cambiare il filtro non deve cambiare il profilo scelto.
    ///
    /// Esempio: nomi ["ag03", "naca642415", "NACA0012"] e filtro "naca" danno [1, 2].
    /// </remarks>
    public static int[] Filtra(IReadOnlyList<string> nomi, string? filtro)
    {
        // 1. Filtro assente (null), vuoto o fatto di soli spazi: nessuna restrizione.
        //    Enumerable.Range(0, n) genera la sequenza 0, 1, ..., n-1 (tutti gli indici);
        //    [.. sequenza] e una "collection expression": copia la sequenza in un int[].
        if (string.IsNullOrWhiteSpace(filtro))
            return [.. Enumerable.Range(0, nomi.Count)];

        // 2. Togliamo gli spazi ai lati: " naca " deve valere come "naca".
        string testo = filtro.Trim();

        // 3. Catena LINQ. Ogni passo riceve la sequenza del passo prima e ne produce
        //    un'altra; nulla viene calcolato finche [.. ] non chiede i risultati.
        return [.. nomi
            // 3a. Select con DUE parametri: LINQ passa l'elemento e la sua posizione.
            //     Creiamo una tupla con nome (Nome, Indice): l'indice e quello nella
            //     lista COMPLETA, e va conservato prima di scartare qualcosa.
            //     "ag03" -> (ag03, 0), "naca642415" -> (naca642415, 1), ...
            .Select((nome, indice) => (Nome: nome, Indice: indice))
            // 3b. Where tiene solo gli elementi per cui la condizione e vera.
            //     OrdinalIgnoreCase: confronto carattere per carattere, senza
            //     distinguere maiuscole e minuscole ("NACA0012" contiene "naca").
            .Where(voce => voce.Nome.Contains(testo, StringComparison.OrdinalIgnoreCase))
            // 3c. Della tupla ci serve solo l'indice: (naca642415, 1) -> 1.
            .Select(voce => voce.Indice)];
    }

    #endregion
}
