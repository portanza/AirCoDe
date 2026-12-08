using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Definizione completa di un'ala: radice, pannelli, posizione nel velivolo.
/// </summary>
/// <remarks>
/// Input: i dati di progetto, come stanno nel master Excel o in un'ala OpenVSP.
/// Output: valore immutabile che e la fonte unica dell'ala. Da qui partono sia la geometria
/// Rhino (<see cref="CalcolatoreSezioniAla"/>) sia lo scambio con OpenVSP, nei due versi.
///
/// Corrispondenza con OpenVSP (gruppo del parametro fra parentesi):
///   CordaRadice      -> Root_Chord (XSec_1)
///   TwistRadiceGradi -> Twist (XSec_0)
///   PosizioneTwist   -> Twist_Location (tutte le XSec)
///   Pannelli[i-1]    -> XSec_i
///   PosizioneRadice  -> X/Y/Z_Rel_Location (XForm), in terna OpenVSP
///   IncidenzaGradi   -> Y_Rel_Rotation (XForm), positiva cabra
///   Simmetrica       -> Sym_Planar_Flag = XZ (Sym)
///
/// La terna e quella di OpenVSP (X verso coda, Y verso l'ala destra, Z in alto): la mappa
/// dei parametri resta un'identita, e il passaggio alla terna Rhino si fa una volta sola,
/// nella geometria.
/// </remarks>
public sealed record DefinizioneAla(
    /* Nome dell'ala, come il nome del Geom in OpenVSP. */
    string Nome,
    /* Corda della sezione di radice. */
    double CordaRadice,
    /* Svergolamento assoluto della radice, positivo cabra. */
    double TwistRadiceGradi,
    /* File del profilo di radice (.dat); null = nessun profilo indicato. */
    string? ProfiloRadice,
    /* Punto di rotazione del twist in frazione di corda, uguale per tutte le sezioni. */
    double PosizioneTwist,
    /* Pannelli dalla radice all'estremita: almeno uno. */
    IReadOnlyList<PannelloAla> Pannelli,
    /* Bordo d'entrata della radice (prima del twist), in terna OpenVSP. */
    Punto3D PosizioneRadice,
    /* Calettamento dell'intera ala, positivo cabra, attorno al bordo d'entrata di radice. */
    double IncidenzaGradi,
    /* true = ala simmetrica rispetto al piano XZ (si costruisce anche la semiala sinistra). */
    bool Simmetrica)
{
    #region Lettura per sezione

    /// <summary>Numero di sezioni: una in piu dei pannelli (la radice).</summary>
    public int NumeroSezioni => Pannelli.Count + 1;

    /// <summary>Corda della sezione indicata (0 = radice).</summary>
    public double Corda(int indiceSezione)
        => indiceSezione == 0 ? CordaRadice : Pannelli[indiceSezione - 1].CordaEstremita;

    /// <summary>Svergolamento assoluto della sezione indicata (0 = radice), in gradi.</summary>
    public double TwistGradi(int indiceSezione)
        => indiceSezione == 0 ? TwistRadiceGradi : Pannelli[indiceSezione - 1].TwistEstremitaGradi;

    /// <summary>File del profilo della sezione indicata (0 = radice), oppure null.</summary>
    public string? Profilo(int indiceSezione)
        => indiceSezione == 0 ? ProfiloRadice : Pannelli[indiceSezione - 1].ProfiloEstremita;

    #endregion

    #region Validazione

    /// <summary>
    /// Controlla che la definizione descriva un'ala costruibile.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: elenco dei problemi trovati, vuoto se l'ala e valida.
    /// Restituisce messaggi invece di sollevare eccezioni: chi chiama (un componente, un
    /// lettore di file) decide come mostrarli.
    /// </remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];

        if (Pannelli is null || Pannelli.Count == 0)
        {
            problemi.Add("Serve almeno un pannello.");
            return problemi;
        }

        if (!(CordaRadice > CostantiNumeriche.TolleranzaGeometrica))
            problemi.Add("La corda di radice deve essere maggiore di zero.");

        if (PosizioneTwist is < 0.0 or > 1.0)
            problemi.Add("La posizione del twist deve stare fra 0 e 1 (frazione di corda).");

        for (int i = 0; i < Pannelli.Count; i++)
        {
            PannelloAla pannello = Pannelli[i];
            string quale = $"Pannello {i + 1}";

            if (!(pannello.Apertura > CostantiNumeriche.TolleranzaGeometrica))
                problemi.Add($"{quale}: l'apertura (Span) deve essere maggiore di zero.");

            if (!(pannello.CordaEstremita > CostantiNumeriche.TolleranzaGeometrica))
                problemi.Add($"{quale}: la corda di estremita deve essere maggiore di zero.");

            if (pannello.PosizioneFreccia is < 0.0 or > 1.0)
                problemi.Add($"{quale}: la posizione della freccia deve stare fra 0 e 1.");

            if (Math.Abs(pannello.FrecciaGradi) >= 89.0)
                problemi.Add($"{quale}: freccia di {pannello.FrecciaGradi} gradi non costruibile.");

            if (Math.Abs(pannello.DiedroGradi) >= 90.0)
                problemi.Add($"{quale}: diedro di {pannello.DiedroGradi} gradi non costruibile.");
        }

        return problemi;
    }

    #endregion

    /// <summary>
    /// Riassunto leggibile, mostrato da Grasshopper quando si guarda il dato.
    /// </summary>
    public override string ToString()
        => $"Wing \"{Nome}\": {Pannelli.Count} panel(s), root chord {CordaRadice:G4}" + (Simmetrica ? ", symmetric" : "");
}
