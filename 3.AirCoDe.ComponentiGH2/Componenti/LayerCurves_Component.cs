using System.Collections.Concurrent;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Documento;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Le curve di un livello di Rhino, se ci sono; altrimenti quelle calcolate in Grasshopper.
/// </summary>
/// <remarks>
/// Input: percorso del livello, curve di riserva. Output: le curve da usare, in ordine per un loft (<see cref="CurveLivello"/>).
/// Quando nel livello una curva cambia, il componente si ricalcola da solo: se ne occupa <see cref="OsservatoreLivelli"/>.
/// </remarks>
[IoId("b27f9d13-84c5-4e6a-a1f0-5d3e8c62b7a4")]
public sealed class LayerCurves_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public LayerCurves_Component()
        : base("Layer Curves",
            "Uses the curves you draw or edit in a Rhino layer, for example the fuselage sections; while the layer is empty it passes on the curves computed in Grasshopper. It updates by itself when a curve of the layer changes.\n(Usa le curve disegnate o modificate in un livello di Rhino, per esempio le sezioni della fusoliera; finche il livello e vuoto passa quelle calcolate in Grasshopper. Si aggiorna da solo quando una curva del livello cambia.)",
            "Draw")
        => SeguiLivelli();

    public LayerCurves_Component(IReader lettore) : base(lettore) => SeguiLivelli();

    /// <inheritdoc />
    protected override string NomeIcona => "curve-livello.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Layer", "Layer",
            "Full name of the Rhino layer, with :: between a layer and its sublayer.\n(Nome completo del livello di Rhino, con :: fra un livello e il suo sottolivello.)")
            .Set(LivelliVelivolo.Percorso(LivelliVelivolo.RadicePredefinita, LivelliVelivolo.Fusoliera, LivelliVelivolo.Curve));
        /* 1 */ inputs.AddCurve("Curves", "Crv",
            "Optional: curves used while the layer is missing or has no curves.\n(Facoltative: curve usate finche il livello manca o non contiene curve.)",
            Access.Twig, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddCurve("Curves", "Crv",
            "Curves to use. Those of the layer are sorted by position and turned the same way, ready for a loft.\n(Curve da usare. Quelle del livello sono in ordine di posizione e girate nello stesso verso, pronte per un loft.)", Access.Twig);
        /* 1 */ outputs.AddText("Log", "Log",
            "Where the curves come from, and how many they are.\n(Da dove vengono le curve, e quante sono.)");
    }

    #endregion

    #region Scelta delle curve

    /// <summary>I livelli letti nell'ultimo calcolo, con la firma del loro contenuto.</summary>
    private readonly ConcurrentDictionary<string, string> _letti = new();

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _letti.Clear();

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        accesso.GetItem(0, out string livello);
        livello = livello?.Trim() ?? string.Empty;
        if (livello.Length == 0)
        {
            diagnostica.Errore("Layer", "Serve il nome del livello di Rhino.");
            return;
        }

        IReadOnlyList<Curve> curve = [];
        if (RhinoDoc.ActiveDoc is { } documento)
        {
            /* Prima la firma e poi le curve: se una cambia in mezzo, il confronto successivo se ne accorge. */
            _letti[livello] = CurveLivello.Firma(documento, livello);
            curve = CurveLivello.Leggi(documento, livello);
        }

        bool dalLivello = curve.Count > 0;
        if (dalLivello)
        {
            int storte = curve.Count(curva => !curva.IsPlanar(Tolleranza()));
            if (storte > 0)
                diagnostica.Avviso("Layer", $"{storte} curve di {livello} non sono piane: un punto e uscito dal piano della sezione.");
        }
        else
        {
            curve = LeggiLista<Curve>(accesso, 1);
            if (curve.Count == 0)
            {
                diagnostica.Avviso("Layer", $"Nel livello {livello} non ci sono curve, e a Curves non ne arrivano.");
                return;
            }
        }

        accesso.SetTwig(0, [.. curve], null, null);
        accesso.SetItem(1, dalLivello ? $"{curve.Count} curves from layer / curve dal livello {livello}" : $"{curve.Count} curves from Grasshopper / curve da Grasshopper: {livello} is empty / e vuoto");
        Label = dalLivello ? $"{curve.Count} from Rhino" : $"{curve.Count} from Grasshopper";

        static double Tolleranza() => RhinoDoc.ActiveDoc?.ModelAbsoluteTolerance ?? 0.001;
    }

    #endregion

    #region Ricalcolo quando il livello cambia

    /// <summary>Comincia a seguire i livelli di Rhino quando il componente entra in una definizione.</summary>
    private void SeguiLivelli() => DocumentChanged += (_, _) =>
    {
        if (Document is not null)
            OsservatoreLivelli.Segui(this);
    };

    /// <summary>
    /// Si ricalcola se un livello letto non contiene piu le stesse curve; altrimenti non fa nulla.
    /// </summary>
    /// <remarks>Va chiamato dal thread dell'interfaccia. Il confronto evita ricalcoli per tutto cio che succede negli altri livelli.</remarks>
    internal void ControllaLivelli(RhinoDoc documento)
    {
        if (Document is { } definizione && _letti.Any(letto => CurveLivello.Firma(documento, letto.Key) != letto.Value))
            definizione.Solution.DelayedExpire(this);
    }

    #endregion
}
