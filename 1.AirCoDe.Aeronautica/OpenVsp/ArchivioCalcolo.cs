using System.Security.Cryptography;
using System.Text;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Ultimo calcolo riuscito, salvato accanto ai file di VSPAERO: riaprendo Rhino si ritrova senza rifarlo.
/// </summary>
/// <remarks>
/// Input: percorso del file, chiave che identifica gli ingressi del calcolo, testo stampato da OpenVSP.
/// Output: il testo, solo se la chiave e la stessa; altrimenti null. Prima riga = impronta della chiave
/// (SHA-256), poi il testo, ed eventualmente quello del .polar. Il file contiene un calcolo solo: quello nuovo prende il posto del vecchio.
/// Un problema di disco non ferma nulla: il calcolo si puo sempre rifare.
/// </remarks>
public static class ArchivioCalcolo
{
    #region Salvataggio e rilettura del calcolo

    /// <summary>Salva il testo di un calcolo riuscito. Output: vero se il file e stato scritto.</summary>
    /// <remarks>Scrive un file provvisorio e poi lo rinomina: chi legge non trova mai un file a meta.</remarks>
    public static bool Salva(string percorso, string chiave, string testo)
    {
        string provvisorio = $"{percorso}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(provvisorio, Impronta(chiave) + "\n" + testo);
            File.Move(provvisorio, percorso, overwrite: true);
            return true;
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { File.Delete(provvisorio); }
            catch (Exception altra) when (altra is IOException or UnauthorizedAccessException or NotSupportedException) { }
            return false;
        }
    }

    /// <summary>Il testo salvato per questa chiave; null se manca, se e di altri ingressi o se non si legge.</summary>
    public static string? Leggi(string percorso, string chiave)
    {
        try
        {
            if (!File.Exists(percorso)) return null;
            using StreamReader lettore = new(percorso);
            return lettore.ReadLine() == Impronta(chiave) ? lettore.ReadToEnd() : null;
        }
        catch (Exception eccezione) when (eccezione is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    #endregion

    #region Calcolo ripreso dall'archivio, o eseguito e salvato

    /// <summary>Separa il testo stampato da quello del file letto: un carattere che OpenVSP non stampa.</summary>
    private const char Separatore = '\f';

    /// <summary>
    /// Il risultato salvato per questi ingressi; se non c'e, esegue il calcolo e lo salva.
    /// </summary>
    /// <remarks>
    /// Input: percorso del file, chiave degli ingressi, controllo che il risultato sia completo, calcolo da eseguire. Output: esito.
    /// Si salva solo un risultato riuscito e completo: uno con pezzi mancanti si puo rifare riaprendo Rhino.
    /// </remarks>
    public static EsitoVspScript RiprendiOEsegui(string percorso, string chiave, Func<EsitoVspScript, bool> completo, Func<EsitoVspScript> esegui)
    {
        if (Leggi(percorso, chiave) is string salvato)
        {
            string[] testi = salvato.Split(Separatore, 2);
            return new EsitoVspScript(true, 0, testi[0]) { FileLetto = testi.ElementAtOrDefault(1), Riletto = true };
        }
        EsitoVspScript esito = esegui();
        if (esito.Riuscita && completo(esito))
            Salva(percorso, chiave, esito.FileLetto is null ? esito.Uscita : esito.Uscita + Separatore + esito.FileLetto);
        return esito;
    }

    #endregion

    /// <summary>Impronta SHA-256 della chiave, in esadecimale: una riga sola, qualunque sia la chiave.</summary>
    private static string Impronta(string chiave) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chiave)));
}
