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
    /// <summary>Calcolo in secondo piano: sopravvive all'annullamento della soluzione, non al cambio degli ingressi.</summary>
    private readonly CalcoloInCorso<EsitoVspScript> _calcolo = new();

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcolo.Ferma();

    public OpenVspExport_Component()
        : base(
            "OpenVSP Wing Export",
            "Writes the OpenVSP script that rebuilds the wing; with Run, saves the .vsp3 through vspscript.exe.\n(Scrive lo script OpenVSP che ricostruisce l'ala; con Run salva il .vsp3 tramite vspscript.exe.)",
            "VSP")
    {
    }

    public OpenVspExport_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "master-scrivi.png";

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

        List<string> diario = [];

        string script = ScrittoreScriptVsp.Scrivi(ala, percorsoVsp3);
        /* Lo stesso script gia in esecuzione (pulsante Run premuto e rilasciato) non si riscrive:
           vspscript lo sta leggendo. Si aspetta il suo esito anche con Run spento. */
        string chiave = string.Join("\n", percorsoScript, cartellaOpenVsp, script);
        bool inCorso = _calcolo.Contiene(chiave);
        if (!inCorso)
        {
            _calcolo.Ferma();
            File.WriteAllText(percorsoScript, script);
        }
        diario.Add($"Script scritto: {percorsoScript}");

        if (esegui || inCorso)
        {
            if (string.IsNullOrWhiteSpace(cartellaOpenVsp))
            {
                diagnostica.Errore("OpenVSP Folder", "Per eseguire lo script serve la cartella di OpenVSP.");
            }
            else
            {
                EsitoVspScript esito = _calcolo.Attendi(chiave,
                    arresto => EsecutoreVspScript.Esegui(cartellaOpenVsp, percorsoScript, annullamento: arresto), annullamento);
                diario.Add(esito.Riuscita ? $"Modello salvato: {percorsoVsp3}" : $"vspscript terminato con codice {esito.CodiceUscita}.");
                diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

                if (!esito.Riuscita)
                    diagnostica.Errore("OpenVSP", "vspscript non e riuscito: vedi Log.");
            }
        }

        accesso.SetItem(0, script);
        accesso.SetTwig(1, [.. diario], null, null);

        // Il percorso esce solo se il modello c'e: a valle Import si ricalcola insieme a questo
        // componente, quindi dopo un Run rilegge il file appena scritto.
        if (File.Exists(percorsoVsp3))
            accesso.SetItem(2, percorsoVsp3);
    }
}
