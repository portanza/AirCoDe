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
    /// <summary>Le ruote fisse che escono dalla fusoliera, con la loro resistenza; vuoto se non ce ne sono.</summary>
    public IReadOnlyList<RuotaEsposta> Ruote { get; init; } = [];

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

    #region Fianco della fusoliera

    /// <summary>
    /// Distanza [m] fra il piano di simmetria e il fianco piu vicino, in un punto della fusoliera.
    /// </summary>
    /// <remarks>
    /// Input: posizione X lungo il velivolo e quota Z, terna OpenVSP [m]. Output: null se li la fusoliera non c'e. Fra due sezioni si
    /// interpola: su un fianco che curva verso l'esterno il valore e per difetto.
    /// </remarks>
    public double? Fianco(double x, double z)
    {
        double stazione = x - PosizioneNaso.X, quota = z - PosizioneNaso.Z;
        for (int i = 1; i < Sezioni.Count; i++)
        {
            if (stazione < Sezioni[i - 1].Stazione || stazione > Sezioni[i].Stazione) continue;
            if (DellaSezione(Sezioni[i - 1]) is not double prima || DellaSezione(Sezioni[i]) is not double dopo) return null;
            double frazione = (stazione - Sezioni[i - 1].Stazione) / (Sezioni[i].Stazione - Sezioni[i - 1].Stazione);
            return prima + frazione * (dopo - prima);
        }
        return null;

        double? DellaSezione(SezioneFusoliera sezione)
        {
            double destra = double.NegativeInfinity, sinistra = double.PositiveInfinity;
            for (int i = 1; i < sezione.Punti.Count; i++)
            {
                (Punto2D da, Punto2D a) = (sezione.Punti[i - 1], sezione.Punti[i]);
                if ((da.Y > quota) == (a.Y > quota)) continue;
                double y = PosizioneNaso.Y + da.X + (quota - da.Y) / (a.Y - da.Y) * (a.X - da.X);
                (destra, sinistra) = (Math.Max(destra, y), Math.Min(sinistra, y));
            }
            return destra > 0.0 && sinistra < 0.0 ? Math.Min(destra, -sinistra) : null;
        }
    }

    /// <summary>
    /// Il fianco piu stretto [m] dove la fusoliera accoglie un pezzo: <see cref="Fianco"/> agli estremi e in mezzo, in lungo e in altezza.
    /// </summary>
    /// <remarks>Input: tratto lungo X e tratto in quota, terna OpenVSP [m]. Output: null se in uno dei nove punti la fusoliera non c'e.</remarks>
    public double? FiancoMinimo(double daX, double aX, double daZ, double aZ)
    {
        double minimo = double.PositiveInfinity;
        foreach (double x in new[] { daX, 0.5 * (daX + aX), aX })
            foreach (double z in new[] { daZ, 0.5 * (daZ + aZ), aZ })
            {
                if (Fianco(x, z) is not double fianco) return null;
                minimo = Math.Min(minimo, fianco);
            }
        return minimo;
    }

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper quando si guarda il dato.</summary>
    public override string ToString()
        => $"Fuselage \"{Nome}\": length {Lunghezza:0.###} m, {Sezioni.Count} section(s), nose ({PosizioneNaso.X:0.###}, {PosizioneNaso.Y:0.###}, {PosizioneNaso.Z:0.###}) m"
           + (Ruote.Count > 0 ? $", {Ruote.Count} exposed wheel(s)" : "");
}
