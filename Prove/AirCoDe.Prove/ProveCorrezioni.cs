using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>
/// Prove delle correzioni nate dal confronto fra ACD e VSPAERO: rumore delle derivate, punto neutro dalla polare, accelerazione
/// tangenziale, superfici mobili divise in pezzi, punto di lavoro con la velocita data.
/// </summary>
internal static class ProveCorrezioni
{
    private const double RadiantiPerGrado = Math.PI / 180.0;

    public static void Esegui(Esito esito)
    {
        Rumore(esito);
        PuntoNeutroDallaPolare(esito);
        AccelerazioneTangenziale(esito);
        PezziDellaCerniera(esito);
        PuntaCheGira(esito);
        PuntoDiLavoro(esito);
    }

    #region Derivate senza rumore

    /// <summary>
    /// Si inventano derivate esatte, si sposta il caso base come fa VSPAERO e si controlla che la pulizia ridia quelle esatte.
    /// </summary>
    private static void Rumore(Esito esito)
    {
        Esito.Titolo("Derivate di VSPAERO senza rumore");
        RiferimentiVspAero riferimenti = new(15.74, 14.06, 1.12, new Punto3D(2.836, 0, 0));
        const double velocita = 36.3, incidenza = 4.0, spostamento = 3e-4;
        double passoAngolo = 0.01 * RadiantiPerGrado, passoRollio = 0.01 * riferimenti.Bref / (2 * velocita), passoBeccheggio = 0.01 * riferimenti.Cref / (2 * velocita), passoComando = 0.1 * RadiantiPerGrado;
        /* Cm vero: alfa -1.1, q -9, equilibratore -1.05, il resto 0. Il caso base sta piu in basso di 3 decimillesimi: ogni differenza ne prende. */
        (string Colonna, double Vera, double Passo)[] beccheggio =
            [("Alpha", -1.1, passoAngolo), ("Beta", 0, passoAngolo), ("p", 0, passoRollio), ("q", -9, passoBeccheggio), ("r", 0, passoRollio), ("Aileron", 0, passoComando), ("Elevator", -1.05, passoComando)];
        List<string> righe = [.. beccheggio.Select(voce => FormattableString.Invariant($" AIRCODE;STAB;CMm_{voce.Colonna};{voce.Vera + spostamento / voce.Passo:R}"))];
        righe.AddRange([" AIRCODE;STAB;CL_Total;0.5", " AIRCODE;STAB;CL_Alpha;5.1", " AIRCODE;STAB;CL_Beta;0", " AIRCODE;STAB;CL_q;8", " AIRCODE;STAB;CD_q;-0.54", " AIRCODE;STAB;CFx_q;0", " AIRCODE;STAB;CFz_q;0", " AIRCODE;STAB;CMl_Alpha;0.02", " AIRCODE;STAB;CMl_p;-0.57"]);

        DerivateStabilitaVspAero senzaIncidenze = DerivateStabilitaVspAero.Leggi(string.Join("\n", righe))!.SenzaRumore(riferimenti, velocita, incidenza, 0, ["Aileron", "Rudder"]);
        double Letta(DerivateStabilitaVspAero derivate, string nome) => derivate.Valori[nome];
        esito.Verifica("Cm_q e Cm_equilibratore tornano esatte", Math.Abs(Letta(senzaIncidenze, "CMm_q") + 9) < 1e-6 && Math.Abs(Letta(senzaIncidenze, "CMm_Elevator") + 1.05) < 1e-6,
            $"{Letta(senzaIncidenze, "CMm_q"):0.0000}, {Letta(senzaIncidenze, "CMm_Elevator"):0.0000}");
        esito.Verifica("Cm_alfa torna esatta e il margine statico ne segue", Math.Abs(Letta(senzaIncidenze, "CMm_Alpha") + 1.1) < 1e-6 && Math.Abs(Letta(senzaIncidenze, "SM") - 1.1 / 5.1) < 1e-6,
            $"{Letta(senzaIncidenze, "CMm_Alpha"):0.0000}, SM {Letta(senzaIncidenze, "SM"):P1}");
        esito.Verifica("per simmetria: beccheggio da p nullo, rollio da alfa nullo, rollio da p intatto",
            Letta(senzaIncidenze, "CMm_p") == 0 && Letta(senzaIncidenze, "CMl_Alpha") == 0 && Letta(senzaIncidenze, "CMl_p") == -0.57, "ok");

        /* Due incidenze a un grado: CL 0.5 e 0.59, CDi = CL^2 / 80, CDo costante, Cm da 0.001 a -0.018. */
        double Resistenza(double portanza) => 0.0085 + portanza * portanza / 80;
        string due = string.Join("\n", righe) + FormattableString.Invariant($"\n AIRCODE;ALFA;5;0.59;{Resistenza(0.59):R};{0.59 * 0.59 / 80:R};-0.018\n AIRCODE;ALFA;4;0.5;{Resistenza(0.5):R};{0.25 / 80:R};0.001");
        DerivateStabilitaVspAero conIncidenze = DerivateStabilitaVspAero.Leggi(due)!.SenzaRumore(riferimenti, velocita, incidenza, 0, ["Aileron", "Rudder"]);
        double pendenzaPortanza = 0.09 / RadiantiPerGrado, pendenzaBeccheggio = -0.019 / RadiantiPerGrado;
        esito.Verifica("pendenze con l'incidenza dalle due righe ALFA", Math.Abs(Letta(conIncidenze, "CL_Alpha") - pendenzaPortanza) < 1e-9 && Math.Abs(Letta(conIncidenze, "CMm_Alpha") - pendenzaBeccheggio) < 1e-9
            && Math.Abs(Letta(conIncidenze, "SM") + pendenzaBeccheggio / pendenzaPortanza) < 1e-9, $"CL_a {Letta(conIncidenze, "CL_Alpha"):0.000}, SM {Letta(conIncidenze, "SM"):P1}");
        esito.Verifica("CD_q = 2 CDi CL_q / CL, positiva", Math.Abs(Letta(conIncidenze, "CD_q") - 2 * 0.25 / 80 * 8 / 0.5) < 1e-9, $"{Letta(conIncidenze, "CD_q"):0.0000}, da VSPAERO -0.54");

        DerivateStabilitaVspAero derapata = DerivateStabilitaVspAero.Leggi(due)!.SenzaRumore(riferimenti, velocita, incidenza, 5, ["Aileron", "Rudder"]);
        esito.Verifica("con derapata la simmetria non vale: gli altri valori restano", Letta(derapata, "CMl_Alpha") == 0.02 && Letta(derapata, "CD_q") == -0.54, "intatti");

        /* Derapata sotto la soglia: e ancora volo simmetrico, come per la virata. */
        DerivateStabilitaVspAero quasiNulla = DerivateStabilitaVspAero.Leggi(due)!.SenzaRumore(riferimenti, velocita, incidenza, 0.02, ["Aileron", "Rudder"]);
        esito.Verifica("derapata di 0.02 gradi: ripulite come a derapata nulla", Letta(quasiNulla, "CMm_q") == Letta(conIncidenze, "CMm_q") && Letta(quasiNulla, "CD_q") == Letta(conIncidenze, "CD_q"), "uguali");

        /* Raffica in virata: la derapata prima era nulla, dopo no; i comandi sono misurati con passi veri. Quelli non hanno rumore da togliere. */
        double[] caso = [0.03, 0, 0.5, 0, 0.001, 0];
        string Passo(string colonna, double gradi, params double[] pendenze) => " AIRCODE;PASSO;" + colonna + ";" + string.Join(";", new[] { gradi }.Concat(caso.Zip(pendenze, (valore, pendenza) => valore + pendenza * gradi * RadiantiPerGrado)).Select(valore => FormattableString.Invariant($"{valore:R}")));
        DerivateStabilitaVspAero raffica = DerivateStabilitaVspAero.Leggi(string.Join("\n", [.. righe.Select(riga => riga.Replace("CMm_", "CMy_")),
            Passo("Aileron", 2, 0.01, 0.02, 0.03, 0.2, 0.04, -0.01), Passo("Elevator", 2, 0.02, 0.01, 0.34, 0.005, -1.05, 0.006), Passo("Base", 0, 0, 0, 0, 0, 0, 0)]))!.SenzaRumore(riferimenti, velocita, incidenza, 0, ["Aileron", "Rudder"]);
        esito.Verifica("raffica in virata: le pendenze misurate dei comandi restano come sono", Math.Abs(Letta(raffica, "CMy_Elevator") + 1.05) < 1e-9 && Math.Abs(Letta(raffica, "CMx_Elevator") - 0.005) < 1e-9 && Math.Abs(Letta(raffica, "CMy_Aileron") - 0.04) < 1e-9,
            $"{Letta(raffica, "CMy_Elevator"):0.0000}, {Letta(raffica, "CMx_Elevator"):0.0000}, {Letta(raffica, "CMy_Aileron"):0.0000}");
        esito.Verifica("e Cm_q torna esatta come senza raffica", Math.Abs(Letta(raffica, "CMy_q") + 9) < 1e-6, $"{Letta(raffica, "CMy_q"):0.0000}");

        /* Una semiala sola: il beccheggio dipende davvero dal rollio e non si tocca. */
        DefinizioneAla ala = new("Ala", 1, 0, "p.dat", 0.25, [new TrattoAla(1, 0.9, 0, 0, 0, 0, null)], new Punto3D(0, 0, 0), 0, true, 0, []);
        DefinizioneAla deriva = ala with { Nome = "Deriva", Simmetrica = false, RotazioneXGradi = 90 }, semiala = ala with { Simmetrica = false };
        DerivateStabilitaVspAero mezza = DerivateStabilitaVspAero.Leggi(due)!.SenzaRumore(riferimenti, velocita, incidenza, 0, ["Aileron", "Rudder"], DerivateStabilitaVspAero.VelivoloSimmetrico([semiala]));
        esito.Verifica("ala e deriva in mezzo: simmetrico; semiala sola: no e le derivate restano", DerivateStabilitaVspAero.VelivoloSimmetrico([ala, deriva]) && !DerivateStabilitaVspAero.VelivoloSimmetrico([ala, semiala])
            && Letta(mezza, "CMl_Alpha") == 0.02 && Letta(mezza, "CMm_p") != 0, "ok");
    }

    #endregion

    #region Punto neutro dalla pendenza della polare

    private static void PuntoNeutroDallaPolare(Esito esito)
    {
        Esito.Titolo("Punto neutro dalla polare");
        /* Curve paraboliche con passi diversi: la pendenza a tre punti e esatta. SM = -(dCm/da)/(dCL/da). */
        double Portanza(double alfa) => 0.2 + 0.09 * alfa - 0.001 * alfa * alfa;
        double Beccheggio(double alfa) => 0.05 - 0.018 * alfa - 0.0003 * alfa * alfa;
        double[] incidenze = [-2, 0, 1, 4, 8];
        RiferimentiVspAero riferimenti = new(15.74, 14.06, 1.12, new Punto3D(2.8, 0, 0));
        PolareVspAero polare = new(riferimenti, [.. incidenze.Select(alfa => new RigaPolareVspAero(0, alfa, Portanza(alfa), 0.01, 0.01, 0.02, Beccheggio(alfa)))], []);
        IReadOnlyList<(double X, double Margine)> neutri = polare.PuntiNeutri(0);
        bool Esatto(int i) => Math.Abs(neutri[i].Margine - (0.018 + 0.0006 * incidenze[i]) / (0.09 - 0.002 * incidenze[i])) < 1e-12 && Math.Abs(neutri[i].X - (2.8 + neutri[i].Margine * 1.12)) < 1e-12;
        esito.Verifica("nei punti interni la pendenza e quella della parabola", neutri.Count == 5 && Esatto(1) && Esatto(2) && Esatto(3), $"SM a 1 grado {neutri[2].Margine:P2}");
        PolareVspAero sola = polare with { Righe = [polare.Righe[0]] };
        esito.Verifica("un punto solo: not-a-number, non zero", double.IsNaN(sola.PuntiNeutri(0)[0].Margine) && polare.PuntiNeutri(7).Count == 0, "ok");
        /* Il pallino rosso nel disegno: fra due incidenze sta fra i loro punti neutri, oltre la polare si ferma all'estremo. */
        double fra = polare.PuntoNeutro(2.5)!.Value.X, atteso = 0.5 * (neutri[2].X + neutri[3].X);
        esito.Verifica("fuoco del velivolo a una incidenza qualunque: interpolato, fermo agli estremi, assente con un punto solo",
            Math.Abs(fra - atteso) < 1e-12 && polare.PuntoNeutro(30)!.Value.X == neutri[4].X && polare.PuntoNeutro(-30)!.Value.X == neutri[0].X && sola.PuntoNeutro(0) is null, $"X_np a 2.5 gradi {fra:F3} m");
    }

    #endregion

    #region Accelerazione radiale e tangenziale

    private static void AccelerazioneTangenziale(Esito esito)
    {
        Esito.Titolo("Forza d'inerzia: parte radiale e parte tangenziale");
        const double massa = 510, velocita = 36.3;
        CondizioneVolo diritto = new(4, 0, new CorrenteAsintotica(velocita, 1.225), new Punto3D(2.8, 0, 0));
        Vettore3D giu = TerneVelivolo.Terra(0, 4 * RadiantiPerGrado, 0).AsseZ;
        TernaRiferimento vento = TerneVelivolo.Vento(4 * RadiantiPerGrado, 0);
        double peso = massa * 9.80665;
        double Prodotto(Vettore3D primo, Vettore3D secondo) => primo.Scalare(secondo);

        /* Traiettoria orizzontale senza motore: solo la resistenza, 200 N, lungo la velocita. Il velivolo rallenta. */
        BilancioForze frena = BilancioForze.Calcola(giu * -peso + vento.AsseX * -200, giu, massa, diritto)!;
        esito.Verifica("volo diritto con 200 N di resistenza: rallenta di D / m, forza d'inerzia in avanti",
            frena.Accelerazioni.Radiale == 0 && Math.Abs(frena.Accelerazioni.Tangenziale + 200 / massa) < 1e-9 && Math.Abs(Prodotto(frena.ForzaInerzia, vento.AsseX) - 200) < 1e-6,
            $"a tangenziale {frena.Accelerazioni.Tangenziale:0.000} m/s2");

        /* Virata: la forza che serve alla sola radiale, piu 150 N in avanti. */
        VirataStazionaria virata = VirataStazionaria.DaAssetto(TerneVelivolo.DaRhinoACorpo(TerneVelivolo.Terra(30 * RadiantiPerGrado, 2 * RadiantiPerGrado, 0).AsseZ), diritto.VelocitaCorpo)!;
        CondizioneVolo inVirata = diritto with { Virata = virata };
        Vettore3D giuVirata = TerneVelivolo.Terra(30 * RadiantiPerGrado, 2 * RadiantiPerGrado, 0).AsseZ;
        Vettore3D radiale = TerneVelivolo.DaCorpoARhino(virata.AccelerazioneBaricentro(inVirata.VelocitaCorpo)) * massa;
        BilancioForze somma = BilancioForze.Calcola(radiale + vento.AsseX * 150 - giuVirata * peso, giuVirata, massa, inVirata)!;
        esito.Verifica("in virata: tangenziale lungo V, radiale perpendicolare a V", Math.Abs(somma.Accelerazioni.Tangenziale - 150 / massa) < 1e-6 && Math.Abs(Prodotto(somma.Centripeta, vento.AsseX)) < 1e-6,
            $"radiale {somma.Accelerazioni.Radiale:0.00}, tangenziale {somma.Accelerazioni.Tangenziale:0.00} m/s2");
        esito.Verifica("la forza d'inerzia e la somma delle due, con verso opposto", (somma.ForzaInerzia + radiale + vento.AsseX * 150).Modulo < 1e-6
            && Math.Abs(somma.ForzaInerzia.Modulo - massa * Math.Sqrt(Math.Pow(somma.Accelerazioni.Radiale, 2) + Math.Pow(somma.Accelerazioni.Tangenziale, 2))) < 1e-6, $"{somma.ForzaInerzia.Modulo:0} N");
        esito.Verifica("velocita costante: resta solo la radiale", BilancioForze.Calcola(radiale - giuVirata * peso, giuVirata, massa, inVirata)!.Tangenziale.Modulo < 1e-6, "tangenziale 0");
    }

    #endregion

    #region Superfici mobili divise in pezzi

    private static void PezziDellaCerniera(Esito esito)
    {
        Esito.Titolo("Superficie mobile con cerniera diritta su piu tratti");
        /* Bordo d'entrata diritto, corda 1 -> 0.9 -> 0.3: la cerniera e una retta, la frazione di corda in mezzo no. */
        TrattoAla primo = new(1, 0.9, 0, 0, 0, 0, null), secondo = new(1, 0.3, 0, 0, 0, 0, null);
        SuperficieMobile mobile = new("Elevator", TipoSuperficieMobile.Elevator, 0, 1, 0.6, 0.6, 0.01, 0);
        DefinizioneAla ala = new("Coda", 1, 0, "p.dat", 0.25, [primo, secondo], new Punto3D(0, 0, 0), 0, true, 0, [mobile]);
        IReadOnlyList<TrattoCerniera> pezzi = TrattiCerniera.Calcola(ala, mobile);
        /* Cerniera da x 0.60 a x 0.18: a meta 0.39 su una corda di 0.9. */
        esito.Verifica("due tratti: due pezzi, con la profondita della retta in mezzo", pezzi.Count == 2 && Math.Abs(pezzi[0].ProfonditaFine - (1 - 0.39 / 0.9)) < 1e-9 && pezzi[0].ProfonditaFine == pezzi[1].ProfonditaInizio
            && pezzi[0].FineApertura == 0.5 && pezzi[1].FineApertura == 1.0, $"{pezzi[0].ProfonditaFine:0.000} invece di 0.400");
        SuperficieMobile interna = mobile with { InizioApertura = 0.1, LarghezzaApertura = 0.3 };
        TrattoCerniera solo = TrattiCerniera.Calcola(ala, interna) is [var unico] ? unico : default;
        esito.Verifica("dentro un tratto: un pezzo solo, uguale a prima", Math.Abs(solo.InizioApertura - 0.1) < 1e-12 && Math.Abs(solo.FineApertura - 0.4) < 1e-12 && Math.Abs(solo.ProfonditaInizio - 0.4) < 1e-9 && Math.Abs(solo.ProfonditaFine - 0.4) < 1e-9, $"{solo}");
        DefinizioneAla punta = ala with { Tratti = [primo, .. RaccordoEstremita.Applica([primo, secondo], 1, 0, 8, 0.8, 0.8).Skip(1)] };
        IReadOnlyList<TrattoCerniera> conPunta = TrattiCerniera.Calcola(punta, mobile);
        esito.Verifica("punta raccordata: pochi pezzi in fila, profondita fra 0 e 1", conPunta.Count is 2 or 3 && conPunta.All(pezzo => pezzo.ProfonditaInizio is > 0 and <= 1 && pezzo.ProfonditaFine is > 0 and <= 1)
            && conPunta.Zip(conPunta.Skip(1)).All(coppia => coppia.First.FineApertura == coppia.Second.InizioApertura), $"{conPunta.Count} pezzi su {punta.Tratti.Count} tratti");

        string script = ScrittoreScriptVspAero.ScriviCaricoApertura(ala, new CondizioneVolo(4, 0, new CorrenteAsintotica(36, 1.225), new Punto3D(0.3, 0, 0)), @"C:\prova.vsp3", 15, calcolaDerivate: true);
        esito.Verifica("script: due sub-surface, quattro copie nello stesso gruppo, due incidenze", script.Contains("\"Elevator_2\"") && script.Contains("Coda_Surf1_Elevator_2") && script.Contains("scelte.size() != 4")
            && script.Contains("mobili[1] + \"_1_Gain\"") && script.Contains(";ALFA;"), "ok");

        /* Un'altra superficie mobile che si chiama gia "Elevator_2": il secondo pezzo deve avere un nome suo. */
        DefinizioneAla omonima = new("Coda", 1, 0, "p.dat", 0.25, [primo, secondo], new Punto3D(0, 0, 0), 0, true, 0, [mobile with { LarghezzaApertura = 0.8 }, mobile with { Nome = "Elevator_2", InizioApertura = 0.8, LarghezzaApertura = 0.2 }]);
        string conOmonima = ScrittoreScriptVspAero.ScriviCaricoApertura(omonima, new CondizioneVolo(4, 0, new CorrenteAsintotica(36, 1.225), new Punto3D(0.3, 0, 0)), @"C:\prova.vsp3", 15, calcolaDerivate: false);
        esito.Verifica("pezzo con il nome di un'altra superficie mobile: nome allungato", conOmonima.Contains("\"Elevator_2_\"") && conOmonima.Contains("\"Elevator_2\""), "Elevator_2_");
    }

    #endregion

    #region Punta che gira con la superficie mobile

    private static void PuntaCheGira(Esito esito)
    {
        Esito.Titolo("Timone con la punta che gira: la cerniera si ferma dove comincia l'elemento di punta");
        /* La deriva dell'MDM: 1.07 m piu una punta di 0.18, il timone comincia al 18%. */
        TrattoAla principale = new(1.07, 0.7, 36, 0.25, 0, 0, null), punta = new(0.18, 0.3, 50, 0.25, 0, 0, null);
        SuperficieMobile timone = new("Rudder", TipoSuperficieMobile.Rudder, 0.18, 0.82, 0.6, 0.6, 0.015, 2, PuntaMobile: true);
        DefinizioneAla deriva = new("Deriva", 1.259, 0, "p.dat", 0.25, [principale, punta], new Punto3D(5.85, 0, 0.05), 0, false, 90, [timone]);
        double attesa = 1.07 / 1.25;
        esito.Verifica("la cerniera finisce alla centina di punta", deriva.Valida().Count == 0 && Math.Abs(deriva.Mobili[0].FineCerniera - attesa) < 1e-12, $"{deriva.Mobili[0].FineCerniera:0.0000} invece di {attesa:0.0000}");
        DefinizioneAla raccordata = deriva with { Tratti = RaccordoEstremita.Applica([principale, punta], 1.259, 0, 6) };
        esito.Verifica("lo stesso posto con la punta raccordata, divisa in pezzi", Math.Abs(raccordata.Mobili[0].FineCerniera * raccordata.Tratti.Sum(tratto => tratto.Apertura) - 1.07) < 1e-12, $"{raccordata.Tratti.Count} tratti");

        IReadOnlyList<TrattoCerniera> pezzi = TrattiCerniera.Calcola(raccordata, raccordata.Mobili[0]);
        esito.Verifica("sotto la punta la cerniera sta al 60% dai due capi, sopra si muove tutta la corda",
            Math.Abs(pezzi[0].ProfonditaInizio - 0.4) < 1e-9 && Math.Abs(pezzi[0].ProfonditaFine - 0.4) < 1e-9 && pezzi.Skip(1).All(pezzo => pezzo.ProfonditaInizio == TrattiCerniera.ProfonditaCorno && pezzo.ProfonditaFine == TrattiCerniera.ProfonditaCorno)
            && Math.Abs(pezzi[1].InizioApertura - raccordata.Mobili[0].FineCerniera) < 1e-9 && pezzi[^1].FineApertura == 1.0, $"{pezzi.Count} pezzi");

        DefinizioneAla spenta = deriva with { SuperficiMobili = [timone with { PuntaMobile = false }] };
        esito.Verifica("interruttore spento: la cerniera arriva in fondo, niente e cambiato", spenta.Mobili[0].FineCerniera == 1.0 && !spenta.Mobili[0].HaCorno && TrattiCerniera.Calcola(spenta, spenta.Mobili[0]).All(pezzo => pezzo.ProfonditaInizio < 0.6), "ok");

        /* La cerniera punta alla centina principale e poi va dritta: la punta, corta e molto a freccia, non la inclina. */
        double[] cadute = [.. new[] { 50.0, 63.4 }.Select(freccia =>
        {
            DefinizioneAla ala = spenta with { Tratti = [principale, punta with { FrecciaGradi = freccia }] };
            return TrattiCerniera.Calcola(ala, ala.Mobili[0])[0].ProfonditaFine;
        })];
        esito.Verifica("cerniera al 60% alla centina di punta, qualunque sia la freccia della punta", cadute.All(profondita => Math.Abs(profondita - 0.4) < 1e-9), $"{cadute[0]:0.0000}, {cadute[1]:0.0000}");
        DefinizioneAla ripetuta = spenta with { SuperficiMobili = spenta.Mobili };
        SuperficieMobile alettone = timone with { Tipo = TipoSuperficieMobile.Aileron, PuntaMobile = false, InizioApertura = 0.6, LarghezzaApertura = 0.25 };
        DefinizioneAla pannelli = spenta with { Tratti = [principale, punta with { Apertura = 2.0 }] };
        esito.Verifica("rileggere le superfici non la sposta ancora; un alettone prima della punta e un pannello esterno lungo non cambiano",
            ripetuta.Mobili[0] == spenta.Mobili[0] && (spenta with { SuperficiMobili = [alettone] }).Mobili[0].CernieraProlungata is null && pannelli.Mobili[0].CernieraProlungata is null, "ok");
        /* Il bordo d'entrata della punta arriva alla cerniera prima della fine: li dietro si muove tutto, come sull'equilibratore dell'MDM. */
        DefinizioneAla aFreccia = spenta with { Tratti = [principale, punta with { FrecciaGradi = 70 }] };
        SuperficieMobile oltre = aFreccia.Mobili[0];
        esito.Verifica("punta cosi a freccia che la cerniera ne esce: li la punta si muove tutta", aFreccia.Valida().Count == 0 && oltre.HaCorno && oltre.FineCerniera > attesa && oltre.FineCerniera < 1.0 && Math.Abs(oltre.CernieraInFondo - 0.2) < 1e-6
            && TrattiCerniera.Calcola(aFreccia, oltre)[^1].ProfonditaFine == TrattiCerniera.ProfonditaCorno, $"cerniera fino a {oltre.FineCerniera:P1} della semiapertura");
        esito.Verifica("la stessa punta, con il timone che si ferma prima: si rifiuta", (aFreccia with { SuperficiMobili = [timone with { PuntaMobile = false, LarghezzaApertura = 0.815 }] }).Valida().Any(problema => problema.Contains("Moving Tip")), "99.5%");

        /* Due derive: con la copia a specchio (guadagno -1) i due timoni girerebbero in versi opposti e l'imbardata si annullerebbe. */
        string Guadagni(TipoSuperficieMobile tipo)
        {
            string script = ScrittoreScriptVelivolo.Scrivi([spenta with { Simmetrica = true, PosizioneRadice = new Punto3D(5.85, 1.4, 0.05), SuperficiMobili = [timone with { Tipo = tipo, PuntaMobile = false }] }], null, null, null);
            return string.Join(" ", script.Split('\n').Where(riga => riga.Contains("_1_Gain")).Select(riga => riga.Split(',')[^1].Trim()));
        }
        esito.Verifica("doppia deriva: i due timoni girano dallo stesso lato, due equilibratori restano a specchio",
            Guadagni(TipoSuperficieMobile.Rudder) is { Length: > 0 } concordi && !concordi.Contains('-') && Guadagni(TipoSuperficieMobile.Elevator).Contains("-1"), Guadagni(TipoSuperficieMobile.Rudder));

        DefinizioneAla doppia = spenta with { Simmetrica = true, PosizioneRadice = new Punto3D(5.85, 1.4, 0.05) }, coincidenti = doppia with { PosizioneRadice = new Punto3D(5.85, 0, 0.05) };
        esito.Verifica("doppia deriva: scostata va bene, due derive dritte nello stesso posto si rifiutano, a V vanno bene", doppia.Valida().Count == 0 && coincidenti.Valida().Count == 1
            && (coincidenti with { Tratti = [principale with { DiedroGradi = -40 }, punta with { DiedroGradi = -40 }] }).Valida().Count == 0, string.Join("; ", doppia.Valida().Concat(coincidenti.Valida())));

        /* La cerniera si calcola sulla forma: con una forma sbagliata il controllo si fermava con un'eccezione invece di dire che cosa non va. */
        esito.Verifica("forma non valida con una superficie mobile in punta: si legge l'errore della forma", (spenta with { PosizioneTwist = 1.5 }).Valida() is [var errore] && errore.Contains("twist"), "1.5");

        /* La regola sta nella definizione comune: vale per ogni superficie portante, simmetrica o no e per ogni superficie mobile che entra nella punta. */
        TrattoAla interna = new(6.75, 0.58, -2, 0.25, 0, 0, null), estremita = new(0.28, 0.18, 37.33, 0.25, 5, 0, null);
        SuperficieMobile fino = timone with { Nome = "Aileron", Tipo = TipoSuperficieMobile.Aileron, PuntaMobile = false, InizioApertura = 0.6, LarghezzaApertura = 0.4, CernieraInizio = 0.75, CernieraFine = 0.75 };
        DefinizioneAla conAlettone = new("Ala", 1.72, 1, "p.dat", 0.25, [interna, estremita], new Punto3D(2.62, 0, 0), 0, true, 0, [fino, fino with { Nome = "Flap", Tipo = TipoSuperficieMobile.Flap, InizioApertura = 0.1, LarghezzaApertura = 0.4 }]);
        IReadOnlyList<TrattoCerniera> alettoneInPunta = TrattiCerniera.Calcola(conAlettone, conAlettone.Mobili[0]);
        esito.Verifica("anche sull'ala: l'alettone fino in punta sta al 75% alla centina di punta, il flap interno non cambia",
            Math.Abs(alettoneInPunta[0].ProfonditaFine - 0.25) < 1e-9 && Math.Abs(conAlettone.Mobili[0].CernieraInFondo - 0.75) > 0.01 && conAlettone.Mobili[1].CernieraInFondo == 0.75, $"in fondo {conAlettone.Mobili[0].CernieraInFondo:P1}");

        bool Rifiuta(DefinizioneAla ala, string parola) => ala.Valida().Any(problema => problema.Contains(parola));
        esito.Verifica("si rifiutano: ala di un elemento solo, timone che non arriva in fondo, che comincia nella punta, senza naso",
            Rifiuta(deriva with { Tratti = [principale] }, "due elementi") && Rifiuta(deriva with { SuperficiMobili = [timone with { LarghezzaApertura = 0.5 }] }, "100%")
            && Rifiuta(deriva with { SuperficiMobili = [timone with { InizioApertura = 0.9, LarghezzaApertura = 0.1 }] }, "prima dell'elemento di punta")
            && Rifiuta(deriva with { SuperficiMobili = [timone with { RaggioCerniera = 0 }] }, "naso rotondo"), "quattro casi");
    }

    #endregion

    #region Punto di lavoro con la velocita data

    private static void PuntoDiLavoro(Esito esito)
    {
        Esito.Titolo("Diagrammi: punto di lavoro in virata");
        PolareParabolica polare = PolareParabolica.DaCoefficienti(0.02, 0.015, 1.4, 0, 320, 1.225);
        DatiPrestazioni dati = new(polare, 15.74, 0.45, 36.3, 7, -5, null, null);
        double pressione = 0.5 * 1.225 * 36.3 * 36.3, resistenza = pressione * 15.74 * (0.02 + 0.015 * 0.45 * 0.45);
        var punto = dati.PuntoConVelocita!.Value;
        esito.Verifica("D = q S CD, discesa D V / W, n = q CL / (W/S)", Math.Abs(punto.Resistenza - resistenza) < 1e-6 && Math.Abs(punto.Discesa - resistenza * 36.3 / (320 * 15.74)) < 1e-9 && Math.Abs(punto.FattoreCarico - pressione * 0.45 / 320) < 1e-9,
            $"D {punto.Resistenza:0.0} N, Vz {punto.Discesa:0.00} m/s, n {punto.FattoreCarico:0.000}");
        esito.Verifica("senza velocita: volo librato", (dati with { VelocitaEsercizio = null }).PuntoConVelocita is null, "null");
    }

    #endregion
}
