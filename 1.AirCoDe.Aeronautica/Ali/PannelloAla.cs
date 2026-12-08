namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Un pannello di semiala: il tratto trapezio fra due sezioni consecutive.
/// </summary>
/// <remarks>
/// Input: le grandezze del pannello e della sua sezione esterna.
/// Output: valore immutabile, uno a uno con il gruppo "XSec_i" (i >= 1) di un'ala OpenVSP.
/// La sezione interna non e qui: e la sezione esterna del pannello precedente, oppure la
/// radice di <see cref="DefinizioneAla"/>. Cosi ogni corda compare una volta sola, come in
/// OpenVSP, dove Root_Chord del pannello i e sempre uguale a Tip_Chord del pannello i-1.
/// Lunghezze nelle unita del modello (OpenVSP non ha unita), angoli in gradi come in OpenVSP.
/// </remarks>
public sealed record PannelloAla(
    /* Span: lunghezza del pannello misurata lungo il diedro (non proiettata in pianta). */
    double Apertura,
    /* Tip_Chord: corda della sezione esterna. */
    double CordaEstremita,
    /* Sweep: freccia, misurata alla frazione di corda PosizioneFreccia. */
    double FrecciaGradi,
    /* Sweep_Location: 0 = bordo d'entrata, 0.25 = quarto di corda, 1 = bordo d'uscita. */
    double PosizioneFreccia,
    /* Dihedral: diedro assoluto del pannello, positivo con l'estremita in alto. */
    double DiedroGradi,
    /* Twist: svergolamento assoluto della sezione esterna, positivo cabra (LE in alto). */
    double TwistEstremitaGradi,
    /* File del profilo della sezione esterna (.dat); null = nessun profilo indicato. */
    string? ProfiloEstremita);
