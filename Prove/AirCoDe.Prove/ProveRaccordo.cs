using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della punta raccordata: estremita ferma, partenza tangente, pezzi riuniti in un tratto solo.
/// </summary>
internal static class ProveRaccordo
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Punta raccordata");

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

        #region Tratti del progettista

        IReadOnlyList<(int Primo, int Numero)> gruppi = RaccordoEstremita.Gruppi(curva.Tratti);
        esito.Verifica("i pezzi contano come un tratto solo", gruppi.Count == 2 && gruppi[1] == (1, Pezzi), string.Join(" ", gruppi));
        esito.Verifica("profili: dentro la punta quello di prima, in fondo il suo", curva.Tratti.Skip(1).Take(Pezzi - 1).All(tratto => tratto.ProfiloEstremita == "a.dat") && curva.Tratti[^1].ProfiloEstremita == "b.dat", "a ... b");

        IReadOnlyList<double> posizioni = RaccordoEstremita.PerSezione(curva.Tratti, [0.3, 0.3, 0.4]);
        esito.Verifica("posizioni per sezione: lineari nella punta", posizioni.Count == curva.NumeroSezioni && Math.Abs(posizioni[^1] - 0.4) < 1e-12 && posizioni[1] == 0.3
            && posizioni.Zip(posizioni.Skip(1)).All(coppia => coppia.Second >= coppia.First - 1e-12), string.Join(" ", posizioni.Select(valore => valore.ToString("0.000"))));

        #endregion
    }

    #region Misure

    private static double Distanza(Punto3D a, Punto3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    /// <summary>Angolo [gradi] fra i due segmenti consecutivi a-b e b-c.</summary>
    private static double Angolo(Punto3D a, Punto3D b, Punto3D c)
    {
        double prodotto = (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y) + (b.Z - a.Z) * (c.Z - b.Z);
        return Math.Acos(Math.Clamp(prodotto / (Distanza(a, b) * Distanza(b, c)), -1.0, 1.0)) * 180.0 / Math.PI;
    }

    #endregion
}
