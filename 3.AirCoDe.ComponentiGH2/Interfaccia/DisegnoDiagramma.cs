using System.Globalization;
using AirCoDe.Aeronautica.Diagrammi;
using Eto.Drawing;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Disegna un <see cref="Diagramma"/> 2D in un rettangolo: assi, griglia, curve, punti notevoli, punto di lavoro, avviso.
/// </summary>
/// <remarks>
/// Pattern: COMPOSIZIONE. Lo stesso disegno serve alla finestra (<see cref="PannelloDiagramma"/>, che aggiunge il
/// mouse) e al componente sul canvas (<see cref="AttributiDiagrammi"/>): un solo codice, due posti (DRY).
/// Input: il diagramma e le dimensioni del rettangolo, con l'angolo in alto a sinistra in (0, 0).
/// Tiene una FINESTRA DATI (xMin..xMax, yMin..yMax): ogni punto si converte in pixel con <see cref="ASchermo"/>;
/// zoom e spostamento cambiano solo la finestra dati.
/// </remarks>
public sealed class DisegnoDiagramma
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

    /* Voci della legenda con la loro posizione, e altezza del bordo alto che le contiene. */
    private readonly List<(SerieDiagramma? Serie, PointF Posizione)> _legenda = [];
    private float _margineAlto = MargineAlto;

    private SizeF _dimensioni = new(900, 580);

    /// <summary>Il diagramma da disegnare; null = nessun dato.</summary>
    public Diagramma? Diagramma
    {
        get => _diagramma;
        set
        {
            _diagramma = value;
            DisponiLegenda();
        }
    }

    /// <summary>Larghezza e altezza del rettangolo in cui si disegna.</summary>
    public SizeF Dimensioni
    {
        get => _dimensioni;
        set
        {
            if (_dimensioni == value) return;
            _dimensioni = value;
            DisponiLegenda();
        }
    }

    private float Width => _dimensioni.Width;
    private float Height => _dimensioni.Height;

    #endregion

    #region Vista

    /// <summary>Finestra dati che contiene tutte le curve e i punti, con un 5% di margine.</summary>
    /// <remarks>
    /// soloCalcolati = lascia fuori i tratti estrapolati e i punti notevoli che stanno solo li: l'odografa, per
    /// esempio, arriva fino alla picchiata teorica in candela, e il tratto in cui si vola diventa illeggibile.
    /// Lascia fuori anche un punto di lavoro lontanissimo dalle curve (CL quasi nullo = velocita enorme).
    /// </remarks>
    public void AdattaVista(bool soloCalcolati = false)
    {
        if (_diagramma is null) return;

        bool riduci = soloCalcolati && _diagramma.Serie.Any(serie => serie.Ruolo == RuoloSerie.FuoriCampo);
        IEnumerable<PuntoDiagramma> tutti = _diagramma.Serie
            .Where(serie => !riduci || serie.Ruolo is not (RuoloSerie.FuoriCampo or RuoloSerie.Riferimento))
            .SelectMany(serie => serie.Punti);
        if (!riduci)
            tutti = tutti.Concat(_diagramma.PuntiNotevoli.Select(notevole => notevole.Punto));
        PuntoDiagramma[] punti = [.. tutti.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y))];
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio && double.IsFinite(esercizio.X) && double.IsFinite(esercizio.Y)
            && (!soloCalcolati || punti.Length == 0 || (Math.Abs(esercizio.X) <= 3.0 * punti.Max(p => Math.Abs(p.X)) && Math.Abs(esercizio.Y) <= 3.0 * punti.Max(p => Math.Abs(p.Y)))))
            punti = [.. punti, esercizio];
        if (punti.Length == 0) return;

        // L'origine resta sempre visibile: tutti questi diagrammi si leggono a partire da 0.
        double xMin = Math.Min(0, punti.Min(p => p.X)), xMax = Math.Max(0, punti.Max(p => p.X));
        double yMin = Math.Min(0, punti.Min(p => p.Y)), yMax = Math.Max(0, punti.Max(p => p.Y));
        double dx = Math.Max(xMax - xMin, 1e-9) * 0.05, dy = Math.Max(yMax - yMin, 1e-9) * 0.05;
        (_xMin, _xMax, _yMin, _yMax) = (xMin - dx, xMax + dx, yMin - dy, yMax + dy);
    }

    /// <summary>Zoom attorno a un punto del disegno, che resta fermo; si puo limitare a un solo asse.</summary>
    public void Zoom(PointF centro, double fattore, bool soloX, bool soloY)
    {
        (double cx, double cy) = ADati(centro);
        if (!soloY)
            (_xMin, _xMax) = (cx + (_xMin - cx) * fattore, cx + (_xMax - cx) * fattore);
        if (!soloX)
            (_yMin, _yMax) = (cy + (_yMin - cy) * fattore, cy + (_yMax - cy) * fattore);
    }

    /// <summary>Sposta la vista: il dato che stava in <paramref name="da"/> va in <paramref name="a"/>.</summary>
    public void Sposta(PointF da, PointF a)
    {
        (double x0, double y0) = ADati(da);
        (double x1, double y1) = ADati(a);
        (_xMin, _xMax) = (_xMin - (x1 - x0), _xMax - (x1 - x0));
        (_yMin, _yMax) = (_yMin - (y1 - y0), _yMax - (y1 - y0));
    }

    #endregion

    #region Conversione dati <-> schermo

    private RectangleF AreaGrafico => new(
        MargineSinistro, _margineAlto,
        Math.Max(10, Width - MargineSinistro - MargineDestro),
        Math.Max(10, Height - _margineAlto - MargineBasso));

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

    /// <summary>Disegna tutto, da (0, 0) a <see cref="Dimensioni"/>.</summary>
    /// <remarks>
    /// Input: mouse = posizione del cursore, null se non serve; avviso = false nella fase spenta del lampeggio.
    /// Le curve si tagliano al bordo del grafico con il calcolo (<see cref="Taglia"/>) e non con il ritaglio di Eto,
    /// che sul canvas di Grasshopper toglierebbe quello del canvas.
    /// </remarks>
    public void Disegna(Graphics g, PointF? mouse, bool avviso)
    {
        g.AntiAlias = true;
        g.FillRectangle(Sfondo, 0, 0, Width, Height);

        if (_diagramma is null)
        {
            g.DrawText(Carattere, ColoreTesto, 20, 20, "No data");
            return;
        }

        DisegnaGrigliaEAssi(g);


        foreach (SerieDiagramma serie in _diagramma.Serie)
            DisegnaSerie(g, serie);
        List<RectangleF> nomi = [];
        foreach (PuntoNotevoleDiagramma notevole in _diagramma.PuntiNotevoli)
            DisegnaNotevole(g, notevole, nomi);
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio)
            DisegnaEsercizio(g, esercizio);

        DisegnaTitoloELegenda(g);
        if (avviso) DisegnaAvviso(g);
        if (mouse is PointF posizione) DisegnaMouse(g, posizione);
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
                if (!Visibile(p)) continue;
                g.DrawEllipse(ColorePuntiCalcolati, p.X - 3.5f, p.Y - 3.5f, 7, 7);
            }
            return;
        }

        using Pen penna = PennaDi(serie.Ruolo);
        for (int i = 1; i < serie.Punti.Count; i++)
        {
            PuntoDiagramma a = serie.Punti[i - 1], b = serie.Punti[i];
            if (!double.IsFinite(a.Y) || !double.IsFinite(b.Y)) continue;
            PointF inizio = ASchermo(a.X, a.Y), fine = ASchermo(b.X, b.Y);
            if (Taglia(ref inizio, ref fine)) g.DrawLine(penna, inizio, fine);
        }
    }

    /// <summary>Il punto sta nel grafico (un pixel di tolleranza sul bordo).</summary>
    private bool Visibile(PointF p)
    {
        RectangleF area = AreaGrafico;
        return p.X >= area.Left - 1 && p.X <= area.Right + 1 && p.Y >= area.Top - 1 && p.Y <= area.Bottom + 1;
    }

    /// <summary>Accorcia il segmento alla parte dentro il grafico (Liang-Barsky); false se e tutto fuori.</summary>
    private bool Taglia(ref PointF a, ref PointF b)
    {
        RectangleF area = AreaGrafico;
        double dx = b.X - a.X, dy = b.Y - a.Y, da = 0.0, fino = 1.0;
        foreach ((double p, double q) in new[] { (-dx, (double)a.X - area.Left), (dx, (double)area.Right - a.X), (-dy, (double)a.Y - area.Top), (dy, (double)area.Bottom - a.Y) })
        {
            if (p == 0.0)
            {
                if (q < 0.0) return false;
                continue;
            }
            if (p < 0.0) da = Math.Max(da, q / p);
            else fino = Math.Min(fino, q / p);
        }
        if (!(da <= fino)) return false;

        (a, b) = (new PointF((float)(a.X + da * dx), (float)(a.Y + da * dy)), new PointF((float)(a.X + fino * dx), (float)(a.Y + fino * dy)));
        return true;
    }

    /// <summary>Pallino nero con il nome accanto, nel primo posto libero dai nomi gia scritti e dentro il riquadro.</summary>
    private void DisegnaNotevole(Graphics g, PuntoNotevoleDiagramma notevole, List<RectangleF> nomi)
    {
        PointF p = ASchermo(notevole.Punto.X, notevole.Punto.Y);
        if (!Visibile(p)) return;
        g.FillEllipse(ColoreNotevole, p.X - RaggioPunto, p.Y - RaggioPunto, 2 * RaggioPunto, 2 * RaggioPunto);

        SizeF misura = g.MeasureString(Carattere, notevole.Nome);
        float destra = p.X + 7, sinistra = p.X - 7 - misura.Width, sopra = p.Y - 16, sotto = p.Y + 3;
        RectangleF[] posti = [.. new[] { new PointF(destra, sopra), new(destra, sotto), new(sinistra, sopra), new(sinistra, sotto), new(destra, sopra - 15), new(destra, sotto + 15), new(sinistra, sopra - 15), new(sinistra, sotto + 15) }
            .Select(angolo => new RectangleF(angolo, misura)).Where(posto => posto.Left >= 2 && posto.Right <= Width - 2)];
        RectangleF scelto = posti.Where(posto => !nomi.Any(nome => nome.Intersects(posto))).Append(posti.Length > 0 ? posti[0] : new RectangleF(new PointF(destra, sopra), misura)).First();
        nomi.Add(scelto);
        g.DrawText(Carattere, ColoreNotevole, scelto.X, scelto.Y, notevole.Nome);
    }

    /// <summary>Punto di lavoro: cerchio rosso pieno con anello, piu grande dei punti notevoli.</summary>
    private void DisegnaEsercizio(Graphics g, PuntoDiagramma esercizio)
    {
        PointF p = ASchermo(esercizio.X, esercizio.Y);
        if (!Visibile(p)) return;
        const float raggio = 6;
        g.FillEllipse(ColoreEsercizio, p.X - raggio, p.Y - raggio, 2 * raggio, 2 * raggio);
        g.DrawEllipse(ColoreEsercizio, p.X - raggio - 3, p.Y - raggio - 3, 2 * raggio + 6, 2 * raggio + 6);
    }

    /// <summary>Titolo in alto a sinistra e legenda delle serie sotto il titolo.</summary>
    private void DisegnaTitoloELegenda(Graphics g)
    {
        Diagramma diagramma = _diagramma!;
        g.DrawText(CarattereTitolo, ColoreTesto, MargineSinistro, 6, diagramma.Titolo);

        foreach ((SerieDiagramma? serie, PointF p) in _legenda)
        {
            if (serie is null)
            {
                g.FillEllipse(ColoreEsercizio, p.X + 6, p.Y + 2, 10, 10);
            }
            else if (serie.Ruolo == RuoloSerie.PuntiCalcolati)
            {
                g.DrawEllipse(ColorePuntiCalcolati, p.X + 7.5f, p.Y + 3.5f, 7, 7);
            }
            else
            {
                using Pen penna = PennaDi(serie.Ruolo);
                g.DrawLine(penna, p.X, p.Y + 7, p.X + 22, p.Y + 7);
            }
            g.DrawText(Carattere, ColoreTesto, p.X + SimboloLegenda, p.Y, serie?.Nome ?? NomeEsercizio);
        }
    }

    private const string NomeEsercizio = "Operating point";
    private const float SimboloLegenda = 26, RigaLegenda = 17;

    /// <summary>Mette in fila le voci della legenda, a capo quando la riga e piena; il grafico comincia sotto.</summary>
    private void DisponiLegenda()
    {
        _legenda.Clear();
        _margineAlto = MargineAlto;
        if (_diagramma is null) return;

        float x = MargineSinistro, y = 30;
        IEnumerable<SerieDiagramma?> voci = _diagramma.Serie;
        foreach (SerieDiagramma? serie in _diagramma.PuntoEsercizio is null ? voci : voci.Append(null))
        {
            float larghezza = SimboloLegenda + Carattere.MeasureString(serie?.Nome ?? NomeEsercizio).Width;
            if (x > MargineSinistro && x + larghezza > Width - MargineDestro)
                (x, y) = (MargineSinistro, y + RigaLegenda);
            _legenda.Add((serie, new PointF(x, y)));
            x += larghezza + 18;
        }
        _margineAlto = MargineAlto + y - 30;
    }

    /// <summary>
    /// Avviso lampeggiante in alto a destra (punto notevole raggiunto, limite superato); in basso a sinistra se
    /// in alto coprirebbe il titolo.
    /// </summary>
    private void DisegnaAvviso(Graphics g)
    {
        string? avviso = _diagramma?.Avviso;
        if (string.IsNullOrEmpty(avviso)) return;

        SizeF misura = g.MeasureString(CarattereAvviso, avviso);
        float x = Width - MargineDestro - misura.Width - 12;
        float y = 6;
        if (x - 8 < MargineSinistro + g.MeasureString(CarattereTitolo, _diagramma!.Titolo).Width + 8)
            (x, y) = (MargineSinistro, Height - misura.Height - 4);
        g.FillRectangle(Color.FromArgb(255, 240, 225), x - 8, y - 2, misura.Width + 16, misura.Height + 4);
        g.DrawRectangle(ColoreAvviso, x - 8, y - 2, misura.Width + 16, misura.Height + 4);
        g.DrawText(CarattereAvviso, ColoreAvviso, x, y, avviso);
    }

    /// <summary>Coordinate del cursore in basso a destra e riquadro con i valori del punto vicino.</summary>
    private void DisegnaMouse(Graphics g, PointF mouse)
    {
        if (_diagramma is null || !AreaGrafico.Contains(mouse)) return;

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

    #region Punto vicino al mouse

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
