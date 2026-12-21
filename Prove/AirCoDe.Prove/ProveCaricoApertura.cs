using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Prove del carico in apertura: separazione per superficie, fusione delle strisce ai bordi delle
/// superfici mobili, forze dalle strisce. Numeri presi dal calcolo VSPAERO del 21 dic 2026 sull'ala
/// MDM-01 dell'utente (24 strisce, alettone 60-95%, alfa 4.1, q 737.5 Pa).
/// </summary>
internal static class ProveCaricoApertura
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Carico in apertura: bordi delle superfici mobili e forze");

        /* Strisce vere attorno al bordo interno dell'alettone (Y 4.218): due normali e la coppia a cavallo. */
        StazioneCarico[] stazioni =
        [
            new(3.962, 0.499, 0.0, 1, 0, 0, 0.293, 0.3084, 0.0),
            new(4.163, 0.115, 0.0, 1, 0, 0, 0.109, 0.0231, 0.0),
            new(4.310, 0.782, 0.0, 1, 0, 0, 0.186, 0.1844, 0.0),
            new(4.549, 0.500, 0.0, 1, 0, 0, 0.293, 0.2793, 0.0),
            new(7.800, 0.300, 0.0, 2, 0, 0, 0.200, 0.1000, 0.0),
        ];
        RisultatoCaricoApertura risultato = new(0.493, stazioni, 0.8815);

        RisultatoCaricoApertura ala = risultato.DelFoglio(1);
        esito.Verifica("DelFoglio tiene solo l'ala", ala.Stazioni.Count == 4 && ala.Stazioni.All(s => s.Foglio == 1), $"{ala.Stazioni.Count} stazioni");

        RisultatoCaricoApertura fusa = ala.ConBordiUniti([4.218, -4.218]);
        StazioneCarico unita = fusa.Stazioni[1];
        double clc = unita.Cl * unita.Area / unita.Larghezza;
        esito.Verifica("la coppia a cavallo del bordo diventa una striscia", fusa.Stazioni.Count == 3, $"{fusa.Stazioni.Count} stazioni");
        esito.Verifica("cl*c della striscia fusa sulla curva (0.498)", Math.Abs(clc - 0.498) < 0.005, $"cl*c = {clc:F4}");
        esito.Verifica("portanza conservata nella fusione",
            Math.Abs(fusa.Forze(737.5)!.Value.Portanza - ala.Forze(737.5)!.Value.Portanza) < 1e-9,
            $"{fusa.Forze(737.5)!.Value.Portanza:F3} N");
        esito.Verifica("nessuna fusione lontano dai bordi", ala.ConBordiUniti([2.0]).Stazioni.Count == 4, "bordo a 2 m");

        double l = risultato.Forze(737.5)!.Value.Portanza;
        double atteso = 737.5 * (0.499 * 0.3084 + 0.115 * 0.0231 + 0.782 * 0.1844 + 0.500 * 0.2793 + 0.300 * 0.1);
        esito.Verifica("L = q * somma(cl dA)", Math.Abs(l - atteso) < 1e-9, $"{l:F3} N");

        RisultatoCaricoApertura vecchio = new(0.479, [new StazioneCarico(1.0, 0.5, 0.01)], null);
        esito.Verifica("uscita vecchia senza fogli: DelFoglio non toglie nulla", vecchio.DelFoglio(1).Stazioni.Count == 1, "1 stazione");
        esito.Verifica("uscita vecchia senza aree: niente forze", vecchio.Forze(737.5) is null, "null");

        RisultatoCaricoApertura? letto = LettoreUscitaVspAero.Leggi("AIRCODE;CL;0.493\nAIRCODE;LOAD;4.163;0.115;0.001;1;3.6;-0.01;0.109;0.0231;0.012\nAIRCODE;LOAD;1.0;0.45;0.002\n");
        esito.Verifica("il lettore accetta la riga estesa e la vecchia",
            letto is not null && letto.Stazioni.Count == 2 && letto.Stazioni.Any(s => s.Foglio == 1 && Math.Abs(s.Area - 0.0231) < 1e-12),
            $"{letto?.Stazioni.Count} stazioni");
    }
}
