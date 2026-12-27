using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Prove;

/// <summary>
/// Prove dei piani delle centine: perpendicolari alla linea dei fuochi, bisettori fra due tratti, uguali alle sezioni senza diedro e senza freccia.
/// </summary>
internal static class ProvePianiCentine
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Piani delle centine");
        ProvaSenzaInclinazioni(esito);
        ProvaPerpendicolari(esito);
        ProvaBisettore(esito);
        ProvaPuntaRaccordata(esito);
        ProvaConfini(esito);
        ProvaDistanza(esito);
        ProvaDeriva(esito);
    }

    /* Verso dell'apertura di una superficie distesa, normale alle sezioni. */
    private static readonly Vettore3D _apertura = new(0.0, 1.0, 0.0);

    #region Senza diedro e senza freccia: niente cambia

    private static void ProvaSenzaInclinazioni(Esito esito)
    {
        /* Rastremata, con il 25% dritto: i piani devono essere quelli di sempre, y costante, e la distanza deve essere y. */
        PianiCentine piani = Piani(Ala(new TrattoAla(4.0, 0.9, 0.0, 0.25, 0.0, 0.0, "a.dat"), new TrattoAla(2.75, 0.58, 0.0, 0.25, 0.0, 0.0, "a.dat")));
        double scartoNormale = Distanze(piani, 40).Max(d => (piani.A(d).Normale - _apertura).Modulo);
        double scartoPosto = Distanze(piani, 40).Max(d => Math.Abs(piani.A(d).Punto.Y - d));
        esito.Verifica("diedro 0 e linea dei fuochi dritta: gli stessi piani di prima", scartoNormale < 1e-12 && scartoPosto < 1e-12, $"normale {scartoNormale:E1}, posto {scartoPosto:E1} m");

        double scartoDistanza = Distanze(piani, 40).Max(d => Math.Abs(piani.Distanza(new Punto3D(3.7, d, 0.1)) - d));
        esito.Verifica("diedro 0 e linea dei fuochi dritta: la distanza e quella lungo l'apertura", scartoDistanza < 1e-5, $"{scartoDistanza:E1} m");
    }

    #endregion

    #region Angolo retto con la linea dei fuochi

    private static void ProvaPerpendicolari(Esito esito)
    {
        /* Misure del MDM-01: diedro 5 gradi, 25% a freccia -2.2 gradi, prima centina a 0.348 m. */
        DefinizioneAla ala = Ala(new TrattoAla(6.75, 0.58, -2.2, 0.25, 5.0, 0.0, "a.dat"));
        PianiCentine piani = Piani(ala);
        Vettore3D linea = Verso(ala, 0, 1);
        double peggiore = new[] { 0.348, 1.0, 2.5, 4.0, 6.0 }.Max(d => Gradi(piani.A(d).Normale, linea));
        esito.Verifica("diedro 5 e freccia -2.2: centina a 90 gradi con la linea dei fuochi", peggiore < 1e-5, $"scarto {peggiore:E1} gradi, radice a 0.348 m compresa");

        /* La stessa ala con 10 gradi di freccia: con la corda di 1.72 m e il caso in cui la radice stava ancora 2 gradi fuori. */
        DefinizioneAla freccia = Ala(new TrattoAla(6.75, 0.58, 10.0, 0.25, 0.0, 0.0, "a.dat"));
        double aFreccia = Gradi(Piani(freccia).A(0.348).Normale, Verso(freccia, 0, 1));
        esito.Verifica("freccia 10 gradi: anche la prima centina, a 0.348 m, e a 90 gradi", aFreccia < 1e-5, $"scarto {aFreccia:E1} gradi");

        Vettore3D normale = piani.A(0.348).Normale;
        esito.Verifica("il piano pende con il diedro e gira con la freccia", (normale - new Vettore3D(-0.0384, 0.9955, 0.0871)).Modulo < 2e-3, $"({normale.X:0.0000}, {normale.Y:0.0000}, {normale.Z:0.0000})");
    }

    #endregion

    #region Due tratti: piano bisettore

    private static void ProvaBisettore(Esito esito)
    {
        DefinizioneAla ala = Ala(new TrattoAla(3.0, 1.2, 0.0, 0.25, 2.0, 0.0, "a.dat"), new TrattoAla(3.0, 0.6, 6.0, 0.25, 9.0, 0.0, "a.dat"));
        PianiCentine piani = Piani(ala);
        Vettore3D prima = Verso(ala, 0, 1), dopo = Verso(ala, 1, 2), normale = piani.A(piani.Distanze[1]).Normale;
        double conPrima = Gradi(normale, prima), conDopo = Gradi(normale, dopo), fra = Gradi(prima, dopo);
        esito.Verifica("al cambio di tratto il piano e bisettore", Math.Abs(conPrima - conDopo) < 1e-5 && Math.Abs(conPrima + conDopo - fra) < 1e-5, $"{conPrima:0.000} e {conDopo:0.000} gradi, fra i tratti {fra:0.000}");
        esito.Verifica("in mezzo a ogni tratto la centina torna perpendicolare al suo", Gradi(piani.A(0.5 * piani.Distanze[1]).Normale, prima) < 1e-5
            && Gradi(piani.A(0.5 * (piani.Distanze[1] + piani.Distanze[2])).Normale, dopo) < 1e-5, "due tratti con diedro e freccia diversi");
    }

    #endregion

    #region Punta raccordata

    private static void ProvaPuntaRaccordata(Esito esito)
    {
        DefinizioneAla dritta = Ala(new TrattoAla(6.75, 0.58, -2.0, 0.25, 3.0, 0.0, "a.dat"), new TrattoAla(0.28, 0.18, 37.33, 0.25, 20.0, 0.0, "b.dat"));
        DefinizioneAla curva = dritta with { Tratti = RaccordoEstremita.Applica(dritta.Tratti, dritta.CordaRadice, dritta.TwistRadiceGradi, 8) };
        PianiCentine piani = Piani(curva);
        double scarto = Gradi(piani.A(piani.Distanze[1]).Normale, Verso(curva, 0, 1));
        esito.Verifica("dove comincia la punta raccordata la centina segue ancora il tratto prima", scarto < 1e-5, $"{scarto:E1} gradi");
    }

    #endregion

    #region Radice, estremita, piani che non si incrociano

    private static void ProvaConfini(Esito esito)
    {
        /* Coda a freccia e corta: e il caso peggiore, i piani inclinati uscirebbero dalla radice e dalla punta. */
        DefinizioneAla ala = Ala(new TrattoAla(1.2, 0.45, 25.0, 0.25, 5.0, 0.0, "a.dat")) with { CordaRadice = 0.8 };
        NonSiIncrociano(esito, "freccia 25 gradi", ala);
        /* Un tratto corto e dritto accanto a uno a freccia forte: il bisettore pieno farebbe incrociare le centine verso il bordo d'uscita. */
        NonSiIncrociano(esito, "tratto corto, poi freccia 25 gradi", Ala(new TrattoAla(0.30, 1.0, 0.0, 0.25, 0.0, 0.0, "a.dat"), new TrattoAla(2.0, 0.6, 25.0, 0.25, 0.0, 0.0, "a.dat")) with { CordaRadice = 1.0 });

        PianiCentine piani = Piani(ala);
        double radice = (piani.A(0.0).Normale - _apertura).Modulo, estremita = (piani.A(piani.Distanze[^1]).Normale - _apertura).Modulo;
        esito.Verifica("alla radice e all'estremita il piano e la sezione", radice < 1e-12 && estremita < 1e-12, $"{radice:E1}, {estremita:E1}");
    }

    private static void NonSiIncrociano(Esito esito, string caso, DefinizioneAla ala)
    {
        PianiCentine piani = Piani(ala);
        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala);
        foreach ((string nome, Func<SezioneAla, Punto3D> bordo) in new (string, Func<SezioneAla, Punto3D>)[] { ("bordo d'entrata", sezione => sezione.BordoEntrata), ("bordo d'uscita", sezione => sezione.BordoUscita) })
        {
            /* Il bordo e una spezzata: il taglio si conta in numero di tratti, quello che il piano incontra davvero. */
            double[] tagli = [.. Distanze(piani, 200).Select(d => Enumerable.Range(0, sezioni.Count - 1)
                .Select(i => (Tratto: i, Dove: Taglio(piani.A(d), bordo(sezioni[i]), bordo(sezioni[i + 1]))))
                .OrderBy(voce => Math.Max(0.0, Math.Abs(voce.Dove - 0.5) - 0.5)).Select(voce => voce.Tratto + voce.Dove).First())];
            double passo = tagli.Zip(tagli.Skip(1)).Min(coppia => coppia.Second - coppia.First);
            esito.Verifica($"{caso}, {nome}: i piani non si incrociano e restano sulla superficie", passo > 0.0 && tagli[0] > -1e-9 && tagli[^1] < sezioni.Count - 1 + 1e-9,
                $"da {tagli[0]:0.000} a {tagli[^1]:0.000} tratti, passo minimo {passo:0.00000}");
        }
    }

    #endregion

    #region Distanza di un punto

    private static void ProvaDistanza(Esito esito)
    {
        DefinizioneAla ala = Ala(new TrattoAla(6.75, 0.58, -2.2, 0.25, 5.0, 0.0, "a.dat"));
        PianiCentine piani = Piani(ala);
        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala);
        double Scarto(double d)
        {
            double frazione = Taglio(piani.A(d), sezioni[0].BordoUscita, sezioni[1].BordoUscita);
            return Math.Abs(piani.Distanza(sezioni[0].BordoUscita.Trasla(sezioni[1].BordoUscita.Meno(sezioni[0].BordoUscita), frazione)) - d);
        }
        double peggiore = Distanze(piani, 50).Max(Scarto);
        esito.Verifica("il bordo d'uscita di una centina ha la distanza della centina", peggiore < 1e-5, $"{peggiore:E1} m");
    }

    #endregion

    #region Superficie ruotata

    private static void ProvaDeriva(Esito esito)
    {
        DefinizioneAla distesa = Ala(new TrattoAla(1.3, 0.5, 15.0, 0.25, 0.0, 0.0, "a.dat")) with { Simmetrica = false };
        PianiCentine piani = Piani(distesa), ruotati = Piani(distesa with { RotazioneXGradi = 90.0 });
        double scarto = Distanze(piani, 20).Max(d => (piani.A(d).Normale.RuotaAttorno(Vettore3D.AsseX, 0.5 * Math.PI) - ruotati.A(d).Normale).Modulo);
        esito.Verifica("deriva: i piani ruotano con la superficie", scarto < 1e-9, $"{scarto:E1}");

        /* Come la fa Vertical Tail: due tratti a forte freccia. Distesa per costruire la struttura, la scelta deve restare. */
        DefinizioneAla deriva = Ala(new TrattoAla(1.15, 0.76, 36.0, 0.25, 0.0, 0.0, "a.dat"), new TrattoAla(0.15, 0.58, 56.1, 0.25, 0.0, 0.0, "a.dat"))
            with { Simmetrica = false, CordaRadice = 1.0, RotazioneXGradi = 90.0, CentineSullaCorrente = true };
        foreach ((string caso, DefinizioneAla ala, Vettore3D attesa) in new[] { ("in piedi", deriva, Vettore3D.AsseZ), ("distesa", deriva with { RotazioneXGradi = 0.0 }, new Vettore3D(0.0, 1.0, 0.0)) })
        {
            PianiCentine suoi = Piani(ala);
            double inclinate = Distanze(suoi, 40).Max(d => (suoi.A(d).Normale - attesa).Modulo);
            esito.Verifica($"deriva {caso}, freccia 36 gradi: tutte le centine parallele alla corrente", inclinate < 1e-12, $"{inclinate:E1}");
        }
    }

    #endregion

    #region Misure di appoggio

    private static DefinizioneAla Ala(params TrattoAla[] tratti) => new("Wing", 1.72, 0.0, "a.dat", 0.25, tratti, new Punto3D(2.54, 0.0, 0.0), 0.0, true);

    private static PianiCentine Piani(DefinizioneAla ala) => new(CalcolatoreSezioniAla.Calcola(ala), ala.Tratti, ala.CentineSullaCorrente);

    private static IEnumerable<double> Distanze(PianiCentine piani, int passi) => Enumerable.Range(0, passi + 1).Select(i => piani.Distanze[^1] * i / passi);

    private static Punto3D Fuoco(SezioneAla sezione) => sezione.BordoEntrata.Trasla(sezione.BordoUscita.Meno(sezione.BordoEntrata), 0.25);

    /// <summary>Verso della linea dei fuochi fra due sezioni, rifatto qui dalle sezioni per non usare la funzione in prova.</summary>
    private static Vettore3D Verso(DefinizioneAla ala, int da, int a)
    {
        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala);
        return Fuoco(sezioni[a]).Meno(Fuoco(sezioni[da])).Normalizza();
    }

    /// <summary>Dove un piano taglia un segmento, in frazione della sua lunghezza.</summary>
    private static double Taglio(PianoCentina piano, Punto3D inizio, Punto3D fine)
        => piano.Punto.Meno(inizio).Scalare(piano.Normale) / fine.Meno(inizio).Scalare(piano.Normale);

    /// <summary>Angolo fra due versori: dal seno e dal coseno, preciso anche quando e quasi zero.</summary>
    private static double Gradi(Vettore3D primo, Vettore3D secondo) => Math.Atan2(primo.Vettoriale(secondo).Modulo, primo.Scalare(secondo)) * 180.0 / Math.PI;

    #endregion
}
