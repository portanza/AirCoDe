using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Equilibrio;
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
/// Input: polare (CDmin, CL di CDmin, AR, e, CLmax, CLmin), massa e superficie, densita,
/// punto di lavoro (CL e, facoltativa, V), limiti di carico, VNE, interruttori dei diagrammi,
/// in coda la planata equilibrata facoltativa (uscita di Glide Trim).
/// Output: numeri principali (Emax, discesa minima, velocita notevoli, n) e una sintesi.
/// Con Glide Trim collegato (diagrammi equilibrati): la polare e quella equilibrata, interpolata sui
/// punti in trim (<see cref="PolareEquilibrata"/>: CD = c0 + c1 CL + c2 CL^2 -> k = c2,
/// CLmd = -c1 / (2 c2), CDmin = c0 - c1^2 / (4 c2)), con massa, superficie, densita, gravita e CLmax
/// della planata; CD min, CL at CD min, Oswald, CL max, Mass, Wing Area e Rho sono ignorati (AR serve
/// solo a riportare il fattore di Oswald equivalente). I diagrammi disegnano sopra le curve i punti
/// in trim veri e si aggiunge il diagramma delta_e(V). Senza Glide Trim tutto come prima.
/// Il calcolo sta in 1.Aeronautica (<see cref="PolareParabolica"/>, <see cref="DiagrammiPrestazioni"/>),
/// il disegno in <see cref="FinestraDiagrammi"/>: qui c'e solo il cablaggio.
/// I diagrammi si vedono sul canvas, dentro il componente (ingresso On Canvas), e in una finestra con zoom
/// e valori al passaggio del mouse, che si apre con doppio clic sul componente o con l'ingresso Show.
/// Scelta di Luca (21 dic 2026): un solo componente con un ingresso per diagramma.
/// </remarks>
[IoId("0534558c-5863-48ff-a344-2f197b7c21d3")]
public sealed class Diagrams_Component : ComponenteAirCoDe
{
    /// <summary>Accelerazione di gravita standard g0 [m/s2].</summary>
    private const double GravitaStandard = 9.80665;

    #region Indici degli ingressi

    private const int IngressoCDmin = 0;
    private const int IngressoCLmd = 1;
    private const int IngressoAllungamento = 2;
    private const int IngressoOswald = 3;
    private const int IngressoCLmax = 4;
    private const int IngressoCLmin = 5;
    private const int IngressoMassa = 6;
    private const int IngressoSuperficie = 7;
    private const int IngressoRho = 8;
    private const int IngressoCL = 9;
    private const int IngressoVelocita = 10;
    private const int IngressoNPositivo = 11;
    private const int IngressoNNegativo = 12;
    private const int IngressoVNE = 13;
    private const int IngressoPolare = 14;
    private const int IngressoOdografa = 15;
    private const int IngressoResistenze = 16;
    private const int IngressoVn = 17;
    private const int IngressoApriFinestra = 18;
    private const int IngressoPlanata = 19;
    private const int IngressoSulCanvas = 20;
    private const int IngressoPortanza = 21;

    #endregion

    #region Costruttori e icona del componente

    public Diagrams_Component()
        : base(
            "Diagrams",
            "Aircraft analysis diagrams on the canvas: polar, hodograph, drag, V-n, elevator to trim. Each input switch turns a diagram on. Double-click for a window with zoom and values.\n(Diagrammi di analisi del velivolo sul canvas: polare, odografa, resistenze, V-n, equilibratore. Ogni interruttore accende un diagramma. Doppio clic per una finestra con zoom e valori.)",
            "Analysis")
    {
    }

    public Diagrams_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    /// <remarks>Provvisoria: icona dedicata da disegnare.</remarks>
    protected override string NomeIcona => "velivolo.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    /// <remarks>
    /// Valori predefiniti: AR, massa e superficie dell'MDM-1 (S 12.34 m2, AR 15.88, 435 kg come
    /// nella polare del manuale di volo). CDmin, e, CLmax sono SEGNAPOSTO da sostituire con dati
    /// veri (VSPAERO o manuale). Limiti di carico: CS-22 categoria Utility (+5.3 / -2.65).
    /// </remarks>
    protected override void AddInputs(InputAdder inputs)
    {
        #region Polare

        /* 0 */ inputs.AddNumber("CD min", "CDmin",
            "Minimum drag coefficient of the aircraft (equals CD0 if the polar is symmetric).\n(Coefficiente di resistenza minimo del velivolo, uguale a CD0 se la polare e simmetrica.)").Set(CDminEsempio);
        /* 1 */ inputs.AddNumber("CL at CD min", "CLmd",
            "Lift coefficient at minimum drag: 0 = symmetric polar CD = CD0 + CL^2/(pi AR e).\n(CL di resistenza minima: 0 = polare simmetrica.)").Set(0.0);
        /* 2 */ inputs.AddNumber("Aspect Ratio", "AR",
            "Wing aspect ratio b^2/S.\n(Allungamento alare b^2/S.)").Set(15.88);
        /* 3 */ inputs.AddNumber("Oswald Factor", "e",
            "Oswald span efficiency factor, between 0 and 1.\n(Fattore di Oswald, fra 0 e 1.)").Set(0.85);
        /* 4 */ inputs.AddNumber("CL max", "CLmax",
            "Maximum lift coefficient (stall), end of the polar.\n(CL massimo, stallo: fine della polare.)").Set(1.3);
        /* 5 */ inputs.AddNumber("CL min", "CLmin",
            "Negative stall lift coefficient (negative number). Optional: without it, no negative branch.\n(CL di stallo negativo, numero negativo. Facoltativo: senza, niente ramo negativo.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        #region Velivolo e aria

        /* 6 */ inputs.AddNumber("Mass", "m",
            "Aircraft mass in kg.\n(Massa del velivolo in kg.)").Set(435.0);
        /* 7 */ inputs.AddNumber("Wing Area", "S",
            "Reference wing area in m2.\n(Superficie alare di riferimento in m2.)").Set(12.34);
        /* 8 */ inputs.AddNumber("Rho", "Rho",
            "Air density in kg/m3; if empty, 1.225 (ISA sea level).\n(Densita dell'aria in kg/m3; se vuoto, 1.225, ISA al livello del mare.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        #region Punto di lavoro e limiti

        /* 9 */ inputs.AddNumber("Operating CL", "CL",
            "Lift coefficient of the operating point: the red dot in every diagram. Text blinks when it reaches a notable point.\n(CL del punto di lavoro: il punto rosso in ogni diagramma. Il testo lampeggia quando arriva su un punto notevole.)").Set(0.6);
        /* 10 */ inputs.AddNumber("Speed", "V",
            "Operating speed in m/s. Optional: without it, gliding flight at Operating CL; with it, load factor n = q CL / (W/S).\n(Velocita del punto di lavoro in m/s. Facoltativa: senza, volo librato al CL dato; con, fattore di carico n = q CL / (W/S).)",
            Access.Item, Requirement.MayBeMissing);
        /* 11 */ inputs.AddNumber("Load Limit +", "n+",
            "Positive limit load factor (CS-22 Utility 5.3).\n(Fattore di carico limite positivo, CS-22 Utility 5.3.)").Set(5.3);
        /* 12 */ inputs.AddNumber("Load Limit -", "n-",
            "Negative limit load factor (CS-22 Utility -2.65).\n(Fattore di carico limite negativo, CS-22 Utility -2.65.)").Set(-2.65);
        /* 13 */ inputs.AddNumber("VNE", "VNE",
            "Never exceed speed in m/s. Optional: without it, the theoretical vertical dive speed of the polar.\n(Velocita da non superare in m/s. Facoltativa: senza, la velocita teorica di picchiata verticale della polare.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        #region Interruttori

        /* 14 */ inputs.AddBoolean("Polar", "Pol",
            "Show the parabolic polar (CL vs CD).\n(Mostra la polare parabolica, CL in funzione di CD.)").Set(true);
        /* 15 */ inputs.AddBoolean("Hodograph", "Hod",
            "Show the gliding hodograph (Vz vs Vx).\n(Mostra l'odografa del volo librato, Vz in funzione di Vx.)").Set(true);
        /* 16 */ inputs.AddBoolean("Drag", "Drag",
            "Show drag vs speed in level flight: total, profile, induced.\n(Mostra le resistenze in volo orizzontale: totale, di profilo, indotta.)").Set(true);
        /* 17 */ inputs.AddBoolean("V-n", "Vn",
            "Show the manoeuvre envelope (V-n) with the load factor of the operating point.\n(Mostra l'inviluppo di manovra V-n con il fattore di carico del punto di lavoro.)").Set(true);
        /* 18 */ inputs.AddBoolean("Show", "Show",
            "Open the diagrams window when switched on (double-click on the component does the same).\n(Apre la finestra dei diagrammi quando si accende; il doppio clic sul componente fa lo stesso.)").Set(false);

        #endregion

        #region Planata equilibrata

        /* 19 */ inputs.AddGeneric("Glide Trim", "Trim",
            "Trimmed glide from Glide Trim. Optional: if connected, the polar is fitted on the trimmed points (CD = c0 + c1 CL + c2 CL^2) with their mass, area, density and CL max, the trimmed points are drawn on the curves and the elevator-to-trim diagram is added.\n(Planata equilibrata da Glide Trim. Facoltativa: se collegata, la polare e interpolata sui punti in trim con massa, superficie, densita e CL max della planata, i punti in trim si disegnano sulle curve e si aggiunge il diagramma dell'equilibratore.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        /* 20 */ inputs.AddBoolean("On Canvas", "Cnv",
            "Draw the diagrams on the canvas, inside this component; off = window only.\n(Disegna i diagrammi sul canvas, dentro questo componente; spento = solo nella finestra.)").Set(true);
        /* 21 */ inputs.AddBoolean("CL - V - AoA", "CLV",
            "Show the lift coefficient needed at each speed, wings level and in 30 and 60 degree turns; with Glide Trim the right axis gives the angle of attack.\n(Mostra il coefficiente di portanza che serve a ogni velocita, ad ali livellate e in virata a 30 e 60 gradi; con Glide Trim l'asse di destra da l'incidenza.)").Set(true);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddNumber("E max", "Emax", "Maximum lift-to-drag ratio.\n(Efficienza massima.)");
        /* 1 */ outputs.AddNumber("V E max", "VEmax", "Gliding speed of maximum L/D in m/s.\n(Velocita di efficienza massima in volo librato, m/s.)");
        /* 2 */ outputs.AddNumber("Min Sink", "Vzmin", "Minimum sink rate in m/s.\n(Velocita di discesa minima in m/s.)");
        /* 3 */ outputs.AddNumber("V Min Sink", "VVzmin", "Speed of minimum sink in m/s.\n(Velocita di discesa minima: velocita di volo in m/s.)");
        /* 4 */ outputs.AddNumber("Stall Speed", "VS1", "Stall speed at n = 1 in m/s.\n(Velocita di stallo a n = 1 in m/s.)");
        /* 5 */ outputs.AddNumber("Load Factor", "n", "Load factor of the operating point.\n(Fattore di carico del punto di lavoro.)");
        /* 6 */ outputs.AddText("Summary", "Sum", "Notable points with their values.\n(Punti notevoli con i loro valori.)", Access.Twig);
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

    /// <summary>CD min scritto nell'ingresso quando nessuno lo ha dato: un esempio, non il velivolo.</summary>
    private const double CDminEsempio = 0.012;

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => (_calcolati, _messaggio) = ([], null);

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
        /* Glide Trim collegato ma vuoto: la polare di questo velivolo non c'e. Quella degli ingressi CD min, e, CL max
           sarebbe un'altra: meglio nessun diagramma che uno sbagliato. */
        bool planataCollegata = Parameters.Input(IngressoPlanata).Inputs.Count > 0;
        if (planataCollegata && !(accesso.GetItem(IngressoPlanata, out object planata) && planata is not null))
        {
            _messaggio = "No polar for this configuration: check Run of VSPAERO Polar, then the messages of Glide Trim.\n(Nessuna polare per questa configurazione: guarda Run di VSPAERO Polar, poi i messaggi di Glide Trim.)";
            diagnostica.Avviso("Glide Trim", "Glide Trim e collegato ma non da risultati, quindi manca la polare di questa configurazione. Controlla che Run di VSPAERO Polar sia acceso e leggi i messaggi di VSPAERO Polar e di Glide Trim.");
            return;
        }

        if (LeggiDati(accesso, diagnostica) is not DatiPrestazioni dati) return;

        /* Senza Glide Trim vale CD min: se e ancora quello di esempio, i diagrammi lo dicono. */
        bool esempio = !planataCollegata && Parameters.Input(IngressoCDmin).Inputs.Count == 0
            && accesso.GetItem(IngressoCDmin, out double cdMin) && cdMin == CDminEsempio;
        if (esempio)
            diagnostica.Avviso("CD min", "CD min 0,012 e un valore di esempio, non del tuo velivolo: collega Glide Trim, oppure scrivi CD min, Oswald Factor e CL max veri.");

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

        accesso.SetItem(0, efficienzaMassima.Efficienza);
        accesso.SetItem(1, efficienzaMassima.Velocita);
        accesso.SetItem(2, discesaMinima.VelocitaDiscesa);
        accesso.SetItem(3, discesaMinima.Velocita);
        accesso.SetItem(4, velocitaStallo);
        accesso.SetItem(5, inviluppoVn.PuntoEsercizio?.Y ?? double.NaN);
        accesso.SetTwig(6, [.. SintesiPlanata(dati), .. Sintesi(polare)], null, null);

        _calcolati = esempio ? [.. diagrammi.Select(diagramma => diagramma with { Avviso = diagramma.Avviso is null ? "EXAMPLE VALUES" : $"EXAMPLE VALUES - {diagramma.Avviso}" })] : diagrammi;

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
    private static DatiPrestazioni? LeggiDati(IDataAccess accesso, IDiagnostica diagnostica)
    {
        accesso.GetItem(IngressoCDmin, out double cdMin);
        accesso.GetItem(IngressoCLmd, out double clMd);
        accesso.GetItem(IngressoAllungamento, out double allungamento);
        accesso.GetItem(IngressoOswald, out double oswald);
        accesso.GetItem(IngressoCLmax, out double clMax);
        double? clMin = accesso.GetItem(IngressoCLmin, out double valoreClMin) ? valoreClMin : null;
        accesso.GetItem(IngressoMassa, out double massa);
        accesso.GetItem(IngressoSuperficie, out double superficie);
        double rho = accesso.GetItem(IngressoRho, out double valoreRho) ? valoreRho : CorrenteAsintotica.RhoLivelloMare;
        accesso.GetItem(IngressoCL, out double clEsercizio);
        double? velocita = accesso.GetItem(IngressoVelocita, out double valoreVelocita) ? valoreVelocita : null;
        accesso.GetItem(IngressoNPositivo, out double nPositivo);
        accesso.GetItem(IngressoNNegativo, out double nNegativo);
        double? vne = accesso.GetItem(IngressoVNE, out double valoreVne) ? valoreVne : null;

        if (massa <= 0 || superficie <= 0)
        {
            diagnostica.Errore("Mass / Wing Area", "Massa e superficie devono essere positive.");
            return null;
        }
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

        /* Planata equilibrata: la polare viene dall'interpolazione dei punti in trim, con i dati della planata. */
        PlanataEquilibrata? planata = null;
        if (accesso.GetItem(IngressoPlanata, out object datoPlanata))
        {
            if (datoPlanata is not PlanataEquilibrata trovata)
            {
                diagnostica.Errore("Glide Trim", "Collega l'uscita Glide Trim del componente Glide Trim.");
                return null;
            }
            planata = trovata;
        }

        try
        {
            if (planata is not null)
            {
                if (planata.Polare is not PolareEquilibrata interpolazione)
                {
                    diagnostica.Errore("Glide Trim", "Servono almeno 3 planate ammissibili con CL diversi per interpolare la polare equilibrata.");
                    return null;
                }
                PolareParabolica equilibrata = interpolazione.Polare(planata.Limiti.CLmax, planata.CaricoAlare, planata.Densita, allungamento > 0 ? allungamento : double.NaN);
                return new DatiPrestazioni(equilibrata, planata.SuperficieRiferimento, clEsercizio, velocita, nPositivo, nNegativo, clMin, vne, planata);
            }

            double caricoAlare = massa * GravitaStandard / superficie;
            PolareParabolica polare = new(cdMin, allungamento, oswald, clMax, clMd, caricoAlare, rho);
            return new DatiPrestazioni(polare, superficie, clEsercizio, velocita, nPositivo, nNegativo, clMin, vne);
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

    /// <summary>
    /// Righe sulla polare equilibrata (vuote senza Glide Trim): interpolazione, ingressi ignorati, confronto
    /// dei punti notevoli della polare con quelli delle planate in trim.
    /// </summary>
    private static IEnumerable<string> SintesiPlanata(DatiPrestazioni dati)
    {
        if (dati.Planata is not PlanataEquilibrata planata || planata.Polare is not PolareEquilibrata interpolazione) yield break;

        CultureInfo formato = CultureInfo.InvariantCulture;
        PolareParabolica polare = dati.Polare;
        yield return string.Format(formato, "TRIMMED POLAR / POLARE EQUILIBRATA from Glide Trim: m {0:0.#} kg, S {1:0.###} m2, rho {2:0.#####} kg/m3, CL max {3:0.###} (CD min, CLmd, e, CL max, Mass, Wing Area, Rho ignored)",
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

    /// <summary>Una riga per punto notevole: nome, CL, CD, E, V.</summary>
    private static IEnumerable<string> Sintesi(PolareParabolica polare) =>
        polare.PuntiNotevoli().Append(polare.DiscesaMinima()).Select(punto => string.Format(
            CultureInfo.InvariantCulture,
            "{0}: CL {1:0.000}  CD {2:0.0000}  E {3:0.0}  V {4:0.0} m/s ({5:0} km/h)  Vz {6:0.00} m/s",
            punto.Nome, punto.CL, punto.CD, punto.Efficienza, punto.Velocita, punto.Velocita * 3.6, punto.VelocitaDiscesa));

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
