namespace AirCoDe.Aeronautica.Geometria;

/// <summary>
/// Ricerca del posto di un valore fra stazioni crescenti, per le interpolazioni lineari lungo ala, corda e contorni.
/// </summary>
public static class Interpolazione
{
    #region Tratto e frazione fra stazioni crescenti

    /// <summary>
    /// Tratto che contiene un valore e quanto il valore e avanti in quel tratto.
    /// </summary>
    /// <remarks>
    /// Input: almeno due posizioni crescenti, valore. Output: indice della stazione prima del valore; frazione da 0 a 1 verso quella dopo.
    /// Fuori dalle stazioni si ferma alla prima o all'ultima. In un tratto di larghezza nulla la frazione e 0.
    /// </remarks>
    public static (int Tratto, double Frazione) Tratto(IReadOnlyList<double> posizioni, double valore) => Tratto(posizioni, static posizione => posizione, valore);

    /// <summary>Lo stesso, con la posizione di ogni stazione letta da un suo dato.</summary>
    public static (int Tratto, double Frazione) Tratto<T>(IReadOnlyList<T> stazioni, Func<T, double> posizione, double valore)
    {
        int tratto = 0;
        while (tratto < stazioni.Count - 2 && valore > posizione(stazioni[tratto + 1])) tratto++;
        double inizio = posizione(stazioni[tratto]), larghezza = posizione(stazioni[tratto + 1]) - inizio;
        return (tratto, larghezza > CostantiNumeriche.TolleranzaGeometrica ? Math.Clamp((valore - inizio) / larghezza, 0.0, 1.0) : 0.0);
    }

    #endregion
}
