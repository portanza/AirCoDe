using System.Globalization;
using AirCoDe.Aeronautica.Diagrammi;
using Eto.Drawing;
using Eto.Forms;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Disegna un <see cref="Diagramma"/> 2D: assi, griglia, curve, punti notevoli, punto di lavoro,
/// valori al passaggio del mouse, zoom e spostamento, avviso lampeggiante.
/// </summary>
/// <remarks>
/// Pattern: un Drawable di Eto e un "foglio bianco" su cui si disegna a mano nell'evento Paint.
/// Il pannello tiene una FINESTRA DATI (xMin..xMax, yMin..yMax): ogni disegno converte i dati
/// in pixel con <see cref="ASchermo"/>; zoom e spostamento cambiano solo la finestra dati.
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
    #region Costanti di aspetto

    private const float MargineSinistro = 78;
    private const float MargineDestro = 24;
    private const float MargineAlto = 56;
    private const float MargineBasso = 52;
    private const float RaggioPunto = 4.5f;
    private const float DistanzaAggancio = 12;

    private static readonly Color Sfondo = Colors.White;
    private static readonly Color ColoreGriglia = Color.FromArgb(232, 232, 232);
    private static readonly Color ColoreAssi = Color.FromArgb(60, 60, 60);
    private static readonly Color ColoreTesto = Color.FromArgb(30, 30, 30);
    private static readonly Color ColoreNotevole = Color.FromArgb(20, 20, 20);
    private static readonly Color ColoreEsercizio = Color.FromArgb(220, 30, 30);
    private static readonly Color ColoreAvviso = Color.FromArgb(230, 60, 0);
    private static readonly Color ColorePuntiCalcolati = Color.FromArgb(130, 40, 170);

    private static readonly Font Carattere = new(FontFamilies.Sans, 9);
    private static readonly Font CarattereTitolo = new(FontFamilies.Sans, 11, FontStyle.Bold);
    private static readonly Font CarattereAvviso = new(FontFamilies.Sans, 14, FontStyle.Bold);

    private static readonly CultureInfo Formato = CultureInfo.InvariantCulture;

    #endregion

    #region Stato

    private Diagramma? _diagramma;

    /* Finestra dati visibile. */
    private double _xMin, _xMax, _yMin, _yMax;

    /* true finche l'utente non ha fatto zoom o spostamenti: allora la vista segue i dati. */
    private bool _vistaAutomatica = true;

    /* Mouse: ultima posizione e punto d'inizio del trascinamento. */
    private PointF? _mouse;
    private PointF? _inizioTrascinamento;

    /// <summary>Fase del lampeggio, comandata dal timer della finestra.</summary>
    public bool LampeggioAcceso { get; set; } = true;

    #endregion

    public PannelloDiagramma()
    {
        BackgroundColor = Sfondo;
        CanFocus = true;
    }

    #region Dati

    /// <summary>
    /// Mostra un nuovo diagramma (o una nuova versione dello stesso, dopo un ricalcolo).
    /// </summary>
    /// <remarks>
    /// Se l'utente ha zoomato, la vista resta dov'e: si vede il punto muoversi mentre si
    /// cambiano gli slider. Altrimenti si adatta ai nuovi dati.
    /// </remarks>
    public void Mostra(Diagramma diagramma)
    {
        _diagramma = diagramma;
        if (_vistaAutomatica) AdattaVista();
        Invalidate();
    }

    /// <summary>Avviso del diagramma attuale (per il timer: lampeggia solo se c'e).</summary>
    public string? Avviso => _diagramma?.Avviso;

    /// <summary>Finestra dati che contiene tutte le curve e i punti, con un 5% di margine.</summary>
    private void AdattaVista()
    {
        if (_diagramma is null) return;

        IEnumerable<PuntoDiagramma> tutti = _diagramma.Serie.SelectMany(serie => serie.Punti)
            .Concat(_diagramma.PuntiNotevoli.Select(notevole => notevole.Punto));
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio)
            tutti = tutti.Append(esercizio);

        PuntoDiagramma[] punti = [.. tutti.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y))];
        if (punti.Length == 0) return;

        // L'origine resta sempre visibile: tutti questi diagrammi si leggono a partire da 0.
        double xMin = Math.Min(0, punti.Min(p => p.X)), xMax = Math.Max(0, punti.Max(p => p.X));
        double yMin = Math.Min(0, punti.Min(p => p.Y)), yMax = Math.Max(0, punti.Max(p => p.Y));
        double dx = Math.Max(xMax - xMin, 1e-9) * 0.05, dy = Math.Max(yMax - yMin, 1e-9) * 0.05;
        (_xMin, _xMax, _yMin, _yMax) = (xMin - dx, xMax + dx, yMin - dy, yMax + dy);
    }

    #endregion

    #region Conversione dati <-> schermo

    private RectangleF AreaGrafico => new(
        MargineSinistro, MargineAlto,
        Math.Max(10, Width - MargineSinistro - MargineDestro),
        Math.Max(10, Height - MargineAlto - MargineBasso));

    /// <summary>Punto dati -> pixel. Con l'asse Y verso il basso (odografa) la Y si ribalta.</summary>
    private PointF ASchermo(double x, double y)
    {
        RectangleF area = AreaGrafico;
        double fx = (x - _xMin) / (_xMax - _xMin);
        double fy = (y - _yMin) / (_yMax - _yMin);
        if (_diagramma?.AsseYVersoIlBasso != true) fy = 1 - fy;
        return new PointF((float)(area.X + fx * area.Width), (float)(area.Y + fy * area.Height));
    }

    /// <summary>Pixel -> punto dati (inversa di <see cref="ASchermo"/>).</summary>
    private (double X, double Y) ADati(PointF pixel)
    {
        RectangleF area = AreaGrafico;
        double fx = (pixel.X - area.X) / area.Width;
        double fy = (pixel.Y - area.Y) / area.Height;
        if (_diagramma?.AsseYVersoIlBasso != true) fy = 1 - fy;
        return (_xMin + fx * (_xMax - _xMin), _yMin + fy * (_yMax - _yMin));
    }

    #endregion

    #region Disegno

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.AntiAlias = true;
        g.FillRectangle(Sfondo, 0, 0, Width, Height);

        if (_diagramma is null)
        {
            g.DrawText(Carattere, ColoreTesto, 20, 20, "No data");
            return;
        }

        DisegnaGrigliaEAssi(g);

        g.SetClip(AreaGrafico);
        foreach (SerieDiagramma serie in _diagramma.Serie)
            DisegnaSerie(g, serie);
        foreach (PuntoNotevoleDiagramma notevole in _diagramma.PuntiNotevoli)
            DisegnaNotevole(g, notevole);
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio)
            DisegnaEsercizio(g, esercizio);
        g.ResetClip();

        DisegnaTitoloELegenda(g);
        DisegnaAvviso(g);
        DisegnaMouse(g);
    }

    /// <summary>Griglia, assi con tacche e numeri, nomi degli assi.</summary>
    private void DisegnaGrigliaEAssi(Graphics g)
    {
        RectangleF area = AreaGrafico;
        Diagramma diagramma = _diagramma!;

        foreach (double x in Tacche(_xMin, _xMax, area.Width / 90))
        {
            PointF p = ASchermo(x, _yMin);
            g.DrawLine(ColoreGriglia, p.X, area.Top, p.X, area.Bottom);
            string testo = Numero(x);
            SizeF misura = g.MeasureString(Carattere, testo);
            g.DrawText(Carattere, ColoreTesto, p.X - misura.Width / 2, area.Bottom + 4, testo);
        }

        foreach (double y in Tacche(_yMin, _yMax, area.Height / 45))
        {
            PointF p = ASchermo(_xMin, y);
            g.DrawLine(ColoreGriglia, area.Left, p.Y, area.Right, p.Y);
            string testo = Numero(y);
            SizeF misura = g.MeasureString(Carattere, testo);
            g.DrawText(Carattere, ColoreTesto, area.Left - misura.Width - 6, p.Y - misura.Height / 2, testo);
        }

        // Assi per l'origine (se visibile), altrimenti il bordo dell'area.
        PointF origine = ASchermo(0, 0);
        float xAsse = Math.Clamp(origine.X, area.Left, area.Right);
        float yAsse = Math.Clamp(origine.Y, area.Top, area.Bottom);
        g.DrawLine(ColoreAssi, area.Left, yAsse, area.Right, yAsse);
        g.DrawLine(ColoreAssi, xAsse, area.Top, xAsse, area.Bottom);
        g.DrawRectangle(ColoreAssi, area);

        SizeF misuraX = g.MeasureString(Carattere, diagramma.AsseX);
        g.DrawText(Carattere, ColoreTesto, area.Right - misuraX.Width, area.Bottom + 22, diagramma.AsseX);
        g.DrawText(Carattere, ColoreTesto, 6, area.Top - 18, diagramma.AsseY);
    }

    /// <summary>Spezzata della serie, con colore e tratto del suo ruolo; i punti calcolati come cerchietti.</summary>
    private void DisegnaSerie(Graphics g, SerieDiagramma serie)
    {
        if (serie.Ruolo == RuoloSerie.PuntiCalcolati)
        {
            foreach (PuntoDiagramma punto in serie.Punti)
            {
                if (!double.IsFinite(punto.X) || !double.IsFinite(punto.Y)) continue;
                PointF p = ASchermo(punto.X, punto.Y);
                g.DrawEllipse(ColorePuntiCalcolati, p.X - 3.5f, p.Y - 3.5f, 7, 7);
            }
            return;
        }

        using Pen penna = PennaDi(serie.Ruolo);
        for (int i = 1; i < serie.Punti.Count; i++)
        {
            PuntoDiagramma a = serie.Punti[i - 1], b = serie.Punti[i];
            if (!double.IsFinite(a.Y) || !double.IsFinite(b.Y)) continue;
            g.DrawLine(penna, ASchermo(a.X, a.Y), ASchermo(b.X, b.Y));
        }
    }

    /// <summary>Pallino nero con il nome accanto.</summary>
    private void DisegnaNotevole(Graphics g, PuntoNotevoleDiagramma notevole)
    {
        PointF p = ASchermo(notevole.Punto.X, notevole.Punto.Y);
        g.FillEllipse(ColoreNotevole, p.X - RaggioPunto, p.Y - RaggioPunto, 2 * RaggioPunto, 2 * RaggioPunto);
        g.DrawText(Carattere, ColoreNotevole, p.X + 7, p.Y - 16, notevole.Nome);
    }

    /// <summary>Punto di lavoro: cerchio rosso pieno con anello, piu grande dei punti notevoli.</summary>
    private void DisegnaEsercizio(Graphics g, PuntoDiagramma esercizio)
    {
        PointF p = ASchermo(esercizio.X, esercizio.Y);
        const float raggio = 6;
        g.FillEllipse(ColoreEsercizio, p.X - raggio, p.Y - raggio, 2 * raggio, 2 * raggio);
        g.DrawEllipse(ColoreEsercizio, p.X - raggio - 3, p.Y - raggio - 3, 2 * raggio + 6, 2 * raggio + 6);
    }

    /// <summary>Titolo in alto a sinistra e legenda delle serie sotto il titolo.</summary>
    private void DisegnaTitoloELegenda(Graphics g)
    {
        Diagramma diagramma = _diagramma!;
        g.DrawText(CarattereTitolo, ColoreTesto, MargineSinistro, 6, diagramma.Titolo);

        float x = MargineSinistro;
        const float y = 30;
        foreach (SerieDiagramma serie in diagramma.Serie)
        {
            if (serie.Ruolo == RuoloSerie.PuntiCalcolati)
            {
                g.DrawEllipse(ColorePuntiCalcolati, x + 7.5f, y + 3.5f, 7, 7);
            }
            else
            {
                using Pen penna = PennaDi(serie.Ruolo);
                g.DrawLine(penna, x, y + 7, x + 22, y + 7);
            }
            g.DrawText(Carattere, ColoreTesto, x + 26, y, serie.Nome);
            x += 26 + g.MeasureString(Carattere, serie.Nome).Width + 18;
        }

        g.FillEllipse(ColoreEsercizio, x, y + 2, 10, 10);
        g.DrawText(Carattere, ColoreTesto, x + 14, y, "Operating point");
    }

    /// <summary>Avviso lampeggiante in alto a destra (punto notevole raggiunto, limite superato).</summary>
    private void DisegnaAvviso(Graphics g)
    {
        string? avviso = _diagramma?.Avviso;
        if (string.IsNullOrEmpty(avviso) || !LampeggioAcceso) return;

        SizeF misura = g.MeasureString(CarattereAvviso, avviso);
        float x = Width - MargineDestro - misura.Width - 12;
        const float y = 6;
        g.FillRectangle(Color.FromArgb(255, 240, 225), x - 8, y - 2, misura.Width + 16, misura.Height + 4);
        g.DrawRectangle(ColoreAvviso, x - 8, y - 2, misura.Width + 16, misura.Height + 4);
        g.DrawText(CarattereAvviso, ColoreAvviso, x, y, avviso);
    }

    /// <summary>Coordinate del cursore in basso a destra e riquadro con i valori del punto vicino.</summary>
    private void DisegnaMouse(Graphics g)
    {
        if (_mouse is not PointF mouse || !AreaGrafico.Contains(mouse)) return;

        (double x, double y) = ADati(mouse);
        string coordinate = $"{_diagramma!.AsseX} = {Numero(x)}   {_diagramma.AsseY} = {Numero(y)}";
        SizeF misura = g.MeasureString(Carattere, coordinate);
        g.DrawText(Carattere, ColoreTesto, Width - MargineDestro - misura.Width, Height - 18, coordinate);

        if (PuntoVicino(mouse) is not PuntoDiagramma vicino) return;

        PointF p = ASchermo(vicino.X, vicino.Y);
        g.DrawEllipse(ColoreAssi, p.X - 7, p.Y - 7, 14, 14);

        SizeF riquadro = g.MeasureString(Carattere, vicino.Descrizione);
        float rx = p.X + 14, ry = p.Y + 14;
        if (rx + riquadro.Width + 12 > Width) rx = p.X - riquadro.Width - 26;
        if (ry + riquadro.Height + 10 > Height) ry = p.Y - riquadro.Height - 24;
        g.FillRectangle(Color.FromArgb(250, 250, 235), rx, ry, riquadro.Width + 12, riquadro.Height + 10);
        g.DrawRectangle(ColoreAssi, rx, ry, riquadro.Width + 12, riquadro.Height + 10);
        g.DrawText(Carattere, ColoreTesto, rx + 6, ry + 5, vicino.Descrizione);
    }

    /// <summary>Colore e tratto di ogni ruolo.</summary>
    private static Pen PennaDi(RuoloSerie ruolo) => ruolo switch
    {
        RuoloSerie.Principale => new Pen(Color.FromArgb(20, 90, 200), 2.2f),
        RuoloSerie.Secondaria => new Pen(Color.FromArgb(30, 150, 70), 1.8f),
        RuoloSerie.Terziaria => new Pen(Color.FromArgb(230, 130, 0), 1.8f),
        RuoloSerie.PuntiCalcolati => new Pen(ColorePuntiCalcolati, 1.2f),
        _ => new Pen(Color.FromArgb(130, 130, 130), 1.2f) { DashStyle = DashStyles.Dash },
    };

    #endregion

    #region Mouse

    /// <summary>
    /// Punto (di curva, notevole o di lavoro) piu vicino al cursore, entro <see cref="DistanzaAggancio"/> pixel.
    /// </summary>
    /// <remarks>Notevoli e punto di lavoro hanno la precedenza: si guardano per primi a parita di distanza.</remarks>
    private PuntoDiagramma? PuntoVicino(PointF mouse)
    {
        Diagramma diagramma = _diagramma!;
        IEnumerable<PuntoDiagramma> candidati = diagramma.PuntiNotevoli.Select(notevole => notevole.Punto);
        if (diagramma.PuntoEsercizio is PuntoDiagramma esercizio)
            candidati = candidati.Prepend(esercizio);
        candidati = candidati.Concat(diagramma.Serie
            .Where(serie => serie.Ruolo != RuoloSerie.Riferimento)
            .SelectMany(serie => serie.Punti));

        PuntoDiagramma? migliore = null;
        float distanzaMinima = DistanzaAggancio;
        foreach (PuntoDiagramma punto in candidati)
        {
            PointF p = ASchermo(punto.X, punto.Y);
            float distanza = (float)Math.Sqrt((p.X - mouse.X) * (p.X - mouse.X) + (p.Y - mouse.Y) * (p.Y - mouse.Y));
            if (distanza < distanzaMinima)
            {
                distanzaMinima = distanza;
                migliore = punto;
            }
        }
        return migliore;
    }

    /// <inheritdoc />
    /// <remarks>Zoom attorno al cursore: il punto dati sotto il mouse resta fermo.</remarks>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_diagramma is null) return;

        double fattore = Math.Pow(1.2, -e.Delta.Height);
        (double cx, double cy) = ADati(e.Location);
        bool soloY = e.Modifiers.HasFlag(Keys.Shift);
        bool soloX = e.Modifiers.HasFlag(Keys.Control);

        if (!soloY)
            (_xMin, _xMax) = (cx + (_xMin - cx) * fattore, cx + (_xMax - cx) * fattore);
        if (!soloX)
            (_yMin, _yMax) = (cy + (_yMin - cy) * fattore, cy + (_yMax - cy) * fattore);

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
        if (_inizioTrascinamento is PointF inizio && _diagramma is not null)
        {
            (double x0, double y0) = ADati(inizio);
            (double x1, double y1) = ADati(e.Location);
            (_xMin, _xMax) = (_xMin - (x1 - x0), _xMax - (x1 - x0));
            (_yMin, _yMax) = (_yMin - (y1 - y0), _yMax - (y1 - y0));
            _inizioTrascinamento = e.Location;
            _vistaAutomatica = false;
        }
        _mouse = e.Location;
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _mouse = null;
        Invalidate();
    }

    /// <inheritdoc />
    /// <remarks>Doppio clic: torna alla vista intera e riprende a seguire i dati.</remarks>
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        _vistaAutomatica = true;
        AdattaVista();
        Invalidate();
    }

    #endregion

    #region Numeri degli assi

    /// <summary>
    /// Valori delle tacche: passo "tondo" 1, 2 o 5 x 10^k, circa <paramref name="quante"/> tacche.
    /// </summary>
    private static IEnumerable<double> Tacche(double minimo, double massimo, double quante)
    {
        double ampiezza = massimo - minimo;
        if (!(ampiezza > 0) || quante < 1) yield break;

        double grezzo = ampiezza / quante;
        double potenza = Math.Pow(10, Math.Floor(Math.Log10(grezzo)));
        double passo = (grezzo / potenza) switch { < 1.5 => 1, < 3.5 => 2, < 7.5 => 5, _ => 10 } * potenza;

        for (double valore = Math.Ceiling(minimo / passo) * passo; valore <= massimo; valore += passo)
            yield return Math.Abs(valore) < passo * 1e-9 ? 0 : valore;
    }

    /// <summary>Numero compatto: notazione normale con 4 cifre significative, esponenziale se molto piccolo o grande.</summary>
    private static string Numero(double valore)
    {
        double assoluto = Math.Abs(valore);
        if (assoluto != 0 && (assoluto < 1e-3 || assoluto >= 1e5))
            return valore.ToString("0.###E0", Formato);
        return valore.ToString("G4", Formato);
    }

    #endregion
}
