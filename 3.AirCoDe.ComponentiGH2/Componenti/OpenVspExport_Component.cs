using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Geometria.Ali;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Passa a OpenVSP i dati dell'ala: scrive lo script che la ricostruisce e, se richiesto,
/// lo esegue con vspscript.exe per salvare il modello .vsp3.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala, file dello script, file .vsp3, cartella di OpenVSP, Run.
/// Output: testo dello script e diario. OpenVSP approssima la superficie con i suoi tratti
/// e la usa per le analisi (VSPAERO): la superficie di dettaglio resta in Rhino.
/// Lo script si scrive sempre (e solo un file di testo); OpenVSP parte solo con Run = true.
/// </remarks>
[IoId("9a3e5c71-4d2b-4f8a-b6c0-2e7d1a9f4b33")]
public sealed class OpenVspExport_Component : ComponenteAirCoDe
{
    #region Calcoli di OpenVSP in secondo piano e memoria dei risultati

    /// <summary>Esito di vspscript e ora del file .vsp3 subito dopo.</summary>
    private sealed record ModelloScritto(EsitoVspScript Esito, DateTime Ora);

    /// <summary>Calcoli in secondo piano e memoria dei casi gia calcolati (<see cref="GestoreCalcoli{T}"/>).</summary>
    private readonly GestoreCalcoli<ModelloScritto> _calcoli = new(modello => modello.Esito.Riuscita, ripeti: true);

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _calcoli.ApriGiro(gettone, iterazioni);

    /// <inheritdoc />
    protected override void ChiudiGiro(CancellationToken gettone) => _calcoli.ChiudiGiro(gettone);

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcoli.Ferma();

    #endregion

    #region Creazione, lettura da file e icona del componente

    public OpenVspExport_Component()
        : base(
            "OpenVSP Wing Export",
            "Writes the OpenVSP script that rebuilds the wing; with Run, saves the .vsp3 through vspscript.exe.\n(Scrive lo script OpenVSP che ricostruisce l'ala; con Run salva il .vsp3 tramite vspscript.exe.)",
            "VSP")
    {
    }

    public OpenVspExport_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "master-scrivi.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition.\n(Dati dell'ala da Wing Definition.)");
        /* 1 */ inputs.AddText("Script File", "Script",
            "Path of the .vspscript file to write.\n(Percorso del file .vspscript da scrivere.)");
        /* 2 */ inputs.AddText("VSP3 File", "Vsp3",
            "Path of the .vsp3 model the script saves; empty = same name as the script.\n(Percorso del modello .vsp3 che lo script salva; vuoto = stesso nome dello script.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddText("OpenVSP Folder", "VspDir",
            "Folder of the OpenVSP installation, containing vspscript.exe. Needed only with Run.\n(Cartella di installazione di OpenVSP, con vspscript.exe. Serve solo con Run.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddBoolean("Run", "Run",
            "Run vspscript.exe now. Use a button: with a toggle it runs at every recompute.\n(Esegue vspscript.exe ora. Usa un pulsante: con un interruttore riparte a ogni ricalcolo.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Script", "Txt", "Text of the generated script.\n(Testo dello script generato.)");
        /* 1 */ outputs.AddText("Log", "Log", "What was written and what OpenVSP printed.\n(Cosa e stato scritto e cosa ha stampato OpenVSP.)", Access.Twig);
        /* 2 */ outputs.AddText("VSP3 File", "Vsp3", "Path of the OpenVSP model, once it exists: wire it to OpenVSP Wing Import, which then rereads it after every Run.\n(Percorso del modello OpenVSP, quando esiste: collegalo a OpenVSP Wing Import, che lo rilegge dopo ogni Run.)");
    }

    #endregion

    #region Scrittura dello script ed esecuzione con vspscript

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out object dato)) return;
        if (!AlaConProfili.Prova(dato, out AlaConProfili alaConProfili))
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition.");
            return;
        }

        /* A OpenVSP servono solo i numeri e i file dei profili, che sono nella definizione. */
        DefinizioneAla ala = alaConProfili.Definizione;

        if (!accesso.GetItem(1, out string percorsoScript)) return;
        if (!accesso.GetItem(2, out string percorsoVsp3) || string.IsNullOrWhiteSpace(percorsoVsp3))
            percorsoVsp3 = System.IO.Path.ChangeExtension(percorsoScript, ".vsp3");
        accesso.GetItem(3, out string cartellaOpenVsp);
        accesso.GetItem(4, out bool esegui);

        string script = ScrittoreScriptVsp.Scrivi(ala, percorsoVsp3);
        string chiave = string.Join("\n", percorsoScript, cartellaOpenVsp, EsecutoreVspScript.ImprontaProfili([ala]), script);
        (_, ModelloScritto? modello) = _calcoli.Chiedi(chiave, esegui, arresto =>
        {
            EsitoVspScript scritto = EsecutoreVspScript.ScriviEdEsegui(cartellaOpenVsp, percorsoScript, script, percorsoVsp3, null, 120, arresto).Esito;
            return new ModelloScritto(scritto, File.GetLastWriteTimeUtc(percorsoVsp3));
        }, annullamento);
        EsitoVspScript? esito = modello?.Esito;

        /* Lo script si scrive sempre; se e gia quello (l'ha appena eseguito OpenVSP) non si tocca. */
        if (!File.Exists(percorsoScript) || File.ReadAllText(percorsoScript) != script)
            File.WriteAllText(percorsoScript, script);
        List<string> diario = [$"Script scritto: {percorsoScript}"];

        /* Esito dell'ultima esecuzione di questo script: resta visibile anche rilasciato il pulsante. */
        if (esito is not null)
        {
            diario.Add(esito.Riuscita ? $"Modello salvato: {percorsoVsp3}" : $"vspscript non e riuscito (codice {esito.CodiceUscita}).");
            diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            if (!esito.Riuscita)
                diagnostica.Errore("OpenVSP", $"{diario[^1]} Vedi Log.");
            else if (File.GetLastWriteTimeUtc(percorsoVsp3) != modello!.Ora)
            {
                /* Un'altra ala salvata sullo stesso file, o il modello modificato in OpenVSP. */
                diario[1] = $"Modello cambiato dopo il salvataggio: {percorsoVsp3}";
                diagnostica.Avviso("VSP3 File", "Il file .vsp3 e stato modificato dopo l'ultimo Run di quest'ala: attiva Run per riscriverlo.");
            }
        }

        accesso.SetItem(0, script);
        accesso.SetTwig(1, [.. diario], null, null);

        // Il percorso esce solo se il modello c'e: a valle Import si ricalcola insieme a questo
        // componente, quindi dopo un Run rilegge il file appena scritto.
        if (File.Exists(percorsoVsp3))
            accesso.SetItem(2, percorsoVsp3);
    }

    #endregion
}
