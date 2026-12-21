using System.Globalization;
using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Dati per i diagrammi di prestazione: polare, superficie, punto di lavoro, limiti.
/// </summary>
/// <remarks>
/// SI: m, m/s, N. La polare porta gia carico alare W/S e densita.
/// VelocitaEsercizio null = volo librato al CL di esercizio (V dalla polare).
/// CLmin null = ramo negativo della polare e stallo negativo del V-n non disegnati.
/// VNE null = VNE teorica della polare (picchiata in candela, CL = 0).
/// </remarks>
public sealed record DatiPrestazioni(
    PolareParabolica Polare,
    double SuperficieAlare,
    double CLEsercizio,
    double? VelocitaEsercizio,
    double FattoreCaricoPositivo,
    double FattoreCaricoNegativo,
    double? CLmin,
    double? VNE)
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
/// </remarks>
public static class DiagrammiPrestazioni
{
    private static readonly CultureInfo Formato = CultureInfo.InvariantCulture;

    #region Polare parabolica

    /// <summary>
    /// Polare: CL in ordinata, CD in ascissa, con punti notevoli e tangente dall'origine (Emax).
    /// </summary>
    public static Diagramma Polare(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double clInizio = Math.Min(dati.CLmin ?? 0.0, 0.0);

        PuntoDiagramma ComePunto(PuntoPolare p) => new(p.CD, p.CL, Descrivi(p));

        var curva = new SerieDiagramma("Parabolic polar", RuoloSerie.Principale,
            [.. polare.Curva(clInizio, polare.CLmax).Select(ComePunto)]);

        IReadOnlyList<PuntoPolare> notevoli = polare.PuntiNotevoli();
        PuntoPolare emax = notevoli.First(p => p.Nome == "Emax");
        var tangente = new SerieDiagramma("Tangent from origin (Emax, gamma min)", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 0, "Origin"), new PuntoDiagramma(1.4 * emax.CD, 1.4 * emax.CL, "Tangent")]);

        PuntoPolare esercizio = polare.Punto("Operating point", dati.CLEsercizio);

        return new Diagramma(
            "Parabolic Polar", "CD", "CL", false,
            [curva, tangente],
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

        var curva = new SerieDiagramma("Hodograph", RuoloSerie.Principale,
            [.. polare.Curva(0.0, polare.CLmax, 400, infittisciInizio: true).Select(ComePunto)]);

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
            [curva, tangente],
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

    #region Testi e avvisi

    /// <summary>Testo del mouse per un punto della polare: tutti i valori, una riga ciascuno.</summary>
    private static string Descrivi(PuntoPolare p)
    {
        string testo = string.Format(Formato,
            "{0}CL = {1:0.0000}\nCD = {2:0.00000}\nE = CL/CD = {3:0.00}\ngamma = {4:0.00} deg",
            string.IsNullOrEmpty(p.Nome) ? string.Empty : p.Nome + "\n",
            p.CL, p.CD, p.Efficienza, p.Gamma * 180.0 / Math.PI);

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
