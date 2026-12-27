namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Un tratto di semiala (Wing Segment): la parte trapezia fra due sezioni consecutive.
/// </summary>
/// <remarks>
/// Non si chiama "pannello" per non confonderlo con i pannelli dei solutori (VLM, VSPAERO).
/// Input: le grandezze del tratto e della sua sezione esterna.
/// Output: valore immutabile, uno a uno con il gruppo "XSec_i" (i >= 1) di un'ala OpenVSP.
/// La sezione interna non e qui: e la sezione esterna del tratto precedente, oppure la
/// radice di <see cref="DefinizioneAla"/>. Cosi ogni corda compare una volta sola, come in
/// OpenVSP, dove Root_Chord del tratto i e sempre uguale a Tip_Chord del tratto i-1.
/// Lunghezze nelle unita del modello (OpenVSP non ha unita), angoli in gradi come in OpenVSP.
/// </remarks>
public sealed record TrattoAla(
    /* Span: lunghezza del tratto misurata lungo il diedro (non proiettata in pianta). */
    double Apertura,
    /* Tip_Chord: corda della sezione esterna. */
    double CordaEstremita,
    /* Sweep: freccia, misurata alla frazione di corda PosizioneFreccia. */
    double FrecciaGradi,
    /* Sweep_Location: 0 = bordo d'entrata, 0.25 = quarto di corda, 1 = bordo d'uscita. */
    double PosizioneFreccia,
    /* Dihedral: diedro assoluto del tratto, positivo con l'estremita in alto. */
    double DiedroGradi,
    /* Twist: svergolamento assoluto della sezione esterna, positivo cabra (LE in alto). */
    double TwistEstremitaGradi,
    /* File del profilo della sezione esterna (.dat); null = nessun profilo indicato. */
    string? ProfiloEstremita)
{
    /// <summary>
    /// Vero se la sezione esterna sta dentro una punta raccordata (<see cref="RaccordoEstremita"/>): non l'ha data il
    /// progettista, quindi non vuole una centina e non conta come tratto.
    /// </summary>
    public bool Intermedio { get; init; }

    /// <summary>Come curva la punta raccordata di cui questo tratto e un pezzo; null se il tratto non lo e.</summary>
    public FormaPunta? Forma { get; init; }
}
