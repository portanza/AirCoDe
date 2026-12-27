using AirCoDe.Aeronautica.Diagrammi;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Doc;
using Grasshopper2.Extensions;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Special;
using Rhino.Display;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Disegna nel viewport le etichette di tutti i componenti AirCoDe, al posto di Grasshopper.
/// </summary>
/// <remarks>
/// Grasshopper disegna ogni etichetta sul suo punto: allontanando la vista si ammucchiano e coprono il velivolo. Qui i componenti, uno dopo
/// l'altro, consegnano le loro etichette mentre Rhino disegna gli oggetti; alla fine del fotogramma si conoscono tutte, si trova un posto a
/// ognuna (<see cref="DisposizioneEtichette"/>) e si disegnano sopra il modello. Quelle spostate hanno un filo, del colore dell'elemento, che porta al loro punto, segnato da un quadratino.
/// Un interruttore (Boolean Toggle) che si chiama <see cref="InterruttoriCanvas.Etichette"/>, in qualunque punto del canvas e senza fili, le nasconde tutte;
/// quelli di <see cref="InterruttoriCanvas.EtichettePerTipo"/> nascondono solo le forze, solo le velocita e cosi via.
/// Uno slider che si chiama <see cref="NomeAltezza"/>, anche lui senza fili, da l'altezza del testo a tutte.
/// La vista non si tocca, e i TextDot in uscita dai componenti restano dove sono: cambia solo il disegno.
/// </remarks>
internal static class DisegnoEtichette
{
    #region Costanti del disegno

    /// <summary>Nome dello slider con l'altezza del testo, in punti sullo schermo, e limiti entro cui si tiene.</summary>
    internal const string NomeAltezza = "Label Size";
    private const double AltezzaMinima = 4.0, AltezzaMassima = 200.0;

    /// <summary>Riempimento delle etichette senza un colore loro.</summary>
    private static readonly System.Drawing.Color Riempimento = System.Drawing.Color.FromArgb(76, 84, 94);

    /// <summary>Spostamento, in pixel, sotto cui il filo fino al punto non serve.</summary>
    private const double SpostamentoSenzaFilo = 6.0;

    /// <summary>Lato del quadratino sul punto di un'etichetta spostata [pixel].</summary>
    private const int LatoSegno = 5;

    /// <summary>Etichetta da disegnare: testo, altezza, punto nello spazio, colore, se deve restare accanto al punto e di che tipo e.</summary>
    internal readonly record struct Voce(string Testo, int Altezza, Point3d Punto, System.Drawing.Color Sfondo, bool Accanto = false, TipoEtichetta Tipo = TipoEtichetta.Altro);

    #endregion

    #region Interruttore delle etichette

    /// <summary>false se nel documento c'e un interruttore con il nome giusto, spento.</summary>
    internal static bool Visibili(Document? documento)
        => InterruttoriCanvas.Stato(documento, InterruttoriCanvas.Etichette) ?? true;

    #endregion

    #region Altezza del testo scelta sul canvas

    /// <summary>Quanto ingrandire le etichette: altezza dello slider diviso quella di partenza; 1 senza lo slider.</summary>
    internal static double Ingrandimento(Document? documento)
        => documento is not null && ScritturaSlider.ConNome(documento, NomeAltezza).FirstOrDefault() is { } slider
            ? Math.Clamp((double)slider.InternalSlider.Limits.Value, AltezzaMinima, AltezzaMassima) / Etichette.Altezza : 1.0;

    #endregion

    #region Raccolta durante il fotogramma

    /// <summary>Etichette consegnate nel fotogramma in corso, per componente e uscita, nell'ordine in cui arrivano.</summary>
    private static readonly Dictionary<(Guid Componente, int Uscita), Voce[]> Consegnate = [];

    /// <summary>Vista del fotogramma in corso.</summary>
    private static Guid _vista;

    /// <summary>true quando la classe segue gia il disegno di Rhino.</summary>
    private static bool _inAscolto;

    /// <summary>Consegna le etichette di un'uscita: si disegnano alla fine del fotogramma. Va chiamato mentre Rhino disegna gli oggetti.</summary>
    internal static void Consegna(DisplayPipeline disegno, Guid componente, int uscita, IParameter parametro, System.Drawing.Color? selezionato, double ingrandimento = 1.0, bool accanto = false,
        TipoEtichetta tipo = TipoEtichetta.Altro, IReadOnlySet<TipoEtichetta>? spenti = null)
    {
        if (!_inAscolto)
        {
            DisplayPipeline.DrawForeground += FineFotogramma;
            _inAscolto = true;
        }
        if (_vista != disegno.Viewport.Id)
            Consegnate.Clear();
        _vista = disegno.Viewport.Id;
        Consegnate[(componente, uscita)] = [.. Leggi(parametro, selezionato, tipo).Where(voce => spenti is null || !spenti.Contains(voce.Tipo)).Select(voce => voce with { Altezza = Math.Max(1, (int)Math.Round(ingrandimento * voce.Altezza)), Accanto = accanto })];
    }

    /// <summary>Le etichette che un'uscita contiene adesso; vuoto se non e ancora calcolata.</summary>
    internal static Voce[] Leggi(IParameter parametro, System.Drawing.Color? selezionato, TipoEtichetta tipo = TipoEtichetta.Altro)
    {
        if (parametro.State.Data?.Tree() is not { } albero)
            return [];
        List<Voce> voci = [];
        foreach (IPear dato in albero.AllPears)
        {
            if (dato?.Item is not TextDot punto || string.IsNullOrWhiteSpace(punto.Text))
                continue;
            System.Drawing.Color sfondo = selezionato ?? (dato.Meta is { } metadati && metadati.Get(StandardNames.Display.Colour, out Eto.Drawing.Color colore) ? colore.ToGdi() : Riempimento);
            voci.Add(new Voce(punto.Text, punto.FontHeight, punto.Point, sfondo, Tipo: dato.Meta?.Tipo() ?? tipo));
        }
        return [.. voci];
    }

    /// <summary>Fine del fotogramma: tutti i componenti hanno consegnato, si dispone e si disegna.</summary>
    private static void FineFotogramma(object? mittente, DrawEventArgs evento)
    {
        if (Consegnate.Count == 0 || evento.Viewport.Id != _vista)
            return;
        Voce[] voci = [.. Consegnate.Values.SelectMany(voci => voci)];
        Consegnate.Clear();
        try
        {
            Disegna(evento.Display, voci);
        }
        catch (Exception eccezione)
        {
            // Un errore qui si ripeterebbe a ogni fotogramma: si dice una volta e fino al prossimo avvio le etichette non si disegnano.
            DisplayPipeline.DrawForeground -= FineFotogramma;
            Rhino.RhinoApp.WriteLine($"AirCoDe: etichette spente fino al riavvio di Rhino ({eccezione.Message}).");
        }
    }

    #endregion

    #region Disposizione e disegno sullo schermo

    /// <summary>Dispone le etichette sullo schermo e le disegna, prima i fili e poi i testi.</summary>
    internal static void Disegna(DisplayPipeline disegno, IReadOnlyList<Voce> voci)
    {
        RhinoViewport vista = disegno.Viewport;
        vista.GetCameraFrame(out Plane camera);
        List<Voce> davanti = [];
        List<EtichettaSchermo> riquadri = [];
        foreach (Voce voce in voci)
        {
            // Dietro l'osservatore la proiezione darebbe un punto senza senso.
            if (!vista.IsVisible(voce.Punto))
                continue;
            Point2d punto = vista.WorldToClient(voce.Punto);
            (double larghezza, double altezza) = Dimensioni(disegno, voce);
            davanti.Add(voce);
            riquadri.Add(new EtichettaSchermo(punto.X, punto.Y, larghezza, altezza, voce.Accanto));
        }

        (double X, double Y)[] centri = DisposizioneEtichette.Calcola(riquadri, vista.Size.Width, vista.Size.Height);
        for (int i = 0; i < centri.Length; i++)
            if (Math.Abs(centri[i].X - riquadri[i].X) + Math.Abs(centri[i].Y - riquadri[i].Y) > SpostamentoSenzaFilo)
            {
                System.Drawing.Color filo = System.Drawing.Color.FromArgb(200, davanti[i].Sfondo);
                disegno.Draw2dLine(new System.Drawing.PointF((float)riquadri[i].X, (float)riquadri[i].Y), new System.Drawing.PointF((float)centri[i].X, (float)centri[i].Y), filo, 1.0f);
                disegno.Draw2dRectangle(new System.Drawing.Rectangle((int)riquadri[i].X - LatoSegno / 2, (int)riquadri[i].Y - LatoSegno / 2, LatoSegno, LatoSegno), davanti[i].Sfondo, 1, davanti[i].Sfondo);
            }
        for (int i = 0; i < centri.Length; i++)
            DisegnaTesto(disegno, camera, davanti[i], centri[i]);
    }

    /// <summary>Larghezza e altezza del riquadro [pixel], margini compresi.</summary>
    private static (double Larghezza, double Altezza) Dimensioni(DisplayPipeline disegno, Voce voce)
    {
        string[] righe = voce.Testo.Split('\n');
        int altezza = AltezzaPixel(disegno, voce);
        double larghezza = righe.Max(riga => (double)disegno.Measure2dText(riga, Point2d.Origin, false, 0.0, altezza, Carattere).Width);
        return (larghezza + altezza, righe.Length * 1.35 * altezza + 0.35 * altezza);
    }

    private const string Carattere = "Arial";

    private static int AltezzaPixel(DisplayPipeline disegno, Voce voce) => Math.Max(1, (int)Math.Round(voce.Altezza * disegno.DpiScale));

    /// <summary>Disegna il TextDot in modo che sullo schermo cada nel centro indicato, alla profondita del suo punto.</summary>
    private static void DisegnaTesto(DisplayPipeline disegno, Plane camera, Voce voce, (double X, double Y) centro)
    {
        Line raggio = disegno.Viewport.ClientToWorld(new Point2d(centro.X, centro.Y));
        Plane fronte = new(voce.Punto, camera.XAxis, camera.YAxis);
        if (!Rhino.Geometry.Intersect.Intersection.LinePlane(raggio, fronte, out double t))
            return;
        System.Drawing.Color testo = voce.Sfondo.R * 0.299 + voce.Sfondo.G * 0.587 + voce.Sfondo.B * 0.114 > 160.0 ? System.Drawing.Color.Black : System.Drawing.Color.White;
        using TextDot punto = new(voce.Testo, raggio.PointAt(t)) { FontHeight = voce.Altezza, FontFace = Carattere };
        disegno.DrawDot(punto, voce.Sfondo, testo, voce.Sfondo);
    }

    #endregion
}
