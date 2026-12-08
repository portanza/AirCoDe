using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Unita;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna vento: X lungo la velocita rispetto all'aria.
/// </summary>
/// <remarks>
/// Ingressi allineati a VSPAERO (stessi nomi del file .vspaero): AoA e Beta in gradi, Vinf in m/s,
/// Rho in kg/m^3. AoA e Beta portano la terna corpo nella terna vento; con angoli nulli coincide
/// con la terna corpo. Disegna anche la freccia del vento relativo (che arriva lungo -X vento)
/// e restituisce il vettore velocita, la pressione dinamica e il Mach.
/// Colore blu, lunghezza 0.65 x scala; vento relativo azzurro.
/// </remarks>
[IoId("80b0e3d4-6d2b-499f-9d75-9b32e35c1cee")]
public sealed class WindFrame_Component : ComponenteTerna
{
    public WindFrame_Component()
        : base("Wind Frame", "Wind frame: X along the airspeed, from angle of attack and sideslip.\n(Terna vento: X lungo la velocita, da incidenza e derapata.)") { }

    public WindFrame_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-vento.png";

    /// <inheritdoc />
    protected override double FrazioneScala => 0.65;

    /// <inheritdoc />
    /// <remarks>Blu, come l'aria.</remarks>
    protected override Eto.Drawing.Color Colore => Eto.Drawing.Colors.Blue;

    /// <summary>Colore della freccia del vento relativo: azzurro, distinto dal blu degli assi.</summary>
    private static readonly Eto.Drawing.Color ColoreVento = Eto.Drawing.Color.FromArgb(0, 180, 230);

    /// <inheritdoc />
    protected override void AggiungiAngoli(InputAdder inputs)
    {
        /* 3 */ inputs.AddAngle("AoA", "AoA",
            "Angle of attack, as AoA in VSPAERO; positive with the relative wind from below the nose.\n(Incidenza, come AoA in VSPAERO; positiva con il vento relativo da sotto il muso.)").Set(Angle.Zero);
        /* 4 */ inputs.AddAngle("Beta", "Beta",
            "Sideslip angle, as Beta in VSPAERO; positive with the relative wind from the right.\n(Derapata, come Beta in VSPAERO; positiva con il vento relativo da destra.)").Set(Angle.Zero);
        /* 5 */ inputs.AddNumber("Vinf", "Vinf",
            "Freestream speed in m/s, as Vinf in VSPAERO. Optional: without it no velocity, q or Mach.\n(Velocita della corrente in m/s, come Vinf in VSPAERO. Facoltativo: senza, niente velocita, q e Mach.)",
            Access.Item, Requirement.MayBeMissing);
        /* 6 */ inputs.AddNumber("Rho", "Rho",
            "Air density in kg/m3, as Rho in VSPAERO; if empty, 1.225 (ISA sea level).\n(Densita dell'aria in kg/m3, come Rho in VSPAERO; se vuoto, 1.225, ISA al livello del mare.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AggiungiUscite(OutputAdder outputs)
    {
        /* 4 */ outputs.AddCurve("Relative Wind", "Wind", "Relative wind arrow shaft, coming from ahead along -X Wind.\n(Fusto della freccia del vento relativo, che arriva da davanti lungo -X vento.)");
        /* 5 */ outputs.AddMesh("Relative Wind Head", "WTip", "Relative wind arrow head (cone), pointing at the aircraft.\n(Punta della freccia del vento relativo, cono rivolto verso il velivolo.)");
        /* 6 */ outputs.AddDot("Relative Wind Label", "WLbl", "Label of the relative wind with Vinf.\n(Etichetta del vento relativo con Vinf.)");
        /* 7 */ outputs.AddVector("Velocity", "V", "Aircraft velocity vector in m/s along X Wind, in Rhino axes.\n(Vettore velocita del velivolo in m/s lungo X vento, negli assi di Rhino.)");
        /* 8 */ outputs.AddNumber("Dynamic Pressure", "q", "Dynamic pressure q = 1/2 Rho Vinf^2 in Pa.\n(Pressione dinamica q = 1/2 Rho Vinf^2 in Pa.)");
        /* 9 */ outputs.AddNumber("Mach", "Mach", "Mach number with the ISA sea-level speed of sound, as Mach in VSPAERO.\n(Numero di Mach con la velocita del suono ISA al livello del mare, come Mach in VSPAERO.)");
        /* 10 */ outputs.AddCurve("Angle Diagram", "Diag",
            "V and its body components u, w, v, with the arcs of AoA (in the symmetry plane) and Beta.\n(V e le sue componenti negli assi corpo u, w, v, con gli archi di incidenza, nel piano di simmetria, e di derapata.)", Access.Twig);
        /* 11 */ outputs.AddMesh("Angle Planes", "DPln",
            "Semi-transparent triangles: AoA plane (X Body, projection of V) and Beta plane (projection, V).\n(Triangoli semitrasparenti: piano dell'incidenza, X corpo e proiezione di V, e piano della derapata, proiezione e V.)", Access.Twig);
        /* 12 */ outputs.AddDot("Angle Labels", "DLbl", "Labels V, u, v, w, AoA and Beta.\n(Etichette V, u, v, w, incidenza e derapata.)", Access.Twig);
        /* 13 */ outputs.AddGeneric("Flight Condition", "FC",
            "AoA, Beta, Vinf, Rho (and Mach) in one item, for the analyses (VSPAERO Span Load); the frame Origin (CG) is the moment reference. Needs Vinf.\n(Incidenza, derapata, Vinf, Rho e Mach in un solo dato, per le analisi; l'origine della terna, il baricentro, e il polo dei momenti. Serve Vinf.)");
    }

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso)
    {
        accesso.GetItem(PrimoIngressoAngoli, out Angle incidenza);
        accesso.GetItem(PrimoIngressoAngoli + 1, out Angle derapata);
        return TerneVelivolo.Vento(incidenza.Radians, derapata.Radians);
    }

    /// <inheritdoc />
    /// <remarks>
    /// La freccia si disegna sempre (da la direzione del vento); velocita, q e Mach solo con Vinf.
    /// </remarks>
    protected override void CompletaUscite(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna,
        Point3d origine, double lunghezza, double lunghezzaPunta)
    {
        CorrenteAsintotica? corrente = LeggiCorrente(accesso, diagnostica);

        (Line fusto, Mesh punta, Point3d puntoEtichetta) = terna.FrecciaVentoRelativo(origine, lunghezza, lunghezzaPunta);
        string testo = corrente is null ? "Relative wind" : $"Relative wind Vinf = {corrente.Vinf:0.#} m/s";

        MetaData meta = MetaData.Empty.Add(StandardNames.Display.Colour, ColoreVento);
        accesso.SetItem(4, new LineCurve(fusto), meta);
        accesso.SetItem(5, punta, meta);
        accesso.SetItem(6, GeometriaTerne.Etichetta(testo, puntoEtichetta), meta);

        ScriviDiagramma(accesso, terna, origine, lunghezza);

        if (corrente is null) return;

        accesso.SetItem(7, terna.AsseX.AlVettore3d() * corrente.Vinf);
        accesso.SetItem(8, corrente.PressioneDinamica);
        accesso.SetItem(9, corrente.Mach);

        /* La condizione di volo raccoglie angoli, corrente e polo dei momenti: le analisi la
           leggono da qui. Il polo e l'origine della terna (di solito il baricentro), portata
           dalle unita del documento ai metri e dagli assi Rhino a quelli OpenVSP. */
        accesso.GetItem(PrimoIngressoAngoli, out Angle incidenza);
        accesso.GetItem(PrimoIngressoAngoli + 1, out Angle derapata);
        double unMetro = UnitaDocumento.UnMetro();
        Aeronautica.Geometria.Punto3D polo = TerneVelivolo.DaRhinoAVsp(
            new Aeronautica.Geometria.Punto3D(origine.X / unMetro, origine.Y / unMetro, origine.Z / unMetro));
        accesso.SetItem(13, new CondizioneVolo(incidenza.Degrees, derapata.Degrees, corrente, polo));
    }

    /// <summary>
    /// Disegno di incidenza e derapata rispetto alla terna corpo, come nelle figure dei testi.
    /// </summary>
    /// <remarks>
    /// V e lungo come gli assi vento. Segmenti e archi in nero, triangoli azzurri semitrasparenti.
    /// La terna corpo e quella orizzontale (datum parallelo a Y di Rhino), come per AoA e Beta.
    /// </remarks>
    private static void ScriviDiagramma(IDataAccess accesso, TernaRiferimento vento, Point3d origine, double lunghezza)
    {
        DiagrammaVento diagramma = GeometriaTerne.DiagrammaAngoliVento(TerneVelivolo.Corpo(), vento, origine, lunghezza);

        Curve[] curve = [.. diagramma.Segmenti.Select(segmento => (Curve)new LineCurve(segmento)), .. diagramma.Archi];
        MetaData metaLinee = MetaData.Empty.Add(StandardNames.Display.Colour, Eto.Drawing.Colors.Black);
        MetaData metaPiani = MetaData.Empty.Add(StandardNames.Display.Colour, Eto.Drawing.Color.FromArgb(70, 130, 220, 110));
        MetaData metaEtichette = MetaData.Empty.Add(StandardNames.Display.Colour, Eto.Drawing.Color.FromArgb(40, 40, 40));

        accesso.SetTwig(10, curve, DatiAggiuntivi.Ripeti(curve.Length, metaLinee), null);
        accesso.SetTwig(11, diagramma.Triangoli, DatiAggiuntivi.Ripeti(diagramma.Triangoli.Length, metaPiani), null);
        accesso.SetTwig(12, diagramma.Etichette, DatiAggiuntivi.Ripeti(diagramma.Etichette.Length, metaEtichette), null);
    }

    /// <summary>
    /// Legge Vinf e Rho: null se Vinf manca; Rho vuoto vale 1.225 kg/m3.
    /// </summary>
    private static CorrenteAsintotica? LeggiCorrente(IDataAccess accesso, IDiagnostica diagnostica)
    {
        if (!accesso.GetItem(PrimoIngressoAngoli + 2, out double vinf)) return null;
        if (vinf < 0.0)
        {
            diagnostica.Avviso("Vinf negativa", "Vinf e il modulo della velocita: deve essere positiva o nulla.");
            return null;
        }

        if (!accesso.GetItem(PrimoIngressoAngoli + 3, out double rho)) rho = CorrenteAsintotica.RhoLivelloMare;
        if (rho <= 0.0)
        {
            diagnostica.Avviso("Rho non valida", "La densita deve essere positiva: uso 1.225 kg/m3.");
            rho = CorrenteAsintotica.RhoLivelloMare;
        }

        return new CorrenteAsintotica(vinf, rho);
    }
}
