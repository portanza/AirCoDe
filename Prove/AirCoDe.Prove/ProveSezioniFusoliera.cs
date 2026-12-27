using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Prove;

/// <summary>Prove della fusoliera disegnata per sezioni: la curva passa per i punti, le modifiche restano valide, il file si rilegge.</summary>
internal static class ProveSezioniFusoliera
{
    internal static void Esegui(Esito esito)
    {
        Esito.Titolo("Fusoliera disegnata per sezioni");
        FusolieraDisegnata fusoliera = FusolieraDisegnata.Predefinita;
        SezioneDisegnata sezione = fusoliera.Sezioni[4];

        #region Curva per i cinque punti

        /* Con 12 punti per tratto i nodi sono ogni 12: li la curva deve valere quanto i punti dati, e dall'altro lato lo specchio. */
        IReadOnlyList<Punto2D> contorno = sezione.Contorno(12).Punti;
        double scarto = Enumerable.Range(0, SezioneDisegnata.NumeroPunti).Max(i => contorno[12 * i].DistanzaDa(sezione.Punti[i]));
        double simmetria = Enumerable.Range(0, contorno.Count).Max(i => contorno[i].DistanzaDa(new Punto2D(-contorno[^(i + 1)].X, contorno[^(i + 1)].Y)));
        esito.Verifica("la curva passa per i cinque punti", scarto < 1e-12, $"scarto {scarto:0.0e+0} m");
        esito.Verifica("sezione simmetrica e chiusa", simmetria < 1e-12 && contorno[0] == contorno[^1], $"scarto {simmetria:0.0e+0} m");

        /* Cerchio di raggio 1 con i punti a 45 gradi: la spline cubica se ne scosta di poco, e l'area lo misura. */
        double r = Math.Sqrt(0.5);
        double area = new SezioneDisegnata(0.0, 1.0, new(r, r), new(1.0, 0.0), new(r, -r), -1.0).Contorno(24).Area;
        esito.Verifica("punti su un cerchio: area del cerchio", Math.Abs(area / Math.PI - 1.0) < 0.01, $"{area:0.0000} m2 contro {Math.PI:0.0000}");

        #endregion

        #region Modifiche

        SezioneDisegnata bassa = sezione.Con(PuntoSezione.Cima, new Punto2D(0.3, 0.35)), larga = sezione.Con(PuntoSezione.Fianco, new Punto2D(0.662, sezione[PuntoSezione.Fianco].Y));
        esito.Verifica("la cima stira solo la parte alta", bassa[PuntoSezione.Cima] == new Punto2D(0.0, 0.35) && bassa[PuntoSezione.Spalla].Y < sezione[PuntoSezione.Spalla].Y
            && bassa[PuntoSezione.Fianco] == sezione[PuntoSezione.Fianco] && bassa[PuntoSezione.Ventre] == sezione[PuntoSezione.Ventre], $"spalla da {sezione[PuntoSezione.Spalla].Y:0.000} a {bassa[PuntoSezione.Spalla].Y:0.000} m");
        esito.Verifica("il fianco allarga in proporzione", Math.Abs(larga[PuntoSezione.Spalla].X / sezione[PuntoSezione.Spalla].X - 2.0) < 1e-12 && Math.Abs(larga[PuntoSezione.Spalla].Y - sezione[PuntoSezione.Spalla].Y) < 1e-12, $"spalla da {sezione[PuntoSezione.Spalla].X:0.000} a {larga[PuntoSezione.Spalla].X:0.000} m");

        bool sempreValida = Enum.GetValues<PuntoSezione>().All(punto => new[] { -9.0, 0.0, 9.0 }.All(x => new[] { -9.0, 0.0, 9.0 }.All(z => sezione.Con(punto, new Punto2D(x, z)).Valida)));
        esito.Verifica("nessun trascinamento rovescia la sezione", sempreValida, "cinque punti, portati in nove posizioni lontane");
        double avanti = fusoliera.Sposta(4, -50.0).Sezioni[4].Stazione, dietro = fusoliera.Sposta(4, 50.0).Sezioni[4].Stazione;
        esito.Verifica("una sezione non scavalca le vicine", Math.Abs(avanti - 1.348) < 1e-12 && Math.Abs(dietro - 2.879) < 1e-12, $"da {avanti:0.000} a {dietro:0.000} m");

        (FusolieraDisegnata piu, int nuova) = fusoliera.Aggiungi(4);
        (FusolieraDisegnata inCoda, int ultima) = fusoliera.Aggiungi(9);
        esito.Verifica("sezione aggiunta a meta strada", piu.Valida && piu.Sezioni.Count == 11 && nuova == 5 && Math.Abs(piu.Sezioni[5].Stazione - 2.5065) < 1e-12 && inCoda.Valida && ultima == 9, $"a y = {piu.Sezioni[5].Stazione:0.0000} m");
        FusolieraDisegnata poche = fusoliera;
        for (int i = 0; i < 20; i++) poche = poche.Togli(0);
        esito.Verifica("tolte: ne restano almeno tre", poche.Valida && poche.Sezioni.Count == 3, $"{poche.Sezioni.Count}");

        double[] uguali = [.. fusoliera.ConPassi([0.5]).Sezioni.Select(s => s.Stazione)], diversi = [.. fusoliera.ConPassi([0.2, 0.4]).Sezioni.Select(s => s.Stazione)];
        esito.Verifica("passo uguale e passi diversi", Math.Abs(uguali[^1] - 4.69) < 1e-9 && Math.Abs(diversi[1] - 0.39) < 1e-9 && Math.Abs(diversi[^1] - 3.59) < 1e-9 && fusoliera.ConPassi([]) == fusoliera, $"coda a {uguali[^1]:0.00} e {diversi[^1]:0.00} m");

        #endregion

        #region Linea fra le sezioni e testo salvato

        IReadOnlyList<Punto2D> linea = fusoliera.Linea(s => s[PuntoSezione.Cima].Y, 10);
        double lontano = Enumerable.Range(0, fusoliera.Sezioni.Count).Max(i => Math.Abs(linea[10 * i].Y - fusoliera.Sezioni[i][PuntoSezione.Cima].Y));
        esito.Verifica("la linea laterale passa per le sezioni", lontano < 1e-12 && linea.Zip(linea.Skip(1), (a, b) => b.X > a.X).All(cresce => cresce), $"scarto {lontano:0.0e+0} m");
        esito.Verifica("il disegno salvato si rilegge uguale", fusoliera.Valida && FusolieraDisegnata.DaTesto(fusoliera.Testo())?.Testo() == fusoliera.Testo(), $"{fusoliera.Testo().Length} caratteri");
        esito.Verifica("un testo rovinato non passa", new[] { null, "", "ciao", fusoliera.Testo()[..200], fusoliera.Testo().Replace("2.114", "9.9") }.All(testo => FusolieraDisegnata.DaTesto(testo) is null), "nullo, vuoto, parole, tronco, fuori ordine");

        #endregion
    }
}
