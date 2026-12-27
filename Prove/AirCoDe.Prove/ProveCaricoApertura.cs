using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Prove del carico in apertura: separazione per superficie, fusione delle strisce ai bordi delle
/// superfici mobili, forze dalle strisce.
/// </summary>
/// <remarks>
/// Strisce vere: calcolo VSPAERO del 22 dic 2026 sull'ala dell'utente (semiala destra, 24 strisce,
/// alettone da 60 a 95%, cerniera al 75%, alfa 4.1, S 15.7378 m2, CLtot 0.471766, CDtot 0.0194795),
/// copiate dal file .lod.
/// </remarks>
internal static class ProveCaricoApertura
{
    #region Dati del calcolo vero di VSPAERO

    private const double Superficie = 15.7378, CLtot = 0.471766, CDtot = 0.0194795;

    /// <summary>Corda dell'ala del calcolo: 6.75 m da 1.72 a 0.58, poi 0.28 m da 0.58 a 0.18.</summary>
    private static double Corda(double y)
    {
        y = Math.Abs(y);
        return y <= 6.75 ? 1.72 + (0.58 - 1.72) * y / 6.75 : 0.58 + (0.18 - 0.58) * (y - 6.75) / 0.28;
    }

    private static readonly StazioneCarico[] SemialaDestra =
    [
        new(0.14674, 0.43142, 0.00762, 1, 4.2360, -0.0296, 0.29348, 0.49751, 0.02024),
        new(0.44022, 0.44073, 0.00741, 1, 4.1886, -0.0288, 0.29348, 0.48296, 0.02014),
        new(0.73370, 0.44864, 0.00718, 1, 4.1412, -0.0279, 0.29348, 0.46842, 0.02002),
        new(1.02717, 0.45554, 0.00698, 1, 4.0938, -0.0271, 0.29348, 0.45387, 0.01991),
        new(1.32065, 0.46190, 0.00663, 1, 4.0464, -0.0263, 0.29348, 0.43932, 0.01967),
        new(1.61413, 0.46735, 0.00648, 1, 3.9989, -0.0255, 0.29348, 0.42478, 0.01961),
        new(1.90761, 0.47222, 0.00616, 1, 3.9515, -0.0246, 0.29348, 0.41023, 0.01940),
        new(2.20109, 0.47647, 0.00594, 1, 3.9041, -0.0238, 0.29348, 0.39569, 0.01927),
        new(2.49457, 0.48085, 0.00556, 1, 3.8567, -0.0230, 0.29348, 0.38114, 0.01900),
        new(2.78804, 0.48456, 0.00543, 1, 3.8093, -0.0222, 0.29348, 0.36659, 0.01898),
        new(3.08152, 0.48792, 0.00523, 1, 3.7619, -0.0213, 0.29348, 0.35205, 0.01887),
        new(3.37500, 0.49100, 0.00507, 1, 3.7145, -0.0205, 0.29348, 0.33750, 0.01883),
        new(3.66848, 0.49447, 0.00505, 1, 3.6671, -0.0197, 0.29348, 0.32295, 0.01892),
        new(3.96196, 0.49774, 0.00506, 1, 3.6196, -0.0188, 0.29348, 0.30841, 0.01905),
        new(4.16335, 0.11475, 0.00933, 1, 3.5871, -0.0183, 0.10930, 0.02307, 0.06231),
        new(4.31009, 0.78020, 0.00666, 1, 3.5634, -0.0179, 0.18553, 0.18441, 0.02075),
        new(4.54891, 0.49871, 0.00466, 1, 3.5248, -0.0172, 0.29348, 0.27931, 0.01887),
        new(4.84239, 0.49890, 0.00461, 1, 3.4774, -0.0164, 0.29348, 0.26477, 0.01895),
        new(5.13587, 0.49750, 0.00451, 1, 3.4300, -0.0155, 0.29348, 0.25022, 0.01897),
        new(5.42935, 0.49405, 0.00471, 1, 3.3826, -0.0147, 0.29348, 0.23568, 0.01928),
        new(5.72283, 0.48805, 0.00533, 1, 3.3351, -0.0139, 0.29348, 0.22113, 0.02002),
        new(6.01630, 0.47619, 0.00561, 1, 3.2877, -0.0131, 0.29348, 0.20658, 0.02039),
        new(6.30978, 0.45551, 0.00641, 1, 3.2403, -0.0122, 0.29348, 0.19204, 0.02125),
        new(6.56751, 0.55013, 0.01252, 1, 3.1987, -0.0115, 0.21950, 0.13425, 0.02731),
        new(6.71425, -0.06719, -0.01554, 1, 3.1750, -0.0111, 0.07150, 0.00870, 0.02471),
        new(6.82000, 0.39694, 0.00416, 1, 3.1476, -0.0106, 0.14000, 0.06720, 0.01947),
        new(6.96000, 0.51183, -0.00253, 1, 3.1044, -0.0098, 0.14000, 0.03920, 0.01465),
    ];

    #endregion

    #region Prove di fusione ai bordi, forze e lettura dell'uscita

    /// <summary>Esegue le prove del carico in apertura.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Carico in apertura: bordi delle superfici mobili e forze");

        StazioneCarico[] intera = [.. SemialaDestra.Select(striscia => striscia with { Y = -striscia.Y }).Reverse(), .. SemialaDestra];
        RisultatoCaricoApertura vero = new(CLtot, intera, 0.8815);
        double[] bordi = [0.60 * 7.03, -0.60 * 7.03, 0.95 * 7.03, -0.95 * 7.03];

        #region Disegno leggibile

        /* Deriva vera a 25 gradi di derapata, 27 dic 2026: la prima striscia, dove tocca il piano di coda, vale quasi sette volte le vicine.
           Disegnata dieci volte piu grande dell'ala usciva dal foglio: 63 metri. */
        double[] deriva = [6.75, 1.03, 0.93, 0.92, 0.94, 0.95, 0.97, 0.98, 0.99, 0.99, 1.00, 1.00, 0.98, 0.98, 0.96, 0.95, 0.93, 0.91, 0.88, 0.85, 0.81, 0.77, 0.71, 0.65, 0.58, 0.60, 0.60, 0.50, 0.52, 0.47, 0.36, 0.62];
        double tipico = CaricoApertura.CaricoTipico(deriva), massimoDisegnato = CaricoApertura.CaricoMassimoDisegnato(deriva);
        esito.Verifica("striscia fuori scala: non decide il carico tipico ed e l'unica tagliata",
            tipico is > 0.9 and < 1.1 && deriva.Count(carico => carico > massimoDisegnato) == 1, $"tipico {tipico:0.00}, si disegna fino a {massimoDisegnato:0.00}");
        esito.Verifica("deriva carica come l'ala: si disegna alla scala dell'ala", CaricoApertura.Ingrandimento(10.0, tipico, 1.0, 1.3) == 1.0, $"x{CaricoApertura.Ingrandimento(10.0, tipico, 1.0, 1.3)}");
        double medio = CaricoApertura.Ingrandimento(10.0, 0.4, 1.0, 3.1);
        esito.Verifica("coda poco carica: resta l'ingrandimento chiesto; a meta strada il disegno arriva a mezza apertura, non oltre",
            CaricoApertura.Ingrandimento(10.0, 0.05, 1.0, 3.1) == 10.0 && medio * 0.4 is > 1.4 and <= 1.55, $"x{medio}");
        esito.Verifica("ingrandimento chiesto sotto 1 o carico nullo: non si tocca",
            CaricoApertura.Ingrandimento(0.5, tipico, 1.0, 1.3) == 0.5 && CaricoApertura.Ingrandimento(10.0, 0.0, 1.0, 1.3) == 10.0, "");
        double[] ala = [.. intera.Select(striscia => striscia.Cl * Corda(striscia.Y) / 1.25)], quasiNulla = [0.0, 0.001, 0.0, 0.05, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0];
        esito.Verifica("ala normale e deriva scarica: nessuna striscia tagliata",
            ala.All(carico => Math.Abs(carico) <= CaricoApertura.CaricoMassimoDisegnato(ala)) && quasiNulla.All(carico => carico <= CaricoApertura.CaricoMassimoDisegnato(quasiNulla))
            && CaricoApertura.CaricoTipico([]) == 0.0, $"ala {ala.Max():0.00} su {CaricoApertura.CaricoMassimoDisegnato(ala):0.00}");

        #endregion

        #region Calcolo vero, alettone non allineato alle strisce

        esito.Verifica("strisce troncate riconosciute: una per bordo", vero.StrisceTroncate(Corda) == 4, $"{vero.StrisceTroncate(Corda)}");

        RisultatoCaricoApertura fusa = vero.ConBordiUniti(bordi, Corda);
        esito.Verifica("quattro coppie fuse, nessuna striscia troncata rimasta",
            fusa.Stazioni.Count == intera.Length - 4 && fusa.StrisceTroncate(Corda) == 0, $"{intera.Length} -> {fusa.Stazioni.Count} strisce");

        /* Il disegno usa cl per la corda VERA alla stazione: e quello che deve stare sulla curva. */
        foreach (double bordo in bordi)
        {
            int i = Enumerable.Range(0, fusa.Stazioni.Count).MinBy(k => Math.Abs(fusa.Stazioni[k].Y - bordo));
            double Carico(int k) => fusa.Stazioni[k].Cl * Corda(fusa.Stazioni[k].Y);
            double basso = Math.Min(Carico(i - 1), Carico(i + 1)), alto = Math.Max(Carico(i - 1), Carico(i + 1));
            esito.Verifica($"bordo Y {bordo:0.000}: cl*c fuso fra le strisce vicine", Carico(i) >= basso && Carico(i) <= alto,
                $"{basso:0.000} <= {Carico(i):0.000} <= {alto:0.000}");
        }

        double ultimo = double.PositiveInfinity;
        bool decrescente = true;
        foreach (StazioneCarico striscia in fusa.Stazioni.Where(stazione => stazione.Y > 0))
        {
            decrescente &= striscia.Cl * Corda(striscia.Y) < ultimo;
            ultimo = striscia.Cl * Corda(striscia.Y);
        }
        esito.Verifica("alettone a zero: il carico scende dalla radice all'estremita senza salti", decrescente, "monotono");

        (double Portanza, double ResistenzaIndotta, double Resistenza) prima = vero.Forze(737.5)!.Value, dopo = fusa.Forze(737.5)!.Value;
        esito.Verifica("L, Di, D conservate", Math.Abs(prima.Portanza - dopo.Portanza) < 1e-9 && Math.Abs(prima.ResistenzaIndotta - dopo.ResistenzaIndotta) < 1e-9
            && Math.Abs(prima.Resistenza - dopo.Resistenza) < 1e-9, $"L {dopo.Portanza:0.00} N, D {dopo.Resistenza:0.00} N");
        esito.Verifica("L e D delle strisce = CLtot e CDtot della polare",
            Math.Abs(dopo.Portanza / (737.5 * Superficie) - CLtot) < 1e-4 && Math.Abs(dopo.Resistenza / (737.5 * Superficie) - CDtot) < 1e-5,
            $"CL {dopo.Portanza / (737.5 * Superficie):0.00000}, CD {dopo.Resistenza / (737.5 * Superficie):0.000000}");

        double integrato = CaricoApertura.CoefficienteIntegrato([.. fusa.Stazioni.Select(striscia => (striscia.Y, striscia.Cl * Corda(striscia.Y)))], 0.0, Superficie);
        esito.Verifica("integrale della curva disegnata = CLtot", Math.Abs(integrato / CLtot - 1) < 2e-3, $"{integrato:0.00000}");

        #endregion

        #region Casi costruiti: bordo comune, gradino vero, bordo allineato, piu superfici

        /* Corda 1 m, strisce larghe 0.3; carico vero 0.5 fuori e 0.8 sul flap (Y 0.7-1.4), poi alettone (1.4-2). */
        double Uno(double y) => 1.0;
        RisultatoCaricoApertura deflesso = new(0.6,
        [
            new(0.15, 0.50, 0.01, 1, 0, 0, 0.3, 0.3, 0.02),
            new(0.45, 0.50, 0.01, 1, 0, 0, 0.3, 0.3, 0.02),
            new(0.65, 0.10, 0.01, 1, 0, 0, 0.1, 0.02, 0.02),
            new(0.80, 0.92, 0.01, 1, 0, 0, 0.2, 0.2, 0.02),
            new(1.05, 0.80, 0.01, 1, 0, 0, 0.3, 0.3, 0.02),
            new(1.30, 0.80, 0.01, 1, 0, 0, 0.2, 0.2, 0.02),
            new(1.45, 0.60, 0.01, 1, 0, 0, 0.1, 0.1, 0.02),
            new(1.65, 0.60, 0.01, 1, 0, 0, 0.3, 0.3, 0.02),
            new(0.70, 0.20, 0.01, 2, 0, 0, 0.3, 0.3, 0.02),
        ], 1.0);
        RisultatoCaricoApertura flap = deflesso.DelFoglio(1);
        esito.Verifica("DelFoglio separa le superfici", flap.Stazioni.Count == 8 && deflesso.DelFoglio(2).Stazioni.Count == 1, $"{flap.Stazioni.Count} + 1");

        RisultatoCaricoApertura flapFuso = flap.ConBordiUniti([0.7, 1.4, 1.4], Uno);
        StazioneCarico alBordo = flapFuso.Stazioni[2];
        esito.Verifica("flap deflesso: al bordo carico intermedio, larghezza e area vere",
            flapFuso.Stazioni.Count == 7 && Math.Abs(alBordo.Cl - (0.10 * 0.02 + 0.92 * 0.2) / 0.3) < 1e-12 && Math.Abs(alBordo.Area - 0.3) < 1e-12 && Math.Abs(alBordo.Y - 0.75) < 1e-12,
            $"cl {alBordo.Cl:0.000} fra 0.500 e 0.800");
        esito.Verifica("bordo comune flap-alettone allineato: il gradino vero resta", flapFuso.Stazioni[4].Cl == 0.80 && flapFuso.Stazioni[5].Cl == 0.60, "0.80 | 0.60");
        esito.Verifica("bordo lontano dalla striscia troncata: niente fusione, resta segnalata",
            flap.ConBordiUniti([1.0], Uno) is { Stazioni.Count: 8 } lontano && lontano.StrisceTroncate(Uno) == 1, "1 troncata");

        #endregion

        ProvaLarghezzeVere(esito);
        ProvaTrePezzi(esito);
        ProvaCambioTratto(esito);
        ProvaScheggia(esito);
        ProvaSuperfici(esito, deflesso);

        #region Lettura

        RisultatoCaricoApertura vecchio = new(0.479, [new StazioneCarico(1.0, 0.5, 0.01)], null);
        esito.Verifica("uscita vecchia senza fogli: DelFoglio non toglie nulla", vecchio.DelFoglio(1).Stazioni.Count == 1, "1 stazione");
        esito.Verifica("uscita vecchia senza aree: niente forze, niente fusione",
            vecchio.Forze(737.5) is null && vecchio.ConBordiUniti([1.0], Uno).Stazioni.Count == 1 && vecchio.StrisceTroncate(Uno) == 0, "null");

        RisultatoCaricoApertura? letto = LettoreUscitaVspAero.Leggi("AIRCODE;CL;0.493\nAIRCODE;LOAD;4.163;0.115;0.001;1;3.6;-0.01;0.109;0.0231;0.012\nAIRCODE;LOAD;1.0;0.45;0.002\n");
        esito.Verifica("il lettore accetta la riga estesa e la vecchia",
            letto is not null && letto.Stazioni.Count == 2 && letto.Stazioni.Any(striscia => striscia.Foglio == 1 && Math.Abs(striscia.Area - 0.0231) < 1e-12),
            $"{letto?.Stazioni.Count} stazioni");

        #endregion

        ProvaRisultante(esito);
        ProvaMomenti(esito);
    }

    #endregion

    #region Prova dei momenti e dei centri di pressione delle semiali

    /// <summary>Momenti di striscia, centro di pressione di ogni semiala e casi in cui non c'e.</summary>
    private static void ProvaMomenti(Esito esito)
    {
        Punto3D polo = new(2.0, 0.0, 0.1);

        /* Una forza nota in un punto noto: il momento attorno al polo e r x F, per definizione. */
        StazioneCarico Striscia(double x, double y, double cz)
        {
            Vettore3D forza = new(0.02, 0.01, cz);
            return new StazioneCarico(y, cz, 0.01, 1, x, 0.3, 1.0, 1.0, 0.02, forza, new Vettore3D(x - polo.X, y - polo.Y, 0.3 - polo.Z).Vettoriale(forza));
        }

        /* Alettoni deflessi: destra piu carica verso l'estremita, sinistra scarica fuori. */
        RisultatoCaricoApertura ala = new(0.5, [Striscia(2.5, -3.0, 0.1), Striscia(2.3, -1.0, 0.4), Striscia(2.3, 1.0, 0.5), Striscia(2.5, 3.0, 1.0)], 1.0);
        Punto3D? destra = ala.Semiala(destra: true).CentroPressione(polo), sinistra = ala.Semiala(destra: false).CentroPressione(polo);
        esito.Verifica("CP semiala destra: baricentro del suo carico", destra is { } d && Math.Abs(d.Y - 3.5 / 1.5) < 1e-9 && Math.Abs(d.X - (2.3 * 0.5 + 2.5 * 1.0) / 1.5) < 1e-9, $"{destra}");
        esito.Verifica("CP semiala sinistra: dal suo carico, non lo specchio della destra", sinistra is { } s && Math.Abs(s.Y + 0.7 / 0.5) < 1e-9 && Math.Abs(s.X - (2.5 * 0.1 + 2.3 * 0.4) / 0.5) < 1e-9, $"{sinistra}");

        RisultatoCaricoApertura rovescia = new(0.0, [Striscia(2.5, -3.0, -0.4), Striscia(2.3, -1.0, 0.5)], 1.0);
        esito.Verifica("semiala meta in su e meta in giu: il CP cade fuori dalla semiala", rovescia.CentroPressione(polo) is { Y: > 0.0 }, $"{rovescia.CentroPressione(polo)}");
        esito.Verifica("carichi che si annullano: nessun CP", new RisultatoCaricoApertura(0.0, [Striscia(2.5, -3.0, -0.5), Striscia(2.3, -1.0, 0.5)], 1.0).CentroPressione(polo) is null, "null");

        Vettore3D intero = ala.Momento(700)!.Value, somma = ala.Semiala(true).Momento(700)!.Value + ala.Semiala(false).Momento(700)!.Value;
        esito.Verifica("somma dei momenti delle semiali = momento dell'ala", (intero - somma).Modulo < 1e-9, $"{intero.X:0.0} N m di rollio");

        /* Riga vera del 23 dic 2026 (.lod, foglio 1, striscia di estremita destra, polo in X 2.836): corda = 0.0392 / 0.14 = 0.28.
           Il momento di rollio deve essere y Fz - z Fy. */
        RisultatoCaricoApertura letto = LettoreUscitaVspAero.Leggi("AIRCODE;CL;0.465\nAIRCODE;LOAD;6.96;1.17716;-0.07646;1;3.10435;-0.00985;0.14;0.0392;-0.05466;-0.13868;0.36544;1.17024;29.12337;-0.30186;3.51078")!;
        double atteso = (6.96 * 1.17024 + 0.00985 * 0.36544) * 0.0392;
        esito.Verifica("lettura: il momento di striscia e riferito alla sua corda", Math.Abs(letto.Momento(1.0)!.Value.X / atteso - 1.0) < 0.005, $"{letto.Momento(1.0)!.Value.X:0.0000} e {atteso:0.0000} m3");
        esito.Verifica("uscita senza cmx, cmy, cmz: niente momento ne CP",
            LettoreUscitaVspAero.Leggi("AIRCODE;CL;0.5\nAIRCODE;LOAD;4.163;0.115;0.001;1;3.6;-0.01;0.109;0.0231;0.012;0.01;0;0.115")! is var senza && senza.Momento(700) is null && senza.CentroPressione(polo) is null, "null");

        RisultatoCaricoApertura larga = new(0.5, [Striscia(2.3, 0.45, 0.5), Striscia(2.3, 1.4, 0.5)], 1.0);
        esito.Verifica("larghezze vere: momento conservato", (larga.ConLarghezzeVere(0.0, false, _ => 1.0).Momento(700)!.Value - larga.Momento(700)!.Value).Modulo < 1e-9, "uguale");
    }

    #endregion

    #region Prova della risultante delle forze

    /// <summary>Risultante di una superficie dalle forze cx, cy, cz delle strisce.</summary>
    /// <remarks>Tre strisce vere dell'equilibratore a -5 gradi, calcolo del 22 dic 2026, file .lod, foglio 2.</remarks>
    private static void ProvaRisultante(Esito esito)
    {
        const string righe = "AIRCODE;CL;0.763\n"
            + "AIRCODE;LOAD;1.24514;-0.08246;-0.00257;2;7.84164;1.51059;0.05792;0.02864;0.01175;0.01762;0.00062;-0.08141\n"
            + "AIRCODE;LOAD;1.30306;-0.07282;-0.00198;2;7.82822;1.51021;0.05792;0.02760;0.01244;0.01761;0.00078;-0.07174\n"
            + "AIRCODE;LOAD;1.36098;-0.06206;-0.00149;2;7.81479;1.50983;0.05792;0.02656;0.01302;0.01742;0.00489;-0.06097\n";
        RisultatoCaricoApertura letto = LettoreUscitaVspAero.Leggi(righe)!;
        Vettore3D risultante = letto.Risultante(737.5)!.Value;
        (double portanza, _, double resistenza) = letto.Forze(737.5)!.Value;

        /* L e D sono la stessa forza sugli assi vento, qui a 4.1 gradi di incidenza. */
        double coseno = Math.Cos(4.1 * Math.PI / 180.0), seno = Math.Sin(4.1 * Math.PI / 180.0);
        esito.Verifica("risultante: le sue proiezioni sugli assi vento sono L e D", Math.Abs(risultante.Z * coseno - risultante.X * seno - portanza) < 0.01 && Math.Abs(risultante.X * coseno + risultante.Z * seno - resistenza) < 0.01,
            $"L {portanza:0.00} N, D {resistenza:0.00} N, R {risultante.Modulo:0.00} N");

        /* Superficie verticale: la portanza e nulla, la forza e laterale e si vede solo nella risultante. */
        RisultatoCaricoApertura deriva = new(0.0, [new(0.0, 0.0, 0.0, 3, 6.5, 1.0, 1.3, 1.2, 0.01, new Vettore3D(0.01, 0.2, 0.0))], null);
        esito.Verifica("deriva: forza laterale nella risultante", Math.Abs(deriva.Risultante(700)!.Value.Y - 168.0) < 1e-9 && deriva.Forze(700)!.Value.Portanza == 0.0, "168 N");

        StazioneCarico intera = new(0.15, 0.5, 0.01, 1, 0, 0, 0.3, 0.3, 0.02, new Vettore3D(0.1, 0.0, 0.5));
        RisultatoCaricoApertura spezzata = new(0.5,
        [
            intera, intera with { Y = 0.45 },
            intera with { Y = 0.65, Larghezza = 0.1, Area = 0.02, Forza = new Vettore3D(0.02, 0.01, 0.1) },
            intera with { Y = 0.80, Larghezza = 0.2, Area = 0.2, Forza = new Vettore3D(0.15, 0.0, 0.92) },
            intera with { Y = 1.05 },
        ], 1.0);
        RisultatoCaricoApertura unita = spezzata.ConBordiUniti([0.7], _ => 1.0);
        esito.Verifica("bordi uniti: risultante conservata", unita.Stazioni.Count == 4 && (unita.Risultante(700)!.Value - spezzata.Risultante(700)!.Value).Modulo < 1e-9, $"{unita.Risultante(700)!.Value.Modulo:0.0} N");
        RisultatoCaricoApertura larga = new(0.5, [intera with { Larghezza = 0.33, Area = 0.33 }, intera with { Y = 0.45 }], 1.0);
        RisultatoCaricoApertura vera = larga.ConLarghezzeVere(0.0, false, _ => 1.0);
        esito.Verifica("larghezze vere: risultante conservata", vera.Stazioni[0].Larghezza < 0.301 && (vera.Risultante(700)!.Value - larga.Risultante(700)!.Value).Modulo < 1e-9, "uguale");

        esito.Verifica("uscita senza cx, cy, cz: niente risultante, L e D restano",
            LettoreUscitaVspAero.Leggi("AIRCODE;CL;0.5\nAIRCODE;LOAD;4.163;0.115;0.001;1;3.6;-0.01;0.109;0.0231;0.012")! is var senzaForze && senzaForze.Risultante(700) is null && senzaForze.Forze(700) is not null, "null");
    }

    #endregion

    #region Prova delle larghezze vere alle estremita

    /// <summary>Estremita di una superficie deflessa: VSPAERO stampa una larghezza maggiore di quella vera.</summary>
    /// <remarks>Strisce vere dell'equilibratore a -5 gradi, calcolo del 21 dic 2026, file .lod, foglio 2.</remarks>
    private static void ProvaLarghezzeVere(Esito esito)
    {
        StazioneCarico[] destra =
        [
            new(0.03468, -0.28766, 0.00867, 2, 7.4714, 1.5129, 0.07411, 0.06439, 0.02295),
            new(0.10411, -0.32237, 0.01215, 2, 7.4547, 1.5255, 0.06950, 0.05887, 0.02654),
            new(0.17362, -0.33198, 0.01215, 2, 7.4386, 1.5249, 0.06950, 0.05738, 0.02665),
            new(0.24312, -0.33941, 0.01245, 2, 7.4225, 1.5243, 0.06950, 0.05588, 0.02704),
            new(0.31262, -0.34547, 0.01240, 2, 7.4064, 1.5236, 0.06950, 0.05439, 0.02708),
        ];
        RisultatoCaricoApertura stampato = new(0.0, [.. destra.Select(striscia => striscia with { Y = -striscia.Y }).Reverse(), .. destra], 0.8);
        RisultatoCaricoApertura corretto = stampato.ConLarghezzeVere(0.0, true, _ => 1.0);

        static double CordaCoda(double y) => 0.8794 - 0.3072 * Math.Abs(y);
        StazioneCarico radice = corretto.Stazioni.First(striscia => striscia.Y > 0), vicina = corretto.Stazioni.Where(striscia => striscia.Y > 0).ElementAt(1);
        double prima = destra[0].Cl * CordaCoda(destra[0].Y), dopo = radice.Cl * CordaCoda(radice.Y);
        esito.Verifica("equilibratore vero a -5 gradi: larghezza della striscia di radice dai centri",
            Math.Abs(radice.Larghezza - 0.06936) < 1e-9 && corretto.Stazioni.Count == 10, $"{destra[0].Larghezza:0.00000} -> {radice.Larghezza:0.00000} m");
        esito.Verifica("equilibratore vero: cl*c alla radice sale verso la striscia vicina", Math.Abs(prima + 0.2500) < 1e-3 && Math.Abs(dopo + 0.2670) < 1e-3,
            $"{prima:0.0000} -> {dopo:0.0000}, vicina {vicina.Cl * CordaCoda(vicina.Y):0.0000}");
        esito.Verifica("equilibratore vero: le altre strisce restano com'erano", corretto.Stazioni.Where(striscia => striscia.Y > 0).Skip(1).SequenceEqual(destra.Skip(1)), "4 per parte");
        esito.Verifica("equilibratore vero: semiali uguali", corretto.Stazioni[0].Cl == corretto.Stazioni[^1].Cl && corretto.Stazioni[4].Cl == radice.Cl, "simmetrico");
        esito.Verifica("equilibratore vero: portanza e resistenze conservate",
            corretto.Forze(700)!.Value is var forzeCorrette && stampato.Forze(700)!.Value is var forzeStampate && Math.Abs(forzeStampate.Portanza - forzeCorrette.Portanza) < 1e-9
            && Math.Abs(forzeStampate.ResistenzaIndotta - forzeCorrette.ResistenzaIndotta) < 1e-9 && Math.Abs(forzeStampate.Resistenza - forzeCorrette.Resistenza) < 1e-9, $"L {corretto.Forze(700)!.Value.Portanza:0.00} N");

        StazioneCarico[] ala = [.. SemialaDestra];
        RisultatoCaricoApertura intatta = new RisultatoCaricoApertura(CLtot, ala, null).ConLarghezzeVere(0.0, true, _ => 1.0);
        /* Fuori dalla striscia spezzata le larghezze stampate sono giuste. In quella (da 14 a 15 passi) i due
           pezzi stampati sommano 0.29483 invece di 0.29348: corretti, finiscono sul bordo vero. */
        const double passo = 0.293478;
        double PezziInteri(RisultatoCaricoApertura carico) => carico.Stazioni.Where(striscia => striscia.Y > 14 * passo && striscia.Y < 15 * passo).Sum(striscia => striscia.Larghezza);
        bool altre = ala.Zip(intatta.Stazioni).Where(coppia => coppia.First.Y < 14 * passo || coppia.First.Y > 15 * passo).All(coppia => coppia.First == coppia.Second);
        esito.Verifica("ala vera non deflessa: cambia solo il pezzo stampato troppo largo", altre && Math.Abs(PezziInteri(intatta) - passo) < 5e-5,
            $"{SemialaDestra[14].Larghezza + SemialaDestra[15].Larghezza:0.00000} -> {PezziInteri(intatta):0.00000} m, vero {passo:0.00000}");

        RisultatoCaricoApertura catena = intatta.ConBordiUniti([0.60 * 7.03, 0.95 * 7.03], ProveCaricoApertura.Corda);
        double[] carichi = [.. catena.Stazioni.Select(striscia => striscia.Cl * ProveCaricoApertura.Corda(striscia.Y))];
        esito.Verifica("ala vera, larghezze e poi bordi: carico senza salti e portanza conservata",
            catena.Stazioni.Count == ala.Length - 2 && carichi.Zip(carichi.Skip(1)).All(coppia => coppia.Second < coppia.First)
            && Math.Abs(catena.Forze(700)!.Value.Portanza - new RisultatoCaricoApertura(CLtot, ala, null).Forze(700)!.Value.Portanza) < 1e-9, "monotono");

        /* Diedro 10 gradi: dSpan e lungo l'apertura, Y in pianta. */
        double coseno = Math.Cos(10.0 * Math.PI / 180.0);
        RisultatoCaricoApertura diedro = new(0.0, [.. Enumerable.Range(0, 5).Select(i => new StazioneCarico((0.3 * i + 0.15) * coseno, 0.5, 0.01, 1, 0, 0, 0.3, 0.3, 0.02))], null);
        esito.Verifica("diedro: le larghezze buone non si toccano", diedro.ConLarghezzeVere(0.0, false, _ => coseno).Stazioni.SequenceEqual(diedro.Stazioni), "5 strisce");

        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(DiProva("con diedro", 0.0, true, 10.0));
        esito.Verifica("coseno del diedro dalle sezioni, sulle due semiali",
            Math.Abs(CaricoApertura.CosenoDiedro(sezioni, 1.0) - coseno) < 1e-9 && Math.Abs(CaricoApertura.CosenoDiedro(sezioni, -1.0) - coseno) < 1e-9, $"{coseno:0.0000}");
    }

    #endregion

    #region Prove delle strisce spezzate: tre pezzi, cambio di tratto, scheggia

    /// <summary>Flap e alettone vicini: due bordi nella stessa striscia la spezzano in tre.</summary>
    private static void ProvaTrePezzi(Esito esito)
    {
        const double carico = 0.5, passo = 7.04 / 24, inizio = 14 * passo, fine = 15 * passo, flap = 4.239, alettone = 4.309;
        (double Da, double A)[] pezzi = [(inizio, flap), (flap, alettone), (alettone, fine)];

        for (int intero = 0; intero < 3; intero++)
        {
            /* Un pezzo ha la corda intera e la portanza di tutti, gli altri un quarto di corda. */
            double forzaAltri = pezzi.Where((_, k) => k != intero).Sum(pezzo => 0.1 * 0.25 * (pezzo.A - pezzo.Da));
            List<StazioneCarico> strisce = [];
            for (int i = 0; i < 24; i++)
            {
                if (i != 14)
                {
                    strisce.Add(new((i + 0.5) * passo, carico, 0.01, 1, 0, 0, passo, passo, 0.02));
                    continue;
                }
                for (int k = 0; k < 3; k++)
                {
                    double larghezza = pezzi[k].A - pezzi[k].Da, centro = 0.5 * (pezzi[k].A + pezzi[k].Da);
                    strisce.Add(k == intero
                        ? new(centro, (carico * passo - forzaAltri) / larghezza, 0.01, 1, 0, 0, larghezza, larghezza, 0.02)
                        : new(centro, 0.1, 0.01, 1, 0, 0, larghezza, 0.25 * larghezza, 0.02));
                }
            }

            RisultatoCaricoApertura spezzato = new(0.0, strisce, null);
            RisultatoCaricoApertura unito = spezzato.ConBordiUniti([flap, alettone], _ => 1.0), inverso = spezzato.ConBordiUniti([alettone, flap], _ => 1.0);
            double peggiore = unito.Stazioni.Max(striscia => Math.Abs(striscia.Cl - carico));
            esito.Verifica($"striscia in tre pezzi, corda intera al {intero + 1}o: il carico torna quello vero",
                unito.Stazioni.Count == 24 && peggiore < 1e-9 && Math.Abs(unito.Stazioni[14].Y - 14.5 * passo) < 1e-9, $"scarto {peggiore:0.0e+0}");
            esito.Verifica("  stesso risultato in qualunque ordine siano le superfici mobili", unito.Stazioni.SequenceEqual(inverso.Stazioni), "uguale");
        }
    }

    /// <summary>Due bordi nella stessa striscia, accanto a un tratto con strisce larghe la meta.</summary>
    private static void ProvaCambioTratto(Esito esito)
    {
        const double carico = 0.5, passo = 6.75 / 23, inizio = 22 * passo, flap = 6.55, alettone = 6.62, cambio = 6.75;
        double larghezza1 = flap - inizio, larghezza2 = alettone - flap, larghezza3 = cambio - alettone;
        List<StazioneCarico> destra = [.. Enumerable.Range(0, 22).Select(i => new StazioneCarico((i + 0.5) * passo, carico, 0.01, 1, 0, 0, passo, passo, 0.02))];
        destra.Add(new(inizio + 0.5 * larghezza1, 0.1, 0.01, 1, 0, 0, larghezza1, 0.25 * larghezza1, 0.02));
        destra.Add(new(flap + 0.5 * larghezza2, 0.1, 0.01, 1, 0, 0, larghezza2, 0.25 * larghezza2, 0.02));
        destra.Add(new(alettone + 0.5 * larghezza3, (carico * passo - 0.025 * (larghezza1 + larghezza2)) / larghezza3, 0.01, 1, 0, 0, larghezza3, larghezza3, 0.02));
        destra.Add(new(6.82, carico, 0.01, 1, 0, 0, 0.14, 0.14, 0.02));
        destra.Add(new(6.96, carico, 0.01, 1, 0, 0, 0.14, 0.14, 0.02));
        RisultatoCaricoApertura ala = new(0.0, [.. destra.Select(striscia => striscia with { Y = -striscia.Y }).Reverse(), .. destra], null);

        RisultatoCaricoApertura unito = ala.ConBordiUniti([flap, -flap, alettone, -alettone], _ => 1.0, [cambio, -cambio]);
        double peggiore = unito.Stazioni.Max(striscia => Math.Abs(striscia.Cl - carico));
        esito.Verifica("tre pezzi accanto a un cambio di tratto: carico vero su tutte e due le semiali", unito.Stazioni.Count == 50 && peggiore < 1e-9, $"scarto {peggiore:0.0e+0}");

        /* Bordo dell'alettone proprio sul cambio di tratto: li le strisce sono intere e restano due. */
        RisultatoCaricoApertura allineato = new(0.0, [.. destra.Take(22), new(6.6033, carico, 0.01, 1, 0, 0, 0.2935, 0.1, 0.02), .. destra.TakeLast(2)], null);
        esito.Verifica("bordo sul cambio di tratto: non si fonde attraverso", allineato.ConBordiUniti([cambio], _ => 1.0, [cambio]).Stazioni.Count == 25, "25 strisce");
    }

    /// <summary>Bordo dell'alettone a 2 mm da quello di una striscia: VSPAERO ne fa una scheggia, stampata larga 85 mm.</summary>
    private static void ProvaScheggia(Esito esito)
    {
        const double carico = 0.5, passo = 7.04 / 24, confine = 14 * passo, bordo = 0.583 * 7.04, larga = 0.0855;
        foreach (double inizio in new[] { bordo, confine - 0.00004 })
        {
            double scheggia = confine - inizio;
            List<StazioneCarico> strisce = [];
            for (int i = 0; i < 24; i++)
            {
                if (i != 13)
                {
                    strisce.Add(new(Math.Round((i + 0.5) * passo, 5), carico, 0.01, 1, 0, 0, passo, passo, 0.02));
                    continue;
                }
                double resto = passo - scheggia;
                strisce.Add(new(Math.Round(13 * passo + 0.5 * resto, 5), carico, 0.01, 1, 0, 0, resto, resto, 0.02));
                /* Forza doppia di quella giusta: su una larghezza cosi piccola VSPAERO non e preciso. */
                strisce.Add(new(Math.Round(inizio + 0.5 * scheggia, 5), 2.0 * carico * scheggia / larga, 0.01, 1, 0, 0, larga, larga, 0.02));
            }

            RisultatoCaricoApertura stampato = new(0.0, strisce, null);
            RisultatoCaricoApertura corretto = stampato.ConLarghezzeVere(0.0, false, _ => 1.0).ConBordiUniti([inizio], _ => 1.0);
            double peggiore = corretto.Stazioni.Max(striscia => Math.Abs(striscia.Cl - carico));
            esito.Verifica($"scheggia di {scheggia * 1000:0.00} mm: nessun picco nelle strisce vicine, forza conservata",
                peggiore < 0.02 * carico && Math.Abs(corretto.Forze(1)!.Value.Portanza - stampato.Forze(1)!.Value.Portanza) < 1e-12, $"scarto massimo {peggiore / carico * 100:0.0}%, {corretto.Stazioni.Count} strisce");
        }
    }

    #endregion

    #region Prova delle strisce di ogni superficie

    /// <summary>A quale superficie appartengono i fogli di VSPAERO.</summary>
    private static void ProvaSuperfici(Esito esito, RisultatoCaricoApertura deflesso)
    {
        DefinizioneAla staccata = DiProva("ala dal fianco della fusoliera", 0.32, true), intera = DiProva("ala intera", 0.0, true);
        DefinizioneAla coda = DiProva("coda", 0.0, true), deriva = DiProva("deriva", 0.0, false);
        esito.Verifica("fogli: 2 se le meta non si toccano, altrimenti 1",
            RisultatoCaricoApertura.FogliDi(staccata) == 2 && RisultatoCaricoApertura.FogliDi(intera) == 1 && RisultatoCaricoApertura.FogliDi(deriva) == 1, "2, 1, 1");

        RisultatoCaricoApertura quattro = new(0.5,
        [
            new(1.0, 0.51, 0.01, 1), new(-1.0, 0.52, 0.01, 2), new(0.5, -0.31, 0.01, 3), new(-0.5, -0.32, 0.01, 3), new(0.0, 0.04, 0.01, 4),
        ], null);
        IReadOnlyList<RisultatoCaricoApertura>? parti = quattro.PerSuperficie([staccata, coda, deriva]);
        esito.Verifica("ala staccata, coda, deriva: ognuna ha le sue strisce",
            parti is { Count: 3 } && parti[0].Stazioni.Select(striscia => striscia.Cl).SequenceEqual([0.52, 0.51]) && parti[1].Stazioni.Select(striscia => striscia.Cl).SequenceEqual([-0.32, -0.31])
            && parti[2].Stazioni.Single().Cl == 0.04, "2, 2, 1 strisce");
        esito.Verifica("numero di fogli inatteso: rifiutato, non attribuito a caso", quattro.PerSuperficie([intera, coda, deriva]) is null, "4 invece di 3");
        esito.Verifica("una superficie sola: tutte le strisce sono sue", quattro.PerSuperficie([intera])![0].Stazioni.Count == 5, "5");
        esito.Verifica("ala e coda intere: come prima", deflesso.PerSuperficie([intera, coda]) is { Count: 2 } due && due[0].Stazioni.Count == 8 && due[1].Stazioni.Count == 1, "8 + 1");
    }

    /// <summary>Superficie semplice per le prove: un tratto da 2 m, corda da 1 a 0.6 m.</summary>
    private static DefinizioneAla DiProva(string nome, double radiceY, bool simmetrica, double diedro = 0.0, string? profilo = null)
        => new(nome, 1.0, 0.0, profilo, 0.25, [new TrattoAla(2.0, 0.6, 0.0, 0.25, diedro, 0.0, profilo)], new Punto3D(0, radiceY, 0), 0.0, simmetrica);

    #endregion
}
