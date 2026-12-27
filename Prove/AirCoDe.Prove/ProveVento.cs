using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>Triangolo delle velocita, vento costante e raffica: Vwind_rel = Vwind_ass - V0_wind.</summary>
internal static class ProveVento
{
    internal static void Esegui(Esito esito)
    {
        const double velocita = 36.3, radianti = Math.PI / 180.0;
        CorrenteAsintotica corrente = new(velocita, 1.225);

        #region Vento costante: Vwind_rel fissa, si ricava V0_wind

        Esito.Titolo("Triangolo delle velocita: vento costante");
        CondizioneVolo volo = new(0, 0, corrente);
        TernaRiferimento terra = TerneVelivolo.Terra(0, 0, 0);
        TriangoloVelocita Triangolo(double intensita, double daDove, double verticale, bool raffica = false)
            => TriangoloVelocita.Da(volo, Aria(terra, intensita, daDove, verticale, raffica), terra);

        TriangoloVelocita contrario = Triangolo(10, 0, 0), daDestra = Triangolo(10, 90, 0), termica = Triangolo(0, 0, 3);
        esito.Verifica("vento contrario di 10 m/s: 26.3 al suolo, Vwind_rel -36.3", Vicino(contrario.VelocitaSuolo, 26.3) && Vicino(contrario.Relativa.X, -36.3), $"{contrario.VelocitaSuolo:0.00}, {contrario.Relativa.X:0.00}");
        esito.Verifica("vento da destra: porta a sinistra, la rotta sta a sinistra di V", Vicino(daDestra.DerivaGradi!.Value, -Math.Atan(10 / velocita) / radianti) && daDestra.Assoluta.Y < 0, $"{daDestra.DerivaGradi:0.00} gradi");
        esito.Verifica("termica di 3 m/s: sale di 3 m/s, V nell'aria uguale", Vicino(termica.Salita, 3) && Vicino(termica.Relativa.Modulo, velocita) && termica.EfficienzaSuolo is null, $"{termica.Salita:0.00} m/s");
        esito.Verifica("il vento costante non tocca le forze", Aria(terra, 10, 90, 3, false).Applica(volo) == volo, "stessa condizione di volo");

        /* 34.9 m/s con la prua corretta di 16 gradi per restare sulla rotta: l'esempio dei manuali di navigazione. */
        TernaRiferimento corretta = TerneVelivolo.Terra(0, 0, Math.Asin(10 / velocita));
        TriangoloVelocita inRotta = TriangoloVelocita.Da(volo, Aria(corretta, 10, 90, 0, false), corretta);
        double rotta = Math.IEEERemainder(inRotta.RottaGradi!.Value, 360);
        esito.Verifica("prua 16 gradi verso il vento: la rotta torna a nord, 34.9 m/s al suolo", Math.Abs(rotta) < 1e-6 && Vicino(inRotta.VelocitaSuolo, Math.Sqrt(velocita * velocita - 100)), $"rotta {rotta:0.000}, {inRotta.VelocitaSuolo:0.00} m/s");

        #endregion

        #region Assi: la stessa aria vista da assetti diversi

        Esito.Titolo("Da assi terra ad assi corpo: una rotazione");
        TernaRiferimento inclinata = TerneVelivolo.Terra(30 * radianti, 5 * radianti, 70 * radianti);
        Vettore3D girato = Aria(inclinata, 10, 200, 3, false).VelocitaAssoluta;
        /* Matrice da terra a corpo, Eulero 3-2-1, scritta qui per esteso: e un controllo indipendente. */
        double nord = -10 * Math.Cos(200 * radianti), est = -10 * Math.Sin(200 * radianti), giu = -3;
        double cr = Math.Cos(30 * radianti), sr = Math.Sin(30 * radianti), cb = Math.Cos(5 * radianti), sb = Math.Sin(5 * radianti), ci = Math.Cos(70 * radianti), si = Math.Sin(70 * radianti);
        Vettore3D atteso = new(cb * ci * nord + cb * si * est - sb * giu, (sr * sb * ci - cr * si) * nord + (sr * sb * si + cr * ci) * est + sr * cb * giu, (cr * sb * ci + sr * si) * nord + (cr * sb * si - sr * ci) * est + cr * cb * giu);
        esito.Verifica("rollio 30, beccheggio 5, imbardata 70: come la matrice dei coseni direttori", (girato - atteso).Modulo < 1e-9, $"({girato.X:0.000}, {girato.Y:0.000}, {girato.Z:0.000})");
        /* Terra e corpo coincidono: avanti = nord, destra = est, basso = basso. Il vento va dalla parte opposta a quella da cui arriva. */
        (string Nome, double Direzione, double Elevazione, Vettore3D Atteso)[] daDove =
        [
            ("da nord", 0, 0, new(-10, 0, 0)), ("da destra", 90, 0, new(0, -10, 0)), ("in coda", 180, 0, new(10, 0, 0)), ("da sinistra", 270, 0, new(0, 10, 0)),
            ("dall'alto", 40, 90, new(0, 0, 10)), ("dal basso, una termica", 40, -90, new(0, 0, -10)), ("da nord e dall'alto, a 30 gradi", 0, 30, new(-10 * Math.Cos(30 * radianti), 0, 5)),
        ];
        foreach ((string nome, double direzione, double elevazione, Vettore3D giusto) in daDove)
            esito.Verifica($"Vwind_ass di 10 m/s {nome}: direzione {direzione}, elevazione {elevazione}", (MotoAria.Da(terra, 10, direzione, elevazione, false).VelocitaAssoluta - giusto).Modulo < 1e-9, "verso giusto");
        esito.Verifica("il modulo non cambia", Vicino(girato.Modulo, Math.Sqrt(109)), $"{girato.Modulo:0.000}");

        #endregion

        #region Raffica: V0_wind fissa, si ricava Vwind_rel

        Esito.Titolo("Raffica: velocita al suolo e assetto bloccati nel primo istante");
        CondizioneVolo conRaffica = Aria(terra, 0, 0, 3, true).Applica(volo)!;
        esito.Verifica("3 m/s verso l'alto a 36.3 m/s: incidenza +4.72 gradi", Vicino(conRaffica.IncidenzaGradi, Math.Atan(3 / velocita) / radianti) && conRaffica.DerapataGradi == 0, $"{conRaffica.IncidenzaGradi:0.00} gradi");
        esito.Verifica("V0_wind e quella di prima", Triangolo(0, 0, 3, true).Trascinamento == volo.VelocitaCorpo && conRaffica.PrimaDellaRaffica == volo, "uguale");
        esito.Verifica("raffica da destra: derapata positiva, vento relativo da destra", Vicino(Aria(terra, 5, 90, 0, true).Applica(volo)!.DerapataGradi, Math.Atan(5 / velocita) / radianti), "ok");
        esito.Verifica("raffica contraria di 10 m/s: 46.3 m/s, stessa incidenza", Vicino(Aria(terra, 10, 0, 0, true).Applica(volo)!.Corrente.Vinf, 46.3), "ok");
        esito.Verifica("raffica da dietro piu veloce del velivolo: non si calcola", Aria(terra, 50, 180, 0, true).Applica(volo) is null, "null");

        /* In virata la rotazione e l'accelerazione omega x V restano quelle di prima della raffica. */
        TernaRiferimento inVirata = TerneVelivolo.Terra(30 * radianti, 0, 0);
        Vettore3D verticale = TerneVelivolo.DaRhinoACorpo(inVirata.AsseZ);
        CondizioneVolo virata = new(4, 0, corrente);
        virata = virata with { Virata = VirataStazionaria.DaAssetto(verticale, virata.VelocitaCorpo) };
        CondizioneVolo virataConRaffica = Aria(inVirata, 0, 0, 3, true).Applica(virata)!;
        Vettore3D risultante = new(100, 200, 5500);
        BilancioForze prima = BilancioForze.Calcola(risultante, inVirata.AsseZ, 510, virata)!, dopo = BilancioForze.Calcola(risultante, inVirata.AsseZ, 510, virataConRaffica)!;
        esito.Verifica("virata: la raffica verticale entra anche di lato, perche le ali sono inclinate", virataConRaffica.DerapataGradi > 1 && virataConRaffica.IncidenzaGradi > 7, $"alfa {virataConRaffica.IncidenzaGradi:0.00}, beta {virataConRaffica.DerapataGradi:0.00}");
        esito.Verifica("virata: stessa omega x V e stessa rampa, a pari forza lo stesso residuo", (prima.Centripeta - dopo.Centripeta).Modulo < 1e-9 && Vicino(prima.RampaGradi, dopo.RampaGradi) && (prima.Residuo - dopo.Residuo).Modulo < 1e-9, $"{dopo.Centripeta.Modulo:0} N");

        #endregion

        #region Le tre velocita legate: si muove una e le altre seguono

        Esito.Titolo("Legame delle tre velocita: V0 ferma, il vento e la corrente si seguono");
        const double rollio = 30, beccheggio = 1.64, imbardata = 20;
        TernaRiferimento assetto = TerneVelivolo.Terra(rollio * radianti, beccheggio * radianti, imbardata * radianti);
        CondizioneVolo Corrente(double alfa, double beta, double vinf) => new(alfa, beta, corrente with { Vinf = vinf });
        CondizioneVolo DaSlider(CorrentePolare c) => Corrente(c.IncidenzaGradi, c.DerapataGradi, c.Vinf);
        (LegameVelocita? Stato, DaSpostare Seguono) Passo(LegameVelocita? prima, VentoPolare vento, CondizioneVolo letto) => LegameVelocita.Segui(prima, vento, letto, rollio, beccheggio, imbardata, assetto);
        double Scarto(LegameVelocita stato) => (DaSlider(stato.Corrente).VelocitaCorpo + MotoAria.Da(assetto, stato.Vento.Intensita, stato.Vento.DirezioneGradi, stato.Vento.ElevazioneGradi, true).VelocitaAssoluta - stato.Trascinamento).Modulo;

        CondizioneVolo inizio = Corrente(3.9, 25, 36.3);
        VentoPolare ventoIniziale = new(10, 0, 0);
        (LegameVelocita? arrivo, DaSpostare allArrivo) = Passo(null, ventoIniziale, inizio);
        LegameVelocita base0 = arrivo!;
        /* Dopo l'arrivo gli slider di Wind Frame hanno la corrente della raffica: e il punto di partenza delle prove che seguono. */
        inizio = DaSlider(base0.Corrente);
        esito.Verifica("si accende Gust: V0 e quella del volo di prima, Alpha, Beta e Vinf diventano quelli della raffica", allArrivo == DaSpostare.Corrente && (base0.Trascinamento - Corrente(3.9, 25, 36.3).VelocitaCorpo).Modulo < 1e-12 && Scarto(base0) < 1e-7,
            $"alfa {base0.Corrente.IncidenzaGradi:0.0}, beta {base0.Corrente.DerapataGradi:0.0}, {base0.Corrente.Vinf:0.0} m/s");

        (LegameVelocita? piuVento, DaSpostare seguonoAngoli) = Passo(base0, new(14, 60, -10), inizio);
        esito.Verifica("si muove il vento: seguono Alpha, Beta e Vinf, V0 resta", seguonoAngoli == DaSpostare.Corrente && piuVento!.Trascinamento == base0.Trascinamento && Scarto(piuVento!) < 1e-7,
            $"alfa {piuVento!.Corrente.IncidenzaGradi:0.0}, beta {piuVento!.Corrente.DerapataGradi:0.0}, {piuVento!.Corrente.Vinf:0.0} m/s");
        (LegameVelocita? tornato, DaSpostare seguonoAncora) = Passo(piuVento, ventoIniziale, DaSlider(piuVento!.Corrente));
        esito.Verifica("il vento torna com'era: tornano anche Alpha, Beta e Vinf", seguonoAncora == DaSpostare.Corrente && Vicino(tornato!.Corrente.IncidenzaGradi, base0.Corrente.IncidenzaGradi) && Vicino(tornato!.Corrente.DerapataGradi, base0.Corrente.DerapataGradi) && Vicino(tornato!.Corrente.Vinf, base0.Corrente.Vinf), "uguali");

        (LegameVelocita? altriAngoli, DaSpostare segueVento) = Passo(base0, ventoIniziale, Corrente(5, 10, 40));
        esito.Verifica("si muovono Alpha, Beta o Vinf: segue il vento assoluto, V0 resta", segueVento == DaSpostare.Vento && altriAngoli!.Trascinamento == base0.Trascinamento && Scarto(altriAngoli!) < 1e-7,
            $"{altriAngoli!.Vento.Intensita:0.0} m/s da {altriAngoli!.Vento.DirezioneGradi:0.0} gradi, elevazione {altriAngoli!.Vento.ElevazioneGradi:0.0}");
        (LegameVelocita? andataRitorno, _) = Passo(altriAngoli, altriAngoli!.Vento, inizio);
        esito.Verifica("gli angoli tornano com'erano: torna anche il vento", Vicino(andataRitorno!.Vento.Intensita, 10) && Math.Abs(Math.IEEERemainder(andataRitorno!.Vento.DirezioneGradi, 360)) < 1e-6 && Math.Abs(andataRitorno!.Vento.ElevazioneGradi) < 1e-6, "uguale");
        esito.Verifica("riletti gli stessi valori non si sposta piu niente: nessun rimbalzo", Passo(piuVento, piuVento!.Vento, DaSlider(piuVento!.Corrente)).Seguono == DaSpostare.Niente && Passo(altriAngoli, altriAngoli!.Vento, DaSlider(altriAngoli!.Corrente)).Seguono == DaSpostare.Niente, "fermo");

        /* Gli slider arrotondano a un decimale: dopo mille spostamenti V0 deve essere ancora quella, senza scivolare. */
        LegameVelocita girato2 = base0;
        for (int i = 1; i <= 1000; i++)
        {
            LegameVelocita dopoPasso = i % 2 == 0
                ? Passo(girato2, new(5 + i % 13, 20 + i % 90, i % 17 - 8), DaSlider(girato2.Corrente)).Stato!
                : Passo(girato2, girato2.Vento, Corrente(i % 9, i % 21 - 10, 30 + i % 12)).Stato!;
            static double Uno(double valore) => Math.Round(valore, 1);
            girato2 = dopoPasso with
            {
                Corrente = new(Uno(dopoPasso.Corrente.IncidenzaGradi), Uno(dopoPasso.Corrente.DerapataGradi), Uno(dopoPasso.Corrente.Vinf)),
                Vento = new(Uno(dopoPasso.Vento.Intensita), Uno(dopoPasso.Vento.DirezioneGradi), Uno(dopoPasso.Vento.ElevazioneGradi)),
            };
        }
        esito.Verifica("mille spostamenti con slider a un decimale: V0 non scivola, l'equazione resta chiusa", girato2.Trascinamento == base0.Trascinamento && Scarto(girato2) < 0.15, $"scarto {Scarto(girato2):0.000} m/s, solo arrotondamento");

        CondizioneVolo Riletto(LegameVelocita? stato) => DaSlider(stato!.Corrente);
        TernaRiferimento dritta = TerneVelivolo.Terra(0, beccheggio * radianti, imbardata * radianti);
        (LegameVelocita? altroAssetto, DaSpostare segueAssetto) = LegameVelocita.Segui(base0, ventoIniziale, inizio, 0, beccheggio, imbardata, dritta);
        esito.Verifica("cambia l'assetto: V0 resta, seguono Alpha, Beta e Vinf", segueAssetto == DaSpostare.Corrente && altroAssetto!.Trascinamento == base0.Trascinamento
            && (Riletto(altroAssetto).VelocitaCorpo + MotoAria.Da(dritta, 10, 0, 0, true).VelocitaAssoluta - base0.Trascinamento).Modulo < 1e-7, $"beta {altroAssetto!.Corrente.DerapataGradi:0.0}");
        (LegameVelocita? daCapo, DaSpostare investe) = Passo(base0, new(5, 90, 0), Corrente(2, 0, 30));
        esito.Verifica("cambia tutto insieme: e un volo nuovo, e la raffica lo investe da capo", investe == DaSpostare.Corrente && (daCapo!.Trascinamento - Corrente(2, 0, 30).VelocitaCorpo).Modulo < 1e-12, "ok");
        (LegameVelocita? fermo, _) = Passo(null, new(0, 90, 0), Corrente(2, 0, 30));
        esito.Verifica("aria ferma quando si accende Gust: nessun valore cambia", fermo!.Corrente == new CorrentePolare(2, 0, 30), $"{fermo.Corrente}");
        esito.Verifica("vento in coda piu forte del velivolo: non si sposta niente e V0 resta", Passo(fermo, new(60, 180 + imbardata, 0), Corrente(2, 0, 30)) is { Seguono: DaSpostare.Impossibile } fuori && fuori.Stato!.Trascinamento == fermo.Trascinamento && fuori.Stato.Corrente == fermo.Corrente
            && Passo(null, new(60, 180 + imbardata, 0), Corrente(2, 0, 30)) is { Seguono: DaSpostare.Impossibile, Stato: null }, "avviso");
        LegameVelocita troppo = Passo(fermo, new(60, 180 + imbardata, 0), Corrente(2, 0, 30)).Stato!;
        esito.Verifica("e riducendo il vento si riparte, dalla stessa V0", Passo(troppo, new(10, 180 + imbardata, 0), Corrente(2, 0, 30)) is { Seguono: DaSpostare.Corrente } ripreso && ripreso.Stato!.Trascinamento == fermo.Trascinamento, "ok");
        esito.Verifica("o cambiando Vinf: segue il vento, e V0 resta", Passo(troppo, troppo.Vento, Corrente(2, 0, 45)) is { Seguono: DaSpostare.Vento } seguito && seguito.Stato!.Trascinamento == fermo.Trascinamento, "ok");
        esito.Verifica("Vinf portata a zero e poi il vento: il legame non si blocca", Passo(Passo(fermo, fermo.Vento, Corrente(2, 0, 0)).Stato, new(5, 0, 0), Corrente(2, 0, 0)) is { Seguono: DaSpostare.Corrente } mosso && mosso.Stato!.Trascinamento == fermo.Trascinamento, "ok");
        esito.Verifica("aria ferma: la direzione scritta nello slider non salta", Passo(fermo, new(0, 90, 0), Corrente(2, 0, 30)).Stato!.Vento == new VentoPolare(0, 90, 0) && VentoPolare.Da(default, assetto, new(3, 77, 12)) == new VentoPolare(0, 77, 12), "resta");
        esito.Verifica("un valore scelto a mano si riconosce: spegnendo Gust non si riscrive sopra", base0.CambiaCorrente(new(4, 25, 36.3)) && !base0.CambiaCorrente(base0.Corrente), "ok");
        esito.Verifica("360 e 0 gradi sono la stessa direzione", Passo(base0, new(10, 360, 0), inizio).Seguono == DaSpostare.Niente, "fermo");

        /* La virata in aria ferma ha derapata nulla: deve restare virata anche con la raffica, e se il rollio cambia dopo. */
        (LegameVelocita? inTermica, _) = Passo(null, new(3, 0, -90), Corrente(4, 0, 30));
        (LegameVelocita? piuRollio, _) = LegameVelocita.Segui(inTermica, new(3, 0, -90), Riletto(inTermica), 35, beccheggio, imbardata, TerneVelivolo.Terra(35 * radianti, beccheggio * radianti, imbardata * radianti));
        CondizioneVolo inTermicaDopo = new MotoAria(piuRollio!.Assoluta, true) { Trascinamento = piuRollio.Trascinamento }.Applica(Riletto(piuRollio))!;
        esito.Verifica("in virata con una termica: la derapata c'e nella raffica, non nel volo di prima", Math.Abs(inTermicaDopo.DerapataGradi) > 1 && inTermicaDopo.PrimaDellaRaffica!.DerapataGradi == 0, $"{inTermicaDopo.DerapataGradi:0.00} e 0 gradi");
        VirataStazionaria inGiro = VirataStazionaria.DaAssetto(TerneVelivolo.DaRhinoACorpo(assetto.AsseZ), Corrente(4, 0, 30).VelocitaCorpo)!;
        esito.Verifica("la virata vale per tutti e due gli istanti", inTermicaDopo.ConVirata(inGiro) is { Virata: { } ora, PrimaDellaRaffica.Virata: { } allora } && ora == allora, "stessa rotazione");
        bool contrario2 = true;
        for (int direzione = 0; direzione < 360; direzione += 15)
            for (int elevazione = -75; elevazione <= 75; elevazione += 15)
            {
                VentoPolare riletto = VentoPolare.Da(MotoAria.Da(assetto, 7, direzione, elevazione, false).VelocitaAssoluta, assetto, default);
                contrario2 &= Vicino(riletto.Intensita, 7) && Math.Abs(Math.IEEERemainder(riletto.DirezioneGradi - direzione, 360)) < 1e-6 && Math.Abs(riletto.ElevazioneGradi - elevazione) < 1e-6 && riletto.DirezioneGradi is >= 0 and < 360;
            }
        esito.Verifica("da vettore a intensita e angoli, e ritorno: 264 direzioni", contrario2, "uguali");
        esito.Verifica("lo stato si salva nel file senza perdere cifre", LegameVelocita.DaTesto(piuVento!.Testo()) == piuVento && LegameVelocita.DaTesto("") is null && LegameVelocita.DaTesto("1 2 tre") is null, "uguale");

        /* Le analisi vedono lo stesso stato prima e dopo che gli slider hanno seguito: VSPAERO non parte due volte. */
        MotoAria legata = new(piuVento!.Assoluta, true) { Trascinamento = piuVento!.Trascinamento };
        CondizioneVolo aMeta = legata.Applica(inizio)!, allaFine = legata.Applica(Corrente(Math.Round(piuVento!.Corrente.IncidenzaGradi, 1), Math.Round(piuVento!.Corrente.DerapataGradi, 1), Math.Round(piuVento!.Corrente.Vinf, 1)))!;
        esito.Verifica("stesso volo per le analisi, anche se gli slider non hanno ancora seguito", aMeta == allaFine, $"alfa {aMeta.IncidenzaGradi:0.00}, beta {aMeta.DerapataGradi:0.00}");
        MotoAria calmata = new(default, true) { Trascinamento = base0.Trascinamento };
        esito.Verifica("il vento torna a zero: le analisi usano subito il volo di prima", calmata.Applica(inizio) is { PrimaDellaRaffica: null } calmo && calmo == Corrente(3.9, 25, 36.3), "ok");
        esito.Verifica("il volo stazionario e quello di prima: assetti e polare non sentono la raffica", legata.SenzaRaffica(Riletto(piuVento)) == Corrente(3.9, 25, 36.3) && new MotoAria(base0.Assoluta, false).SenzaRaffica(volo) == volo, "uguale");

        #endregion

        #region Raffiche di progetto della CS-22

        Esito.Titolo("Raffiche CS 22.341 nel diagramma V-n");
        InviluppoRaffica raffiche = new(405, 1.225, 0.88, 5.3, 55, 87, 21);
        double classica = 0.88 * raffiche.RapportoMassa / (5.3 + raffiche.RapportoMassa);
        esito.Verifica("attenuazione: la formula nuova coincide con quella classica", Math.Abs(raffiche.Attenuazione - classica) < 0.002, $"{raffiche.Attenuazione:0.0000} e {classica:0.0000}");
        double aMano = 1 + classica * 1.225 * 15 * 55 * 5.3 / (2 * 405);
        esito.Verifica("n a VB con 15 m/s come il conto a mano", Math.Abs(raffiche.Vertici[0].FattoreCarico - aMano) < 0.02, $"{raffiche.Vertici[0].FattoreCarico:0.00} e {aMano:0.00}");
        esito.Verifica("tetto allo stallo: 1.25 (V / VS1)^2", Vicino(raffiche.FattoreCarico(25, 15), 1.25 * 25 * 25 / (21.0 * 21)), $"{raffiche.FattoreCarico(25, 15):0.00}");

        #endregion

        #region Punto di lavoro durante una raffica

        Esito.Titolo("Diagrammi nel primo istante di una raffica");
        PolareParabolica polare = new(0.012, 15.88, 0.85, 1.3, 0.1, 440, 1.225);
        DatiPrestazioni normale = new(polare, 11, 0.5, 35, 5.3, -2.65, null, null), dentro = normale with { VelocitaPrimaDellaRaffica = 25 };
        (string Nome, Func<DatiPrestazioni, Diagramma> Disegna)[] conVelocita = [("CL-V", DiagrammiPrestazioni.Portanza), ("resistenza", DiagrammiPrestazioni.Resistenze), ("V-n", DiagrammiPrestazioni.InviluppoVn)];
        foreach ((string nome, Func<DatiPrestazioni, Diagramma> disegna) in conVelocita)
        {
            PuntoDiagramma senza = disegna(normale).PuntoEsercizio!.Value, raffica = disegna(dentro).PuntoEsercizio!.Value;
            esito.Verifica($"{nome}: il punto sta alla velocita di volo, 25 m/s, non a quella dell'aria, 35", Vicino(senza.X, 35) && Vicino(raffica.X, 25), $"V {raffica.X:0.0} m/s");
            esito.Verifica($"{nome}: il carico resta quello dell'aria che arriva", Vicino(senza.Y, raffica.Y), $"{senza.Y:0.000} e {raffica.Y:0.000}");
            esito.Verifica($"{nome}: il testo dice le due velocita", raffica.Descrizione.Contains("gust") && raffica.Descrizione.Contains("air speed 35.0") && raffica.Descrizione.Contains("25.0 m/s") && !senza.Descrizione.Contains("gust"), "ok");
        }
        PuntoDiagramma sullaPolare = DiagrammiPrestazioni.Polare(dentro).PuntoEsercizio!.Value;
        esito.Verifica("polare: il testo dice la velocita di volo e quella dell'aria, senza la planata che non c'e", sullaPolare.Descrizione.Contains("V = 25.0 m/s") && sullaPolare.Descrizione.Contains("air speed 35.0") && !sullaPolare.Descrizione.Contains("Vz")
            && DiagrammiPrestazioni.Polare(normale).PuntoEsercizio!.Value is var senzaRaffica && Vicino(senzaRaffica.X, sullaPolare.X) && Vicino(senzaRaffica.Y, sullaPolare.Y), "ok");
        PuntoDiagramma planata = DiagrammiPrestazioni.Odografa(dentro).PuntoEsercizio!.Value;
        PuntoDiagramma[] curva = [.. DiagrammiPrestazioni.Odografa(dentro).Serie.Where(serie => serie.Ruolo == RuoloSerie.Principale).SelectMany(serie => serie.Punti)];
        esito.Verifica("odografa: con la raffica il punto e la planata di prima, a 25 m/s e sulla curva", Vicino(Math.Sqrt(planata.X * planata.X + planata.Y * planata.Y), 25)
            && curva.Min(punto => Math.Abs(punto.X - planata.X) + Math.Abs(punto.Y - planata.Y)) < 0.1, $"Vx {planata.X:0.00}, Vz {planata.Y:0.00} m/s");
        esito.Verifica("odografa: a una velocita sotto lo stallo non c'e planata", DiagrammiPrestazioni.Odografa(normale with { VelocitaPrimaDellaRaffica = 10 }).PuntoEsercizio is null, "nessun punto");
        esito.Verifica("V-n: l'aria oltre la VNE si segnala anche se il volo e sotto", DiagrammiPrestazioni.InviluppoVn(dentro with { CLEsercizio = 0.1, VNE = 30 }).Avviso == "OVER VNE", "OVER VNE");

        #endregion


        #region Traiettoria rispetto al suolo

        Esito.Titolo("Traiettoria con il vento");
        Traiettoria ferma = Traiettoria.DaAssetto(verticale, virata)!, trascinata = ferma with { Vento = Aria(inVirata, 5, 90, 1, false).VelocitaAssoluta };
        double giro = 2 * Math.PI / Math.Abs(ferma.VelocitaAngolare);
        Vettore3D spostata = trascinata.Spostamento(giro) - ferma.Spostamento(giro);
        esito.Verifica("dopo un giro il cerchio e spostato di vento per tempo", Vicino(spostata.Modulo, Math.Sqrt(26) * giro, 1e-6), $"{spostata.Modulo:0.0} m in {giro:0.0} s");

        #endregion
    }

    /// <summary>L'aria data con la parte orizzontale e quella verticale, positiva in salita: i conti a mano si fanno cosi.</summary>
    private static MotoAria Aria(TernaRiferimento terra, double orizzontale, double daDove, double verticale, bool raffica)
        => MotoAria.Da(terra, Math.Sqrt(orizzontale * orizzontale + verticale * verticale), daDove, Math.Atan2(-verticale, orizzontale) * 180.0 / Math.PI, raffica);

    private static bool Vicino(double valore, double atteso, double tolleranza = 1e-9) => Math.Abs(valore - atteso) <= tolleranza * Math.Max(1.0, Math.Abs(atteso));
}
