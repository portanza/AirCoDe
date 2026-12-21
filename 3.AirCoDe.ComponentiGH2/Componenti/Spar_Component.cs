using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Un longherone: posizione in frazione di corda, sezione (listello o tubo), materiale.
/// </summary>
/// <remarks>
/// Input: nome, posizione x/c (1 valore o uno per sezione), forma, larghezza o diametro,
/// altezza, parete del tubo, materiale. Misure in metri, perpendicolari all'asse.
/// Output: <see cref="Longherone"/> per l'ingresso Spars di Wood Wing Structure; non sa
/// ancora com'e fatta l'ala: il controllo del numero di posizioni si fa la.
/// </remarks>
[IoId("1af33fbe-1ab4-4492-b01a-37c960d6d585")]
public sealed class Spar_Component : ComponenteAirCoDe
{
    public Spar_Component()
        : base(
            "Spar",
            "A spar: chord position, section (strip or tube) and material.\n(Un longherone: posizione in corda, sezione e materiale.)",
            "Structure")
    {
    }

    public Spar_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name", "Spar name, e.g. Main Spar.\n(Nome del longherone.)").Set("Main Spar");
        /* 1 */ inputs.AddNumber("Chord Position", "x/c",
            "Axis position as a fraction of chord, at mid thickness: 1 value for all sections, or one per section from the root.\n(Posizione dell'asse in frazione di corda, a meta spessore: 1 valore per tutte le sezioni, o uno per sezione dalla radice.)",
            Access.Twig).Set(0.3);
        /* 2 */ inputs.AddEnum("Section", "Sec",
            "Section shape: Rectangle (strip) or Tube (round tube, or rod if Wall is 0).\n(Forma della sezione: listello rettangolare o tubo tondo.)",
            SezioneLongherone.Rectangle);
        /* 3 */ inputs.AddNumber("Width", "W",
            "Rectangle: width along the chord. Tube: outer diameter. In metres.\n(Rettangolo: larghezza lungo la corda. Tubo: diametro esterno. In metri.)").Set(0.005);
        /* 4 */ inputs.AddNumber("Height", "H",
            "Rectangle: height across the airfoil thickness, in metres. Not used for tubes.\n(Rettangolo: altezza nello spessore, in metri. Non usata per i tubi.)").Set(0.005);
        /* 5 */ inputs.AddNumber("Wall", "t",
            "Tube wall thickness in metres; 0 = solid rod. Not used for rectangles.\n(Spessore di parete del tubo in metri; 0 = tondino pieno.)").Set(0.0);
        /* 6 */ inputs.AddGeneric("Material", "Mat", "Material from the Material component.\n(Materiale dal componente Material.)");
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Spar", "Spar", "The spar, for the Spars input of Wood Wing Structure.\n(Il longherone, per l'ingresso Spars di Wood Wing Structure.)");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string nome)) return;
        if (!accesso.GetItemArray(1, out double[] posizioni)) return;
        accesso.GetItem(2, out SezioneLongherone sezione);
        if (!accesso.GetItem(3, out double larghezza)) return;
        accesso.GetItem(4, out double altezza);
        accesso.GetItem(5, out double parete);
        if (!accesso.GetItem(6, out object datoMateriale)) return;

        if (datoMateriale is not Materiale materiale)
        {
            diagnostica.Errore("Material", "Collega l'uscita del componente Material.");
            return;
        }

        Longherone longherone = new(nome, posizioni, sezione, larghezza, altezza, parete, materiale);

        /* Il numero di sezioni non si conosce qui: si controlla tutto tranne quello (1 posizione = sempre valida). */
        IReadOnlyList<string> problemi = longherone.Valida(posizioni.Length);
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Spar", string.Join("\n", problemi));
            return;
        }

        accesso.SetItem(0, longherone);
    }
}
