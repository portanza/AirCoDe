using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Aeronautica.Propulsione;

/// <summary>
/// Caratteristica di un'elica a un calettamento: CT e CP in funzione del rapporto di avanzamento J.
/// </summary>
/// <remarks>
/// Input: tabella J, CT, CP (dati del costruttore, galleria o calcolo), J crescente.
/// Output: CT(J), CP(J) e rendimento eta(J) = J CT / CP, interpolati linearmente.
/// Definizioni (n in giri al secondo, D diametro):
///   J = V / (n D),   T = CT rho n^2 D^4,   P = CP rho n^3 D^5,   eta = T V / P = J CT / CP.
/// Fuori dal campo della tabella non si estrapola: si restituisce il valore all'estremo
/// e <see cref="Contiene"/> lo dice.
/// </remarks>
public sealed record CaratteristicaElica(double CalettamentoGradi, IReadOnlyList<double> J, IReadOnlyList<double> CT, IReadOnlyList<double> CP)
{
    /// <summary>Coefficiente di spinta al J dato.</summary>
    public double CTa(double j) => Interpola(J, CT, j);

    /// <summary>Coefficiente di potenza al J dato.</summary>
    public double CPa(double j) => Interpola(J, CP, j);

    /// <summary>Rendimento propulsivo eta = J CT / CP; 0 dove CP non e positivo.</summary>
    public double Rendimento(double j)
    {
        double cp = CPa(j);
        return cp > 0.0 ? j * CTa(j) / cp : 0.0;
    }

    /// <summary>Vero se J sta dentro la tabella.</summary>
    public bool Contiene(double j) => j >= J[0] && j <= J[^1];

    /// <summary>Controlla la tabella. Output: problemi in italiano, vuoto se valida.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        string quale = $"Calettamento {CalettamentoGradi:0.##} deg";
        if (J.Count < 2)
            problemi.Add($"{quale}: servono almeno due punti J.");
        if (CT.Count != J.Count || CP.Count != J.Count)
            problemi.Add($"{quale}: J, CT e CP devono avere lo stesso numero di valori ({J.Count}, {CT.Count}, {CP.Count}).");
        for (int i = 1; i < J.Count; i++)
            if (!(J[i] > J[i - 1]))
            {
                problemi.Add($"{quale}: J deve essere crescente (punto {i + 1}).");
                break;
            }
        if (J.Count > 0 && J[0] < 0.0)
            problemi.Add($"{quale}: J non puo essere negativo.");
        return problemi;
    }

    /// <summary>Interpolazione lineare in una tabella crescente, bloccata agli estremi.</summary>
    internal static double Interpola(IReadOnlyList<double> x, IReadOnlyList<double> y, double valore)
    {
        if (valore <= x[0]) return y[0];
        if (valore >= x[^1]) return y[^1];
        int i = 1;
        while (x[i] < valore) i++;
        double t = (valore - x[i - 1]) / (x[i] - x[i - 1]);
        return y[i - 1] + t * (y[i] - y[i - 1]);
    }
}

/// <summary>
/// Motore alternativo: potenza massima ai giri massimi, al livello del mare.
/// </summary>
/// <remarks>
/// Modello semplice, quello dei corsi di prestazioni:
/// - a manetta tutta aperta la coppia e costante, quindi P(n) = Pmax n / nmax;
/// - con la quota la potenza cala con la formula di Gagg e Farrar:
///   P / P0 = sigma - (1 - sigma) / 7.55, con sigma = rho / rho0.
/// </remarks>
public sealed record MotoreAlternativo(double PotenzaMassima, double GiriMassimiAlMinuto)
{
    /// <summary>Giri massimi al secondo.</summary>
    public double GiriMassimi => GiriMassimiAlMinuto / 60.0;

    /// <summary>Potenza a manetta tutta aperta ai giri n [giri/s] e alla densita rho [W].</summary>
    public double Potenza(double giri, double rho)
    {
        double sigma = rho / CorrenteAsintotica.RhoLivelloMare;
        double quota = Math.Max(0.0, sigma - (1.0 - sigma) / 7.55);
        return PotenzaMassima * quota * Math.Min(giri / GiriMassimi, 1.0);
    }

    /// <summary>Controlla i dati. Output: problemi in italiano, vuoto se validi.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!(PotenzaMassima > 0.0)) problemi.Add("La potenza massima del motore deve essere maggiore di zero.");
        if (!(GiriMassimiAlMinuto > 0.0)) problemi.Add("I giri massimi del motore devono essere maggiori di zero.");
        return problemi;
    }
}

/// <summary>
/// Elica con il suo motore: a passo fisso (un calettamento) o a passo variabile (piu calettamenti).
/// </summary>
/// <remarks>
/// Input: diametro [m], caratteristiche CT/CP per calettamento, motore.
/// Output: spinta disponibile a manetta tutta aperta in funzione di V (<see cref="SpintaA"/>).
///
/// Passo fisso (FPP): i giri non sono imposti. A ogni V si cerca n tale che l'elica assorba
/// la potenza che il motore da a quei giri: CP(J) rho n^3 D^5 = P(n), con J = V / (n D).
/// I giri non superano i massimi del motore.
/// Passo variabile (CPP, giri costanti): n = giri massimi; a ogni V si sceglie il calettamento
/// (interpolando fra le tabelle) per cui l'elica assorbe tutta la potenza: CP rho n^3 D^5 = P.
/// </remarks>
public sealed record Elica(string Nome, double Diametro, IReadOnlyList<CaratteristicaElica> Calettamenti, MotoreAlternativo Motore)
{
    /// <summary>Vero se c'e un solo calettamento: elica a passo fisso.</summary>
    public bool PassoFisso => Calettamenti.Count == 1;

    /// <summary>Controlla elica, tabelle e motore.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (!(Diametro > 0.0)) problemi.Add("Il diametro dell'elica deve essere maggiore di zero.");
        if (Calettamenti.Count == 0) problemi.Add("Serve almeno una tabella J, CT, CP.");
        foreach (CaratteristicaElica caratteristica in Calettamenti)
            problemi.AddRange(caratteristica.Valida());
        for (int i = 1; i < Calettamenti.Count; i++)
            if (!(Calettamenti[i].CalettamentoGradi > Calettamenti[i - 1].CalettamentoGradi))
            {
                problemi.Add("Con piu tabelle, i calettamenti devono essere crescenti.");
                break;
            }
        problemi.AddRange(Motore.Valida());
        return problemi;
    }

    /// <summary>
    /// Punto di funzionamento dell'elica a manetta tutta aperta alla velocita V e densita rho.
    /// </summary>
    public PuntoElica SpintaA(double velocita, double rho)
        => PassoFisso ? PassoFissoA(velocita, rho) : PassoVariabileA(velocita, rho);

    #region Passo fisso

    private PuntoElica PassoFissoA(double velocita, double rho)
    {
        CaratteristicaElica tabella = Calettamenti[0];
        double d = Diametro;

        /* Squilibrio fra potenza assorbita e potenza del motore ai giri n: si annulla al punto di lavoro. */
        double Squilibrio(double n)
        {
            double j = velocita / (n * d);
            return tabella.CPa(j) * rho * n * n * n * Math.Pow(d, 5) - Motore.Potenza(n, rho);
        }

        double nMax = Motore.GiriMassimi;
        double n;
        if (Squilibrio(nMax) <= 0.0)
            n = nMax; // l'elica non riesce ad assorbire tutta la potenza: giri al massimo
        else
        {
            double basso = 1e-3 * nMax, alto = nMax;
            for (int i = 0; i < 80; i++)
            {
                double medio = 0.5 * (basso + alto);
                if (Squilibrio(medio) > 0.0) alto = medio; else basso = medio;
            }
            n = 0.5 * (basso + alto);
        }

        return Punto(tabella, tabella.CalettamentoGradi, velocita, rho, n);
    }

    #endregion

    #region Passo variabile

    private PuntoElica PassoVariabileA(double velocita, double rho)
    {
        double n = Motore.GiriMassimi;
        double d = Diametro;
        double j = velocita / (n * d);
        double cpRichiesto = Motore.Potenza(n, rho) / (rho * n * n * n * Math.Pow(d, 5));

        /* CP cresce con il calettamento: si cerca la coppia di tabelle che racchiude il CP richiesto. */
        double[] cp = [.. Calettamenti.Select(c => c.CPa(j))];
        int k = 1;
        while (k < cp.Length - 1 && cp[k] < cpRichiesto) k++;
        double t = Math.Abs(cp[k] - cp[k - 1]) > 1e-12 ? (cpRichiesto - cp[k - 1]) / (cp[k] - cp[k - 1]) : 0.0;
        t = Math.Clamp(t, 0.0, 1.0);

        CaratteristicaElica a = Calettamenti[k - 1], b = Calettamenti[k];
        double calettamento = a.CalettamentoGradi + t * (b.CalettamentoGradi - a.CalettamentoGradi);
        double ct = a.CTa(j) + t * (b.CTa(j) - a.CTa(j));
        double cpEffettivo = a.CPa(j) + t * (b.CPa(j) - a.CPa(j));
        bool dentro = a.Contiene(j) && b.Contiene(j);

        return new PuntoElica(velocita, n, j, calettamento, ct, cpEffettivo,
            ct * rho * n * n * Math.Pow(d, 4), cpEffettivo * rho * n * n * n * Math.Pow(d, 5), dentro);
    }

    #endregion

    private PuntoElica Punto(CaratteristicaElica tabella, double calettamento, double velocita, double rho, double n)
    {
        double j = velocita / (n * Diametro);
        double ct = tabella.CTa(j), cp = tabella.CPa(j);
        return new PuntoElica(velocita, n, j, calettamento, ct, cp,
            ct * rho * n * n * Math.Pow(Diametro, 4), cp * rho * n * n * n * Math.Pow(Diametro, 5), tabella.Contiene(j));
    }
}

/// <summary>
/// Punto di funzionamento dell'elica: giri, J, calettamento, coefficienti, spinta, potenza.
/// </summary>
/// <remarks>DentroTabella false: J fuori dai dati, valori presi all'estremo della tabella.</remarks>
public readonly record struct PuntoElica(
    double Velocita, double GiriAlSecondo, double J, double CalettamentoGradi,
    double CT, double CP, double Spinta, double PotenzaAssorbita, bool DentroTabella)
{
    /// <summary>Rendimento eta = T V / P.</summary>
    public double Rendimento => PotenzaAssorbita > 0.0 ? Spinta * Velocita / PotenzaAssorbita : 0.0;

    /// <summary>Giri al minuto.</summary>
    public double GiriAlMinuto => GiriAlSecondo * 60.0;
}
