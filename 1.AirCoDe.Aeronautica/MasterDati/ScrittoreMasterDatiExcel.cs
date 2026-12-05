using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace AirCoDe2.Aeronautica.MasterDati;

/// <summary>
/// Scrive valori nelle celle di un master dati Excel esistente.
/// </summary>
/// <remarks>
/// Input: percorso di un file .xlsx, nome del foglio e celle da aggiornare, individuate per riga e colonna.
/// Output: workbook aggiornato conservando fogli, stili e celle non toccate.
/// Lo scrittore lavora direttamente sulla struttura OpenXML e non dipende da Excel, RhinoCommon o Grasshopper.
/// I testi sono scritti come stringhe inline per non alterare la tabella delle stringhe condivise.
/// La scrittura avviene su una copia temporanea e sostituisce l'originale solo a operazione riuscita.
/// </remarks>
public sealed class ScrittoreMasterDatiExcel
{
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace DocumentRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// Applica a un foglio del workbook l'insieme di valori richiesto.
    /// </summary>
    /// <remarks>
    /// Input: percorso del workbook, nome del foglio e celle da scrivere. Output: file aggiornato sul posto.
    /// </remarks>
    public void ScriviCelle(string percorsoWorkbook, string nomeFoglio, IReadOnlyCollection<CellaDaScrivere> celle)
    {
        if (string.IsNullOrWhiteSpace(percorsoWorkbook))
            throw new ArgumentException("Il percorso del workbook non puo essere vuoto.", nameof(percorsoWorkbook));

        if (!File.Exists(percorsoWorkbook))
            throw new FileNotFoundException("Il workbook master non esiste.", percorsoWorkbook);

        if (celle is null || celle.Count == 0)
            return;

        string percorsoTemporaneo = percorsoWorkbook + ".scrittura-" + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.Copy(percorsoWorkbook, percorsoTemporaneo, overwrite: true);
            AggiornaFoglio(percorsoTemporaneo, nomeFoglio, celle);
            SostituisciFile(percorsoTemporaneo, percorsoWorkbook);
        }
        finally
        {
            if (File.Exists(percorsoTemporaneo))
                File.Delete(percorsoTemporaneo);
        }
    }

    /// <summary>
    /// Sostituisce il workbook originale con la copia aggiornata.
    /// </summary>
    /// <remarks>
    /// Input: file temporaneo aggiornato e file di destinazione. Output: destinazione aggiornata; se il file e bloccato l'eccezione arriva al chiamante.
    /// </remarks>
    private static void SostituisciFile(string percorsoTemporaneo, string percorsoDestinazione)
    {
        // File.Replace conserva gli attributi della destinazione ma fallisce fra volumi diversi:
        // qui i due file stanno nella stessa cartella, quindi la condizione e sempre soddisfatta.
        File.Replace(percorsoTemporaneo, percorsoDestinazione, destinationBackupFileName: null);
    }

    /// <summary>
    /// Riscrive l'XML di un foglio applicando i valori richiesti.
    /// </summary>
    private static void AggiornaFoglio(string percorsoWorkbook, string nomeFoglio, IReadOnlyCollection<CellaDaScrivere> celle)
    {
        using ZipArchive archivio = ZipFile.Open(percorsoWorkbook, ZipArchiveMode.Update);

        string percorsoFoglio = TrovaPercorsoFoglio(archivio, nomeFoglio);
        ZipArchiveEntry entry = archivio.GetEntry(percorsoFoglio)
            ?? throw new InvalidDataException($"Il workbook non contiene il foglio richiesto: {percorsoFoglio}");

        XDocument documento;
        using (Stream lettura = entry.Open())
            documento = XDocument.Load(lettura);

        XElement datiFoglio = documento.Root?.Element(MainNs + "sheetData")
            ?? throw new InvalidDataException($"Il foglio {nomeFoglio} non contiene sheetData.");

        foreach (CellaDaScrivere cella in celle)
            ApplicaValore(datiFoglio, cella);

        // Le formule memorizzate altrove potrebbero non essere piu coerenti con i valori scritti:
        // si chiede a Excel di ricalcolare all'apertura.
        ForzaRicalcolo(archivio);

        entry.Delete();
        ZipArchiveEntry nuovaEntry = archivio.CreateEntry(percorsoFoglio, CompressionLevel.Optimal);
        using Stream scrittura = nuovaEntry.Open();
        documento.Save(scrittura);
    }

    /// <summary>
    /// Imposta il valore di una cella creando riga e cella se non esistono.
    /// </summary>
    private static void ApplicaValore(XElement datiFoglio, CellaDaScrivere cella)
    {
        XElement riga = TrovaOCreaRiga(datiFoglio, cella.Riga);
        XElement elementoCella = TrovaOCreaCella(riga, cella.Riga, cella.Colonna);

        // Si rimuove il contenuto precedente, formula e valore memorizzato compresi.
        elementoCella.RemoveNodes();
        elementoCella.Attribute("t")?.Remove();

        if (cella.Valore is null)
            return;

        if (cella.Valore is double numero)
        {
            elementoCella.Add(new XElement(MainNs + "v", numero.ToString("R", CultureInfo.InvariantCulture)));
            return;
        }

        string testo = cella.Valore.ToString() ?? string.Empty;
        elementoCella.SetAttributeValue("t", "inlineStr");
        elementoCella.Add(new XElement(MainNs + "is",
            new XElement(MainNs + "t",
                new XAttribute(XNamespace.Xml + "space", "preserve"),
                testo)));
    }

    /// <summary>
    /// Restituisce la riga richiesta, inserendola in ordine se manca.
    /// </summary>
    private static XElement TrovaOCreaRiga(XElement datiFoglio, int numeroRiga)
    {
        List<XElement> righe = datiFoglio.Elements(MainNs + "row").ToList();
        XElement? riga = righe.FirstOrDefault(r => LeggiIntero(r.Attribute("r")) == numeroRiga);
        if (riga is not null)
            return riga;

        riga = new XElement(MainNs + "row", new XAttribute("r", numeroRiga));
        XElement? successiva = righe.FirstOrDefault(r => LeggiIntero(r.Attribute("r")) > numeroRiga);
        if (successiva is not null)
            successiva.AddBeforeSelf(riga);
        else
            datiFoglio.Add(riga);

        return riga;
    }

    /// <summary>
    /// Restituisce la cella richiesta, inserendola in ordine di colonna se manca.
    /// </summary>
    private static XElement TrovaOCreaCella(XElement riga, int numeroRiga, int numeroColonna)
    {
        string riferimento = ComponiRiferimento(numeroRiga, numeroColonna);
        List<XElement> celle = riga.Elements(MainNs + "c").ToList();
        XElement? cella = celle.FirstOrDefault(c => string.Equals((string?)c.Attribute("r"), riferimento, StringComparison.OrdinalIgnoreCase));
        if (cella is not null)
            return cella;

        cella = new XElement(MainNs + "c", new XAttribute("r", riferimento));
        XElement? successiva = celle.FirstOrDefault(c => RicavaIndiceColonna((string?)c.Attribute("r") ?? string.Empty) > numeroColonna);
        if (successiva is not null)
            successiva.AddBeforeSelf(cella);
        else
            riga.Add(cella);

        return cella;
    }

    /// <summary>
    /// Chiede a Excel di ricalcolare le formule alla prossima apertura del file.
    /// </summary>
    private static void ForzaRicalcolo(ZipArchive archivio)
    {
        ZipArchiveEntry? entry = archivio.GetEntry("xl/workbook.xml");
        if (entry is null)
            return;

        XDocument workbook;
        using (Stream lettura = entry.Open())
            workbook = XDocument.Load(lettura);

        XElement? radice = workbook.Root;
        if (radice is null)
            return;

        XElement? calcPr = radice.Element(MainNs + "calcPr");
        if (calcPr is null)
        {
            calcPr = new XElement(MainNs + "calcPr");
            radice.Add(calcPr);
        }

        calcPr.SetAttributeValue("fullCalcOnLoad", "1");

        entry.Delete();
        ZipArchiveEntry nuovaEntry = archivio.CreateEntry("xl/workbook.xml", CompressionLevel.Optimal);
        using Stream scrittura = nuovaEntry.Open();
        workbook.Save(scrittura);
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

        string percorso = target.Replace('\\', '/');
        if (percorso.StartsWith("/", StringComparison.Ordinal))
            percorso = percorso.TrimStart('/');
        else if (!percorso.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
            percorso = "xl/" + percorso;

        return percorso;
    }

    private static int LeggiIntero(XAttribute? attributo)
    {
        return attributo is not null && int.TryParse(attributo.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valore)
            ? valore
            : 0;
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

    /// <summary>
    /// Compone il riferimento di cella in stile A1 da riga e colonna a base uno.
    /// </summary>
    public static string ComponiRiferimento(int riga, int colonna)
    {
        if (riga < 1)
            throw new ArgumentOutOfRangeException(nameof(riga), "La riga deve essere maggiore o uguale a uno.");

        if (colonna < 1)
            throw new ArgumentOutOfRangeException(nameof(colonna), "La colonna deve essere maggiore o uguale a uno.");

        string lettere = string.Empty;
        int resto = colonna;
        while (resto > 0)
        {
            int cifra = (resto - 1) % 26;
            lettere = (char)('A' + cifra) + lettere;
            resto = (resto - 1) / 26;
        }

        return lettere + riga.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Descrive una cella da aggiornare nel master dati.
/// </summary>
/// <remarks>
/// Input: riga e colonna a base uno e valore da scrivere; un valore nullo svuota la cella.
/// Output: istruzione di scrittura consumata da <see cref="ScrittoreMasterDatiExcel"/>.
/// I valori numerici vanno passati come double per essere scritti come numeri e non come testo.
/// </remarks>
public readonly record struct CellaDaScrivere(int Riga, int Colonna, object? Valore)
{
    public static CellaDaScrivere Numero(int riga, int colonna, double valore) => new(riga, colonna, valore);

    public static CellaDaScrivere Testo(int riga, int colonna, string? valore) => new(riga, colonna, valore);

    public static CellaDaScrivere Vuota(int riga, int colonna) => new(riga, colonna, null);
}
