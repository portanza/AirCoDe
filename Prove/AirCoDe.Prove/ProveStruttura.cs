using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della struttura senza geometria Rhino: ripartizione di centine e ordinate, sezioni dei longheroni,
/// libreria dei materiali; e del carico della deriva riportato in piano.
/// </summary>
internal static class ProveStruttura
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Struttura: centine, ordinate, longheroni, materiali");
        Ripartizione(esito);
        SezioniLongherone(esito);
        Materiali(esito);
        CaricoDeriva(esito);
    }

    #region Ripartizione di centine e ordinate

    private static void Ripartizione(Esito esito)
    {
        int[] campate = RipartizioneStruttura.CampatePerTratto(12, [6.75, 0.28]);
        esito.Verifica("12 centine su due tratti: 11 campate, 10 sul lungo", campate is [10, 1], string.Join(" + ", campate));
        esito.Verifica("centine meno delle sezioni: una campata per tratto", RipartizioneStruttura.CampatePerTratto(1, [2, 1, 1]) is [1, 1, 1], "1 1 1");

        /* La ripartizione e la migliore: nessun'altra con lo stesso totale ha la campata massima piu piccola. */
        double[] tratti = [3.1, 1.7, 0.9];
        int[] trovata = RipartizioneStruttura.CampatePerTratto(10, tratti);
        double Massima(int[] suddivisione) => suddivisione.Select((numero, i) => tratti[i] / numero).Max();
        double migliore = double.PositiveInfinity;
        for (int primo = 1; primo <= 7; primo++)
            for (int secondo = 1; primo + secondo <= 8; secondo++)
                migliore = Math.Min(migliore, Massima([primo, secondo, 9 - primo - secondo]));
        esito.Verifica("campata massima la piu piccola possibile", trovata.Sum() == 9 && Math.Abs(Massima(trovata) - migliore) < 1e-12, $"{Massima(trovata):0.000} m");

        double[] aperta = RipartizioneStruttura.Ordinate(6.0, 7, 0.01, true, true);
        esito.Verifica("ordinate, estremi aperti: prima e ultima dentro il bordo, passo costante",
            aperta.Length == 7 && Math.Abs(aperta[0] - 0.005) < 1e-12 && Math.Abs(aperta[^1] - 5.995) < 1e-12 && Math.Abs(aperta[1] - aperta[0] - (aperta[6] - aperta[5])) < 1e-12,
            $"{aperta[0]:0.000} ... {aperta[^1]:0.000} m");
        double[] chiusa = RipartizioneStruttura.Ordinate(6.0, 5, 0.01, false, false);
        esito.Verifica("ordinate, punte chiuse: un passo di distanza dalle punte", chiusa.Length == 5 && Math.Abs(chiusa[0] - 1.0) < 1e-12 && Math.Abs(chiusa[^1] - 5.0) < 1e-12,
            $"{chiusa[0]:0.0} ... {chiusa[^1]:0.0} m");
        esito.Verifica("una sola ordinata: a meta", RipartizioneStruttura.Ordinate(6.0, 1, 0.01, true, false) is [3.0], "3 m");
    }

    #endregion

    #region Sezioni dei longheroni

    private static void SezioniLongherone(Esito esito)
    {
        Materiale abete = LibreriaMateriali.Leggi(MaterialeLibreria.SitkaSpruce)!;
        Longherone LongheroneDi(SezioneLongherone sezione, double altezza = 0.2) => new("Prova", [0.3], sezione, 0.06, altezza, 0.0, abete, 0.004, 0.015);

        /* Area attesa: solette 0.06 x 0.015, anima 0.004 per l'altezza che resta. */
        double soletta = 0.06 * 0.015;
        foreach ((SezioneLongherone sezione, double attesa) in new[]
        {
            (SezioneLongherone.Rectangle, 0.06 * 0.2), (SezioneLongherone.I, 2 * soletta + 0.004 * 0.17), (SezioneLongherone.C, 2 * soletta + 0.004 * 0.17),
            (SezioneLongherone.CAft, 2 * soletta + 0.004 * 0.17), (SezioneLongherone.T, soletta + 0.004 * 0.185), (SezioneLongherone.Box, 2 * soletta + 2 * 0.004 * 0.17),
        })
        {
            Longherone longherone = LongheroneDi(sezione);
            IReadOnlyList<RettangoloSezione> rettangoli = longherone.Rettangoli(0.2, longherone.SolettaPer(0.2));
            double area = rettangoli.Sum(rettangolo => (rettangolo.X1 - rettangolo.X0) * (rettangolo.Y1 - rettangolo.Y0));
            bool separati = rettangoli.All(primo => rettangoli.All(secondo => primo == secondo || Math.Min(primo.X1, secondo.X1) - Math.Max(primo.X0, secondo.X0) < 1e-12 || Math.Min(primo.Y1, secondo.Y1) - Math.Max(primo.Y0, secondo.Y0) < 1e-12));

            /* Contorno: stessa area (formula dei trapezi), antiorario; il cassone toglie alla centina anche il suo interno. */
            double contorno = Area(longherone.Contorno(0.2, 0.015, 0.0));
            double attesoContorno = sezione == SezioneLongherone.Box ? 0.06 * 0.2 : attesa;
            esito.Verifica($"sezione {sezione}: area dei pezzi e del contorno",
                Math.Abs(area - attesa) < 1e-12 && separati && Math.Abs(contorno - attesoContorno) < 1e-12 && longherone.Valida(3).Count == 0, $"{area * 1e4:0.00} cm2");
        }

        double sporgente = Area(LongheroneDi(SezioneLongherone.I).Contorno(0.2, 0.015, 0.01));
        esito.Verifica("contorno sporgente oltre dorso e ventre: solo le solette si allungano", Math.Abs(sporgente - (2 * 0.06 * 0.025 + 0.004 * 0.17)) < 1e-12, $"{sporgente * 1e4:0.00} cm2");

        Longherone dalProfilo = LongheroneDi(SezioneLongherone.I, 0.0);
        esito.Verifica("altezza 0: segue il profilo, le solette si assottigliano dove non ci stanno",
            dalProfilo.AltezzaDalProfilo && dalProfilo.Valida(3).Count == 0 && dalProfilo.SolettaPer(0.2) == 0.015 && Math.Abs(dalProfilo.SolettaPer(0.02) - 0.008) < 1e-12, "15 mm -> 8 mm");
        esito.Verifica("solette piu alte del longherone, anima piu larga, altezza negativa: rifiutate",
            LongheroneDi(SezioneLongherone.I, 0.03).Valida(3).Count == 1 && (LongheroneDi(SezioneLongherone.Box) with { SpessoreAnima = 0.03 }).Valida(3).Count == 1 && LongheroneDi(SezioneLongherone.I, -1).Valida(3).Count == 1, "3 errori");
    }

    private static double Area(IReadOnlyList<(double X, double Y)> vertici)
        => 0.5 * vertici.Select((vertice, i) => (vertice, successivo: vertici[(i + 1) % vertici.Count])).Sum(lato => lato.vertice.X * lato.successivo.Y - lato.successivo.X * lato.vertice.Y);

    #endregion

    #region Libreria dei materiali

    private static void Materiali(Esito esito)
    {
        MaterialeLibreria[] tutti = [.. Enum.GetValues<MaterialeLibreria>().Where(quale => quale != MaterialeLibreria.Custom)];
        esito.Verifica("libreria: ogni voce valida, con fonte e colore",
            tutti.All(quale => LibreriaMateriali.Leggi(quale) is { Fonte.Length: > 0, Colore: not null } materiale && materiale.Valida().Count == 0), $"{tutti.Length} materiali");
        esito.Verifica("Custom: nessun materiale", LibreriaMateriali.Leggi(MaterialeLibreria.Custom) is null, "null");
        esito.Verifica("modulo negativo rifiutato", new Materiale("X", 500, null, ModuloYoung: -1).Valida().Count == 1, "1 errore");
    }

    #endregion

    #region Carico della deriva riportato in piano

    /// <summary>Una deriva con la forza laterale nota: in piano diventa portanza, e il punto torna al suo posto.</summary>
    private static void CaricoDeriva(Esito esito)
    {
        DefinizioneAla deriva = new("Deriva", 1.0, 0.0, null, 0.25, [new TrattoAla(1.3, 0.7, 0.0, 0.25, 0.0, 0.0, null)], new Punto3D(5.85, 0.1, 0.05), 0.0, false, 90.0);
        RisultatoCaricoApertura carico = new(0.0,
        [
            new(0.1, 0.0, 0.0, 3, 6.2, 0.05 + 0.325, 0.65, 0.60, 0.01, new Vettore3D(0.01, -0.3, 0.0)),
            new(0.1, 0.0, 0.0, 3, 6.4, 0.05 + 0.975, 0.65, 0.50, 0.01, new Vettore3D(0.01, -0.2, 0.0)),
        ], 1.0);

        var inPiano = carico.InPiano(deriva);
        esito.Verifica("deriva in piano: Y lungo l'apertura, cl = forza laterale",
            inPiano is [{ Specchiata: false } piano] && Math.Abs(piano.Carico.Stazioni[0].Y - 0.325) < 1e-12 && Math.Abs(piano.Carico.Stazioni[0].Z) < 1e-12
            && Math.Abs(piano.Carico.Stazioni[0].Cl - 0.3) < 1e-12 && Math.Abs(piano.Carico.Stazioni[1].Cl - 0.2) < 1e-12 && piano.Superficie.RotazioneXGradi == 0.0,
            $"cl {inPiano[0].Carico.Stazioni[0].Cl:0.0}, {inPiano[0].Carico.Stazioni[1].Cl:0.0}");

        /* Ritorno: (0, 0, h) in piano, ruotato di 90 gradi attorno a X, deve puntare nel verso della forza vera (-Y). */
        Vettore3D ritorno = new Vettore3D(0, 0, 1).RuotaAttorno(Vettore3D.AsseX, Math.PI / 2);
        esito.Verifica("il disegno rialzato punta nel verso della forza", Math.Abs(ritorno.Y + 1) < 1e-12, "-Y come la forza");
        esito.Verifica("forze mancanti: niente", (carico with { Stazioni = [new(0.1, 0, 0)] }).InPiano(deriva).Count == 0, "vuoto");

        /* Doppia deriva a Y = +-1: la stessa forza laterale sulle due, che dalla sinistra specchiata cambia segno. */
        DefinizioneAla doppia = deriva with { Simmetrica = true, PosizioneRadice = new Punto3D(5.85, 1.0, 0.05) };
        RisultatoCaricoApertura due = carico with
        {
            Stazioni =
            [
                new(1.0, 0.0, 0.0, 3, 6.2, 0.05 + 0.325, 0.65, 0.60, 0.01, new Vettore3D(0.01, -0.3, 0.0)),
                new(-1.0, 0.0, 0.0, 4, 6.2, 0.05 + 0.325, 0.65, 0.60, 0.01, new Vettore3D(0.01, -0.3, 0.0)),
            ],
        };
        var meta = due.InPiano(doppia);
        esito.Verifica("doppia deriva: due meta, la sinistra specchiata",
            meta is [{ Specchiata: false } destra, { Specchiata: true } sinistra] && !destra.Superficie.Simmetrica
            && Math.Abs(destra.Carico.Stazioni[0].Y - 0.325) < 1e-12 && Math.Abs(sinistra.Carico.Stazioni[0].Y - 0.325) < 1e-12
            && Math.Abs(destra.Carico.Stazioni[0].Cl - 0.3) < 1e-12 && Math.Abs(sinistra.Carico.Stazioni[0].Cl + 0.3) < 1e-12,
            $"cl {meta[0].Carico.Stazioni[0].Cl:0.0} e {meta[^1].Carico.Stazioni[0].Cl:0.0}");

        /* Radice data a sinistra, e forze diverse: la meta non specchiata e quella di sinistra. */
        RisultatoCaricoApertura diverse = due with { Stazioni = [due.Stazioni[0], due.Stazioni[1] with { Forza = new Vettore3D(0.01, -0.5, 0.0) }] };
        var daSinistra = diverse.InPiano(doppia with { PosizioneRadice = new Punto3D(5.85, -1.0, 0.05) });
        esito.Verifica("doppia deriva con la radice a sinistra: ogni carico resta sulla sua deriva",
            daSinistra is [{ Specchiata: false } propria, { Specchiata: true } altra]
            && Math.Abs(propria.Carico.Stazioni[0].Cl - 0.5) < 1e-12 && Math.Abs(altra.Carico.Stazioni[0].Cl + 0.3) < 1e-12,
            $"cl {daSinistra[0].Carico.Stazioni[0].Cl:0.0} e {daSinistra[^1].Carico.Stazioni[0].Cl:0.0}");
    }

    #endregion
}
