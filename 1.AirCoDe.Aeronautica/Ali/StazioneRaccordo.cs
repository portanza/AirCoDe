namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Dove il raccordo di Karman lascia l'ala: sulla prima centina, se la giunzione con il corpo le lascia posto.
/// </summary>
/// <remarks>
/// Stazione: distanza in metri lungo l'apertura, sullo stesso zero dei dati. Minima: la piu interna che il raccordo ammette.
/// TroppoVicina: la prima centina sta piu dentro di Minima, e il raccordo si allarga del suo raggio come senza centina.
/// </remarks>
public readonly record struct StazioneRaccordo(double Stazione, double Minima, bool TroppoVicina)
{
    /// <summary>Spazio minimo fra il punto piu sporgente della giunzione e la prima centina, in frazione del raggio.</summary>
    private const double SpazioMinimo = 0.25;

    /// <summary>
    /// Sceglie la stazione. Un solo posto decide dove comincia la semiala vera: la stazione di radice della definizione d'ala.
    /// </summary>
    /// <remarks>
    /// Input, in metri: punto piu sporgente della giunzione, raggio del raccordo, prima centina (null se l'ala non la dice).
    /// Output: la prima centina, o giunzione + raggio se manca o se e troppo vicina al corpo.
    /// </remarks>
    public static StazioneRaccordo Scegli(double giunzione, double raggio, double? primaCentina)
    {
        double minima = giunzione + SpazioMinimo * raggio;
        return primaCentina is not double centina ? new(giunzione + raggio, minima, false)
            : centina >= minima ? new(centina, minima, false)
            : new(giunzione + raggio, minima, true);
    }
}
