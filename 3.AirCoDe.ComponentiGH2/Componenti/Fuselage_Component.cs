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
/// superficie); punti per sezione.
/// Output: definizione della fusoliera (<see cref="DefinizioneFusoliera"/>, terna OpenVSP, metri) da
/// collegare a VSPAERO Polar; curve delle sezioni come le riceve OpenVSP; lunghezza, larghezza e
/// altezza massime, snellezza L/d (<see cref="CaratteristicheFusoliera"/>); diario.
/// Gli algoritmi stanno in <see cref="CostruttoreFusoliera"/> (tagli e campionamento) e nel dominio
/// (grandezze): qui c'e solo il cablaggio. Geometria in unita del documento, portata in metri.
/// </remarks>
[IoId("6a33c6da-700b-45bb-a25d-a2ecbb9d7bfa")]
public sealed class Fuselage_Component : ComponenteAirCoDe
{
    public Fuselage_Component()
        : base(
            "Fuselage",
            "The fuselage as OpenVSP cross sections, cut from a surface (normal to the Rhino Y axis) or given as section curves.\n(La fusoliera come sezioni trasversali OpenVSP, tagliate da una superficie normalmente all'asse Y di Rhino o date come curve di sezione.)",
            "Draw")
    {
        // Tagli e campionamento sono deterministici e non toccano stato condiviso.
        Threading = ThreadingState.MultiThreaded;
    }

    public Fuselage_Component(IReader reader) : base(reader)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "fusoliera.png";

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
            "Number of stations cut from Body, nose and tail included, denser near the ends (cosine spacing). At least 3.\n(Numero di stazioni tagliate da Body, naso e coda compresi, piu fitte agli estremi, spaziatura a coseno. Almeno 3.)").Set(CostruttoreFusoliera.StazioniPredefinite);
        /* 4 */ inputs.AddInteger("Points per Section", "M",
            "Points sampled on each section, equally spaced along the curve. At least 8.\n(Punti campionati su ogni sezione, a passo costante lungo la curva. Almeno 8.)").Set(CostruttoreFusoliera.PuntiPredefiniti);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Fuselage", "Fus",
            "Fuselage definition (OpenVSP axes, metres) for VSPAERO Polar: parasite drag and, optionally, the thick body in VSPAERO.\n(Definizione della fusoliera, terna OpenVSP, metri, per VSPAERO Polar: resistenza parassita e, a scelta, il corpo spesso in VSPAERO.)");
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

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        if (!accesso.GetItem(0, out string nome) || string.IsNullOrWhiteSpace(nome))
        {
            diagnostica.Errore("Name", "Serve il nome della fusoliera.");
            return;
        }
        nome = nome.Trim();

        object? datoCorpo = accesso.GetIPear(1, out IPear perCorpo) ? perCorpo?.Item : null;
        bool conCorpo = datoCorpo is not null;
        Curve[] curve = accesso.GetIPears(2, out IPear[] perCurve) && perCurve is not null
            ? [.. perCurve.Select(dato => ComeCurva(dato?.Item)).Where(curva => curva is not null).Select(curva => curva!)]
            : [];
        int scartate = perCurve is null ? 0 : perCurve.Count(dato => dato?.Item is not null) - curve.Length;
        accesso.GetItem(3, out int stazioni);
        accesso.GetItem(4, out int puntiSezione);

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
            Brep? corpo = ComeBrep(datoCorpo);
            if (corpo is null)
            {
                diagnostica.Errore("Body", "Body non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
                return;
            }
            corpo.Transform(inMetri);
            fusoliera = CostruttoreFusoliera.DaCorpo(nome, corpo, stazioni, puntiSezione, tolleranza, diagnostica);
            origine = $"From Body: {Math.Max(3, stazioni)} stations (cosine spacing), {Math.Max(8, puntiSezione)} points per section.";
        }
        else
        {
            foreach (Curve curva in curve)
                curva.Transform(inMetri);
            fusoliera = CostruttoreFusoliera.DaSezioni(nome, curve, puntiSezione, tolleranza, diagnostica);
            origine = $"From Sections: {curve.Length} curves, {Math.Max(8, puntiSezione)} points per section.";
        }

        if (fusoliera is null)
            return;

        #endregion

        #region Uscite

        CaratteristicheFusoliera caratteristiche = CaratteristicheFusoliera.Calcola(fusoliera);

        /* Curve nelle unita del documento, ciascuna con la sua stazione e le sue misure. */
        Transform inDocumento = UnitaDocumento.DaMetri();
        Curve[] disegno = [.. CostruttoreFusoliera.CurveSezioni(fusoliera)];
        foreach (Curve curva in disegno)
            curva.Transform(inDocumento);
        MetaData[] perSezione = [.. fusoliera.Sezioni.Where(sezione => !sezione.Degenere).Select(sezione => DatiAggiuntivi.Da(
            ("stazione", sezione.Stazione),
            ("larghezza", sezione.Larghezza),
            ("altezza", sezione.Altezza),
            ("area", sezione.Area)))];

        List<string> diario = [origine, fusoliera.ToString(), caratteristiche.ToString(), "Sections (x from the nose, width x height, area):"];
        diario.AddRange(fusoliera.Sezioni.Select(sezione => sezione.Degenere
            ? $"  x {sezione.Stazione,7:0.000} m  point (z {sezione.Centro.Y:0.###} m from the axis)"
            : $"  x {sezione.Stazione,7:0.000} m  {sezione.Larghezza:0.000} x {sezione.Altezza:0.000} m  {sezione.Area:0.0000} m2"));

        accesso.SetItem(0, fusoliera);
        accesso.SetTwig(1, disegno, perSezione, null);
        accesso.SetItem(2, caratteristiche.Lunghezza);
        accesso.SetItem(3, caratteristiche.LarghezzaMassima);
        accesso.SetItem(4, caratteristiche.AltezzaMassima);
        accesso.SetItem(5, caratteristiche.Snellezza);
        accesso.SetTwig(6, [.. diario], null, null);

        #endregion
    }

    #region Conversioni dei dati in ingresso

    /// <summary>
    /// Copia della superficie in ingresso come Brep; null se non e una superficie.
    /// </summary>
    /// <remarks>
    /// Input: dato del parametro Surface di GH2. Output: Brep (copia: la si porta in metri senza
    /// toccare l'originale), anche da una Surface o da una Extrusion, che sono gia superfici; null
    /// per tutto il resto (SubD e mesh si convertono con i componenti di GH2, per scelta dell'utente).
    /// </remarks>
    private static Brep? ComeBrep(object? dato) => dato switch
    {
        Brep brep => brep.DuplicateBrep(),
        Surface superficie => superficie.ToBrep(),
        _ => null,
    };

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
