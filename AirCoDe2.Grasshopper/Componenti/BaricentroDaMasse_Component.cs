using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Geometria.Masse;
using AirCoDe2.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe2.Componenti;

/// <summary>
/// Calcola il baricentro di un insieme di masse concentrate come media pesata dei loro centri.
/// </summary>
/// <remarks>
/// Input: lista di baricentri parziali e lista di masse associate, nello stesso ordine.
/// Output: baricentro complessivo e massa totale. Il calcolo vero e in
/// <see cref="CalcolatoreBaricentro"/>: qui resta solo il cablaggio dei parametri.
/// </remarks>
[IoId("611b3637-b8da-4b0f-b518-35f8af85f683")]
public sealed class BaricentroDaMasse_Component : ComponenteAirCoDe
{
    public BaricentroDaMasse_Component()
        : base("Baricentro da masse", "Calcola il baricentro come media pesata di baricentri e masse parziali.", "Calculate", NomeIcona)
    {
    }

    public BaricentroDaMasse_Component(IReader reader) : base(reader) { }

    private const string NomeIcona = "baricentro.png";

    /// <inheritdoc />
    protected override string NomeIconaPredefinito => NomeIcona;

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddPoint("Baricentri", "CMs", "Baricentri parziali.", Access.Twig);
        /* 1 */
        inputs.AddNumber("Masse", "Ms", "Massa associata a ciascun baricentro.", Access.Twig);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */
        outputs.AddPoint("Baricentro", "CM", "Centro di massa complessivo.");
        /* 1 */
        outputs.AddNumber("Massa", "M", "Massa totale.");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica)
    {
        if (!accesso.GetItemArray(0, out Point3d[] baricentri))
            return;

        if (!accesso.GetItemArray(1, out double[] masse))
            return;

        if (!CalcolatoreBaricentro.ProvaMediaPesata(baricentri, masse, diagnostica, out Point3d baricentro, out double massaTotale))
            return;

        accesso.SetItem(0, baricentro);
        accesso.SetItem(1, massaTotale);
    }
}
