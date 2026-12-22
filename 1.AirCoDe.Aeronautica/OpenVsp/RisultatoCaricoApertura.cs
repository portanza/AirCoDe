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

    /// <summary>Sotto questa frazione dell'area vera (corda per larghezza) una striscia e troncata.</summary>
    private const double FrazioneAreaTroncata = 0.9;

    /// <summary>
    /// Vero se l'area che VSPAERO da alla striscia non copre tutta la corda dell'ala.
    /// </summary>
    /// <remarks>Input: striscia, corda vera [m] in funzione di Y [m]. Vedi <see cref="ConBordiUniti"/>.</remarks>
    private static bool Troncata(StazioneCarico striscia, Func<double, double> corda)
        => striscia.Larghezza > 0.0 && striscia.Area > 0.0
           && striscia.Area < FrazioneAreaTroncata * corda(striscia.Y) * striscia.Larghezza;

    /// <summary>Numero delle strisce troncate rimaste: sono punti falsi della distribuzione.</summary>
    /// <remarks>Input: corda vera [m] in funzione di Y [m]. Output: 0 se la distribuzione e tutta buona.</remarks>
    public int StrisceTroncate(Func<double, double> corda) => Stazioni.Count(striscia => Troncata(striscia, corda));

    /// <summary>
    /// Fonde la striscia troncata al bordo di una superficie mobile con la sua vicina, conservando le forze.
    /// </summary>
    /// <remarks>
    /// Input: posizioni Y [m] dei bordi delle superfici mobili, su entrambe le semiali; corda vera
    /// dell'ala [m] in funzione di Y. Output: risultato con le coppie fuse.
    /// Perche: se il bordo cade dentro una striscia, OpenVSP la spezza in due. VSPAERO assegna alla
    /// parte fuori dalla superficie mobile solo un pezzo della corda, e la portanza che manca li va
    /// alla vicina. Calcolo vero del 22 dic 2026 (bordo a Y 4.218, corda vera 1.02 m):
    ///   Y 4.163: corda 0.211, cl 0.115;  Y 4.310: corda 0.994, cl 0.780;  vicine: cl c 0.523 e 0.475.
    /// La somma delle forze e giusta (somma cl dA / S = CLtot), la ripartizione no. La striscia fusa:
    ///   A  = c(Y1) d1 + c(Y2) d2                (area VERA, non la somma delle aree di VSPAERO)
    ///   cl = (cl1 dA1 + cl2 dA2) / A            (forza conservata), lo stesso per cdi e cd.
    /// Nell'esempio cl c = 0.497, fra le vicine; dividendo per dA1 + dA2 darebbe 0.707, un picco falso.
    /// Si fonde solo se una delle due strisce e troncata: con il bordo allineato a una striscia non c'e
    /// errore, e il gradino di carico di una superficie deflessa e vero e deve restare.
    /// Senza Larghezza o Area (uscita vecchia) non fa nulla.
    /// </remarks>
    public RisultatoCaricoApertura ConBordiUniti(IEnumerable<double> bordiY, Func<double, double> corda)
    {
        List<StazioneCarico> stazioni = [.. Stazioni.OrderBy(stazione => (stazione.Foglio, stazione.Y))];
        if (stazioni.Count == 0 || stazioni.Any(stazione => stazione.Larghezza <= 0.0 || stazione.Area <= 0.0))
            return this;

        foreach (double bordo in bordiY)
        {
            /* La coppia il cui confine e piu vicino al bordo, fra quelle con una striscia troncata. */
            int coppia = -1;
            double minimo = double.PositiveInfinity;
            for (int i = 0; i + 1 < stazioni.Count; i++)
            {
                StazioneCarico prima = stazioni[i], dopo = stazioni[i + 1];
                if (prima.Foglio != dopo.Foglio || !(Troncata(prima, corda) || Troncata(dopo, corda)))
                    continue;

                double confine = 0.5 * (prima.Y + 0.5 * prima.Larghezza + dopo.Y - 0.5 * dopo.Larghezza);
                double distanza = Math.Abs(confine - bordo);
                if (distanza < minimo && distanza <= 0.1 * (prima.Larghezza + dopo.Larghezza))
                    (coppia, minimo) = (i, distanza);
            }

            if (coppia < 0)
                continue;

            StazioneCarico a = stazioni[coppia], b = stazioni[coppia + 1];
            double areaVera = corda(a.Y) * a.Larghezza + corda(b.Y) * b.Larghezza;
            double inizio = a.Y - 0.5 * a.Larghezza, fine = b.Y + 0.5 * b.Larghezza;
            double Pesato(double valoreA, double valoreB) => (valoreA * a.Area + valoreB * b.Area) / areaVera;
            double Medio(double valoreA, double valoreB) => (valoreA * a.Larghezza + valoreB * b.Larghezza) / (a.Larghezza + b.Larghezza);

            stazioni[coppia] = new StazioneCarico(
                0.5 * (inizio + fine),
                Pesato(a.Cl, b.Cl),
                Pesato(a.Cdi, b.Cdi),
                a.Foglio,
                Medio(a.X, b.X),
                Medio(a.Z, b.Z),
                fine - inizio,
                areaVera,
                Pesato(a.Cd, b.Cd));
            stazioni.RemoveAt(coppia + 1);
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
