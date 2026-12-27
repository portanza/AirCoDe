using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using AirCoDe.Interfaccia;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Undo;
using Grasshopper2.Undo.Actions;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// La fusoliera disegnata sul canvas: sezioni su piani verticali, da modificare trascinando i loro punti.
/// </summary>
/// <remarks>
/// Input: le distanze fra le sezioni, facoltative. Output: il corpo chiuso, le curve e i piani delle sezioni.
/// Il disegno e una <see cref="FusolieraDisegnata"/>, salvata nel file con i valori propri del componente: uno nuovo nasce con una
/// fusoliera di aliante gia pronta. Le viste e il trascinamento stanno in <see cref="AttributiSezioni"/>, la superficie in
/// <see cref="CostruttoreCorpo"/>. Chi parte da un trittico ha Fuselage Shape.
/// </remarks>
[IoId("d4a7196e-3c58-4b0d-9f21-5e8c70b3a6d2")]
public sealed class FuselageSections_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public FuselageSections_Component()
        : base("Fuselage Sections",
            "Draws the fuselage on the canvas, section by section: side view, plan view and the chosen cross section, on vertical planes. Drag the points to raise, stretch or widen; a new component starts from a glider fuselage.\n(Disegna la fusoliera sul canvas, sezione per sezione: vista laterale, pianta e sezione scelta, su piani verticali. I punti si trascinano per alzare, stirare o allargare; un componente nuovo parte dalla fusoliera di un aliante.)",
            "Draw") { }

    public FuselageSections_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "sezioni-fusoliera.png";

    /// <inheritdoc />
    protected override Grasshopper2.Doc.IAttributes CreateAttributes() => new AttributiSezioni(this);

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddNumber("Spacing", "Sp",
            "Optional, in metres: distance between one section and the next, starting from the first. One value = the same everywhere; several = one for each gap. Empty = the positions drawn on the canvas.\n(Facoltativo, in metri: distanza fra una sezione e la successiva, a partire dalla prima. Un valore = uguale dappertutto; piu valori = uno per intervallo. Vuoto = le posizioni disegnate sul canvas.)",
            Access.Twig, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Body", "Body", "Fuselage surface, a closed solid, for Fuselage, Canopy, Wood Fuselage Structure and Karman Fairing.\n(Superficie della fusoliera, un solido chiuso, per Fuselage, Canopy, Wood Fuselage Structure e Karman Fairing.)");
        /* 1 */ outputs.AddCurve("Sections", "Crv", "The section curves, from nose to tail: also for Design Curves of Bake Aircraft.\n(Le curve delle sezioni, dal naso alla coda: anche per Design Curves di Bake Aircraft.)", Access.Twig);
        /* 2 */ outputs.AddPlane("Planes", "Pln", "The vertical plane of each section, origin on the plane of symmetry at the height of the widest point.\n(Il piano verticale di ogni sezione, con l'origine sul piano di simmetria alla quota del fianco.)", Access.Twig);
    }

    #endregion

    #region Disegno salvato nel file

    private const string ChiaveDisegno = "AirCoDeSezioni";

    /// <summary>Distanze lette da Spacing nell'ultimo calcolo; vuoto = valgono quelle disegnate.</summary>
    private volatile double[] _passi = [];

    /// <summary>true se le posizioni le decide Spacing: sul canvas le sezioni non si spostano.</summary>
    internal bool PassiCollegati => _passi.Length > 0;

    /// <summary>La fusoliera come si vede: le forme salvate, alle distanze di Spacing se e collegato.</summary>
    internal FusolieraDisegnata Disegno => Salvato.ConPassi(_passi);

    private FusolieraDisegnata Salvato => FusolieraDisegnata.DaTesto(CustomValues.Get(ChiaveDisegno, string.Empty)) ?? FusolieraDisegnata.Predefinita;

    /// <summary>
    /// Salva una fusoliera modificata sul canvas e fa ripartire il calcolo. Ctrl+Z nel canvas torna a quella di prima.
    /// </summary>
    /// <remarks>Va chiamato dal thread dell'interfaccia. Una fusoliera uguale o non valida non cambia nulla.</remarks>
    internal void Cambia(FusolieraDisegnata nuova)
    {
        if (!nuova.Valida || nuova.Testo() == Disegno.Testo()) return;
        AddUndoRecord(new VerbNoun("Edit", "fuselage sections"), new CustomValueAction(this, ChiaveDisegno, Effects.ExpireSolution | Effects.ExpireDisplay));
        CustomValues.Set(ChiaveDisegno, nuova.Testo());
        Document?.Modify();
        Document?.Solution.DelayedExpire(this);
    }

    #endregion

    #region Costruzione della fusoliera

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        double[] passi = LeggiLista<double>(accesso, 0);
        if (passi.Any(passo => !(passo >= FusolieraDisegnata.PassoMinimo) || !double.IsFinite(passo)))
        {
            diagnostica.Avviso("Spacing", $"Ogni distanza deve essere almeno {FusolieraDisegnata.PassoMinimo:0.###} m: uso le posizioni disegnate.");
            passi = [];
        }
        _passi = passi;
        FusolieraDisegnata disegno = Disegno;
        if (passi.Length > disegno.Sezioni.Count - 1)
            diagnostica.Avviso("Spacing", $"Le distanze sono {passi.Length} ma gli intervalli {disegno.Sezioni.Count - 1}: le ultime non servono.");
        Attributes.InvalidateDisplay();
        Label = $"{disegno.Sezioni.Count} sections";

        Curve[] curve = [.. disegno.Sezioni.Select(CostruttoreCorpo.Contorno)];
        accesso.GetTolerance(out double tolleranza, out _);
        Brep? corpo = CostruttoreCorpo.DaSezioni(curve, tolleranza / UnitaDocumento.UnMetro(), diagnostica);

        Transform daMetri = UnitaDocumento.DaMetri();
        if (corpo is not null && corpo.Transform(daMetri))
            accesso.SetItem(0, corpo);
        accesso.SetTwig(1, [.. curve.Select(curva => curva.CopiaTrasformata(daMetri))], null, null);
        accesso.SetTwig(2, [.. disegno.Sezioni.Select(sezione => new Plane(daMetri * new Point3d(0.0, sezione.Stazione, sezione[PuntoSezione.Fianco].Y), Vector3d.XAxis, Vector3d.ZAxis))], null, null);
    }

    #endregion
}
