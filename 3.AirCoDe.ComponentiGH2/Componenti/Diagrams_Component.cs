using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Infrastruttura;
using AirCoDe.Interfaccia;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Diagrammi di analisi del velivolo sul canvas e in una finestra: polare parabolica, odografa,
/// CL in funzione di velocita e incidenza, resistenze, diagramma V-n. Ogni diagramma si accende con il suo ingresso.
/// </summary>
/// <remarks>
/// Input: planata equilibrata (uscita di Glide Trim), condizione di volo (velocita), CL del punto di lavoro, CL minimo, limiti di
/// carico, VNE, interruttori dei diagrammi.
/// Output: numeri principali (Emax, discesa minima, velocita notevoli, n) e una sintesi.
/// La polare e quella equilibrata, interpolata sui
/// punti in trim (<see cref="PolareEquilibrata"/>: CD = c0 + c1 CL + c2 CL^2 -> k = c2,
/// CLmd = -c1 / (2 c2), CDmin = c0 - c1^2 / (4 c2)), con massa, superficie, densita, gravita e CLmax
/// della planata: niente di tutto questo si scrive una seconda volta qui. I diagrammi disegnano sopra le curve i punti
/// in trim veri e si aggiunge il diagramma delta_e(V).
/// Il calcolo sta in 1.Aeronautica (<see cref="PolareParabolica"/>, <see cref="DiagrammiPrestazioni"/>),
/// il disegno in <see cref="FinestraDiagrammi"/>: qui c'e solo il cablaggio.
/// I diagrammi si vedono sul canvas, dentro il componente (ingresso On Canvas) e in una finestra con zoom
/// e valori al passaggio del mouse, che si apre con doppio clic sul componente o con l'ingresso Show.
/// Scelta di Luca (21 dic 2026): un solo componente con un ingresso per diagramma.
/// </remarks>
[IoId("0534558c-5863-48ff-a344-2f197b7c21d3")]
public sealed class Diagrams_Component : ComponenteAirCoDe
{

    #region Indici degli ingressi

    private const int IngressoCLmin = 0;
    private const int IngressoCL = 1;
    private const int IngressoNPositivo = 2;
    private const int IngressoNNegativo = 3;
    private const int IngressoVNE = 4;
    private const int IngressoPolare = 5;
    private const int IngressoOdografa = 6;
    private const int IngressoResistenze = 7;
    private const int IngressoVn = 8;
    private const int IngressoApriFinestra = 9;
    private const int IngressoPlanata = 10;
    private const int IngressoSulCanvas = 11;
    private const int IngressoPortanza = 12;
    private const int IngressoCondizione = 13;
    private const int IngressoAria = 14;

    #endregion

    #region Costruttori e icona del componente

    public Diagrams_Component()
        : base(
            "Diagrams",
            "Aircraft analysis diagrams on the canvas: polar, hodograph, drag, V-n, elevator to trim. Each input switch turns a diagram on. Double-click for a window with zoom and values. Polar, mass, area and air density come from Glide Trim, the speed from Wind Frame.\n(Diagrammi di analisi del velivolo sul canvas: polare, odografa, resistenze, V-n, equilibratore. Ogni interruttore accende un diagramma. Doppio clic per una finestra con zoom e valori. Polare, massa, superficie e densita vengono da Glide Trim, la velocita dal Wind Frame.)",
            "Analysis")
    {
    }

    public Diagrams_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    /// <remarks>Provvisoria: icona dedicata da disegnare.</remarks>
    protected override string NomeIcona => "velivolo.png";

    /// <inheritdoc />
    internal override bool Analisi => true;

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.CasiDiCarico, 7)];

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(IngressoPlanata, Voci.PlanataEquilibrata), new(IngressoCondizione, Voci.CondizioneVolo), new(IngressoAria, Voci.MotoAria)];

    /// <inheritdoc />
    internal override IReadOnlyList<string> IngressiTolti => ["CD min", "CL at CD min", "Aspect Ratio", "Oswald Factor", "CL max", "Mass", "Wing Area", "Rho", "Speed"];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        #region Punto di lavoro e limiti

        /* 0 */ inputs.AddNumber("CL min", "CLmin",
            "It is the lift coefficient at which the wing stalls when it pushes downwards, as in inverted flight: a negative number. In the V-n diagram, which shows the speeds and the loads the aircraft can withstand, it draws the curved edge at the bottom left, where Load Limit - is not reached because the wing stalls first. The polar diagram is then drawn down to this value, and in the output Load Cases it sets VG, the speed at which the wing that pushes downwards reaches Load Limit - just as it stalls. It is optional: if it is empty the curved edge is not drawn, and Load Cases uses -0.8, the value that CS-22, the sailplane rules, accepts without better data. A positive value is ignored, with a warning. The glides and the stall speed do not change.\n(Indica il coefficiente di portanza a cui l'ala stalla quando spinge verso il basso, come in volo rovescio: un numero negativo. Nel diagramma V-n, che mostra le velocita e i carichi che il velivolo puo reggere, disegna il bordo curvo in basso a sinistra, dove a Load Limit - non si arriva perche l'ala stalla prima. Il diagramma della polare si disegna allora fino a questo valore e nell'uscita Load Cases ne viene VG, la velocita a cui l'ala che spinge verso il basso arriva a Load Limit - proprio mentre stalla. Facoltativo: se resta vuoto il bordo curvo non si disegna e Load Cases usa -0.8, il valore che la CS-22, la norma degli alianti, accetta senza dati migliori. Un valore positivo viene ignorato, con un avviso. Le planate e la velocita di stallo non cambiano.)",
            Access.Item, Requirement.MayBeMissing);
        /* 1 */ inputs.AddNumber("Operating CL", "CL",
            "Lift coefficient of the operating point, for the whole aircraft, not of the wing alone: output Aircraft CL of VSPAERO Span Load. It is the red dot in every diagram. Text blinks when it reaches a notable point.\n(CL del punto di lavoro, del velivolo intero e non della sola ala: uscita Aircraft CL di VSPAERO Span Load. E il punto rosso in ogni diagramma. Il testo lampeggia quando arriva su un punto notevole.)").Set(0.6);
        /* 2 */ inputs.AddNumber("Load Limit +", "n+",
            "Positive limit load factor: at least 5.3 for a CS-22 Utility sailplane, 7 for an aerobatic one. From 7 up VNE is computed for the aerobatic category.\n(Fattore di carico limite positivo: almeno 5.3 per un aliante CS-22 Utility, 7 per uno acrobatico. Da 7 in su la VNE si calcola per la categoria acrobatica.)").Set(5.3);
        /* 3 */ inputs.AddNumber("Load Limit -", "n-",
            "Negative limit load factor: at least -2.65 for a CS-22 Utility sailplane, -5 for an aerobatic one.\n(Fattore di carico limite negativo: almeno -2.65 per un aliante CS-22 Utility, -5 per uno acrobatico.)").Set(-2.65);
        /* 4 */ inputs.AddNumber("VNE", "VNE",
            "It is the speed that must never be exceeded, in m/s: the value in km/h divided by 3.6. It is the right edge of the V-n diagram, and the highest speed of Load Cases follows from it: VNE divided by 0.9. For an aircraft that already exists, the value of the flight manual is written here; at altitude the diagram shows a higher number, because the manual gives the speed read on the instrument and the diagram gives the true speed. It is optional: if it is empty it is estimated with the formulas of CS-22, the sailplane rules, from the weight per square metre of wing and from the minimum drag, or from the weight per square metre alone if Load Limit + is 7 or more, that is for the aerobatic category. The value used, and where it comes from, are written in Summary.\n(Indica la velocita da non superare mai, in m/s: il valore in km/h diviso 3.6. Segna il bordo destro del diagramma V-n. Da lei viene la velocita piu alta di Load Cases: VNE divisa per 0.9. Per un velivolo che esiste gia si scrive qui il valore del manuale di volo; in quota il diagramma mostra un numero piu grande, perche il manuale riporta la velocita letta sullo strumento e il diagramma quella vera. Facoltativa: se resta vuota si stima con le formule della CS-22, la norma degli alianti, dal peso per metro quadrato di ala e dalla resistenza minima, oppure dal solo peso per metro quadrato se Load Limit + vale 7 o piu, cioe per la categoria acrobatica. Il valore usato e la sua provenienza si leggono in Summary.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        #region Interruttori

        /* 5 */ inputs.AddBoolean("Polar", "Pol",
            "Show the parabolic polar (CL vs CD).\n(Mostra la polare parabolica, CL in funzione di CD.)").Set(true);
        /* 6 */ inputs.AddBoolean("Hodograph", "Hod",
            "Show the gliding hodograph (Vz vs Vx).\n(Mostra l'odografa del volo librato, Vz in funzione di Vx.)").Set(true);
        /* 7 */ inputs.AddBoolean("Drag", "Drag",
            "Show drag vs speed in level flight: total, profile, induced.\n(Mostra le resistenze in volo orizzontale: totale, di profilo, indotta.)").Set(true);
        /* 8 */ inputs.AddBoolean("V-n", "Vn",
            "Show the manoeuvre envelope (V-n) with the load factor of the operating point.\n(Mostra l'inviluppo di manovra V-n con il fattore di carico del punto di lavoro.)").Set(true);
        /* 9 */ inputs.AddBoolean("Show", "Show",
            "Open the diagrams window when switched on (double-click on the component does the same).\n(Apre la finestra dei diagrammi quando si accende; il doppio clic sul componente fa lo stesso.)").Set(false);

        #endregion

        #region Planata equilibrata

        /* 10 */ inputs.AddGeneric("Glide Trim", "Trim",
            "Trimmed glide from Glide Trim. The polar is fitted on the trimmed points (CD = c0 + c1 CL + c2 CL^2) with their mass, area, density and CL max, the trimmed points are drawn on the curves and the elevator-to-trim diagram is added.\n(Planata equilibrata da Glide Trim. La polare e interpolata sui punti in trim con massa, superficie, densita e CL max della planata, i punti in trim si disegnano sulle curve e si aggiunge il diagramma dell'equilibratore.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        /* 11 */ inputs.AddBoolean("On Canvas", "Cnv",
            "Draw the diagrams on the canvas, inside this component; off = window only.\n(Disegna i diagrammi sul canvas, dentro questo componente; spento = solo nella finestra.)").Set(true);
        /* 12 */ inputs.AddBoolean("CL - V - AoA", "CLV",
            "Show the lift coefficient needed at each speed, wings level and in 30 and 60 degree turns; the right axis gives the angle of attack.\n(Mostra il coefficiente di portanza che serve a ogni velocita, ad ali livellate e in virata a 30 e 60 gradi; l'asse di destra da l'incidenza.)").Set(true);
        /* 13 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: the speed of the operating point; in a gust it is the flight speed before it. The load factor is n = q CL / (W/S).\n(Condizione di volo dal Wind Frame: la velocita del punto di lavoro; in una raffica e quella di volo, prima della raffica. Il fattore di carico e n = q CL / (W/S).)",
            Access.Item, Requirement.MayBeMissing);
        /* 14 */ inputs.AddGeneric("Air Motion", "Air",
            "Output Air Motion of Earth Frame, found without a wire. With Gust on, the operating point is the first instant of the gust: connect Aircraft CL of VSPAERO Span Load to Operating CL.\n(Uscita Air Motion di Earth Frame, trovata senza filo. Con Gust acceso il punto di lavoro e il primo istante della raffica: Aircraft CL di VSPAERO Span Load va collegato a Operating CL.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddNumber("E max", "Emax", "Maximum lift-to-drag ratio of the trimmed glides.\n(Efficienza massima delle planate in equilibrio.)");
        /* 1 */ outputs.AddNumber("V E max", "VEmax", "Gliding speed of maximum L/D in m/s.\n(Velocita di efficienza massima in volo librato, m/s.)");
        /* 2 */ outputs.AddNumber("Min Sink", "Vzmin", "Minimum sink rate of the trimmed glides, in m/s.\n(Velocita di discesa minima delle planate in equilibrio, in m/s.)");
        /* 3 */ outputs.AddNumber("V Min Sink", "VVzmin", "Speed of minimum sink in m/s.\n(Velocita di discesa minima: velocita di volo in m/s.)");
        /* 4 */ outputs.AddNumber("Stall Speed", "VS1", "Stall speed at n = 1 in m/s.\n(Velocita di stallo a n = 1 in m/s.)");
        /* 5 */ outputs.AddNumber("Load Factor", "n", "Load factor of the operating point.\n(Fattore di carico del punto di lavoro.)");
        /* 6 */ outputs.AddText("Summary", "Sum", "Notable points with their values.\n(Punti notevoli con i loro valori.)", Access.Twig);
        /* 7 */ outputs.AddGeneric("Load Cases", "Cases", "Speed and load factor of the flight cases of CS 22.333: pull-up at VA and VD, push-over at VG and VD, gusts at VB and VD. VD = VNE / 0.9, beyond the VNE side of the diagram. Wing Loads (in AirCoDe Pro) finds them without a wire and looks for the worst one.\n(Velocita e fattore di carico dei casi di volo della CS 22.333: richiamata a VA e VD, affondata a VG e VD, raffiche a VB e VD. VD = VNE / 0.9, oltre il lato VNE del diagramma. Wing Loads (in AirCoDe Pro) li trova senza filo e cerca il piu gravoso.)");
    }

    #endregion

    #region Diagrammi calcolati e loro consegna a canvas e finestra

    /* Ultimi diagrammi calcolati: servono alla finestra, che si apre fuori dalla soluzione. */
    private volatile IReadOnlyList<Diagramma> _ultimiDiagrammi = [];

    /* Valore precedente di Show: la finestra si apre quando passa da spento ad acceso. */
    private bool _apriFinestraPrecedente;

    /* Diagrammi della soluzione in corso: restano vuoti se gli ingressi non valgono, cosi non si vedono quelli vecchi. */
    private IReadOnlyList<Diagramma> _calcolati = [];
    private bool _sulCanvas;

    /* Perche i diagrammi mancano, scritto al loro posto; null se non c'e niente da dire. */
    private string? _messaggio;

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => (_calcolati, _messaggio) = ([], Spenta ? TestoSpenta : null);

    /// <inheritdoc />
    /// <remarks>Canvas e finestra vivono sul thread dell'interfaccia: AsyncInvoke ci porta le chiamate.</remarks>
    protected override void ChiudiGiro(CancellationToken gettone)
    {
        IReadOnlyList<Diagramma> diagrammi = _calcolati, sulCanvas = _sulCanvas ? diagrammi : [];
        string? messaggio = _messaggio;
        _ultimiDiagrammi = diagrammi;
        Eto.Forms.Application.Instance.AsyncInvoke(() =>
        {
            _finestra?.Mostra(diagrammi, messaggio);
            (Attributes as AttributiDiagrammi)?.Mostra(sulCanvas, messaggio);
        });
    }

    #endregion

    #region Lettura degli ingressi e calcolo dei diagrammi

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        /* Senza la planata la polare di questo velivolo non c'e: nessun diagramma. */
        if (!LeggiOAscolta(accesso, IngressoPlanata, diagnostica, out object datoPlanata))
        {
            _messaggio = "No polar for this configuration: check the messages of VSPAERO Polar, then those of Glide Trim.\n(Nessuna polare per questa configurazione: guarda i messaggi di VSPAERO Polar, poi quelli di Glide Trim.)";
            diagnostica.Avviso("Glide Trim", "Manca la polare di questa configurazione, che viene da Glide Trim. Controlla che Glide Trim e VSPAERO Polar ci siano, poi leggi i loro messaggi.");
            return;
        }
        if (datoPlanata is not PlanataEquilibrata planata)
        {
            diagnostica.Errore("Glide Trim", "Collega l'uscita Glide Trim del componente Glide Trim.");
            return;
        }

        if (LeggiDati(accesso, planata, diagnostica) is not DatiPrestazioni dati) return;


        PolareParabolica polare = dati.Polare;
        PuntoPolare efficienzaMassima = polare.Punto("Emax", polare.CLIndiceMassimo(1.0));
        PuntoPolare discesaMinima = polare.DiscesaMinima();
        double velocitaStallo = Math.Sqrt(2.0 * polare.CaricoAlare / (polare.Densita * polare.CLmax));

        List<Diagramma> diagrammi = [];
        if (Interruttore(accesso, IngressoPolare)) diagrammi.Add(DiagrammiPrestazioni.Polare(dati));
        if (Interruttore(accesso, IngressoOdografa)) diagrammi.Add(DiagrammiPrestazioni.Odografa(dati));
        if (Interruttore(accesso, IngressoPortanza)) diagrammi.Add(DiagrammiPrestazioni.Portanza(dati));
        if (Interruttore(accesso, IngressoResistenze)) diagrammi.Add(DiagrammiPrestazioni.Resistenze(dati));

        /* Il V-n serve anche per l'uscita n: si calcola sempre, si mostra solo se acceso. */
        Diagramma inviluppoVn = DiagrammiPrestazioni.InviluppoVn(dati);
        if (Interruttore(accesso, IngressoVn)) diagrammi.Add(inviluppoVn);

        /* Con la planata equilibrata: diagramma dell'equilibratore di trim. */
        if (DiagrammiPrestazioni.Equilibratore(dati) is Diagramma equilibratore) diagrammi.Add(equilibratore);

        /* Con Glide Trim valgono le planate in equilibrio, come nelle sue uscite; la parabola e solo la curva che le interpola. */
        PuntoPlanata? planataEfficiente = dati.Planata?.EfficienzaMassima, planataLenta = dati.Planata?.DiscesaMinima;
        accesso.SetItem(0, planataEfficiente?.Efficienza ?? efficienzaMassima.Efficienza);
        accesso.SetItem(1, planataEfficiente?.VelocitaVera ?? efficienzaMassima.Velocita);
        accesso.SetItem(2, planataLenta?.VelocitaDiscesa ?? discesaMinima.VelocitaDiscesa);
        accesso.SetItem(3, planataLenta?.VelocitaVera ?? discesaMinima.Velocita);
        accesso.SetItem(4, velocitaStallo);
        accesso.SetItem(5, inviluppoVn.PuntoEsercizio?.Y ?? double.NaN);
        accesso.SetTwig(6, [.. SintesiPlanata(dati), .. Sintesi(dati), SintesiVne(dati), .. SintesiRaffiche(dati)], null, null);

        CasiDiCarico? casi = CasiDiCarico.Da(dati);
        if (casi is not null) accesso.SetItem(7, casi);
        if (casi is { NegativoScarso: true })
            diagnostica.Avviso("Load Limit -", $"Load Limit + e da categoria acrobatica, Load Limit - no: {dati.FattoreCaricoNegativo.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}. La CS 22.337 per quella categoria chiede almeno -5. La struttura in volo rovescio si controlla solo fino a questo valore.");

        _calcolati = diagrammi;

        /* Un componente salvato prima di questo ingresso puo non averlo: allora i diagrammi si vedono. */
        _sulCanvas = !accesso.GetItem(IngressoSulCanvas, out bool acceso) || acceso;

        bool apriFinestra = Interruttore(accesso, IngressoApriFinestra);
        if (apriFinestra && !_apriFinestraPrecedente)
            Eto.Forms.Application.Instance.AsyncInvoke(ApriFinestra);
        _apriFinestraPrecedente = apriFinestra;
    }

    /// <summary>
    /// Legge e controlla gli ingressi; null (con errore sul componente) se non hanno senso fisico.
    /// </summary>
    private DatiPrestazioni? LeggiDati(IDataAccess accesso, PlanataEquilibrata planata, IDiagnostica diagnostica)
    {
        double? clMin = accesso.GetItem(IngressoCLmin, out double valoreClMin) ? valoreClMin : null;
        accesso.GetItem(IngressoCL, out double clEsercizio);
        /* La velocita e quella di tutta la definizione, dal Wind Frame. */
        double? velocita = null, velocitaPrima = null;
        if (LeggiOAscolta(accesso, IngressoCondizione, diagnostica, out object datoCondizione))
        {
            if (datoCondizione is not CondizioneVolo condizione)
            {
                diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame.");
                return null;
            }
            /* Con una raffica il punto di lavoro e il primo istante, come in VSPAERO Span Load. */
            if (ConRaffica(accesso, IngressoAria, diagnostica, condizione) is not { } primoIstante)
                return null;
            velocita = primoIstante.Corrente.Vinf;
            velocitaPrima = primoIstante.PrimaDellaRaffica?.Corrente.Vinf;
        }
        else
            AvvisaSeVuoto(IngressoCondizione, "Flight Condition", "Wind Frame", diagnostica);
        accesso.GetItem(IngressoNPositivo, out double nPositivo);
        accesso.GetItem(IngressoNNegativo, out double nNegativo);
        double? vne = accesso.GetItem(IngressoVNE, out double valoreVne) ? valoreVne : null;

        if (nPositivo <= 1 || nNegativo >= 0)
        {
            diagnostica.Errore("Load limits", "Serve n+ > 1 e n- < 0.");
            return null;
        }
        if (clMin is double clMinLetto && clMinLetto >= 0)
        {
            diagnostica.Avviso("CL min", "CL min deve essere negativo: ignorato.");
            clMin = null;
        }

        try
        {
            /* La polare viene dall'interpolazione dei punti in trim, con i dati della planata. */
            if (planata.Polare is not PolareEquilibrata interpolazione)
            {
                diagnostica.Errore("Glide Trim", "Servono almeno 3 planate ammissibili con CL diversi per interpolare la polare equilibrata.");
                return null;
            }
            PolareParabolica equilibrata = interpolazione.Polare(planata.Limiti.CLmax, planata.CaricoAlare, planata.Densita);
            return new DatiPrestazioni(equilibrata, planata.SuperficieRiferimento, clEsercizio, velocita, nPositivo, nNegativo, clMin, vne, planata) { VelocitaPrimaDellaRaffica = velocitaPrima };
        }
        catch (ArgumentException errore)
        {
            // La polare controlla da se i suoi dati: qui si riporta il motivo sul componente.
            diagnostica.Errore("Polar", errore.Message);
            return null;
        }
    }

    /// <summary>Valore di un interruttore; spento se manca.</summary>
    private static bool Interruttore(IDataAccess accesso, int indice) =>
        accesso.GetItem(indice, out bool acceso) && acceso;

    #endregion

    #region Testi di sintesi per l'uscita Summary

    /// <summary>Fattori di carico delle raffiche di progetto e chi decide la struttura, manovra o raffica; niente senza planata.</summary>
    private static IEnumerable<string> SintesiRaffiche(DatiPrestazioni dati)
    {
        if (dati.VelocitaPrimaDellaRaffica is double prima)
            yield return FormattableString.Invariant($"GUST ON: flight speed {prima:0.0} m/s, the operating points are drawn there; the air arrives at {dati.VelocitaEsercizio:0.0} m/s, and gives CL, D and n of the first instant. Hodograph and Elevator to Trim show the wings-level glide at the flight speed, if there is one / RAFFICA: i punti di lavoro stanno alla velocita di volo; CL, D e n sono quelli del primo istante, con la velocita dell'aria; odografa ed equilibratore mostrano la planata ad ali livellate a quella velocita, se c'e");
        if (dati.Raffiche is not { } raffiche)
            yield break;
        var vertici = raffiche.Vertici;
        double massimo = vertici.Max(vertice => vertice.FattoreCarico), minimo = vertici.Min(vertice => vertice.FattoreCarico);
        yield return FormattableString.Invariant($"Gusts CS 22.333 / raffiche: VB {raffiche.VelocitaManovra:0.0} m/s with +-15 m/s: n {vertici[0].FattoreCarico:0.00} / {vertici[3].FattoreCarico:0.00}; VD {raffiche.VelocitaProgetto:0.0} m/s with +-7.5 m/s: n {vertici[1].FattoreCarico:0.00} / {vertici[2].FattoreCarico:0.00}; k {raffiche.Attenuazione:0.00}");
        bool inSu = massimo > dati.FattoreCaricoPositivo, inGiu = minimo < dati.FattoreCaricoNegativo;
        yield return (inSu, inGiu) switch
        {
            (true, true) => "Largest load factors, both signs, come from the gusts / i fattori di carico piu grandi, nei due versi, vengono dalle raffiche",
            (true, false) => "Largest positive load factor comes from the gust, the negative one from the manoeuvre / il fattore di carico positivo piu grande viene dalla raffica, quello negativo dalla manovra",
            (false, true) => "Largest positive load factor comes from the manoeuvre, the negative one from the gust / il fattore di carico positivo piu grande viene dalla manovra, quello negativo dalla raffica",
            _ => "The manoeuvre limits cover the gusts / i limiti di manovra comprendono le raffiche",
        };
    }

    /// <summary>
    /// Righe sulla polare equilibrata (vuote senza Glide Trim): interpolazione, ingressi ignorati, confronto
    /// dei punti notevoli della polare con quelli delle planate in trim.
    /// </summary>
    private static IEnumerable<string> SintesiPlanata(DatiPrestazioni dati)
    {
        if (dati.Planata is not PlanataEquilibrata planata || planata.Polare is not PolareEquilibrata interpolazione) yield break;

        CultureInfo formato = CultureInfo.InvariantCulture;
        PolareParabolica polare = dati.Polare;
        yield return string.Format(formato, "TRIMMED POLAR / POLARE EQUILIBRATA from Glide Trim: m {0:0.#} kg, S {1:0.###} m2, rho {2:0.#####} kg/m3, CL max {3:0.###}",
            planata.Massa, planata.SuperficieRiferimento, planata.Densita, planata.Limiti.CLmax);
        yield return "  " + interpolazione;
        yield return string.Format(formato, "  Parabolic: CDmin {0:0.000000}, CLmd {1:0.0000}, k {2:0.000000}{3}",
            polare.CDmin, polare.CLResistenzaMinima, polare.K,
            double.IsFinite(polare.FattoreOswald) ? string.Format(formato, ", equivalent e {0:0.###} with AR {1:0.##}", polare.FattoreOswald, polare.Allungamento) : "");
        if (planata.EfficienzaMassima is PuntoPlanata efficienzaMassima)
            yield return string.Format(formato, "  Trimmed best L/D: E {0:0.00} at {1:0.0} km/h", efficienzaMassima.Efficienza, efficienzaMassima.VelocitaVera * 3.6);
        if (planata.DiscesaMinima is PuntoPlanata discesaMinima)
            yield return string.Format(formato, "  Trimmed min sink: Vz {0:0.000} m/s at {1:0.0} km/h", discesaMinima.VelocitaDiscesa, discesaMinima.VelocitaVera * 3.6);
    }

    /// <summary>Velocita da non superare e sua origine.</summary>
    private static string SintesiVne(DatiPrestazioni dati) => string.Format(CultureInfo.InvariantCulture, "VNE: {0:0.0} m/s ({1:0} km/h), {2}",
        dati.VelocitaDaNonSuperare, dati.VelocitaDaNonSuperare * 3.6, dati.OrigineVNE);

    /// <summary>Una riga per punto notevole della parabola: nome, CL, CD, E, V; dice se sta fuori dai CL delle planate calcolate.</summary>
    private static IEnumerable<string> Sintesi(DatiPrestazioni dati)
    {
        if (dati.Planata is not null)
            yield return "FITTED PARABOLA / PARABOLA INTERPOLATA: the outputs give the trimmed values above / le uscite danno i valori delle planate qui sopra";
        foreach (PuntoPolare punto in dati.Polare.PuntiNotevoli().Append(dati.Polare.DiscesaMinima()))
        {
            bool fuori = dati.Planata?.Polare is PolareEquilibrata interpolazione && (punto.CL < interpolazione.CLMinimo - 1e-6 || punto.CL > interpolazione.CLMassimo + 1e-6);
            yield return string.Format(CultureInfo.InvariantCulture, "{0}: CL {1:0.000}  CD {2:0.0000}  E {3:0.0}  V {4:0.0} m/s ({5:0} km/h)  Vz {6:0.00} m/s{7}",
                punto.Nome, punto.CL, punto.CD, punto.Efficienza, punto.Velocita, punto.Velocita * 3.6, punto.VelocitaDiscesa, fuori ? "  (extrapolated / estrapolato)" : "");
        }
    }

    #endregion

    #region Finestra dei diagrammi

    /// <summary>La finestra aperta per questo componente, oppure null.</summary>
    private volatile FinestraDiagrammi? _finestra;

    /// <inheritdoc />
    /// <remarks>Diagrammi dentro il componente; doppio clic = apri la finestra (vedi <see cref="AttributiDiagrammi"/>).</remarks>
    protected override Grasshopper2.Doc.IAttributes CreateAttributes() => new AttributiDiagrammi(this, ApriFinestra);

    /// <summary>
    /// Apre la finestra dei diagrammi, oppure la porta davanti se e gia aperta.
    /// </summary>
    /// <remarks>Figlia dell'editor di Grasshopper e non modale, come la finestra di Airfoil From File.</remarks>
    private void ApriFinestra()
    {
        if (_finestra is FinestraDiagrammi aperta)
        {
            aperta.BringToFront();
            return;
        }

        FinestraDiagrammi finestra = new("AirCoDe Diagrams", () => State.Phase != Grasshopper2.Doc.Phase.Completed) { Owner = Editor.Instance };
        finestra.Closed += (_, _) => _finestra = null;
        _finestra = finestra;
        finestra.Mostra(_ultimiDiagrammi, _messaggio);
        finestra.Show();
    }

    #endregion
}
