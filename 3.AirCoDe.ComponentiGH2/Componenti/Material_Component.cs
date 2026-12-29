using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Colour;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Un materiale da costruzione: scelto dalla libreria o dato dall'utente.
/// </summary>
/// <remarks>
/// Input: materiale della libreria (<see cref="LibreriaMateriali"/>) oppure nome e densita; moduli,
/// resistenze e colore facoltativi. Un valore collegato prevale su quello della libreria.
/// Output: <see cref="Materiale"/> da collegare a Spar, Skin e alle strutture in legno e i suoi valori.
/// </remarks>
[IoId("932b376d-6edd-4e3c-8e4d-d2361a15edc8")]
public sealed class Material_Component : ComponenteAirCoDe
{
    #region Costruzione del componente e icona

    public Material_Component()
        : base(
            "Material",
            "A construction material, from the library or with your own data: density, elastic moduli, strengths, colour.\n(Un materiale da costruzione, dalla libreria o con dati propri: densita, moduli elastici, resistenze, colore.)",
            "Structure")
    {
    }

    public Material_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "baricentro-solidi.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name", "Material name, e.g. Balsa or Sitka Spruce; not needed with Library.\n(Nome del materiale; con Library non serve.)",
            Access.Item, Requirement.MayBeMissing);
        /* 1 */ inputs.AddNumber("Density", "Rho",
            "Density in kg/m3; not needed with Library. Wood varies a lot from piece to piece: weigh a sample or use a datasheet.\n(Densita in kg/m3; con Library non serve. Il legno cambia molto da pezzo a pezzo: meglio pesare un campione o leggere una scheda tecnica.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddText("Source", "Src",
            "Optional: where the density comes from (datasheet, handbook, measured sample).\n(Facoltativo: da dove viene la densita.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddEnum("Library", "Lib",
            "Material from the library, with published average values and their source (see Properties); a value given in another input, connected or typed in, overrides that of the library: clear Name and Density to use the library ones. Custom = your own data.\n(Materiale della libreria, con valori medi pubblicati e la loro fonte, vedi Properties; un valore dato in un altro ingresso, collegato o scritto dentro, prevale su quello della libreria: per usare i suoi svuota Name e Density. Custom = dati propri.)",
            MaterialeLibreria.Custom);
        Facoltativo("Young Modulus", "E", "Young modulus along the grain or fibre, in GPa.\n(Modulo di Young lungo la fibra, in GPa.)"); /* 4 */
        Facoltativo("Shear Modulus", "G", "This optional value says how stiff the material is, not how strong, when it is twisted or when one part of it tends to slide over another; it is written in gigapascals, and the library gives 0.62 for birch plywood and 80 for steel. Only Shear Flow, in AirCoDe Pro, uses it, to compute how the webs of the spars, that is their upright walls, and the skins carry the load. The solid woods of Library, such as Sitka Spruce and Balsa, do not have it, because their source does not give it: for them it has to be written here, from a data sheet. If it is missing in the web of a spar, or in a spar made of a single piece, Shear Flow stops with an error; if it is missing in a skin, that skin does not count as structure and a warning says so. With a higher value the part is stiffer and takes a larger share of the load it carries together with the others. The drawing and the masses do not change.\n(Questo valore facoltativo dice quanto il materiale e rigido, non quanto e resistente, quando lo si torce o quando una sua parte tende a scorrere sull'altra; si scrive in gigapascal e nella libreria vale 0.62 per il compensato di betulla e 80 per l'acciaio. Lo usa solo Shear Flow, in AirCoDe Pro, per calcolare come portano il carico le anime dei longheroni (cioe le loro pareti verticali) e i rivestimenti. I legni massicci di Library, come Sitka Spruce e Balsa, non ce l'hanno, perche la loro fonte non lo riporta: per loro va scritto qui, preso da una scheda tecnica. Se manca nell'anima di un longherone, o in un longherone di un solo pezzo, Shear Flow si ferma con un errore; se manca in un rivestimento, quel rivestimento non conta come struttura e un avviso lo dice. Con un valore piu alto il pezzo e piu rigido e prende una parte piu grande del carico che porta insieme agli altri. Il disegno e le masse non cambiano.)"); /* 5 */
        Facoltativo("Bending Strength", "Sb", "Bending strength (modulus of rupture) in MPa.\n(Resistenza a flessione, modulo di rottura, in MPa.)"); /* 6 */
        Facoltativo("Tensile Strength", "St", "Tensile strength in MPa.\n(Resistenza a trazione in MPa.)"); /* 7 */
        Facoltativo("Compressive Strength", "Sc", "Compressive strength in MPa.\n(Resistenza a compressione in MPa.)"); /* 8 */
        Facoltativo("Shear Strength", "Ss", "Shear strength in MPa.\n(Resistenza a taglio in MPa.)"); /* 9 */
        /* 10 */ inputs.AddColour("Colour", "Col", "Optional: colour of the parts in the viewport.\n(Facoltativo: colore dei pezzi nel viewport.)", Access.Item, Requirement.MayBeMissing);

        void Facoltativo(string nome, string sigla, string descrizione) => inputs.AddNumber(nome, sigla, "Optional. " + descrizione, Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Material", "Mat", "The material, for Spar, Skin and Wood Wing Structure.\n(Il materiale, per Spar, Skin e Wood Wing Structure.)");
        /* 1 */ outputs.AddNumber("Density", "Rho", "Density in kg/m3.\n(Densita in kg/m3.)");
        /* 2 */ outputs.AddNumber("Young Modulus", "E", "Young modulus in GPa; empty if not known.\n(Modulo di Young in GPa; vuoto se non si conosce.)");
        /* 3 */ outputs.AddNumber("Shear Modulus", "G", "Shear modulus in GPa; empty if not known.\n(Modulo di taglio in GPa; vuoto se non si conosce.)");
        /* 4 */ outputs.AddText("Properties", "Prop", "All the values with their units, and the source. Average values for preliminary design, not design allowables.\n(Tutti i valori con le unita e la fonte. Valori medi per il progetto preliminare, non ammissibili di calcolo.)", Access.Twig);
    }

    #endregion

    #region Scelta dei dati e scrittura del materiale

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        accesso.GetItem(3, out MaterialeLibreria scelta);
        Materiale? materialeLibreria = LibreriaMateriali.Leggi(scelta);
        string? nome = accesso.GetItem(0, out string nomeLetto) && !string.IsNullOrWhiteSpace(nomeLetto) ? nomeLetto : materialeLibreria?.Nome;
        double? densita = Numero(1) ?? materialeLibreria?.Densita;
        if (nome is null || densita is null)
        {
            diagnostica.Errore("Material", "Scegli un materiale da Library, oppure si danno Name e Density.");
            return;
        }

        /* Un valore dato dall'utente non viene piu dalla fonte della libreria: si dice. */
        bool cambiato = materialeLibreria is not null && Enumerable.Range(4, 6).Append(1).Any(i => Numero(i) is not null);
        string? fonte = accesso.GetItem(2, out string? fonteLetta) && !string.IsNullOrWhiteSpace(fonteLetta)
            && (materialeLibreria is null || cambiato)
            ? materialeLibreria is null ? fonteLetta : $"{fonteLetta}; other values / altri valori: {materialeLibreria.Fonte}"
            : cambiato ? materialeLibreria!.Fonte + "; user values / valori dell'utente" : materialeLibreria?.Fonte;
        ColoreMateriale? colore = accesso.GetItem(10, out Colour coloreLetto) ? Colori.DaGrasshopper(coloreLetto) : materialeLibreria?.Colore;

        Materiale materiale = new(nome, densita.Value, fonte,
            Numero(4) ?? materialeLibreria?.ModuloYoung, Numero(5) ?? materialeLibreria?.ModuloTaglio,
            Numero(6) ?? materialeLibreria?.ResistenzaFlessione, Numero(7) ?? materialeLibreria?.ResistenzaTrazione,
            Numero(8) ?? materialeLibreria?.ResistenzaCompressione, Numero(9) ?? materialeLibreria?.ResistenzaTaglio, colore);
        IReadOnlyList<string> problemi = materiale.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Material", string.Join("\n", problemi));
            return;
        }

        accesso.SetItem(0, materiale);
        accesso.SetItem(1, materiale.Densita);
        if (materiale.ModuloYoung is { } moduloYoung) accesso.SetItem(2, moduloYoung);
        if (materiale.ModuloTaglio is { } moduloTaglio) accesso.SetItem(3, moduloTaglio);
        accesso.SetTwig(4, [
            materiale.Nome, $"Density: {materiale.Densita:0.#} kg/m3",
            .. materiale.Proprieta().Select(proprieta => $"{proprieta.Nome}: {(proprieta.Valore is { } valore ? $"{valore:0.##} {proprieta.Unita}" : "not given / non data")}"),
            $"Source / fonte: {(string.IsNullOrWhiteSpace(fonte) ? "-" : fonte)}"], null, null);

        double? Numero(int indice) => accesso.GetItem(indice, out double valore) ? valore : null;
    }

    #endregion
}
