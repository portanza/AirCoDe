using System.Globalization;
using System.Runtime.CompilerServices;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>
/// Prova di regressione: un volo registrato. Le uscite vere di VSPAERO di una virata a 30 gradi stanno in Riferimenti; ACD le rilegge,
/// cerca di nuovo l'assetto e ogni numero deve restare quello di prima.
/// </summary>
/// <remarks>
/// VSPAERO non serve, quindi la prova dura un attimo e gira a ogni commit. Se un numero cambia di proposito, --aggiorna-riferimenti
/// riscrive Riferimenti/virata-valori.txt: la differenza si vede nel commit, valore per valore.
/// </remarks>
internal static class ProveRegressione
{
    private const double TolleranzaRelativa = 1e-6, TolleranzaAssoluta = 1e-6;

    /// <summary>Cartella dei riferimenti, accanto a questo sorgente.</summary>
    private static string Cartella([CallerFilePath] string sorgente = "") => Path.Combine(Path.GetDirectoryName(sorgente)!, "Riferimenti");

    public static void Esegui(Esito esito, bool aggiorna = false)
    {
        Esito.Titolo("Regressione: virata a 30 gradi registrata con VSPAERO");
        string file = Path.Combine(Cartella(), "virata-valori.txt");
        List<(string Nome, double Valore)> ora = Volo();

        if (aggiorna)
        {
            File.WriteAllLines(file, ora.Select(voce => FormattableString.Invariant($"{voce.Nome};{voce.Valore:R}")));
            Console.WriteLine($"  Riscritto {file}: {ora.Count} valori.");
            return;
        }

        Dictionary<string, double> prima = File.ReadAllLines(file).Select(riga => riga.Split(';')).ToDictionary(campi => campi[0], campi => double.Parse(campi[1], CultureInfo.InvariantCulture));
        string[] diversi = [.. ora.Where(voce => !prima.TryGetValue(voce.Nome, out double atteso) || !(Math.Abs(voce.Valore - atteso) <= TolleranzaAssoluta + TolleranzaRelativa * Math.Abs(atteso)))
            .Select(voce => $"{voce.Nome}: {(prima.TryGetValue(voce.Nome, out double atteso) ? atteso.ToString("G7") : "manca")} -> {voce.Valore:G7}"), .. prima.Keys.Except(ora.Select(voce => voce.Nome)).Select(nome => $"{nome}: sparito")];
        esito.Verifica($"{prima.Count} valori uguali a quelli registrati", diversi.Length == 0, diversi.Length == 0 ? "nessuna differenza" : string.Join(" | ", diversi));
    }

    /// <summary>Rifa tutto il percorso di ACD (dalla lettura di VSPAERO all'assetto) e ne elenca i numeri.</summary>
    private static List<(string Nome, double Valore)> Volo()
    {
        /* Lo stesso velivolo con cui sono state registrate le uscite: ProveVspAeroVero, caso "virata". */
        const string profilo = "profilo.dat";
        SuperficieMobile Mobile(string nome, TipoSuperficieMobile tipo, double inizio, double larghezza) => new(nome, tipo, inizio, larghezza, 0.75, 0.75, 0.015, 0);
        DefinizioneAla[] superfici =
        [
            new("Wing", 1.72, 0, profilo, 0.25, [new TrattoAla(6.75, 0.58, -2, 0.25, 0, 0, profilo), new TrattoAla(0.28, 0.18, 37.33, 0.25, 0, 0, profilo)], new Punto3D(2.54, 0, 0), 1.0, true, 0, [Mobile("Aileron", TipoSuperficieMobile.Aileron, 0.6, 0.35)]),
            new("Horizontal Tail", 0.88, 0, profilo, 0.25, [new TrattoAla(1.39, 0.45, 0, 0.25, 0, 0, profilo)], new Punto3D(7.251, 0, 1.5), 0, true, 0, [Mobile("Elevator", TipoSuperficieMobile.Elevator, 0, 1)]),
            new("Vertical Tail", 1.0, 0, profilo, 0.25, [new TrattoAla(1.3, 0.73, 0, 0.25, 0, 0, profilo)], new Punto3D(6.2, 0, 0.2), 0, false, 90, [Mobile("Rudder", TipoSuperficieMobile.Rudder, 0, 1)]),
        ];
        VelivoloDaEquilibrare velivolo = new(RiferimentiVspAero.Da(superfici[0], new Punto3D(2.836, 0, 0)), new CorrenteAsintotica(36.3, 1.225), 530, "Aileron", "Elevator", "Rudder");

        int numero = 0;
        DerivateStabilitaVspAero? ultime = null;
        string uscita = "";
        DerivateStabilitaVspAero? Registrato(AssettoVolo assetto)
        {
            uscita = File.ReadAllText(Path.Combine(Cartella(), $"virata-{Math.Min(++numero, 3)}.txt"));
            return ultime = DerivateStabilitaVspAero.Leggi(uscita)?.SenzaRumore(velivolo.Riferimenti, assetto.Velocita, assetto.IncidenzaGradi, assetto.DerapataGradi, ["Aileron", "Rudder"])
                .ConStrisce(LettoreUscitaVspAero.Leggi(uscita), velivolo.Riferimenti.Sref, assetto.IncidenzaGradi, assetto.DerapataGradi);
        }
        AssettoTrovato trovato = SolutoreAssetto.Cerca(new AssettoVolo(36.3, 0, 0, 30), velivolo, Registrato).Trovato ?? throw new InvalidOperationException("Assetto non trovato.");

        List<(string Nome, double Valore)> valori =
        [
            ("calcoli", trovato.Calcoli), ("incidenza", trovato.Assetto.IncidenzaGradi), ("beccheggio", trovato.Assetto.BeccheggioGradi), ("alettone", trovato.Assetto.AlettoneGradi),
            ("equilibratore", trovato.Assetto.EquilibratoreGradi), ("timone", trovato.Assetto.TimoneGradi), ("rampa", trovato.Bilancio.RampaGradi),
            ("a radiale", trovato.Bilancio.Accelerazioni.Radiale), ("a tangenziale", trovato.Bilancio.Accelerazioni.Tangenziale), ("residuo Y", trovato.Bilancio.Residuo.Y), ("R", trovato.Bilancio.Risultante),
        ];
        valori.AddRange(ultime!.Valori.Where(voce => double.IsFinite(voce.Value)).OrderBy(voce => voce.Key, StringComparer.Ordinal).Select(voce => (voce.Key, voce.Value)));

        /* Le forze e i momenti di ogni superficie (dalle strisce) e l'effetto della rotazione. */
        RisultatoCaricoApertura carico = LettoreUscitaVspAero.Leggi(uscita)!;
        double pressione = 0.5 * 1.225 * 36.3 * 36.3;
        IReadOnlyList<RisultatoCaricoApertura> parti = carico.PerSuperficie(superfici)!;
        for (int k = 0; k < superfici.Length; k++)
        {
            Vettore3D forza = parti[k].Risultante(pressione)!.Value, momento = parti[k].Momento(pressione)!.Value;
            valori.AddRange([($"{superfici[k].Nome} Fx", forza.X), ($"{superfici[k].Nome} Fy", forza.Y), ($"{superfici[k].Nome} Fz", forza.Z), ($"{superfici[k].Nome} Mx", momento.X), ($"{superfici[k].Nome} My", momento.Y), ($"{superfici[k].Nome} Mz", momento.Z)]);
        }
        return valori;
    }
}
