using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della punta raccordata: estremita ferma, partenza tangente, pezzi riuniti in un tratto solo.
/// </summary>
internal static class ProveRaccordo
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Punta raccordata e raccordo di Karman");
        ProvaStazioneKarman(esito);

        TrattoAla principale = new(6.75, 0.58, -2.0, 0.25, 3.0, -1.0, "a.dat"), punta = new(0.28, 0.18, 37.33, 0.25, 20.0, -2.0, "b.dat");
        DefinizioneAla dritta = new("Wing", 1.72, 0.0, "a.dat", 0.25, [principale, punta], new Punto3D(2.54, 0, 0), 1.0, true);
        const int Pezzi = 8;
        DefinizioneAla curva = dritta with { Tratti = RaccordoEstremita.Applica(dritta.Tratti, dritta.CordaRadice, dritta.TwistRadiceGradi, Pezzi) };

        #region Estremita e tangenza

        IReadOnlyList<SezioneAla> prima = CalcolatoreSezioniAla.Calcola(dritta), dopo = CalcolatoreSezioniAla.Calcola(curva);
        esito.Verifica("un tratto principale piu 8 pezzi, definizione valida", curva.Tratti.Count == 1 + Pezzi && curva.Valida().Count == 0, $"{curva.Tratti.Count} tratti");

        double scarto = Math.Max(Distanza(prima[^1].BordoEntrata, dopo[^1].BordoEntrata), Distanza(prima[^1].BordoUscita, dopo[^1].BordoUscita));
        esito.Verifica("la sezione d'estremita non si sposta", scarto < 1e-12, $"{scarto:E1} m");

        /* La curva limite e liscia: raddoppiando i pezzi l'angolo piu grande fra due pezzi si dimezza, giunto compreso. */
        double SpigoloDritto(Func<SezioneAla, Punto3D> bordo) => Angolo(bordo(prima[0]), bordo(prima[1]), bordo(prima[2]));
        double SpigoloCurvo(Func<SezioneAla, Punto3D> bordo, int pezzi)
        {
            IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(dritta with { Tratti = RaccordoEstremita.Applica(dritta.Tratti, dritta.CordaRadice, dritta.TwistRadiceGradi, pezzi) });
            return Enumerable.Range(1, pezzi).Max(i => Angolo(bordo(sezioni[i - 1]), bordo(sezioni[i]), bordo(sezioni[i + 1])));
        }
        foreach ((string nome, Func<SezioneAla, Punto3D> bordo) in new (string, Func<SezioneAla, Punto3D>)[] { ("bordo d'entrata", sezione => sezione.BordoEntrata), ("bordo d'uscita", sezione => sezione.BordoUscita) })
        {
            double spigolo = SpigoloDritto(bordo), con10 = SpigoloCurvo(bordo, 10), con20 = SpigoloCurvo(bordo, 20);
            esito.Verifica($"{nome}: niente spigolo, con il doppio dei pezzi l'angolo si dimezza", con10 < 0.35 * spigolo && con20 / con10 is > 0.4 and < 0.6, $"dritto {spigolo:0.0}, 10 pezzi {con10:0.0}, 20 pezzi {con20:0.0} gradi");
        }

        /* Punta gia allineata al tratto prima: il raccordo la lascia com'e. */
        TrattoAla allineata = new(6.75 * 0.1, 0.58 - 0.114, -2.0, 0.25, 3.0, -1.1, "a.dat");
        IReadOnlyList<TrattoAla> stessa = RaccordoEstremita.Applica([principale, allineata], 1.72, 0.0, 4);
        esito.Verifica("punta allineata: pezzi tutti uguali e dritti",
            stessa.Skip(1).All(pezzo => Math.Abs(pezzo.Apertura - 0.675 / 4) < 1e-12 && Math.Abs(pezzo.DiedroGradi - 3.0) < 1e-9 && Math.Abs(pezzo.FrecciaGradi - stessa[1].FrecciaGradi) < 1e-9),
            $"{stessa[1].Apertura:0.0000} m");

        /* Winglet a 70 gradi: con la tangente intera l'ultimo pezzo tornerebbe indietro, oltre la verticale. */
        DefinizioneAla rialzata = dritta with { Tratti = [principale, punta with { DiedroGradi = 70.0 }] };
        foreach (int pezzi in new[] { 6, 20 })
        {
            DefinizioneAla winglet = rialzata with { Tratti = RaccordoEstremita.Applica(rialzata.Tratti, 1.72, 0.0, pezzi) };
            double fuoriPosto = Distanza(CalcolatoreSezioniAla.Calcola(rialzata)[^1].BordoEntrata, CalcolatoreSezioniAla.Calcola(winglet)[^1].BordoEntrata);
            esito.Verifica($"winglet a 70 gradi, {pezzi} pezzi: si costruisce e non torna indietro", winglet.Valida().Count == 0 && fuoriPosto < 1e-12
                && winglet.Tratti.Skip(1).Zip(winglet.Tratti.Skip(2)).All(coppia => coppia.Second.DiedroGradi > coppia.First.DiedroGradi), $"ultimo pezzo {winglet.Tratti[^1].DiedroGradi:0.0} gradi");
        }

        esito.Verifica("un tratto solo, o meno di 2 pezzi: nessun cambiamento",
            RaccordoEstremita.Applica([principale], 1.72, 0.0, 8).Count == 1 && ReferenceEquals(RaccordoEstremita.Applica(dritta.Tratti, 1.72, 0.0, 1), dritta.Tratti), "uguali");

        #endregion

        #region Morbidezza separata dei due bordi

        /* Scarto massimo del bordo dalla retta fra giunto ed estremita, in pianta. */
        double Freccia(DefinizioneAla ala, Func<SezioneAla, Punto3D> bordo)
        {
            Punto3D[] punti = [.. CalcolatoreSezioniAla.Calcola(ala).Skip(1).Select(bordo)];
            return punti.Max(punto => Math.Abs(punto.X - (punti[0].X + (punto.Y - punti[0].Y) / (punti[^1].Y - punti[0].Y) * (punti[^1].X - punti[0].X))));
        }
        /* Senza svergolamento: quello, curvando, sposta di qualche millimetro anche un bordo dritto. */
        TrattoAla senzaTwist = principale with { TwistEstremitaGradi = 0.0 }, piana = punta with { DiedroGradi = 3.0, TwistEstremitaGradi = 0.0 };
        DefinizioneAla Con(double entrata, double uscita) => dritta with { IncidenzaGradi = 0.0, Tratti = RaccordoEstremita.Applica([senzaTwist, piana], dritta.CordaRadice, 0.0, Pezzi, entrata, uscita) };
        static Punto3D Entrata(SezioneAla sezione) => sezione.BordoEntrata;
        static Punto3D Uscita(SezioneAla sezione) => sezione.BordoUscita;
        double curvaEntrata = Freccia(Con(1.0, 1.0), Entrata), curvaUscita = Freccia(Con(1.0, 1.0), Uscita);
        esito.Verifica("solo bordo d'entrata morbido: quello d'uscita e una retta", Math.Abs(Freccia(Con(1.0, 0.0), Entrata) - curvaEntrata) < 1e-9 && Freccia(Con(1.0, 0.0), Uscita) < 1e-9 && curvaUscita > 1e-3, $"entrata {curvaEntrata * 1000.0:0.0} mm, uscita {curvaUscita * 1000.0:0.0} -> 0 mm");
        esito.Verifica("solo bordo d'uscita morbido: quello d'entrata e una retta", Math.Abs(Freccia(Con(0.0, 1.0), Uscita) - curvaUscita) < 1e-9 && Freccia(Con(0.0, 1.0), Entrata) < 1e-9, "retta");
        esito.Verifica("morbidezza 0.5: meta della curva", Math.Abs(Freccia(Con(0.5, 1.0), Entrata) - 0.5 * curvaEntrata) < 1e-9, $"{Freccia(Con(0.5, 1.0), Entrata) * 1000.0:0.0} mm");
        TrattoAla[] stretta = [new(5.0, 0.3, 0.0, 0.0, 0.0, 0.0, "a.dat"), new(1.0, 0.1, 43.53, 0.0, 0.0, 0.0, "a.dat")];
        esito.Verifica("bordi che si incrociano fra due sezioni: trovati anche se le sezioni sono buone",
            RaccordoEstremita.Applica(stretta, 0.5, 0.0, 4, 0.0, 1.0).All(tratto => tratto.CordaEstremita > 0.0)
            && RaccordoEstremita.BordiIncrociati(stretta, 0.5, 0.0, 0.0, 1.0) && !RaccordoEstremita.BordiIncrociati(stretta, 0.5, 0.0, 1.0, 1.0), "0 e 1 incrociati, 1 e 1 no");
        esito.Verifica("morbidezze 0 e 0: tratti del progettista", RaccordoEstremita.Applica(dritta.Tratti, 1.72, 0.0, Pezzi, 0.0, 0.0).Count == 2 && Con(0.3, 0.0).Valida().Count == 0, "uguali");

        #endregion

        #region Tratti del progettista

        IReadOnlyList<(int Primo, int Numero)> gruppi = RaccordoEstremita.Gruppi(curva.Tratti);
        esito.Verifica("i pezzi contano come un tratto solo", gruppi.Count == 2 && gruppi[1] == (1, Pezzi), string.Join(" ", gruppi));
        esito.Verifica("profili: dentro la punta quello di prima, in fondo il suo", curva.Tratti.Skip(1).Take(Pezzi - 1).All(tratto => tratto.ProfiloEstremita == "a.dat") && curva.Tratti[^1].ProfiloEstremita == "b.dat", "a ... b");

        #endregion

        #region Longherone diritto dentro la punta

        /* Senza diedro ne svergolamento la pianta e quella vera: l'asse deve stare su una retta sola, dalla radice o dal giunto. */
        DefinizioneAla inPiano = dritta with { IncidenzaGradi = 0.0, Tratti = RaccordoEstremita.Applica([senzaTwist with { DiedroGradi = 0.0 }, piana with { DiedroGradi = 0.0 }], dritta.CordaRadice, 0.0, Pezzi) };
        IReadOnlyList<SezioneAla> pianta = CalcolatoreSezioniAla.Calcola(inPiano);
        double FuoriRetta(IReadOnlyList<double> posizioni, int da, int a)
        {
            Punto3D[] asse = [.. pianta.Select((sezione, i) => new Punto3D(sezione.BordoEntrata.X + posizioni[i] * sezione.Corda, sezione.BordoEntrata.Y, 0.0))];
            return asse.Skip(da).Max(punto => Math.Abs(punto.X - (asse[da].X + (punto.Y - asse[da].Y) / (asse[a].Y - asse[da].Y) * (asse[a].X - asse[da].X))));
        }
        (IReadOnlyList<double> costante, int? inizio) = RaccordoEstremita.LongheroneDiritto(inPiano.Tratti, inPiano.CordaRadice, [0.3]);
        double curvo = FuoriRetta([.. Enumerable.Repeat(0.3, pianta.Count)], 0, 1), diritto = FuoriRetta(costante, 0, 1);
        esito.Verifica("posizione sola: il longherone prosegue diritto nella punta", inizio == 1 && costante.Count == inPiano.NumeroSezioni && costante[0] == 0.3 && costante[1] == 0.3 && diritto < 1e-9 && curvo > 0.01, $"fuori dalla retta {diritto:E1} m, prima {curvo * 1000.0:0} mm");
        (IReadOnlyList<double> perSezione, _) = RaccordoEstremita.LongheroneDiritto(inPiano.Tratti, inPiano.CordaRadice, [0.3, 0.3, 0.4]);
        esito.Verifica("una posizione per sezione: retta dal giunto fino a quella data all'estremita", perSezione[1] == 0.3 && Math.Abs(perSezione[^1] - 0.4) < 1e-9 && FuoriRetta(perSezione, 1, pianta.Count - 1) < 1e-9, string.Join(" ", perSezione.Select(valore => valore.ToString("0.000"))));
        esito.Verifica("senza punta raccordata le posizioni restano quelle date", RaccordoEstremita.LongheroneDiritto(dritta.Tratti, dritta.CordaRadice, [0.3]) is { InizioPunta: null, Posizioni: [0.3] }, "0.3");

        #endregion

        #region Ingombro per le quote

        DefinizioneAla rialzataDeriva = dritta with { Simmetrica = false, RotazioneXGradi = 90.0, PosizioneRadice = new Punto3D(6.0, 0.0, 0.1) };
        Ingombro sagoma = Ingombro.Di([dritta, rialzataDeriva], null);
        esito.Verifica("ingombro: la deriva da l'altezza e la coda", sagoma.ZMassimo > 6.8 && sagoma.XMassimo >= 7.7 && sagoma.XMinimo > 2.0 && sagoma.XMinimo <= 2.54, $"X {sagoma.XMinimo:0.00}..{sagoma.XMassimo:0.00}, Z {sagoma.ZMinimo:0.00}..{sagoma.ZMassimo:0.00} m");

        #endregion
    }

    #region Misure

    /// <summary>Il raccordo di Karman lascia l'ala sulla prima centina: un solo posto dice dove comincia la semiala vera.</summary>
    private static void ProvaStazioneKarman(Esito esito)
    {
        StazioneRaccordo sullaCentina = StazioneRaccordo.Scegli(0.318, 0.030, 0.348), senza = StazioneRaccordo.Scegli(0.318, 0.030, null),
            dentro = StazioneRaccordo.Scegli(0.318, 0.030, 0.320);
        esito.Verifica("raccordo di Karman: finisce sulla prima centina, anche con un raggio diverso",
            sullaCentina is { Stazione: 0.348, TroppoVicina: false } && StazioneRaccordo.Scegli(0.318, 0.060, 0.348).Stazione == 0.348, $"{sullaCentina.Stazione:0.000} m");
        esito.Verifica("senza prima centina: giunzione piu raggio", Math.Abs(senza.Stazione - 0.348) < 1e-12 && !senza.TroppoVicina, $"{senza.Stazione:0.000} m");
        esito.Verifica("prima centina troppo vicina al corpo: giunzione piu raggio, segnalata, con la minima",
            dentro.TroppoVicina && Math.Abs(dentro.Stazione - 0.348) < 1e-12 && Math.Abs(dentro.Minima - 0.3255) < 1e-12, $"minima {dentro.Minima:0.0000} m");
    }

    private static double Distanza(Punto3D a, Punto3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    /// <summary>Angolo [gradi] fra i due segmenti consecutivi a-b e b-c.</summary>
    private static double Angolo(Punto3D a, Punto3D b, Punto3D c)
    {
        double prodotto = (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y) + (b.Z - a.Z) * (c.Z - b.Z);
        return Math.Acos(Math.Clamp(prodotto / (Distanza(a, b) * Distanza(b, c)), -1.0, 1.0)) * 180.0 / Math.PI;
    }

    #endregion
}
