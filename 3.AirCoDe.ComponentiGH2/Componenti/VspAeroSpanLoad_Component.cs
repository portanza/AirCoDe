using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Aeronautica.Xfoil;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Aerodinamica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Calcola con VSPAERO il carico in apertura dell'ala e lo disegna sopra l'ala in Rhino.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala (Wing Definition), condizione di volo (Wind Frame), cartella di OpenVSP, cartella
/// di lavoro, scala del disegno, strisce per semiala, Run; in coda Stability, che chiede le derivate di
/// stabilita (-stab) anche in volo rettilineo. Le derivate si calcolano se Stability e vero oppure se la
/// condizione di volo e una virata (CondizioneVolo.Virata), cioe con Earth Frame inclinato in rollio e derapata
/// nulla (<see cref="VirataStazionaria.DaAssetto"/>): la virata e solo una condizione di
/// volo, non ha un componente suo. Body Frame, facoltativo: gli assi lungo cui si danno i momenti.
/// Airfoil Polars, facoltativo: la resistenza di profilo delle strisce e quella di XFOIL (<see cref="ResistenzaProfilo"/>).
/// Earth Frame e Mass, facoltativi: direzione e modulo del peso, da confrontare con la risultante (<see cref="BilancioForze"/>).
/// Output: vettori del carico, curva della distribuzione, nastro colorato, ellisse di confronto, CL (di
/// VSPAERO e integrato), dati per striscia, sintesi, centro di pressione, fuoco, etichette, diario.
/// Funzionamento: scrive lo script (<see cref="ScrittoreScriptVspAero"/>), lo esegue con
/// vspscript.exe (<see cref="EsecutoreVspScript"/>) senza aprire finestre, legge le righe di
/// risultato stampate (<see cref="LettoreUscitaVspAero"/>) e disegna
/// (<see cref="GeometriaCaricoApertura"/>). Qui c'e solo il cablaggio.
/// I casi calcolati restano in memoria: se l'ala e le condizioni non cambiano (per esempio
/// cambia solo Scale) VSPAERO non riparte.
/// </remarks>
[IoId("5e8b2a47-93c1-4f0d-a6e2-7b14c9d03f58")]
public sealed class VspAeroSpanLoad_Component : ComponenteAirCoDe
{
    #region Calcoli in secondo piano e memoria dei casi

    /// <summary>Un caso calcolato: carico, coefficienti del .polar, derivate, diario; Errore se non e riuscito.</summary>
    private sealed record CasoCalcolato(RisultatoCaricoApertura? Risultato, CoefficientiVspAero? Coefficienti,
        DerivateStabilitaVspAero? Derivate, string[] Diario, string? Errore);

    /// <summary>Calcoli in secondo piano e memoria dei casi gia calcolati (<see cref="GestoreCalcoli{T}"/>).</summary>
    private readonly GestoreCalcoli<CasoCalcolato> _calcoli = new(caso => caso.Risultato is not null);

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _calcoli.ApriGiro(gettone, iterazioni);

    /// <inheritdoc />
    protected override void ChiudiGiro(CancellationToken gettone) => _calcoli.ChiudiGiro(gettone);

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcoli.Ferma();

    #endregion

    #region Nome, icona e costruttori del componente

    public VspAeroSpanLoad_Component()
        : base(
            "VSPAERO Span Load",
            "Runs VSPAERO (vortex lattice) on the wing in the background and draws the spanwise lift distribution on it.\n(Esegue VSPAERO, vortex lattice, sull'ala in sottofondo e disegna sopra l'ala la distribuzione della portanza in apertura.)",
            "VSP")
    {
    }

    public VspAeroSpanLoad_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <summary>Quante volte si ingrandiscono carico e forze di coda e deriva se Tail Scale non e collegato.</summary>
    private const double IngrandimentoPredefinito = 10.0;

    /// <summary>Lunghezza [m], per Scale = 1, della freccia di velocita piu lunga.</summary>
    private const double LunghezzaVelocita = 2.0;

    /// <summary>Opacita del nastro del carico: si deve vedere l'ala che ci sta dietro.</summary>
    private const double OpacitaNastro = 0.5;

    /// <summary>Lunghezza [m] del vettore momento piu grande se Moment Scale non e collegato.</summary>
    private const double LunghezzaMomentoPredefinita = 2.0;

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition.\n(Dati dell'ala da Wing Definition.)");
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame (output Flight Condition): AoA, Beta, Vinf, Rho, Mach.\n(Condizione di volo dal Wind Frame: incidenza, derapata, Vinf, Rho, Mach.)");
        /* 2 */ inputs.AddText("OpenVSP Folder", "VspDir",
            "Folder of the OpenVSP installation, containing vspscript.exe and vspaero.exe.\n(Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe.)");
        /* 3 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the script, the .vsp3 and the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Scale", "Scl",
            "Drawn length, in metres, of a load cl*c/cref = 1 on the wing; on Other Surfaces it is multiplied by Tail Scale.\n(Lunghezza disegnata, in metri, di un carico cl*c/cref = 1 sull'ala; su Other Surfaces si moltiplica per Tail Scale.)").Set(1.0);
        /* 5 */ inputs.AddInteger("Span Strips", "N",
            "Number of VSPAERO strips along each half wing, shared among the segments by span. More strips: smoother load, longer run.\n(Numero di strisce VSPAERO lungo ogni semiala, ripartite fra i tratti secondo l'apertura. Piu strisce: carico piu liscio, calcolo piu lungo.)").Set(24);
        /* 6 */ inputs.AddBoolean("Run", "Run",
            "Run VSPAERO. With a toggle left on, it reruns at every change of wing or flight condition (a few seconds each); with a button, on demand.\n(Esegue VSPAERO. Con un interruttore acceso riparte a ogni modifica dell'ala o delle condizioni, qualche secondo ciascuna; con un pulsante, a richiesta.)").Set(false);
        /* 7 */ inputs.AddBoolean("Stability", "Stab",
            "Also compute the VSPAERO stability derivatives (-stab: derivatives in alpha, beta, p, q, r, neutral point, static margin), shown in Summary. Always on in a turn (Earth Frame rolled, Beta 0). Slower: one extra VSPAERO case per derivative (alpha, beta, p, q, r, Mach, U).\n(Calcola anche le derivate di stabilita di VSPAERO, -stab: derivate in alfa, beta, p, q, r, punto neutro, margine statico, mostrate in Summary. Sempre attivo in virata, cioe con Earth Frame inclinato in rollio e Beta 0. Piu lento: VSPAERO risolve un caso in piu per derivata, alfa, beta, p, q, r, Mach, U.)").Set(false);
        /* 8 */ inputs.AddGeneric("Other Surfaces", "Oth",
            "Optional: the other lifting surfaces of the aircraft (Horizontal Tail, Vertical Tail or Wing Definition), computed in the same VSPAERO run as the wing, so the tail feels the wing wake. Each gets its span load, the fin sideways, and its resultant force.\n(Facoltativo: le altre superfici portanti, calcolate nello stesso VSPAERO dell'ala, cosi la coda sente la scia dell'ala. Ognuna ha il suo carico in apertura, la deriva di lato, e la sua risultante.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 9 */ inputs.AddPlane("Body Frame", "BF",
            "Optional: the Frame output of Body Frame. The moments about the CG are given along its axes; empty = body axes with a horizontal datum.\n(Facoltativo: l'uscita Frame del Body Frame. I momenti attorno al baricentro sono dati lungo i suoi assi; vuoto = assi corpo con il datum orizzontale.)",
            Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddPlane("Earth Frame", "EF",
            "Optional: the Frame output of Earth Frame. Its Z axis (down) is the direction of the weight; with Mass, the aerodynamic resultant is compared with the weight. With a roll angle and Beta 0 the flight is a coordinated turn: the angular rates p, q, r come from the roll, and the moments and the balance include them (longer run: stability derivatives). With Beta not zero it is a straight sideslip.\n(Facoltativo: l'uscita Frame di Earth Frame. Il suo asse Z, verso il basso, e la direzione del peso; con Mass si confronta la risultante aerodinamica con il peso. Con un angolo di rollio e Beta 0 il volo e una virata coordinata: le velocita angolari p, q, r vengono dal rollio, e momenti e bilancio ne tengono conto; il calcolo e piu lungo, servono le derivate di stabilita. Con Beta diverso da zero e una scivolata rettilinea.)",
            Access.Item, Requirement.MayBeMissing);
        /* 11 */ inputs.AddNumber("Mass", "m",
            "Optional: aircraft mass in kg, for the comparison with the weight. Needs Earth Frame.\n(Facoltativa: massa del velivolo in kg, per il confronto con il peso. Serve Earth Frame.)",
            Access.Item, Requirement.MayBeMissing);
        /* 12 */ Etichette.AggiungiIngresso(inputs);
        /* 13 */ inputs.AddNumber("Tail Scale", "TScl",
            "How many times larger than those of the wing the span load and the force arrows of Other Surfaces are drawn: tail and fin carry much less than the wing. It changes the drawing only; the labels show it.\n(Quante volte piu grandi di quelli dell'ala si disegnano il carico in apertura e le frecce delle forze di Other Surfaces: coda e deriva portano molto meno dell'ala. Cambia solo il disegno; il fattore e scritto nelle etichette.)").Set(IngrandimentoPredefinito);
        /* 14 */ inputs.AddNumber("Velocity Difference Scale", "VScl",
            "In a turn, how the Local Velocity arrows are drawn. 0 = scale made for the turn: the slowest arrow is a quarter of the fastest. 1 = true lengths, almost equal: the two wing tips differ by a few percent. Other values = differences enlarged that many times, up to half an arrow. It changes the drawing only; the labels give the true airspeed.\n(In virata, come si disegnano le frecce di Local Velocity. 0 = scala fatta apposta per la virata: la freccia piu lenta e un quarto della piu veloce. 1 = lunghezze vere, quasi uguali: le due estremita differiscono di pochi centesimi. Altri valori = differenze ingrandite tante volte, fino a mezza freccia. Cambia solo il disegno; le etichette danno la velocita vera.)").Set(0.0);
        /* 15 */ inputs.AddNumber("Moment Scale", "MScl",
            "Drawn length, in metres, of the largest of the Moment Vectors; the others are in proportion. It changes the drawing only; the labels give the values in N m.\n(Lunghezza disegnata, in metri, del piu grande dei Moment Vectors; gli altri sono in proporzione. Cambia solo il disegno; le etichette danno i valori in N m.)").Set(LunghezzaMomentoPredefinita);
        /* 16 */ IngressoPolariProfili.Aggiungi(inputs);
        /* 17 */ inputs.AddBoolean("Half Wings", "Half",
            "Also draw the centre of pressure of each half wing. Off = only that of all the surfaces together; Summary always gives all of them.\n(Disegna anche il centro di pressione di ogni semiala. Spento = solo quello di tutte le superfici insieme; Summary li da sempre tutti.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        #region Disegno del carico in apertura

        /* 0 */ outputs.AddLine("Load Vectors", "Vec",
            "One line per VSPAERO strip, from the section quarter chord. First the wing: upwards, length Scale * cl*c/cref. Then Other Surfaces: length Scale * Tail Scale * cl*c/cref, sideways on a fin.\n(Una linea per striscia, dal quarto di corda. Prima l'ala: verso l'alto, lunga Scale * cl*c/cref. Poi Other Surfaces: lunga Scale * Tail Scale * cl*c/cref, di lato sulla deriva.)", Access.Twig);
        /* 1 */ outputs.AddCurve("Lift Distribution", "Dist",
            "Polyline through the tips of the load vectors.\n(Polilinea per le punte dei vettori del carico.)");
        /* 2 */ outputs.AddMesh("Load Ribbon", "Rib",
            "Ribbon between the quarter chord line and the lift distribution, coloured blue (lowest load) to red (highest), surface by surface, half transparent: one mesh per colour. That of Other Surfaces is Tail Scale times larger.\n(Nastro fra la linea dei fuochi e la distribuzione, colorato dal blu, carico minimo, al rosso, massimo, superficie per superficie, trasparente al 50%: una mesh per colore. Quello di Other Surfaces e Tail Scale volte piu grande.)", Access.Twig);
        /* 3 */ outputs.AddCurve("Elliptic Distribution", "Ell",
            "Elliptic load with the same CL (minimum induced drag), for comparison; empty if the wing is not symmetric.\n(Carico ellittico di pari CL, minima resistenza indotta, per confronto; vuoto se l'ala non e simmetrica.)");

        #endregion

        #region Coefficienti, dati per striscia, sintesi e diario

        /* 4 */ outputs.AddNumber("CL", "CL",
            "Wing lift coefficient from VSPAERO (CLtot), referred to the wing area.\n(Coefficiente di portanza dell'ala calcolato da VSPAERO, riferito alla superficie alare.)");
        /* 5 */ outputs.AddNumber("CL Integrated", "CLi",
            "CL from summing cl*c over the strips: a consistency check, it should match CL.\n(CL dalla somma di cl*c sulle strisce: controllo di coerenza, deve coincidere con CL.)");
        /* 6 */ outputs.AddNumber("Station Y", "Y",
            "Spanwise position of each strip in metres, OpenVSP axes (positive right wing).\n(Posizione in apertura di ogni striscia in metri, assi OpenVSP, positiva ala destra.)", Access.Twig);
        /* 7 */ outputs.AddNumber("Section cl", "cl",
            "Section lift coefficient of each strip, on the local chord.\n(Coefficiente di portanza di ogni striscia, sulla corda locale.)", Access.Twig);
        /* 8 */ outputs.AddNumber("Section cdi", "cdi",
            "Section induced drag coefficient of each strip, on the local chord.\n(Coefficiente di resistenza indotta di ogni striscia, sulla corda locale.)", Access.Twig);
        /* 9 */ outputs.AddNumber("Span Load", "ccl",
            "cl*c/cref of each strip: the shape of the lift distribution.\n(cl*c/cref di ogni striscia: la forma della distribuzione di portanza.)", Access.Twig);
        /* 10 */ outputs.AddText("Summary", "Sum",
            "Short summary of the run: flight condition, CL, CD, L/D, e, Cm. Wing alone, or the wing with Other Surfaces; moments in body axes; never the fuselage.\n(Sintesi del calcolo: condizione di volo, CL, CD, L/D, e, Cm. Sola ala, o ala con Other Surfaces; momenti in assi corpo; mai la fusoliera.)");
        /* 11 */ outputs.AddPoint("Centre of Pressure", "CP",
            "Centre of pressure of all the surfaces together; with Half Wings on, then of the right and of the left half wing, each from its own strips (forces and moments of VSPAERO): with the ailerons deflected they are not symmetric. A half wing that lifts on one part and pushes down on the other can have it outside itself: that point is not given, Summary says where it falls. Without p, q, r.\n(Centro di pressione di tutte le superfici insieme; con Half Wings acceso, poi della semiala destra e della sinistra, ognuna dalle sue strisce, forze e momenti di VSPAERO: con gli alettoni deflessi non sono simmetrici. Una semiala che in parte porta in su e in parte in giu puo averlo fuori di se: quel punto non si da, la sintesi dice dove cade. Senza p, q, r.)", Access.Twig);
        /* 12 */ outputs.AddPoint("Aerodynamic Centre", "AC",
            "Estimated wing aerodynamic centre, 25% of the MAC (Raymer 4.3), for comparison with the centre of pressure.\n(Fuoco dell'ala stimato al 25% della MAC, per confronto con il centro di pressione.)");
        /* 13 */ outputs.AddGeneric("Labels", "Tag",
            "Text dots in the viewport: CP (dx = right, sx = left half wing), AC, CL, the two lift distributions, the forces, the moments; in a turn also the airspeed at the two wing tips.\n(Etichette nel viewport: CP, dx e sx per le semiali, AC, CL, le due distribuzioni di portanza, le forze, i momenti; in virata anche la velocita alle due estremita dell'ala.)", Access.Twig);
        /* 14 */ outputs.AddText("Log", "Log",
            "Files written and what OpenVSP / VSPAERO printed.\n(File scritti e cosa hanno stampato OpenVSP e VSPAERO.)", Access.Twig);

        #endregion

        #region Virata (Earth Frame in rollio, Beta 0), forze e momenti

        /* 15 */ outputs.AddNumber("Turn Coefficients", "Cturn",
            "CL, CD, CS, Cl, Cm, Cn in the turn: base case plus VSPAERO stability derivatives times p b/2V, q c/2V, r b/2V (linear). Empty in straight flight.\n(CL, CD, CS, Cl, Cm, Cn in virata: caso base piu derivate di stabilita di VSPAERO per le velocita angolari adimensionali, modello lineare. Vuoto in volo rettilineo.)", Access.Twig);
        /* 16 */ outputs.AddLine("Local Velocity", "Vloc",
            "Velocity of each strip quarter chord, V_CG + omega x r, drawn from the quarter chord, blue (slowest) to red (fastest), up to 2 * Scale metres long; see Velocity Difference Scale for the lengths. Only in a turn: in straight flight they are all equal and are not drawn.\n(Velocita del quarto di corda di ogni striscia, V_CG + omega x r, disegnata dal quarto di corda, dal blu, la piu lenta, al rosso, la piu veloce, lunga fino a 2 * Scale metri; per le lunghezze vedi Velocity Difference Scale. Solo in virata: in volo rettilineo sono tutte uguali e non si disegnano.)", Access.Twig);
        /* 17 */ outputs.AddNumber("Local Airspeed", "Vl",
            "Airspeed of each strip quarter chord in m/s (rigid-body kinematics).\n(Velocita rispetto all'aria del quarto di corda di ogni striscia in m/s, cinematica del corpo rigido.)", Access.Twig);
        /* 18 */ outputs.AddNumber("Local AoA", "al",
            "Kinematic angle of attack of each strip in degrees, atan(w/u) of the local velocity: without twist and without induced angle.\n(Incidenza cinematica di ogni striscia in gradi, atan(w/u) della velocita locale: senza svergolamento e senza incidenza indotta.)", Access.Twig);
        /* 19 */ outputs.AddCurve("Other Distributions", "ODist",
            "Span load curves of Other Surfaces, as Lift Distribution of the wing, Tail Scale times larger; the load of the fin is its side force, drawn sideways.\n(Curve del carico in apertura delle altre superfici, ingrandite di Tail Scale; il carico della deriva e la sua forza laterale, disegnata di lato.)", Access.Twig);
        /* 20 */ outputs.AddLine("Force Vectors", "F",
            "Resultant lift L and drag D of each surface (wing, then Other Surfaces), drawn at its aerodynamic centre along the wind axes: length Scale * 4 * F / (q Sref) metres; the wing D is drawn 10 times longer, L and D of Other Surfaces Tail Scale times. The lift of a fin is its side force, positive to the right.\n(Risultanti L e D di ogni superficie, dal suo fuoco lungo gli assi vento: lunghe Scale * 4 * F / (q Sref) metri; la D dell'ala e disegnata 10 volte piu lunga, L e D delle altre superfici Tail Scale volte. La portanza della deriva e la sua forza laterale, positiva a destra.)", Access.Twig);
        /* 21 */ outputs.AddText("Surface Forces", "SF",
            "Lift, induced drag and drag of each surface in N and their totals, from the strips: F = q * sum(c_section * dArea).\n(Portanza, resistenza indotta e resistenza di ogni superficie in N, e i totali, dalle strisce.)", Access.Twig);
        /* 22 */ outputs.AddNumber("Body Moments", "Mb",
            "Aerodynamic moments of all the computed surfaces about the CG (Wind Frame origin), along the Body Frame axes, in N m: roll (positive right wing down), pitch (positive nose up), yaw (positive nose right). In a turn they include p, q, r.\n(Momenti aerodinamici di tutte le superfici calcolate attorno al baricentro, origine del Wind Frame, lungo gli assi del Body Frame, in N m: rollio positivo con l'ala destra in basso, beccheggio positivo a cabrare, imbardata positiva con il muso a destra. In virata comprendono p, q, r.)", Access.Twig);
        /* 23 */ outputs.AddLine("Resultant Forces", "R",
            "Resultant aerodynamic force of each surface (wing, then Other Surfaces), side force included, as VSPAERO gives it (sum of cx, cy, cz over the strips), drawn from the aerodynamic centre of the surface. Same scale as Force Vectors: Other Surfaces Tail Scale times longer.\n(Risultante aerodinamica di ogni superficie, forza laterale compresa, come la da VSPAERO, somma di cx, cy, cz sulle strisce, disegnata dal fuoco della superficie. Stessa scala di Force Vectors: le altre superfici Tail Scale volte piu lunghe.)", Access.Twig);
        /* 24 */ outputs.AddMesh("Resultant Tips", "RT",
            "Arrow heads of Resultant Forces and Force Vectors.\n(Punte delle frecce di Resultant Forces e di Force Vectors.)", Access.Twig);
        /* 25 */ outputs.AddLine("Weight Balance", "WB",
            "Total aerodynamic resultant R and weight W, both drawn from the CG at the scale of Force Vectors: in unpowered equilibrium they are equal and opposite. In a turn also the centripetal force Fc: in a steady turn R + W = Fc. Needs Earth Frame and Mass.\n(Risultante aerodinamica totale R e peso W, disegnati dal baricentro alla scala di Force Vectors: in equilibrio senza motore sono uguali e opposti. In virata anche la forza centripeta Fc: a regime R + W = Fc. Servono Earth Frame e Mass.)", Access.Twig);
        /* 26 */ outputs.AddMesh("Weight Balance Tips", "WBT",
            "Arrow heads of Weight Balance.\n(Punte delle frecce di Weight Balance.)", Access.Twig);
        /* 27 */ outputs.AddNumber("Residual Force", "dF",
            "R + W along the wind axes, in N: X along the velocity, Y right, Z down; in a turn minus the centripetal force. Zero = steady flight, straight or turning.\n(R + W lungo gli assi vento, in N: X lungo la velocita, Y a destra, Z in basso; in virata meno la forza centripeta. Zero = volo uniforme, rettilineo o in virata.)", Access.Twig);
        /* 28 */ outputs.AddMesh("Local Velocity Tips", "VlocT",
            "Arrow heads of Local Velocity. Only in a turn.\n(Punte delle frecce di Local Velocity. Solo in virata.)", Access.Twig);
        /* 29 */ outputs.AddLine("Moment Vectors", "M",
            "Aerodynamic moment about the CG of each surface (wing, then Other Surfaces), in a turn also that of p, q, r, and last their sum, drawn from the CG as double-headed arrows: the moment turns about the arrow with the right-hand rule. The largest is Moment Scale long. Sum zero = moment equilibrium: with R + W = 0 the flight is steady. No fuselage.\n(Momento aerodinamico attorno al baricentro di ogni superficie, ala e poi Other Surfaces, in virata anche quello di p, q, r, e per ultima la loro somma, disegnati dal baricentro con la doppia freccia: il momento gira attorno alla freccia con la regola della mano destra. Il piu grande e lungo Moment Scale. Somma nulla = equilibrio dei momenti: con R + W = 0 il volo e uniforme. Senza fusoliera.)", Access.Twig);
        /* 30 */ outputs.AddMesh("Moment Tips", "MT",
            "Double arrow heads of Moment Vectors.\n(Doppie punte delle frecce di Moment Vectors.)", Access.Twig);
        /* 31 */ outputs.AddGeneric("Strip Loads", "SLd",
            "Force and moment of every VSPAERO strip, of all the surfaces, for Wing Loads.\n(Forza e momento di ogni striscia di VSPAERO, di tutte le superfici, per Wing Loads.)");

        #endregion
    }

    #endregion

    #region Calcolo con VSPAERO, disegno del carico e delle forze

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura e controllo degli ingressi

        if (!accesso.GetItem(0, out object dato)) return;
        if (!AlaConProfili.Prova(dato, out AlaConProfili alaConProfili))
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition.");
            return;
        }

        DefinizioneAla ala = alaConProfili.Definizione;
        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Wing Definition", string.Join(" ", problemi));
            return;
        }

        if (!accesso.GetItem(1, out object datoCondizione)) return;
        if (datoCondizione is not CondizioneVolo condizione)
        {
            diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame (con Vinf).");
            return;
        }

        accesso.GetItem(2, out string cartellaOpenVsp);
        if (!accesso.GetItem(3, out string cartellaLavoro) || string.IsNullOrWhiteSpace(cartellaLavoro))
            cartellaLavoro = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", "VSPAERO");
        accesso.GetItem(4, out double scala);
        accesso.GetItem(5, out int strisce);
        accesso.GetItem(6, out bool esegui);
        accesso.GetItem(7, out bool stabilita);
        if (!accesso.GetItem(13, out double ingrandimentoCoda))
            ingrandimentoCoda = IngrandimentoPredefinito;
        else if (!(ingrandimentoCoda > 0.0))
        {
            diagnostica.Avviso("Tail Scale", $"Il fattore di disegno deve essere positivo: uso {IngrandimentoPredefinito:0}.");
            ingrandimentoCoda = IngrandimentoPredefinito;
        }
        if (accesso.GetItem(14, out double ingrandimentoVelocita) && !(ingrandimentoVelocita >= 0.0))
        {
            diagnostica.Avviso("Velocity Difference Scale", "Il fattore di disegno non puo essere negativo: uso 0, la scala fatta per la virata.");
            ingrandimentoVelocita = 0.0;
        }
        accesso.GetItem(17, out bool mostraSemiali);

        if (!accesso.GetItem(15, out double lunghezzaMomento))
            lunghezzaMomento = LunghezzaMomentoPredefinita;
        else if (!(lunghezzaMomento > 0.0))
        {
            diagnostica.Avviso("Moment Scale", $"La lunghezza deve essere positiva: uso {LunghezzaMomentoPredefinita:0} m.");
            lunghezzaMomento = LunghezzaMomentoPredefinita;
        }

        /* Altre superfici: piano orizzontale, deriva... nello stesso calcolo, nell'ordine dato. */
        List<DefinizioneAla> altre = [];
        if (accesso.GetIPears(8, out IPear[] datiAltre) && datiAltre is not null)
        {
            foreach (IPear datoAltra in datiAltre.Where(elemento => elemento is not null))
            {
                if (!AlaConProfili.Prova(datoAltra.Item, out AlaConProfili altra))
                {
                    diagnostica.Errore("Other Surfaces", "Serve l'uscita Wing Definition di Horizontal Tail, Vertical Tail o Wing Definition.");
                    return;
                }
                altre.Add(altra.Definizione);
            }
        }

        /* Terna su cui si danno i momenti: quella collegata, o la terna corpo con il datum orizzontale. */
        TernaRiferimento ternaCorpo = TerneVelivolo.Corpo();
        if (accesso.GetItem(9, out Plane pianoCorpo) && pianoCorpo.IsValid)
        {
            static Aeronautica.Geometria.Vettore3D Versore(Vector3d asse) => new(asse.X, asse.Y, asse.Z);
            ternaCorpo = new TernaRiferimento("Body", Versore(pianoCorpo.XAxis), Versore(pianoCorpo.YAxis), Versore(pianoCorpo.ZAxis));

            Point3d polo = CostruttoreAla.PuntoRhino(condizione.PoloMomenti);
            polo.Transform(UnitaDocumento.DaMetri());
            if (polo.DistanceTo(pianoCorpo.Origin) > 0.001 * UnitaDocumento.UnMetro())
                diagnostica.Avviso("Body Frame", "L'origine del Body Frame non e quella del Wind Frame: i momenti restano attorno all'origine del Wind Frame. Collega Flight Condition anche al Body Frame.");
        }

        /* Peso: direzione dalla terna terra, modulo dalla massa. Servono tutte e due. */
        Aeronautica.Geometria.Vettore3D? verticale = accesso.GetItem(10, out Plane pianoTerra) && pianoTerra.IsValid
            ? new Aeronautica.Geometria.Vettore3D(pianoTerra.ZAxis.X, pianoTerra.ZAxis.Y, pianoTerra.ZAxis.Z) : null;
        double? massa = accesso.GetItem(11, out double massaLetta) ? massaLetta : null;
        if (massa is <= 0.0)
        {
            diagnostica.Avviso("Mass", "La massa deve essere positiva: niente confronto con il peso.");
            massa = null;
        }
        else if (verticale is not null && massa is null)
            diagnostica.Avviso("Mass", "Earth Frame da la direzione del peso: collega anche Mass per confrontarlo con la risultante.");
        else if (verticale is null && massa is not null)
            diagnostica.Avviso("Earth Frame", "Con la massa serve anche Earth Frame, che da la direzione del peso.");

        /* Virata: con derapata nulla il rollio di Earth Frame decide la velocita angolare. Con derapata e una scivolata
           rettilinea, come nel bilancio delle forze. */
        string notaRollio = string.Empty;
        if (verticale is { } giuRhino)
        {
            Aeronautica.Geometria.Vettore3D giuCorpo = TerneVelivolo.DaRhinoACorpo(giuRhino);
            double rollioGradi = Math.Atan2(giuCorpo.Y, giuCorpo.Z) * 180.0 / Math.PI;
            if (Math.Abs(rollioGradi) >= VirataStazionaria.RollioMinimoGradi)
            {
                if (Math.Abs(condizione.DerapataGradi) >= 0.05)
                    notaRollio = "\r\n\r\nROLL WITH SIDESLIP / ROLLIO CON DERAPATA: straight sideslip, no p, q, r (turn: Beta 0) / scivolata rettilinea, senza p, q, r (virata: Beta 0)";
                else if (VirataStazionaria.DaAssetto(giuCorpo, condizione.VelocitaCorpo) is { } virataAssetto)
                    condizione = condizione with { Virata = virataAssetto };
                else
                    diagnostica.Avviso("Earth Frame", $"Rollio {rollioGradi:0.#} gradi: oltre {VirataStazionaria.RollioMassimoGradi:0} gradi, o con la traiettoria quasi verticale, la virata coordinata non si calcola. Momenti e bilancio sono senza rotazione.");
            }
        }

        #endregion

        #region Calcolo (o ultimo calcolo, se nulla e cambiato)

        string percorsoVsp3 = System.IO.Path.Combine(cartellaLavoro, "AirCoDe_VSPAERO.vsp3");
        string script = ScrittoreScriptVspAero.ScriviCaricoApertura(ala, condizione, percorsoVsp3, Math.Max(strisce, 2), calcolaDerivate: stabilita || condizione.InVirata, altreSuperfici: altre);

        List<DefinizioneAla> superfici = [ala, .. altre];

        /* La chiave comprende la cartella di OpenVSP (un errore dipende da quella) e i file dei profili. */
        string chiave = string.Join("\n", cartellaOpenVsp, EsecutoreVspScript.ImprontaProfili(superfici), script);
        (StatoCalcolo stato, CasoCalcolato? caso) = _calcoli.Chiedi(chiave, esegui,
            arresto => Calcola(script, cartellaOpenVsp, cartellaLavoro, percorsoVsp3, arresto), annullamento);

        if (caso is null)
        {
            diagnostica.Avviso("Run", stato == StatoCalcolo.Fermato
                ? "Calcolo VSPAERO fermato: Run e stato spento."
                : "Ala o condizioni cambiate: attiva Run per calcolare con VSPAERO.");
            return;
        }

        if (caso.Risultato is not RisultatoCaricoApertura risultatoTotale)
        {
            /* Il diario resta visibile anche quando il calcolo non riesce. */
            accesso.SetTwig(14, caso.Diario, null, null);
            diagnostica.Errore("VSPAERO", caso.Errore ?? "Calcolo non riuscito: vedi Log.");
            return;
        }

        double pressioneDinamica = condizione.Corrente.PressioneDinamica;

        /* Resistenza di profilo di XFOIL sulle strisce come le stampa VSPAERO: tutto quello che segue la comprende. */
        string sintesiProfili = string.Empty;
        if (IngressoPolariProfili.Leggi(accesso, 16, diagnostica) is { } polariProfili)
        {
            RiferimentiVspAero riferimenti = RiferimentiVspAero.Da(ala, condizione.PoloMomenti);
            CaricoConResistenza? conXfoil = ResistenzaProfilo.Applica(risultatoTotale, superfici, condizione, polariProfili);
            IngressoPolariProfili.Segnala(conXfoil?.Rapporto, diagnostica);
            if (conXfoil is { Rapporto.ConPolare: > 0 })
            {
                CoefficientiVspAero? prima = caso.Coefficienti;
                risultatoTotale = conXfoil.Carico;
                caso = caso with
                {
                    Coefficienti = prima?.ConVariazione(conXfoil.DeltaCD(riferimenti), conXfoil.DeltaCM(riferimenti)),
                    Derivate = caso.Derivate?.ConVariazione(conXfoil.DeltaCD(riferimenti), conXfoil.DeltaCF(riferimenti), conXfoil.DeltaCM(riferimenti)),
                };
                sintesiProfili = "\r\n\r\nPROFILE DRAG FROM XFOIL / RESISTENZA DI PROFILO DA XFOIL (strip by strip / striscia per striscia)\r\n"
                    + (prima is not null && caso.Coefficienti is { } dopo ? $"  VSPAERO -> XFOIL:  CDo {prima.CDo:F5} -> {dopo.CDo:F5}   CD {prima.CD:F5} -> {dopo.CD:F5}   L/D {prima.Efficienza:F1} -> {dopo.Efficienza:F1}\r\n" : "")
                    + conXfoil.Rapporto.Testo();
            }
        }

        if (risultatoTotale.PerSuperficie(superfici) is not { } parti)
        {
            accesso.SetTwig(14, caso.Diario, null, null);
            diagnostica.Errore("Other Surfaces",
                $"VSPAERO ha restituito le strisce di {risultatoTotale.Fogli.Count} superfici invece di {superfici.Sum(RisultatoCaricoApertura.FogliDi)}: non si possono attribuire con certezza. Vedi Log.");
            return;
        }

        /* Forze e momenti come li da VSPAERO: per la struttura contano quelli, non il disegno corretto. */
        accesso.SetItem(31, new Aeronautica.Strutture.CarichiVelivolo(condizione.PoloMomenti, pressioneDinamica, superfici, parti, massa, condizione.InVirata));

        /* Alle estremita e ai bordi delle superfici mobili le strisce di VSPAERO si correggono conservando
           la portanza (RisultatoCaricoApertura.Corretto).
           Con altre superfici il CLtot di VSPAERO e del velivolo: quello dell'ala si integra dalle sue strisce. */
        RisultatoCaricoApertura risultato = Corretto(parti[0], ala, diagnostica);
        if (altre.Count > 0 && risultato.Forze(pressioneDinamica) is { } forzeAla)
            risultato = risultato with { CL = forzeAla.Portanza / (pressioneDinamica * CaratteristicheAla.Calcola(ala).Superficie) };

        #endregion

        #region Disegno del carico, delle forze e scrittura delle uscite

        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala);
        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(ala);

        DisegnoCaricoApertura disegno = GeometriaCaricoApertura.Costruisci(
            sezioni,
            risultato,
            caratteristiche.CordaMediaAerodinamica,
            caratteristiche.Superficie,
            caratteristiche.Apertura,
            ala.Simmetrica,
            scala);

        /* Controllo: CL dalla somma di cl c sulle strisce, a partire dalla radice. */
        (double Y, double Carico)[] carichiStrisce =
            [.. risultato.Stazioni.Select((stazione, i) => (stazione.Y, disegno.CaricoNormalizzato[i] * caratteristiche.CordaMediaAerodinamica))];
        double clIntegrato = CaricoApertura.CoefficienteIntegrato(
            carichiStrisce,
            sezioni[0].BordoEntrata.Y,
            caratteristiche.Superficie);

        /* Il disegno e in metri: si porta nelle unita del documento. */
        Transform daMetri = UnitaDocumento.DaMetri();
        Line[] vettori = [.. disegno.Vettori.Select(linea => { linea.Transform(daMetri); return linea; })];
        Curve distribuzione = disegno.Distribuzione.DuplicateCurve();
        distribuzione.Transform(daMetri);
        Curve? ellittica = disegno.Ellittica?.DuplicateCurve();
        ellittica?.Transform(daMetri);

        Mesh nastro = disegno.Nastro.DuplicateMesh();
        nastro.Transform(daMetri);

        #region Altre superfici e risultanti L e D

        List<Curve> distribuzioniAltre = [];
        List<Line> vettoriForze = [], risultanti = [];
        List<Mesh> punteRisultanti = [];
        List<TextDot> etichetteForze = [];
        List<string> righeForze = [$"Forces by surface / forze per superficie (q = {pressioneDinamica:F1} Pa{(condizione.InVirata ? "; without p, q, r / senza p, q, r" : "")})"];
        double sommaPortanza = 0.0, sommaResistenza = 0.0, sommaClArea = 0.0;

        /* Direzioni nella terna OpenVSP (x verso coda, z in alto): D lungo la corrente relativa,
           L perpendicolare nel piano di simmetria. */
        double alfa = condizione.IncidenzaGradi * Math.PI / 180.0, beta = condizione.DerapataGradi * Math.PI / 180.0;
        Vector3d direzioneResistenza = CostruttoreAla.PuntoRhino(new Aeronautica.Geometria.Punto3D(Math.Cos(alfa) * Math.Cos(beta), -Math.Sin(beta), Math.Sin(alfa) * Math.Cos(beta)))
                              - CostruttoreAla.PuntoRhino(new Aeronautica.Geometria.Punto3D(0, 0, 0));
        Vector3d direzionePortanza = CostruttoreAla.PuntoRhino(new Aeronautica.Geometria.Punto3D(-Math.Sin(alfa), 0.0, Math.Cos(alfa)))
                              - CostruttoreAla.PuntoRhino(new Aeronautica.Geometria.Punto3D(0, 0, 0));
        /* Portanza della deriva: laterale, perpendicolare alla corrente, positiva a destra. */
        Aeronautica.Geometria.Vettore3D lateraleVsp = new(Math.Cos(alfa) * Math.Sin(beta), Math.Cos(beta), Math.Sin(alfa) * Math.Sin(beta));
        double superficieRiferimento = CaratteristicheAla.Calcola(ala).Superficie;
        double lunghezzaUnitaria = scala * 4.0 / (pressioneDinamica * superficieRiferimento) * UnitaDocumento.UnMetro();

        static string Volte(double fattore) => fattore == 1.0 ? "" : $" (x{fattore:0.##})";

        /* Nelle etichette il nome della superficie per intero: W da sola e anche il peso. */
        static string NomeDi(string pedice) => pedice switch { "W" => "ala", "H" => "stab", _ => "deriva" };

        /* Punta di una freccia di forza; niente punta se la freccia e troppo corta per vedersi. */
        void Punta(Point3d punta, Vector3d freccia, double massima)
        {
            if (freccia.Length > 0.001 * UnitaDocumento.UnMetro())
                punteRisultanti.Add(GeometriaTerne.Punta(punta, freccia, Math.Min(0.2 * freccia.Length, massima * UnitaDocumento.UnMetro())));
        }

        void Forze(string pedice, DefinizioneAla superficie, RisultatoCaricoApertura carico)
        {
            if (carico.Forze(pressioneDinamica) is not { } forze)
                return;

            sommaPortanza += forze.Portanza;
            sommaResistenza += forze.Resistenza;
            sommaClArea += forze.Portanza / pressioneDinamica;
            CaratteristicheAla caratteristicheSuperficie = CaratteristicheAla.Calcola(superficie);
            double cl = forze.Portanza / (pressioneDinamica * caratteristicheSuperficie.Superficie);
            righeForze.Add($"  {NomeDi(pedice),-6}: L {forze.Portanza,8:F1} N   D {forze.Resistenza,7:F2} N (Di {forze.ResistenzaIndotta:F2})   CL_s {cl:F4} on S {caratteristicheSuperficie.Superficie:F3} m2");

            Point3d fuoco = CostruttoreAla.PuntoRhino(CordaMediaAerodinamica.Calcola(CalcolatoreSezioniAla.Calcola(superficie), superficie.AsseApertura).CentroAerodinamico(superficie.Simmetrica));
            fuoco.Transform(daMetri);
            /* Coda e deriva portano molto meno dell'ala: a pari scala non si vedrebbero. La resistenza
               dell'ala e sempre ingrandita 10 volte. */
            double ingrandimento = pedice == "W" ? 1.0 : ingrandimentoCoda, ingrandimentoResistenza = pedice == "W" ? 10.0 : ingrandimentoCoda;
            /* Componente di una forza lungo un asse. */
            static double Lungo(Aeronautica.Geometria.Vettore3D asse, Aeronautica.Geometria.Vettore3D forza) => forza.X * asse.X + forza.Y * asse.Y + forza.Z * asse.Z;

            /* Sulla deriva la portanza e laterale: VSPAERO la mette nella forza (cx, cy, cz), non nel cl della striscia. */
            double portanza = forze.Portanza;
            Vector3d frecciaPortanza = direzionePortanza * (ingrandimento * portanza * lunghezzaUnitaria);
            if (pedice == "V" && carico.Risultante(pressioneDinamica) is { } forzaDeriva)
            {
                portanza = Lungo(lateraleVsp, forzaDeriva);
                frecciaPortanza = TerneVelivolo.DaVspARhino(lateraleVsp).AlVettore3d() * (ingrandimento * portanza * lunghezzaUnitaria);
                righeForze.Add($"     L lateral / laterale {portanza:F1} N   (+ right / a destra)");
            }
            Vector3d frecciaResistenza = direzioneResistenza * (ingrandimentoResistenza * forze.Resistenza * lunghezzaUnitaria);
            Point3d puntaPortanza = fuoco + frecciaPortanza, puntaResistenza = fuoco + frecciaResistenza;
            vettoriForze.Add(new Line(fuoco, puntaPortanza));
            vettoriForze.Add(new Line(fuoco, puntaResistenza));
            Punta(puntaPortanza, frecciaPortanza, 0.10);
            Punta(puntaResistenza, frecciaResistenza, 0.10);
            etichetteForze.Add(new TextDot($"L {NomeDi(pedice)} = {portanza:F0} N{Volte(ingrandimento)}", puntaPortanza));
            etichetteForze.Add(new TextDot($"D {NomeDi(pedice)} = {forze.Resistenza:F1} N{Volte(ingrandimentoResistenza)}", puntaResistenza));

            if (carico.Risultante(pressioneDinamica) is not { } risultante)
                return;

            Aeronautica.Geometria.Vettore3D inRhino = TerneVelivolo.DaVspARhino(risultante);
            righeForze.Add($"     R {risultante.Modulo:F1} N   body axes / assi corpo: X {Lungo(ternaCorpo.AsseX, inRhino):F1}  Y {Lungo(ternaCorpo.AsseY, inRhino):F1}  Z {Lungo(ternaCorpo.AsseZ, inRhino):F1} N");

            Vector3d freccia = inRhino.AlVettore3d() * (ingrandimento * lunghezzaUnitaria);
            if (freccia.Length <= 0.001 * UnitaDocumento.UnMetro())
                return;

            Point3d puntaRisultante = fuoco + freccia;
            risultanti.Add(new Line(fuoco, puntaRisultante));
            Punta(puntaRisultante, freccia, 0.15);
            etichetteForze.Add(new TextDot($"R {NomeDi(pedice)} = {risultante.Modulo:F0} N{Volte(ingrandimento)}", puntaRisultante));
        }

        Forze("W", ala, risultato);

        List<Line> vettoriTutti = [.. vettori];
        for (int k = 0; k < altre.Count; k++)
        {
            DefinizioneAla altra = altre[k];
            string pedice = Math.Abs(Math.Abs(altra.RotazioneXGradi) - 90.0) < 1.0 ? "V" : "H";
            RisultatoCaricoApertura caricoAltra = Corretto(parti[k + 1], altra, diagnostica);
            if (caricoAltra.Stazioni.Count == 0)
            {
                diagnostica.Avviso("Other Surfaces", $"{altra.Nome}: VSPAERO non ha restituito strisce per questa superficie.");
                continue;
            }

            Forze(pedice, altra, caricoAltra);

            /* Il disegno lavora in piano: la deriva si riporta in piano, si disegna e si rialza ruotandola
               attorno alla sua radice. Il suo carico e la forza laterale: nullo in volo simmetrico. */
            if (Math.Abs(altra.RotazioneXGradi) < 1.0)
            {
                DisegnaAltra(pedice, altra, caricoAltra, daMetri);
                continue;
            }

            var meta = parti[k + 1].InPiano(altra);
            if (meta.Count == 0)
                diagnostica.Avviso("Other Surfaces", $"{altra.Nome}: VSPAERO non ha stampato le forze delle strisce, il carico in apertura non si puo disegnare.");
            foreach ((DefinizioneAla inPiano, RisultatoCaricoApertura caricoInPiano, bool specchiata) in meta)
            {
                Point3d radice = CostruttoreAla.PuntoRhino(new Aeronautica.Geometria.Punto3D(0.0, altra.PosizioneRadice.Y, altra.PosizioneRadice.Z));
                Transform inPosizione = Transform.Translation((Vector3d)radice)
                    * Transform.Rotation(altra.RotazioneXGradi * Math.PI / 180.0, Vector3d.YAxis, Point3d.Origin);
                if (specchiata)
                    inPosizione = Transform.Mirror(Plane.WorldYZ) * inPosizione;
                DisegnaAltra(pedice, inPiano, Corretto(caricoInPiano, inPiano, diagnostica), daMetri * inPosizione);
            }
        }

        /* Carico in apertura di una superficie in piano, portato al suo posto. */
        void DisegnaAltra(string pedice, DefinizioneAla daDisegnare, RisultatoCaricoApertura caricoDisegnato, Transform inPosizione)
        {
            CaratteristicheAla caratteristicheAltra = CaratteristicheAla.Calcola(daDisegnare);
            double clAltra = (caricoDisegnato.Forze(pressioneDinamica)?.Portanza ?? 0.0) / (pressioneDinamica * caratteristicheAltra.Superficie);
            DisegnoCaricoApertura disegnoAltra = GeometriaCaricoApertura.Costruisci(
                CalcolatoreSezioniAla.Calcola(daDisegnare), caricoDisegnato with { CL = clAltra },
                caratteristicheAltra.CordaMediaAerodinamica, caratteristicheAltra.Superficie, caratteristicheAltra.Apertura, daDisegnare.Simmetrica, scala * ingrandimentoCoda);

            vettoriTutti.AddRange(disegnoAltra.Vettori.Select(linea => { linea.Transform(inPosizione); return linea; }));
            Curve curva = disegnoAltra.Distribuzione.DuplicateCurve();
            curva.Transform(inPosizione);
            distribuzioniAltre.Add(curva);
            etichetteForze.Add(new TextDot($"cl*c {NomeDi(pedice)}{Volte(ingrandimentoCoda)}", curva.PointAtNormalizedLength(0.75)));
            Mesh nastroAltra = disegnoAltra.Nastro.DuplicateMesh();
            nastroAltra.Transform(inPosizione);
            nastro.Append(nastroAltra);
        }

        righeForze.Add($"  Total / totale: L {sommaPortanza:F1} N   D {sommaResistenza:F2} N   CL = sum(cl dA)/Sref = {sommaClArea / superficieRiferimento:F4} (VSPAERO CLtot {risultatoTotale.CL:F4})");
        vettori = [.. vettoriTutti];

        #endregion

        accesso.SetTwig(0, vettori, null, null);
        accesso.SetItem(1, distribuzione);
        var nastri = GeometriaCaricoApertura.PerColore(nastro);
        accesso.SetTwig(2, [.. nastri.Select(pezzo => pezzo.Mesh)], [.. nastri.Select(pezzo => MetaData.Empty.ConColore(pezzo.Colore, OpacitaNastro))], null);
        if (ellittica is not null)
            accesso.SetItem(3, ellittica);
        accesso.SetItem(4, risultato.CL);
        accesso.SetItem(5, clIntegrato);
        accesso.SetTwig(6, [.. risultato.Stazioni.Select(stazione => stazione.Y)], null, null);
        accesso.SetTwig(7, [.. risultato.Stazioni.Select(stazione => stazione.Cl)], null, null);
        accesso.SetTwig(8, [.. risultato.Stazioni.Select(stazione => stazione.Cdi)], null, null);
        accesso.SetTwig(9, [.. disegno.CaricoNormalizzato], null, null);

        #region Centro di pressione e fuoco


        Aeronautica.Geometria.Punto3D fuocoVsp = CordaMediaAerodinamica.Calcola(sezioni, ala.AsseApertura).CentroAerodinamico(ala.Simmetrica);

        Point3d fuoco = CostruttoreAla.PuntoRhino(fuocoVsp);
        fuoco.Transform(daMetri);
        List<TextDot> etichette = [new TextDot("AC", fuoco)];

        /* Tutte le superfici insieme, poi le due semiali, ognuna dalle sue strisce come le stampa VSPAERO: con gli
           alettoni deflessi i due punti non sono simmetrici. */
        double yRadice = Math.Abs(sezioni[0].BordoEntrata.Y), yEstremita = Math.Abs(sezioni[^1].BordoEntrata.Y);
        List<CentroCalcolato> centri = [new("CP", risultatoTotale.CentroPressione(condizione.PoloMomenti), -yEstremita, yEstremita)];
        if (ala.Simmetrica)
        {
            centri.Add(new("CP dx", parti[0].Semiala(destra: true).CentroPressione(condizione.PoloMomenti), yRadice, yEstremita));
            centri.Add(new("CP sx", parti[0].Semiala(destra: false).CentroPressione(condizione.PoloMomenti), -yEstremita, -yRadice));
        }

        /* Di solito basta il centro complessivo, il primo. Un centro fuori dalla sua semiala non si disegna: sarebbe un
           punto nell'aria. La sintesi dice dove cade. */
        List<Point3d> centriPressione = [];
        foreach (CentroCalcolato centro in centri.Take(mostraSemiali ? centri.Count : 1).Where(centro => centro.Dentro))
        {
            Point3d punto = CostruttoreAla.PuntoRhino(centro.Punto!.Value);
            punto.Transform(daMetri);
            centriPressione.Add(punto);
            etichette.Add(new TextDot(centro.Nome, punto));
        }
        Point3d puntoEtichettaCL = fuoco + Vector3d.ZAxis * (0.25 * scala * UnitaDocumento.UnMetro());
        etichette.Add(new TextDot($"CL = {risultato.CL:F3}", puntoEtichettaCL));

        /* Etichette delle due distribuzioni, sulla semiala destra (le polilinee vanno da -y a +y):
           a 3/4 della lunghezza per la curva di VSPAERO, a 2/3 per l'ellisse, cosi non si sovrappongono. */
        etichette.Add(new TextDot("cl*c", distribuzione.PointAtNormalizedLength(0.75)));
        if (ellittica is not null)
            etichette.Add(new TextDot("Elliptic (same CL)", ellittica.PointAtNormalizedLength(0.62)));

        #endregion

        DatiSintesi dati = new(risultato, caso.Coefficienti, caratteristiche, condizione, fuocoVsp.X, centri, [.. superfici.Select(superficie => superficie.Nome)]);
        double cordaMomenti = risultato.CordaRiferimento ?? caratteristiche.Superficie / caratteristiche.Apertura;
        double pressionePerSuperficie = pressioneDinamica * caratteristiche.Superficie;

        /* In virata: quanto cambiano forza e momento per p, q, r. bref = apertura dell'ala, cref = quella passata a VSPAERO
           (RefFlag = 0, RiferimentiVspAero.Da) e riletta dal diario ("Setting Cref to: ..."). */
        Aeronautica.Geometria.Vettore3D adimensionali = condizione.InVirata
            ? condizione.Virata!.VelocitaAngolariAdimensionali(condizione.Corrente.Vinf, caratteristiche.Apertura, cordaMomenti) : default;
        (Aeronautica.Geometria.Vettore3D Forza, Aeronautica.Geometria.Vettore3D Momento)? incrementi =
            condizione.InVirata ? caso.Derivate?.IncrementiVirata(adimensionali) : null;

        string sintesiVirata = ScriviVirata(accesso, diagnostica, caso.Derivate, condizione, adimensionali, risultato, sezioni, caratteristiche, scala, ingrandimentoVelocita, daMetri, out TextDot[] etichetteVelocita);
        string sintesiStabilita = stabilita ? SintesiStabilita(diagnostica, caso.Derivate, condizione, risultato, caratteristiche) : string.Empty;

        string sintesiMomenti = string.Empty;
        if (caso.Coefficienti?.Momenti(pressioneDinamica, caratteristiche.Superficie, caratteristiche.Apertura, cordaMomenti, ternaCorpo) is { } momentiBase)
        {
            Aeronautica.Geometria.Vettore3D momenti = momentiBase;
            if (incrementi is { } conRotazione)
            {
                CoefficientiVspAero inVirata = caso.Coefficienti with
                {
                    CmX = caso.Coefficienti.CmX + conRotazione.Momento.X,
                    Cm = caso.Coefficienti.Cm + conRotazione.Momento.Y,
                    CmZ = caso.Coefficienti.CmZ + conRotazione.Momento.Z,
                };
                momenti = inVirata.Momenti(pressioneDinamica, caratteristiche.Superficie, caratteristiche.Apertura, cordaMomenti, ternaCorpo)!.Value;
            }
            accesso.SetTwig(22, new[] { momenti.X, momenti.Y, momenti.Z }, null, null);
            sintesiMomenti = SintesiMomenti(momenti, incrementi is null ? null : momentiBase, pressionePerSuperficie, caratteristiche.Apertura, cordaMomenti, condizione);
        }

        #region Momenti di ogni superficie e loro somma

        /* Dalle strisce come le stampa VSPAERO, attorno al polo del calcolo (il baricentro). In virata si aggiunge
           il momento dovuto a p, q, r: la somma e la stessa di Body Moments. */
        List<(string Nome, Vector3d Momento)> contributi = [];
        int derive = 0, stabilizzatori = 0;
        for (int k = 0; k < superfici.Count; k++)
        {
            if (parti[k].Momento(pressioneDinamica) is not { } momentoSuperficie)
            {
                contributi.Clear();
                diagnostica.Avviso("Moment Vectors", "VSPAERO non ha stampato i momenti delle strisce: i vettori momento non si disegnano. Vedi Log.");
                break;
            }
            bool verticaleK = Math.Abs(Math.Abs(superfici[k].RotazioneXGradi) - 90.0) < 1.0;
            string nome = k == 0 ? NomeDi("W") : verticaleK ? NomeDi("V") + (derive++ > 0 ? $" {derive}" : "") : NomeDi("H") + (stabilizzatori++ > 0 ? $" {stabilizzatori}" : "");
            contributi.Add((nome, TerneVelivolo.DaVspARhino(momentoSuperficie).AlVettore3d()));
        }
        if (contributi.Count > 0)
        {
            if (incrementi is { Momento: var daRotazione })
                contributi.Add(("p,q,r", TerneVelivolo.DaVspARhino(new Aeronautica.Geometria.Vettore3D(
                    pressionePerSuperficie * caratteristiche.Apertura * daRotazione.X,
                    pressionePerSuperficie * cordaMomenti * daRotazione.Y,
                    pressionePerSuperficie * caratteristiche.Apertura * daRotazione.Z)).AlVettore3d()));
            Vector3d somma = contributi.Aggregate(Vector3d.Zero, (parziale, contributo) => parziale + contributo.Momento);
            contributi.Add(("totale", somma));
            sintesiMomenti += SintesiContributi(contributi, ternaCorpo);

            Point3d baricentro = CostruttoreAla.PuntoRhino(condizione.PoloMomenti);
            baricentro.Transform(daMetri);
            double massimo = contributi.Max(contributo => contributo.Momento.Length);
            double metriPerNewtonMetro = massimo > 0.0 ? lunghezzaMomento * UnitaDocumento.UnMetro() / massimo : 0.0;
            List<Line> lineeMomenti = [];
            List<Mesh> punteMomenti = [];
            foreach ((string nome, Vector3d momento) in contributi)
            {
                Vector3d freccia = momento * metriPerNewtonMetro;
                bool visibile = freccia.Length > 0.02 * lunghezzaMomento * UnitaDocumento.UnMetro();
                if (visibile)
                {
                    lineeMomenti.Add(new Line(baricentro, baricentro + freccia));
                    punteMomenti.Add(GeometriaTerne.PuntaDoppia(baricentro + freccia, freccia, Math.Min(0.15 * freccia.Length, 0.15 * UnitaDocumento.UnMetro())));
                }
                /* I momenti troppo piccoli per vedersi restano nella sintesi; la somma ha sempre l'etichetta, anche nulla. */
                if (visibile || nome == "totale")
                    etichetteForze.Add(new TextDot($"M {nome} = {momento.Length:F0} N m", baricentro + freccia));
            }
            accesso.SetTwig(29, [.. lineeMomenti], null, null);
            accesso.SetTwig(30, [.. punteMomenti], null, null);
        }

        #endregion

        #region Risultante e peso

        string sintesiPeso = string.Empty;
        if (verticale is { } giu && massa is double massaVelivolo)
        {
            /* Tutte le strisce di VSPAERO, prima delle correzioni del disegno: la somma e la sua CFxtot, CFytot, CFztot. */
            if (risultatoTotale.Risultante(pressioneDinamica) is { } senzaRotazione
                && (senzaRotazione + (incrementi?.Forza ?? default) * pressionePerSuperficie) is var totale
                && BilancioForze.Calcola(TerneVelivolo.DaVspARhino(totale), giu, massaVelivolo, condizione) is { } bilancio)
            {
                Point3d baricentro = CostruttoreAla.PuntoRhino(condizione.PoloMomenti);
                baricentro.Transform(daMetri);
                List<Line> linee = [];
                List<Mesh> punte = [];
                List<(string Nome, Vector3d Forza)> forze =
                [
                    ("R totale", TerneVelivolo.DaVspARhino(totale).AlVettore3d()),
                    ("Peso", giu.AlVettore3d() * (bilancio.Peso / giu.Modulo)),
                ];
                if (bilancio.Centripeta.Modulo > 0.0)
                    forze.Add(("Fc", bilancio.Centripeta.AlVettore3d()));
                foreach ((string nome, Vector3d forza) in forze)
                {
                    Vector3d freccia = forza * lunghezzaUnitaria;
                    Point3d vertice = baricentro + freccia;
                    linee.Add(new Line(baricentro, vertice));
                    punte.Add(GeometriaTerne.Punta(vertice, freccia, Math.Min(0.2 * freccia.Length, 0.15 * UnitaDocumento.UnMetro())));
                    etichetteForze.Add(new TextDot($"{nome} = {forza.Length:F0} N", vertice));
                }

                accesso.SetTwig(25, [.. linee], null, null);
                accesso.SetTwig(26, [.. punte], null, null);
                accesso.SetTwig(27, new[] { bilancio.Residuo.X, bilancio.Residuo.Y, bilancio.Residuo.Z }, null, null);
                sintesiPeso = SintesiPeso(bilancio, massaVelivolo, condizione, incrementi is not null);
            }
            else
                diagnostica.Avviso("Earth Frame", "Risultante di VSPAERO non disponibile: niente confronto con il peso. Vedi Log.");
        }

        #endregion

        accesso.SetItem(10, Sintesi(dati) + sintesiProfili + notaRollio + sintesiMomenti + sintesiPeso + sintesiStabilita + sintesiVirata + "\r\n" + string.Join("\r\n", righeForze));
        accesso.SetTwig(11, [.. centriPressione], null, null);
        accesso.SetItem(12, fuoco);
        Etichette.Scrivi(accesso, 13, [.. etichette, .. etichetteForze, .. etichetteVelocita], null, Etichette.LeggiAltezza(accesso, 12, diagnostica), etichetteVelocita.Length);
        accesso.SetTwig(19, [.. distribuzioniAltre], null, null);
        accesso.SetTwig(20, [.. vettoriForze], null, null);
        accesso.SetTwig(21, [.. righeForze], null, null);
        accesso.SetTwig(23, [.. risultanti], null, null);
        accesso.SetTwig(24, [.. punteRisultanti], null, null);
        accesso.SetTwig(14, caso.Diario, null, null);

        if (Math.Abs(clIntegrato - risultato.CL) > 0.02 * Math.Abs(risultato.CL))
            diagnostica.Avviso("CL Integrated", $"CL integrato {clIntegrato:F4} e CL di VSPAERO {risultato.CL:F4} differiscono piu del 2%: controllare.");

        #endregion
    }

    #endregion

    #region Correzione del carico ai bordi delle superfici mobili

    /// <summary>
    /// Carico corretto di una superficie (<see cref="RisultatoCaricoApertura.Corretto"/>), con un avviso se
    /// restano strisce che non coprono tutta la corda.
    /// </summary>
    private static RisultatoCaricoApertura Corretto(RisultatoCaricoApertura carico, DefinizioneAla superficie, IDiagnostica diagnostica)
    {
        RisultatoCaricoApertura corretto = carico.Corretto(superficie, out int troncate);
        if (troncate > 0)
            diagnostica.Avviso("Lift Distribution",
                $"{superficie.Nome}: {troncate} strisce di VSPAERO non coprono tutta la corda e il loro carico non e attendibile (il totale lo e). Cambia Span Strips o i bordi delle superfici mobili.");
        return corretto;
    }

    #endregion

    #region Esecuzione di VSPAERO

    /// <summary>
    /// Scrive lo script, lo esegue e legge i risultati.
    /// </summary>
    /// <remarks>
    /// Input: testo dello script, cartella di OpenVSP, cartella di lavoro, percorso del modello, gettone che
    /// ferma il calcolo. Output: il caso calcolato, con Errore e diario se non e riuscito.
    /// Gira in secondo piano (<see cref="GestoreCalcoli{T}"/>): non tocca il componente.
    /// </remarks>
    private static CasoCalcolato Calcola(string script, string cartellaOpenVsp, string cartellaLavoro, string percorsoVsp3, CancellationToken arresto)
    {
        string percorsoScript = System.IO.Path.Combine(cartellaLavoro, "AirCoDe_VSPAERO.vspscript");
        string percorsoPolare = System.IO.Path.Combine(cartellaLavoro, "AirCoDe_VSPAERO.polar");

        (EsitoVspScript esito, string? testoPolare) = EsecutoreVspScript.ScriviEdEsegui(cartellaOpenVsp, percorsoScript, script, percorsoVsp3, percorsoPolare, 600, arresto);

        List<string> diario = [$"Script: {percorsoScript}"];
        diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        RisultatoCaricoApertura? risultato = esito.Riuscita ? LettoreUscitaVspAero.Leggi(esito.Uscita) : null;
        if (risultato is null)
            return new CasoCalcolato(null, null, null, [.. diario], esito.Riuscita
                ? "VSPAERO non ha restituito CL e carico: vedi Log."
                : $"vspscript non e riuscito (codice {esito.CodiceUscita}): {diario.LastOrDefault()}");

        /* Coefficienti globali dal .polar che VSPAERO scrive accanto al modello. */
        CoefficientiVspAero? coefficienti = testoPolare is null ? null : LettorePolareVspAero.Leggi(testoPolare);
        if (coefficienti is null)
            diario.Add($"Polare non letta: {percorsoPolare}");

        /* Derivate di stabilita: ci sono solo se lo script le ha chieste (Stability, o condizione in virata). */
        return new CasoCalcolato(risultato, coefficienti, DerivateStabilitaVspAero.Leggi(esito.Uscita), [.. diario], null);
    }

    #endregion

    #region Velocita locali e coefficienti in virata

    /// <summary>
    /// Uscite della virata: coefficienti in virata, velocita e incidenze locali; restituisce il testo per la sintesi.
    /// </summary>
    /// <remarks>
    /// Input: condizione di volo (con o senza virata), velocita angolari adimensionali, risultato, sezioni, caratteristiche dell'ala, scala
    /// in metri, ingrandimento delle differenze di velocita (0 = scala della virata), trasformazione metri -> documento. Output: uscite 15-18 e 28, righe di sintesi, e in virata le etichette
    /// con la velocita in m/s della prima e dell'ultima striscia dell'ala.
    /// Le velocita locali si calcolano sempre (in volo rettilineo sono tutte uguali a V); i coefficienti in
    /// virata solo con la virata e le derivate di VSPAERO.
    /// </remarks>
    private string ScriviVirata(IDataAccess accesso, IDiagnostica diagnostica, DerivateStabilitaVspAero? derivate, CondizioneVolo condizione, Aeronautica.Geometria.Vettore3D adimensionali,
        RisultatoCaricoApertura risultato, IReadOnlyList<SezioneAla> sezioni, CaratteristicheAla caratteristiche,
        double scala, double ingrandimentoVelocita, Transform daMetri, out TextDot[] etichetteVelocita)
    {
        #region Velocita locali (cinematica del corpo rigido)

        etichetteVelocita = [];
        double velocita = condizione.Corrente.Vinf;
        List<Line> vettori = [];
        List<double> moduli = [];
        List<double> incidenze = [];
        List<(Point3d Inizio, Vector3d Velocita)> punti = [];
        foreach (StazioneCarico stazione in risultato.Stazioni)
        {
            Aeronautica.Geometria.Punto3D quartoCorda = CaricoApertura.Stazione(sezioni, stazione.Y).QuartoCorda;
            Aeronautica.Geometria.Vettore3D velocitaPunto = VelocitaLocali.VelocitaPuntoCorpo(condizione, quartoCorda);
            moduli.Add(velocitaPunto.Modulo);
            incidenze.Add(VelocitaLocali.IncidenzaCinematica(velocitaPunto) * 180.0 / Math.PI);
            punti.Add((CostruttoreAla.PuntoRhino(quartoCorda), Aeronautica.Riferimenti.TerneVelivolo.DaCorpoARhino(velocitaPunto).AlVettore3d()));
        }

        /* Freccia in metri nella terna di Rhino, nella direzione vera, poi nel documento. Fra le due estremita la velocita
           cambia di pochi centesimi: a lunghezze vere le frecce sembrano uguali. Con ingrandimento 0 la lunghezza va da un
           quarto (la piu lenta) a tutta (la piu veloce); altrimenti le differenze da V si ingrandiscono, mai oltre meta freccia. */
        double minima = moduli.DefaultIfEmpty(velocita).Min(), massima = moduli.DefaultIfEmpty(velocita).Max();
        double scarto = Math.Max(massima - velocita, velocita - minima);
        double ingrandimento = scarto > 0.0 ? Math.Min(ingrandimentoVelocita, Math.Max(1.0, 0.5 * velocita / scarto)) : ingrandimentoVelocita;
        double Frazione(double modulo) => massima - minima > 1e-6 * velocita ? (modulo - minima) / (massima - minima) : 1.0;
        for (int i = 0; i < punti.Count; i++)
        {
            double lunghezza = ingrandimentoVelocita == 0.0
                ? LunghezzaVelocita * (0.25 + 0.75 * Frazione(moduli[i]))
                : LunghezzaVelocita * (1.0 + ingrandimento * (moduli[i] / velocita - 1.0)) / (1.0 + ingrandimento * (massima / velocita - 1.0));
            Vector3d direzione = punti[i].Velocita;
            direzione.Unitize();
            Line freccia = new(punti[i].Inizio, punti[i].Inizio + direzione * (scala * lunghezza));
            freccia.Transform(daMetri);
            vettori.Add(freccia);
        }

        /* In volo rettilineo la velocita e la stessa ovunque: tante linee uguali davanti all'ala, solo ingombro. */
        if (condizione.InVirata && vettori.Count > 0)
        {
            MetaData[] colori = [.. moduli.Select(modulo => MetaData.Empty.ConColore(GeometriaCaricoApertura.ColoreScala(Frazione(modulo))))];
            accesso.SetTwig(16, [.. vettori], colori, null);
            accesso.SetTwig(28, [.. vettori.Select(freccia => GeometriaTerne.Punta(freccia.To, freccia.Direction, Math.Min(0.15 * freccia.Length, 0.10 * UnitaDocumento.UnMetro())))], colori, null);
            etichetteVelocita = [new TextDot(Etichetta(moduli[0]), vettori[0].To), new TextDot(Etichetta(moduli[^1]), vettori[^1].To)];
            string Etichetta(double modulo) => $"V = {modulo:F1} m/s ({modulo - velocita:+0.00;-0.00;0.00}{(ingrandimento > 1.0 ? $", x{ingrandimento:0.#}" : string.Empty)})";
        }
        accesso.SetTwig(17, [.. moduli], null, null);
        accesso.SetTwig(18, [.. incidenze], null, null);

        #endregion

        if (condizione.Virata is not VirataStazionaria virata || !condizione.InVirata)
            return string.Empty;

        #region Coefficienti in virata (derivate di stabilita)

        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.AppendLine();
        testo.AppendLine("TURN / VIRATA (coordinated, from the Earth Frame roll / coordinata, dal rollio di Earth Frame)");
        double raggio = virata.Raggio(virata.VelocitaOrizzontale(condizione.VelocitaCorpo));
        testo.AppendLine($"  Roll {virata.RollioRadianti * 180.0 / Math.PI:F1} deg, {(raggio > 0.0 ? "right / destra" : "left / sinistra")}   radius / raggio {Math.Abs(raggio):F0} m   360 deg in {virata.Periodo:F1} s   n {virata.FattoreCarico(condizione.VelocitaCorpo):F3}");
        Aeronautica.Geometria.Vettore3D omega = virata.VelocitaAngolareCorpo * (180.0 / Math.PI);
        testo.AppendLine($"  p {omega.X:F2}   q {omega.Y:F2}   r {omega.Z:F2} deg/s");
        testo.AppendLine("  VSPAERO stability derivatives, linear / derivate di stabilita di VSPAERO, lineare:");

        if (derivate is null || !derivate.Completa)
        {
            diagnostica.Avviso("Turn", "VSPAERO non ha restituito le derivate rispetto a p, q, r: vedi il diario (righe AIRCODE;STAB).");
            testo.Append("  Stability derivatives not read / derivate non lette: see Log");
            return testo.ToString();
        }

        double[] coefficienti = [.. DerivateStabilitaVspAero.CoefficientiVirata.Select(nome => derivate.InVirata(nome, adimensionali)!.Value)];
        accesso.SetTwig(15, coefficienti, null, null);

        double pressionePerSuperficie = condizione.Corrente.PressioneDinamica * caratteristiche.Superficie;
        double baseCL = derivate.Valore("CL", "Total")!.Value;
        double baseCD = derivate.Valore("CD", "Total")!.Value;
        testo.AppendLine($"  p^ = pb/2V {adimensionali.X:F5}   q^ = qc/2V {adimensionali.Y:F5}   r^ = rb/2V {adimensionali.Z:F5}");
        testo.AppendLine($"  CL  {baseCL:F4} -> {coefficienti[0]:F4}    L {pressionePerSuperficie * coefficienti[0]:F0} N");
        testo.AppendLine($"  CD  {baseCD:F5} -> {coefficienti[1]:F5}    D {pressionePerSuperficie * coefficienti[1]:F1} N");
        testo.AppendLine($"  CS  {coefficienti[2]:F5}   Cl {coefficienti[3]:F5}   Cm {coefficienti[4]:F5}   Cn {coefficienti[5]:F5}");
        testo.Append($"  Cl_p {derivate.Valore("CMl", "p"):F4}  Cn_r {derivate.Valore("CMn", "r"):F4}  Cm_q {derivate.Valore("CMm", "q"):F4}  (damping / smorzamento)");

        #endregion

        return testo.ToString();
    }

    #endregion

    #region Testo di sintesi del calcolo

    /// <summary>
    /// Righe di sintesi delle derivate di stabilita longitudinali (ingresso Stability).
    /// </summary>
    /// <remarks>
    /// Input: diagnostica, condizione di volo (polo = Xcg), risultato (cref), caratteristiche dell'ala.
    /// Output: testo con CL_alpha, Cm_alpha, Cm_q, punto neutro X_np [m, terna OpenVSP] e margine
    /// statico SM [frazione di cref] come li scrive VSPAERO nel .stab; avviso se mancano.
    /// </remarks>
    private string SintesiStabilita(IDiagnostica diagnostica, DerivateStabilitaVspAero? derivate, CondizioneVolo condizione, RisultatoCaricoApertura risultato, CaratteristicheAla caratteristiche)
    {
        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.AppendLine();
        testo.AppendLine("STABILITY / STABILITA (VSPAERO -stab, about the moment ref. / attorno al polo)");
        if (derivate is null)
        {
            diagnostica.Avviso("Stability", "VSPAERO non ha restituito le derivate di stabilita: vedi il diario (righe AIRCODE;STAB).");
            testo.Append("  Stability derivatives not read / derivate non lette: see Log");
            return testo.ToString();
        }

        double cordaRiferimento = risultato.CordaRiferimento ?? caratteristiche.Superficie / caratteristiche.Apertura;
        testo.AppendLine($"  CL_alpha {derivate.Valore("CL", "Alpha"):F4} /rad   Cm_alpha {derivate.Valore("CMm", "Alpha"):F4} /rad   Cm_q {derivate.Valore("CMm", "q"):F4}");
        derivate.Valori.TryGetValue(DerivateStabilitaVspAero.NomePuntoNeutro, out double xNeutro);
        derivate.Valori.TryGetValue(DerivateStabilitaVspAero.NomeMargineStatico, out double margine);
        testo.Append($"  X_np {xNeutro:F4} m (VSP axes)   SM {margine:F4} cref ({margine:0.0%})   x_CG {condizione.PoloMomenti.X:F4} m   cref {cordaRiferimento:F4} m");
        return testo.ToString();
    }

    /// <summary>Dati che entrano nella sintesi: risultati, geometria, fuoco e centro di pressione (terna OpenVSP, metri).</summary>
    private sealed record DatiSintesi(
        RisultatoCaricoApertura Carico,
        CoefficientiVspAero? Coefficienti,
        CaratteristicheAla Ala,
        CondizioneVolo Condizione,
        double XFuoco,
        IReadOnlyList<CentroCalcolato> CentriPressione,
        IReadOnlyList<string> Superfici);

    /// <summary>
    /// Centro di pressione di tutte le superfici ("CP") o di una semiala, con i limiti in apertura fra cui ha senso disegnarlo.
    /// </summary>
    /// <remarks>Punto in metri, terna OpenVSP; null se il carico verso l'alto e quello verso il basso si annullano.</remarks>
    private sealed record CentroCalcolato(string Nome, Aeronautica.Geometria.Punto3D? Punto, double YMinima, double YMassima)
    {
        /// <summary>Vero se il punto c'e e cade fra i suoi limiti.</summary>
        public bool Dentro => Punto is { } punto && punto.Y >= YMinima && punto.Y <= YMassima;
    }

    /// <summary>
    /// Righe di sintesi del confronto fra risultante aerodinamica e peso.
    /// </summary>
    /// <remarks>
    /// Input: bilancio, massa [kg], condizione di volo, vero se la risultante comprende p, q, r. Output: testo. In virata
    /// dal residuo e tolta la forza centripeta; assetto e velocita di planata non si danno.
    /// </remarks>
    private static string SintesiPeso(BilancioForze bilancio, double massa, CondizioneVolo condizione, bool conRotazione)
    {
        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.AppendLine();
        testo.AppendLine("WEIGHT BALANCE / RISULTANTE E PESO (no engine, no fuselage / senza motore ne fusoliera)");
        testo.AppendLine($"  R {bilancio.Risultante:F1} N   W {bilancio.Peso:F1} N ({massa:F1} kg)   R/W {bilancio.Risultante / bilancio.Peso:F3}");
        testo.AppendLine($"  Flight path / rampa  {bilancio.RampaGradi:F2} deg  (+ climb / salita)");
        if (condizione.InVirata)
        {
            testo.AppendLine($"  Centripetal force / forza centripeta Fc = m omega x V: {bilancio.Centripeta.Modulo:F1} N");
            testo.AppendLine($"  R + W - Fc, wind axes / assi vento:  X {bilancio.Residuo.X:F1}   Y {bilancio.Residuo.Y:F1}   Z {bilancio.Residuo.Z:F1} N  (0 = steady turn / virata stazionaria)");
            testo.Append(conRotazione
                ? "  X: speed up / down (accelera, + avanti)   Z: + sinks, - rises / + scende, - sale. R includes / comprende p, q, r."
                : "  R without p, q, r: derivatives not read / R senza p, q, r: derivate non lette.");
            return testo.ToString();
        }

        testo.Append($"  R + W, wind axes / assi vento:  X {bilancio.Residuo.X:F1}   Y {bilancio.Residuo.Y:F1}   Z {bilancio.Residuo.Z:F1} N  (0 = equilibrium / equilibrio)");

        testo.AppendLine();
        testo.AppendLine("  Steady glide at this AoA and Beta / planata uniforme a questa incidenza e derapata:");
        testo.AppendLine($"    Earth Frame Pitch {bilancio.BeccheggioEquilibrioGradi:F2} deg   Roll {bilancio.RollioEquilibrioGradi:F2} deg   flight path / rampa {bilancio.RampaEquilibrioGradi:F2} deg");
        testo.AppendLine($"    Vinf {bilancio.VelocitaEquilibrio:F2} m/s ({bilancio.VelocitaEquilibrio * 3.6:F1} km/h)");
        testo.Append("    Forces only: full equilibrium also needs zero moments. / Solo forze: per l'equilibrio completo servono anche momenti nulli.");
        return testo.ToString();
    }

    /// <summary>
    /// Righe di sintesi dei momenti attorno al baricentro, in assi corpo.
    /// </summary>
    /// <remarks>
    /// Input: rollio, beccheggio, imbardata [N m], gli stessi senza p, q, r (null in volo rettilineo o senza derivate),
    /// q S [N], bref e cref [m], condizione di volo. Output: testo.
    /// In virata, quando le derivate ci sono, i momenti comprendono p, q, r e si dice quanto viene dalla rotazione. Non c'e la
    /// coppia d'inerzia omega x (I omega), che chiede i momenti d'inerzia del velivolo.
    /// </remarks>
    private static string SintesiMomenti(Aeronautica.Geometria.Vettore3D momenti, Aeronautica.Geometria.Vettore3D? senzaRotazione, double pressionePerSuperficie, double apertura, double corda, CondizioneVolo condizione)
    {
        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.AppendLine();
        testo.AppendLine($"MOMENTS, BODY AXES / MOMENTI IN ASSI CORPO (about / attorno: {NomePolo(condizione)}{(!condizione.InVirata ? "" : senzaRotazione is null ? "; without p, q, r / senza p, q, r" : "; with p, q, r / con p, q, r")})");
        testo.AppendLine($"  Roll  / rollio      {momenti.X,9:F1} N m   Cl {momenti.X / (pressionePerSuperficie * apertura):F5}  (+ right wing down / ala destra in basso)");
        testo.AppendLine($"  Pitch / beccheggio  {momenti.Y,9:F1} N m   Cm {momenti.Y / (pressionePerSuperficie * corda):F5}  (+ nose up / cabra)");
        testo.Append($"  Yaw   / imbardata   {momenti.Z,9:F1} N m   Cn {momenti.Z / (pressionePerSuperficie * apertura):F5}  (+ nose right / muso a destra)");
        if (senzaRotazione is { } ferma)
        {
            Aeronautica.Geometria.Vettore3D rotazione = momenti - ferma;
            testo.AppendLine();
            testo.AppendLine("  of which / di cui:            roll / rollio   pitch / becch.   yaw / imbard.");
            testo.AppendLine($"    no rotation / senza rotazione  {ferma.X,9:F1}   {ferma.Y,9:F1}   {ferma.Z,9:F1} N m");
            testo.AppendLine($"    from p, q, r / da p, q, r      {rotazione.X,9:F1}   {rotazione.Y,9:F1}   {rotazione.Z,9:F1} N m");
            testo.Append("  Zero moments = the controls hold the turn / momenti nulli = i comandi tengono la virata. Inertia coupling not included / senza coppia d'inerzia.");
        }
        return testo.ToString();
    }

    /// <summary>
    /// Righe di sintesi dei momenti superficie per superficie, in assi corpo.
    /// </summary>
    /// <remarks>
    /// Input: nome e momento [N m, assi Rhino] di ogni contributo, per ultima la somma; terna corpo. Output: testo.
    /// </remarks>
    private static string SintesiContributi(IReadOnlyList<(string Nome, Vector3d Momento)> contributi, TernaRiferimento ternaCorpo)
    {
        static double Lungo(Aeronautica.Geometria.Vettore3D asse, Vector3d momento) => momento.X * asse.X + momento.Y * asse.Y + momento.Z * asse.Z;
        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.Append("  by surface / per superficie:  roll / rollio   pitch / becch.   yaw / imbard.");
        foreach ((string nome, Vector3d momento) in contributi)
        {
            testo.AppendLine();
            testo.Append($"    {nome,-22}      {Lungo(ternaCorpo.AsseX, momento),9:F1}      {Lungo(ternaCorpo.AsseY, momento),9:F1}      {Lungo(ternaCorpo.AsseZ, momento),9:F1} N m");
        }
        testo.AppendLine();
        testo.Append("  Total zero = moment equilibrium / totale nullo = equilibrio dei momenti: pitch with the elevator, roll with the ailerons, yaw with the rudder / beccheggio con l'equilibratore, rollio con gli alettoni, imbardata con il timone.");
        return testo.ToString();
    }

    /// <summary>
    /// Testo di sintesi per un pannello: dati geometrici e aerodinamici dell'ala.
    /// </summary>
    /// <remarks>
    /// Input: <see cref="DatiSintesi"/>. Output: righe di testo.
    /// Cm e attorno al polo dei momenti della condizione di volo (origine del Wind Frame, di
    /// solito il baricentro). Le x sono dal datum, positive verso coda (assi OpenVSP).
    /// </remarks>
    private static string Sintesi(DatiSintesi dati)
    {
        CaratteristicheAla ala = dati.Ala;
        CoefficientiVspAero? coefficienti = dati.Coefficienti;
        System.Text.StringBuilder testo = new();

        testo.AppendLine("WING / ALA (geometry)");
        testo.AppendLine($"  S   {ala.Superficie,8:F3} m2     b   {ala.Apertura,7:F3} m");
        testo.AppendLine($"  AR  {ala.Allungamento,8:F2}        TR  {ala.Rastremazione,7:F3}");
        testo.AppendLine($"  MAC {ala.CordaMediaAerodinamica,8:F4} m      x_AC {dati.XFuoco,6:F4} m (25% MAC)");
        testo.AppendLine();
        testo.AppendLine(dati.Superfici.Count == 1
            ? "VSPAERO (VLM, wing alone / sola ala)"
            : $"VSPAERO (VLM, all surfaces together / superfici insieme: {string.Join(" + ", dati.Superfici)}; no fuselage / senza fusoliera)");
        Aeronautica.Geometria.Punto3D polo = dati.Condizione.PoloMomenti;
        testo.AppendLine($"  Moment ref. / polo: {NomePolo(dati.Condizione)} ({polo.X:F3}, {polo.Y:F3}, {polo.Z:F3}) m, VSP axes");

        if (coefficienti is not null)
        {
            testo.AppendLine($"  AoA {coefficienti.IncidenzaGradi:F2} deg   Beta {dati.Condizione.DerapataGradi:F2} deg   Mach {coefficienti.Mach:F3}");
            testo.AppendLine($"  Vinf {dati.Condizione.Corrente.Vinf:F2} m/s   Rho {dati.Condizione.Corrente.Rho:F4} kg/m3   q {dati.Condizione.Corrente.PressioneDinamica:F1} Pa");
            /* Forze dimensionali di tutte le superfici calcolate: L = q S CL, D = q S CD, con la stessa S dei coefficienti. */
            double pressionePerSuperficie = dati.Condizione.Corrente.PressioneDinamica * ala.Superficie;
            testo.AppendLine($"  CL  {coefficienti.CL,9:F4}    L {pressionePerSuperficie * coefficienti.CL:F0} N ({pressionePerSuperficie * coefficienti.CL / 9.80665:F1} kgf)");
            testo.AppendLine($"  CDi {coefficienti.CDi,9:F5}    CDo {coefficienti.CDo:F5}    CD {coefficienti.CD:F5}");
            testo.AppendLine($"  L/D {coefficienti.Efficienza,9:F1}    e   {coefficienti.FattoreOswald:F3}    D {pressionePerSuperficie * coefficienti.CD:F1} N");
            testo.AppendLine($"  Cm  {coefficienti.Cm,9:F4}    (about {NomePolo(dati.Condizione)}, cref {dati.Carico.CordaRiferimento:F4} m)");
        }
        else
        {
            testo.AppendLine($"  CL  {dati.Carico.CL,9:F4}    (polar file not read / polare non letta)");
        }

        testo.AppendLine("  Centre of pressure / centro di pressione (x aft / verso coda, y right / a destra; without p, q, r / senza p, q, r):");
        foreach (CentroCalcolato centro in dati.CentriPressione)
        {
            string nome = centro.Nome switch { "CP dx" => "right half wing / semiala destra", "CP sx" => "left half wing / semiala sinistra", _ => "all surfaces / tutte le superfici" };
            testo.AppendLine(centro.Punto is { } punto
                ? $"    {nome}: x {punto.X:F4} m   y {punto.Y:F3} m ({punto.Y / (0.5 * ala.Apertura):F3} b/2){(centro.Dentro ? "" : "  OUTSIDE, not drawn: part lifts, part pushes down / FUORI, non disegnato: una parte porta in su, una in giu")}"
                : $"    {nome}: n/a (up and down loads cancel / carichi in su e in giu si annullano)");
        }
        if (dati.CentriPressione[0].Punto is { X: var xCentro })
        {
            testo.AppendLine($"  x_CP - x_AC {xCentro - dati.XFuoco:+0.0000;-0.0000} m ({(xCentro - dati.XFuoco) / ala.CordaMediaAerodinamica:+0.0%;-0.0%;0.0%} MAC)");
            /* Positivo: il CP e dietro al polo, la portanza da un momento picchiante. */
            if (!dati.Condizione.PoloNelDatum)
                testo.AppendLine($"  x_CP - x_CG {xCentro - polo.X:+0.0000;-0.0000} m ({(xCentro - polo.X) / ala.CordaMediaAerodinamica:+0.0%;-0.0%;0.0%} MAC)");
        }
        testo.Append($"  Strips / strisce: {dati.Carico.Stazioni.Count}");
        return testo.ToString();
    }

    /// <summary>Nome del polo dei momenti per la sintesi: baricentro (origine del Wind Frame) o datum.</summary>
    private static string NomePolo(CondizioneVolo condizione)
        => condizione.PoloNelDatum ? "datum (origin / origine)" : "CG (Wind Frame origin / baricentro)";

    #endregion
}
