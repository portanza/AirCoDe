using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Masse;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Massa e baricentro di un oggetto qualsiasi, per il baricentro del velivolo.
/// </summary>
/// <remarks>
/// Input: nome, geometria o un punto, massa oppure materiale e spessore. Output: massa, baricentro ed elemento, che Centre of Gravity trova
/// da solo. Serve per cio che AirCoDe non disegna: strumenti, ruota, batteria, zavorra, un guscio esterno.
/// </remarks>
[IoId("2b7f4d90-6c1e-4a85-9d3b-e8056fa17c42")]
public sealed class PartMass_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public PartMass_Component()
        : base("Part Mass",
            "Mass and centre of gravity of anything on board that has no component of its own: instruments, wheel, battery, ballast, outer shell. Centre of Gravity finds it without wires.\n(Massa e baricentro di tutto cio che sta a bordo e non ha un componente suo: strumenti, ruota, batteria, zavorra, guscio esterno. Centre of Gravity lo trova senza fili.)",
            "Structure") { }

    public PartMass_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "massa-pezzo.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Masse, 2)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name", "Name of the part.\n(Nome del pezzo.)").Set("Part");
        /* 1 */ inputs.AddGeneric("Geometry", "Geo", "The part: closed solids or meshes, open surfaces with Thickness, or a point with Mass.\n(Il pezzo: solidi o mesh chiuse, superfici aperte con Thickness, oppure un punto con Mass.)", Access.Tree);
        /* 2 */ inputs.AddNumber("Mass", "m", "Total mass in kg, if known: weighed or from a datasheet. Empty = computed from Material.\n(Massa totale in kg, se si conosce: pesata o da scheda tecnica. Vuota = calcolata da Material.)", Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddGeneric("Material", "Mat", "Needed without Mass: the material, from the Material component.\n(Serve senza Mass: il materiale, dal componente Material.)", Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Thickness", "t", "Thickness in metres, for sheets and shells drawn as surfaces; 0 = the geometry is solid.\n(Spessore in metri, per lastre e gusci disegnati come superfici; 0 = geometria piena.)").Set(0.0);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddNumber("Mass", "m", "Mass in kg.\n(Massa in kg.)");
        /* 1 */ outputs.AddPoint("CG", "CG", "Centre of gravity of the part.\n(Baricentro del pezzo.)");
        /* 2 */ outputs.AddGeneric("Element", "El", "Mass and centre of gravity in one item.\n(Massa e baricentro in un solo dato.)");
    }

    #endregion

    #region Calcolo

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        accesso.GetItem(0, out string nome);
        nome = string.IsNullOrWhiteSpace(nome) ? "Part" : nome.Trim();
        if (!accesso.GetTree(1, out Tree<object> albero) || albero is null) return;
        double? massa = accesso.GetItem(2, out double massaLetta) ? massaLetta : null;
        accesso.GetItem(4, out double spessore);
        if (massa is double scritta && !(scritta > 0.0 && double.IsFinite(scritta)))
        {
            diagnostica.Errore("Mass", "La massa deve essere positiva, in kg.");
            return;
        }
        if (!LeggiFacoltativo(accesso, 3, "Material", "del componente Material", diagnostica, out Materiale? materiale)) return;
        if (massa is null && materiale is null)
        {
            diagnostica.Errore("Mass", "Serve la massa in kg, oppure un materiale.");
            return;
        }

        Transform aMetri = UnitaDocumento.AMetri();
        List<GeometryBase> geometrie = [];
        List<Point3d> punti = [];
        foreach (object dato in albero.AllItems.Where(dato => dato is not null))
        {
            GeometryBase? geometria = dato is Mesh mesh ? mesh.DuplicateMesh() : SuperficiInIngresso.ComeBrep(dato);
            if (geometria is not null)
            {
                geometria.Transform(aMetri);
                geometrie.Add(geometria);
            }
            else if (dato is Point3d or Rhino.Geometry.Point)
            {
                Point3d punto = dato is Point3d diretto ? diretto : ((Rhino.Geometry.Point)dato).Location;
                punto.Transform(aMetri);
                punti.Add(punto);
            }
            else
            {
                diagnostica.Errore("Geometry", "Servono solidi, superfici, mesh o un punto.");
                return;
            }
        }

        ElementoMassa? elemento;
        if (geometrie.Count == 0 && punti.Count > 0)
        {
            if (massa is not double concentrata)
            {
                diagnostica.Errore("Mass", "Un punto non ha volume: scrivi la massa in kg.");
                return;
            }
            Point3d medio = punti.Aggregate(Point3d.Origin, (somma, punto) => somma + (Vector3d)punto / punti.Count);
            elemento = new ElementoMassa(nome, "Part", materiale?.Nome ?? "", concentrata, MassaPezzo.InTernaVsp(medio)) { Gruppo = nome };
        }
        else
        {
            if (punti.Count > 0)
                diagnostica.Avviso("Geometry", "Insieme a solidi e superfici i punti non contano: hanno massa solo da soli.");
            elemento = MassaPezzo.DaGeometria(nome, materiale?.Nome ?? "", geometrie, massa, materiale?.Densita ?? 0.0, spessore, diagnostica);
        }
        if (elemento is null) return;

        Point3d baricentro = Geometria.Ali.CostruttoreAla.PuntoRhino(elemento.Baricentro);
        baricentro.Transform(UnitaDocumento.DaMetri());
        accesso.SetItem(0, elemento.Massa);
        accesso.SetItem(1, baricentro);
        accesso.SetItem(2, elemento);
    }

    #endregion
}
