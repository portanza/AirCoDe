using System.Diagnostics;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Esito dell'esecuzione di uno script OpenVSP.
/// </summary>
/// <remarks>Riuscita: true se il processo e terminato con codice 0 entro il tempo. Uscita: testo stampato.</remarks>
public sealed record EsitoVspScript(bool Riuscita, int CodiceUscita, string Uscita);

/// <summary>
/// Esegue uno script con vspscript.exe, il programma a riga di comando di OpenVSP.
/// </summary>
/// <remarks>
/// Input: cartella di installazione di OpenVSP, percorso dello script, tempo massimo.
/// Output: <see cref="EsitoVspScript"/>. Comando: vspscript -script file.vspscript
/// (Rob McDonald, gruppo openvsp). Non apre finestre: OpenVSP resta un prerequisito che
/// l'utente installa, AirCoDe non lo ridistribuisce (licenza NOSA 1.3).
/// </remarks>
public static class EsecutoreVspScript
{
    /// <summary>Nome del programma a riga di comando di OpenVSP su Windows.</summary>
    public const string NomeEseguibile = "vspscript.exe";

    /// <summary>
    /// Esegue lo script e aspetta che finisca.
    /// </summary>
    /// <remarks>
    /// Input: cartella che contiene vspscript.exe, script da eseguire, secondi massimi.
    /// Output: esito con il testo stampato da OpenVSP. La cartella di lavoro e quella dello
    /// script, cosi i percorsi relativi scritti nello script partono da li.
    /// </remarks>
    public static EsitoVspScript Esegui(string cartellaOpenVsp, string percorsoScript, int secondiMassimi = 120)
    {
        string eseguibile = Path.Combine(cartellaOpenVsp, NomeEseguibile);
        if (!File.Exists(eseguibile))
            return new EsitoVspScript(false, -1, $"{NomeEseguibile} non trovato in {cartellaOpenVsp}.");

        ProcessStartInfo avvio = new(eseguibile)
        {
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(percorsoScript)) ?? "",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        avvio.ArgumentList.Add("-script");
        avvio.ArgumentList.Add(percorsoScript);

        using Process processo = Process.Start(avvio)!;

        /* Le due uscite si leggono in parallelo: leggendone una sola, un'uscita lunga
           sull'altra riempirebbe il canale e il processo si bloccherebbe. */
        Task<string> uscita = processo.StandardOutput.ReadToEndAsync();
        Task<string> errori = processo.StandardError.ReadToEndAsync();

        if (!processo.WaitForExit(secondiMassimi * 1000))
        {
            processo.Kill(entireProcessTree: true);
            return new EsitoVspScript(false, -1, $"vspscript non ha finito entro {secondiMassimi} s ed e stato fermato.");
        }

        string testo = (uscita.Result + Environment.NewLine + errori.Result).Trim();
        return new EsitoVspScript(processo.ExitCode == 0, processo.ExitCode, testo);
    }
}
