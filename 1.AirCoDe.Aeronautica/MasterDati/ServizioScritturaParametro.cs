using AirCoDe.Aeronautica.Diagnostica;

namespace AirCoDe.Aeronautica.MasterDati;

/// <summary>
/// Orchestra la scrittura di un parametro nel master dati Excel: lettura dello stato
/// attuale, conversione nell'unita dichiarata dal master e aggiornamento delle celle.
/// </summary>
/// <remarks>
/// Input: una <see cref="RichiestaScritturaParametro"/> e un canale di diagnostica.
/// Output: un <see cref="EsitoScritturaParametro"/> con il diario dell'operazione.
/// Il servizio non crea righe nuove: il parametro deve gia esistere nel master.
/// Vive nel progetto di dominio perche non dipende ne da Rhino ne da Grasshopper,
/// e quindi e collaudabile da riga di comando.
/// </remarks>
public sealed class ServizioScritturaParametro
{
    #region Colonne del foglio dei parametri

    private const int ColonnaValore = 5;
    private const int ColonnaFonte = 9;
    private const int ColonnaAffidabilita = 10;
    private const int ColonnaRevisione = 11;
    private const int ColonnaNote = 13;

    #endregion

    #region Lettore e scrittore del master dati

    private readonly LettoreMasterDatiExcel _lettore;

    private readonly ScrittoreMasterDatiExcel _scrittore;

    /// <summary>
    /// Crea il servizio con lettore e scrittore predefiniti del master dati.
    /// </summary>
    /// <remarks>Input: nessuno. Output: servizio pronto all'uso.</remarks>
    public ServizioScritturaParametro()
        : this(new LettoreMasterDatiExcel(), new ScrittoreMasterDatiExcel())
    {
    }

    /// <summary>
    /// Crea il servizio con lettore e scrittore forniti dal chiamante.
    /// </summary>
    /// <remarks>
    /// Input: lettore e scrittore del master dati. Output: servizio pronto all'uso.
    /// Questo costruttore esiste per poter sostituire le dipendenze nei collaudi.
    /// </remarks>
    public ServizioScritturaParametro(LettoreMasterDatiExcel lettore, ScrittoreMasterDatiExcel scrittore)
    {
        _lettore = lettore;
        _scrittore = scrittore;
    }

    #endregion

    #region Esecuzione della richiesta

    /// <summary>
    /// Esegue la richiesta, in anteprima oppure scrivendo davvero sul file.
    /// </summary>
    /// <remarks>
    /// Input: richiesta di scrittura e canale di diagnostica su cui segnalare gli errori.
    /// Output: esito con diario, valore precedente e stato. In caso di errore il diario
    /// riporta comunque quanto era stato accertato fino a quel punto.
    /// </remarks>
    public EsitoScritturaParametro Esegui(RichiestaScritturaParametro richiesta, IDiagnostica diagnostica)
    {
        if (!ValidaRichiesta(richiesta, diagnostica))
            return EsitoScritturaParametro.Fallito();

        ParametroAeronautico? parametro = CercaParametro(richiesta, diagnostica);

        if (parametro is null)
            return EsitoScritturaParametro.Fallito();

        string unitaMaster = parametro.Unita ?? string.Empty;

        if (!ConvertitoreUnita.ProvaConverti(
                richiesta.Valore, richiesta.UnitaModello, unitaMaster,
                out double valoreConvertito, out string messaggioConversione))
        {
            diagnostica.Errore("Conversione non riuscita", messaggioConversione);
            return EsitoScritturaParametro.Fallito();
        }

        List<string> diario =
        [
            $"Parametro {parametro.Codice} alla riga {parametro.Riga}: {parametro.Descrizione}",
            $"Valore attuale nel master: {parametro.ValoreTesto ?? "(vuoto)"} {unitaMaster}".TrimEnd(),
            messaggioConversione,
            $"Fonte {richiesta.CodiceFonte}, affidabilita {richiesta.Affidabilita}",
        ];

        if (!richiesta.Scrivi)
        {
            diario.Add("Anteprima: il master non e stato modificato. Portare Write a vero per scrivere.");
            return new EsitoScritturaParametro(diario, parametro.ValoreTesto, false, "anteprima");
        }

        return Scrivi(richiesta, parametro, valoreConvertito, diario, diagnostica);
    }

    #endregion

    #region Controllo della richiesta e ricerca del parametro

    /// <summary>
    /// Verifica che percorso, codice e unita della richiesta siano utilizzabili.
    /// </summary>
    /// <remarks>
    /// Input: richiesta e canale di diagnostica. Output: true se la richiesta e valida,
    /// false con l'errore gia segnalato in caso contrario.
    /// </remarks>
    private static bool ValidaRichiesta(RichiestaScritturaParametro richiesta, IDiagnostica diagnostica)
    {
        if (!GuardiaMasterDati.ProvaValidaAccesso(richiesta.PercorsoWorkbook, richiesta.CodiceParametro, diagnostica))
            return false;

        if (!ConvertitoreUnita.UnitaRiconosciuta(richiesta.UnitaModello))
        {
            diagnostica.Errore(
                "Unita non riconosciuta",
                $"Unita del modello non riconosciuta: {richiesta.UnitaModello}. Usare mm, cm, m, deg o rad.");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Cerca nel master la riga del parametro richiesto.
    /// </summary>
    /// <remarks>
    /// Input: richiesta e canale di diagnostica. Output: il parametro trovato, oppure null
    /// con l'errore gia segnalato se il file non e leggibile, se il codice non esiste o se
    /// la riga non e determinabile.
    /// </remarks>
    private ParametroAeronautico? CercaParametro(RichiestaScritturaParametro richiesta, IDiagnostica diagnostica)
    {
        IReadOnlyList<ParametroAeronautico> parametri;

        try
        {
            parametri = _lettore.LeggiParametri(richiesta.PercorsoWorkbook);
        }
        catch (Exception eccezione) when (eccezione is IOException or InvalidDataException or ArgumentException)
        {
            diagnostica.Errore("Lettura non riuscita", eccezione.Message);
            return null;
        }

        ParametroAeronautico? parametro = parametri.FirstOrDefault(
            candidato => string.Equals(candidato.Codice, richiesta.CodiceParametro, StringComparison.OrdinalIgnoreCase));

        if (parametro is null)
        {
            diagnostica.Errore(
                "Parametro assente",
                $"Parametro non presente nel master: {richiesta.CodiceParametro}. Il componente non crea righe nuove.");
            return null;
        }

        if (parametro.Riga < 1)
        {
            diagnostica.Errore("Riga sconosciuta", $"Riga non determinata per il parametro {richiesta.CodiceParametro}.");
            return null;
        }

        return parametro;
    }

    #endregion

    #region Scrittura delle celle nel master

    /// <summary>
    /// Aggiorna le celle del master con valore, fonte, affidabilita e annotazioni.
    /// </summary>
    /// <remarks>
    /// Input: richiesta, parametro individuato, valore gia convertito, diario in corso e
    /// canale di diagnostica. Output: esito della scrittura. Un file aperto in Excel
    /// produce un errore esplicito invece di una eccezione generica.
    /// </remarks>
    private EsitoScritturaParametro Scrivi(
        RichiestaScritturaParametro richiesta,
        ParametroAeronautico parametro,
        double valoreConvertito,
        List<string> diario,
        IDiagnostica diagnostica)
    {
        int riga = parametro.Riga;

        List<CellaDaScrivere> celle =
        [
            CellaDaScrivere.Numero(riga, ColonnaValore, valoreConvertito),
            CellaDaScrivere.Testo(riga, ColonnaFonte, richiesta.CodiceFonte),
            CellaDaScrivere.Testo(riga, ColonnaAffidabilita, richiesta.Affidabilita),
        ];

        if (!string.IsNullOrWhiteSpace(richiesta.Revisione))
            celle.Add(CellaDaScrivere.Testo(riga, ColonnaRevisione, richiesta.Revisione!));

        if (!string.IsNullOrWhiteSpace(richiesta.Nota))
            celle.Add(CellaDaScrivere.Testo(riga, ColonnaNote, richiesta.Nota!));

        try
        {
            _scrittore.ScriviCelle(richiesta.PercorsoWorkbook, LettoreMasterDatiExcel.FoglioParametriPredefinito, celle);
            diario.Add($"Scritte {celle.Count} celle nel master.");
            return new EsitoScritturaParametro(diario, parametro.ValoreTesto, true, "scritto");
        }
        catch (IOException)
        {
            diagnostica.Errore(
                "File bloccato",
                "Impossibile scrivere: il master e aperto in Excel. Chiudilo e riprova.");
            diario.Add("Scrittura non riuscita: file bloccato.");
            return new EsitoScritturaParametro(diario, parametro.ValoreTesto, false, "bloccato");
        }
        catch (Exception eccezione) when (eccezione is UnauthorizedAccessException or InvalidDataException)
        {
            diagnostica.Errore("Scrittura non riuscita", eccezione.Message);
            diario.Add("Scrittura non riuscita: " + eccezione.Message);
            return new EsitoScritturaParametro(diario, parametro.ValoreTesto, false, "errore");
        }
    }

    #endregion
}
