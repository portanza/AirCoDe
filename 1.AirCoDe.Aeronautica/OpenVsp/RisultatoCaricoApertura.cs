namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Una striscia del carico in apertura calcolato da VSPAERO (risultato "VSPAERO_Load").
/// </summary>
/// <remarks>
/// Input: i campi Yavg, cl e cdi della striscia, letti dall'uscita dello script; facoltativi
/// VortexSheet, Xavg, Zavg, dSpan, dArea e cd (nomi verificati nella documentazione interna di
/// vspscript 3.57.1: "Span load distribution set", "Section span increment", "Section area increment").
/// Output: valore immutabile. Coordinate nella terna OpenVSP (x verso coda, y verso l'ala destra,
/// z in alto) e nelle unita del modello (per AirCoDe: metri). cl, cdi e cd sono riferiti alla
/// corda locale. Foglio = 0, Larghezza = 0 o Area = 0 vogliono dire "non stampato".
/// </remarks>
public sealed record StazioneCarico(
    /* Yavg: posizione in apertura del centro della striscia. */
    double Y,
    /* cl: coefficiente di portanza della sezione. */
    double Cl,
    /* cdi: coefficiente di resistenza indotta della sezione. */
    double Cdi,
    /* VortexSheet: superficie a cui appartiene la striscia, da 1 nell'ordine del modello. */
    int Foglio = 0,
    /* Xavg e Zavg: il resto della posizione del centro della striscia. */
    double X = 0.0,
    double Z = 0.0,
    /* dSpan: larghezza della striscia in apertura. */
    double Larghezza = 0.0,
    /* dArea: area della striscia. */
    double Area = 0.0,
    /* cd: coefficiente di resistenza della sezione, attrito compreso. */
    double Cd = 0.0);

/// <summary>
/// Esito di un calcolo VSPAERO a un punto: CL del velivolo e carico striscia per striscia.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="LettoreUscitaVspAero"/>.
/// Output: CL (CLtot di VSPAERO, riferito alla Sref dell'ala), stazioni ordinate per Y,
/// corda di riferimento usata da VSPAERO per i momenti (null se non stampata). AirCoDe la impone
/// (RefFlag = 0): cref = S/b dell'ala, la corda media geometrica, non la MAC
/// (<see cref="RiferimentiVspAero.Da"/>). Con RefFlag = 1 la sceglieva VSPAERO, e sul modello
/// dell'utente non era S/b (0.765 m).
/// Con piu superfici nello stesso calcolo le stazioni le contengono tutte: <see cref="DelFoglio"/>
/// separa quelle di una superficie.
/// </remarks>
public sealed record RisultatoCaricoApertura(double CL, IReadOnlyList<StazioneCarico> Stazioni, double? CordaRiferimento)
{
    /// <summary>Numeri dei fogli (superfici) presenti, in ordine.</summary>
    public IReadOnlyList<int> Fogli => [.. Stazioni.Select(stazione => stazione.Foglio).Distinct().Order()];

    /// <summary>
    /// Le sole stazioni di una superficie, ordinate per Y.
    /// </summary>
    /// <remarks>
    /// Input: numero del foglio (VortexSheet, da 1). Output: risultato con le sole stazioni di quel
    /// foglio; se le stazioni non portano il foglio (uscita di una versione precedente) le tiene
    /// tutte. Il CL resta quello del velivolo: quello della superficie si integra dalle strisce.
    /// </remarks>
    public RisultatoCaricoApertura DelFoglio(int foglio)
    {
        if (Stazioni.All(stazione => stazione.Foglio == 0))
            return this;
        return this with { Stazioni = [.. Stazioni.Where(stazione => stazione.Foglio == foglio).OrderBy(stazione => stazione.Y)] };
    }

    /// <summary>
    /// Fonde le due strisce a cavallo di ogni bordo indicato, conservando portanza e resistenza.
    /// </summary>
    /// <remarks>
    /// Input: posizioni Y dei bordi (per esempio i bordi delle superfici mobili, su entrambe le
    /// semiali). Output: risultato con le coppie fuse.
    /// Perche: OpenVSP spezza il reticolo ai bordi dei sub-surface; VSPAERO restituisce allora,
    /// a cavallo del bordo, una striscia sottile con un valore sbagliato e la vicina con il valore
    /// complementare (prova del 21 dic 2026 sull'ala dell'utente: cl*c 0.024 e 0.776 dove la curva
    /// vale 0.50). La somma delle due e giusta: la striscia fusa ha
    ///   cl = (cl1 A1 + cl2 A2) / (A1 + A2), lo stesso per cdi e cd,
    ///   Y e Larghezza dell'unione dei due intervalli, Area = A1 + A2.
    /// Due strisce sono "a cavallo" del bordo se una finisce e l'altra comincia entro un quarto
    /// della piu stretta. Senza Larghezza o Area (uscita vecchia) non fa nulla.
    /// </remarks>
    public RisultatoCaricoApertura ConBordiUniti(IEnumerable<double> bordiY)
    {
        List<StazioneCarico> stazioni = [.. Stazioni.OrderBy(stazione => (stazione.Foglio, stazione.Y))];
        if (stazioni.Count == 0 || stazioni.Any(stazione => stazione.Larghezza <= 0.0 || stazione.Area <= 0.0))
            return this;

        foreach (double bordo in bordiY)
        {
            for (int i = 0; i + 1 < stazioni.Count; i++)
            {
                StazioneCarico a = stazioni[i], b = stazioni[i + 1];
                if (a.Foglio != b.Foglio)
                    continue;

                double fineA = a.Y + 0.5 * a.Larghezza, inizioB = b.Y - 0.5 * b.Larghezza;
                double tolleranza = 0.25 * Math.Min(a.Larghezza, b.Larghezza);
                if (Math.Abs(fineA - bordo) > tolleranza || Math.Abs(inizioB - bordo) > tolleranza)
                    continue;

                double area = a.Area + b.Area;
                double inizio = a.Y - 0.5 * a.Larghezza, fine = b.Y + 0.5 * b.Larghezza;
                stazioni[i] = new StazioneCarico(
                    0.5 * (inizio + fine),
                    (a.Cl * a.Area + b.Cl * b.Area) / area,
                    (a.Cdi * a.Area + b.Cdi * b.Area) / area,
                    a.Foglio,
                    (a.X * a.Area + b.X * b.Area) / area,
                    (a.Z * a.Area + b.Z * b.Area) / area,
                    fine - inizio,
                    area,
                    (a.Cd * a.Area + b.Cd * b.Area) / area);
                stazioni.RemoveAt(i + 1);
                break;
            }
        }

        return this with { Stazioni = [.. stazioni.OrderBy(stazione => stazione.Y)] };
    }

    /// <summary>
    /// Forze aerodinamiche della superficie dalle sue strisce, in N.
    /// </summary>
    /// <remarks>
    /// Input: pressione dinamica q [Pa]. Output: (L, Di, D) = q * somma(cl A), q * somma(cdi A),
    /// q * somma(cd A) sulle stazioni presenti; null se le aree non sono stampate.
    /// Sono forze nella terna vento: L perpendicolare alla corrente, D lungo la corrente.
    /// </remarks>
    public (double Portanza, double ResistenzaIndotta, double Resistenza)? Forze(double pressioneDinamica)
    {
        if (Stazioni.Count == 0 || Stazioni.Any(stazione => stazione.Area <= 0.0))
            return null;
        return (pressioneDinamica * Stazioni.Sum(s => s.Cl * s.Area),
                pressioneDinamica * Stazioni.Sum(s => s.Cdi * s.Area),
                pressioneDinamica * Stazioni.Sum(s => s.Cd * s.Area));
    }
}
