namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Forma della sezione di un longherone.
/// </summary>
/// <remarks>
/// I nomi sono in inglese perche compaiono nel menu dell'ingresso Section di GH2.
/// </remarks>
public enum SezioneLongherone
{
    /* Listello pieno rettangolare (larghezza lungo la corda, altezza nello spessore). */
    Rectangle = 0,
    /* Tubo tondo (carbonio, alluminio) o tondino pieno se la parete e zero. */
    Tube = 1,
}

/// <summary>
/// Un longherone dritto su ogni tratto, con la posizione data in frazione di corda.
/// </summary>
/// <remarks>
/// Input: nome, posizione in frazione di corda (una per tutte le sezioni, oppure una per
/// sezione), forma e misure della sezione in metri, materiale.
/// Output: valore immutabile; la geometria la costruisce il progetto Geometria.
/// L'idea di dare la posizione in frazione di corda alla radice e all'estremita, e di tenere
/// l'asse a meta dello spessore del profilo, viene da AutoWing (wingcad, A. Khmad, licenza
/// Apache 2.0: core/structure.py e core/geometry.py). Qui vale per ogni sezione dell'ala a
/// tratti, non solo per radice ed estremita.
/// Le misure sono quelle della sezione PERPENDICOLARE all'asse del longherone, cioe quelle
/// del listello o del tubo che si compra.
/// </remarks>
public sealed record Longherone(
    string Nome,
    /* x/c dell'asse: 1 valore (tutte le sezioni) oppure uno per sezione, dalla radice. */
    IReadOnlyList<double> PosizioniCorda,
    SezioneLongherone Sezione,
    /* Rettangolo: larghezza lungo la corda. Tubo: diametro esterno. In metri. */
    double Larghezza,
    /* Rettangolo: altezza nel verso dello spessore. Tubo: non usata. In metri. */
    double Altezza,
    /* Tubo: spessore di parete, 0 = tondino pieno. Rettangolo: non usato. In metri. */
    double SpessoreParete,
    Materiale Materiale)
{
    #region Lettura

    /// <summary>Posizione in frazione di corda alla sezione indicata (0 = radice).</summary>
    public double PosizioneCorda(int indiceSezione)
        => PosizioniCorda.Count == 1 ? PosizioniCorda[0] : PosizioniCorda[indiceSezione];

    /// <summary>Altezza effettiva della sezione: per il tubo e il diametro.</summary>
    public double AltezzaEffettiva => Sezione == SezioneLongherone.Tube ? Larghezza : Altezza;

    #endregion

    #region Controlli

    /// <summary>
    /// Elenca i problemi del longherone per un'ala con il numero di sezioni dato.
    /// </summary>
    /// <remarks>Input: numero di sezioni dell'ala. Output: messaggi, lista vuota se va bene.</remarks>
    public IReadOnlyList<string> Valida(int numeroSezioni)
    {
        List<string> problemi = [.. Materiale.Valida()];

        if (PosizioniCorda.Count != 1 && PosizioniCorda.Count != numeroSezioni)
            problemi.Add($"{Nome}: servono 1 posizione in corda oppure {numeroSezioni} (una per sezione); ne sono arrivate {PosizioniCorda.Count}.");

        if (PosizioniCorda.Any(posizione => !(posizione > 0.0 && posizione < 1.0)))
            problemi.Add($"{Nome}: la posizione in corda deve stare fra 0 e 1 (bordi esclusi).");

        if (!(Larghezza > 0.0))
            problemi.Add($"{Nome}: la larghezza (o il diametro) deve essere positiva.");

        if (Sezione == SezioneLongherone.Rectangle && !(Altezza > 0.0))
            problemi.Add($"{Nome}: l'altezza deve essere positiva.");

        if (Sezione == SezioneLongherone.Tube && (SpessoreParete < 0.0 || 2.0 * SpessoreParete >= Larghezza))
            problemi.Add($"{Nome}: lo spessore di parete deve stare fra 0 (tondino pieno) e meta del diametro.");

        return problemi;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString()
        => Sezione == SezioneLongherone.Tube
            ? $"Spar {Nome}: tube D {Larghezza * 1000.0:0.##} mm, wall {SpessoreParete * 1000.0:0.##} mm, {Materiale.Nome}"
            : $"Spar {Nome}: {Larghezza * 1000.0:0.##} x {Altezza * 1000.0:0.##} mm, {Materiale.Nome}";
}
