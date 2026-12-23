using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace AirCoDe.Aeronautica.MasterDati;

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
    #region Spazi dei nomi OpenXML

    private static readonly XNamespace SpazioNomiRelazioni = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace SpazioNomiPrincipale = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace SpazioNomiRelazioniDocumento = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    #endregion

    #region Scrittura sicura del workbook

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

    #endregion

    #region Aggiornamento dell'XML del foglio

    /// <summary>
    /// Riscrive l'XML di un foglio applicando i valori richiesti.
    /// </summary>
    private static void AggiornaFoglio(string percorsoWorkbook, string nomeFoglio, IReadOnlyCollection<CellaDaScrivere> celle)
    {
        using ZipArchive archivio = ZipFile.Open(percorsoWorkbook, ZipArchiveMode.Update);

        string percorsoFoglio = TrovaPercorsoFoglio(archivio, nomeFoglio);
        ZipArchiveEntry voceFoglio = archivio.GetEntry(percorsoFoglio)
            ?? throw new InvalidDataException($"Il workbook non contiene il foglio richiesto: {percorsoFoglio}");

        XDocument documento;
        using (Stream lettura = voceFoglio.Open())
            documento = XDocument.Load(lettura);

        XElement datiFoglio = documento.Root?.Element(SpazioNomiPrincipale + "sheetData")
            ?? throw new InvalidDataException($"Il foglio {nomeFoglio} non contiene sheetData.");

        foreach (CellaDaScrivere cella in celle)
            ApplicaValore(datiFoglio, cella);

        // Le formule memorizzate altrove potrebbero non essere piu coerenti con i valori scritti:
        // si chiede a Excel di ricalcolare all'apertura.
        ForzaRicalcolo(archivio);

        voceFoglio.Delete();
        ZipArchiveEntry nuovaVoce = archivio.CreateEntry(percorsoFoglio, CompressionLevel.Optimal);
        using Stream scrittura = nuovaVoce.Open();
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
            elementoCella.Add(new XElement(SpazioNomiPrincipale + "v", numero.ToString("R", CultureInfo.InvariantCulture)));
            return;
        }

        string testo = cella.Valore.ToString() ?? string.Empty;
        elementoCella.SetAttributeValue("t", "inlineStr");
        elementoCella.Add(new XElement(SpazioNomiPrincipale + "is",
            new XElement(SpazioNomiPrincipale + "t",
                new XAttribute(XNamespace.Xml + "space", "preserve"),
                testo)));
    }

    #endregion

    #region Ricerca e inserimento di righe e celle

    /// <summary>
    /// Restituisce la riga richiesta, inserendola in ordine se manca.
    /// </summary>
    private static XElement TrovaOCreaRiga(XElement datiFoglio, int numeroRiga)
    {
        List<XElement> righe = datiFoglio.Elements(SpazioNomiPrincipale + "row").ToList();
        XElement? riga = righe.FirstOrDefault(elementoRiga => LeggiIntero(elementoRiga.Attribute("r")) == numeroRiga);
        if (riga is not null)
            return riga;

        riga = new XElement(SpazioNomiPrincipale + "row", new XAttribute("r", numeroRiga));
        XElement? successiva = righe.FirstOrDefault(elementoRiga => LeggiIntero(elementoRiga.Attribute("r")) > numeroRiga);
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
        List<XElement> celle = riga.Elements(SpazioNomiPrincipale + "c").ToList();
        XElement? cella = celle.FirstOrDefault(elementoCella => string.Equals((string?)elementoCella.Attribute("r"), riferimento, StringComparison.OrdinalIgnoreCase));
        if (cella is not null)
            return cella;

        cella = new XElement(SpazioNomiPrincipale + "c", new XAttribute("r", riferimento));
        XElement? successiva = celle.FirstOrDefault(elementoCella => RicavaIndiceColonna((string?)elementoCella.Attribute("r") ?? string.Empty) > numeroColonna);
        if (successiva is not null)
            successiva.AddBeforeSelf(cella);
        else
            riga.Add(cella);

        return cella;
    }

    #endregion

    #region Ricalcolo delle formule all'apertura in Excel

    /// <summary>
    /// Chiede a Excel di ricalcolare le formule alla prossima apertura del file.
    /// </summary>
    private static void ForzaRicalcolo(ZipArchive archivio)
    {
        ZipArchiveEntry? voceWorkbook = archivio.GetEntry("xl/workbook.xml");
        if (voceWorkbook is null)
            return;

        XDocument documentoWorkbook;
        using (Stream lettura = voceWorkbook.Open())
            documentoWorkbook = XDocument.Load(lettura);

        XElement? radice = documentoWorkbook.Root;
        if (radice is null)
            return;

        XElement? proprietaCalcolo = radice.Element(SpazioNomiPrincipale + "calcPr");
        if (proprietaCalcolo is null)
        {
            proprietaCalcolo = new XElement(SpazioNomiPrincipale + "calcPr");
            radice.Add(proprietaCalcolo);
        }

        proprietaCalcolo.SetAttributeValue("fullCalcOnLoad", "1");

        voceWorkbook.Delete();
        ZipArchiveEntry nuovaVoce = archivio.CreateEntry("xl/workbook.xml", CompressionLevel.Optimal);
        using Stream scrittura = nuovaVoce.Open();
        documentoWorkbook.Save(scrittura);
    }

    #endregion

    #region Ricerca del foglio nel pacchetto

    /// <summary>
    /// Percorso dell'XML di un foglio dentro il pacchetto, seguendo la relazione dichiarata nel workbook.
    /// </summary>
    private static string TrovaPercorsoFoglio(ZipArchive archivio, string nomeFoglio)
    {
        ZipArchiveEntry voceWorkbook = archivio.GetEntry("xl/workbook.xml")
            ?? throw new InvalidDataException("Il workbook non contiene xl/workbook.xml.");

        ZipArchiveEntry voceRelazioni = archivio.GetEntry("xl/_rels/workbook.xml.rels")
            ?? throw new InvalidDataException("Il workbook non contiene xl/_rels/workbook.xml.rels.");

        XDocument documentoWorkbook;
        using (Stream flusso = voceWorkbook.Open())
            documentoWorkbook = XDocument.Load(flusso);

        XDocument documentoRelazioni;
        using (Stream flusso = voceRelazioni.Open())
            documentoRelazioni = XDocument.Load(flusso);

        XElement elementoFoglio = documentoWorkbook.Descendants(SpazioNomiPrincipale + "sheet")
            .FirstOrDefault(foglio => string.Equals((string?)foglio.Attribute("name"), nomeFoglio, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Foglio non trovato nel workbook: {nomeFoglio}");

        string idRelazione = (string?)elementoFoglio.Attribute(SpazioNomiRelazioniDocumento + "id")
            ?? throw new InvalidDataException($"Il foglio {nomeFoglio} non ha un relationship id.");

        XElement relazione = documentoRelazioni.Root?.Elements(SpazioNomiRelazioni + "Relationship")
            .FirstOrDefault(candidata => string.Equals((string?)candidata.Attribute("Id"), idRelazione, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Relationship non trovata per il foglio {nomeFoglio}.");

        string destinazione = (string?)relazione.Attribute("Target")
            ?? throw new InvalidDataException($"Relationship senza target per il foglio {nomeFoglio}.");

        // Il percorso della relazione puo essere assoluto nel pacchetto o relativo alla cartella xl.
        string percorso = destinazione.Replace('\\', '/');
        if (percorso.StartsWith("/", StringComparison.Ordinal))
            percorso = percorso.TrimStart('/');
        else if (!percorso.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
            percorso = "xl/" + percorso;

        return percorso;
    }

    #endregion

    #region Riferimenti di riga e colonna

    /// <summary>Valore intero di un attributo; 0 se manca o non e un numero.</summary>
    private static int LeggiIntero(XAttribute? attributo)
    {
        return attributo is not null && int.TryParse(attributo.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valore)
            ? valore
            : 0;
    }

    /// <summary>Indice di colonna a base uno dalle lettere di un riferimento in stile A1.</summary>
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

    #endregion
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
