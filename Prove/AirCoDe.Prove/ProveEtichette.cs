using AirCoDe.Aeronautica.Diagrammi;

namespace AirCoDe.Prove;

/// <summary>
/// Posizioni delle etichette sullo schermo: da vicino al loro posto, da lontano fuori dal disegno, mai una sopra l'altra.
/// </summary>
internal static class ProveEtichette
{
    #region Etichette di prova

    /// <summary>Quaranta punti sparsi come su un velivolo largo 1 e alto 0.35, sempre gli stessi, alla scala indicata.</summary>
    private static EtichettaSchermo[] Velivolo(double pixelPerApertura) =>
        [.. Enumerable.Range(0, 40).Select(i => new EtichettaSchermo(
            600.0 + pixelPerApertura * (i * 0.61803398875 % 1.0 - 0.5), 400.0 + 0.35 * pixelPerApertura * (i * 0.41421356237 % 1.0 - 0.5), 60.0 + i % 5 * 20.0, 16.0))];

    private static int Sovrapposte(EtichettaSchermo[] etichette, (double X, double Y)[] centri)
    {
        int quante = 0;
        for (int i = 0; i < etichette.Length; i++)
            for (int j = 0; j < i; j++)
                if (Math.Abs(centri[i].X - centri[j].X) < (etichette[i].Larghezza + etichette[j].Larghezza) / 2.0 && Math.Abs(centri[i].Y - centri[j].Y) < (etichette[i].Altezza + etichette[j].Altezza) / 2.0)
                    quante++;
        return quante;
    }

    #endregion

    #region Prove

    internal static void Esegui(Esito esito)
    {
        foreach (double scala in new[] { 6000.0, 1500.0, 700.0, 300.0, 100.0, 20.0, 0.0 })
        {
            EtichettaSchermo[] etichette = Velivolo(scala);
            int sovrapposte = Sovrapposte(etichette, DisposizioneEtichette.Calcola(etichette, 1200.0, 800.0));
            esito.Verifica($"etichette, apertura {scala:0} pixel: nessuna sovrapposta", sovrapposte == 0, $"{sovrapposte} coppie");
        }

        EtichettaSchermo[] vicine = [.. Velivolo(6000.0).Select(etichetta => etichetta with { X = etichetta.X + 4000.0, Y = etichetta.Y + 1500.0 })], lontane = Velivolo(200.0);
        (double X, double Y)[] centriVicini = DisposizioneEtichette.Calcola(vicine, 9000.0, 4000.0), centriLontani = DisposizioneEtichette.Calcola(lontane, 1200.0, 800.0);
        int ferme = centriVicini.Where((centro, i) => centro == (vicine[i].X, vicine[i].Y)).Count();
        esito.Verifica("etichette da vicino: restano al loro posto", ferme >= 38, $"{ferme} su 40");
        int dentro = centriLontani.Count(centro => Math.Abs(centro.X - 600.0) < 90.0 && Math.Abs(centro.Y - 400.0) < 30.0);
        esito.Verifica("etichette da lontano: il velivolo resta scoperto", dentro == 0, $"{dentro} sul velivolo");
        double massima = centriLontani.Max(centro => Math.Max(Math.Abs(centro.X - 600.0) - 100.0, Math.Abs(centro.Y - 400.0) - 35.0));
        esito.Verifica("etichette da lontano: non scappano via", massima < 400.0, $"la piu lontana a {massima:0} pixel dal velivolo");
        EtichettaSchermo[] alBordo = [.. lontane.Select(etichetta => etichetta with { X = etichetta.X + 450.0 })];
        int tagliate = DisposizioneEtichette.Calcola(alBordo, 1200.0, 800.0).Where((centro, i) => centro.X + alBordo[i].Larghezza / 2.0 > 1200.0).Count();
        esito.Verifica("etichette al bordo dello schermo: nessuna tagliata", tagliate == 0, $"{tagliate} tagliate");
        /* Il baricentro in mezzo alla folla, ultimo della lista: la sua etichetta finiva in coda al velivolo. */
        EtichettaSchermo[] conBaricentro = [.. Velivolo(700.0), new(610, 405, 90, 16, true), new(640, 402, 140, 16, true), new(540, 410, 90, 16, true), new(595, 406, 90, 16, true)];
        (double X, double Y)[] centriBaricentro = DisposizioneEtichette.Calcola(conBaricentro, 1200.0, 800.0);
        double lontananza = Enumerable.Range(40, 4).Max(i => Math.Sqrt(Math.Pow(centriBaricentro[i].X - conBaricentro[i].X, 2) + Math.Pow(centriBaricentro[i].Y - conBaricentro[i].Y, 2)));
        esito.Verifica("etichetta del baricentro: resta sul simbolo anche in mezzo alle altre", Math.Abs(centriBaricentro[40].X - 610) < 1e-9 && 405 - centriBaricentro[40].Y is > 8 and < 25 && lontananza < 110 && Sovrapposte(conBaricentro, centriBaricentro) == 0,
            $"baricentro ({centriBaricentro[40].X:0}, {centriBaricentro[40].Y:0}), la piu lontana del gruppo a {lontananza:0} pixel");
        esito.Verifica("etichette: stessa vista, stesse posizioni", centriLontani.SequenceEqual(DisposizioneEtichette.Calcola(lontane, 1200.0, 800.0)), "due calcoli uguali");
        esito.Verifica("etichette: nessuna o una sola", DisposizioneEtichette.Calcola([], 100.0, 100.0).Length == 0 && DisposizioneEtichette.Calcola([new(5, 6, 10, 10)], 100.0, 100.0)[0] == (5.0, 6.0), "restano ferme");
    }

    #endregion
}
