namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Dove mettere centine e ordinate quando se ne sceglie il numero.
/// </summary>
/// <remarks>
/// Solo aritmetica, senza geometria Rhino: i costruttori la usano per i piani di taglio.
/// </remarks>
public static class RipartizioneStruttura
{
    #region Campate fra le centine di una semiala

    /// <summary>
    /// Campate di ogni tratto di una semiala, dato il numero totale di centine.
    /// </summary>
    /// <remarks>
    /// Input: centine della semiala, radice ed estremita comprese; lunghezza di ogni tratto.
    /// Output: campate per tratto (somma = centine - 1), almeno una per tratto: su ogni sezione
    /// dell'ala c'e sempre una centina. Se le centine chieste sono meno delle sezioni si usa il minimo.
    /// Ogni campata in piu va al tratto che in quel momento ha le campate piu larghe: e la
    /// ripartizione con la campata massima piu piccola possibile.
    /// </remarks>
    public static int[] CampatePerTratto(int centine, IReadOnlyList<double> lunghezze)
    {
        int[] campate = [.. lunghezze.Select(_ => 1)];

        for (int rimaste = centine - 1 - campate.Length; rimaste > 0; rimaste--)
        {
            int piuLargo = Enumerable.Range(0, campate.Length).MaxBy(i => lunghezze[i] / campate[i]);
            campate[piuLargo]++;
        }

        return campate;
    }

    #endregion

    #region Posizione delle ordinate lungo la fusoliera

    /// <summary>
    /// Distanza dal naso del piano medio di ogni ordinata, a passo costante.
    /// </summary>
    /// <remarks>
    /// Input: lunghezza della fusoliera, numero di ordinate (almeno 1), spessore, estremi aperti
    /// (la superficie finisce con un bordo libero) o chiusi (a punta). Stessa unita per le lunghezze.
    /// Output: le distanze, crescenti. A un estremo aperto la prima, o l'ultima, ordinata lo chiude e
    /// sta tutta dentro (piano medio a mezzo spessore dal bordo); a un estremo chiuso non c'e
    /// ordinata, e la piu vicina ne dista un passo. Una sola ordinata sta a meta fusoliera.
    /// </remarks>
    public static double[] Ordinate(double lunghezza, int numero, double spessore, bool nasoAperto, bool codaAperta)
    {
        numero = Math.Max(1, numero);
        if (numero == 1)
            return [0.5 * lunghezza];

        double inizio = nasoAperto ? 0.5 * spessore : 0.0;
        double fine = lunghezza - (codaAperta ? 0.5 * spessore : 0.0);
        int salto = nasoAperto ? 0 : 1;
        int passi = numero - 1 + salto + (codaAperta ? 0 : 1);

        return [.. Enumerable.Range(0, numero).Select(i => inizio + (fine - inizio) * (i + salto) / passi)];
    }

    #endregion
}
