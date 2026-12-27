using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// I grafici approvati non si toccano: fotografia di tutto cio che decide come si disegnano, sul canvas e nella vista.
/// </summary>
/// <remarks>
/// Nasce da un errore vero: il nastro della portanza reso piu trasparente di quanto approvato, senza che nessuno l'avesse chiesto.
/// Input: cartella del repository. I file che disegnano e basta contano per intero; degli altri contano solo le righe con colori, spessori, opacita, caratteri.
/// Commenti e spazi non contano. Output: una riga per ogni file intero, con l'impronta, e una per ogni riga di aspetto.
/// La fotografia si riscrive solo con --grafici-approvati "motivo", dopo che il cambiamento e stato chiesto: --aggiorna non la tocca.
/// </remarks>
internal static class AspettoGrafici
{
    #region Che cosa si guarda

    /// <summary>File che servono solo a disegnare: ogni riga di codice conta.</summary>
    private static readonly string[] Interi =
    [
        "1.AirCoDe.Aeronautica/Diagrammi/",
        "2.AirCoDe.Geometria/Aerodinamica/GeometriaCaricoApertura.cs",
        "3.AirCoDe.ComponentiGH2/Interfaccia/",
        "3.AirCoDe.ComponentiGH2/Oggetti/AttributiTitolo.cs",
        "3.AirCoDe.ComponentiGH2/Infrastruttura/Colori.cs",
        "3.AirCoDe.ComponentiGH2/Infrastruttura/DisegnoEtichette.cs",
        "3.AirCoDe.ComponentiGH2/Infrastruttura/Tavolozza.cs",
    ];

    /// <summary>Negli altri file, le righe che decidono un aspetto.</summary>
    private static readonly Regex Aspetto = new(@"FromArgb|Colors\.|Thickness|FontHeight|FontSize|Opacita|Trasparen|ConColore\(|Colori\.Banda|Tavolozza\.|ColoreScala|new Pen|const (int|double|float) \w*(Altezza|Spessore|Ingrandimento)\w* =");

    #endregion

    #region Fotografia e confronto

    /// <summary>La fotografia del sorgente com'e adesso; pro: solo le cartelle Pro, oppure solo le altre.</summary>
    internal static string[] Fotografa(string radice, bool pro)
    {
        List<string> righe = [];
        foreach (string progetto in new[] { "1.AirCoDe.Aeronautica", "2.AirCoDe.Geometria", "3.AirCoDe.ComponentiGH2" })
            foreach (string percorso in Directory.GetFiles(Path.Combine(radice, progetto), "*.cs", SearchOption.AllDirectories)
                .Select(percorso => Path.GetRelativePath(radice, percorso).Replace('\\', '/')).Order(StringComparer.Ordinal))
            {
                if (percorso.Contains("/obj/") || percorso.Contains("/bin/") || percorso.Contains("/Pro/") != pro) continue;
                string[] codice = Codice(File.ReadAllText(Path.Combine(radice, percorso)));
                if (Interi.Any(inizio => percorso.StartsWith(inizio, StringComparison.Ordinal)))
                    righe.Add($"{percorso}\tintero, {codice.Length} righe\t{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', codice))))[..16]}");
                else
                    righe.AddRange(codice.Where(riga => Aspetto.IsMatch(riga)).Select(riga => $"{percorso}\t{riga}"));
            }
        return [.. righe];
    }

    /// <summary>Differenze fra fotografia approvata e sorgente, una per riga; vuoto se i grafici sono quelli approvati.</summary>
    internal static string[] Differenze(string[] approvata, string[] attuale)
    {
        List<string> resto = [.. attuale];
        string[] sparite = [.. approvata.Where(riga => !riga.StartsWith('#')).Where(riga => !resto.Remove(riga))];
        return [.. sparite.Select(riga => "era:   " + riga.Replace('\t', ' ')), .. resto.Select(riga => "adesso: " + riga.Replace('\t', ' '))];
    }

    /// <summary>Righe di codice senza commenti, righe vuote e spazi di troppo.</summary>
    private static string[] Codice(string testo)
        => [.. Regex.Replace(testo, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline).Split('\n').Select(riga => Regex.Replace(riga.Trim(), @"\s+", " "))
            .Where(riga => riga.Length > 0 && !riga.StartsWith("//", StringComparison.Ordinal))];

    #endregion
}
