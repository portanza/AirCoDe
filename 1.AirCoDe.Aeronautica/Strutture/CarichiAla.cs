using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Carichi aerodinamici calcolati da VSPAERO, striscia per striscia e superficie per superficie.
/// </summary>
/// <remarks>
/// Prodotto da VSPAERO Span Load. Polo: quello dei momenti delle strisce [m], terna OpenVSP. Strisce: nell'ordine di Superfici, come
/// le stampa VSPAERO. In virata mancano gli effetti di p, q, r, che VSPAERO da per tutto il velivolo e non per striscia.
/// </remarks>
public sealed record CarichiVelivolo(Punto3D Polo, double PressioneDinamica, IReadOnlyList<DefinizioneAla> Superfici, IReadOnlyList<RisultatoCaricoApertura> Strisce, double? Massa, bool InVirata)
{
    /// <summary>Risultante aerodinamica di tutte le superfici [N], terna OpenVSP; null se VSPAERO non ha stampato le forze.</summary>
    public Vettore3D? Risultante
    {
        get
        {
            Vettore3D?[] forze = [.. Strisce.Where(carico => carico.Stazioni.Count > 0).Select(carico => carico.Risultante(PressioneDinamica))];
            return forze.Length == 0 || forze.Any(forza => forza is null) ? null : forze.Aggregate(default(Vettore3D), (somma, forza) => somma + forza!.Value);
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"Strip Loads: {string.Join(", ", Superfici.Select((superficie, i) => $"{superficie.Nome} {Strisce[i].Stazioni.Count} strips"))}, q {PressioneDinamica:0.#} Pa";
}

/// <summary>Una forza con il suo momento attorno a un polo comune, applicata alla distanza Eta [m] dalla radice lungo l'apertura.</summary>
public readonly record struct CaricoElementare(double Eta, Vettore3D Forza, Vettore3D Momento, Punto3D Punto);

/// <summary>
/// Sollecitazioni in una sezione dell'ala: tutto cio che sta piu all'esterno, riportato nella sezione.
/// </summary>
/// <remarks>
/// Terna OpenVSP, metri. Origine: bordo d'entrata della sezione; assi lungo la corda (verso coda) e lo spessore (verso il dorso);
/// Esterno: versore dell'apertura verso l'estremita. Forza e Momento [N, N m] attorno all'origine.
/// Con i nomi degli appunti: T2 taglio lungo lo spessore, positivo verso il dorso; M1 momento flettente, positivo se alza
/// l'estremita; Mt momento torcente, positivo cabrante, attorno al quarto di corda.
/// </remarks>
public sealed record StazioneSollecitata(double Eta, double Corda, Punto3D Origine, Vettore3D AsseCorda, Vettore3D AsseSpessore, Vettore3D Esterno, Vettore3D Forza, Vettore3D Momento)
{
    private static double Scalare(Vettore3D a, Vettore3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Taglio lungo lo spessore [N].</summary>
    public double T2 => Scalare(Forza, AsseSpessore);

    /// <summary>Taglio lungo la corda [N], positivo verso coda.</summary>
    public double T1 => Scalare(Forza, AsseCorda);

    /// <summary>Sforzo normale [N], positivo se tira.</summary>
    public double N => Scalare(Forza, Esterno);

    /// <summary>Momento flettente [N m], positivo se alza l'estremita: comprime il dorso.</summary>
    public double M1 => -Scalare(Momento, AsseSpessore.Vettoriale(Esterno));

    /// <summary>Momento flettente nel piano della corda [N m], positivo se porta l'estremita verso coda.</summary>
    public double M2 => -Scalare(Momento, AsseCorda.Vettoriale(Esterno));

    /// <summary>Momento torcente attorno a un punto della sezione [N m], positivo cabrante. Input: posizione x, y nella sezione [m].</summary>
    public double Torcente(double x, double y) => -(Scalare(Momento, AsseCorda.Vettoriale(AsseSpessore)) - (x * T2 - y * T1));

    /// <summary>Momento torcente attorno al quarto di corda [N m], positivo cabrante.</summary>
    public double Mt => Torcente(0.25 * Corda, 0.0);

    /// <summary>Le stesse sollecitazioni nella forma di <see cref="SezioneSottile"/>, con l'origine nel bordo d'entrata.</summary>
    public SollecitazioniSezione PerSezione() => new(T1, T2, N, -M2, -M1, -Torcente(0.0, 0.0));
}

/// <summary>Sollecitazioni di una semiala, dalla radice all'estremita, con i carichi che le danno.</summary>
public sealed record SemialaSollecitata(string Nome, bool Specchiata, double Apertura, IReadOnlyList<StazioneSollecitata> Stazioni, IReadOnlyList<CaricoElementare> Aerodinamici, IReadOnlyList<CaricoElementare> Inerziali);

/// <summary>Uscita di Wing Loads: la superficie, le sue semiali, il fattore con cui sono stati moltiplicati i carichi.</summary>
/// <remarks>
/// FattoreCarico: n dei carichi, coefficiente di sicurezza escluso; null senza massa. FattoreTotale moltiplica le forze del calcolo VSPAERO,
/// sicurezza compresa.
/// </remarks>
public sealed record SollecitazioniAla(DefinizioneAla Definizione, IReadOnlyList<SemialaSollecitata> Semiali, double? FattoreCarico, double CoefficienteSicurezza, double FattoreTotale, double MassaStruttura)
{
    /// <inheritdoc />
    public override string ToString() => $"Internal Loads: {Definizione.Nome}, {(FattoreCarico is double n ? $"n {n:0.##}, " : "")}safety factor {CoefficienteSicurezza:0.##}";
}

/// <summary>
/// Dai carichi distribuiti alle sollecitazioni: taglio, momento flettente e momento torcente lungo l'ala.
/// </summary>
/// <remarks>
/// L'ala e una mensola incastrata nella sua sezione di radice. In ogni sezione si sommano le forze e i momenti di tutto cio che
/// sta piu all'esterno: strisce di VSPAERO, spalmate sulla loro larghezza, e massa della struttura.
/// Massa: in volo libero il velivolo, di massa m, accelera quanto vuole la risultante aerodinamica R. Visto dal velivolo, ogni
/// chilogrammo pesa quindi -R / m, in volo livellato come in virata o in richiamata: alleggerisce l'ala.
/// </remarks>
public static class CalcolatoreSollecitazioni
{
    /// <summary>In quante parti si spalma una striscia.</summary>
    private const int PartiPerStriscia = 20;

    #region Fattore di carico

    /// <summary>
    /// Fattore di carico del calcolo VSPAERO, lungo l'asse Z del modello: n = Rz / (m g).
    /// </summary>
    public static double? FattoreCarico(CarichiVelivolo carichi, double massa)
        => carichi.Risultante is { } risultante ? risultante.Z / (massa * Aerodinamica.AtmosferaIsa.GravitaStandard) : null;

    #endregion

    #region Sollecitazioni delle semiali

    /// <summary>
    /// Sollecitazioni di una superficie.
    /// </summary>
    /// <remarks>
    /// Input: carichi del velivolo, indice della superficie, masse della sua struttura (baricentri nella terna OpenVSP), massa del
    /// velivolo (null: senza alleggerimento), fattore che moltiplica i carichi, numero di stazioni per semiala, coseno: tutte a
    /// distanza uguale. Output: una semiala, o due se la superficie e simmetrica. Null se VSPAERO non ha dato le forze.
    /// </remarks>
    public static IReadOnlyList<SemialaSollecitata>? Calcola(CarichiVelivolo carichi, int indice, IReadOnlyList<ElementoMassa> masse, double? massaVelivolo, double fattore, int stazioni)
    {
        DefinizioneAla definizione = carichi.Superfici[indice];
        RisultatoCaricoApertura strisce = carichi.Strisce[indice];
        if (carichi.Risultante is not { } risultante || strisce.Stazioni.Count == 0 || strisce.Risultante(1.0) is null)
            return null;

        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(definizione);
        Vettore3D perChilogrammo = massaVelivolo is double massa ? risultante * (-fattore / massa) : default;
        double lato = definizione.PosizioneRadice.Y < 0.0 ? -1.0 : 1.0;

        List<SemialaSollecitata> semiali = [];
        foreach (bool specchiata in definizione.Simmetrica ? new[] { false, true } : [false])
        {
            Traccia traccia = new(specchiata ? [.. sezioni.Select(Specchiata)] : sezioni, specchiata ? Specchio(definizione.AsseApertura) : definizione.AsseApertura);
            bool Appartiene(double y) => !definizione.Simmetrica || (specchiata ? lato * y < 0.0 : lato * y >= 0.0);

            List<CaricoElementare> aerodinamici = [.. strisce.Stazioni.Where(striscia => Appartiene(striscia.Y)).SelectMany(striscia => DaStriscia(striscia, traccia, carichi, fattore))];
            List<CaricoElementare> inerziali = massaVelivolo is null ? [] : [.. masse.Where(elemento => Appartiene(elemento.Baricentro.Y)).SelectMany(elemento => DaMassa(elemento, traccia, perChilogrammo, carichi.Polo))];

            CaricoElementare[] tutti = [.. aerodinamici, .. inerziali];
            semiali.Add(new SemialaSollecitata(definizione.Simmetrica ? (lato > 0.0) != specchiata ? "right" : "left" : definizione.Nome, specchiata, traccia.Apertura,
                [.. Enumerable.Range(0, stazioni).Select(i => traccia.Sollecitata(traccia.Apertura * i / (stazioni - 1.0), tutti, carichi.Polo))], aerodinamici, inerziali));
        }
        return semiali;
    }

    /// <summary>Una striscia di VSPAERO spalmata in parti uguali sulla sua larghezza, lungo la linea dei quarti di corda.</summary>
    private static IEnumerable<CaricoElementare> DaStriscia(StazioneCarico striscia, Traccia traccia, CarichiVelivolo carichi, double fattore)
    {
        double q = carichi.PressioneDinamica * fattore, eta = traccia.Eta(new Punto3D(striscia.X, striscia.Y, striscia.Z));
        Vettore3D forza = striscia.Forza!.Value * (q * striscia.Area);
        Punto3D centro = traccia.QuartoCorda(eta);
        Vettore3D momento = striscia.Momento is { } stampato ? stampato * q : Braccio(carichi.Polo, centro).Vettoriale(forza);
        /* Accanto a una superficie mobile deflessa VSPAERO stampa la striscia piu larga del vero (vedi ConLarghezzeVere): una parte
           uscirebbe dalla radice o dall'estremita e non si conterebbe. La striscia di bordo e larga il doppio della sua distanza dal bordo. */
        double larghezza = Math.Min(striscia.Larghezza * traccia.CosenoDiedro(eta), 2.0 * Math.Max(0.0, Math.Min(eta, traccia.Apertura - eta)));

        for (int i = 0; i < PartiPerStriscia; i++)
        {
            double posizione = eta + larghezza * ((i + 0.5) / PartiPerStriscia - 0.5);
            Punto3D punto = traccia.QuartoCorda(posizione);
            Vettore3D parte = forza * (1.0 / PartiPerStriscia);
            yield return new CaricoElementare(posizione, parte, momento * (1.0 / PartiPerStriscia) + Braccio(centro, punto).Vettoriale(parte), punto);
        }
    }

    /// <summary>
    /// Peso apparente di un pezzo della struttura.
    /// </summary>
    /// <remarks>
    /// Le centine e i pezzi delle superfici mobili stanno dov'e il loro baricentro. Longheroni e rivestimenti sono lunghi quanto l'ala: si spalmano con una massa per
    /// metro lineare in apertura che ha la stessa massa e lo stesso baricentro. Se il baricentro e troppo vicino a un estremo
    /// perche questa sia positiva, il pezzo resta concentrato.
    /// </remarks>
    private static IEnumerable<CaricoElementare> DaMassa(ElementoMassa elemento, Traccia traccia, Vettore3D perChilogrammo, Punto3D polo)
    {
        const int Parti = 100;
        double eta = traccia.Eta(elemento.Baricentro), frazione = eta / traccia.Apertura;
        CaricoElementare Peso(double posizione, Punto3D punto, double massa)
        {
            Vettore3D forza = perChilogrammo * massa;
            return new CaricoElementare(posizione, forza, Braccio(polo, punto).Vettoriale(forza), punto);
        }

        if (elemento.Corto || elemento.Tipo == "Rib" || frazione is < 1.0 / 3.0 or > 2.0 / 3.0)
        {
            yield return Peso(eta, elemento.Baricentro, elemento.Massa);
            yield break;
        }
        /* Densita 1 + k (2 s - 1), s da 0 a 1: il baricentro e 1/2 + k/6. */
        double pendenza = 6.0 * (frazione - 0.5);
        Punto3D linea = traccia.QuartoCorda(eta);
        Vettore3D scarto = Braccio(linea, elemento.Baricentro);
        for (int i = 0; i < Parti; i++)
        {
            double s = (i + 0.5) / Parti;
            Punto3D punto = traccia.QuartoCorda(s * traccia.Apertura);
            yield return Peso(s * traccia.Apertura, new Punto3D(punto.X + scarto.X, punto.Y + scarto.Y, punto.Z + scarto.Z), elemento.Massa / Parti * (1.0 + pendenza * (2.0 * s - 1.0)));
        }
    }

    private static Vettore3D Braccio(Punto3D da, Punto3D a) => new(a.X - da.X, a.Y - da.Y, a.Z - da.Z);

    private static Vettore3D Specchio(Vettore3D vettore) => new(vettore.X, -vettore.Y, vettore.Z);

    private static SezioneAla Specchiata(SezioneAla sezione) => sezione with
    {
        BordoEntrata = sezione.BordoEntrata with { Y = -sezione.BordoEntrata.Y },
        BordoUscita = sezione.BordoUscita with { Y = -sezione.BordoUscita.Y },
        DirezioneCorda = Specchio(sezione.DirezioneCorda),
        DirezioneSpessore = Specchio(sezione.DirezioneSpessore),
    };

    #endregion

    #region Sezioni intermedie

    /// <summary>
    /// Una semiala vista dalla distanza dalla radice, misurata in pianta: sezioni interpolate e somma dei carichi piu esterni.
    /// </summary>
    private sealed class Traccia(IReadOnlyList<SezioneAla> sezioni, Vettore3D esterno)
    {
        private readonly double[] _posizioni = [.. sezioni.Select(sezione => Lungo(sezioni[0].BordoEntrata, sezione.BordoEntrata, esterno))];

        public double Apertura => _posizioni[^1];

        private static double Lungo(Punto3D da, Punto3D a, Vettore3D asse) => (a.X - da.X) * asse.X + (a.Y - da.Y) * asse.Y + (a.Z - da.Z) * asse.Z;

        /// <summary>Distanza di un punto dalla radice [m].</summary>
        public double Eta(Punto3D punto) => Lungo(sezioni[0].BordoEntrata, punto, esterno);

        /// <summary>Tratto e frazione, senza uscire dall'ala.</summary>
        private (int Tratto, double Frazione) Dove(double eta)
        {
            int tratto = 0;
            while (tratto < sezioni.Count - 2 && eta > _posizioni[tratto + 1]) tratto++;
            return (tratto, Math.Clamp((eta - _posizioni[tratto]) / (_posizioni[tratto + 1] - _posizioni[tratto]), 0.0, 1.0));
        }

        private static Punto3D Fra(Punto3D a, Punto3D b, double f) => new(a.X + f * (b.X - a.X), a.Y + f * (b.Y - a.Y), a.Z + f * (b.Z - a.Z));

        private static Vettore3D Fra(Vettore3D a, Vettore3D b, double f) => (a * (1.0 - f) + b * f).Normalizza();

        /// <summary>Punto a un quarto di corda.</summary>
        public Punto3D QuartoCorda(double eta)
        {
            (int i, double f) = Dove(eta);
            return Fra(Fra(sezioni[i].BordoEntrata, sezioni[i].BordoUscita, 0.25), Fra(sezioni[i + 1].BordoEntrata, sezioni[i + 1].BordoUscita, 0.25), f);
        }

        /// <summary>Larghezza in pianta diviso larghezza lungo il diedro, nel tratto di questa posizione.</summary>
        public double CosenoDiedro(double eta)
        {
            (int i, _) = Dove(eta);
            Punto3D a = Fra(sezioni[i].BordoEntrata, sezioni[i].BordoUscita, 0.25), b = Fra(sezioni[i + 1].BordoEntrata, sezioni[i + 1].BordoUscita, 0.25);
            double pianta = _posizioni[i + 1] - _posizioni[i], lungoX = b.X - a.X;
            Vettore3D tratto = Braccio(a, b);
            return pianta / Math.Sqrt(Math.Max(pianta * pianta, tratto.Modulo * tratto.Modulo - lungoX * lungoX));
        }

        /// <summary>Sezione a una distanza dalla radice, con la somma dei carichi piu esterni attorno al suo bordo d'entrata.</summary>
        public StazioneSollecitata Sollecitata(double eta, IReadOnlyList<CaricoElementare> carichi, Punto3D polo)
        {
            (int i, double f) = Dove(eta);
            (SezioneAla interna, SezioneAla esterna) = (sezioni[i], sezioni[i + 1]);
            Punto3D origine = Fra(interna.BordoEntrata, esterna.BordoEntrata, f);

            Vettore3D forza = default, momento = default;
            foreach (CaricoElementare carico in carichi)
            {
                if (carico.Eta <= eta) continue;
                forza += carico.Forza;
                momento += carico.Momento;
            }
            return new StazioneSollecitata(eta, interna.Corda + f * (esterna.Corda - interna.Corda), origine,
                Fra(interna.DirezioneCorda, esterna.DirezioneCorda, f), Fra(interna.DirezioneSpessore, esterna.DirezioneSpessore, f), esterno,
                forza, momento + Braccio(origine, polo).Vettoriale(forza));
        }
    }

    #endregion
}
