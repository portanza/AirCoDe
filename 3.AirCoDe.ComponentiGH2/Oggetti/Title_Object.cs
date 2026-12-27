using AirCoDe.Infrastruttura;
using Eto.Drawing;
using Eto.Forms;
using Grasshopper2.Doc;
using Grasshopper2.Eto.Drawing;
using Grasshopper2.UI;
using Grasshopper2.UI.Icon;
using Grasshopper2.UI.InputPanel;
using GrasshopperIO;

namespace AirCoDe.Oggetti;

/// <summary>
/// Titolo grande sul canvas, con testo vero: si legge anche con tutta la definizione in vista e si cambia scrivendolo.
/// </summary>
/// <remarks>
/// Lo Scribble di Grasshopper 2 ha il carattere fisso a 11 punti: da lontano sparisce. Questo oggetto non ha ingressi ne uscite e non si calcola.
/// Testo, altezza e colore si cambiano con un doppio clic o dal pannello dell'oggetto, e si salvano nel file con i valori propri di ogni oggetto.
/// </remarks>
[IoId("6c0d9e3b-47a1-4f5e-8b26-d31f7a95c048")]
public sealed class Title_Object : DocumentObject
{
    #region Creazione, lettura da file e icona

    public Title_Object()
        : base(new Nomen("Title", "Large title on the canvas, for a zone of the definition. Double click to change text, height and colour.\n(Titolo grande sul canvas, per una zona della definizione. Doppio clic per cambiare testo, altezza e colore.)", "AirCoDe", "Layout")) { }

    public Title_Object(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override IIcon IconInternal => Icone.Carica("titolo.png") ?? base.IconInternal;

    /// <inheritdoc />
    protected override IAttributes CreateAttributes() => new AttributiTitolo(this);

    #endregion

    #region Testo, altezza e colore

    /// <summary>Altezza di un titolo nuovo e limiti, nelle unita del canvas: un componente e alto da 40 a 200.</summary>
    internal const double AltezzaIniziale = 170.0, AltezzaMinima = 10.0, AltezzaMassima = 2000.0;

    private const string ChiaveTesto = "AirCoDeTitolo", ChiaveAltezza = "AirCoDeAltezza", ChiaveColore = "AirCoDeColore", TestoIniziale = "Title";

    /// <summary>Testo del titolo, anche su piu righe.</summary>
    public string Testo
    {
        get => CustomValues.Get(ChiaveTesto, TestoIniziale);
        set => Cambia(() => CustomValues.Set(ChiaveTesto, string.IsNullOrWhiteSpace(value) ? TestoIniziale : value.Replace("\r\n", "\n").Replace('\r', '\n')));
    }

    /// <summary>Altezza del carattere, nelle unita del canvas.</summary>
    public double Altezza
    {
        get => CustomValues.Get(ChiaveAltezza, AltezzaIniziale);
        set => Cambia(() => CustomValues.Set(ChiaveAltezza, Math.Clamp(value, AltezzaMinima, AltezzaMassima)));
    }

    /// <summary>Colore del testo, uno di quelli dei gruppi di Grasshopper; Flat = il colore del testo del canvas.</summary>
    public OpenColor.Family Colore
    {
        get => Enum.TryParse(CustomValues.Get(ChiaveColore, nameof(OpenColor.Family.Blue)), out OpenColor.Family famiglia) ? famiglia : OpenColor.Family.Blue;
        set => Cambia(() => CustomValues.Set(ChiaveColore, value.ToString()));
    }

    /// <summary>Applica una modifica, segna il documento da salvare e ridisegna.</summary>
    private void Cambia(Action modifica)
    {
        modifica();
        Attributes.InvalidateLayout();
        OnLayoutChanged();
        Document?.Modify();
    }

    #endregion

    #region Campi da compilare, nel pannello e nella finestra del doppio clic

    /// <inheritdoc />
    public override void AppendToInputPanel(InputPanel panel)
    {
        (TextArea testo, NumericStepper altezza, DropDown colore) = Campi();
        using (panel.BeginCategory("Text"))
            panel.Add(testo);
        using (panel.BeginCategory("Height"))
            panel.Add(altezza);
        using (panel.BeginCategory("Colour"))
            panel.Add(colore);
    }

    /// <summary>I tre campi; ogni modifica si vede subito sul canvas.</summary>
    private (TextArea Testo, NumericStepper Altezza, DropDown Colore) Campi()
    {
        TextArea testo = new() { Text = Testo, Height = 64, Width = 260, AcceptsReturn = true, ToolTip = "Title text, on one or more lines.\n(Testo del titolo, su una o piu righe.)" };
        testo.TextChanged += (_, _) => Testo = testo.Text;
        NumericStepper altezza = new() { Value = Altezza, MinValue = AltezzaMinima, MaxValue = AltezzaMassima, Increment = 10.0, ToolTip = "Letter height, in canvas units.\n(Altezza delle lettere, nelle unita del canvas.)" };
        altezza.ValueChanged += (_, _) => Altezza = altezza.Value;
        DropDown colore = new() { ToolTip = "Text colour: the same families as the groups.\n(Colore del testo: gli stessi dei gruppi.)" };
        foreach (string nome in Enum.GetNames<OpenColor.Family>())
            colore.Items.Add(nome, nome);
        colore.SelectedKey = Colore.ToString();
        colore.SelectedKeyChanged += (_, _) =>
        {
            if (Enum.TryParse(colore.SelectedKey, out OpenColor.Family famiglia))
                Colore = famiglia;
        };
        return (testo, altezza, colore);
    }

    /// <summary>Finestra con i tre campi, aperta dal doppio clic. Annulla rimette i valori di prima.</summary>
    internal void ApriFinestra()
    {
        (string testoPrima, double altezzaPrima, OpenColor.Family colorePrima) = (Testo, Altezza, Colore);
        (TextArea testo, NumericStepper altezza, DropDown colore) = Campi();
        Button conferma = new() { Text = "OK" }, annulla = new() { Text = "Cancel" };
        bool confermato = false;
        using Dialog finestra = new()
        {
            Title = "Title",
            Padding = new Padding(12),
            Content = new TableLayout
            {
                Spacing = new Size(8, 8),
                Rows =
                {
                    new TableRow(new Label { Text = "Text" }, new TableCell(testo, true)) { ScaleHeight = true },
                    new TableRow(new Label { Text = "Height" }, altezza),
                    new TableRow(new Label { Text = "Colour" }, colore),
                },
            },
            Resizable = true,
        };
        finestra.PositiveButtons.Add(conferma);
        finestra.NegativeButtons.Add(annulla);
        finestra.AbortButton = annulla;
        conferma.Click += (_, _) => { confermato = true; finestra.Close(); };
        annulla.Click += (_, _) => finestra.Close();
        finestra.Shown += (_, _) => { testo.Focus(); testo.SelectAll(); };
        finestra.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow);
        if (!confermato && (testoPrima, altezzaPrima, colorePrima) != (Testo, Altezza, Colore))
            (Testo, Altezza, Colore) = (testoPrima, altezzaPrima, colorePrima);
    }

    #endregion

    #region Niente da calcolare e niente da collegare

    /// <inheritdoc />
    public override Phase Phase => Phase.Irrelevant;

    /// <inheritdoc />
    public override ObjectSolutionState State => ObjectSolutionState.Irrelevant;

    /// <inheritdoc />
    public override IObjectConnectivity Connectivity => new ObjectConnectivity(InstanceId);

    /// <inheritdoc />
    public override void Expire() { }

    /// <inheritdoc />
    public override SolutionData Compute(Solution solution, CallStack stack) => SolutionData.Empty(solution.Id);

    #endregion
}
