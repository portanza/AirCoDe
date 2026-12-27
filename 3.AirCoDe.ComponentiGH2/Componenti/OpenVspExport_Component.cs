using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Geometria.Ali;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Passa a OpenVSP il velivolo: scrive lo script che lo ricostruisce, ala, piani di coda, fusoliera e ruote, e, se richiesto,
/// lo esegue con vspscript.exe per salvare il modello .vsp3.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala, altre superfici, fusoliera e condizione di volo (queste due trovate senza filo), file dello script, file .vsp3,
/// cartella di OpenVSP, Run.
/// Output: testo dello script e diario. OpenVSP approssima la superficie con i suoi tratti
/// e la usa per le analisi (VSPAERO): la superficie di dettaglio resta in Rhino.
/// Il modello ha le stesse forme di VSPAERO Polar e, con la condizione di volo, le impostazioni di Parasite Drag gia pronte: premendo Calculate
/// in OpenVSP esce il CD0 dell'intero velivolo (<see cref="ScrittoreScriptVelivolo"/>).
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
            "OpenVSP Export",
            "Writes the OpenVSP script that rebuilds the aircraft: wing, tail surfaces, fuselage and wheels; with Run, saves the .vsp3 through vspscript.exe. In OpenVSP, Analysis > Parasite Drag > Calculate gives the CD0 of the whole aircraft.\n(Scrive lo script OpenVSP che ricostruisce il velivolo: ala, piani di coda, fusoliera e ruote; con Run salva il .vsp3 tramite vspscript.exe. In OpenVSP, Analysis > Parasite Drag > Calculate da il CD0 dell'intero velivolo.)",
            "VSP")
    {
    }

    public OpenVspExport_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "master-scrivi.png";

    /// <summary>Ingressi trovati senza filo.</summary>
    private const int IngressoFusoliera = 2, IngressoCondizione = 3;

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(IngressoFusoliera, Voci.Fusoliera), new(IngressoCondizione, Voci.CondizioneVolo)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition: the reference surface of the coefficients.\n(Dati dell'ala da Wing Definition: la superficie di riferimento dei coefficienti.)");
        /* 1 */ inputs.AddGeneric("Other Surfaces", "Srf",
            "Optional: Horizontal Tail and Vertical Tail. Names must differ.\n(Facoltativo: Horizontal Tail e Vertical Tail. I nomi devono essere diversi.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 2 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional: fuselage from Fuselage, with its wheels; found without a wire.\n(Facoltativo: fusoliera del componente Fuselage, con le sue ruote; trovata senza filo.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddGeneric("Flight Condition", "FC",
            "Optional: from Wind Frame, found without a wire. Speed, air and reference surface go into the Parasite Drag settings of the model, in SI units.\n(Facoltativo: da Wind Frame, trovata senza filo. Velocita, aria e superficie di riferimento vanno nelle impostazioni Parasite Drag del modello, in unita SI.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddText("Script File", "Script",
            "Path of the .vspscript file to write; empty = a file with the name of the wing in the temporary folder, shown in Log.\n(Percorso del file .vspscript da scrivere; vuoto = un file col nome dell'ala nella cartella temporanea, scritto in Log.)",
            Access.Item, Requirement.MayBeMissing);
        /* 5 */ inputs.AddText("VSP3 File", "Vsp3",
            "Path of the .vsp3 model the script saves; empty = same name as the script.\n(Percorso del modello .vsp3 che lo script salva; vuoto = stesso nome dello script.)",
            Access.Item, Requirement.MayBeMissing);
        /* 6 */ IngressoOpenVsp.Aggiungi(inputs);
        /* 7 */ inputs.AddBoolean("Run", "Run",
            "Run vspscript.exe now. Use a button: with a toggle it runs at every recompute.\n(Esegue vspscript.exe ora. Serve un pulsante: con un interruttore riparte a ogni ricalcolo.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Script", "Txt", "Text of the generated script.\n(Testo dello script generato.)");
        /* 1 */ outputs.AddText("Log", "Log", "What was written and what OpenVSP printed.\n(Cosa e stato scritto e cosa ha stampato OpenVSP.)", Access.Twig);
        /* 2 */ outputs.AddText("VSP3 File", "Vsp3", "Path of the OpenVSP model, once it exists: wire it to OpenVSP Wing Import, which then rereads it after every Run.\n(Percorso del modello OpenVSP, quando esiste: va collegato a OpenVSP Wing Import, che lo rilegge dopo ogni Run.)");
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
        List<DefinizioneAla> superfici = [ala];
        foreach (object altro in LeggiLista<object>(accesso, 1))
        {
            if (!AlaConProfili.Prova(altro, out AlaConProfili superficie))
            {
                diagnostica.Errore("Other Surfaces", "Un elemento non e una definizione di superficie: collega Horizontal Tail o Vertical Tail.");
                return;
            }
            superfici.Add(superficie.Definizione);
        }
        if (!LeggiFacoltativo(accesso, IngressoFusoliera, "Fuselage", "Fuselage del componente Fuselage", diagnostica, out DefinizioneFusoliera? fusoliera)
            || !LeggiFacoltativo(accesso, IngressoCondizione, "Flight Condition", "Flight Condition di Wind Frame", diagnostica, out CondizioneVolo? condizione)) return;

        if (!accesso.GetItem(4, out string percorsoScript) || string.IsNullOrWhiteSpace(percorsoScript))
        {
            string nomeFile = string.Concat(ala.Nome.Select(lettera => System.IO.Path.GetInvalidFileNameChars().Contains(lettera) ? '_' : lettera));
            percorsoScript = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", "OpenVSP", (nomeFile.Length > 0 ? nomeFile : "Wing") + ".vspscript");
        }
        if (!accesso.GetItem(5, out string percorsoVsp3) || string.IsNullOrWhiteSpace(percorsoVsp3))
            percorsoVsp3 = System.IO.Path.ChangeExtension(percorsoScript, ".vsp3");
        accesso.GetItem(6, out string cartellaOpenVsp);
        accesso.GetItem(7, out bool esegui);

        string script;
        try
        {
            script = ScrittoreScriptVelivolo.Scrivi(superfici, fusoliera, condizione?.Corrente, percorsoVsp3);
        }
        catch (ArgumentException eccezione)
        {
            diagnostica.Errore("Dati del velivolo", eccezione.Message);
            return;
        }
        string chiave = string.Join("\n", percorsoScript, cartellaOpenVsp, EsecutoreVspScript.ImprontaProfili(superfici), script);
        (_, ModelloScritto? modello) = _calcoli.Chiedi(chiave, esegui, arresto =>
        {
            EsitoVspScript scritto = EsecutoreVspScript.ScriviEdEsegui(cartellaOpenVsp, percorsoScript, script, percorsoVsp3, null, 120, arresto).Esito;
            return new ModelloScritto(scritto, File.GetLastWriteTimeUtc(percorsoVsp3));
        }, annullamento);
        EsitoVspScript? esito = modello?.Esito;

        /* Lo script si scrive sempre; se e gia quello (l'ha appena eseguito OpenVSP) non si tocca. */
        accesso.SetItem(0, script);
        try
        {
            if (!File.Exists(percorsoScript) || File.ReadAllText(percorsoScript) != script)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(percorsoScript))!);
                File.WriteAllText(percorsoScript, script);
            }
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            diagnostica.Errore("Script File", $"Non riesco a scrivere in {percorsoScript}: {eccezione.Message}");
            return;
        }
        List<string> diario = [$"Script scritto: {percorsoScript}", $"Nel modello: {string.Join(", ", [.. superfici.Select(superficie => superficie.Nome), .. fusoliera is null ? Array.Empty<string>() : [fusoliera.Nome, .. fusoliera.Ruote.Select(ruota => ruota.Nome)]])}"];

        if (condizione is null)
            diario.Add("Senza Flight Condition: in Parasite Drag mancano velocita e aria, da scrivere a mano in OpenVSP.");

        /* Esito dell'ultima esecuzione di questo script: resta visibile anche rilasciato il pulsante. */
        if (esito is not null)
        {
            int salvato = diario.Count;
            diario.Add(esito.Riuscita ? $"Modello salvato: {percorsoVsp3}" : $"vspscript non e riuscito (codice {esito.CodiceUscita}).");
            diario.AddRange(esito.Righe);
            if (!esito.Riuscita)
                diagnostica.Errore("OpenVSP", $"{diario[^1]} Vedi Log.");
            else if (File.GetLastWriteTimeUtc(percorsoVsp3) != modello!.Ora)
            {
                /* Un altro velivolo salvato sullo stesso file, o il modello modificato in OpenVSP. */
                diario[salvato] = $"Modello cambiato dopo il salvataggio: {percorsoVsp3}";
                diagnostica.Avviso("VSP3 File", "Il file .vsp3 e stato modificato dopo l'ultimo Run: attiva Run per riscriverlo.");
            }
        }

        accesso.SetTwig(1, [.. diario], null, null);

        // Il percorso esce solo se il modello c'e: a valle Import si ricalcola insieme a questo
        // componente, quindi dopo un Run rilegge il file appena scritto.
        if (File.Exists(percorsoVsp3))
            accesso.SetItem(2, percorsoVsp3);
    }

    #endregion
}
