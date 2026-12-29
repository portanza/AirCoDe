using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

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
/// corda locale. Foglio = 0, Larghezza = 0 o Area = 0 vogliono dire "non stampato"; Cdo null lo stesso.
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
    /* Xavg e Zavg: il resto della posizione della striscia. Xavg e il suo bordo d'uscita, non il centro. */
    double X = 0.0,
    double Z = 0.0,
    /* dSpan: larghezza della striscia in apertura. */
    double Larghezza = 0.0,
    /* dArea: area della striscia. */
    double Area = 0.0,
    /* cd: coefficiente di resistenza della sezione, attrito compreso. */
    double Cd = 0.0,
    /* cx, cy, cz: forza della sezione lungo gli assi OpenVSP, stesso riferimento di cl; null se non stampata. */
    Vettore3D? Forza = null,
    /* Momento della striscia intera attorno al polo del calcolo, diviso per q [m3], assi OpenVSP; null se non stampato.
       E una quantita della striscia, non un coefficiente: se cambia l'area di riferimento non cambia. */
    Vettore3D? Momento = null,
    /* cdo: la parte di Cd dovuta al profilo (attrito e pressione), senza l'indotta. */
    double? Cdo = null);

/// <summary>
/// Esito di un calcolo VSPAERO a un punto: CL del velivolo e carico striscia per striscia.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="LettoreUscitaVspAero"/>.
/// Output: CL (CLtot di VSPAERO, riferito alla Sref dell'ala), stazioni ordinate per Y,
/// corda di riferimento usata da VSPAERO per i momenti (null se non stampata). AirCoDe la impone
/// (RefFlag = 0): cref = S/b dell'ala, la corda media geometrica, non la MAC
/// (<see cref="RiferimentiVspAero.Da"/>). Con RefFlag = 1 la sceglieva VSPAERO e sul modello
/// dell'utente non era S/b (0.765 m).
/// Con piu superfici nello stesso calcolo le stazioni le contengono tutte: <see cref="DelFoglio"/>
/// separa quelle di una superficie.
/// </remarks>
public sealed record RisultatoCaricoApertura(double CL, IReadOnlyList<StazioneCarico> Stazioni, double? CordaRiferimento)
{
    #region Separazione delle strisce superficie per superficie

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
    /// Quanti fogli VSPAERO da a una superficie: 2 se e simmetrica e le due meta non si toccano, altrimenti 1.
    /// </summary>
    /// <remarks>
    /// Visto nei file .lod veri: un'ala che comincia a Y 0.32 (il fianco della fusoliera) ha il foglio 1 per
    /// la semiala destra e il 2 per la sinistra e la coda diventa il foglio 3; lo stesso vale per una doppia
    /// deriva. Con la radice sul piano di simmetria le due meta sono un foglio solo.
    /// </remarks>
    public static int FogliDi(DefinizioneAla superficie)
        => superficie.Simmetrica && Math.Abs(superficie.PosizioneRadice.Y) > CostantiNumeriche.TolleranzaGeometrica ? 2 : 1;

    /// <summary>
    /// Separa le strisce superficie per superficie, nell'ordine in cui sono nel modello.
    /// </summary>
    /// <remarks>
    /// Input: superfici dello script, nello stesso ordine. Output: un risultato per superficie (il CL resta
    /// quello del velivolo); null se i fogli stampati non sono quelli attesi: attribuirli lo stesso
    /// darebbe a una superficie il carico di un'altra. Con una superficie sola sono tutte sue.
    /// </remarks>
    public IReadOnlyList<RisultatoCaricoApertura>? PerSuperficie(IReadOnlyList<DefinizioneAla> superfici)
    {
        if (superfici.Count == 1)
            return [this];
        if (!Fogli.SequenceEqual(Enumerable.Range(1, superfici.Sum(FogliDi))))
            return null;

        List<RisultatoCaricoApertura> parti = [];
        int primoFoglio = 1;
        foreach (DefinizioneAla superficie in superfici)
        {
            int foglioSuccessivo = primoFoglio + FogliDi(superficie), foglioIniziale = primoFoglio;
            parti.Add(this with { Stazioni = [.. Stazioni.Where(stazione => stazione.Foglio >= foglioIniziale && stazione.Foglio < foglioSuccessivo).OrderBy(stazione => stazione.Y)] });
            primoFoglio = foglioSuccessivo;
        }

        return parti;
    }

    #endregion

    #region Riconoscimento delle strisce troncate

    /// <summary>Larghezza [m] sotto cui i centri, stampati con 5 decimali, non bastano a misurare una striscia.</summary>
    private const double LarghezzaMinima = 1e-4;

    /// <summary>Sopra questo rapporto fra larghezza vera e stampata la larghezza stampata e buona.</summary>
    internal const double LarghezzaBuona = 0.997;

    /// <summary>Un pezzo piu stretto di questa frazione della striscia intera e una scheggia: si fonde sempre.</summary>
    private const double FrazioneScheggia = 0.1;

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

    #endregion

    #region Carico corretto di una superficie

    /// <summary>
    /// Carico di una superficie con le strisce corrette alle estremita e ai bordi delle superfici mobili.
    /// </summary>
    /// <remarks>
    /// Input: definizione della superficie di cui sono le strisce. Output: il carico da disegnare
    /// (<see cref="ConLarghezzeVere"/>, poi <see cref="ConBordiUniti"/>) e il numero di strisce che ancora
    /// non coprono tutta la corda. Le superfici verticali restano come sono: di loro si usano solo le
    /// forze, che sono gia giuste.
    /// </remarks>
    public RisultatoCaricoApertura Corretto(DefinizioneAla superficie, out int troncate)
    {
        troncate = 0;
        if (Math.Abs(superficie.RotazioneXGradi) > 1.0)
            return this;

        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(superficie);
        double Corda(double y) => CaricoApertura.Stazione(sezioni, y).Corda;

        /* Sezioni fra due tratti, sulle semiali presenti. */
        double[] cambi = [.. sezioni.Skip(1).SkipLast(1).Select(sezione => sezione.BordoEntrata.Y)
            .SelectMany(y => superficie.Simmetrica ? new[] { y, -y } : [y])];
        RisultatoCaricoApertura corretto = ConLarghezzeVere(superficie).ConBordiUniti(BordiMobili(superficie), Corda, cambi);
        troncate = corretto.StrisceTroncate(Corda);
        return corretto;
    }

    /// <summary>Le strisce di una superficie con la larghezza vera, una per una nello stesso ordine di Y; vedi l'altra forma.</summary>
    public RisultatoCaricoApertura ConLarghezzeVere(DefinizioneAla superficie)
    {
        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(superficie);
        return ConLarghezzeVere(superficie.PosizioneRadice.Y, superficie.Simmetrica, y => CaricoApertura.CosenoDiedro(sezioni, y));
    }

    #endregion

    #region Superfici ruotate riportate in piano

    /// <summary>
    /// Una superficie ruotata attorno a X (la deriva) riportata in piano, con le sue strisce.
    /// </summary>
    /// <remarks>
    /// Input: definizione della superficie di cui sono le strisce. Output, per ogni meta (una sola se non e
    /// simmetrica, due per una doppia deriva): la stessa superficie, non simmetrica, senza la rotazione e con la
    /// radice in Y = 0 e le strisce con Y lungo l'apertura e cl = componente della forza normale alla
    /// superficie (per la deriva, la forza laterale): correzione e disegno del carico valgono cosi come per
    /// un'ala. Vuoto se VSPAERO non ha stampato le forze.
    /// Rotazione inversa di angolo f attorno a X: y' = y cos f + z sin f, z' = -y sin f + z cos f.
    /// La copia speculare (Specchiata) si calcola come la meta definita, dopo averla specchiata nel piano di simmetria.
    /// Per tornare indietro si ruota il disegno di f attorno all'asse X per la radice e si specchia la copia.
    /// </remarks>
    public IReadOnlyList<(DefinizioneAla Superficie, RisultatoCaricoApertura Carico, bool Specchiata)> InPiano(DefinizioneAla superficie)
    {
        if (Stazioni.Count == 0 || Stazioni.Any(stazione => stazione.Forza is null))
            return [];

        if (!superficie.Simmetrica)
            return [(DefinizioneInPiano(superficie), MetaInPiano(superficie, Stazioni), false)];

        /* La meta definita e dal lato della radice, che puo essere anche a sinistra; l'altra e la sua copia. */
        double lato = superficie.PosizioneRadice.Y < 0.0 ? -1.0 : 1.0;
        StazioneCarico[] definita = [.. Stazioni.Where(striscia => lato * striscia.Y > 0.0)];
        StazioneCarico[] copia = [.. Stazioni.Where(striscia => lato * striscia.Y < 0.0)
            .Select(striscia => striscia with { Y = -striscia.Y, Forza = new Vettore3D(striscia.Forza!.Value.X, -striscia.Forza.Value.Y, striscia.Forza.Value.Z) })];
        return [.. new[] { (Strisce: definita, Specchiata: false), (Strisce: copia, Specchiata: true) }
            .Where(meta => meta.Strisce.Length > 0)
            .Select(meta => (DefinizioneInPiano(superficie), MetaInPiano(superficie, meta.Strisce), meta.Specchiata))];
    }

    /// <summary>La superficie senza rotazione, con la radice in Y = 0 e senza la meta specchiata.</summary>
    private static DefinizioneAla DefinizioneInPiano(DefinizioneAla superficie)
        => superficie with { RotazioneXGradi = 0.0, Simmetrica = false, PosizioneRadice = new Punto3D(superficie.PosizioneRadice.X, 0.0, 0.0) };

    /// <summary>Le strisce della meta definita nella terna della superficie in piano, dalla radice all'estremita.</summary>
    private RisultatoCaricoApertura MetaInPiano(DefinizioneAla superficie, IEnumerable<StazioneCarico> meta)
    {

        double angolo = superficie.RotazioneXGradi * Math.PI / 180.0, coseno = Math.Cos(angolo), seno = Math.Sin(angolo);
        Punto3D radice = superficie.PosizioneRadice;

        IEnumerable<StazioneCarico> strisce = meta.Select(striscia =>
        {
            double y = striscia.Y - radice.Y, z = striscia.Z - radice.Z;
            Vettore3D forza = striscia.Forza!.Value;
            Vettore3D inPiano = new(forza.X, forza.Y * coseno + forza.Z * seno, -forza.Y * seno + forza.Z * coseno);
            return striscia with { Y = y * coseno + z * seno, Z = -y * seno + z * coseno, Cl = inPiano.Z, Forza = inPiano, Momento = null };
        });

        return this with { Stazioni = [.. strisce.OrderBy(striscia => striscia.Y)] };
    }

    #endregion

    #region Bordi delle superfici mobili

    /// <summary>
    /// Posizioni Y (terna OpenVSP, metri) dei bordi interni ed esterni delle superfici mobili.
    /// </summary>
    /// <remarks>
    /// Input: definizione della superficie. Output: per ogni bordo con 0 &lt; Eta &lt; 1 la Y del bordo,
    /// anche con il segno opposto se la superficie e simmetrica. Eta e misurato lungo i tratti
    /// (somma degli Span), la Y e la sua proiezione con il diedro di ogni tratto. Niente per le
    /// superfici verticali: la loro apertura non e lungo Y.
    /// </remarks>
    private static IEnumerable<double> BordiMobili(DefinizioneAla superficie)
    {
        if (Math.Abs(superficie.RotazioneXGradi) > 1.0)
            yield break;

        double totale = superficie.Tratti.Sum(tratto => tratto.Apertura);
        foreach (SuperficieMobile mobile in superficie.Mobili)
        {
            foreach (double eta in new[] { mobile.InizioApertura, mobile.FineCerniera, mobile.FineApertura }.Distinct())
            {
                if (eta <= 1e-6 || eta >= 1.0 - 1e-6)
                    continue;

                double resto = eta * totale, y = superficie.PosizioneRadice.Y;
                foreach (TrattoAla tratto in superficie.Tratti)
                {
                    double parte = Math.Min(resto, tratto.Apertura);
                    y += parte * Math.Cos(tratto.DiedroGradi * Math.PI / 180.0);
                    resto -= parte;
                    if (resto <= 0.0)
                        break;
                }

                yield return y;
                if (superficie.Simmetrica)
                    yield return -y;
            }
        }
    }

    #endregion

    #region Larghezze vere delle strisce

    /// <summary>
    /// Riporta alla larghezza vera le strisce che VSPAERO stampa piu larghe, conservando le forze.
    /// </summary>
    /// <remarks>
    /// Input: Y [m] della radice; true se ci sono anche le strisce specchiate; coseno del diedro in
    /// funzione di Y (dSpan e misurato lungo l'apertura, Y in pianta). Output: risultato corretto.
    /// Perche: alle estremita di una superficie mobile deflessa il bordo d'uscita della striscia e inclinato, e
    /// VSPAERO usa la sua lunghezza, circa radice(dy^2 + (cf sin d)^2), come dSpan. Usa corda per dSpan come
    /// dArea. Il cl stampato e quindi troppo basso, in proporzione. Equilibratore vero a -5 gradi (21 dic 2026):
    /// striscia di radice dSpan 0.0741 invece di 0.0694, cl c -0.250 invece di -0.267 (la vicina -0.273); a
    /// deflessioni maggiori l'errore cresce.
    /// La larghezza vera si ricava dai centri, che sono giusti: le strisce sono contigue, quindi se una
    /// comincia in b e ha il centro in Y finisce in 2Y - b. Si corregge solo dove dSpan e piu grande di
    /// oltre lo 0.3%; altrove dSpan e buono e da lui si riparte, cosi gli arrotondamenti non si sommano.
    /// </remarks>
    public RisultatoCaricoApertura ConLarghezzeVere(double radiceY, bool simmetrica, Func<double, double> cosenoDiedro)
    {
        if (Stazioni.Count == 0 || Stazioni.Any(stazione => stazione.Larghezza <= 0.0 || stazione.Area <= 0.0))
            return this;

        List<StazioneCarico> corrette = [];
        foreach (IGrouping<int, StazioneCarico> meta in Stazioni.GroupBy(stazione => simmetrica && stazione.Y < 0.0 ? -1 : 1))
        {
            double bordo = radiceY;
            foreach (StazioneCarico striscia in meta.OrderBy(stazione => meta.Key * stazione.Y))
            {
                double centro = meta.Key * striscia.Y, coseno = cosenoDiedro(striscia.Y);
                double larghezza = 2.0 * (centro - bordo) / coseno, rapporto = larghezza / striscia.Larghezza;
                if (Math.Abs(larghezza) < LarghezzaMinima)
                {
                    /* Scheggia sottile come l'arrotondamento: la larghezza non si misura, basta che sia minima. */
                    larghezza = LarghezzaMinima;
                    rapporto = larghezza / striscia.Larghezza;
                }

                if (larghezza > 0.0 && rapporto < LarghezzaBuona)
                {
                    corrette.Add(striscia with
                    {
                        Larghezza = larghezza,
                        Area = striscia.Area * rapporto,
                        Cl = striscia.Cl / rapporto,
                        Cdi = striscia.Cdi / rapporto,
                        Cd = striscia.Cd / rapporto,
                        Cdo = striscia.Cdo / rapporto,
                        Forza = striscia.Forza * (1.0 / rapporto),
                    });
                    bordo = 2.0 * centro - bordo;
                }
                else
                {
                    corrette.Add(striscia);
                    bordo = centro + 0.5 * striscia.Larghezza * coseno;
                }
            }
        }

        return this with { Stazioni = [.. corrette.OrderBy(stazione => stazione.Y)] };
    }

    #endregion

    #region Fusione delle strisce ai bordi delle superfici mobili

    /// <summary>
    /// Fonde le strisce troncate ai bordi delle superfici mobili con le vicine, conservando le forze.
    /// </summary>
    /// <remarks>
    /// Input: posizioni Y [m] dei bordi delle superfici mobili, su entrambe le semiali; corda vera
    /// dell'ala [m] in funzione di Y; Y [m] dei cambi di tratto, su entrambe le semiali. Output: risultato
    /// con le strisce fuse. A un cambio di tratto OpenVSP comincia sempre una striscia nuova, spesso di
    /// larghezza diversa: non si fonde mai attraverso e la striscia intera di confronto e dello stesso tratto.
    /// Perche: se un bordo cade dentro una striscia, OpenVSP la spezza. VSPAERO assegna alla
    /// parte fuori dalla superficie mobile solo un pezzo della corda e la portanza che manca li va
    /// alla vicina. Calcolo vero del 22 dic 2026 (bordo a Y 4.218, corda vera 1.02 m):
    ///   Y 4.163: corda 0.211, cl 0.115;  Y 4.310: corda 0.994, cl 0.780;  vicine: cl c 0.523 e 0.475.
    /// La somma delle forze e giusta (somma cl dA / S = CLtot), la ripartizione no. La striscia fusa:
    ///   A  = somma c(Yi) di                  (area VERA, non la somma delle aree di VSPAERO)
    ///   cl = somma cl_i dA_i / A             (forza conservata), lo stesso per cdi e cd.
    /// Nell'esempio cl c = 0.497, fra le vicine; dividendo per dA1 + dA2 darebbe 0.707, un picco falso.
    /// Si rimettono insieme TUTTI i pezzi della striscia originale: con flap e alettone vicini i pezzi
    /// sono tre e fondendone solo due il risultato avrebbe l'area giusta ma il carico sbagliato. Fra i
    /// gruppi di pezzi contigui, separati da bordi, si sceglie quello largo come una striscia intera li
    /// vicino. Si fondono anche le schegge larghe pochi millimetri, quando un bordo e quasi allineato: la
    /// loro forza divisa per una larghezza minima darebbe un picco. Se nessun pezzo e troncato non si
    /// fonde nulla: con il bordo allineato a una striscia il
    /// gradino di carico di una superficie deflessa e vero e deve restare.
    /// Senza Larghezza o Area (uscita vecchia) non fa nulla.
    /// </remarks>
    public RisultatoCaricoApertura ConBordiUniti(IEnumerable<double> bordiY, Func<double, double> corda, IEnumerable<double>? cambiTratto = null)
    {
        List<StazioneCarico> stazioni = [.. Stazioni.OrderBy(stazione => (stazione.Foglio, stazione.Y))];
        if (stazioni.Count == 0 || stazioni.Any(stazione => stazione.Larghezza <= 0.0 || stazione.Area <= 0.0))
            return this;

        double[] bordi = [.. bordiY], cambi = [.. cambiTratto ?? []];

        /* Y del confine fra la striscia i e la i + 1. */
        double Confine(int i)
        {
            StazioneCarico striscia = stazioni[i], successiva = stazioni[i + 1];
            return striscia.Y + (successiva.Y - striscia.Y) * striscia.Larghezza / (striscia.Larghezza + successiva.Larghezza);
        }

        /* Vero se il confine dopo la striscia i e quello di un cambio di tratto: il piu vicino a quella Y. */
        bool CambioTratto(int i) => cambi.Any(cambio =>
        {
            double distanza = Math.Abs(Confine(i) - cambio);
            return distanza <= 0.1 * (stazioni[i].Larghezza + stazioni[i + 1].Larghezza)
                && Enumerable.Range(0, stazioni.Count - 1).Where(k => stazioni[k].Foglio == stazioni[i].Foglio && stazioni[k + 1].Foglio == stazioni[i].Foglio)
                    .All(k => Math.Abs(Confine(k) - cambio) >= distanza);
        });

        /* Vero se due strisce sono nella stessa semiala e nello stesso tratto. */
        bool StessoTratto(double y1, double y2) => y1 * y2 > 0.0 && !cambi.Any(cambio => (cambio - y1) * (cambio - y2) < 0.0);

        /* Vero se fra la striscia i e la i + 1 c'e il bordo di una superficie mobile. */
        bool Bordo(int i)
        {
            if (i < 0 || i + 1 >= stazioni.Count || stazioni[i].Foglio != stazioni[i + 1].Foglio)
                return false;
            double confine = Confine(i), tolleranza = 0.1 * (stazioni[i].Larghezza + stazioni[i + 1].Larghezza);
            return bordi.Any(bordo => Math.Abs(confine - bordo) <= tolleranza) && !CambioTratto(i);
        }

        /* Larghezza di una striscia intera vicino alla i: la piu vicina, nello stesso tratto, che non tocca
           bordi; se non ce ne sono, 0. */
        double Intera(int indice) => Enumerable.Range(0, stazioni.Count)
            .Where(i => stazioni[i].Foglio == stazioni[indice].Foglio && StessoTratto(stazioni[i].Y, stazioni[indice].Y) && !Bordo(i - 1) && !Bordo(i))
            .OrderBy(i => Math.Abs(stazioni[i].Y - stazioni[indice].Y))
            .Select(i => stazioni[i].Larghezza)
            .FirstOrDefault(0.0);

        /* Ogni fusione toglie almeno una striscia: il ciclo finisce. */
        while (true)
        {
            int troncata = Enumerable.Range(0, stazioni.Count)
                .FirstOrDefault(i => (Bordo(i - 1) || Bordo(i))
                    && (Troncata(stazioni[i], corda) || stazioni[i].Larghezza < FrazioneScheggia * Intera(i)), -1);
            if (troncata < 0)
                break;

            int primo = troncata, ultimo = troncata;
            while (Bordo(primo - 1)) primo--;
            while (Bordo(ultimo)) ultimo++;

            double Somma(int indiceIniziale, int indiceFinale) => Enumerable.Range(indiceIniziale, indiceFinale - indiceIniziale + 1).Sum(i => stazioni[i].Larghezza);

            double intera = Intera(troncata) is > 0.0 and double trovata ? trovata : Somma(primo, ultimo);

            (int primoPezzo, int ultimoPezzo) = (from inizio in Enumerable.Range(primo, troncata - primo + 1)
                                                 from fine in Enumerable.Range(troncata, ultimo - troncata + 1)
                                                 where fine > inizio
                                                 orderby Math.Abs(Somma(inizio, fine) - intera)
                                                 select (inizio, fine)).First();

            StazioneCarico[] pezzi = [.. stazioni.GetRange(primoPezzo, ultimoPezzo - primoPezzo + 1)];
            stazioni[primoPezzo] = Fusa(pezzi, corda);
            stazioni.RemoveRange(primoPezzo + 1, ultimoPezzo - primoPezzo);
        }

        return this with { Stazioni = [.. stazioni.OrderBy(stazione => stazione.Y)] };
    }

    /// <summary>Una striscia sola al posto di piu strisce contigue: larghezza e area vere, forze conservate.</summary>
    private static StazioneCarico Fusa(StazioneCarico[] pezzi, Func<double, double> corda)
    {
        StazioneCarico primo = pezzi[0], ultimo = pezzi[^1];
        double larghezza = pezzi.Sum(pezzo => pezzo.Larghezza), area = pezzi.Sum(pezzo => corda(pezzo.Y) * pezzo.Larghezza);
        double Pesato(Func<StazioneCarico, double> valore) => pezzi.Sum(pezzo => valore(pezzo) * pezzo.Area) / area;
        double Medio(Func<StazioneCarico, double> valore) => pezzi.Sum(pezzo => valore(pezzo) * pezzo.Larghezza) / larghezza;

        /* Centro della striscia intera, sulla retta fra il primo e l'ultimo centro (vale anche con il diedro). */
        double frazione = 0.5 * (larghezza - primo.Larghezza) / (larghezza - 0.5 * (primo.Larghezza + ultimo.Larghezza));

        return new StazioneCarico(primo.Y + frazione * (ultimo.Y - primo.Y), Pesato(pezzo => pezzo.Cl), Pesato(pezzo => pezzo.Cdi), primo.Foglio,
            Medio(pezzo => pezzo.X), Medio(pezzo => pezzo.Z), larghezza, area, Pesato(pezzo => pezzo.Cd),
            pezzi.All(pezzo => pezzo.Forza is not null)
                ? new Vettore3D(Pesato(pezzo => pezzo.Forza!.Value.X), Pesato(pezzo => pezzo.Forza!.Value.Y), Pesato(pezzo => pezzo.Forza!.Value.Z)) : null,
            pezzi.All(pezzo => pezzo.Momento is not null)
                ? pezzi.Aggregate(new Vettore3D(0.0, 0.0, 0.0), (somma, pezzo) => somma + pezzo.Momento!.Value) : null,
            pezzi.All(pezzo => pezzo.Cdo is not null) ? Pesato(pezzo => pezzo.Cdo!.Value) : null);
    }

    #endregion

    #region Forze aerodinamiche dalle strisce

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
        return (pressioneDinamica * Stazioni.Sum(stazione => stazione.Cl * stazione.Area),
                pressioneDinamica * Stazioni.Sum(stazione => stazione.Cdi * stazione.Area),
                pressioneDinamica * Stazioni.Sum(stazione => stazione.Cd * stazione.Area));
    }

    /// <summary>
    /// Risultante aerodinamica della superficie, in N, nella terna OpenVSP (X verso coda, Y destra, Z in alto).
    /// </summary>
    /// <remarks>
    /// Input: pressione dinamica q [Pa]. Output: q * somma((cx, cy, cz) A) sulle stazioni presenti; null se
    /// VSPAERO non ha stampato aree o forze. Contiene anche la forza laterale, che Portanza e Resistenza non
    /// vedono: e quella della deriva con il timone. Controllo sui file veri del 22 dic 2026 (flap, alettone,
    /// equilibratore): la somma su tutte le superfici da CFxtot, CFytot, CFztot del .polar.
    /// </remarks>
    public Vettore3D? Risultante(double pressioneDinamica)
    {
        if (Stazioni.Count == 0 || Stazioni.Any(stazione => stazione.Area <= 0.0 || stazione.Forza is null))
            return null;
        return Stazioni.Aggregate(new Vettore3D(0.0, 0.0, 0.0), (somma, stazione) => somma + stazione.Forza!.Value * (pressioneDinamica * stazione.Area));
    }

    #endregion

    #region Momenti e centro di pressione dalle strisce

    /// <summary>
    /// Momento aerodinamico della superficie attorno al polo del calcolo, in N m, nella terna OpenVSP.
    /// </summary>
    /// <remarks>
    /// Input: pressione dinamica q [Pa]. Output: q * somma(cm_striscia A corda) sulle stazioni presenti; null se VSPAERO
    /// non ha stampato i momenti. E un vettore assiale (regola della mano destra): X verso coda, Y destra, Z in alto.
    /// Controllo su un calcolo vero del 23 dic 2026 (alettoni, equilibratore e timone deflessi, tre superfici): la somma
    /// di tutte le strisce da CMx 0.12820 e CMy 0.016508, cioe CMxtot e CMytot del .polar.
    /// </remarks>
    public Vettore3D? Momento(double pressioneDinamica)
    {
        if (Stazioni.Count == 0 || Stazioni.Any(stazione => stazione.Momento is null))
            return null;
        return Stazioni.Aggregate(new Vettore3D(0.0, 0.0, 0.0), (somma, stazione) => somma + stazione.Momento!.Value * pressioneDinamica);
    }

    /// <summary>Le sole strisce della semiala destra (Y > 0) o sinistra (Y &lt; 0).</summary>
    public RisultatoCaricoApertura Semiala(bool destra)
        => this with { Stazioni = [.. Stazioni.Where(stazione => destra ? stazione.Y > 0.0 : stazione.Y < 0.0)] };

    /// <summary>Sotto questa frazione della somma dei carichi in modulo, su e giu si annullano: il centro va all'infinito.</summary>
    private const double FrazioneCaricoMinima = 0.01;

    /// <summary>
    /// Centro di pressione delle strisce presenti: il punto dove la loro risultante, da sola, da lo stesso momento.
    /// </summary>
    /// <remarks>
    /// Input: polo dei momenti del calcolo [m], terna OpenVSP. Output: punto [m], stessa terna; null se mancano forze o
    /// momenti, o se il carico verso l'alto e quello verso il basso quasi si annullano.
    /// Da M = r x F, con r = (x, y, z) dal polo e z = quota media delle strisce (il punto cade nel piano dell'ala):
    ///   Mx = y Fz - z Fy  ->  y = (Mx + z Fy) / Fz
    ///   My = z Fx - x Fz  ->  x = (z Fx - My) / Fz
    /// Il punto puo cadere fuori dalla semiala: succede quando una parte porta in su e una in giu (alettone alzato
    /// all'estremita). Non e un errore: chi disegna decide.
    /// </remarks>
    public Punto3D? CentroPressione(Punto3D polo)
    {
        if (Risultante(1.0) is not { } forza || Momento(1.0) is not { } momento)
            return null;
        if (Math.Abs(forza.Z) <= FrazioneCaricoMinima * Stazioni.Sum(stazione => Math.Abs(stazione.Forza!.Value.Z) * stazione.Area))
            return null;

        double quota = Stazioni.Sum(stazione => stazione.Z * stazione.Area) / Stazioni.Sum(stazione => stazione.Area) - polo.Z;
        return new Punto3D(polo.X + (quota * forza.X - momento.Y) / forza.Z, polo.Y + (momento.X + quota * forza.Y) / forza.Z, polo.Z + quota);
    }

    #endregion
}
