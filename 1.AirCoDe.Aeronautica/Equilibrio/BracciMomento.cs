using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Braccio di una superficie portante rispetto al punto di riferimento dei momenti.
/// </summary>
/// <remarks>
/// Valori in metri, terna OpenVSP (X verso coda, Y verso destra, Z in alto).
/// Il braccio si misura fino al centro aerodinamico stimato della superficie (quarto della
/// sua MAC): e li che si applica la portanza della superficie senza momento proprio che
/// cambi con l'incidenza (Raymer 4.3 e 16.3).
/// </remarks>
public sealed record BraccioSuperficie(
    /* Nome della superficie (ingresso Name). */
    string Nome,
    /* Centro aerodinamico stimato: quarto della MAC. */
    Punto3D CentroAerodinamico,
    /* Superficie di riferimento della superficie (in pianta, nel suo piano), m2. */
    double Superficie,
    /* x_ac - x_rif: positivo se il centro aerodinamico sta dietro il riferimento. */
    double BraccioLongitudinale,
    /* z_ac - z_rif: positivo se il centro aerodinamico sta sopra il riferimento. */
    double BraccioVerticale);

/// <summary>
/// Bracci di ala e piani di coda rispetto a un punto di riferimento comune, e coefficienti di
/// volume di coda: i dati geometrici per scrivere l'equilibrio dei momenti.
/// </summary>
/// <remarks>
/// Input: le definizioni delle superfici (dominio, metri, terna OpenVSP) e il punto di
/// riferimento. Output: valore immutabile.
///
/// Punto di riferimento (scelta di Luca, 21 dic 2026): il baricentro, se c'e; altrimenti il
/// centro aerodinamico dell'ala (quarto della MAC), che e il punto da cui il Raymer misura i
/// bracci di coda e quello attorno a cui sta il baricentro di un aliante. Le posizioni dei
/// componenti restano misurate dal datum (muso), come X/Z Location di OpenVSP.
///
/// Coefficienti di volume (Raymer, eq. 6.28 e 6.29, "tail volume coefficient"):
///   c_HT = L_HT S_HT / (c_W S_W)        c_VT = L_VT S_VT / (b_W S_W)
/// con L misurato fra il quarto della MAC dell'ala e quello della coda: NON dipendono dal
/// riferimento scelto, si calcolano sempre dal centro aerodinamico dell'ala.
/// </remarks>
public sealed record BracciMomento(
    /* Punto di riferimento dei momenti, terna OpenVSP, metri. */
    Punto3D Riferimento,
    /* true = nessun baricentro dato: il riferimento e il centro aerodinamico dell'ala. */
    bool RiferimentoSulCentroAerodinamicoAla,
    BraccioSuperficie Ala,
    BraccioSuperficie? PianoOrizzontale,
    BraccioSuperficie? Deriva,
    /* c_HT del Raymer; null senza piano orizzontale. */
    double? VolumeCodaOrizzontale,
    /* c_VT del Raymer; null senza deriva. */
    double? VolumeCodaVerticale)
{
    #region Bracci e coefficienti di volume di coda

    /// <summary>
    /// Calcola bracci e coefficienti di volume.
    /// </summary>
    /// <remarks>
    /// Input: ala (obbligatoria), piano orizzontale e deriva (facoltativi), riferimento
    /// (null = centro aerodinamico dell'ala). Tutte le definizioni devono essere valide.
    /// Output: i bracci; le superfici mancanti restano null.
    /// </remarks>
    public static BracciMomento Calcola(
        DefinizioneAla ala,
        DefinizioneAla? pianoOrizzontale,
        DefinizioneAla? deriva,
        Punto3D? riferimento)
    {
        CaratteristicheAla caratteristicheAla = CaratteristicheAla.Calcola(ala);
        Punto3D fuocoAla = CentroAerodinamico(ala);
        Punto3D polo = riferimento ?? fuocoAla;

        BraccioSuperficie braccioAla = Braccio(ala, polo);
        BraccioSuperficie? braccioOrizzontale = pianoOrizzontale is null ? null : Braccio(pianoOrizzontale, polo);
        BraccioSuperficie? braccioDeriva = deriva is null ? null : Braccio(deriva, polo);

        /* Volumi di coda: L dal fuoco dell'ala, qualunque sia il riferimento (definizione del Raymer). */
        double? volumeOrizzontale = braccioOrizzontale is null
            ? null
            : (braccioOrizzontale.CentroAerodinamico.X - fuocoAla.X) * braccioOrizzontale.Superficie
              / (caratteristicheAla.CordaMediaAerodinamica * caratteristicheAla.Superficie);

        double? volumeVerticale = braccioDeriva is null
            ? null
            : (braccioDeriva.CentroAerodinamico.X - fuocoAla.X) * braccioDeriva.Superficie
              / (caratteristicheAla.Apertura * caratteristicheAla.Superficie);

        return new BracciMomento(polo, riferimento is null, braccioAla, braccioOrizzontale, braccioDeriva, volumeOrizzontale, volumeVerticale);
    }

    /// <summary>
    /// Centro aerodinamico stimato di una superficie: quarto della sua MAC.
    /// </summary>
    /// <remarks>
    /// Input: definizione valida. Output: punto in terna OpenVSP. Per una superficie simmetrica
    /// sta sul piano di simmetria (Y = 0); per una deriva sta alla quota della sua MAC.
    /// </remarks>
    public static Punto3D CentroAerodinamico(DefinizioneAla superficie)
        => CordaMediaAerodinamica
            .Calcola(CalcolatoreSezioniAla.Calcola(superficie), superficie.AsseApertura)
            .CentroAerodinamico(superficie.Simmetrica);

    /// <summary>Braccio di una superficie rispetto al polo.</summary>
    private static BraccioSuperficie Braccio(DefinizioneAla superficie, Punto3D polo)
    {
        Punto3D fuoco = CentroAerodinamico(superficie);
        return new BraccioSuperficie(
            superficie.Nome,
            fuoco,
            CaratteristicheAla.Calcola(superficie).Superficie,
            fuoco.X - polo.X,
            fuoco.Z - polo.Z);
    }

    #endregion
}
