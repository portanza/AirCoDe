using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Equilibrio;

namespace AirCoDe.Prove;

/// <summary>
/// P8: punto neutro e margine statico al delta_e di trim, sul modello aero() degli appunti R19.
/// </summary>
/// <remarks>
/// Confronti: (1) con la stessa formula SM = -(dCm/dalfa)/(dCL/dalfa) eseguita in Python su aero() e
/// solve_trim() del notebook (riferimento_punto_neutro.py, 21 dic 2026); (2) con la formula lineare del 9.3,
/// x_PN = (aW S xW + eta aH SH (1 - eps_alfa) xH) / (aW S + eta aH SH (1 - eps_alfa)), calcolata qui a
/// parte con i parametri di aero() (eta = 0.9, eps_alfa = d(2 ai)/d alfa, xW = 0, xH = lh);
/// (3) con il 9.2 del notebook, che divide per la forza verticale in assi corpo: solo stampato.
/// </remarks>
internal static class ProvePuntoNeutro
{
    #region Velivolo di prova e riferimenti calcolati in Python

    private const double Massa = 530.0;

    /* riferimento_punto_neutro.py: V [km/h], alfa e delta_e di solve_trim, SM con dCL/dalfa, SM del 9.2 (forza corpo). */
    private static readonly (double V, double Alfa, double De, double SM, double SM92)[] RiferimentiPython =
    [
        (80, 11.09480461556942, -13.730037312835798, 0.30522688139987214, 0.3181046781045148),
        (105, 5.176952311115812, -6.558589158319774, 0.3063190935011894, 0.3087000565121987),
        (120, 3.256567319138006, -4.236227530248957, 0.3064046946293066, 0.3069626691304848),
        (160, 0.5107655669399983, -0.918910659816433, 0.3062978375125083, 0.30551699924941655),
    ];

    /* 9.3 eseguito in Python con i parametri di aero(): x_PN [m] dall'AC dell'ala e SM. */
    private const double PuntoNeutro93Python = 0.31952966205248734;
    private const double Margine93Python = 0.30578729892502615;

    #endregion

    #region Confronti di punto neutro e margine statico

    /// <summary>Esegue le prove del punto neutro.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("P8 - Punto neutro e margine statico (appunti 9.2-9.3)");
        var modello = new ModelloAppuntiR19();
        double cref = modello.CordaRiferimento;
        double rho = ModelloAppuntiR19.IsaAppunti(0).Rho;
        var limiti = LimitiPlanata.Appunti;
        var diretto = new SolutorePlanata(modello, limiti, ModelloAppuntiR19.GravitaAppunti);
        TabellaAerodinamica tabella = Tabella(modello);
        var tabellato = new SolutorePlanata(tabella, limiti, ModelloAppuntiR19.GravitaAppunti);

        /* 9.3 calcolato a parte, con le pendenze di aero(). */
        double pendenzaAla = ModelloAppuntiR19.PendenzaAla(modello.S, modello.B, modello.A0);
        double pendenzaCoda = ModelloAppuntiR19.PendenzaAla(modello.SH, modello.BH);
        double allungamento = modello.B * modello.B / modello.S;
        double pendenzaDeflusso = 2.0 * pendenzaAla * 180.0 / Math.PI / (Math.PI * allungamento);
        double contributoAla = pendenzaAla * modello.S, contributoCoda = 0.9 * pendenzaCoda * modello.SH * (1.0 - pendenzaDeflusso);
        double ascissaNeutro93 = (contributoAla * 0.0 + contributoCoda * modello.Lh) / (contributoAla + contributoCoda);
        double margine93 = (ascissaNeutro93 - modello.Cg) / cref;
        esito.Verifica("formula 9.3 in C# = 9.3 in Python", Math.Abs(ascissaNeutro93 - PuntoNeutro93Python) < 1e-12 && Math.Abs(margine93 - Margine93Python) < 1e-12,
            $"aW {pendenzaAla:0.000000}/grado, aH {pendenzaCoda:0.000000}/grado, eps_alfa {pendenzaDeflusso:0.00000}; x_PN {ascissaNeutro93:0.000000} m, SM {margine93:0.000000} (Python {Margine93Python:0.000000})");

        foreach (var riferimento in RiferimentiPython)
        {
            double velocita = riferimento.V / 3.6;
            PuntoPlanata trim = diretto.Risolvi(Massa, velocita, rho);
            PuntoNeutro puntoNeutro = PuntoNeutro.AlTrim(modello, trim, modello.Cg);
            double scartoPython = puntoNeutro.MargineStatico - riferimento.SM;
            esito.Verifica($"{riferimento.V} km/h: SM su aero() diretta = Python", trim.Ammissibile && Math.Abs(trim.AlfaGradi - riferimento.Alfa) < 1e-6 && Math.Abs(scartoPython) < 1e-6 && puntoNeutro.Valida().Count == 0,
                $"alfa {trim.AlfaGradi:0.000000}, delta_e {trim.DeflessioneGradi:0.000000}; SM {puntoNeutro.MargineStatico:0.0000000} (Python {riferimento.SM:0.0000000}, scarto {scartoPython:+0.0e+0;-0.0e+0}); "
                + $"x_PN {puntoNeutro.PosizioneX:0.000000} m; CL_alfa {puntoNeutro.PendenzaPortanza:0.000000}/grado, Cm_alfa {puntoNeutro.PendenzaMomento:0.000000}/grado");

            double scarto93 = puntoNeutro.MargineStatico - margine93;
            esito.Verifica($"{riferimento.V} km/h: SM del dominio vs formula lineare 9.3", Math.Abs(scarto93) < 1e-3 && Math.Abs(puntoNeutro.PosizioneX!.Value - ascissaNeutro93) < 1e-3 * cref,
                $"SM {puntoNeutro.MargineStatico:0.00000} vs {margine93:0.00000} (scarto {scarto93:+0.0e+0;-0.0e+0} di cref: rotazioni e resistenze che il 9.3 trascura)");

            PuntoPlanata trimTabella = tabellato.Risolvi(Massa, velocita, rho);
            PuntoNeutro puntoNeutroTabella = PuntoNeutro.AlTrim(tabella, trimTabella, modello.Cg);
            double scartoTabella = puntoNeutroTabella.MargineStatico - riferimento.SM;
            esito.Verifica($"{riferimento.V} km/h: SM dalla tabella (passo 0.25 x 0.5 gradi)", trimTabella.Ammissibile && Math.Abs(scartoTabella) < 1e-3 && puntoNeutroTabella.NelCampo,
                $"SM {puntoNeutroTabella.MargineStatico:0.00000} (scarto {scartoTabella:+0.0e+0;-0.0e+0}); 9.2 del notebook, forza verticale in assi corpo: SM {riferimento.SM92:0.00000} (differenza {riferimento.SM92 - riferimento.SM:+0.0000;-0.0000})");
        }

        /*
         * Il punto neutro non dipende dal baricentro: spostandolo di 0.1 m, SM cala di 0.1 / cref e x_PN resta.
         * Esatto solo nel modello lineare: in aero() i bracci moltiplicano le forze in assi corpo, quindi lo
         * spostamento di SM e 0.1 CZ_alfa / (CL_alfa cref) e x_PN si muove di 0.1 (1 - CZ_alfa / CL_alfa),
         * circa 1e-4 m a 3 gradi: tolleranze 0.2% e 3e-4 m.
         */
        var arretrato = modello with { Cg = modello.Cg + 0.1 };
        PuntoNeutro prima = PuntoNeutro.Calcola(modello, 3.0, -4.0, modello.Cg);
        PuntoNeutro dopo = PuntoNeutro.Calcola(arretrato, 3.0, -4.0, arretrato.Cg);
        double differenzaSM = prima.MargineStatico - dopo.MargineStatico;
        esito.Verifica("baricentro arretrato di 0.1 m: SM - 0.1/cref, x_PN fermo",
            Math.Abs(differenzaSM - 0.1 / cref) < 2e-3 * 0.1 / cref && Math.Abs(prima.PosizioneX!.Value - dopo.PosizioneX!.Value) < 3e-4,
            $"SM {prima.MargineStatico:0.00000} -> {dopo.MargineStatico:0.00000} (attesa differenza {0.1 / cref:0.00000}, trovata {differenzaSM:0.00000}); x_PN {prima.PosizioneX:0.000000} -> {dopo.PosizioneX:0.000000} m");

        /* Senza baricentro c'e il margine, non la posizione; fuori tabella lo dice Valida. */
        PuntoNeutro senza = PuntoNeutro.Calcola(tabella, 3.0, -4.0);
        PuntoNeutro fuori = PuntoNeutro.Calcola(tabella, 24.0, -4.0);
        esito.Verifica("senza x_G niente x_PN; fuori tabella segnalato", senza.PosizioneX is null && double.IsFinite(senza.MargineStatico) && !fuori.NelCampo && fuori.Valida().Count == 1,
            fuori.Valida().FirstOrDefault() ?? "(nessun problema)");
    }

    #endregion

    #region Tabella campionata dal modello degli appunti

    /// <summary>aero() campionata sulla griglia delle prove della planata: alfa -12..24 passo 0.25, delta_e -30..30 passo 0.5.</summary>
    internal static TabellaAerodinamica Tabella(ModelloAppuntiR19 modello)
    {
        double[] alfe = [.. Enumerable.Range(0, 145).Select(i => -12.0 + 0.25 * i)];
        double[] deflessioni = [.. Enumerable.Range(0, 121).Select(i => -30.0 + 0.5 * i)];
        return TabellaAerodinamica.DaRighe(
            from a in alfe from d in deflessioni let c = modello.Coefficienti(a, d) select new RigaAerodinamica(a, d, c.CL, c.CD, c.Cm),
            modello.SuperficieRiferimento, modello.CordaRiferimento, 0.0, "aero() appunti R19");
    }

    #endregion
}

/// <summary>
/// P7: diagrammi equilibrati. Polare interpolata sulle planate in trim, punti in trim sui diagrammi,
/// diagramma delta_e(V); polare a mano invariata.
/// </summary>
internal static class ProveDiagrammiEquilibrati
{
    #region Velivolo di prova e riferimenti calcolati in Python

    private const double Massa = 530.0;

    /* Curva in trim 60-200 km/h eseguita in Python (solve_trim, 21 dic 2026): vedi ProvePlanata. */
    private const double EfficienzaMassimaPython = 26.48348717820615;
    private const double DiscesaMinimaPython = 0.9687716094467194;

    #endregion

    #region Confronti di polare equilibrata e diagrammi

    /// <summary>Esegue le prove dei diagrammi equilibrati.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("P7 - Polare equilibrata e diagrammi equilibrati");

        /* Polare a mano: la fabbrica da k deve dare la stessa polare del costruttore (AR, e). */
        PolareParabolica aMano = new(0.012, 15.88, 0.85, 1.3, 0.1, 435 * 9.80665 / 12.34, 1.225);
        PolareParabolica daCoefficienti = PolareParabolica.DaCoefficienti(0.012, aMano.K, 1.3, 0.1, 435 * 9.80665 / 12.34, 1.225, 15.88);
        double scartoPolari = aMano.PuntiNotevoli().Zip(daCoefficienti.PuntiNotevoli()).Max(coppia => Math.Abs(coppia.First.Velocita - coppia.Second.Velocita) + Math.Abs(coppia.First.CD - coppia.Second.CD));
        esito.Verifica("DaCoefficienti(CDmin, k, CLmd) = costruttore (AR, e)", scartoPolari == 0.0 && Math.Abs(daCoefficienti.FattoreOswald - 0.85) < 1e-12,
            $"scarto sui punti notevoli {scartoPolari:0.0e+0}, e equivalente {daCoefficienti.FattoreOswald:0.000000000}");
        PuntoPolare efficienzaMassimaAMano = aMano.Punto("Emax", aMano.CLIndiceMassimo(1.0));
        esito.Verifica("Gamma della polare negativo in discesa, GammaDiscesa positivo", efficienzaMassimaAMano.Gamma < 0 && Math.Abs(Math.Tan(efficienzaMassimaAMano.GammaDiscesa) - efficienzaMassimaAMano.CD / efficienzaMassimaAMano.CL) < 1e-15,
            $"Gamma {efficienzaMassimaAMano.Gamma * 180 / Math.PI:0.0000} deg, GammaDiscesa {efficienzaMassimaAMano.GammaDiscesa * 180 / Math.PI:0.0000} deg");

        /* Diagrammi senza planata: nessuna serie in piu, niente diagramma dell'equilibratore. */
        var datiAMano = new DatiPrestazioni(aMano, 12.34, 0.6, null, 5.3, -2.65, null, null);
        esito.Verifica("senza Glide Trim i diagrammi restano come prima",
            DiagrammiPrestazioni.Polare(datiAMano).Serie.Count == 2 && DiagrammiPrestazioni.Odografa(datiAMano).Serie.Count == 2
            && DiagrammiPrestazioni.Resistenze(datiAMano).Serie.Count == 3 && DiagrammiPrestazioni.Equilibratore(datiAMano) is null,
            "polare 2 serie, odografa 2, resistenze 3, equilibratore assente");

        /* Planata equilibrata sul modello degli appunti: tabella, rho ISA a quota 0, g degli appunti. */
        var modello = new ModelloAppuntiR19();
        TabellaAerodinamica tabella = ProvePuntoNeutro.Tabella(modello);
        var solutore = new SolutorePlanata(tabella, LimitiPlanata.Appunti, ModelloAppuntiR19.GravitaAppunti);
        double rho = AtmosferaIsa.Da(0).Densita;
        double[] velocita = [.. Enumerable.Range(0, 141).Select(i => (60.0 + i) / 3.6)];
        PlanataEquilibrata planata = PlanataEquilibrata.Calcola(solutore, Massa, velocita, rho, modello.Cg);
        PuntoPlanata efficienzaMassimaTrim = planata.EfficienzaMassima!, discesaMinimaTrim = planata.DiscesaMinima!;
        Console.WriteLine("  " + planata);

        PolareEquilibrata adattamento = planata.Polare!;
        Console.WriteLine("  " + adattamento);
        PolareParabolica polare = adattamento.Polare(planata.Limiti.CLmax, planata.CaricoAlare, planata.Densita, modello.B * modello.B / modello.S);
        PuntoPolare efficienzaMassima = polare.Punto("Emax", polare.CLIndiceMassimo(1.0));
        PuntoPolare discesaMinima = polare.DiscesaMinima();
        double erroreEfficienza = efficienzaMassima.Efficienza / efficienzaMassimaTrim.Efficienza - 1, erroreDiscesa = discesaMinima.VelocitaDiscesa / discesaMinimaTrim.VelocitaDiscesa - 1;
        double erroreVelocitaEfficienza = efficienzaMassima.Velocita / efficienzaMassimaTrim.VelocitaVera - 1, erroreVelocitaDiscesa = discesaMinima.Velocita / discesaMinimaTrim.VelocitaVera - 1;
        esito.Verifica("fit: Emax della polare equilibrata entro 0.5% della curva in trim", adattamento.Valida().Count == 0 && Math.Abs(erroreEfficienza) < 5e-3 && Math.Abs(efficienzaMassima.Efficienza / EfficienzaMassimaPython - 1) < 5e-3,
            $"polare E {efficienzaMassima.Efficienza:0.0000} a {efficienzaMassima.Velocita * 3.6:0.00} km/h; trim E {efficienzaMassimaTrim.Efficienza:0.0000} a {efficienzaMassimaTrim.VelocitaVera * 3.6:0.00} km/h "
            + $"(Python {EfficienzaMassimaPython:0.0000} a 105); errore E {erroreEfficienza:+0.0e+0;-0.0e+0}, errore V {erroreVelocitaEfficienza:+0.0e+0;-0.0e+0}");
        esito.Verifica("fit: Vz min della polare equilibrata entro 0.5% della curva in trim", Math.Abs(erroreDiscesa) < 5e-3 && Math.Abs(discesaMinima.VelocitaDiscesa / DiscesaMinimaPython - 1) < 5e-3,
            $"polare Vz {discesaMinima.VelocitaDiscesa:0.000000} m/s a {discesaMinima.Velocita * 3.6:0.00} km/h; trim Vz {discesaMinimaTrim.VelocitaDiscesa:0.000000} a {discesaMinimaTrim.VelocitaVera * 3.6:0.00} km/h "
            + $"(Python {DiscesaMinimaPython:0.000000} a 80); errore Vz {erroreDiscesa:+0.0e+0;-0.0e+0}, errore V {erroreVelocitaDiscesa:+0.0e+0;-0.0e+0}");
        Console.WriteLine($"  polare equilibrata: CDmin {polare.CDmin:0.000000}, CLmd {polare.CLResistenzaMinima:0.0000}, k {polare.K:0.000000}, e equivalente {polare.FattoreOswald:0.000} con AR {polare.Allungamento:0.00}");

        /* Diagrammi con la planata: punti in trim sulle curve e diagramma delta_e(V). */
        var dati = new DatiPrestazioni(polare, planata.SuperficieRiferimento, 0.6, null, 5.3, -2.65, null, null, planata);
        Diagramma diagrammaPolare = DiagrammiPrestazioni.Polare(dati);
        SerieDiagramma? puntiPolare = diagrammaPolare.Serie.FirstOrDefault(serie => serie.Ruolo == RuoloSerie.PuntiCalcolati);
        double scartoPunti = puntiPolare is null ? double.NaN
            : puntiPolare.Punti.Zip(planata.Curva.Ammissibili).Max(coppia => Math.Abs(coppia.First.X - coppia.Second.CD) + Math.Abs(coppia.First.Y - coppia.Second.CL));
        esito.Verifica("polare: punti in trim veri disegnati sopra", puntiPolare is not null && puntiPolare.Punti.Count == planata.Curva.Ammissibili.Count && scartoPunti == 0.0
                       && DiagrammiPrestazioni.Odografa(dati).Serie.Any(serie => serie.Ruolo == RuoloSerie.PuntiCalcolati)
                       && DiagrammiPrestazioni.Resistenze(dati).Serie.Any(serie => serie.Ruolo == RuoloSerie.PuntiCalcolati),
            $"{puntiPolare?.Punti.Count} punti (ammissibili {planata.Curva.Ammissibili.Count}) su polare, odografa e resistenze");

        /* VNE dalla CS-22, conti a mano: W/S = 400 N/m2 = 40 daN/m2. A: VD = 3.5 40 + 200 = 340 km/h. U con CDmin 0.04: 18 radice cubica di 1000 = 180 km/h. */
        double vneA = VelocitaMassime.DaNonSuperare(400.0, 0.04, 7.0, 1.225) * 3.6, vneU = VelocitaMassime.DaNonSuperare(400.0, 0.04, 5.3, 1.225) * 3.6;
        double vneQuota = VelocitaMassime.DaNonSuperare(400.0, 0.04, 7.0, 1.225 / 4.0) * 3.6;
        esito.Verifica("VNE CS-22: 0.9 VD nelle due categorie, TAS alla densita data", Math.Abs(vneA - 306.0) < 1e-9 && Math.Abs(vneU - 162.0) < 1e-9 && Math.Abs(vneQuota - 612.0) < 1e-9,
            $"A {vneA:0.00} km/h, U {vneU:0.00} km/h, A a un quarto di densita {vneQuota:0.00} km/h");
        double VneDisegnata(DatiPrestazioni quali) => DiagrammiPrestazioni.InviluppoVn(quali).PuntiNotevoli.First(punto => punto.Nome == "VNE").Punto.X;
        esito.Verifica("V-n: arriva alla VNE della norma, o a quella data", VneDisegnata(dati) == dati.VelocitaDaNonSuperare && VneDisegnata(dati) < polare.Punto("", 0.0).Velocita && Math.Abs(VneDisegnata(dati with { VNE = 78.3 }) - 78.3) < 1e-4,
            $"data 78.3: disegnata {VneDisegnata(dati with { VNE = 78.3 }):0.000000}, norma {VneDisegnata(dati) * 3.6:0} km/h, picchiata in candela {polare.Punto("", 0.0).Velocita * 3.6:0} km/h");

        /* Fuori dalle planate calcolate la parabola e un'estrapolazione: tratteggiata, e detta al mouse. */
        foreach (Diagramma diagramma in new[] { diagrammaPolare, DiagrammiPrestazioni.Odografa(dati) })
        {
            SerieDiagramma piena = diagramma.Serie.First(serie => serie.Ruolo == RuoloSerie.Principale);
            SerieDiagramma[] fuori = [.. diagramma.Serie.Where(serie => serie.Ruolo == RuoloSerie.FuoriCampo)];
            double cdVeloce = polare.CD(adattamento.CLMinimo);
            PuntoPolare puntoVeloce = polare.Punto("", adattamento.CLMinimo);
            double inizio = diagramma == diagrammaPolare ? cdVeloce : puntoVeloce.VelocitaOrizzontale;
            esito.Verifica($"{diagramma.Titolo}: linea piena solo fra le planate in trim, il resto tratteggiato",
                Math.Abs(piena.Punti[0].X - inizio) < 1e-9 && fuori.Length >= 1 && fuori.All(serie => serie.Punti.All(punto => punto.Descrizione.StartsWith("EXTRAPOLATED")))
                && !piena.Punti.Any(punto => punto.Descrizione.Contains("EXTRAPOLATED")) && Math.Abs(fuori[0].Punti[^1].X - piena.Punti[0].X) < 1e-9,
                $"piena CL {adattamento.CLMinimo:0.000} - {adattamento.CLMassimo:0.000}, {fuori.Length} tratto/i fuori campo");
        }
        esito.Verifica("gamma nei diagrammi: positivo in discesa come in Glide Trim",
            diagrammaPolare.PuntiNotevoli.First(punto => punto.Nome == "Emax").Punto.Descrizione.Contains($"gamma = {efficienzaMassima.GammaDiscesa * 180 / Math.PI:0.00} deg (down)") && efficienzaMassima.GammaDiscesa > 0,
            $"{efficienzaMassima.GammaDiscesa * 180 / Math.PI:0.00} deg");

        /* Scarto del fit sui punti veri: quanto la parabola segue le planate in trim. */
        double scartoAdattamento = planata.Curva.Ammissibili.Max(punto => Math.Abs(polare.CD(punto.CL) / punto.CD - 1));
        esito.Verifica("parabola equilibrata vs punti in trim (CD)", scartoAdattamento < 0.02, $"scarto relativo max su CD {scartoAdattamento:0.0e+0}, rms {adattamento.ScartoQuadraticoMedio:0.0e+0}");

        /* CL - V - alfa: la curva passa per le planate in trim e l'asse di destra ne da l'incidenza. */
        Diagramma portanza = DiagrammiPrestazioni.Portanza(dati);
        PuntoDiagramma[] inTrim = [.. portanza.Serie.First(serie => serie.Ruolo == RuoloSerie.PuntiCalcolati).Punti];
        double erroreCL = inTrim.Max(punto => Math.Abs(punto.Y / (2 * polare.CaricoAlare / (polare.Densita * punto.X * punto.X)) - 1));
        esito.Verifica("CL-V: i punti in trim stanno sulla curva ad ali livellate", erroreCL < 0.02, $"scarto massimo {erroreCL * 100:0.00}%");
        double erroreAlfa = portanza.Destro is { } destro
            ? planata.Curva.Ammissibili.Max(punto => Math.Abs(destro.Inizio + destro.Pendenza * punto.CL - punto.AlfaGradi)) : double.NaN;
        esito.Verifica("CL-V: l'asse di destra da l'incidenza delle planate", erroreAlfa < 0.3, $"scarto massimo {erroreAlfa:0.000} gradi");
        esito.Verifica("CL-V: stallo a 60 gradi = VS1 radice(2); senza Glide Trim niente asse di destra",
            Math.Abs(portanza.PuntiNotevoli.First(notevole => notevole.Nome == "Stall 60 deg").Punto.X / portanza.PuntiNotevoli.First(notevole => notevole.Nome == "Stall VS1").Punto.X - Math.Sqrt(2)) < 1e-9
            && DiagrammiPrestazioni.Portanza(datiAMano).Destro is null, "ok");

        Diagramma? equilibratore = DiagrammiPrestazioni.Equilibratore(dati);
        SerieDiagramma? curvaEquilibratore = equilibratore?.Serie.FirstOrDefault(serie => serie.Ruolo == RuoloSerie.Principale);
        bool crescente = curvaEquilibratore is not null && curvaEquilibratore.Punti.Count > 2 && curvaEquilibratore.Punti.Zip(curvaEquilibratore.Punti.Skip(1)).All(coppia => coppia.Second.X > coppia.First.X && coppia.Second.Y > coppia.First.Y);
        PuntoPlanata planata120 = planata.Curva.Punti[60];
        esito.Verifica("diagramma delta_e(V): delta_e cresce con V come la curva in trim", crescente && Math.Abs(planata120.VelocitaVera * 3.6 - 120) < 1e-9
                       && curvaEquilibratore!.Punti.Any(punto => punto.X == planata120.VelocitaVera && punto.Y == planata120.DeflessioneGradi),
            curvaEquilibratore is null ? "assente" : $"{curvaEquilibratore.Punti.Count} punti, delta_e da {curvaEquilibratore.Punti[0].Y:0.000} gradi a {curvaEquilibratore.Punti[0].X * 3.6:0.0} km/h "
            + $"a {curvaEquilibratore.Punti[^1].Y:0.000} gradi a {curvaEquilibratore.Punti[^1].X * 3.6:0.0} km/h; a 120 km/h {planata120.DeflessioneGradi:0.000} (Python -4.236)");
        esito.Verifica("delta_e(V): punto di lavoro al CL 0.6 interpolato", equilibratore?.PuntoEsercizio is PuntoDiagramma puntoEsercizio && puntoEsercizio.X > 0 && equilibratore.PuntiNotevoli.Count == 2,
            equilibratore?.PuntoEsercizio?.Descrizione.Replace("\n", "; ") ?? "assente");

        /* Margine statico lungo la curva (x_G = 0.05 m dall'AC dell'ala). */
        PuntoNeutro[] neutri = [.. planata.PuntiNeutri.OfType<PuntoNeutro>()];
        esito.Verifica("punto neutro su tutta la curva", neutri.Length == planata.Curva.Punti.Count(punto => punto.Convergente) && neutri.All(neutro => neutro.MargineStatico > 0.29 && neutro.MargineStatico < 0.32),
            $"SM {neutri.Min(neutro => neutro.MargineStatico):0.0000} - {neutri.Max(neutro => neutro.MargineStatico):0.0000}, x_PN {neutri.Min(neutro => neutro.PosizioneX):0.0000} - {neutri.Max(neutro => neutro.PosizioneX):0.0000} m");
    }

    #endregion
}
