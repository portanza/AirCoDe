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
/// Tiene una FINESTRA DATI (xMinimo..xMassimo, yMinimo..yMassimo): ogni punto si converte in pixel con <see cref="ASchermo"/>;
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

    #region Diagramma, dimensioni e finestra dati visibile

    private Diagramma? _diagramma;

    /* Finestra dati visibile. */
    private double _xMinimo, _xMassimo, _yMinimo, _yMassimo;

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

    private float Larghezza => _dimensioni.Width;
    private float Altezza => _dimensioni.Height;

    #endregion

    #region Adattamento, zoom e spostamento della vista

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
        PuntoDiagramma[] punti = [.. tutti.Where(punto => double.IsFinite(punto.X) && double.IsFinite(punto.Y))];
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio && double.IsFinite(esercizio.X) && double.IsFinite(esercizio.Y)
            && (!soloCalcolati || punti.Length == 0 || (Math.Abs(esercizio.X) <= 3.0 * punti.Max(punto => Math.Abs(punto.X)) && Math.Abs(esercizio.Y) <= 3.0 * punti.Max(punto => Math.Abs(punto.Y)))))
            punti = [.. punti, esercizio];
        if (punti.Length == 0) return;

        // L'origine resta sempre visibile: tutti questi diagrammi si leggono a partire da 0.
        double xMinimo = Math.Min(0, punti.Min(punto => punto.X)), xMassimo = Math.Max(0, punti.Max(punto => punto.X));
        double yMinimo = Math.Min(0, punti.Min(punto => punto.Y)), yMassimo = Math.Max(0, punti.Max(punto => punto.Y));
        double margineX = Math.Max(xMassimo - xMinimo, 1e-9) * 0.05, margineY = Math.Max(yMassimo - yMinimo, 1e-9) * 0.05;
        (_xMinimo, _xMassimo, _yMinimo, _yMassimo) = (xMinimo - margineX, xMassimo + margineX, yMinimo - margineY, yMassimo + margineY);
    }

    /// <summary>Zoom attorno a un punto del disegno, che resta fermo; si puo limitare a un solo asse.</summary>
    public void Zoom(PointF centro, double fattore, bool soloX, bool soloY)
    {
        (double centroX, double centroY) = ADati(centro);
        if (!soloY)
            (_xMinimo, _xMassimo) = (centroX + (_xMinimo - centroX) * fattore, centroX + (_xMassimo - centroX) * fattore);
        if (!soloX)
            (_yMinimo, _yMassimo) = (centroY + (_yMinimo - centroY) * fattore, centroY + (_yMassimo - centroY) * fattore);
    }

    /// <summary>Sposta la vista: il dato che stava in <paramref name="partenza"/> va in <paramref name="arrivo"/>.</summary>
    public void Sposta(PointF partenza, PointF arrivo)
    {
        (double xPartenza, double yPartenza) = ADati(partenza);
        (double xArrivo, double yArrivo) = ADati(arrivo);
        (_xMinimo, _xMassimo) = (_xMinimo - (xArrivo - xPartenza), _xMassimo - (xArrivo - xPartenza));
        (_yMinimo, _yMassimo) = (_yMinimo - (yArrivo - yPartenza), _yMassimo - (yArrivo - yPartenza));
    }

    #endregion

    #region Conversione dati <-> schermo

    private RectangleF AreaGrafico => new(
        MargineSinistro, _margineAlto,
        Math.Max(10, Larghezza - MargineSinistro - MargineDestro),
        Math.Max(10, Altezza - _margineAlto - MargineBasso));

    /// <summary>Punto dati -> pixel. Con l'asse Y verso il basso (odografa) la Y si ribalta.</summary>
    private PointF ASchermo(double x, double y)
    {
        RectangleF area = AreaGrafico;
        double frazioneX = (x - _xMinimo) / (_xMassimo - _xMinimo);
        double frazioneY = (y - _yMinimo) / (_yMassimo - _yMinimo);
        if (_diagramma?.AsseYVersoIlBasso != true) frazioneY = 1 - frazioneY;
        return new PointF((float)(area.X + frazioneX * area.Width), (float)(area.Y + frazioneY * area.Height));
    }

    /// <summary>Pixel -> punto dati (inversa di <see cref="ASchermo"/>).</summary>
    private (double X, double Y) ADati(PointF pixel)
    {
        RectangleF area = AreaGrafico;
        double frazioneX = (pixel.X - area.X) / area.Width;
        double frazioneY = (pixel.Y - area.Y) / area.Height;
        if (_diagramma?.AsseYVersoIlBasso != true) frazioneY = 1 - frazioneY;
        return (_xMinimo + frazioneX * (_xMassimo - _xMinimo), _yMinimo + frazioneY * (_yMassimo - _yMinimo));
    }

    #endregion

    #region Ordine del disegno

    /// <summary>Disegna tutto, da (0, 0) a <see cref="Dimensioni"/>.</summary>
    /// <remarks>
    /// Input: mouse = posizione del cursore, null se non serve; avviso = false nella fase spenta del lampeggio.
    /// Le curve si tagliano al bordo del grafico con il calcolo (<see cref="Taglia"/>) e non con il ritaglio di Eto,
    /// che sul canvas di Grasshopper toglierebbe quello del canvas.
    /// </remarks>
    public void Disegna(Graphics grafica, PointF? mouse, bool avviso)
    {
        grafica.AntiAlias = true;
        grafica.FillRectangle(Sfondo, 0, 0, Larghezza, Altezza);

        if (_diagramma is null)
        {
            grafica.DrawText(Carattere, ColoreTesto, 20, 20, "No data");
            return;
        }

        DisegnaGrigliaEAssi(grafica);


        foreach (SerieDiagramma serie in _diagramma.Serie)
            DisegnaSerie(grafica, serie);
        List<RectangleF> nomi = [];
        foreach (PuntoNotevoleDiagramma notevole in _diagramma.PuntiNotevoli)
            DisegnaNotevole(grafica, notevole, nomi);
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio)
            DisegnaEsercizio(grafica, esercizio);

        DisegnaTitoloELegenda(grafica);
        if (avviso) DisegnaAvviso(grafica);
        if (mouse is PointF posizione) DisegnaMouse(grafica, posizione);
    }

    #endregion

    #region Griglia e assi

    /// <summary>Griglia, assi con tacche e numeri, nomi degli assi.</summary>
    private void DisegnaGrigliaEAssi(Graphics grafica)
    {
        RectangleF area = AreaGrafico;
        Diagramma diagramma = _diagramma!;

        foreach (double x in Tacche(_xMinimo, _xMassimo, area.Width / 90))
        {
            PointF posizione = ASchermo(x, _yMinimo);
            grafica.DrawLine(ColoreGriglia, posizione.X, area.Top, posizione.X, area.Bottom);
            string testo = Numero(x);
            SizeF misura = grafica.MeasureString(Carattere, testo);
            grafica.DrawText(Carattere, ColoreTesto, posizione.X - misura.Width / 2, area.Bottom + 4, testo);
        }

        foreach (double y in Tacche(_yMinimo, _yMassimo, area.Height / 45))
        {
            PointF posizione = ASchermo(_xMinimo, y);
            grafica.DrawLine(ColoreGriglia, area.Left, posizione.Y, area.Right, posizione.Y);
            string testo = Numero(y);
            SizeF misura = grafica.MeasureString(Carattere, testo);
            grafica.DrawText(Carattere, ColoreTesto, area.Left - misura.Width - 6, posizione.Y - misura.Height / 2, testo);
        }

        // Assi per l'origine (se visibile), altrimenti il bordo dell'area.
        PointF origine = ASchermo(0, 0);
        float xAsse = Math.Clamp(origine.X, area.Left, area.Right);
        float yAsse = Math.Clamp(origine.Y, area.Top, area.Bottom);
        grafica.DrawLine(ColoreAssi, area.Left, yAsse, area.Right, yAsse);
        grafica.DrawLine(ColoreAssi, xAsse, area.Top, xAsse, area.Bottom);
        grafica.DrawRectangle(ColoreAssi, area);

        SizeF misuraX = grafica.MeasureString(Carattere, diagramma.AsseX);
        grafica.DrawText(Carattere, ColoreTesto, area.Right - misuraX.Width, area.Bottom + 22, diagramma.AsseX);
        grafica.DrawText(Carattere, ColoreTesto, 6, area.Top - 18, diagramma.AsseY);
    }

    #endregion

    #region Curve e punti calcolati, tagliati al bordo del grafico

    /// <summary>Spezzata della serie, con colore e tratto del suo ruolo; i punti calcolati come cerchietti.</summary>
    private void DisegnaSerie(Graphics grafica, SerieDiagramma serie)
    {
        if (serie.Ruolo == RuoloSerie.PuntiCalcolati)
        {
            foreach (PuntoDiagramma punto in serie.Punti)
            {
                if (!double.IsFinite(punto.X) || !double.IsFinite(punto.Y)) continue;
                PointF posizione = ASchermo(punto.X, punto.Y);
                if (!Visibile(posizione)) continue;
                grafica.DrawEllipse(ColorePuntiCalcolati, posizione.X - 3.5f, posizione.Y - 3.5f, 7, 7);
            }
            return;
        }

        using Pen penna = PennaDi(serie.Ruolo);
        for (int i = 1; i < serie.Punti.Count; i++)
        {
            PuntoDiagramma precedente = serie.Punti[i - 1], successivo = serie.Punti[i];
            if (!double.IsFinite(precedente.Y) || !double.IsFinite(successivo.Y)) continue;
            PointF inizio = ASchermo(precedente.X, precedente.Y), fine = ASchermo(successivo.X, successivo.Y);
            if (Taglia(ref inizio, ref fine)) grafica.DrawLine(penna, inizio, fine);
        }
    }

    /// <summary>Il punto sta nel grafico (un pixel di tolleranza sul bordo).</summary>
    private bool Visibile(PointF posizione)
    {
        RectangleF area = AreaGrafico;
        return posizione.X >= area.Left - 1 && posizione.X <= area.Right + 1 && posizione.Y >= area.Top - 1 && posizione.Y <= area.Bottom + 1;
    }

    /// <summary>Accorcia il segmento alla parte dentro il grafico (Liang-Barsky); false se e tutto fuori.</summary>
    private bool Taglia(ref PointF inizio, ref PointF fine)
    {
        RectangleF area = AreaGrafico;
        double differenzaX = fine.X - inizio.X, differenzaY = fine.Y - inizio.Y, parametroInizio = 0.0, parametroFine = 1.0;
        /* Ogni bordo restringe il tratto visibile: direzione negativa = il segmento entra, positiva = esce. */
        foreach ((double direzione, double distanza) in new[] { (-differenzaX, (double)inizio.X - area.Left), (differenzaX, (double)area.Right - inizio.X), (-differenzaY, (double)inizio.Y - area.Top), (differenzaY, (double)area.Bottom - inizio.Y) })
        {
            if (direzione == 0.0)
            {
                if (distanza < 0.0) return false;
                continue;
            }
            if (direzione < 0.0) parametroInizio = Math.Max(parametroInizio, distanza / direzione);
            else parametroFine = Math.Min(parametroFine, distanza / direzione);
        }
        if (!(parametroInizio <= parametroFine)) return false;

        (inizio, fine) = (new PointF((float)(inizio.X + parametroInizio * differenzaX), (float)(inizio.Y + parametroInizio * differenzaY)), new PointF((float)(inizio.X + parametroFine * differenzaX), (float)(inizio.Y + parametroFine * differenzaY)));
        return true;
    }

    #endregion

    #region Punti notevoli e punto di lavoro

    /// <summary>Pallino nero con il nome accanto, nel primo posto libero dai nomi gia scritti e dentro il riquadro.</summary>
    private void DisegnaNotevole(Graphics grafica, PuntoNotevoleDiagramma notevole, List<RectangleF> nomi)
    {
        PointF posizione = ASchermo(notevole.Punto.X, notevole.Punto.Y);
        if (!Visibile(posizione)) return;
        grafica.FillEllipse(ColoreNotevole, posizione.X - RaggioPunto, posizione.Y - RaggioPunto, 2 * RaggioPunto, 2 * RaggioPunto);

        SizeF misura = grafica.MeasureString(Carattere, notevole.Nome);
        float destra = posizione.X + 7, sinistra = posizione.X - 7 - misura.Width, sopra = posizione.Y - 16, sotto = posizione.Y + 3;
        RectangleF[] posti = [.. new[] { new PointF(destra, sopra), new(destra, sotto), new(sinistra, sopra), new(sinistra, sotto), new(destra, sopra - 15), new(destra, sotto + 15), new(sinistra, sopra - 15), new(sinistra, sotto + 15) }
            .Select(angolo => new RectangleF(angolo, misura)).Where(posto => posto.Left >= 2 && posto.Right <= Larghezza - 2)];
        RectangleF scelto = posti.Where(posto => !nomi.Any(nome => nome.Intersects(posto))).Append(posti.Length > 0 ? posti[0] : new RectangleF(new PointF(destra, sopra), misura)).First();
        nomi.Add(scelto);
        grafica.DrawText(Carattere, ColoreNotevole, scelto.X, scelto.Y, notevole.Nome);
    }

    /// <summary>Punto di lavoro: cerchio rosso pieno con anello, piu grande dei punti notevoli.</summary>
    private void DisegnaEsercizio(Graphics grafica, PuntoDiagramma esercizio)
    {
        PointF posizione = ASchermo(esercizio.X, esercizio.Y);
        if (!Visibile(posizione)) return;
        const float raggio = 6;
        grafica.FillEllipse(ColoreEsercizio, posizione.X - raggio, posizione.Y - raggio, 2 * raggio, 2 * raggio);
        grafica.DrawEllipse(ColoreEsercizio, posizione.X - raggio - 3, posizione.Y - raggio - 3, 2 * raggio + 6, 2 * raggio + 6);
    }

    #endregion

    #region Titolo e legenda

    /// <summary>Titolo in alto a sinistra e legenda delle serie sotto il titolo.</summary>
    private void DisegnaTitoloELegenda(Graphics grafica)
    {
        Diagramma diagramma = _diagramma!;
        grafica.DrawText(CarattereTitolo, ColoreTesto, MargineSinistro, 6, diagramma.Titolo);

        foreach ((SerieDiagramma? serie, PointF posizione) in _legenda)
        {
            if (serie is null)
            {
                grafica.FillEllipse(ColoreEsercizio, posizione.X + 6, posizione.Y + 2, 10, 10);
            }
            else if (serie.Ruolo == RuoloSerie.PuntiCalcolati)
            {
                grafica.DrawEllipse(ColorePuntiCalcolati, posizione.X + 7.5f, posizione.Y + 3.5f, 7, 7);
            }
            else
            {
                using Pen penna = PennaDi(serie.Ruolo);
                grafica.DrawLine(penna, posizione.X, posizione.Y + 7, posizione.X + 22, posizione.Y + 7);
            }
            grafica.DrawText(Carattere, ColoreTesto, posizione.X + SimboloLegenda, posizione.Y, serie?.Nome ?? NomeEsercizio);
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
            if (x > MargineSinistro && x + larghezza > Larghezza - MargineDestro)
                (x, y) = (MargineSinistro, y + RigaLegenda);
            _legenda.Add((serie, new PointF(x, y)));
            x += larghezza + 18;
        }
        _margineAlto = MargineAlto + y - 30;
    }

    #endregion

    #region Avviso lampeggiante e valori sotto il cursore

    /// <summary>
    /// Avviso lampeggiante in alto a destra (punto notevole raggiunto, limite superato); in basso a sinistra se
    /// in alto coprirebbe il titolo.
    /// </summary>
    private void DisegnaAvviso(Graphics grafica)
    {
        string? avviso = _diagramma?.Avviso;
        if (string.IsNullOrEmpty(avviso)) return;

        SizeF misura = grafica.MeasureString(CarattereAvviso, avviso);
        float x = Larghezza - MargineDestro - misura.Width - 12;
        float y = 6;
        if (x - 8 < MargineSinistro + grafica.MeasureString(CarattereTitolo, _diagramma!.Titolo).Width + 8)
            (x, y) = (MargineSinistro, Altezza - misura.Height - 4);
        grafica.FillRectangle(Color.FromArgb(255, 240, 225), x - 8, y - 2, misura.Width + 16, misura.Height + 4);
        grafica.DrawRectangle(ColoreAvviso, x - 8, y - 2, misura.Width + 16, misura.Height + 4);
        grafica.DrawText(CarattereAvviso, ColoreAvviso, x, y, avviso);
    }

    /// <summary>Coordinate del cursore in basso a destra e riquadro con i valori del punto vicino.</summary>
    private void DisegnaMouse(Graphics grafica, PointF mouse)
    {
        if (_diagramma is null || !AreaGrafico.Contains(mouse)) return;

        (double x, double y) = ADati(mouse);
        string coordinate = $"{_diagramma!.AsseX} = {Numero(x)}   {_diagramma.AsseY} = {Numero(y)}";
        SizeF misura = grafica.MeasureString(Carattere, coordinate);
        grafica.DrawText(Carattere, ColoreTesto, Larghezza - MargineDestro - misura.Width, Altezza - 18, coordinate);

        if (PuntoVicino(mouse) is not PuntoDiagramma vicino) return;

        PointF posizione = ASchermo(vicino.X, vicino.Y);
        grafica.DrawEllipse(ColoreAssi, posizione.X - 7, posizione.Y - 7, 14, 14);

        SizeF riquadro = grafica.MeasureString(Carattere, vicino.Descrizione);
        float riquadroX = posizione.X + 14, riquadroY = posizione.Y + 14;
        if (riquadroX + riquadro.Width + 12 > Larghezza) riquadroX = posizione.X - riquadro.Width - 26;
        if (riquadroY + riquadro.Height + 10 > Altezza) riquadroY = posizione.Y - riquadro.Height - 24;
        grafica.FillRectangle(Color.FromArgb(250, 250, 235), riquadroX, riquadroY, riquadro.Width + 12, riquadro.Height + 10);
        grafica.DrawRectangle(ColoreAssi, riquadroX, riquadroY, riquadro.Width + 12, riquadro.Height + 10);
        grafica.DrawText(Carattere, ColoreTesto, riquadroX + 6, riquadroY + 5, vicino.Descrizione);
    }

    #endregion

    #region Colore e tratto delle curve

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
            PointF posizione = ASchermo(punto.X, punto.Y);
            float distanza = (float)Math.Sqrt((posizione.X - mouse.X) * (posizione.X - mouse.X) + (posizione.Y - mouse.Y) * (posizione.Y - mouse.Y));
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
