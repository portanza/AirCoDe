using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Un materiale da costruzione: nome, densita e fonte del dato.
/// </summary>
/// <remarks>
/// Input: nome, densita in kg/m3, fonte (facoltativa). Output: <see cref="Materiale"/>
/// da collegare a Spar, Skin e Wood Wing Structure. Nessun valore predefinito di densita:
/// la sceglie l'utente, da una scheda tecnica o pesando un campione.
/// </remarks>
[IoId("932b376d-6edd-4e3c-8e4d-d2361a15edc8")]
public sealed class Material_Component : ComponenteAirCoDe
{
    public Material_Component()
        : base(
            "Material",
            "A construction material: name, density and where the density comes from.\n(Un materiale da costruzione: nome, densita e fonte del dato.)",
            "Structure")
    {
    }

    public Material_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "baricentro-solidi.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name", "Material name, e.g. Balsa or Sitka Spruce.\n(Nome del materiale.)");
        /* 1 */ inputs.AddNumber("Density", "Rho",
            "Density in kg/m3. Wood varies a lot from piece to piece: weigh a sample or use a datasheet.\n(Densita in kg/m3. Il legno cambia molto da pezzo a pezzo: pesa un campione o usa una scheda tecnica.)");
        /* 2 */ inputs.AddText("Source", "Src",
            "Optional: where the density comes from (datasheet, handbook, measured sample).\n(Facoltativo: da dove viene la densita.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Material", "Mat", "The material, for Spar, Skin and Wood Wing Structure.\n(Il materiale, per Spar, Skin e Wood Wing Structure.)");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string nome)) return;
        if (!accesso.GetItem(1, out double densita)) return;
        accesso.GetItem(2, out string? fonte);

        Materiale materiale = new(nome, densita, fonte);
        IReadOnlyList<string> problemi = materiale.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Material", string.Join("\n", problemi));
            return;
        }

        accesso.SetItem(0, materiale);
    }
}
