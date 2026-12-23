namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>Cosa ha trovato <see cref="GestoreCalcoli{T}.Chiedi"/>.</summary>
public enum StatoCalcolo
{
    /// <summary>Il valore c'e: appena calcolato o in memoria.</summary>
    Pronto,

    /// <summary>Nessun calcolo per questi ingressi: serve Run.</summary>
    DaAvviare,

    /// <summary>Il calcolo era in corso e Run e stato spento: fermato.</summary>
    Fermato,
}

/// <summary>
/// Decide quando un componente lancia VSPAERO, quando aspetta, quando si ferma e cosa ricorda.
/// </summary>
/// <remarks>
/// Un "giro" e una soluzione di Grasshopper sul componente: contiene un calcolo per ogni caso (per esempio
/// due condizioni di volo), chiesti uno dopo l'altro. Regole:
///   Run acceso: calcola i casi che non sono in memoria;
///   pulsante: premere e rilasciare avvia due giri e il primo viene annullato al rilascio. Il giro del
///     rilascio finisce il lavoro: aspetta il caso in corso e calcola anche quelli non ancora iniziati;
///   interruttore spento durante un calcolo: il calcolo si ferma. Si distingue dal pulsante dal tempo
///     passato da quando Run si e acceso (<see cref="SecondiPulsante"/>);
///   ingressi cambiati: il calcolo che non serve piu a nessun caso del giro si ferma;
///   anche i calcoli non riusciti si ricordano: rilasciando il pulsante l'errore resta visibile.
/// Il giro si riconosce dal gettone della soluzione: uno annullato e superato non tocca piu nulla.
/// </remarks>
/// <param name="riuscito">Dice se un valore e un calcolo riuscito.</param>
/// <param name="ripeti">Vero se Run ricalcola anche un caso riuscito in memoria (serve quando l'effetto e un file).</param>
/// <param name="secondiPulsante">Vedi <see cref="SecondiPulsante"/>.</param>
public sealed class GestoreCalcoli<T>(Func<T, bool> riuscito, bool ripeti = false, double secondiPulsante = 3.0) where T : class
{
    /// <summary>Casi ricordati al massimo, o il doppio di quelli di un giro se sono di piu.</summary>
    private const int Capienza = 64;

    /// <summary>Run spento entro questo tempo da quando si e acceso = pulsante rilasciato; dopo = interruttore spento.</summary>
    public double SecondiPulsante => secondiPulsante;

    private sealed class Giro(CancellationToken gettone, int casi)
    {
        public CancellationToken Gettone { get; } = gettone;
        public int Casi { get; } = casi;
        public HashSet<string> Chiavi { get; } = [];

        /// <summary>Run spento durante il calcolo: i casi che mancano sono stati fermati.</summary>
        public bool Spento { get; set; }

        /// <summary>Componente tolto dal documento: questo giro non avvia piu nulla.</summary>
        public bool Chiuso { get; set; }
    }

    /// <summary>Quello che Run ha chiesto e non e ancora finito.</summary>
    private sealed class Richiesta(string primaChiave, int casi)
    {
        public string PrimaChiave { get; } = primaChiave;
        public int Casi { get; } = casi;
        public bool Pulsante { get; set; }
        public HashSet<string> Fatte { get; } = [];
    }

    private readonly object serratura = new();
    private readonly CalcoloInCorso<T> calcolo = new();
    private readonly Dictionary<string, T> memoria = [];
    private readonly List<string> ordine = [];
    private Giro? giroAttuale;
    private Richiesta? richiesta;

    /// <summary>Quando Run e passato da spento ad acceso; null se e spento.</summary>
    private DateTime? accesoDa;

    /// <summary>Comincia un giro. Input: gettone della soluzione, numero di casi.</summary>
    /// <remarks>Una soluzione gia annullata puo arrivare dopo quella nuova: non prende il suo posto.</remarks>
    public void ApriGiro(CancellationToken gettone, int casi)
    {
        lock (serratura)
            if (!gettone.IsCancellationRequested)
                giroAttuale = new Giro(gettone, casi);
    }

    /// <summary>
    /// Finisce un giro. Se e arrivato in fondo senza essere annullato, la richiesta di Run e soddisfatta e
    /// un calcolo che nessun caso ha chiesto (ingressi cambiati o non validi) si ferma.
    /// </summary>
    public void ChiudiGiro(CancellationToken gettone)
    {
        lock (serratura)
        {
            if (gettone.IsCancellationRequested || giroAttuale is null || giroAttuale.Gettone != gettone)
                return;
            if (!giroAttuale.Chiavi.Any(calcolo.Contiene))
                calcolo.Ferma();
            richiesta = null;
        }
    }

    /// <summary>Vero se il caso e in memoria, riuscito o no.</summary>
    public bool Conosce(string chiave)
    {
        lock (serratura)
            return memoria.ContainsKey(chiave);
    }

    /// <summary>Mette in memoria un caso calcolato altrove (per esempio riletto da un file); se c'e gia non lo cambia.</summary>
    public void Ricorda(string chiave, T valore)
    {
        lock (serratura)
            if (!memoria.ContainsKey(chiave))
                Memorizza(chiave, valore);
    }

    /// <summary>Scrive in memoria e toglie il caso piu vecchio se sono troppi. Va chiamato con la serratura presa.</summary>
    private void Memorizza(string chiave, T valore)
    {
        if (!memoria.ContainsKey(chiave))
            ordine.Add(chiave);
        memoria[chiave] = valore;
        if (ordine.Count > Math.Max(Capienza, 2 * (giroAttuale?.Casi ?? 0)))
        {
            memoria.Remove(ordine[0]);
            ordine.RemoveAt(0);
        }
    }

    /// <summary>
    /// Il risultato di un caso: dalla memoria, dal calcolo in corso o da uno nuovo.
    /// </summary>
    /// <remarks>
    /// Input: chiave che identifica gli ingressi, Run, calcolo da eseguire, gettone del giro.
    /// Output: stato e valore (anche di un calcolo non riuscito: lo giudica chi chiama). Aspetta la fine
    /// del calcolo; se il giro viene annullato lancia OperationCanceledException e il calcolo continua.
    /// </remarks>
    public (StatoCalcolo Stato, T? Valore) Chiedi(string chiave, bool esegui, Func<CancellationToken, T> lavoro, CancellationToken gettone)
    {
        Giro giro;
        lock (serratura)
        {
            gettone.ThrowIfCancellationRequested();
            if (giroAttuale is null || giroAttuale.Gettone != gettone)
                giroAttuale = new Giro(gettone, 1);

            giro = giroAttuale;
            if (giro.Chiuso)
                throw new OperationCanceledException();

            bool primo = giro.Chiavi.Count == 0;
            giro.Chiavi.Add(chiave);

            if (primo)
            {
                double secondiAcceso = accesoDa is DateTime inizio ? (DateTime.UtcNow - inizio).TotalSeconds : 0.0;
                accesoDa = esegui ? accesoDa ?? DateTime.UtcNow : null;

                if (esegui)
                {
                    if (richiesta is null || richiesta.Pulsante || richiesta.PrimaChiave != chiave || richiesta.Casi != giro.Casi)
                        richiesta = new Richiesta(chiave, giro.Casi);
                }
                else if (richiesta is not null)
                {
                    if (richiesta.PrimaChiave != chiave || richiesta.Casi != giro.Casi)
                        richiesta = null;
                    else if (!richiesta.Pulsante)
                    {
                        if (secondiAcceso <= secondiPulsante)
                            richiesta.Pulsante = true;
                        else
                        {
                            richiesta = null;
                            calcolo.Ferma();
                            giro.Spento = true;
                        }
                    }
                }
            }

            bool inMemoria = memoria.TryGetValue(chiave, out T? ricordato);
            bool giaFatta = inMemoria && richiesta is not null && richiesta.Fatte.Contains(chiave);
            bool chiesta = (esegui || richiesta is not null) && !giaFatta;
            bool serve = calcolo.Contiene(chiave) || (chiesta && (!inMemoria || ripeti || !riuscito(ricordato!)));
            if (!serve)
                return inMemoria ? (StatoCalcolo.Pronto, ricordato) : (giro.Spento ? StatoCalcolo.Fermato : StatoCalcolo.DaAvviare, null);
        }

        /* Se il componente viene tolto proprio ora, il lavoro non comincia. */
        T valore = calcolo.Attendi(chiave, arresto => giro.Chiuso ? throw new OperationCanceledException() : lavoro(arresto), gettone);

        lock (serratura)
        {
            Memorizza(chiave, valore);
            richiesta?.Fatte.Add(chiave);
        }

        return (StatoCalcolo.Pronto, valore);
    }

    /// <summary>
    /// Ferma il calcolo in corso e gli altri casi del giro, e dimentica la richiesta; la memoria resta.
    /// </summary>
    public void Ferma()
    {
        lock (serratura)
        {
            richiesta = null;
            accesoDa = null;
            if (giroAttuale is not null)
                giroAttuale.Chiuso = true;
            calcolo.Ferma();
        }
    }
}
