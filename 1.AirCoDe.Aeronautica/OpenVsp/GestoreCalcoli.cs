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
    #region Limiti della memoria e del pulsante

    /// <summary>Casi ricordati al massimo, o il doppio di quelli di un giro se sono di piu.</summary>
    private const int Capienza = 64;

    /// <summary>Run spento entro questo tempo da quando si e acceso = pulsante rilasciato; dopo = interruttore spento.</summary>
    public double SecondiPulsante => secondiPulsante;

    #endregion

    #region Giro in corso, richiesta di Run e casi in memoria

    /// <summary>Un giro: gettone della soluzione, numero di casi e chiavi dei casi gia chiesti.</summary>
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

    private readonly object _serratura = new();
    private readonly CalcoloInCorso<T> _calcolo = new();
    private readonly Dictionary<string, T> _memoria = [];
    private readonly List<string> _ordine = [];
    private Giro? _giroAttuale;
    private Richiesta? _richiesta;

    /// <summary>Quando Run e passato da spento ad acceso; null se e spento.</summary>
    private DateTime? _accesoDa;

    #endregion

    #region Apertura e chiusura del giro

    /// <summary>Comincia un giro. Input: gettone della soluzione, numero di casi.</summary>
    /// <remarks>Una soluzione gia annullata puo arrivare dopo quella nuova: non prende il suo posto.</remarks>
    public void ApriGiro(CancellationToken gettone, int casi)
    {
        lock (_serratura)
            if (!gettone.IsCancellationRequested)
                _giroAttuale = new Giro(gettone, casi);
    }

    /// <summary>
    /// Finisce un giro. Se e arrivato in fondo senza essere annullato, la richiesta di Run e soddisfatta e
    /// un calcolo che nessun caso ha chiesto (ingressi cambiati o non validi) si ferma.
    /// </summary>
    public void ChiudiGiro(CancellationToken gettone)
    {
        lock (_serratura)
        {
            if (gettone.IsCancellationRequested || _giroAttuale is null || _giroAttuale.Gettone != gettone)
                return;
            if (!_giroAttuale.Chiavi.Any(_calcolo.Contiene))
                _calcolo.Ferma();
            _richiesta = null;
        }
    }

    #endregion

    #region Memoria dei casi calcolati

    /// <summary>Vero se il caso e in memoria, riuscito o no.</summary>
    public bool Conosce(string chiave)
    {
        lock (_serratura)
            return _memoria.ContainsKey(chiave);
    }

    /// <summary>Mette in memoria un caso calcolato altrove (per esempio riletto da un file); se c'e gia non lo cambia.</summary>
    public void Ricorda(string chiave, T valore)
    {
        lock (_serratura)
            if (!_memoria.ContainsKey(chiave))
                Memorizza(chiave, valore);
    }

    /// <summary>Scrive in memoria e toglie il caso piu vecchio se sono troppi. Va chiamato con la serratura presa.</summary>
    private void Memorizza(string chiave, T valore)
    {
        if (!_memoria.ContainsKey(chiave))
            _ordine.Add(chiave);
        _memoria[chiave] = valore;
        if (_ordine.Count > Math.Max(Capienza, 2 * (_giroAttuale?.Casi ?? 0)))
        {
            _memoria.Remove(_ordine[0]);
            _ordine.RemoveAt(0);
        }
    }

    #endregion

    #region Risultato di un caso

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
        lock (_serratura)
        {
            gettone.ThrowIfCancellationRequested();
            if (_giroAttuale is null || _giroAttuale.Gettone != gettone)
                _giroAttuale = new Giro(gettone, 1);

            giro = _giroAttuale;
            if (giro.Chiuso)
                throw new OperationCanceledException();

            bool primoCaso = giro.Chiavi.Count == 0;
            giro.Chiavi.Add(chiave);

            if (primoCaso)
            {
                double secondiAcceso = _accesoDa is DateTime inizio ? (DateTime.UtcNow - inizio).TotalSeconds : 0.0;
                _accesoDa = esegui ? _accesoDa ?? DateTime.UtcNow : null;

                if (esegui)
                {
                    if (_richiesta is null || _richiesta.Pulsante || _richiesta.PrimaChiave != chiave || _richiesta.Casi != giro.Casi)
                        _richiesta = new Richiesta(chiave, giro.Casi);
                }
                else if (_richiesta is not null)
                {
                    if (_richiesta.PrimaChiave != chiave || _richiesta.Casi != giro.Casi)
                        _richiesta = null;
                    else if (!_richiesta.Pulsante)
                    {
                        if (secondiAcceso <= secondiPulsante)
                            _richiesta.Pulsante = true;
                        else
                        {
                            _richiesta = null;
                            _calcolo.Ferma();
                            giro.Spento = true;
                        }
                    }
                }
            }

            bool inMemoria = _memoria.TryGetValue(chiave, out T? ricordato);
            bool giaFatta = inMemoria && _richiesta is not null && _richiesta.Fatte.Contains(chiave);
            bool chiesta = (esegui || _richiesta is not null) && !giaFatta;
            bool serve = _calcolo.Contiene(chiave) || (chiesta && (!inMemoria || ripeti || !riuscito(ricordato!)));
            if (!serve)
                return inMemoria ? (StatoCalcolo.Pronto, ricordato) : (giro.Spento ? StatoCalcolo.Fermato : StatoCalcolo.DaAvviare, null);
        }

        /* Se il componente viene tolto proprio ora, il lavoro non comincia. */
        T valore = _calcolo.Attendi(chiave, arresto => giro.Chiuso ? throw new OperationCanceledException() : lavoro(arresto), gettone);

        lock (_serratura)
        {
            Memorizza(chiave, valore);
            _richiesta?.Fatte.Add(chiave);
        }

        return (StatoCalcolo.Pronto, valore);
    }

    #endregion

    #region Risultato di un caso che si calcola sempre

    /// <summary>Il risultato di un caso per chi non ha un comando suo: se manca, si calcola.</summary>
    public T Chiedi(string chiave, Func<CancellationToken, T> lavoro, CancellationToken gettone) => Chiedi(chiave, true, lavoro, gettone).Valore!;

    #endregion

    #region Arresto dei calcoli

    /// <summary>
    /// Ferma il calcolo in corso e gli altri casi del giro, e dimentica la richiesta; la memoria resta.
    /// </summary>
    public void Ferma()
    {
        lock (_serratura)
        {
            _richiesta = null;
            _accesoDa = null;
            if (_giroAttuale is not null)
                _giroAttuale.Chiuso = true;
            _calcolo.Ferma();
        }
    }

    #endregion
}
