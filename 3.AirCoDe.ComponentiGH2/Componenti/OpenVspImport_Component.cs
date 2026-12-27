using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Legge un'ala da un modello OpenVSP (.vsp3) e la restituisce come definizione AirCoDe.
/// </summary>
/// <remarks>
/// Input: file .vsp3 e nome dell'ala (vuoto = la prima).
/// Output: definizione dell'ala (si collega a Wing come quella di Wing Definition), nomi dei
/// profili per sezione, diario degli avvisi. Il file viene solo letto: OpenVSP non parte.
/// </remarks>
[IoId("c47b2e19-6a0d-4e3f-8b51-7f9d2a6e0c84")]
public sealed class OpenVspImport_Component : ComponenteAirCoDe
{
    #region Costruzione del componente e icona

    public OpenVspImport_Component()
        : base(
            "OpenVSP Wing Import",
            "Reads a wing from an OpenVSP .vsp3 model.\n(Legge un'ala da un modello OpenVSP .vsp3.)",
            "VSP")
    {
    }

    public OpenVspImport_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "master-leggi.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("VSP3 File", "Vsp3", "Path of the .vsp3 model.\n(Percorso del modello .vsp3.)");
        /* 1 */ inputs.AddText("Wing Name", "Name",
            "Name of the wing in the model; empty = the first wing.\n(Nome dell'ala nel modello; vuoto = la prima ala.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Wing Definition", "WDef", "Wing data, as from Wing Definition.\n(Dati dell'ala, come da Wing Definition.)");
        /* 1 */ outputs.AddText("Airfoil Names", "Af", "Airfoil name of each section, as stored by OpenVSP.\n(Nome del profilo di ogni sezione, come lo salva OpenVSP.)", Access.Twig);
        /* 2 */ outputs.AddText("Log", "Log", "What could not be carried over exactly.\n(Cio che non e stato possibile riportare esattamente.)", Access.Twig);
    }

    #endregion

    #region Lettura dell'ala dal file .vsp3

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string percorsoVsp3)) return;
        accesso.GetItem(1, out string nomeAla);

        if (!File.Exists(percorsoVsp3))
        {
            diagnostica.Errore("VSP3 File", $"File non trovato: {percorsoVsp3}");
            return;
        }

        LetturaAlaVsp lettura = LettoreVsp3.Leggi(File.ReadAllText(percorsoVsp3), nomeAla);

        if (lettura.Ala is null)
            diagnostica.Errore("Ala non letta", string.Join(" ", lettura.Avvisi));
        else
            accesso.SetItem(0, lettura.Ala);

        accesso.SetTwig(1, [.. lettura.NomiProfili.Select(nome => nome ?? "")], null, null);
        accesso.SetTwig(2, [.. lettura.Avvisi], null, null);
    }

    #endregion
}
