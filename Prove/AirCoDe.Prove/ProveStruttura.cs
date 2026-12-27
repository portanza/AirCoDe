using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della struttura senza geometria Rhino: ripartizione di centine e ordinate, sezioni dei longheroni,
/// libreria dei materiali; e del carico della deriva riportato in piano.
/// </summary>
internal static partial class ProveStruttura
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Struttura: centine, ordinate, longheroni, materiali");
#if PRO
        Ripartizione(esito);
        SezioniLongherone(esito);
        BordoCassone(esito);
#endif
        Materiali(esito);
        CaricoDeriva(esito);
    }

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
