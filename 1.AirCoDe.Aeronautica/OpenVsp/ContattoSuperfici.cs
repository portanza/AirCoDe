using System.Globalization;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Un calcolo di VSPAERO con delle strisce corrette, e di quanto cambiano i totali.
/// </summary>
/// <remarks>
/// Carico: le strisce corrette. Variazioni rispetto a VSPAERO, divise per q: AreaResistenza [m2], Forza [m2] e Momento [m3] attorno al
/// polo del calcolo, assi OpenVSP.
/// </remarks>
public record CaricoCorretto(RisultatoCaricoApertura Carico, double AreaResistenza, Vettore3D Forza, Vettore3D Momento)
{
    #region Variazione dei coefficienti

    /// <summary>Variazione di CD su Sref.</summary>
    public double DeltaCD(RiferimentiVspAero riferimenti) => AreaResistenza / riferimenti.Sref;

    /// <summary>Variazione di (CFx, CFy, CFz).</summary>
    public Vettore3D DeltaCF(RiferimentiVspAero riferimenti) => Forza * (1.0 / riferimenti.Sref);

    /// <summary>Variazione di (CMx, CMy, CMz): divisi per bref, cref, bref come nel .polar.</summary>
    public Vettore3D DeltaCM(RiferimentiVspAero riferimenti)
        => new(Momento.X / (riferimenti.Sref * riferimenti.Bref), Momento.Y / (riferimenti.Sref * riferimenti.Cref), Momento.Z / (riferimenti.Sref * riferimenti.Bref));

    #endregion
}

/// <summary>
/// Strisce corrette dove due superfici si toccano.
/// </summary>
/// <remarks>Strisce: quante sono state corrette. AreaPortanza e AreaProfilo [m2]: variazione di CL e di CDo per la superficie di riferimento.</remarks>
public sealed record CaricoSenzaContatto(RisultatoCaricoApertura Carico, double AreaResistenza, Vettore3D Forza, Vettore3D Momento, double AreaPortanza, double AreaProfilo, int Strisce)
    : CaricoCorretto(Carico, AreaResistenza, Forza, Momento)
{
    /// <summary>Gli stessi coefficienti del .polar, senza il picco del contatto.</summary>
    public CoefficientiVspAero? Coefficienti(CoefficientiVspAero? prima, RiferimentiVspAero riferimenti)
        => prima?.ConVariazione(AreaProfilo / riferimenti.Sref, DeltaCM(riferimenti), AreaPortanza / riferimenti.Sref, (AreaResistenza - AreaProfilo) / riferimenti.Sref);

    /// <summary>Le derivate con i momenti del caso base senza quelli del picco. Le forze si prendono dalle strisce corrette (<see cref="DerivateStabilitaVspAero.ConStrisce"/>).</summary>
    public DerivateStabilitaVspAero Derivate(DerivateStabilitaVspAero prima, RiferimentiVspAero riferimenti)
        => prima.ConVariazione(0.0, default, DeltaCM(riferimenti));

    /// <summary>Quota della forza di tutto il velivolo oltre cui la correzione e grande.</summary>
    private const double QuotaGrande = 0.02;

    /// <summary>Vero se la correzione cambia la forza totale di oltre il 2%: il contatto disturba tutto il calcolo, non solo le strisce corrette.</summary>
    public bool Grande => Forza.Modulo > QuotaGrande * (Carico.Risultante(1.0)?.Modulo ?? 0.0);

    /// <summary>Avviso quando la correzione e grande: titolo e testo.</summary>
    public const string TitoloAvviso = "Surfaces in contact";

    /// <summary>Testo dell'avviso, uguale in tutte le analisi.</summary>
    public const string TestoAvviso = "Two surfaces just touch and disturb the whole VSPAERO solution: results are not reliable. Let them cross, for example lower the fin root about 10 cm below the tailplane"
        + "\n(Due superfici si toccano appena e disturbano tutto il calcolo di VSPAERO: i risultati non sono affidabili. Vanno fatte attraversare, per esempio con la radice della deriva circa 10 cm sotto il piano di coda)";

    /// <summary>Righe per la sintesi. Input: pressione dinamica [Pa].</summary>
    public string Testo(double pressioneDinamica) => string.Format(CultureInfo.InvariantCulture,
        "SURFACES IN CONTACT / SUPERFICI A CONTATTO (fin and tailplane / deriva e piano di coda)\r\n  {0} strips where two surfaces touch had a local peak: they take the load of the next strips. Side force {1:+0;-0} N, lift {2:+0;-0} N\r\n"
        + "  / {0} strisce dove due superfici si toccano avevano un picco locale: prendono il carico delle vicine\r\n  The stability derivatives stay those of VSPAERO / le derivate di stabilita restano quelle di VSPAERO",
        Strisce, pressioneDinamica * Forza.Y, pressioneDinamica * AreaPortanza);
}

/// <summary>
/// Toglie i picchi locali dalle strisce dove due superfici si toccano, per esempio la radice della deriva sul piano di coda.
/// </summary>
/// <remarks>
/// Perche: OpenVSP unisce due superfici sottili che si attraversano, ma non due che si appoggiano appena. Se la radice della deriva sta giusta sul piano di
/// coda le strisce vicine si spingono con forze enormi, che non si annullano. Non e un errore di VSPAERO: e il modello che gli si da.
/// MDM-01, VSPAERO 3.57.1, 27 dic 2026, alfa 8.45, derapata 21, incidenza del piano di coda -3, 0 e 1.5 gradi:
///   deriva appoggiata:      CMy -0.036, -0.119, -0.216, irregolare; cz del centro del piano di coda fino a 47, la vicina 0.8;
///   deriva che attraversa:  CMy -0.016, -0.098, -0.138, regolare.
/// La correzione toglie il picco, non rifa il calcolo. A incidenza nulla la forza laterale diventa -0.0588 invece di -0.0653, e con la deriva che attraversa e
/// -0.0581, staccata di 8 cm -0.0587. Dove la correzione e grande (<see cref="CaricoSenzaContatto.Grande"/>) e disturbata tutta la soluzione: si avvisa, e il
/// rimedio e abbassare la radice della deriva perche attraversi il piano di coda.
/// Il contatto si cerca sulla geometria delle superfici, non sulle posizioni stampate: quelle sono al bordo d'uscita, che si sposta con l'incidenza e con le
/// superfici mobili. Le strisce a contatto si correggono tutte insieme, perche si spingono fra loro, e solo se almeno una e davvero fuori scala:
/// altrove, e dove le superfici si attraversano, il risultato resta quello di VSPAERO.
/// </remarks>
public static class ContattoSuperfici
{
    #region Quando una striscia e fuori scala

    /// <summary>Scarto dalle vicine, in rapporto al carico tipico della superficie, da cui si comincia a correggere e a cui si corregge del tutto.</summary>
    /// <remarks>In mezzo la correzione cresce in proporzione: senza salti la ricerca dell'assetto converge. Nei contatti veri il rapporto va da 3 a oltre 40.</remarks>
    private const double InizioCorrezione = 1.0, CorrezionePiena = 2.0;

    /// <summary>Carico tipico minimo: su una superficie quasi scarica i coefficienti sono rumore.</summary>
    private const double CaricoMinimo = 0.1;

    /// <summary>Su quante strisce vicine si prende il valore di mezzo.</summary>
    /// <remarks>Tre: se una e disturbata dal contatto, o e il pezzo di una striscia tagliata dal bordo di una superficie mobile, il valore di mezzo resta buono.</remarks>
    private const int StrisceVicine = 3;

    /// <summary>Sopra questo rapporto fra larghezza vera e stampata la larghezza stampata e buona, come in <see cref="RisultatoCaricoApertura.ConLarghezzeVere(DefinizioneAla)"/>.</summary>
    private const double LarghezzaBuona = 0.997;

    #endregion

    #region Correzione

    /// <summary>
    /// Il carico senza i picchi del contatto.
    /// </summary>
    /// <remarks>
    /// Input: strisce come le stampa VSPAERO, superfici del calcolo nello stesso ordine, polo dei momenti [m], incidenza [gradi]. Ogni striscia del contatto
    /// prende i coefficienti delle strisce buone piu vicine della sua superficie. Output: null se non c'e niente da correggere, se mancano forze o aree, o se le
    /// strisce non si possono attribuire alle superfici.
    /// </remarks>
    public static CaricoSenzaContatto? Applica(RisultatoCaricoApertura? carico, IReadOnlyList<DefinizioneAla> superfici, Punto3D polo, double incidenzaGradi)
    {
        if (carico is null || superfici.Count < 2 || carico.Stazioni.Count == 0
            || carico.Stazioni.Any(striscia => striscia.Forza is null || !(striscia.Area > 0.0) || !(striscia.Larghezza > 0.0))
            || Colloca(carico, superfici) is not { } poste)
            return null;

        List<int[]> gruppi = Gruppi(poste);
        if (gruppi.Count == 0) return null;
        HashSet<int> aContatto = [.. gruppi.SelectMany(gruppo => gruppo)];
        Dictionary<int, double> tipici = carico.Stazioni.GroupBy(striscia => striscia.Foglio)
            .ToDictionary(foglio => foglio.Key, foglio => Math.Max(CaricoMinimo, Mezzo(foglio.Select(striscia => striscia.Forza!.Value.Modulo))));

        StazioneCarico[] strisce = [.. carico.Stazioni];
        double resistenza = 0.0, profilo = 0.0;
        int corrette = 0;
        Vettore3D forza = default, momento = default;
        foreach (int[] gruppo in gruppi)
        {
            if (SiAttraversano(poste, gruppo, aContatto)) continue;
            StazioneCarico?[] buone = [.. gruppo.Select(i => Buona(poste, i, aContatto, polo))];
            if (buone.Contains(null)) continue;
            double rapporto = gruppo.Select((i, k) => (strisce[i].Forza!.Value - buone[k]!.Forza!.Value).Modulo / tipici[strisce[i].Foglio]).Max();
            double quota = Math.Clamp((rapporto - InizioCorrezione) / (CorrezionePiena - InizioCorrezione), 0.0, 1.0);
            if (quota == 0.0) continue;

            for (int k = 0; k < gruppo.Length; k++)
            {
                StazioneCarico prima = strisce[gruppo[k]], dopo = Fra(prima, buone[k]!, quota);
                strisce[gruppo[k]] = dopo;
                corrette++;
                resistenza += (dopo.Cd - prima.Cd) * prima.Area;
                profilo += (dopo.Cdo - prima.Cdo ?? 0.0) * prima.Area;
                forza += (dopo.Forza!.Value - prima.Forza!.Value) * prima.Area;
                momento += dopo.Momento - prima.Momento ?? default;
            }
        }
        if (corrette == 0) return null;

        (double seno, double coseno) = Math.SinCos(incidenzaGradi * Math.PI / 180.0);
        double portanza = forza.Z * coseno - forza.X * seno;
        return new CaricoSenzaContatto(carico with { Stazioni = strisce }, resistenza, forza, momento, portanza, profilo, corrette);
    }

    #endregion

    #region Dove stanno le strisce sulle superfici

    /// <summary>
    /// Una striscia e il suo posto sulla superficie ferma, senza deflessioni.
    /// </summary>
    /// <remarks>Apertura: distanza dalla radice lungo l'apertura [m], negativa sulla meta specchiata. Entrata e Uscita: la corda al centro della striscia.
    /// Verso: direzione in cui l'apertura cresce, vista da davanti.</remarks>
    private sealed record Posta(StazioneCarico Striscia, double Apertura, Punto3D Entrata, Punto3D Uscita, (double Y, double Z) Verso)
    {
        public double Corda => Striscia.Area / Striscia.Larghezza;

        /// <summary>Il punto della corda alla X data [m], visto da davanti.</summary>
        public (double Y, double Z) A(double x)
        {
            double quota = (x - Entrata.X) / (Uscita.X - Entrata.X);
            return (Entrata.Y + quota * (Uscita.Y - Entrata.Y), Entrata.Z + quota * (Uscita.Z - Entrata.Z));
        }
    }

    /// <summary>Le strisce, nello stesso ordine, ognuna sulla sua superficie; null se i fogli non tornano.</summary>
    private static Posta[]? Colloca(RisultatoCaricoApertura carico, IReadOnlyList<DefinizioneAla> superfici)
    {
        if (!carico.Fogli.SequenceEqual(Enumerable.Range(1, superfici.Sum(RisultatoCaricoApertura.FogliDi)))) return null;
        DefinizioneAla[] perFoglio = [.. superfici.SelectMany(superficie => Enumerable.Repeat(superficie, RisultatoCaricoApertura.FogliDi(superficie)))];
        Dictionary<DefinizioneAla, IReadOnlyList<SezioneAla>> sezioni = superfici.Distinct().ToDictionary(superficie => superficie, CalcolatoreSezioniAla.Calcola);
        return [.. carico.Stazioni.Select(striscia =>
        {
            DefinizioneAla superficie = perFoglio[striscia.Foglio - 1];
            Posta posta = SullaMeta(striscia, sezioni[superficie], 1.0, out double distanza);
            if (!superficie.Simmetrica) return posta;
            Posta copia = SullaMeta(striscia, sezioni[superficie], -1.0, out double distanzaCopia);
            return distanzaCopia < distanza ? copia : posta;
        })];
    }

    /// <summary>
    /// Il posto di una striscia su una meta della superficie: lato 1 quella definita, -1 la sua copia.
    /// </summary>
    /// <remarks>
    /// Vista da davanti, la striscia si proietta sul bordo d'uscita: la deflessione la sposta di traverso all'apertura, quindi il piede della perpendicolare e il
    /// suo posto vero. Output: la striscia collocata e la sua distanza dalla superficie [m].
    /// </remarks>
    private static Posta SullaMeta(StazioneCarico striscia, IReadOnlyList<SezioneAla> sezioni, double lato, out double distanza)
    {
        Punto3D Meta(Punto3D punto) => punto with { Y = lato * punto.Y };
        Posta? migliore = null;
        double percorsa = 0.0;
        distanza = double.PositiveInfinity;
        for (int i = 1; i < sezioni.Count; i++)
        {
            Punto3D daUscita = Meta(sezioni[i - 1].BordoUscita), aUscita = Meta(sezioni[i].BordoUscita), daEntrata = Meta(sezioni[i - 1].BordoEntrata), aEntrata = Meta(sezioni[i].BordoEntrata);
            double y = aUscita.Y - daUscita.Y, z = aUscita.Z - daUscita.Z, lunghezza = Math.Sqrt(y * y + z * z);
            if (lunghezza < CostantiNumeriche.TolleranzaGeometrica) continue;
            double frazione = Math.Clamp(((striscia.Y - daUscita.Y) * y + (striscia.Z - daUscita.Z) * z) / (lunghezza * lunghezza), 0.0, 1.0);
            Punto3D uscita = daUscita.Trasla(aUscita.Meno(daUscita), frazione), entrata = daEntrata.Trasla(aEntrata.Meno(daEntrata), frazione);
            double scarto = Math.Sqrt(Math.Pow(striscia.Y - uscita.Y, 2) + Math.Pow(striscia.Z - uscita.Z, 2));
            if (scarto < distanza) (distanza, migliore) = (scarto, new Posta(striscia, lato * (percorsa + frazione * lunghezza), entrata, uscita, (lato * y / lunghezza, lato * z / lunghezza)));
            percorsa += lunghezza;
        }
        return migliore ?? new Posta(striscia, 0.0, Meta(sezioni[0].BordoEntrata), Meta(sezioni[0].BordoUscita), (0.0, 0.0));
    }

    #endregion

    #region Strisce che si toccano

    /// <summary>Gruppi di strisce di superfici diverse che si toccano, con i loro numeri.</summary>
    private static List<int[]> Gruppi(Posta[] poste)
    {
        List<HashSet<int>> gruppi = [];
        for (int i = 0; i < poste.Length; i++)
            for (int j = i + 1; j < poste.Length; j++)
            {
                if (!SiToccano(poste[i], poste[j])) continue;
                HashSet<int>[] uniti = [.. gruppi.Where(gruppo => gruppo.Contains(i) || gruppo.Contains(j))];
                gruppi.RemoveAll(uniti.Contains);
                gruppi.Add([i, j, .. uniti.SelectMany(gruppo => gruppo)]);
            }
        return [.. gruppi.Select(gruppo => gruppo.Order().ToArray())];
    }

    /// <summary>Di quanto una superficie deve sporgere oltre l'altra per attraversarla davvero [m].</summary>
    private const double SporgenzaMinima = 0.01;

    /// <summary>
    /// Vero se nel gruppo tutte le superfici continuano da tutte e due le parti del contatto: si attraversano, OpenVSP le unisce e le forze locali si compensano.
    /// </summary>
    /// <remarks>
    /// Una superficie continua se oltre il contatto ha altre strisce, oppure se la sua ultima striscia sporge oltre l'altra superficie. La sporgenza si misura ai due
    /// estremi della corda comune e conta la minore: una deriva appoggiata a un piano di coda calettato sporge a un estremo solo, e resta un contatto.
    /// </remarks>
    private static bool SiAttraversano(Posta[] poste, int[] gruppo, HashSet<int> aContatto) => gruppo.GroupBy(i => poste[i].Striscia.Foglio).All(foglio =>
        new[] { -1.0, 1.0 }.All(parte =>
        {
            Posta ultima = foglio.Select(i => poste[i]).MaxBy(posta => parte * posta.Apertura)!;
            return Enumerable.Range(0, poste.Length).Any(j => !aContatto.Contains(j) && poste[j].Striscia.Foglio == foglio.Key && parte * poste[j].Apertura > parte * ultima.Apertura)
                || gruppo.Select(j => poste[j]).Where(altra => SiToccano(ultima, altra)).Select(altra => Sporgenza(ultima, altra, parte)).DefaultIfEmpty(0.0).Min() > SporgenzaMinima;
        }));

    /// <summary>Di quanto il bordo di una striscia, dalla parte data dell'apertura, passa oltre la corda dell'altra: il minore ai due estremi della corda comune [m].</summary>
    private static double Sporgenza(Posta striscia, Posta altra, double parte)
        => new[] { Math.Max(striscia.Entrata.X, altra.Entrata.X), Math.Min(striscia.Uscita.X, altra.Uscita.X) }.Min(x =>
        {
            ((double Y, double Z) qui, (double Y, double Z) li) = (striscia.A(x), altra.A(x));
            return parte * ((qui.Y - li.Y) * striscia.Verso.Y + (qui.Z - li.Z) * striscia.Verso.Z) + 0.5 * striscia.Striscia.Larghezza;
        });

    /// <summary>
    /// Vero se due strisce di superfici diverse si toccano: dove le corde si sovrappongono, viste da davanti passano a meno di mezza larghezza l'una piu mezza l'altra.
    /// </summary>
    /// <remarks>Le corde sono rette: anche la distanza vista da davanti fra le due e una retta in funzione di X, e il minimo si trova con una proiezione.</remarks>
    private static bool SiToccano(Posta prima, Posta seconda)
    {
        if (prima.Striscia.Foglio == seconda.Striscia.Foglio) return false;
        double inizio = Math.Max(prima.Entrata.X, seconda.Entrata.X), fine = Math.Min(prima.Uscita.X, seconda.Uscita.X);
        if (!(fine > inizio)) return false;

        (double Y, double Z) Scarto(double x) => (prima.A(x).Y - seconda.A(x).Y, prima.A(x).Z - seconda.A(x).Z);
        (double yInizio, double zInizio) = Scarto(inizio);
        (double yFine, double zFine) = Scarto(fine);
        double y = yFine - yInizio, z = zFine - zInizio, quadrato = y * y + z * z;
        double frazione = quadrato > 0.0 ? Math.Clamp(-(yInizio * y + zInizio * z) / quadrato, 0.0, 1.0) : 0.0;
        return Math.Sqrt(Math.Pow(yInizio + frazione * y, 2) + Math.Pow(zInizio + frazione * z, 2)) <= 0.5 * (prima.Striscia.Larghezza + seconda.Striscia.Larghezza);
    }

    #endregion

    #region Striscia buona al posto di quella disturbata

    /// <summary>
    /// La striscia i con i coefficienti delle strisce buone accanto: per ogni grandezza il valore di mezzo delle tre piu vicine, dalla parte della piu vicina.
    /// </summary>
    /// <remarks>
    /// Da una parte sola: ai due lati della deriva il carico del piano di coda e diverso. Posizione, larghezza e area restano le sue; se VSPAERO la stampa
    /// piu larga del vero (<see cref="LarghezzaVera"/>) i coefficienti si riducono in proporzione, come fa VSPAERO, e la forza e quella della larghezza vera.
    /// Il momento e quello della forza al quarto di corda (X e il bordo d'uscita) piu quello proprio della sezione, in proporzione ad area per corda.
    /// Null se sulla superficie non ci sono strisce buone.
    /// </remarks>
    private static StazioneCarico? Buona(Posta[] poste, int i, HashSet<int> aContatto, Punto3D polo)
    {
        Posta posto = poste[i];
        Posta[] buone = [.. Enumerable.Range(0, poste.Length).Where(j => !aContatto.Contains(j) && poste[j].Striscia.Foglio == posto.Striscia.Foglio).Select(j => poste[j])
            .OrderBy(altra => Math.Abs(altra.Apertura - posto.Apertura))];
        if (buone.Length == 0) return null;
        int parte = Math.Sign(buone[0].Apertura - posto.Apertura);
        StazioneCarico[] vicine = [.. buone.Where(altra => Math.Sign(altra.Apertura - posto.Apertura) == parte).Take(StrisceVicine).Select(altra => altra.Striscia)];

        double Valore(Func<StazioneCarico, double> grandezza) => Mezzo(vicine.Select(grandezza));
        Vettore3D Vettore(Func<StazioneCarico, Vettore3D> grandezza) => new(Valore(striscia => grandezza(striscia).X), Valore(striscia => grandezza(striscia).Y), Valore(striscia => grandezza(striscia).Z));
        static double Corda(StazioneCarico striscia) => striscia.Area / striscia.Larghezza;
        Vettore3D Braccio(StazioneCarico striscia) => new(striscia.X - 0.75 * Corda(striscia) - polo.X, striscia.Y - polo.Y, striscia.Z - polo.Z);

        double larghezza = LarghezzaVera(poste, posto, buone[0]) / posto.Striscia.Larghezza, area = posto.Striscia.Area * larghezza;
        Vettore3D forza = Vettore(striscia => striscia.Forza!.Value);
        Vettore3D? momento = posto.Striscia.Momento is null || vicine.Any(striscia => striscia.Momento is null) ? posto.Striscia.Momento
            : Vettore(striscia => (striscia.Momento!.Value - Braccio(striscia).Vettoriale(striscia.Forza!.Value * striscia.Area)) * (1.0 / (striscia.Area * Corda(striscia)))) * (area * posto.Corda)
              + Braccio(posto.Striscia).Vettoriale(forza * area);
        return posto.Striscia with
        {
            Cl = Valore(striscia => striscia.Cl) * larghezza, Cdi = Valore(striscia => striscia.Cdi) * larghezza, Cd = Valore(striscia => striscia.Cd) * larghezza,
            Cdo = vicine.Any(striscia => striscia.Cdo is null) ? posto.Striscia.Cdo : Valore(striscia => striscia.Cdo!.Value) * larghezza,
            Forza = forza * larghezza, Momento = momento,
        };
    }

    /// <summary>
    /// Larghezza vera di una striscia [m], dalla striscia buona piu vicina.
    /// </summary>
    /// <remarks>
    /// Accanto a una superficie mobile deflessa VSPAERO stampa la lunghezza del bordo d'uscita inclinato, piu grande della larghezza. I centri invece sono giusti e le
    /// strisce contigue: dal bordo di quella buona si arriva alla striscia un passo alla volta. Mai piu grande di quella stampata.
    /// </remarks>
    private static double LarghezzaVera(Posta[] poste, Posta posto, Posta buona)
    {
        double verso = Math.Sign(posto.Apertura - buona.Apertura), bordo = buona.Apertura + verso * 0.5 * buona.Striscia.Larghezza, larghezza = 0.0;
        foreach (Posta passo in poste.Where(altra => altra.Striscia.Foglio == posto.Striscia.Foglio && verso * (altra.Apertura - buona.Apertura) > 0.0 && verso * (posto.Apertura - altra.Apertura) >= 0.0)
            .OrderBy(altra => verso * altra.Apertura))
        {
            larghezza = 2.0 * verso * (passo.Apertura - bordo);
            if (!(larghezza > 0.0)) return posto.Striscia.Larghezza;
            bordo += verso * larghezza;
        }
        return larghezza > 0.0 && larghezza < LarghezzaBuona * posto.Striscia.Larghezza ? larghezza : posto.Striscia.Larghezza;
    }

    /// <summary>Il valore di mezzo; con un numero pari di valori la media dei due di mezzo.</summary>
    private static double Mezzo(IEnumerable<double> valori)
    {
        double[] ordinati = [.. valori.Order()];
        return 0.5 * (ordinati[(ordinati.Length - 1) / 2] + ordinati[ordinati.Length / 2]);
    }

    /// <summary>La striscia fra due con la stessa posizione: 0 la prima, 1 la seconda.</summary>
    private static StazioneCarico Fra(StazioneCarico prima, StazioneCarico seconda, double quota)
    {
        double Misto(double a, double b) => a + quota * (b - a);
        Vettore3D? Mista(Vettore3D? a, Vettore3D? b) => a + (b - a) * quota;
        return prima with
        {
            Cl = Misto(prima.Cl, seconda.Cl), Cdi = Misto(prima.Cdi, seconda.Cdi), Cd = Misto(prima.Cd, seconda.Cd),
            Cdo = prima.Cdo is { } a && seconda.Cdo is { } b ? Misto(a, b) : prima.Cdo,
            Forza = Mista(prima.Forza, seconda.Forza), Momento = Mista(prima.Momento, seconda.Momento),
        };
    }

    #endregion
}
