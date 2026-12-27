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
    private const float MargineDestroSemplice = 24, MargineConAsseDestro = 62;
    private const float MargineAlto = 56;
    private const float MargineBasso = 52;
    private const float RaggioPunto = 5;
    private const float RaggioCalcolato = 2.2f;
    private const float RaggioEsercizio = 6;
    private const float DistanzaAggancio = 12;

    private static readonly Color Sfondo = Colors.White;
    private static readonly Color ColoreGriglia = Color.FromArgb(232, 232, 232);
    private static readonly Color ColoreAssi = Color.FromArgb(60, 60, 60);
    private static readonly Color ColoreTesto = Color.FromArgb(30, 30, 30);

    private static readonly Color ColoreEsercizio = Color.FromArgb(220, 30, 30);
    private static readonly Color ColoreAvviso = Color.FromArgb(230, 60, 0);
    private static readonly Color ColorePuntiCalcolati = Color.FromArgb(185, 150, 205);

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

    /* Quante voci non ci stanno, e dove si scrive; null se ci stanno tutte. */
    private (string Testo, PointF Posizione)? _vociNascoste;

    private SizeF _dimensioni = new(900, 580);

    /// <summary>Il diagramma da disegnare; null = nessun dato.</summary>
    public Diagramma? Diagramma
    {
        get => _diagramma;
        set
        {
            _diagramma = value;
            _etichette = null;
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
            _etichette = null;
            DisponiLegenda();
        }
    }


    /// <summary>Parte del rettangolo che si vede sullo schermo; null = tutta. I numeri degli assi restano dentro.</summary>
    public RectangleF? ParteVisibile { get; set; }

    /// <summary>Margine a destra: piu largo se c'e il secondo asse, con i suoi numeri.</summary>
    private float MargineDestro => _diagramma?.Destro is null ? MargineDestroSemplice : MargineConAsseDestro;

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
        _etichette = null;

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
        _etichette = null;
        (double centroX, double centroY) = ADati(centro);
        if (!soloY)
            (_xMinimo, _xMassimo) = (centroX + (_xMinimo - centroX) * fattore, centroX + (_xMassimo - centroX) * fattore);
        if (!soloX)
            (_yMinimo, _yMassimo) = (centroY + (_yMinimo - centroY) * fattore, centroY + (_yMassimo - centroY) * fattore);
    }

    /// <summary>Sposta la vista: il dato che stava in <paramref name="partenza"/> va in <paramref name="arrivo"/>.</summary>
    public void Sposta(PointF partenza, PointF arrivo)
    {
        _etichette = null;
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
        if (_diagramma.PuntoEsercizio is PuntoDiagramma esercizio)
            DisegnaEsercizio(grafica, esercizio);
        DisegnaNotevoli(grafica);

        DisegnaTitoloELegenda(grafica);
        if (avviso) DisegnaAvviso(grafica);
        if (mouse is PointF posizione) DisegnaMouse(grafica, posizione);
    }

    #endregion

    #region Griglia e assi

    /// <summary>Griglia, assi con tacche e numeri, nomi degli assi.</summary>
    /// <remarks>
    /// La maglia segue la vista: con lo zoom della finestra cambia la finestra dati, con quello del canvas crescono le
    /// <see cref="Dimensioni"/>. Se il bordo del grafico e fuori dallo schermo, i numeri stanno sul bordo della parte visibile.
    /// </remarks>
    private void DisegnaGrigliaEAssi(Graphics grafica)
    {
        RectangleF area = AreaGrafico;
        Diagramma diagramma = _diagramma!;


        /* Dove finisce la parte che si vede; senza ritaglio, il rettangolo intero. */
        RectangleF visibile = ParteVisibile is { } parte ? RectangleF.Intersect(parte, new RectangleF(_dimensioni)) : new RectangleF(_dimensioni);
        if (visibile.Width <= 0 || visibile.Height <= 0) return;

        void Scrivi(string testo, SizeF misura, float x, float y, bool sulGrafico)
        {
            /* Sopra il grafico il numero ha uno sfondo, altrimenti si confonde con le curve. */
            if (sulGrafico) grafica.FillRectangle(Sfondo, x - 1, y, misura.Width + 2, misura.Height);
            grafica.DrawText(Carattere, ColoreTesto, x, y, testo);
        }

        IReadOnlyList<double> tacche = Tacche(_xMinimo, _xMassimo, area.Width / 90, out double passo);
        foreach (double x in tacche)
        {
            float posizione = ASchermo(x, _yMinimo).X;
            if (posizione < visibile.Left || posizione > visibile.Right) continue;
            grafica.DrawLine(ColoreGriglia, posizione, area.Top, posizione, area.Bottom);
            string testo = Numero(x, passo);
            SizeF misura = grafica.MeasureString(Carattere, testo);
            float alto = Math.Min(area.Bottom + 4, visibile.Bottom - misura.Height - 2);
            Scrivi(testo, misura, posizione - misura.Width / 2, alto, alto < area.Bottom);
        }

        tacche = Tacche(_yMinimo, _yMassimo, area.Height / 45, out passo);
        foreach (double y in tacche)
        {
            float posizione = ASchermo(_xMinimo, y).Y;
            if (posizione < visibile.Top || posizione > visibile.Bottom) continue;
            grafica.DrawLine(ColoreGriglia, area.Left, posizione, area.Right, posizione);
            string testo = Numero(y, passo);
            SizeF misura = grafica.MeasureString(Carattere, testo);
            float sinistra = Math.Max(area.Left - misura.Width - 6, visibile.Left + 2);
            Scrivi(testo, misura, sinistra, posizione - misura.Height / 2, sinistra + misura.Width > area.Left);
        }

        /* Secondo asse: tacche tonde nella sua unita, senza maglia per non confonderla con quella di sinistra. */
        if (diagramma.Destro is { Pendenza: not 0.0 } destro)
        {
            double primo = destro.Inizio + destro.Pendenza * _yMinimo, ultimo = destro.Inizio + destro.Pendenza * _yMassimo;
            tacche = Tacche(Math.Min(primo, ultimo), Math.Max(primo, ultimo), area.Height / 45, out passo);
            foreach (double valore in tacche)
            {
                float posizione = ASchermo(_xMinimo, (valore - destro.Inizio) / destro.Pendenza).Y;
                if (posizione < visibile.Top || posizione > visibile.Bottom) continue;
                string testo = Numero(valore, passo);
                SizeF misura = grafica.MeasureString(Carattere, testo);
                float sinistra = Math.Min(area.Right + 8, visibile.Right - misura.Width - 2);
                grafica.DrawLine(ColoreAssi, area.Right, posizione, area.Right + 5, posizione);
                Scrivi(testo, misura, sinistra, posizione - misura.Height / 2, sinistra < area.Right);
            }
            SizeF misuraDestra = grafica.MeasureString(Carattere, destro.Nome);
            grafica.DrawText(Carattere, ColoreTesto, Larghezza - misuraDestra.Width - 4, area.Top - 18, destro.Nome);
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

    /// <summary>Spezzata della serie, con colore e tratto del suo ruolo; i punti calcolati come puntini.</summary>
    private void DisegnaSerie(Graphics grafica, SerieDiagramma serie)
    {
        if (serie.Ruolo == RuoloSerie.PuntiCalcolati)
        {
            foreach (PuntoDiagramma punto in serie.Punti)
            {
                if (!double.IsFinite(punto.X) || !double.IsFinite(punto.Y)) continue;
                PointF posizione = ASchermo(punto.X, punto.Y);
                if (!Visibile(posizione)) continue;
                grafica.FillEllipse(ColorePuntiCalcolati, posizione.X - RaggioCalcolato, posizione.Y - RaggioCalcolato, 2 * RaggioCalcolato, 2 * RaggioCalcolato);
            }
            return;
        }

        using Pen penna = PennaDi(serie);
        for (int i = 1; i < serie.Punti.Count; i++)
        {
            PuntoDiagramma precedente = serie.Punti[i - 1], successivo = serie.Punti[i];
            if (!double.IsFinite(precedente.Y) || !double.IsFinite(successivo.Y)) continue;
            PointF inizio = ASchermo(precedente.X, precedente.Y), fine = ASchermo(successivo.X, successivo.Y);
            if (Taglia(AreaGrafico, ref inizio, ref fine)) grafica.DrawLine(penna, inizio, fine);
        }
    }

    /// <summary>Il punto sta nel grafico (un pixel di tolleranza sul bordo).</summary>
    private bool Visibile(PointF posizione)
    {
        RectangleF area = AreaGrafico;
        return posizione.X >= area.Left - 1 && posizione.X <= area.Right + 1 && posizione.Y >= area.Top - 1 && posizione.Y <= area.Bottom + 1;
    }

    /// <summary>Accorcia il segmento alla parte dentro il rettangolo (Liang-Barsky); false se e tutto fuori.</summary>
    private static bool Taglia(RectangleF area, ref PointF inizio, ref PointF fine)
    {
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

    #region Etichette dei punti notevoli: colore, posto libero e linea di richiamo

    /// <summary>Etichetta di uno o piu punti notevoli coincidenti: testo, punto indicato, riquadro del testo e colore.</summary>
    private readonly record struct EtichettaNotevole(string Testo, PointF Punto, RectangleF Riquadro, Color Colore)
    {
        /// <summary>Punto del riquadro piu vicino al punto indicato: li arriva la linea di richiamo.</summary>
        public PointF Attacco => new(Math.Clamp(Punto.X, Riquadro.Left, Riquadro.Right), Math.Clamp(Punto.Y, Riquadro.Top, Riquadro.Bottom));
    }

    /* Etichette gia disposte; null = da ricalcolare perche sono cambiati i dati, le dimensioni o la vista. */
    private List<EtichettaNotevole>? _etichette;

    /// <summary>Pallini dei punti notevoli, ognuno unito alla sua etichetta da una linea dello stesso colore.</summary>
    /// <remarks>Prima tutte le linee, poi i pallini, poi i testi: nessuna linea copre un pallino o un nome.</remarks>
    private void DisegnaNotevoli(Graphics grafica)
    {
        _etichette ??= DisponiEtichette();

        foreach (EtichettaNotevole etichetta in _etichette)
            grafica.DrawLine(etichetta.Colore, etichetta.Punto, etichetta.Attacco);

        foreach (EtichettaNotevole etichetta in _etichette)
        {
            /* Bordo bianco: il pallino si stacca dalla curva e dai punti calcolati. */
            const float raggioBordo = RaggioPunto + 1.5f;
            grafica.FillEllipse(Sfondo, etichetta.Punto.X - raggioBordo, etichetta.Punto.Y - raggioBordo, 2 * raggioBordo, 2 * raggioBordo);
            grafica.FillEllipse(etichetta.Colore, etichetta.Punto.X - RaggioPunto, etichetta.Punto.Y - RaggioPunto, 2 * RaggioPunto, 2 * RaggioPunto);
        }

        foreach (EtichettaNotevole etichetta in _etichette)
        {
            grafica.FillRectangle(Sfondo, etichetta.Riquadro);
            grafica.DrawRectangle(etichetta.Colore, etichetta.Riquadro);
            grafica.DrawText(Carattere, etichetta.Colore, etichetta.Riquadro.X + 4, etichetta.Riquadro.Y + 1, etichetta.Testo);
        }
    }

    /// <summary>Sceglie il posto di ogni etichetta: dentro il grafico e, se si puo, lontano da curve, pallini e altre etichette.</summary>
    /// <remarks>
    /// Output: una etichetta per ogni punto visibile. Punti a meno di 3 pixel fra loro (per esempio CLmax e discesa
    /// minima, quando la discesa minima cade allo stallo) hanno una etichetta sola con i nomi uniti da "=".
    /// Per ogni punto si provano 16 direzioni e 5 distanze e si tiene il posto con meno sovrapposizioni.
    /// </remarks>
    private List<EtichettaNotevole> DisponiEtichette()
    {
        RectangleF area = AreaGrafico;
        List<(string Testo, PointF Punto)> gruppi = [];
        foreach (PuntoNotevoleDiagramma notevole in _diagramma!.PuntiNotevoli)
        {
            PointF posizione = ASchermo(notevole.Punto.X, notevole.Punto.Y);
            if (!Visibile(posizione)) continue;
            int coincidente = gruppi.FindIndex(gruppo => Distanza(gruppo.Punto, posizione) < 3);
            if (coincidente < 0) gruppi.Add((notevole.Nome, posizione));
            else gruppi[coincidente] = ($"{gruppi[coincidente].Testo} = {notevole.Nome}", gruppi[coincidente].Punto);
        }

        List<PointF> curve = CampioniDelleCurve();
        PointF? esercizio = _diagramma.PuntoEsercizio is PuntoDiagramma lavoro ? ASchermo(lavoro.X, lavoro.Y) : null;

        List<EtichettaNotevole> disposte = [];
        foreach ((string testo, PointF punto) in gruppi)
        {
            SizeF misura = Carattere.MeasureString(testo);
            /* La misura fatta senza la superficie di disegno e un po scarsa: il 6% in piu tiene il testo nel riquadro. */
            SizeF riquadro = new(misura.Width * 1.06f + 8, misura.Height + 2);
            EtichettaNotevole migliore = default;
            float costoMinimo = float.MaxValue;

            foreach (float distanza in new[] { 18f, 30f, 46f, 66f, 90f })
            {
                for (int i = 0; i < 16; i++)
                {
                    double direzione = Math.PI * (i + 0.5) / 8.0;
                    float coseno = (float)Math.Cos(direzione), seno = (float)Math.Sin(direzione);
                    /* Il riquadro si appoggia dalla parte opposta al punto, poi rientra nel grafico. */
                    float sinistra = punto.X + coseno * distanza - (coseno < 0 ? riquadro.Width : 0);
                    float alto = punto.Y + seno * distanza - (seno < 0 ? riquadro.Height : 0);
                    sinistra = Math.Clamp(sinistra, area.Left + 3, Math.Max(area.Left + 3, area.Right - riquadro.Width - 3));
                    alto = Math.Clamp(alto, area.Top + 3, Math.Max(area.Top + 3, area.Bottom - riquadro.Height - 3));

                    EtichettaNotevole candidata = new(testo, punto, new RectangleF(sinistra, alto, riquadro.Width, riquadro.Height), ColoreDi(testo));
                    float costo = distanza + Sovrapposizioni(candidata, disposte, gruppi, curve, esercizio);
                    if (costo < costoMinimo)
                        (costoMinimo, migliore) = (costo, candidata);
                }
            }
            disposte.Add(migliore);
        }
        return disposte;
    }

    /// <summary>Costo delle sovrapposizioni di una etichetta: 0 se il posto e libero, grande se copre nomi o pallini.</summary>
    private static float Sovrapposizioni(EtichettaNotevole candidata, List<EtichettaNotevole> disposte,
        List<(string Testo, PointF Punto)> gruppi, List<PointF> curve, PointF? esercizio)
    {
        RectangleF ingombro = Allargato(candidata.Riquadro, 3);
        float costo = 0;

        foreach (EtichettaNotevole altra in disposte)
        {
            if (ingombro.Intersects(altra.Riquadro)) costo += 2000;
            if (Attraversa(candidata.Punto, candidata.Attacco, altra.Riquadro)) costo += 800;
            if (Attraversa(altra.Punto, altra.Attacco, ingombro)) costo += 800;
        }

        RectangleF ingombroPallini = Allargato(candidata.Riquadro, RaggioPunto + 3);
        foreach ((_, PointF punto) in gruppi)
        {
            if (ingombroPallini.Contains(punto)) costo += 1000;
            /* La linea che passa su un altro pallino farebbe credere che il nome sia il suo. */
            if (punto != candidata.Punto && Attraversa(candidata.Punto, candidata.Attacco, IntornoDi(punto, RaggioPunto + 2))) costo += 600;
        }

        if (esercizio is PointF lavoro)
        {
            if (Allargato(candidata.Riquadro, RaggioEsercizio + 5).Contains(lavoro)) costo += 1000;
            if (Attraversa(candidata.Punto, candidata.Attacco, IntornoDi(lavoro, RaggioEsercizio + 3))) costo += 300;
        }

        /* Coprire una curva e ammesso solo se non c'e di meglio: ogni campione coperto pesa poco. */
        return costo + 12 * curve.Count(ingombro.Contains);
    }

    /// <summary>Punti delle curve visibili sullo schermo, uno ogni 5 pixel circa.</summary>
    private List<PointF> CampioniDelleCurve()
    {
        List<PointF> campioni = [];
        foreach (SerieDiagramma serie in _diagramma!.Serie)
        {
            for (int i = 1; i < serie.Punti.Count; i++)
            {
                PointF inizio = ASchermo(serie.Punti[i - 1].X, serie.Punti[i - 1].Y), fine = ASchermo(serie.Punti[i].X, serie.Punti[i].Y);
                if (!float.IsFinite(inizio.X + inizio.Y + fine.X + fine.Y) || !Taglia(AreaGrafico, ref inizio, ref fine)) continue;
                /* Curve fitte: i tratti piu corti di 5 pixel si contano una volta sola. */
                if (campioni.Count > 0 && Distanza(campioni[^1], fine) < 5) continue;
                int passi = Math.Max(1, (int)(Distanza(inizio, fine) / 5));
                for (int passo = 1; passo <= passi; passo++)
                    campioni.Add(new PointF(inizio.X + (fine.X - inizio.X) * passo / passi, inizio.Y + (fine.Y - inizio.Y) * passo / passi));
            }
        }
        return campioni;
    }

    /// <summary>Colore di un punto notevole, uguale in tutti i diagrammi per lo stesso significato.</summary>
    private static Color ColoreDi(string nome) => nome switch
    {
        _ when nome.Contains("Emax") => Color.FromArgb(0, 120, 120),
        _ when nome.Contains("CL^0.5") => Color.FromArgb(110, 95, 0),
        _ when nome.Contains("CLmax") || nome.Contains("VS1") => Color.FromArgb(140, 60, 20),
        _ when nome.Contains("CL^1.5") || nome.Contains("Min sink") || nome.Contains("Min power") => Color.FromArgb(190, 0, 120),
        _ => Color.FromArgb(40, 40, 40),
    };

    /// <summary>Distanza fra due punti dello schermo [pixel].</summary>
    private static float Distanza(PointF primo, PointF secondo) =>
        MathF.Sqrt((primo.X - secondo.X) * (primo.X - secondo.X) + (primo.Y - secondo.Y) * (primo.Y - secondo.Y));

    /// <summary>Vero se il segmento passa dentro il rettangolo.</summary>
    private static bool Attraversa(PointF inizio, PointF fine, RectangleF rettangolo) => Taglia(rettangolo, ref inizio, ref fine);

    /// <summary>Rettangolo con un margine in piu su ogni lato.</summary>
    private static RectangleF Allargato(RectangleF rettangolo, float margine) =>
        new(rettangolo.X - margine, rettangolo.Y - margine, rettangolo.Width + 2 * margine, rettangolo.Height + 2 * margine);

    /// <summary>Quadrato centrato su un punto.</summary>
    private static RectangleF IntornoDi(PointF centro, float raggio) => new(centro.X - raggio, centro.Y - raggio, 2 * raggio, 2 * raggio);

    #endregion

    #region Punto di lavoro

    /// <summary>Punto di lavoro: cerchio rosso pieno con anello, piu grande dei punti notevoli.</summary>
    private void DisegnaEsercizio(Graphics grafica, PuntoDiagramma esercizio)
    {
        PointF posizione = ASchermo(esercizio.X, esercizio.Y);
        if (!Visibile(posizione)) return;
        grafica.FillEllipse(ColoreEsercizio, posizione.X - RaggioEsercizio, posizione.Y - RaggioEsercizio, 2 * RaggioEsercizio, 2 * RaggioEsercizio);
        grafica.DrawEllipse(ColoreEsercizio, posizione.X - RaggioEsercizio - 3, posizione.Y - RaggioEsercizio - 3, 2 * RaggioEsercizio + 6, 2 * RaggioEsercizio + 6);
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
                grafica.FillEllipse(ColorePuntiCalcolati, posizione.X + 11 - RaggioCalcolato, posizione.Y + 7 - RaggioCalcolato, 2 * RaggioCalcolato, 2 * RaggioCalcolato);
            }
            else
            {
                using Pen penna = PennaDi(serie);
                grafica.DrawLine(penna, posizione.X, posizione.Y + 7, posizione.X + 22, posizione.Y + 7);
            }
            grafica.DrawText(Carattere, ColoreTesto, posizione.X + SimboloLegenda, posizione.Y, serie?.Nome ?? NomeEsercizio);
        }
        if (_vociNascoste is { } nascoste)
            grafica.DrawText(Carattere, ColoreTesto, nascoste.Posizione.X, nascoste.Posizione.Y, nascoste.Testo);
    }

    private const string NomeEsercizio = "Operating point";
    private const float SimboloLegenda = 26, RigaLegenda = 17;

    /// <summary>Parte dell'altezza che la legenda puo occupare: il resto e del grafico.</summary>
    private const float FrazioneLegenda = 0.3f;

    /// <summary>Mette in fila le voci della legenda, a capo quando la riga e piena; il grafico comincia sotto.</summary>
    /// <remarks>Le voci che non stanno in <see cref="FrazioneLegenda"/> dell'altezza si contano e basta: il nome di una curva si legge anche col mouse.</remarks>
    private void DisponiLegenda()
    {
        _legenda.Clear();
        _vociNascoste = null;
        _margineAlto = MargineAlto;
        if (_diagramma is null) return;

        float x = MargineSinistro, y = 30;
        /* Una curva divisa in piu tratti con lo stesso nome (lo stallo) ha una voce sola. */
        List<SerieDiagramma?> voci = [.. _diagramma.Serie.DistinctBy(serie => (serie.Nome, serie.Ruolo, serie.Tratteggiata))];
        if (_diagramma.PuntoEsercizio is not null) voci.Add(null);
        /* Almeno due righe; l'ultima ammessa si lascia al conto di quelle che restano fuori. */
        float ultimaRiga = 30 + RigaLegenda * Math.Max(1, (int)(FrazioneLegenda * Altezza / RigaLegenda) - 1);
        for (int i = 0; i < voci.Count; i++)
        {
            float larghezza = SimboloLegenda + Carattere.MeasureString(voci[i]?.Nome ?? NomeEsercizio).Width;
            if (x > MargineSinistro && x + larghezza > Larghezza - MargineDestro)
                (x, y) = (MargineSinistro, y + RigaLegenda);
            if (y >= ultimaRiga && i < voci.Count - 1)
            {
                _vociNascoste = ($"+ {voci.Count - i} more", new PointF(MargineSinistro, y));
                break;
            }
            _legenda.Add((voci[i], new PointF(x, y)));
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
        /* Un millesimo della vista: le cifre crescono con lo zoom. */
        double passoX = (_xMassimo - _xMinimo) / 1000, passoY = (_yMassimo - _yMinimo) / 1000;
        string coordinate = $"{_diagramma!.AsseX} = {Numero(x, passoX)}   {_diagramma.AsseY} = {Numero(y, passoY)}"
            + (_diagramma.Destro is { } destro ? $"   {destro.Nome} = {Numero(destro.Inizio + destro.Pendenza * y, passoY * Math.Abs(destro.Pendenza))}" : string.Empty);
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

    /// <summary>Colore e tratto di una curva.</summary>
    private static Pen PennaDi(SerieDiagramma serie)
    {
        Pen penna = PennaDi(serie.Ruolo);
        if (serie.Tratteggiata) penna.DashStyle = DashStyles.Dash;
        return penna;
    }

    /// <summary>Colore e tratto di ogni ruolo.</summary>
    private static Pen PennaDi(RuoloSerie ruolo) => ruolo switch
    {
        RuoloSerie.Principale => new Pen(Color.FromArgb(20, 90, 200), 2.2f),
        RuoloSerie.Secondaria => new Pen(Color.FromArgb(30, 150, 70), 1.8f),
        RuoloSerie.Terziaria => new Pen(Color.FromArgb(230, 130, 0), 1.8f),
        RuoloSerie.Quarta => new Pen(Color.FromArgb(130, 60, 180), 1.8f),
        RuoloSerie.Quinta => new Pen(Color.FromArgb(170, 30, 40), 1.8f),
        RuoloSerie.Sesta => new Pen(Color.FromArgb(0, 140, 150), 1.8f),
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
    private static IReadOnlyList<double> Tacche(double minimo, double massimo, double quante, out double passo)
    {
        passo = 0;
        double ampiezza = massimo - minimo;
        if (!(ampiezza > 0) || quante < 1) return [];

        double grezzo = ampiezza / quante;
        double potenza = Math.Pow(10, Math.Floor(Math.Log10(grezzo)));
        passo = (grezzo / potenza) switch { < 1.5 => 1, < 3.5 => 2, < 7.5 => 5, _ => 10 } * potenza;

        /* Multipli interi del passo: sommando il passo ogni volta l'errore crescerebbe. */
        List<double> valori = [];
        for (double multiplo = Math.Ceiling(minimo / passo); multiplo * passo <= massimo && valori.Count < 2000; multiplo++)
            valori.Add(multiplo * passo);
        return valori;
    }

    /// <summary>
    /// Numero con i decimali che servono a distinguere due valori lontani un passo; esponenziale se enorme o minuscolo.
    /// </summary>
    /// <remarks>Con un numero fisso di cifre, dopo un forte zoom due tacche vicine avrebbero lo stesso testo.</remarks>
    private static string Numero(double valore, double passo)
    {
        if (Math.Abs(valore) >= 1e5 || (passo > 0 && passo < 1e-7))
            return valore.ToString("0.#####E0", Formato);
        int decimali = passo > 0 ? Math.Clamp((int)Math.Ceiling(-Math.Log10(passo) - 1e-9), 0, 8) : 4;
        string testo = valore.ToString("F" + decimali, Formato);
        return testo.Trim('-', '0', '.').Length == 0 ? "0" : testo;
    }

    #endregion
}
