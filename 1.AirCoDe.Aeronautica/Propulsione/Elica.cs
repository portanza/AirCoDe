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
    #region Coefficienti e rendimento al rapporto di avanzamento dato

    /// <summary>Coefficiente di spinta al J dato.</summary>
    public double CTa(double rapportoAvanzamento) => Interpola(J, CT, rapportoAvanzamento);

    /// <summary>Coefficiente di potenza al J dato.</summary>
    public double CPa(double rapportoAvanzamento) => Interpola(J, CP, rapportoAvanzamento);

    /// <summary>Rendimento propulsivo eta = J CT / CP; 0 dove CP non e positivo.</summary>
    public double Rendimento(double rapportoAvanzamento)
    {
        double cp = CPa(rapportoAvanzamento);
        return cp > 0.0 ? rapportoAvanzamento * CTa(rapportoAvanzamento) / cp : 0.0;
    }

    /// <summary>Vero se J sta dentro la tabella.</summary>
    public bool Contiene(double rapportoAvanzamento) => rapportoAvanzamento >= J[0] && rapportoAvanzamento <= J[^1];

    #endregion

    #region Controllo della tabella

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

    #endregion

    #region Interpolazione nella tabella

    /// <summary>Interpolazione lineare in una tabella crescente, bloccata agli estremi.</summary>
    internal static double Interpola(IReadOnlyList<double> ascisse, IReadOnlyList<double> ordinate, double valore)
    {
        if (valore <= ascisse[0]) return ordinate[0];
        if (valore >= ascisse[^1]) return ordinate[^1];
        int i = 1;
        while (ascisse[i] < valore) i++;
        double frazione = (valore - ascisse[i - 1]) / (ascisse[i] - ascisse[i - 1]);
        return ordinate[i - 1] + frazione * (ordinate[i] - ordinate[i - 1]);
    }

    #endregion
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
    #region Controllo di elica, tabelle e motore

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

    #endregion

    #region Punto di lavoro a manetta tutta aperta

    /// <summary>
    /// Punto di funzionamento dell'elica a manetta tutta aperta alla velocita V e densita rho.
    /// </summary>
    public PuntoElica SpintaA(double velocita, double rho)
        => PassoFisso ? PassoFissoA(velocita, rho) : PassoVariabileA(velocita, rho);

    #endregion

    #region Passo fisso: giri di equilibrio fra elica e motore

    /// <summary>Giri a cui l'elica assorbe la potenza del motore, cercati per bisezione.</summary>
    private PuntoElica PassoFissoA(double velocita, double rho)
    {
        CaratteristicaElica tabella = Calettamenti[0];
        double diametro = Diametro;

        /* Squilibrio fra potenza assorbita e potenza del motore ai giri n: si annulla al punto di lavoro. */
        double Squilibrio(double giriProva)
        {
            double rapportoAvanzamento = velocita / (giriProva * diametro);
            return tabella.CPa(rapportoAvanzamento) * rho * giriProva * giriProva * giriProva * Math.Pow(diametro, 5) - Motore.Potenza(giriProva, rho);
        }

        double giriMassimi = Motore.GiriMassimi;
        double giri;
        if (Squilibrio(giriMassimi) <= 0.0)
            giri = giriMassimi; // l'elica non riesce ad assorbire tutta la potenza: giri al massimo
        else
        {
            double basso = 1e-3 * giriMassimi, alto = giriMassimi;
            for (int i = 0; i < 80; i++)
            {
                double medio = 0.5 * (basso + alto);
                if (Squilibrio(medio) > 0.0) alto = medio; else basso = medio;
            }
            giri = 0.5 * (basso + alto);
        }

        return Punto(tabella, tabella.CalettamentoGradi, velocita, rho, giri);
    }

    #endregion

    #region Passo variabile: calettamento che assorbe tutta la potenza

    /// <summary>Ai giri massimi, il calettamento interpolato fra le tabelle a cui l'elica assorbe la potenza del motore.</summary>
    private PuntoElica PassoVariabileA(double velocita, double rho)
    {
        double giri = Motore.GiriMassimi;
        double diametro = Diametro;
        double rapportoAvanzamento = velocita / (giri * diametro);
        double cpRichiesto = Motore.Potenza(giri, rho) / (rho * giri * giri * giri * Math.Pow(diametro, 5));

        /* CP cresce con il calettamento: si cerca la coppia di tabelle che racchiude il CP richiesto. */
        double[] cpTabelle = [.. Calettamenti.Select(tabella => tabella.CPa(rapportoAvanzamento))];
        int k = 1;
        while (k < cpTabelle.Length - 1 && cpTabelle[k] < cpRichiesto) k++;
        double frazione = Math.Abs(cpTabelle[k] - cpTabelle[k - 1]) > 1e-12 ? (cpRichiesto - cpTabelle[k - 1]) / (cpTabelle[k] - cpTabelle[k - 1]) : 0.0;
        frazione = Math.Clamp(frazione, 0.0, 1.0);

        CaratteristicaElica tabellaInferiore = Calettamenti[k - 1], tabellaSuperiore = Calettamenti[k];
        double calettamento = tabellaInferiore.CalettamentoGradi + frazione * (tabellaSuperiore.CalettamentoGradi - tabellaInferiore.CalettamentoGradi);
        double ct = tabellaInferiore.CTa(rapportoAvanzamento) + frazione * (tabellaSuperiore.CTa(rapportoAvanzamento) - tabellaInferiore.CTa(rapportoAvanzamento));
        double cpEffettivo = tabellaInferiore.CPa(rapportoAvanzamento) + frazione * (tabellaSuperiore.CPa(rapportoAvanzamento) - tabellaInferiore.CPa(rapportoAvanzamento));
        bool dentro = tabellaInferiore.Contiene(rapportoAvanzamento) && tabellaSuperiore.Contiene(rapportoAvanzamento);

        return new PuntoElica(velocita, giri, rapportoAvanzamento, calettamento, ct, cpEffettivo,
            ct * rho * giri * giri * Math.Pow(diametro, 4), cpEffettivo * rho * giri * giri * giri * Math.Pow(diametro, 5), dentro);
    }

    #endregion

    #region Spinta e potenza ai giri dati

    /// <summary>Punto di lavoro con una tabella: J dai giri, coefficienti, spinta T e potenza P.</summary>
    private PuntoElica Punto(CaratteristicaElica tabella, double calettamento, double velocita, double rho, double giri)
    {
        double rapportoAvanzamento = velocita / (giri * Diametro);
        double ct = tabella.CTa(rapportoAvanzamento), cp = tabella.CPa(rapportoAvanzamento);
        return new PuntoElica(velocita, giri, rapportoAvanzamento, calettamento, ct, cp,
            ct * rho * giri * giri * Math.Pow(Diametro, 4), cp * rho * giri * giri * giri * Math.Pow(Diametro, 5), tabella.Contiene(rapportoAvanzamento));
    }

    #endregion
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
