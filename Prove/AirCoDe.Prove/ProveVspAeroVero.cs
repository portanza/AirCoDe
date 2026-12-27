using System.Diagnostics;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Calcoli VSPAERO veri sull'MDM-01 con superfici mobili deflesse. Lancia vspscript.exe: parte solo con --vspaero.
/// </summary>
/// <remarks>
/// Misure di FileEsempio/FileGH2.ghz (22 dic 2026). Lo stesso caso si calcola con due numeri di strisce: i
/// bordi delle superfici mobili cadono in punti diversi delle strisce, quindi se la correzione e giusta le
/// due curve cl c coincidono; un picco falso cambierebbe posto.
/// </remarks>
internal static class ProveVspAeroVero
{
    /// <remarks>Input: cartella di OpenVSP, cartella di lavoro, file di un profilo, sigla del solo caso da calcolare (a, b, c; null = tutti).</remarks>
    public static void Esegui(Esito esito, string openVsp, string lavoro, string profilo, string? soloCaso = null)
    {
        SuperficieMobile Mobile(string nome, TipoSuperficieMobile tipo, double inizio, double larghezza, double gradi)
            => new(nome, tipo, inizio, larghezza, 0.75, 0.75, 0.015, gradi);
        DefinizioneAla Ala(double radiceY, params SuperficieMobile[] mobili) => new("Wing", 1.72, 0, profilo, 0.25,
            [new TrattoAla(6.75, 0.58, -2, 0.25, 0, 0, profilo), new TrattoAla(0.28, 0.18, 37.33, 0.25, 0, 0, profilo)], new Punto3D(2.54, radiceY, 0), 1.0, true, 0, mobili);
        DefinizioneAla coda = new("Horizontal Tail", 0.88, 0, profilo, 0.25, [new TrattoAla(1.39, 0.45, 0, 0.25, 0, 0, profilo)],
            new Punto3D(7.251, 0, 1.5), 0, true, 0, [Mobile("Elevator", TipoSuperficieMobile.Elevator, 0, 1, -5)]);
        DefinizioneAla deriva = new("Vertical Tail", 1.0, 0, profilo, 0.25, [new TrattoAla(1.3, 0.73, 0, 0.25, 0, 0, profilo)], new Punto3D(6.2, 0, 0.2), 0, false, 90);
        CondizioneVolo volo = new(4.1, 0, new CorrenteAsintotica(34.7, 1.225), new Punto3D(2.836, 0, 0));

        SuperficieMobile flap = Mobile("Flap", TipoSuperficieMobile.Flap, 0.1, 0.49, 10), alettone = Mobile("Aileron", TipoSuperficieMobile.Aileron, 0.6, 0.35, 5);
        Caso("alettone a zero, coda e deriva", "a", [Ala(0, alettone with { DeflessioneGradi = 0 }), coda, deriva], 24, 31);
        Caso("flap 10, alettone 5, equilibratore -5", "b", [Ala(0, flap, alettone), coda, deriva], 24, 31);
        Caso("ala dal fianco della fusoliera, flap 10, alettone 5", "c", [Ala(0.32, flap, alettone), coda, deriva], 24, 31);

        /* Assetto in equilibrio: solo se chiesto per nome, sono piu calcoli con le derivate. */
        DefinizioneAla derivaConTimone = deriva with { SuperficiMobili = [Mobile("Rudder", TipoSuperficieMobile.Rudder, 0, 1, 0)] };
        foreach ((string sigla, double rollio, double derapata) in new[] { ("virata", 30.0, 0.0), ("scivolata", 0.0, 5.0), ("scivolata forte", 0.0, 25.0) })
            if (soloCaso == sigla)
                ProveAssetto.EseguiVero(esito, openVsp, lavoro, [Ala(0, alettone), coda, derivaConTimone], rollio, derapata);

#if PRO
        if (soloCaso == "casi")
            ProveCasi.EseguiVero(esito, openVsp, lavoro, [Ala(0, alettone with { DeflessioneGradi = 0 }), coda with { SuperficiMobili = [Mobile("Elevator", TipoSuperficieMobile.Elevator, 0, 1, 0)] }, deriva], volo.PoloMomenti);
#endif

        if (soloCaso == "punta")
            PuntaCheGira(esito, openVsp, lavoro, profilo);

        if (soloCaso == "coda")
            CaricoStabilizzatore(esito, openVsp, lavoro, profilo);

        void Caso(string nome, string sigla, IReadOnlyList<DefinizioneAla> superfici, params int[] numeriStrisce)
        {
            if (soloCaso is not null && soloCaso != sigla)
                return;
            Esito.Titolo(nome);
            List<(RisultatoCaricoApertura Grezzo, RisultatoCaricoApertura Corretto)> ali = [], code = [];
            foreach (int strisce in numeriStrisce)
            {
                string cartella = Path.Combine(lavoro, sigla + strisce), modello = Path.Combine(cartella, "AirCoDe_VSPAERO.vsp3");
                string script = ScrittoreScriptVspAero.ScriviCaricoApertura(superfici[0], volo, modello, strisce, calcolaDerivate: false, altreSuperfici: [.. superfici.Skip(1)]);
                Stopwatch orologio = Stopwatch.StartNew();
                (EsitoVspScript uscita, string? polare) = EsecutoreVspScript.ScriviEdEsegui(openVsp, Path.Combine(cartella, "AirCoDe_VSPAERO.vspscript"), script, modello,
                    Path.ChangeExtension(modello, ".polar"), 600, CancellationToken.None);
                File.WriteAllText(Path.Combine(cartella, "uscita.txt"), uscita.Uscita);
                RisultatoCaricoApertura? risultato = uscita.Riuscita ? LettoreUscitaVspAero.Leggi(uscita.Uscita) : null;
                esito.Verifica($"{strisce} strisce: VSPAERO finisce e i risultati si leggono", risultato is not null && polare is not null, $"{orologio.Elapsed.TotalSeconds:0} s, codice {uscita.CodiceUscita}");
                IReadOnlyList<RisultatoCaricoApertura>? parti = risultato?.PerSuperficie(superfici);
                esito.Verifica("  ogni superficie ha le sue strisce", parti is not null, $"{risultato?.Fogli.Count} fogli");
                if (risultato is null || parti is null)
                    continue;

                double pressioneDinamica = volo.Corrente.PressioneDinamica, superficieAla = CaratteristicheAla.Calcola(superfici[0]).Superficie;
                RisultatoCaricoApertura[] corrette = [.. superfici.Select((superficie, i) => parti[i].Corretto(superficie, out _))];
                int troncate = superfici.Select((superficie, i) => { parti[i].Corretto(superficie, out int numeroTroncate); return numeroTroncate; }).Sum();
                double prima = parti.Sum(parte => parte.Forze(pressioneDinamica)!.Value.Portanza), dopo = corrette.Sum(parte => parte.Forze(pressioneDinamica)!.Value.Portanza);
                esito.Verifica("  forze conservate dalla correzione, nessuna striscia troncata", Math.Abs(prima - dopo) < 1e-6 && troncate == 0, $"L {dopo:0.0} N, troncate {troncate}");
                esito.Verifica("  somma delle strisce = CLtot", Math.Abs(dopo / (pressioneDinamica * superficieAla) / risultato.CL - 1) < 0.01, $"{dopo / (pressioneDinamica * superficieAla):0.0000} e {risultato.CL:0.0000}");

                /* I momenti delle strisce, superficie per superficie, devono dare quelli del .polar (attorno allo stesso polo). */
                Vettore3D? momento = parti.Aggregate((Vettore3D?)new Vettore3D(0, 0, 0), (somma, parte) => somma + parte.Momento(1.0));
                CoefficientiVspAero? coefficienti = polare is null ? null : LettorePolareVspAero.Leggi(polare);
                double corda = superficieAla / CaratteristicheAla.Calcola(superfici[0]).Apertura, apertura = CaratteristicheAla.Calcola(superfici[0]).Apertura;
                Vettore3D cm = momento is { } m ? new(m.X / (superficieAla * apertura), m.Y / (superficieAla * corda), m.Z / (superficieAla * apertura)) : default;
                esito.Verifica("  somma dei momenti delle superfici = CMx, CMy, CMz del .polar", momento is not null && coefficienti is { CmX: double cmX, CmZ: double cmZ }
                    && Math.Abs(cm.X - cmX) < 5e-5 && Math.Abs(cm.Y - coefficienti.Cm) < 5e-4 && Math.Abs(cm.Z - cmZ) < 5e-5,
                    $"({cm.X:0.00000}, {cm.Y:0.00000}, {cm.Z:0.00000}) e ({coefficienti?.CmX:0.00000}, {coefficienti?.Cm:0.00000}, {coefficienti?.CmZ:0.00000})");
                Punto3D? destra = parti[0].Semiala(true).CentroPressione(volo.PoloMomenti), sinistra = parti[0].Semiala(false).CentroPressione(volo.PoloMomenti);
                bool simmetrico = superfici[0].Mobili.All(mobile => mobile.Tipo != TipoSuperficieMobile.Aileron || mobile.DeflessioneGradi == 0.0);
                esito.Verifica(simmetrico ? "  CP delle semiali simmetrici ad alettone zero" : "  CP delle semiali diversi con gli alettoni deflessi",
                    destra is { } d && sinistra is { } s && Math.Abs(d.Y + s.Y) < 0.02 == simmetrico, $"destra ({destra?.X:0.000}, {destra?.Y:0.000}), sinistra ({sinistra?.X:0.000}, {sinistra?.Y:0.000}) m");
                ali.Add((parti[0], corrette[0]));
                code.Add((parti[1], corrette[1]));
            }

            if (ali.Count == 2)
            {
                Confronta("ala", superfici[0], ali);
                Confronta("coda", superfici[1], code);
            }
        }

        void Confronta(string nome, DefinizioneAla superficie, List<(RisultatoCaricoApertura Grezzo, RisultatoCaricoApertura Corretto)> casi)
        {
            IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(superficie);
            double Carico(StazioneCarico stazione) => stazione.Cl * CaricoApertura.Stazione(sezioni, stazione.Y).Corda;
            double massimo = casi[1].Corretto.Stazioni.Max(stazione => Math.Abs(Carico(stazione)));

            /* Carico della griglia fine interpolato nei centri dell'altra; alle estremita non si estrapola. */
            (double Scarto, double Y) Peggiore(RisultatoCaricoApertura griglia, RisultatoCaricoApertura grigliaFine) => griglia.Stazioni
                .Where(stazione => stazione.Y > grigliaFine.Stazioni[0].Y && stazione.Y < grigliaFine.Stazioni[^1].Y && Math.Abs(stazione.Y) - Math.Abs(superficie.PosizioneRadice.Y) > 0.1)
                .Select(stazione =>
                {
                    int i = Enumerable.Range(1, grigliaFine.Stazioni.Count - 1).First(k => grigliaFine.Stazioni[k].Y >= stazione.Y);
                    StazioneCarico precedente = grigliaFine.Stazioni[i - 1], successiva = grigliaFine.Stazioni[i];
                    double frazione = (stazione.Y - precedente.Y) / (successiva.Y - precedente.Y);
                    return (Math.Abs(Carico(stazione) - (Carico(precedente) + frazione * (Carico(successiva) - Carico(precedente)))) / massimo, stazione.Y);
                }).Max();

            var prima = Peggiore(casi[0].Grezzo, casi[1].Grezzo);
            var dopo = Peggiore(casi[0].Corretto, casi[1].Corretto);
            /* Sulla coda scarica pochi millesimi di cl c sono gia una frazione grande e dipendono dalla griglia di
               VSPAERO (13.4% ad alettone zero, con o senza correzione): li si chiede solo di non peggiorare. */
            esito.Verifica($"{nome}: stesso carico con due numeri di strisce", dopo.Scarto < 0.12 || dopo.Scarto < prima.Scarto + 0.005,
                $"scarto massimo {dopo.Scarto * 100:0.0}% a Y {dopo.Y:0.00} (senza correzione {prima.Scarto * 100:0.0}% a Y {prima.Y:0.00})");
            foreach (var (grezzo, corretto) in casi)
            {
                Console.WriteLine($"    {nome} cl c grezzo:   " + string.Join(" ", grezzo.Stazioni.Where(stazione => stazione.Y > 0).Select(stazione => $"{stazione.Y:0.00}:{Carico(stazione):0.000}")));
                Console.WriteLine($"    {nome} cl c corretto: " + string.Join(" ", corretto.Stazioni.Where(stazione => stazione.Y > 0).Select(stazione => $"{stazione.Y:0.00}:{Carico(stazione):0.000}")));
            }
        }
    }

    #region Timone con la punta che gira

    /// <summary>
    /// La deriva da sola col timone deflesso di 10 gradi, fermo sotto la punta, con la punta che gira e lungo fino in cima: VSPAERO deve accettare il sub-surface
    /// profondo quasi tutta la corda, e la punta deve dare forza laterale in piu, dallo stesso lato.
    /// </summary>
    private static void PuntaCheGira(Esito esito, string openVsp, string lavoro, string profilo)
    {
        Esito.Titolo("deriva sola, timone a 10 gradi: corto, con la punta che gira, lungo");
        SuperficieMobile timone = new("Rudder", TipoSuperficieMobile.Rudder, 0.18, 0.82, 0.6, 0.6, 0.015, 10);
        DefinizioneAla deriva = new("Vertical Tail", 1.259, 0, profilo, 0.25,
            RaccordoEstremita.Applica([new TrattoAla(1.07, 0.7, 36, 0.25, 0, 0, profilo), new TrattoAla(0.18, 0.3, 50, 0.25, 0, 0, profilo)], 1.259, 0, 6), new Punto3D(0, 0, 0), 0, false, 90, [timone]);
        CondizioneVolo volo = new(0, 0, new CorrenteAsintotica(36.3, 1.225), new Punto3D(0, 0, 0));

        double? Laterale(string sigla, SuperficieMobile mobile) => Calcola(sigla, deriva with { SuperficiMobili = [mobile] })?.CmX;
        CoefficientiVspAero? Calcola(string sigla, DefinizioneAla provata)
        {
            string cartella = Path.Combine(lavoro, sigla), modello = Path.Combine(cartella, "AirCoDe_VSPAERO.vsp3");
            (EsitoVspScript uscita, string? polare) = EsecutoreVspScript.ScriviEdEsegui(openVsp, Path.Combine(cartella, "AirCoDe_VSPAERO.vspscript"),
                ScrittoreScriptVspAero.ScriviCaricoApertura(provata, volo, modello, 24, calcolaDerivate: false), modello, Path.ChangeExtension(modello, ".polar"), 300, CancellationToken.None);
            CoefficientiVspAero? coefficienti = uscita.Riuscita && polare is not null ? LettorePolareVspAero.Leggi(polare) : null;
            if (polare is not null) File.WriteAllText(Path.Combine(cartella, "polare.txt"), polare);
            File.WriteAllText(Path.Combine(cartella, "uscita.txt"), uscita.Uscita);
            esito.Verifica($"{sigla}: VSPAERO finisce", coefficienti is not null, $"codice {uscita.CodiceUscita}, CMx {coefficienti?.CmX:0.00000}, CMz {coefficienti?.CmZ:0.00000}");
            return coefficienti;
        }

        /* Il timone corto ha la stessa cerniera e si ferma alla stessa centina: la differenza e solo la punta. Quello lungo ha un'altra cerniera, tirata fino in cima. */
        double? corto = Laterale("timone_corto", timone with { LarghezzaApertura = 1.07 / 1.25 - 0.18 }), gira = Laterale("punta_gira", timone with { PuntaMobile = true }), lungo = Laterale("timone_lungo", timone);
        esito.Verifica("la punta che gira aggiunge effetto, dallo stesso lato", gira / corto is > 1.02 and < 2.0, $"{gira / corto:0.000} volte il timone corto; il timone lungo {lungo / corto:0.000}");

        /* Le stesse derive, due e distanti: se i timoni girassero a specchio l'imbardata sarebbe quasi zero. */
        CoefficientiVspAero? due = Calcola("doppia_deriva", deriva with { Simmetrica = true, PosizioneRadice = new Punto3D(0, 1.4, 0), SuperficiMobili = [timone] }), una = Calcola("una_deriva", deriva);
        /* Il riferimento e la superficie stessa: con due derive S e b raddoppiano, quindi il momento vero e il coefficiente per 4. */
        double? rapporto = 4.0 * due?.CmZ / una?.CmZ;
        esito.Verifica("doppia deriva: i due timoni imbardano dallo stesso lato, il doppio di uno", rapporto is > 1.7 and < 2.3, $"{rapporto:0.00} volte una deriva sola");

        /* Lo stabilizzatore dell'MDM: la cerniera esce davanti alla punta, e gli ultimi 2 cm si muovono interi. VSPAERO deve accettare anche un pezzo cosi stretto. */
        DefinizioneAla stabilizzatore = new("Horizontal Tail", 0.735, 0, profilo, 0.25,
            RaccordoEstremita.Applica([new TrattoAla(1.43, 0.505, 2.8, 0.25, 0, 0, profilo), new TrattoAla(0.15, 0.15, 60, 0.25, 0, 0, profilo)], 0.735, 0, 6), new Punto3D(0, 0, 0), 0, true, 0,
            [new("Elevator", TipoSuperficieMobile.Elevator, 0, 1, 0.6, 0.6, 0.015, 5)]);
        double? intero = Calcola("equilibratore_in_punta", stabilizzatore)?.CL, fermo = Calcola("equilibratore_corto", stabilizzatore with { SuperficiMobili = [stabilizzatore.SuperficiMobili![0] with { LarghezzaApertura = 1.43 / 1.58 }] })?.CL;
        esito.Verifica("equilibratore fino in punta: poca portanza in piu di quello che si ferma alla centina", stabilizzatore.Mobili[0].HaCorno && intero / fermo is > 1.0 and < 1.15, $"{intero / fermo:0.000} volte");
    }

    #endregion

    #region Da dove viene la forma del carico sullo stabilizzatore

    /// <summary>
    /// Virata a 30 gradi di FileGH2.ghz (23 dic 2026), poi lo stesso caso cambiando una cosa alla volta: strisce, timone,
    /// equilibratore, ala, deriva. Stampa cl c dello stabilizzatore: si vede quale elemento fa gradini, avvallamento e asimmetria.
    /// </summary>
    private static void CaricoStabilizzatore(Esito esito, string openVsp, string lavoro, string profilo)
    {
        SuperficieMobile Mobile(string nome, TipoSuperficieMobile tipo, double inizio, double larghezza, double cerniera, double gradi)
            => new(nome, tipo, inizio, larghezza, cerniera, cerniera, 0.015, gradi);
        DefinizioneAla ala = new("Wing", 1.72, 0, profilo, 0.25,
            [new TrattoAla(6.75, 0.58, -2, 0.25, 0, 0, profilo), new TrattoAla(0.28, 0.18, 37.33, 0.25, 0, 0, profilo)], new Punto3D(2.54, 0, 0), 1.0, true, 0,
            [Mobile("Aileron", TipoSuperficieMobile.Aileron, 0.6, 0.35, 0.75, 0.4)]);
        DefinizioneAla Coda(double gradi) => new("Horizontal Tail", 0.88, 0, profilo, 0.25, [new TrattoAla(1.39, 0.45, 0, 0.25, 0, 0, profilo)],
            new Punto3D(6.34, 0, 0.05), 0, true, 0, [Mobile("Elevator", TipoSuperficieMobile.Elevator, 0, 1, 0.6, gradi)]);
        DefinizioneAla Deriva(double gradi) => new("Vertical Tail", 1.0, 0, profilo, 0.25, [new TrattoAla(1.3, 0.73, 36, 0.25, 0, 0, profilo)],
            new Punto3D(5.85, 0, 0.05), 0, false, 90, [Mobile("Rudder", TipoSuperficieMobile.Rudder, 0.18, 0.82, 0.6, gradi)]);
        CondizioneVolo volo = new(4.0, 0, new CorrenteAsintotica(36.3, 1.225), new Punto3D(2.836, 0, 0));

        Esito.Titolo("CARICO DELLO STABILIZZATORE, cl c x 1000");
        (string Nome, int Strisce, DefinizioneAla[] Superfici)[] casi =
        [
            ("canvas", 15, [ala, Coda(-3.1), Deriva(2.2)]),
            ("strisce30", 30, [ala, Coda(-3.1), Deriva(2.2)]),
            ("timone0", 15, [ala, Coda(-3.1), Deriva(0)]),
            ("equilibratore0", 15, [ala, Coda(0), Deriva(2.2)]),
            ("senzaderiva", 15, [ala, Coda(-3.1)]),
            ("solocoda", 15, [Coda(-3.1)]),
        ];
        foreach ((string nome, int strisce, DefinizioneAla[] superfici) in casi)
        {
            string cartella = Path.Combine(lavoro, "coda_" + nome), modello = Path.Combine(cartella, "AirCoDe_VSPAERO.vsp3");
            string script = ScrittoreScriptVspAero.ScriviCaricoApertura(superfici[0], volo, modello, strisce, calcolaDerivate: false, altreSuperfici: [.. superfici.Skip(1)]);
            Stopwatch orologio = Stopwatch.StartNew();
            (EsitoVspScript uscita, _) = EsecutoreVspScript.ScriviEdEsegui(openVsp, Path.Combine(cartella, "AirCoDe_VSPAERO.vspscript"), script, modello,
                Path.ChangeExtension(modello, ".polar"), 600, CancellationToken.None);
            int indice = Array.FindIndex(superfici, superficie => superficie.Nome == "Horizontal Tail");
            RisultatoCaricoApertura? stabilizzatore = uscita.Riuscita ? LettoreUscitaVspAero.Leggi(uscita.Uscita)?.PerSuperficie(superfici)?[indice] : null;
            esito.Verifica(nome, stabilizzatore is not null, $"{orologio.Elapsed.TotalSeconds:0} s");
            if (stabilizzatore is null) continue;
            IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(superfici[indice]);
            Console.WriteLine($"    L = {stabilizzatore.Forze(volo.Corrente.PressioneDinamica)!.Value.Portanza:0.0} N   " + string.Join(" ", stabilizzatore.Stazioni.OrderBy(stazione => stazione.Y)
                .Select(stazione => $"{stazione.Y:0.00}:{1000 * stazione.Cl * CaricoApertura.Stazione(sezioni, stazione.Y).Corda:0.0}")));
        }
    }

    #endregion
}
