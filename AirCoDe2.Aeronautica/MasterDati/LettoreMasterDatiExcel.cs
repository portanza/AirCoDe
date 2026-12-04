using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace AirCoDe2.Aeronautica.MasterDati;

/// <summary>
/// Legge dal master dati Excel i parametri generali del velivolo.
/// </summary>
/// <remarks>
/// Input: percorso di un file .xlsx, nome del foglio parametri e codice del parametro da cercare.
/// Output: istanze di <see cref="ParametroAeronautico"/> con valore, formula, unita, descrizione e metadati della riga.
/// Il lettore usa direttamente la struttura OpenXML del workbook e non dipende da Excel, RhinoCommon o Grasshopper.
/// </remarks>
public sealed class LettoreMasterDatiExcel
{
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace DocumentRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public const string FoglioParametriPredefinito = "02_PARAMETRI";

    public ParametroAeronautico LeggiParametro(string percorsoWorkbook, string codice, string nomeFoglio = FoglioParametriPredefinito)
    {
        if (string.IsNullOrWhiteSpace(codice))
            throw new ArgumentException("Il codice del parametro non puo essere vuoto.", nameof(codice));

        ParametroAeronautico? parametro = LeggiParametri(percorsoWorkbook, nomeFoglio)
            .FirstOrDefault(p => string.Equals(p.Codice, codice, StringComparison.OrdinalIgnoreCase));

        if (parametro is null)
            throw new KeyNotFoundException($"Parametro non trovato nel master dati: {codice}");

        return parametro;
    }

    public IReadOnlyList<ParametroAeronautico> LeggiParametri(string percorsoWorkbook, string nomeFoglio = FoglioParametriPredefinito)
    {
        if (string.IsNullOrWhiteSpace(percorsoWorkbook))
            throw new ArgumentException("Il percorso del workbook non puo essere vuoto.", nameof(percorsoWorkbook));

        if (!File.Exists(percorsoWorkbook))
            throw new FileNotFoundException("Il workbook master non esiste.", percorsoWorkbook);

        using ZipArchive archivio = ZipFile.OpenRead(percorsoWorkbook);
        List<string> sharedStrings = LeggiSharedStrings(archivio);
        string percorsoFoglio = TrovaPercorsoFoglio(archivio, nomeFoglio);
        List<RigaExcel> righe = LeggiRigheFoglio(archivio, percorsoFoglio, sharedStrings);

        int indiceIntestazione = righe.FindIndex(r => r.Celle.Values.Any(c => string.Equals(c.Testo, "Codice", StringComparison.OrdinalIgnoreCase)));
        if (indiceIntestazione < 0)
            throw new InvalidDataException($"Il foglio {nomeFoglio} non contiene una riga di intestazione con la colonna Codice.");

        Dictionary<string, int> colonne = CostruisciMappaColonne(righe[indiceIntestazione].Celle);
        if (!colonne.ContainsKey("Codice"))
            throw new InvalidDataException($"Il foglio {nomeFoglio} non contiene la colonna Codice.");

        List<ParametroAeronautico> parametri = new();
        for (int i = indiceIntestazione + 1; i < righe.Count; i++)
        {
            Dictionary<int, CellaExcel> riga = righe[i].Celle;
            string? codice = Testo(riga, colonne, "Codice");
            if (string.IsNullOrWhiteSpace(codice))
                continue;

            CellaExcel valore = Cella(riga, colonne, "Valore");
            parametri.Add(new ParametroAeronautico
            {
                Riga = righe[i].Numero,
                Codice = codice,
                Sistema = Testo(riga, colonne, "Sistema"),
                Gruppo = Testo(riga, colonne, "Gruppo"),
                Descrizione = Testo(riga, colonne, "Descrizione"),
                Simbolo = Testo(riga, colonne, "Simbolo"),
                ValoreTesto = valore.Testo,
                ValoreNumerico = ProvaNumero(valore.Testo, out double numero) ? numero : null,
                Formula = valore.Formula,
                Unita = Testo(riga, colonne, "Unita") ?? Testo(riga, colonne, "Unità"),
                Tipo = Testo(riga, colonne, "Tipo"),
                Fonte = Testo(riga, colonne, "Fonte"),
                Affidabilita = Testo(riga, colonne, "Affidabilita") ?? Testo(riga, colonne, "Affidabilità"),
                Revisione = Testo(riga, colonne, "Revisione"),
                UsatoDa = Testo(riga, colonne, "Usato da"),
                Note = Testo(riga, colonne, "Note")
            });
        }

        return parametri;
    }

    private static List<string> LeggiSharedStrings(ZipArchive archivio)
    {
        ZipArchiveEntry? entry = archivio.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
            return new List<string>();

        using Stream stream = entry.Open();
        XDocument documento = XDocument.Load(stream);
        return documento.Descendants(MainNs + "si")
            .Select(si => string.Concat(si.Descendants(MainNs + "t").Select(t => t.Value)))
            .ToList();
    }

    private static string TrovaPercorsoFoglio(ZipArchive archivio, string nomeFoglio)
    {
        ZipArchiveEntry workbookEntry = archivio.GetEntry("xl/workbook.xml")
            ?? throw new InvalidDataException("Il workbook non contiene xl/workbook.xml.");

        ZipArchiveEntry relsEntry = archivio.GetEntry("xl/_rels/workbook.xml.rels")
            ?? throw new InvalidDataException("Il workbook non contiene xl/_rels/workbook.xml.rels.");

        XDocument workbook;
        using (Stream stream = workbookEntry.Open())
            workbook = XDocument.Load(stream);

        XDocument rels;
        using (Stream stream = relsEntry.Open())
            rels = XDocument.Load(stream);

        XElement sheet = workbook.Descendants(MainNs + "sheet")
            .FirstOrDefault(s => string.Equals((string?)s.Attribute("name"), nomeFoglio, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Foglio non trovato nel workbook: {nomeFoglio}");

        string relId = (string?)sheet.Attribute(DocumentRelNs + "id")
            ?? throw new InvalidDataException($"Il foglio {nomeFoglio} non ha un relationship id.");

        XElement rel = rels.Root?.Elements(RelNs + "Relationship")
            .FirstOrDefault(r => string.Equals((string?)r.Attribute("Id"), relId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Relationship non trovata per il foglio {nomeFoglio}.");

        string target = (string?)rel.Attribute("Target")
            ?? throw new InvalidDataException($"Relationship senza target per il foglio {nomeFoglio}.");

        return NormalizzaPercorsoFoglio(target);
    }

    private static string NormalizzaPercorsoFoglio(string target)
    {
        string percorso = target.Replace('\\', '/');
        if (percorso.StartsWith("/", StringComparison.Ordinal))
            percorso = percorso.TrimStart('/');
        else if (!percorso.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
            percorso = "xl/" + percorso;

        return percorso;
    }

    /// <summary>
    /// Legge le righe di un foglio conservando il numero di riga dichiarato dal file.
    /// </summary>
    /// <remarks>
    /// Input: archivio del workbook, percorso del foglio e stringhe condivise. Output: righe presenti nel file, ciascuna con il proprio numero.
    /// Le righe vuote non compaiono nell'XML: il numero va letto dall'attributo e non dedotto dalla posizione nell'elenco.
    /// </remarks>
    private static List<RigaExcel> LeggiRigheFoglio(ZipArchive archivio, string percorsoFoglio, IReadOnlyList<string> sharedStrings)
    {
        ZipArchiveEntry entry = archivio.GetEntry(percorsoFoglio)
            ?? throw new InvalidDataException($"Il workbook non contiene il foglio richiesto: {percorsoFoglio}");

        XDocument documento;
        using (Stream stream = entry.Open())
            documento = XDocument.Load(stream);

        List<RigaExcel> righe = new();
        int numeroDedotto = 0;
        foreach (XElement row in documento.Descendants(MainNs + "row"))
        {
            numeroDedotto++;
            int numero = int.TryParse((string?)row.Attribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int letto)
                ? letto
                : numeroDedotto;
            numeroDedotto = numero;

            Dictionary<int, CellaExcel> celle = new();
            foreach (XElement cell in row.Elements(MainNs + "c"))
            {
                string riferimento = (string?)cell.Attribute("r") ?? string.Empty;
                int colonna = RicavaIndiceColonna(riferimento);
                if (colonna <= 0)
                    continue;

                celle[colonna] = LeggiCella(cell, sharedStrings);
            }

            righe.Add(new RigaExcel(numero, celle));
        }

        return righe;
    }

    private static CellaExcel LeggiCella(XElement cell, IReadOnlyList<string> sharedStrings)
    {
        string? tipo = (string?)cell.Attribute("t");
        string? formula = cell.Element(MainNs + "f")?.Value;
        string? raw = cell.Element(MainNs + "v")?.Value;
        string? testo = tipo switch
        {
            "s" when int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int indice) && indice >= 0 && indice < sharedStrings.Count => sharedStrings[indice],
            "inlineStr" => string.Concat(cell.Descendants(MainNs + "t").Select(t => t.Value)),
            "b" => raw == "1" ? "TRUE" : raw == "0" ? "FALSE" : raw,
            _ => raw
        };

        return new CellaExcel(testo, formula);
    }

    private static Dictionary<string, int> CostruisciMappaColonne(Dictionary<int, CellaExcel> rigaIntestazione)
    {
        return rigaIntestazione
            .Where(c => !string.IsNullOrWhiteSpace(c.Value.Testo))
            .GroupBy(c => NormalizzaEtichetta(c.Value.Testo!))
            .ToDictionary(g => g.Key, g => g.First().Key, StringComparer.OrdinalIgnoreCase);
    }

    private static string? Testo(Dictionary<int, CellaExcel> riga, Dictionary<string, int> colonne, string nomeColonna)
    {
        return Cella(riga, colonne, nomeColonna).Testo;
    }

    private static CellaExcel Cella(Dictionary<int, CellaExcel> riga, Dictionary<string, int> colonne, string nomeColonna)
    {
        if (!colonne.TryGetValue(NormalizzaEtichetta(nomeColonna), out int colonna))
            return CellaExcel.Vuota;

        return riga.TryGetValue(colonna, out CellaExcel cella) ? cella : CellaExcel.Vuota;
    }

    private static string NormalizzaEtichetta(string valore)
    {
        return valore.Trim();
    }

    private static int RicavaIndiceColonna(string riferimento)
    {
        int colonna = 0;
        foreach (char carattere in riferimento)
        {
            if (!char.IsLetter(carattere))
                break;

            colonna = colonna * 26 + char.ToUpperInvariant(carattere) - 'A' + 1;
        }

        return colonna;
    }

    private static bool ProvaNumero(string? testo, out double numero)
    {
        return double.TryParse(testo, NumberStyles.Float, CultureInfo.InvariantCulture, out numero);
    }

    private readonly record struct CellaExcel(string? Testo, string? Formula)
    {
        public static readonly CellaExcel Vuota = new(null, null);
    }

    /// <summary>
    /// Riga di un foglio con il numero dichiarato dal file e le celle presenti.
    /// </summary>
    private readonly record struct RigaExcel(int Numero, Dictionary<int, CellaExcel> Celle);
}
