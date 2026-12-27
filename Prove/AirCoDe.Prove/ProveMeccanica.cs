using System.Globalization;
using System.Runtime.CompilerServices;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>
/// Prove delle formule di meccanica del volo contro conti fatti a mano, e dei risultati di VSPAERO contro le formule dei libri.
/// </summary>
/// <remarks>
/// I valori attesi non vengono mai dal codice che si prova: sono numeri calcolati a parte, oppure la stessa grandezza ricavata per un'altra
/// strada (rotazioni una dopo l'altra, differenze nel tempo, teoria della linea portante).
/// </remarks>
internal static class ProveMeccanica
{
    #region Attrezzi comuni

    private const double RadiantiPerGrado = Math.PI / 180.0, Gravita = 9.80665;

    private static double Scalare(Vettore3D a, Vettore3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static bool Vicino(double a, double b, double tolleranza) => Math.Abs(a - b) < tolleranza;

    /// <summary>Rotazione destrorsa di un vettore attorno a un versore (formula di Rodrigues). Input: angolo [rad].</summary>
    private static Vettore3D Ruota(Vettore3D v, Vettore3D asse, double angolo)
        => v * Math.Cos(angolo) + asse.Vettoriale(v) * Math.Sin(angolo) + asse * (Scalare(asse, v) * (1 - Math.Cos(angolo)));

    /// <summary>Assi corpo scritti in assi terra, girando il velivolo: imbardata, poi beccheggio, poi rollio, ognuno attorno al suo asse. Angoli in radianti.</summary>
    private static Vettore3D[] AssiCorpo(double rollio, double beccheggio, double imbardata)
    {
        Vettore3D[] assi = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];
        foreach ((int asse, double angolo) in new[] { (2, imbardata), (1, beccheggio), (0, rollio) })
        {
            Vettore3D perno = assi[asse];
            assi = [.. assi.Select(versore => Ruota(versore, perno, angolo))];
        }
        return assi;
    }

    private static TrattoAla Tratto(double apertura, double corda, double freccia, double posizione = 0.25) => new(apertura, corda, freccia, posizione, 0, 0, null);

    #endregion

    /// <summary>Esegue tutte le prove.</summary>
    public static void Esegui(Esito esito)
    {
        Terne(esito);
        Virata(esito);
        VelocitaDeiPunti(esito);
        Code(esito);
        VspAeroELibri(esito);
        Letture(esito);
    }

    #region Terne di riferimento

    private static void Terne(Esito esito)
    {
        Esito.Titolo("Meccanica: terne corpo, vento e terra");
        double peggiore = 0, euleri = 0, angoli = 0;
        Vettore3D[] corpo = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];
        foreach (double primo in new[] { -70.0, -12, 0, 33, 80 })
            foreach (double secondo in new[] { -25.0, 0, 10, 40 })
            {
                double a = primo * RadiantiPerGrado, b = secondo * RadiantiPerGrado, c = 0.7;
                TernaRiferimento terra = TerneVelivolo.Terra(a, b, c), vento = TerneVelivolo.Vento(b, a);
                foreach (TernaRiferimento terna in new[] { terra, vento, TerneVelivolo.Corpo(a) })
                    peggiore = Math.Max(peggiore, (terna.AsseX.Vettoriale(terna.AsseY) - terna.AsseZ).Modulo
                        + Math.Abs(terna.AsseX.Modulo - 1) + Math.Abs(terna.AsseY.Modulo - 1) + Math.Abs(Scalare(terna.AsseX, terna.AsseY)));

                /* Le stesse componenti, ottenute girando il velivolo un angolo alla volta. */
                Vettore3D[] girati = AssiCorpo(a, b, c);
                for (int k = 0; k < 3; k++)
                {
                    Vettore3D asse = TerneVelivolo.DaCorpoARhino(corpo[k]);
                    euleri = Math.Max(euleri, (new Vettore3D(Scalare(asse, terra.AsseX), Scalare(asse, terra.AsseY), Scalare(asse, terra.AsseZ)) - girati[k]).Modulo);
                }

                /* Dalla direzione della velocita si ritrovano alfa = atan(w / u) e beta = asin(v / V). */
                Vettore3D v = TerneVelivolo.DaRhinoACorpo(vento.AsseX);
                angoli = Math.Max(angoli, Math.Abs(Math.Atan2(v.Z, v.X) - b) + Math.Abs(Math.Asin(v.Y) - a));
            }
        esito.Verifica("versori lunghi 1, perpendicolari, destrorsi", peggiore < 1e-12, $"{peggiore:0.0e+0}");
        esito.Verifica("terna terra = imbardata, beccheggio e rollio dati uno dopo l'altro", euleri < 1e-12, $"{euleri:0.0e+0}");
        esito.Verifica("terna vento: alfa = atan(w / u), beta = asin(v / V)", angoli < 1e-12, $"{angoli:0.0e+0}");

        /* A mano, rollio 30, beccheggio 10, imbardata 20: muso = (cos10 cos20, cos10 sin20, -sin10); basso per l'ala destra = sin30 cos10. */
        TernaRiferimento nota = TerneVelivolo.Terra(30 * RadiantiPerGrado, 10 * RadiantiPerGrado, 20 * RadiantiPerGrado);
        Vettore3D muso = TerneVelivolo.DaCorpoARhino(new(1, 0, 0)), destra = TerneVelivolo.DaCorpoARhino(new(0, 1, 0));
        esito.Verifica("numeri a mano: muso 0.92542, 0.33682, -0.17365; ala destra in basso 0.49240", Vicino(Scalare(muso, nota.AsseX), 0.92542, 1e-5) && Vicino(Scalare(muso, nota.AsseY), 0.33682, 1e-5)
            && Vicino(Scalare(muso, nota.AsseZ), -0.17365, 1e-5) && Vicino(Scalare(destra, nota.AsseZ), 0.49240, 1e-5), "ok");
        Vettore3D giro = new(1.5, -2, 0.3);
        esito.Verifica("andata e ritorno fra corpo, Rhino e OpenVSP", (TerneVelivolo.DaRhinoACorpo(TerneVelivolo.DaCorpoARhino(giro)) - giro).Modulo < 1e-15
            && TerneVelivolo.DaRhinoAVsp(TerneVelivolo.DaVspARhino(new Punto3D(1.5, -2, 0.3))) == new Punto3D(1.5, -2, 0.3)
            && (TerneVelivolo.DaRhinoACorpo(TerneVelivolo.DaVspARhino(new Vettore3D(1, 2, 3))) - new Vettore3D(-1, 2, -3)).Modulo < 1e-15, "OpenVSP (1, 2, 3) = corpo (-1, 2, -3)");
    }

    #endregion

    #region Virata

    private static void Virata(Esito esito)
    {
        Esito.Titolo("Meccanica: virata livellata a 30 m/s, conti a mano");
        /* tan(45) = 1: R = V^2 / g = 91.774 m, giro in 2 pi R / V = 19.221 s, n = 1.41421. A 60 gradi R = 52.986 m, n = 2. */
        Vettore3D velocita = new(30, 0, 0);
        VirataStazionaria Virata(double gradi) => VirataStazionaria.DaAssetto(new(0, Math.Sin(gradi * RadiantiPerGrado), Math.Cos(gradi * RadiantiPerGrado)), velocita)!;
        VirataStazionaria media = Virata(45), stretta = Virata(60);
        esito.Verifica("45 gradi: raggio 91.774 m, giro in 19.221 s, n = 1.41421", Vicino(media.Raggio(30), 91.774, 1e-3) && Vicino(media.Periodo, 19.221, 1e-3) && Vicino(media.FattoreCarico(velocita), 1.41421, 1e-5), $"{media.Raggio(30):0.000} m, {media.Periodo:0.000} s, {media.FattoreCarico(velocita):0.00000}");
        esito.Verifica("60 gradi: raggio 52.986 m, n = 2", Vicino(stretta.Raggio(30), 52.986, 1e-3) && Vicino(stretta.FattoreCarico(velocita), 2, 1e-9), $"{stretta.Raggio(30):0.000} m, {stretta.FattoreCarico(velocita):0.00000}");

        /* Portanza = 2 pesi, niente resistenza: la virata a 60 gradi e in equilibrio. 500 kg. */
        CondizioneVolo volo = new(0, 0, new CorrenteAsintotica(30, 1.225), default, stretta);
        BilancioForze bilancio = BilancioForze.Calcola(TerneVelivolo.DaCorpoARhino(new(0, 0, -2 * 500 * Gravita)), TerneVelivolo.Terra(60 * RadiantiPerGrado, 0, 0).AsseZ, 500, volo)!;
        esito.Verifica("60 gradi con L = 2 W: equilibrio, accelerazione g tan(60) = 16.986 m/s2", bilancio.Residuo.Modulo < 1e-6 && Vicino(bilancio.Accelerazioni.Radiale, 16.986, 1e-3) && Vicino(bilancio.RampaGradi, 0, 1e-9), $"residuo {bilancio.Residuo.Modulo:0.0e+0} N, {bilancio.Accelerazioni.Radiale:0.000} m/s2");

        /* p, q, r senza la formula: gli assi corpo un istante prima e un istante dopo. Un asse che ruota ha derivata omega x asse. */
        const double omega = 0.35, rollio = 0.6, beccheggio = -0.2, istante = 1e-5;
        Vettore3D[] prima = AssiCorpo(rollio, beccheggio, 0.4 - omega * istante), ora = AssiCorpo(rollio, beccheggio, 0.4), dopo = AssiCorpo(rollio, beccheggio, 0.4 + omega * istante);
        Vettore3D[] derivata = [.. dopo.Zip(prima, (d, p) => (d - p) * (0.5 / istante))];
        Vettore3D attesa = new(Scalare(derivata[1], ora[2]), Scalare(derivata[2], ora[0]), Scalare(derivata[0], ora[1]));
        Vettore3D trovata = new VirataStazionaria(omega, rollio, beccheggio).VelocitaAngolareCorpo;
        esito.Verifica("p, q, r = rotazione vera degli assi nel tempo", (trovata - attesa).Modulo < 1e-8, $"p {trovata.X:0.00000}, q {trovata.Y:0.00000}, r {trovata.Z:0.00000}");
        Vettore3D ridotte = new VirataStazionaria(omega, rollio, beccheggio).VelocitaAngolariAdimensionali(40, 14, 1.1);
        esito.Verifica("p e r con b / 2V, q con c / 2V", Vicino(ridotte.X, attesa.X * 0.175, 1e-8) && Vicino(ridotte.Y, attesa.Y * 0.01375, 1e-8) && Vicino(ridotte.Z, attesa.Z * 0.175, 1e-8), "ok");
    }

    #endregion

    #region Velocita e incidenza dei punti del velivolo

    private static void VelocitaDeiPunti(Esito esito)
    {
        Esito.Titolo("Meccanica: velocita locali");
        /* Virata a destra, 30 gradi, 30 m/s: Omega = 9.80665 tan(30) / 30 = 0.188729; q = 0.094365, r = 0.163444 rad/s. */
        CondizioneVolo virata = new(0, 0, new CorrenteAsintotica(30, 1.225), new Punto3D(3, 0, 0), new VirataStazionaria(0.188729, 30 * RadiantiPerGrado, 0));
        Vettore3D interna = VelocitaLocali.VelocitaPuntoCorpo(virata, new(3, 5, 0)), esterna = VelocitaLocali.VelocitaPuntoCorpo(virata, new(3, -5, 0)), coda = VelocitaLocali.VelocitaPuntoCorpo(virata, new(7, 0, 0));
        esito.Verifica("virata a destra: a 5 m ala destra 29.183 m/s, sinistra 30.817 m/s", Vicino(interna.X, 29.183, 1e-3) && Vicino(esterna.X, 30.817, 1e-3), $"{interna.X:0.000} e {esterna.X:0.000} m/s");
        esito.Verifica("coda 4 m dietro: scende a 0.377 m/s, incidenza +0.721 gradi, e va verso l'esterno", Vicino(coda.Z, 0.377, 1e-3) && Vicino(VelocitaLocali.IncidenzaCinematica(coda) / RadiantiPerGrado, 0.721, 1e-3) && Vicino(coda.Y, -0.654, 1e-3), $"w {coda.Z:0.000}, v {coda.Y:0.000} m/s");

        /* Rollio solo, 0.5 rad/s: con il muso in verticale verso il basso tutta la rotazione e p. A 5 m w = 2.5 m/s, atan(2.5 / 30) = 4.764 gradi. */
        CondizioneVolo rollata = virata with { Virata = new VirataStazionaria(0.5, 0, -90 * RadiantiPerGrado) };
        double destra = VelocitaLocali.IncidenzaCinematica(VelocitaLocali.VelocitaPuntoCorpo(rollata, new(3, 5, 0))) / RadiantiPerGrado, sinistra = VelocitaLocali.IncidenzaCinematica(VelocitaLocali.VelocitaPuntoCorpo(rollata, new(3, -5, 0))) / RadiantiPerGrado;
        esito.Verifica("rollio a destra: l'ala destra scende e prende +4.764 gradi, la sinistra -4.764", Vicino(destra, 4.764, 1e-3) && Vicino(sinistra, -4.764, 1e-3), $"{destra:0.000} e {sinistra:0.000} gradi");
        esito.Verifica("volo dritto: tutti i punti alla stessa velocita", VelocitaLocali.VelocitaPuntoCorpo(virata with { Virata = null }, new(7, 5, 1)) == virata.VelocitaCorpo, "ok");
    }

    #endregion

    #region Bracci e volumi di coda

    private static void Code(Esito esito)
    {
        Esito.Titolo("Meccanica: bracci e volumi di coda, conti a mano");
        /* Rettangolari: ala 10 x 1 m a x 2, fuoco 2.25; coda 3 x 0.5 a x 7, fuoco 7.125; deriva alta 1, corda 0.8, a x 6.5, fuoco 6.7.
           c_HT = 4.875 1.5 / (1 10) = 0.73125; c_VT = 4.45 0.8 / (10 10) = 0.0356. */
        DefinizioneAla ala = new("Wing", 1, 0, null, 0.25, [Tratto(5, 1, 0)], new Punto3D(2, 0, 0), 0, true);
        DefinizioneAla coda = new("HT", 0.5, 0, null, 0.25, [Tratto(1.5, 0.5, 0)], new Punto3D(7, 0, 0.4), 0, true);
        DefinizioneAla deriva = new("VT", 0.8, 0, null, 0.25, [Tratto(1, 0.8, 0)], new Punto3D(6.5, 0, 0.1), 0, false, 90);
        BracciMomento senza = BracciMomento.Calcola(ala, coda, deriva, null), conBaricentro = BracciMomento.Calcola(ala, coda, deriva, new Punto3D(2.4, 0, 0.1));
        esito.Verifica("volumi di coda 0.73125 e 0.0356 (Raymer 6.28 e 6.29)", Vicino(senza.VolumeCodaOrizzontale!.Value, 0.73125, 1e-9) && Vicino(senza.VolumeCodaVerticale!.Value, 0.0356, 1e-9), $"{senza.VolumeCodaOrizzontale:0.00000}, {senza.VolumeCodaVerticale:0.00000}");
        esito.Verifica("il baricentro cambia i bracci (4.725, 4.3, -0.15 m) ma non i volumi", Vicino(conBaricentro.PianoOrizzontale!.BraccioLongitudinale, 4.725, 1e-9) && Vicino(conBaricentro.Deriva!.BraccioLongitudinale, 4.3, 1e-9)
            && Vicino(conBaricentro.Ala.BraccioLongitudinale, -0.15, 1e-9) && Vicino(conBaricentro.VolumeCodaOrizzontale!.Value, 0.73125, 1e-9) && Vicino(conBaricentro.VolumeCodaVerticale!.Value, 0.0356, 1e-9), "ok");
        esito.Verifica("bracci verticali: coda 0.3 m, meta deriva 0.5 m sopra", Vicino(conBaricentro.PianoOrizzontale.BraccioVerticale, 0.3, 1e-9) && Vicino(conBaricentro.Deriva.BraccioVerticale, 0.5, 1e-9), $"{conBaricentro.Deriva.BraccioVerticale:0.000} m");

        /* Rastremata 1.2 -> 0.6: MAC = 2/3 1.2 1.75 / 1.5 = 0.93333, a y = 10/6 2/1.5 = 2.22222; bordo d'entrata a 10 gradi: fuoco 2.22222 tan(10) + 0.23333 = 0.62517. */
        DefinizioneAla rastremata = new("Wing", 1.2, 0, null, 0.25, [Tratto(5, 0.6, 10, 0)], default, 0, true);
        esito.Verifica("ala rastremata a freccia: fuoco a 0.62517 m", Vicino(BracciMomento.CentroAerodinamico(rastremata).X, 0.62517, 1e-5) && Vicino(CaratteristicheAla.Calcola(rastremata).CordaMediaAerodinamica, 0.93333, 1e-5), $"{BracciMomento.CentroAerodinamico(rastremata).X:0.00000} m");
        esito.Verifica("senza code: niente volumi", BracciMomento.Calcola(ala, null, null, null) is { VolumeCodaOrizzontale: null, VolumeCodaVerticale: null, PianoOrizzontale: null, Deriva: null, RiferimentoSulCentroAerodinamicoAla: true }, "null");
    }

    #endregion

    #region Risultati di VSPAERO contro le formule dei libri

    /// <summary>
    /// Le derivate del volo registrato (<see cref="ProveRegressione"/>) confrontate con le stime di primo progetto.
    /// </summary>
    /// <remarks>
    /// Le stime valgono entro il 10% circa: non misurano la precisione di VSPAERO, ma trovano un segno rovesciato, un fattore 2 (b / 2V o b / V),
    /// gradi al posto di radianti, un polo o una lunghezza di riferimento sbagliati. Pendenze dalla linea portante: a = 2 pi AR / (AR + 2).
    /// </remarks>
    private static void VspAeroELibri(Esito esito)
    {
        Esito.Titolo("VSPAERO e formule dei libri: volo registrato");
        Dictionary<string, double> v = File.ReadAllLines(Path.Combine(Cartella(), "virata-valori.txt")).Select(riga => riga.Split(';')).ToDictionary(campi => campi[0], campi => double.Parse(campi[1], CultureInfo.InvariantCulture));

        /* Geometria di ProveRegressione, in metri: trapezi dell'ala 1.72-0.58-0.18, coda 0.88-0.45, deriva 1.0-0.73. Fuochi a un quarto di corda. */
        const double b = 14.06, s = 2 * (6.75 * (1.72 + 0.58) / 2 + 0.28 * (0.58 + 0.18) / 2), sCoda = 1.39 * (0.88 + 0.45), xBaricentro = 2.836;
        const double fuocoCoda = 7.251 + 0.25 * 0.88, fuocoDeriva = 6.2 + 0.25, allungamento = b * b / s, allungamentoCoda = 2.78 * 2.78 / sCoda;
        const double corda = 1.1193, fuocoAla = 2.869, rastremazione = 0.3;
        double Pendenza(double ar) => 2 * Math.PI * ar / (ar + 2);
        double aAla = Pendenza(allungamento), aCoda = Pendenza(allungamentoCoda), braccio = fuocoCoda - xBaricentro;
        double svergola = 1 - 2 * aAla / (Math.PI * allungamento), portanzaCoda = aCoda * sCoda / s * svergola;

        void Confronta(string nome, double vspaero, double libro, double scarto)
            => esito.Verifica(nome, Math.Abs(vspaero / libro - 1) < scarto, $"VSPAERO {vspaero:0.000}, a mano {libro:0.000}");

        Confronta("CL_alfa: ala piu coda nella deflessione dell'ala", v["CL_Alpha"], aAla + portanzaCoda, 0.07);
        double neutro = (aAla * fuocoAla + portanzaCoda * fuocoCoda) / (aAla + portanzaCoda);
        esito.Verifica("punto neutro: media dei fuochi pesata con le portanze, entro 8 cm", Math.Abs(v["X_np"] - neutro) < 0.08, $"VSPAERO {v["X_np"]:0.000} m, a mano {neutro:0.000} m");
        esito.Verifica("margine statico = -Cm_alfa / CL_alfa = (x_np - x_cg) / c", Vicino(v["SM"], -v["CMm_Alpha"] / v["CL_Alpha"], 1e-9) && Vicino(v["SM"], (v["X_np"] - xBaricentro) / corda, 1e-3), $"{v["SM"]:0.0000}");
        Confronta("Cm_q: smorzamento della coda, -2 a V_H L / c", v["CMm_q"], -2 * aCoda * braccio * sCoda / (corda * s) * braccio / corda, 0.15);
        Confronta("Cl_p: ala rastremata, -a (1 + 3 l) / (12 (1 + l)) con AR + 4", v["CMl_p"], -2 * Math.PI * allungamento / (allungamento + 4) * (1 + 3 * rastremazione) / (12 * (1 + rastremazione)), 0.12);

        /* Una forza in coda e il suo momento: il rapporto e il braccio, misurato sul disegno. */
        Confronta("equilibratore: momento / portanza = braccio della coda [m]", -v["CMm_Elevator"] / v["CL_Elevator"] * corda, braccio, 0.10);
        Confronta("derapata: imbardata / forza laterale = braccio della deriva [m]", -v["CMn_Beta"] / v["CFy_Beta"] * b, fuocoDeriva - xBaricentro, 0.10);
        double timone = -v["CMn_Rudder"] / v["CFy_Rudder"] * b;
        esito.Verifica("timone: la forza cade fra il fuoco e la cerniera della deriva", timone > fuocoDeriva - xBaricentro && timone < 6.2 + 0.75 - xBaricentro, $"{timone:0.000} m");

        esito.Verifica("segni: stabile in beccheggio, direzione e rollio; smorzato attorno ai tre assi", v["CMm_Alpha"] < 0 && v["CMn_Beta"] > 0 && v["CMl_Beta"] < 0 && v["CMm_q"] < 0 && v["CMl_p"] < 0 && v["CMn_r"] < 0, "ok");
        esito.Verifica("segni: in virata l'ala esterna alza, in rollata l'imbardata e contraria", v["CMl_r"] > 0 && v["CMn_p"] < 0, "ok");
        /* Attorno all'asse normale alla corrente: in assi corpo la portanza, inclinata in avanti dall'incidenza, nasconde l'imbardata inversa. Rollio a sinistra, muso a destra. */
        double incidenza = v["incidenza"] * RadiantiPerGrado, inversa = v["CMn_Aileron"] * Math.Cos(incidenza) - v["CMl_Aileron"] * Math.Sin(incidenza);
        esito.Verifica("comandi positivi: equilibratore picchia, alettone alza la destra e il muso va a destra, imbardata inversa", v["CMm_Elevator"] < 0 && v["CL_Elevator"] > 0 && v["CMl_Aileron"] < 0 && inversa > 0, $"Cn attorno all'asse vento {inversa:0.0000}");

        /* Resistenza indotta a derapata nulla: mai sotto quella ellittica di molto, CDi = CL^2 / (pi AR e). Caso senza-derapata di ProveContatto. */
        double e = 0.4609539779 * 0.4609539779 / (Math.PI * 14.05787 * 14.05787 / 15.76901 * 0.005814336341);
        esito.Verifica("resistenza indotta: efficienza di Oswald fra 0.85 e 1", e is > 0.85 and < 1.0, $"e = {e:0.000}");
    }

    private static string Cartella([CallerFilePath] string sorgente = "") => Path.Combine(Path.GetDirectoryName(sorgente)!, "Riferimenti");

    #endregion

    #region Intervallo delle incidenze e lettura di un'ala da OpenVSP

    private static void Letture(Esito esito)
    {
        Esito.Titolo("Scansione di incidenze e ala letta da un file .vsp3");
        esito.Verifica("intervalli: buoni e sbagliati", new IntervalloIncidenze(-4, 12, 9).Valida().Count == 0 && new IntervalloIncidenze(3, 3, 1).Valida().Count == 0 && new IntervalloIncidenze(5, 5, 3).Valida().Count == 1
            && new IntervalloIncidenze(0, 5, 0).Valida().Count == 1 && new IntervalloIncidenze(double.NaN, 5, 1).Valida().Count == 1, "ok");

        const string modello = """
            <Vsp_Geometry><Vehicle><Geom><ParmContainer><Name>Ala</Name>
            <XForm><X_Rel_Location Value="2.5"/><Y_Rel_Location Value="0"/><Z_Rel_Location Value="0.25"/><Y_Rel_Rotation Value="1.5"/><X_Rel_Rotation Value="0"/></XForm>
            <Sym><Sym_Planar_Flag Value="2"/></Sym><WingGeom><RelativeTwistFlag Value="1"/><RelativeDihedralFlag Value="1"/></WingGeom></ParmContainer>
            <GeomBase><TypeName>Wing</TypeName></GeomBase><WingGeom><XSecSurf>
            <XSec><ParmContainer><XSec><Twist Value="0.5"/></XSec></ParmContainer></XSec>
            <XSec><ParmContainer><XSec><Root_Chord Value="1.72"/><Span Value="6.75"/><Tip_Chord Value="0.58"/><Sweep Value="-2"/><Sweep_Location Value="0.25"/><Dihedral Value="3"/><Twist Value="-1"/><Twist_Location Value="0.25"/></XSec></ParmContainer></XSec>
            <XSec><ParmContainer><XSec><Span Value="0.28"/><Tip_Chord Value="0.18"/><Sweep Value="37"/><Sweep_Location Value="0"/><Dihedral Value="2"/><Twist Value="-0.5"/><Twist_Location Value="0.25"/></XSec></ParmContainer></XSec>
            </XSecSurf></WingGeom></Geom></Vehicle></Vsp_Geometry>
            """;
        DefinizioneAla? ala = LettoreVsp3.Leggi(modello, null).Ala;
        esito.Verifica("posizione, calettamento, simmetria e corde", ala is { Nome: "Ala", CordaRadice: 1.72, IncidenzaGradi: 1.5, Simmetrica: true, TwistRadiceGradi: 0.5 } && ala.PosizioneRadice == new Punto3D(2.5, 0, 0.25) && ala.Tratti is [{ Apertura: 6.75, CordaEstremita: 0.58, FrecciaGradi: -2 }, { CordaEstremita: 0.18, PosizioneFreccia: 0 }], "ok");
        esito.Verifica("twist e diedro relativi si sommano: -0.5 e -1, 3 e 5 gradi", ala is { Tratti: [{ TwistEstremitaGradi: -0.5, DiedroGradi: 3 }, { TwistEstremitaGradi: -1, DiedroGradi: 5 }] }, "ok");
        esito.Verifica("ala che non c'e: spiegazione, non un errore", LettoreVsp3.Leggi(modello, "Altra") is { Ala: null, Avvisi.Count: 1 }, "null");
        CultureInfo prima = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");
        double corda = LettoreVsp3.Leggi(modello, null).Ala!.CordaRadice;
        CultureInfo.CurrentCulture = prima;
        esito.Verifica("con Windows in italiano 1.72 resta 1.72", corda == 1.72, $"{corda}");
    }

    #endregion
}
