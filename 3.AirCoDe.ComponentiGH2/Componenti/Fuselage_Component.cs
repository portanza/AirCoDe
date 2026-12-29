using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// La fusoliera: sezioni trasversali ricavate da una superficie (tagli normali all'asse) o da curve di sezione.
/// </summary>
/// <remarks>
/// Input: nome; superficie gia convertita da Grasshopper (Brep, per esempio da una SubD) OPPURE
/// curve di sezione piane, chiuse, normali all'asse Y di Rhino; numero di stazioni (solo con la
/// superficie); punti per sezione; ruote fisse di Wheels, trovate senza filo: con la superficie le sezioni prendono anche i loro bozzi e la
/// resistenza della parte che resta nell'aria viaggia con la definizione.
/// Output: definizione della fusoliera (<see cref="DefinizioneFusoliera"/>, terna OpenVSP, metri) da
/// collegare a VSPAERO Polar; curve delle sezioni come le riceve OpenVSP; lunghezza, larghezza e
/// altezza massime, snellezza L/d (<see cref="CaratteristicheFusoliera"/>); diario.
/// Gli algoritmi stanno in <see cref="CostruttoreFusoliera"/> (tagli e campionamento) e nel dominio
/// (grandezze): qui c'e solo il cablaggio. Geometria in unita del documento, portata in metri.
/// </remarks>
[IoId("6a33c6da-700b-45bb-a25d-a2ecbb9d7bfa")]
public sealed class Fuselage_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Fuselage_Component()
        : base(
            "Fuselage",
            "The fuselage as OpenVSP cross sections, cut from a surface (normal to the Rhino Y axis) or given as section curves.\n(La fusoliera come sezioni trasversali OpenVSP, tagliate da una superficie normalmente all'asse Y di Rhino o date come curve di sezione.)",
            "Draw")
    {
        // Tagli e campionamento sono deterministici e non toccano stato condiviso.
        Threading = ThreadingState.MultiThreaded;
    }

    public Fuselage_Component(IReader lettore) : base(lettore)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "fusoliera.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Fusoliera, 0)];

    /// <summary>Ingresso delle ruote fisse.</summary>
    private const int IngressoRuote = 5;

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(IngressoRuote, Voci.RuoteEsposte)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name",
            "Name of the fuselage, as the OpenVSP Geom name; it must differ from the surface names.\n(Nome della fusoliera, come il nome del Geom OpenVSP; diverso da quelli delle superfici.)").Set("Fuselage");
        /* 1 */ inputs.AddSurface("Body", "Body",
            "Fuselage surface as a Brep, closed or open (convert a SubD with Grasshopper first). Its length runs along the Rhino Y axis, nose at minimum Y. Use Body or Sections, not both.\n(Superficie della fusoliera come Brep, chiusa o aperta: una SubD va prima convertita con Grasshopper. La lunghezza va lungo l'asse Y di Rhino, naso a Y minima. Body oppure Sections, non entrambi.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddCurve("Sections", "Sec",
            "Cross section curves: planar, closed, normal to the Rhino Y axis, at least three; nose at the first and tail at the last (flat ends). Use Body or Sections, not both.\n(Curve di sezione: piane, chiuse, normali all'asse Y di Rhino, almeno tre; naso alla prima e coda all'ultima, estremita piatte. Body oppure Sections, non entrambi.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 3 */ inputs.AddInteger("Stations", "N",
            "This number sets how many cross sections are taken from the fuselage given in Body, from nose to tail; a section is the outline seen when the fuselage is cut straight across. OpenVSP, the program used for the aerodynamic calculations, does not receive the surface drawn in Rhino: it rebuilds the fuselage from these sections, and the flight calculations use them too. With more sections the copy follows the real shape more closely, with too few the details between one section and the next are lost. The sections are closer together near the nose and the tail, where the shape changes quickly, and some more are added by themselves around the fairings of the wheels. The starting value is 25 and the minimum is 3. The surface drawn in Rhino does not change, and when the fuselage comes from the curves given in Sections this number has no effect.\n(Questo numero dice quante sezioni si ricavano dalla fusoliera data in Body, dal naso alla coda; una sezione e il contorno che si vede tagliando la fusoliera di traverso. OpenVSP, il programma usato per i calcoli aerodinamici, non riceve la superficie disegnata in Rhino: ricostruisce la fusoliera da queste sezioni; le usano anche i calcoli del volo. Con piu sezioni la copia segue meglio la forma vera, con troppo poche si perdono i particolari fra una sezione e l'altra. Le sezioni sono piu vicine fra loro al naso e alla coda, dove la forma cambia in fretta. Attorno alle carenature delle ruote se ne aggiungono altre da sole. Il valore di partenza e 25, il minimo 3. La superficie disegnata in Rhino non cambia. Quando la fusoliera viene dalle curve date in Sections questo numero non conta.)").Set(CostruttoreFusoliera.StazioniPredefinite);
        /* 4 */ inputs.AddInteger("Points per Section", "M",
            "This number sets with how many points the outline of each cross section of the fuselage is described for OpenVSP, the program used for the aerodynamic calculations. The points are all at the same distance from one another along the outline. With more points the outline is closer to the real one, with few the curves are lost: the output Sections shows it, because it joins the points with straight lines. The starting value is 40 and the minimum is 8, and it holds both when the fuselage comes from Body and when it comes from Sections. The surface drawn in Rhino does not change.\n(Questo numero dice con quanti punti si descrive il contorno di ogni sezione della fusoliera per OpenVSP, il programma usato per i calcoli aerodinamici. I punti stanno tutti alla stessa distanza uno dall'altro lungo il contorno. Con piu punti il contorno e piu vicino a quello vero, con pochi si perdono le curve: lo fa vedere l'uscita Sections, che unisce i punti con tratti dritti. Il valore di partenza e 40, il minimo 8. Vale sia quando la fusoliera viene da Body sia quando viene da Sections. La superficie disegnata in Rhino non cambia.)").Set(CostruttoreFusoliera.PuntiPredefiniti);
        /* 5 */ inputs.AddGeneric("Exposed Wheels", "Exp",
            "Optional: fixed wheels from Wheels, found without a wire. The bumps of the wheels enter the sections cut from Body, with stations closer together there, and the part of each wheel in the air adds its drag in VSPAERO Polar.\n(Facoltativo: ruote fisse di Wheels, trovate senza filo. I bozzi delle ruote entrano nelle sezioni tagliate da Body, con stazioni piu fitte in quel tratto; la parte di ogni ruota che resta nell'aria aggiunge la sua resistenza in VSPAERO Polar.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Fuselage", "Fus",
            "Fuselage definition (OpenVSP axes, metres) for VSPAERO Polar: its parasite drag is added to the Aero Table.\n(Definizione della fusoliera, terna OpenVSP, metri, per VSPAERO Polar: la sua resistenza parassita si aggiunge alla Aero Table.)");
        /* 1 */ outputs.AddCurve("Sections", "Sec",
            "Section polylines as OpenVSP receives them (sampled points), nose to tail; the pointed ends are not drawn.\n(Polilinee delle sezioni come le riceve OpenVSP, punti campionati, dal naso alla coda; le punte non si disegnano.)", Access.Twig);
        /* 2 */ outputs.AddNumber("Length", "L", "Length along the axis in metres.\n(Lunghezza lungo l'asse, in metri.)");
        /* 3 */ outputs.AddNumber("Max Width", "W", "Maximum section width in metres.\n(Larghezza massima delle sezioni, in metri.)");
        /* 4 */ outputs.AddNumber("Max Height", "H", "Maximum section height in metres.\n(Altezza massima delle sezioni, in metri.)");
        /* 5 */ outputs.AddNumber("Fineness Ratio", "L/d",
            "Fineness ratio L / d, d = sqrt(4 A_max / pi) equivalent diameter of the largest section (Raymer 12.5).\n(Snellezza L / d, con d = sqrt(4 A_max / pi) diametro equivalente della sezione piu grande.)");
        /* 6 */ outputs.AddText("Log", "Log",
            "Source, frontal area, estimated wetted area, one line per section.\n(Origine, area frontale, superficie bagnata stimata, una riga per sezione.)", Access.Twig);
    }

    #endregion

    #region Fusoliera: dalla superficie o dalle curve alle sezioni

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura del nome e della superficie, o delle curve di sezione

        if (!accesso.GetItem(0, out string nome) || string.IsNullOrWhiteSpace(nome))
        {
            diagnostica.Errore("Name", "Serve il nome della fusoliera.");
            return;
        }
        nome = nome.Trim();

        object? datoCorpo = accesso.GetIPear(1, out IPear letturaCorpo) ? letturaCorpo?.Item : null;
        bool conCorpo = datoCorpo is not null;
        Curve[] curve = accesso.GetIPears(2, out IPear[] lettureCurve) && lettureCurve is not null
            ? [.. lettureCurve.Select(dato => ComeCurva(dato?.Item)).Where(curva => curva is not null).Select(curva => curva!)]
            : [];
        int scartate = lettureCurve is null ? 0 : lettureCurve.Count(dato => dato?.Item is not null) - curve.Length;
        accesso.GetItem(3, out int stazioni);
        accesso.GetItem(4, out int puntiSezione);
        if (!LeggiFacoltativo(accesso, IngressoRuote, "Exposed Wheels", "Exposed Wheels del componente Wheels", diagnostica, out RuoteEsposte? ruote)) return;

        if (conCorpo && curve.Length > 0)
        {
            diagnostica.Errore("Body / Sections", "Collega Body oppure Sections, non entrambi.");
            return;
        }
        if (!conCorpo && curve.Length == 0)
        {
            diagnostica.Errore("Body / Sections", scartate > 0
                ? "Gli elementi di Sections non sono curve."
                : "Collega la superficie della fusoliera (Body) o le curve di sezione (Sections).");
            return;
        }
        if (scartate > 0)
            diagnostica.Avviso("Sections", $"{scartate} elementi di Sections non sono curve e sono stati ignorati.");

        #endregion

        #region Definizione in metri

        accesso.GetTolerance(out double tolleranzaDocumento, out _);
        double tolleranza = tolleranzaDocumento / UnitaDocumento.UnMetro();
        Transform inMetri = UnitaDocumento.AMetri();

        DefinizioneFusoliera? fusoliera;
        string origine;
        if (conCorpo)
        {
            Brep? corpo = SuperficiInIngresso.ComeBrep(datoCorpo);
            if (corpo is null)
            {
                diagnostica.Errore("Body", "Body non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
                return;
            }
            corpo.Transform(inMetri);
            SoloSueRuote(corpo.GetBoundingBox(true), 1e-3);
            fusoliera = CostruttoreFusoliera.DaCorpo(nome, ruote?.Corpo ?? corpo, stazioni, puntiSezione, tolleranza, diagnostica, ruote?.Bozzi);
            origine = $"From Body: {Math.Max(3, stazioni)} stations (cosine spacing){(ruote is null ? "" : $", closer together on {ruote.Bozzi.Count} wheel bump(s)")}, {Math.Max(8, puntiSezione)} points per section.";
        }
        else
        {
            foreach (Curve curva in curve)
                curva.Transform(inMetri);
            /* Le sezioni possono cominciare poco dopo il naso e finire poco prima della coda. */
            BoundingBox riquadro = curve.Aggregate(BoundingBox.Empty, (insieme, curva) => BoundingBox.Union(insieme, curva.GetBoundingBox(true)));
            SoloSueRuote(riquadro, 0.02 * (riquadro.Max.Y - riquadro.Min.Y));
            fusoliera = CostruttoreFusoliera.DaSezioni(nome, curve, puntiSezione, tolleranza, diagnostica);
            origine = $"From Sections: {curve.Length} curves, {Math.Max(8, puntiSezione)} points per section.";
        }

        void SoloSueRuote(BoundingBox misure, double scarto)
        {
            if (ruote is null || StesseMisure(misure, ruote.Corpo.GetBoundingBox(true), scarto)) return;
            diagnostica.Avviso("Exposed Wheels", "Le ruote stanno su una fusoliera con altre misure: qui non si contano, ne i bozzi ne la resistenza. Wheels e Fuselage vogliono la stessa fusoliera.");
            ruote = null;
        }

        if (fusoliera is null)
            return;
        /* Una ruota tutta dentro la carenatura non da resistenza. */
        fusoliera = fusoliera with { Ruote = [.. (ruote?.Ruote ?? []).Where(ruota => ruota.AreaResistenza > 0.0)] };

        #endregion

        #region Sezioni disegnate, ingombri e diario in uscita

        CaratteristicheFusoliera caratteristiche = CaratteristicheFusoliera.Calcola(fusoliera);

        /* Curve nelle unita del documento, ciascuna con la sua stazione e le sue misure. */
        Transform inDocumento = UnitaDocumento.DaMetri();
        Curve[] disegno = [.. CostruttoreFusoliera.CurveSezioni(fusoliera)];
        foreach (Curve curva in disegno)
            curva.Transform(inDocumento);
        MetaData[] datiPerSezione = [.. fusoliera.Sezioni.Where(sezione => !sezione.Degenere).Select(sezione => DatiAggiuntivi.Da(
            ("stazione", sezione.Stazione),
            ("larghezza", sezione.Larghezza),
            ("altezza", sezione.Altezza),
            ("area", sezione.Area)))];

        List<string> diario = [origine, fusoliera.ToString(), caratteristiche.ToString(), "Sections (x from the nose, width x height, area):"];
        diario.AddRange(fusoliera.Sezioni.Select(sezione => sezione.Degenere
            ? $"  x {sezione.Stazione,7:0.000} m  point (z {sezione.Centro.Y:0.###} m from the axis)"
            : $"  x {sezione.Stazione,7:0.000} m  {sezione.Larghezza:0.000} x {sezione.Altezza:0.000} m  {sezione.Area:0.0000} m2"));

        diario.AddRange(fusoliera.Ruote.Select(ruota => ruota.ToString()));

        accesso.SetItem(0, fusoliera);
        accesso.SetTwig(1, disegno, datiPerSezione, null);
        accesso.SetItem(2, caratteristiche.Lunghezza);
        accesso.SetItem(3, caratteristiche.LarghezzaMassima);
        accesso.SetItem(4, caratteristiche.AltezzaMassima);
        accesso.SetItem(5, caratteristiche.Snellezza);
        accesso.SetTwig(6, [.. diario], null, null);

        #endregion
    }

    #endregion

    #region Confronto fra la fusoliera in ingresso e quella delle ruote

    /// <summary>Vero se due corpi sono la stessa fusoliera, a meno di bozzi e vani: stesso naso, coda, larghezza e dorso, entro lo scarto [m].</summary>
    private static bool StesseMisure(BoundingBox suo, BoundingBox altro, double scarto)
        => new[] { suo.Min.Y - altro.Min.Y, suo.Max.Y - altro.Max.Y, suo.Min.X - altro.Min.X, suo.Max.X - altro.Max.X, suo.Max.Z - altro.Max.Z }.All(differenza => Math.Abs(differenza) < scarto);

    #endregion

    #region Curve di sezione dai dati in ingresso

    /// <summary>Copia del dato in ingresso come curva (anche da polilinea, cerchio, ellisse); null se non e una curva.</summary>
    private static Curve? ComeCurva(object? dato) => dato switch
    {
        Curve curva => curva.DuplicateCurve(),
        Polyline polilinea => new PolylineCurve(polilinea),
        Circle cerchio => new ArcCurve(cerchio),
        Ellipse ellisse => ellisse.ToNurbsCurve(),
        Rectangle3d rettangolo => rettangolo.ToNurbsCurve(),
        _ => null,
    };

    #endregion
}
