using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;

namespace AirCoDe.Interfaccia;

/// <summary>Come la finestra mostra un parametro: numero, intero, angolo in gradi, scelta da elenco.</summary>
public enum TipoParametroFinestra
{
    Numero,
    Intero,
    AngoloGradi,
    Scelta,
}

/// <summary>
/// Un ingresso del componente regolabile anche dalla finestra: nome, limiti, predefinito.
/// </summary>
/// <remarks>
/// Pattern: UNA SOLA FONTE per limiti e predefiniti (DRY). Il componente usa questi record
/// sia per creare gli ingressi GH2 (<see cref="ComeUiNumber"/>, <see cref="ComeUiInteger"/>)
/// sia per costruire gli slider della finestra: cambiando un limite qui, cambia ovunque.
/// </remarks>
/// <param name="IndiceIngresso">Indice dell'ingresso nel componente.</param>
/// <param name="Nome">Nome visibile, uguale al nome dell'ingresso.</param>
/// <param name="Tipo">Come mostrarlo nella finestra.</param>
/// <param name="Minimo">Valore minimo dello slider.</param>
/// <param name="Massimo">Valore massimo dello slider.</param>
/// <param name="Predefinito">Valore iniziale dell'ingresso.</param>
/// <param name="Decimali">Cifre decimali mostrate.</param>
/// <param name="Voci">Solo per <see cref="TipoParametroFinestra.Scelta"/>: le voci, nell'ordine dei valori 0, 1, 2...</param>
public sealed record ParametroFinestra(
    int IndiceIngresso,
    string Nome,
    TipoParametroFinestra Tipo,
    decimal Minimo,
    decimal Massimo,
    decimal Predefinito,
    int Decimali,
    string[]? Voci = null)
{
    /// <summary>Suggerimento per il controllo GH2 (hint) di un ingresso numerico: decimali, predefinito, minimo, massimo.</summary>
    public UiNumber ComeUiNumber() => new(Decimali, Predefinito, Minimo, Massimo);

    /// <summary>Suggerimento per il controllo GH2 (hint) di un ingresso intero: predefinito, minimo, massimo.</summary>
    public UiInteger ComeUiInteger() => new((int)Predefinito, (int)Minimo, (int)Massimo);
}

/// <summary>
/// Cio che la finestra deve sapere del componente, senza conoscere Grasshopper.
/// </summary>
/// <remarks>
/// Pattern: INTERFACCIA come contratto (la D di SOLID, dipendere da astrazioni). La finestra
/// parla solo con questo contratto; e il componente a tradurlo in parametri GH2. Cosi la
/// finestra non sa nulla di Parameter&lt;T&gt; e si potrebbe riusare per un altro componente.
/// </remarks>
public interface ISorgenteParametri
{
    /// <summary>Vero se l'ingresso e collegato a un filo: allora comanda il filo e la finestra non lo modifica.</summary>
    bool IngressoCollegato(int indiceIngresso);

    /// <summary>Valore salvato nell'ingresso (gli angoli in gradi).</summary>
    double LeggiValore(int indiceIngresso);

    /// <summary>Scrive il valore nell'ingresso e chiede di ricalcolare.</summary>
    void ScriviValore(int indiceIngresso, double valore);
}
