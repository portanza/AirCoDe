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
    #region Modello, limiti e gravita del solutore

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

    #region Planata equilibrata a una velocita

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
        var (alfaPartenza, deflessionePartenza, gammaPartenza) = partenza ?? PartenzaAppunti;
        double[] incognite = [alfaPartenza, deflessionePartenza, gammaPartenza];

        double[] Residui(double[] stato)
        {
            CoefficientiAerodinamici coefficienti = Modello.Coefficienti(stato[0], stato[1]);
            return [portanzaUnitaria * coefficienti.CL - Math.Cos(stato[2]), portanzaUnitaria * coefficienti.CD - Math.Sin(stato[2]), coefficienti.Cm];
        }

        double[] residui = Residui(incognite);
        double norma = Norma(residui);
        int iterazioni = 0;
        while (iterazioni < IterazioniMassime && norma > TolleranzaNewton)
        {
            iterazioni++;
            double[,] jacobiano = Jacobiano(Residui, incognite);
            double[]? passo = RisolviLineare(jacobiano, [-residui[0], -residui[1], -residui[2]]);
            if (passo is null) break; /* jacobiano singolare: ci si ferma, il punto non converge */

            /* Passo limitato: niente salti oltre 5 gradi, 10 gradi di delta_e, 0.2 rad di gamma. */
            double riduzione = Math.Min(1.0, Math.Min(PassoMassimo[0] / Math.Abs(passo[0]),
                Math.Min(PassoMassimo[1] / Math.Abs(passo[1]), PassoMassimo[2] / Math.Abs(passo[2]))));
            for (int k = 0; k < 3; k++) passo[k] *= riduzione;

            /* Smorzamento: si dimezza il passo finche la norma non cala abbastanza (Armijo). */
            double smorzamento = 1.0;
            double[] prova = new double[3];
            double[] residuiProva;
            double normaProva;
            while (true)
            {
                for (int k = 0; k < 3; k++) prova[k] = incognite[k] + smorzamento * passo[k];
                residuiProva = Residui(prova);
                normaProva = Norma(residuiProva);
                if (normaProva <= (1.0 - 1e-4 * smorzamento) * norma || smorzamento < SmorzamentoMinimo) break;
                smorzamento *= 0.5;
            }
            if (!(normaProva < norma)) break; /* nessun progresso: stallo */

            double spostamento = Math.Abs(prova[0] - incognite[0]) + Math.Abs(prova[1] - incognite[1]) + Math.Abs(prova[2] - incognite[2]);
            incognite = [prova[0], prova[1], prova[2]];
            residui = residuiProva;
            norma = normaProva;
            if (spostamento < 1e-13) break;
        }

        return Punto(massa, velocitaVera, densita, peso, incognite, residui, norma, iterazioni);
    }

    /// <summary>Costruisce il punto: grandezze, residui fisici, ammissibilita e motivi.</summary>
    private PuntoPlanata Punto(double massa, double velocitaVera, double densita, double peso,
        double[] incognite, double[] residui, double norma, int iterazioni)
    {
        CoefficientiAerodinamici coefficienti = Modello.Coefficienti(incognite[0], incognite[1]);
        double pressionePerSuperficie = 0.5 * densita * velocitaVera * velocitaVera * Modello.SuperficieRiferimento;
        bool convergente = double.IsFinite(norma) && norma < Limiti.TolleranzaResidui;

        List<string> motivi = [];
        if (!convergente)
            motivi.Add($"Il solutore non converge (norma dei residui {norma:0.###e+0} dopo {iterazioni} iterazioni).");
        if (incognite[1] < Limiti.DeflessioneMinimaGradi || incognite[1] > Limiti.DeflessioneMassimaGradi)
            motivi.Add($"delta_e = {incognite[1]:0.##} gradi fuori da [{Limiti.DeflessioneMinimaGradi:0.##}, {Limiti.DeflessioneMassimaGradi:0.##}].");
        if (incognite[0] < Limiti.AlfaMinimaGradi || incognite[0] > Limiti.AlfaMassimaGradi)
            motivi.Add($"alfa_B = {incognite[0]:0.##} gradi fuori da [{Limiti.AlfaMinimaGradi:0.##}, {Limiti.AlfaMassimaGradi:0.##}].");
        if (!(incognite[2] >= 0.0 && incognite[2] < 0.5 * Math.PI))
            motivi.Add($"gamma = {incognite[2] * 180.0 / Math.PI:0.##} gradi fuori da [0, 90): non e una planata.");
        if (!(coefficienti.CL > 0.0 && coefficienti.CL <= Limiti.CLmax))
            motivi.Add($"CL = {coefficienti.CL:0.###} fuori da (0, CLmax = {Limiti.CLmax:0.###}].");
        if (!coefficienti.NelCampo)
            motivi.Add("Il punto cade fuori dai dati della tabella aerodinamica (valori estrapolati).");

        return new PuntoPlanata(velocitaVera, massa, densita, incognite[0], incognite[1], incognite[2], coefficienti.CL, coefficienti.CD, coefficienti.Cm,
            residui[0] * peso, residui[1] * peso, residui[2] * pressionePerSuperficie * Modello.CordaRiferimento,
            iterazioni, convergente, motivi.Count == 0, motivi);
    }

    #endregion

    #region Curva in trim, efficienza massima e discesa minima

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
        foreach (double velocitaVera in velocita)
        {
            PuntoPlanata punto = Risolvi(massa, velocitaVera, densita);
            if (!punto.Convergente && ultimoConvergente is not null)
            {
                PuntoPlanata ripresa = Risolvi(massa, velocitaVera, densita, Partenza(ultimoConvergente));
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
        => Ottimo(massa, densita, velocitaMinima, velocitaMassima, numeroPunti, punto => -punto.Efficienza);

    /// <summary>
    /// Planata equilibrata di velocita di discesa minima fra due velocita.
    /// </summary>
    /// <remarks>
    /// Input e output come <see cref="EfficienzaMassima"/>, con obiettivo Vz = V sin(gamma) minima.
    /// </remarks>
    public PuntoPlanata? DiscesaMinima(double massa, double densita, double velocitaMinima, double velocitaMassima, int numeroPunti = 71)
        => Ottimo(massa, densita, velocitaMinima, velocitaMassima, numeroPunti, punto => punto.VelocitaDiscesa);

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

        double estremoInferiore = griglia[Math.Max(0, migliore - 1)], estremoSuperiore = griglia[Math.Min(conteggio - 1, migliore + 1)];
        PuntoPlanata ottimo = punti[migliore];

        double Valuta(double velocitaVera, out PuntoPlanata punto)
        {
            punto = Risolvi(massa, velocitaVera, densita, Partenza(ottimo));
            return punto.Ammissibile ? obiettivo(punto) : double.PositiveInfinity;
        }

        double rapportoAureo = (Math.Sqrt(5.0) - 1.0) / 2.0;
        double sondaInferiore = estremoSuperiore - rapportoAureo * (estremoSuperiore - estremoInferiore), sondaSuperiore = estremoInferiore + rapportoAureo * (estremoSuperiore - estremoInferiore);
        double obiettivoInferiore = Valuta(sondaInferiore, out PuntoPlanata puntoInferiore), obiettivoSuperiore = Valuta(sondaSuperiore, out PuntoPlanata puntoSuperiore);
        for (int iterazione = 0; iterazione < 60 && estremoSuperiore - estremoInferiore > 1e-6; iterazione++)
        {
            if (obiettivoInferiore < obiettivoSuperiore)
            {
                estremoSuperiore = sondaSuperiore; sondaSuperiore = sondaInferiore; obiettivoSuperiore = obiettivoInferiore; puntoSuperiore = puntoInferiore;
                sondaInferiore = estremoSuperiore - rapportoAureo * (estremoSuperiore - estremoInferiore);
                obiettivoInferiore = Valuta(sondaInferiore, out puntoInferiore);
            }
            else
            {
                estremoInferiore = sondaInferiore; sondaInferiore = sondaSuperiore; obiettivoInferiore = obiettivoSuperiore; puntoInferiore = puntoSuperiore;
                sondaSuperiore = estremoInferiore + rapportoAureo * (estremoSuperiore - estremoInferiore);
                obiettivoSuperiore = Valuta(sondaSuperiore, out puntoSuperiore);
            }
        }

        PuntoPlanata candidato = obiettivoInferiore < obiettivoSuperiore ? puntoInferiore : puntoSuperiore;
        return candidato.Ammissibile && obiettivo(candidato) <= obiettivo(ottimo) ? candidato : ottimo;
    }

    /// <summary>Partenza di Newton dalla soluzione di un punto gia risolto.</summary>
    private static (double, double, double) Partenza(PuntoPlanata punto) => (punto.AlfaGradi, punto.DeflessioneGradi, punto.GammaRadianti);

    #endregion

    #region Newton: tolleranze, jacobiano e sistema lineare 3x3

    /// <summary>Iterazioni massime di Newton.</summary>
    private const int IterazioniMassime = 60;

    /// <summary>Norma dei residui adimensionali a cui Newton si ferma (ben sotto la tolleranza di ammissibilita).</summary>
    private const double TolleranzaNewton = 1e-13;

    /// <summary>Fattore di smorzamento minimo della ricerca lineare.</summary>
    private const double SmorzamentoMinimo = 1.0 / 1024.0;

    /// <summary>Passo massimo di Newton: alfa_B [gradi], delta_e [gradi], gamma [rad].</summary>
    private static readonly double[] PassoMassimo = [5.0, 10.0, 0.2];

    /// <summary>Incrementi delle differenze finite: alfa_B [gradi], delta_e [gradi], gamma [rad].</summary>
    private static readonly double[] IncrementoDerivata = [1e-6, 1e-6, 1e-7];

    /// <summary>Norma euclidea.</summary>
    private static double Norma(double[] vettore) => Math.Sqrt(vettore[0] * vettore[0] + vettore[1] * vettore[1] + vettore[2] * vettore[2]);

    /// <summary>Jacobiano 3x3 alle differenze finite centrate: J[i, k] = d f_i / d x_k.</summary>
    private static double[,] Jacobiano(Func<double[], double[]> residui, double[] incognite)
    {
        var jacobiano = new double[3, 3];
        for (int k = 0; k < 3; k++)
        {
            double incremento = IncrementoDerivata[k];
            double[] avanti = [incognite[0], incognite[1], incognite[2]], indietro = [incognite[0], incognite[1], incognite[2]];
            avanti[k] += incremento;
            indietro[k] -= incremento;
            double[] residuiAvanti = residui(avanti), residuiIndietro = residui(indietro);
            for (int i = 0; i < 3; i++) jacobiano[i, k] = (residuiAvanti[i] - residuiIndietro[i]) / (2.0 * incremento);
        }
        return jacobiano;
    }

    /// <summary>Risolve A x = b (3x3, A = matrice, b = terminiNoti) con l'eliminazione di Gauss a pivot parziale; null se A e singolare.</summary>
    private static double[]? RisolviLineare(double[,] matrice, double[] terminiNoti)
    {
        var ridotta = (double[,])matrice.Clone();
        double[] terminiRidotti = [terminiNoti[0], terminiNoti[1], terminiNoti[2]];
        double scala = 0.0;
        foreach (double valore in ridotta) scala = Math.Max(scala, Math.Abs(valore));
        if (!(scala > 0.0) || !double.IsFinite(scala)) return null;

        for (int colonna = 0; colonna < 3; colonna++)
        {
            int pivot = colonna;
            for (int riga = colonna + 1; riga < 3; riga++)
                if (Math.Abs(ridotta[riga, colonna]) > Math.Abs(ridotta[pivot, colonna])) pivot = riga;
            if (Math.Abs(ridotta[pivot, colonna]) < 1e-14 * scala) return null;
            if (pivot != colonna)
            {
                for (int k = 0; k < 3; k++) (ridotta[colonna, k], ridotta[pivot, k]) = (ridotta[pivot, k], ridotta[colonna, k]);
                (terminiRidotti[colonna], terminiRidotti[pivot]) = (terminiRidotti[pivot], terminiRidotti[colonna]);
            }
            for (int riga = colonna + 1; riga < 3; riga++)
            {
                double fattore = ridotta[riga, colonna] / ridotta[colonna, colonna];
                for (int k = colonna; k < 3; k++) ridotta[riga, k] -= fattore * ridotta[colonna, k];
                terminiRidotti[riga] -= fattore * terminiRidotti[colonna];
            }
        }

        double[] soluzione = new double[3];
        for (int riga = 2; riga >= 0; riga--)
        {
            double somma = terminiRidotti[riga];
            for (int k = riga + 1; k < 3; k++) somma -= ridotta[riga, k] * soluzione[k];
            soluzione[riga] = somma / ridotta[riga, riga];
        }
        return soluzione;
    }

    #endregion
}
