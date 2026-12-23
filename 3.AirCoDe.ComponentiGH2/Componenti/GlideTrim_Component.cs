using System.Globalization;
using System.Text;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Planata equilibrata (Glide Trim): per ogni velocita trova alfa_B, delta_e e gamma che mettono
/// l'aliante in equilibrio in aria calma, con efficienza, discesa e punto neutro.
/// </summary>
/// <remarks>
/// Input: tabella aerodinamica del velivolo (<see cref="TabellaAerodinamica"/>, per esempio da
/// VSPAERO Polar: CL, CD, Cm al baricentro su una griglia alfa_B x delta_e), massa [kg], lista di
/// velocita vere [m/s], quota [m] (ISA) oppure densita [kg/m3], Delta CD0 aggiuntivo, CLmax,
/// ascissa del baricentro x_G [m, terna OpenVSP] facoltativa.
/// Output per ogni velocita: alfa_B, delta_e, gamma (positivo in discesa), theta = alfa_B - gamma
/// [gradi], Vz [m/s], E, CL, CD, ammissibilita, residui; poi efficienza massima e discesa minima
/// con le loro velocita, sintesi, e in coda punto neutro x_PN [m] e margine statico SM (frazione di cref).
///
/// Equazioni (appunti R19, sezione 6.3, solve_trim), q = rho V^2 / 2, W = m g:
///   q S CL = W cos(gamma),   q S CD = W sin(gamma),   Cm = 0 (momenti al baricentro)
/// risolte da <see cref="SolutorePlanata"/>; punto neutro e margine come appunti 9.2-9.3
/// (<see cref="PuntoNeutro"/>): SM = -(dCm/dalfa)/(dCL/dalfa) al delta_e di trim, x_PN = x_G + SM cref.
/// Limiti di ammissibilita: CLmax dato, alfa_B e delta_e entro il campo della tabella, gamma in
/// [0, 90) gradi, residui adimensionali &lt; 1e-6. Gravita g0 = 9.80665 m/s2.
/// Qui c'e solo il cablaggio: il calcolo e in 1.AirCoDe.Aeronautica (<see cref="PlanataEquilibrata"/>).
/// </remarks>
[IoId("7b10d62d-2bef-49ee-aa75-cc58792b7009")]
public sealed class GlideTrim_Component : ComponenteAirCoDe
{
    #region Indici di ingressi e uscite

    private const int IngressoTabella = 0;
    private const int IngressoMassa = 1;
    private const int IngressoVelocita = 2;
    private const int IngressoQuota = 3;
    private const int IngressoRho = 4;
    private const int IngressoDeltaCD0 = 5;
    private const int IngressoCLmax = 6;
    private const int IngressoBaricentro = 7;

    private const int UscitaPlanata = 0;
    private const int UscitaAlfa = 1;
    private const int UscitaDeflessione = 2;
    private const int UscitaGamma = 3;
    private const int UscitaTheta = 4;
    private const int UscitaDiscesa = 5;
    private const int UscitaEfficienza = 6;
    private const int UscitaCL = 7;
    private const int UscitaCD = 8;
    private const int UscitaAmmissibile = 9;
    private const int UscitaResidui = 10;
    private const int UscitaEfficienzaMassima = 11;
    private const int UscitaVelocitaEfficienzaMassima = 12;
    private const int UscitaDiscesaMinima = 13;
    private const int UscitaVelocitaDiscesaMinima = 14;
    private const int UscitaSintesi = 15;
    private const int UscitaPuntoNeutro = 16;
    private const int UscitaMargineStatico = 17;

    #endregion

    #region Nome e icona del componente

    public GlideTrim_Component()
        : base(
            "Glide Trim",
            "Trimmed glide in still air for each speed: AoA, elevator and glide angle that balance lift, drag and pitching moment about the CG, with sink rate, L/D, best glide, minimum sink, neutral point and static margin.\n(Planata equilibrata in aria calma a ogni velocita: incidenza, equilibratore e angolo di planata che equilibrano portanza, resistenza e momento attorno al baricentro, con discesa, efficienza, efficienza massima, discesa minima, punto neutro e margine statico.)",
            "Analysis")
    {
    }

    public GlideTrim_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "planata-equilibrata.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Aero Table", "Aero",
            "Aerodynamic table of the whole aircraft: CL, CD (wind axes) and Cm about the CG on an AoA x elevator grid, e.g. from VSPAERO Polar.\n(Tabella aerodinamica del velivolo intero: CL, CD in assi vento e Cm attorno al baricentro su una griglia incidenza x equilibratore, per esempio da VSPAERO Polar.)");
        /* 1 */ inputs.AddNumber("Mass", "m",
            "Aircraft mass in kg.\n(Massa del velivolo in kg.)");
        /* 2 */ inputs.AddNumber("Speeds", "V",
            "True airspeeds in m/s (km/h / 3.6), one trimmed glide each.\n(Velocita vere in m/s, km/h diviso 3.6: una planata equilibrata per ciascuna.)",
            Access.Twig);
        /* 3 */ inputs.AddNumber("Altitude", "h",
            "Altitude in m for the ISA density. Optional: without it and without Rho, sea level.\n(Quota in m per la densita ISA. Facoltativa: senza quota e senza Rho, livello del mare.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Rho", "Rho",
            "Air density in kg/m3. Optional: if given, it wins over Altitude.\n(Densita dell'aria in kg/m3. Facoltativa: se c'e, vale lei e non la quota.)",
            Access.Item, Requirement.MayBeMissing);
        /* 5 */ inputs.AddNumber("Delta CD0", "dCD0",
            "Declared extra drag coefficient the table does not see (e.g. fuselage for VSPAERO), added to the table's own Delta CD0. It gives no pitching moment.\n(Resistenza aggiuntiva dichiarata che la tabella non vede, per esempio la fusoliera per VSPAERO, sommata al Delta CD0 della tabella. Non da momento.)").Set(0.0);
        /* 6 */ inputs.AddNumber("CL max", "CLmax",
            "Maximum lift coefficient of the aircraft (given: the VLM does not predict stall). Glides above it are not admissible.\n(CL massimo del velivolo, dato assegnato: il VLM non vede lo stallo. Le planate sopra non sono ammissibili.)").Set(1.5);
        /* 7 */ inputs.AddNumber("Centre of Gravity X", "XCG",
            "Longitudinal CG position in m, OpenVSP frame (X towards the tail): the moment reference of the table. Optional: a table from VSPAERO Polar already has it (the Wind Frame origin). It only locates Neutral Point X: to move the CG, move the Wind Frame.\n(Ascissa del baricentro in m, terna OpenVSP, X verso la coda: il polo dei momenti della tabella. Facoltativa: la tabella di VSPAERO Polar la contiene gia, e l'origine del Wind Frame. Serve solo a collocare Neutral Point X: per spostare il baricentro si sposta il Wind Frame.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Glide Trim", "Trim",
            "The trimmed glide, for the Glide Trim input of Diagrams.\n(La planata equilibrata, per l'ingresso Glide Trim di Diagrams.)");
        /* 1 */ outputs.AddNumber("Alpha", "AoA", "Body angle of attack alpha_B in degrees, one per speed.\n(Incidenza del corpo in gradi, una per velocita.)", Access.Twig);
        /* 2 */ outputs.AddNumber("Elevator", "De", "Elevator deflection to trim in degrees (positive trailing edge down).\n(Deflessione dell'equilibratore di trim in gradi, positiva bordo d'uscita in basso.)", Access.Twig);
        /* 3 */ outputs.AddNumber("Gamma", "Gamma", "Glide angle in degrees, POSITIVE DOWNWARDS: tan(gamma) = CD / CL.\n(Angolo di planata in gradi, POSITIVO IN DISCESA.)", Access.Twig);
        /* 4 */ outputs.AddNumber("Theta", "Theta", "Pitch attitude theta = alpha_B - gamma in degrees.\n(Assetto longitudinale theta = alfa_B - gamma in gradi.)", Access.Twig);
        /* 5 */ outputs.AddNumber("Sink Rate", "Vz", "Sink rate Vz = V sin(gamma) in m/s, positive downwards.\n(Velocita di discesa in m/s, positiva verso il basso.)", Access.Twig);
        /* 6 */ outputs.AddNumber("L/D", "E", "Lift-to-drag ratio E = CL / CD.\n(Efficienza E = CL / CD.)", Access.Twig);
        /* 7 */ outputs.AddNumber("CL", "CL", "Trimmed lift coefficient.\n(Coefficiente di portanza in equilibrio.)", Access.Twig);
        /* 8 */ outputs.AddNumber("CD", "CD", "Trimmed drag coefficient, Delta CD0 included.\n(Coefficiente di resistenza in equilibrio, Delta CD0 compreso.)", Access.Twig);
        /* 9 */ outputs.AddBoolean("Admissible", "OK",
            "True if the solver converged inside the limits (CL max, table range, gamma); the reasons are in Summary.\n(Vero se il solutore converge dentro i limiti: CL max, campo della tabella, gamma. I motivi sono in Summary.)", Access.Twig);
        /* 10 */ outputs.AddText("Residuals", "Res",
            "Physical residuals of lift (N), drag (N) and moment about the CG (Nm).\n(Residui fisici di portanza in N, resistenza in N e momento al baricentro in Nm.)", Access.Twig);
        /* 11 */ outputs.AddNumber("Best L/D", "Emax", "Maximum L/D among admissible glides, refined between the slowest and fastest speed.\n(Efficienza massima fra le planate ammissibili, affinata fra la velocita minima e la massima.)");
        /* 12 */ outputs.AddNumber("Best Glide Speed", "VEmax", "Speed of maximum L/D in m/s.\n(Velocita di efficienza massima in m/s.)");
        /* 13 */ outputs.AddNumber("Min Sink", "Vzmin", "Minimum sink rate in m/s, refined like Best L/D.\n(Velocita di discesa minima in m/s, affinata come Best L/D.)");
        /* 14 */ outputs.AddNumber("Min Sink Speed", "VVzmin", "Speed of minimum sink in m/s.\n(Velocita di volo della discesa minima in m/s.)");
        /* 15 */ outputs.AddText("Summary", "Sum", "Data used, one line per speed with the reasons of non admissible glides, notable points.\n(Dati usati, una riga per velocita con i motivi delle planate non ammissibili, punti notevoli.)", Access.Twig);
        /* 16 */ outputs.AddNumber("Neutral Point X", "XNP",
            "Stick-fixed neutral point x_NP = x_CG + SM cref in m, OpenVSP frame, at the trim elevator of each speed. Needs the CG, from the table or from Centre of Gravity X.\n(Punto neutro a comandi bloccati in m, terna OpenVSP, al delta_e di trim di ogni velocita. Serve il baricentro, dalla tabella o da Centre of Gravity X.)", Access.Twig);
        /* 17 */ outputs.AddNumber("Static Margin", "SM",
            "Static margin SM = -(dCm/dalpha) / (dCL/dalpha) as a fraction of cref, at the trim elevator of each speed; positive = stable.\n(Margine statico in frazione di cref al delta_e di trim di ogni velocita; positivo = stabile.)", Access.Twig);
    }

    #endregion

    #region Calcolo della planata equilibrata a ogni velocita

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura di tabella, massa, velocita, limiti e densita

        if (!accesso.GetItem(IngressoTabella, out object dato)) return;
        if (dato is not TabellaAerodinamica tabellaData)
        {
            diagnostica.Errore("Aero Table", "Collega una tabella aerodinamica (CL, CD, Cm su alfa x delta_e), per esempio l'uscita di VSPAERO Polar.");
            return;
        }
        if (!accesso.GetItem(IngressoMassa, out double massa)) return;
        if (!accesso.GetItemArray(IngressoVelocita, out double[] velocita) || velocita.Length == 0) return;
        accesso.GetItem(IngressoDeltaCD0, out double deltaCD0);
        accesso.GetItem(IngressoCLmax, out double clMassimo);
        double? baricentroX = tabellaData.AscissaPolo;
        if (accesso.GetItem(IngressoBaricentro, out double valoreBaricentro))
        {
            /* I Cm della tabella valgono attorno al suo polo: un altro baricentro darebbe un punto neutro sbagliato. */
            if (baricentroX is double polo && Math.Abs(polo - valoreBaricentro) > 1e-3)
                diagnostica.Avviso("Centre of Gravity X", string.Format(CultureInfo.InvariantCulture,
                    "I momenti della tabella sono riferiti a X = {0:0.###} m, non a {1:0.###} m: uso {0:0.###}. Per spostare il baricentro sposta l'origine del Wind Frame e ricalcola la polare.", polo, valoreBaricentro));
            else
                baricentroX = valoreBaricentro;
        }

        TabellaAerodinamica tabella = deltaCD0 != 0.0 ? tabellaData.ConDeltaCD0(tabellaData.DeltaCD0 + deltaCD0) : tabellaData;
        IReadOnlyList<string> problemiTabella = tabella.Valida();
        if (problemiTabella.Count > 0)
        {
            diagnostica.Errore("Aero Table", string.Join(" ", problemiTabella));
            return;
        }

        /* Densita: Rho se data, altrimenti ISA alla quota (livello del mare se manca anche la quota). */
        bool conQuota = accesso.GetItem(IngressoQuota, out double quota);
        double densita;
        string aria;
        if (accesso.GetItem(IngressoRho, out double rho))
        {
            densita = rho;
            aria = string.Format(CultureInfo.InvariantCulture, "rho {0:0.#####} kg/m3 (given)", rho);
            if (conQuota) diagnostica.Avviso("Rho / Altitude", "Ci sono sia Rho sia la quota: vale Rho, la quota e ignorata.");
        }
        else
        {
            StatoAtmosfera stato;
            try
            {
                stato = AtmosferaIsa.Da(conQuota ? quota : 0.0);
            }
            catch (ArgumentOutOfRangeException errore)
            {
                diagnostica.Errore("Altitude", errore.Message);
                return;
            }
            foreach (string problema in stato.Valida()) diagnostica.Avviso("Altitude", problema);
            densita = stato.Densita;
            aria = string.Format(CultureInfo.InvariantCulture, "ISA h {0:0} m: rho {1:0.#####} kg/m3", stato.Quota, stato.Densita);
        }

        #endregion

        #region Planate in equilibrio e controllo dei risultati

        /* Limiti: CLmax dato; alfa_B e delta_e nel campo della tabella (fuori i dati sono estrapolati). */
        LimitiPlanata limiti = new(clMassimo, tabella.AlfaGradi[0], tabella.AlfaGradi[^1], tabella.DeflessioniGradi[0], tabella.DeflessioniGradi[^1]);
        PlanataEquilibrata planata;
        try
        {
            SolutorePlanata solutore = new(tabella, limiti);
            planata = PlanataEquilibrata.Calcola(solutore, massa, velocita, densita, baricentroX);
        }
        catch (ArgumentException errore)
        {
            diagnostica.Errore("Glide Trim", errore.Message);
            return;
        }

        IReadOnlyList<PuntoPlanata> punti = planata.Curva.Punti;
        if (planata.Curva.Ammissibili.Count == 0)
            diagnostica.Avviso("Glide Trim", "Nessuna planata ammissibile: guarda i motivi in Summary (velocita, CL max, campo della tabella).");
        /* Solo sulle planate ammissibili: le altre stanno fuori dai dati per definizione, e lo dice gia Summary. */
        PuntoNeutro[] problematici = [.. planata.PuntiNeutri.Where((neutro, i) => punti[i].Ammissibile && neutro is not null && neutro.Valida().Count > 0).Select(neutro => neutro!)];
        if (problematici.Length > 0)
            diagnostica.Avviso("Neutral Point", $"{problematici.Length} planate ammissibili: " + string.Join(" ", problematici[0].Valida()));
        if (planata.PuntiNeutri.Where((neutro, i) => punti[i].Ammissibile).Any(neutro => neutro?.MargineStatico <= 0.0))
            diagnostica.Avviso("Static Margin", "Margine statico nullo o negativo: il velivolo e staticamente instabile con questo baricentro.");

        #endregion

        #region Scrittura delle uscite

        accesso.SetItem(UscitaPlanata, planata);
        accesso.SetTwig(UscitaAlfa, [.. punti.Select(punto => punto.AlfaGradi)], null, null);
        accesso.SetTwig(UscitaDeflessione, [.. punti.Select(punto => punto.DeflessioneGradi)], null, null);
        accesso.SetTwig(UscitaGamma, [.. punti.Select(punto => punto.GammaGradi)], null, null);
        accesso.SetTwig(UscitaTheta, [.. punti.Select(punto => punto.ThetaGradi)], null, null);
        accesso.SetTwig(UscitaDiscesa, [.. punti.Select(punto => punto.VelocitaDiscesa)], null, null);
        accesso.SetTwig(UscitaEfficienza, [.. punti.Select(punto => punto.Efficienza)], null, null);
        accesso.SetTwig(UscitaCL, [.. punti.Select(punto => punto.CL)], null, null);
        accesso.SetTwig(UscitaCD, [.. punti.Select(punto => punto.CD)], null, null);
        accesso.SetTwig(UscitaAmmissibile, [.. punti.Select(punto => punto.Ammissibile)], null, null);
        accesso.SetTwig(UscitaResidui, [.. punti.Select(punto => string.Format(CultureInfo.InvariantCulture,
            "L {0:0.0e+0} N, D {1:0.0e+0} N, M_G {2:0.0e+0} Nm", punto.ResiduoPortanza, punto.ResiduoResistenza, punto.ResiduoMomento))], null, null);

        if (planata.EfficienzaMassima is PuntoPlanata massimaEfficienza)
        {
            accesso.SetItem(UscitaEfficienzaMassima, massimaEfficienza.Efficienza);
            accesso.SetItem(UscitaVelocitaEfficienzaMassima, massimaEfficienza.VelocitaVera);
        }
        if (planata.DiscesaMinima is PuntoPlanata minimaDiscesa)
        {
            accesso.SetItem(UscitaDiscesaMinima, minimaDiscesa.VelocitaDiscesa);
            accesso.SetItem(UscitaVelocitaDiscesaMinima, minimaDiscesa.VelocitaVera);
        }

        accesso.SetTwig(UscitaSintesi, [.. Sintesi(planata, tabella, aria)], null, null);

        if (baricentroX is not null)
            accesso.SetTwig(UscitaPuntoNeutro, [.. planata.PuntiNeutri.Select(neutro => neutro?.PosizioneX ?? double.NaN)], null, null);
        accesso.SetTwig(UscitaMargineStatico, [.. planata.PuntiNeutri.Select(neutro => neutro?.MargineStatico ?? double.NaN)], null, null);

        #endregion
    }

    #endregion

    #region Testo della sintesi

    /// <summary>Righe di sintesi: dati usati, una riga per velocita, punti notevoli, polare equilibrata.</summary>
    private static IEnumerable<string> Sintesi(PlanataEquilibrata planata, TabellaAerodinamica tabella, string aria)
    {
        CultureInfo cultura = CultureInfo.InvariantCulture;
        yield return string.Format(cultura, "GLIDE TRIM / PLANATA EQUILIBRATA: m {0:0.#} kg, W/S {1:0.#} N/m2, {2}, g {3:0.#####} m/s2",
            planata.Massa, planata.CaricoAlare, aria, planata.Gravita);
        yield return "  " + tabella;
        yield return string.Format(cultura, "  Limits / limiti: CL max {0:0.###}, AoA [{1:0.##}, {2:0.##}] deg, elevator [{3:0.##}, {4:0.##}] deg (table range)",
            planata.Limiti.CLmax, planata.Limiti.AlfaMinimaGradi, planata.Limiti.AlfaMassimaGradi, planata.Limiti.DeflessioneMinimaGradi, planata.Limiti.DeflessioneMassimaGradi);
        yield return "  V [km/h]  OK   AoA[deg]  De[deg]  gamma[deg]  theta[deg]  Vz[m/s]   E       CL      SM[%cref]";

        IReadOnlyList<PuntoPlanata> punti = planata.Curva.Punti;
        for (int i = 0; i < punti.Count; i++)
        {
            PuntoPlanata punto = punti[i];
            double margine = planata.PuntiNeutri[i]?.MargineStatico ?? double.NaN;
            string riga = string.Format(cultura, "  {0,7:0.0}  {1,3}  {2,8:0.000}  {3,7:0.000}  {4,9:0.0000}  {5,9:0.000}  {6,7:0.0000}  {7,6:0.00}  {8,6:0.0000}  {9,7:0.00}",
                punto.VelocitaVera * 3.6, punto.Ammissibile ? "yes" : "NO", punto.AlfaGradi, punto.DeflessioneGradi, punto.GammaGradi, punto.ThetaGradi,
                punto.VelocitaDiscesa, punto.Efficienza, punto.CL, margine * 100.0);
            yield return punto.Motivi.Count > 0 ? riga + "  - " + string.Join(" ", punto.Motivi) : riga;
        }

        if (planata.EfficienzaMassima is PuntoPlanata massimaEfficienza)
            yield return string.Format(cultura, "  Best L/D / efficienza massima: E {0:0.00} at {1:0.0} km/h ({2:0.00} m/s), AoA {3:0.00} deg, elevator {4:0.00} deg",
                massimaEfficienza.Efficienza, massimaEfficienza.VelocitaVera * 3.6, massimaEfficienza.VelocitaVera, massimaEfficienza.AlfaGradi, massimaEfficienza.DeflessioneGradi);
        if (planata.DiscesaMinima is PuntoPlanata minimaDiscesa)
            yield return string.Format(cultura, "  Min sink / discesa minima: Vz {0:0.000} m/s at {1:0.0} km/h ({2:0.00} m/s), AoA {3:0.00} deg, elevator {4:0.00} deg",
                minimaDiscesa.VelocitaDiscesa, minimaDiscesa.VelocitaVera * 3.6, minimaDiscesa.VelocitaVera, minimaDiscesa.AlfaGradi, minimaDiscesa.DeflessioneGradi);

        PuntoNeutro[] neutri = [.. planata.PuntiNeutri.OfType<PuntoNeutro>()];
        if (neutri.Length > 0)
        {
            StringBuilder riga = new();
            riga.Append(string.Format(cultura, "  Static margin / margine statico (SM = -Cm_alpha / CL_alpha, cref {0:0.####} m): {1:0.00} - {2:0.00}% cref",
                planata.CordaRiferimento, neutri.Min(neutro => neutro.MargineStatico) * 100.0, neutri.Max(neutro => neutro.MargineStatico) * 100.0));
            if (planata.BaricentroX is double ascissaBaricentro)
                riga.Append(string.Format(cultura, "; x_CG {0:0.####} m -> x_NP {1:0.####} - {2:0.####} m (OpenVSP frame)",
                    ascissaBaricentro, neutri.Min(neutro => neutro.PosizioneX ?? double.NaN), neutri.Max(neutro => neutro.PosizioneX ?? double.NaN)));
            yield return riga.ToString();
        }

        if (planata.Polare is PolareEquilibrata polare)
            yield return "  " + polare;
    }

    #endregion
}
