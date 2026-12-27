using System.Runtime.CompilerServices;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Prove dei picchi dove due superfici si toccano, sulle strisce di calcoli veri.
/// </summary>
/// <remarks>
/// Riferimenti/contatto-*.txt: MDM-01, VSPAERO 3.57.1 del 27 dic 2026, un caso per riga di <see cref="Casi"/>. Il controllo non viene dal codice. Sono le forze nella scia
/// (CFiwx, CFiwy, CFiwz del .polar), e soprattutto lo stesso velivolo con la deriva che attraversa il piano di coda di 10 cm: OpenVSP unisce le due superfici e
/// il picco non nasce. La forza laterale nella scia da sola non basta: anche senza contatto differisce del 7% da quella sulle superfici.
/// </remarks>
internal static class ProveContatto
{
    #region Dati dei calcoli

    private const double Alfa = 8.452127376828194;
    private static readonly Punto3D Polo = new(2.958603506446975, -0.0008592259691474421, 0.0005556093427854958);
    private static readonly RiferimentiVspAero Riferimenti = new(15.76901182790374, 14.057869030931379, 1.1217213500287526, Polo);

    /// <summary>Un calcolo: file, incidenza e gradi della coda, doppia deriva, forza nella scia divisa per q Sref, coefficienti del .polar.</summary>
    private sealed record Caso(string File, double Incidenza, double Coda, bool Doppia, double RadiceDeriva, Vettore3D Scia, CoefficientiVspAero Totali);

    private static readonly Caso[] Casi =
    [
        new("derapata", Alfa, 0, false, 0.05, new(-0.114974002, -0.059252851, 0.805501774), new(Alfa, 0.17, 0.814630475582, 0.016985358401, 0.029637267968, 0.046622626369, 17.472856830075, 0.568720456930, -0.118800822828, 0.004566330066, -0.018595188271)),
        new("griglia-fitta", Alfa, 0, false, 0.05, new(-0.114498390, -0.059643349, 0.805403482), new(Alfa, 0.17, 0.817635894784, 0.017008969577, 0.029235324801, 0.046244294378, 17.68, 0.58, -0.129491376354, 0.004709036438, -0.018709044521)),
        new("coda-incidenza", Alfa, 1.5, false, 0.05, new(-0.110240687, -0.059209351, 0.798551869), new(Alfa, 0.17, 0.836040893754, 0.016840667624, 0.041357030995, 0.058197698619, 14.37, 0.43, -0.215773917409, 0.008319164586, -0.016085351594)),
        new("coda-incidenza-negativa", Alfa, -3, false, 0.05, new(-0.111025254, -0.054380790, 0.770971530), new(Alfa, 0.17, 0.781275811096, 0.016820206686, 0.029820400912, 0.046640607598, 16.75, 0.52, -0.036256039641, 0.005325916278, -0.016492462558)),
        new("attraversa", Alfa, 0, false, -0.05, new(-0.111446499, -0.054261064, 0.801360455), new(Alfa, 0.17, 0.806952918530, 0.016909474283, 0.026535272504, 0.043444746787, 18.57, 0.62, -0.098309948464, 0.004577815133, -0.016567597308)),
        new("attraversa-incidenza", Alfa, 1.5, false, -0.05, new(-0.113418575, -0.056396971, 0.812604991), new(Alfa, 0.17, 0.819573735780, 0.016956572942, 0.028332464840, 0.045289037782, 18.10, 0.60, -0.138200805990, 0.004908182681, -0.016906206690)),
        new("attraversa-poco", Alfa, 1.5, false, 0.0, new(-0.114795005, -0.058712911, 0.813903999), new(Alfa, 0.17, 0.820028921898, 0.016989770046, 0.031707466564, 0.048697236610, 16.84, 0.54, -0.138515108076, 0.004915321273, -0.017637065650)),
        new("doppia-deriva", Alfa, 0, true, 0.05, new(-0.113398147, -0.002543523, 0.893569901), new(Alfa, 0.17, 0.907240227429, 0.019121239203, 0.023649857542, 0.042771096745, 21.2, 0.88, -0.063841495547, 0.002289732655, -0.000811602733)),
        new("senza-derapata", 4, 0, false, 0.05, new(-0.027530383, -0.002952859, 0.461530648), new(4, 0.17, 0.460953977900, 0.014849709986, 0.005814336341, 0.020664046327, 22.3, 0.9, 0.032570839413, 0.002225171635, -0.000757293564)),
    ];

    /// <summary>Ala, piano di coda e deriva del calcolo. L'ala e semplificata in punta: non tocca niente.</summary>
    private static DefinizioneAla[] Superfici(Caso caso)
    {
        TrattoAla Tratto(double apertura, double corda, double freccia, double posizione = 0) => new(apertura, corda, freccia, posizione, 0, 0, null);
        return
        [
            new("Wing", 1.72, 0, null, 0.25, [Tratto(6.75, 0.58, -2, 0.25), Tratto(0.28, 0.18, 45)], new Punto3D(2.62, 0, 0), 1, true),
            new("Horizontal Tail", 0.735, 0, null, 0.25,
                [Tratto(1.43, 0.505, 2.8, 0.25), Tratto(0.025, 0.49178807303807304, 24.775742431698053), Tratto(0.025, 0.4601942501942502, 50.344654334405654), Tratto(0.025, 0.4102185314685315, 62.865631585706865), Tratto(0.075, 0.2, 73)],
                new Punto3D(6.34, 0, 0.05), caso.Coda, true),
            new("Vertical Tail", 1.259, 0, null, 0.25, [Tratto(1.07, 0.7, 36, 0.25), Tratto(0.18, 0.3, 68)], new Punto3D(5.85, caso.Doppia ? 1.45 : 0, caso.RadiceDeriva), 0, caso.Doppia, 90),
        ];
    }

    private static string Cartella([CallerFilePath] string sorgente = "") => Path.Combine(Path.GetDirectoryName(sorgente)!, "Riferimenti");

    private static RisultatoCaricoApertura Leggi(string nome) => LettoreUscitaVspAero.Leggi(File.ReadAllText(Path.Combine(Cartella(), $"contatto-{nome}.txt")))!;

    private static CaricoSenzaContatto? Correggi(RisultatoCaricoApertura carico, Caso caso) => ContattoSuperfici.Applica(carico, Superfici(caso), Polo, caso.Incidenza);

    private static Vettore3D Forza(RisultatoCaricoApertura carico) => carico.Risultante(1.0)!.Value * (1.0 / Riferimenti.Sref);

    private static Vettore3D Momento(RisultatoCaricoApertura carico) => carico.Stazioni.Aggregate(default(Vettore3D), (somma, striscia) => somma + striscia.Momento!.Value);

    #endregion

    #region Prove

    /// <summary>Esegue le prove del contatto fra superfici.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Strisce lette da VSPAERO: i conti tornano con i totali del .polar");
        foreach (Caso caso in Casi)
        {
            RisultatoCaricoApertura grezzo = Leggi(caso.File);
            Vettore3D f = Forza(grezzo), m = Momento(grezzo);
            (double seno, double coseno) = Math.SinCos(caso.Incidenza * Math.PI / 180.0);
            double cl = f.Z * coseno - f.X * seno, cmx = m.X / (Riferimenti.Sref * Riferimenti.Bref), cmy = m.Y / (Riferimenti.Sref * Riferimenti.Cref), cmz = m.Z / (Riferimenti.Sref * Riferimenti.Bref);
            esito.Verifica($"{caso.File}: portanza e momenti delle strisce = totali", Math.Abs(cl - caso.Totali.CL) < 2e-3 && Math.Abs(cmx - caso.Totali.CmX!.Value) < 2e-4 && Math.Abs(cmy - caso.Totali.Cm) < 2e-3 && Math.Abs(cmz - caso.Totali.CmZ!.Value) < 2e-4,
                $"CL {cl:0.0000} e {caso.Totali.CL:0.0000}; CMx {cmx:0.00000}, CMy {cmy:0.00000}, CMz {cmz:0.00000}");
        }

        Esito.Titolo("Superfici a contatto: picchi fra deriva e piano di coda");

        #region Con il modello pulito il calcolo e regolare

        /* Stessi gradi di coda in piu, stesso momento in piu: -8.2 centesimi in 3 gradi (caso -3, CMy -0.015853), -4.0 in 1.5. */
        double pendenza = (Casi[5].Totali.Cm - Casi[4].Totali.Cm) / 1.5, primaPendenza = (Casi[4].Totali.Cm + 0.015853) / 3.0;
        esito.Verifica("deriva che attraversa: il momento cresce in proporzione all'incidenza della coda", Math.Abs(pendenza / primaPendenza - 1) < 0.05, $"{primaPendenza:0.0000} e {pendenza:0.0000} per grado");

        #endregion

        #region La forza totale si avvicina a quella della scia

        foreach (Caso caso in Casi.Where(caso => !caso.File.StartsWith("attraversa")))
        {
            RisultatoCaricoApertura grezzo = Leggi(caso.File);
            CaricoSenzaContatto? corretto = Correggi(grezzo, caso);
            if (caso.File == "senza-derapata")
            {
                esito.Verifica("senza derapata niente da correggere", corretto is null, "null");
                continue;
            }
            Vettore3D prima = Forza(grezzo) - caso.Scia, dopo = Forza(corretto!.Carico) - caso.Scia;
            esito.Verifica($"{caso.File}: piu vicina alla forza nella scia", (dopo with { X = 0 }).Modulo < (prima with { X = 0 }).Modulo,
                $"scarto di CFx, CFy, CFz da ({prima.X:0.0000}, {prima.Y:0.0000}, {prima.Z:0.0000}) a ({dopo.X:0.0000}, {dopo.Y:0.0000}, {dopo.Z:0.0000}), {corretto.Strisce} strisce");
        }

        #endregion

        #region Confronto con la deriva che attraversa il piano di coda

        /* Lo stesso velivolo con il modello pulito: la correzione deve avvicinare forze e momenti a quelli, e dove e grande deve avvisare. */
        foreach ((Caso appoggiata, Caso attraversa, bool grande) in new[] { (Casi[0], Casi[4], false), (Casi[2], Casi[5], true) })
        {
            CaricoSenzaContatto corretto = Correggi(Leggi(appoggiata.File), appoggiata)!;
            CoefficientiVspAero prima = appoggiata.Totali, dopo = corretto.Coefficienti(prima, Riferimenti)!, pulito = attraversa.Totali;
            esito.Verifica($"{appoggiata.File}: CL, CMy e CMz piu vicini a quelli della deriva che attraversa", Math.Abs(dopo.CL - pulito.CL) < Math.Abs(prima.CL - pulito.CL) && Math.Abs(dopo.Cm - pulito.Cm) < Math.Abs(prima.Cm - pulito.Cm),
                $"CL {prima.CL:0.0000} -> {dopo.CL:0.0000} (pulito {pulito.CL:0.0000}), CMy {prima.Cm:0.0000} -> {dopo.Cm:0.0000} ({pulito.Cm:0.0000}), CMz {prima.CmZ:0.0000} -> {dopo.CmZ:0.0000} ({pulito.CmZ:0.0000})");
            esito.Verifica($"{appoggiata.File}: avviso {(grande ? "si" : "no")}", corretto.Grande == grande, $"correzione {corretto.Forza.Modulo / corretto.Carico.Risultante(1.0)!.Value.Modulo:P1} della forza");
            esito.Verifica($"{attraversa.File}: superfici unite, il risultato non si tocca", Correggi(Leggi(attraversa.File), attraversa) is null, "null");
        }
        double laterale = Forza(Correggi(Leggi(Casi[0].File), Casi[0])!.Carico).Y, lateralePulita = Forza(Leggi(Casi[4].File)).Y;
        esito.Verifica("derapata: forza laterale corretta entro il 2% di quella della deriva che attraversa", Math.Abs(laterale / lateralePulita - 1) < 0.02, $"{laterale:0.0000} e {lateralePulita:0.0000}");

        #endregion

        /* Radice 5 cm sotto il piano di coda: da quella parte c'e una striscia sola, che tocca. E comunque un attraversamento, e il momento e gia quello dei 10 cm. */
        Caso poco = Casi.First(caso => caso.File == "attraversa-poco");
        esito.Verifica("attraversa-poco: con una striscia sola sotto il piano di coda il risultato non si tocca", Correggi(Leggi(poco.File), poco) is null, "null");
        esito.Verifica("5 o 10 cm sotto: stessi CL e CMy", Math.Abs(poco.Totali.CL - Casi[5].Totali.CL) < 0.001 && Math.Abs(poco.Totali.Cm - Casi[5].Totali.Cm) < 0.001, $"CMy {poco.Totali.Cm:0.0000} e {Casi[5].Totali.Cm:0.0000}");
        esito.Verifica("radice spostata di 1 mm: e ancora un appoggio, si corregge", Correggi(Leggi(Casi[2].File), Casi[2] with { RadiceDeriva = 0.049 }) is not null, "corretta");

        Caso derapata = Casi[0];
        RisultatoCaricoApertura vero = Leggi(derapata.File);
        CaricoSenzaContatto carico = Correggi(vero, derapata)!;
        double Laterale(Vettore3D forza) => forza.Y;
        esito.Verifica("derapata: forza laterale da 10% di scarto a meno del 2%", Math.Abs(Laterale(Forza(vero)) / derapata.Scia.Y - 1) > 0.09 && Math.Abs(Laterale(Forza(carico.Carico)) / derapata.Scia.Y - 1) < 0.02,
            $"strisce {Laterale(Forza(vero)):0.0000}, corretta {Laterale(Forza(carico.Carico)):0.0000}, scia {derapata.Scia.Y:0.0000}");
        Caso incidenza = Casi[2];
        CaricoSenzaContatto conIncidenza = Correggi(Leggi(incidenza.File), incidenza)!;
        esito.Verifica("coda con 1.5 gradi di incidenza: forza verticale da 4% di scarto a meno dell'1%", Math.Abs(Forza(Leggi(incidenza.File)).Z / incidenza.Scia.Z - 1) > 0.04 && Math.Abs(Forza(conIncidenza.Carico).Z / incidenza.Scia.Z - 1) < 0.01,
            $"strisce {Forza(Leggi(incidenza.File)).Z:0.0000}, corretta {Forza(conIncidenza.Carico).Z:0.0000}, scia {incidenza.Scia.Z:0.0000}");

        #region Cambiano solo le strisce del contatto

        (StazioneCarico Prima, StazioneCarico Dopo)[] diverse = [.. vero.Stazioni.Zip(carico.Carico.Stazioni).Where(coppia => !coppia.First.Equals(coppia.Second))];
        esito.Verifica("cambiano tre strisce sole: la radice della deriva e le due centrali del piano di coda", diverse.Length == 3 && diverse.Count(coppia => coppia.Prima.Foglio == 3) == 1
            && diverse.All(coppia => Math.Abs(coppia.Prima.Y) < 0.03 && coppia.Prima.Z < 0.08), $"{diverse.Length} su {vero.Stazioni.Count}");
        esito.Verifica("posto, larghezza e area restano", diverse.All(coppia => (coppia.Prima.X, coppia.Prima.Y, coppia.Prima.Z, coppia.Prima.Larghezza, coppia.Prima.Area) == (coppia.Dopo.X, coppia.Dopo.Y, coppia.Dopo.Z, coppia.Dopo.Larghezza, coppia.Dopo.Area)), "ok");

        /* L'equilibratore deflesso allarga la striscia stampata: la forza deve essere quella della larghezza vera, e il carico disegnato deve restare piano. */
        foreach (Caso caso in Casi[..2])
        {
            RisultatoCaricoApertura coda = Correggi(Leggi(caso.File), caso)!.Carico.PerSuperficie(Superfici(caso))![1].ConLarghezzeVere(Superfici(caso)[1]);
            StazioneCarico[] destra = [.. coda.Stazioni.Where(striscia => striscia.Y > 0).OrderBy(striscia => striscia.Y).Take(4)];
            esito.Verifica($"{caso.File}: il centro del piano di coda ha il carico delle vicine, senza gobbe", Math.Abs(destra[0].Cl / destra[2].Cl - 1) < 0.02, string.Join(" ", destra.Select(striscia => striscia.Cl.ToString("0.000"))));
        }

        #endregion

        #region Dove il contatto non c'e non cambia niente

        DefinizioneAla[] superfici = Superfici(derapata);
        CaricoSenzaContatto? Con(RisultatoCaricoApertura strisce, params DefinizioneAla[] geometria) => ContattoSuperfici.Applica(strisce, geometria, Polo, Alfa);
        RisultatoCaricoApertura Sposta(double dx, double dz) => vero with { Stazioni = [.. vero.Stazioni.Select(striscia => striscia.Foglio == 3 ? striscia with { X = striscia.X + dx, Z = striscia.Z + dz } : striscia)] };
        DefinizioneAla Deriva(double dx, double dz) => superfici[2] with { PosizioneRadice = new Punto3D(superfici[2].PosizioneRadice.X + dx, 0, superfici[2].PosizioneRadice.Z + dz) };
        esito.Verifica("deriva staccata di 10 cm: niente da correggere", Con(Sposta(0, 0.1), superfici[0], superfici[1], Deriva(0, 0.1)) is null, "null");
        esito.Verifica("deriva dietro al piano di coda: niente da correggere", Con(Sposta(3, 0), superfici[0], superfici[1], Deriva(3, 0)) is null, "null");
        esito.Verifica("una superficie sola: niente da correggere", Con(vero.DelFoglio(1), superfici[0]) is null, "null");
        esito.Verifica("strisce che non sono di queste superfici: niente", Con(vero, superfici[0], superfici[1]) is null, "null");
        esito.Verifica("senza le forze per striscia: niente", Con(vero with { Stazioni = [.. vero.Stazioni.Select(striscia => striscia with { Forza = null })] }, superfici) is null, "null");
        esito.Verifica("corretto due volte e come una", Correggi(carico.Carico, derapata) is null, "null");

        #endregion

        #region Una striscia tagliata accanto non si copia

        /* La seconda striscia della deriva diventa il pezzo troncato vero del bordo del timone: la radice non deve prenderne il carico. */
        StazioneCarico[] deriva = [.. vero.DelFoglio(3).Stazioni.OrderBy(striscia => striscia.Z)];
        StazioneCarico pezzo = deriva.MinBy(striscia => striscia.Area / striscia.Larghezza / (1.3 - striscia.Z))!;
        RisultatoCaricoApertura tagliata = vero with { Stazioni = [.. vero.Stazioni.Select(striscia => striscia.Equals(deriva[1]) ? striscia with { Forza = pezzo.Forza, Cd = pezzo.Cd, Cl = pezzo.Cl } : striscia)] };
        double normale = carico.Carico.DelFoglio(3).Stazioni.MinBy(striscia => striscia.Z)!.Forza!.Value.Y, conTaglio = Correggi(tagliata, derapata)!.Carico.DelFoglio(3).Stazioni.MinBy(striscia => striscia.Z)!.Forza!.Value.Y;
        esito.Verifica("una striscia tagliata dal bordo del timone accanto alla radice non si copia", Math.Abs(pezzo.Forza!.Value.Y) < 0.1 && Math.Abs(conTaglio / normale - 1) < 0.1, $"cy {conTaglio:0.000}, senza taglio {normale:0.000}, pezzo {pezzo.Forza!.Value.Y:0.000}");

        #endregion

        #region Senza salti quando il picco cresce

        /* Il picco cresce a poco a poco: la forza corretta non deve saltare, altrimenti la ricerca dell'assetto non converge. */
        double Cresce(double quota)
        {
            RisultatoCaricoApertura misto = vero with { Stazioni = [.. vero.Stazioni.Zip(carico.Carico.Stazioni).Select(coppia => coppia.First.Equals(coppia.Second) ? coppia.First
                : coppia.Second with { Forza = coppia.Second.Forza + (coppia.First.Forza - coppia.Second.Forza) * quota })] };
            return Forza(Correggi(misto, derapata)?.Carico ?? misto).Y;
        }
        double[] andamento = [.. Enumerable.Range(0, 101).Select(i => Cresce(i / 100.0))];
        double salto = andamento.Zip(andamento.Skip(1)).Max(coppia => Math.Abs(coppia.First - coppia.Second));
        esito.Verifica("la correzione entra senza salti", salto < 0.05 * Math.Abs(Forza(vero).Y - Forza(carico.Carico).Y), $"passo piu grande {salto:0.00000}, tutta la correzione {Math.Abs(Forza(vero).Y - Forza(carico.Carico).Y):0.00000}");

        #endregion

        #region Totali coerenti con le strisce

        foreach (Caso caso in Casi.Where(caso => caso.File != "senza-derapata" && !caso.File.StartsWith("attraversa")))
        {
            RisultatoCaricoApertura prima = Leggi(caso.File);
            CaricoSenzaContatto dopo = Correggi(prima, caso)!;
            CoefficientiVspAero totali = dopo.Coefficienti(caso.Totali, Riferimenti)!;
            Vettore3D f = Forza(dopo.Carico), m = Momento(dopo.Carico);
            (double seno, double coseno) = Math.SinCos(caso.Incidenza * Math.PI / 180.0);
            esito.Verifica($"{caso.File}: totali corretti = somma delle strisce corrette", (dopo.Forza * (1 / Riferimenti.Sref) - (f - Forza(prima))).Modulo < 1e-12 && Math.Abs(totali.CL - (f.Z * coseno - f.X * seno)) < 2e-3
                && Math.Abs(totali.Cm - m.Y / (Riferimenti.Sref * Riferimenti.Cref)) < 2e-3 && Math.Abs(totali.CmZ!.Value - m.Z / (Riferimenti.Sref * Riferimenti.Bref)) < 2e-4
                && Math.Abs(totali.CD - totali.CDo - totali.CDi) < 1e-6 && totali.CDi > 0 && Math.Abs(totali.Efficienza - totali.CL / totali.CD) < 1e-9,
                $"CL {caso.Totali.CL:0.0000} -> {totali.CL:0.0000}, CD {caso.Totali.CD:0.0000} -> {totali.CD:0.0000}, CMy {caso.Totali.Cm:0.0000} -> {totali.Cm:0.0000}");
        }
        esito.Verifica("il momento d'imbardata segue la forza tolta in coda", carico.Momento.Z / carico.Forza.Y is > 3.3 and < 4.5, $"braccio {carico.Momento.Z / carico.Forza.Y:0.00} m");
        esito.Verifica("XFOIL cambia i coefficienti come prima", derapata.Totali.ConVariazione(-0.004, default) is var xfoil && xfoil.CL == derapata.Totali.CL && xfoil.CDi == derapata.Totali.CDi && xfoil.FattoreOswald == derapata.Totali.FattoreOswald
            && xfoil.CD == derapata.Totali.CD - 0.004, "ok");

        #endregion

        #region La polare e Span Load danno gli stessi numeri

        PolareVspAero Polare(Caso caso) => new(Riferimenti, [new RigaPolareVspAero(0, caso.Incidenza, caso.Totali.CL, caso.Totali.CDo, caso.Totali.CDi, caso.Totali.CD, caso.Totali.Cm)], [], null, [new CaricoPolareVspAero(0, caso.Incidenza, Leggi(caso.File))]);
        (PolareVspAero polare, int righe, bool avviso) = Polare(incidenza).SenzaContatto(Superfici(incidenza));
        CoefficientiVspAero daSpanLoad = conIncidenza.Coefficienti(incidenza.Totali, Riferimenti)!;
        esito.Verifica("stessi CL, CD e Cm nella polare e in Span Load", righe == 1 && avviso && Math.Abs(polare.Righe[0].CL - daSpanLoad.CL) < 1e-12 && Math.Abs(polare.Righe[0].CD - daSpanLoad.CD) < 1e-12 && Math.Abs(polare.Righe[0].CMy - daSpanLoad.Cm) < 1e-12
            && Math.Abs(polare.Righe[0].CD - polare.Righe[0].CDo - polare.Righe[0].CDi) < 1e-6, $"CL {polare.Righe[0].CL:0.0000}, CD {polare.Righe[0].CD:0.0000}, CMy {polare.Righe[0].CMy:0.0000}");
        PolareVspAero intatta = Polare(Casi[^1]);
        esito.Verifica("senza picchi la polare resta la stessa", ReferenceEquals(intatta.SenzaContatto(Superfici(Casi[^1])).Polare, intatta), "stesso oggetto");

        #endregion
    }

    #endregion
}
