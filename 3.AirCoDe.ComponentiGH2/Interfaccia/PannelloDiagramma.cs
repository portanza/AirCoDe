using AirCoDe.Aeronautica.Diagrammi;
using Eto.Drawing;
using Eto.Forms;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Pannello della finestra con un <see cref="Diagramma"/> 2D: disegno, valori al passaggio del mouse,
/// zoom e spostamento, avviso lampeggiante.
/// </summary>
/// <remarks>
/// Pattern: un Drawable di Eto e un "foglio bianco" su cui si disegna a mano nell'evento Paint.
/// Il disegno sta in <see cref="DisegnoDiagramma"/>, comune al canvas; qui c'e solo il mouse.
///
/// Mouse:
///   rotellina = zoom attorno al cursore (Ctrl = solo X, Shift = solo Y);
///   trascinamento con il tasto sinistro = spostamento;
///   doppio clic = torna alla vista intera;
///   passaggio = valori del punto piu vicino (entro 12 px) e coordinate del cursore.
///
/// Eto e gia dentro Rhino: nessuna libreria da installare.
/// </remarks>
public sealed class PannelloDiagramma : Drawable
{
    #region Vista, posizione del mouse e lampeggio dell'avviso

    private readonly DisegnoDiagramma _disegno = new();

    /* true finche l'utente non ha fatto zoom o spostamenti: allora la vista segue i dati. */
    private bool _vistaAutomatica = true;

    /* Mouse: ultima posizione e punto d'inizio del trascinamento. */
    private PointF? _posizioneMouse;
    private PointF? _inizioTrascinamento;

    /// <summary>Fase del lampeggio, comandata dal timer della finestra.</summary>
    public bool LampeggioAcceso { get; set; } = true;

    /// <summary>Avviso del diagramma attuale (per il timer: lampeggia solo se c'e).</summary>
    public string? Avviso => _disegno.Diagramma?.Avviso;

    #endregion

    #region Diagramma mostrato e ridisegno

    public PannelloDiagramma()
    {
        BackgroundColor = Colors.White;
        CanFocus = true;
    }

    /// <summary>
    /// Mostra un nuovo diagramma (o una nuova versione dello stesso, dopo un ricalcolo).
    /// </summary>
    /// <remarks>
    /// Se l'utente ha zoomato, la vista resta dov'e: si vede il punto muoversi mentre si
    /// cambiano gli slider. Altrimenti si adatta ai nuovi dati.
    /// </remarks>
    public void Mostra(Diagramma diagramma)
    {
        _disegno.Diagramma = diagramma;
        if (_vistaAutomatica) _disegno.AdattaVista();
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        _disegno.Dimensioni = new SizeF(Width, Height);
        _disegno.Disegna(e.Graphics, _posizioneMouse, LampeggioAcceso);
    }

    #endregion

    #region Mouse: zoom, spostamento e valori sotto il cursore

    /// <inheritdoc />
    /// <remarks>Zoom attorno al cursore: il punto dati sotto il mouse resta fermo.</remarks>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_disegno.Diagramma is null) return;

        _disegno.Zoom(e.Location, Math.Pow(1.2, -e.Delta.Height), e.Modifiers.HasFlag(Keys.Control), e.Modifiers.HasFlag(Keys.Shift));
        _vistaAutomatica = false;
        e.Handled = true;
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Buttons == MouseButtons.Primary) _inizioTrascinamento = e.Location;
        Focus();
    }

    /// <inheritdoc />
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _inizioTrascinamento = null;
    }

    /// <inheritdoc />
    /// <remarks>Con il tasto premuto sposta la vista; sempre, aggiorna il riquadro dei valori.</remarks>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_inizioTrascinamento is PointF inizio && _disegno.Diagramma is not null)
        {
            _disegno.Sposta(inizio, e.Location);
            _inizioTrascinamento = e.Location;
            _vistaAutomatica = false;
        }
        _posizioneMouse = e.Location;
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _posizioneMouse = null;
        Invalidate();
    }

    /// <inheritdoc />
    /// <remarks>Doppio clic: torna alla vista intera e riprende a seguire i dati.</remarks>
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        _vistaAutomatica = true;
        _disegno.AdattaVista();
        Invalidate();
    }

    #endregion
}
