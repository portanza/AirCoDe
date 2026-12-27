using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>Assetto del velivolo e posizione dei comandi: gli otto valori degli slider. Angoli in gradi, velocita in m/s.</summary>
/// <remarks>Rollio e beccheggio come in Earth Frame; deflessioni positive con il bordo d'uscita in basso (alettone: quello destro).</remarks>
public sealed record AssettoVolo(double Velocita, double IncidenzaGradi, double DerapataGradi = 0.0, double RollioGradi = 0.0, double BeccheggioGradi = 0.0,
    double AlettoneGradi = 0.0, double EquilibratoreGradi = 0.0, double TimoneGradi = 0.0);

/// <summary>Velivolo di cui si cerca l'assetto: riferimenti dei coefficienti, corrente, massa, nomi dei tre comandi in VSPAERO e momenti d'inerzia (null: non si contano).</summary>
public sealed record VelivoloDaEquilibrare(RiferimentiVspAero Riferimenti, CorrenteAsintotica Corrente, double Massa,
    string Alettone, string Equilibratore, string Timone, InerziaVelivolo? Inerzia = null);

/// <summary>
/// Assetto trovato, con cio che resta di forze e momenti.
/// </summary>
/// <remarks>
/// Bilancio: forze residue in assi vento [N], rampa, forza centripeta (<see cref="BilancioForze"/>). Momento [N m]: rollio,
/// beccheggio, imbardata in assi corpo, in virata con quello d'inerzia. Condizione: con la virata, se c'e. Calcoli: quante volte e servito VSPAERO.
/// Correzione: quanto l'ultimo passo ha ancora spostato alfa e comandi [gradi]; se l'assetto e la media degli ultimi calcoli (Mediato),
/// quanto al massimo se ne scostano.
/// </remarks>
public sealed record AssettoTrovato(AssettoVolo Assetto, BilancioForze Bilancio, Vettore3D Momento, CondizioneVolo Condizione, int Calcoli, double Correzione, bool Mediato);

/// <summary>
/// Trova l'assetto e i comandi che tengono il velivolo in volo stazionario: planata diritta, virata coordinata, scivolata.
/// </summary>
/// <remarks>
/// Si danno velocita, rollio e derapata; senza motore il resto e deciso dall'equilibrio attorno al baricentro:
///   forze:   R + W - m omega x V = 0 (in assi vento, <see cref="BilancioForze"/>);
///   momenti: M - omega x (I omega) = 0, nei tre assi corpo (<see cref="InerziaVelivolo"/>).
/// Incognite: alfa (forza Z), beccheggio theta (forza X: e la discesa che da la spinta), alettone, equilibratore e timone (i tre
/// momenti). Con derapata nulla il rollio e quello chiesto e la virata e coordinata (<see cref="VirataStazionaria.DaAssetto"/>):
/// la forza laterale che resta, piccola, e quella del timone e dell'alettone. Con derapata il volo e rettilineo e anche il
/// rollio e un'incognita: e l'inclinazione che bilancia la forza laterale.
///
/// I coefficienti vengono dalle derivate di VSPAERO (-stab), che comprendono quelle rispetto ai comandi, e con derapata da passi veri di
/// incidenza e comandi (<see cref="ScrittoreScriptVspAero.PassoComandoGradi"/>): sono una retta attorno
/// al punto calcolato. Si risolve con quella retta, si ricalcola VSPAERO nel punto trovato e si ripete finche il punto non si
/// sposta piu: la soluzione non dipende dalla linearizzazione. Di solito bastano due o tre calcoli.
/// VSPAERO ha un rumore suo, qualche decimo di grado sull'equilibratore: se il punto non si ferma ma balla in poco spazio, si prende la
/// media degli ultimi calcoli e si dice quanto ballano.
/// Limiti: quelli del calcolo potenziale. VSPAERO non vede lo stallo; la resistenza della fusoliera non c'e, come in VSPAERO Span Load. Il momento della fusoliera lo aggiunge chi da le derivate.
/// </remarks>
public static class SolutoreAssetto
{
    #region Costanti del procedimento

    private const double RadiantiPerGrado = Math.PI / 180.0;

    /// <summary>Incidenza del primo calcolo [gradi].</summary>
    public const double IncidenzaIniziale = 4.0;

    /// <summary>Il punto e trovato quando alfa e comandi si spostano meno di cosi [gradi]: meta del passo degli slider.</summary>
    public const double TolleranzaGradi = 0.05;

    /// <summary>Quanto gli ultimi calcoli possono scostarsi dalla loro media [gradi]: rumore di VSPAERO, non una soluzione che scappa.</summary>
    public const double RumoreGradi = 0.3;

    /// <summary>Oltre questo angolo [gradi] un'incognita non ha senso: ne un comando ne un'inclinazione di volo.</summary>
    private const double AngoloMassimoGradi = 60.0;

    /// <summary>Le incognite, nell'ordine in cui si risolvono.</summary>
    private static readonly string[] NomiIncognite = ["incidenza", "beccheggio", "alettone", "equilibratore", "timone", "rollio"];

    /// <summary>Quanti degli ultimi calcoli si guardano per il rumore.</summary>
    private const int CalcoliNellaMedia = 3;

    /// <summary>Calcoli di VSPAERO al massimo.</summary>
    public const int CalcoliMassimi = 5;

    /// <summary>Coefficienti di forza e di momento in assi OpenVSP, come le righe del .stab.</summary>
    private static readonly string[] Coefficienti = ["CFx", "CFy", "CFz", "CMx", "CMy", "CMz"];

    #endregion

    #region Ricerca dell'assetto con VSPAERO

    /// <summary>
    /// Cerca l'assetto di equilibrio.
    /// </summary>
    /// <remarks>
    /// Input: assetto chiesto (contano velocita, derapata e, con derapata nulla, rollio), velivolo, funzione che da le derivate
    /// di VSPAERO in un assetto (null se il calcolo non riesce).
    /// Output: assetto trovato, oppure il motivo per cui non c'e.
    /// </remarks>
    public static (AssettoTrovato? Trovato, string? Errore) Cerca(AssettoVolo chiesto, VelivoloDaEquilibrare velivolo, Func<AssettoVolo, DerivateStabilitaVspAero?> calcola)
    {
        if (!(velivolo.Massa > 0.0) || !(chiesto.Velocita > 0.0))
            return (null, "Servono massa e velocita positive.");
        if (Math.Abs(chiesto.RollioGradi) > VirataStazionaria.RollioMassimoGradi)
            return (null, $"Rollio oltre {VirataStazionaria.RollioMassimoGradi:0} gradi: la virata coordinata non si calcola.");

        AssettoVolo punto = chiesto with { IncidenzaGradi = IncidenzaIniziale, AlettoneGradi = 0.0, EquilibratoreGradi = 0.0, TimoneGradi = 0.0, BeccheggioGradi = 0.0 };
        List<AssettoVolo> stime = [];
        for (int calcolo = 1; calcolo <= CalcoliMassimi; calcolo++)
        {
            if (calcola(punto) is not { } derivate)
                return (null, "VSPAERO non ha dato le derivate di stabilita.");
            if (Mancanti(derivate, velivolo, rettilineo: chiesto.DerapataGradi != 0.0) is { Length: > 0 } mancanti)
                return (null, $"VSPAERO non ha dato le derivate di: {string.Join(", ", mancanti)}.");
            (AssettoVolo? risolto, (double Gradi, string Nome)? eccesso) = Risolvi(punto, derivate, velivolo);
            if (risolto is not { } nuovo)
                return (null, $"Nessun assetto in equilibrio con questi dati{(eccesso is null ? "" : $": servirebbero {eccesso.Value.Gradi:0} gradi di {eccesso.Value.Nome}")}. "
                    + Causa(chiesto.DerapataGradi != 0.0, eccesso?.Nome));

            double correzione = Scarto(nuovo, punto);
            if (correzione < TolleranzaGradi)
                return (Trovato(nuovo, correzione, mediato: false), null);
            stime.Add(nuovo);

            /* Ultimo calcolo: se le stime ballano attorno alla loro media l'equilibrio c'e, e la media e la stima migliore. */
            if (calcolo == CalcoliMassimi && !Scappa([.. stime.TakeLast(CalcoliNellaMedia + 1)]) && Media([.. stime.TakeLast(CalcoliNellaMedia)]) is var media
                && stime.TakeLast(CalcoliNellaMedia).Max(stima => Scarto(stima, media)) is var rumore && rumore < RumoreGradi)
                return (Trovato(media, rumore, mediato: true), null);
            punto = nuovo;

            AssettoTrovato? Trovato(AssettoVolo assetto, double scarto, bool mediato) => Equilibrio(assetto, punto, derivate, velivolo) is { } stato
                ? new AssettoTrovato(assetto, stato.Bilancio, stato.Momento, stato.Condizione, calcolo, scarto, mediato) : null;
        }
        /* Si dice a che punto si e arrivati: se un angolo e gia oltre la corsa del comando, il motivo e quello. */
        AssettoVolo ultima = stime[^1];
        (double passo, string nome) = Differenze(ultima, stime[^2]).Zip(NomiDifferenze).MaxBy(voce => Math.Abs(voce.First));
        return (null, $"Dopo {CalcoliMassimi} calcoli l'assetto si sposta ancora, di {Math.Abs(passo):0.0} gradi ({nome}): niente equilibrio affidabile con questi dati. "
            + $"Ultimo calcolo: incidenza {ultima.IncidenzaGradi:0.0}, alettone {ultima.AlettoneGradi:0.0}, equilibratore {ultima.EquilibratoreGradi:0.0}, timone {ultima.TimoneGradi:0.0} gradi.");
    }

    /// <summary>
    /// Perche l'equilibrio non c'e: lo dice l'incognita che servirebbe troppo grande; null = il metodo non converge. Equilibratore e beccheggio
    /// crescono sia con l'incidenza, cioe volando piano, sia con la derapata: da soli non bastano a dire quale delle due e.
    /// </summary>
    private static string Causa(bool scivolata, string? incognita) => (scivolata, incognita) switch
    {
        (false, _) => "La velocita e troppo bassa, o il rollio troppo grande.",
        (true, "incidenza") => "La velocita e troppo bassa per questo peso.",
        (true, "alettone" or "timone" or "rollio") => "La derapata e troppo grande.",
        _ => "La derapata e troppo grande, o la velocita troppo bassa.",
    };

    /// <summary>La differenza piu grande fra due assetti [gradi], su incidenza e comandi.</summary>
    private static double Scarto(AssettoVolo a, AssettoVolo b) => Differenze(a, b).Max(Math.Abs);

    /// <summary>I quattro angoli di <see cref="Differenze"/>, nello stesso ordine.</summary>
    private static readonly string[] NomiDifferenze = ["incidenza", "alettone", "equilibratore", "timone"];

    /// <summary>Differenze fra due assetti [gradi]: incidenza, alettone, equilibratore, timone.</summary>
    private static double[] Differenze(AssettoVolo a, AssettoVolo b) =>
        [a.IncidenzaGradi - b.IncidenzaGradi, a.AlettoneGradi - b.AlettoneGradi, a.EquilibratoreGradi - b.EquilibratoreGradi, a.TimoneGradi - b.TimoneGradi];

    /// <summary>
    /// Vero se le stime si spostano sempre dalla stessa parte, e in tutto piu del rumore: non ballano, scappano.
    /// </summary>
    private static bool Scappa(AssettoVolo[] stime)
    {
        double[][] passi = [.. stime.Skip(1).Zip(stime, Differenze)];
        return Enumerable.Range(0, passi[0].Length).Any(i => (passi.All(passo => passo[i] > 0.0) || passi.All(passo => passo[i] < 0.0)) && Math.Abs(passi.Sum(passo => passo[i])) > RumoreGradi);
    }

    /// <summary>Media di piu stime dello stesso assetto.</summary>
    private static AssettoVolo Media(AssettoVolo[] stime) => stime[^1] with
    {
        IncidenzaGradi = stime.Average(stima => stima.IncidenzaGradi), RollioGradi = stime.Average(stima => stima.RollioGradi), BeccheggioGradi = stime.Average(stima => stima.BeccheggioGradi),
        AlettoneGradi = stime.Average(stima => stima.AlettoneGradi), EquilibratoreGradi = stime.Average(stima => stima.EquilibratoreGradi), TimoneGradi = stime.Average(stima => stima.TimoneGradi),
    };

    /// <summary>Colonne che mancano fra le derivate: incidenza, i tre comandi e, se il volo puo essere una virata, le velocita angolari.</summary>
    public static string[] Mancanti(DerivateStabilitaVspAero derivate, VelivoloDaEquilibrare velivolo, bool rettilineo)
        => [.. new[] { "Total", "Alpha", velivolo.Alettone, velivolo.Equilibratore, velivolo.Timone }.Concat(rettilineo ? [] : ["p", "q", "r"])
            .Where(colonna => Coefficienti.Any(coefficiente => derivate.Valore(coefficiente, colonna) is null))];

    #endregion

    #region Equazioni di equilibrio

    /// <summary>
    /// Forze e momenti in un assetto, con i coefficienti lineari attorno al punto calcolato.
    /// </summary>
    /// <remarks>Input: assetto, punto in cui VSPAERO ha dato le derivate (per radiante), derivate, velivolo. Output: null se il bilancio non si calcola.</remarks>
    private static (BilancioForze Bilancio, Vettore3D Momento, CondizioneVolo Condizione)? Equilibrio(AssettoVolo assetto, AssettoVolo punto, DerivateStabilitaVspAero derivate, VelivoloDaEquilibrare velivolo)
    {
        RiferimentiVspAero riferimenti = velivolo.Riferimenti;
        CorrenteAsintotica corrente = velivolo.Corrente with { Vinf = assetto.Velocita };
        CondizioneVolo condizione = new(assetto.IncidenzaGradi, assetto.DerapataGradi, corrente, riferimenti.Polo);
        Vettore3D giu = TerneVelivolo.Terra(assetto.RollioGradi * RadiantiPerGrado, assetto.BeccheggioGradi * RadiantiPerGrado, 0.0).AsseZ;
        /* Come in VSPAERO Span Load: il rollio e una virata solo con derapata nulla. */
        if (assetto.DerapataGradi == 0.0 && VirataStazionaria.DaAssetto(TerneVelivolo.DaRhinoACorpo(giu), condizione.VelocitaCorpo) is { } virata)
            condizione = condizione with { Virata = virata };
        Vettore3D? rotazione = condizione.InVirata
            ? condizione.Virata!.VelocitaAngolariAdimensionali(corrente.Vinf, riferimenti.Bref, riferimenti.Cref) : null;

        double[] valori = [.. Coefficienti.Select(coefficiente =>
        {
            double Di(string colonna) => derivate.Valore(coefficiente, colonna)!.Value;
            return Di("Total")
                + RadiantiPerGrado * (Di("Alpha") * (assetto.IncidenzaGradi - punto.IncidenzaGradi)
                    + Di(velivolo.Alettone) * (assetto.AlettoneGradi - punto.AlettoneGradi)
                    + Di(velivolo.Equilibratore) * (assetto.EquilibratoreGradi - punto.EquilibratoreGradi)
                    + Di(velivolo.Timone) * (assetto.TimoneGradi - punto.TimoneGradi))
                + (rotazione is { } giri ? Di("p") * giri.X + Di("q") * giri.Y + Di("r") * giri.Z : 0.0);
        })];

        double scala = corrente.PressioneDinamica * riferimenti.Sref;
        Vettore3D forza = TerneVelivolo.DaVspARhino(new Vettore3D(valori[0], valori[1], valori[2]) * scala);
        Vettore3D momento = TerneVelivolo.DaRhinoACorpo(TerneVelivolo.DaVspARhino(
            new Vettore3D(valori[3] * riferimenti.Bref, valori[4] * riferimenti.Cref, valori[5] * riferimenti.Bref) * scala));
        if (condizione.InVirata && velivolo.Inerzia is { } inerzia)
            momento += inerzia.Momento(condizione.Virata!.VelocitaAngolareCorpo);
        return BilancioForze.Calcola(forza, giu, velivolo.Massa, condizione) is { } bilancio ? (bilancio, momento, condizione) : null;
    }

    /// <summary>
    /// Risolve le equazioni di equilibrio con il metodo di Newton (derivate numeriche).
    /// </summary>
    /// <remarks>
    /// Output: assetto; oppure null se il metodo non converge o esce dagli angoli sensati (<see cref="AngoloMassimoGradi"/>), e allora
    /// Eccesso dice quale angolo servirebbe, per esempio (75, "timone").
    /// </remarks>
    private static (AssettoVolo? Assetto, (double Gradi, string Nome)? Eccesso) Risolvi(AssettoVolo punto, DerivateStabilitaVspAero derivate, VelivoloDaEquilibrare velivolo)
    {
        bool scivolata = punto.DerapataGradi != 0.0;
        double peso = velivolo.Massa * AtmosferaIsa.GravitaStandard;

        AssettoVolo Da(double[] x) => punto with
        {
            IncidenzaGradi = x[0], BeccheggioGradi = x[1], AlettoneGradi = x[2], EquilibratoreGradi = x[3], TimoneGradi = x[4],
            RollioGradi = scivolata ? x[5] : punto.RollioGradi,
        };
        /* Residui adimensionali: forze sul peso, momenti sul peso per la corda. */
        double[]? Residui(double[] x)
        {
            if (Equilibrio(Da(x), punto, derivate, velivolo) is not { } stato)
                return null;
            double braccio = peso * velivolo.Riferimenti.Cref;
            double[] residui = [stato.Bilancio.Residuo.Z / peso, stato.Bilancio.Residuo.X / peso, stato.Momento.X / braccio, stato.Momento.Y / braccio, stato.Momento.Z / braccio];
            return scivolata ? [.. residui, stato.Bilancio.Residuo.Y / peso] : residui;
        }

        double[] incognite = [punto.IncidenzaGradi, punto.BeccheggioGradi, punto.AlettoneGradi, punto.EquilibratoreGradi, punto.TimoneGradi];
        if (scivolata)
            incognite = [.. incognite, punto.RollioGradi];

        for (int giro = 0; giro < 40; giro++)
        {
            if (Residui(incognite) is not { } residui)
                return (null, null);
            if (residui.Max(Math.Abs) < 1e-9)
            {
                (double angolo, string nome) = incognite.Zip(NomiIncognite).MaxBy(voce => Math.Abs(voce.First));
                return Math.Abs(angolo) > AngoloMassimoGradi ? (null, (Math.Abs(angolo), nome)) : (Da(incognite), null);
            }

            int numero = incognite.Length;
            double[,] jacobiana = new double[numero, numero];
            for (int colonna = 0; colonna < numero; colonna++)
            {
                double[] spostate = [.. incognite];
                spostate[colonna] += 1e-4;
                if (Residui(spostate) is not { } vicini)
                    return (null, null);
                for (int riga = 0; riga < numero; riga++)
                    jacobiana[riga, colonna] = (vicini[riga] - residui[riga]) / 1e-4;
            }
            if (SistemaLineare(jacobiana, residui) is not { } passo)
                return (null, null);
            /* Passi al massimo di 10 gradi: lontano dalla soluzione la retta non vale. */
            double freno = Math.Min(1.0, 10.0 / Math.Max(1e-12, passo.Max(Math.Abs)));
            for (int i = 0; i < numero; i++)
                incognite[i] -= freno * passo[i];
        }
        return (null, null);
    }

    /// <summary>Risolve A x = b con l'eliminazione di Gauss e la scelta del perno. Output: null se la matrice e singolare.</summary>
    internal static double[]? SistemaLineare(double[,] matrice, double[] termini)
    {
        int numero = termini.Length;
        double[,] a = (double[,])matrice.Clone();
        double[] b = [.. termini];
        for (int k = 0; k < numero; k++)
        {
            int perno = Enumerable.Range(k, numero - k).MaxBy(riga => Math.Abs(a[riga, k]));
            if (!(Math.Abs(a[perno, k]) > 1e-14))
                return null;
            for (int j = 0; j < numero; j++)
                (a[k, j], a[perno, j]) = (a[perno, j], a[k, j]);
            (b[k], b[perno]) = (b[perno], b[k]);
            for (int riga = k + 1; riga < numero; riga++)
            {
                double fattore = a[riga, k] / a[k, k];
                for (int j = k; j < numero; j++)
                    a[riga, j] -= fattore * a[k, j];
                b[riga] -= fattore * b[k];
            }
        }
        for (int k = numero - 1; k >= 0; k--)
        {
            for (int j = k + 1; j < numero; j++)
                b[k] -= a[k, j] * b[j];
            b[k] /= a[k, k];
        }
        return b;
    }

    #endregion

    #region Comandi sulle superfici

    /// <summary>
    /// Le stesse superfici con i comandi nella posizione dell'assetto.
    /// </summary>
    /// <remarks>Cambia le superfici mobili con quei nomi; flap e altre restano come sono. Con un assetto fisso la geometria non dipende piu dagli slider.</remarks>
    public static IReadOnlyList<DefinizioneAla> ConComandi(IEnumerable<DefinizioneAla> superfici, VelivoloDaEquilibrare velivolo, AssettoVolo assetto)
        => [.. superfici.Select(superficie => superficie with
        {
            SuperficiMobili = [.. superficie.Mobili.Select(mobile =>
                mobile.Nome == velivolo.Alettone ? mobile with { DeflessioneGradi = assetto.AlettoneGradi }
                : mobile.Nome == velivolo.Equilibratore ? mobile with { DeflessioneGradi = assetto.EquilibratoreGradi }
                : mobile.Nome == velivolo.Timone ? mobile with { DeflessioneGradi = assetto.TimoneGradi }
                : mobile)],
        })];

    #endregion
}
