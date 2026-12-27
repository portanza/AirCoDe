using System.Security.Cryptography;
using System.Text;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Un calcolo OpenVSP per volta sugli stessi file, e file separati per i calcoli che girano insieme.
/// </summary>
/// <remarks>
/// Due componenti uguali con la stessa cartella di lavoro (quella predefinita, per esempio) scrivono file
/// con lo stesso nome: insieme mescolerebbero i risultati. Il blocco e un file vuoto nella cartella
/// temporanea, uno per modello, aperto in esclusiva per tutto il calcolo: vale fra componenti, fra
/// documenti e fra due Rhino aperti, e se Rhino si chiude Windows lo libera da solo.
/// </remarks>
public static class CartellaEsclusiva
{
    #region File separati per i calcoli che girano insieme

    /// <summary>
    /// Percorso del modello di una parte di un calcolo diviso: stesso nome, in una cartella sua accanto al modello intero.
    /// </summary>
    /// <remarks>
    /// Input: percorso del modello intero (.vsp3), numero della parte da 0. Output: "modello_1/modello.vsp3", "modello_2/modello.vsp3"...
    /// Perche una cartella e non un nome: preparando un calcolo OpenVSP cancella nella cartella tutti i file .tag delle superfici mobili il cui nome
    /// COMINCIA come il suo. Con "modello" e "modello_1" insieme, il primo toglieva i file al secondo e VSPAERO si fermava ("Could not load ... tag
    /// file") senza un codice di errore: 3, 2 e 4 calcoli caduti su 5; con le cartelle nessuno (vspscript 3.57.1, 27 dic 2026).
    /// </remarks>
    public static string ModelloDiParte(string percorsoModello, int parte)
        => Path.Combine($"{Path.ChangeExtension(percorsoModello, null)}_{parte + 1}", Path.GetFileName(percorsoModello));

    #endregion

    #region Attesa di un file usato da un altro programma

    /// <summary>Codice di Windows "il file e usato da un altro processo".</summary>
    private const int FileInUso = unchecked((int)0x80070020);

    /// <summary>Intervallo fra due tentativi [ms].</summary>
    private const int PassoControllo = 100;

    #endregion

    #region Riserva dei file del modello

    /// <summary>
    /// Aspetta che nessun altro usi i file del modello e li riserva.
    /// </summary>
    /// <remarks>
    /// Input: percorso del modello (.vsp3), gettone di annullamento. Output: la riserva, da chiudere a
    /// calcolo finito. Lancia OperationCanceledException se annullato.
    /// </remarks>
    public static IDisposable Riserva(string percorsoModello, CancellationToken annullamento)
    {
        /* Windows non distingue maiuscole e minuscole nei percorsi. */
        byte[] impronta = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(percorsoModello).ToUpperInvariant()));
        string cartella = Path.Combine(Path.GetTempPath(), "AirCoDe", "Blocchi");
        Directory.CreateDirectory(cartella);
        string blocco = Path.Combine(cartella, Convert.ToHexString(impronta)[..32] + ".lock");

        while (true)
        {
            annullamento.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(blocco, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1);
            }
            catch (IOException eccezione) when (eccezione.HResult == FileInUso)
            {
                annullamento.WaitHandle.WaitOne(PassoControllo);
            }
        }
    }

    #endregion

    #region Cancellazione di un file ancora aperto

    /// <summary>
    /// Cancella un file, aspettando fino a 3 s se un programma appena chiuso lo tiene ancora aperto.
    /// </summary>
    public static void Elimina(string percorso)
    {
        for (int tentativi = 30; ; tentativi--)
        {
            try
            {
                File.Delete(percorso);
                return;
            }
            catch (IOException eccezione) when (eccezione.HResult == FileInUso && tentativi > 0)
            {
                Thread.Sleep(PassoControllo);
            }
        }
    }

    #endregion
}
