using System.Diagnostics;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>Prove dell'assetto in equilibrio (<see cref="SolutoreAssetto"/>), con un velivolo di coefficienti scritti qui e con VSPAERO vero.</summary>
internal static class ProveAssetto
{
    #region Velivolo di prova con coefficienti noti

    /// <summary>
    /// Coefficienti di un velivolo simmetrico con portanza lineare e resistenza quadratica, e le loro derivate esatte.
    /// </summary>
    /// <remarks>La resistenza quadratica obbliga il solutore a ricalcolare: con le sole derivate del primo punto sbaglierebbe.</remarks>
    private static DerivateStabilitaVspAero Finto(AssettoVolo a)
    {
        const double g = Math.PI / 180.0;
        double alfa = a.IncidenzaGradi * g, beta = a.DerapataGradi * g, da = a.AlettoneGradi * g, de = a.EquilibratoreGradi * g, dr = a.TimoneGradi * g;
        double cl = 0.1 + 5.3 * alfa + 0.4 * de, cd = 0.012 + 0.02 * cl * cl, dcd = 0.04 * cl;
        double c = Math.Cos(alfa), s = Math.Sin(alfa);
        Dictionary<string, double> v = [];
        void Riga(string nome, double totale, double rAlfa, double rBeta, double p, double q, double r, double rAil, double rEle, double rRud)
        {
            (v[nome + "_Total"], v[nome + "_Alpha"], v[nome + "_Beta"], v[nome + "_p"], v[nome + "_q"], v[nome + "_r"]) = (totale, rAlfa, rBeta, p, q, r);
            (v[nome + "_Aileron"], v[nome + "_Elevator"], v[nome + "_Rudder"]) = (rAil, rEle, rRud);
        }
        Riga("CFx", cd * c - cl * s, dcd * 5.3 * c - cd * s - 5.3 * s - cl * c, 0, 0, -1, 0, 0, dcd * 0.4 * c - 0.4 * s, 0);
        Riga("CFy", -0.3 * beta + 0.1 * dr, 0, -0.3, -0.04, 0, 0.09, 0, 0, 0.1);
        Riga("CFz", cl * c + cd * s, 5.3 * c - cl * s + dcd * 5.3 * s + cd * c, 0, 0, 10, 0, 0, 0.4 * c + dcd * 0.4 * s, 0);
        Riga("CMx", 0.05 * beta + 0.25 * da + 0.006 * dr, 0, 0.05, 0.56, 0, -0.07, 0.25, 0, 0.006);
        Riga("CMy", 0.05 - 0.86 * alfa - 1.1 * de, -0.86, 0, 0, -12, 0, 0, -1.1, 0);
        Riga("CMz", -0.03 * beta - 0.004 * da + 0.04 * dr, 0, -0.03, 0.076, 0, 0.025, -0.004, 0, 0.04);
        return new DerivateStabilitaVspAero(v);
    }

    private static readonly VelivoloDaEquilibrare Velivolo = new(new RiferimentiVspAero(15.74, 14.06, 1.1193, new Punto3D(2.836, 0, 0)),
        new CorrenteAsintotica(36.3, 1.225), 530, "Aileron", "Elevator", "Rudder");

    #endregion

    #region Prove con i coefficienti noti

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Assetto in equilibrio (Flight Attitudes)");
        AssettoTrovato? Cerca(double rollio, double derapata, double velocita = 36.3) => SolutoreAssetto.Cerca(new AssettoVolo(velocita, 0, derapata, rollio), Velivolo, Finto).Trovato;

        AssettoTrovato? diritto = Cerca(0, 0);
        esito.Verifica("planata diritta: comandi laterali a zero", diritto is { } d && Math.Abs(d.Assetto.AlettoneGradi) + Math.Abs(d.Assetto.TimoneGradi) < 1e-6, $"{diritto?.Assetto}");
        double cl = 0.1 + (5.3 * diritto!.Assetto.IncidenzaGradi + 0.4 * diritto.Assetto.EquilibratoreGradi) * Math.PI / 180, cd = 0.012 + 0.02 * cl * cl;
        esito.Verifica("planata diritta: tan(rampa) = -CD / CL", Math.Abs(Math.Tan(diritto.Bilancio.RampaGradi * Math.PI / 180) + cd / cl) < 2e-4, $"{diritto.Bilancio.RampaGradi:0.000} gradi, {diritto.Calcoli} calcoli");
        esito.Verifica("planata diritta: beccheggio = rampa + alfa", Math.Abs(diritto.Assetto.BeccheggioGradi - diritto.Bilancio.RampaGradi - diritto.Assetto.IncidenzaGradi) < 1e-6, $"{diritto.Assetto.BeccheggioGradi:0.000}");

        AssettoTrovato destra = Cerca(30, 0)!, sinistra = Cerca(-30, 0)!;
        esito.Verifica("virata 30 gradi: forze X e Z e momenti nulli", Math.Abs(destra.Bilancio.Residuo.X) + Math.Abs(destra.Bilancio.Residuo.Z) + destra.Momento.Modulo < 1e-3,
            $"residuo {destra.Bilancio.Residuo}, momento {destra.Momento.Modulo:0.0000}");
        esito.Verifica("virata a sinistra = specchio di quella a destra", Math.Abs(destra.Assetto.AlettoneGradi + sinistra.Assetto.AlettoneGradi) + Math.Abs(destra.Assetto.TimoneGradi + sinistra.Assetto.TimoneGradi)
            + Math.Abs(destra.Assetto.IncidenzaGradi - sinistra.Assetto.IncidenzaGradi) + Math.Abs(destra.Assetto.EquilibratoreGradi - sinistra.Assetto.EquilibratoreGradi) < 1e-6, $"{destra.Assetto} / {sinistra.Assetto}");
        esito.Verifica("in virata serve piu incidenza e piu equilibratore a cabrare", destra.Assetto.IncidenzaGradi > diritto.Assetto.IncidenzaGradi && destra.Assetto.EquilibratoreGradi < diritto.Assetto.EquilibratoreGradi,
            $"alfa {diritto.Assetto.IncidenzaGradi:0.00} -> {destra.Assetto.IncidenzaGradi:0.00}, eq. {diritto.Assetto.EquilibratoreGradi:0.00} -> {destra.Assetto.EquilibratoreGradi:0.00}");
        esito.Verifica("fattore di carico vicino a 1 / cos 30", destra.Condizione.InVirata && Math.Abs(destra.Condizione.Virata!.FattoreCarico(destra.Condizione.VelocitaCorpo) - 1 / Math.Cos(Math.PI / 6)) < 0.01,
            $"{destra.Condizione.Virata!.FattoreCarico(destra.Condizione.VelocitaCorpo):0.0000}");

        AssettoTrovato scivolata = Cerca(0, 5)!;
        esito.Verifica("scivolata: tutte le forze e i momenti nulli, con un rollio trovato", scivolata.Bilancio.Residuo.Modulo + scivolata.Momento.Modulo < 1e-3 && Math.Abs(scivolata.Assetto.RollioGradi) > 0.5 && !scivolata.Condizione.InVirata, $"{scivolata.Assetto}");
        esito.Verifica("comando che manca: errore con il suo nome", SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0), Velivolo with { Timone = "Manca" }, Finto) is { Trovato: null, Errore: string e } && e.Contains("Manca"), "ok");
    }

    #endregion

    #region Prova con VSPAERO vero

    /// <summary>Virata a destra e planata diritta dell'MDM-01 con VSPAERO: si cerca l'assetto e lo si ricontrolla con un calcolo a parte.</summary>
    public static void EseguiVero(Esito esito, string openVsp, string lavoro, IReadOnlyList<DefinizioneAla> superfici, double rollio, double derapata)
    {
        Esito.Titolo($"Assetto con VSPAERO: rollio {rollio}, derapata {derapata}");
        VelivoloDaEquilibrare velivolo = new(RiferimentiVspAero.Da(superfici[0], new Punto3D(2.836, 0, 0)), new CorrenteAsintotica(36.3, 1.225), 530, "Aileron", "Elevator", "Rudder");
        Stopwatch orologio = Stopwatch.StartNew();
        int numero = 0;
        DerivateStabilitaVspAero? Vsp(AssettoVolo assetto)
        {
            string cartella = Path.Combine(lavoro, $"assetto{rollio}_{derapata}"), modello = Path.Combine(cartella, "AirCoDe_Attitude.vsp3");
            IReadOnlyList<DefinizioneAla> comandate = SolutoreAssetto.ConComandi(superfici, velivolo, assetto);
            string script = ScrittoreScriptVspAero.ScriviCaricoApertura(comandate[0], new CondizioneVolo(assetto.IncidenzaGradi, assetto.DerapataGradi, velivolo.Corrente, velivolo.Riferimenti.Polo),
                modello, 15, calcolaDerivate: true, altreSuperfici: [.. comandate.Skip(1)]);
            (EsitoVspScript uscita, _) = EsecutoreVspScript.ScriviEdEsegui(openVsp, Path.Combine(cartella, "AirCoDe_Attitude.vspscript"), script, modello, null, 600, CancellationToken.None);
            Console.WriteLine($"  calcolo {++numero}: {orologio.Elapsed.TotalSeconds:0} s, {assetto}");
            return uscita.Riuscita ? DerivateStabilitaVspAero.Leggi(uscita.Uscita) : null;
        }
        (AssettoTrovato? trovato, string? errore) = SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, derapata, rollio), velivolo, Vsp);
        esito.Verifica("assetto trovato", trovato is not null, errore ?? $"{trovato!.Assetto}, {trovato.Calcoli} calcoli");
        if (trovato is not null)
            esito.Verifica("forze e momenti in equilibrio", trovato.Momento.Modulo < 1 && Math.Abs(trovato.Bilancio.Residuo.X) + Math.Abs(trovato.Bilancio.Residuo.Z) < 1,
                $"residuo {trovato.Bilancio.Residuo}, M {trovato.Momento}, rampa {trovato.Bilancio.RampaGradi:0.00}");
    }

    #endregion
}
