namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>
/// Grandezze di una fusoliera ricavate dalle sue sezioni: ingombri, area frontale, snellezza, superficie bagnata.
/// </summary>
/// <remarks>
/// Input: prodotte da <see cref="Calcola"/>.
/// Output: valori in metri e metri quadrati. Sono quelle che servono alla resistenza di forma
/// della fusoliera (Raymer, "Aircraft Design: A Conceptual Approach", par. 12.5: fattore di forma
/// in funzione della snellezza f = l / d, con d diametro equivalente dell'area frontale massima,
/// d = sqrt(4 A_max / pi)). Valgono per le sezioni date: fra una sezione e l'altra la fusoliera
/// e approssimata a tronchi.
/// </remarks>
public sealed record CaratteristicheFusoliera(
    /* Lunghezza [m]. */
    double Lunghezza,
    /* Larghezza massima fra le sezioni [m]. */
    double LarghezzaMassima,
    /* Altezza massima fra le sezioni [m]. */
    double AltezzaMassima,
    /* Area frontale: la massima area di sezione [m2]. */
    double AreaFrontale,
    /* Stazione della sezione di area massima, dal naso [m]. */
    double StazioneAreaMassima,
    /* Diametro equivalente d = sqrt(4 A_max / pi) [m]. */
    double DiametroEquivalente,
    /* Snellezza l / d. */
    double Snellezza,
    /* Superficie bagnata stimata dalle sezioni [m2]. */
    double SuperficieBagnataStimata)
{
    #region Ingombri, area frontale e superficie bagnata dalle sezioni

    /// <summary>
    /// Calcola le grandezze della fusoliera.
    /// </summary>
    /// <remarks>
    /// Input: fusoliera valida.
    /// Output: le caratteristiche. Superficie bagnata: somma dei tronchi fra sezioni successive,
    ///   S_i = (P_i + P_i+1) / 2 * sqrt(dx^2 + dr^2),   dr = (P_i+1 - P_i) / (2 pi),   dx = distanza fra le due stazioni,
    /// cioe la superficie laterale di un tronco di cono con i perimetri P delle due sezioni
    /// (esatta per sezioni circolari: con P = 2 pi r e la formula pi (r1 + r2) apotema).
    /// E una stima: OpenVSP calcola la sua (Comp_Swet di ParasiteDrag) sulla superficie che
    /// interpola le sezioni.
    /// </remarks>
    public static CaratteristicheFusoliera Calcola(DefinizioneFusoliera fusoliera)
    {
        IReadOnlyList<SezioneFusoliera> sezioni = fusoliera.Sezioni;
        SezioneFusoliera massima = sezioni.MaxBy(sezione => sezione.Area)!;
        double areaFrontale = massima.Area;
        double diametro = Math.Sqrt(4.0 * areaFrontale / Math.PI);

        double bagnata = 0.0;
        for (int i = 1; i < sezioni.Count; i++)
        {
            double perimetroPrecedente = sezioni[i - 1].Perimetro, perimetro = sezioni[i].Perimetro;
            double distanza = sezioni[i].Stazione - sezioni[i - 1].Stazione;
            double differenzaRaggi = (perimetro - perimetroPrecedente) / (2.0 * Math.PI);
            bagnata += (perimetroPrecedente + perimetro) / 2.0 * Math.Sqrt(distanza * distanza + differenzaRaggi * differenzaRaggi);
        }

        return new CaratteristicheFusoliera(
            fusoliera.Lunghezza,
            sezioni.Max(sezione => sezione.Larghezza),
            sezioni.Max(sezione => sezione.Altezza),
            areaFrontale,
            massima.Stazione,
            diametro,
            diametro > 0.0 ? fusoliera.Lunghezza / diametro : double.PositiveInfinity,
            bagnata);
    }

    #endregion

    /// <summary>Riassunto leggibile.</summary>
    public override string ToString()
        => $"L {Lunghezza:0.###} m, max width {LarghezzaMassima:0.###} m, max height {AltezzaMassima:0.###} m, frontal area {AreaFrontale:0.####} m2 at x {StazioneAreaMassima:0.###} m, "
           + $"d_eq {DiametroEquivalente:0.###} m, L/d {Snellezza:0.##}, Swet ~ {SuperficieBagnataStimata:0.###} m2";
}
