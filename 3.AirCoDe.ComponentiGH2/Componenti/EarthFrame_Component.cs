using AirCoDe.Geometria;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna terra (NED: nord, est, basso) vista dal velivolo.
/// </summary>
/// <remarks>
/// Angoli canonici: gli angoli di Eulero dell'assetto, sequenza 3-2-1 (imbardata psi,
/// beccheggio theta, rollio phi), che portano la terra nella terna corpo. Con angoli nulli
/// la terra coincide con la terna corpo. Colore marrone, lunghezza 1 x scala.
/// Con Flight Condition disegna anche la traiettoria del baricentro (<see cref="Traiettoria"/>): e l'unica terna che ha
/// insieme l'assetto e la velocita e segue gli slider senza calcoli.
/// Disegna anche un pezzo di terreno con la pista, sul piano X Y della terra: mostra a colpo d'occhio quanto il velivolo e inclinato.
/// Qui si danno vento, termiche e raffiche: sono velocita dell'aria rispetto al suolo e solo questa terna sa come il velivolo e orientato
/// rispetto al suolo. Ne vengono il triangolo delle velocita (<see cref="TriangoloVelocita"/>) e il dato Air Motion, che VSPAERO Span Load
/// e Diagrams prendono senza fili per calcolare la raffica. Con Gust acceso gli slider del vento e quelli di Wind Frame si seguono: il
/// legame sta in EarthFrame_Component.Legame.cs.
/// </remarks>
[IoId("967d90a7-aaac-48b7-b209-44471721abfa")]
public sealed partial class EarthFrame_Component : ComponenteTerna
{
    #region Creazione, lettura da file e aspetto della terna

    public EarthFrame_Component()
        : base("Earth Frame", "It says how the aircraft is placed with respect to the ground: how much it is banked, how high its nose is and which way it is heading. In the drawing the aircraft stays still and it is the earth that tilts: the component draws the axes of the earth, which point north, east and down, and a square of ground below the aircraft. With Flight Condition of Wind Frame connected, it also draws the path that the aircraft follows over the ground. Wind, thermals and gusts are set here too. Its output Frame also gives the direction of the weight: connected to VSPAERO Span Load, it is used to compute turns and, together with Mass, to compare the weight with the forces of the air.\n(Dice come sta il velivolo rispetto al suolo: quanto si inclina su un fianco, quanto ha il muso alto e verso dove punta. Nel disegno il velivolo resta fermo e si inclina la terra: il componente disegna gli assi della terra, che puntano a nord, a est e in basso, insieme a un quadrato di terreno sotto il velivolo. Con Flight Condition di Wind Frame collegata disegna anche la strada che il velivolo percorre rispetto al suolo. Qui si danno anche il vento, le termiche e le raffiche. La sua uscita Frame indica anche la direzione del peso: collegata a VSPAERO Span Load serve a calcolare le virate e, insieme a Mass, a confrontare il peso con le forze dell'aria.)") { }

    public EarthFrame_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-terra.png";

    /// <inheritdoc />
    internal override IReadOnlyList<int> UsciteEtichette => [3, 6, 11, 15];

    /// <inheritdoc />
    internal override TipoEtichetta TipoEtichette(int uscita) => uscita switch { 11 => TipoEtichetta.Velocita, 15 => TipoEtichetta.Quote, _ => TipoEtichetta.Assi };

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.TernaTerra, 0), (Voci.MotoAria, 12)];

    /// <inheritdoc />
    protected override int? IngressoCondizione => PrimoIngressoAngoli + 3;

    /// <summary>Numero dell'ingresso Fuselage: dopo gli angoli, Flight Condition e i primi sette in coda.</summary>
    private const int IngressoFusoliera = PrimoIngressoAngoli + 11;

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(IngressoFusoliera, Voci.Fusoliera)];

    /// <inheritdoc />
    protected override double FrazioneScala => 1.0;

    /// <inheritdoc />
    /// <remarks>Marrone, come il suolo.</remarks>
    protected override Eto.Drawing.Color Colore => Tavolozza.Terra.InEto();

    #endregion

    #region Angoli di Eulero in ingresso

    /// <inheritdoc />
    protected override void AggiungiAngoli(InputAdder inputs)
    {
        /* 3 */ inputs.AddAngle("Roll", "Phi",
            "It says how much the aircraft is banked to one side: positive means right wing down, 0 means wings level. In the drawing the aircraft stays still and it is the earth that tilts, with its axes and the ground below. If the sideslip Beta is zero, that is if the air does not come from one side, a banked aircraft flies a turn towards the lower wing: as the angle grows the turn gets tighter and more lift is needed. With Beta not zero the aircraft does not turn: it flies straight while slipping sideways. When Earth Frame is connected to VSPAERO Span Load, a turn also changes the moments and the balance of the forces, because the aircraft rotates while it flies, and the run takes about ten times longer. Above 80 degrees the turn is not computed.\n(Dice quanto il velivolo si inclina su un fianco: positivo vuol dire ala destra in basso, 0 vuol dire ali orizzontali. Nel disegno il velivolo resta fermo e si inclina la terra, con i suoi assi e il terreno sotto. Se la derapata Beta vale zero, cioe se l'aria non arriva di lato, un velivolo inclinato percorre una virata verso l'ala piu bassa: aumentando l'angolo la virata si stringe e serve piu portanza. Con Beta diversa da zero il velivolo non vira: vola diritto scivolando di lato. Quando Earth Frame si collega a VSPAERO Span Load, una virata cambia anche i momenti e il bilancio delle forze, perche il velivolo ruota mentre vola. Il calcolo dura circa dieci volte di piu. Oltre 80 gradi la virata non si calcola.)").Set(Angle.Zero);
        /* 4 */ inputs.AddAngle("Pitch", "Theta",
            "Pitch angle theta, positive nose up.\n(Beccheggio, positivo muso in alto.)").Set(Angle.Zero);
        /* 5 */ inputs.AddAngle("Yaw", "Psi",
            "Heading angle psi, positive nose right.\n(Imbardata, positiva muso a destra.)").Set(Angle.Zero);
    }

    #endregion

    #region Vista di Rhino, dal velivolo o da terra

    /// <summary>Inclinazione della terra nell'ultimo calcolo; null prima del primo.</summary>
    private volatile System.Runtime.CompilerServices.StrongBox<Transform>? _inclinazione;

    /// <inheritdoc />
    protected override void InterruttoreToccato(Grasshopper2.Parameters.Special.ToggleObject interruttore)
    {
        /* Il nome puo essere appena cambiato: si guarda ogni interruttore, costa niente. */
        AggiornaVista();
    }

    /// <inheritdoc />
    /// <remarks>Tolta la terna, la vista torna quella del velivolo.</remarks>
    protected override void FermaCalcoli() => AggiornaVista();

    /// <summary>Gira la vista di Rhino come dice l'interruttore <see cref="InterruttoriCanvas.VistaTerra"/>, senza ricalcolare niente.</summary>
    private void AggiornaVista()
        => VistaDaTerra.Chiedi(this, () => InterruttoriCanvas.Stato(Document, InterruttoriCanvas.VistaTerra) is true ? _inclinazione?.Value : null);

    #endregion

    #region Traiettoria, terreno, vento e raffica in ingresso

    /// <summary>Durata predefinita [s], avanti e indietro: qualche decina di metri attorno al velivolo.</summary>
    private const double DurataPredefinita = 2.0;

    /// <summary>Durata massima [s], avanti e indietro.</summary>
    private const double DurataMassima = 600.0;

    /// <inheritdoc />
    protected override int IngressiInCoda => 9;

    /// <inheritdoc />
    /// <remarks>Il vento si dava con la parte orizzontale e quella verticale; ora con intensita, direzione ed elevazione.</remarks>
    internal override IReadOnlyList<string> IngressiTolti => ["Wind Horizontal Speed", "Wind Vertical Speed"];

    /// <summary>Distanza predefinita del triangolo delle velocita dal baricentro, in lunghezze di fusoliera.</summary>
    private const double DistanzaTriangoloPredefinita = 2.5;

    /// <summary>Distanza del terreno sotto il baricentro e suo lato, predefiniti [m].</summary>
    private const double DistanzaTerrenoPredefinita = 10.0, LatoTerrenoPredefinito = 10.0;

    /// <inheritdoc />
    protected override void AggiungiIngressiInCoda(InputAdder inputs)
    {
        /* 7 */ inputs.AddNumber("Trajectory Time", "tTr",
            "Seconds of flight drawn ahead of and behind the aircraft, at true scale; it needs Flight Condition. 0 = no trajectory and no osculating circle.\n(Secondi di volo disegnati davanti e dietro al velivolo, in scala vera; serve Flight Condition. 0 = nessuna traiettoria e nessun cerchio osculatore.)").Set(DurataPredefinita);
        /* 8 */ inputs.AddNumber("Ground Distance", "hGr",
            "Distance of the drawn ground below the centre of gravity, in metres. The ground lies in the X Y plane of the earth: it shows how the aircraft is banked and pitched. 0 = no ground.\n(Distanza del terreno disegnato sotto il baricentro, in metri. Il terreno sta sul piano X Y della terra: fa vedere quanto il velivolo e inclinato. 0 = niente terreno.)").Set(DistanzaTerrenoPredefinita);
        /* 9 */ inputs.AddNumber("Ground Size", "sGr",
            "Side of the square of ground, in metres.\n(Lato del quadrato di terreno, in metri.)").Set(LatoTerrenoPredefinito);
        /* 10 */ inputs.AddNumber("Wind Speed", "Vw",
            "Modulus of Vwind_ass, the speed of the air over the ground, in m/s: wind, thermal or gust. Wind Direction and Wind Elevation tell where it comes from. Never negative. 0 = still air.\n(Modulo di Vwind_ass, velocita dell'aria rispetto al suolo, in m/s: vento, termica o raffica. Da dove arriva lo dicono Wind Direction e Wind Elevation. Mai negativo. 0 = aria ferma.)").Set(0.0);
        /* 11 */ inputs.AddAngle("Wind Direction", "Dw",
            "Direction the wind blows FROM, clockwise from north (X Earth), as in weather reports. With Yaw 0: 0 = head wind, 90 = from the right, 180 = tail wind, 270 = from the left.\n(Direzione DA CUI soffia il vento, in senso orario dal nord, X della terra, come nei bollettini. Con Yaw 0: 0 = vento contrario, 90 = da destra, 180 = in coda, 270 = da sinistra.)").Set(Angle.Zero);
        /* 12 */ inputs.AddAngle("Wind Elevation", "Ew",
            "Height above the horizon of the point the wind comes FROM. 0 = horizontal wind, 90 = from straight above (sinking air), -90 = from straight below (thermal).\n(Altezza sull'orizzonte del punto DA CUI arriva il vento. 0 = vento orizzontale, 90 = dall'alto, aria che scende; -90 = dal basso, una termica.)").Set(Angle.Zero);
        /* 13 */ inputs.AddBoolean("Gust", "Gust",
            "It chooses between a steady wind and a gust that hits the aircraft suddenly. Off: the wind has been blowing for some time, or the aircraft is already inside the thermal; the air carries the aircraft along, so the path over the ground changes but the forces on the aircraft do not. On: the air set with Wind Speed, Wind Direction and Wind Elevation arrives all at once; in that first instant the aircraft still has the attitude and the speed over the ground it had before, so angle of attack, sideslip and airspeed change, and with them the forces given by VSPAERO Span Load and Diagrams. While it is on, with Flight Condition connected, the sliders named Alpha, Beta and Vinf move by themselves when the wind or the attitude changes; if one of those three is moved by hand, it is the wind that adapts. When it is switched off, Alpha, Beta and Vinf go back to the values they had before the gust. In Wing Loads and Shear Flow this gust is Load Case 1.\n(Sceglie fra un vento costante e una raffica che investe il velivolo di colpo. Spento: il vento soffia da tempo, o il velivolo si trova gia dentro la termica; l'aria trascina il velivolo, quindi cambia la strada percorsa sul suolo ma non cambiano le forze sul velivolo. Acceso: l'aria data da Wind Speed, Wind Direction e Wind Elevation arriva tutta insieme; in quel primo istante il velivolo ha ancora l'assetto e la velocita rispetto al suolo di prima, quindi cambiano incidenza, derapata e velocita rispetto all'aria. Con loro cambiano le forze date da VSPAERO Span Load e Diagrams. Finche resta acceso, con Flight Condition collegata, gli slider chiamati Alpha, Beta e Vinf si spostano da soli quando cambia il vento o l'assetto; se si muove a mano uno di quei tre, si adatta il vento. Quando si spegne, Alpha, Beta e Vinf tornano ai valori che avevano prima della raffica. In Wing Loads e Shear Flow questa raffica corrisponde a Load Case 1.)").Set(false);
        /* 14 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional: output Fuselage of Fuselage, found without a wire. Its length measures how far ahead the velocity triangle is drawn; without it, the length of the axes does.\n(Facoltativa: uscita Fuselage di Fuselage, trovata senza filo. La sua lunghezza misura quanto piu avanti si disegna il triangolo delle velocita; senza, vale la lunghezza degli assi.)",
            Access.Item, Requirement.MayBeMissing);
        /* 15 */ inputs.AddNumber("Triangle Distance", "dTr",
            "Distance of the velocity triangle ahead of the centre of gravity, along X Body, in fuselage lengths. 0 = at the centre of gravity.\n(Distanza del triangolo delle velocita davanti al baricentro, lungo X Body, in lunghezze di fusoliera. 0 = nel baricentro.)").Set(DistanzaTriangoloPredefinita);
    }

    #endregion

    #region Colori del diagramma degli angoli di Eulero

    /// <summary>Colori di psi (ocra), theta (blu) e phi (verde), per linee ed etichette.</summary>
    private static readonly Eto.Drawing.Color[] ColoriAngoli =
    [
        Tavolozza.Inerzia.InEto(),
        Tavolozza.Aria.InEto(),
        Tavolozza.Moto.InEto(),
    ];

    /// <summary>Colori del terreno: erba chiara e scura, asfalto, strisce della pista.</summary>
    private static readonly Eto.Drawing.Color[] ColoriTerreno =
    [
        Eto.Drawing.Color.FromArgb(118, 158, 84),
        Eto.Drawing.Color.FromArgb(100, 142, 70),
        Eto.Drawing.Color.FromArgb(88, 90, 94),
        Eto.Drawing.Color.FromArgb(245, 245, 245),
    ];

    /// <summary>Trasparenza dei settori pieni (0 = invisibile, 255 = opaco).</summary>
    private const int OpacitaSettori = 90;

    #endregion

    #region Uscite del diagramma degli angoli di Eulero

    /// <inheritdoc />
    protected override void AggiungiUscite(OutputAdder outputs)
    {
        /* 4 */ outputs.AddCurve("Euler Lines", "ELin",
            "Dashed angle arcs and intermediate axes: psi ochre, theta blue, phi green. An axis equal to one of the earth or body axes is not drawn again.\n(Archi degli angoli e assi intermedi, tratteggiati: psi ocra, theta blu, phi verde. Un asse uguale a uno terra o corpo non si ridisegna.)", Access.Twig);
        /* 5 */ outputs.AddMesh("Euler Sectors", "ESec",
            "Semi-transparent angular sectors of psi, theta and phi.\n(Settori angolari semitrasparenti di psi, theta e phi.)", Access.Twig);
        /* 6 */ outputs.AddDot("Euler Labels", "ELbl",
            "Labels of the intermediate axes and of the angles.\n(Etichette degli assi intermedi e degli angoli.)", Access.Twig);
        /* 7 */ outputs.AddCurve("Trajectory", "Traj",
            "Dashed path of the centre of gravity over the ground, at constant attitude and speed: straight, or a helix in a banked turn without sideslip; a steady wind carries it along. With Gust on, the path before the gust. Same colour as Body Frame.\n(Traiettoria tratteggiata del baricentro rispetto al suolo, con assetto e velocita costanti: una retta, o un'elica in virata, cioe con rollio e senza derapata; il vento costante la trascina. Con Gust acceso, quella di prima della raffica. Stesso colore di Body Frame.)", Access.Twig);
        /* 8 */ outputs.AddMesh("Ground", "Gnd",
            "A square of grass with an asphalt runway along the earth X axis (north), below the aircraft: light meshes, one per colour.\n(Un quadrato d'erba con una pista d'asfalto lungo l'asse X della terra, il nord, sotto il velivolo: mesh leggere, una per colore.)", Access.Twig);
        /* 9 */ outputs.AddLine("Velocity Triangle", "VTri",
            "Velocity triangle Vwind_rel = Vwind_ass - V0_wind, drawn ahead of the aircraft, at Triangle Distance: V0_wind, speed of the CG over the ground (ochre); Vwind_ass, speed of the air over the ground (green); Vwind_rel, speed of the air seen from the aircraft (light blue), from the tip of V0_wind to the tip of Vwind_ass. The longest side is as long as the axes. Not drawn in still air. Needs Flight Condition.\n(Triangolo delle velocita Vwind_rel = Vwind_ass - V0_wind, disegnato davanti al velivolo, a Triangle Distance: V0_wind, velocita di trascinamento, cioe del baricentro rispetto al suolo, ocra; Vwind_ass, velocita dell'aria rispetto al suolo, verde; Vwind_rel, velocita dell'aria vista dal velivolo, azzurro, dalla punta di V0_wind a quella di Vwind_ass. Il lato piu lungo e lungo come gli assi. In aria ferma non si disegna. Serve Flight Condition.)", Access.Twig);
        /* 10 */ outputs.AddMesh("Velocity Triangle Tips", "VTip", "Arrow heads of Velocity Triangle.\n(Punte delle frecce di Velocity Triangle.)", Access.Twig);
        /* 11 */ outputs.AddDot("Velocity Triangle Labels", "VLbl", "Names and values of the three speeds.\n(Nomi e valori delle tre velocita.)", Access.Twig);
        /* 12 */ outputs.AddGeneric("Air Motion", "Air",
            "Speed of the air over the ground in body axes, and whether it is a gust. VSPAERO Span Load and Diagrams find it without a wire.\n(Velocita dell'aria rispetto al suolo in assi corpo, con l'indicazione se e una raffica. VSPAERO Span Load e Diagrams la trovano senza filo.)");
        /* 13 */ outputs.AddText("Wind Summary", "WSum",
            "Ground speed, track, drift, true climb, glide ratio over the ground; with a gust, AoA, Beta and airspeed before and after.\n(Velocita al suolo, rotta, deriva dovuta al vento, salita vera, efficienza rispetto al suolo; con una raffica incidenza, derapata e velocita rispetto all'aria prima e dopo.)");
        /* 14 */ outputs.AddCurve("Osculating Circle", "Osc",
            "The circle that best follows the path at the centre of gravity, at true scale: it touches the trajectory there and bends as much as it does. Its radius is V squared divided by a, where V is the speed over the ground and a is the part of the acceleration that is perpendicular to V. A tight turn gives a small circle and a gentle one a very large circle. Empty in straight flight, because the radius is infinite. It belongs to the path drawn here, the steady turn given by the roll: it is the real one when the aircraft is in equilibrium.\n(Il cerchio che segue meglio la strada nel baricentro, in scala vera: li tocca la traiettoria e curva quanto lei. Il suo raggio e V al quadrato diviso a, dove V e la velocita rispetto al suolo e a e la parte dell'accelerazione perpendicolare a V. Una virata stretta da un cerchio piccolo, una virata larga ne da uno molto grande. Vuoto in volo rettilineo, perche il raggio e infinito. E quello della strada disegnata qui, cioe della virata stazionaria data dal rollio: e quello vero quando il velivolo e in equilibrio.)");
        /* 15 */ outputs.AddDot("Osculating Circle Label", "OscL", "Radius of the osculating circle, in metres.\n(Raggio del cerchio osculatore, in metri.)", Access.Twig);
    }

    #endregion

    #region Calcolo della terna terra e del diagramma 3-2-1

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso)
    {
        (double phi, double theta, double psi) = LeggiAngoli(accesso);
        return TerneVelivolo.Terra(phi, theta, psi);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Diagramma della sequenza 3-2-1 dalla terra al corpo, lungo come gli assi terra.
    /// Il corpo e quello orizzontale (datum parallelo a Y di Rhino), come per gli angoli.
    /// </remarks>
    protected override void CompletaUscite(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna,
        Point3d origine, double lunghezza, double lunghezzaPunta)
    {
        (double phi, double theta, double psi) = LeggiAngoli(accesso);
        DiagrammaEulero diagramma = GeometriaTerne.DiagrammaAngoliEulero(terna, phi, theta, psi, origine, lunghezza);

        accesso.SetTwig(4, [.. diagramma.Linee.Select(parte => parte.Curva)],
            [.. diagramma.Linee.Select(parte => MetadatiColore(ColoriAngoli[parte.Angolo]))], null);
        accesso.SetTwig(5, [.. diagramma.Settori.Select(parte => parte.Settore)],
            [.. diagramma.Settori.Select(parte => MetadatiColore(Trasparente(ColoriAngoli[parte.Angolo])))], null);
        Etichette.Scrivi(accesso, 6, [.. diagramma.Etichette.Select(parte => parte.Etichetta)],
            [.. diagramma.Etichette.Select(parte => MetadatiColore(ColoriAngoli[parte.Angolo]))]);

        ScriviTerreno(accesso, diagnostica, terna, origine);
        _inclinazione = new(VistaDaTerra.Inclinazione(terna, origine));
        AggiornaVista();

        MotoAria aria = LeggiAria(accesso, diagnostica, terna, (phi, theta, psi));
        accesso.SetItem(12, aria);
        ScriviTriangolo(accesso, diagnostica, terna, aria, origine, lunghezza, lunghezzaPunta);

        if (LeggiTraiettoria(accesso, diagnostica, terna, aria) is not (Traiettoria traiettoria, double durata))
            return;
        /* Con la raffica la strada percorsa fin qui e quella di prima, in aria ferma. */
        if (!aria.Raffica)
            traiettoria = traiettoria with { Vento = aria.VelocitaAssoluta };
        Curve[] tratti = GeometriaTerne.TraiettoriaTratteggiata(traiettoria, origine, durata, 0.25 * lunghezza);
        accesso.SetTwig(7, tratti, DatiAggiuntivi.Ripeti(tratti.Length, MetadatiColore(BodyFrame_Component.ColoreCorpo)), null);

        /* Verde come l'accelerazione radiale di Span Load, che punta al suo centro. */
        if (traiettoria.Osculatore() is not { } osculatore)
            return;
        (Curve cerchio, Point3d posto) = GeometriaTerne.Osculatore(osculatore, origine, 1.5 * lunghezza);
        MetaData verde = MetadatiColore(Tavolozza.Moto.InEto());
        accesso.SetItem(14, cerchio, verde);
        Etichette.Scrivi(accesso, 15, [GeometriaTerne.Etichetta(FormattableString.Invariant($"R = {osculatore.Raggio:0} m"), posto)], [verde]);
    }

    #region Vento, raffica e triangolo delle velocita

    /// <summary>Colori di V0_wind (ocra), Vwind_ass (verde) e Vwind_rel (azzurro, come la freccia di Wind Frame).</summary>
    private static readonly Eto.Drawing.Color[] ColoriTriangolo =
        [Tavolozza.Inerzia.InEto(), Tavolozza.Moto.InEto(), Tavolozza.VelocitaAria.InEto()];

    /// <summary>Moto dell'aria rispetto al suolo, portato in assi corpo con l'assetto di questa terna; aria ferma se gli ingressi sono vuoti.</summary>
    private MotoAria LeggiAria(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna, (double Phi, double Theta, double Psi) angoli)
    {
        int primo = Parameters.InputCount - IngressiInCoda + 3;
        accesso.GetItem(primo, out double intensita);
        accesso.GetItem(primo + 1, out Angle direzione);
        accesso.GetItem(primo + 2, out Angle elevazione);
        accesso.GetItem(primo + 3, out bool raffica);
        if (intensita < 0.0)
        {
            diagnostica.Avviso("Wind Speed", "L'intensita del vento non puo essere negativa: per il verso opposto si gira Wind Direction di 180 gradi e si cambia segno a Wind Elevation. Uso 0.");
            intensita = 0.0;
        }
        VentoPolare vento = new(intensita, direzione.Degrees, elevazione.Degrees);
        MotoAria aria = MotoAria.Da(terna, vento.Intensita, vento.DirezioneGradi, vento.ElevazioneGradi, raffica);
        if (!accesso.GetItem(IngressoCondizione!.Value, out object dato) || dato is not CondizioneVolo volo)
            return aria;
        if (raffica)
            return Lega(diagnostica, aria, vento, volo, terna, angoli);
        Sciogli(diagnostica, volo);
        return aria;
    }

    /// <summary>Disegna il triangolo delle velocita e ne scrive i valori; in aria ferma solo il testo.</summary>
    private void ScriviTriangolo(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna, MotoAria aria, Point3d origine, double lunghezza, double lunghezzaPunta)
    {
        if (!accesso.GetItem(IngressoCondizione!.Value, out object dato) || dato is not CondizioneVolo volo || !(volo.Corrente.Vinf > 0.0))
        {
            if (!aria.AriaFerma)
                diagnostica.Avviso("Flight Condition", "Per il triangolo delle velocita serve anche la velocita del velivolo: collega Flight Condition del Wind Frame.");
            return;
        }

        CondizioneVolo? dopo = aria.Applica(volo);
        if (dopo is null)
            diagnostica.Avviso("Gust", "Con questa raffica l'aria arriverebbe da dietro: riduci Wind Speed. Alpha, Beta e Vinf restano fermi e le forze sono quelle senza raffica.");
        TriangoloVelocita triangolo = TriangoloVelocita.Da(volo, aria, terna);
        accesso.SetItem(13, SintesiVento(dopo ?? aria.SenzaRaffica(volo), aria, triangolo));
        if (aria.AriaFerma)
            return;

        double scala = lunghezza / Math.Max(triangolo.Trascinamento.Modulo, Math.Max(triangolo.Assoluta.Modulo, triangolo.Relativa.Modulo));
        /* Nel baricentro il triangolo resterebbe nascosto dalla fusoliera e confuso con gli assi: si disegna piu avanti, lungo X corpo. */
        if (!LeggiFacoltativo(accesso, IngressoFusoliera, "Fuselage", "Fuselage del componente Fuselage", diagnostica, out DefinizioneFusoliera? fusoliera))
            return;
        if (!accesso.GetItem(IngressoFusoliera + 1, out double distanza)) distanza = DistanzaTriangoloPredefinita;
        origine += TerneVelivolo.DaCorpoARhino(new(1.0, 0.0, 0.0)).AlVettore3d() * (distanza * (fusoliera is null ? lunghezza : fusoliera.Lunghezza * UnitaDocumento.UnMetro()));
        Point3d Punto(Aeronautica.Geometria.Vettore3D velocita) => origine + TerneVelivolo.DaCorpoARhino(velocita).AlVettore3d() * scala;
        Point3d puntaTrascinamento = Punto(triangolo.Trascinamento), puntaAssoluta = Punto(triangolo.Assoluta);
        (string Nome, double Valore, Line Lato)[] lati =
        [
            ("V0_wind (CG, ground)", triangolo.Trascinamento.Modulo, new Line(origine, puntaTrascinamento)),
            ("Vwind_ass (air, ground)", triangolo.Assoluta.Modulo, new Line(origine, puntaAssoluta)),
            ("Vwind_rel (air, aircraft)", triangolo.Relativa.Modulo, new Line(puntaTrascinamento, puntaAssoluta)),
        ];
        /* Con vento e volo uguali e opposti un lato sparisce: non ha freccia. */
        int[] visibili = [.. Enumerable.Range(0, lati.Length).Where(i => lati[i].Valore > 1e-3)];
        MetaData[] colori = [.. visibili.Select(i => MetadatiColore(ColoriTriangolo[i]))];
        accesso.SetTwig(9, [.. visibili.Select(i => lati[i].Lato)], colori, null);
        accesso.SetTwig(10, [.. visibili.Select(i => GeometriaTerne.Punta(lati[i].Lato.To, lati[i].Lato.Direction, Math.Min(lunghezzaPunta, 0.3 * lati[i].Lato.Length)))], colori, null);
        Etichette.Scrivi(accesso, 11, [.. visibili.Select(i => GeometriaTerne.Etichetta(FormattableString.Invariant($"{lati[i].Nome} = {lati[i].Valore:0.0} m/s"), lati[i].Lato.PointAt(0.5)))], colori);
    }

    /// <summary>Valori del triangolo in parole, prima in inglese e poi in italiano.</summary>
    private static string SintesiVento(CondizioneVolo dopo, MotoAria aria, TriangoloVelocita triangolo)
    {
        string Testo(bool italiano)
        {
            string T(string inglese, string testoItaliano) => italiano ? testoItaliano : inglese;
            System.Text.StringBuilder testo = new();
            testo.AppendLine(aria.AriaFerma ? T("STILL AIR: Vwind_ass = 0, so Vwind_rel = -V0_wind", "ARIA FERMA: Vwind_ass = 0, quindi Vwind_rel = -V0_wind")
                : aria.Raffica ? T("GUST, FIRST INSTANT: V0_wind fixed, Vwind_rel = Vwind_ass - V0_wind", "RAFFICA, PRIMO ISTANTE: V0_wind ferma, Vwind_rel = Vwind_ass - V0_wind")
                : T("STEADY WIND: V0_wind = Vwind_ass - Vwind_rel follows the other two. Forces and equilibrium do not change", "VENTO COSTANTE: V0_wind = Vwind_ass - Vwind_rel segue le altre due. Forze ed equilibrio non cambiano"));
            testo.AppendLine(FormattableString.Invariant($"  V0_wind   {triangolo.Trascinamento.Modulo,6:0.0} m/s  ") + T("CG over the ground", "baricentro rispetto al suolo, trascinamento"));
            testo.AppendLine(FormattableString.Invariant($"  Vwind_ass {triangolo.Assoluta.Modulo,6:0.0} m/s  ") + T("air over the ground", "aria rispetto al suolo"));
            testo.AppendLine(FormattableString.Invariant($"  Vwind_rel {triangolo.Relativa.Modulo,6:0.0} m/s  ") + T("air seen from the aircraft", "aria vista dal velivolo"));
            testo.AppendLine(FormattableString.Invariant($"  {T("Ground speed", "Velocita al suolo")} {triangolo.VelocitaSuolo:0.0} m/s ({triangolo.VelocitaSuolo * 3.6:0} km/h), {T("climb", "salita")} {triangolo.Salita:+0.00;-0.00;0.00} m/s"));
            if (triangolo.RottaGradi is double rotta && triangolo.DerivaGradi is double deriva)
                testo.AppendLine(FormattableString.Invariant($"  {T("Track", "Rotta")} {rotta:0.0} {T("deg; angle between V in the air and the track", "gradi; angolo fra V nell'aria e la rotta")} {deriva:+0.0;-0.0;0.0} {T("deg (not the sideslip)", "gradi (non e la derapata)")}"));
            testo.Append(triangolo.EfficienzaSuolo is double efficienza
                ? FormattableString.Invariant($"  {T("Distance over height lost", "Strada per quota persa")} {efficienza:0.0}")
                : T("  Not losing height", "  Non perde quota"));
            if (dopo.PrimaDellaRaffica is { } volo)
            {
                testo.AppendLine();
                testo.Append(FormattableString.Invariant($"  {T("Before / after: AoA", "Prima / dopo: incidenza")} {volo.IncidenzaGradi:0.00} / {dopo.IncidenzaGradi:0.00}, Beta {volo.DerapataGradi:0.00} / {dopo.DerapataGradi:0.00} {T("deg", "gradi")}, V {volo.Corrente.Vinf:0.0} / {dopo.Corrente.Vinf:0.0} m/s"));
            }
            return testo.ToString();
        }
        return Testo(false) + "\r\n\r\n" + Testo(true);
    }

    #endregion

    /// <summary>Disegna il terreno sotto il baricentro; niente con distanza 0.</summary>
    private void ScriviTerreno(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna, Point3d origine)
    {
        int primo = Parameters.InputCount - IngressiInCoda;
        if (!accesso.GetItem(primo + 1, out double distanza)) distanza = DistanzaTerrenoPredefinita;
        if (!accesso.GetItem(primo + 2, out double lato)) lato = LatoTerrenoPredefinito;
        if (distanza == 0.0)
            return;
        if (!(distanza > 0.0) || !(lato > 0.0))
        {
            diagnostica.Avviso("Ground Distance", "Distanza e lato del terreno devono essere positivi: il terreno non si disegna (0 in Ground Distance per toglierlo).");
            return;
        }
        double unMetro = UnitaDocumento.UnMetro();
        var terreno = GeometriaTerne.Terreno(terna, origine, distanza * unMetro, lato * unMetro);
        accesso.SetTwig(8, new[] { terreno.ErbaChiara, terreno.ErbaScura, terreno.Asfalto, terreno.Strisce }, [.. ColoriTerreno.Select(MetadatiColore)], null);
    }

    /// <summary>Traiettoria in assi corpo e sua durata [s]; null se manca Flight Condition, se la durata e 0 o se la virata non si calcola.</summary>
    private (Traiettoria Traiettoria, double Durata)? LeggiTraiettoria(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna, MotoAria aria)
    {
        if (!accesso.GetItem(IngressoCondizione!.Value, out object dato) || dato is not CondizioneVolo condizione)
            return null;
        condizione = aria.SenzaRaffica(condizione);
        if (!accesso.GetItem(Parameters.InputCount - IngressiInCoda, out double durata)) durata = DurataPredefinita;
        if (durata == 0.0)
            return null;
        if (!(durata > 0.0 && durata <= DurataMassima))
        {
            diagnostica.Avviso("Trajectory Time", $"La durata va da 0 a {DurataMassima:0} s: uso {DurataPredefinita:0} s.");
            durata = DurataPredefinita;
        }

        if (Traiettoria.DaAssetto(TerneVelivolo.DaRhinoACorpo(terna.AsseZ), condizione) is { } traiettoria)
            return (traiettoria, durata);
        diagnostica.Avviso("Trajectory", $"Rollio oltre {VirataStazionaria.RollioMassimoGradi:0} gradi, o traiettoria quasi verticale: la virata coordinata non si calcola e la traiettoria non si disegna.");
        return null;
    }

    /// <summary>Rollio, beccheggio e imbardata in radianti.</summary>
    private static (double Phi, double Theta, double Psi) LeggiAngoli(IDataAccess accesso)
    {
        accesso.GetItem(PrimoIngressoAngoli, out Angle rollio);
        accesso.GetItem(PrimoIngressoAngoli + 1, out Angle beccheggio);
        accesso.GetItem(PrimoIngressoAngoli + 2, out Angle imbardata);
        return (rollio.Radians, beccheggio.Radians, imbardata.Radians);
    }

    #endregion

    #region Colore e trasparenza delle anteprime

    /// <summary>Stesso colore con l'opacita dei settori (Eto: rosso, verde, blu, alfa).</summary>
    private static Eto.Drawing.Color Trasparente(Eto.Drawing.Color colore)
        => Eto.Drawing.Color.FromArgb(colore.Rb, colore.Gb, colore.Bb, OpacitaSettori);

    /// <summary>Metadati con il solo colore di anteprima.</summary>
    private static MetaData MetadatiColore(Eto.Drawing.Color colore) => MetaData.Empty.Add(StandardNames.Display.Colour, colore);

    #endregion
}
