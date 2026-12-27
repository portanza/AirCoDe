using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>Prove del velivolo intero passato a OpenVSP e del suo CD0: superfici, fusoliera, ruote (<see cref="ScrittoreScriptVelivolo"/>).</summary>
internal static class ProveVelivoloVsp
{
    #region Resistenza parassita dell'MDM-01 registrata

    /// <summary>
    /// Uscita vera di OpenVSP 3.57.1 per l'MDM-01 con fusoliera e ruote (27 dic 2026, 59.2 m/s al livello del mare).
    /// </summary>
    /// <remarks>Il file scritto da OpenVSP Export, aperto e calcolato con Parasite Drag, da lo stesso totale: 0.0121737.</remarks>
    private const string Mdm01 = """
        AIRCODE;PARASITE_ALONE;Wing;3.201971937835e+01;1.232133827392e+00;1.199994912606e-01;1.252440371538e+00;4.993591433369e+06;0.000000000000e+00;3.365145442319e-03;1.000000000000e+00;8.558032671323e-03;Wing
        AIRCODE;PARASITE_ALONE;Wing;3.740659343796e+00;6.139751040331e-01;8.992761915589e-02;1.183779189828e+00;2.488318031404e+06;0.000000000000e+00;3.791264373993e-03;1.000000000000e+00;1.064629390960e-03;Horizontal Tail
        AIRCODE;PARASITE_ALONE;Wing;2.413540000625e+00;9.688867132369e-01;1.350117733524e-01;1.289959537161e+00;3.926703644982e+06;0.000000000000e+00;3.504308604430e-03;1.000000000000e+00;6.918763009202e-04;Vertical Tail
        AIRCODE;PARASITE;Wing;3.034123032379e+01;1.232133827392e+00;1.199994912606e-01;1.252440371538e+00;4.993591433369e+06;0.000000000000e+00;3.365145442319e-03;1.000000000000e+00;8.109416492097e-03;Wing
        AIRCODE;PARASITE;Wing;3.690035793012e+00;6.139751040331e-01;8.992761915589e-02;1.183779189828e+00;2.488318031404e+06;0.000000000000e+00;3.791264373993e-03;1.000000000000e+00;1.050221417636e-03;Horizontal Tail
        AIRCODE;PARASITE;Wing;2.301792951344e+00;9.688867132369e-01;1.350117733524e-01;1.289959537161e+00;3.926703644982e+06;0.000000000000e+00;3.504308604430e-03;1.000000000000e+00;6.598423859757e-04;Vertical Tail
        AIRCODE;PARASITE;Fuselage;1.124701772772e+01;7.027197319356e+00;8.533560856773e+00;1.071436567634e+00;2.847982220309e+07;0.000000000000e+00;2.553677293339e-03;1.000000000000e+00;1.951485731238e-03;Fuselage
        AIRCODE;PARASITE_EXTRA;3.234191245247e-04;Main wheel
        AIRCODE;PARASITE_EXTRA;7.926939326585e-05;Tail wheel
        AIRCODE;PARASITE_FC;1.225000000000e+00;2.881500202782e+02;5.920000000000e+01;1.739656620964e-01;1.576901182790e+01;1.217365454474e-02
        """;

    #endregion

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Velivolo intero in OpenVSP e suo CD0");
        RuotaEsposta principale = new("Main wheel", new Punto3D(2.81, 0, -0.605), 0.34, 0.12, 0.17), coda = new("Tail wheel", new Punto3D(6.52, 0, -0.315), 0.2, 0.05, 0.1);

        #region Ruote: area frontale per CD

        esito.Verifica("ruota: D/q = CD per larghezza per altezza esposta", Math.Abs(principale.AreaResistenza - 0.25 * 0.12 * 0.17) < 1e-15 && Math.Abs(coda.AreaResistenza - 0.25 * 0.05 * 0.1) < 1e-15,
            $"{principale.AreaResistenza:0.00000} e {coda.AreaResistenza:0.00000} m2");

        #endregion

        #region CD0 letto da OpenVSP, componente per componente

        ResistenzaParassitaVsp letta = ResistenzaParassitaVsp.Leggi(Mdm01)!;
        VoceResistenzaParassita[] conAttrito = [.. letta.Voci.Where(voce => !voce.Aggiunta)], ruote = [.. letta.Voci.Where(voce => voce.Aggiunta)];
        esito.Verifica("nel conto ci sono ala, piani di coda, fusoliera e le due ruote", letta.Voci.Select(voce => voce.Nome).SequenceEqual(["Wing", "Horizontal Tail", "Vertical Tail", "Fuselage", "Main wheel", "Tail wheel"]) && letta.ConFusoliera,
            string.Join(", ", letta.Voci.Select(voce => voce.Nome)));
        esito.Verifica("il totale di OpenVSP e la somma dei componenti", Math.Abs(letta.Voci.Sum(voce => voce.CD) - letta.CDTotale) < 1e-11, $"{letta.CDTotale:0.0000000}");
        esito.Verifica("ogni componente: CD = Cf FF Q Swet / Sref", conAttrito.All(voce => Math.Abs(voce.Cf * voce.FattoreForma * voce.Q * voce.SuperficieBagnata / letta.Sref - voce.CD) < 1e-6 * voce.CD), $"{conAttrito.Length} componenti");
        /* Formula della lastra piana turbolenta, comprimibile: un controllo indipendente da OpenVSP (Raymer 12.27). */
        double CfTurbolento(double reynolds) => 0.455 / Math.Pow(Math.Log10(reynolds), 2.58) / Math.Pow(1.0 + 0.144 * letta.Mach * letta.Mach, 0.65);
        esito.Verifica("Cf di OpenVSP uguale a Prandtl-Schlichting entro il 2%", conAttrito.All(voce => Math.Abs(voce.Cf / CfTurbolento(voce.Reynolds) - 1.0) < 0.02),
            string.Join(" ", conAttrito.Select(voce => $"{voce.Cf / CfTurbolento(voce.Reynolds) - 1.0:+0.0%;-0.0%}")));
        esito.Verifica("Reynolds sulla lunghezza di ogni componente", conAttrito.All(voce => Math.Abs(letta.Densita * letta.Vinf * voce.LunghezzaRiferimento / voce.Reynolds / 1.7894e-5 - 1.0) < 0.002), "rho V L / mu");
        esito.Verifica("il CD delle ruote e quello dell'area scritta nello script", Math.Abs(ruote[0].CD - principale.AreaResistenza / letta.Sref) < 1e-10 && Math.Abs(ruote[1].CD - coda.AreaResistenza / letta.Sref) < 1e-10,
            $"{ruote[0].CD:0.0000000} e {ruote[1].CD:0.0000000}");
        esito.Verifica("i corpi da aggiungere alla polare sono fusoliera e ruote", Math.Abs(letta.CDCorpi - (1.951485731238e-3 + 3.234191245247e-4 + 7.926939326585e-5)) < 1e-14, $"{letta.CDCorpi:0.0000000}");

        PolareVspAero polare = PolareVspAero.Leggi("AIRCODE;REF;15.769;14.06;1.1217;2.94;0;0\nAIRCODE;POLAR;0;0;0.1;0.0131;0.0078;0.0209;0.004\nAIRCODE;POLAR;0;4;0.43;0.0142;0.0107;0.0249;-0.043\n" + Mdm01, out _)!;
        double attesa = 0.0131 * (1.0 - letta.FrazioneNascosta) + letta.CDCorpi;
        esito.Verifica("CD0 del velivolo: attrito minimo delle superfici fuori dalla fusoliera, piu i corpi", Math.Abs(polare.CD0Velivolo - attesa) < 1e-12 && letta.FrazioneNascosta is > 0.03 and < 0.08,
            $"{polare.CD0Velivolo:0.00000}, dentro la fusoliera il {letta.FrazioneNascosta:0.0%}");
        polare = PolareVspAero.Leggi("AIRCODE;REF;15.769;14.06;1.1217;2.94;0;0\nAIRCODE;POLAR;-5;0;0.1;0.0131;0.0078;0.0209;0.1\nAIRCODE;POLAR;-5;4;0.43;0.0142;0.0107;0.0249;0.05\n"
            + "AIRCODE;POLAR;0;0;0.1;0.0131;0.0078;0.0209;0.004\nAIRCODE;POLAR;0;4;0.43;0.0142;0.0107;0.0249;-0.043\n" + Mdm01, out _)!;
        esito.Verifica("la tabella aggiunge lo stesso CD0", Math.Abs(polare.Tabella(polare.CD0Aggiunto).Coefficienti(0, 0).CD - polare.Tabella().Coefficienti(0, 0).CD - polare.CD0Aggiunto) < 1e-12, $"{polare.CD0Aggiunto:0.00000}");
        PolareVspAero soloRuote = PolareVspAero.Leggi("AIRCODE;REF;15.769;14.06;1.1217;2.94;0;0\nAIRCODE;POLAR;0;0;0.1;0.0131;0.0078;0.0209;0.004\n" + string.Join("\n", Mdm01.Split('\n').Where(riga => !riga.Contains(";Fuselage;"))), out _)!;
        esito.Verifica("fusoliera mancante: le ruote da sole non fanno togliere attrito all'ala", soloRuote.CDNascosto == 0.0 && soloRuote.CD0Aggiunto > 0.0, $"{soloRuote.CD0Aggiunto:0.00000}");
        esito.Verifica("la sorgente della tabella nomina solo i corpi calcolati", letta.NomeCorpi == "fuselage and wheels" && soloRuote.Parassita!.NomeCorpi == "wheels", $"{letta.NomeCorpi}; {soloRuote.Parassita!.NomeCorpi}");

        #endregion

        #region Script del velivolo intero e della polare

        string profilo = Path.Combine(Path.GetTempPath(), "profilo.dat");
        DefinizioneAla ala = new("Wing", 1.0, 0, profilo, 0.25, [new TrattoAla(6, 0.5, 0, 0.25, 0, 0, profilo)], new Punto3D(2.5, 0, 0), 0, true),
            piano = new("Horizontal Tail", 0.6, 0, profilo, 0.25, [new TrattoAla(1.5, 0.4, 0, 0.25, 0, 0, profilo)], new Punto3D(6, 0, 0.2), 0, true);
        DefinizioneFusoliera fusoliera = ProveFusoliera.Ellissoide(7.0, 0.66, 1.0, 25, 40) with { Nome = "Fuselage", Ruote = [principale, coda] };
        CondizioneVolo volo = new(2, 0, new CorrenteAsintotica(50, 1.225), new Punto3D(2.9, 0, 0));
        string intero = ScrittoreScriptVelivolo.Scrivi([ala, piano], fusoliera, volo.Corrente, @"C:\prova.vsp3");
        esito.Verifica("script del velivolo: tutte le superfici, la fusoliera e le due ruote", new[] { "Wing", "Horizontal Tail", "Fuselage", "Main wheel", "Tail wheel" }.All(nome => intero.Contains($"\"{nome}\" );")) && Conta(intero, "AddExcrescence(") == 2, "5 forme, 2 aree di resistenza");
        esito.Verifica("le ruote disegnate non danno attrito una seconda volta", Conta(intero, "SetSetFlag( ruota, SET_FIRST_USER, false )") == 2 && intero.IndexOf("SetSetFlag( conAttrito[i]") < intero.IndexOf("AddGeom( \"ELLIPSOID\""), "fuori dall'insieme Parasite Drag");
        esito.Verifica("le impostazioni di Parasite Drag sono nel modello salvato, unita prima dei valori", intero.IndexOf("\"LengthUnit\"") is > 0 and int unita && unita < intero.IndexOf("\"Vinf\"") && intero.IndexOf("\"Sref\"") < intero.IndexOf("WriteVSPFile"), "SI, 50 m/s");
        string senzaVolo = ScrittoreScriptVelivolo.Scrivi([ala, piano], fusoliera, null, null);
        esito.Verifica("senza condizione di volo: metri, Sref e insieme senza le ruote disegnate ci sono, velocita e aria no", senzaVolo.Contains("\"Set\", \"ParasiteDrag\" ), SET_FIRST_USER") && senzaVolo.Contains("LEN_M") && senzaVolo.Contains("\"Sref\"")
            && !senzaVolo.Contains("\"Vinf\"") && !senzaVolo.Contains("\"Density\", \"ParasiteDrag\""), "le ruote non si contano due volte");
        string omonimi = "";
        try { ScrittoreScriptVelivolo.Scrivi([ala, piano with { Nome = "Wing" }], null, null, null); } catch (ArgumentException eccezione) { omonimi = eccezione.Message; }
        esito.Verifica("due superfici con lo stesso nome: errore, non un modello sbagliato", omonimi.Contains("nomi devono essere diversi"), omonimi);

        string conRuote = ScrittoreScriptVspAero.ScriviPolare([ala, piano], volo, 0, 4, 2, [], null, Path.GetTempPath(), nomeFile: "v", fusoliera: fusoliera).Testo;
        int sole = conRuote.IndexOf(";PARASITE_ALONE;"), area = conRuote.IndexOf("AddExcrescence("), tutto = conRuote.IndexOf(";PARASITE;");
        esito.Verifica("polare: le ruote entrano dopo il calcolo delle sole superfici e prima di quello intero", sole > 0 && sole < area && area < tutto, "ordine giusto");
        /* La geometria preparata per VSPAERO falsa l'area bagnata dell'ala: 30.14 m2 invece di 30.34 sull'MDM-01. */
        esito.Verifica("polare: prima di Parasite Drag si rilegge il modello pulito", conRuote.LastIndexOf("ReadVSPFile(") is int rilettura && rilettura > conRuote.LastIndexOf("\"VSPAEROSweep\"") && rilettura < conRuote.IndexOf("\"ParasiteDrag\""), "dopo l'ultimo sweep");

        #endregion
    }

    #region Conteggio

    private static int Conta(string testo, string parte) => testo.Split(parte).Length - 1;

    #endregion
}
