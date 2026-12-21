namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Un punto della polare: coefficienti e grandezze di volo librato associate.
/// </summary>
/// <remarks>
/// Velocita in m/s, angolo di rampa Gamma in radianti (negativo = discesa, come negli appunti).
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
    double VelocitaDiscesa);

/// <summary>
/// Polare parabolica del velivolo e i suoi punti notevoli.
/// </summary>
/// <remarks>
/// Forma generale (polare asimmetrica, Raymer cap. 12.5):
///   CD = CDmin + k (CL - CLmd)^2,   k = 1 / (pi AR e)
/// con CLmd = CL di resistenza minima. Con CLmd = 0 si ha la polare simmetrica degli appunti
/// (CD = CD0 + CL^2 / (pi AR e)) e i punti CD0 e CDmin coincidono.
///
/// Indici CL^n / CD (appunti di Luca): n = 1/2 indice di virata, n = 1 efficienza,
/// n = 3/2 indice di quota/potenza (potenza minima; nel volo librato = discesa minima).
/// Il CL che massimizza CL^n / CD si ottiene da d/dCL (CL^n / CD) = 0:
///   n CD - CL dCD/dCL = 0  ->  k (n-2) CL^2 + 2 k CLmd (1-n) CL + n CD0 = 0
/// con CD0 = CDmin + k CLmd^2. Con CLmd = 0 torna CL = sqrt(n pi AR e CD0 / (2-n)).
///
/// Volo librato (odografa, appunti di Luca): CF = sqrt(CL^2 + CD^2),
///   V = sqrt(2 (W/S) / (rho CF)),  tan(gamma) = -CD / CL,
///   Vx = V CL / CF,  Vz = V CD / CF   (Vz = velocita di discesa, positiva verso il basso).
/// Per CL = 0 si ottiene la picchiata in candela: V = VNE = sqrt(2 (W/S) / (rho CD0)).
/// </remarks>
public sealed class PolareParabolica
{
    #region Dati della polare

    /// <summary>Resistenza minima CDmin.</summary>
    public double CDmin { get; }

    /// <summary>CL a cui si ha CDmin (0 per polare simmetrica).</summary>
    public double CLResistenzaMinima { get; }

    /// <summary>Allungamento alare AR.</summary>
    public double Allungamento { get; }

    /// <summary>Fattore di Oswald e.</summary>
    public double FattoreOswald { get; }

    /// <summary>CL massimo (stallo): limite superiore della curva.</summary>
    public double CLmax { get; }

    /// <summary>Carico alare W/S [N/m2]; 0 = non noto (niente velocita).</summary>
    public double CaricoAlare { get; }

    /// <summary>Densita dell'aria [kg/m3].</summary>
    public double Densita { get; }

    /// <summary>Coefficiente di resistenza indotta k = 1 / (pi AR e).</summary>
    public double K => 1.0 / (Math.PI * Allungamento * FattoreOswald);

    /// <summary>Resistenza a portanza nulla CD0 = CDmin + k CLmd^2.</summary>
    public double CD0 => CDmin + K * CLResistenzaMinima * CLResistenzaMinima;

    #endregion

    #region Costruzione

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
        CLmax = clMax;
        CLResistenzaMinima = clResistenzaMinima;
        CaricoAlare = Math.Max(0.0, caricoAlare);
        Densita = densita;
    }

    #endregion

    #region Curva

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
        double cf = Math.Sqrt(cl * cl + cd * cd);
        double efficienza = cl / cd;
        double gamma = -Math.Atan2(cd, cl);

        double velocita = 0, vx = 0, vz = 0;
        if (CaricoAlare > 0)
        {
            velocita = Math.Sqrt(2.0 * CaricoAlare / (Densita * cf));
            vx = velocita * cl / cf;
            vz = velocita * cd / cf;
        }

        return new PuntoPolare(nome, cl, cd, efficienza, gamma, velocita, vx, vz);
    }

    /// <summary>
    /// Punti della curva fra due CL (estremi compresi), per il disegno.
    /// </summary>
    /// <remarks>
    /// Con <paramref name="infittisciInizio"/> i punti si addensano verso clInizio (passo che
    /// cresce come t^2): serve all'odografa, dove vicino a CL = 0 la velocita cambia molto
    /// in fretta e con passo costante la curva verrebbe spigolosa.
    /// </remarks>
    public IReadOnlyList<PuntoPolare> Curva(double clInizio, double clFine, int numeroPunti = 300, bool infittisciInizio = false)
    {
        int conteggio = Math.Max(2, numeroPunti);
        var punti = new List<PuntoPolare>(conteggio);
        for (int i = 0; i < conteggio; i++)
        {
            double t = i / (conteggio - 1.0);
            if (infittisciInizio) t *= t;
            punti.Add(Punto(string.Empty, clInizio + t * (clFine - clInizio)));
        }
        return punti;
    }

    #endregion

    #region Punti notevoli

    /// <summary>
    /// Punti notevoli: CD0 (= VNE in volo librato), CDmin, indice di virata,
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

        static double Funzione(PolareParabolica polare, double cl)
        {
            double cd = polare.CD(cl);
            double cf = Math.Sqrt(cl * cl + cd * cd);
            return cd / Math.Pow(cf, 1.5);
        }

        double rapportoAureo = (Math.Sqrt(5.0) - 1.0) / 2.0;
        double a = 0.0, b = CLmax;
        double c = b - rapportoAureo * (b - a);
        double d = a + rapportoAureo * (b - a);
        for (int iterazione = 0; iterazione < 80; iterazione++)
        {
            if (Funzione(this, c) < Funzione(this, d)) b = d; else a = c;
            c = b - rapportoAureo * (b - a);
            d = a + rapportoAureo * (b - a);
        }
        return Punto("Min sink", 0.5 * (a + b));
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
