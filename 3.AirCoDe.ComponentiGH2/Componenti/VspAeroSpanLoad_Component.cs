using static System.FormattableString;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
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
using ObjectDisplay = Grasshopper2.Doc.ObjectDisplay;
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
/// di lavoro, scala del disegno, strisce per semiala; in coda Stability, che chiede le derivate di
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
/// cambia solo Scale) VSPAERO non riparte. L'ultimo resta anche su disco (<see cref="ArchivioCalcolo"/>): riaprendo il file si rilegge.
/// </remarks>
[IoId("5e8b2a47-93c1-4f0d-a6e2-7b14c9d03f58")]
public sealed class VspAeroSpanLoad_Component : ComponenteAirCoDe
{
    #region Calcoli in secondo piano e memoria dei casi

    /// <summary>Un caso calcolato: carico, coefficienti del .polar, derivate, diario; Errore se non e riuscito.</summary>
    private sealed record CasoCalcolato(RisultatoCaricoApertura? Risultato, CoefficientiVspAero? Coefficienti,
        DerivateStabilitaVspAero? Derivate, string[] Diario, string? Errore);

    /// <summary>Radice dei file nella cartella di lavoro. Nessuna puo essere l'inizio di un'altra: OpenVSP cancellerebbe i file altrui (<see cref="CartellaEsclusiva.ModelloDiParte"/>).</summary>
    private const string NomeFile = "AirCoDe_SpanLoad";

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

    /// <inheritdoc />
    internal override bool Analisi => true;

    /// <inheritdoc />
    /// <remarks>Da terra si disegnano altre forze: quelle vere e la loro somma, senza inerzia.</remarks>
    internal override IReadOnlyList<string> InterruttoriDiCalcolo => [.. base.InterruttoriDiCalcolo, InterruttoriCanvas.VistaTerra];

    /// <inheritdoc />
    internal override IReadOnlyList<string> IngressiTolti => ["Run"];

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.CarichiStrisce, 31)];

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(1, Voci.CondizioneVolo), new(18, Voci.Fusoliera), new(IngressoAria, Voci.MotoAria)];

    /// <summary>Ingresso Air Motion: vento o raffica da Earth Frame.</summary>
    private const int IngressoAria = 20;

    #endregion

    #region Ingressi e uscite del componente

    /// <summary>Quante volte si ingrandiscono carico e forze di coda e deriva se Tail Scale non e collegato.</summary>
    private const double IngrandimentoPredefinito = 10.0;

    /// <summary>Lunghezza [m], per Scale = 1, della freccia di velocita piu lunga.</summary>
    private const double LunghezzaVelocita = 2.0;

    /// <summary>Opacita del nastro del carico: il colore si deve leggere e dietro si deve vedere l'ala.</summary>
    private const double OpacitaNastro = 0.5;

    /// <summary>Lunghezza [m] del vettore momento piu grande se Moment Scale non e collegato.</summary>
    private const double LunghezzaMomentoPredefinita = 2.0;

    /// <summary>Quanto sopra il punto piu alto di superfici e risultante si disegnano i momenti [m]: dal baricentro resterebbero dentro ala e fusoliera.</summary>
    private const double AltezzaMomenti = 0.5;

    /// <summary>Nomi, nel disegno, del momento d'inerzia e della somma di tutti i momenti.</summary>
    private const string NomeInerzia = "inertia", NomeResiduo = "residual";

    /// <summary>Nome della forza d'inerzia nel disegno di risultante e peso.</summary>
    private const string NomeForzaInerzia = "F inertia";

    /// <summary>Nomi, nel disegno visto da terra, della somma delle forze vere e di quella dei momenti dell.aria.</summary>
    private const string NomeSommaForze = "R + W", NomeSommaMomenti = "air total";

    /// <summary>Nome della risultante aerodinamica nel disegno.</summary>
    private const string NomeRisultante = "R total";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition.\n(Dati dell'ala da Wing Definition.)");
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame (output Flight Condition): AoA, Beta, Vinf, Rho, Mach.\n(Condizione di volo dal Wind Frame: incidenza, derapata, Vinf, Rho, Mach.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ IngressoOpenVsp.Aggiungi(inputs);
        /* 3 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the script, the .vsp3 and the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Scale", "Scl",
            "It sets how large the loads are drawn on the aircraft: the coloured band that shows how the lift is spread along the span, the arrows of the forces and, in a turn, those of the local speeds. A larger number enlarges the drawing, a smaller one reduces it; the arrows of the moments have their own scale, Moment Scale. With 1, the starting value, the band is half a metre high where the lift coefficient of the wing section is 0.5 and its chord is equal to the mean aerodynamic chord of the wing. Tail and fin carry much less than the wing and are drawn larger: how many times larger depends on Tail Scale and is written in the labels. It changes only the drawing: the values stay the same and VSPAERO does not run again.\n(Decide quanto grandi si disegnano i carichi sul velivolo: la banda colorata che mostra come la portanza si distribuisce lungo l'apertura, le frecce delle forze e, in virata, quelle delle velocita locali. Un numero piu grande ingrandisce il disegno, uno piu piccolo lo riduce; le frecce dei momenti hanno una scala propria, Moment Scale. Con 1, il valore di partenza, la banda arriva a mezzo metro di altezza dove il coefficiente di portanza della sezione dell'ala vale 0.5 e la sua corda vale quanto la corda media aerodinamica dell'ala. Coda e deriva portano molto meno dell'ala e si disegnano piu grandi: quante volte di piu dipende da Tail Scale e si legge nelle etichette. Cambia solo il disegno: i valori restano gli stessi e VSPAERO non riparte.)").Set(1.0);
        /* 5 */ inputs.AddInteger("Span Strips", "N",
            "Number of VSPAERO strips along each half wing, shared among the segments by span. More strips: smoother load, longer run.\n(Numero di strisce VSPAERO lungo ogni semiala, ripartite fra i tratti secondo l'apertura. Piu strisce: carico piu liscio, calcolo piu lungo.)").Set(24);
        /* 6 */ inputs.AddBoolean("Stability", "Stab",
            "When it is switched on, VSPAERO repeats the calculation several times, each time changing one thing a little, for example the angle of attack, the sideslip or the position of a control surface. From this comes the neutral point: with the centre of gravity behind it, the aircraft no longer comes back by itself when something pushes its nose up or down. The static margin says how far ahead of that point the centre of gravity is, and Equilibrium also says how much aileron, elevator and rudder are needed to bring the moments to zero. These results are written in Summary and in Equilibrium; the loads and the forces of the flight do not change. The run takes about ten times longer, so at the start the switch is off. In a turn this calculation is always made, even with the switch off.\n(Se si accende, VSPAERO ripete il calcolo piu volte cambiando ogni volta poco una cosa sola, per esempio l'incidenza, la derapata o la posizione di una superficie mobile. Da qui viene il punto neutro: con il baricentro dietro a quel punto, il velivolo non torna piu da solo al suo posto quando qualcosa gli alza o gli abbassa il muso. Il margine statico dice quanto il baricentro sta davanti a quel punto. Equilibrium dice anche quanto alettone, equilibratore e timone servono per annullare i momenti. Questi risultati si leggono in Summary e in Equilibrium; i carichi e le forze del volo non cambiano. Il calcolo dura circa dieci volte di piu, per questo all'inizio l'interruttore resta spento. In virata questo calcolo si fa sempre, anche con l'interruttore spento.)").Set(false);
        /* 7 */ inputs.AddGeneric("Other Surfaces", "Oth",
            "Optional: the other lifting surfaces of the aircraft (Horizontal Tail, Vertical Tail or Wing Definition), computed in the same VSPAERO run as the wing, so the tail feels the wing wake. Each gets its span load, the fin sideways, and its resultant force.\n(Facoltativo: le altre superfici portanti, calcolate nello stesso VSPAERO dell'ala, cosi la coda sente la scia dell'ala. Ognuna ha il suo carico in apertura (la deriva di lato) e la sua risultante.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 8 */ inputs.AddPlane("Body Frame", "BF",
            "Optional: the Frame output of Body Frame. The moments about the CG are given along its axes; empty = body axes with a horizontal datum.\n(Facoltativo: l'uscita Frame del Body Frame. I momenti attorno al baricentro sono dati lungo i suoi assi; vuoto = assi corpo con il datum orizzontale.)",
            Access.Item, Requirement.MayBeMissing);
        /* 9 */ inputs.AddPlane("Earth Frame", "EF",
            "Optional: the output Frame of Earth Frame is connected here, to say how the aircraft is placed with respect to the ground. It gives the direction in which the weight pulls: with Mass also connected, the weight is drawn beside the total force of the air, and Equilibrium says whether the two are in balance. If Earth Frame has a Roll and the sideslip Beta is zero, the aircraft is computed in a steady turn: the moments and the balance of the forces also include the effect of its rotation, while the loads drawn along the span do not. In the texts this rotation is called omega, and its three parts are p, q and r: how fast the aircraft leans sideways, raises its nose and turns its nose to the right, that is roll, pitch and yaw. In a turn the run takes about ten times longer, as with Stability on; with Beta not zero the flight is straight, even if the aircraft is banked. Without this wire the flight is straight and the weight is not considered.\n(Facoltativo: qui si collega l'uscita Frame di Earth Frame, che dice come sta il velivolo rispetto al suolo. Indica la direzione in cui tira il peso: con Mass collegata, il peso si disegna accanto alla forza totale dell'aria ed Equilibrium dice se i due si fanno equilibrio. Se Earth Frame ha un Roll e la derapata Beta vale zero, il velivolo si calcola in una virata costante: i momenti e il bilancio delle forze comprendono anche l'effetto della sua rotazione, i carichi disegnati lungo l'apertura no. Nei testi questa rotazione si chiama omega e le sue tre parti sono p, q e r: quanto in fretta il velivolo si inclina di lato, alza il muso e lo gira verso destra, cioe rollio, beccheggio e imbardata. In virata il calcolo dura circa dieci volte di piu, come con Stability acceso; con Beta diversa da zero il volo resta diritto, anche se il velivolo ha un'ala piu bassa. Senza questo filo il volo resta diritto e il peso non si considera.)",
            Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddNumber("Mass", "m",
            "Optional: aircraft mass in kg, for the comparison with the weight. Needs Earth Frame.\n(Facoltativa: massa del velivolo in kg, per il confronto con il peso. Serve Earth Frame.)",
            Access.Item, Requirement.MayBeMissing);
        /* 11 */ inputs.AddNumber("Tail Scale", "TScl",
            "How many times larger than those of the wing the span load and the force arrows of Other Surfaces are drawn: in cruise tail and fin carry much less than the wing. For the span load it is a maximum: it is reduced, down to the scale of the wing, when the drawing would be taller than half the span of the surface. It changes the drawing only; the labels show the factor used.\n(Quante volte piu grandi di quelli dell'ala si disegnano il carico in apertura e le frecce delle forze di Other Surfaces: in crociera coda e deriva portano molto meno dell'ala. Per il carico in apertura e un massimo: si riduce, fino alla scala dell'ala, quando il disegno supererebbe mezza apertura della superficie. Cambia solo il disegno; il fattore usato e scritto nelle etichette.)").Set(IngrandimentoPredefinito);
        /* 12 */ inputs.AddNumber("Velocity Difference Scale", "VScl",
            "In a turn the outer wing flies faster than the inner one, and the arrows of Local Velocity show it: this number decides how visible the difference is. The two tips differ by only a few percent, so with arrows in true proportion they would look all the same. With 0, the starting value, the difference is enlarged on purpose: the slowest arrow is a quarter as long as the fastest. With 1 the lengths are in proportion to the true speeds; with a larger number, for example 5, every difference from the speed of the aircraft is drawn that many times larger, but never by more than half an arrow. It changes only the drawing: the calculations do not use it, and the labels at the wing tips give the true speed. In straight flight these arrows are not drawn and this number has no effect.\n(In virata l'ala esterna vola piu veloce di quella interna e le frecce di Local Velocity lo mostrano: questo numero decide quanto si vede la differenza. Le due estremita differiscono solo di qualche per cento, quindi con le frecce in proporzione vera sembrerebbero tutte uguali. Con 0, il valore di partenza, la differenza si ingrandisce apposta: la freccia piu lenta diventa lunga un quarto della piu veloce. Con 1 le lunghezze sono in proporzione alle velocita vere; con un numero piu grande, per esempio 5, ogni differenza dalla velocita del velivolo si disegna ingrandita altrettante volte, ma mai oltre mezza freccia. Cambia solo il disegno: i calcoli non lo usano. Le etichette alle estremita dell'ala danno la velocita vera. In volo rettilineo queste frecce non si disegnano e questo numero non ha effetto.)").Set(0.0);
        /* 13 */ inputs.AddNumber("Moment Scale", "MScl",
            "Drawn length, in metres, of the largest of the Moment Vectors; the others are in proportion, but never shorter than 0.4 m, so that both arrow heads can be seen. It changes the drawing only; the labels give the values in N m.\n(Lunghezza disegnata, in metri, del piu grande dei Moment Vectors; gli altri sono in proporzione, ma mai piu corti di 0.4 m, cosi si vedono le due punte. Cambia solo il disegno; le etichette danno i valori in N m.)").Set(LunghezzaMomentoPredefinita);
        /* 14 */ IngressoPolariProfili.Aggiungi(inputs);
        /* 15 */ inputs.AddBoolean("Half Wings", "Half",
            "Also draw the centre of pressure of each half wing. Off = only that of all the surfaces together; Summary always gives all of them.\n(Disegna anche il centro di pressione di ogni semiala. Spento = solo quello di tutte le superfici insieme; Summary li da sempre tutti.)").Set(false);
        /* 16 */ inputs.AddVector("Moments of Inertia", "I",
            "Optional: three numbers, in kg m2, that say how hard it is to make the aircraft rotate in roll, in pitch and in yaw: the farther the masses are from an axis, the larger its number. They are given as the X, Y and Z components of one vector, in this order. They count only in a turn: the mass that rotates produces a moment of its own, usually small, which is added to the moments of the air in Residual Moment and in Equilibrium, and changes a little the controls that are needed. If nothing is connected they are estimated from Mass, wing span and aircraft length, with the formulas of a first design. Each number must be positive and not larger than the sum of the other two, otherwise the estimate is used. In straight flight they change nothing.\n(Facoltativi: tre numeri, in kg m2, che dicono quanto e difficile far ruotare il velivolo in rollio, in beccheggio e in imbardata: piu le masse stanno lontane da un asse, piu cresce il suo numero. Si danno come componenti X, Y e Z di un solo vettore, in quest'ordine. Contano solo in virata: la massa che ruota produce un momento suo, di solito piccolo, che si somma ai momenti dell'aria in Residual Moment e in Equilibrium e cambia un poco i comandi che servono. Se non si collega niente si stimano da Mass, dall'apertura dell'ala e dalla lunghezza del velivolo, con le formule di un primo progetto. Ogni numero deve essere positivo e non piu grande della somma degli altri due, altrimenti si usa la stima. In volo rettilineo non cambiano niente.)",
            Access.Item, Requirement.MayBeMissing);
        /* 17 */ inputs.AddBoolean("Force Detail", "Det",
            "Also draw lift and drag of every surface, the resultant of tail and fin, and the moment of every surface. Off = only the resultant of the wing, that of the whole aircraft with weight and inertia, and the residual moment. The texts always give all the values.\n(Disegna anche portanza e resistenza di ogni superficie, la risultante di stabilizzatore e deriva e il momento di ogni superficie. Spento = solo la risultante dell'ala, quella di tutto il velivolo con peso e inerzia, piu il momento residuo. I testi danno sempre tutti i valori.)").Set(false);
        /* 18 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional: output Fuselage of Fuselage. VSPAERO does not compute it: its moment, which takes some stability away in pitch and yaw, is worked out from its shape (Munk) and added to moments, neutral point, static margin and Equilibrium. Its drag is in VSPAERO Polar.\n(Facoltativa: uscita Fuselage di Fuselage. VSPAERO non la calcola: il suo momento, che toglie un po' di stabilita in beccheggio e in imbardata, si ricava dalla sua forma, con la teoria di Munk. Poi si aggiunge a momenti, punto neutro, margine statico ed Equilibrium. La sua resistenza e in VSPAERO Polar.)",
            Access.Item, Requirement.MayBeMissing);
        /* 19 */ inputs.AddBoolean("Show Acceleration", "Acc",
            "It draws the green arrows that show how the motion of the aircraft is changing, that is its acceleration. In a turn, the arrow labelled omega x V, where omega is the Greek letter, points towards the centre of the turn: it is the part that bends the path. The arrow labelled dV/dt lies along the direction of flight, and it appears only when the aircraft is speeding up or slowing down. The arrow with two heads, labelled omega, shows the axis about which the aircraft rotates in a turn, and its label says by how many degrees per second. Earth Frame and Mass must be connected; in a straight flight at constant speed there is nothing to draw. Switching it off removes only the arrows: the two accelerations are still written in Equilibrium.\n(Disegna le frecce verdi che mostrano come sta cambiando il moto del velivolo, cioe la sua accelerazione. In virata, la freccia con l'etichetta omega x V, dove omega e la lettera greca, punta verso il centro della virata: indica la parte che curva la traiettoria. La freccia con l'etichetta dV/dt sta lungo la direzione del volo e compare solo quando il velivolo accelera o rallenta. La freccia con due punte, con l'etichetta omega, mostra l'asse attorno a cui il velivolo ruota in virata e l'etichetta dice di quanti gradi al secondo. Devono essere collegati Earth Frame e Mass; in un volo rettilineo a velocita costante non c'e niente da disegnare. Se si spegne spariscono solo le frecce: le due accelerazioni restano scritte in Equilibrium.)").Set(true);
        /* 20 */ inputs.AddGeneric("Air Motion", "Air",
            "Output Air Motion of Earth Frame, found without a wire. A steady wind changes nothing here. With Gust on, loads, forces and moments are those of the first instant of the gust: AoA, Beta and airspeed change, ground speed and attitude do not.\n(Uscita Air Motion di Earth Frame, trovata senza filo. Il vento costante qui non cambia niente. Con Gust acceso carichi, forze e momenti sono quelli del primo istante della raffica: cambiano incidenza, derapata e velocita rispetto all'aria, non la velocita al suolo e l'assetto.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    internal override IReadOnlyList<int> UsciteEtichette => [13];

    /// <inheritdoc />
    internal override TipoEtichetta TipoEtichette(int uscita) => TipoEtichetta.Forze;

    /// <summary>Load Vectors, Lift Distribution, Load Ribbon, Elliptic Distribution e Other Distributions: il carico in apertura si nasconde da solo, le forze restano.</summary>
    internal override IReadOnlyDictionary<int, TipoEtichetta> DisegnoDelleUscite { get; } = new[] { 0, 1, 2, 3, 19 }.ToDictionary(uscita => uscita, _ => TipoEtichetta.Portanza);

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        #region Disegno del carico in apertura

        /* Si disegnano solo le bande colorate: linee e curve restano nelle uscite, nascoste. Si riaccendono dal menu dell'uscita. */
        /* 0 */ outputs.AddLine("Load Vectors", "Vec",
            "One line per VSPAERO strip, from the section quarter chord. First the wing: upwards, length Scale * cl*c/cref. Then Other Surfaces: length Scale * cl*c/cref times the factor written in the labels, sideways on a fin.\n(Una linea per striscia, dal quarto di corda. Prima l'ala: verso l'alto, lunga Scale * cl*c/cref. Poi Other Surfaces: lunga Scale * cl*c/cref per il fattore scritto nelle etichette, di lato sulla deriva.)", Access.Twig).Display = ObjectDisplay.Hidden;
        /* 1 */ outputs.AddCurve("Lift Distribution", "Dist",
            "Polyline through the tips of the load vectors.\n(Polilinea per le punte dei vettori del carico.)").Display = ObjectDisplay.Hidden;
        /* 2 */ outputs.AddMesh("Load Ribbon", "Rib",
            "Ribbon between the quarter chord line and the lift distribution, in the blue of aerodynamics, pale where the load is small and full where it is large, up or down, surface by surface, half transparent so that the wing can be seen behind it: one mesh per colour. That of Other Surfaces is enlarged by the factor written in the labels. A strip out of scale with the others is cut, with a warning.\n(Nastro fra la linea dei fuochi e la distribuzione, nel blu di cio che fa l'aria, chiaro dove il carico e piccolo e pieno dove e grande, in su o in giu, superficie per superficie, mezzo trasparente perche dietro si veda l'ala: una mesh per colore. Quello di Other Surfaces e ingrandito del fattore scritto nelle etichette. Una striscia fuori scala rispetto alle altre si taglia, con un avviso.)", Access.Twig);
        /* 3 */ outputs.AddCurve("Elliptic Distribution", "Ell",
            "Elliptic load with the same CL (minimum induced drag), for comparison; empty if the wing is not symmetric.\n(Carico ellittico di pari CL, minima resistenza indotta, per confronto; vuoto se l'ala non e simmetrica.)");

        #endregion

        #region Coefficienti, dati per striscia, sintesi e diario

        /* 4 */ outputs.AddNumber("CL", "CL",
            "Lift coefficient of the wing from VSPAERO, on the wing area. With other surfaces connected, the CL of the whole aircraft (CLtot) is in Summary.\n(Coefficiente di portanza dell'ala da VSPAERO, sulla superficie alare. Con altre superfici collegate, il CL di tutto il velivolo (CLtot) sta in Summary.)");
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
            "Short summary of the run: flight condition, CL, CD, L/D, e, Cm. Wing alone, or the wing with Other Surfaces; moments in body axes, with the fuselage if connected.\n(Sintesi del calcolo: condizione di volo, CL, CD, L/D, e, Cm. Sola ala, o ala con Other Surfaces; momenti in assi corpo, con la fusoliera se collegata.)");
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
            "Velocity of each strip quarter chord, V_CG + omega x r (omega = angular velocity of the aircraft, with components p, q, r; here r after the cross is the distance from the CG), drawn from the quarter chord, pale (slowest) to full blue (fastest), up to 2 * Scale metres long; see Velocity Difference Scale for the lengths. Only in a turn: in straight flight they are all equal and are not drawn.\n(Velocita del quarto di corda di ogni striscia, V_CG + omega x r, con omega velocita angolare del velivolo, di componenti p, q, r; qui r dopo il prodotto e la distanza dal baricentro; disegnata dal quarto di corda, dal blu chiaro, la piu lenta, a quello pieno, la piu veloce, lunga fino a 2 * Scale metri; per le lunghezze vedi Velocity Difference Scale. Solo in virata: in volo rettilineo sono tutte uguali e non si disegnano.)", Access.Twig);
        /* 17 */ outputs.AddNumber("Local Airspeed", "Vl",
            "Airspeed of each strip quarter chord in m/s (rigid-body kinematics).\n(Velocita rispetto all'aria del quarto di corda di ogni striscia in m/s, cinematica del corpo rigido.)", Access.Twig);
        /* 18 */ outputs.AddNumber("Local AoA", "al",
            "Kinematic angle of attack of each strip in degrees, atan(w/u) of the local velocity: without twist and without induced angle.\n(Incidenza cinematica di ogni striscia in gradi, atan(w/u) della velocita locale: senza svergolamento e senza incidenza indotta.)", Access.Twig);
        /* 19 */ outputs.AddCurve("Other Distributions", "ODist",
            "Span load curves of Other Surfaces, as Lift Distribution of the wing, enlarged by the factor written in the labels; the load of the fin is its side force, drawn sideways.\n(Curve del carico in apertura delle altre superfici, ingrandite del fattore scritto nelle etichette; il carico della deriva e la sua forza laterale, disegnata di lato.)", Access.Twig).Display = ObjectDisplay.Hidden;
        /* 20 */ outputs.AddLine("Force Vectors", "F",
            "Only with Force Detail. Resultant lift L and drag D of each surface (wing, then Other Surfaces), drawn at its aerodynamic centre along the wind axes: length Scale * 4 * F / (q Sref) metres; the wing D is drawn 10 times longer, L and D of Other Surfaces Tail Scale times. The lift of a fin is its side force, positive to the right.\n(Solo con Force Detail. Risultanti L e D di ogni superficie, dal suo fuoco lungo gli assi vento: lunghe Scale * 4 * F / (q Sref) metri; la D dell'ala e disegnata 10 volte piu lunga, L e D delle altre superfici Tail Scale volte. La portanza della deriva e la sua forza laterale, positiva a destra.)", Access.Twig);
        /* 21 */ outputs.AddText("Surface Forces", "SF",
            "Lift, induced drag and drag of each surface in N and their totals, from the strips: F = q * sum(c_section * dArea).\n(Portanza, resistenza indotta e resistenza di ogni superficie in N, con i totali, dalle strisce.)", Access.Twig);
        /* 22 */ outputs.AddNumber("Body Moments", "Mb",
            "Aerodynamic moments of all the computed surfaces, and of the fuselage if connected, about the CG (Wind Frame origin), along the Body Frame axes, in N m: roll (positive right wing down), pitch (positive nose up), yaw (positive nose right). In a turn they include the effect of the rotation: p, q, r, the components of omega along the body axes (roll, pitch, yaw rate).\n(Momenti aerodinamici di tutte le superfici calcolate (e della fusoliera se collegata) attorno al baricentro, origine del Wind Frame, lungo gli assi del Body Frame, in N m: rollio positivo con l'ala destra in basso, beccheggio positivo a cabrare, imbardata positiva con il muso a destra. In virata comprendono l'effetto della rotazione: p, q, r, le componenti di omega lungo gli assi corpo, velocita di rollio, beccheggio e imbardata.)", Access.Twig);
        /* 23 */ outputs.AddLine("Resultant Forces", "R",
            "Resultant aerodynamic force of the wing and, with Force Detail, of each of Other Surfaces, side force included, as VSPAERO gives it (sum of cx, cy, cz over the strips), drawn from the aerodynamic centre of the surface. Same scale as Force Vectors: Other Surfaces Tail Scale times longer.\n(Risultante aerodinamica dell'ala e, con Force Detail, di ognuna delle Other Surfaces, forza laterale compresa, come la da VSPAERO, somma di cx, cy, cz sulle strisce, disegnata dal fuoco della superficie. Stessa scala di Force Vectors: le altre superfici Tail Scale volte piu lunghe.)", Access.Twig);
        /* 24 */ outputs.AddMesh("Resultant Tips", "RT",
            "Arrow heads of Resultant Forces and Force Vectors.\n(Punte delle frecce di Resultant Forces e di Force Vectors.)", Access.Twig);
        /* 25 */ outputs.AddLine("Weight Balance", "WB",
            "Total aerodynamic resultant R and weight W, both drawn from the CG at the scale of Force Vectors: in unpowered equilibrium they are equal and opposite. The inertia force that the pilot feels is opposite to the acceleration, which is the sum of a radial part (the turn) and a tangential part (the speed is changing; zero in equilibrium). The residual force is the sum of all: red above 2% of the weight, grey below, where the aircraft is practically in equilibrium. With the toggle \"Earth View\" on, the forces are those seen from the ground: the inertia force is not there and its place is taken by R + W, the real force that bends the path and changes the speed. The aircraft is in equilibrium when it is equal to the one needed by the path. Needs Earth Frame and Mass.\n(Risultante aerodinamica totale R e peso W, disegnati dal baricentro alla scala di Force Vectors: in equilibrio senza motore sono uguali e opposti. La forza d'inerzia che sente il pilota e opposta all'accelerazione, somma di una parte radiale (la virata) e di una tangenziale (la velocita che cambia), nulla in equilibrio. La forza residua e la somma di tutte: rossa oltre il 2% del peso, grigia sotto, dove il velivolo e in pratica in equilibrio. Con l'interruttore \"Earth View\" acceso le forze sono quelle viste da terra: la forza d'inerzia non c'e e al suo posto si disegna R + W, la forza vera che curva la strada e cambia la velocita. Il velivolo e in equilibrio quando e uguale a quella che serve alla strada. Servono Earth Frame e Mass.)", Access.Twig);
        /* 26 */ outputs.AddMesh("Weight Balance Tips", "WBT",
            "Arrow heads of Weight Balance.\n(Punte delle frecce di Weight Balance.)", Access.Twig);
        /* 27 */ outputs.AddNumber("Residual Force", "dF",
            "R + W along the wind axes, in N: X along the velocity, Y right, Z down; in a turn minus the centripetal force. Zero = steady flight, straight or turning.\n(R + W lungo gli assi vento, in N: X lungo la velocita, Y a destra, Z in basso; in virata meno la forza centripeta. Zero = volo uniforme, rettilineo o in virata.)", Access.Twig);
        /* 28 */ outputs.AddMesh("Local Velocity Tips", "VlocT",
            "Arrow heads of Local Velocity. Only in a turn.\n(Punte delle frecce di Local Velocity. Solo in virata.)", Access.Twig);
        /* 29 */ outputs.AddLine("Moment Vectors", "M",
            "Moments about the CG, drawn above the aircraft as double-headed arrows: the moment turns about the arrow with the right-hand rule. In ochre the inertia moment -omega x (I omega): it comes only from the mass that is already turning, and it is there also in a perfect steady turn. The residual moment is aerodynamic plus inertia: what is left over. It is red when its coefficient is above 0.01, grey below. Zero = equilibrium; if not, it is what starts to turn the aircraft, with angular acceleration = residual moment / Ixx, Iyy, Izz. With Force Detail also the moment of each surface and that of p, q, r. With the toggle \"Earth View\" on, the total moment of the air is drawn in place of the inertia moment. The largest of all is Moment Scale long. With the fuselage, if connected.\n(Momenti attorno al baricentro, disegnati sopra il velivolo con la doppia freccia: il momento gira attorno alla freccia con la regola della mano destra. In ocra il momento d'inerzia -omega x (I omega): viene solo dalla massa che sta gia ruotando e c'e anche in una virata stazionaria perfetta. Il momento residuo e aerodinamico piu inerzia: cio che avanza. E rosso se il suo coefficiente supera 0.01, grigio sotto. Zero = equilibrio; un valore diverso da zero comincia a ruotare il velivolo, con accelerazione angolare = momento residuo / Ixx, Iyy, Izz. Con Force Detail anche il momento di ogni superficie e quello di p, q, r. Con l'interruttore \"Earth View\" acceso, al posto del momento d'inerzia si disegna la somma dei momenti dell'aria. Il piu grande di tutti e lungo Moment Scale. Con la fusoliera, se collegata.)", Access.Twig);
        /* 30 */ outputs.AddMesh("Moment Tips", "MT",
            "Double arrow heads of Moment Vectors.\n(Doppie punte delle frecce di Moment Vectors.)", Access.Twig);
        /* 31 */ outputs.AddGeneric("Strip Loads", "SLd",
            "Force and moment of every VSPAERO strip, of all the surfaces, for Wing Loads (in AirCoDe Pro).\n(Forza e momento di ogni striscia di VSPAERO, di tutte le superfici, per Wing Loads (in AirCoDe Pro).)");
        /* 32 */ outputs.AddText("Equilibrium", "Eq",
            "Is the aircraft in equilibrium, and what to change if not: forces felt by the pilot with the inertia force, moments with the inertia moment, how much aileron, elevator and rudder is needed against their travel, pitch stability. Controls and stability need Stability on, or a turn.\n(Il velivolo e in equilibrio e che cosa cambiare se non lo e: forze che sente il pilota con la forza d'inerzia, momenti con quello d'inerzia, quanto alettone, equilibratore e timone servono rispetto alla corsa, stabilita in beccheggio. Per comandi e stabilita serve Stability acceso, o una virata.)");
        /* 33 */ outputs.AddNumber("Residual Moment", "dM",
            "Body Moments plus the inertia moment -omega x (I omega), in N m: roll, pitch, yaw. Zero = moment equilibrium. If not zero, it is what starts to turn the aircraft: divided by Ixx, Iyy, Izz it gives the angular accelerations, how fast p, q, r change.\n(Body Moments piu il momento d'inerzia -omega x (I omega), in N m: rollio, beccheggio, imbardata. Zero = equilibrio dei momenti. Un valore diverso da zero comincia a ruotare il velivolo: diviso per Ixx, Iyy, Izz da le accelerazioni angolari, cioe quanto in fretta cambiano p, q, r.)", Access.Twig);
        /* 34 */ outputs.AddNumber("Aircraft CL", "CLa",
            "Lift coefficient of the whole aircraft, tail included, on the wing area; in a turn with the effect of the rotation. For Operating CL of Diagrams.\n(Coefficiente di portanza del velivolo intero, coda compresa, sulla superficie dell'ala; in virata con l'effetto della rotazione. Per Operating CL di Diagrams.)");
        /* 35 */ outputs.AddLine("Acceleration Vectors", "Acc",
            "Angular velocity omega (components p, q, r along the body axes: roll, pitch, yaw rate), radial acceleration omega x V and tangential acceleration dV/dt of the CG. Empty with Show Acceleration off.\n(Velocita angolare omega, di componenti p, q, r lungo gli assi corpo: velocita di rollio, beccheggio, imbardata; accelerazione radiale omega x V e accelerazione tangenziale dV/dt del baricentro. Vuota con Show Acceleration spento.)", Access.Twig);
        /* 36 */ outputs.AddMesh("Acceleration Tips", "AccT",
            "Arrow heads of Acceleration Vectors.\n(Punte delle frecce di Acceleration Vectors.)", Access.Twig);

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

        if (LeggiCondizione(accesso, 1, diagnostica) is not { } condizione) return;

        if (IngressoOpenVsp.Leggi(accesso, 2, diagnostica) is not { } cartellaOpenVsp) return;
        string cartellaLavoro = LeggiCartellaLavoro(accesso, 3, "VSPAERO");
        accesso.GetItem(4, out double scala);
        accesso.GetItem(5, out int strisce);
        accesso.GetItem(6, out bool stabilita);
        if (!accesso.GetItem(11, out double ingrandimentoCoda))
            ingrandimentoCoda = IngrandimentoPredefinito;
        else if (!(ingrandimentoCoda > 0.0))
        {
            diagnostica.Avviso("Tail Scale", $"Il fattore di disegno deve essere positivo: uso {IngrandimentoPredefinito:0}.");
            ingrandimentoCoda = IngrandimentoPredefinito;
        }
        if (accesso.GetItem(12, out double ingrandimentoVelocita) && !(ingrandimentoVelocita >= 0.0))
        {
            diagnostica.Avviso("Velocity Difference Scale", "Il fattore di disegno non puo essere negativo: uso 0, la scala fatta per la virata.");
            ingrandimentoVelocita = 0.0;
        }
        accesso.GetItem(15, out bool mostraSemiali);
        accesso.GetItem(17, out bool mostraDettaglio);
        accesso.GetItem(19, out bool mostraAccelerazione);
        bool daTerra = InterruttoriCanvas.Stato(Document, InterruttoriCanvas.VistaTerra) is true;

        if (!accesso.GetItem(13, out double lunghezzaMomento))
            lunghezzaMomento = LunghezzaMomentoPredefinita;
        else if (!(lunghezzaMomento > 0.0))
        {
            diagnostica.Avviso("Moment Scale", $"La lunghezza deve essere positiva: uso {LunghezzaMomentoPredefinita:0} m.");
            lunghezzaMomento = LunghezzaMomentoPredefinita;
        }

        /* Altre superfici: piano orizzontale, deriva... nello stesso calcolo, nell'ordine dato. */
        List<DefinizioneAla> altre = [];
        if (accesso.GetIPears(7, out IPear[] datiAltre) && datiAltre is not null)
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
        if (accesso.GetItem(8, out Plane pianoCorpo) && pianoCorpo.IsValid)
        {
            ternaCorpo = new TernaRiferimento("Body", pianoCorpo.XAxis.AlDominio(), pianoCorpo.YAxis.AlDominio(), pianoCorpo.ZAxis.AlDominio());

            Point3d polo = CostruttoreAla.PuntoRhino(condizione.PoloMomenti);
            polo.Transform(UnitaDocumento.DaMetri());
            if (polo.DistanceTo(pianoCorpo.Origin) > 0.001 * UnitaDocumento.UnMetro())
                diagnostica.Avviso("Body Frame", "L'origine del Body Frame non e quella del Wind Frame: i momenti restano attorno all'origine del Wind Frame. Collega Flight Condition anche al Body Frame.");
        }

        /* Peso: direzione dalla terna terra, modulo dalla massa. Servono tutte e due. */
        Aeronautica.Geometria.Vettore3D? verticale = accesso.GetItem(9, out Plane pianoTerra) && pianoTerra.IsValid
            ? pianoTerra.ZAxis.AlDominio() : null;
        double? massa = accesso.GetItem(10, out double massaLetta) ? massaLetta : null;
        if (massa is <= 0.0)
        {
            diagnostica.Avviso("Mass", "La massa deve essere positiva: niente confronto con il peso.");
            massa = null;
        }
        else if (verticale is not null && massa is null)
            diagnostica.Avviso("Mass", "Earth Frame da la direzione del peso: collega anche Mass per confrontarlo con la risultante.");
        else if (verticale is null && massa is not null)
            diagnostica.Avviso("Earth Frame", "Con la massa serve anche Earth Frame, che da la direzione del peso.");

        #endregion

        #region Raffica

        /* Solo la raffica cambia le forze: il vento costante no. Viene prima della virata, che per inerzia e quella del volo di prima. */
        string notaRaffica = string.Empty;
        if (ConRaffica(accesso, IngressoAria, diagnostica, condizione) is not { } primoIstante)
            return;
        condizione = primoIstante;
        if (condizione.PrimaDellaRaffica is { } voloPrima)
        {
            notaRaffica = $"\r\n\r\nGUST, FIRST INSTANT / RAFFICA, PRIMO ISTANTE (sharp edged, no pilot reaction / netta, senza reazione del pilota)\r\n  AoA {voloPrima.IncidenzaGradi:F2} -> {condizione.IncidenzaGradi:F2} deg   Beta {voloPrima.DerapataGradi:F2} -> {condizione.DerapataGradi:F2} deg   V {voloPrima.Corrente.Vinf:F1} -> {condizione.Corrente.Vinf:F1} m/s";
            if (Math.Abs(condizione.IncidenzaGradi) > CondizioneVolo.IncidenzaDiAvviso)
                diagnostica.Avviso("Air Motion", $"Con la raffica l'incidenza arriva a {condizione.IncidenzaGradi:0.#} gradi: vicina o oltre lo stallo, che VSPAERO non vede. Il carico vero sarebbe piu piccolo.");
        }

        #endregion

        #region Virata

        /* Virata: con derapata nulla il rollio di Earth Frame decide la velocita angolare. Con derapata e una scivolata
           rettilinea, come nel bilancio delle forze. */
        string notaRollio = string.Empty;
        if (verticale is { } giuRhino)
        {
            Aeronautica.Geometria.Vettore3D giuCorpo = TerneVelivolo.DaRhinoACorpo(giuRhino);
            CondizioneVolo inVolo = condizione.PrimaDellaRaffica ?? condizione;
            double rollioGradi = VirataStazionaria.RollioGradi(giuCorpo);
            if (Math.Abs(rollioGradi) >= VirataStazionaria.RollioMinimoGradi)
            {
                if (Math.Abs(inVolo.DerapataGradi) >= Traiettoria.DerapataNullaGradi)
                    notaRollio = $"\r\n\r\nROLL WITH SIDESLIP / ROLLIO CON DERAPATA: straight sideslip, no p, q, r (turn: Beta 0{(condizione.PrimaDellaRaffica is null ? string.Empty : " before the gust")}) / scivolata rettilinea, senza p, q, r (virata: Beta 0{(condizione.PrimaDellaRaffica is null ? string.Empty : " prima della raffica")})";
                else if (VirataStazionaria.DaAssetto(giuCorpo, inVolo.VelocitaCorpo) is { } virataAssetto)
                    condizione = condizione.ConVirata(virataAssetto);
                else
                    diagnostica.Avviso("Earth Frame", $"Rollio {rollioGradi:0.#} gradi: oltre {VirataStazionaria.RollioMassimoGradi:0} gradi, o con la traiettoria quasi verticale, la virata coordinata non si calcola. Momenti e bilancio sono senza rotazione.");
            }
        }

        #endregion

        if (!LeggiFacoltativo(accesso, 18, "Fuselage", "Fuselage del componente Fuselage", diagnostica, out DefinizioneFusoliera? fusoliera)) return;
        MomentoFusoliera? momentoFusoliera = fusoliera is null ? null : MomentoFusoliera.Da(fusoliera);

        #region Calcolo (o ultimo calcolo, se nulla e cambiato)

        string percorsoVsp3 = System.IO.Path.Combine(cartellaLavoro, NomeFile + ".vsp3");
        bool calcolaDerivate = stabilita || condizione.InVirata;
        ScriptVspAero script = ScrittoreScriptVspAero.ScriviCalcoli(ala, condizione, percorsoVsp3, Math.Max(strisce, 2), calcolaDerivate, altreSuperfici: altre);

        List<DefinizioneAla> superfici = [ala, .. altre];

        /* La chiave comprende la cartella e la versione di OpenVSP (un errore dipende da quelle) e i file dei profili. */
        string chiave = string.Join("\n", EsecutoreVspScript.Impronta(cartellaOpenVsp, superfici), script.Testo);
        CasoCalcolato caso = _calcoli.Chiedi(chiave, arresto => Calcola(script, chiave, calcolaDerivate, cartellaOpenVsp, arresto), annullamento);

        if (caso.Risultato is not RisultatoCaricoApertura risultatoTotale)
        {
            /* Il diario resta visibile anche quando il calcolo non riesce. */
            accesso.SetTwig(14, caso.Diario, null, null);
            diagnostica.Errore("VSPAERO", caso.Errore ?? "Calcolo non riuscito: vedi Log.");
            return;
        }

        double pressioneDinamica = condizione.Corrente.PressioneDinamica;

        RiferimentiVspAero riferimenti = RiferimentiVspAero.Da(ala, condizione.PoloMomenti);
        /* Dove deriva e piano di coda si toccano appena VSPAERO da un picco locale: si toglie dalle strisce e dai totali. */
        CaricoSenzaContatto? contatto = ContattoSuperfici.Applica(risultatoTotale, superfici, condizione.PoloMomenti, condizione.IncidenzaGradi);
        if (contatto is not null)
        {
            risultatoTotale = contatto.Carico with { CL = risultatoTotale.CL + contatto.AreaPortanza / riferimenti.Sref };
            caso = caso with { Coefficienti = contatto.Coefficienti(caso.Coefficienti, riferimenti) };
            if (contatto.Grande)
                diagnostica.Avviso(CaricoSenzaContatto.TitoloAvviso, CaricoSenzaContatto.TestoAvviso);
        }

        caso = caso with { Derivate = caso.Derivate?.SenzaRumore(riferimenti, condizione.Corrente.Vinf, condizione.IncidenzaGradi,
            /* Con una raffica in virata la derapata e di un istante: la pulizia resta quella di prima, cosi il confronto prima / dopo non cambia metodo. */
            (condizione.PrimaDellaRaffica ?? condizione).DerapataGradi,
            superfici.SelectMany(superficie => superficie.Mobili).Where(mobile => mobile.Tipo is TipoSuperficieMobile.Aileron or TipoSuperficieMobile.Rudder).Select(mobile => mobile.Nome), DerivateStabilitaVspAero.VelivoloSimmetrico(superfici)).ConStrisce(risultatoTotale, riferimenti.Sref, condizione.IncidenzaGradi, condizione.DerapataGradi) };

        if (contatto is not null)
            caso = caso with { Derivate = caso.Derivate is { } derivateIntere ? contatto.Derivate(derivateIntere, riferimenti) : null };

        /* Resistenza di profilo di XFOIL sulle strisce come le stampa VSPAERO: tutto quello che segue la comprende. */
        string sintesiProfili = string.Empty;
        if (IngressoPolariProfili.Leggi(accesso, 14, diagnostica) is { } polariProfili)
        {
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

        if (momentoFusoliera is not null)
            caso = caso with { Derivate = caso.Derivate?.ConFusoliera(momentoFusoliera, condizione.IncidenzaGradi, condizione.DerapataGradi, riferimenti) };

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
        Curve distribuzione = disegno.Distribuzione.CopiaTrasformata(daMetri);
        Curve? ellittica = disegno.Ellittica?.CopiaTrasformata(daMetri);
        Mesh nastro = disegno.Nastro.CopiaTrasformata(daMetri);
        AvvisaFuoriScala(ala.Nome, disegno, risultato);

        /* Striscia con un carico impossibile rispetto alle altre: nel disegno si taglia, ma la sua forza resta nella somma. */
        void AvvisaFuoriScala(string nome, DisegnoCaricoApertura disegnata, RisultatoCaricoApertura carico)
        {
            if (disegnata.FuoriScala.Count == 0) return;
            int peggiore = disegnata.FuoriScala.MaxBy(i => Math.Abs(disegnata.CaricoNormalizzato[i]));
            diagnostica.Avviso("Load Ribbon", Invariant($"{nome}: {disegnata.FuoriScala.Count} strisce su {carico.Stazioni.Count} hanno un carico fuori scala, fino a cl*c/cref = {disegnata.CaricoNormalizzato[peggiore]:0.00} a {Math.Abs(carico.Stazioni[peggiore].Y):0.00} m dalla radice, contro {CaricoApertura.CaricoTipico(disegnata.CaricoNormalizzato):0.00} delle altre. Succede dove due superfici si toccano. Nel disegno sono tagliate; nelle forze e nei momenti restano, quindi quelli di questa superficie sono da prendere con cautela."));
        }

        #region Altre superfici e risultanti L e D

        List<Curve> distribuzioniAltre = [];
        List<Line> vettoriForze = [], risultanti = [];
        List<Mesh> punteRisultanti = [];
        List<EtichettaColorata> etichetteForze = [];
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
        double superficieRiferimento = caratteristiche.Superficie;
        double lunghezzaUnitaria = scala * 4.0 / (pressioneDinamica * superficieRiferimento) * UnitaDocumento.UnMetro();

        static string Volte(double fattore) => fattore == 1.0 ? "" : Invariant($" (x{fattore:0.##})");

        /* Nelle etichette il nome della superficie per intero: W da sola e anche il peso. */
        static string NomeDi(string pedice) => pedice switch { "W" => "wing", "H" => "tail", _ => "fin" };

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

            /* Sulla deriva la portanza e laterale: VSPAERO la mette nella forza (cx, cy, cz), non nel cl della striscia. */
            double portanza = forze.Portanza;
            Vector3d frecciaPortanza = direzionePortanza * (ingrandimento * portanza * lunghezzaUnitaria);
            if (pedice == "V" && carico.Risultante(pressioneDinamica) is { } forzaDeriva)
            {
                portanza = forzaDeriva.Scalare(lateraleVsp);
                frecciaPortanza = TerneVelivolo.DaVspARhino(lateraleVsp).AlVettore3d() * (ingrandimento * portanza * lunghezzaUnitaria);
                righeForze.Add($"     L lateral / laterale {portanza:F1} N   (+ right / a destra)");
            }
            Vector3d frecciaResistenza = direzioneResistenza * (ingrandimentoResistenza * forze.Resistenza * lunghezzaUnitaria);
            Point3d puntaPortanza = fuoco + frecciaPortanza, puntaResistenza = fuoco + frecciaResistenza;
            if (mostraDettaglio)
            {
                vettoriForze.Add(new Line(fuoco, puntaPortanza));
                vettoriForze.Add(new Line(fuoco, puntaResistenza));
                Punta(puntaPortanza, frecciaPortanza, 0.10);
                Punta(puntaResistenza, frecciaResistenza, 0.10);
                etichetteForze.Add(new(Invariant($"L {NomeDi(pedice)} = {portanza:F0} N{Volte(ingrandimento)}"), GeometriaTerne.PostoEtichettaForza(puntaPortanza, frecciaPortanza, UnitaDocumento.UnMetro()), Tavolozza.Aria));
                etichetteForze.Add(new(Invariant($"D {NomeDi(pedice)} = {forze.Resistenza:F1} N{Volte(ingrandimentoResistenza)}"), GeometriaTerne.PostoEtichettaForza(puntaResistenza, frecciaResistenza, UnitaDocumento.UnMetro()), Tavolozza.Aria));
            }

            if (carico.Risultante(pressioneDinamica) is not { } risultante)
                return;

            Aeronautica.Geometria.Vettore3D inRhino = TerneVelivolo.DaVspARhino(risultante);
            righeForze.Add($"     R {risultante.Modulo:F1} N   body axes / assi corpo: X {inRhino.Scalare(ternaCorpo.AsseX):F1}  Y {inRhino.Scalare(ternaCorpo.AsseY):F1}  Z {inRhino.Scalare(ternaCorpo.AsseZ):F1} N");

            Vector3d freccia = inRhino.AlVettore3d() * (ingrandimento * lunghezzaUnitaria);
            if (freccia.Length <= 0.001 * UnitaDocumento.UnMetro() || (pedice != "W" && !mostraDettaglio))
                return;

            Point3d puntaRisultante = fuoco + freccia;
            risultanti.Add(new Line(fuoco, puntaRisultante));
            Punta(puntaRisultante, freccia, 0.15);
            /* La risultante dell'ala finisce accanto a quella di tutto il velivolo: la sua etichetta sta a meta freccia. */
            etichetteForze.Add(new(Invariant($"R {NomeDi(pedice)} = {risultante.Modulo:F0} N{Volte(ingrandimento)}"), pedice == "W" ? fuoco + 0.5 * freccia : GeometriaTerne.PostoEtichettaForza(puntaRisultante, freccia, UnitaDocumento.UnMetro()), Tavolozza.Aria));
        }

        Forze("W", ala, risultato);

        List<Line> vettoriTutti = [.. vettori];
        List<(string Pedice, string Nome, DefinizioneAla Superficie, RisultatoCaricoApertura Carico, Transform InPosizione)> daDisegnare = [];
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
                daDisegnare.Add((pedice, altra.Nome, altra, caricoAltra, daMetri));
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
                daDisegnare.Add((pedice, altra.Nome, inPiano, Corretto(caricoInPiano, inPiano, diagnostica), daMetri * inPosizione));
            }
        }

        /* Lo stesso ingrandimento per tutte, il piu piccolo che serve: cosi coda e deriva si confrontano a occhio. */
        double ingrandimentoCarico = daDisegnare.Select(altra =>
        {
            CaratteristicheAla sue = CaratteristicheAla.Calcola(altra.Superficie);
            double tipico = CaricoApertura.CaricoTipico(CaricoApertura.CarichiNormalizzati(CalcolatoreSezioniAla.Calcola(altra.Superficie), altra.Carico, sue.CordaMediaAerodinamica));
            return CaricoApertura.Ingrandimento(ingrandimentoCoda, tipico, scala, sue.Apertura);
        }).DefaultIfEmpty(ingrandimentoCoda).Min();

        /* Carico in apertura di ogni superficie in piano, portato al suo posto. */
        foreach ((string pedice, string nome, DefinizioneAla superficie, RisultatoCaricoApertura carico, Transform inPosizione) in daDisegnare)
        {
            CaratteristicheAla caratteristicheAltra = CaratteristicheAla.Calcola(superficie);
            double clAltra = (carico.Forze(pressioneDinamica)?.Portanza ?? 0.0) / (pressioneDinamica * caratteristicheAltra.Superficie);
            DisegnoCaricoApertura disegnoAltra = GeometriaCaricoApertura.Costruisci(
                CalcolatoreSezioniAla.Calcola(superficie), carico with { CL = clAltra },
                caratteristicheAltra.CordaMediaAerodinamica, caratteristicheAltra.Superficie, caratteristicheAltra.Apertura, superficie.Simmetrica, scala * ingrandimentoCarico);
            AvvisaFuoriScala(nome, disegnoAltra, carico);

            vettoriTutti.AddRange(disegnoAltra.Vettori.Select(linea => { linea.Transform(inPosizione); return linea; }));
            Curve curva = disegnoAltra.Distribuzione.CopiaTrasformata(inPosizione);
            distribuzioniAltre.Add(curva);
            etichetteForze.Add(new(Invariant($"cl*c {NomeDi(pedice)}{Volte(ingrandimentoCarico)}"), curva.PointAtNormalizedLength(0.75), Tavolozza.Aria, TipoEtichetta.Portanza));
            nastro.Append(disegnoAltra.Nastro.CopiaTrasformata(inPosizione));
        }

        righeForze.Add($"  Total / totale: L {sommaPortanza:F1} N   D {sommaResistenza:F2} N   CL = sum(cl dA)/Sref = {sommaClArea / superficieRiferimento:F4} (VSPAERO CLtot {risultatoTotale.CL:F4})");
        vettori = [.. vettoriTutti];

        #endregion

        accesso.SetTwig(0, vettori, null, null);
        MetaData aerodinamica = MetaData.Empty.ConColore(Tavolozza.Aria);
        accesso.SetItem(1, distribuzione, aerodinamica);
        var nastri = GeometriaCaricoApertura.PerColore(nastro, Tavolozza.Aria);
        accesso.SetTwig(2, [.. nastri.Select(pezzo => pezzo.Mesh)], [.. nastri.Select(pezzo => Colori.Banda(pezzo.Colore, OpacitaNastro))], null);
        if (ellittica is not null)
            accesso.SetItem(3, ellittica, MetaData.Empty.ConColore(Tavolozza.Neutro));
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
        List<EtichettaColorata> etichette = [new("AC", fuoco, Tavolozza.Aria)];

        /* Tutte le superfici insieme, poi le due semiali, ognuna dalle sue strisce come le stampa VSPAERO: con gli
           alettoni deflessi i due punti non sono simmetrici. */
        double yRadice = Math.Abs(sezioni[0].BordoEntrata.Y), yEstremita = Math.Abs(sezioni[^1].BordoEntrata.Y);
        List<CentroCalcolato> centri = [new("CP", risultatoTotale.CentroPressione(condizione.PoloMomenti), -yEstremita, yEstremita)];
        if (ala.Simmetrica)
        {
            centri.Add(new("CP right", parti[0].Semiala(destra: true).CentroPressione(condizione.PoloMomenti), yRadice, yEstremita));
            centri.Add(new("CP left", parti[0].Semiala(destra: false).CentroPressione(condizione.PoloMomenti), -yEstremita, -yRadice));
        }

        /* Di solito basta il centro complessivo, il primo. Un centro fuori dalla sua semiala non si disegna: sarebbe un
           punto nell'aria. La sintesi dice dove cade. */
        List<Point3d> centriPressione = [];
        foreach (CentroCalcolato centro in centri.Take(mostraSemiali ? centri.Count : 1).Where(centro => centro.Dentro))
        {
            Point3d punto = CostruttoreAla.PuntoRhino(centro.Punto!.Value);
            punto.Transform(daMetri);
            centriPressione.Add(punto);
            etichette.Add(new(centro.Nome, punto, Tavolozza.Aria));
        }
        Point3d puntoEtichettaCL = fuoco + Vector3d.ZAxis * (0.25 * scala * UnitaDocumento.UnMetro());
        etichette.Add(new(Invariant($"CL = {risultato.CL:F3}"), puntoEtichettaCL, Tavolozza.Aria));

        /* La curva del carico e nascosta e il bordo della banda: qui c'e il suo nome. L'ellisse di confronto ha il suo se si vede: con l'uscita
           nascosta, come nei file salvati con la 2.1.0, sarebbe un'etichetta su niente. Vale lo stato dell'uscita al momento del calcolo. */
        etichette.Add(new("cl*c", distribuzione.PointAtNormalizedLength(0.75), Tavolozza.Aria, TipoEtichetta.Portanza));
        if (ellittica is not null && Parameters.Output(3).Display != ObjectDisplay.Hidden)
            etichette.Add(new("Elliptic (same CL)", ellittica.PointAtNormalizedLength(0.62), Tavolozza.Neutro, TipoEtichetta.Portanza));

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
        /* CL del velivolo intero: quello di VSPAERO, in virata piu l'effetto di p, q, r se ci sono le derivate. */
        accesso.SetItem(34, condizione.InVirata && caso.Derivate?.InVirata("CL", adimensionali) is double clInVirata ? clInVirata : risultatoTotale.CL);

        string sintesiVirata = ScriviVirata(accesso, diagnostica, caso.Derivate, condizione, adimensionali, risultato, sezioni, caratteristiche, scala, ingrandimentoVelocita, DerivateStabilitaVspAero.VelivoloSimmetrico(superfici), daMetri, out EtichettaColorata[] etichetteVelocita);
        string sintesiStabilita = stabilita ? SintesiStabilita(diagnostica, caso.Derivate, condizione, cordaMomenti) : string.Empty;

        /* Momento delle forze d'inerzia, solo in virata: con i momenti d'inerzia dati o stimati. */
        InerziaVelivolo? inerzia = null;
        if (accesso.GetItem(16, out Vector3d inerziaLetta))
        {
            inerzia = new InerziaVelivolo(inerziaLetta.X, inerziaLetta.Y, inerziaLetta.Z);
            if (!inerzia.Valida)
            {
                diagnostica.Avviso("Moments of Inertia", "Ixx, Iyy, Izz devono essere positivi e nessuno piu grande della somma degli altri due: uso la stima.");
                inerzia = null;
            }
        }
        if (inerzia is null && massa is double massaStima)
            inerzia = InerziaVelivolo.Stima(massaStima, superfici);
        /* I testi danno le componenti sulla terna collegata a Body Frame, come Body Moments; anche Ixx, Iyy, Izz sono di quella terna. */
        Aeronautica.Geometria.Vettore3D NellaTerna(Aeronautica.Geometria.Vettore3D vettoreRhino) => new(vettoreRhino.Scalare(ternaCorpo.AsseX), vettoreRhino.Scalare(ternaCorpo.AsseY), vettoreRhino.Scalare(ternaCorpo.AsseZ));
        Aeronautica.Geometria.Vettore3D DallaTerna(Aeronautica.Geometria.Vettore3D vettore) => ternaCorpo.AsseX * vettore.X + ternaCorpo.AsseY * vettore.Y + ternaCorpo.AsseZ * vettore.Z;
        Aeronautica.Geometria.Vettore3D momentoInerzia = condizione.InVirata && inerzia is not null
            ? inerzia.Momento(NellaTerna(TerneVelivolo.DaCorpoARhino(condizione.Virata!.VelocitaAngolareCorpo))) : default;
        Aeronautica.Geometria.Vettore3D? momentoAerodinamico = null;
        Aeronautica.Geometria.Vettore3D dallaFusoliera = momentoFusoliera is null ? default
            : NellaTerna(TerneVelivolo.DaCorpoARhino(momentoFusoliera.Momento(pressioneDinamica, condizione.IncidenzaGradi, condizione.DerapataGradi)));

        string sintesiMomenti = string.Empty;
        if (caso.Coefficienti?.Momenti(pressioneDinamica, caratteristiche.Superficie, caratteristiche.Apertura, cordaMomenti, ternaCorpo) is { } sulleSuperfici)
        {
            Aeronautica.Geometria.Vettore3D momentiBase = sulleSuperfici + dallaFusoliera;
            Aeronautica.Geometria.Vettore3D momenti = momentiBase;
            if (incrementi is { } conRotazione)
            {
                CoefficientiVspAero inVirata = caso.Coefficienti with
                {
                    CmX = caso.Coefficienti.CmX + conRotazione.Momento.X,
                    Cm = caso.Coefficienti.Cm + conRotazione.Momento.Y,
                    CmZ = caso.Coefficienti.CmZ + conRotazione.Momento.Z,
                };
                momenti = inVirata.Momenti(pressioneDinamica, caratteristiche.Superficie, caratteristiche.Apertura, cordaMomenti, ternaCorpo)!.Value + dallaFusoliera;
            }
            accesso.SetTwig(22, new[] { momenti.X, momenti.Y, momenti.Z }, null, null);
            momentoAerodinamico = momenti;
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
            if (momentoFusoliera is not null)
                contributi.Add(("fuselage", DallaTerna(dallaFusoliera).AlVettore3d()));
            if (incrementi is { Momento: var daRotazione })
                contributi.Add(("p,q,r", TerneVelivolo.DaVspARhino(new Aeronautica.Geometria.Vettore3D(
                    pressionePerSuperficie * caratteristiche.Apertura * daRotazione.X,
                    pressionePerSuperficie * cordaMomenti * daRotazione.Y,
                    pressionePerSuperficie * caratteristiche.Apertura * daRotazione.Z)).AlVettore3d()));
            if (momentoInerzia.Modulo > 0.0)
                contributi.Add((NomeInerzia, DallaTerna(momentoInerzia).AlVettore3d()));
            Vector3d somma = contributi.Aggregate(Vector3d.Zero, (parziale, contributo) => parziale + contributo.Momento);
            contributi.Add((NomeResiduo, somma));
            accesso.SetTwig(33, new[] { ternaCorpo.AsseX, ternaCorpo.AsseY, ternaCorpo.AsseZ }.Select(asse => somma * asse.AlVettore3d()).ToArray(), null, null);
            sintesiMomenti += SintesiContributi(contributi, ternaCorpo);

            /* Un momento e un vettore libero: si disegna sopra il baricentro, piu in alto delle superfici e della punta
               della risultante, che parte dallo stesso punto e finirebbe sulle frecce dei momenti. */
            Point3d polo = CostruttoreAla.PuntoRhino(condizione.PoloMomenti), origineMomenti = polo;
            origineMomenti.Z = Math.Max(origineMomenti.Z, Ingombro.Di(superfici, null).ZMassimo);
            polo.Transform(daMetri);
            origineMomenti.Transform(daMetri);
            if (risultatoTotale.Risultante(pressioneDinamica) is { } forzaTotale)
                origineMomenti.Z = Math.Max(origineMomenti.Z, polo.Z
                    + TerneVelivolo.DaVspARhino(forzaTotale + (incrementi?.Forza ?? default) * pressionePerSuperficie).AlVettore3d().Z * lunghezzaUnitaria);
            origineMomenti.Z += AltezzaMomenti * UnitaDocumento.UnMetro();
            /* Da terra il momento d'inerzia non c'e: al suo posto la somma dei momenti dell'aria, quella che tiene in rotazione la massa. */
            List<(string Nome, Vector3d Momento)> disegnati = daTerra
                ? [.. contributi.Select(contributo => contributo.Nome == NomeInerzia ? (NomeSommaMomenti, somma - contributo.Momento) : contributo)] : contributi;
            double massimo = disegnati.Max(contributo => contributo.Momento.Length);
            double lunghezzaMassima = lunghezzaMomento * UnitaDocumento.UnMetro();
            double metriPerNewtonMetro = massimo > 0.0 ? lunghezzaMassima / massimo : 0.0;
            List<Point3d> postiEtichette = [];
            List<Line> lineeMomenti = [];
            List<Mesh> punteMomenti = [];
            List<MetaData> coloriMomenti = [];
            foreach ((string nome, Vector3d momento) in disegnati.Where(contributo => mostraDettaglio || contributo.Nome is NomeInerzia or NomeSommaMomenti or NomeResiduo))
            {
                System.Drawing.Color colore = nome == NomeResiduo ? Tavolozza.Residuo(momento.Length, Tavolozza.MomentoTrascurabile * pressionePerSuperficie * cordaMomenti) : nome == NomeInerzia ? Tavolozza.Inerzia : Tavolozza.Aria;
                Vector3d freccia = momento * metriPerNewtonMetro;
                bool visibile = freccia.Length > 0.02 * lunghezzaMassima;
                Point3d vertice = origineMomenti;
                if (visibile)
                {
                    (Line linea, Mesh punteDoppie) = GeometriaTerne.FrecciaMomento(origineMomenti, freccia, lunghezzaMassima, UnitaDocumento.UnMetro());
                    vertice = linea.To;
                    lineeMomenti.Add(linea);
                    coloriMomenti.Add(MetaData.Empty.ConColore(colore));
                    punteMomenti.Add(punteDoppie);
                }
                /* I momenti troppo piccoli per vedersi restano nella sintesi; la somma ha sempre l'etichetta, anche nulla. */
                string componenti = nome == NomeResiduo
                    ? Invariant($"\nroll {momento * ternaCorpo.AsseX.AlVettore3d():F0}, pitch {momento * ternaCorpo.AsseY.AlVettore3d():F0}, yaw {momento * ternaCorpo.AsseZ.AlVettore3d():F0} N m")
                    : nome == NomeSommaMomenti ? Invariant($"\nneeded by this turn {momentoInerzia.Modulo:F0} N m") : "";
                if (visibile || nome == NomeResiduo)
                {
                    Point3d posto = GeometriaTerne.PostoEtichettaMomento(vertice, postiEtichette, UnitaDocumento.UnMetro());
                    postiEtichette.Add(posto);
                    etichetteForze.Add(new(Invariant($"M {nome} = {momento.Length:F0} N m{componenti}"), posto, colore));
                }
            }
            accesso.SetTwig(29, [.. lineeMomenti], [.. coloriMomenti], null);
            accesso.SetTwig(30, [.. punteMomenti], [.. coloriMomenti], null);
        }

        #endregion

        #region Risultante e peso

        string sintesiPeso = string.Empty;
        Aeronautica.Geometria.Vettore3D? pesoCorpo = null, inerziaCorpo = null, residuaCorpo = null;
        (double Radiale, double Tangenziale) accelerazioni = default;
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
                List<MetaData> coloriForze = [];
                /* Nel riferimento del pilota: la forza d'inerzia e opposta all'accelerazione, somma della parte radiale (virata) e di quella tangenziale (velocita che cambia). */
                Aeronautica.Geometria.Vettore3D risultanteRhino = TerneVelivolo.DaVspARhino(totale), pesoRhino = giu * (bilancio.Peso / giu.Modulo), inerziaRhino = bilancio.ForzaInerzia;
                Aeronautica.Geometria.Vettore3D residuaRhino = risultanteRhino + pesoRhino + inerziaRhino;
                accelerazioni = bilancio.Accelerazioni;
                (pesoCorpo, inerziaCorpo, residuaCorpo) = (NellaTerna(pesoRhino), NellaTerna(inerziaRhino), NellaTerna(residuaRhino));
                List<(string Nome, Vector3d Forza, System.Drawing.Color Colore)> forze =
                [
                    (NomeRisultante, risultanteRhino.AlVettore3d(), Tavolozza.Aria),
                    ("Weight", pesoRhino.AlVettore3d(), Tavolozza.Massa),
                ];
                /* In volo rettilineo quasi in equilibrio resta una tangenziale di pochi newton: la freccia non si vedrebbe.
                   Da terra la forza d'inerzia non esiste: la somma di risultante e peso e la forza che curva la strada e cambia la velocita. */
                if (condizione.InVirata || inerziaRhino.Modulo > 0.002 * bilancio.Peso)
                {
                    if (daTerra)
                        forze.Add((NomeSommaForze, (risultanteRhino + pesoRhino).AlVettore3d(), Tavolozza.Moto));
                    else
                        forze.Add((NomeForzaInerzia, inerziaRhino.AlVettore3d(), Tavolozza.Inerzia));
                }
                forze.Add(("F residual", residuaRhino.AlVettore3d(), Tavolozza.Residuo(residuaRhino.Modulo, Tavolozza.ForzaTrascurabile * bilancio.Peso)));
                foreach ((string nome, Vector3d forza, System.Drawing.Color colore) in forze)
                {
                    coloriForze.Add(MetaData.Empty.ConColore(colore));
                    Vector3d freccia = forza * lunghezzaUnitaria;
                    Point3d vertice = baricentro + freccia;
                    linee.Add(new Line(baricentro, vertice));
                    punte.Add(GeometriaTerne.Punta(vertice, freccia, Math.Min(0.2 * freccia.Length, 0.15 * UnitaDocumento.UnMetro())));
                    string dettaglio = nome switch
                    {
                        NomeRisultante => Invariant($"\nload factor n = R/W = {forza.Length / bilancio.Peso:F2}"),
                        NomeForzaInerzia => Invariant($"\nradial a {bilancio.Accelerazioni.Radiale:F2}, tangential {bilancio.Accelerazioni.Tangenziale:F2} m/s2"),
                        NomeSommaForze => Invariant($"\nneeded by this path: m a = {inerziaRhino.Modulo:F0} N"),
                        _ => "",
                    };
                    /* La somma punta come la freccia di omega x V, che ha l'etichetta sulla punta: la sua sta a meta. */
                    Point3d posto = nome == NomeSommaForze ? baricentro + freccia * 0.5 : GeometriaTerne.PostoEtichettaForza(vertice, freccia, UnitaDocumento.UnMetro());
                    etichetteForze.Add(new(Invariant($"{nome} = {forza.Length:F0} N{dettaglio}"), posto, colore));
                }

                #region Accelerazione del baricentro: omega, omega x V e dV/dt

                if (mostraAccelerazione)
                {
                    List<Line> lineeAccelerazione = [];
                    List<Mesh> punteAccelerazione = [];
                    /* Sotto 0.05 m/s2 la freccia non si vedrebbe: la velocita e in pratica costante. */
                    const double AccelerazioneMinima = 0.05;
                    void Accelerazione(string nome, Aeronautica.Geometria.Vettore3D perMassa, double valore)
                    {
                        if (Math.Abs(valore) < AccelerazioneMinima) return;
                        Vector3d freccia = perMassa.AlVettore3d() * lunghezzaUnitaria;
                        Point3d vertice = baricentro + freccia;
                        lineeAccelerazione.Add(new Line(baricentro, vertice));
                        punteAccelerazione.Add(GeometriaTerne.Punta(vertice, freccia, Math.Min(0.2 * freccia.Length, 0.15 * UnitaDocumento.UnMetro())));
                        etichetteForze.Add(new(Invariant($"{nome} = {valore:F2} m/s2"), GeometriaTerne.PostoEtichettaForza(vertice, freccia, UnitaDocumento.UnMetro()), Tavolozza.Moto, TipoEtichetta.Accelerazioni));
                    }
                    Accelerazione("\u03c9 \u00d7 V", bilancio.Centripeta, bilancio.Accelerazioni.Radiale);
                    Accelerazione("dV/dt", bilancio.Tangenziale, bilancio.Accelerazioni.Tangenziale);

                    if (condizione.Virata is { } virata && condizione.InVirata)
                    {
                        /* omega e verticale come il peso: dal baricentro i due vettori si coprirebbero. E un vettore libero, si sposta di lato, verso il centro della virata. */
                        Vector3d omega = TerneVelivolo.DaCorpoARhino(virata.VelocitaAngolareCorpo).AlVettore3d(), lato = bilancio.Centripeta.AlVettore3d();
                        lato.Unitize();
                        double gradi = omega.Length * 180.0 / Math.PI;
                        omega.Unitize();
                        Point3d origine = baricentro + lato * UnitaDocumento.UnMetro();
                        double lunga = 0.5 * bilancio.Peso * lunghezzaUnitaria;
                        (Line linea, Mesh punteDoppie) = GeometriaTerne.FrecciaMomento(origine, omega * lunga, lunga, UnitaDocumento.UnMetro());
                        lineeAccelerazione.Add(linea);
                        punteAccelerazione.Add(punteDoppie);
                        etichetteForze.Add(new(Invariant($"\u03c9 = {gradi:F1} deg/s"), GeometriaTerne.PostoEtichettaForza(linea.To, omega * lunga, UnitaDocumento.UnMetro()), Tavolozza.Moto, TipoEtichetta.Accelerazioni));
                    }
                    MetaData[] coloriAccelerazione = [.. lineeAccelerazione.Select(_ => MetaData.Empty.ConColore(Tavolozza.Moto))];
                    accesso.SetTwig(35, [.. lineeAccelerazione], coloriAccelerazione, null);
                    accesso.SetTwig(36, [.. punteAccelerazione], coloriAccelerazione, null);
                }

                #endregion

                accesso.SetTwig(25, [.. linee], [.. coloriForze], null);
                accesso.SetTwig(26, [.. punte], [.. coloriForze], null);
                accesso.SetTwig(27, new[] { bilancio.Residuo.X, bilancio.Residuo.Y, bilancio.Residuo.Z }, null, null);
                sintesiPeso = SintesiPeso(bilancio, massaVelivolo, condizione, incrementi is not null);
            }
            else
                diagnostica.Avviso("Earth Frame", "Risultante di VSPAERO non disponibile: niente confronto con il peso. Vedi Log.");
        }

        #endregion

        #region Equilibrio in parole: forze, momenti, comandi, stabilita

        if (momentoAerodinamico is { } aerodinamico)
        {
            IReadOnlyList<ComandoVerificato> comandi = caso.Derivate is { } conComandi
                ? VerificaComandi.Calcola(TerneVelivolo.DaRhinoACorpo(DallaTerna(aerodinamico + momentoInerzia)), conComandi, superfici.SelectMany(superficie => superficie.Mobili), pressionePerSuperficie, caratteristiche.Apertura, cordaMomenti) : [];
            double? puntoNeutro = caso.Derivate is { } conNeutro && conNeutro.Valori.TryGetValue(DerivateStabilitaVspAero.NomePuntoNeutro, out double xNeutro) ? xNeutro : null;
            accesso.SetItem(32, TestoEquilibrio.Scrivi(new StatoEquilibrio(pesoCorpo, inerziaCorpo, residuaCorpo, aerodinamico, momentoInerzia, inerzia, condizione.InVirata,
                comandi, puntoNeutro, condizione.PoloMomenti.X, cordaMomenti, momentoFusoliera is null ? null : dallaFusoliera) { Accelerazioni = accelerazioni, Condizione = condizione }));
            /* Nel primo istante di una raffica il pilota non ha ancora mosso niente: una corsa che non basta non e un difetto del progetto. */
            foreach (ComandoVerificato comando in comandi.Where(comando => !comando.Basta && condizione.PrimaDellaRaffica is null))
                diagnostica.Avviso("Equilibrium", $"{comando.Nome} non basta: servono {comando.NecessariaGradi:0.0} gradi e la corsa e {comando.MassimaGradi:0}. Vedi l'uscita Equilibrium.");
        }

        #endregion

        accesso.SetItem(10, Sintesi(dati) + (contatto is null ? string.Empty : "\r\n\r\n" + contatto.Testo(pressioneDinamica)) + sintesiProfili + notaRollio + notaRaffica + sintesiMomenti + sintesiPeso + sintesiStabilita + sintesiVirata + "\r\n" + string.Join("\r\n", righeForze));
        accesso.SetTwig(11, [.. centriPressione], DatiAggiuntivi.Ripeti(centriPressione.Count, aerodinamica), null);
        accesso.SetItem(12, fuoco, MetaData.Empty.ConColore(Tavolozza.Aria));
        /* Portanza e risultante di una superficie finiscono quasi nello stesso punto: una etichetta con due righe. */
        Etichette.Scrivi(accesso, 13, [.. Etichette.Riunite([.. etichette, .. etichetteForze], 0.05 * UnitaDocumento.UnMetro()), .. etichetteVelocita], piccole: etichetteVelocita.Length);
        accesso.SetTwig(19, [.. distribuzioniAltre], DatiAggiuntivi.Ripeti(distribuzioniAltre.Count, aerodinamica), null);
        accesso.SetTwig(20, [.. vettoriForze], DatiAggiuntivi.Ripeti(vettoriForze.Count, aerodinamica), null);
        accesso.SetTwig(21, [.. righeForze], null, null);
        accesso.SetTwig(23, [.. risultanti], DatiAggiuntivi.Ripeti(risultanti.Count, aerodinamica), null);
        accesso.SetTwig(24, [.. punteRisultanti], DatiAggiuntivi.Ripeti(punteRisultanti.Count, aerodinamica), null);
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
    /// Scrive lo script, lo esegue e legge i risultati; se gli stessi ingressi sono gia salvati accanto al modello, li rilegge.
    /// </summary>
    /// <remarks>
    /// Input: script con le sue parti, chiave con cui salvare il risultato, derivate chieste o no, cartella di OpenVSP, gettone che
    /// ferma il calcolo. Output: il caso calcolato, con Errore e diario se non e riuscito.
    /// Gira in secondo piano (<see cref="GestoreCalcoli{T}"/>): non tocca il componente.
    /// </remarks>
    private static CasoCalcolato Calcola(ScriptVspAero script, string chiave, bool calcolaDerivate, string cartellaOpenVsp, CancellationToken arresto)
    {
        string percorsoPolare = System.IO.Path.ChangeExtension(script.PercorsoVsp3, ".polar");

        EsitoVspScript esito = ArchivioCalcolo.RiprendiOEsegui(System.IO.Path.ChangeExtension(script.PercorsoVsp3, ".saved.txt"), chiave,
            calcolato => LettoreUscitaVspAero.Leggi(calcolato.Uscita) is not null && calcolato.FileLetto is { } polare && LettorePolareVspAero.Leggi(polare) is not null
                && (!calcolaDerivate || DerivateStabilitaVspAero.Leggi(calcolato.Uscita) is { Completa: true }),
            () => EsecutoreVspScript.EseguiParti(cartellaOpenVsp, script, 600, arresto, daLeggere: percorsoPolare));

        List<string> diario = [.. script.DaEseguire.Select(parte => $"Script: {parte.PercorsoScript}")];
        if (esito.Riletto)
            diario.Add("Stored result, VSPAERO not run / risultato salvato, VSPAERO non eseguito");
        diario.AddRange(esito.Righe);

        RisultatoCaricoApertura? risultato = esito.Riuscita ? LettoreUscitaVspAero.Leggi(esito.Uscita) : null;
        if (risultato is null)
            return new CasoCalcolato(null, null, null, [.. diario], esito.Riuscita
                ? "VSPAERO non ha restituito CL e carico: vedi Log."
                : esito.Problema);

        /* Coefficienti globali dal .polar che VSPAERO scrive accanto al modello. */
        CoefficientiVspAero? coefficienti = esito.FileLetto is null ? null : LettorePolareVspAero.Leggi(esito.FileLetto);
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
    /// in metri, ingrandimento delle differenze di velocita (0 = scala della virata), trasformazione metri -> documento. Output: uscite 15-18 e 28, righe di sintesi e in virata le etichette
    /// con la velocita in m/s della prima e dell'ultima striscia dell'ala.
    /// Le velocita locali si calcolano sempre (in volo rettilineo sono tutte uguali a V); i coefficienti in
    /// virata solo con la virata e le derivate di VSPAERO.
    /// </remarks>
    private string ScriviVirata(IDataAccess accesso, IDiagnostica diagnostica, DerivateStabilitaVspAero? derivate, CondizioneVolo condizione, Aeronautica.Geometria.Vettore3D adimensionali,
        RisultatoCaricoApertura risultato, IReadOnlyList<SezioneAla> sezioni, CaratteristicheAla caratteristiche,
        double scala, double ingrandimentoVelocita, bool simmetrico, Transform daMetri, out EtichettaColorata[] etichetteVelocita)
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
            MetaData[] colori = [.. moduli.Select(modulo => MetaData.Empty.ConColore(GeometriaCaricoApertura.ColoreScala(Frazione(modulo), Tavolozza.Aria)))];
            accesso.SetTwig(16, [.. vettori], colori, null);
            accesso.SetTwig(28, [.. vettori.Select(freccia => GeometriaTerne.Punta(freccia.To, freccia.Direction, Math.Min(0.15 * freccia.Length, 0.10 * UnitaDocumento.UnMetro())))], colori, null);
            etichetteVelocita = [new(Etichetta(moduli[0]), vettori[0].To, Tavolozza.Aria, TipoEtichetta.Velocita), new(Etichetta(moduli[^1]), vettori[^1].To, Tavolozza.Aria, TipoEtichetta.Velocita)];
            string Etichetta(double modulo) => Invariant($"V = {modulo:F1} m/s ({modulo - velocita:+0.00;-0.00;0.00}{(ingrandimento > 1.0 ? Invariant($", x{ingrandimento:0.#}") : string.Empty)})");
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
        double raggio = virata.Raggio(virata.VelocitaOrizzontale(condizione.VelocitaInerziale));
        testo.AppendLine($"  Roll {virata.RollioRadianti * 180.0 / Math.PI:F1} deg, {(raggio > 0.0 ? "right / destra" : "left / sinistra")}   radius / raggio {Math.Abs(raggio):F0} m   360 deg in {virata.Periodo:F1} s   n {virata.FattoreCarico(condizione.VelocitaInerziale):F3}");
        Aeronautica.Geometria.Vettore3D omega = virata.VelocitaAngolareCorpo * (180.0 / Math.PI);
        testo.AppendLine($"  omega {omega.Modulo:F2} deg/s, body axes / assi corpo: p {omega.X:F2} roll / rollio   q {omega.Y:F2} pitch / beccheggio   r {omega.Z:F2} yaw / imbardata");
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
        testo.AppendLine();
        testo.Append((simmetrico ? "  Lift, drag and pitch do not depend on p and r (symmetry); the drag of q is the induced drag of its lift. VSPAERO may give a Cm_q up to 20% low: about 0.15 deg of elevator / "
            + "portanza, resistenza e beccheggio non dipendono da p e r (simmetria); la resistenza di q e quella indotta dalla sua portanza. Il Cm_q di VSPAERO puo essere basso fino al 20%: circa 0.15 gradi di equilibratore"
            : "  The aircraft is not symmetric: the derivatives are those of VSPAERO, not cleaned of its noise / il velivolo non e simmetrico: le derivate sono quelle di VSPAERO, con il loro rumore"));

        #endregion

        return testo.ToString();
    }

    #endregion

    #region Testo di sintesi del calcolo

    /// <summary>
    /// Righe di sintesi delle derivate di stabilita longitudinali (ingresso Stability).
    /// </summary>
    /// <remarks>
    /// Input: diagnostica, derivate, condizione di volo (polo = Xcg), corda di riferimento cref [m].
    /// Output: testo con CL_alpha, Cm_alpha, Cm_q, punto neutro X_np [m, terna OpenVSP] e margine
    /// statico SM [frazione di cref] come li scrive VSPAERO nel .stab; avviso se mancano.
    /// </remarks>
    private string SintesiStabilita(IDiagnostica diagnostica, DerivateStabilitaVspAero? derivate, CondizioneVolo condizione, double cordaRiferimento)
    {
        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.AppendLine();
        testo.AppendLine("STABILITY / STABILITA (VSPAERO, two angles of attack one degree apart, about the moment ref.; with the fuselage, if connected / due incidenze distanti un grado, attorno al polo; con la fusoliera, se collegata)");
        if (derivate is null)
        {
            diagnostica.Avviso("Stability", "VSPAERO non ha restituito le derivate di stabilita: vedi il diario (righe AIRCODE;STAB).");
            testo.Append("  Stability derivatives not read / derivate non lette: see Log");
            return testo.ToString();
        }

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
        testo.AppendLine("WEIGHT BALANCE / RISULTANTE E PESO (no engine, no fuselage drag / senza motore ne resistenza della fusoliera)");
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

        /* Nel primo istante di una raffica l'assetto di planata a questa incidenza non interessa: il velivolo non ci resta. */
        if (condizione.PrimaDellaRaffica is not null)
            return testo.ToString();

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
    /// In virata, quando le derivate ci sono, i momenti comprendono p, q, r e si dice quanto viene dalla rotazione. Il momento
    /// d'inerzia non e qui: sta nel momento residuo (<see cref="TestoEquilibrio"/>).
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
            testo.Append("  The controls hold the turn when the residual moment, with inertia, is zero: see Equilibrium. / I comandi tengono la virata quando e nullo il momento residuo, inerzia compresa: vedi Equilibrium.");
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
        System.Text.StringBuilder testo = new();
        testo.AppendLine();
        testo.Append("  by surface / per superficie:  roll / rollio   pitch / becch.   yaw / imbard.");
        foreach ((string nome, Vector3d momento) in contributi)
        {
            Aeronautica.Geometria.Vettore3D inRhino = momento.AlDominio();
            testo.AppendLine();
            testo.Append($"    {nome,-22}      {inRhino.Scalare(ternaCorpo.AsseX),9:F1}      {inRhino.Scalare(ternaCorpo.AsseY),9:F1}      {inRhino.Scalare(ternaCorpo.AsseZ),9:F1} N m");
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
            : $"VSPAERO (VLM, all surfaces together / superfici insieme: {string.Join(" + ", dati.Superfici)}; the fuselage enters only the moments, if connected / la fusoliera entra solo nei momenti, se collegata)");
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
            testo.AppendLine($"  Cm  {coefficienti.Cm,9:F4}    (surfaces only / sole superfici; about {NomePolo(dati.Condizione)}, cref {dati.Carico.CordaRiferimento:F4} m)");
        }
        else
        {
            testo.AppendLine($"  CL  {dati.Carico.CL,9:F4}    (polar file not read / polare non letta)");
        }

        testo.AppendLine("  Centre of pressure / centro di pressione (x aft / verso coda, y right / a destra; without p, q, r / senza p, q, r):");
        foreach (CentroCalcolato centro in dati.CentriPressione)
        {
            string nome = centro.Nome switch { "CP right" => "right half wing / semiala destra", "CP left" => "left half wing / semiala sinistra", _ => "all surfaces / tutte le superfici" };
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
