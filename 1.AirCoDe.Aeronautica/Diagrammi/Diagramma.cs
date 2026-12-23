namespace AirCoDe.Aeronautica.Diagrammi;

/*
 * Modello di un diagramma 2D, indipendente da come verra disegnato.
 *
 * Schema: SEPARAZIONE DATI / DISEGNO. Qui ci sono solo numeri e testi: cosa si disegna.
 * Come si disegna (colori, zoom, mouse) lo decide la finestra in 3.AirCoDe.ComponentiGH2.
 * Cosi lo stesso pannello disegna polare, odografa, resistenze e V-n (DRY), e il calcolo
 * resta provabile senza Rhino.
 */

/// <summary>Ruolo di una serie: la finestra lo traduce in colore e tratto.</summary>
public enum RuoloSerie
{
    /// <summary>Curva principale (tratto pieno, blu).</summary>
    Principale,

    /// <summary>Seconda curva (tratto pieno, verde).</summary>
    Secondaria,

    /// <summary>Terza curva (tratto pieno, arancio).</summary>
    Terziaria,

    /// <summary>Quarta curva (tratto pieno, viola).</summary>
    Quarta,

    /// <summary>Quinta curva (tratto pieno, rosso scuro).</summary>
    Quinta,

    /// <summary>Sesta curva (tratto pieno, ottanio).</summary>
    Sesta,

    /// <summary>Linea di costruzione o di riferimento (tratteggio grigio).</summary>
    Riferimento,

    /// <summary>
    /// Punti calcolati uno per uno, senza linea (puntini viola chiaro): per esempio le planate in trim
    /// disegnate sopra la polare interpolata, per vedere quanto l'interpolazione le segue.
    /// </summary>
    PuntiCalcolati,

    /// <summary>
    /// Tratto fuori dal campo dei dati, estrapolato o non ammissibile (tratteggio grigio): a differenza
    /// di <see cref="Riferimento"/> il mouse ne mostra i valori e il motivo.
    /// </summary>
    FuoriCampo,
}

/// <summary>
/// Un punto del diagramma, con il testo da mostrare al passaggio del mouse.
/// </summary>
/// <remarks>Descrizione su piu righe (\n): tutti i valori del punto, non solo X e Y.</remarks>
public readonly record struct PuntoDiagramma(double X, double Y, string Descrizione);

/// <summary>Una curva del diagramma: spezzata per i punti nell'ordine dato.</summary>
/// <remarks>Tratteggiata: stesso colore del ruolo ma a tratti, per distinguere due curve della stessa famiglia.</remarks>
public sealed record SerieDiagramma(string Nome, RuoloSerie Ruolo, IReadOnlyList<PuntoDiagramma> Punti, bool Tratteggiata = false);

/// <summary>Punto notevole: pallino colorato, unito al suo nome da una linea.</summary>
public sealed record PuntoNotevoleDiagramma(string Nome, PuntoDiagramma Punto);

/// <summary>Secondo asse verticale, a destra: valore = Inizio + Pendenza * Y dell'asse di sinistra.</summary>
public sealed record AsseDestro(string Nome, double Inizio, double Pendenza);

/// <summary>
/// Diagramma completo: assi, curve, punti notevoli, punto di lavoro e avviso.
/// </summary>
/// <remarks>
/// AsseYVersoIlBasso: true per l'odografa, dove Vz (discesa) cresce verso il basso come
/// negli appunti. Avviso: testo che la finestra fa lampeggiare in alto a destra (punto
/// notevole raggiunto, limite superato); null se non c'e niente da segnalare.
/// Destro: secondo asse verticale, facoltativo.
/// </remarks>
public sealed record Diagramma(
    string Titolo,
    string AsseX,
    string AsseY,
    bool AsseYVersoIlBasso,
    IReadOnlyList<SerieDiagramma> Serie,
    IReadOnlyList<PuntoNotevoleDiagramma> PuntiNotevoli,
    PuntoDiagramma? PuntoEsercizio,
    string? Avviso,
    AsseDestro? Destro = null);
