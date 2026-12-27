using System.Diagnostics;
using System.Globalization;
using System.Text;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Profili;
using AirCoDe.Aeronautica.Xfoil;

namespace AirCoDe.Prove;

/// <summary>
/// Prove della polare di un profilo: file e comandi per XFOIL, lettura del risultato, lancio, diagrammi.
/// </summary>
/// <remarks>
/// XFOIL non serve: al suo posto si lancia questo stesso programma (<see cref="FaiFintaDiEssereXfoil"/>), che legge i
/// comandi dalla tastiera e scrive una polare inventata nel formato di XFOIL. Il calcolo vero e in <see cref="EseguiVero"/>.
/// </remarks>
internal static class ProveXfoil
{
    /// <summary>Se c'e questa variabile d'ambiente il programma fa la parte di XFOIL.</summary>
    public const string VariabileFinto = "AIRCODE_XFOIL_FINTO";

    #region Dati di prova

    /// <summary>Profilo simmetrico di 9 punti per lato, da bordo d'uscita a bordo d'uscita.</summary>
    private static ProfiloAerodinamico Profilo()
    {
        double[] ascisse = [1.0, 0.8, 0.6, 0.4, 0.3, 0.2, 0.1, 0.025, 0.0];
        double Spessore(double x) => 0.6 * (0.2969 * Math.Sqrt(x) - 0.126 * x - 0.3516 * x * x + 0.2843 * x * x * x - 0.1036 * x * x * x * x);
        StringBuilder testo = new("Prova\n");
        foreach (double x in ascisse) testo.Append(CultureInfo.InvariantCulture, $"{x} {Spessore(x)}\n");
        foreach (double x in ascisse.Reverse().Skip(1)) testo.Append(CultureInfo.InvariantCulture, $"{x} {-Spessore(x)}\n");
        return new ImportatoreProfiloAerodinamico().ImportaDaTesto(testo.ToString(), "0012 prova");
    }

    private static RichiestaPolareProfilo Richiesta(params double[] reynolds) => new(Profilo(), reynolds, 9.0, -2.0, 4.0, 0.5);

    /// <summary>Intestazione di una polare come la scrive XFOIL (iopol.f, formati 8000-9017).</summary>
    private static string Intestazione(double reynolds) => string.Format(CultureInfo.InvariantCulture,
        "  \r\n       XFOIL         Version 6.99\r\n  \r\n Calculated polar for: ACD 0012 prova\r\n  \r\n 1 1 Reynolds number fixed          Mach number fixed         \r\n  \r\n" +
        " xtrf =   1.000 (top)        1.000 (bottom)  \r\n Mach =   0.000     Re =  {0,9:0.000} e 6     Ncrit =   9.000\r\n  \r\n" +
        "   alpha    CL        CD       CDp       CM     Top_Xtr  Bot_Xtr\r\n  ------ -------- --------- --------- -------- -------- --------\r\n", reynolds / 1e6);

    #endregion

    #region Prove senza XFOIL

    /// <summary>Esegue le prove.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("POLARE DEL PROFILO (XFOIL)");
        ProvaIngressi(esito);
        ProvaLettura(esito);
        ProvaLancio(esito);
    }

    /// <summary>File del profilo, comandi e controllo dei dati.</summary>
    private static void ProvaIngressi(Esito esito)
    {
        RichiestaPolareProfilo richiesta = Richiesta(1.5e6);
        string[] righe = richiesta.FileProfilo().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        double[][] punti = [.. righe.Skip(1).Select(riga => riga.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(numero => double.Parse(numero, CultureInfo.InvariantCulture)).ToArray())];
        int naso = Array.FindIndex(punti, punto => punto[0] == punti.Min(altro => altro[0]));
        esito.Verifica("file del profilo: nome, poi da coda a coda passando dal dorso, bordo d'entrata una volta sola",
            righe[0] == "ACD 0012 prova" && punti.Length == 17 && punti[0][0] > 0.99 && punti[^1][0] > 0.99 && punti[..naso].All(punto => punto[1] > -1e-9) && punti.Count(punto => punto[0] < 1e-6) == 1,
            $"{punti.Length} punti");

        string[] comandi = richiesta.Comandi(1.5e6, "profilo.dat", "polare1.txt", 0).Split("\r\n");
        esito.Verifica("comandi: grafica spenta prima di tutto, Reynolds intero, polare nel file, uscita alla fine",
            comandi is ["PLOP", "G", "", "LOAD profilo.dat", ..] && comandi.Contains("VISC 1500000") && comandi.Contains("N 9")
            && comandi[Array.IndexOf(comandi, "PACC") + 1] == "polare1.txt" && comandi is [.., "PACC", "", "QUIT", ""], $"{comandi.Length} righe");
        esito.Verifica("incidenze da zero verso i due estremi, in due lanci",
            richiesta.NumeroSerie == 2 && comandi.Contains("ASEQ 0 4 0.5") && richiesta.Comandi(1.5e6, "a", "b", 1).Contains("ASEQ -0.5 -2 0.5") && richiesta.NumeroIncidenze == 13, "ASEQ 0 4, ASEQ -0.5 -2");
        RichiestaPolareProfilo soloPositive = richiesta with { AlfaDaGradi = 2.0, AlfaAGradi = 5.0 }, soloNegative = richiesta with { AlfaDaGradi = -5.0, AlfaAGradi = -2.0 };
        esito.Verifica("incidenze tutte positive o tutte negative: si parte dalla piu vicina a zero",
            soloPositive.NumeroSerie == 1 && soloPositive.Comandi(1e6, "a", "b", 0).Contains("ASEQ 2 5 0.5") && soloNegative.NumeroSerie == 2
            && soloNegative.Comandi(1e6, "a", "b", 0).Contains("ASEQ -2 -2 0.5") && soloNegative.Comandi(1e6, "a", "b", 1).Contains("ASEQ -2.5 -5 0.5"), "2..5 e -2..-5");

        esito.Verifica("dati impossibili rifiutati", richiesta.Valida().Count == 0 && Richiesta().Valida().Count == 1 && Richiesta(500).Valida().Count == 1 && Richiesta(double.NaN).Valida().Count == 1
            && (richiesta with { Ncrit = 0 }).Valida().Count == 1 && (richiesta with { PassoGradi = 0 }).Valida().Count == 1 && (richiesta with { AlfaAGradi = -3 }).Valida().Count == 1, "Reynolds, Ncrit, passo, incidenze");
    }

    /// <summary>Lettura del file di XFOIL e valori notevoli.</summary>
    private static void ProvaLettura(Esito esito)
    {
        string testo = Intestazione(1.5e6)
            + "   0.000   0.0000   0.00540   0.00080   0.0000   0.6500   0.6500\r\n"
            + "   4.000   0.4500   0.00650   0.00150   0.0010   0.3000   0.9500\r\n"
            + "   8.000   0.8000   0.01000   0.00400   0.0020   0.0500   1.0000\r\n"
            + "  10.000 ********   0.01500   0.00700   0.0030   0.0300   1.0000\r\n"
            + "   9.000   0.7000   0.03000   0.02000   0.0020   0.0400   1.0000\r\n"
            + "  -4.000  -0.4500   0.00650   0.00150  -0.0010   0.9500   0.3000\r\n"
            + "  -5.000  -0.5000  -0.00100   0.00150  -0.0010   0.9500   0.3000\r\n";
        PolareProfilo? polare = LettorePolareXfoil.Leggi(testo, "0012");
        esito.Verifica("polare letta in ordine, senza asterischi ne resistenze negative",
            polare is { Punti.Count: 5, Reynolds: > 1.4999e6 and < 1.5001e6, Ncrit: 9.0 } && polare.Punti[0].AlfaGradi == -4.0 && polare.Punti[^1].AlfaGradi == 9.0, $"{polare}");
        esito.Verifica("valori notevoli: cl max con stallo, cd min, efficienza, portanza nulla",
            polare is { StalloRaggiunto: true, ClMassimo.Cl: 0.8, CdMinimo.Cd: 0.0054, EfficienzaMassima.AlfaGradi: 8.0 } && Math.Abs(polare.AlfaPortanzaNulla!.Value) < 1e-9, $"cl max {polare?.ClMassimo.Cl}");
        esito.Verifica("file vuoto o senza punti: nessuna polare", LettorePolareXfoil.Leggi("", "x") is null && LettorePolareXfoil.Leggi(Intestazione(1e6), "x") is null, "null");
    }

    /// <summary>Lancio di un XFOIL finto: comandi dalla tastiera, polari in parallelo, file riletti, diagrammi, errori.</summary>
    private static void ProvaLancio(Esito esito)
    {
        string cartella = Path.Combine(Path.GetTempPath(), "AirCoDe", $"prove_xfoil_{Environment.ProcessId}");
        string programma = Environment.ProcessPath!;
        Environment.SetEnvironmentVariable(VariabileFinto, "si");
        try
        {
            RichiestaPolareProfilo richiesta = Richiesta(3e6, 1e6, 2e6);
            EsitoPolariProfilo esitoPolari = EsecutoreXfoil.Calcola(richiesta, programma, cartella);
            esito.Verifica("tre Reynolds insieme, risultati nell'ordine chiesto", esitoPolari is { Errore: null, Completo: true, Polari.Count: 3 }
                && esitoPolari.Polari.Select(polare => polare.Reynolds).SequenceEqual([3e6, 1e6, 2e6]) && esitoPolari.Polari.All(polare => polare.Punti.Count == 13), string.Join(" / ", esitoPolari.Diario.Skip(2)));

            EsitoPolariProfilo ripetuto = EsecutoreXfoil.Calcola(richiesta, programma, cartella);
            esito.Verifica("seconda volta nella stessa cartella: i punti vecchi non si sommano", ripetuto.Polari.All(polare => polare.Punti.Count == 13)
                && File.ReadAllLines(Path.Combine(cartella, "polare1su.txt")).Length == 12 + 9, $"{ripetuto.Polari[0].Punti.Count} punti");
            esito.Verifica("polari rilette dai testi salvati", EsecutoreXfoil.Rileggi(esitoPolari.Testi, richiesta) is { Count: 3 }
                && EsecutoreXfoil.Rileggi(["rotto", "", ""], richiesta) is null && EsecutoreXfoil.Rileggi([esitoPolari.Testi[0]], richiesta) is null, "3 polari");
            EsitoPolariProfilo basso = EsecutoreXfoil.Calcola(Richiesta(12_400, 12_000), programma, cartella);
            esito.Verifica("Reynolds quello chiesto, non quello arrotondato nel file", basso.Polari.Select(polare => polare.EtichettaReynolds).SequenceEqual(["Re 12.4k", "Re 12k"]), string.Join(", ", basso.Polari.Select(polare => polare.EtichettaReynolds)));
            PolareProfilo calma = esitoPolari.Polari[0] with { Ncrit = 12 };
            esito.Verifica("due Ncrit negli stessi diagrammi: la legenda li distingue", DiagrammiProfilo.Costruisci([esitoPolari.Polari[0], calma])[1].Serie.Select(serie => serie.Nome).SequenceEqual(["Re 3M Ncrit 9", "Re 3M Ncrit 12"]), "Ncrit 9 e 12");

            IReadOnlyList<Diagramma> diagrammi = DiagrammiProfilo.Costruisci(esitoPolari.Polari);
            esito.Verifica("quattro diagrammi con una curva per Reynolds", diagrammi.Count == 4 && diagrammi[1].Serie.Count == 3 && diagrammi[3].Serie.Count == 6
                && diagrammi[0].Serie.Where(serie => serie.Ruolo != RuoloSerie.FuoriCampo).Sum(serie => serie.Punti.Count) > 0 && DiagrammiProfilo.Costruisci([]).Count == 0, string.Join(", ", diagrammi.Select(diagramma => diagramma.Titolo)));

            /* Piu profili: se ne disegna uno, o il confronto al Reynolds di mezzo. */
            PolareProfilo[] dueProfili = [.. esitoPolari.Polari, .. esitoPolari.Polari.Select(polare => polare with { Nome = "secondo" })];
            (IReadOnlyList<PolareProfilo> secondo, string? posto) = DiagrammiProfilo.Scegli(dueProfili, 2);
            IReadOnlyList<PolareProfilo> confronto = DiagrammiProfilo.Scegli(dueProfili, 0).Polari;
            esito.Verifica("due profili: si disegna quello scelto, con il suo posto nel titolo", secondo.Count == 3 && secondo.All(polare => polare.Nome == "secondo")
                && DiagrammiProfilo.Costruisci(secondo, posto)[0].Titolo == "secondo (2 of 2): polar" && DiagrammiProfilo.Scegli(dueProfili, 9).Posto == "2 of 2" && DiagrammiProfilo.Scegli(esitoPolari.Polari, 1) is { Polari.Count: 3, Posto: null }, "2 of 2");
            esito.Verifica("confronto fra profili: una curva ciascuno, al Reynolds di mezzo", confronto.Count == 2 && confronto.All(polare => polare.Reynolds == 2e6), string.Join(", ", confronto.Select(polare => $"{polare.Nome} {polare.EtichettaReynolds}")));

            /* XFOIL che si rompe a meta: i punti gia scritti restano buoni. */
            Environment.SetEnvironmentVariable(VariabileFinto, "rotto");
            EsitoPolariProfilo rotto = EsecutoreXfoil.Calcola(Richiesta(1e6), programma, cartella);
            esito.Verifica("XFOIL che si interrompe: si tengono i punti fatti e lo si dice", rotto is { Errore: null, Completo: false, Polari: [{ Punti.Count: 8 }] } && rotto.Diario[^1].Contains("exit code"), rotto.Diario[^1]);

            /* XFOIL che non risponde piu a meta di una serie: la serie finisce li, l'altra si tiene tutta. */
            Environment.SetEnvironmentVariable(VariabileFinto, "fermo");
            Stopwatch attesa = Stopwatch.StartNew();
            EsitoPolariProfilo fermo = EsecutoreXfoil.Calcola(Richiesta(1e6), programma, cartella, default, 2.0);
            esito.Verifica("XFOIL che si blocca: chiuso presto, la serie finisce li e il diario lo dice", fermo is { Errore: null, Completo: true, Polari: [{ Punti.Count: 9 }] }
                && fermo.Diario[^1].Contains("after 2 deg") && attesa.Elapsed.TotalSeconds < 15, $"{attesa.Elapsed.TotalSeconds:0.0} s; {fermo.Diario[^1]}");

            Environment.SetEnvironmentVariable(VariabileFinto, "muto");
            EsitoPolariProfilo muto = EsecutoreXfoil.Calcola(Richiesta(1e6), programma, cartella);
            esito.Verifica("nessun punto: errore, non una polare vuota", muto is { Errore: not null, Completo: false, Polari.Count: 0 } && muto.Diario[^1].Contains("LOAD NOT COMPLETED"), muto.Diario[^1]);

            Environment.SetEnvironmentVariable(VariabileFinto, "bloccato");
            using CancellationTokenSource arresto = new(1500);
            Stopwatch orologio = Stopwatch.StartNew();
            bool annullato = false;
            try { EsecutoreXfoil.Calcola(richiesta, programma, cartella, arresto.Token); }
            catch (OperationCanceledException) { annullato = true; }
            esito.Verifica("annullamento: torna subito", annullato && orologio.Elapsed.TotalSeconds < 6, $"{orologio.Elapsed.TotalSeconds:0.0} s");

            esito.Verifica("programma cercato nella cartella e in quelle dentro, niente se manca", EsecutoreXfoil.Trova(cartella) is null && EsecutoreXfoil.Trova("") is null
                && TrovaInSottocartella(cartella), EsecutoreXfoil.NomeEseguibile);
            OpenVspMancante(esito, Path.Combine(cartella, "OpenVSP"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(VariabileFinto, null);
            if (Directory.Exists(cartella)) Directory.Delete(cartella, true);
        }
    }

    /// <summary>Un file vuoto con il nome giusto dentro una sottocartella: si cerca soltanto, non si esegue.</summary>
    private static bool TrovaInSottocartella(string cartella)
    {
        string finto = Path.Combine(cartella, "XFOIL6.99", EsecutoreXfoil.NomeEseguibile);
        Directory.CreateDirectory(Path.GetDirectoryName(finto)!);
        File.WriteAllText(finto, "");
        return EsecutoreXfoil.Trova(cartella) == finto && EsecutoreXfoil.Trova(finto) == finto;
    }

    #endregion

    #region OpenVSP non installato

    /// <summary>Senza OpenVSP si dice cosa installare e dove scriverlo; la cartella si accetta anche con le virgolette, o quella appena fuori.</summary>
    private static void OpenVspMancante(Esito esito, string fuori)
    {
        string dentro = Path.Combine(fuori, "OpenVSP-win64"), script = Path.Combine(dentro, EsecutoreVspScript.NomeEseguibile);
        Directory.CreateDirectory(dentro);
        File.WriteAllText(script, "");
        bool soloUno = EsecutoreVspScript.Trova(dentro) is null;
        File.WriteAllText(Path.Combine(dentro, EsecutoreVspScript.NomeVspAero), "");
        esito.Verifica("OpenVSP: servono tutti e due i programmi; vanno bene la cartella, quella appena fuori, le virgolette e il programma stesso",
            soloUno && new[] { dentro, fuori, $"\"{dentro}\"", script }.All(scritta => EsecutoreVspScript.Trova(scritta) == dentro), "ok");
        string vuota = EsecutoreVspScript.TestoMancante(null), sbagliata = EsecutoreVspScript.TestoMancante(@"C:\Vuota");
        EsitoVspScript lanciato = EsecutoreVspScript.Esegui(@"C:\Vuota", "nessuno.vspscript");
        esito.Verifica("OpenVSP che manca: il testo dice dove si scarica, dove scriverlo e quale cartella e sbagliata, anche lanciando lo script",
            new[] { vuota, sbagliata }.All(testo => testo.Contains("openvsp.org") && testo.Contains("OpenVSP Folder")) && sbagliata.Contains(@"C:\Vuota") && lanciato is { Riuscita: false } && lanciato.Uscita == sbagliata, vuota);
    }

    #endregion

    #region XFOIL finto

    /// <summary>
    /// Legge i comandi come farebbe XFOIL e scrive una polare inventata; "rotto" si ferma dopo 4 punti, "muto" non scrive
    /// niente, "bloccato" non finisce mai, "fermo" si blocca dopo 5 punti.
    /// </summary>
    public static int FaiFintaDiEssereXfoil(string modo)
    {
        string[] comandi = Console.In.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries);
        if (modo == "bloccato") Thread.Sleep(60_000);
        if (modo == "muto")
        {
            Console.WriteLine(" *** LOAD NOT COMPLETED ***");
            for (int i = 0; i < 20; i++) Console.WriteLine($" ASEQ command not recognized {i}");
        }
        if (modo == "muto" || !File.Exists(comandi.First(riga => riga.StartsWith("LOAD"))[5..])) return 0;

        double reynolds = double.Parse(comandi.First(riga => riga.StartsWith("VISC"))[5..], CultureInfo.InvariantCulture);
        string percorso = comandi[Array.IndexOf(comandi, "PACC") + 1];
        if (!File.Exists(percorso)) File.WriteAllText(percorso, Intestazione(reynolds));

        int scritti = 0;
        foreach (string riga in comandi.Where(riga => riga.StartsWith("ASEQ")))
        {
            double[] valori = [.. riga.Split(' ').Skip(1).Select(numero => double.Parse(numero, CultureInfo.InvariantCulture))];
            int passi = (int)Math.Round(Math.Abs(valori[1] - valori[0]) / valori[2]);
            for (int i = 0; i <= passi; i++)
            {
                if (modo == "rotto" && scritti == 4) return 157;
                if (modo == "fermo" && scritti == 5) Thread.Sleep(60_000);
                double alfa = valori[0] + i * valori[2] * Math.Sign(valori[1] - valori[0]), cl = 0.1 * (alfa + 1.0);
                File.AppendAllText(percorso, string.Format(CultureInfo.InvariantCulture, " {0,7:0.000}{1,9:0.0000}{2,10:0.00000}{3,10:0.00000}{4,9:0.0000}{5,8:0.0000}{6,8:0.0000}\r\n",
                    alfa, cl, 0.006 * Math.Pow(1e6 / reynolds, 0.15) + 0.01 * cl * cl, 0.001, -0.02, 0.5, 0.6));
                scritti++;
            }
        }
        return 0;
    }

    #endregion

    #region XFOIL vero, solo su richiesta

    /// <summary>Polare vera di un profilo: stampa sintesi e diario.</summary>
    public static void EseguiVero(Esito esito, string cartellaXfoil, string cartellaLavoro, string fileProfilo)
    {
        Esito.Titolo("XFOIL VERO");
        string? programma = EsecutoreXfoil.Trova(cartellaXfoil);
        esito.Verifica("xfoil.exe trovato", programma is not null, programma ?? cartellaXfoil);
        if (programma is null) return;

        Stopwatch orologio = Stopwatch.StartNew();
        RichiestaPolareProfilo richiesta = new(new ImportatoreProfiloAerodinamico().ImportaDaFile(fileProfilo), [1e6, 2e6, 3e6], 9.0, -6.0, 18.0, 0.5);
        EsitoPolariProfilo risultato = EsecutoreXfoil.Calcola(richiesta, programma, cartellaLavoro);
        foreach (string riga in risultato.Diario) Console.WriteLine($"  {riga}");
        foreach (PolareProfilo polare in risultato.Polari)
            Console.WriteLine(FormattableString.Invariant($"  {polare}: cl max {polare.ClMassimo.Cl:0.000} a {polare.ClMassimo.AlfaGradi:0.0} gradi (stallo {polare.StalloRaggiunto}), cd min {polare.CdMinimo.Cd:0.00000}, cl/cd max {polare.EfficienzaMassima.Efficienza:0.0}, alfa0 {polare.AlfaPortanzaNulla:0.00}, pendenza {polare.PendenzaPortanza:0.0000}"));
        esito.Verifica("una polare per Reynolds", risultato is { Completo: true, Polari.Count: 3 }, $"{orologio.Elapsed.TotalSeconds:0.0} s");
    }

    #endregion
}
