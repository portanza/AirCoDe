namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Coefficienti aerodinamici longitudinali del velivolo completo in un punto (alfa_B, delta_e).
/// </summary>
/// <remarks>
/// CL e CD in assi vento (portanza perpendicolare e resistenza parallela alla corrente),
/// Cm attorno al baricentro, positivo cabrante; tutti adimensionali con q, Sref e cref.
/// <see cref="NelCampo"/> e falso se il punto e stato estrapolato fuori dai dati della fonte.
/// </remarks>
public readonly record struct CoefficientiAerodinamici(double CL, double CD, double Cm, bool NelCampo);

/// <summary>
/// Fonte dei coefficienti CL, CD, Cm del velivolo in funzione di alfa_B e delta_e.
/// </summary>
/// <remarks>
/// Input: incidenza del corpo alfa_B e deflessione dell'equilibratore delta_e, in gradi.
/// Output: coefficienti adimensionali con <see cref="SuperficieRiferimento"/> (Sref, superficie
/// dell'ala) e <see cref="CordaRiferimento"/> (cref = S/b degli appunti), polo dei momenti nel
/// baricentro. La implementa <see cref="TabellaAerodinamica"/> (dati tabellati, per esempio da
/// VSPAERO); il solutore della planata dipende solo da questo contratto.
/// </remarks>
public interface IModelloAerodinamico
{
    /// <summary>Superficie di riferimento Sref [m2].</summary>
    double SuperficieRiferimento { get; }

    /// <summary>Corda di riferimento cref [m] dei momenti.</summary>
    double CordaRiferimento { get; }

    /// <summary>Coefficienti al punto (alfa_B, delta_e), angoli in gradi.</summary>
    CoefficientiAerodinamici Coefficienti(double alfaGradi, double deflessioneGradi);
}

/// <summary>
/// Una riga di dati aerodinamici: un punto della griglia (alfa_B, delta_e) e i suoi coefficienti.
/// </summary>
/// <remarks>
/// Angoli in gradi; CL e CD in assi vento, Cm al baricentro, adimensionali con Sref e cref della
/// tabella. La fonte e indifferente (VSPAERO, galleria, modello analitico degli appunti).
/// </remarks>
public readonly record struct RigaAerodinamica(double AlfaGradi, double DeflessioneGradi, double CL, double CD, double Cm);

/// <summary>
/// Tabella dei coefficienti CL, CD, Cm del velivolo su una griglia (alfa_B, delta_e),
/// interpolata in modo bilineare.
/// </summary>
/// <remarks>
/// Input: righe (alfa_B, delta_e, CL, CD, Cm) che coprono una griglia rettangolare completa
/// (ogni alfa con ogni delta_e, in qualunque ordine); Sref [m2] e cref [m] a cui sono riferiti
/// i coefficienti; DeltaCD0 aggiuntivo; nome della fonte.
/// Output: coefficienti in qualunque punto (<see cref="Coefficienti"/>).
///
/// Interpolazione bilineare nella cella che contiene il punto (Press et al., Numerical Recipes,
/// 3a ed., par. 3.6):
///   f = (1-t)(1-u) f00 + t(1-u) f10 + (1-t)u f01 + t u f11,
///   t = (alfa - alfa_i) / (alfa_i+1 - alfa_i),   u = (de - de_j) / (de_j+1 - de_j).
/// Fuori dalla griglia si estrapola linearmente dalla cella di bordo (stessa formula con t o u
/// fuori da [0, 1]) e <see cref="CoefficientiAerodinamici.NelCampo"/> e falso: il solutore lo
/// usa per dichiarare non ammissibile un equilibrio trovato fuori dai dati, senza perdere la
/// continuita che serve al metodo di Newton.
///
/// DeltaCD0 (decisione di Luca): resistenza che la fonte non vede (per VSPAERO la fusoliera),
/// sommata a CD in ogni punto e dichiarata qui. Si assume che non dia momento attorno al
/// baricentro (retta d'azione per il baricentro): Cm non cambia.
/// </remarks>
public sealed class TabellaAerodinamica : IModelloAerodinamico
{
    #region Griglia, coefficienti e grandezze di riferimento

    private readonly double[] _alfa;
    private readonly double[] _deflessioni;
    private readonly double[] _cl;
    private readonly double[] _cd;
    private readonly double[] _cm;

    /// <summary>Valori di alfa_B della griglia [gradi], crescenti.</summary>
    public IReadOnlyList<double> AlfaGradi => _alfa;

    /// <summary>Valori di delta_e della griglia [gradi], crescenti.</summary>
    public IReadOnlyList<double> DeflessioniGradi => _deflessioni;

    /// <summary>Superficie di riferimento Sref [m2] (superficie dell'ala).</summary>
    public double SuperficieRiferimento { get; }

    /// <summary>Corda di riferimento cref [m] (S/b degli appunti).</summary>
    public double CordaRiferimento { get; }

    /// <summary>Resistenza aggiuntiva sommata a ogni CD (parti che la fonte non vede).</summary>
    public double DeltaCD0 { get; }

    /// <summary>
    /// Ascissa [m, terna OpenVSP, X verso coda] del polo a cui sono riferiti i Cm: il baricentro. Null se la fonte non la da.
    /// </summary>
    public double? AscissaPolo { get; init; }

    /// <summary>Nome della fonte dei dati (per esempio "VSPAERO 3.57.1" o "aero() appunti R19").</summary>
    public string Fonte { get; }

    #endregion

    #region Costruzione e controllo della griglia

    private TabellaAerodinamica(double[] alfa, double[] deflessioni, double[] cl, double[] cd, double[] cm,
        double superficieRiferimento, double cordaRiferimento, double deltaCD0, string fonte)
    {
        _alfa = alfa;
        _deflessioni = deflessioni;
        _cl = cl;
        _cd = cd;
        _cm = cm;
        SuperficieRiferimento = superficieRiferimento;
        CordaRiferimento = cordaRiferimento;
        DeltaCD0 = deltaCD0;
        Fonte = fonte;
    }

    /// <summary>
    /// Costruisce la tabella dalle righe.
    /// </summary>
    /// <remarks>
    /// Input: righe di una griglia completa (almeno 2 alfa x 2 delta_e), Sref, cref, DeltaCD0, fonte,
    /// ascissa del polo dei momenti (facoltativa).
    /// Due valori di alfa (o di delta_e) che differiscono meno di 1e-9 gradi sono lo stesso nodo.
    /// Output: tabella. Lancia ArgumentException, con i problemi in italiano, se le righe non
    /// formano una griglia completa (<see cref="ValidaRighe"/>). I riferimenti e i valori si
    /// controllano con <see cref="Valida"/>.
    /// </remarks>
    public static TabellaAerodinamica DaRighe(IEnumerable<RigaAerodinamica> righe, double superficieRiferimento,
        double cordaRiferimento, double deltaCD0 = 0.0, string fonte = "", double? ascissaPolo = null)
    {
        ArgumentNullException.ThrowIfNull(righe);
        List<RigaAerodinamica> elenco = [.. righe];
        IReadOnlyList<string> problemi = ValidaRighe(elenco);
        if (problemi.Count > 0)
            throw new ArgumentException("Tabella aerodinamica non valida: " + string.Join(" ", problemi), nameof(righe));

        double[] nodiAlfa = Nodi(elenco.Select(riga => riga.AlfaGradi));
        double[] nodiDeflessione = Nodi(elenco.Select(riga => riga.DeflessioneGradi));
        int numeroDeflessioni = nodiDeflessione.Length;
        int numeroValori = nodiAlfa.Length * numeroDeflessioni;
        double[] valoriCL = new double[numeroValori], valoriCD = new double[numeroValori], valoriCm = new double[numeroValori];
        foreach (RigaAerodinamica riga in elenco)
        {
            int k = Indice(nodiAlfa, riga.AlfaGradi) * numeroDeflessioni + Indice(nodiDeflessione, riga.DeflessioneGradi);
            valoriCL[k] = riga.CL;
            valoriCD[k] = riga.CD;
            valoriCm[k] = riga.Cm;
        }

        return new TabellaAerodinamica(nodiAlfa, nodiDeflessione, valoriCL, valoriCD, valoriCm,
            superficieRiferimento, cordaRiferimento, deltaCD0, fonte ?? string.Empty) { AscissaPolo = ascissaPolo };
    }

    /// <summary>
    /// Controlla che le righe formino una griglia rettangolare completa.
    /// </summary>
    /// <remarks>
    /// Input: righe in qualunque ordine. Output: problemi in italiano, vuoto se la griglia e completa:
    /// almeno 2 alfa e 2 delta_e, angoli finiti, nessun punto mancante o ripetuto.
    /// </remarks>
    public static IReadOnlyList<string> ValidaRighe(IReadOnlyCollection<RigaAerodinamica> righe)
    {
        List<string> problemi = [];
        if (righe.Any(riga => !double.IsFinite(riga.AlfaGradi) || !double.IsFinite(riga.DeflessioneGradi)))
        {
            problemi.Add("Ci sono righe con alfa o delta_e non numerici.");
            return problemi;
        }

        double[] nodiAlfa = Nodi(righe.Select(riga => riga.AlfaGradi));
        double[] nodiDeflessione = Nodi(righe.Select(riga => riga.DeflessioneGradi));
        if (nodiAlfa.Length < 2) problemi.Add("Servono almeno due valori di alfa_B.");
        if (nodiDeflessione.Length < 2) problemi.Add("Servono almeno due valori di delta_e.");
        if (problemi.Count > 0) return problemi;

        var presenti = new HashSet<(int, int)>();
        int ripetuti = 0;
        foreach (RigaAerodinamica riga in righe)
            if (!presenti.Add((Indice(nodiAlfa, riga.AlfaGradi), Indice(nodiDeflessione, riga.DeflessioneGradi))))
                ripetuti++;

        int attesi = nodiAlfa.Length * nodiDeflessione.Length;
        if (ripetuti > 0)
            problemi.Add($"{ripetuti} righe ripetono un punto (alfa_B, delta_e) gia presente.");
        if (presenti.Count < attesi)
            problemi.Add($"La griglia {nodiAlfa.Length} alfa x {nodiDeflessione.Length} delta_e e incompleta: "
                         + $"mancano {attesi - presenti.Count} punti su {attesi}.");
        return problemi;
    }

    /// <summary>
    /// Controlla riferimenti e valori. Output: problemi in italiano, vuoto se la tabella e usabile.
    /// </summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!(SuperficieRiferimento > 0.0)) problemi.Add("La superficie di riferimento Sref deve essere maggiore di zero.");
        if (!(CordaRiferimento > 0.0)) problemi.Add("La corda di riferimento cref deve essere maggiore di zero.");
        /* Negativo e ammesso: una fusoliera corta puo coprire piu attrito d'ala di quanto ne aggiunga. */
        if (!double.IsFinite(DeltaCD0)) problemi.Add("DeltaCD0 deve essere un numero.");
        if (_cl.Any(valore => !double.IsFinite(valore)) || _cd.Any(valore => !double.IsFinite(valore)) || _cm.Any(valore => !double.IsFinite(valore)))
            problemi.Add("La tabella contiene coefficienti non numerici.");
        if (_cd.Any(valore => valore + DeltaCD0 <= 0.0))
            problemi.Add("Ci sono punti con CD + DeltaCD0 non positivo: la planata non avrebbe senso.");
        return problemi;
    }

    /// <summary>
    /// Copia della tabella con un altro DeltaCD0 (stessi dati, stessi riferimenti).
    /// </summary>
    public TabellaAerodinamica ConDeltaCD0(double deltaCD0)
        => new(_alfa, _deflessioni, _cl, _cd, _cm, SuperficieRiferimento, CordaRiferimento, deltaCD0, Fonte) { AscissaPolo = AscissaPolo };

    #endregion

    #region Interpolazione bilineare dei coefficienti

    /// <summary>Vero se il punto sta dentro la griglia (estremi compresi).</summary>
    public bool Contiene(double alfaGradi, double deflessioneGradi)
        => alfaGradi >= _alfa[0] && alfaGradi <= _alfa[^1]
           && deflessioneGradi >= _deflessioni[0] && deflessioneGradi <= _deflessioni[^1];

    /// <summary>
    /// Coefficienti al punto (alfa_B, delta_e) per interpolazione bilineare; CD comprende DeltaCD0.
    /// </summary>
    /// <remarks>
    /// Input: angoli in gradi. Output: CL, CD + DeltaCD0, Cm; fuori griglia estrapolazione lineare
    /// dalla cella di bordo e NelCampo falso.
    /// </remarks>
    public CoefficientiAerodinamici Coefficienti(double alfaGradi, double deflessioneGradi)
    {
        int i = Cella(_alfa, alfaGradi);
        int j = Cella(_deflessioni, deflessioneGradi);
        /* Coordinate locali t e u dentro la cella (formula nel remarks della classe). */
        double t = (alfaGradi - _alfa[i]) / (_alfa[i + 1] - _alfa[i]);
        double u = (deflessioneGradi - _deflessioni[j]) / (_deflessioni[j + 1] - _deflessioni[j]);

        int numeroDeflessioni = _deflessioni.Length;
        int indice00 = i * numeroDeflessioni + j, indice01 = indice00 + 1, indice10 = indice00 + numeroDeflessioni, indice11 = indice10 + 1;
        double peso00 = (1 - t) * (1 - u), peso10 = t * (1 - u), peso01 = (1 - t) * u, peso11 = t * u;

        double Combina(double[] valori) => peso00 * valori[indice00] + peso10 * valori[indice10] + peso01 * valori[indice01] + peso11 * valori[indice11];

        return new CoefficientiAerodinamici(Combina(_cl), Combina(_cd) + DeltaCD0, Combina(_cm), Contiene(alfaGradi, deflessioneGradi));
    }

    /// <summary>Indice della cella [x_i, x_i+1] da usare per il valore: bloccato alle celle di bordo.</summary>
    private static int Cella(double[] nodi, double valore)
    {
        int indice = Array.BinarySearch(nodi, valore);
        if (indice < 0) indice = ~indice - 1;
        return Math.Clamp(indice, 0, nodi.Length - 2);
    }

    /// <summary>Valori distinti e ordinati; valori piu vicini di 1e-9 sono lo stesso nodo.</summary>
    private static double[] Nodi(IEnumerable<double> valori)
    {
        List<double> nodi = [];
        foreach (double valore in valori.Order())
            if (nodi.Count == 0 || valore - nodi[^1] > TolleranzaNodi)
                nodi.Add(valore);
        return [.. nodi];
    }

    /// <summary>Indice del nodo piu vicino al valore (il valore e uno dei nodi entro la tolleranza).</summary>
    private static int Indice(double[] nodi, double valore)
    {
        int indice = Array.BinarySearch(nodi, valore);
        if (indice >= 0) return indice;
        int dopo = ~indice;
        if (dopo == 0) return 0;
        if (dopo == nodi.Length) return nodi.Length - 1;
        return valore - nodi[dopo - 1] <= nodi[dopo] - valore ? dopo - 1 : dopo;
    }

    /// <summary>Distanza sotto la quale due angoli della griglia sono lo stesso nodo [gradi].</summary>
    private const double TolleranzaNodi = 1e-9;

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Aero table{(Fonte.Length > 0 ? " (" + Fonte + ")" : "")}: {_alfa.Length} AoA [{_alfa[0]:0.##}, {_alfa[^1]:0.##}] deg x "
           + $"{_deflessioni.Length} elevator [{_deflessioni[0]:0.##}, {_deflessioni[^1]:0.##}] deg, Sref {SuperficieRiferimento:0.###} m2, "
           + $"cref {CordaRiferimento:0.###} m, DeltaCD0 {DeltaCD0:0.#####}";
}
