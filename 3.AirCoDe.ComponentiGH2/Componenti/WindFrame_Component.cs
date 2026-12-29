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
/// Rho in kg/m^3; in coda la quota Altitude [m], facoltativa. AoA e Beta portano la terna corpo
/// nella terna vento; con angoli nulli coincide con la terna corpo. Disegna anche la freccia del
/// vento relativo (che arriva lungo -X vento) e restituisce il vettore velocita, la pressione
/// dinamica e il Mach.
/// Quota: se data, Rho, velocita del suono e viscosita vengono dall'ISA (<see cref="AtmosferaIsa"/>)
/// e la corrente li porta a VSPAERO (Mach e ReCref della quota). Se e data anche Rho, vince Rho
/// (con un avviso), mentre velocita del suono e viscosita restano quelle della quota. Senza quota,
/// Mach e Reynolds usano il livello del mare, come prima.
/// Colore blu, lunghezza 0.65 x scala; vento relativo azzurro.
/// </remarks>
[IoId("80b0e3d4-6d2b-499f-9d75-9b32e35c1cee")]
public sealed class WindFrame_Component : ComponenteTerna
{
    #region Identita del componente

    public WindFrame_Component()
        : base("Wind Frame", "This is where the flight is described: angle of attack, sideslip, speed, and altitude or air density. The analyses, such as VSPAERO Span Load, VSPAERO Polar, Glide Trim and Diagrams, read these data from its output Flight Condition without a wire, so they are written only once; with more than one Wind Frame the wire is needed. The speed, in Vinf, is always needed: without it there is no Flight Condition and VSPAERO does not start. The point given in Origin must be the centre of gravity, because moments and stability are computed about it. The component also draws the arrow of the air that comes towards the aircraft: in the drawing the aircraft stays still and it is the air that changes direction.\n(Qui si descrive il volo: incidenza, derapata e velocita, con la quota o la densita dell'aria. Le analisi, come VSPAERO Span Load, VSPAERO Polar, Glide Trim e Diagrams, leggono questi dati senza filo dalla sua uscita Flight Condition, cosi si scrivono una volta sola; con piu di un Wind Frame serve il filo. La velocita, in Vinf, serve sempre: senza, non c'e Flight Condition e VSPAERO non parte. Il punto dato in Origin deve essere il baricentro, perche i momenti e la stabilita si calcolano attorno a quel punto. Il componente disegna anche la freccia dell'aria che arriva sul velivolo: nel disegno il velivolo resta fermo e cambia la direzione dell'aria.)") { }

    public WindFrame_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-vento.png";

    /// <inheritdoc />
    internal override IReadOnlyList<int> UsciteEtichette => [3, 6, 12];

    /// <inheritdoc />
    internal override TipoEtichetta TipoEtichette(int uscita) => uscita == 6 ? TipoEtichetta.Velocita : TipoEtichetta.Assi;

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.CondizioneVolo, 13)];

    #endregion

    #region Scala e colori della terna

    /// <inheritdoc />
    protected override double FrazioneScala => 0.65;

    /// <inheritdoc />
    /// <remarks>Blu, come l'aria.</remarks>
    protected override Eto.Drawing.Color Colore => Tavolozza.Aria.InEto();

    /// <summary>Colore della freccia del vento relativo: azzurro, distinto dal blu degli assi.</summary>
    private static readonly Eto.Drawing.Color ColoreVento = Tavolozza.VelocitaAria.InEto();

    #endregion

    #region Ingressi e uscite del componente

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
            "Air density in kg/m3, as Rho in VSPAERO; if empty, from Altitude (ISA) or 1.225 (ISA sea level). If given, it wins over Altitude.\n(Densita dell'aria in kg/m3, come Rho in VSPAERO; se vuoto, dalla quota Altitude, ISA, oppure 1.225, ISA al livello del mare. Se data, prevale sulla quota.)",
            Access.Item, Requirement.MayBeMissing);
        /* 7 */ inputs.AddNumber("Altitude", "h",
            "Optional ISA altitude in metres (0 - 11000): density, speed of sound and viscosity from the ISA, so Mach and Reynolds sent to VSPAERO are those of the altitude. Empty = sea level.\n(Quota ISA facoltativa in metri, 0 - 11000: densita, velocita del suono e viscosita dall'ISA, cosi Mach e Reynolds passati a VSPAERO sono quelli della quota. Vuoto = livello del mare.)",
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
        /* 9 */ outputs.AddNumber("Mach", "Mach", "Mach number with the ISA speed of sound at Altitude (sea level if empty), as Mach in VSPAERO.\n(Numero di Mach con la velocita del suono ISA alla quota Altitude, al livello del mare se vuota, come Mach in VSPAERO.)");
        /* 10 */ outputs.AddCurve("Angle Diagram", "Diag",
            "V and its body components u, w, v, with the arcs of AoA (in the symmetry plane) and Beta.\n(V e le sue componenti negli assi corpo u, w, v, con gli archi di incidenza (nel piano di simmetria) e di derapata.)", Access.Twig);
        /* 11 */ outputs.AddMesh("Angle Planes", "DPln",
            "Semi-transparent triangles: AoA plane (X Body, projection of V) and Beta plane (projection, V).\n(Triangoli semitrasparenti: piano dell'incidenza (X corpo e proiezione di V) e piano della derapata (proiezione e V).)", Access.Twig);
        /* 12 */ outputs.AddDot("Angle Labels", "DLbl", "Labels V, u, v, w, AoA and Beta.\n(Etichette V, u, v, w, incidenza e derapata.)", Access.Twig);
        /* 13 */ outputs.AddGeneric("Flight Condition", "FC",
            "AoA, Beta, Vinf, Rho, speed of sound and viscosity (Mach, Reynolds) in one item, for the analyses (VSPAERO Span Load, VSPAERO Polar); the frame Origin (CG) is the moment reference. Needs Vinf.\n(Incidenza, derapata, Vinf, Rho, velocita del suono e viscosita, cioe Mach e Reynolds, in un solo dato, per le analisi; l'origine della terna (il baricentro) e il polo dei momenti. Serve Vinf.)");
    }

    #endregion

    #region Terna vento e condizione di volo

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
        string testo = corrente is null ? "Relative wind" : FormattableString.Invariant($"Relative wind Vinf = {corrente.Vinf:0.#} m/s");

        MetaData metadati = MetaData.Empty.Add(StandardNames.Display.Colour, ColoreVento);
        accesso.SetItem(4, new LineCurve(fusto), metadati);
        accesso.SetItem(5, punta, metadati);
        TextDot etichetta = GeometriaTerne.Etichetta(testo, puntoEtichetta);
        etichetta.FontHeight = Etichette.Altezza;
        accesso.SetItem(6, etichetta, metadati.ConAltezza(Etichette.Altezza));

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

    #endregion

    #region Diagramma di incidenza e derapata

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
        MetaData metadatiLinee = MetaData.Empty.Add(StandardNames.Display.Colour, Eto.Drawing.Colors.Black);
        MetaData metadatiPiani = MetaData.Empty.Add(StandardNames.Display.Colour, Eto.Drawing.Color.FromArgb(70, 130, 220, 110));

        accesso.SetTwig(10, curve, DatiAggiuntivi.Ripeti(curve.Length, metadatiLinee), null);
        accesso.SetTwig(11, diagramma.Triangoli, DatiAggiuntivi.Ripeti(diagramma.Triangoli.Length, metadatiPiani), null);
        /* V e le sue componenti u, v, w sono velocita; quelle con il valore, alfa e beta, sono angoli. */
        Etichette.Scrivi(accesso, 12, diagramma.Etichette,
            [.. diagramma.Etichette.Select(etichetta => metadatiLinee.ConTipo(etichetta.Text.Contains('=') ? TipoEtichetta.Assi : TipoEtichetta.Velocita))]);
    }

    #endregion

    #region Lettura della corrente

    /// <summary>
    /// Legge Vinf, Rho e quota: null se Vinf manca.
    /// </summary>
    /// <remarks>
    /// Con la quota: corrente dell'ISA (<see cref="StatoAtmosfera.Corrente"/>: Rho, velocita del suono,
    /// viscosita della quota); se c'e anche Rho, vince Rho con un avviso. Senza quota: Rho data,
    /// oppure 1.225 kg/m3, con velocita del suono e viscosita del livello del mare.
    /// </remarks>
    private static CorrenteAsintotica? LeggiCorrente(IDataAccess accesso, IDiagnostica diagnostica)
    {
        if (!accesso.GetItem(PrimoIngressoAngoli + 2, out double vinf)) return null;
        if (vinf < 0.0)
        {
            diagnostica.Avviso("Vinf negativa", "Vinf e il modulo della velocita: deve essere positiva o nulla.");
            return null;
        }

        bool conRho = accesso.GetItem(PrimoIngressoAngoli + 3, out double rho);
        if (conRho && rho <= 0.0)
        {
            diagnostica.Avviso("Rho non valida", "La densita deve essere positiva: la ignoro.");
            conRho = false;
        }

        if (accesso.GetItem(PrimoIngressoAngoli + 4, out double quota))
        {
            StatoAtmosfera stato;
            try
            {
                stato = AtmosferaIsa.Da(quota);
            }
            catch (ArgumentOutOfRangeException eccezione)
            {
                diagnostica.Errore("Altitude", eccezione.Message);
                return null;
            }

            foreach (string problema in stato.Valida())
                diagnostica.Avviso("Altitude", problema);

            CorrenteAsintotica corrente = stato.Corrente(vinf);
            if (!conRho)
                return corrente;

            diagnostica.Avviso("Rho e Altitude",
                $"Date sia Rho sia la quota: vince Rho = {rho:0.#####} kg/m3 (l'ISA a {quota:0} m darebbe {stato.Densita:0.#####}); velocita del suono e viscosita restano quelle della quota.");
            return corrente with { Rho = rho };
        }

        return new CorrenteAsintotica(vinf, conRho ? rho : CorrenteAsintotica.RhoLivelloMare);
    }

    #endregion
}
