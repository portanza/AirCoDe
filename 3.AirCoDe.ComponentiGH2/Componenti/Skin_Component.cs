using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Un rivestimento sottile: tela, film, compensato del cassone (D-box).
/// </summary>
/// <remarks>
/// Input: nome, estensione in corda dal bordo d'entrata, materiale e spessore, oppure la
/// massa per unita di superficie gia nota (come la danno i fornitori di tela e film).
/// Output: <see cref="Rivestimento"/> per l'ingresso Skins di Wood Wing Structure.
/// Massa areale = densita x spessore, se non e data direttamente.
/// </remarks>
[IoId("b5cd7ae4-8064-4a49-961a-b92801148e50")]
public sealed class Skin_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Skin_Component()
        : base(
            "Skin",
            "A thin skin: covering film or fabric, or the plywood of a D-box.\n(Un rivestimento sottile: film o tela, o il compensato di un cassone.)",
            "Structure")
    {
    }

    public Skin_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name", "Skin name, e.g. Covering or D-box.\n(Nome del rivestimento.)").Set("Covering");
        /* 1 */ inputs.AddNumber("Chord Extent", "x/c",
            "How far back from the leading edge the skin goes, upper and lower, as a fraction of chord; 1 = whole airfoil.\n(Fin dove arriva il rivestimento dal bordo d'entrata, sopra e sotto, in frazione di corda; 1 = tutto il profilo.)").Set(1.0);
        /* 2 */ inputs.AddGeneric("Material", "Mat",
            "Material from the Material component; used with Thickness if Areal Mass is not given.\n(Materiale; si usa con Thickness se Areal Mass non e data.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddNumber("Thickness", "t",
            "Skin thickness in metres.\n(Spessore del rivestimento in metri.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Areal Mass", "mA",
            "Optional: mass per unit area in kg/m2 (e.g. 0.05 for 50 g/m2), as given by the supplier. Overrides Material and Thickness.\n(Facoltativo: massa per unita di superficie in kg/m2, come la danno i fornitori. Prevale su Material e Thickness.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Skin", "Skin", "The skin, for the Skins input of Wood Wing Structure.\n(Il rivestimento, per l'ingresso Skins di Wood Wing Structure.)");
    }

    #endregion

    #region Rivestimento e sua massa per unita di superficie

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string nome)) return;
        if (!accesso.GetItem(1, out double estensione)) return;
        bool conMateriale = accesso.GetItem(2, out object? datoMateriale);
        bool conSpessore = accesso.GetItem(3, out double spessore);
        bool conMassaAreale = accesso.GetItem(4, out double massaAreale);

        Materiale? materiale = datoMateriale as Materiale;
        if (conMateriale && materiale is null)
        {
            diagnostica.Errore("Material", "Collega l'uscita del componente Material.");
            return;
        }

        if (!conMassaAreale)
        {
            if (materiale is null || !conSpessore)
            {
                diagnostica.Errore("Skin", "Servono Areal Mass, oppure Material e Thickness.");
                return;
            }

            /* Guscio sottile: massa per unita di superficie = densita x spessore. */
            massaAreale = materiale.Densita * spessore;
        }

        Rivestimento rivestimento = new(nome, estensione, massaAreale, materiale?.Nome ?? string.Empty, materiale);
        IReadOnlyList<string> problemi = rivestimento.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Skin", string.Join("\n", problemi));
            return;
        }

        accesso.SetItem(0, rivestimento);
    }

    #endregion
}
