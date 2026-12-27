using System.Globalization;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Componenti;
using Eto.Drawing;
using Eto.Forms;
using Grasshopper2.Doc.Attributes;
using Grasshopper2.UI.Flex;
using Grasshopper2.UI.Primitives;
using Grasshopper2.UI.Skinning;
using Contesto = Grasshopper2.Eto.Drawing.Context;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Il disegno della fusoliera dentro il componente Fuselage Sections: vista laterale, pianta e sezione scelta, con i punti da trascinare.
/// </summary>
/// <remarks>
/// Pattern: EREDITARIETA + EVENTI, come il Graph Mapper di Grasshopper: ci si iscrive agli eventi del Responder del componente.
/// Mentre si trascina cambia solo la bozza disegnata qui; al rilascio la bozza passa a <see cref="FuselageSections_Component.Cambia"/>,
/// che salva e fa ripartire il calcolo una volta sola. Fuori dai punti e dalle linee il mouse resta a Grasshopper, che sposta il componente.
/// </remarks>
internal sealed class AttributiSezioni : ComponentAttributes
{
    #region Misure, colori e caratteri

    /* Riquadri delle tre viste e spazio attorno, in unita del canvas. */
    private const float LarghezzaLunga = 620, AltezzaLaterale = 210, AltezzaPianta = 170, LatoSezione = 388, Spazio = 8, Fascia = 24, Pulsante = 20;

    /* Punti da trascinare e distanza a cui si prendono: sullo schermo restano uguali quando ci si avvicina. */
    private const float RaggioPunto = 4.5f, RaggioPresa = 9f, SpostamentoMinimo = 3f;

    private static readonly Font Carattere = new(FontFamilies.Sans, 8), CarattereForte = new(FontFamilies.Sans, 9, FontStyle.Bold);
    private static readonly Color Sfondo = Color.FromArgb(252, 252, 250), Griglia = Color.FromArgb(228, 230, 233), Asse = Color.FromArgb(150, 154, 160),
        Contorno = Color.FromArgb(96, 100, 106), Vicina = Color.FromArgb(196, 199, 203), Scelta = Color.FromArgb(178, 104, 24), Testo = Color.FromArgb(60, 63, 68);

    #endregion

    #region Stato delle viste

    private readonly FuselageSections_Component _componente;

    /// <summary>Le tre viste.</summary>
    private enum TipoVista { Laterale, Pianta, Sezione }

    /// <summary>Una vista: il suo riquadro, la scala e il punto del modello che sta al centro. In orizzontale U, in verticale V verso l'alto [m].</summary>
    private readonly record struct Vista(TipoVista Tipo, RectangleF Riquadro, float Scala, double CentroU, double CentroV)
    {
        public PointF SulCanvas(double u, double v) => new(Riquadro.Center.X + (float)((u - CentroU) * Scala), Riquadro.Center.Y - (float)((v - CentroV) * Scala));

        public Punto2D NelModello(PointF punto) => new(CentroU + (punto.X - Riquadro.Center.X) / Scala, CentroV - (punto.Y - Riquadro.Center.Y) / Scala);
    }

    /// <summary>Cio che sta sotto il mouse: un punto di una sezione, oppure la linea della sezione (Punto = null).</summary>
    private sealed record Presa(Vista Vista, int Sezione, PuntoSezione? Punto);

    private int _scelta = 4;
    private float _zoom = 1;
    private Presa? _sotto, _presa;
    private PointF _inizio;
    private bool _mosso;
    private FusolieraDisegnata? _bozza;

    public AttributiSezioni(FuselageSections_Component componente) : base(componente)
    {
        _componente = componente;
        Responder.MouseDownHook += Premi;
        Responder.MouseDragHook += Trascina;
        Responder.MouseUpHook += Rilascia;
        Responder.MouseDoubleClickHook += DoppioClic;
        Responder.MouseOverHook += Passa;
        Responder.MouseLeaveHook += () => Evidenzia(null);
    }

    /// <summary>La fusoliera da disegnare: la bozza mentre si trascina, altrimenti quella del componente.</summary>
    private FusolieraDisegnata Fusoliera => _bozza ?? _componente.Disegno;

    /// <summary>La sezione scelta: resta valida anche se un annullamento ne toglie qualcuna.</summary>
    private int Indice(FusolieraDisegnata fusoliera) => Math.Clamp(_scelta, 0, fusoliera.Sezioni.Count - 1);

    /// <summary>Quanto valgono sul canvas le misure fissate sullo schermo.</summary>
    private float Schermo => 1 / Math.Max(1, _zoom);

    #endregion

    #region Disposizione

    /// <inheritdoc />
    protected override void LayoutCentralBox(Font font)
    {
        base.LayoutCentralBox(font);
        SizeF area = new(LarghezzaLunga + LatoSezione + 3 * Spazio, Fascia + AltezzaLaterale + AltezzaPianta + 3 * Spazio);
        CentralBox = RectangleF.FromCenter(CentralBox.Center, new SizeF(area.Width, Math.Max(area.Height, CentralBox.Height)));
        ContentBox = RectangleF.FromCenter(CentralBox.Center, area);
    }

    /// <inheritdoc />
    /// <remarks>Sopra il disegno niente finestra di aiuto: coprirebbe i punti.</remarks>
    public override bool ShowTooltipAt(PointF point) => !ContentBox.Contains(point) && base.ShowTooltipAt(point);

    private RectangleF Riquadro(TipoVista tipo)
    {
        float sinistra = ContentBox.X + Spazio, alto = ContentBox.Y + Spazio + Fascia;
        return tipo switch
        {
            TipoVista.Laterale => new RectangleF(sinistra, alto, LarghezzaLunga, AltezzaLaterale),
            TipoVista.Pianta => new RectangleF(sinistra, alto + AltezzaLaterale + Spazio, LarghezzaLunga, AltezzaPianta),
            _ => new RectangleF(sinistra + LarghezzaLunga + Spazio, alto, LatoSezione, AltezzaLaterale + AltezzaPianta + Spazio),
        };
    }

    /// <summary>I due pulsanti sopra la sezione: toglie quella scelta, ne aggiunge una dopo.</summary>
    private (RectangleF Togli, RectangleF Aggiungi) Pulsanti()
    {
        RectangleF sezione = Riquadro(TipoVista.Sezione);
        float alto = sezione.Top - Fascia + (Fascia - Pulsante) / 2;
        return (new RectangleF(sezione.Right - 2 * Pulsante - 4, alto, Pulsante, Pulsante), new RectangleF(sezione.Right - Pulsante, alto, Pulsante, Pulsante));
    }

    /// <summary>
    /// Le tre viste con la fusoliera che ci sta tutta. Laterale e pianta hanno la stessa scala: le sezioni sono in colonna.
    /// </summary>
    /// <remarks>La sezione ha una scala sola per tutte, cosi passando da una all'altra si vede quale e piu grande.</remarks>
    private Vista[] Viste(FusolieraDisegnata fusoliera)
    {
        double naso = fusoliera.Sezioni[0].Stazione, coda = fusoliera.Sezioni[^1].Stazione;
        double alta = fusoliera.Sezioni.Max(sezione => sezione[PuntoSezione.Cima].Y), bassa = fusoliera.Sezioni.Min(sezione => sezione[PuntoSezione.Fondo].Y);
        double mezza = fusoliera.Sezioni.Max(sezione => sezione.Punti.Max(punto => punto.X));
        RectangleF laterale = Riquadro(TipoVista.Laterale), pianta = Riquadro(TipoVista.Pianta), sezioneVista = Riquadro(TipoVista.Sezione);
        float lunga = (float)Math.Min((laterale.Width - 44) / (coda - naso), Math.Min((laterale.Height - 44) / (alta - bassa), (pianta.Height - 36) / (2 * mezza)));
        float trasversale = (float)Math.Min((sezioneVista.Width - 80) / (2 * mezza), (sezioneVista.Height - 70) / (alta - bassa));
        return
        [
            new Vista(TipoVista.Laterale, laterale, lunga, 0.5 * (naso + coda), 0.5 * (alta + bassa)),
            new Vista(TipoVista.Pianta, pianta, lunga, 0.5 * (naso + coda), 0.0),
            new Vista(TipoVista.Sezione, sezioneVista, trasversale, 0.0, 0.5 * (alta + bassa)),
        ];
    }

    /// <summary>I punti che si trascinano in una vista, con la loro posizione. In pianta e nella sezione valgono tutti e due i lati.</summary>
    private static IEnumerable<(PuntoSezione Punto, double U, double V)> Maniglie(TipoVista tipo, SezioneDisegnata sezione)
    {
        switch (tipo)
        {
            case TipoVista.Laterale:
                yield return (PuntoSezione.Cima, sezione.Stazione, sezione[PuntoSezione.Cima].Y);
                yield return (PuntoSezione.Fondo, sezione.Stazione, sezione[PuntoSezione.Fondo].Y);
                break;
            case TipoVista.Pianta:
                yield return (PuntoSezione.Fianco, sezione.Stazione, sezione[PuntoSezione.Fianco].X);
                yield return (PuntoSezione.Fianco, sezione.Stazione, -sezione[PuntoSezione.Fianco].X);
                break;
            default:
                foreach (PuntoSezione punto in Enum.GetValues<PuntoSezione>())
                {
                    yield return (punto, sezione[punto].X, sezione[punto].Y);
                    if (sezione[punto].X > 0.0)
                        yield return (punto, -sezione[punto].X, sezione[punto].Y);
                }
                break;
        }
    }

    #endregion

    #region Mouse

    /// <summary>Che cosa si puo prendere in un punto del canvas; null = niente.</summary>
    private Presa? Cerca(PointF punto)
    {
        FusolieraDisegnata fusoliera = Fusoliera;
        int scelta = Indice(fusoliera);
        foreach (Vista vista in Viste(fusoliera).Where(vista => vista.Riquadro.Contains(punto)))
        {
            Presa? migliore = null;
            float vicino = RaggioPresa * Schermo;
            for (int i = 0; i < fusoliera.Sezioni.Count; i++)
            {
                if (vista.Tipo == TipoVista.Sezione && i != scelta) continue;
                foreach (var maniglia in Maniglie(vista.Tipo, fusoliera.Sezioni[i]))
                {
                    float distanza = vista.SulCanvas(maniglia.U, maniglia.V).Distance(punto);
                    if (distanza > vicino) continue;
                    (vicino, migliore) = (distanza, new Presa(vista, i, maniglia.Punto));
                }
            }
            if (migliore is not null || vista.Tipo == TipoVista.Sezione) return migliore;

            /* Lontano dai punti: la linea della sezione, dentro la fusoliera. */
            for (int i = 0; i < fusoliera.Sezioni.Count; i++)
            {
                (double u, double v)[] estremi = [.. Maniglie(vista.Tipo, fusoliera.Sezioni[i]).Select(maniglia => (maniglia.U, maniglia.V))];
                PointF sopra = vista.SulCanvas(estremi[0].u, estremi[0].v), sotto = vista.SulCanvas(estremi[1].u, estremi[1].v);
                float distanza = Math.Abs(punto.X - sopra.X);
                if (punto.Y < sopra.Y || punto.Y > sotto.Y || distanza > vicino) continue;
                (vicino, migliore) = (distanza, new Presa(vista, i, null));
            }
            return migliore;
        }
        return null;
    }

    private void Passa(ResponseMouseArgs evento) => Evidenzia(Cerca(evento.ContentLocation));

    private void Evidenzia(Presa? presa)
    {
        if (_sotto?.Sezione == presa?.Sezione && _sotto?.Punto == presa?.Punto && _sotto?.Vista.Tipo == presa?.Vista.Tipo) return;
        _sotto = presa;
        InvalidateDisplay();
        Responder.OnRedrawRequired();
    }

    private Response Premi(ResponseMouseArgs evento)
    {
        if (evento.Buttons != MouseButtons.Primary || !ContentBox.Contains(evento.ContentLocation)) return Response.Ignored;
        FusolieraDisegnata fusoliera = Fusoliera;
        int scelta = Indice(fusoliera);
        (RectangleF togli, RectangleF aggiungi) = Pulsanti();
        if (togli.Contains(evento.ContentLocation))
        {
            _componente.Cambia(fusoliera.Togli(scelta));
            return Ridisegna(evento, Response.Handled);
        }
        if (aggiungi.Contains(evento.ContentLocation))
        {
            (FusolieraDisegnata nuova, _scelta) = fusoliera.Aggiungi(scelta);
            _componente.Cambia(nuova);
            return Ridisegna(evento, Response.Handled);
        }

        _presa = Cerca(evento.ContentLocation);
        if (_presa is null) return Response.Ignored;
        (_scelta, _inizio, _mosso) = (_presa.Sezione, evento.ContentLocation, false);
        return Ridisegna(evento, Response.Capture);
    }

    private Response Trascina(ResponseMouseArgs evento)
    {
        if (_presa is null) return Response.Ignored;
        /* Un clic con la mano che trema sceglie la sezione e basta. */
        _mosso |= evento.ContentLocation.Distance(_inizio) > SpostamentoMinimo * Schermo;
        if (!_mosso) return Response.Capture;

        FusolieraDisegnata prima = _componente.Disegno;
        Punto2D letto = _presa.Vista.NelModello(evento.ContentLocation);
        Punto2D dove = new(Math.Round(letto.X, 3), Math.Round(letto.Y, 3));
        if (_presa.Sezione >= prima.Sezioni.Count) return Response.Capture;
        SezioneDisegnata sezione = prima.Sezioni[_presa.Sezione];
        _bozza = (_presa.Punto, _presa.Vista.Tipo) switch
        {
            (null, _) => _componente.PassiCollegati ? null : prima.Sposta(_presa.Sezione, dove.X),
            ({ } punto, TipoVista.Laterale) => prima.Con(_presa.Sezione, punto, new Punto2D(0.0, dove.Y)),
            ({ } punto, TipoVista.Pianta) => prima.Con(_presa.Sezione, punto, new Punto2D(Math.Abs(dove.Y), sezione[punto].Y)),
            ({ } punto, _) => prima.Con(_presa.Sezione, punto, new Punto2D(Math.Abs(dove.X), dove.Y)),
        };
        return Ridisegna(evento, Response.Capture);
    }

    private Response Rilascia(ResponseMouseArgs evento)
    {
        if (_presa is null) return Response.Ignored;
        (FusolieraDisegnata? bozza, _bozza, _presa) = (_bozza, null, null);
        if (bozza is not null)
            _componente.Cambia(bozza);
        return Ridisegna(evento, Response.Release);
    }

    private Response DoppioClic(ResponseMouseArgs evento)
    {
        if (!ContentBox.Contains(evento.ContentLocation)) return Response.Ignored;
        if (Cerca(evento.ContentLocation) is { } presa)
            _scelta = presa.Sezione;
        else if (!Riquadro(TipoVista.Sezione).Contains(evento.ContentLocation))
            return Response.Ignored;
        (_presa, _bozza) = (null, null);
        ApriMisure();
        return Ridisegna(evento, Response.Release);
    }

    private Response Ridisegna(ResponseMouseArgs evento, Response risposta)
    {
        InvalidateDisplay();
        evento.Invalidate();
        return risposta;
    }

    #endregion

    #region Finestra con le misure della sezione scelta

    /// <summary>Apre la tabella con posizione, larghezze e quote della sezione scelta, da scrivere a mano.</summary>
    private void ApriMisure()
    {
        FusolieraDisegnata fusoliera = _componente.Disegno;
        int indice = Indice(fusoliera);
        SezioneDisegnata sezione = fusoliera.Sezioni[indice];
        NumericStepper Campo(double valore, bool attivo = true) => new() { Value = valore, DecimalPlaces = 3, Increment = 0.005, Width = 90, Enabled = attivo };

        NumericStepper stazione = Campo(sezione.Stazione, !_componente.PassiCollegati);
        (string Nome, NumericStepper X, NumericStepper Z)[] righe = [.. new[] { "Top (cima)", "Shoulder (spalla)", "Side (fianco)", "Belly (ventre)", "Bottom (fondo)" }
            .Select((nome, i) => (nome, Campo(sezione.Punti[i].X, sezione.Punti[i].X > 0.0), Campo(sezione.Punti[i].Y)))];
        Label errore = new() { TextColor = Color.FromArgb(176, 52, 44) };
        TableLayout tabella = new() { Spacing = new Size(8, 6) };
        tabella.Rows.Add(new TableRow(new Label { Text = "Position y [m]" }, stazione));
        tabella.Rows.Add(new TableRow(new Label(), new Label { Text = "Half width x [m]" }, new Label { Text = "Height z [m]" }));
        foreach (var riga in righe)
            tabella.Rows.Add(new TableRow(new Label { Text = riga.Nome }, riga.X, riga.Z));

        Button conferma = new() { Text = "OK" }, annulla = new() { Text = "Cancel" };
        using Dialog finestra = new() { Title = $"Section {indice + 1} of {fusoliera.Sezioni.Count}", Padding = new Padding(12), Content = new StackLayout { Spacing = 8, Items = { tabella, errore } } };
        finestra.PositiveButtons.Add(conferma);
        finestra.NegativeButtons.Add(annulla);
        (finestra.DefaultButton, finestra.AbortButton) = (conferma, annulla);
        annulla.Click += (_, _) => finestra.Close();
        conferma.Click += (_, _) =>
        {
            SezioneDisegnata scritta = new(stazione.Value, [.. righe.Select(riga => new Punto2D(riga.X.Value, riga.Z.Value))]);
            FusolieraDisegnata nuova = new([.. fusoliera.Sezioni.Select((vecchia, i) => i == indice ? scritta : vecchia)]);
            if (!nuova.Valida)
            {
                errore.Text = "Heights must go down from top to bottom, widths must be positive,\nand the section must stay between its neighbours.";
                return;
            }
            _componente.Cambia(nuova);
            finestra.Close();
        };
        finestra.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow);
    }

    #endregion

    #region Disegno

    /// <inheritdoc />
    protected override void DrawContent(Contesto context, Skin skin, Capsule capsule, Shade shade)
    {
        _zoom = context.Zoom;
        Graphics grafica = context.Graphics;
        FusolieraDisegnata fusoliera = Fusoliera;
        int scelta = Indice(fusoliera);
        Vista[] viste = _presa is null ? Viste(fusoliera) : VisteFerme(fusoliera);

        foreach (Vista vista in viste)
        {
            grafica.FillRectangle(Sfondo, vista.Riquadro);
            grafica.SaveTransform();
            grafica.SetClip(vista.Riquadro);
            DisegnaGriglia(grafica, vista);
            if (vista.Tipo == TipoVista.Sezione) DisegnaSezione(grafica, vista, fusoliera, scelta);
            else DisegnaLunga(grafica, vista, fusoliera, scelta);
            grafica.ResetClip();
            grafica.RestoreTransform();
            grafica.DrawRectangle(new Pen(Asse, Schermo), vista.Riquadro);
            grafica.DrawText(CarattereForte, Testo, vista.Riquadro.X + 6, vista.Riquadro.Y + 4, vista.Tipo switch { TipoVista.Laterale => "Side view", TipoVista.Pianta => "Plan view", _ => "Cross section" });
        }
        DisegnaFascia(grafica, fusoliera, scelta);
    }

    /// <summary>Mentre si trascina le scale restano quelle di quando si e premuto: il disegno non scappa sotto il mouse.</summary>
    private Vista[] VisteFerme(FusolieraDisegnata fusoliera) => Viste(_bozza is null ? fusoliera : _componente.Disegno);

    /// <summary>Piano cartesiano: linee a passo tondo con i numeri ai bordi, in metri.</summary>
    private void DisegnaGriglia(Graphics grafica, Vista vista)
    {
        /* Passo 1, 2 o 5 per una potenza di dieci: il primo che lascia almeno 28 unita fra due linee. */
        double grezzo = 28.0 * Schermo / vista.Scala, potenza = Math.Pow(10.0, Math.Floor(Math.Log10(grezzo)));
        double passo = potenza * (grezzo <= potenza ? 1.0 : grezzo <= 2.0 * potenza ? 2.0 : grezzo <= 5.0 * potenza ? 5.0 : 10.0);
        string formato = passo >= 1.0 ? "0" : passo >= 0.1 ? "0.0" : passo >= 0.01 ? "0.00" : "0.000";
        Punto2D bassoSinistra = vista.NelModello(new PointF(vista.Riquadro.Left, vista.Riquadro.Bottom)), altoDestra = vista.NelModello(new PointF(vista.Riquadro.Right, vista.Riquadro.Top));
        using Pen penna = new(Griglia, Schermo), asse = new(Asse, Schermo);
        for (double i = Math.Ceiling(bassoSinistra.X / passo); i * passo <= altoDestra.X; i++)
        {
            float x = vista.SulCanvas(i * passo, 0.0).X;
            grafica.DrawLine(i == 0 && vista.Tipo == TipoVista.Sezione ? asse : penna, x, vista.Riquadro.Top, x, vista.Riquadro.Bottom);
            /* Nell'angolo ci sono gia i numeri dell'altro asse. */
            if (x < vista.Riquadro.Right - 54 * Schermo)
                Numero(grafica, Quota(i), new PointF(x + 2 * Schermo, vista.Riquadro.Bottom - 12 * Schermo));
        }
        for (double i = Math.Ceiling(bassoSinistra.Y / passo); i * passo <= altoDestra.Y; i++)
        {
            float y = vista.SulCanvas(0.0, i * passo).Y;
            grafica.DrawLine(i == 0 ? asse : penna, vista.Riquadro.Left, y, vista.Riquadro.Right, y);
            Numero(grafica, Quota(i), new PointF(vista.Riquadro.Right - 30 * Schermo, y - 11 * Schermo));
        }

        /* Lo zero senza segno: un arrotondamento per difetto da -0. */
        string Quota(double indice) => (indice == 0.0 ? 0.0 : indice * passo).ToString(formato, CultureInfo.InvariantCulture);
    }

    /// <summary>Un numero della griglia o di un punto, alto uguale sullo schermo anche quando ci si avvicina.</summary>
    private void Numero(Graphics grafica, string testo, PointF dove, Color? colore = null)
    {
        grafica.SaveTransform();
        grafica.TranslateTransform(dove.X, dove.Y);
        grafica.ScaleTransform(Schermo, Schermo);
        grafica.DrawText(Carattere, colore ?? Asse, 0, 0, testo);
        grafica.RestoreTransform();
    }

    /// <summary>Vista laterale o pianta: i due bordi, una linea per sezione e i punti da trascinare.</summary>
    private void DisegnaLunga(Graphics grafica, Vista vista, FusolieraDisegnata fusoliera, int scelta)
    {
        bool laterale = vista.Tipo == TipoVista.Laterale;
        double Sopra(SezioneDisegnata sezione) => laterale ? sezione[PuntoSezione.Cima].Y : sezione[PuntoSezione.Fianco].X;
        double Sotto(SezioneDisegnata sezione) => laterale ? sezione[PuntoSezione.Fondo].Y : -sezione[PuntoSezione.Fianco].X;
        PointF[] sopra = [.. fusoliera.Linea(Sopra).Select(punto => vista.SulCanvas(punto.X, punto.Y))], sotto = [.. fusoliera.Linea(Sotto).Select(punto => vista.SulCanvas(punto.X, punto.Y))];
        using Pen bordo = new(Contorno, 1.6f * Schermo), linea = new(Vicina, Schermo), forte = new(Scelta, 2 * Schermo);
        grafica.FillPolygon(new Color(Contorno, 0.08f), [.. sopra, .. sotto.Reverse()]);
        for (int i = 0; i < fusoliera.Sezioni.Count; i++)
            grafica.DrawLine(i == scelta ? forte : linea, vista.SulCanvas(fusoliera.Sezioni[i].Stazione, Sopra(fusoliera.Sezioni[i])), vista.SulCanvas(fusoliera.Sezioni[i].Stazione, Sotto(fusoliera.Sezioni[i])));
        grafica.DrawLines(bordo, sopra);
        grafica.DrawLines(bordo, sotto);
        for (int i = 0; i < fusoliera.Sezioni.Count; i++)
            DisegnaPunti(grafica, vista, fusoliera.Sezioni[i], i, i == scelta);
    }

    /// <summary>La sezione scelta con i suoi punti, sopra le altre in grigio.</summary>
    private void DisegnaSezione(Graphics grafica, Vista vista, FusolieraDisegnata fusoliera, int scelta)
    {
        using Pen altre = new(Vicina, Schermo), forte = new(Scelta, 2 * Schermo);
        PointF[] Curva(SezioneDisegnata sezione) => [.. sezione.Contorno().Punti.Select(punto => vista.SulCanvas(punto.X, punto.Y))];
        for (int i = 0; i < fusoliera.Sezioni.Count; i++)
            if (i != scelta)
                grafica.DrawPolygon(altre, Curva(fusoliera.Sezioni[i]));
        PointF[] curva = Curva(fusoliera.Sezioni[scelta]);
        grafica.FillPolygon(new Color(Scelta, 0.12f), curva);
        grafica.DrawPolygon(forte, curva);
        DisegnaPunti(grafica, vista, fusoliera.Sezioni[scelta], scelta, true);
    }

    /// <summary>I punti da trascinare; quello sotto il mouse e pieno e mostra le sue coordinate.</summary>
    private void DisegnaPunti(Graphics grafica, Vista vista, SezioneDisegnata sezione, int indice, bool scelta)
    {
        Presa? viva = _presa ?? _sotto;
        Color colore = scelta ? Scelta : Contorno;
        using Pen penna = new(colore, 1.4f * Schermo);
        foreach (var maniglia in Maniglie(vista.Tipo, sezione))
        {
            PointF centro = vista.SulCanvas(maniglia.U, maniglia.V);
            bool acceso = viva is { Punto: { } punto } && punto == maniglia.Punto && viva.Sezione == indice && viva.Vista.Tipo == vista.Tipo;
            RectangleF cerchio = RectangleF.FromCenter(centro, new SizeF(2, 2) * (RaggioPunto * (scelta ? 1f : 0.7f) * Schermo));
            grafica.FillEllipse(acceso ? colore : Colors.White, cerchio);
            grafica.DrawEllipse(penna, cerchio);
            if (acceso && maniglia.U >= 0.0 && (vista.Tipo != TipoVista.Pianta || maniglia.V > 0.0))
                Numero(grafica, string.Format(CultureInfo.InvariantCulture, vista.Tipo switch { TipoVista.Laterale => "z {1:0.000}", TipoVista.Pianta => "x {0:0.000}", _ => "x {0:0.000}  z {1:0.000}" }, sezione[maniglia.Punto].X, sezione[maniglia.Punto].Y),
                    new PointF(centro.X + 8 * Schermo, centro.Y + (centro.Y - vista.Riquadro.Top < 20 * Schermo ? 6 : -16) * Schermo), Testo);
        }
    }

    /// <summary>La riga in alto: che cosa si puo fare, misure della sezione scelta, pulsanti.</summary>
    private void DisegnaFascia(Graphics grafica, FusolieraDisegnata fusoliera, int scelta)
    {
        RectangleF lunga = Riquadro(TipoVista.Laterale), vistaSezione = Riquadro(TipoVista.Sezione);
        SezioneFusoliera misure = fusoliera.Sezioni[scelta].Contorno();
        float y = lunga.Top - Fascia + (Fascia - CarattereForte.LineHeight) / 2;
        grafica.DrawText(Carattere, Testo, lunga.X, y, _componente.PassiCollegati ? "Drag the points. Positions come from Spacing. Double click = type the values" : "Drag the points or a section line. Double click = type the values");
        grafica.DrawText(CarattereForte, Scelta, vistaSezione.X, y,
            string.Format(CultureInfo.InvariantCulture, "Section {0} of {1}   y {2:0.000} m   W {3:0.000}   H {4:0.000}", scelta + 1, fusoliera.Sezioni.Count, misure.Stazione, misure.Larghezza, misure.Altezza));

        (RectangleF togli, RectangleF aggiungi) = Pulsanti();
        foreach ((RectangleF pulsante, bool piu, bool attivo) in new[] { (togli, false, fusoliera.Sezioni.Count > FusolieraDisegnata.SezioniMinime), (aggiungi, true, fusoliera.Sezioni.Count < FusolieraDisegnata.SezioniMassime) })
        {
            using Pen penna = new(attivo ? Testo : Vicina, 2);
            grafica.FillRectangle(Sfondo, pulsante);
            grafica.DrawRectangle(new Pen(Asse, 1), pulsante);
            grafica.DrawLine(penna, pulsante.Left + 5, pulsante.Center.Y, pulsante.Right - 5, pulsante.Center.Y);
            if (piu) grafica.DrawLine(penna, pulsante.Center.X, pulsante.Top + 5, pulsante.Center.X, pulsante.Bottom - 5);
        }
    }

    #endregion
}
