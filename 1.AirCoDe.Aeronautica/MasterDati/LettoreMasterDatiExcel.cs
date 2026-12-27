using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace AirCoDe.Aeronautica.MasterDati;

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
    #region Spazi dei nomi OpenXML

    private static readonly XNamespace SpazioNomiRelazioni = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace SpazioNomiFoglio = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace SpazioNomiRelazioniDocumento = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    #endregion

    #region Lettura dei parametri del velivolo

    /// <summary>Foglio dei parametri letto se non se ne indica un altro.</summary>
    public const string FoglioParametriPredefinito = "02_PARAMETRI";

    /// <summary>Legge il parametro con il codice dato (maiuscole e minuscole indifferenti); eccezione se manca.</summary>
    public ParametroAeronautico LeggiParametro(string percorsoWorkbook, string codice, string nomeFoglio = FoglioParametriPredefinito)
    {
        if (string.IsNullOrWhiteSpace(codice))
            throw new ArgumentException("Il codice del parametro non puo essere vuoto.", nameof(codice));

        ParametroAeronautico? parametro = LeggiParametri(percorsoWorkbook, nomeFoglio)
            .FirstOrDefault(candidato => string.Equals(candidato.Codice, codice, StringComparison.OrdinalIgnoreCase));

        if (parametro is null)
            throw new KeyNotFoundException($"Parametro non trovato nel master dati: {codice}");

        return parametro;
    }

    /// <summary>Legge tutti i parametri del foglio: le righe sotto l'intestazione che hanno un codice.</summary>
    public IReadOnlyList<ParametroAeronautico> LeggiParametri(string percorsoWorkbook, string nomeFoglio = FoglioParametriPredefinito)
    {
        if (string.IsNullOrWhiteSpace(percorsoWorkbook))
            throw new ArgumentException("Il percorso del workbook non puo essere vuoto.", nameof(percorsoWorkbook));

        if (!File.Exists(percorsoWorkbook))
            throw new FileNotFoundException("Il workbook master non esiste.", percorsoWorkbook);

        using ZipArchive archivio = ZipFile.OpenRead(percorsoWorkbook);
        List<string> stringheCondivise = LeggiStringheCondivise(archivio);
        string percorsoFoglio = TrovaPercorsoFoglio(archivio, nomeFoglio);
        List<RigaExcel> righe = LeggiRigheFoglio(archivio, percorsoFoglio, stringheCondivise);

        int indiceIntestazione = righe.FindIndex(riga => riga.Celle.Values.Any(cella => string.Equals(cella.Testo, "Codice", StringComparison.OrdinalIgnoreCase)));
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

    #endregion

    #region Stringhe condivise e percorso del foglio

    /// <summary>Tabella delle stringhe condivise del workbook: le celle di tipo "s" ne danno solo l'indice.</summary>
    private static List<string> LeggiStringheCondivise(ZipArchive archivio)
    {
        ZipArchiveEntry? voce = archivio.GetEntry("xl/sharedStrings.xml");
        if (voce is null)
            return new List<string>();

        using Stream flusso = voce.Open();
        XDocument documento = XDocument.Load(flusso);
        return documento.Descendants(SpazioNomiFoglio + "si")
            .Select(elementoStringa => string.Concat(elementoStringa.Descendants(SpazioNomiFoglio + "t").Select(frammento => frammento.Value)))
            .ToList();
    }

    /// <summary>Percorso del foglio dentro l'archivio: dal nome al relationship id, e da questo al file.</summary>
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

        XElement elementoFoglio = documentoWorkbook.Descendants(SpazioNomiFoglio + "sheet")
            .FirstOrDefault(elemento => string.Equals((string?)elemento.Attribute("name"), nomeFoglio, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Foglio non trovato nel workbook: {nomeFoglio}");

        string identificativoRelazione = (string?)elementoFoglio.Attribute(SpazioNomiRelazioniDocumento + "id")
            ?? throw new InvalidDataException($"Il foglio {nomeFoglio} non ha un relationship id.");

        XElement relazione = documentoRelazioni.Root?.Elements(SpazioNomiRelazioni + "Relationship")
            .FirstOrDefault(elemento => string.Equals((string?)elemento.Attribute("Id"), identificativoRelazione, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Relationship non trovata per il foglio {nomeFoglio}.");

        string destinazione = (string?)relazione.Attribute("Target")
            ?? throw new InvalidDataException($"Relationship senza target per il foglio {nomeFoglio}.");

        return NormalizzaPercorsoFoglio(destinazione);
    }

    /// <summary>Porta la destinazione della relazione, relativa o assoluta, al percorso dentro l'archivio (xl/...).</summary>
    private static string NormalizzaPercorsoFoglio(string destinazione)
    {
        string percorso = destinazione.Replace('\\', '/');
        if (percorso.StartsWith("/", StringComparison.Ordinal))
            percorso = percorso.TrimStart('/');
        else if (!percorso.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
            percorso = "xl/" + percorso;

        return percorso;
    }

    #endregion

    #region Righe e celle del foglio

    /// <summary>
    /// Legge le righe di un foglio conservando il numero di riga dichiarato dal file.
    /// </summary>
    /// <remarks>
    /// Input: archivio del workbook, percorso del foglio e stringhe condivise. Output: righe presenti nel file, ciascuna con il proprio numero.
    /// Le righe vuote non compaiono nell'XML: il numero va letto dall'attributo e non dedotto dalla posizione nell'elenco.
    /// </remarks>
    private static List<RigaExcel> LeggiRigheFoglio(ZipArchive archivio, string percorsoFoglio, IReadOnlyList<string> stringheCondivise)
    {
        ZipArchiveEntry voce = archivio.GetEntry(percorsoFoglio)
            ?? throw new InvalidDataException($"Il workbook non contiene il foglio richiesto: {percorsoFoglio}");

        XDocument documento;
        using (Stream flusso = voce.Open())
            documento = XDocument.Load(flusso);

        List<RigaExcel> righe = new();
        int numeroDedotto = 0;
        foreach (XElement elementoRiga in documento.Descendants(SpazioNomiFoglio + "row"))
        {
            numeroDedotto++;
            int numero = int.TryParse((string?)elementoRiga.Attribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int letto)
                ? letto
                : numeroDedotto;
            numeroDedotto = numero;

            Dictionary<int, CellaExcel> celle = new();
            foreach (XElement elementoCella in elementoRiga.Elements(SpazioNomiFoglio + "c"))
            {
                string riferimento = (string?)elementoCella.Attribute("r") ?? string.Empty;
                int colonna = RicavaIndiceColonna(riferimento);
                if (colonna <= 0)
                    continue;

                celle[colonna] = LeggiCella(elementoCella, stringheCondivise);
            }

            righe.Add(new RigaExcel(numero, celle));
        }

        return righe;
    }

    /// <summary>Testo e formula di una cella, secondo il suo tipo: stringa condivisa, testo in linea, booleano o numero.</summary>
    private static CellaExcel LeggiCella(XElement elementoCella, IReadOnlyList<string> stringheCondivise)
    {
        string? tipo = (string?)elementoCella.Attribute("t");
        string? formula = elementoCella.Element(SpazioNomiFoglio + "f")?.Value;
        string? valoreGrezzo = elementoCella.Element(SpazioNomiFoglio + "v")?.Value;
        string? testo = tipo switch
        {
            "s" when int.TryParse(valoreGrezzo, NumberStyles.Integer, CultureInfo.InvariantCulture, out int indice) && indice >= 0 && indice < stringheCondivise.Count => stringheCondivise[indice],
            "inlineStr" => string.Concat(elementoCella.Descendants(SpazioNomiFoglio + "t").Select(frammento => frammento.Value)),
            "b" => valoreGrezzo == "1" ? "TRUE" : valoreGrezzo == "0" ? "FALSE" : valoreGrezzo,
            _ => valoreGrezzo
        };

        return new CellaExcel(testo, formula);
    }

    #endregion

    #region Colonne per etichetta e conversione dei valori

    /// <summary>Indice di colonna per etichetta dell'intestazione; se un'etichetta si ripete vale la prima.</summary>
    private static Dictionary<string, int> CostruisciMappaColonne(Dictionary<int, CellaExcel> rigaIntestazione)
    {
        return rigaIntestazione
            .Where(cella => !string.IsNullOrWhiteSpace(cella.Value.Testo))
            .GroupBy(cella => NormalizzaEtichetta(cella.Value.Testo!))
            .ToDictionary(gruppo => gruppo.Key, gruppo => gruppo.First().Key, StringComparer.OrdinalIgnoreCase);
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

    /// <summary>Numero della colonna (A = 1, AA = 27) dalle lettere del riferimento di cella; 0 se non ce ne sono.</summary>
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

    #endregion

    #region Cella e riga lette dal foglio

    /// <summary>Testo e formula di una cella; entrambi null se la cella e vuota.</summary>
    private readonly record struct CellaExcel(string? Testo, string? Formula)
    {
        public static readonly CellaExcel Vuota = new(null, null);
    }

    /// <summary>
    /// Riga di un foglio con il numero dichiarato dal file e le celle presenti.
    /// </summary>
    private readonly record struct RigaExcel(int Numero, Dictionary<int, CellaExcel> Celle);

    #endregion
}
