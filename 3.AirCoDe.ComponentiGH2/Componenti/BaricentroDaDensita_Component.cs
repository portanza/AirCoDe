using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Geometria.Masse;
using AirCoDe2.ComponentiGH2.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Standard;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe2.ComponentiGH2.Componenti;

/// <summary>
/// Calcola centroide, massa e volume di un insieme di solidi a partire dalle densita associate.
/// </summary>
/// <remarks>
/// Input: solidi chiusi e densita corrispondenti, in una unita coerente con quella del modello.
/// Output: centroide pesato sulle masse, massa totale e volume totale. Il calcolo vero e in
/// <see cref="CalcolatoreBaricentro"/>: qui resta solo il cablaggio dei parametri.
/// In Grasshopper 2 superfici, Brep e SubD condividono un unico parametro Surface che
/// trasporta object, e SurfaceBroker si occupa delle conversioni.
/// </remarks>
[IoId("bb0e06b5-558d-422b-a73c-f74901d118c5")]
public sealed class BaricentroDaDensita_Component : ComponenteAirCoDe
{
    public BaricentroDaDensita_Component()
        : base("Baricentro da densita", "Calcola centroide, massa e volume da una lista di solidi e dalle densita associate.", "Calculate")
    {
        // Il calcolo delle proprieta di volume e indipendente fra i solidi: Grasshopper 2
        // puo eseguire le iterazioni del componente in parallelo.
        Threading = ThreadingState.MultiThreaded;
    }

    public BaricentroDaDensita_Component(IReader reader) : base(reader)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "baricentro-solidi.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddSurface("Solidi", "G", "Solidi chiusi di cui si vuole conoscere il centroide.", Access.Twig);
        /* 1 */
        inputs.AddNumber("Densita", "Rho", "Densita associata a ciascun solido.", Access.Twig);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */
        outputs.AddPoint("Centroide", "CM", "Centroide pesato sulle masse.");
        /* 1 */
        outputs.AddNumber("Massa", "M", "Massa totale.");
        /* 2 */
        outputs.AddNumber("Volume", "V", "Volume totale.");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItemArray(0, out object[] geometrie))
            return;

        if (!accesso.GetItemArray(1, out double[] densita))
            return;

        Brep?[] solidi = new Brep?[geometrie.Length];

        for (int indice = 0; indice < geometrie.Length; indice++)
            solidi[indice] = SurfaceBroker.ToBrep(geometrie[indice]);

        if (!CalcolatoreBaricentro.ProvaDaDensita(solidi, densita, diagnostica, out Point3d centroide, out double massa, out double volume))
            return;

        accesso.SetItem(0, centroide);
        accesso.SetItem(1, massa);
        accesso.SetItem(2, volume);
    }
}
