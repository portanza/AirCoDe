using Eto.Drawing;
using Grasshopper2.Doc;
using Grasshopper2.Eto.Drawing;
using Grasshopper2.UI.Skinning;

namespace AirCoDe.Oggetti;

/// <summary>
/// Posizione e disegno di un <see cref="Title_Object"/> sul canvas.
/// </summary>
/// <remarks>
/// Il punto di riferimento e il centro del testo: cambiando testo o altezza il titolo resta centrato sulla sua zona.
/// Le misure sono nelle unita del canvas, quindi il titolo si ingrandisce e si rimpicciolisce con lo zoom come i componenti.
/// </remarks>
internal sealed class AttributiTitolo(Title_Object titolo) : Attributes<Title_Object>(titolo)
{
    #region Costanti del disegno

    /// <summary>Distanza fra due righe, e margine attorno al testo, in altezze del carattere.</summary>
    private const float Interlinea = 1.15f, Margine = 0.08f;

    /// <summary>Punti tipografici per unita del canvas: Eto misura il carattere in punti e disegna a 96 per pollice.</summary>
    private const float PuntiPerUnita = 72.0f / 96.0f;

    #endregion

    #region Posizione

    private bool _posizionato;
    private Font? _carattere;
    private string[] _righe = [];
    private SizeF[] _misure = [];

    /// <inheritdoc />
    public override void InvalidateLayout() => _posizionato = false;

    /// <inheritdoc />
    public override void Layout(Shape shape)
    {
        if (_posizionato)
            return;
        float altezza = (float)Owner.Altezza;
        _carattere = new Font(SystemFonts.Default().Family, altezza * PuntiPerUnita, FontStyle.Bold);
        _righe = Owner.Testo.Split('\n');
        _misure = [.. _righe.Select(riga => _carattere.MeasureString(riga.Length == 0 ? " " : riga))];
        float larghezza = _misure.Max(misura => misura.Width) + 2 * Margine * altezza, alto = (_righe.Length * Interlinea + 2 * Margine) * altezza;
        Bounds = new RectangleF(Pivot.X - larghezza / 2, Pivot.Y - alto / 2, larghezza, alto);
        _posizionato = true;
    }

    #endregion

    #region Disegno e doppio clic

    /// <inheritdoc />
    public override void Draw(Context context, Skin skin)
    {
        Layout(skin.Shape);
        Shade tinta = skin.Shades[Owner];
        if (Owner.Selected)
        {
            context.Graphics.FillRectangle(new Color(tinta.Apex, 0.25f), Bounds);
            context.Graphics.DrawRectangle(new Pen(tinta.Edge, 2.0f * context.ZoomInverse), Bounds);
        }
        Color colore = Owner.Colore == OpenColor.Family.Flat ? tinta.Text : OpenColor.PickShade(Owner.Colore, context.BackColour);
        float altezza = (float)Owner.Altezza, y = Bounds.Top + Margine * altezza;
        for (int i = 0; i < _righe.Length; i++, y += Interlinea * altezza)
            context.Graphics.DrawText(_carattere!, colore, new PointF(Bounds.Left + Margine * altezza, y + (Interlinea * altezza - _misure[i].Height) / 2), _righe[i]);
    }

    /// <inheritdoc />
    public override bool HandleDoubleClick(PointF point)
    {
        Owner.ApriFinestra();
        return true;
    }

    #endregion
}
