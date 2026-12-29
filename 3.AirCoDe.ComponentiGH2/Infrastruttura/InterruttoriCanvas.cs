using Grasshopper2.Doc;
using Grasshopper2.Parameters.Special;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Gli interruttori (Boolean Toggle) che comandano tutta la definizione: si riconoscono dal nome, in qualunque punto del canvas e senza fili.
/// </summary>
internal static class InterruttoriCanvas
{
    /// <summary>Mostra le etichette nel viewport. Senza l'interruttore si vedono.</summary>
    internal const string Etichette = "Show Labels";

    /// <summary>
    /// Un interruttore per ogni tipo di etichetta: si vedono se sono accesi questo e <see cref="Etichette"/>. Senza l'interruttore si vedono.
    /// Quello dei flussi spegne anche i nastri e le frecce di Shear Flow (<see cref="ComponenteAirCoDe.DisegnoDelTipo"/>); quello della
    /// portanza anche i nastri e le curve del carico in apertura (<see cref="ComponenteAirCoDe.DisegnoDelleUscite"/>).
    /// </summary>
    internal static readonly IReadOnlyDictionary<TipoEtichetta, string> EtichettePerTipo = new Dictionary<TipoEtichetta, string>
    {
        [TipoEtichetta.Forze] = "Show Force Labels",
        [TipoEtichetta.Velocita] = "Show Velocity Labels",
        [TipoEtichetta.Accelerazioni] = "Show Acceleration Labels",
        [TipoEtichetta.Flussi] = "Show Flow Labels",
        [TipoEtichetta.Assi] = "Show Axis Labels",
        [TipoEtichetta.Masse] = "Show Mass Labels",
        [TipoEtichetta.Quote] = "Show Dimension Labels",
        [TipoEtichetta.Portanza] = "Show Lift Distribution",
    };

    /// <summary>I tipi di etichetta spenti nel documento.</summary>
    internal static IReadOnlySet<TipoEtichetta> EtichetteSpente(Document? documento)
    {
        ToggleObject[] spenti = [.. documento?.Objects.ActiveObjects.OfType<ToggleObject>().Where(interruttore => !interruttore.ToggleState) ?? []];
        return EtichettePerTipo.Where(tipo => spenti.Any(interruttore => SiChiama(interruttore, tipo.Value))).Select(tipo => tipo.Key).ToHashSet();
    }

    /// <summary>Accende le analisi di meccanica del volo e di struttura. Senza l'interruttore sono spente.</summary>
    internal const string Analisi = "Run Analyses";

    /// <summary>
    /// Il riferimento da cui si guarda: acceso, la terra (<see cref="VistaDaTerra"/>, solo forze vere); spento o senza l'interruttore, il velivolo, con le forze d'inerzia.
    /// </summary>
    internal const string VistaTerra = "Earth View";

    /// <summary>Vero se l'interruttore porta quel nome.</summary>
    /// <remarks>Chi lo rinomina sul canvas cambia UserName; DisplayName di un interruttore resta quello con cui e nato.</remarks>
    internal static bool SiChiama(ToggleObject interruttore, string nome)
        => string.Equals((string.IsNullOrWhiteSpace(interruttore.UserName) ? interruttore.DisplayName : interruttore.UserName)?.Trim(), nome, StringComparison.OrdinalIgnoreCase);

    /// <summary>Lo stato dell'interruttore con quel nome; null se non c'e. Con due uguali ne basta uno spento per spegnere.</summary>
    internal static bool? Stato(Document? documento, string nome)
        => documento?.Objects.ActiveObjects.OfType<ToggleObject>().Where(interruttore => SiChiama(interruttore, nome)).ToArray() is { Length: > 0 } trovati
            ? trovati.All(interruttore => interruttore.ToggleState) : null;
}

/// <summary>Che cosa dice un'etichetta: decide quale interruttore del canvas la mostra.</summary>
internal enum TipoEtichetta
{
    /// <summary>Senza un interruttore suo: la nasconde solo quello di tutte.</summary>
    Altro,

    /// <summary>Forze e momenti e i punti dove agiscono.</summary>
    Forze,

    /// <summary>Velocita e vento.</summary>
    Velocita,

    /// <summary>Accelerazioni e velocita angolare.</summary>
    Accelerazioni,

    /// <summary>Flussi di taglio e sollecitazioni della struttura.</summary>
    Flussi,

    /// <summary>Assi delle terne e angoli.</summary>
    Assi,

    /// <summary>Masse e baricentri.</summary>
    Masse,

    /// <summary>Quote e bracci.</summary>
    Quote,

    /// <summary>Distribuzione di portanza lungo l'apertura.</summary>
    Portanza,
}
