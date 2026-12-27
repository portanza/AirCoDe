using System.Diagnostics;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Profili;
using AirCoDe.Aeronautica.Xfoil;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della resistenza di profilo di XFOIL messa sulle strisce di VSPAERO: interpolazione, forze, momenti, polare.
/// </summary>
internal static class ProveResistenza
{
    #region Dati di prova

    /// <summary>Polare inventata: cl = 0.1 alfa da -10 a 14 gradi, poi stallo; cd = cd0 (1 + cl^2).</summary>
    private static PolareProfilo Polare(string file, double reynolds, double cd0) => new(file, reynolds, 9.0,
        [.. Enumerable.Range(-10, 25).Select(alfa => Punto(alfa, 0.1 * alfa, cd0 * (1.0 + 0.01 * alfa * alfa))), Punto(16.0, 1.2, 0.1), Punto(18.0, 1.0, 0.2)], file);

    private static PuntoPolareProfilo Punto(double alfa, double cl, double cd) => new(alfa, cl, cd, 0.0, 0.0, 0.5, 0.5);

    private static bool Vicini(double? a, double b, double tolleranza = 1e-9) => a is double valore && Math.Abs(valore - b) <= tolleranza;

    #endregion

    #region Prove senza OpenVSP e senza XFOIL

    /// <summary>Esegue le prove.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("RESISTENZA DI PROFILO: XFOIL SULLE STRISCE DI VSPAERO");
        ProvaInterpolazione(esito);
        ProvaStrisce(esito);
        ProvaPolare(esito);
    }

    /// <summary>Lettura delle polari: fra i punti, fra i Reynolds, oltre lo stallo.</summary>
    private static void ProvaInterpolazione(Esito esito)
    {
        PolariProfili polari = new([Polare("a.dat", 4e6, 0.005), Polare("a.dat", 1e6, 0.010), Polare("a.dat", 1e6, 0.5) with { Ncrit = 5 }, Polare("b.dat", 1e6, 0.02) with { File = null }]);
        esito.Verifica("ai punti della polare il cd e quello di XFOIL, fra due punti e in mezzo",
            Vicini(polari.Resistenza("a.dat", 1e6, 0.5)?.Cd, 0.0125) && Vicini(polari.Resistenza("a.dat", 1e6, 0.55)?.Cd, 0.010 * (1.0 + (0.25 + 0.36) / 2)), $"{polari.Resistenza("a.dat", 1e6, 0.5)?.Cd}");
        /* Fra 1 e 4 milioni, a 2 milioni: meta strada in ln Re, quindi la media geometrica. */
        esito.Verifica("fra due Reynolds il cd segue la legge di potenza", Vicini(polari.Resistenza("a.dat", 2e6, 0.0)?.Cd, Math.Sqrt(0.005 * 0.010)), $"{polari.Resistenza("a.dat", 2e6, 0.0)?.Cd:0.000000}");
        esito.Verifica("fuori dai Reynolds vale la polare piu vicina", Vicini(polari.Resistenza("a.dat", 1e5, 0.0)?.Cd, 0.010) && Vicini(polari.Resistenza("a.dat", 1e7, 0.0)?.Cd, 0.005), "");
        ResistenzaSezione? stallo = polari.Resistenza("a.dat", 1e6, 1.6), negativo = polari.Resistenza("a.dat", 1e6, -1.3);
        esito.Verifica("oltre il cl massimo si dice, e non si prende il ramo stallato", stallo is { Oltre: true } && Vicini(stallo?.Cd, 0.010 * 2.96) && negativo is { Oltre: true }
            && Vicini(polari.Resistenza("a.dat", 1e6, 1.1)?.Cd, 0.010 * 2.21), $"{stallo?.Cd}");
        /* La polare di prova stalla in alto; in basso finisce a -10 gradi senza stallo. */
        esito.Verifica("oltre lo stallo e oltre la fine dei dati sono due cose diverse", stallo is { Stallo: true } && negativo is { Stallo: false }, "");
        esito.Verifica("un profilo senza polare, o una polare senza file, non danno niente", polari.Resistenza("b.dat", 1e6, 0.0) is null && polari.Resistenza(null, 1e6, 0.0) is null, "");
        esito.Verifica("l'impronta cambia con i valori, non con l'ordine",
            new PolariProfili([Polare("a.dat", 1e6, 0.01), Polare("a.dat", 4e6, 0.005)]).Impronta == new PolariProfili([Polare("a.dat", 4e6, 0.005), Polare("a.dat", 1e6, 0.01)]).Impronta
            && new PolariProfili([Polare("a.dat", 1e6, 0.01)]).Impronta != new PolariProfili([Polare("a.dat", 1e6, 0.011)]).Impronta, "");
    }

    /// <summary>Ala rettangolare a due profili piu deriva: forze, momenti e profili scelti a mano.</summary>
    private static void ProvaStrisce(Esito esito)
    {
        DefinizioneAla ala = new("Wing", 1.0, 0, "a.dat", 0.25, [new TrattoAla(2.0, 1.0, 0, 0.25, 0, 0, "b.dat")], new Punto3D(0, 0, 0), 0, true);
        DefinizioneAla deriva = new("Fin", 1.0, 0, "a.dat", 0.25, [new TrattoAla(1.0, 1.0, 0, 0.25, 0, 0, "a.dat")], new Punto3D(5, 0, 0), 0, false, 90);
        CorrenteAsintotica corrente = new(30.0, 1.225);
        CondizioneVolo volo = new(3.0, 2.0, corrente, new Punto3D(0.2, 0, 0));
        double reynolds = volo.Reynolds(1.0);
        PolariProfili polari = new([Polare("a.dat", reynolds, 0.010), Polare("b.dat", reynolds, 0.020)]);

        const double cdo = 0.013;
        StazioneCarico Striscia(double y, double z, double cl, int foglio, double area = 1.0, double laterale = 0.0) => new(y, cl, 0.002, foglio, foglio == 1 ? 1.25 : 6.25, z, 1.0, area, 0.002 + cdo,
            new Vettore3D(cdo, laterale, cl), new Vettore3D(0, 0, 0), cdo);
        RisultatoCaricoApertura carico = new(0.5, [Striscia(-1.5, 0, 0.5, 1), Striscia(-0.5, 0, 0.5, 1), Striscia(0.5, 0, 0.5, 1), Striscia(1.5, 0, 0.5, 1), Striscia(0, 0.5, 0.0, 2, laterale: -0.8)], null);
        CaricoConResistenza? corretto = ResistenzaProfilo.Applica(carico, [ala, deriva], volo, polari);

        /* X delle strisce e il bordo d uscita: il quarto di corda sta 0.75 m piu avanti, a 0.5 e 5.5. */
        /* A un quarto dell'apertura il cd e 3/4 di a + 1/4 di b, a tre quarti il contrario; tutti e due a cl 0.5. Deriva: cl laterale 0.8. */
        double interna = 1.25 * (0.75 * 0.010 + 0.25 * 0.020), esterna = 1.25 * (0.25 * 0.010 + 0.75 * 0.020), fin = 0.010 * 1.64;
        double attesa = 2 * interna + 2 * esterna + fin - 5 * cdo;
        esito.Verifica("cd di ogni striscia dal suo profilo e dal suo cl, anche sulla deriva", corretto is not null
            && Vicini(corretto.Carico.Stazioni.Single(s => s.Y == 0.5).Cdo, interna) && Vicini(corretto.Carico.Stazioni.Single(s => s.Y == -1.5).Cdo, esterna)
            && Vicini(corretto.Carico.Stazioni.Single(s => s.Foglio == 2).Cdo, fin) && Vicini(corretto.AreaResistenza, attesa), $"D/q {corretto?.AreaResistenza:0.00000} m2, atteso {attesa:0.00000}");
        if (corretto is null) return;

        double alfa = 3.0 * Math.PI / 180, beta = 2.0 * Math.PI / 180;
        Vettore3D risultantePrima = carico.Risultante(1.0)!.Value, risultanteDopo = corretto.Carico.Risultante(1.0)!.Value, differenza = risultanteDopo - risultantePrima;
        double lungo = differenza.X * Math.Cos(alfa) * Math.Cos(beta) - differenza.Y * Math.Sin(beta) + differenza.Z * Math.Sin(alfa) * Math.Cos(beta);
        esito.Verifica("la forza cambia solo lungo la corrente, la portanza no", Vicini(lungo, attesa) && Vicini(differenza.Modulo, Math.Abs(attesa))
            && Vicini(corretto.Carico.Forze(1.0)!.Value.Portanza, carico.Forze(1.0)!.Value.Portanza) && Vicini(corretto.Carico.Forze(1.0)!.Value.Resistenza - carico.Forze(1.0)!.Value.Resistenza, attesa), "");
        /* Ala simmetrica: rollio nullo. Beccheggio e imbardata dalla formula M = r x F, qui sommata a mano. */
        Vettore3D u = new(Math.Cos(alfa) * Math.Cos(beta), -Math.Sin(beta), Math.Sin(alfa) * Math.Cos(beta));
        double deltaAla = 2 * interna + 2 * esterna - 4 * cdo, deltaDeriva = fin - cdo;
        Vettore3D atteso = new Vettore3D(0.3, 0, 0).Vettoriale(u) * deltaAla + new Vettore3D(5.3, 0, 0.5).Vettoriale(u) * deltaDeriva;
        esito.Verifica("momento attorno al baricentro", Vicini((corretto.Momento - atteso).Modulo, 0.0, 1e-12) && Vicini((corretto.Carico.Momento(1.0)!.Value - atteso).Modulo, 0.0, 1e-12), $"{corretto.Momento}");

        /* Striscia a cui VSPAERO ha dato un quinto della corda: la resistenza e quella della corda intera. */
        RisultatoCaricoApertura troncato = new(0.5, [Striscia(0.5, 0, 0.5, 1), Striscia(1.5, 0, 0.5, 1, area: 0.2)], null);
        CaricoConResistenza conTroncata = ResistenzaProfilo.Applica(troncato, [ala], volo, polari)!;
        double cdTroncata = (0.25 * 0.010 + 0.75 * 0.020) * 1.01;
        esito.Verifica("striscia troncata: corda intera", Vicini(conTroncata.AreaResistenza, interna - cdo + cdTroncata - 0.2 * cdo), $"{conTroncata.AreaResistenza:0.00000}");

        CaricoConResistenza senzaB = ResistenzaProfilo.Applica(carico, [ala, deriva], volo, new PolariProfili([Polare("a.dat", reynolds, 0.010)]))!;
        esito.Verifica("profilo senza polare: resta VSPAERO, e lo si dice", senzaB.Rapporto is { Strisce: 5, ConPolare: 1, SenzaPolare: ["b"] } && Vicini(senzaB.AreaResistenza, fin - cdo) && senzaB.Rapporto.Avvisi.Count == 1, string.Join(" ", senzaB.Rapporto.Avvisi));
        CaricoConResistenza lontano = ResistenzaProfilo.Applica(carico, [ala, deriva], volo, new PolariProfili([Polare("a.dat", 9e6, 0.010), Polare("b.dat", 9e6, 0.010)]))!;
        esito.Verifica("Reynolds lontani dalle polari: avviso", lontano.Rapporto.FuoriReynolds && !corretto.Rapporto.FuoriReynolds, string.Join(" ", lontano.Rapporto.Avvisi));
        /* Il profilo b ha solo una polare lontana: quella di a copre quel Reynolds, ma per b non vale. */
        RapportoResistenza misto = ResistenzaProfilo.Applica(carico, [ala, deriva], volo, new PolariProfili([Polare("a.dat", reynolds, 0.010), Polare("b.dat", 3.0 * reynolds, 0.010)]))!.Rapporto;
        esito.Verifica("Reynolds coperti da un altro profilo: avviso lo stesso", misto is { FuoriReynolds: true, StrisceFuoriReynolds: 4 }, string.Join(" ", misto.Avvisi));

        RisultatoCaricoApertura stallato = new(0.5, [Striscia(0.5, 0, 2.0, 1) with { Cdo = 0.3 }, Striscia(1.5, 0, 0.5, 1)], null);
        esito.Verifica("striscia oltre lo stallo: vale la resistenza piu alta", Vicini(ResistenzaProfilo.Applica(stallato, [ala], volo, polari)!.Carico.Stazioni[0].Cdo, 0.3)
            && ResistenzaProfilo.Applica(stallato, [ala], volo, polari)!.Rapporto is { Oltre: 1, IncidenzaOltre: 3.0 } && corretto.Rapporto.IncidenzaOltre is null, "");
        /* Vicino alla radice conta lo stallo del suo profilo: b stalla a 0.5, a stalla a 1.4; a un quarto dell'apertura 1.175. */
        PolareProfilo debole = new("b.dat", reynolds, 9.0, [Punto(-5, -0.5, 0.02), Punto(5, 0.5, 0.02), Punto(8, 0.3, 0.1)], "b.dat");
        PolariProfili diverse = new([Polare("a.dat", reynolds, 0.010), debole]);
        RapportoResistenza Con(double cl) => ResistenzaProfilo.Applica(new RisultatoCaricoApertura(0.5, [Striscia(0.5, 0, cl, 1)], null), [ala], volo, diverse)!.Rapporto;
        esito.Verifica("stallo fra due profili secondo la posizione", Con(1.1).Oltre == 0 && Con(1.2).Oltre == 1, "limite 1.175");
        RapportoResistenza corta = ResistenzaProfilo.Applica(new RisultatoCaricoApertura(0.5, [Striscia(0.5, 0, -1.2, 1)], null), [ala], volo, polari)!.Rapporto;
        esito.Verifica("cl oltre la fine della polare: avviso, non stallo", corta is { Oltre: 0, FuoriDati: 1, IncidenzaOltre: null } && corta.Avvisi.Count == 1, string.Join(" ", corta.Avvisi));

        /* Bordo di una superficie mobile dentro una striscia: VSPAERO da alla vicina la portanza che manca alla troncata. */
        DefinizioneAla conAlettone = ala with { Tratti = [new TrattoAla(4.0, 1.0, 0, 0.25, 0, 0, "a.dat")], SuperficiMobili = [new SuperficieMobile("Aileron", TipoSuperficieMobile.Aileron, 0.575, 0.425, 0.75, 0.75, 0.02, 0.0)] };
        RisultatoCaricoApertura spezzato = new(0.5, [Striscia(0.5, 0, 0.5, 1), Striscia(1.5, 0, 0.5, 1), Striscia(2.15, 0, 0.1, 1, 0.06) with { Larghezza = 0.3 },
            Striscia(2.65, 0, 0.7057, 1, 0.7) with { Larghezza = 0.7 }, Striscia(3.5, 0, 0.5, 1)], null);
        CaricoConResistenza intero = ResistenzaProfilo.Applica(spezzato, [conAlettone], volo, polari)!;
        esito.Verifica("striscia spezzata da un alettone: tutte e due al cl della striscia intera", Vicini(intero.AreaResistenza, 4.0 * 0.0125 - 3.76 * cdo, 1e-5), $"{intero.AreaResistenza:0.000000}, atteso {4.0 * 0.0125 - 3.76 * cdo:0.000000}");

        /* Coda a V a 40 gradi, sezione a cl 0.8: verticale 0.8 cos 40, laterale verso l'interno 0.8 sin 40. */
        DefinizioneAla codaV = ala with { Tratti = [new TrattoAla(2.0, 1.0, 0, 0.25, 40, 0, "a.dat")] };
        double f = 40.0 * Math.PI / 180.0;
        StazioneCarico A40(double lato) => Striscia(lato * 1.0 * Math.Cos(f), Math.Sin(f), 0.8 * Math.Cos(f), 1, laterale: -lato * 0.8 * Math.Sin(f));
        CaricoConResistenza inclinata = ResistenzaProfilo.Applica(new RisultatoCaricoApertura(0.5, [A40(-1), A40(1)], null), [codaV], volo, polari)!;
        esito.Verifica("tratto inclinato: il cl e quello perpendicolare alla sezione", inclinata.Carico.Stazioni.All(striscia => Vicini(striscia.Cdo, 0.010 * 1.64, 1e-9)), $"{inclinata.Carico.Stazioni[0].Cdo:0.00000}");

        /* Winglet a 80 gradi con strisce sempre piu larghe: ognuna deve leggere il suo cl e non quello della piu grande. */
        const double W = 80.0 * Math.PI / 180.0;
        DefinizioneAla winglet = ala with { Simmetrica = false, Tratti = [new TrattoAla(4.0, 1.0, 0, 0.25, 80, 0, "a.dat")] };
        double[] bordi = [0.0, 0.3, 0.8, 1.6, 2.6, 4.0], portanze = [0.9, 0.7, 0.5, 0.3, 0.1];
        StazioneCarico[] ripide = [.. portanze.Select((cl, i) =>
        {
            double lungo = 0.5 * (bordi[i] + bordi[i + 1]), largo = bordi[i + 1] - bordi[i];
            return Striscia(lungo * Math.Cos(W), lungo * Math.Sin(W), cl * Math.Cos(W), 1, largo, -cl * Math.Sin(W)) with { Larghezza = largo };
        })];
        CaricoConResistenza verticale = ResistenzaProfilo.Applica(new RisultatoCaricoApertura(0.5, ripide, null), [winglet], volo, polari)!;
        esito.Verifica("winglet a 80 gradi: ogni striscia al suo cl", portanze.Select((cl, i) => Vicini(verticale.Carico.Stazioni[i].Cdo, 0.010 * (1.0 + cl * cl), 1e-6)).All(ok => ok),
            string.Join(" ", verticale.Carico.Stazioni.Select(s => $"{s.Cdo:0.00000}")));
        esito.Verifica("senza cdo stampato non si corregge niente", ResistenzaProfilo.Applica(new RisultatoCaricoApertura(0.5, [Striscia(0.5, 0, 0.5, 1) with { Cdo = null }], null), [ala], volo, polari) is null, "");
    }

    /// <summary>Polare del velivolo dalle righe stampate: strisce attribuite al loro punto e coefficienti corretti.</summary>
    private static void ProvaPolare(Esito esito)
    {
        const string uscita = "AIRCODE;REF;4;4;1;0.25;0;0\n"
            + "AIRCODE;POLAR;0;0.0;0.0;0.013;0.0;0.013;0.0\nAIRCODE;POLAR;0;5.000000000000e+00;0.5;0.013;0.01;0.023;-0.1\n"
            + "AIRCODE;PLOAD;0;0.0;-1;0;0;1;0.5;0;2;2;0.013;0.013;0;0;0;0;0;0.013\nAIRCODE;PLOAD;0;0.0;1;0;0;1;0.5;0;2;2;0.013;0.013;0;0;0;0;0;0.013\n"
            + "AIRCODE;PLOAD;0;5.000000000001e+00;-1;0.5;0.01;1;1.25;0;2;2;0.023;0.013;0;0.5;0;0;0;0.013\nAIRCODE;PLOAD;0;5.000000000001e+00;1;0.5;0.01;1;1.25;0;2;2;0.023;0.013;0;0.5;0;0;0;0.013\n";
        DefinizioneAla ala = new("Wing", 1.0, 0, "a.dat", 0.25, [new TrattoAla(2.0, 1.0, 0, 0.25, 0, 0, "a.dat")], new Punto3D(0, 0, 0), 0, true);
        CondizioneVolo volo = new(9.0, 0, new CorrenteAsintotica(30.0, 1.225), new Punto3D(0.25, 0, 0));
        PolareVspAero? polare = PolareVspAero.Leggi(uscita, out _);
        esito.Verifica("ogni punto della polare ha le sue strisce", polare?.Carichi?.Count == 2 && polare.Righe.All(riga => polare.CaricoDi(riga)?.Stazioni.Count == 2), $"{polare?.Carichi?.Count}");
        if (polare is null) return;
    var corretta = ResistenzaProfilo.Applica(polare, [ala], volo, new PolariProfili([Polare("a.dat", volo.Reynolds(1.0), 0.006)]));
    RigaPolareVspAero? riga = corretta?.Polare.Righe[1];
    /* A 5 gradi: cd 0.006 * 1.25 = 0.0075. Momento: braccio 0.25 m, la componente Z della resistenza picchia. */
    esito.Verifica("CDo, CD e Cm corretti, CL e CDi no", riga is { CL: 0.5, CDi: 0.01 } && Vicini(riga.CDo, 0.0075) && Vicini(riga.CD, 0.0175)
        && Vicini(riga.CMy, -0.1 - 0.25 * Math.Sin(5 * Math.PI / 180) * (0.0075 - 0.013)) && Vicini(corretta!.Value.Polare.Righe[0].CDo, 0.006), $"{riga}");
    PolareVspAero aMeta = PolareVspAero.Leggi(uscita[..uscita.IndexOf("AIRCODE;PLOAD;0;5", StringComparison.Ordinal)], out _)!;
    esito.Verifica("se a un punto mancano le strisce la polare non si corregge a meta", ResistenzaProfilo.Applica(aMeta, [ala], volo, new PolariProfili([Polare("a.dat", 2e6, 0.006)])) is null, "");

    DerivateStabilitaVspAero derivate = new(new Dictionary<string, double> { ["CD_Total"] = 0.02, ["CD_Alpha"] = 0.1, ["CFx_Total"] = 0.01, ["CMx_Total"] = 0.0, ["CMl_Total"] = 0.0, ["CMm_Total"] = 0.1 });
    DerivateStabilitaVspAero variate = derivate.ConVariazione(-0.005, new Vettore3D(-0.005, 0, 0), new Vettore3D(0.001, 0.002, 0));
    esito.Verifica("derivate: cambia solo il caso base", Vicini(variate.Valore("CD", "Total"), 0.015) && Vicini(variate.Valore("CD", "Alpha"), 0.1) && Vicini(variate.Valore("CFx", "Total"), 0.005)
        && Vicini(variate.Valore("CMl", "Total"), -0.001) && Vicini(variate.Valore("CMm", "Total"), 0.102) && variate.Valori.Count == derivate.Valori.Count, "");
}

#endregion

#region Prove con VSPAERO e XFOIL veri

private static readonly double[] ReynoldsVeri = [0.5e6, 1e6, 2e6, 3e6, 4.5e6];

/// <summary>
/// Il velivolo di FileGH2.ghz (23 dic 2026) con i suoi profili: resistenza di VSPAERO e di XFOIL a confronto.
/// </summary>
/// <remarks>
/// Input: cartella di OpenVSP, cartella di lavoro, file di un profilo (gli altri stanno nella stessa cartella), caso: "xfoil:cartella"
/// calcola le polari dei quattro profili e le salva; "carico", "polare", "stallo" (alta incidenza) le rileggono e lanciano VSPAERO.
/// </remarks>
public static void EseguiVero(Esito esito, string openVsp, string lavoro, string profilo, string caso)
{
    string profili = Path.GetDirectoryName(profilo)!, salvate = Path.Combine(lavoro, "polari");
    string File_(string nome) => Path.Combine(profili, nome + "_vsp.dat");
    string[] nomi = ["naca64012", "naca631012", "naca63006", "naca632015"];

    if (caso.StartsWith("xfoil:", StringComparison.Ordinal))
    {
        Esito.Titolo("POLARI DEI QUATTRO PROFILI");
        string programma = EsecutoreXfoil.Trova(caso["xfoil:".Length..])!;
        foreach (string nome in nomi)
        {
            Stopwatch orologio = Stopwatch.StartNew();
            RichiestaPolareProfilo richiesta = new(new ImportatoreProfiloAerodinamico().ImportaDaFile(File_(nome)), ReynoldsVeri, 9.0, -8.0, 18.0, 0.5);
            EsitoPolariProfilo risultato = EsecutoreXfoil.Calcola(richiesta, programma, Path.Combine(salvate, nome));
            esito.Verifica(nome, risultato.Completo, $"{orologio.Elapsed.TotalSeconds:0} s; " + string.Join("  ", risultato.Polari.Select(p => FormattableString.Invariant($"{p.EtichettaReynolds}: {p.Punti.Count} punti, cl max {p.ClMassimo.Cl:0.00}, cd min {p.CdMinimo.Cd:0.0000}"))));
            Directory.CreateDirectory(salvate);
            File.WriteAllText(Path.Combine(salvate, nome + ".txt"), string.Join('\f', risultato.Testi));
        }
        return;
    }

    PolariProfili polari = new(nomi.SelectMany(nome => File.ReadAllText(Path.Combine(salvate, nome + ".txt")).Split('\f').Select(testo => LettorePolareXfoil.Leggi(testo, nome)).OfType<PolareProfilo>().Select(p => p with { File = File_(nome) })));
    SuperficieMobile Mobile(string nome, TipoSuperficieMobile tipo, double inizio, double larghezza, double cerniera, double gradi) => new(nome, tipo, inizio, larghezza, cerniera, cerniera, 0.015, gradi);
    DefinizioneAla ala = new("Wing", 1.72, 0, File_(nomi[0]), 0.25,
        [new TrattoAla(6.75, 0.58, -2, 0.25, 0, 0, File_(nomi[0])), new TrattoAla(0.28, 0.18, 37.33, 0.25, 0, 0, File_(nomi[0]))], new Punto3D(2.54, 0, 0), 1.0, true, 0, [Mobile("Aileron", TipoSuperficieMobile.Aileron, 0.6, 0.35, 0.75, 0.4)]);
    DefinizioneAla coda = new("Horizontal Tail", 0.88, 0, File_(nomi[1]), 0.25, [new TrattoAla(1.39, 0.45, 0, 0.25, 0, 0, File_(nomi[2]))], new Punto3D(6.34, 0, 0.05), 0, true, 0,
        [Mobile("Elevator", TipoSuperficieMobile.Elevator, 0, 1, 0.6, -3.1)]);
    DefinizioneAla deriva = new("Vertical Tail", 1.0, 0, File_(nomi[3]), 0.25, [new TrattoAla(1.3, 0.73, 36, 0.25, 0, 0, File_(nomi[1]))], new Punto3D(5.85, 0, 0.05), 0, false, 90,
        [Mobile("Rudder", TipoSuperficieMobile.Rudder, 0.18, 0.82, 0.6, 2.2)]);
    if (caso == "punta")
    {
        /* Come "carico", con la punta raccordata su tutte e tre le superfici. */
        DefinizioneAla Raccordata(DefinizioneAla dritta) => dritta with { Tratti = RaccordoEstremita.Applica(dritta.Tratti, dritta.CordaRadice, dritta.TwistRadiceGradi, 6) };
        ala = Raccordata(ala);
        coda = Raccordata(coda with { Tratti = [new TrattoAla(1.24, 0.496, 0, 0.25, 0, 0, File_(nomi[2])), new TrattoAla(0.15, 0.25, 30, 0.25, 0, 0, File_(nomi[2]))] });
        deriva = Raccordata(deriva with { Tratti = [new TrattoAla(1.15, 0.76, 36, 0.25, 0, 0, File_(nomi[1])), new TrattoAla(0.15, 0.45, 52, 0.25, 0, 0, File_(nomi[1]))] });
    }
    DefinizioneAla[] superfici = [ala, coda, deriva];
    CondizioneVolo volo = new(4.0, 0, new CorrenteAsintotica(36.3, 1.225), new Punto3D(2.836, 0, 0));
    RiferimentiVspAero riferimenti = RiferimentiVspAero.Da(ala, volo.PoloMomenti);

    if (caso is "carico" or "punta")
    {
        Esito.Titolo("CARICO IN APERTURA, 30 strisce");
        string cartella = Path.Combine(lavoro, caso), modello = Path.Combine(cartella, "AirCoDe_VSPAERO.vsp3");
        string script = ScrittoreScriptVspAero.ScriviCaricoApertura(ala, volo, modello, 30, false, [coda, deriva]);
        Stopwatch orologio = Stopwatch.StartNew();
        (EsitoVspScript uscita, string? testo) = EsecutoreVspScript.ScriviEdEsegui(openVsp, Path.Combine(cartella, "s.vspscript"), script, modello, Path.ChangeExtension(modello, ".polar"), 600, CancellationToken.None);
        RisultatoCaricoApertura? carico = LettoreUscitaVspAero.Leggi(uscita.Uscita);
        CoefficientiVspAero? prima = testo is null ? null : LettorePolareVspAero.Leggi(testo);
        esito.Verifica("calcolo finito", carico is not null && prima is not null, $"{orologio.Elapsed.TotalSeconds:0} s");
        if (carico is null || prima is null) return;
        double somma = carico.Stazioni.Sum(s => s.Cdo!.Value * s.Area) / riferimenti.Sref;
        esito.Verifica("somma dei cdo delle strisce = CDo", Math.Abs(somma - prima.CDo) < 1e-5, $"{somma:0.00000} e {prima.CDo:0.00000}");
        CaricoConResistenza corretto = ResistenzaProfilo.Applica(carico, superfici, volo, polari)!;
        CoefficientiVspAero dopo = prima.ConVariazione(corretto.DeltaCD(riferimenti), corretto.DeltaCM(riferimenti));
        Vettore3D cf = corretto.Carico.Risultante(1.0)!.Value * (1 / riferimenti.Sref);
        double alfa = volo.IncidenzaGradi * Math.PI / 180;
        esito.Verifica("la risultante delle strisce corrette da lo stesso CD", Math.Abs(cf.X * Math.Cos(alfa) + cf.Z * Math.Sin(alfa) - dopo.CD) < 2e-5, $"{cf.X * Math.Cos(alfa) + cf.Z * Math.Sin(alfa):0.00000} e {dopo.CD:0.00000}");
        Console.WriteLine($"  VSPAERO: CL {prima.CL:0.0000} CDo {prima.CDo:0.00000} CDi {prima.CDi:0.00000} CD {prima.CD:0.00000} L/D {prima.Efficienza:0.0} Cm {prima.Cm:0.0000}");
        Console.WriteLine($"  XFOIL:   CL {dopo.CL:0.0000} CDo {dopo.CDo:0.00000} CDi {dopo.CDi:0.00000} CD {dopo.CD:0.00000} L/D {dopo.Efficienza:0.0} Cm {dopo.Cm:0.0000}");
        foreach ((DefinizioneAla superficie, RisultatoCaricoApertura a, RisultatoCaricoApertura b) in superfici.Zip(carico.PerSuperficie(superfici)!, corretto.Carico.PerSuperficie(superfici)!))
            Console.WriteLine($"    {superficie.Nome}: cdo medio {a.Stazioni.Sum(s => s.Cdo * s.Area) / a.Stazioni.Sum(s => s.Area):0.00000} -> {b.Stazioni.Sum(s => s.Cdo * s.Area) / b.Stazioni.Sum(s => s.Area):0.00000}");
        Console.WriteLine(corretto.Rapporto.Testo());
        Console.WriteLine("  Avvisi: " + string.Join(" ", corretto.Rapporto.Avvisi));
        Console.WriteLine("  ala, Y:cl:cdo VSPAERO:cdo XFOIL  " + string.Join("  ", carico.PerSuperficie(superfici)![0].Stazioni.Zip(corretto.Carico.PerSuperficie(superfici)![0].Stazioni).Where(c => c.First.Y > 0).Select(c => $"{c.First.Y:0.00}:{c.First.Cl:0.00}:{c.First.Cdo:0.0000}:{c.Second.Cdo:0.0000}")));
        return;
    }

    if (caso == "velocita")
    {
        /* La polare di FileGH2.ghz: prima uno sweep dopo l'altro in uno script solo, poi divisa. I numeri devono essere gli stessi. */
        Esito.Titolo("POLARE IN PARALLELO, 5 deflessioni per 8 incidenze");
        ScriptVspAero intera = ScrittoreScriptVspAero.ScriviPolare(superfici, volo, -2, 12, 8, [-15, -10, -5, 0, 5], null, Path.Combine(lavoro, caso), nomeFile: "p");
        (PolareVspAero? Polare, double Secondi) Misura(Func<EsitoVspScript> calcola)
        {
            Stopwatch cronometro = Stopwatch.StartNew();
            string testo = calcola().Uscita;
            return (PolareVspAero.Leggi(testo, out _), cronometro.Elapsed.TotalSeconds);
        }
        var sola = Misura(() => EsecutoreVspScript.EseguiParti(openVsp, intera with { Parti = [] }, 900, CancellationToken.None));
        Console.WriteLine($"  uno alla volta: {sola.Secondi:0.0} s");
        foreach (int insieme in new[] { 4, 5 })
        {
            var divisa = Misura(() => EsecutoreVspScript.EseguiParti(openVsp, intera, 900, CancellationToken.None, insieme));
            bool complete = sola.Polare?.Completa(5, 8, false) == true && divisa.Polare?.Completa(5, 8, false) == true;
            bool uguali = complete && sola.Polare!.Righe.SequenceEqual(divisa.Polare!.Righe)
                && sola.Polare.Carichi!.OrderBy(c => (c.DeflessioneGradi, c.IncidenzaGradi)).Zip(divisa.Polare.Carichi!.OrderBy(c => (c.DeflessioneGradi, c.IncidenzaGradi))).All(c => c.First.Carico.Stazioni.SequenceEqual(c.Second.Carico.Stazioni))
                && sola.Polare.Parassita!.Voci.SequenceEqual(divisa.Polare.Parassita!.Voci);
            double scarto = complete ? sola.Polare!.Righe.Zip(divisa.Polare!.Righe).Max(r => new[] { r.First.CL - r.Second.CL, r.First.CD - r.Second.CD, r.First.CMy - r.Second.CMy }.Max(Math.Abs)) : double.NaN;
            esito.Verifica($"{insieme} insieme: 40 punti, strisce e resistenza parassita identici", uguali, $"{divisa.Secondi:0.0} s, scarto massimo {scarto:E1}");
        }
        return;
    }

    if (caso is "derapata" or "virata")
    {
        /* Un assetto cercato da Flight Attitudes: in fila in uno script solo, poi un calcolo per processo. Derapata: incidenza, tre comandi e caso base. Virata: rotazioni, incidenza e caso base. */
        Esito.Titolo($"UN ASSETTO IN PARALLELO, {caso}");
        CondizioneVolo inVolo = volo with { DerapataGradi = caso == "derapata" ? 25.0 : 0.0 };
        ScriptVspAero intero = ScrittoreScriptVspAero.ScriviCalcoli(superfici[0], inVolo, Path.Combine(lavoro, caso, "a.vsp3"), 24, true, [.. superfici.Skip(1)], senzaRotazioni: true);
        string filePolare = Path.ChangeExtension(intero.PercorsoVsp3, ".polar");
        (EsitoVspScript Uscita, double Secondi) Misura(ScriptVspAero script)
        {
            Stopwatch cronometro = Stopwatch.StartNew();
            return (EsecutoreVspScript.EseguiParti(openVsp, script, 900, CancellationToken.None, daLeggere: filePolare), cronometro.Elapsed.TotalSeconds);
        }
        static string[] Righe(EsitoVspScript uscita) => [.. uscita.Uscita.Split('\n', StringSplitOptions.TrimEntries).Where(riga => riga.StartsWith(ScrittoreScriptVspAero.Prefisso + ";", StringComparison.Ordinal))];
        var fila = Misura(intero with { Parti = [] });
        Console.WriteLine($"  uno alla volta: {fila.Secondi:0.0} s, {Righe(fila.Uscita).Length} righe");
        var insieme = Misura(intero);
        esito.Verifica($"{intero.Parti.Count} calcoli insieme: le stesse righe, nello stesso ordine", fila.Uscita.Riuscita && insieme.Uscita.Riuscita && Righe(fila.Uscita).SequenceEqual(Righe(insieme.Uscita)),
            $"{insieme.Secondi:0.0} s, diverse {Righe(fila.Uscita).Zip(Righe(insieme.Uscita)).Count(coppia => coppia.First != coppia.Second)}");
        CoefficientiVspAero? a = LettorePolareVspAero.Leggi(fila.Uscita.FileLetto ?? ""), b = LettorePolareVspAero.Leggi(insieme.Uscita.FileLetto ?? "");
        esito.Verifica("lo stesso .polar del caso base", a is not null && a == b, $"CL {a?.CL} e {b?.CL}, CD {a?.CD} e {b?.CD}");
        foreach (var coppia in Righe(fila.Uscita).Zip(Righe(insieme.Uscita)).Where(coppia => coppia.First != coppia.Second && coppia.First.Contains(";PASSO;")))
            Console.WriteLine($"    {coppia.First}\n    {coppia.Second}");
        return;
    }

    bool alta = caso == "stallo";
    Esito.Titolo(alta ? "POLARE AD ALTA INCIDENZA" : "POLARE DEL VELIVOLO, due deflessioni");
    string cartellaPolare = Path.Combine(lavoro, caso);
    ScriptVspAero calcolo = alta
        ? ScrittoreScriptVspAero.ScriviPolare(superfici, volo, 8, 20, 4, [], null, cartellaPolare, 15, nomeFile: "p")
        : ScrittoreScriptVspAero.ScriviPolare(superfici, volo, -2, 12, 4, [-6, 0], null, cartellaPolare, 15, nomeFile: "p");
    Stopwatch tempo = Stopwatch.StartNew();
    (EsitoVspScript stampato, _) = EsecutoreVspScript.ScriviEdEsegui(openVsp, calcolo.PercorsoScript, calcolo.Testo, calcolo.PercorsoVsp3, null, 600, CancellationToken.None);
    PolareVspAero? polare = PolareVspAero.Leggi(stampato.Uscita, out IReadOnlyList<string> problemi);
    esito.Verifica("polare letta", polare is not null, $"{tempo.Elapsed.TotalSeconds:0} s {string.Join(" ", problemi)}");
    if (polare is null) return;
        esito.Verifica("  ogni punto ha le sue strisce, e la somma dei cdo e il suo CDo", polare.Righe.All(riga => polare.CaricoDi(riga) is { } c && Math.Abs(c.Stazioni.Sum(s => s.Cdo!.Value * s.Area) / polare.Riferimenti.Sref - riga.CDo) < 2e-5), $"{polare.Carichi?.Count} casi");
        var corretta = ResistenzaProfilo.Applica(polare, superfici, volo, polari);
        esito.Verifica("  polare corretta in tutti i punti", corretta is not null, "");
        if (corretta is not { } finale) return;
        foreach ((RigaPolareVspAero a, RigaPolareVspAero b) in polare.Righe.Zip(finale.Polare.Righe))
            Console.WriteLine($"    de {a.DeflessioneGradi,4:0.0} alfa {a.IncidenzaGradi,5:0.0}  CL {a.CL,7:0.0000}  CDo {a.CDo:0.00000} -> {b.CDo:0.00000}  L/D {a.CL / a.CD,5:0.0} -> {b.CL / b.CD,5:0.0}  Cm {a.CMy,8:0.0000} -> {b.CMy,8:0.0000}");
        Console.WriteLine(finale.Rapporto.Testo());
    }

    #endregion
}
