using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Solutore della planata equilibrata: trova alfa_B, delta_e e gamma di un aliante in aria calma.
/// </summary>
/// <remarks>
/// Input: modello aerodinamico del velivolo (<see cref="IModelloAerodinamico"/>, di solito una
/// <see cref="TabellaAerodinamica"/>, con Sref, cref e polo dei momenti nel baricentro), limiti
/// di ammissibilita, accelerazione di gravita; per ogni calcolo massa [kg], velocita vera
/// V [m/s] e densita rho [kg/m3].
/// Output: <see cref="PuntoPlanata"/>, oppure una <see cref="CurvaPlanata"/> per una lista di V.
///
/// Equazioni (appunti R19, sezione 6.3, funzione solve_trim), con q = rho V^2 / 2 e W = m g:
///   f1 = q S CL / W - cos(gamma) = 0
///   f2 = q S CD / W - sin(gamma) = 0
///   f3 = Cm = 0
/// gamma positivo in discesa (appunti r. 549); theta = alfa_B - gamma.
/// I residui sono quelli di solve_trim; i residui fisici sono f1 W, f2 W, f3 q S cref.
///
/// Metodo: Newton sul sistema 3x3, jacobiano alle differenze finite centrate, passo limitato
/// e smorzato con la ricerca lineare a dimezzamento (Armijo) sulla norma dei residui
/// (Dennis e Schnabel, Numerical Methods for Unconstrained Optimization and Nonlinear
/// Equations, cap. 6). Partenza: alfa_B = 4 gradi, delta_e = -2 gradi, gamma = 0.04 rad,
/// come solve_trim (che usa scipy.optimize.root, metodo hybr).
///
/// Ammissibilita, come solve_trim: residui adimensionali con norma &lt; tolleranza (1e-6),
/// delta_e e alfa_B nei limiti, 0 &lt;= gamma &lt; pi/2, 0 &lt; CL &lt;= CLmax (dato assegnato);
/// in piu il punto deve stare dentro i dati della tabella.
/// </remarks>
public sealed class SolutorePlanata
{
    #region Configurazione

    /// <summary>Modello aerodinamico del velivolo.</summary>
    public IModelloAerodinamico Modello { get; }

    /// <summary>Limiti di ammissibilita.</summary>
    public LimitiPlanata Limiti { get; }

    /// <summary>Accelerazione di gravita g [m/s2].</summary>
    public double Gravita { get; }

    /// <summary>Partenza di solve_trim: alfa_B [gradi], delta_e [gradi], gamma [rad].</summary>
    public static (double Alfa, double Deflessione, double Gamma) PartenzaAppunti => (4.0, -2.0, 0.04);

    /// <summary>
    /// Crea il solutore. Lancia ArgumentException se i limiti o la gravita non sono validi.
    /// </summary>
    /// <remarks>
    /// Input: modello, limiti, gravita (default g0 = 9.80665 m/s2; gli appunti usano 9.81).
    /// </remarks>
    public SolutorePlanata(IModelloAerodinamico modello, LimitiPlanata limiti, double gravita = AtmosferaIsa.GravitaStandard)
    {
        ArgumentNullException.ThrowIfNull(modello);
        ArgumentNullException.ThrowIfNull(limiti);
        List<string> problemi = [.. limiti.Valida()];
        if (!(gravita > 0.0)) problemi.Add("La gravita deve essere maggiore di zero.");
        if (!(modello.SuperficieRiferimento > 0.0)) problemi.Add("La superficie di riferimento deve essere maggiore di zero.");
        if (!(modello.CordaRiferimento > 0.0)) problemi.Add("La corda di riferimento deve essere maggiore di zero.");
        if (problemi.Count > 0) throw new ArgumentException(string.Join(" ", problemi));

        Modello = modello;
        Limiti = limiti;
        Gravita = gravita;
    }

    #endregion

    #region Planata singola

    /// <summary>
    /// Risolve la planata equilibrata alla massa, velocita vera e densita date.
    /// </summary>
    /// <remarks>
    /// Input: massa [kg], V [m/s], rho [kg/m3] tutti positivi (altrimenti ArgumentOutOfRangeException);
    /// partenza facoltativa (alfa_B [gradi], delta_e [gradi], gamma [rad]), default quella di solve_trim.
    /// Output: il punto trovato, con residui, convergenza, ammissibilita e motivi.
    /// </remarks>
    public PuntoPlanata Risolvi(double massa, double velocitaVera, double densita,
        (double Alfa, double Deflessione, double Gamma)? partenza = null)
    {
        if (!(massa > 0.0)) throw new ArgumentOutOfRangeException(nameof(massa), "La massa deve essere maggiore di zero.");
        if (!(velocitaVera > 0.0)) throw new ArgumentOutOfRangeException(nameof(velocitaVera), "La velocita deve essere maggiore di zero.");
        if (!(densita > 0.0)) throw new ArgumentOutOfRangeException(nameof(densita), "La densita deve essere maggiore di zero.");

        double peso = massa * Gravita;
        double portanzaUnitaria = 0.5 * densita * velocitaVera * velocitaVera * Modello.SuperficieRiferimento / peso;
        var (alfa0, deflessione0, gamma0) = partenza ?? PartenzaAppunti;
        double[] x = [alfa0, deflessione0, gamma0];

        double[] Residui(double[] z)
        {
            CoefficientiAerodinamici c = Modello.Coefficienti(z[0], z[1]);
            return [portanzaUnitaria * c.CL - Math.Cos(z[2]), portanzaUnitaria * c.CD - Math.Sin(z[2]), c.Cm];
        }

        double[] f = Residui(x);
        double norma = Norma(f);
        int iterazioni = 0;
        while (iterazioni < IterazioniMassime && norma > TolleranzaNewton)
        {
            iterazioni++;
            double[,] jacobiano = Jacobiano(Residui, x);
            double[]? passo = RisolviLineare(jacobiano, [-f[0], -f[1], -f[2]]);
            if (passo is null) break; /* jacobiano singolare: ci si ferma, il punto non converge */

            /* Passo limitato: niente salti oltre 5 gradi, 10 gradi di delta_e, 0.2 rad di gamma. */
            double riduzione = Math.Min(1.0, Math.Min(PassoMassimo[0] / Math.Abs(passo[0]),
                Math.Min(PassoMassimo[1] / Math.Abs(passo[1]), PassoMassimo[2] / Math.Abs(passo[2]))));
            for (int k = 0; k < 3; k++) passo[k] *= riduzione;

            /* Smorzamento: si dimezza il passo finche la norma non cala abbastanza (Armijo). */
            double lambda = 1.0;
            double[] prova = new double[3];
            double[] fProva;
            double normaProva;
            while (true)
            {
                for (int k = 0; k < 3; k++) prova[k] = x[k] + lambda * passo[k];
                fProva = Residui(prova);
                normaProva = Norma(fProva);
                if (normaProva <= (1.0 - 1e-4 * lambda) * norma || lambda < LambdaMinimo) break;
                lambda *= 0.5;
            }
            if (!(normaProva < norma)) break; /* nessun progresso: stallo */

            double spostamento = Math.Abs(prova[0] - x[0]) + Math.Abs(prova[1] - x[1]) + Math.Abs(prova[2] - x[2]);
            x = [prova[0], prova[1], prova[2]];
            f = fProva;
            norma = normaProva;
            if (spostamento < 1e-13) break;
        }

        return Punto(massa, velocitaVera, densita, peso, x, f, norma, iterazioni);
    }

    /// <summary>Costruisce il punto: grandezze, residui fisici, ammissibilita e motivi.</summary>
    private PuntoPlanata Punto(double massa, double velocitaVera, double densita, double peso,
        double[] x, double[] f, double norma, int iterazioni)
    {
        CoefficientiAerodinamici c = Modello.Coefficienti(x[0], x[1]);
        double qS = 0.5 * densita * velocitaVera * velocitaVera * Modello.SuperficieRiferimento;
        bool convergente = double.IsFinite(norma) && norma < Limiti.TolleranzaResidui;

        List<string> motivi = [];
        if (!convergente)
            motivi.Add($"Il solutore non converge (norma dei residui {norma:0.###e+0} dopo {iterazioni} iterazioni).");
        if (x[1] < Limiti.DeflessioneMinimaGradi || x[1] > Limiti.DeflessioneMassimaGradi)
            motivi.Add($"delta_e = {x[1]:0.##} gradi fuori da [{Limiti.DeflessioneMinimaGradi:0.##}, {Limiti.DeflessioneMassimaGradi:0.##}].");
        if (x[0] < Limiti.AlfaMinimaGradi || x[0] > Limiti.AlfaMassimaGradi)
            motivi.Add($"alfa_B = {x[0]:0.##} gradi fuori da [{Limiti.AlfaMinimaGradi:0.##}, {Limiti.AlfaMassimaGradi:0.##}].");
        if (!(x[2] >= 0.0 && x[2] < 0.5 * Math.PI))
            motivi.Add($"gamma = {x[2] * 180.0 / Math.PI:0.##} gradi fuori da [0, 90): non e una planata.");
        if (!(c.CL > 0.0 && c.CL <= Limiti.CLmax))
            motivi.Add($"CL = {c.CL:0.###} fuori da (0, CLmax = {Limiti.CLmax:0.###}].");
        if (!c.NelCampo)
            motivi.Add("Il punto cade fuori dai dati della tabella aerodinamica (valori estrapolati).");

        return new PuntoPlanata(velocitaVera, massa, densita, x[0], x[1], x[2], c.CL, c.CD, c.Cm,
            f[0] * peso, f[1] * peso, f[2] * qS * Modello.CordaRiferimento,
            iterazioni, convergente, motivi.Count == 0, motivi);
    }

    #endregion

    #region Curva e punti notevoli

    /// <summary>
    /// Planate equilibrate per una lista di velocita vere (curva in trim).
    /// </summary>
    /// <remarks>
    /// Input: massa [kg], velocita [m/s], densita [kg/m3]. Output: un punto per velocita, nello
    /// stesso ordine. Ogni punto parte da <see cref="PartenzaAppunti"/>, come l'esperimento 7.3;
    /// se non converge si riprova partendo dall'ultimo punto convergente (continuazione).
    /// </remarks>
    public CurvaPlanata Curva(double massa, IEnumerable<double> velocita, double densita)
    {
        List<PuntoPlanata> punti = [];
        PuntoPlanata? ultimoConvergente = null;
        foreach (double v in velocita)
        {
            PuntoPlanata punto = Risolvi(massa, v, densita);
            if (!punto.Convergente && ultimoConvergente is not null)
            {
                PuntoPlanata ripresa = Risolvi(massa, v, densita, Partenza(ultimoConvergente));
                if (ripresa.Convergente) punto = ripresa;
            }
            if (punto.Convergente) ultimoConvergente = punto;
            punti.Add(punto);
        }
        return new CurvaPlanata(punti);
    }

    /// <summary>
    /// Planata equilibrata di efficienza massima fra due velocita.
    /// </summary>
    /// <remarks>
    /// Input: massa [kg], densita [kg/m3], intervallo di velocita vere [m/s], punti della
    /// griglia di ricerca (almeno 3). Output: il punto ammissibile di E massima, affinato con
    /// la sezione aurea fra i due punti di griglia vicini al migliore; null se nessun punto
    /// della griglia e ammissibile.
    /// </remarks>
    public PuntoPlanata? EfficienzaMassima(double massa, double densita, double velocitaMinima, double velocitaMassima, int numeroPunti = 71)
        => Ottimo(massa, densita, velocitaMinima, velocitaMassima, numeroPunti, p => -p.Efficienza);

    /// <summary>
    /// Planata equilibrata di velocita di discesa minima fra due velocita.
    /// </summary>
    /// <remarks>
    /// Input e output come <see cref="EfficienzaMassima"/>, con obiettivo Vz = V sin(gamma) minima.
    /// </remarks>
    public PuntoPlanata? DiscesaMinima(double massa, double densita, double velocitaMinima, double velocitaMassima, int numeroPunti = 71)
        => Ottimo(massa, densita, velocitaMinima, velocitaMassima, numeroPunti, p => p.VelocitaDiscesa);

    /// <summary>Minimo dell'obiettivo sulla curva: griglia, poi sezione aurea nell'intorno del migliore.</summary>
    private PuntoPlanata? Ottimo(double massa, double densita, double velocitaMinima, double velocitaMassima,
        int numeroPunti, Func<PuntoPlanata, double> obiettivo)
    {
        if (!(velocitaMassima > velocitaMinima))
            throw new ArgumentException("La velocita massima deve superare la minima.");
        int conteggio = Math.Max(3, numeroPunti);
        double[] griglia = [.. Enumerable.Range(0, conteggio).Select(i => velocitaMinima + i * (velocitaMassima - velocitaMinima) / (conteggio - 1))];
        IReadOnlyList<PuntoPlanata> punti = Curva(massa, griglia, densita).Punti;

        int migliore = -1;
        for (int i = 0; i < punti.Count; i++)
            if (punti[i].Ammissibile && (migliore < 0 || obiettivo(punti[i]) < obiettivo(punti[migliore])))
                migliore = i;
        if (migliore < 0) return null;

        double a = griglia[Math.Max(0, migliore - 1)], b = griglia[Math.Min(conteggio - 1, migliore + 1)];
        PuntoPlanata ottimo = punti[migliore];

        double Valuta(double v, out PuntoPlanata punto)
        {
            punto = Risolvi(massa, v, densita, Partenza(ottimo));
            return punto.Ammissibile ? obiettivo(punto) : double.PositiveInfinity;
        }

        double rapportoAureo = (Math.Sqrt(5.0) - 1.0) / 2.0;
        double c = b - rapportoAureo * (b - a), d = a + rapportoAureo * (b - a);
        double fc = Valuta(c, out PuntoPlanata pc), fd = Valuta(d, out PuntoPlanata pd);
        for (int iterazione = 0; iterazione < 60 && b - a > 1e-6; iterazione++)
        {
            if (fc < fd)
            {
                b = d; d = c; fd = fc; pd = pc;
                c = b - rapportoAureo * (b - a);
                fc = Valuta(c, out pc);
            }
            else
            {
                a = c; c = d; fc = fd; pc = pd;
                d = a + rapportoAureo * (b - a);
                fd = Valuta(d, out pd);
            }
        }

        PuntoPlanata candidato = fc < fd ? pc : pd;
        return candidato.Ammissibile && obiettivo(candidato) <= obiettivo(ottimo) ? candidato : ottimo;
    }

    /// <summary>Partenza di Newton dalla soluzione di un punto gia risolto.</summary>
    private static (double, double, double) Partenza(PuntoPlanata punto) => (punto.AlfaGradi, punto.DeflessioneGradi, punto.GammaRadianti);

    #endregion

    #region Algebra

    /// <summary>Iterazioni massime di Newton.</summary>
    private const int IterazioniMassime = 60;

    /// <summary>Norma dei residui adimensionali a cui Newton si ferma (ben sotto la tolleranza di ammissibilita).</summary>
    private const double TolleranzaNewton = 1e-13;

    /// <summary>Fattore di smorzamento minimo della ricerca lineare.</summary>
    private const double LambdaMinimo = 1.0 / 1024.0;

    /// <summary>Passo massimo di Newton: alfa_B [gradi], delta_e [gradi], gamma [rad].</summary>
    private static readonly double[] PassoMassimo = [5.0, 10.0, 0.2];

    /// <summary>Incrementi delle differenze finite: alfa_B [gradi], delta_e [gradi], gamma [rad].</summary>
    private static readonly double[] IncrementoDerivata = [1e-6, 1e-6, 1e-7];

    /// <summary>Norma euclidea.</summary>
    private static double Norma(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);

    /// <summary>Jacobiano 3x3 alle differenze finite centrate: J[i, k] = d f_i / d x_k.</summary>
    private static double[,] Jacobiano(Func<double[], double[]> residui, double[] x)
    {
        var jacobiano = new double[3, 3];
        for (int k = 0; k < 3; k++)
        {
            double h = IncrementoDerivata[k];
            double[] avanti = [x[0], x[1], x[2]], indietro = [x[0], x[1], x[2]];
            avanti[k] += h;
            indietro[k] -= h;
            double[] fa = residui(avanti), fi = residui(indietro);
            for (int i = 0; i < 3; i++) jacobiano[i, k] = (fa[i] - fi[i]) / (2.0 * h);
        }
        return jacobiano;
    }

    /// <summary>Risolve A x = b (3x3) con l'eliminazione di Gauss a pivot parziale; null se A e singolare.</summary>
    private static double[]? RisolviLineare(double[,] a, double[] b)
    {
        var m = (double[,])a.Clone();
        double[] v = [b[0], b[1], b[2]];
        double scala = 0.0;
        foreach (double valore in m) scala = Math.Max(scala, Math.Abs(valore));
        if (!(scala > 0.0) || !double.IsFinite(scala)) return null;

        for (int colonna = 0; colonna < 3; colonna++)
        {
            int pivot = colonna;
            for (int riga = colonna + 1; riga < 3; riga++)
                if (Math.Abs(m[riga, colonna]) > Math.Abs(m[pivot, colonna])) pivot = riga;
            if (Math.Abs(m[pivot, colonna]) < 1e-14 * scala) return null;
            if (pivot != colonna)
            {
                for (int k = 0; k < 3; k++) (m[colonna, k], m[pivot, k]) = (m[pivot, k], m[colonna, k]);
                (v[colonna], v[pivot]) = (v[pivot], v[colonna]);
            }
            for (int riga = colonna + 1; riga < 3; riga++)
            {
                double fattore = m[riga, colonna] / m[colonna, colonna];
                for (int k = colonna; k < 3; k++) m[riga, k] -= fattore * m[colonna, k];
                v[riga] -= fattore * v[colonna];
            }
        }

        double[] soluzione = new double[3];
        for (int riga = 2; riga >= 0; riga--)
        {
            double somma = v[riga];
            for (int k = riga + 1; k < 3; k++) somma -= m[riga, k] * soluzione[k];
            soluzione[riga] = somma / m[riga, riga];
        }
        return soluzione;
    }

    #endregion
}
