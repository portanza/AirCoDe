namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Una striscia del carico in apertura calcolato da VSPAERO (risultato "VSPAERO_Load").
/// </summary>
/// <remarks>
/// Input: i campi Yavg, cl e cdi della striscia, letti dall'uscita dello script.
/// Output: valore immutabile. Y e nella terna OpenVSP (positivo verso l'ala destra) e nelle
/// unita del modello (per AirCoDe: metri). cl e cdi sono riferiti alla corda locale.
/// </remarks>
public sealed record StazioneCarico(
    /* Yavg: posizione in apertura del centro della striscia. */
    double Y,
    /* cl: coefficiente di portanza della sezione. */
    double Cl,
    /* cdi: coefficiente di resistenza indotta della sezione. */
    double Cdi);

/// <summary>
/// Esito di un calcolo VSPAERO a un punto: CL dell'ala e carico striscia per striscia.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="LettoreUscitaVspAero"/>.
/// Output: CL (CLtot di VSPAERO, riferito alla Sref dell'ala), stazioni ordinate per Y,
/// corda di riferimento usata da VSPAERO per i momenti (null se non stampata). AirCoDe la impone
/// (RefFlag = 0): cref = S/b dell'ala, la corda media geometrica, non la MAC
/// (<see cref="RiferimentiVspAero.Da"/>). Con RefFlag = 1 la sceglieva VSPAERO, e sul modello
/// dell'utente non era S/b (0.765 m).
/// </remarks>
public sealed record RisultatoCaricoApertura(double CL, IReadOnlyList<StazioneCarico> Stazioni, double? CordaRiferimento);
