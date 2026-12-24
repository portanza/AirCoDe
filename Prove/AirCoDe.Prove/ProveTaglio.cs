using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Prove;

/// <summary>
/// Prove dei flussi di taglio: gli esercizi svolti di Costruzioni Aerospaziali e casi con soluzione esatta.
/// </summary>
internal static class ProveTaglio
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Flussi di taglio nella sezione");
        const double G = 27e9, E = 70e9, Spessore = 0.001;

        #region Esercitazione: sezione pluriconnessa con momento torcente (tre celle)

        {
            double altezzaB = 0.12, altezzaA = 0.07, altezzaE = 0.095, ab = 0.103, be = 0.3752;
            double xb = Math.Sqrt(ab * ab - Math.Pow((altezzaB - altezzaA) / 2.0, 2)), passo = Math.Sqrt(be * be - Math.Pow((altezzaB - altezzaE) / 2.0, 2)), xe = xb + passo, xg = xe + passo;
            double altezzaG = altezzaE - (altezzaB - altezzaE);
            NodoSezione[] nodi = [new(0, altezzaA / 2), new(xb, altezzaB / 2), new(xb, -altezzaB / 2), new(0, -altezzaA / 2), new(xe, altezzaE / 2), new(xe, -altezzaE / 2), new(xg, altezzaG / 2), new(xg, -altezzaG / 2)];
            ParetePiana P(int da, int a) => new(da, a, E * Spessore, G * Spessore);
            /* A B C D E F G H = 0 1 2 3 4 5 6 7. */
            SezioneSottile sezione = new(nodi, [P(1, 0), P(0, 3), P(3, 2), P(4, 1), P(2, 5), P(6, 4), P(5, 7), P(7, 6)
                , P(2, 1), P(5, 4)]);
            StatoSezione stato = sezione.Risolvi(new(0, 0, 0, 0, 0, 1.0));
            double q1 = stato.Flussi[0].Inizio, q2 = stato.Flussi[3].Inizio, q3 = stato.Flussi[5].Inizio;
            /* Il sistema degli appunti: tre congruenze e l'equilibrio, incognite q1, q2, q3 e theta'. Li l'area della prima cella e
               (AB + BC)/2 per l'altezza, ma le basi del trapezio sono AD e BC: con quella si ritrovano i loro numeri, con
               l'area giusta quelli del calcolo generale, che non passa da celle e aree. */
            double[] Appunti(double baseMinore)
            {
                double a1 = (baseMinore + altezzaB) * xb / 2, a2 = (altezzaE + altezzaB) * passo / 2, a3 = (altezzaE + altezzaG) * passo / 2, gt = G * Spessore;
                double[,] sistema =
                {
                    { (2 * ab + altezzaB + altezzaA) / gt, -altezzaB / gt, 0, -2 * a1, 0 },
                    { -altezzaB / gt, (2 * be + altezzaE + altezzaB) / gt, -altezzaE / gt, -2 * a2, 0 },
                    { 0, -altezzaE / gt, (2 * be + altezzaG + altezzaE) / gt, -2 * a3, 0 },
                    { 2 * a1, 2 * a2, 2 * a3, 0, 1 },
                };
                return Gauss(sistema);
            }
            double[] comeAppunti = Appunti(ab), corretti = Appunti(altezzaA);
            esito.Verifica("appunti, con la loro area della prima cella: q1 5.8099, q2 6.7996, q3 5.2096 N/m, theta' 2.4679e-6",
                Math.Abs(comeAppunti[0] - 5.8099) < 1e-4 && Math.Abs(comeAppunti[1] - 6.7996) < 1e-4 && Math.Abs(comeAppunti[2] - 5.2096) < 1e-4 && Math.Abs(comeAppunti[3] - 2.4679e-6) < 1e-10,
                string.Join(" ", comeAppunti.Take(3).Select(valore => valore.ToString("0.0000"))));
            esito.Verifica("stesso sistema con l'area giusta: uguale al calcolo generale",
                Math.Abs(corretti[0] - q1) < 1e-9 && Math.Abs(corretti[1] - q2) < 1e-9 && Math.Abs(corretti[2] - q3) < 1e-9 && Math.Abs(corretti[3] - stato.RotazioneUnitaria) < 1e-15, $"{q1:0.0000} {q2:0.0000} {q3:0.0000}, {stato.RotazioneUnitaria:E4} rad/m");
            esito.Verifica("anima fra due celle: differenza dei flussi", Math.Abs(Math.Abs(stato.Flussi[8].Inizio) - (q2 - q1)) < 1e-9, $"{stato.Flussi[8].Inizio:0.0000}");
        }

        #endregion

        #region Esercitazione: baricentro, inerzie e centro di taglio di una sezione con una cella e un tratto aperto

        {
            NodoSezione[] nodi = [new(0, 0), new(0.4, 0), new(0.4, 0.3), new(1.0, 0.3), new(1.0, 0)];
            ParetePiana P(int da, int a, double spessore) => new(da, a, spessore, G * spessore);
            ParetePiana[] pareti = [P(4, 3, 0.002), P(3, 2, 0.002), P(2, 1, 0.001), P(1, 0, 0.001), P(0, 2, 0.001)];
            SezioneSottile sezione = new(nodi, pareti);
            (double x, double y) = sezione.Baricentro(0);
            (double xx, double yy, double xy) = sezione.RigidezzeFlessionali;
            esito.Verifica("sezione alare: baricentro (0.58, 0.19) e inerzie 4.17e-5, 4.94e-5, 3.108e-4 m4 degli appunti",
                Math.Abs(x - 0.58) < 1e-3 && Math.Abs(y - 0.19) < 1e-3 && Math.Abs(xx - 4.17e-5) < 1e-7 && Math.Abs(xy - 4.94e-5) < 1e-7 && Math.Abs(yy - 3.108e-4) < 1e-7, $"({x:0.000}, {y:0.000}) {xx:E3} {xy:E3} {yy:E4}");
            (double scX, double scY) = sezione.CentroTaglio();
            esito.Verifica("centro di taglio: a 0.2592 m da C lungo x come negli appunti", Math.Abs(scX - 0.4 - 0.2592) < 2e-4, $"C + ({scX - 0.4:0.0000}, {scY - 0.3:0.0000})");

            StatoSezione stato = sezione.Risolvi(new(300.0, -500.0, 0, 0, 0, 80.0));
            (double fx, double fy, double m) = Somma(sezione, stato);
            esito.Verifica("i flussi equivalgono a taglio e torcente dati", Math.Abs(fx - 300) < 1e-6 && Math.Abs(fy + 500) < 1e-6 && Math.Abs(m - 80) < 1e-6, $"{fx:0.000} {fy:0.000} {m:0.000}");
            StatoSezione nelCentro = sezione.Risolvi(new(300.0, -500.0, 0, 0, 0, scX * -500.0 - scY * 300.0));
            esito.Verifica("taglio nel centro di taglio: la sezione non ruota", Math.Abs(nelCentro.RotazioneUnitaria) < 1e-12, $"{nelCentro.RotazioneUnitaria:E1}");
        }

        #endregion

        #region Sforzo normale con i momenti attorno all'origine

        {
            /* Quattro correnti, baricentro in (0.25, 0.03). Tiro nell'origine: nella sezione nasce una flessione; tiro nel baricentro: no. */
            SezioneSottile correnti = new([new(0.15, 0.08, 1e6), new(0.35, 0.08, 1e6), new(0.35, -0.02, 1e6), new(0.15, -0.02, 1e6)], [.. Enumerable.Range(0, 4).Select(i => new ParetePiana(i, (i + 1) % 4, 0, 1e6))]);
            IReadOnlyList<double> eccentrico = correnti.Risolvi(new(0, 0, 1000, 0, 0, 0)).Deformazioni, centrato = correnti.Risolvi(new(0, 0, 1000, 250, 30, 0)).Deformazioni;
            double X(IReadOnlyList<double> deformazioni) => deformazioni.Select((valore, i) => valore * 1e6 * correnti.Nodi[i].X).Sum();
            double Y(IReadOnlyList<double> deformazioni) => deformazioni.Select((valore, i) => valore * 1e6 * correnti.Nodi[i].Y).Sum();
            esito.Verifica("sforzo normale: le tensioni equivalgono ai momenti dati attorno all'origine", Math.Abs(X(eccentrico)) < 1e-9 && Math.Abs(Y(eccentrico)) < 1e-9 && Math.Abs(X(centrato) - 250) < 1e-9, $"{X(eccentrico):E1} {Y(eccentrico):E1}");
            esito.Verifica("sforzo normale nel baricentro: tensione uniforme", centrato.All(valore => Math.Abs(valore - 1000 / 4e6) < 1e-15), $"{centrato[0]:E3}");
        }

        #endregion

        #region Soluzioni esatte

        {
            /* Cella rettangolare sottile: Bredt. */
            NodoSezione[] nodi = [new(1, 1), new(1.4, 1), new(1.4, 1.1), new(1, 1.1)];
            SezioneSottile cella = new(nodi, [.. Enumerable.Range(0, 4).Select(i => new ParetePiana(i, (i + 1) % 4, E * Spessore, G * Spessore))]);
            StatoSezione stato = cella.Risolvi(new(0, 0, 0, 0, 0, 100));
            esito.Verifica("cella sola: Bredt, q = Mt / (2 A)", stato.Flussi.All(flusso => Math.Abs(flusso.Inizio - 100 / (2 * 0.04)) < 1e-6), $"{stato.Flussi[0].Inizio:0.0} N/m");
            esito.Verifica("cella sola: J = 4 A^2 t / perimetro", Math.Abs(cella.RigidezzaTorsionale / (G * 4 * 0.04 * 0.04 * Spessore / 1.0) - 1) < 1e-9, $"{cella.RigidezzaTorsionale / G:E3} m4");

            /* Doppio T con anima che non porta tensioni assiali: flusso costante T / h; solette sigma = M / (h A). */
            const double Altezza = 0.2, Area = 4.5e-4, EL = 11.03e9;
            SezioneSottile doppioT = new([new(0.25, 0.1, EL * Area), new(0.25, -0.1, EL * Area)], [new(1, 0, 0, 0.62e9 * 0.004)]);
            StatoSezione trave = doppioT.Risolvi(new(0, 1000, 0, 0, -500, 0));
            esito.Verifica("doppio T: nell'anima q = T / h", Math.Abs(trave.Flussi[0].Inizio - 1000 / Altezza) < 1e-6 && !doppioT.Chiusa && !doppioT.ResisteLungoX, $"{trave.Flussi[0].Inizio:0} N/m");
            esito.Verifica("doppio T: soletta sul dorso compressa, sigma = M / (h A)", Math.Abs(trave.Deformazioni[0] * EL + 500 / Altezza / Area) < 1.0, $"{trave.Deformazioni[0] * EL / 1e6:0.00} MPa");

            /* Rettangolo: parabola di Jourawski, massimo 1.5 T / h. */
            SezioneSottile rettangolo = new([new(0, -0.05), new(0, 0.05)], [new(0, 1, E * 0.01, G * 0.01)]);
            FlussoParete parabola = rettangolo.Risolvi(new(0, 1000, 0, 0, 0, 0)).Flussi[0];
            esito.Verifica("rettangolo: zero ai bordi, 1.5 T / h al centro", Math.Abs(parabola.Inizio) < 1e-6 && Math.Abs(parabola.In(0.1)) < 1e-6 && Math.Abs(parabola.Massimo - 15000) < 1e-6, $"{parabola.Massimo:0} N/m");

            /* Due longheroni separati: taglio in proporzione a E I, stessa curvatura. */
            SezioneSottile due = new([new(0.3, 0.1, EL * Area), new(0.3, -0.1, EL * Area), new(0.8, 0.05, EL * Area), new(0.8, -0.05, EL * Area)], [new(1, 0, 0, 1e6), new(3, 2, 0, 1e6)]);
            StatoSezione coppia = due.Risolvi(new(0, 1000, 0, 0, 0, 0));
            esito.Verifica("due longheroni separati: il taglio si divide come E I (4 a 1)", due.NumeroParti == 2 && Math.Abs(coppia.Flussi[0].Risultante - 800) < 1e-6 && Math.Abs(coppia.Flussi[1].Risultante - 200) < 1e-6,
                $"{coppia.Flussi[0].Risultante:0} e {coppia.Flussi[1].Risultante:0} N");
        }

        #endregion
    }

    /// <summary>Prove dei carichi: la mensola dell'esercitazione 1, una striscia con momento, la sezione con D-box.</summary>
    public static void Carichi(Esito esito)
    {
        Esito.Titolo("Carichi lungo l'ala e sezione resistente");

        #region Esercitazione 1: ala a sbalzo, carico costante e poi lineare

        /* Semiala di 6 m, q = 2977.78 N/m fino a 3 m, poi q (12 - x) / 9. */
        TrattoAla tratto = new(6.0, 1.5, 0.0, 0.25, 0.0, 0.0, null);
        DefinizioneAla ala = new("Wing", 1.5, 0.0, null, 0.25, [tratto], new Punto3D(0, 0, 0), 0.0, true);
        const int Strisce = 60;
        const double Larghezza = 6.0 / Strisce, Carico = 2977.78;
        StazioneCarico Striscia(int i, double lato)
        {
            double y = (i + 0.5) * Larghezza, forza = Carico * (y < 3.0 ? 1.0 : (12.0 - y) / 9.0) * Larghezza, area = 1.5 * Larghezza;
            /* Forza nel quarto di corda, e un momento cabrante di 10 N m per metro. */
            Vettore3D f = new(0, 0, forza), m = new Vettore3D(0.375, lato * y, 0).Vettoriale(f) + new Vettore3D(0, 10.0 * Larghezza, 0);
            return new StazioneCarico(lato * y, 0, 0, 1, 0.375, 0, Larghezza, area, 0, f * (1.0 / area), m);
        }
        RisultatoCaricoApertura strisce = new(0, [.. new[] { -1.0, 1.0 }.SelectMany(lato => Enumerable.Range(0, Strisce).Select(i => Striscia(i, lato)))], null);
        CarichiVelivolo carichi = new(default, 1.0, [ala], [strisce], 1113.0, false);

        IReadOnlyList<SemialaSollecitata> semiali = CalcolatoreSollecitazioni.Calcola(carichi, 0, [], null, 1.0, 41)!;
        StazioneSollecitata radice = semiali[0].Stazioni[0], sinistra = semiali[1].Stazioni[0];
        esito.Verifica("ala a sbalzo degli appunti: alla radice T2 16377.8 N, M1 46155.6 N m", Math.Abs(radice.T2 - 16377.8) < 5 && Math.Abs(radice.M1 - 46155.6) < 25, $"{radice.T2:0.0} N, {radice.M1:0.0} N m");
        esito.Verifica("torsione: 10 N m per metro, cabrante, attorno al quarto di corda", Math.Abs(radice.Mt - 60.0) < 1e-6 && Math.Abs(semiali[0].Stazioni[20].Mt - 30.0) < 0.6, $"{radice.Mt:0.00} e {semiali[0].Stazioni[20].Mt:0.00} N m");
        esito.Verifica("semiala sinistra uguale alla destra", Math.Abs(sinistra.T2 - radice.T2) < 1e-6 && Math.Abs(sinistra.M1 - radice.M1) < 1e-6 && Math.Abs(sinistra.Mt - radice.Mt) < 1e-6, $"{sinistra.T2:0.0} {sinistra.M1:0.0} {sinistra.Mt:0.0}");
        esito.Verifica("fattore di carico: n = 3 come nella consegna", Math.Abs(CalcolatoreSollecitazioni.FattoreCarico(carichi, 1113.0)!.Value - 3.0) < 0.01, $"{CalcolatoreSollecitazioni.FattoreCarico(carichi, 1113.0):0.000}");

        /* Striscia di radice stampata piu larga del vero, come accanto a un equilibratore deflesso: la forza resta tutta. */
        RisultatoCaricoApertura larghe = strisce with { Stazioni = [.. strisce.Stazioni.Select(striscia => Math.Abs(striscia.Y) < Larghezza ? striscia with { Larghezza = 1.8 * Larghezza } : striscia)] };
        double conLarghe = CalcolatoreSollecitazioni.Calcola(carichi with { Strisce = [larghe] }, 0, [], null, 1.0, 41)![0].Stazioni[0].T2;
        esito.Verifica("striscia di radice con la larghezza sbagliata: alla radice non si perde carico", Math.Abs(conLarghe - radice.T2) < 1e-6, $"{conLarghe:0.0} N");

        /* 20 kg di longherone per semiala, distribuiti in modo uniforme: a n = 3 tolgono 3 g m. */
        ElementoMassa longherone = new("Spar R", "Spar", "", 20.0, new Punto3D(0.375, 3.0, 0));
        StazioneSollecitata alleggerita = CalcolatoreSollecitazioni.Calcola(carichi, 0, [longherone, longherone.Specchiato("Spar L")], 1113.0, 1.0, 41)![0].Stazioni[0];
        esito.Verifica("la massa della struttura alleggerisce la radice di n m g, e del suo momento", Math.Abs(radice.T2 - alleggerita.T2 - 20 * 32755.6 / 1113) < 1 && Math.Abs(radice.M1 - alleggerita.M1 - 60 * 32755.6 / 1113) < 2,
            $"-{radice.T2 - alleggerita.T2:0.0} N, -{radice.M1 - alleggerita.M1:0.0} N m");

        #endregion

        #region Sezione con longherone a I e D-box

        /* Profilo ellittico, corda 1 m, spessore 12%: aree note. */
        (double X, double Y)[] Ellisse() => [.. Enumerable.Range(0, 121).Select(i => { double t = 2 * Math.PI * i / 120.0; return (0.5 + 0.5 * Math.Cos(t), 0.06 * Math.Sin(t)); })];
        ContornoSezione contorno = ContornoSezione.DaPunti(Ellisse())!;
        Materiale compensato = LibreriaMateriali.Leggi(MaterialeLibreria.BirchPlywood)!, abete = LibreriaMateriali.Leggi(MaterialeLibreria.SitkaSpruce)!;
        Longherone principale = new("Main Spar", [0.25], SezioneLongherone.I, 0.03, 0.0, 0.0, abete, 0.004, 0.015, compensato), posteriore = new("Rear Spar", [0.7], SezioneLongherone.CAft, 0.02, 0.0, 0.0, abete, 0.003, 0.006, compensato);
        Rivestimento cassone = new("D-box", 0.3, 680 * 0.0015, compensato.Nome, compensato), tela = new("Covering", 1.0, 0.1, "");
        SezioneAlare sezione = SezioneAlare.Costruisci(contorno, 1.0, [(principale, 0.25), (posteriore, 0.7)], [cassone, tela])!;
        SollecitazioniSezione carico = new(-50, 3000, 0, 0, -4000, -150);
        StatoSezione stato = sezione.Sezione.Risolvi(carico);
        (double fx, double fy, double momento) = Somma(sezione.Sezione, stato);
        esito.Verifica("D-box e longherone posteriore: una cella chiusa e due parti separate", sezione.Sezione.Chiusa && sezione.Sezione.NumeroParti == 2 && SezioneAlare.Escluso(tela) is not null, $"GJ {sezione.Sezione.RigidezzaTorsionale:0} N m2");
        esito.Verifica("i flussi equilibrano taglio e torcente", Math.Abs(fx + 50) < 1e-6 && Math.Abs(fy - 3000) < 1e-6 && Math.Abs(momento + 150) < 1e-6, $"{fx:0.0} {fy:0.0} {momento:0.0}");
        double trazione = 0;
        for (int i = 0; i < sezione.Sezione.Nodi.Count; i++) trazione += sezione.Sezione.Nodi[i].RigidezzaAssiale * stato.Deformazioni[i];
        for (int k = 0; k < sezione.Sezione.Pareti.Count; k++)
            trazione += sezione.Sezione.Pareti[k].RigidezzaAssiale * stato.Flussi[k].Lunghezza * 0.5 * (stato.Deformazioni[sezione.Sezione.Pareti[k].Da] + stato.Deformazioni[sezione.Sezione.Pareti[k].A]);
        esito.Verifica("flessione pura: la somma degli sforzi assiali e nulla", Math.Abs(trazione) < 1e-6, $"{trazione:E1} N");

        /* Area della cella: mezza lente di ellisse fino al longherone, poco meno perche i nodi stanno nelle solette. */
        StatoSezione torsione = sezione.Sezione.Risolvi(new(0, 0, 0, 0, 0, 100));
        int fronte = Enumerable.Range(0, sezione.SulContorno.Count).Where(k => sezione.SulContorno[k]).MinBy(k => Math.Abs(sezione.Sezione.Nodi[sezione.Sezione.Pareti[k].Da].X));
        double teta = Math.Acos(0.5), area = 0.5 * 0.06 * (teta - Math.Sin(teta) * Math.Cos(teta)), flusso = Math.Abs(torsione.Flussi[fronte].Inizio);
        esito.Verifica("D-box in torsione: Bredt con l'area del cassone, entro il 12%", flusso > 100 / (2 * area) && flusso < 1.12 * 100 / (2 * area), $"q {flusso:0} N/m, Bredt {100 / (2 * area):0} N/m");
        VerificaPezzo dorso = sezione.Verifiche(stato).First(verifica => verifica is { Pezzo: "Main Spar caps", Grandezza: "compression" });
        esito.Verifica("riserva: resistenza diviso tensione", dorso.Riserva is double riserva && Math.Abs(riserva * dorso.Tensione - 38.2) < 1e-9 && dorso.Tensione > 5, $"sigma {dorso.Tensione:0.0} MPa, riserva {dorso.Riserva:0.00}");

        SezioneAlare Con(Longherone longherone, double posizione, double estensione = 0.3) => SezioneAlare.Costruisci(contorno, 1.0, [(longherone, posizione)], [cassone with { EstensioneCorda = estensione }])!;
        esito.Verifica("longherone piu basso del profilo: non tocca il rivestimento, niente cella", !Con(principale with { Altezza = 0.04 }, 0.25).Sezione.Chiusa && Con(principale, 0.25).Sezione.Chiusa, "aperta e chiusa");
        esito.Verifica("rivestimento che finisce sulla soletta, prima dell'anima: la cella si chiude", Con(posteriore with { Larghezza = 0.03 }, 0.25, 0.25).Sezione.Chiusa, "chiusa");

        /* Cassone alto 60 mm con solette da 15: la fibra lontana sta a 30 mm, la mezzeria a 22.5. */
        Longherone scatola = new("Box Spar", [0.5], SezioneLongherone.Box, 0.06, 0.06, 0.0, abete with { ModuloTaglio = 0.5 }, 0.004, 0.015, compensato);
        SezioneAlare aScatola = SezioneAlare.Costruisci(contorno, 1.0, [(scatola, 0.5)], [])!;
        StatoSezione flessa = aScatola.Sezione.Risolvi(new(0, 0, 0, 0, -500, 0));
        double lontana = aScatola.Verifiche(flessa).First(verifica => verifica is { Pezzo: "Box Spar caps", Grandezza: "compression" }).Tensione;
        esito.Verifica("cassone: tensione sulla fibra piu lontana della soletta", Math.Abs(lontana - 500 / aScatola.Sezione.RigidezzeFlessionali.XX * 0.03 * 11030) < 1e-6 && aScatola.Sezione.Chiusa, $"{lontana:0.00} MPa");
        esito.Verifica("T con l'anima senza modulo di Young: si dice cosa manca", SezioneAlare.Mancanti(principale with { Sezione = SezioneLongherone.T, MaterialeAnima = compensato with { ModuloYoung = null } }).Count() == 1, "Young Modulus");

        SezioneAlare chiusa = SezioneAlare.Costruisci(contorno, 1.0, [(principale, 0.25), (posteriore, 0.7)], [cassone with { EstensioneCorda = 1.0 }])!;
        (fx, fy, momento) = Somma(chiusa.Sezione, chiusa.Sezione.Risolvi(carico));
        esito.Verifica("rivestimento rigido su tutta la corda: tre celle, una parte sola, piu rigida", chiusa.Sezione.NumeroParti == 1 && chiusa.Sezione.RigidezzaTorsionale > 2 * sezione.Sezione.RigidezzaTorsionale && Math.Abs(fy - 3000) < 1e-6 && Math.Abs(momento + 150) < 1e-6, $"GJ {chiusa.Sezione.RigidezzaTorsionale:0} N m2");

        #endregion
    }

    /// <summary>Soluzione di un sistema lineare scritto con la colonna dei termini noti.</summary>
    private static double[] Gauss(double[,] sistema)
    {
        int numero = sistema.GetLength(0);
        for (int k = 0; k < numero; k++)
        {
            int perno = Enumerable.Range(k, numero - k).MaxBy(riga => Math.Abs(sistema[riga, k]));
            for (int j = 0; j <= numero; j++) (sistema[k, j], sistema[perno, j]) = (sistema[perno, j], sistema[k, j]);
            for (int riga = 0; riga < numero; riga++)
            {
                if (riga == k) continue;
                double fattore = sistema[riga, k] / sistema[k, k];
                for (int j = k; j <= numero; j++) sistema[riga, j] -= fattore * sistema[k, j];
            }
        }
        return [.. Enumerable.Range(0, numero).Select(i => sistema[i, numero] / sistema[i, i])];
    }

    /// <summary>Risultante dei flussi e loro momento attorno all'origine.</summary>
    internal static (double X, double Y, double Momento) Somma(SezioneSottile sezione, StatoSezione stato)
    {
        double x = 0, y = 0, momento = 0;
        for (int k = 0; k < sezione.Pareti.Count; k++)
        {
            (NodoSezione da, NodoSezione a) = (sezione.Nodi[sezione.Pareti[k].Da], sezione.Nodi[sezione.Pareti[k].A]);
            double medio = stato.Flussi[k].Risultante / stato.Flussi[k].Lunghezza;
            x += medio * (a.X - da.X);
            y += medio * (a.Y - da.Y);
            momento += medio * (da.X * a.Y - a.X * da.Y);
        }
        return (x, y, momento);
    }
}
