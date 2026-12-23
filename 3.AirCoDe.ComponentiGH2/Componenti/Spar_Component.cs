using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Un longherone: posizione in frazione di corda, sezione (listello, tubo, I, C, T, cassone), materiale.
/// </summary>
/// <remarks>
/// Input: nome, posizione x/c (1 valore o uno per sezione), forma, larghezza o diametro,
/// altezza, parete del tubo, spessori di anima e solette, materiali. Misure in metri, perpendicolari all'asse.
/// Output: <see cref="Longherone"/> per l'ingresso Spars di Wood Wing Structure; non sa
/// ancora com'e fatta l'ala: il controllo del numero di posizioni si fa la.
/// </remarks>
[IoId("1af33fbe-1ab4-4492-b01a-37c960d6d585")]
public sealed class Spar_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Spar_Component()
        : base(
            "Spar",
            "A spar: chord position, section (strip, tube, I, C, T, box) and material.\n(Un longherone: posizione in corda, sezione e materiale.)",
            "Structure")
    {
    }

    public Spar_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name", "Spar name, e.g. Main Spar.\n(Nome del longherone.)").Set("Main Spar");
        /* 1 */ inputs.AddNumber("Chord Position", "x/c",
            "Axis position as a fraction of chord, at mid thickness: 1 value for all sections, or one per section from the root.\n(Posizione dell'asse in frazione di corda, a meta spessore: 1 valore per tutte le sezioni, o uno per sezione dalla radice.)",
            Access.Twig).Set(0.3);
        /* 2 */ inputs.AddEnum("Section", "Sec",
            "Section shape: Rectangle (solid strip), Tube (round tube, or rod if Wall is 0), I (two caps, web in the middle), C (two caps, web on the leading edge side), CAft (the same with the web on the trailing edge side, for a rear spar ahead of a hinge), T (upper cap, web in the middle), Box (two caps, two webs).\n(Forma della sezione: listello pieno; tubo tondo; I, due solette e un'anima al centro; C, due solette e un'anima sul lato del bordo d'entrata; CAft, lo stesso con l'anima sul lato del bordo d'uscita, per il longherone secondario davanti a una cerniera; T, soletta sul dorso e anima al centro; cassone, due solette e due anime.)",
            SezioneLongherone.Rectangle);
        /* 3 */ inputs.AddNumber("Width", "W",
            "Width along the chord (of the caps, if any). Tube: outer diameter. In metres.\n(Larghezza lungo la corda, delle solette se ci sono. Tubo: diametro esterno. In metri.)").Set(0.005);
        /* 4 */ inputs.AddNumber("Height", "H",
            "Height across the airfoil thickness, in metres; 0 = the whole airfoil thickness, so the spar tapers with the wing. Not used for tubes.\n(Altezza nello spessore, in metri; 0 = tutto lo spessore del profilo, cosi il longherone si rastrema con l'ala. Non usata per i tubi.)").Set(0.005);
        /* 5 */ inputs.AddNumber("Wall", "t",
            "Tube wall thickness in metres; 0 = solid rod. Used for tubes only.\n(Spessore di parete del tubo in metri; 0 = tondino pieno.)").Set(0.0);
        /* 6 */ inputs.AddGeneric("Material", "Mat", "Material from the Material component: whole spar, or its caps if Web Material is given.\n(Materiale dal componente Material: di tutto il longherone, o delle solette se c'e Web Material.)");
        /* 7 */ inputs.AddNumber("Web Thickness", "tWeb",
            "I, C, T, Box: thickness of each web, along the chord, in metres.\n(I, C, T, cassone: spessore di ogni anima, lungo la corda, in metri.)").Set(0.004);
        /* 8 */ inputs.AddNumber("Cap Thickness", "tCap",
            "I, C, T, Box: thickness of each cap, across the airfoil, in metres. Where the airfoil is too thin for them the caps get thinner.\n(I, C, T, cassone: spessore di ogni soletta, nello spessore del profilo, in metri. Dove il profilo e troppo sottile le solette si assottigliano.)").Set(0.01);
        /* 9 */ inputs.AddGeneric("Web Material", "MatWeb",
            "Optional: material of the webs, for example plywood; empty = Material.\n(Facoltativo: materiale delle anime, per esempio compensato; vuoto = Material.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Spar", "Spar", "The spar, for the Spars input of Wood Wing Structure.\n(Il longherone, per l'ingresso Spars di Wood Wing Structure.)");
    }

    #endregion

    #region Longherone dai dati in ingresso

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

        accesso.GetItem(7, out double anima);
        accesso.GetItem(8, out double soletta);
        object? datoAnima = accesso.GetItem(9, out object lettoAnima) ? lettoAnima : null;

        if (datoMateriale is not Materiale materiale)
        {
            diagnostica.Errore("Material", "Collega l'uscita del componente Material.");
            return;
        }

        if (datoAnima is not null and not Materiale)
        {
            diagnostica.Errore("Web Material", "Collega l'uscita del componente Material.");
            return;
        }

        Longherone longherone = new(nome, posizioni, sezione, larghezza, altezza, parete, materiale, anima, soletta, datoAnima as Materiale);

        /* Il numero di sezioni non si conosce qui: si controlla tutto tranne quello (1 posizione = sempre valida). */
        IReadOnlyList<string> problemi = longherone.Valida(posizioni.Length);
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Spar", string.Join("\n", problemi));
            return;
        }

        accesso.SetItem(0, longherone);
    }

    #endregion
}
