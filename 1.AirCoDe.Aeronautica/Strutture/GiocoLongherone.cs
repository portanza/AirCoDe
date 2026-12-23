namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Esito di un controllo di gioco.
/// </summary>
public enum EsitoGioco
{
    /* Gioco almeno pari al minimo richiesto. */
    Ok = 0,
    /* Il pezzo ci sta, ma il gioco e sotto il minimo. */
    Warning = 1,
    /* Gioco nullo o negativo: il pezzo esce dal profilo o tocca un altro pezzo. */
    Error = 2,
}

/// <summary>
/// Gioco fra un longherone e il profilo (sopra e sotto) in una stazione di centina.
/// </summary>
/// <remarks>
/// Input: stazione, nome del longherone, giochi in metri.
/// Output: valore immutabile con l'esito del confronto con il gioco minimo.
/// Il controllo viene da AutoWing (wingcad, A. Khmad, licenza Apache 2.0,
/// core/calculations.py): gioco = materiale che resta fra il longherone e il profilo.
/// wingcad lo calcola solo alla radice e all'estremita con (spessore - diametro) / 2;
/// qui si misura sulla centina vera, sopra e sotto separatamente (il longherone puo non
/// essere centrato) e su tutta la larghezza del longherone, non solo sul suo asse.
/// </remarks>
public sealed record GiocoLongherone(
    /* Nome della centina in cui si misura, es. "Rib 03". */
    string Stazione,
    /* Nome del longherone. */
    string Longherone,
    /* Distanza minima fra il bordo alto del longherone e il dorso, in metri. */
    double GiocoSopra,
    /* Distanza minima fra il bordo basso del longherone e il ventre, in metri. */
    double GiocoSotto,
    EsitoGioco Esito)
{
    /// <summary>
    /// Classifica un gioco rispetto al minimo richiesto.
    /// </summary>
    /// <remarks>
    /// Input: gioco e minimo in metri. Output: Error se il gioco e nullo o negativo, Warning se
    /// e sotto il minimo, Ok altrimenti (le stesse tre classi di wingcad).
    /// </remarks>
    public static EsitoGioco Classifica(double gioco, double minimo)
        => gioco <= 0.0 ? EsitoGioco.Error
         : gioco < minimo ? EsitoGioco.Warning
         : EsitoGioco.Ok;

    /// <inheritdoc />
    public override string ToString()
        => $"{Stazione} - {Longherone}: top {GiocoSopra * 1000.0:0.##} mm, bottom {GiocoSotto * 1000.0:0.##} mm, {Esito}";
}
