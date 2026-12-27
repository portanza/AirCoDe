using System.Diagnostics;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Prove;

/// <summary>Casi di carico: vertici dell'inviluppo, assetto in equilibrio dalla polare, sollecitazioni dell'ala.</summary>
internal static partial class ProveCasi
{
    private const double G = 9.80665, Rho = 1.225;

    private static bool Vicino(double valore, double atteso, double tolleranza) => Math.Abs(valore - atteso) <= tolleranza * Math.Max(1.0, Math.Abs(atteso));

    internal static void Esegui(Esito esito)
    {
        #region Vertici dell'inviluppo

        Esito.Titolo("Casi di carico: vertici dell'inviluppo (CS 22.333)");
        ModelloAppuntiR19 modello = new();
        PlanataEquilibrata planata = Planata(modello);
        PolareParabolica parabola = planata.Polare!.Polare(planata.Limiti.CLmax, planata.CaricoAlare, planata.Densita);
        DatiPrestazioni dati = new(parabola, planata.SuperficieRiferimento, 0.5, 30, 7.0, -5.0, null, null, planata);
        CasiDiCarico casi = CasiDiCarico.Da(dati)!;
        double stallo = Math.Sqrt(2.0 * parabola.CaricoAlare / (parabola.Densita * parabola.CLmax)), progetto = dati.VelocitaDaNonSuperare / 0.9;
        esito.Verifica("richiamata a VA: VS1 radice di n, a VD: VNE / 0.9", Vicino(casi.Casi[0].Velocita, Math.Min(stallo * Math.Sqrt(7), progetto), 1e-9) && Vicino(casi.Casi[1].Velocita, progetto, 1e-9) && casi.Casi[1].FattoreCarico == 7, $"{casi.Casi[0].Velocita:0.0} e {casi.Casi[1].Velocita:0.0} m/s");
        esito.Verifica("affondata a VG: CL di stallo negativo -0.8 se non e dato", Vicino(casi.Casi[2].Velocita, Math.Min(progetto, Math.Sqrt(2.0 * parabola.CaricoAlare * 5 / (parabola.Densita * 0.8))), 1e-9), $"{casi.Casi[2].Velocita:0.0} m/s");
        esito.Verifica("quattro manovre e quattro raffiche, con i valori del V-n", casi.Casi.Count == 8 && casi.Casi.Skip(4).Zip(dati.Raffiche!.Vertici).All(coppia => coppia.First.Velocita == coppia.Second.Velocita && coppia.First.FattoreCarico == coppia.Second.FattoreCarico), casi.ToString());
        esito.Verifica("VA e VD: le stesse per casi, raffiche e diagrammi", casi.Casi[0].Velocita == dati.VelocitaManovra && casi.Casi[1].Velocita == dati.VelocitaProgetto
            && casi.Casi.Skip(4).Select(caso => caso.Velocita).Distinct().Order().SequenceEqual(new[] { dati.VelocitaManovra, dati.VelocitaProgetto }.Distinct()), $"{dati.VelocitaManovra:0.0} e {dati.VelocitaProgetto:0.0} m/s");
        esito.Verifica("nomi delle raffiche: quelle forti a VB, le altre a VD", string.Join("; ", casi.Casi.Skip(4).Select(caso => caso.Inglese)) == "gust up at VB; gust up at VD; gust down at VD; gust down at VB", "ok");
        esito.Verifica("acrobatico con limite negativo da utility: lo dice", CasiDiCarico.Da(dati with { FattoreCaricoNegativo = -2.65 })!.NegativoScarso && !casi.NegativoScarso
            && !CasiDiCarico.Da(dati with { FattoreCaricoPositivo = 5.3, FattoreCaricoNegativo = -2.65 })!.NegativoScarso, "ok");
        esito.Verifica("VD prima dello stallo a n+: il fattore di carico e quello dello stallo", CasiDiCarico.Da(dati with { VNE = 0.9 * stallo * 2 })!.Casi is var lenti && Vicino(lenti[0].FattoreCarico, 4, 1e-4) && Vicino(lenti[1].FattoreCarico, 4, 1e-4), $"n {lenti[0].FattoreCarico:0.000000000}");
        /* VNE del manuale, quindi indicata: a 2000 m la pressione dinamica a VD resta quella del livello del mare. */
        DatiPrestazioni inQuota = dati with { VNE = 78.3, Polare = planata.Polare!.Polare(planata.Limiti.CLmax, planata.CaricoAlare, 1.0066) };
        double qProgetto = 0.5 * 1.0066 * Math.Pow(CasiDiCarico.Da(inQuota)!.Casi[1].Velocita, 2);
        esito.Verifica("VNE del manuale in quota: a VD la pressione dinamica del livello del mare", Vicino(qProgetto, 0.5 * Rho * Math.Pow(78.3 / 0.9, 2), 1e-9), $"{qProgetto:0} Pa");
        esito.Verifica("senza planata non ci sono casi", CasiDiCarico.Da(dati with { Planata = null }) is null, "null");

        #endregion

#if PRO
        EquilibrioDallaPolare(esito, dati);
#endif
    }

    private static PlanataEquilibrata Planata(ModelloAppuntiR19 modello)
    {
        double rho = ModelloAppuntiR19.IsaAppunti(0).Rho;
        SolutorePlanata solutore = new(modello, LimitiPlanata.Appunti, ModelloAppuntiR19.GravitaAppunti);
        return PlanataEquilibrata.Calcola(solutore, 530, [.. Enumerable.Range(0, 16).Select(i => (75.0 + 5.0 * i) / 3.6)], rho, modello.Cg);
    }
}
