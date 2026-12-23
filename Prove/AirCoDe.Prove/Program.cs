using System.Globalization;
using System.Text.Json;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Prove;

/*
 * Prove di AirCoDe: atmosfera ISA (P9), planata equilibrata (P5), punto neutro e margine
 * statico (P8), polare e diagrammi equilibrati (P7), corrente in quota e lettura della polare
 * VSPAERO, fusoliera e resistenza parassita (senza eseguire OpenVSP: righe di uscita scritte qui).
 * Uso: dotnet run --project Prove/AirCoDe.Prove [-- riferimento_python.json]
 * Il file JSON facoltativo e l'uscita di riferimento_python.py (solve_trim degli appunti
 * eseguito davvero in Python): se c'e, la curva in trim si confronta punto per punto.
 * Codice di uscita: 0 se tutte le prove passano, 1 altrimenti.
 */

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var esito = new Esito();

/* --vspaero <cartella OpenVSP> <cartella di lavoro> <file di un profilo>: calcoli VSPAERO veri, solo su richiesta. */
if (args is ["--vspaero", string openVsp, string lavoro, string profilo])
{
    ProveVspAeroVero.Esegui(esito, openVsp, lavoro, profilo);
    Console.WriteLine($"PROVE: {esito.Passate} passate, {esito.Fallite} fallite.");
    return esito.Fallite == 0 ? 0 : 1;
}

ProveAtmosfera.Esegui(esito);
ProveTabella.Esegui(esito);
ProvePlanata.Esegui(esito, args.Length > 0 ? args[0] : null);
ProvePuntoNeutro.Esegui(esito);
ProveDiagrammiEquilibrati.Esegui(esito);
ProveVspAero.Esegui(esito);
ProveFusoliera.Esegui(esito);
ProveCaricoApertura.Esegui(esito);
ProveMomenti.Esegui(esito);
ProveBilancio.Esegui(esito);
ProveVirata.Esegui(esito);
ProveStruttura.Esegui(esito);
ProveCalcolo.Esegui(esito);

Console.WriteLine();
Console.WriteLine($"PROVE: {esito.Passate} passate, {esito.Fallite} fallite.");
return esito.Fallite == 0 ? 0 : 1;

/// <summary>Conteggio delle prove e stampa di ogni verifica.</summary>
internal sealed class Esito
{
    /// <summary>Prove passate.</summary>
    public int Passate { get; private set; }

    /// <summary>Prove fallite.</summary>
    public int Fallite { get; private set; }

    /// <summary>Registra una verifica: stampa OK o FALLITA con il dettaglio numerico.</summary>
    public void Verifica(string nome, bool condizione, string dettaglio)
    {
        if (condizione) Passate++; else Fallite++;
        Console.WriteLine($"  [{(condizione ? "OK" : "FALLITA")}] {nome}: {dettaglio}");
    }

    /// <summary>Titolo di un gruppo di prove.</summary>
    public static void Titolo(string testo)
    {
        Console.WriteLine();
        Console.WriteLine("== " + testo);
    }
}

/// <summary>P9: atmosfera ISA contro isa(h) degli appunti e contro i valori della tabella standard.</summary>
internal static class ProveAtmosfera
{
    /// <summary>Esegue le prove dell'atmosfera.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("P9 - Atmosfera ISA");

        /* isa(h) eseguita in Python (riferimento_python.py, 21 dic 2026): (T, p, rho, mu). */
        (double H, double T, double P, double Rho, double Mu)[] python =
        [
            (0, 288.15, 101325.0, 1.2250122659906946, 1.789380278077583e-05),
            (1000, 281.65, 89870.77352161238, 1.1116067439774737, 1.7578454903048753e-05),
            (2000, 275.15, 79488.42028112922, 1.0064142971294905, 1.7259614535185884e-05),
            (5000, 255.64999999999998, 54007.942803547056, 0.7359601288673855, 1.6281177399287065e-05),
            (11000, 216.64999999999998, 22620.115099247665, 0.3637295337230221, 1.4216130796413357e-05),
        ];
        foreach (var r in python)
        {
            var porting = ModelloAppuntiR19.IsaAppunti(r.H);
            double scarto = Math.Max(Math.Abs(porting.Rho / r.Rho - 1), Math.Abs(porting.P / r.P - 1));
            esito.Verifica($"porting di isa({r.H:0}) = Python", scarto < 1e-13, $"scarto relativo max {scarto:0.0e+0}");

            StatoAtmosfera isa = AtmosferaIsa.Da(r.H);
            double scartoRho = isa.Densita / r.Rho - 1, scartoP = isa.Pressione / r.P - 1, scartoMu = isa.Viscosita / r.Mu - 1;
            esito.Verifica($"AtmosferaIsa({r.H:0}) vs isa degli appunti",
                Math.Abs(scartoRho) < 1e-3 && Math.Abs(scartoP) < 1e-3 && Math.Abs(isa.Temperatura - r.T) < 1e-9 && Math.Abs(scartoMu) < 1e-12,
                $"rho {isa.Densita:0.000000} vs {r.Rho:0.000000} ({scartoRho:+0.0e+0;-0.0e+0}), p {isa.Pressione:0.0} vs {r.P:0.0} ({scartoP:+0.0e+0;-0.0e+0}), mu {scartoMu:+0.0e+0;-0.0e+0}");
        }

        /* Tabella ISA standard (ICAO Doc 7488 / ISO 2533; valori arrotondati). */
        (double H, double T, double P, double Rho, double A, double Mu)[] standard =
        [
            (0, 288.15, 101325.0, 1.22500, 340.294, 1.7894e-5),
            (1000, 281.65, 89874.6, 1.11164, 336.434, 1.7579e-5),
            (5000, 255.65, 54019.9, 0.736116, 320.529, 1.6282e-5),
            (11000, 216.65, 22632.1, 0.363918, 295.070, 1.4216e-5),
        ];
        foreach (var r in standard)
        {
            StatoAtmosfera isa = AtmosferaIsa.Da(r.H);
            double peggiore = new[]
            {
                Math.Abs(isa.Temperatura / r.T - 1), Math.Abs(isa.Pressione / r.P - 1), Math.Abs(isa.Densita / r.Rho - 1),
                Math.Abs(isa.VelocitaSuono / r.A - 1), Math.Abs(isa.Viscosita / r.Mu - 1),
            }.Max();
            esito.Verifica($"AtmosferaIsa({r.H:0}) vs tabella standard", peggiore < 1e-4 && isa.NelCampo,
                $"T {isa.Temperatura:0.00} K, p {isa.Pressione:0.0} Pa, rho {isa.Densita:0.000000}, a {isa.VelocitaSuono:0.000} m/s, mu {isa.Viscosita:0.0000e+0}; scarto relativo max {peggiore:0.0e+0}");
        }

        StatoAtmosfera mille = AtmosferaIsa.Da(1000);
        esito.Verifica("rho(1000 m) ~ 1.112", Math.Abs(mille.Densita - 1.112) < 5e-4, $"{mille.Densita:0.000000} kg/m3");

        StatoAtmosfera sopra = AtmosferaIsa.Da(12000), sotto = AtmosferaIsa.Da(-100), dentro = AtmosferaIsa.Da(5000);
        esito.Verifica("avviso fuori campo", !sopra.NelCampo && sopra.Valida().Count == 1 && !sotto.NelCampo && dentro.NelCampo && dentro.Valida().Count == 0,
            sopra.Valida().FirstOrDefault() ?? "(nessun avviso)");
    }
}

/// <summary>P5: tabella aerodinamica (griglia, interpolazione bilineare, DeltaCD0, validazione).</summary>
internal static class ProveTabella
{
    /// <summary>Esegue le prove della tabella.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("P5 - Tabella aerodinamica");

        /* Funzione bilineare: l'interpolazione bilineare la deve riprodurre esattamente, anche fuori. */
        static double F(double a, double d) => 0.3 + 0.1 * a - 0.02 * d + 0.004 * a * d;
        double[] alfe = [-4, -1, 0, 2.5, 7, 10], deflessioni = [-20, -5, 0, 5, 20];
        var righe = (from a in alfe from d in deflessioni select new RigaAerodinamica(a, d, F(a, d), 0.01 + F(a, d) * 0.01, -F(a, d))).ToList();
        righe.Reverse(); /* ordine qualunque */
        TabellaAerodinamica tabella = TabellaAerodinamica.DaRighe(righe, 10.0, 0.8, 0.0, "funzione bilineare");

        double scarto = 0;
        foreach (var (a, d) in new[] { (0.3, 1.7), (-3.9, -19.0), (9.99, 4.2), (12.0, 25.0), (-6.0, -30.0) })
        {
            CoefficientiAerodinamici c = tabella.Coefficienti(a, d);
            scarto = Math.Max(scarto, Math.Max(Math.Abs(c.CL - F(a, d)), Math.Abs(c.Cm + F(a, d))));
        }
        esito.Verifica("bilineare esatta su funzione bilineare (anche estrapolata)", scarto < 1e-12, $"scarto max {scarto:0.0e+0}");
        esito.Verifica("NelCampo dentro/fuori", tabella.Coefficienti(1, 1).NelCampo && !tabella.Coefficienti(12, 0).NelCampo && !tabella.Coefficienti(0, -21).NelCampo,
            $"griglia alfa [{alfe[0]}, {alfe[^1]}], delta_e [{deflessioni[0]}, {deflessioni[^1]}]");

        TabellaAerodinamica conDelta = tabella.ConDeltaCD0(0.0025);
        double differenza = conDelta.Coefficienti(3.3, -2.2).CD - tabella.Coefficienti(3.3, -2.2).CD;
        esito.Verifica("DeltaCD0 sommato a CD, Cm invariato", Math.Abs(differenza - 0.0025) < 1e-15 && conDelta.Coefficienti(3.3, -2.2).Cm == tabella.Coefficienti(3.3, -2.2).Cm,
            $"Delta CD = {differenza:0.0000000}");

        esito.Verifica("DeltaCD0 negativo ammesso finche CD resta positivo", tabella.ConDeltaCD0(-0.0005).Valida().Count == 0
            && tabella.ConDeltaCD0(-1.0).Valida().Count == 1 && tabella.ConDeltaCD0(double.NaN).Valida().Count > 0, "-0.0005 si, -1 no");

        var incompleta = righe.Skip(1).ToList();
        IReadOnlyList<string> problemi = TabellaAerodinamica.ValidaRighe(incompleta);
        bool lancia = false;
        try { TabellaAerodinamica.DaRighe(incompleta, 10, 0.8); } catch (ArgumentException) { lancia = true; }
        esito.Verifica("griglia incompleta rifiutata", problemi.Count == 1 && lancia, problemi.FirstOrDefault() ?? "(nessun problema)");

        var ripetuta = righe.Append(righe[0]).ToList();
        esito.Verifica("punto ripetuto rifiutato", TabellaAerodinamica.ValidaRighe(ripetuta).Count == 1, TabellaAerodinamica.ValidaRighe(ripetuta).FirstOrDefault() ?? "");

        TabellaAerodinamica senzaSref = TabellaAerodinamica.DaRighe(righe, 0.0, 0.8);
        esito.Verifica("Valida: Sref nulla segnalata", senzaSref.Valida().Count == 1 && tabella.Valida().Count == 0, senzaSref.Valida().FirstOrDefault() ?? "");
    }
}

/// <summary>P5: planata equilibrata dell'MDM-01 contro solve_trim degli appunti eseguito in Python.</summary>
internal static class ProvePlanata
{
    /* Massa e velocita del confronto (default di solve_trim). */
    private const double Massa = 530.0;
    private const double VelocitaKmh = 120.0;

    /* solve_trim(120, 0, 530) eseguito in Python 3.11.9, numpy 2.4.6, scipy 1.17.1 (21 dic 2026). */
    private const double AlfaPython = 3.256567319138006;
    private const double DeflessionePython = -4.236227530248957;
    private const double GammaPython = 0.039027145256203113;

    /* aero(alfa, de) eseguita in Python: (alfa, de, CL, CD, Cm). */
    private static readonly (double A, double D, double CL, double CD, double Cm)[] AeroPython =
    [
        (-8, -25, -0.6971432017049896, 0.0506879130167396, 0.9297021327716344),
        (-3.3, 0, -0.05020565129644518, 0.015770118394973207, 0.09881576406795152),
        (0, 0, 0.29920480415716794, 0.017249250227142014, -0.008116457790757816),
        (2.5, -2, 0.5519231719671769, 0.0222705515193985, -0.03549016072250798),
        (4, 3.3, 0.7424614661205458, 0.02890016349718868, -0.22654210864984553),
        (7.1, -7.5, 1.0060120467567868, 0.038930312171743114, -0.037112595756144895),
        (12, 25, 1.7173835101073869, 0.11133511171121821, -1.078109328375988),
    ];

    /// <summary>Esegue le prove della planata.</summary>
    public static void Esegui(Esito esito, string? percorsoJson)
    {
        Esito.Titolo("P5 - Porting di aero() degli appunti");
        var modello = new ModelloAppuntiR19();
        double scartoAero = 0;
        foreach (var r in AeroPython)
        {
            CoefficientiAerodinamici c = modello.Coefficienti(r.A, r.D);
            scartoAero = Math.Max(scartoAero, Math.Max(Math.Abs(c.CL - r.CL), Math.Max(Math.Abs(c.CD - r.CD), Math.Abs(c.Cm - r.Cm))));
        }
        esito.Verifica("aero() C# = aero() Python su 7 punti", scartoAero < 1e-12, $"scarto max {scartoAero:0.0e+0}");

        /* Tabella: aero() campionata su griglia fitta. */
        double[] alfe = [.. Enumerable.Range(0, 145).Select(i => -12.0 + 0.25 * i)];          /* -12 .. 24 gradi */
        double[] deflessioni = [.. Enumerable.Range(0, 121).Select(i => -30.0 + 0.5 * i)];    /* -30 .. 30 gradi */
        var righe = from a in alfe from d in deflessioni
                    let c = modello.Coefficienti(a, d)
                    select new RigaAerodinamica(a, d, c.CL, c.CD, c.Cm);
        TabellaAerodinamica tabella = TabellaAerodinamica.DaRighe(righe, modello.SuperficieRiferimento, modello.CordaRiferimento, 0.0, "aero() appunti R19");
        Console.WriteLine("  " + tabella);
        esito.Verifica("tabella valida", tabella.Valida().Count == 0, string.Join(" ", tabella.Valida()));

        Esito.Titolo($"P5 - Planata a {VelocitaKmh} km/h, {Massa} kg, quota 0 (g = 9.81 come negli appunti)");
        double v = VelocitaKmh / 3.6;
        double rhoAppunti = ModelloAppuntiR19.IsaAppunti(0).Rho;
        double rhoIsa = AtmosferaIsa.Da(0).Densita;
        var limiti = LimitiPlanata.Appunti;
        var diretto = new SolutorePlanata(modello, limiti, ModelloAppuntiR19.GravitaAppunti);
        var tabellato = new SolutorePlanata(tabella, limiti, ModelloAppuntiR19.GravitaAppunti);

        Console.WriteLine($"  Python solve_trim      : alfa {AlfaPython:0.000000} gradi, delta_e {DeflessionePython:0.000000} gradi, gamma {GammaPython:0.00000000} rad");
        Confronta(esito, "Newton su aero() diretta, rho appunti", diretto.Risolvi(Massa, v, rhoAppunti), 1e-6, 1e-8);
        Confronta(esito, "Newton su tabella, rho appunti", tabellato.Risolvi(Massa, v, rhoAppunti), 2e-3, 2e-5);
        PuntoPlanata punto = tabellato.Risolvi(Massa, v, rhoIsa);
        Confronta(esito, "Newton su tabella, rho AtmosferaIsa", punto, 2e-3, 2e-5);

        double peso = Massa * ModelloAppuntiR19.GravitaAppunti;
        esito.Verifica("residui fisici", Math.Abs(punto.ResiduoPortanza) < 1e-6 * peso && Math.Abs(punto.ResiduoResistenza) < 1e-6 * peso && Math.Abs(punto.ResiduoMomento) < 1e-3,
            $"L {punto.ResiduoPortanza:0.0e+0} N, D {punto.ResiduoResistenza:0.0e+0} N, M_G {punto.ResiduoMomento:0.0e+0} Nm, {punto.Iterazioni} iterazioni");
        esito.Verifica("tan(gamma) = CD/CL, theta = alfa - gamma, Vz = V sin(gamma)",
            Math.Abs(Math.Tan(punto.GammaRadianti) - punto.CD / punto.CL) < 1e-6 && Math.Abs(punto.ThetaGradi - (punto.AlfaGradi - punto.GammaGradi)) < 1e-12
            && Math.Abs(punto.VelocitaDiscesa - v * Math.Sin(punto.GammaRadianti)) < 1e-12,
            $"theta {punto.ThetaGradi:0.0000} gradi, Vz {punto.VelocitaDiscesa:0.0000} m/s, E {punto.Efficienza:0.000} (Python: theta 1.0205, Vz 1.3006, E 25.610)");
        Console.WriteLine("  " + punto);

        PuntoPlanata lento = tabellato.Risolvi(Massa, 70 / 3.6, rhoIsa);
        esito.Verifica("70 km/h non ammissibile, con il motivo", lento.Convergente && !lento.Ammissibile && lento.Motivi.Any(m => m.StartsWith("alfa_B")),
            string.Join(" ", lento.Motivi));

        PuntoPlanata conFusoliera = new SolutorePlanata(tabella.ConDeltaCD0(0.003), limiti, ModelloAppuntiR19.GravitaAppunti).Risolvi(Massa, v, rhoIsa);
        esito.Verifica("DeltaCD0 = 0.003: piu discesa, meno efficienza, sempre in equilibrio",
            conFusoliera.Ammissibile && conFusoliera.GammaRadianti > punto.GammaRadianti && conFusoliera.Efficienza < punto.Efficienza && Math.Abs(conFusoliera.Cm) < 1e-9,
            $"E {punto.Efficienza:0.000} -> {conFusoliera.Efficienza:0.000}, Vz {punto.VelocitaDiscesa:0.0000} -> {conFusoliera.VelocitaDiscesa:0.0000} m/s, delta_e {punto.DeflessioneGradi:0.000} -> {conFusoliera.DeflessioneGradi:0.000}");

        Esito.Titolo("P5 - Curva in trim");
        /* Prima il solutore su aero() diretta: deve ritrovare solve_trim punto per punto, punti notevoli compresi. */
        double[] griglia73 = Griglia(45, 250, 151), griglia60 = Griglia(60, 200, 141);
        ConfrontaCurva(esito, diretto, rhoAppunti, "aero() diretta, griglia dell'esperimento 7.3, 45-250 km/h", griglia73, 0.0, Python73);
        CurvaPlanata curvaDiretta = ConfrontaCurva(esito, diretto, rhoAppunti, "aero() diretta, 60-200 km/h passo 1", griglia60, 0.0, Python60);

        /*
         * Poi la tabella, con la rho di AtmosferaIsa. L'interpolazione bilineare sovrastima CD fra i nodi
         * (CD convessa in alfa): con passo 0.25 gradi l'errore su E e circa 3.5e-3, piu della differenza
         * fra due nodi vicini attorno all'ottimo (E(105) - E(106) = 1.3e-3 in Python): il nodo dell'ottimo
         * puo spostarsi di un passo di velocita, e la verifica lo ammette.
         */
        double passo73 = griglia73[1] - griglia73[0];
        ConfrontaCurva(esito, tabellato, rhoIsa, "tabella, griglia dell'esperimento 7.3, 45-250 km/h", griglia73, passo73, Python73);
        CurvaPlanata curva = ConfrontaCurva(esito, tabellato, rhoIsa, "tabella, 60-200 km/h passo 1", griglia60, 1.0, Python60);

        PuntoPlanata? emax = tabellato.EfficienzaMassima(Massa, rhoIsa, 60 / 3.6, 200 / 3.6);
        PuntoPlanata? vzmin = tabellato.DiscesaMinima(Massa, rhoIsa, 60 / 3.6, 200 / 3.6);
        esito.Verifica("Emax affinata >= Emax di griglia", emax is not null && emax.Efficienza >= curva.EfficienzaMassima!.Efficienza - 1e-9 && Math.Abs(emax.VelocitaVera * 3.6 - 105) < 1.5,
            emax is null ? "nessuna" : $"E {emax.Efficienza:0.0000} a {emax.VelocitaVera * 3.6:0.00} km/h, alfa {emax.AlfaGradi:0.000}, delta_e {emax.DeflessioneGradi:0.000}");
        esito.Verifica("Vz minima affinata <= Vz minima di griglia", vzmin is not null && vzmin.VelocitaDiscesa <= curva.DiscesaMinima!.VelocitaDiscesa + 1e-12 && Math.Abs(vzmin.VelocitaVera * 3.6 - 80) < 1.5,
            vzmin is null ? "nessuna" : $"Vz {vzmin.VelocitaDiscesa:0.00000} m/s a {vzmin.VelocitaVera * 3.6:0.00} km/h, alfa {vzmin.AlfaGradi:0.000}, delta_e {vzmin.DeflessioneGradi:0.000}");
        PuntoPlanata? emaxDiretta = diretto.EfficienzaMassima(Massa, rhoAppunti, 60 / 3.6, 200 / 3.6);
        PuntoPlanata? vzminDiretta = diretto.DiscesaMinima(Massa, rhoAppunti, 60 / 3.6, 200 / 3.6);
        esito.Verifica("ottimi affinati su aero() diretta", emaxDiretta is not null && vzminDiretta is not null
                       && emaxDiretta.Efficienza >= curvaDiretta.EfficienzaMassima!.Efficienza && vzminDiretta.VelocitaDiscesa <= curvaDiretta.DiscesaMinima!.VelocitaDiscesa,
            $"Emax {emaxDiretta?.Efficienza:0.00000} a {emaxDiretta?.VelocitaVera * 3.6:0.000} km/h; Vz min {vzminDiretta?.VelocitaDiscesa:0.000000} m/s a {vzminDiretta?.VelocitaVera * 3.6:0.000} km/h");

        if (percorsoJson is not null)
        {
            ConfrontaPuntoPerPunto(esito, "aero() diretta", curvaDiretta, percorsoJson, 1e-6, 1e-8);
            ConfrontaPuntoPerPunto(esito, "tabella", curva, percorsoJson, 5e-4, 5e-5);
        }

        /*
         * Sensibilita al passo della tabella: una griglia rada come quella di un primo giro di VSPAERO
         * (alfa ogni 1 grado, delta_e ogni 2 gradi). Serve a sapere quanto fitta chiedere la tabella.
         */
        double[] alfeRade = [.. Enumerable.Range(0, 37).Select(i => -12.0 + i)];
        double[] deflessioniRade = [.. Enumerable.Range(0, 31).Select(i => -30.0 + 2.0 * i)];
        TabellaAerodinamica rada = TabellaAerodinamica.DaRighe(
            from a in alfeRade from d in deflessioniRade let c = modello.Coefficienti(a, d) select new RigaAerodinamica(a, d, c.CL, c.CD, c.Cm),
            modello.SuperficieRiferimento, modello.CordaRiferimento, 0.0, "aero() rada");
        PuntoPlanata? emaxRada = new SolutorePlanata(rada, limiti, ModelloAppuntiR19.GravitaAppunti).EfficienzaMassima(Massa, rhoAppunti, 60 / 3.6, 200 / 3.6);
        double erroreRada = emaxRada is null || emaxDiretta is null ? double.NaN : emaxRada.Efficienza / emaxDiretta.Efficienza - 1;
        double erroreFitta = emax is null || emaxDiretta is null ? double.NaN : emax.Efficienza / emaxDiretta.Efficienza - 1;
        esito.Verifica("sensibilita al passo della tabella (Emax)", Math.Abs(erroreRada) < 0.01 && Math.Abs(erroreFitta) < 5e-4,
            $"passo 0.25/0.5 gradi: errore {erroreFitta:+0.0e+0;-0.0e+0}; passo 1/2 gradi: E {emaxRada?.Efficienza:0.000} a {emaxRada?.VelocitaVera * 3.6:0.0} km/h, errore {erroreRada:+0.0e+0;-0.0e+0}");

        Console.WriteLine();
        Console.WriteLine("  V [km/h]  amm.  alfa_B   delta_e   gamma[deg]  theta   Vz[m/s]   E");
        foreach (PuntoPlanata p in curva.Punti.Where((_, i) => i % 10 == 0 || i == curva.Punti.Count - 1))
            Console.WriteLine($"  {p.VelocitaVera * 3.6,7:0.0}   {(p.Ammissibile ? "si" : "no"),3}  {p.AlfaGradi,7:0.000}  {p.DeflessioneGradi,8:0.000}  {p.GammaGradi,9:0.0000}  {p.ThetaGradi,7:0.000}  {p.VelocitaDiscesa,7:0.0000}  {p.Efficienza,7:0.000}");
    }

    /// <summary>Confronta la terna (alfa, delta_e, gamma) con solve_trim di Python.</summary>
    private static void Confronta(Esito esito, string nome, PuntoPlanata punto, double tolleranzaGradi, double tolleranzaGamma)
    {
        double da = punto.AlfaGradi - AlfaPython, dd = punto.DeflessioneGradi - DeflessionePython, dg = punto.GammaRadianti - GammaPython;
        esito.Verifica(nome, punto.Ammissibile && Math.Abs(da) < tolleranzaGradi && Math.Abs(dd) < tolleranzaGradi && Math.Abs(dg) < tolleranzaGamma,
            $"alfa {punto.AlfaGradi:0.000000}, delta_e {punto.DeflessioneGradi:0.000000}, gamma {punto.GammaRadianti:0.00000000} rad; "
            + $"scarti {da:+0.0e+0;-0.0e+0} gradi, {dd:+0.0e+0;-0.0e+0} gradi, {dg:+0.0e+0;-0.0e+0} rad");
    }

    /// <summary>Punti notevoli di una curva calcolata in Python con solve_trim.</summary>
    private readonly record struct CurvaPython(int Ammissibili, double PrimoAmmissibile, double Emax, double VEmax, double VzMin, double VVzMin);

    /* Esperimento 7.3 (linspace(45, 250, 151)) e curva 60-200 km/h passo 1, eseguiti in Python (21 dic 2026). */
    private static readonly CurvaPython Python73 = new(127, 77.8, 26.483862714139313, 105.13333333333333, 0.968832295742864, 80.53333333333333);
    private static readonly CurvaPython Python60 = new(123, 78.0, 26.48348717820615, 105.0, 0.9687716094467194, 80.0);

    /// <summary>
    /// Curva su una griglia di velocita e confronto dei punti notevoli con Python.
    /// </summary>
    /// <remarks>
    /// tolleranzaNodo = 0: stessi nodi di velocita e valori entro 1e-6; altrimenti nodi entro
    /// tolleranzaNodo [km/h], E entro 0.01 e Vz entro 1e-3 m/s (errore di tabulazione).
    /// </remarks>
    private static CurvaPlanata ConfrontaCurva(Esito esito, SolutorePlanata solutore, double rho, string nome, double[] velocitaKmh,
        double tolleranzaNodo, CurvaPython python)
    {
        CurvaPlanata curva = solutore.Curva(Massa, velocitaKmh.Select(x => x / 3.6), rho);
        PuntoPlanata? e = curva.EfficienzaMassima, z = curva.DiscesaMinima;
        double primo = curva.Ammissibili.Count > 0 ? curva.Ammissibili[0].VelocitaVera * 3.6 : double.NaN;
        double residuoMomento = curva.Ammissibili.Count > 0 ? curva.Ammissibili.Max(p => Math.Abs(p.ResiduoMomento)) : double.NaN;
        bool esatta = tolleranzaNodo == 0.0;
        double tolleranzaE = esatta ? 1e-6 : 0.01, tolleranzaVz = esatta ? 1e-6 : 1e-3, tolleranzaV = esatta ? 1e-6 : tolleranzaNodo + 1e-6;
        bool passa = e is not null && z is not null && curva.Ammissibili.Count == python.Ammissibili
                     && Math.Abs(e.Efficienza - python.Emax) < tolleranzaE && Math.Abs(e.VelocitaVera * 3.6 - python.VEmax) < tolleranzaV
                     && Math.Abs(z.VelocitaDiscesa - python.VzMin) < tolleranzaVz && Math.Abs(z.VelocitaVera * 3.6 - python.VVzMin) < tolleranzaV
                     && Math.Abs(primo - python.PrimoAmmissibile) < 1e-6;
        esito.Verifica(nome, passa,
            $"ammissibili {curva.Ammissibili.Count}/{curva.Punti.Count} (Python {python.Ammissibili}), primo ammissibile {primo:0.0} km/h (Python {python.PrimoAmmissibile:0.0}); "
            + $"Emax {e?.Efficienza:0.00000} a {e?.VelocitaVera * 3.6:0.00} km/h (Python {python.Emax:0.00000} a {python.VEmax:0.00}); "
            + $"Vz min {z?.VelocitaDiscesa:0.000000} m/s a {z?.VelocitaVera * 3.6:0.00} km/h (Python {python.VzMin:0.000000} a {python.VVzMin:0.00}); max |M_G| {residuoMomento:0.0e+0} Nm");
        return curva;
    }

    /// <summary>Confronto punto per punto con l'uscita di riferimento_python.py (curva 60-200 km/h).</summary>
    private static void ConfrontaPuntoPerPunto(Esito esito, string nome, CurvaPlanata curva, string percorso, double tolleranzaGradi, double tolleranzaGamma)
    {
        using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(percorso));
        JsonElement[] righe = [.. documento.RootElement.GetProperty("curva_60_200_righe").EnumerateArray()];
        int stessaAmmissibilita = 0;
        double scartoAlfa = 0, scartoDeflessione = 0, scartoGamma = 0;
        for (int i = 0; i < righe.Length && i < curva.Punti.Count; i++)
        {
            PuntoPlanata p = curva.Punti[i];
            bool ok = righe[i].GetProperty("ok").GetBoolean();
            if (ok == p.Ammissibile) stessaAmmissibilita++;
            if (!ok || !p.Ammissibile) continue;
            scartoAlfa = Math.Max(scartoAlfa, Math.Abs(p.AlfaGradi - righe[i].GetProperty("alfa").GetDouble()));
            scartoDeflessione = Math.Max(scartoDeflessione, Math.Abs(p.DeflessioneGradi - righe[i].GetProperty("de").GetDouble()));
            scartoGamma = Math.Max(scartoGamma, Math.Abs(p.GammaRadianti - righe[i].GetProperty("gamma").GetDouble()));
        }
        esito.Verifica($"{nome}: curva 60-200 punto per punto con Python", righe.Length == curva.Punti.Count && stessaAmmissibilita == righe.Length
                       && scartoAlfa < tolleranzaGradi && scartoDeflessione < tolleranzaGradi && scartoGamma < tolleranzaGamma,
            $"{stessaAmmissibilita}/{righe.Length} stessa ammissibilita; scarti max alfa {scartoAlfa:0.0e+0} gradi, delta_e {scartoDeflessione:0.0e+0} gradi, gamma {scartoGamma:0.0e+0} rad");
    }

    /// <summary>numpy.linspace(inizio, fine, n).</summary>
    private static double[] Griglia(double inizio, double fine, int n)
        => [.. Enumerable.Range(0, n).Select(i => i == n - 1 ? fine : inizio + i * (fine - inizio) / (n - 1))];
}

/// <summary>Corrente in quota (Mach e Reynolds dall'ISA) e lettura della polare VSPAERO, senza eseguire OpenVSP.</summary>
internal static class ProveVspAero
{
    /// <summary>Esegue le prove.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("VSPAERO - corrente in quota e lettura della polare");

        #region Corrente asintotica

        CorrenteAsintotica livelloMare = new(30.0, 1.0);
        esito.Verifica("CorrenteAsintotica(Vinf, Rho): a e mu del livello del mare, come prima",
            Math.Abs(livelloMare.Mach - 30.0 / 340.294) < 1e-15 && Math.Abs(livelloMare.Reynolds(0.88) - 1.0 * 30.0 * 0.88 / 1.7894e-5) < 1e-6 && livelloMare.Quota is null,
            $"Mach {livelloMare.Mach:0.000000}, Re(0.88 m) {livelloMare.Reynolds(0.88):0}");

        StatoAtmosfera quota = AtmosferaIsa.Da(2000.0);
        CorrenteAsintotica inQuota = quota.Corrente(30.0);
        CondizioneVolo condizione = new(0.0, 0.0, inQuota, new Punto3D(0.4, 0.0, 0.0));
        double reAtteso = quota.Densita * 30.0 * 0.88 / quota.Viscosita;
        esito.Verifica("StatoAtmosfera.Corrente(V): Mach e Reynolds della quota",
            Math.Abs(condizione.Mach - 30.0 / quota.VelocitaSuono) < 1e-15 && Math.Abs(condizione.Reynolds(0.88) / reAtteso - 1) < 1e-14
            && inQuota.Rho == quota.Densita && inQuota.Quota == 2000.0 && inQuota.Valida().Count == 0,
            $"a {quota.VelocitaSuono:0.000} m/s, Mach {condizione.Mach:0.000000} (livello del mare {30.0 / 340.294:0.000000}), Re(0.88 m) {condizione.Reynolds(0.88):0}");

        #endregion

        #region Script: Mach e ReCref della quota, gruppo sbagliato

        DefinizioneAla ala = new("Ala", 1.31, 0.0, null, 0.25, [new TrattoAla(7.0, 0.45, 0.0, 0.25, 0.0, 0.0, null)], new Punto3D(0, 0, 0), 0.0, true);
        DefinizioneAla orizzontale = new("Orizzontale", 0.88, 0.0, null, 0.25, [new TrattoAla(1.39, 0.45, 0.0, 0.25, 0.0, 0.0, null)],
            new Punto3D(6.6, 0, 1.5), 0.0, true, 0.0, [new SuperficieMobile("Equilibratore", TipoSuperficieMobile.Elevator, 0.0, 1.0, 0.65, 0.65, 0.0, 0.0)]);
        DefinizioneAla[] superfici = [ala, orizzontale];
        string cartella = Path.Combine(Path.GetTempPath(), "AirCoDe", "Prove");
        ScriptPolareVspAero script = ScrittoreScriptVspAero.ScriviPolare(superfici, condizione, -2, 12, 8, [-10, 0], null, cartella, nomeFile: "prova");
        /* Stesso formato di ScrittoreScriptVsp.Numero (interno): "R", cultura invariante. */
        string mach = condizione.Mach.ToString("R", CultureInfo.InvariantCulture), re = condizione.Reynolds(script.Riferimenti.Cref).ToString("R", CultureInfo.InvariantCulture);
        esito.Verifica("script: MachStart e ReCref della quota", script.Testo.Contains($"ingressoMachStart( 1, {mach} )") && script.Testo.Contains($"ingressoReCref( 1, {re} )"),
            $"MachStart {mach}, ReCref {re}, cref {script.Riferimenti.Cref:0.####} m");

        /* Muovere l'equilibratore non cambia lo sweep: stesso script, la polare calcolata resta valida. L'incidenza nemmeno. */
        DefinizioneAla mosso = orizzontale with { SuperficiMobili = [.. orizzontale.Mobili.Select(m => m with { DeflessioneGradi = -3.5 })] };
        string conMosso = ScrittoreScriptVspAero.ScriviPolare([ala, mosso], condizione with { IncidenzaGradi = 4.1 }, -2, 12, 8, [-10, 0], null, cartella, nomeFile: "prova").Testo;
        string senzaSweep = ScrittoreScriptVspAero.ScriviPolare([ala, mosso], condizione, -2, 12, 8, [], null, cartella, nomeFile: "prova").Testo;
        esito.Verifica("script della polare: uguale muovendo l'equilibratore, che senza sweep invece conta",
            conMosso == script.Testo && senzaSweep.Contains("-3.5"), $"{conMosso.Length} caratteri");

        string messaggio = "";
        try { ScrittoreScriptVspAero.ScriviPolare(superfici, condizione, -2, 12, 8, [-10, 0], "Sbagliato", cartella); }
        catch (ArgumentException eccezione) { messaggio = eccezione.Message; }
        esito.Verifica("script: gruppo di comando inesistente rifiutato", messaggio.Contains("Sbagliato"), messaggio);

        #endregion

        #region Lettura della polare

        /* Uscita come la stampa vspscript (con lo spazio iniziale che Print aggiunge), 2 deflessioni x 2 alfa. */
        string[] righe =
        [
            " AIRCODE;REF;12.32;14;0.88;0.4;0;0",
            " AIRCODE;POLAR;-10;0.0e+00;1.0e-01;1.7e-02;1.0e-03;1.8e-02;3.0e-01",
            " AIRCODE;POLAR;-10;8.0e+00;9.0e-01;2.0e-02;2.0e-02;4.0e-02;-1.0e-01",
            " AIRCODE;POLAR;0;0.0e+00;1.5e-01;1.7e-02;1.0e-03;1.8e-02;-2.0e-01",
            " AIRCODE;POLAR;0;8.0e+00;9.5e-01;2.0e-02;2.2e-02;4.2e-02;-6.0e-01",
            " AIRCODE;DERIV;0;0.0e+00;X_np;8.0e-01",
            " AIRCODE;DERIV;0;0.0e+00;SM;4.5454545e-01",
        ];
        string buona = string.Join("\n", righe);
        PolareVspAero? polare = PolareVspAero.Leggi(buona, out IReadOnlyList<string> problemi);
        TabellaAerodinamica? tabella = polare?.Tabella();
        CoefficientiAerodinamici? meta = tabella?.Coefficienti(4.0, -5.0);
        esito.Verifica("Leggi: polare, derivate e tabella",
            polare is not null && problemi.Count == 0 && polare.Righe.Count == 4 && polare.Derivate.Count == 1
            && polare.Derivate[0].PuntoNeutroX == 0.8 && tabella is not null && Math.Abs(meta!.Value.CL - (0.1 + 0.9 + 0.15 + 0.95) / 4) < 1e-12
            && tabella.CordaRiferimento == 0.88 && tabella.SuperficieRiferimento == 12.32,
            polare is null ? string.Join(" | ", problemi) : $"{polare}; tabella al centro della cella CL {meta?.CL:0.0000}, Cm {meta?.Cm:0.0000}");

        /* Completa: tutti i punti chiesti e la resistenza parassita; altrimenti il risultato non si salva su disco. */
        PolareVspAero? conParassita = PolareVspAero.Leggi(buona + "\n AIRCODE;PARASITE;Wing;31.7;1;0.1;1;2000000;0;0.003;1;0.009;Ala\n AIRCODE;PARASITE_FC;1.225;288.15;30;0.088;12.32;0.009", out _);
        PolareVspAero? bucata = PolareVspAero.Leggi(string.Join("\n", righe.Select(riga => riga.Replace(";0;8.0e+00;9.5e-01", ";0;8.0e+00;nan"))), out _);
        esito.Verifica("polare completa: si riconosce, e una con un punto mancante o senza resistenza parassita no",
            conParassita is not null && conParassita.Completa(2, 2, false) && !conParassita.Completa(2, 3, false) && !conParassita.Completa(3, 2, false)
            && !conParassita.Completa(2, 2, true) && polare is not null && !polare.Completa(2, 2, false)
            && bucata is not null && bucata.Righe.Count == 3 && !(bucata with { Parassita = conParassita.Parassita }).Completa(2, 2, false),
            conParassita?.Parassita is null ? "resistenza parassita non letta" : $"{conParassita.Righe.Count} punti");

        /* Gruppo non trovato: le righe POLAR ci sono, ma le deflessioni non sono state applicate. */
        string conErrore = buona.Replace(righe[0], righe[0] + "\n ERRORE AirCoDe: gruppo di comando Equilibratore non trovato. ");
        PolareVspAero? rifiutata = PolareVspAero.Leggi(conErrore, out IReadOnlyList<string> problemiErrore);
        esito.Verifica("Leggi: righe ERRORE AirCoDe -> nessuna polare", rifiutata is null && problemiErrore.Count == 1 && problemiErrore[0].Contains("non trovato"),
            string.Join(" | ", problemiErrore));

        PolareVspAero? senzaRef = PolareVspAero.Leggi(buona.Replace(righe[0], ""), out IReadOnlyList<string> problemiRef);
        esito.Verifica("Leggi: senza riga REF -> nessuna polare", senzaRef is null && problemiRef.Count == 1, string.Join(" | ", problemiRef));

        PolareVspAero? unaDeflessione = PolareVspAero.Leggi(string.Join("\n", righe.Take(3)), out _);
        esito.Verifica("tabella: una sola deflessione segnalata", unaDeflessione is not null && unaDeflessione.ValidaTabella().Count == 1,
            unaDeflessione?.ValidaTabella().FirstOrDefault() ?? "polare non letta");

        #endregion
    }
}

/// <summary>Fusoliera (sezioni, validazione, grandezze), script OpenVSP e resistenza parassita, senza eseguire OpenVSP.</summary>
internal static class ProveFusoliera
{
    /// <summary>Esegue le prove.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Fusoliera - sezioni, grandezze, script, resistenza parassita");

        #region Sezione: misure e regole di OpenVSP

        /* Ellisse 0.62 x 1.05 con centro (0.05, 0.3), 64 punti, partenza dall'alto e verso antiorario:
           l'opposto di quello che vuole OpenVSP. Area del poligono inscritto: (M/2) sin(2 pi / M) a b. */
        const int M = 64;
        double a = 0.31, b = 0.525;
        List<Punto2D> ellisse = [.. Enumerable.Range(0, M + 1).Select(k => new Punto2D(0.05 + a * Math.Cos(Math.PI / 2 + 2 * Math.PI * k / M), 0.3 + b * Math.Sin(Math.PI / 2 + 2 * Math.PI * k / M)))];
        SezioneFusoliera sezione = new(1.0, ellisse);
        double areaPoligono = M / 2.0 * Math.Sin(2 * Math.PI / M) * a * b;
        esito.Verifica("sezione ellittica: larghezza, altezza, area, centro",
            Math.Abs(sezione.Larghezza - 0.62) < 1e-12 && Math.Abs(sezione.Altezza - 1.05) < 1e-12 && Math.Abs(sezione.Area - areaPoligono) < 1e-12
            && Math.Abs(sezione.Centro.X - 0.05) < 1e-12 && Math.Abs(sezione.Centro.Y - 0.3) < 1e-12 && sezione.Valida().Count == 0,
            $"W {sezione.Larghezza:0.######}, H {sezione.Altezza:0.######}, A {sezione.Area:0.######} (poligono {areaPoligono:0.######}, ellisse {Math.PI * a * b:0.######})");

        (Punto2D centro, IReadOnlyList<Punto2D> punti) = sezione.PuntiPerOpenVsp();
        esito.Verifica("PuntiPerOpenVsp: centrati, dal punto destro verso il basso, chiusi",
            Math.Abs(punti[0].X - a) < 1e-12 && Math.Abs(punti[0].Y) < 1e-12 && punti[1].Y < 0 && punti[0] == punti[^1]
            && Math.Abs(punti.Max(p => p.X) + punti.Min(p => p.X)) < 1e-12 && Math.Abs(punti.Max(p => p.Y) + punti.Min(p => p.Y)) < 1e-12 && centro == sezione.Centro,
            $"{punti.Count} punti, primo ({punti[0].X:0.###}, {punti[0].Y:0.###}), secondo ({punti[1].X:0.###}, {punti[1].Y:0.###}), centro ({centro.X:0.###}, {centro.Y:0.###})");

        SezioneFusoliera aperta = new(1.0, ellisse.Take(M - 3).ToList());
        esito.Verifica("sezione aperta rifiutata", aperta.Valida().Count == 1 && aperta.Valida()[0].Contains("chiuso"), aperta.Valida().FirstOrDefault() ?? "");

        #endregion

        #region Fusoliera: validazione e grandezze

        DefinizioneFusoliera ellissoide = Ellissoide(7.38, 0.62, 1.05, 25, 48);
        CaratteristicheFusoliera c = CaratteristicheFusoliera.Calcola(ellissoide);
        /* Superficie dell'ellissoide di semiassi 3.69, 0.31, 0.525: 15.5368 m2 (integrazione numerica
           2000 x 2000 della parametrizzazione, scratchpad fase-b/vsp2/ProvaFusoliera); OpenVSP sulla sua
           tassellazione: 15.4915 m2 (ParasiteDrag, 21 dic 2026). Snellezza 7.38 / sqrt(0.62 * 1.05). */
        double snellezza = 7.38 / Math.Sqrt(0.62 * 1.05);
        esito.Verifica("ellissoide 7.38 x 0.62 x 1.05: valida, misure, snellezza, Swet",
            ellissoide.Valida().Count == 0 && Math.Abs(c.LarghezzaMassima - 0.62) < 1e-9 && Math.Abs(c.AltezzaMassima - 1.05) < 1e-9
            && Math.Abs(c.Snellezza / snellezza - 1) < 0.01 && Math.Abs(c.SuperficieBagnataStimata / 15.5368 - 1) < 0.005,
            $"{c}; L/d esatta {snellezza:0.###}, Swet esatta 15.5368 m2");

        DefinizioneFusoliera disordinata = ellissoide with { Sezioni = [ellissoide.Sezioni[0], ellissoide.Sezioni[2], ellissoide.Sezioni[1], .. ellissoide.Sezioni.Skip(3)] };
        DefinizioneFusoliera corta = ellissoide with { Lunghezza = 7.0 };
        DefinizioneFusoliera puntiSoli = ellissoide with { Sezioni = [.. ellissoide.Sezioni.Select(s => new SezioneFusoliera(s.Stazione, [new Punto2D(0, 0)]))] };
        esito.Verifica("fusoliera: stazioni non crescenti, coda fuori dalla lunghezza, solo punti rifiutate",
            disordinata.Valida().Any(p => p.Contains("crescere")) && corta.Valida().Any(p => p.Contains("coda")) && puntiSoli.Valida().Any(p => p.Contains("volume")),
            string.Join(" | ", disordinata.Valida().Concat(corta.Valida()).Concat(puntiSoli.Valida())));

        #endregion

        #region Script della polare con la fusoliera

        DefinizioneAla ala = new("Ala", 1.31, 0.0, null, 0.25, [new TrattoAla(7.0, 0.45, 0.0, 0.25, 0.0, 0.0, null)], new Punto3D(0, 0, 0), 0.0, true);
        CondizioneVolo inQuota = new(0, 0, AtmosferaIsa.Da(2000).Corrente(30.0), new Punto3D(0.4, 0, 0));
        CondizioneVolo senzaQuota = new(0, 0, new CorrenteAsintotica(30.0, 1.225), new Punto3D(0.4, 0, 0));
        string cartella = Path.Combine(Path.GetTempPath(), "AirCoDe", "Prove");
        string sottile = ScrittoreScriptVspAero.ScriviPolare([ala], inQuota, 0, 4, 2, [], null, cartella, nomeFile: "f", fusoliera: ellissoide).Testo;
        string livelloMare = ScrittoreScriptVspAero.ScriviPolare([ala], senzaQuota, 0, 4, 2, [], null, cartella, nomeFile: "f", fusoliera: ellissoide).Testo;
        int inserite = sottile.Split('\n').Count(r => r.Contains("InsertXSec( fusoliera"));
        esito.Verifica("script: FUSELAGE con 25 sezioni (20 InsertXSec), FUSE_FREE, nascosta, Density 0, ParasiteDrag in SI",
            sottile.Contains("AddGeom( \"FUSELAGE\"") && inserite == 20 && sottile.Contains("FUSE_FREE") && sottile.Contains("SetSetFlag( fusoliera, SET_SHOWN, false )")
            && sottile.Contains("\"Density\", \"Mass_Props\", 0 )") && sottile.Contains("\"LengthUnit\", {LEN_M}") && sottile.Contains("\"VelocityUnit\", {V_UNIT_M_S}")
            && sottile.Contains("\"GeomSet\", {SET_ALL}") && sottile.Contains("ATMOS_TYPE_US_STANDARD_1976") && sottile.Contains("\"Altitude\", {2000}")
            && sottile.Contains("\"Sref\", {12.32"),
            $"{inserite} InsertXSec, {sottile.Split('\n').Count(r => r.Contains("ChangeXSecShape") && r.Contains("XS_FILE_FUSE"))} sezioni XS_FILE_FUSE, {sottile.Split('\n').Count(r => r.Contains("XS_POINT"))} punte");
        double temperatura = 340.294 * 340.294 / (1.4 * 287.05287);
        esito.Verifica("script: fusoliera fuori da VSPAERO (GeomSet SET_NONE) e atmosfera manuale senza quota",
            livelloMare.Split('\n').Count(r => r.Contains("\"GeomSet\", {SET_NONE}")) == 2 && !livelloMare.Contains("\"GeomSet\", {SET_NOT_SHOWN}")
            && livelloMare.Contains("ATMOS_TYPE_MANUAL_R_T") && livelloMare.Contains("\"Density\", {1.225}")
            && livelloMare.Contains($"\"Temperature\", {{{temperatura.ToString("R", CultureInfo.InvariantCulture)}}}"),
            $"T da a = 340.294 m/s: {temperatura:0.####} K");

        CondizioneVolo rhoData = inQuota with { Corrente = inQuota.Corrente with { Rho = 1.1 } };
        string conRho = ScrittoreScriptVspAero.ScriviPolare([ala], rhoData, 0, 4, 2, [], null, cartella, nomeFile: "f", fusoliera: ellissoide).Testo;
        esito.Verifica("script: quota e Rho insieme, ParasiteDrag usa la stessa Rho di VSPAERO",
            conRho.Contains("\"Density\", {1.1}") && !conRho.Contains("ATMOS_TYPE_US_STANDARD_1976") && conRho.Contains("ingressoRho( 1, 1.1 )"), "1.1 kg/m3");
        string senzaFusoliera = ScrittoreScriptVspAero.ScriviPolare([ala], inQuota, 0, 4, 2, [], null, cartella, nomeFile: "f").Testo;
        esito.Verifica("script: superfici da sole (SET_SHOWN) prima di tutto il modello, solo con la fusoliera",
            sottile.IndexOf("AIRCODE;PARASITE_ALONE;") is int primaRiga && primaRiga > 0 && primaRiga < sottile.IndexOf("AIRCODE;PARASITE;")
            && sottile.Contains("\"GeomSet\", {SET_SHOWN}") && !senzaFusoliera.Contains("PARASITE_ALONE") && senzaFusoliera.Contains("AIRCODE;PARASITE;"), "2 analisi / 1");

        string messaggio = "";
        try { ScrittoreScriptVspAero.ScriviPolare([ala], inQuota, 0, 4, 2, [], null, cartella, fusoliera: ellissoide with { Nome = "ala" }); }
        catch (ArgumentException eccezione) { messaggio = eccezione.Message; }
        esito.Verifica("script: fusoliera con il nome di una superficie rifiutata", messaggio.Contains("nomi devono essere diversi"), messaggio);

        #endregion

        #region Lettura della resistenza parassita e tabella con DeltaCD0

        string[] righe =
        [
            " AIRCODE;REF;12.32;14;0.88;0.4;0;0",
            " AIRCODE;POLAR;-10;0.0e+00;1.0e-01;1.7e-02;1.0e-03;1.8e-02;3.0e-01",
            " AIRCODE;POLAR;-10;8.0e+00;9.0e-01;2.0e-02;2.0e-02;4.0e-02;-1.0e-01",
            " AIRCODE;POLAR;0;0.0e+00;1.5e-01;1.7e-02;1.0e-03;1.8e-02;-2.0e-01",
            " AIRCODE;POLAR;0;8.0e+00;9.5e-01;2.0e-02;2.2e-02;4.2e-02;-6.0e-01",
            " AIRCODE;PARASITE;Wing;2.3433e+01;9.5e-01;1.0e-01;1.206e+00;1.662e+06;0;4.073e-03;1;9.343e-03;Ala",
            " AIRCODE;PARASITE;Fuselage;1.1268e+01;7.383e+00;9.203e+00;1.063e+00;1.292e+07;0;2.884e-03;1;2.803e-03;Fus;oliera",
            " AIRCODE;PARASITE_FC;1.00647;275.15;30;0.0902;12.32;1.2146e-02",
        ];
        PolareVspAero? polare = PolareVspAero.Leggi(string.Join("\n", righe), out IReadOnlyList<string> problemi);
        ResistenzaParassitaVsp? parassita = polare?.Parassita;
        TabellaAerodinamica? tabella = parassita is null ? null : polare!.Tabella(parassita.CDCorpi);
        double differenza = tabella is null ? double.NaN : tabella.Coefficienti(4.0, -5.0).CD - polare!.Tabella().Coefficienti(4.0, -5.0).CD;
        esito.Verifica("Leggi: resistenza parassita per componente, solo il corpo nella tabella",
            parassita is not null && parassita.Voci.Count == 2 && parassita.Voci[1].Nome == "Fus;oliera" && !parassita.Voci[1].SuperficiePortante
            && Math.Abs(parassita.CDCorpi - 2.803e-3) < 1e-15 && Math.Abs(parassita.CDSuperficiPortanti - 9.343e-3) < 1e-15 && Math.Abs(differenza - 2.803e-3) < 1e-12,
            parassita is null ? string.Join(" | ", problemi) : $"{parassita}; CD della tabella +{differenza:0.000000}");

        /* Numeri veri di OpenVSP (21 dic 2026): ala da sola Swet 25.006 m2, CD 0.0099707; con la fusoliera 23.433 e 0.0093434. */
        string sola = " AIRCODE;PARASITE_ALONE;Wing;2.500610594348e+01;9.5e-01;1.0e-01;1.206e+00;1.662e+06;0;4.073e-03;1;9.970655714078e-03;Ala";
        PolareVspAero? completa = PolareVspAero.Leggi(string.Join("\n", righe.Append(sola)), out _);
        double frazione = completa?.Parassita?.FrazioneNascosta ?? double.NaN;
        esito.Verifica("attrito dell'ala dentro la fusoliera: tolto dal CD0 aggiunto",
            Math.Abs(frazione - (1 - 9.343e-3 / 9.970655714078e-3)) < 1e-12 && Math.Abs(completa!.CD0Aggiunto - (2.803e-3 - frazione * 1.7e-2)) < 1e-12,
            $"{frazione * 100:0.0}% dell'ala (Swet {(1 - 23.433 / 25.006) * 100:0.0}%), CD0 aggiunto {completa?.CD0Aggiunto:0.000000}");
        esito.Verifica("senza il calcolo delle sole superfici, o con altre superfici: nessuna correzione",
            polare!.CDNascosto == 0.0 && Math.Abs(polare.CD0Aggiunto - 2.803e-3) < 1e-15
            && PolareVspAero.Leggi(string.Join("\n", righe.Append(sola.Replace(";Ala", ";Altra"))), out _)!.CDNascosto == 0.0, "0");
        PolareVspAero? senzaCorpo = PolareVspAero.Leggi(string.Join("\n", righe.Where(r => !r.Contains(";Fuselage;")).Append(sola)), out _);
        esito.Verifica("resistenza della fusoliera mancante: niente CD0 negativo",
            senzaCorpo is not null && senzaCorpo.CDNascosto == 0.0 && senzaCorpo.CD0Aggiunto == 0.0, $"{senzaCorpo?.CD0Aggiunto}");
        PolareVspAero? conNan = PolareVspAero.Leggi(string.Join("\n", righe).Replace("2.803e-03;Fus", "nan;Fus"), out _);
        esito.Verifica("componente con valori non numerici: contato, non taciuto",
            conNan?.Parassita is { RigheScartate: 1, Voci.Count: 1 }, $"{conNan?.Parassita?.RigheScartate} riga");
        /* Wind Frame scrive il baricentro in assi OpenVSP, Body ed Earth Frame lo riportano in assi Rhino. */
        var baricentroRhino = new Punto3D(0.12, 2.345, -0.08);
        Punto3D poloVsp = AirCoDe.Aeronautica.Riferimenti.TerneVelivolo.DaRhinoAVsp(baricentroRhino);
        esito.Verifica("terne: il baricentro del Wind Frame torna nello stesso punto per Body ed Earth Frame",
            AirCoDe.Aeronautica.Riferimenti.TerneVelivolo.DaVspARhino(poloVsp) == baricentroRhino && poloVsp == new Punto3D(2.345, -0.12, -0.08), "Rhino -> OpenVSP -> Rhino");
        esito.Verifica("la tabella porta il baricentro della polare", polare.Tabella(0.001).ConDeltaCD0(0.002).AscissaPolo == 0.4, "x_G 0.4 m");

        PolareVspAero? senza = PolareVspAero.Leggi(string.Join("\n", righe.Take(5)), out _);
        esito.Verifica("Leggi: senza righe PARASITE la polare resta, Parassita null", senza is not null && senza.Parassita is null, senza?.ToString() ?? "polare non letta");

        #endregion
    }

    /// <summary>Ellissoide a sezioni ellittiche (stazioni a coseno, punte ai due estremi), centrato sull'asse.</summary>
    private static DefinizioneFusoliera Ellissoide(double l, double w, double h, int n, int m)
    {
        List<SezioneFusoliera> sezioni = [];
        for (int i = 0; i < n; i++)
        {
            double x = i == n - 1 ? l : l / 2.0 * (1 - Math.Cos(Math.PI * i / (n - 1)));
            double s = Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * x / l - 1, 2)));
            sezioni.Add(i == 0 || i == n - 1
                ? new SezioneFusoliera(x, [new Punto2D(0, 0)])
                : new SezioneFusoliera(x, [.. Enumerable.Range(0, m + 1).Select(k => new Punto2D(w / 2 * s * Math.Cos(2 * Math.PI * k / m), h / 2 * s * Math.Sin(2 * Math.PI * k / m)))]));
        }
        return new DefinizioneFusoliera("Fusoliera", new Punto3D(-1.5, 0, 0), l, sezioni);
    }
}
