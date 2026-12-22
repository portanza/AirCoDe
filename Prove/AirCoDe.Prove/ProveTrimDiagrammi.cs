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
    private const double Massa = 530.0;

    /* riferimento_punto_neutro.py: V [km/h], alfa e delta_e di solve_trim, SM con dCL/dalfa, SM del 9.2 (forza corpo). */
    private static readonly (double V, double Alfa, double De, double SM, double SM92)[] Python =
    [
        (80, 11.09480461556942, -13.730037312835798, 0.30522688139987214, 0.3181046781045148),
        (105, 5.176952311115812, -6.558589158319774, 0.3063190935011894, 0.3087000565121987),
        (120, 3.256567319138006, -4.236227530248957, 0.3064046946293066, 0.3069626691304848),
        (160, 0.5107655669399983, -0.918910659816433, 0.3062978375125083, 0.30551699924941655),
    ];

    /* 9.3 eseguito in Python con i parametri di aero(): x_PN [m] dall'AC dell'ala e SM. */
    private const double PuntoNeutro93Python = 0.31952966205248734;
    private const double Margine93Python = 0.30578729892502615;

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
        double aw = ModelloAppuntiR19.PendenzaAla(modello.S, modello.B, modello.A0);
        double ah = ModelloAppuntiR19.PendenzaAla(modello.SH, modello.BH);
        double allungamento = modello.B * modello.B / modello.S;
        double epsAlfa = 2.0 * aw * 180.0 / Math.PI / (Math.PI * allungamento);
        double a = aw * modello.S, h = 0.9 * ah * modello.SH * (1.0 - epsAlfa);
        double xPN93 = (a * 0.0 + h * modello.Lh) / (a + h);
        double sm93 = (xPN93 - modello.Cg) / cref;
        esito.Verifica("formula 9.3 in C# = 9.3 in Python", Math.Abs(xPN93 - PuntoNeutro93Python) < 1e-12 && Math.Abs(sm93 - Margine93Python) < 1e-12,
            $"aW {aw:0.000000}/grado, aH {ah:0.000000}/grado, eps_alfa {epsAlfa:0.00000}; x_PN {xPN93:0.000000} m, SM {sm93:0.000000} (Python {Margine93Python:0.000000})");

        foreach (var r in Python)
        {
            double v = r.V / 3.6;
            PuntoPlanata trim = diretto.Risolvi(Massa, v, rho);
            PuntoNeutro pn = PuntoNeutro.AlTrim(modello, trim, modello.Cg);
            double scartoPython = pn.MargineStatico - r.SM;
            esito.Verifica($"{r.V} km/h: SM su aero() diretta = Python", trim.Ammissibile && Math.Abs(trim.AlfaGradi - r.Alfa) < 1e-6 && Math.Abs(scartoPython) < 1e-6 && pn.Valida().Count == 0,
                $"alfa {trim.AlfaGradi:0.000000}, delta_e {trim.DeflessioneGradi:0.000000}; SM {pn.MargineStatico:0.0000000} (Python {r.SM:0.0000000}, scarto {scartoPython:+0.0e+0;-0.0e+0}); "
                + $"x_PN {pn.PosizioneX:0.000000} m; CL_alfa {pn.PendenzaPortanza:0.000000}/grado, Cm_alfa {pn.PendenzaMomento:0.000000}/grado");

            double scarto93 = pn.MargineStatico - sm93;
            esito.Verifica($"{r.V} km/h: SM del dominio vs formula lineare 9.3", Math.Abs(scarto93) < 1e-3 && Math.Abs(pn.PosizioneX!.Value - xPN93) < 1e-3 * cref,
                $"SM {pn.MargineStatico:0.00000} vs {sm93:0.00000} (scarto {scarto93:+0.0e+0;-0.0e+0} di cref: rotazioni e resistenze che il 9.3 trascura)");

            PuntoPlanata trimTabella = tabellato.Risolvi(Massa, v, rho);
            PuntoNeutro pnTabella = PuntoNeutro.AlTrim(tabella, trimTabella, modello.Cg);
            double scartoTabella = pnTabella.MargineStatico - r.SM;
            esito.Verifica($"{r.V} km/h: SM dalla tabella (passo 0.25 x 0.5 gradi)", trimTabella.Ammissibile && Math.Abs(scartoTabella) < 1e-3 && pnTabella.NelCampo,
                $"SM {pnTabella.MargineStatico:0.00000} (scarto {scartoTabella:+0.0e+0;-0.0e+0}); 9.2 del notebook, forza verticale in assi corpo: SM {r.SM92:0.00000} (differenza {r.SM92 - r.SM:+0.0000;-0.0000})");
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

    /// <summary>aero() campionata sulla griglia delle prove della planata: alfa -12..24 passo 0.25, delta_e -30..30 passo 0.5.</summary>
    internal static TabellaAerodinamica Tabella(ModelloAppuntiR19 modello)
    {
        double[] alfe = [.. Enumerable.Range(0, 145).Select(i => -12.0 + 0.25 * i)];
        double[] deflessioni = [.. Enumerable.Range(0, 121).Select(i => -30.0 + 0.5 * i)];
        return TabellaAerodinamica.DaRighe(
            from a in alfe from d in deflessioni let c = modello.Coefficienti(a, d) select new RigaAerodinamica(a, d, c.CL, c.CD, c.Cm),
            modello.SuperficieRiferimento, modello.CordaRiferimento, 0.0, "aero() appunti R19");
    }
}

/// <summary>
/// P7: diagrammi equilibrati. Polare interpolata sulle planate in trim, punti in trim sui diagrammi,
/// diagramma delta_e(V); polare a mano invariata.
/// </summary>
internal static class ProveDiagrammiEquilibrati
{
    private const double Massa = 530.0;

    /* Curva in trim 60-200 km/h eseguita in Python (solve_trim, 21 dic 2026): vedi ProvePlanata. */
    private const double EmaxPython = 26.48348717820615;
    private const double VzMinPython = 0.9687716094467194;

    /// <summary>Esegue le prove dei diagrammi equilibrati.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("P7 - Polare equilibrata e diagrammi equilibrati");

        /* Polare a mano: la fabbrica da k deve dare la stessa polare del costruttore (AR, e). */
        PolareParabolica aMano = new(0.012, 15.88, 0.85, 1.3, 0.1, 435 * 9.80665 / 12.34, 1.225);
        PolareParabolica daK = PolareParabolica.DaCoefficienti(0.012, aMano.K, 1.3, 0.1, 435 * 9.80665 / 12.34, 1.225, 15.88);
        double scartoPolari = aMano.PuntiNotevoli().Zip(daK.PuntiNotevoli()).Max(c => Math.Abs(c.First.Velocita - c.Second.Velocita) + Math.Abs(c.First.CD - c.Second.CD));
        esito.Verifica("DaCoefficienti(CDmin, k, CLmd) = costruttore (AR, e)", scartoPolari == 0.0 && Math.Abs(daK.FattoreOswald - 0.85) < 1e-12,
            $"scarto sui punti notevoli {scartoPolari:0.0e+0}, e equivalente {daK.FattoreOswald:0.000000000}");
        PuntoPolare emaxAMano = aMano.Punto("Emax", aMano.CLIndiceMassimo(1.0));
        esito.Verifica("Gamma della polare negativo in discesa, GammaDiscesa positivo", emaxAMano.Gamma < 0 && Math.Abs(Math.Tan(emaxAMano.GammaDiscesa) - emaxAMano.CD / emaxAMano.CL) < 1e-15,
            $"Gamma {emaxAMano.Gamma * 180 / Math.PI:0.0000} deg, GammaDiscesa {emaxAMano.GammaDiscesa * 180 / Math.PI:0.0000} deg");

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
        PuntoPlanata emaxTrim = planata.EfficienzaMassima!, vzTrim = planata.DiscesaMinima!;
        Console.WriteLine("  " + planata);

        PolareEquilibrata fit = planata.Polare!;
        Console.WriteLine("  " + fit);
        PolareParabolica polare = fit.Polare(planata.Limiti.CLmax, planata.CaricoAlare, planata.Densita, modello.B * modello.B / modello.S);
        PuntoPolare emax = polare.Punto("Emax", polare.CLIndiceMassimo(1.0));
        PuntoPolare vzMin = polare.DiscesaMinima();
        double erroreE = emax.Efficienza / emaxTrim.Efficienza - 1, erroreVz = vzMin.VelocitaDiscesa / vzTrim.VelocitaDiscesa - 1;
        double erroreVE = emax.Velocita / emaxTrim.VelocitaVera - 1, erroreVVz = vzMin.Velocita / vzTrim.VelocitaVera - 1;
        esito.Verifica("fit: Emax della polare equilibrata entro 0.5% della curva in trim", fit.Valida().Count == 0 && Math.Abs(erroreE) < 5e-3 && Math.Abs(emax.Efficienza / EmaxPython - 1) < 5e-3,
            $"polare E {emax.Efficienza:0.0000} a {emax.Velocita * 3.6:0.00} km/h; trim E {emaxTrim.Efficienza:0.0000} a {emaxTrim.VelocitaVera * 3.6:0.00} km/h "
            + $"(Python {EmaxPython:0.0000} a 105); errore E {erroreE:+0.0e+0;-0.0e+0}, errore V {erroreVE:+0.0e+0;-0.0e+0}");
        esito.Verifica("fit: Vz min della polare equilibrata entro 0.5% della curva in trim", Math.Abs(erroreVz) < 5e-3 && Math.Abs(vzMin.VelocitaDiscesa / VzMinPython - 1) < 5e-3,
            $"polare Vz {vzMin.VelocitaDiscesa:0.000000} m/s a {vzMin.Velocita * 3.6:0.00} km/h; trim Vz {vzTrim.VelocitaDiscesa:0.000000} a {vzTrim.VelocitaVera * 3.6:0.00} km/h "
            + $"(Python {VzMinPython:0.000000} a 80); errore Vz {erroreVz:+0.0e+0;-0.0e+0}, errore V {erroreVVz:+0.0e+0;-0.0e+0}");
        Console.WriteLine($"  polare equilibrata: CDmin {polare.CDmin:0.000000}, CLmd {polare.CLResistenzaMinima:0.0000}, k {polare.K:0.000000}, e equivalente {polare.FattoreOswald:0.000} con AR {polare.Allungamento:0.00}");

        /* Diagrammi con la planata: punti in trim sulle curve e diagramma delta_e(V). */
        var dati = new DatiPrestazioni(polare, planata.SuperficieRiferimento, 0.6, null, 5.3, -2.65, null, null, planata);
        Diagramma diagrammaPolare = DiagrammiPrestazioni.Polare(dati);
        SerieDiagramma? puntiPolare = diagrammaPolare.Serie.FirstOrDefault(s => s.Ruolo == RuoloSerie.PuntiCalcolati);
        double scartoPunti = puntiPolare is null ? double.NaN
            : puntiPolare.Punti.Zip(planata.Curva.Ammissibili).Max(c => Math.Abs(c.First.X - c.Second.CD) + Math.Abs(c.First.Y - c.Second.CL));
        esito.Verifica("polare: punti in trim veri disegnati sopra", puntiPolare is not null && puntiPolare.Punti.Count == planata.Curva.Ammissibili.Count && scartoPunti == 0.0
                       && DiagrammiPrestazioni.Odografa(dati).Serie.Any(s => s.Ruolo == RuoloSerie.PuntiCalcolati)
                       && DiagrammiPrestazioni.Resistenze(dati).Serie.Any(s => s.Ruolo == RuoloSerie.PuntiCalcolati),
            $"{puntiPolare?.Punti.Count} punti (ammissibili {planata.Curva.Ammissibili.Count}) su polare, odografa e resistenze");

        /* Fuori dalle planate calcolate la parabola e un'estrapolazione: tratteggiata, e detta al mouse. */
        foreach (Diagramma d in new[] { diagrammaPolare, DiagrammiPrestazioni.Odografa(dati) })
        {
            SerieDiagramma piena = d.Serie.First(s => s.Ruolo == RuoloSerie.Principale);
            SerieDiagramma[] fuori = [.. d.Serie.Where(s => s.Ruolo == RuoloSerie.FuoriCampo)];
            double cdVeloce = polare.CD(fit.CLMinimo);
            PuntoPolare veloce = polare.Punto("", fit.CLMinimo);
            double inizio = d == diagrammaPolare ? cdVeloce : veloce.VelocitaOrizzontale;
            esito.Verifica($"{d.Titolo}: linea piena solo fra le planate in trim, il resto tratteggiato",
                Math.Abs(piena.Punti[0].X - inizio) < 1e-9 && fuori.Length >= 1 && fuori.All(s => s.Punti.All(p => p.Descrizione.StartsWith("EXTRAPOLATED")))
                && !piena.Punti.Any(p => p.Descrizione.Contains("EXTRAPOLATED")) && Math.Abs(fuori[0].Punti[^1].X - piena.Punti[0].X) < 1e-9,
                $"piena CL {fit.CLMinimo:0.000} - {fit.CLMassimo:0.000}, {fuori.Length} tratto/i fuori campo");
        }
        esito.Verifica("gamma nei diagrammi: positivo in discesa come in Glide Trim",
            diagrammaPolare.PuntiNotevoli.First(p => p.Nome == "Emax").Punto.Descrizione.Contains($"gamma = {emax.GammaDiscesa * 180 / Math.PI:0.00} deg (down)") && emax.GammaDiscesa > 0,
            $"{emax.GammaDiscesa * 180 / Math.PI:0.00} deg");

        /* Scarto del fit sui punti veri: quanto la parabola segue le planate in trim. */
        double scartoFit = planata.Curva.Ammissibili.Max(p => Math.Abs(polare.CD(p.CL) / p.CD - 1));
        esito.Verifica("parabola equilibrata vs punti in trim (CD)", scartoFit < 0.02, $"scarto relativo max su CD {scartoFit:0.0e+0}, rms {fit.ScartoQuadraticoMedio:0.0e+0}");

        Diagramma? equilibratore = DiagrammiPrestazioni.Equilibratore(dati);
        SerieDiagramma? curvaDe = equilibratore?.Serie.FirstOrDefault(s => s.Ruolo == RuoloSerie.Principale);
        bool crescente = curvaDe is not null && curvaDe.Punti.Count > 2 && curvaDe.Punti.Zip(curvaDe.Punti.Skip(1)).All(c => c.Second.X > c.First.X && c.Second.Y > c.First.Y);
        PuntoPlanata a120 = planata.Curva.Punti[60];
        esito.Verifica("diagramma delta_e(V): delta_e cresce con V come la curva in trim", crescente && Math.Abs(a120.VelocitaVera * 3.6 - 120) < 1e-9
                       && curvaDe!.Punti.Any(p => p.X == a120.VelocitaVera && p.Y == a120.DeflessioneGradi),
            curvaDe is null ? "assente" : $"{curvaDe.Punti.Count} punti, delta_e da {curvaDe.Punti[0].Y:0.000} gradi a {curvaDe.Punti[0].X * 3.6:0.0} km/h "
            + $"a {curvaDe.Punti[^1].Y:0.000} gradi a {curvaDe.Punti[^1].X * 3.6:0.0} km/h; a 120 km/h {a120.DeflessioneGradi:0.000} (Python -4.236)");
        esito.Verifica("delta_e(V): punto di lavoro al CL 0.6 interpolato", equilibratore?.PuntoEsercizio is PuntoDiagramma pe && pe.X > 0 && equilibratore.PuntiNotevoli.Count == 2,
            equilibratore?.PuntoEsercizio?.Descrizione.Replace("\n", "; ") ?? "assente");

        /* Margine statico lungo la curva (x_G = 0.05 m dall'AC dell'ala). */
        PuntoNeutro[] neutri = [.. planata.PuntiNeutri.OfType<PuntoNeutro>()];
        esito.Verifica("punto neutro su tutta la curva", neutri.Length == planata.Curva.Punti.Count(p => p.Convergente) && neutri.All(p => p.MargineStatico > 0.29 && p.MargineStatico < 0.32),
            $"SM {neutri.Min(p => p.MargineStatico):0.0000} - {neutri.Max(p => p.MargineStatico):0.0000}, x_PN {neutri.Min(p => p.PosizioneX):0.0000} - {neutri.Max(p => p.PosizioneX):0.0000} m");
    }
}
