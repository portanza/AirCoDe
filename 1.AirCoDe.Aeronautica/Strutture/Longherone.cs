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
    /* Due solette e un'anima al centro. */
    I = 2,
    /* Due solette e un'anima sul lato del bordo d'entrata. */
    C = 3,
    /* Una soletta sul dorso e un'anima al centro. */
    T = 4,
    /* Cassone: due solette e due anime ai lati. */
    Box = 5,
    /* Come C, con l'anima sul lato del bordo d'uscita: il longherone secondario davanti a una cerniera. */
    CAft = 6,
}

/// <summary>Parte di un longherone: listello intero, soletta o anima.</summary>
public enum ParteLongherone { Intero, Soletta, Anima }

/// <summary>
/// Un rettangolo della sezione, in metri: X lungo la corda verso il bordo d'uscita, Y verso il dorso,
/// origine al centro della sezione.
/// </summary>
public readonly record struct RettangoloSezione(ParteLongherone Parte, double X0, double X1, double Y0, double Y1);

/// <summary>
/// Un longherone dritto su ogni tratto, con la posizione data in frazione di corda.
/// </summary>
/// <remarks>
/// Input: nome, posizione in frazione di corda (una per tutte le sezioni, oppure una per
/// sezione), forma e misure della sezione in metri, materiali.
/// Output: valore immutabile; la geometria la costruisce il progetto Geometria.
/// L'idea di dare la posizione in frazione di corda alla radice e all'estremita, e di tenere
/// l'asse a meta dello spessore del profilo, viene da AutoWing (wingcad, A. Khmad, licenza
/// Apache 2.0: core/structure.py e core/geometry.py). Qui vale per ogni sezione dell'ala a
/// tratti, non solo per radice ed estremita.
/// Le misure sono quelle della sezione PERPENDICOLARE all'asse del longherone, cioe quelle
/// del listello o del tubo che si compra.
/// Altezza 0 = tutto lo spessore del profilo: l'altezza cambia lungo l'apertura e le solette
/// stanno contro dorso e ventre, come nei longheroni degli alianti.
/// </remarks>
public sealed record Longherone(
    string Nome,
    /* x/c dell'asse: 1 valore (tutte le sezioni) oppure uno per sezione, dalla radice. */
    IReadOnlyList<double> PosizioniCorda,
    SezioneLongherone Sezione,
    /* Larghezza lungo la corda (delle solette, se ci sono). Tubo: diametro esterno. In metri. */
    double Larghezza,
    /* Altezza nel verso dello spessore, 0 = quella del profilo. Tubo: non usata. In metri. */
    double Altezza,
    /* Tubo: spessore di parete, 0 = tondino pieno. Altre forme: non usato. In metri. */
    double SpessoreParete,
    Materiale Materiale,
    /* I, C, T, cassone: spessore di ogni anima, lungo la corda. In metri. */
    double SpessoreAnima = 0.0,
    /* I, C, T, cassone: spessore di ogni soletta, nel verso dell'altezza. In metri. */
    double SpessoreSoletta = 0.0,
    /* Materiale delle anime; null = quello del longherone. */
    Materiale? MaterialeAnima = null)
{
    /// <summary>Parte massima dell'altezza lasciata alle solette dove il profilo e sottile (verso l'estremita).</summary>
    private const double FrazioneMassimaSolette = 0.8;

    #region Posizione in corda, forma e altezza della sezione

    /// <summary>Posizione in frazione di corda alla sezione indicata (0 = radice).</summary>
    public double PosizioneCorda(int indiceSezione)
        => PosizioniCorda.Count == 1 ? PosizioniCorda[0] : PosizioniCorda[indiceSezione];

    /// <summary>Vero se la sezione e fatta di solette e anime.</summary>
    public bool Composto => Sezione is SezioneLongherone.I or SezioneLongherone.C or SezioneLongherone.CAft or SezioneLongherone.T or SezioneLongherone.Box;

    /// <summary>Vero se l'altezza segue lo spessore del profilo.</summary>
    public bool AltezzaDalProfilo => Sezione != SezioneLongherone.Tube && Altezza == 0.0;

    /// <summary>Quante solette ha la sezione: una sola per la T, due per le altre forme.</summary>
    private int NumeroSolette => Sezione == SezioneLongherone.T ? 1 : 2;

    #endregion

    #region Rettangoli e contorno della sezione

    /// <summary>
    /// Spessore delle solette dove il longherone e alto cosi.
    /// </summary>
    /// <remarks>
    /// Quello chiesto, ma le solette insieme non superano <see cref="FrazioneMassimaSolette"/> dell'altezza:
    /// verso l'estremita dell'ala il profilo puo essere piu sottile delle due solette.
    /// </remarks>
    public double SolettaPer(double altezza) => Math.Min(SpessoreSoletta, FrazioneMassimaSolette * altezza / NumeroSolette);

    /// <summary>
    /// I rettangoli che compongono la sezione, per un'altezza data; per il tubo nessuno.
    /// </summary>
    /// <remarks>
    /// Input: altezza della sezione e spessore delle solette in metri (<see cref="SolettaPer"/>). Output: solette e anime che si toccano senza sovrapporsi:
    /// l'anima sta fra le solette, sulla T arriva fino al ventre. Numero e ordine dei rettangoli dipendono solo dalla
    /// forma: due altezze diverse danno rettangoli corrispondenti, da unire con facce rigate.
    /// </remarks>
    public IReadOnlyList<RettangoloSezione> Rettangoli(double altezza, double soletta)
    {
        double x = 0.5 * Larghezza, y = 0.5 * altezza, anima = SpessoreAnima;
        if (Sezione == SezioneLongherone.Tube) return [];
        if (!Composto) return [new(ParteLongherone.Intero, -x, x, -y, y)];

        double sopra = y - soletta, sotto = NumeroSolette == 2 ? -y + soletta : -y;
        List<RettangoloSezione> rettangoli = [new(ParteLongherone.Soletta, -x, x, sopra, y)];
        if (NumeroSolette == 2)
            rettangoli.Add(new(ParteLongherone.Soletta, -x, x, -y, sotto));

        rettangoli.AddRange(Sezione switch
        {
            SezioneLongherone.C => [new(ParteLongherone.Anima, -x, -x + anima, sotto, sopra)],
            SezioneLongherone.CAft => [new(ParteLongherone.Anima, x - anima, x, sotto, sopra)],
            SezioneLongherone.Box => [new(ParteLongherone.Anima, -x, -x + anima, sotto, sopra), new(ParteLongherone.Anima, x - anima, x, sotto, sopra)],
            _ => (RettangoloSezione[])[new(ParteLongherone.Anima, -0.5 * anima, 0.5 * anima, sotto, sopra)],
        });
        return rettangoli;
    }

    /// <summary>
    /// Contorno esterno della sezione, da togliere alle centine: un poligono chiuso senza ripetere il primo punto.
    /// </summary>
    /// <remarks>
    /// Input: altezza, spessore delle solette e di quanto prolungare la sezione oltre dorso e ventre (0 = niente): serve quando il longherone e
    /// alto quanto il profilo e la centina va divisa in due. Output: vertici in senso antiorario; per il cassone il
    /// rettangolo esterno (dentro non c'e centina), per I, C e T la centina resta attorno all'anima. Per il tubo vuoto.
    /// </remarks>
    public IReadOnlyList<(double X, double Y)> Contorno(double altezza, double soletta, double sporgenza)
    {
        if (Sezione == SezioneLongherone.Tube) return [];

        double x = 0.5 * Larghezza, alto = 0.5 * altezza + sporgenza;
        if (Sezione is SezioneLongherone.Rectangle or SezioneLongherone.Box)
            return [(-x, -alto), (x, -alto), (x, alto), (-x, alto)];

        double sopra = 0.5 * altezza - soletta, sotto = -sopra;
        // Lati dell'anima lungo la corda: verso il bordo d'entrata e verso il bordo d'uscita.
        double inizioAnima = Sezione switch { SezioneLongherone.C => -x, SezioneLongherone.CAft => x - SpessoreAnima, _ => -0.5 * SpessoreAnima }, fineAnima = inizioAnima + SpessoreAnima;
        return Sezione switch
        {
            SezioneLongherone.C => [(-x, -alto), (x, -alto), (x, sotto), (fineAnima, sotto), (fineAnima, sopra), (x, sopra), (x, alto), (-x, alto)],
            SezioneLongherone.CAft => [(-x, -alto), (x, -alto), (x, alto), (-x, alto), (-x, sopra), (inizioAnima, sopra), (inizioAnima, sotto), (-x, sotto)],
            SezioneLongherone.T => [(inizioAnima, -alto), (fineAnima, -alto), (fineAnima, sopra), (x, sopra), (x, alto), (-x, alto), (-x, sopra), (inizioAnima, sopra)],
            _ => [(-x, -alto), (x, -alto), (x, sotto), (fineAnima, sotto), (fineAnima, sopra), (x, sopra), (x, alto), (-x, alto), (-x, sopra), (inizioAnima, sopra), (inizioAnima, sotto), (-x, sotto)],
        };
    }

    #endregion

    #region Controllo dei dati del longherone

    /// <summary>
    /// Elenca i problemi del longherone per un'ala con il numero di sezioni dato.
    /// </summary>
    /// <remarks>Input: numero di sezioni dell'ala. Output: messaggi, lista vuota se va bene.</remarks>
    public IReadOnlyList<string> Valida(int numeroSezioni)
    {
        List<string> problemi = [.. Materiale.Valida(), .. MaterialeAnima?.Valida() ?? []];

        if (PosizioniCorda.Count != 1 && PosizioniCorda.Count != numeroSezioni)
            problemi.Add($"{Nome}: servono 1 posizione in corda oppure {numeroSezioni} (una per sezione); ne sono arrivate {PosizioniCorda.Count}.");

        if (PosizioniCorda.Any(posizione => !(posizione > 0.0 && posizione < 1.0)))
            problemi.Add($"{Nome}: la posizione in corda deve stare fra 0 e 1 (bordi esclusi).");

        if (!(Larghezza > 0.0))
            problemi.Add($"{Nome}: la larghezza (o il diametro) deve essere positiva.");

        if (Sezione != SezioneLongherone.Tube && !(Altezza >= 0.0))
            problemi.Add($"{Nome}: l'altezza non puo essere negativa (0 = tutto lo spessore del profilo).");

        if (Sezione == SezioneLongherone.Tube && (SpessoreParete < 0.0 || 2.0 * SpessoreParete >= Larghezza))
            problemi.Add($"{Nome}: lo spessore di parete deve stare fra 0 (tondino pieno) e meta del diametro.");

        if (Composto)
        {
            int anime = Sezione == SezioneLongherone.Box ? 2 : 1;
            if (!(SpessoreAnima > 0.0) || !(anime * SpessoreAnima < Larghezza))
                problemi.Add($"{Nome}: lo spessore dell'anima (Web Thickness) deve essere positivo e {(anime == 2 ? "le due anime insieme piu strette" : "minore")} della larghezza.");
            if (!(SpessoreSoletta > 0.0) || (Altezza > 0.0 && !(NumeroSolette * SpessoreSoletta <= FrazioneMassimaSolette * Altezza)))
                problemi.Add($"{Nome}: lo spessore delle solette (Cap Thickness) deve essere positivo e, tutte insieme, non oltre l'{FrazioneMassimaSolette:P0} dell'altezza.");
        }

        return problemi;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString()
    {
        static string Millimetri(double metri) => (metri * 1000.0).ToString("0.##");
        if (Sezione == SezioneLongherone.Tube)
            return $"Spar {Nome}: tube D {Millimetri(Larghezza)} mm, wall {Millimetri(SpessoreParete)} mm, {Materiale.Nome}";

        string misure = $"{Millimetri(Larghezza)} x {(AltezzaDalProfilo ? "airfoil height" : Millimetri(Altezza))} mm";
        return !Composto ? $"Spar {Nome}: {misure}, {Materiale.Nome}"
            : $"Spar {Nome}: {Sezione} {misure}, web {Millimetri(SpessoreAnima)} mm {(MaterialeAnima ?? Materiale).Nome}, caps {Millimetri(SpessoreSoletta)} mm {Materiale.Nome}";
    }
}
