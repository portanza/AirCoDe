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
    /// Input: cartella che contiene vspscript.exe, script da eseguire, secondi massimi, gettone di
    /// annullamento. Output: esito con il testo stampato da OpenVSP. La cartella di lavoro e quella
    /// dello script, cosi i percorsi relativi scritti nello script partono da li.
    /// Con l'annullamento chiude vspscript e il vspaero che ha avviato, e lancia
    /// OperationCanceledException (<see cref="EsecutoreProcesso"/>).
    /// </remarks>
    public static EsitoVspScript Esegui(string cartellaOpenVsp, string percorsoScript, int secondiMassimi = 120,
        CancellationToken annullamento = default)
    {
        string eseguibile = Path.Combine(cartellaOpenVsp, NomeEseguibile);
        if (!File.Exists(eseguibile))
            return new EsitoVspScript(false, -1, $"{NomeEseguibile} non trovato in {cartellaOpenVsp}.");

        return EsecutoreProcesso.Esegui(eseguibile, ["-script", percorsoScript],
            Path.GetDirectoryName(Path.GetFullPath(percorsoScript)) ?? "", secondiMassimi, annullamento);
    }
}
