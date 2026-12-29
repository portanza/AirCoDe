namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Un punto della polare: coefficienti e grandezze di volo librato associate.
/// </summary>
/// <remarks>
/// Velocita in m/s. <see cref="Gamma"/> e l'angolo di rampa in radianti, positivo in SALITA:
/// nel volo librato vale -atan(CD/CL), cioe e negativo in discesa.
/// La convenzione di AirCoDe e degli appunti R19 (r. 549, <see cref="Equilibrio.PuntoPlanata"/>)
/// e l'angolo di discesa gamma, positivo in DISCESA: e <see cref="GammaDiscesa"/> = -Gamma, quello che mostrano i diagrammi.
/// Le velocita valgono 0 se la polare non ha i dati di volo (carico alare e densita).
/// </remarks>
public readonly record struct PuntoPolare(
    string Nome,
    double CL,
    double CD,
    double Efficienza,
    double Gamma,
    double Velocita,
    double VelocitaOrizzontale,
    double VelocitaDiscesa)
{
    /// <summary>Angolo di discesa gamma [rad], positivo in discesa (convenzione degli appunti): -Gamma.</summary>
    public double GammaDiscesa => -Gamma;
}

/// <summary>
/// Polare parabolica del velivolo e i suoi punti notevoli.
/// </summary>
/// <remarks>
/// Forma generale (polare asimmetrica, Raymer cap. 12.5):
///   CD = CDmin + k (CL - CLmd)^2,   k = 1 / (pi AR e)
/// con CLmd = CL di resistenza minima. Con CLmd = 0 si ha la polare simmetrica degli appunti
/// (CD = CD0 + CL^2 / (pi AR e)) e i punti CD0 e CDmin coincidono.
/// Due modi di costruirla: dai dati di progetto (CDmin, AR, e, CLmd) con il costruttore, oppure
/// da CDmin, k e CLmd gia noti con <see cref="DaCoefficienti"/> (per esempio la polare
/// equilibrata interpolata sulle planate in trim, <see cref="Equilibrio.PolareEquilibrata"/>).
///
/// Indici CL^n / CD (appunti di Luca): n = 1/2 indice di virata, n = 1 efficienza,
/// n = 3/2 indice di quota/potenza (potenza minima; nel volo librato = discesa minima).
/// Il CL che massimizza CL^n / CD si ottiene da d/dCL (CL^n / CD) = 0:
///   n CD - CL dCD/dCL = 0  ->  k (n-2) CL^2 + 2 k CLmd (1-n) CL + n CD0 = 0
/// con CD0 = CDmin + k CLmd^2. Con CLmd = 0 torna CL = sqrt(n pi AR e CD0 / (2-n)).
///
/// Volo librato (odografa, appunti di Luca): CF = sqrt(CL^2 + CD^2),
///   V = sqrt(2 (W/S) / (rho CF)),  tan(Gamma) = -CD / CL  (Gamma di rampa, negativo in discesa;
///   l'angolo di discesa degli appunti, positivo in discesa: e gamma = -Gamma: tan(gamma) = CD / CL),
///   Vx = V CL / CF,  Vz = V CD / CF   (Vz = velocita di discesa, positiva verso il basso).
/// Per CL = 0 si ottiene la picchiata in candela: V = sqrt(2 (W/S) / (rho CD0)).
/// E una velocita teorica: la VNE dipende dalla struttura e sta in <see cref="Diagrammi.VelocitaMassime"/>.
/// </remarks>
public sealed class PolareParabolica
{
    #region Dati della polare

    /// <summary>Resistenza minima CDmin.</summary>
    public double CDmin { get; }

    /// <summary>CL a cui si ha CDmin (0 per polare simmetrica).</summary>
    public double CLResistenzaMinima { get; }

    /// <summary>Allungamento alare AR; NaN se la polare e nata da k senza allungamento (<see cref="DaCoefficienti"/>).</summary>
    public double Allungamento { get; }

    /// <summary>
    /// Fattore di Oswald e; per una polare nata da k e AR (<see cref="DaCoefficienti"/>) e il fattore
    /// equivalente 1 / (pi AR k), che comprende anche la resistenza di equilibramento e puo superare 1.
    /// NaN se l'allungamento non e noto.
    /// </summary>
    public double FattoreOswald { get; }

    /// <summary>CL massimo (stallo): limite superiore della curva.</summary>
    public double CLmax { get; }

    /// <summary>Carico alare W/S [N/m2]; 0 = non noto (niente velocita).</summary>
    public double CaricoAlare { get; }

    /// <summary>Densita dell'aria [kg/m3].</summary>
    public double Densita { get; }

    /// <summary>Coefficiente di resistenza indotta k = 1 / (pi AR e).</summary>
    public double K { get; }

    /// <summary>Resistenza a portanza nulla CD0 = CDmin + k CLmd^2.</summary>
    public double CD0 => CDmin + K * CLResistenzaMinima * CLResistenzaMinima;

    #endregion

    #region Costruzione della polare

    /// <summary>
    /// Crea la polare. Lancia ArgumentException se i dati non hanno senso fisico.
    /// </summary>
    public PolareParabolica(
        double cdMin, double allungamento, double fattoreOswald, double clMax,
        double clResistenzaMinima = 0.0, double caricoAlare = 0.0, double densita = 1.225)
    {
        if (cdMin <= 0) throw new ArgumentException("CDmin deve essere positivo.");
        if (allungamento <= 0) throw new ArgumentException("AR deve essere positivo.");
        if (fattoreOswald <= 0 || fattoreOswald > 1) throw new ArgumentException("e deve stare in (0, 1].");
        if (clMax <= clResistenzaMinima) throw new ArgumentException("CLmax deve superare il CL di resistenza minima.");
        if (densita <= 0) throw new ArgumentException("La densita deve essere positiva.");

        CDmin = cdMin;
        Allungamento = allungamento;
        FattoreOswald = fattoreOswald;
        K = 1.0 / (Math.PI * allungamento * fattoreOswald);
        CLmax = clMax;
        CLResistenzaMinima = clResistenzaMinima;
        CaricoAlare = Math.Max(0.0, caricoAlare);
        Densita = densita;
    }

    /// <summary>Costruttore interno di <see cref="DaCoefficienti"/>: dati gia controllati.</summary>
    private PolareParabolica(double cdMin, double k, double allungamento, double fattoreOswald, double clMax,
        double clResistenzaMinima, double caricoAlare, double densita)
    {
        CDmin = cdMin;
        K = k;
        Allungamento = allungamento;
        FattoreOswald = fattoreOswald;
        CLmax = clMax;
        CLResistenzaMinima = clResistenzaMinima;
        CaricoAlare = Math.Max(0.0, caricoAlare);
        Densita = densita;
    }

    /// <summary>
    /// Crea la polare da CDmin, k e CLmd gia noti (senza passare da AR ed e).
    /// </summary>
    /// <remarks>
    /// Input: CDmin &gt; 0, k &gt; 0, CLmax &gt; CLmd, CLmd, carico alare W/S [N/m2] (0 = non noto),
    /// densita [kg/m3] &gt; 0, allungamento AR facoltativo (solo per riportare il fattore di Oswald
    /// equivalente e = 1 / (pi AR k); NaN = non noto).
    /// Output: polare CD = CDmin + k (CL - CLmd)^2, identica a quella del costruttore con
    /// AR e = 1 / (pi k). Lancia ArgumentException se i dati non hanno senso fisico.
    /// Serve alla polare equilibrata (k dall'interpolazione delle planate in trim), dove
    /// k comprende la resistenza di equilibramento e il fattore e equivalente puo superare 1:
    /// per questo qui non si controlla e &lt;= 1 come nel costruttore.
    /// </remarks>
    public static PolareParabolica DaCoefficienti(double cdMin, double k, double clMax,
        double clResistenzaMinima = 0.0, double caricoAlare = 0.0, double densita = 1.225, double allungamento = double.NaN)
    {
        if (!(cdMin > 0)) throw new ArgumentException("CDmin deve essere positivo.");
        if (!(k > 0) || !double.IsFinite(k)) throw new ArgumentException("k deve essere positivo.");
        if (!double.IsFinite(clResistenzaMinima)) throw new ArgumentException("Il CL di resistenza minima deve essere un numero.");
        if (!(clMax > clResistenzaMinima)) throw new ArgumentException("CLmax deve superare il CL di resistenza minima.");
        if (!(densita > 0)) throw new ArgumentException("La densita deve essere positiva.");

        double fattoreOswald = allungamento > 0.0 ? 1.0 / (Math.PI * allungamento * k) : double.NaN;
        return new PolareParabolica(cdMin, k, allungamento > 0.0 ? allungamento : double.NaN, fattoreOswald, clMax,
            clResistenzaMinima, caricoAlare, densita);
    }

    #endregion

    #region Coefficienti e punti della curva

    /// <summary>CD al CL dato.</summary>
    public double CD(double cl)
    {
        double scarto = cl - CLResistenzaMinima;
        return CDmin + K * scarto * scarto;
    }

    /// <summary>
    /// CL che massimizza l'indice CL^n / CD (n tra 0 e 2 esclusi).
    /// </summary>
    /// <remarks>
    /// Radice positiva di a CL^2 + b CL + c = 0 con a = k (n-2) &lt; 0, c = n CD0 &gt; 0:
    /// con a &lt; 0 e c &gt; 0 le radici hanno segno opposto, quella positiva e (-b - sqrt(D)) / 2a.
    /// Il risultato e limitato a CLmax: oltre lo stallo la polare non vale.
    /// </remarks>
    public double CLIndiceMassimo(double n)
    {
        if (n <= 0 || n >= 2) throw new ArgumentOutOfRangeException(nameof(n), "n deve stare in (0, 2).");

        double a = K * (n - 2.0);
        double b = 2.0 * K * CLResistenzaMinima * (1.0 - n);
        double c = n * CD0;
        double discriminante = b * b - 4.0 * a * c;
        double cl = (-b - Math.Sqrt(discriminante)) / (2.0 * a);
        return Math.Min(cl, CLmax);
    }

    /// <summary>
    /// Punto della polare al CL dato, con efficienza e grandezze del volo librato.
    /// </summary>
    public PuntoPolare Punto(string nome, double cl)
    {
        double cd = CD(cl);
        double coefficienteForza = Math.Sqrt(cl * cl + cd * cd);
        double efficienza = cl / cd;
        double gamma = -Math.Atan2(cd, cl);

        double velocita = 0, velocitaOrizzontale = 0, velocitaDiscesa = 0;
        if (CaricoAlare > 0)
        {
            velocita = Math.Sqrt(2.0 * CaricoAlare / (Densita * coefficienteForza));
            velocitaOrizzontale = velocita * cl / coefficienteForza;
            velocitaDiscesa = velocita * cd / coefficienteForza;
        }

        return new PuntoPolare(nome, cl, cd, efficienza, gamma, velocita, velocitaOrizzontale, velocitaDiscesa);
    }

    /// <summary>
    /// Punti della curva fra due CL (estremi compresi), per il disegno.
    /// </summary>
    /// <remarks>
    /// Con <paramref name="infittisciInizio"/> i punti si addensano verso clInizio (passo che
    /// cresce con il quadrato della frazione percorsa): serve all'odografa, dove vicino a CL = 0 la velocita cambia molto
    /// in fretta e con passo costante la curva verrebbe spigolosa.
    /// </remarks>
    public IReadOnlyList<PuntoPolare> Curva(double clInizio, double clFine, int numeroPunti = 300, bool infittisciInizio = false)
    {
        int conteggio = Math.Max(2, numeroPunti);
        var punti = new List<PuntoPolare>(conteggio);
        for (int i = 0; i < conteggio; i++)
        {
            double frazione = i / (conteggio - 1.0);
            if (infittisciInizio) frazione *= frazione;
            punti.Add(Punto(string.Empty, clInizio + frazione * (clFine - clInizio)));
        }
        return punti;
    }

    #endregion

    #region Punti notevoli e punto di lavoro

    /// <summary>
    /// Punti notevoli: CD0 (picchiata in candela), CDmin, indice di virata,
    /// Emax, potenza minima (discesa minima), CLmax (stallo).
    /// </summary>
    /// <remarks>
    /// Con polare simmetrica CD0 e CDmin coincidono: si restituisce solo CD0.
    /// </remarks>
    public IReadOnlyList<PuntoPolare> PuntiNotevoli()
    {
        var punti = new List<PuntoPolare> { Punto("CD0", 0.0) };

        if (Math.Abs(CLResistenzaMinima) > 1e-9)
            punti.Add(Punto("CDmin", CLResistenzaMinima));

        punti.Add(Punto("Max CL^0.5/CD", CLIndiceMassimo(0.5)));
        punti.Add(Punto("Emax", CLIndiceMassimo(1.0)));
        punti.Add(Punto("Max CL^1.5/CD", CLIndiceMassimo(1.5)));
        punti.Add(Punto("CLmax", CLmax));
        return punti;
    }

    /// <summary>
    /// Punto di velocita di discesa minima nel volo librato (esatto, senza approssimazioni).
    /// </summary>
    /// <remarks>
    /// Vz = sqrt(2 (W/S) / rho) CD / CF^(3/2). Con l'approssimazione dei piccoli angoli
    /// (CF ~ CL) il minimo cade al massimo di CL^(3/2)/CD; qui si cerca il minimo vero di Vz
    /// con la sezione aurea su [0, CLmax] (Vz ha un solo minimo nell'intervallo).
    /// Richiede il carico alare: senza, restituisce il punto di indice 3/2.
    /// </remarks>
    public PuntoPolare DiscesaMinima()
    {
        if (CaricoAlare <= 0) return Punto("Min sink", CLIndiceMassimo(1.5));

        /* La parte di Vz che dipende dal CL: CD / CF^(3/2). */
        static double FattoreDiscesa(PolareParabolica polare, double cl)
        {
            double cd = polare.CD(cl);
            double coefficienteForza = Math.Sqrt(cl * cl + cd * cd);
            return cd / Math.Pow(coefficienteForza, 1.5);
        }

        /* Sezione aurea: a ogni passo si scarta il tratto che non contiene il minimo. */
        double rapportoAureo = (Math.Sqrt(5.0) - 1.0) / 2.0;
        double sinistra = 0.0, destra = CLmax;
        double internoSinistro = destra - rapportoAureo * (destra - sinistra);
        double internoDestro = sinistra + rapportoAureo * (destra - sinistra);
        for (int iterazione = 0; iterazione < 80; iterazione++)
        {
            if (FattoreDiscesa(this, internoSinistro) < FattoreDiscesa(this, internoDestro)) destra = internoDestro; else sinistra = internoSinistro;
            internoSinistro = destra - rapportoAureo * (destra - sinistra);
            internoDestro = sinistra + rapportoAureo * (destra - sinistra);
        }
        return Punto("Min sink", 0.5 * (sinistra + destra));
    }

    /// <summary>
    /// Punto notevole vicino al CL di esercizio, entro la tolleranza indicata; null se nessuno.
    /// </summary>
    /// <remarks>
    /// Serve al testo lampeggiante: si accende quando il punto di lavoro passa su un punto
    /// notevole. Statico perche ogni diagramma ha la sua lista (la polare, l'odografa...).
    /// </remarks>
    public static PuntoPolare? PuntoVicino(IEnumerable<PuntoPolare> punti, double clEsercizio, double tolleranzaCL)
    {
        PuntoPolare? migliore = null;
        double distanzaMinima = tolleranzaCL;
        foreach (PuntoPolare punto in punti)
        {
            double distanza = Math.Abs(punto.CL - clEsercizio);
            if (distanza <= distanzaMinima)
            {
                distanzaMinima = distanza;
                migliore = punto;
            }
        }
        return migliore;
    }

    #endregion
}
