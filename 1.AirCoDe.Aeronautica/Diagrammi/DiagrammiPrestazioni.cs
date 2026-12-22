using System.Globalization;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Equilibrio;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Dati per i diagrammi di prestazione: polare, superficie, punto di lavoro, limiti.
/// </summary>
/// <remarks>
/// SI: m, m/s, N. La polare porta gia carico alare W/S e densita.
/// VelocitaEsercizio null = volo librato al CL di esercizio (V dalla polare).
/// CLmin null = ramo negativo della polare e stallo negativo del V-n non disegnati.
/// VNE null = VNE teorica della polare (picchiata in candela, CL = 0).
/// Planata: planata equilibrata (Glide Trim) facoltativa. Se c'e, la polare e di norma quella
/// equilibrata interpolata sui suoi punti (<see cref="PolareEquilibrata"/>), i diagrammi disegnano
/// sopra le curve anche i punti in trim veri e c'e il diagramma dell'equilibratore
/// (<see cref="DiagrammiPrestazioni.Equilibratore"/>); null = diagrammi come prima, polare a mano.
/// </remarks>
public sealed record DatiPrestazioni(
    PolareParabolica Polare,
    double SuperficieAlare,
    double CLEsercizio,
    double? VelocitaEsercizio,
    double FattoreCaricoPositivo,
    double FattoreCaricoNegativo,
    double? CLmin,
    double? VNE,
    PlanataEquilibrata? Planata = null)
{
    /// <summary>Peso W = (W/S) S [N].</summary>
    public double Peso => Polare.CaricoAlare * SuperficieAlare;

    /// <summary>Tolleranza sul CL per dire "sei su un punto notevole": 2% di CLmax.</summary>
    public double ToleranzaCL => 0.02 * Polare.CLmax;
}

/// <summary>
/// Costruisce i diagrammi di prestazione: polare parabolica, odografa, resistenze, V-n.
/// </summary>
/// <remarks>
/// Formule dagli appunti di Luca (polare parabolica, volo librato, odografa) e Raymer cap. 12 e 17.
/// Ogni metodo restituisce un <see cref="Diagramma"/>: solo dati, il disegno e altrove.
/// Velocita: TAS alla densita della polare (con rho0 coincide con la EAS).
/// Con la planata equilibrata (<see cref="DatiPrestazioni.Planata"/>) polare, odografa e resistenze
/// hanno in piu la serie dei punti in trim veri (<see cref="RuoloSerie.PuntiCalcolati"/>), e
/// <see cref="Equilibratore"/> da il diagramma delta_e(V).
/// </remarks>
public static class DiagrammiPrestazioni
{
    private static readonly CultureInfo Formato = CultureInfo.InvariantCulture;

    #region Polare parabolica

    /// <summary>
    /// La curva della polare come serie; con la planata equilibrata, piena solo dove ci sono planate in trim.
    /// </summary>
    /// <remarks>
    /// Input: dati, nome della serie, CL iniziale, numero di punti, infittimento vicino all'inizio (picchiata),
    /// coordinate di un punto. Output: una serie, oppure la parte interpolata sulle planate piu i tratti
    /// estrapolati sotto il CL minimo e sopra il massimo, tratteggiati: verso CL = 0 la parabola non ha
    /// nessun punto calcolato che la sostenga.
    /// </remarks>
    private static IEnumerable<SerieDiagramma> SeriePolare(DatiPrestazioni dati, string nome, double clInizio, int numeroPunti,
        bool infittisciInizio, Func<PuntoPolare, PuntoDiagramma> comePunto)
    {
        PolareParabolica polare = dati.Polare;
        PuntoDiagramma[] Tratto(double da, double a, bool infittisci) => [.. polare.Curva(da, a, numeroPunti, infittisci).Select(comePunto)];

        if (dati.Planata?.Polare is not PolareEquilibrata fit)
        {
            yield return new SerieDiagramma(nome, RuoloSerie.Principale, Tratto(clInizio, polare.CLmax, infittisciInizio));
            yield break;
        }

        double minimo = Math.Clamp(fit.CLMinimo, clInizio, polare.CLmax), massimo = Math.Clamp(fit.CLMassimo, minimo, polare.CLmax);
        PuntoDiagramma[] Estrapolato(double da, double a, bool infittisci) =>
            [.. Tratto(da, a, infittisci).Select(p => p with { Descrizione = "EXTRAPOLATED: no trimmed glide here\n" + p.Descrizione })];

        yield return new SerieDiagramma(nome, RuoloSerie.Principale, Tratto(minimo, massimo, false));
        if (minimo - clInizio > 1e-6)
            yield return new SerieDiagramma("Extrapolated (low CL)", RuoloSerie.FuoriCampo, Estrapolato(clInizio, minimo, infittisciInizio));
        if (polare.CLmax - massimo > 1e-6)
            yield return new SerieDiagramma("Extrapolated (high CL)", RuoloSerie.FuoriCampo, Estrapolato(massimo, polare.CLmax, false));
    }

    /// <summary>
    /// Polare: CL in ordinata, CD in ascissa, con punti notevoli e tangente dall'origine (Emax).
    /// </summary>
    public static Diagramma Polare(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double clInizio = Math.Min(dati.CLmin ?? 0.0, 0.0);

        PuntoDiagramma ComePunto(PuntoPolare p) => new(p.CD, p.CL, Descrivi(p));

        IEnumerable<SerieDiagramma> curva = SeriePolare(dati, "Parabolic polar", clInizio, 300, false, ComePunto);

        IReadOnlyList<PuntoPolare> notevoli = polare.PuntiNotevoli();
        PuntoPolare emax = notevoli.First(p => p.Nome == "Emax");
        var tangente = new SerieDiagramma("Tangent from origin (Emax, gamma min)", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 0, "Origin"), new PuntoDiagramma(1.4 * emax.CD, 1.4 * emax.CL, "Tangent")]);

        PuntoPolare esercizio = polare.Punto("Operating point", dati.CLEsercizio);

        return new Diagramma(
            "Parabolic Polar", "CD", "CL", false,
            [.. curva, tangente, .. SerieTrim(dati, p => (p.CD, p.CL))],
            [.. notevoli.Select(p => new PuntoNotevoleDiagramma(p.Nome, ComePunto(p)))],
            ComePunto(esercizio),
            AvvisoSuNotevoli(dati, notevoli));
    }

    #endregion

    #region Odografa

    /// <summary>
    /// Odografa del volo librato: Vx in ascissa, Vz (discesa) verso il basso.
    /// </summary>
    /// <remarks>
    /// Da CL = 0 (picchiata in candela, V = VNE della polare, tutta verticale) a CLmax (stallo).
    /// La retta dall'origine tangente alla curva tocca il punto di Emax (gamma minimo).
    /// </remarks>
    public static Diagramma Odografa(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;

        PuntoDiagramma ComePunto(PuntoPolare p) => new(p.VelocitaOrizzontale, p.VelocitaDiscesa, Descrivi(p));

        IEnumerable<SerieDiagramma> curva = SeriePolare(dati, "Hodograph", 0.0, 400, true, ComePunto);

        PuntoPolare vne = polare.Punto("VNE (CL = 0)", 0.0);
        PuntoPolare emax = polare.Punto("Emax", polare.CLIndiceMassimo(1.0));
        PuntoPolare discesaMinima = polare.DiscesaMinima();
        PuntoPolare stallo = polare.Punto("Stall (CLmax)", polare.CLmax);
        PuntoPolare[] notevoli = [vne, emax, discesaMinima, stallo];

        var tangente = new SerieDiagramma("Tangent from origin (gamma min)", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 0, "Origin"),
             new PuntoDiagramma(1.3 * emax.VelocitaOrizzontale, 1.3 * emax.VelocitaDiscesa, "Tangent")]);

        PuntoPolare esercizio = polare.Punto("Operating point", dati.CLEsercizio);

        return new Diagramma(
            "Hodograph", "Vx [m/s]", "Vz sink [m/s]", true,
            [.. curva, tangente, .. SerieTrim(dati, p => (p.VelocitaOrizzontale, p.VelocitaDiscesa))],
            [.. notevoli.Select(p => new PuntoNotevoleDiagramma(p.Nome, ComePunto(p)))],
            ComePunto(esercizio),
            AvvisoSuNotevoli(dati, notevoli));
    }

    #endregion

    #region Resistenze

    /// <summary>
    /// Resistenze in volo orizzontale (n = 1) al variare di V: totale, di profilo e indotta.
    /// </summary>
    /// <remarks>
    /// CL = (W/S) / q; D_profilo = q S CDmin; D_indotta = q S k (CL - CLmd)^2 (con polare
    /// asimmetrica e la parte che dipende dalla portanza). Da VS1 a 4 VS1: con la rotellina
    /// si allarga la vista.
    /// Con la planata equilibrata, i suoi punti hanno D = q S CD = W sin(gamma) alla loro V: in planata
    /// CL = W cos(gamma) / (q S) invece di W / (q S), una differenza sotto lo 0.1% per gamma &lt; 2.5 gradi.
    /// </remarks>
    public static Diagramma Resistenze(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double vs1 = VelocitaOrizzontale(dati, polare.CLmax);

        const int numeroPunti = 300;
        var totale = new List<PuntoDiagramma>(numeroPunti);
        var profilo = new List<PuntoDiagramma>(numeroPunti);
        var indotta = new List<PuntoDiagramma>(numeroPunti);
        for (int i = 0; i < numeroPunti; i++)
        {
            double v = vs1 * (1.0 + 3.0 * i / (numeroPunti - 1.0));
            (double dTot, double dProf, double dInd, string testo) = ResistenzeA(dati, v);
            totale.Add(new PuntoDiagramma(v, dTot, testo));
            profilo.Add(new PuntoDiagramma(v, dProf, testo));
            indotta.Add(new PuntoDiagramma(v, dInd, testo));
        }

        PuntoNotevoleDiagramma Notevole(string nome, double cl)
        {
            double v = VelocitaOrizzontale(dati, cl);
            (double dTot, _, _, string testo) = ResistenzeA(dati, v);
            return new PuntoNotevoleDiagramma(nome, new PuntoDiagramma(v, dTot, testo));
        }

        double clEmax = polare.CLIndiceMassimo(1.0);
        double clPotenza = polare.CLIndiceMassimo(1.5);

        double vEsercizio = dati.VelocitaEsercizio ?? VelocitaOrizzontale(dati, Math.Max(dati.CLEsercizio, 1e-6));
        (double dEsercizio, _, _, string testoEsercizio) = ResistenzeA(dati, vEsercizio);
        double clVolo = polare.CaricoAlare / (0.5 * polare.Densita * vEsercizio * vEsercizio);

        PuntoPolare[] perAvviso =
        [
            polare.Punto("Dmin (Emax)", clEmax),
            polare.Punto("Min power", clPotenza),
            polare.Punto("Stall VS1", polare.CLmax),
        ];

        return new Diagramma(
            "Drag (level flight, n = 1)", "V [m/s]", "D [N]", false,
            [
                new SerieDiagramma("Total drag", RuoloSerie.Principale, totale),
                new SerieDiagramma("Profile drag (CDmin)", RuoloSerie.Secondaria, profilo),
                new SerieDiagramma("Induced drag (lift dependent)", RuoloSerie.Terziaria, indotta),
                .. SerieTrim(dati, p => (p.VelocitaVera, 0.5 * p.Densita * p.VelocitaVera * p.VelocitaVera * dati.SuperficieAlare * p.CD)),
            ],
            [Notevole("Stall VS1", polare.CLmax), Notevole("Dmin (Emax)", clEmax), Notevole("Min power", clPotenza)],
            new PuntoDiagramma(vEsercizio, dEsercizio, "Operating point\n" + testoEsercizio),
            clVolo > polare.CLmax ? "STALL: below VS1" : PolareParabolica.PuntoVicino(perAvviso, clVolo, dati.ToleranzaCL)?.Nome);
    }

    /// <summary>Velocita di volo orizzontale (n = 1) al CL dato: V = sqrt(2 (W/S) / (rho CL)).</summary>
    private static double VelocitaOrizzontale(DatiPrestazioni dati, double cl) =>
        Math.Sqrt(2.0 * dati.Polare.CaricoAlare / (dati.Polare.Densita * cl));

    /// <summary>Resistenze in volo orizzontale alla velocita V, con il testo per il mouse.</summary>
    private static (double Totale, double Profilo, double Indotta, string Testo) ResistenzeA(DatiPrestazioni dati, double v)
    {
        PolareParabolica polare = dati.Polare;
        double q = 0.5 * polare.Densita * v * v;
        double cl = polare.CaricoAlare / q;
        double scarto = cl - polare.CLResistenzaMinima;
        double profilo = q * dati.SuperficieAlare * polare.CDmin;
        double indotta = q * dati.SuperficieAlare * polare.K * scarto * scarto;
        double totale = profilo + indotta;
        string testo = string.Format(Formato,
            "V = {0:0.0} m/s ({1:0} km/h)\nCL = {2:0.000}\nD = {3:0.0} N\nD profile = {4:0.0} N\nD induced = {5:0.0} N\nE = {6:0.0}\nP req = {7:0.00} kW",
            v, v * 3.6, cl, totale, profilo, indotta, dati.Peso / totale, totale * v / 1000.0);
        return (totale, profilo, indotta, testo);
    }

    #endregion

    #region Diagramma V-n

    /// <summary>
    /// Inviluppo di manovra semplificato (V-n) e fattore di carico del punto di lavoro.
    /// </summary>
    /// <remarks>
    /// Stallo positivo n = rho V^2 CLmax / (2 W/S) fino a VA (dove tocca n+), poi n+ fino a VNE,
    /// lato VNE fino a n-, n- fino a VG e stallo negativo con CLmin (se dato).
    /// Non comprende raffiche ne la distinzione VD/VNE delle norme (CS-22): e il limite
    /// aerodinamico e strutturale di base.
    /// Punto di lavoro: con V data, n = q CL / (W/S) (manovra); senza, volo librato (n = cos gamma).
    /// </remarks>
    public static Diagramma InviluppoVn(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double ws = polare.CaricoAlare;
        double rho = polare.Densita;
        double nPos = dati.FattoreCaricoPositivo;
        double nNeg = dati.FattoreCaricoNegativo;
        double vne = dati.VNE ?? polare.Punto("VNE", 0.0).Velocita;

        double VelocitaStallo(double n, double cl) => Math.Sqrt(2.0 * ws * Math.Abs(n) / (rho * Math.Abs(cl)));
        double FattoreStallo(double v, double cl) => rho * v * v * cl / (2.0 * ws);
        string Testo(double v, double n) => string.Format(Formato, "V = {0:0.0} m/s ({1:0} km/h)\nn = {2:0.00}", v, v * 3.6, n);

        var bordo = new List<PuntoDiagramma>();

        // Stallo positivo da V = 0 a VA (o a VNE se l'aereo stalla prima di n+).
        double va = Math.Min(VelocitaStallo(nPos, polare.CLmax), vne);
        const int passi = 80;
        for (int i = 0; i <= passi; i++)
        {
            double v = va * i / passi;
            double n = FattoreStallo(v, polare.CLmax);
            bordo.Add(new PuntoDiagramma(v, n, Testo(v, n) + "\nPositive stall (CLmax)"));
        }
        bordo.Add(new PuntoDiagramma(vne, nPos, Testo(vne, nPos) + "\nn+ limit at VNE"));
        bordo.Add(new PuntoDiagramma(vne, nNeg, Testo(vne, nNeg) + "\nn- limit at VNE"));

        var notevoli = new List<PuntoNotevoleDiagramma>
        {
            new("VS1", new PuntoDiagramma(VelocitaStallo(1.0, polare.CLmax), 1.0, Testo(VelocitaStallo(1.0, polare.CLmax), 1.0) + "\nStall speed at n = 1")),
            new("VA", new PuntoDiagramma(va, FattoreStallo(va, polare.CLmax), Testo(va, FattoreStallo(va, polare.CLmax)) + "\nManoeuvring speed")),
            new("VNE", new PuntoDiagramma(vne, nPos, Testo(vne, nPos) + "\nNever exceed speed")),
        };

        if (dati.CLmin is double clMin && clMin < 0)
        {
            // n- fino a VG, poi stallo negativo fino a V = 0.
            double vg = Math.Min(VelocitaStallo(nNeg, clMin), vne);
            for (int i = passi; i >= 0; i--)
            {
                double v = vg * i / passi;
                double n = FattoreStallo(v, clMin);
                bordo.Add(new PuntoDiagramma(v, n, Testo(v, n) + "\nNegative stall (CL min)"));
            }
            notevoli.Add(new("VG", new PuntoDiagramma(vg, nNeg, Testo(vg, nNeg) + "\nNegative manoeuvring speed")));
        }
        else
        {
            // Senza CLmin: solo la linea n- fino a V = 0 (stallo negativo non noto).
            bordo.Add(new PuntoDiagramma(0, nNeg, Testo(0, nNeg) + "\nn- limit (negative stall unknown: give CL min)"));
        }

        var unitario = new SerieDiagramma("n = 1", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 1, "n = 1"), new PuntoDiagramma(vne, 1, "n = 1")]);

        // Punto di lavoro.
        double vEsercizio;
        double nEsercizio;
        if (dati.VelocitaEsercizio is double v0)
        {
            vEsercizio = v0;
            nEsercizio = FattoreStallo(v0, dati.CLEsercizio);
        }
        else
        {
            PuntoPolare librato = polare.Punto("Glide", dati.CLEsercizio);
            vEsercizio = librato.Velocita;
            nEsercizio = Math.Cos(librato.Gamma);
        }

        return new Diagramma(
            "V-n Diagram (manoeuvre)", "V [m/s]", "n", false,
            [new SerieDiagramma("Manoeuvre envelope", RuoloSerie.Principale, bordo), unitario],
            notevoli,
            new PuntoDiagramma(vEsercizio, nEsercizio, "Operating point\n" + Testo(vEsercizio, nEsercizio) + string.Format(Formato, "\nCL = {0:0.000}", dati.CLEsercizio)),
            AvvisoVn(dati, vEsercizio, nEsercizio, vne, va));
    }

    #endregion

    #region Equilibratore

    /// <summary>
    /// Deflessione dell'equilibratore di trim in funzione della velocita, dalla planata equilibrata.
    /// </summary>
    /// <remarks>
    /// Input: dati con la planata equilibrata (<see cref="DatiPrestazioni.Planata"/>); null se manca.
    /// Output: delta_e [gradi] dei punti ammissibili in funzione di V [m/s] (linea e punti), i punti
    /// convergenti ma non ammissibili tratteggiati in grigio (lenti e veloci separati), punti notevoli
    /// Emax e discesa minima.
    /// Punto di lavoro: alla V data (interpolazione lineare fra i punti ammissibili) o, senza V,
    /// al CL di esercizio (interpolazione lineare in CL); assente se cade fuori dai punti ammissibili,
    /// e allora l'avviso lo dice. Segno di delta_e come negli appunti R19 (positivo con il bordo
    /// d'uscita in basso, a picchiare): in un velivolo stabile cresce con V.
    /// </remarks>
    public static Diagramma? Equilibratore(DatiPrestazioni dati)
    {
        if (dati.Planata is not PlanataEquilibrata planata) return null;

        PuntoPlanata[] ammissibili = [.. planata.Curva.Ammissibili.OrderBy(p => p.VelocitaVera)];
        PuntoPlanata[] altri = [.. planata.Curva.Punti.Where(p => p.Convergente && !p.Ammissibile).OrderBy(p => p.VelocitaVera)];

        PuntoDiagramma ComePunto(PuntoPlanata p, string titolo) => new(p.VelocitaVera, p.DeflessioneGradi, titolo + "\n" + DescriviTrim(p));

        List<SerieDiagramma> serie =
        [
            new SerieDiagramma("Elevator to trim", RuoloSerie.Principale, [.. ammissibili.Select(p => ComePunto(p, "Trimmed glide"))]),
            new SerieDiagramma("Trimmed glides (Glide Trim)", RuoloSerie.PuntiCalcolati, [.. ammissibili.Select(p => ComePunto(p, "Trimmed glide"))]),
        ];
        /* Non ammissibili in due tratti separati (sotto e sopra i punti ammissibili): una sola spezzata li unirebbe. */
        double vPrima = ammissibili.Length > 0 ? ammissibili[0].VelocitaVera : double.PositiveInfinity;
        PuntoPlanata[] lenti = [.. altri.Where(p => p.VelocitaVera < vPrima)];
        PuntoPlanata[] veloci = [.. altri.Where(p => p.VelocitaVera >= vPrima)];
        if (lenti.Length > 0)
            serie.Add(new SerieDiagramma("NOT admissible (slow)", RuoloSerie.FuoriCampo, [.. lenti.Select(p => ComePunto(p, "NOT admissible: " + string.Join(" ", p.Motivi)))]));
        if (veloci.Length > 0)
            serie.Add(new SerieDiagramma("NOT admissible (fast)", RuoloSerie.FuoriCampo, [.. veloci.Select(p => ComePunto(p, "NOT admissible: " + string.Join(" ", p.Motivi)))]));

        List<PuntoNotevoleDiagramma> notevoli = [];
        if (planata.EfficienzaMassima is PuntoPlanata emax) notevoli.Add(new("Emax", ComePunto(emax, "Emax")));
        if (planata.DiscesaMinima is PuntoPlanata vzMin) notevoli.Add(new("Min sink", ComePunto(vzMin, "Min sink")));

        /* Punto di lavoro: interpolazione lineare in V (se data) o in CL fra i punti ammissibili. */
        PuntoDiagramma? esercizio = null;
        string? avviso = ammissibili.Length == 0 ? "NO TRIMMED GLIDE" : null;
        if (ammissibili.Length >= 2)
        {
            double? v = dati.VelocitaEsercizio;
            double? deflessione = null;
            if (v is double velocita)
            {
                deflessione = Interpola(ammissibili, p => p.VelocitaVera, velocita, p => p.DeflessioneGradi);
            }
            else
            {
                /* CL decresce con V: si cerca il tratto che contiene il CL di esercizio. */
                v = Interpola(ammissibili, p => p.CL, dati.CLEsercizio, p => p.VelocitaVera);
                deflessione = Interpola(ammissibili, p => p.CL, dati.CLEsercizio, p => p.DeflessioneGradi);
            }

            if (v is double vEsercizio && deflessione is double dEsercizio)
                esercizio = new PuntoDiagramma(vEsercizio, dEsercizio, string.Format(Formato,
                    "Operating point (interpolated)\nV = {0:0.0} m/s ({1:0} km/h)\ndelta_e = {2:0.00} deg", vEsercizio, vEsercizio * 3.6, dEsercizio));
            else
                avviso = "OUTSIDE TRIMMED RANGE";
        }

        return new Diagramma(
            "Elevator to Trim", "V [m/s]", "delta_e [deg]", false,
            serie, notevoli, esercizio, avviso);
    }

    /// <summary>
    /// Interpolazione lineare di y(x) sui punti, nel primo tratto che contiene x; null se x e fuori.
    /// </summary>
    private static double? Interpola(IReadOnlyList<PuntoPlanata> punti, Func<PuntoPlanata, double> ascissa, double x, Func<PuntoPlanata, double> ordinata)
    {
        for (int i = 1; i < punti.Count; i++)
        {
            double xa = ascissa(punti[i - 1]), xb = ascissa(punti[i]);
            if (x < Math.Min(xa, xb) || x > Math.Max(xa, xb) || xa == xb) continue;
            double t = (x - xa) / (xb - xa);
            return ordinata(punti[i - 1]) + t * (ordinata(punti[i]) - ordinata(punti[i - 1]));
        }
        return null;
    }

    /// <summary>
    /// Punti in trim della planata equilibrata come serie di punti (vuota senza planata).
    /// </summary>
    /// <remarks>Input: dati e coordinate (x, y) di ogni punto ammissibile. Output: zero o una serie.</remarks>
    private static IEnumerable<SerieDiagramma> SerieTrim(DatiPrestazioni dati, Func<PuntoPlanata, (double X, double Y)> coordinate)
    {
        if (dati.Planata is not PlanataEquilibrata planata || planata.Curva.Ammissibili.Count == 0) yield break;
        yield return new SerieDiagramma("Trimmed glides (Glide Trim)", RuoloSerie.PuntiCalcolati,
            [.. planata.Curva.Ammissibili.Select(p =>
            {
                (double x, double y) = coordinate(p);
                return new PuntoDiagramma(x, y, "Trimmed glide\n" + DescriviTrim(p));
            })]);
    }

    /// <summary>Testo del mouse per una planata equilibrata: tutti i valori, una riga ciascuno.</summary>
    private static string DescriviTrim(PuntoPlanata p) => string.Format(Formato,
        "V = {0:0.0} m/s ({1:0} km/h)\nAoA = {2:0.00} deg\ndelta_e = {3:0.00} deg\ngamma = {4:0.00} deg (down)\ntheta = {5:0.00} deg\nVz = {6:0.000} m/s\nE = {7:0.00}\nCL = {8:0.0000}\nCD = {9:0.00000}",
        p.VelocitaVera, p.VelocitaVera * 3.6, p.AlfaGradi, p.DeflessioneGradi, p.GammaGradi, p.ThetaGradi, p.VelocitaDiscesa, p.Efficienza, p.CL, p.CD);

    #endregion

    #region Testi e avvisi

    /// <summary>Testo del mouse per un punto della polare: tutti i valori, una riga ciascuno.</summary>
    private static string Descrivi(PuntoPolare p)
    {
        string testo = string.Format(Formato,
            "{0}CL = {1:0.0000}\nCD = {2:0.00000}\nE = CL/CD = {3:0.00}\ngamma = {4:0.00} deg (down)",
            string.IsNullOrEmpty(p.Nome) ? string.Empty : p.Nome + "\n",
            p.CL, p.CD, p.Efficienza, p.GammaDiscesa * 180.0 / Math.PI);

        if (p.Velocita > 0)
            testo += string.Format(Formato, "\nV = {0:0.0} m/s ({1:0} km/h)\nVx = {2:0.00} m/s\nVz = {3:0.000} m/s",
                p.Velocita, p.Velocita * 3.6, p.VelocitaOrizzontale, p.VelocitaDiscesa);
        return testo;
    }

    /// <summary>Stallo se CL supera CLmax, altrimenti il punto notevole vicino (entro il 2% di CLmax).</summary>
    private static string? AvvisoSuNotevoli(DatiPrestazioni dati, IEnumerable<PuntoPolare> notevoli)
    {
        if (dati.CLEsercizio > dati.Polare.CLmax) return "STALL: CL > CLmax";
        if (dati.CLmin is double clMin && dati.CLEsercizio < clMin) return "STALL: CL < CL min";
        return PolareParabolica.PuntoVicino(notevoli, dati.CLEsercizio, dati.ToleranzaCL)?.Nome;
    }

    /// <summary>Avviso del V-n: limiti superati, poi vicinanza a VA.</summary>
    private static string? AvvisoVn(DatiPrestazioni dati, double v, double n, double vne, double va)
    {
        if (dati.CLEsercizio > dati.Polare.CLmax) return "STALL: CL > CLmax";
        if (n > dati.FattoreCaricoPositivo) return "OVER n+ LIMIT";
        if (n < dati.FattoreCaricoNegativo) return "OVER n- LIMIT";
        if (v > vne) return "OVER VNE";
        if (Math.Abs(v - va) < 0.02 * va) return "VA";
        return null;
    }

    #endregion
}
