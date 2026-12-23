using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>
/// Definizione di una fusoliera: nome, posizione del naso, lunghezza e sezioni trasversali.
/// </summary>
/// <remarks>
/// Input: le sezioni come le taglia la geometria (componente Fuselage) o come le da il progettista.
/// Output: valore immutabile, fonte unica della fusoliera per OpenVSP e per le sue grandezze
/// (<see cref="CaratteristicheFusoliera"/>).
///
/// Terna di OpenVSP (X verso coda, Y verso l'ala destra, Z in alto), in metri, come
/// <see cref="Ali.DefinizioneAla"/>. Corrispondenza con la Geom FUSELAGE di OpenVSP:
///   Nome            -> nome del Geom
///   PosizioneNaso   -> X/Y/Z_Rel_Location (XForm): l'origine della Geom e il naso
///   Lunghezza       -> Length (Design)
///   Sezioni[i]      -> XSec_i: Stazione / Lunghezza = XLocPercent; il centro della sezione
///                      diviso per la lunghezza = YLocPercent, ZLocPercent; il contorno, centrato,
///                      = SetXSecPnts di una XS_FILE_FUSE (una sezione degenere = XS_POINT).
/// La prima sezione sta al naso (stazione 0), l'ultima alla coda (stazione = Lunghezza):
/// OpenVSP misura le stazioni in frazione della lunghezza, da 0 a 1.
/// </remarks>
public sealed record DefinizioneFusoliera(
    /* Nome della fusoliera, come il nome del Geom in OpenVSP. */
    string Nome,
    /* Naso: punto dell'asse da cui si misurano stazioni e contorni, in terna OpenVSP [m]. */
    Punto3D PosizioneNaso,
    /* Lunghezza dal naso alla coda lungo X [m]. */
    double Lunghezza,
    /* Sezioni dal naso alla coda, stazioni crescenti da 0 a Lunghezza. */
    IReadOnlyList<SezioneFusoliera> Sezioni)
{
    #region Controllo della fusoliera prima di costruirla in OpenVSP

    /// <summary>Scarto ammesso fra la prima e l'ultima stazione e 0 e la lunghezza, in frazione della lunghezza.</summary>
    public const double TolleranzaStazioni = 1e-6;

    /// <summary>
    /// Controlla che la fusoliera si possa costruire in OpenVSP.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: problemi in italiano, vuoto se la fusoliera e valida.
    /// Servono: un nome, una lunghezza positiva, almeno tre sezioni (naso, una intermedia, coda)
    /// a stazioni crescenti che vanno da 0 alla lunghezza, ciascuna valida, e almeno una
    /// sezione non degenere.
    /// </remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];

        if (string.IsNullOrWhiteSpace(Nome))
            problemi.Add("Serve il nome della fusoliera.");

        if (!double.IsFinite(PosizioneNaso.X) || !double.IsFinite(PosizioneNaso.Y) || !double.IsFinite(PosizioneNaso.Z))
            problemi.Add("La posizione del naso non e finita.");

        if (!(Lunghezza > CostantiNumeriche.TolleranzaGeometrica) || !double.IsFinite(Lunghezza))
        {
            problemi.Add("La lunghezza deve essere maggiore di zero.");
            return problemi;
        }

        if (Sezioni is null || Sezioni.Count < 3)
        {
            problemi.Add("Servono almeno tre sezioni: naso, una intermedia, coda.");
            return problemi;
        }

        foreach (SezioneFusoliera sezione in Sezioni)
            problemi.AddRange(sezione.Valida());

        double tolleranza = TolleranzaStazioni * Lunghezza;
        if (Math.Abs(Sezioni[0].Stazione) > tolleranza)
            problemi.Add($"La prima sezione deve stare al naso (stazione 0), non a {Sezioni[0].Stazione:0.######} m.");
        if (Math.Abs(Sezioni[^1].Stazione - Lunghezza) > tolleranza)
            problemi.Add($"L'ultima sezione deve stare alla coda (stazione {Lunghezza:0.######} m), non a {Sezioni[^1].Stazione:0.######} m.");

        for (int i = 1; i < Sezioni.Count; i++)
            if (!(Sezioni[i].Stazione > Sezioni[i - 1].Stazione))
                problemi.Add($"Le stazioni devono crescere dal naso alla coda: {Sezioni[i - 1].Stazione:0.###} m e poi {Sezioni[i].Stazione:0.###} m.");

        if (Sezioni.All(sezione => sezione.Degenere))
            problemi.Add("Tutte le sezioni sono punti: la fusoliera non ha volume.");

        return problemi;
    }

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper quando si guarda il dato.</summary>
    public override string ToString()
        => $"Fuselage \"{Nome}\": length {Lunghezza:0.###} m, {Sezioni.Count} section(s), nose ({PosizioneNaso.X:0.###}, {PosizioneNaso.Y:0.###}, {PosizioneNaso.Z:0.###}) m";
}
