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

        InerziaVelivolo inerzia = InerziaVelivolo.Stima(530, 14.06, 7.0);
        AssettoTrovato conInerzia = SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 0, 30), Velivolo with { Inerzia = inerzia }, Finto).Trovato!;
        esito.Verifica("con i momenti d'inerzia: equilibrio, e comandi appena diversi", conInerzia.Momento.Modulo < 1e-3 && conInerzia.Assetto != destra.Assetto
            && Math.Abs(conInerzia.Assetto.AlettoneGradi - destra.Assetto.AlettoneGradi) + Math.Abs(conInerzia.Assetto.EquilibratoreGradi - destra.Assetto.EquilibratoreGradi) + Math.Abs(conInerzia.Assetto.TimoneGradi - destra.Assetto.TimoneGradi) < 0.5,
            $"momento d'inerzia {inerzia.Momento(conInerzia.Condizione.Virata!.VelocitaAngolareCorpo)} N m; {conInerzia.Assetto}");

        /* VSPAERO ha un rumore suo: qui un momento di beccheggio che cambia a ogni calcolo, circa 0.15 gradi di equilibratore. */
        AssettoTrovato? Rumoroso(double ampiezza) => Disturbato(numero => ampiezza * (numero % 2 == 0 ? 1 : -1));
        AssettoTrovato? Disturbato(Func<int, double> disturbo)
        {
            int numero = 0;
            return SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 0, 30), Velivolo, a =>
            {
                Dictionary<string, double> valori = [];
                DerivateStabilitaVspAero pulite = Finto(a);
                foreach (string riga in new[] { "CFx", "CFy", "CFz", "CMx", "CMy", "CMz" })
                    foreach (string colonna in new[] { "Total", "Alpha", "Beta", "p", "q", "r", "Aileron", "Elevator", "Rudder" })
                        valori[$"{riga}_{colonna}"] = pulite.Valore(riga, colonna)!.Value;
                valori["CMy_Total"] += disturbo(++numero);
                return new DerivateStabilitaVspAero(valori);
            }).Trovato;
        }
        AssettoTrovato? conRumore = Rumoroso(0.003);
        esito.Verifica("rumore piccolo: media degli ultimi calcoli, vicina all'equilibrio vero", conRumore is { Calcoli: SolutoreAssetto.CalcoliMassimi, Mediato: true, Correzione: > SolutoreAssetto.TolleranzaGradi }
            && Math.Abs(conRumore.Assetto.EquilibratoreGradi - destra.Assetto.EquilibratoreGradi) < 0.1, $"{conRumore?.Assetto.EquilibratoreGradi:0.00} contro {destra.Assetto.EquilibratoreGradi:0.00}, scarto {conRumore?.Correzione:0.00}");
        esito.Verifica("rumore grande: nessun assetto", Rumoroso(0.02) is null, "ok");
        esito.Verifica("deriva piccola ma sempre dalla stessa parte: non e rumore, nessun assetto", Disturbato(numero => 0.004 * numero) is null, "ok");

        AssettoTrovato scivolata = Cerca(0, 5)!;
        esito.Verifica("scivolata: tutte le forze e i momenti nulli, con un rollio trovato", scivolata.Bilancio.Residuo.Modulo + scivolata.Momento.Modulo < 1e-3 && Math.Abs(scivolata.Assetto.RollioGradi) > 0.5 && !scivolata.Condizione.InVirata, $"{scivolata.Assetto}");
        /* In derapata il volo e rettilineo: le derivate rispetto a p, q, r non servono, e lo script non le calcola piu. */
        DerivateStabilitaVspAero Rettilineo(AssettoVolo a) => new(Finto(a).Valori.Where(voce => !new[] { "_p", "_q", "_r", "_Beta" }.Any(voce.Key.EndsWith)).ToDictionary());
        esito.Verifica("scivolata senza le derivate delle velocita angolari: lo stesso assetto", SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 5), Velivolo, Rettilineo).Trovato?.Assetto == scivolata.Assetto, "uguale");
        esito.Verifica("virata senza quelle derivate: si dice quali mancano", SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 0, 30), Velivolo, Rettilineo) is { Trovato: null, Errore: string mancano } && mancano.Contains("p, q, r"), "ok");
        (AssettoTrovato? impossibile, string? motivo) = SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 85), Velivolo, Finto);
        esito.Verifica("derapata impossibile: il messaggio dice quale comando non basta", impossibile is null && motivo!.Contains("gradi di timone") && motivo.Contains("derapata"), motivo ?? "trovato");
        (AssettoTrovato? lento, string? motivoLento) = SolutoreAssetto.Cerca(new AssettoVolo(9, 0, 1), Velivolo, Finto);
        esito.Verifica("troppo lento con poca derapata: la colpa e della velocita", lento is null && motivoLento!.Contains("velocita") && !motivoLento.Contains("La derapata e troppo grande."), motivoLento ?? "trovato");
        /* Con il baricentro piu avanti l'angolo piu grande diventa quello dell'equilibratore, ma la causa resta la velocita. */
        (_, string? motivoAvanti) = SolutoreAssetto.Cerca(new AssettoVolo(9, 0, 1), Velivolo, a =>
        {
            Dictionary<string, double> valori = new(Finto(a).Valori) { ["CMy_Alpha"] = -1.6 };
            valori["CMy_Total"] -= (1.6 - 0.86) * a.IncidenzaGradi * Math.PI / 180.0;
            return new DerivateStabilitaVspAero(valori);
        });
        esito.Verifica("troppo lento e baricentro avanti: l'equilibratore da solo non accusa la derapata", motivoAvanti!.Contains("gradi di equilibratore") && motivoAvanti.Contains("la velocita troppo bassa"), motivoAvanti);
        /* Un velivolo che chiede sempre piu timone: dopo cinque calcoli si dice a che punto si e arrivati. */
        int giri = 0;
        (_, string? sospeso) = SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 5), Velivolo, a =>
        {
            Dictionary<string, double> valori = new(Finto(a).Valori);
            valori["CMz_Total"] -= 0.004 * ++giri;
            return new DerivateStabilitaVspAero(valori);
        });
        esito.Verifica("assetto che si sposta ancora: il messaggio dice di quanto e dove", sospeso!.Contains("si sposta ancora") && sospeso.Contains("timone"), sospeso);
        PassiVeri(esito);
        esito.Verifica("comando che manca: errore con il suo nome", SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0), Velivolo with { Timone = "Manca" }, Finto) is { Trovato: null, Errore: string e } && e.Contains("Manca"), "ok");
    }

    #endregion

    #region Pendenze misurate con passi veri, in derapata

    /// <summary>
    /// MDM-01 ad alfa 3.5 e derapata 25, VSPAERO 3.57.1 (27 dic 2026): i passi minuscoli di -stab danno al timone il segno sbagliato.
    /// </summary>
    private static void PassiVeri(Esito esito)
    {
        const string stab = "AIRCODE;STAB;CMz_Total;-0.022905\nAIRCODE;STAB;CMz_Rudder;0.0118401\nAIRCODE;STAB;CFz_Elevator;-0.0374001\nAIRCODE;STAB;CMz_r;0.0797114\n";
        const string passi = "AIRCODE;PASSO;Rudder;2;-0.024425253360;-0.089116736590;0.415437177265;0.002096240350;-0.186841398896;-0.024122994545\n"
            + "AIRCODE;PASSO;Elevator;2;-0.024981055924;-0.087711557906;0.425186260724;0.002398164001;-0.219560292309;-0.023686352604\n";
        const string caso = "AIRCODE;PASSO;Base;0;-0.025215179173;-0.084872409383;0.413384716047;0.002030685761;-0.181807521814;-0.022905025770\n";
        DerivateStabilitaVspAero misurate = DerivateStabilitaVspAero.Leggi(stab + passi + caso)!;
        esito.Verifica("timone in derapata: segno e valore dal passo di 2 gradi", Math.Abs(misurate.Valore("CMz", "Rudder")!.Value + 0.034893) < 1e-5, $"{misurate.Valore("CMz", "Rudder"):0.0000} e non +0.0118");
        esito.Verifica("equilibratore in derapata: piu portanza con il bordo d'uscita in basso", Math.Abs(misurate.Valore("CFz", "Elevator")!.Value - 0.33810) < 1e-4, $"{misurate.Valore("CFz", "Elevator"):0.000} e non -0.037");
        esito.Verifica("le altre derivate restano quelle di -stab", misurate.Valore("CMz", "r") == 0.0797114, "CMz_r");
        esito.Verifica("bastano le righe dei passi, senza -stab; senza il caso base niente", DerivateStabilitaVspAero.Leggi(passi + caso)?.Valore("CFy", "Total") == -0.084872409383 && DerivateStabilitaVspAero.Leggi(passi) is null, "ok");

        string profilo = Path.Combine(Path.GetTempPath(), "profilo.dat");
        SuperficieMobile Mobile(string nome, TipoSuperficieMobile tipo, double gradi) => new(nome, tipo, 0.2, 0.6, 0.75, 0.75, 0.015, gradi);
        DefinizioneAla ala = new("Wing", 1.0, 0, profilo, 0.25, [new TrattoAla(6, 0.5, 0, 0.25, 0, 0, profilo)], new Punto3D(2.5, 0, 0), 0, true, 0, [Mobile("Aileron", TipoSuperficieMobile.Aileron, 1)]),
            coda = new("Horizontal Tail", 0.6, 0, profilo, 0.25, [new TrattoAla(1.5, 0.4, 0, 0.25, 0, 0, profilo)], new Punto3D(6, 0, 0.2), 0, true, 0, [Mobile("Elevator", TipoSuperficieMobile.Elevator, -3)]);
        string Script(double derapata, bool senzaRotazioni) => ScrittoreScriptVspAero.ScriviCaricoApertura(ala, new CondizioneVolo(3, derapata, new CorrenteAsintotica(50, 1.225), new Punto3D(2.9, 0, 0)), @"C:\prova.vsp3", 15, true, [coda], senzaRotazioni);
        string obliquo = Script(25, true);
        esito.Verifica("script in derapata: incidenza, un calcolo per comando, caso base per ultimo", obliquo.Split("\"VSPAEROSweep\"").Length == 5 && !obliquo.Contains("STABILITY_DEFAULT")
            && obliquo.IndexOf(";PASSO;Alpha;") is > 0 and int primo && primo < obliquo.IndexOf(";PASSO;Aileron;") && obliquo.IndexOf(";PASSO;Aileron;") < obliquo.IndexOf(";PASSO;Elevator;") && obliquo.IndexOf(";PASSO;Elevator;") < obliquo.IndexOf(";PASSO;Base;"), "4 calcoli invece di 12");
        esito.Verifica("ogni comando torna alla sua deflessione dopo il passo", obliquo.IndexOf("SetParmVal( deflessione, -1 );") is > 0 and int spostato && obliquo.IndexOf("SetParmVal( deflessione, -3 );") > spostato, "-3, -1, -3");
        esito.Verifica("con derapata nulla lo script e quello di sempre", Script(0, true) == Script(0, false) && !Script(0, true).Contains(";PASSO;"), "identico");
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
                modello, 15, calcolaDerivate: true, altreSuperfici: [.. comandate.Skip(1)], senzaRotazioni: true);
            (EsitoVspScript uscita, _) = EsecutoreVspScript.ScriviEdEsegui(openVsp, Path.Combine(cartella, "AirCoDe_Attitude.vspscript"), script, modello, null, 600, CancellationToken.None);
            Console.WriteLine($"  calcolo {++numero}: {orologio.Elapsed.TotalSeconds:0} s, {assetto}");
            File.WriteAllText(Path.Combine(cartella, $"uscita{numero}.txt"), uscita.Uscita);
            return uscita.Riuscita ? DerivateStabilitaVspAero.Leggi(uscita.Uscita)?.SenzaRumore(velivolo.Riferimenti, assetto.Velocita, assetto.IncidenzaGradi, assetto.DerapataGradi, ["Aileron", "Rudder"]).ConStrisce(LettoreUscitaVspAero.Leggi(uscita.Uscita), velivolo.Riferimenti.Sref, assetto.IncidenzaGradi, assetto.DerapataGradi) : null;
        }
        (AssettoTrovato? trovato, string? errore) = SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, derapata, rollio), velivolo, Vsp);
        esito.Verifica("assetto trovato", trovato is not null, errore ?? $"{trovato!.Assetto}, {trovato.Calcoli} calcoli");
        if (trovato is not null)
            esito.Verifica("forze e momenti in equilibrio", trovato.Momento.Modulo < 1 && Math.Abs(trovato.Bilancio.Residuo.X) + Math.Abs(trovato.Bilancio.Residuo.Z) < 1,
                $"residuo {trovato.Bilancio.Residuo}, M {trovato.Momento}, rampa {trovato.Bilancio.RampaGradi:0.00}");
    }

    #endregion
}
