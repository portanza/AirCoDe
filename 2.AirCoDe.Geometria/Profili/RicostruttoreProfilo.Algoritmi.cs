using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Profili;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Profili;

/// <summary>
/// Algoritmi geometrici della ricostruzione del profilo aerodinamico.
/// </summary>
/// <remarks>
/// Input: i rami estradosso e intradosso del profilo importato, con tagli, bulge,
/// tolleranza e modalita di chiusura scelti dall'utente.
/// Output: curva aperta e chiusa del profilo, misure di qualita, punti per l'export .dat.
/// Metodo (scelto con Luca, dic 2026): si tolgono k punti vicino al bordo d'entrata su ogni
/// ramo, ogni ramo diventa una cubica ai minimi quadrati con pochi punti di controllo (ApprossimazioneMinimiQuadrati,
/// Piegl-Tiller) e il naso si disegna con due mezze Bezier G3, una per lato, che si
/// incontrano nel punto del bordo d'entrata del file con la curvatura del cerchio del
/// bordo d'entrata (stimato dai punti) e la derivata della curvatura nulla: il picco di
/// curvatura sta esattamente al LE, il naso e tondo e non puo rientrare. E lo stesso
/// gesto che si fa modellando a mano: il bordo d'entrata, dove i punti del file sono fitti
/// e la curvatura enorme, lo disegna il raccordo e non il fit.
/// </remarks>
public static partial class RicostruttoreProfilo
{
    #region Zona del bordo d'entrata, punti di controllo e campioni dei rami

    /// <summary>Ascissa normalizzata sotto la quale un punto appartiene alla zona del bordo d'entrata.</summary>
    private const double AscissaZonaBordoEntrata = 0.05;

    /// <summary>Punti di controllo minimi e massimi per ogni ramo nel fit.</summary>
    private const int PuntiControlloMinimiRamo = 5;
    private const int PuntiControlloMassimiRamo = 30;

    /// <summary>Campioni lungo la curva per contare le ondulazioni della curvatura.</summary>
    private const int CampioniOndulazioni = 2000;

    #endregion

    #region Rami del profilo e punti di misura

    /// <summary>
    /// I due rami del profilo in coordinate Rhino.
    /// </summary>
    /// <param name="Estradosso">Dal bordo d'uscita al bordo d'entrata (incluso).</param>
    /// <param name="Intradosso">Dal bordo d'entrata (incluso) al bordo d'uscita.</param>
    private sealed record RamiProfilo(List<Point3d> Estradosso, List<Point3d> Intradosso);

    /// <summary>Un punto del file trasformato in sezione, con la sua ascissa normalizzata x/c.</summary>
    private readonly record struct PuntoDiControllo(Point3d Punto, double AscissaNormalizzata);

    #endregion

    #region Diario della ricostruzione

    /// <summary>Aggiunge una riga al diario se il diario e attivo (null nelle prove automatiche).</summary>
    private static void RegistraLog(List<string>? diario, string messaggio) => diario?.Add(messaggio);

    /// <summary>Formatta un numero per il diario con cultura invariante.</summary>
    private static string FormattaNumero(double valore) => valore.ToString("0.#####", CultureInfo.InvariantCulture);

    #endregion

    #region Punti del profilo nella terna di Rhino

    /// <summary>
    /// Porta un punto del profilo nel piano YZ di Rhino.
    /// </summary>
    /// <remarks>
    /// Terna di Rhino di AirCoDe (scelta di Luca, dic 2026), costruita perche le viste
    /// standard mostrino il velivolo: Right = vista laterale, Top = pianta, Front = vista
    /// frontale con il muso verso chi guarda. Quindi:
    ///   X verso la sinistra del pilota (semiala sinistra), Y verso coda, Z verso l'alto.
    /// La x del profilo (dal LE al TE) va su Y, la y del profilo (dorso) va su Z; il LE
    /// sta nell'origine. L'incidenza e una rotazione attorno a -X, cioe attorno alla Y
    /// della terna corpo (verso la destra del pilota): positiva cabra.
    /// </remarks>
    private static Point3d ConvertiPuntoRhino(Punto2D punto) => new(0.0, punto.X, punto.Y);

    /// <summary>Porta una lista di punti del profilo nel piano YZ di Rhino.</summary>
    private static List<Point3d> ConvertiPuntiRhino(IEnumerable<Punto2D> punti) => [.. punti.Select(ConvertiPuntoRhino)];

    /// <summary>Punto della corda alla posizione normalizzata indicata (0 = LE, 1 = TE).</summary>
    private static Point3d PuntoSuCorda(Point3d bordoEntrata, Point3d bordoUscita, double posizioneNormalizzata)
        => bordoEntrata + (bordoUscita - bordoEntrata) * posizioneNormalizzata;

    /// <summary>Aggiunge i punti saltando quelli che coincidono con il precedente.</summary>
    private static void AggiungiSenzaDuplicati(List<Point3d> destinazione, IEnumerable<Point3d> sorgente)
    {
        foreach (Point3d punto in sorgente)
        {
            if (destinazione.Count == 0 || destinazione[^1].DistanceTo(punto) > RhinoMath.ZeroTolerance)
                destinazione.Add(punto);
        }
    }

    #endregion

    #region Rami e curva originale

    /// <summary>
    /// Separa il profilo nei due rami, gia trasformati in sezione (corda, incidenza).
    /// </summary>
    /// <remarks>
    /// Input: profilo normalizzato e sezione. Output: estradosso TE->LE e intradosso LE->TE,
    /// che condividono il punto del bordo d'entrata. E l'ordine dei file Selig.
    /// </remarks>
    private static RamiProfilo CostruisciRamiProfilo(ProfiloAerodinamico profilo, SezioneProfiloAerodinamico sezione)
    {
        Point3d bordoEntrata = ConvertiPuntoRhino(sezione.TrasformaPunto(profilo.BordoEntrata));

        // L'estradosso normalizzato e ordinato LE->TE: lo si rovescia.
        List<Point3d> estradosso = [];
        AggiungiSenzaDuplicati(estradosso, Enumerable.Reverse(profilo.EstradossoNormalizzato).Select(punto => ConvertiPuntoRhino(sezione.TrasformaPunto(punto))));
        AggiungiSenzaDuplicati(estradosso, [bordoEntrata]);

        List<Point3d> intradosso = [bordoEntrata];
        AggiungiSenzaDuplicati(intradosso, profilo.IntradossoNormalizzato.Select(punto => ConvertiPuntoRhino(sezione.TrasformaPunto(punto))));

        return new RamiProfilo(estradosso, intradosso);
    }

    /// <summary>Unisce i rami nella sequenza TE->LE->TE senza ripetere il bordo d'entrata.</summary>
    private static List<Point3d> UnisciPuntiRami(RamiProfilo rami)
    {
        List<Point3d> punti = [];
        AggiungiSenzaDuplicati(punti, rami.Estradosso);
        AggiungiSenzaDuplicati(punti, rami.Intradosso);
        return punti;
    }

    /// <summary>
    /// Cubica che passa per tutti i punti del file: serve come riferimento visivo
    /// ("Original Curve") e come curva di partenza del fit di ogni ramo.
    /// </summary>
    private static Curve? CostruisciCurvaInterpolata(List<Point3d> punti)
    {
        if (punti.Count < 2)
            return null;

        if (punti.Count < 4)
            return new PolylineCurve(punti);

        return Curve.CreateInterpolatedCurve(punti, 3);
    }

    /// <summary>
    /// Punti del file in sezione, ciascuno con la sua x/c: sono il metro delle misure.
    /// </summary>
    private static List<PuntoDiControllo> CostruisciPuntiMisura(ProfiloAerodinamico profilo, SezioneProfiloAerodinamico sezione)
        => [.. profilo.PuntiNormalizzati.Select(punto => new PuntoDiControllo(ConvertiPuntoRhino(sezione.TrasformaPunto(punto)), punto.X))];

    #endregion

    #region Ricostruzione del profilo aperto

    /// <summary>I due rami gia approssimati, prima del raccordo al bordo d'entrata.</summary>
    private sealed record RamiFittati(NurbsCurve Estradosso, NurbsCurve Intradosso);

    /// <summary>
    /// Toglie i punti richiesti e approssima i due rami.
    /// </summary>
    /// <remarks>
    /// Input: rami, punti da togliere al bordo d'entrata (k) e al bordo d'uscita (m) su ogni
    /// ramo, tolleranza in unita modello, diario (null nelle prove).
    /// Output: i due rami come cubiche, oppure null se un ramo resta con meno di 4 punti
    /// o il fit non riesce.
    /// </remarks>
    private static RamiFittati? ApprossimaRami(RamiProfilo rami, int taglioEntrata, int taglioUscita, double tolleranzaAssoluta, List<string>? diario)
    {
        // Il punto del bordo d'uscita resta SEMPRE: tutti i profili finiscono alla stessa x (= corda).
        // Il taglio al bordo d'uscita toglie solo i punti interni subito prima di lui.
        // Estradosso TE->LE: [TE] + punti dopo i taglioUscita tolti, fino al taglio del LE.
        int restantiEstradosso = rami.Estradosso.Count - 1 - taglioUscita - taglioEntrata;
        // Intradosso LE->TE: dal taglio del LE fino ai taglioUscita tolti, poi [TE].
        int restantiIntradosso = rami.Intradosso.Count - 1 - taglioUscita - taglioEntrata;

        if (restantiEstradosso + 1 < PuntiMinimiRamo || restantiIntradosso + 1 < PuntiMinimiRamo)
            return null;

        List<Point3d> puntiEstradosso = [rami.Estradosso[0], .. rami.Estradosso.GetRange(1 + taglioUscita, restantiEstradosso)];
        List<Point3d> puntiIntradosso = [.. rami.Intradosso.GetRange(taglioEntrata, restantiIntradosso), rami.Intradosso[^1]];

        NurbsCurve? estradosso = ApprossimaRamo(puntiEstradosso, tolleranzaAssoluta, "Estradosso", diario);
        NurbsCurve? intradosso = ApprossimaRamo(puntiIntradosso, tolleranzaAssoluta, "Intradosso", diario);

        return estradosso is null || intradosso is null ? null : new RamiFittati(estradosso, intradosso);
    }

    /// <summary>
    /// Il naso scelto: taglio, le due meta del naso, il profilo aperto che ne risulta.
    /// </summary>
    /// <param name="Taglio">Punti tolti su ogni ramo vicino al bordo d'entrata.</param>
    /// <param name="Superiore">Meta del naso dall'estradosso al LE; null se si e usato il ripiego.</param>
    /// <param name="Inferiore">Meta del naso dal LE all'intradosso; null se si e usato il ripiego.</param>
    /// <param name="ScostamentoPercento">Scostamento dai punti del file nella zona del bordo d'entrata, in %c.</param>
    /// <param name="ProfiloAperto">Curva unica TE -> estradosso -> LE -> intradosso -> TE.</param>
    /// <param name="RaggioBordoEntrata">Raggio del cerchio del bordo d'entrata stimato dai punti del file.</param>
    /// <param name="BulgeManualeScartato">Vero se un bulge scelto dall'utente dava un naso non valido ed e stato sostituito dall'automatico.</param>
    /// <param name="RigheDiario">Righe del fit dei rami per il taglio scelto, da copiare nel diario.</param>
    /// <param name="BulgeRipiegoEstradosso">Solo per il ripiego: bulge del raccordo unico, lato estradosso.</param>
    /// <param name="BulgeRipiegoIntradosso">Solo per il ripiego: bulge del raccordo unico, lato intradosso.</param>
    private sealed record SceltaBordoEntrata(
        int Taglio,
        MezzoNaso? Superiore,
        MezzoNaso? Inferiore,
        double ScostamentoPercento,
        Curve ProfiloAperto,
        double RaggioBordoEntrata,
        bool BulgeManualeScartato,
        List<string> RigheDiario,
        double BulgeRipiegoEstradosso = 0.0,
        double BulgeRipiegoIntradosso = 0.0)
    {
        /// <summary>Vero se il naso tondo non e riuscito e si e usato il raccordo unico fra i rami.</summary>
        public bool Ripiego => Superiore is null || Inferiore is null;
    }

    /// <summary>
    /// Sceglie il naso del profilo: taglio e bulge richiesti, oppure i migliori se l'utente lascia 0.
    /// </summary>
    /// <remarks>
    /// Input: rami, taglio e bulge richiesti (0 = automatico, ciascuno per conto suo),
    /// taglio al bordo d'uscita, tolleranza, punti del file, corda.
    /// Output: il naso con il minimo scostamento dai punti del file nella zona del bordo
    /// d'entrata (x/c sotto <see cref="AscissaZonaBordoEntrata"/>). Se nessun taglio da un
    /// naso tondo valido si usa il RIPIEGO, il raccordo unico fra i rami
    /// (<see cref="ScegliRaccordoUnico"/>); null solo se fallisce anche quello.
    ///
    /// Quando serve il ripiego: il naso tondo impone al LE la tangente e la curvatura del
    /// cerchio stimato dai punti. Con pochi punti vicino al naso (2032c, clarky, e387) il
    /// cerchio e incerto e il vincolo diventa troppo rigido: ogni coppia di bulge da un flesso.
    ///
    /// Passi:
    ///   1. cerchio del bordo d'entrata stimato dai punti del file (una volta sola);
    ///   2. per ogni taglio k (2..5 se automatico) i rami si approssimano una volta sola;
    ///   3. per ogni meta si sceglie il miglior mezzo naso (<see cref="ScegliMezzoNaso"/>);
    ///      se un bulge manuale non da un mezzo naso valido, si ripiega sull'automatico;
    ///   4. si uniscono i quattro pezzi e si misura lo scostamento al bordo d'entrata;
    ///      vince il k con lo scostamento minore (a parita il piu piccolo).
    /// </remarks>
    private static SceltaBordoEntrata? ScegliBordoEntrata(
        RamiProfilo rami,
        int taglioRichiesto,
        double bulgeEstradossoRichiesto,
        double bulgeIntradossoRichiesto,
        int taglioUscita,
        double tolleranzaAssoluta,
        List<PuntoDiControllo> puntiMisura,
        double corda,
        CancellationToken annullamento)
    {
        // Decisione di Luca (dic 2026): niente naso tondo, raccordo G3 fra i rami che segue
        // il naso del file. Il codice del naso tondo resta sotto, non usato, finche Luca non
        // conferma il nuovo raccordo; poi si puo togliere.
        if (UsaRaccordoFraRami)
            return ScegliRaccordoUnico(
                rami, taglioRichiesto, bulgeEstradossoRichiesto, bulgeIntradossoRichiesto,
                taglioUscita, tolleranzaAssoluta, puntiMisura, corda, annullamento);

        // 1. Il cerchio dipende solo dai punti del file, non dal taglio.
        CerchioBordoEntrata? cerchio = StimaCerchioBordoEntrata(rami);
        if (cerchio is null)
            return ScegliRaccordoUnico(
                rami, taglioRichiesto, bulgeEstradossoRichiesto, bulgeIntradossoRichiesto,
                taglioUscita, tolleranzaAssoluta, puntiMisura, corda, annullamento);

        int[] tagli = taglioRichiesto > 0
            ? [taglioRichiesto]
            : [.. Enumerable.Range(TaglioBordoEntrataMinimoAutomatico, TaglioBordoEntrataMassimoAutomatico - TaglioBordoEntrataMinimoAutomatico + 1)];

        SceltaBordoEntrata? migliore = null;

        foreach (int taglio in tagli)
        {
            annullamento.ThrowIfCancellationRequested();

            // 2. Approssimazione dei rami, con un diario proprio: si tiene solo quello del taglio vincente.
            List<string> righeDiario = [];
            RamiFittati? ramiApprossimati = ApprossimaRami(rami, taglio, taglioUscita, tolleranzaAssoluta, righeDiario);
            if (ramiApprossimati is null)
                continue;

            // Punti tolti fra la fine del ramo e il bordo d'entrata (esclusi entrambi):
            // sono quelli che il naso deve avvicinare.
            List<Point3d> toltiEstradosso = rami.Estradosso.GetRange(rami.Estradosso.Count - taglio, taglio - 1);
            List<Point3d> toltiIntradosso = rami.Intradosso.GetRange(1, taglio - 1);

            // 3. Meta superiore: dalla fine dell'estradosso al LE, nel verso di percorrenza.
            Vector3d[] derivateEstradosso = ramiApprossimati.Estradosso.DerivativeAt(ramiApprossimati.Estradosso.Domain.T1, 3);
            // Meta inferiore costruita AL CONTRARIO, dall'inizio dell'intradosso verso il LE:
            // percorrere una curva all'indietro cambia segno alle derivate dispari (1a e 3a).
            Vector3d[] derivateIntradosso = ramiApprossimati.Intradosso.DerivativeAt(ramiApprossimati.Intradosso.Domain.T0, 3);
            if (derivateEstradosso is not { Length: >= 4 } || derivateIntradosso is not { Length: >= 4 })
                continue;

            bool manualeScartato = false;
            MezzoNaso? superiore = ScegliMezzoNasoConRipiego(
                ramiApprossimati.Estradosso.PointAtEnd, derivateEstradosso[1], derivateEstradosso[2], derivateEstradosso[3],
                cerchio.Value, cerchio.Value.Tangente, toltiEstradosso, bulgeEstradossoRichiesto, ref manualeScartato);
            MezzoNaso? inferiore = ScegliMezzoNasoConRipiego(
                ramiApprossimati.Intradosso.PointAtStart, -derivateIntradosso[1], derivateIntradosso[2], -derivateIntradosso[3],
                cerchio.Value, -cerchio.Value.Tangente, toltiIntradosso, bulgeIntradossoRichiesto, ref manualeScartato);
            if (superiore is null || inferiore is null)
                continue;

            // La meta inferiore e stata costruita intradosso -> LE: la giriamo LE -> intradosso.
            NurbsCurve nasoInferiore = inferiore.Value.Curva.DuplicateCurve() as NurbsCurve ?? inferiore.Value.Curva;
            nasoInferiore.Reverse();

            // 4. Profilo aperto e scostamento al bordo d'entrata.
            Curve[] unite = Curve.JoinCurves(
                [ramiApprossimati.Estradosso, superiore.Value.Curva, nasoInferiore, ramiApprossimati.Intradosso], TolleranzaUnione(tolleranzaAssoluta));
            if (unite.Length != 1)
                continue;

            Curve profiloAperto = unite[0].ToNurbsCurve();
            double scostamento = MisuraScostamenti(profiloAperto, puntiMisura, corda).BordoEntrata;
            if (scostamento < (migliore?.ScostamentoPercento ?? double.MaxValue))
            {
                migliore = new SceltaBordoEntrata(
                    taglio, superiore.Value, inferiore.Value with { Curva = nasoInferiore }, scostamento,
                    profiloAperto, cerchio.Value.Raggio, manualeScartato, righeDiario);
            }
        }

        // Nessun naso tondo valido: ripiego sul raccordo unico fra i rami.
        return migliore ?? ScegliRaccordoUnico(
            rami, taglioRichiesto, bulgeEstradossoRichiesto, bulgeIntradossoRichiesto,
            taglioUscita, tolleranzaAssoluta, puntiMisura, corda, annullamento);
    }

    /// <summary>
    /// Ricostruisce un ramo con una cubica ai minimi quadrati: pochi punti di controllo, niente ondulazioni.
    /// </summary>
    /// <remarks>
    /// Input: punti ordinati del ramo, tolleranza in unita modello, nome del ramo per il diario.
    /// Output: NURBS cubica con gli estremi esatti.
    /// Perche: l'interpolazione passa per ogni punto del file e ne copia il rumore (le
    /// coordinate hanno 5 decimali), e il grafico di curvatura ondeggia. Prima si faceva
    /// CreateNurbsCurveFit sull'interpolata: restituiva di nuovo l'interpolata (scarto 0),
    /// quindi il ramo non veniva davvero ricostruito.
    /// Passi: per n = 5..30 punti di controllo si calcola la cubica ai minimi quadrati
    /// (<see cref="ApprossimazioneMinimiQuadrati"/>) e il suo scostamento dai punti del file.
    /// Si sceglie la prima n in tolleranza senza ondulazioni di curvatura; se nessuna e
    /// liscia, la prima in tolleranza; se nessuna sta in tolleranza, la piu vicina ai punti.
    /// </remarks>
    private static NurbsCurve? ApprossimaRamo(List<Point3d> punti, double tolleranzaAssoluta, string nomeRamo, List<string>? diario)
    {
        NurbsCurve? sceltaLiscia = null, sceltaInTolleranza = null, sceltaMigliore = null;
        double scartoLiscia = 0, scartoInTolleranza = 0, scartoMigliore = double.MaxValue;
        int massimo = Math.Min(PuntiControlloMassimiRamo, punti.Count - 1);

        for (int numeroPuntiControllo = PuntiControlloMinimiRamo; numeroPuntiControllo <= massimo; numeroPuntiControllo++)
        {
            NurbsCurve? candidata = ApprossimazioneMinimiQuadrati.Approssima(punti, numeroPuntiControllo);
            if (candidata is null)
                continue;

            double scarto = ScartoDaiPunti(candidata, punti);
            if (scarto < scartoMigliore)
                (sceltaMigliore, scartoMigliore) = (candidata, scarto);

            if (scarto > tolleranzaAssoluta)
                continue;

            if (sceltaInTolleranza is null)
                (sceltaInTolleranza, scartoInTolleranza) = (candidata, scarto);

            if (ContaOndulazioni(candidata) == 0)
            {
                (sceltaLiscia, scartoLiscia) = (candidata, scarto);
                break;
            }
        }

        (NurbsCurve? scelta, double scartoScelto, string nota) =
            sceltaLiscia is not null ? (sceltaLiscia, scartoLiscia, "liscia")
            : sceltaInTolleranza is not null ? (sceltaInTolleranza, scartoInTolleranza, "in tolleranza ma con ondulazioni")
            : (sceltaMigliore, scartoMigliore, "fuori tolleranza, la piu vicina");

        if (scelta is null)
        {
            RegistraLog(diario, $"{nomeRamo}: minimi quadrati non riusciti, uso l'interpolazione dei {punti.Count} punti");
            return Curve.CreateInterpolatedCurve(punti, 3)?.ToNurbsCurve();
        }

        RegistraLog(diario,
            $"{nomeRamo}: {punti.Count} punti -> cubica ai minimi quadrati con {scelta.Points.Count} punti di controllo ({nota}), scarto massimo {FormattaNumero(scartoScelto)}");
        return scelta;
    }

    /// <summary>Distanza massima fra i punti del ramo e la curva.</summary>
    private static double ScartoDaiPunti(Curve curva, List<Point3d> punti) =>
        punti.Max(punto => curva.ClosestPoint(punto, out double parametro) ? punto.DistanceTo(curva.PointAt(parametro)) : double.MaxValue);

    /// <summary>Tolleranza per unire i pezzi: molto piu stretta del fit, cosi l'unione non sposta nulla.</summary>
    private static double TolleranzaUnione(double tolleranzaAssoluta) => Math.Max(RhinoMath.SqrtEpsilon, 1e-3 * tolleranzaAssoluta);

    #endregion

    #region Bulge, pesi e livelli di forma del raccordo al bordo d'entrata

    /// <summary>Vero: il naso e il raccordo G3 fra i rami (metodo attuale). Falso: naso tondo (vecchio).</summary>
    private const bool UsaRaccordoFraRami = true;

    /// <summary>Bulge provati per ogni lato del raccordo (velocita all'estremo = bulge x distanza fra gli estremi).</summary>
    private static readonly double[] BulgeRaccordo = [0.2, 0.3, 0.5, 0.75, 1.0, 1.5, 2.0, 3.0];

    /// <summary>Pesi della liscezza rispetto alla vicinanza ai punti tolti: dal piu fedele al piu liscio.</summary>
    private static readonly double[] PesiLiscezza = [0.03, 0.1, 0.3, 1.0];

    /// <summary>
    /// Controlli di forma del raccordo, dal piu severo al piu permissivo.
    /// </summary>
    /// <remarks>
    /// CurvaturaMinima: la curvatura nel raccordo non scende sotto questa frazione della minore
    /// delle curvature agli estremi (niente tratti piatti, niente flessi).
    /// PiccoMassimo: la curvatura non supera questo multiplo della maggiore delle due agli estremi.
    /// Si usa il primo livello che da almeno un raccordo valido: i profili con il naso molto
    /// aguzzo e pochi punti (2032c, e387) passano solo dal terzo. Non c'e un livello "accetta
    /// tutto": con flessi o cappi (es. nacam12, file con pochi punti e un punto sbagliato)
    /// il ricostruttore usa la curva sui punti del file, come faceva AirCoDe GH1.
    /// </remarks>
    private static readonly (double CurvaturaMinima, double PiccoMassimo)[] LivelliForma =
        [(0.9, 4.0), (0.5, 8.0), (1e-4, double.PositiveInfinity)];

    /// <summary>Quanti dei primi livelli di forma valgono per i valori manuali: quelli che danno un naso buono.</summary>
    private const int LivelliSevere = 2;

    /// <summary>Quanto il raccordo puo superare il bordo d'entrata del file, in frazione di corda.</summary>
    private const double SporgenzaMassimaBordoEntrata = 3e-4;

    /// <summary>Campioni lungo il raccordo per le misure e per proiettare i punti tolti.</summary>
    private const int CampioniRaccordo = 300;

    /// <summary>Polinomi di Bernstein nei campioni del raccordo: sempre gli stessi, e la ricerca del punto piu vicino li chiede milioni di volte.</summary>
    private static readonly double[][] BernsteinCampioni = [.. Enumerable.Range(0, CampioniRaccordo + 1).Select(i => Bernstein(GradoRaccordo, (double)i / CampioniRaccordo))];

    /// <summary>Volte in cui si ricalcolano i parametri dei punti tolti sul raccordo.</summary>
    private const int IterazioniParametri = 4;

    /// <summary>
    /// Derivate di un estremo del raccordo: punto e derivate 1a, 2a, 3a del ramo nel verso di percorrenza.
    /// </summary>
    private readonly record struct EstremoRaccordo(Point3d Punto, Vector3d D1, Vector3d D2, Vector3d D3);

    /// <summary>
    /// Un raccordo senza cappi e senza sporgenze, con le curvature che servono ai livelli di forma.
    /// </summary>
    /// <remarks>Curvature minima e massima lungo il raccordo; minore e maggiore delle due agli estremi.</remarks>
    private readonly record struct RaccordoMisurato(NurbsCurve Curva, double BulgeEstradosso, double BulgeIntradosso,
        double CurvaturaMinima, double CurvaturaMassima, double MinoreAgliEstremi, double MaggioreAgliEstremi)
    {
        /// <summary>Vero se le curvature stanno nei limiti di un livello di forma (<see cref="LivelliForma"/>).</summary>
        public bool Accettabile((double CurvaturaMinima, double PiccoMassimo) limiti)
            => CurvaturaMinima >= limiti.CurvaturaMinima * MinoreAgliEstremi && CurvaturaMassima <= limiti.PiccoMassimo * MaggioreAgliEstremi;
    }

    /// <summary>Un taglio pronto per tutti i livelli di forma: rami approssimati e loro diario, punti tolti al naso, raccordi misurati.</summary>
    private sealed record TaglioPreparato(int Taglio, RamiFittati Rami, List<string> Diario, List<Point3d> Tolti, List<RaccordoMisurato> Raccordi);

    #endregion

    #region Scelta del raccordo fra i rami

    /// <summary>
    /// Raccordo G3 dalla fine dell'estradosso all'inizio dell'intradosso, che segue il naso del file.
    /// </summary>
    /// <remarks>
    /// Input: rami, taglio e bulge richiesti (0 = automatico), taglio al bordo d'uscita,
    /// tolleranza, punti del file, corda. Output: il profilo aperto con il raccordo scelto.
    ///
    /// Passi:
    ///   1. per ogni taglio k (1..5 se automatico) si approssimano i rami e si prendono i
    ///      punti tolti al naso (compreso il LE): sono la forma che il raccordo deve seguire;
    ///   2. per ogni coppia di bulge e ogni peso di liscezza si costruisce il raccordo
    ///      (<see cref="CreaRaccordo"/>) e si scartano quelli che non passano i controlli di
    ///      forma (<see cref="MisuraRaccordo"/>, <see cref="RaccordoMisurato.Accettabile"/>);
    ///   3. per ogni taglio vince il raccordo piu vicino ai punti tolti; fra i tagli vince
    ///      quello con lo scostamento minore nella zona del bordo d'entrata.
    /// Se un bulge manuale non da nessun raccordo valido, si ripete con i bulge automatici
    /// e lo si segnala (BulgeManualeScartato).
    /// </remarks>
    private static SceltaBordoEntrata? ScegliRaccordoUnico(
        RamiProfilo rami,
        int taglioRichiesto,
        double bulgeEstradossoRichiesto,
        double bulgeIntradossoRichiesto,
        int taglioUscita,
        double tolleranzaAssoluta,
        List<PuntoDiControllo> puntiMisura,
        double corda,
        CancellationToken annullamento)
    {
        int[] tuttiTagli = [.. Enumerable.Range(1, TaglioBordoEntrataMassimoAutomatico)];
        bool manuale = taglioRichiesto > 0 || bulgeEstradossoRichiesto > 0.0 || bulgeIntradossoRichiesto > 0.0;

        // Prima i valori dell'utente, ma solo se danno un naso buono (livelli di forma severi).
        SceltaBordoEntrata? scelta = ScegliRaccordoConBulge(
            rami, taglioRichiesto > 0 ? [taglioRichiesto] : tuttiTagli, bulgeEstradossoRichiesto, bulgeIntradossoRichiesto,
            taglioUscita, tolleranzaAssoluta, puntiMisura, corda, annullamento, soloLivelliSevere: manuale);

        // Altrimenti tutto automatico (taglio e bulge), e lo si segnala.
        if (scelta is null && manuale)
        {
            scelta = ScegliRaccordoConBulge(
                rami, tuttiTagli, 0.0, 0.0, taglioUscita, tolleranzaAssoluta, puntiMisura, corda, annullamento, soloLivelliSevere: false);
            if (scelta is not null)
                scelta = scelta with { BulgeManualeScartato = true };
        }

        return scelta;
    }

    /// <summary>
    /// Cerca il raccordo migliore con i bulge dati (0 = tutti i candidati), livello di forma per livello.
    /// </summary>
    /// <param name="soloLivelliSevere">Vero con taglio o bulge manuali: si provano solo i primi
    /// <see cref="LivelliSevere"/> livelli, cosi un valore che darebbe un naso storto o
    /// appiattito passa all'automatico.</param>
    private static SceltaBordoEntrata? ScegliRaccordoConBulge(
        RamiProfilo rami,
        int[] tagli,
        double bulgeEstradossoRichiesto,
        double bulgeIntradossoRichiesto,
        int taglioUscita,
        double tolleranzaAssoluta,
        List<PuntoDiControllo> puntiMisura,
        double corda,
        CancellationToken annullamento,
        bool soloLivelliSevere)
    {
        double[] candidatiEstradosso = bulgeEstradossoRichiesto > 0.0 ? [bulgeEstradossoRichiesto] : BulgeRaccordo;
        double[] candidatiIntradosso = bulgeIntradossoRichiesto > 0.0 ? [bulgeIntradossoRichiesto] : BulgeRaccordo;

        // Bordo d'entrata e direzione della corda: servono a vedere se il raccordo sporge davanti al LE.
        Point3d bordoEntrata = rami.Estradosso[^1];
        Vector3d direzioneCorda = rami.Estradosso[0] - bordoEntrata;
        if (!direzioneCorda.Unitize())
            return null;

        /* Da un livello di forma all'altro cambiano solo le soglie: rami e raccordi si preparano una volta per taglio. */
        List<TaglioPreparato> preparati = [.. tagli
            .Select(taglio => PreparaTaglio(rami, taglio, taglioUscita, tolleranzaAssoluta, candidatiEstradosso, candidatiIntradosso, bordoEntrata, direzioneCorda, corda, annullamento))
            .OfType<TaglioPreparato>()];

        foreach ((double CurvaturaMinima, double PiccoMassimo) limiti in LivelliForma.Take(soloLivelliSevere ? LivelliSevere : LivelliForma.Length))
        {
            SceltaBordoEntrata? migliore = null;

            foreach (TaglioPreparato preparato in preparati)
            {
                annullamento.ThrowIfCancellationRequested();

                /* A pari scarto resta il primo: l'ordine dei raccordi conta. */
                RaccordoMisurato? vincitore = null;
                double scartoMinimo = double.MaxValue;
                foreach (RaccordoMisurato raccordo in preparato.Raccordi.Where(raccordo => raccordo.Accettabile(limiti)))
                {
                    double scarto = ScartoDaiPunti(raccordo.Curva, preparato.Tolti);
                    if (scarto < scartoMinimo)
                        (vincitore, scartoMinimo) = (raccordo, scarto);
                }

                if (vincitore is not { } scelto)
                    continue;

                Curve[] unite = Curve.JoinCurves([preparato.Rami.Estradosso, scelto.Curva, preparato.Rami.Intradosso], TolleranzaUnione(tolleranzaAssoluta));
                if (unite.Length != 1)
                    continue;

                Curve profiloAperto = unite[0].ToNurbsCurve();
                double scostamento = MisuraScostamenti(profiloAperto, puntiMisura, corda).BordoEntrata;
                if (scostamento < (migliore?.ScostamentoPercento ?? double.MaxValue))
                {
                    migliore = new SceltaBordoEntrata(
                        preparato.Taglio, null, null, scostamento, profiloAperto, double.NaN, false, preparato.Diario,
                        scelto.BulgeEstradosso, scelto.BulgeIntradosso);
                }
            }

            if (migliore is not null)
                return migliore;
        }

        return null;
    }

    /// <summary>
    /// Approssima i rami per un taglio, costruisce tutti i raccordi dei bulge e dei pesi dati e li misura.
    /// </summary>
    /// <remarks>
    /// Input: rami, taglio al bordo d'entrata e al bordo d'uscita, tolleranza, bulge da provare sui due lati, bordo d'entrata, direzione della
    /// corda e corda. Output: il taglio pronto, null se i rami non si approssimano. I raccordi restano nell'ordine bulge estradosso, bulge
    /// intradosso, peso. Ognuno e una curva sua e non dipende dagli altri: si calcolano insieme, e i numeri sono gli stessi.
    /// </remarks>
    private static TaglioPreparato? PreparaTaglio(
        RamiProfilo rami, int taglio, int taglioUscita, double tolleranzaAssoluta, double[] candidatiEstradosso, double[] candidatiIntradosso,
        Point3d bordoEntrata, Vector3d direzioneCorda, double corda, CancellationToken annullamento)
    {
        annullamento.ThrowIfCancellationRequested();

        List<string> righeDiario = [];
        if (ApprossimaRami(rami, taglio, taglioUscita, tolleranzaAssoluta, righeDiario) is not { } approssimati)
            return null;

        // Punti tolti al naso, dalla fine dell'estradosso (escluso) all'inizio dell'intradosso
        // (escluso), LE compreso: e la forma che il raccordo deve seguire.
        List<Point3d> tolti = [.. rami.Estradosso.GetRange(rami.Estradosso.Count - taglio, taglio), .. rami.Intradosso.GetRange(1, taglio - 1)];

        Vector3d[] derivateEstradosso = approssimati.Estradosso.DerivativeAt(approssimati.Estradosso.Domain.T1, 3);
        Vector3d[] derivateIntradosso = approssimati.Intradosso.DerivativeAt(approssimati.Intradosso.Domain.T0, 3);
        if (derivateEstradosso is not { Length: >= 4 } || derivateIntradosso is not { Length: >= 4 })
            return null;

        EstremoRaccordo inizio = new(approssimati.Estradosso.PointAtEnd, derivateEstradosso[1], derivateEstradosso[2], derivateEstradosso[3]);
        EstremoRaccordo fine = new(approssimati.Intradosso.PointAtStart, derivateIntradosso[1], derivateIntradosso[2], derivateIntradosso[3]);

        // Verso di rotazione del profilo (lungo X: il profilo sta nel piano YZ).
        double segno = Math.Sign(Vector3d.CrossProduct(inizio.D1, inizio.D2).X);
        if (segno == 0.0)
            return null;

        var prove = from bulgeEstradosso in candidatiEstradosso
                    from bulgeIntradosso in candidatiIntradosso
                    from peso in PesiLiscezza
                    select (bulgeEstradosso, bulgeIntradosso, peso);
        List<RaccordoMisurato> raccordi = [.. prove.ToArray().AsParallel().AsOrdered().WithCancellation(annullamento)
            .Select(prova => CreaRaccordo(inizio, fine, prova.bulgeEstradosso, prova.bulgeIntradosso, tolti, prova.peso) is { } curva
                ? MisuraRaccordo(curva, prova.bulgeEstradosso, prova.bulgeIntradosso, segno, bordoEntrata, direzioneCorda, corda) : null)
            .OfType<RaccordoMisurato>()];

        return new TaglioPreparato(taglio, approssimati, righeDiario, tolti, raccordi);
    }

    #endregion

    #region Costruzione del raccordo G3 ai minimi quadrati

    /// <summary>
    /// Raccordo G3 (Bezier di grado 7) che segue i punti tolti al naso.
    /// </summary>
    /// <remarks>
    /// Input: estremi con le derivate dei rami, bulge dei due lati, punti tolti, peso della liscezza.
    /// Output: la Bezier, oppure null.
    ///
    /// Idea. G3 non vuol dire "derivate uguali", ma "uguali a meno di cambiare il passo del
    /// parametro". Se il parametro del ramo u diventa u(t), le derivate del raccordo devono essere:
    ///   C1 = l D1
    ///   C2 = l^2 D2 + a D1
    ///   C3 = l^3 D3 + 3 l a D2 + b D1
    /// con l &gt; 0 (velocita, dal bulge) e a, b LIBERI: tangente, curvatura e derivata della
    /// curvatura restano quelle del ramo qualunque siano a e b. Prima si usava a = b = 0:
    /// il raccordo era obbligato a una sola forma e al naso faceva la S.
    /// Qui a e b (due per lato, quattro in tutto) si scelgono ai MINIMI QUADRATI perche il
    /// raccordo passi vicino ai punti tolti, con un termine di liscezza (differenze terze del
    /// poligono di controllo) pesato da <paramref name="pesoLiscezza"/>.
    /// I punti di controllo dipendono in modo lineare da (a, b): il problema e lineare, ma il
    /// parametro t di ogni punto tolto si conosce solo dopo, quindi si ripete qualche volta
    /// (prima t dalle distanze lungo la spezzata, poi t del punto piu vicino sul raccordo).
    /// </remarks>
    private static NurbsCurve? CreaRaccordo(
        EstremoRaccordo inizio,
        EstremoRaccordo fine,
        double bulgeEstradosso,
        double bulgeIntradosso,
        List<Point3d> tolti,
        double pesoLiscezza)
    {
        double distanza = inizio.Punto.DistanceTo(fine.Punto);
        double velocitaEstradosso = inizio.D1.Length;
        double velocitaIntradosso = fine.D1.Length;
        if (distanza <= RhinoMath.ZeroTolerance || velocitaEstradosso <= RhinoMath.ZeroTolerance || velocitaIntradosso <= RhinoMath.ZeroTolerance)
            return null;

        double scalaEstradosso = bulgeEstradosso * distanza / velocitaEstradosso;
        double scalaIntradosso = bulgeIntradosso * distanza / velocitaIntradosso;

        // Poligono di base (a = b = 0) e come si sposta per ogni incognita: P(x) = P0 + somma x_j G_j.
        Point3d[] poligonoBase = PoligonoRaccordo(inizio, fine, scalaEstradosso, scalaIntradosso, 0.0, 0.0, 0.0, 0.0);
        Vector3d[][] direzioni = new Vector3d[4][];
        for (int j = 0; j < 4; j++)
        {
            Point3d[] spostato = PoligonoRaccordo(inizio, fine, scalaEstradosso, scalaIntradosso, j == 0 ? 1.0 : 0.0, j == 1 ? 1.0 : 0.0, j == 2 ? 1.0 : 0.0, j == 3 ? 1.0 : 0.0);
            direzioni[j] = [.. spostato.Select((vertice, i) => vertice - poligonoBase[i])];
        }

        // Parametri iniziali dei punti tolti: distanze lungo la spezzata estremo -> tolti -> estremo.
        double[] parametri = ParametriSpezzata(inizio.Punto, tolti, fine.Punto);

        Point3d[] poligono = poligonoBase;
        for (int iterazione = 0; iterazione < IterazioniParametri; iterazione++)
        {
            double[]? incognite = RisolviMinimiQuadratiRaccordo(poligonoBase, direzioni, tolti, parametri, pesoLiscezza);
            if (incognite is null)
                return null;

            poligono = [.. poligonoBase.Select((vertice, i) => vertice + incognite[0] * direzioni[0][i] + incognite[1] * direzioni[1][i] + incognite[2] * direzioni[2][i] + incognite[3] * direzioni[3][i])];
            /* I parametri servono all'iterazione dopo: dell'ultima non li legge nessuno. */
            if (iterazione + 1 < IterazioniParametri)
                parametri = [.. tolti.Select(puntoTolto => ParametroPiuVicino(poligono, puntoTolto))];
        }

        NurbsCurve? bezier = NurbsCurve.Create(false, GradoRaccordo, poligono);
        return bezier is not null && bezier.IsValid ? bezier : null;
    }

    /// <summary>
    /// Poligono di controllo della Bezier G3 per le scale della velocita (scalaEstradosso, scalaIntradosso) e le liberta (a, b) dei due lati.
    /// </summary>
    private static Point3d[] PoligonoRaccordo(
        EstremoRaccordo inizio, EstremoRaccordo fine, double scalaEstradosso, double scalaIntradosso,
        double aEstradosso, double bEstradosso, double aIntradosso, double bIntradosso)
    {
        // Derivate C1, C2, C3 all'inizio ed E1, E2, E3 alla fine (formule in CreaRaccordo).
        Vector3d c1 = scalaEstradosso * inizio.D1;
        Vector3d c2 = scalaEstradosso * scalaEstradosso * inizio.D2 + aEstradosso * inizio.D1;
        Vector3d c3 = scalaEstradosso * scalaEstradosso * scalaEstradosso * inizio.D3 + 3.0 * scalaEstradosso * aEstradosso * inizio.D2 + bEstradosso * inizio.D1;

        Vector3d e1 = scalaIntradosso * fine.D1;
        Vector3d e2 = scalaIntradosso * scalaIntradosso * fine.D2 + aIntradosso * fine.D1;
        Vector3d e3 = scalaIntradosso * scalaIntradosso * scalaIntradosso * fine.D3 + 3.0 * scalaIntradosso * aIntradosso * fine.D2 + bIntradosso * fine.D1;

        return PoligonoBezierG3(inizio.Punto, c1, c2, c3, fine.Punto, e1, e2, e3);
    }

    /// <summary>
    /// Minimi quadrati per le 4 liberta del raccordo: vicinanza ai punti tolti + liscezza.
    /// </summary>
    /// <remarks>
    /// Righe del sistema: per ogni punto tolto q con parametro t, B(t) P(x) = q (tre coordinate);
    /// per la liscezza, peso x differenze terze dei punti di controllo = 0.
    /// Si risolvono le equazioni normali (A^T A) x = A^T r, un sistema 4 x 4.
    /// </remarks>
    private static double[]? RisolviMinimiQuadratiRaccordo(
        Point3d[] poligonoBase, Vector3d[][] direzioni, List<Point3d> tolti, double[] parametri, double pesoLiscezza)
    {
        List<double[]> righe = [];
        List<double> termini = [];

        // Vicinanza ai punti tolti.
        for (int i = 0; i < tolti.Count; i++)
        {
            double[] pesiBernstein = Bernstein(GradoRaccordo, parametri[i]);
            Point3d puntoBase = Combina(pesiBernstein, poligonoBase);
            Vector3d[] colonne = [.. direzioni.Select(direzione => CombinaVettori(pesiBernstein, direzione))];
            Vector3d residuo = tolti[i] - puntoBase;
            for (int coordinata = 0; coordinata < 3; coordinata++)
            {
                righe.Add([colonne[0][coordinata], colonne[1][coordinata], colonne[2][coordinata], colonne[3][coordinata]]);
                termini.Add(residuo[coordinata]);
            }
        }

        // Liscezza: differenze terze del poligono, P[i+3] - 3 P[i+2] + 3 P[i+1] - P[i].
        for (int i = 0; i + 3 < poligonoBase.Length; i++)
        {
            Vector3d differenzaBase = DifferenzaTerza(poligonoBase[i], poligonoBase[i + 1], poligonoBase[i + 2], poligonoBase[i + 3]);
            Vector3d[] colonne = [.. direzioni.Select(direzione => direzione[i + 3] - 3.0 * direzione[i + 2] + 3.0 * direzione[i + 1] - direzione[i])];
            for (int coordinata = 0; coordinata < 3; coordinata++)
            {
                righe.Add([pesoLiscezza * colonne[0][coordinata], pesoLiscezza * colonne[1][coordinata], pesoLiscezza * colonne[2][coordinata], pesoLiscezza * colonne[3][coordinata]]);
                termini.Add(-pesoLiscezza * differenzaBase[coordinata]);
            }
        }

        double[,] normale = new double[4, 4];
        // Equazioni normali: normale = A^T A, noto = A^T r, sommate riga per riga.
        double[] noto = new double[4];
        for (int riga = 0; riga < righe.Count; riga++)
        {
            for (int j = 0; j < 4; j++)
            {
                noto[j] += righe[riga][j] * termini[riga];
                for (int k = 0; k < 4; k++)
                    normale[j, k] += righe[riga][j] * righe[riga][k];
            }
        }

        return RisolviSistemaLineare(normale, noto);
    }

    #endregion

    #region Controllo della forma del raccordo

    /// <summary>
    /// Misura la forma di un raccordo: curvature per i livelli di forma, dopo i controlli che valgono per tutti.
    /// </summary>
    /// <remarks>
    /// Input: raccordo e suoi bulge, verso del profilo, bordo d'entrata, direzione della corda, corda. Output: il raccordo misurato; null se ha un
    /// punto fermo, se sporge davanti al bordo d'entrata o se fa un cappio.
    /// </remarks>
    private static RaccordoMisurato? MisuraRaccordo(
        NurbsCurve raccordo, double bulgeEstradosso, double bulgeIntradosso, double segno,
        Point3d bordoEntrata, Vector3d direzioneCorda, double corda)
    {
        double[] curvature = new double[CampioniRaccordo + 1];
        double sporgenza = double.MaxValue;
        double giro = 0.0;
        Vector3d tangentePrecedente = Vector3d.Unset;
        for (int i = 0; i <= CampioniRaccordo; i++)
        {
            double parametro = raccordo.Domain.ParameterAt((double)i / CampioniRaccordo);
            Vector3d[] derivate = raccordo.DerivativeAt(parametro, 2);
            double velocita = derivate[1].Length;
            if (velocita <= RhinoMath.ZeroTolerance)
                return null;
            curvature[i] = segno * Vector3d.CrossProduct(derivate[1], derivate[2]).X / (velocita * velocita * velocita);
            sporgenza = Math.Min(sporgenza, (new Point3d(derivate[0]) - bordoEntrata) * direzioneCorda);

            // Angolo di cui gira la tangente fra un campione e il successivo, con segno.
            Vector3d tangente = derivate[1] / velocita;
            if (tangentePrecedente.IsValid)
                giro += segno * Math.Atan2(Vector3d.CrossProduct(tangentePrecedente, tangente).X, tangentePrecedente * tangente);
            tangentePrecedente = tangente;
        }

        if (sporgenza < -SporgenzaMassimaBordoEntrata * corda)
            return null;

        // CAPPIO: un ricciolo fa girare la tangente di un giro in piu (360 gradi) rispetto
        // all'angolo fra le tangenti dei due rami. Il naso gira solo di quell'angolo.
        if (Math.Abs(giro - AngoloFraTangenti(raccordo, segno)) > GiroMassimoInPiu)
            return null;

        return new RaccordoMisurato(raccordo, bulgeEstradosso, bulgeIntradosso, curvature.Min(), curvature.Max(),
            Math.Min(curvature[0], curvature[^1]), Math.Max(curvature[0], curvature[^1]));
    }

    /// <summary>Di quanto il giro della tangente puo superare l'angolo fra i rami (radianti): ben sotto un giro.</summary>
    private const double GiroMassimoInPiu = 0.5;

    /// <summary>
    /// Angolo, nel verso del profilo, dalla tangente all'inizio del raccordo a quella alla fine (0..2 pi).
    /// </summary>
    private static double AngoloFraTangenti(NurbsCurve raccordo, double segno)
    {
        Vector3d inizio = raccordo.TangentAtStart;
        Vector3d fine = raccordo.TangentAtEnd;
        double angolo = segno * Math.Atan2(Vector3d.CrossProduct(inizio, fine).X, inizio * fine);
        return angolo < 0.0 ? angolo + 2.0 * Math.PI : angolo;
    }

    #endregion

    #region Polinomi di Bernstein, parametri sulla spezzata e sistema lineare

    /// <summary>Polinomi di Bernstein di grado e parametro dati: i pesi dei punti di controllo.</summary>
    private static double[] Bernstein(int grado, double parametro)
    {
        double[] polinomi = new double[grado + 1];
        for (int i = 0; i <= grado; i++)
            polinomi[i] = Binomiale(grado, i) * Math.Pow(1.0 - parametro, grado - i) * Math.Pow(parametro, i);
        return polinomi;
    }

    /// <summary>Coefficiente binomiale "n su k".</summary>
    private static double Binomiale(int n, int k)
    {
        double risultato = 1.0;
        for (int i = 1; i <= k; i++)
            risultato = risultato * (n - k + i) / i;
        return risultato;
    }

    /// <summary>Somma pesata di punti: il punto della Bezier, se i pesi sono i polinomi di Bernstein.</summary>
    private static Point3d Combina(double[] pesi, Point3d[] punti)
    {
        Point3d somma = Point3d.Origin;
        for (int i = 0; i < pesi.Length; i++)
            somma += pesi[i] * punti[i];
        return somma;
    }

    /// <summary>Somma pesata di vettori.</summary>
    private static Vector3d CombinaVettori(double[] pesi, Vector3d[] vettori)
    {
        Vector3d somma = Vector3d.Zero;
        for (int i = 0; i < pesi.Length; i++)
            somma += pesi[i] * vettori[i];
        return somma;
    }

    /// <summary>Differenza terza di quattro punti consecutivi: P3 - 3 P2 + 3 P1 - P0.</summary>
    private static Vector3d DifferenzaTerza(Point3d p0, Point3d p1, Point3d p2, Point3d p3) =>
        (p3 - p0) + 3.0 * (p1 - p2);

    /// <summary>Parametri in [0, 1] dei punti tolti, proporzionali alla lunghezza lungo la spezzata.</summary>
    private static double[] ParametriSpezzata(Point3d inizio, List<Point3d> tolti, Point3d fine)
    {
        List<Point3d> spezzata = [inizio, .. tolti, fine];
        double[] lunghezze = new double[spezzata.Count];
        for (int i = 1; i < spezzata.Count; i++)
            lunghezze[i] = lunghezze[i - 1] + spezzata[i].DistanceTo(spezzata[i - 1]);

        double totale = lunghezze[^1];
        return [.. Enumerable.Range(1, tolti.Count).Select(i => totale > 0.0 ? lunghezze[i] / totale : 0.5)];
    }

    /// <summary>Parametro del campione del raccordo piu vicino al punto (ricerca su campioni).</summary>
    private static double ParametroPiuVicino(Point3d[] poligono, Point3d punto)
    {
        double migliore = 0.0, distanzaMinima = double.MaxValue;
        for (int i = 0; i <= CampioniRaccordo; i++)
        {
            double parametro = (double)i / CampioniRaccordo;
            double distanza = Combina(BernsteinCampioni[i], poligono).DistanceToSquared(punto);
            if (distanza < distanzaMinima)
            {
                distanzaMinima = distanza;
                migliore = parametro;
            }
        }
        return migliore;
    }

    /// <summary>Sistema lineare quadrato con l'eliminazione di Gauss e pivot parziale; null se singolare.</summary>
    private static double[]? RisolviSistemaLineare(double[,] matrice, double[] noto)
    {
        int dimensione = noto.Length;
        double[,] coefficienti = (double[,])matrice.Clone();
        double[] termini = (double[])noto.Clone();

        double scala = 0.0;
        for (int i = 0; i < dimensione; i++)
            scala = Math.Max(scala, Math.Abs(coefficienti[i, i]));
        if (scala <= 0.0)
            return null;

        // Eliminazione: su ogni colonna si porta il pivot piu grande e si azzerano le righe sotto.
        for (int colonna = 0; colonna < dimensione; colonna++)
        {
            int pivot = colonna;
            for (int riga = colonna + 1; riga < dimensione; riga++)
                if (Math.Abs(coefficienti[riga, colonna]) > Math.Abs(coefficienti[pivot, colonna]))
                    pivot = riga;
            if (Math.Abs(coefficienti[pivot, colonna]) <= 1e-14 * scala)
                return null;

            if (pivot != colonna)
            {
                for (int k = 0; k < dimensione; k++)
                    (coefficienti[colonna, k], coefficienti[pivot, k]) = (coefficienti[pivot, k], coefficienti[colonna, k]);
                (termini[colonna], termini[pivot]) = (termini[pivot], termini[colonna]);
            }

            for (int riga = colonna + 1; riga < dimensione; riga++)
            {
                double fattore = coefficienti[riga, colonna] / coefficienti[colonna, colonna];
                for (int k = colonna; k < dimensione; k++)
                    coefficienti[riga, k] -= fattore * coefficienti[colonna, k];
                termini[riga] -= fattore * termini[colonna];
            }
        }

        // Sostituzione all'indietro, dall'ultima incognita alla prima.
        double[] soluzione = new double[dimensione];
        for (int riga = dimensione - 1; riga >= 0; riga--)
        {
            double somma = termini[riga];
            for (int k = riga + 1; k < dimensione; k++)
                somma -= coefficienti[riga, k] * soluzione[k];
            soluzione[riga] = somma / coefficienti[riga, riga];
        }
        return soluzione;
    }

    #endregion

    #region Parametri e tipi del naso tondo al bordo d'entrata

    /// <summary>Grado delle Bezier del naso: 8 punti di controllo, 4 per estremo.</summary>
    private const int GradoRaccordo = 7;

    /// <summary>
    /// Taglio minimo provato in automatico. Con k = 1 non si toglie nessun punto oltre al
    /// LE: non resta nulla che dica dove passa il naso, e la ricerca premierebbe nasi a punta.
    /// </summary>
    private const int TaglioBordoEntrataMinimoAutomatico = 2;

    /// <summary>
    /// Curvatura massima ammessa nel naso, come multiplo di quella del cerchio del bordo d'entrata.
    /// Un naso tondo ha il picco di curvatura AL bordo d'entrata; un picco piu alto vuol dire
    /// uno spigolo nascosto (con bulge piccoli il prototipo dava picchi 7 volte la curvatura del LE).
    /// </summary>
    private const double PiccoCurvaturaMassimoRelativo = 1.5;

    /// <summary>Campioni lungo ogni mezzo naso per controllare segno e picco della curvatura.</summary>
    private const int CampioniMezzoNaso = 200;

    /// <summary>Valori provati per i due bulge di ogni mezzo naso (lato ramo e lato LE).</summary>
    private static readonly double[] BulgeCandidati = [0.3, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0];

    /// <summary>
    /// Il cerchio osculatore stimato al bordo d'entrata.
    /// </summary>
    /// <param name="BordoEntrata">Punto del bordo d'entrata del file (il naso ci passa esattamente).</param>
    /// <param name="Raggio">Raggio del cerchio: la curvatura del naso al LE vale 1/Raggio.</param>
    /// <param name="Tangente">Tangente unitaria al LE, nel verso estradosso -> intradosso.</param>
    /// <param name="Normale">Normale unitaria al LE, dal LE verso il centro del cerchio.</param>
    private readonly record struct CerchioBordoEntrata(Point3d BordoEntrata, double Raggio, Vector3d Tangente, Vector3d Normale)
    {
        /// <summary>Curvatura del naso al bordo d'entrata.</summary>
        public double Curvatura => 1.0 / Raggio;
    }

    /// <summary>
    /// Un mezzo naso: Bezier di grado 7 dalla fine di un ramo al bordo d'entrata.
    /// </summary>
    /// <param name="Curva">La Bezier, percorsa dal ramo verso il LE.</param>
    /// <param name="BulgeRamo">Bulge lato ramo: lunghezza della prima maniglia, in multipli della distanza ramo-LE.</param>
    /// <param name="BulgeNaso">Bulge lato LE: velocita di arrivo al LE, in multipli della stessa distanza.</param>
    /// <param name="Scarto">Distanza massima dai punti tolti, in unita modello.</param>
    /// <param name="PiccoRelativo">Curvatura massima del mezzo naso divisa per quella del LE.</param>
    private readonly record struct MezzoNaso(NurbsCurve Curva, double BulgeRamo, double BulgeNaso, double Scarto, double PiccoRelativo);

    #endregion

    #region Stima del cerchio del bordo d'entrata

    /// <summary>
    /// Stima il cerchio del bordo d'entrata dai punti del file.
    /// </summary>
    /// <remarks>
    /// Input: rami del profilo. Output: cerchio, oppure null se i punti sono degeneri.
    /// Punti usati: il LE e i due punti piu vicini su ogni ramo (5 in tutto).
    /// Metodo di Kasa (minimi quadrati algebrici): un cerchio di centro (a, b) e raggio r
    /// soddisfa y^2 + z^2 = 2 a y + 2 b z + c, con c = r^2 - a^2 - b^2. E LINEARE nelle
    /// incognite a, b, c: bastano le equazioni normali 3x3, niente iterazioni.
    /// Il profilo sta nel piano YZ di Rhino, quindi si lavora con le coordinate Y e Z.
    /// </remarks>
    private static CerchioBordoEntrata? StimaCerchioBordoEntrata(RamiProfilo rami)
    {
        if (rami.Estradosso.Count < 3 || rami.Intradosso.Count < 3)
            return null;

        Point3d bordoEntrata = rami.Intradosso[0];
        Point3d[] punti = [rami.Estradosso[^3], rami.Estradosso[^2], bordoEntrata, rami.Intradosso[1], rami.Intradosso[2]];

        // Equazioni normali: (A^T A) [a b c]^T = A^T t, con riga di A = [2y, 2z, 1] e t = y^2 + z^2.
        double[,] matrice = new double[3, 3];
        double[] termini = new double[3];
        foreach (Point3d punto in punti)
        {
            double[] riga = [2.0 * punto.Y, 2.0 * punto.Z, 1.0];
            double noto = punto.Y * punto.Y + punto.Z * punto.Z;
            for (int i = 0; i < 3; i++)
            {
                termini[i] += riga[i] * noto;
                for (int j = 0; j < 3; j++)
                    matrice[i, j] += riga[i] * riga[j];
            }
        }

        if (!RisolviSistema3x3(matrice, termini, out double a, out double b, out double c))
            return null;

        double raggioQuadro = c + a * a + b * b;
        if (!(raggioQuadro > 0.0))
            return null;

        Point3d centro = new(bordoEntrata.X, a, b);
        Vector3d normale = centro - bordoEntrata;
        if (!normale.Unitize())
            return null;

        // Tangente perpendicolare alla normale nel piano YZ (asse X = normale del piano),
        // orientata dall'estradosso verso l'intradosso.
        Vector3d tangente = Vector3d.CrossProduct(Vector3d.XAxis, normale);
        if (tangente * (rami.Intradosso[1] - rami.Estradosso[^2]) < 0.0)
            tangente = -tangente;

        return new CerchioBordoEntrata(bordoEntrata, Math.Sqrt(raggioQuadro), tangente, normale);
    }

    /// <summary>Risolve un sistema 3x3 con la regola di Cramer. Falso se la matrice e singolare.</summary>
    private static bool RisolviSistema3x3(double[,] matrice, double[] termini, out double x, out double y, out double z)
    {
        static double Determinante(double a, double b, double c, double d, double e, double f, double g, double h, double i) =>
            a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);

        double determinante = Determinante(matrice[0, 0], matrice[0, 1], matrice[0, 2], matrice[1, 0], matrice[1, 1], matrice[1, 2], matrice[2, 0], matrice[2, 1], matrice[2, 2]);
        x = y = z = 0.0;
        if (Math.Abs(determinante) <= RhinoMath.ZeroTolerance)
            return false;

        // Cramer: ogni incognita e il determinante con la sua colonna sostituita dai termini noti, diviso quello della matrice.
        x = Determinante(termini[0], matrice[0, 1], matrice[0, 2], termini[1], matrice[1, 1], matrice[1, 2], termini[2], matrice[2, 1], matrice[2, 2]) / determinante;
        y = Determinante(matrice[0, 0], termini[0], matrice[0, 2], matrice[1, 0], termini[1], matrice[1, 2], matrice[2, 0], termini[2], matrice[2, 2]) / determinante;
        z = Determinante(matrice[0, 0], matrice[0, 1], termini[0], matrice[1, 0], matrice[1, 1], termini[1], matrice[2, 0], matrice[2, 1], termini[2]) / determinante;
        return true;
    }

    #endregion

    #region Scelta del mezzo naso

    /// <summary>
    /// Come <see cref="ScegliMezzoNaso"/>, ma se il bulge manuale non da un naso valido ripiega sull'automatico.
    /// </summary>
    /// <remarks>Mette <paramref name="manualeScartato"/> a vero quando ripiega, per l'avviso all'utente.</remarks>
    private static MezzoNaso? ScegliMezzoNasoConRipiego(
        Point3d inizio, Vector3d derivataPrima, Vector3d derivataSeconda, Vector3d derivataTerza,
        CerchioBordoEntrata cerchio, Vector3d tangenteArrivo, List<Point3d> puntiTolti,
        double bulgeRichiesto, ref bool manualeScartato)
    {
        MezzoNaso? mezzo = ScegliMezzoNaso(inizio, derivataPrima, derivataSeconda, derivataTerza, cerchio, tangenteArrivo, puntiTolti, bulgeRichiesto);
        if (mezzo is not null || bulgeRichiesto <= 0.0)
            return mezzo;

        manualeScartato = true;
        return ScegliMezzoNaso(inizio, derivataPrima, derivataSeconda, derivataTerza, cerchio, tangenteArrivo, puntiTolti, 0.0);
    }

    /// <summary>
    /// Sceglie i due bulge di un mezzo naso: il piu vicino ai punti tolti fra quelli validi.
    /// </summary>
    /// <remarks>
    /// Input: fine del ramo con le derivate 1a, 2a, 3a nel verso ramo -> LE, cerchio del LE,
    /// tangente di arrivo al LE, punti tolti, bulge lato ramo richiesto (0 = automatico).
    /// Output: mezzo naso, oppure null se nessuna coppia di bulge e valida.
    /// Valido vuol dire: la curvatura non cambia mai segno (niente flessi, il naso non
    /// "rientra") e non supera <see cref="PiccoCurvaturaMassimoRelativo"/> volte quella del LE.
    /// Fra i validi vince lo scarto minore dai punti tolti; a parita, il picco piu basso.
    /// </remarks>
    private static MezzoNaso? ScegliMezzoNaso(
        Point3d inizio, Vector3d derivataPrima, Vector3d derivataSeconda, Vector3d derivataTerza,
        CerchioBordoEntrata cerchio, Vector3d tangenteArrivo, List<Point3d> puntiTolti, double bulgeRamoRichiesto)
    {
        double distanza = inizio.DistanceTo(cerchio.BordoEntrata);
        double velocitaRamo = derivataPrima.Length;
        if (distanza <= RhinoMath.ZeroTolerance || velocitaRamo <= RhinoMath.ZeroTolerance)
            return null;

        // Segno atteso della curvatura: quello del cerchio al LE, percorso con questa tangente.
        int segnoAtteso = Math.Sign(Vector3d.CrossProduct(tangenteArrivo, cerchio.Normale).X);
        double[] candidatiRamo = bulgeRamoRichiesto > 0.0 ? [bulgeRamoRichiesto] : BulgeCandidati;

        MezzoNaso? migliore = null;
        foreach (double bulgeRamo in candidatiRamo)
        {
            foreach (double bulgeNaso in BulgeCandidati)
            {
                // lambda e mu sono le scale delle riparametrizzazioni ai due estremi: la
                // velocita all'inizio vale bulgeRamo * distanza, quella all'arrivo bulgeNaso * distanza.
                double lambda = bulgeRamo * distanza / velocitaRamo;
                double mu = bulgeNaso * distanza;
                double kappa = cerchio.Curvatura;

                // Derivate all'arrivo di una curva che passa per il LE con velocita mu,
                // curvatura kappa e curvatura stazionaria (dk/ds = 0, il picco del naso):
                //   C'   = mu T
                //   C''  = mu^2 kappa N
                //   C''' = -mu^3 kappa^2 T
                NurbsCurve? curva = CreaBezierG3(
                    inizio, lambda * derivataPrima, lambda * lambda * derivataSeconda, lambda * lambda * lambda * derivataTerza,
                    cerchio.BordoEntrata,
                    mu * tangenteArrivo,
                    mu * mu * kappa * cerchio.Normale,
                    -mu * mu * mu * kappa * kappa * tangenteArrivo);
                if (curva is null)
                    continue;

                double? picco = PiccoCurvaturaSenzaFlessi(curva, segnoAtteso);
                if (picco is null || picco.Value > PiccoCurvaturaMassimoRelativo * kappa)
                    continue;

                double scarto = puntiTolti.Count == 0 ? 0.0 : ScartoDaiPunti(curva, puntiTolti);
                MezzoNaso candidato = new(curva, bulgeRamo, bulgeNaso, scarto, picco.Value / kappa);
                if (migliore is null || Migliore(candidato, migliore.Value))
                    migliore = candidato;
            }
        }

        return migliore;

        // Scarto piu piccolo; a parita (entro un millesimo di tolleranza numerica) il picco piu basso.
        static bool Migliore(MezzoNaso nuovo, MezzoNaso attuale) =>
            nuovo.Scarto < attuale.Scarto - RhinoMath.SqrtEpsilon
            || (Math.Abs(nuovo.Scarto - attuale.Scarto) <= RhinoMath.SqrtEpsilon && nuovo.PiccoRelativo < attuale.PiccoRelativo);
    }

    #endregion

    #region Picco di curvatura e costruzione della Bezier G3

    /// <summary>
    /// Curvatura massima della curva, oppure null se la curvatura cambia segno.
    /// </summary>
    /// <remarks>
    /// La curvatura con segno nel piano YZ: (tangente x vettore curvatura) e lungo X, il suo
    /// segno dice da che parte gira la curva. Valori quasi nulli (sotto un milionesimo del
    /// massimo) non contano: all'estremo del ramo la curvatura puo essere quasi zero.
    /// </remarks>
    private static double? PiccoCurvaturaSenzaFlessi(Curve curva, int segnoAtteso)
    {
        double[] curvature = new double[CampioniMezzoNaso + 1];
        for (int i = 0; i <= CampioniMezzoNaso; i++)
        {
            double parametro = curva.Domain.ParameterAt((double)i / CampioniMezzoNaso);
            Vector3d vettoreCurvatura = curva.CurvatureAt(parametro);
            double segno = Math.Sign(Vector3d.CrossProduct(curva.TangentAt(parametro), vettoreCurvatura).X);
            curvature[i] = segno * vettoreCurvatura.Length;
        }

        double picco = curvature.Max(curvatura => Math.Abs(curvatura));
        double sogliaZero = 1e-6 * picco;
        bool senzaFlessi = curvature.All(curvatura => Math.Abs(curvatura) <= sogliaZero || Math.Sign(curvatura) == segnoAtteso);
        return senzaFlessi ? picco : null;
    }

    /// <summary>
    /// Bezier di grado 7 con posizione e derivate 1a, 2a, 3a imposte ai due estremi.
    /// </summary>
    /// <remarks>
    /// Input: punto iniziale P0 con derivate C1, C2, C3; punto finale P7 con derivate E1, E2, E3
    /// (tutte nel verso di percorrenza). Output: la Bezier, oppure null se non valida.
    ///
    /// Idea: in una Bezier i primi 4 punti di controllo (P0..P3) decidono posizione e
    /// derivate fino alla terza all'inizio, gli ultimi 4 (P4..P7) le stesse cose alla fine.
    /// Formule (Bezier di grado n = 7, Farin cap. 5), all'inizio:
    ///   C1 = 7 (P1 - P0)                      -> P1 = P0 + C1/7
    ///   C2 = 42 (P2 - 2 P1 + P0)              -> P2 = 2 P1 - P0 + C2/42
    ///   C3 = 210 (P3 - 3 P2 + 3 P1 - P0)      -> P3 = 3 P2 - 3 P1 + P0 + C3/210
    /// alla fine le stesse, lette all'indietro:
    ///   E1 = 7 (P7 - P6)                      -> P6 = P7 - E1/7
    ///   E2 = 42 (P7 - 2 P6 + P5)              -> P5 = E2/42 - P7 + 2 P6
    ///   E3 = 210 (P7 - 3 P6 + 3 P5 - P4)      -> P4 = P7 - 3 P6 + 3 P5 - E3/210
    /// Derivate uguali (a meno di una riparametrizzazione) vogliono dire continuita G3:
    /// punto, tangente, curvatura e derivata della curvatura.
    /// </remarks>
    private static NurbsCurve? CreaBezierG3(
        Point3d inizio, Vector3d c1, Vector3d c2, Vector3d c3,
        Point3d fine, Vector3d e1, Vector3d e2, Vector3d e3)
    {
        NurbsCurve? bezier = NurbsCurve.Create(false, GradoRaccordo, PoligonoBezierG3(inizio, c1, c2, c3, fine, e1, e2, e3));
        return bezier is not null && bezier.IsValid ? bezier : null;
    }

    /// <summary>I punti di controllo P0..P7 della Bezier G3 (vedi <see cref="CreaBezierG3"/>).</summary>
    private static Point3d[] PoligonoBezierG3(
        Point3d inizio, Vector3d c1, Vector3d c2, Vector3d c3,
        Point3d fine, Vector3d e1, Vector3d e2, Vector3d e3)
    {
        const int n = GradoRaccordo;
        // Fattori delle derivate 1a, 2a e 3a di una Bezier di grado n.
        const double k1 = n, k2 = n * (n - 1), k3 = n * (n - 1) * (n - 2);

        Point3d p0 = inizio;
        Point3d p1 = p0 + c1 / k1;
        Point3d p2 = p1 + (p1 - p0) + c2 / k2;
        Point3d p3 = p0 + 3.0 * (p2 - p1) + c3 / k3;

        Point3d p7 = fine;
        Point3d p6 = p7 - e1 / k1;
        Point3d p5 = p6 + (p6 - p7) + e2 / k2;
        Point3d p4 = p7 + 3.0 * (p5 - p6) - e3 / k3;

        return [p0, p1, p2, p3, p4, p5, p6, p7];
    }

    #endregion

    #region Chiusura del bordo d'uscita

    /// <summary>
    /// Chiude il profilo al bordo d'uscita secondo la modalita scelta.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto TE->LE->TE, modalita, bulge del blend sui due lati, corda, diario.
    /// Output: curva finale. Con un bordo d'uscita gia chiuso (due estremi coincidenti,
    /// bordo d'uscita aguzzo) non c'e niente da raccordare e la curva resta com'e.
    /// Il blend va dalla fine della curva (intradosso) al suo inizio (estradosso).
    /// </remarks>
    private static Curve ChiudiBordoUscita(
        Curve profiloAperto,
        ModalitaChiusuraProfilo modalita,
        double bulgeEstradosso,
        double bulgeIntradosso,
        double corda,
        List<string> diario)
    {
        if (modalita == ModalitaChiusuraProfilo.None)
        {
            RegistraLog(diario, "Bordo d'uscita: lasciato aperto");
            return profiloAperto;
        }

        double spessoreBordoUscita = profiloAperto.PointAtStart.DistanceTo(profiloAperto.PointAtEnd);
        double tolleranza = TolleranzaUnione(1e-6 * corda);

        if (spessoreBordoUscita <= tolleranza)
        {
            RegistraLog(diario, "Bordo d'uscita: gia chiuso (aguzzo), nessun tratto aggiunto");
            return profiloAperto;
        }

        Curve? chiusura = modalita switch
        {
            ModalitaChiusuraProfilo.Line => new LineCurve(profiloAperto.PointAtEnd, profiloAperto.PointAtStart),
            ModalitaChiusuraProfilo.Tangency => Curve.CreateBlendCurve(profiloAperto, profiloAperto, BlendContinuity.Tangency, bulgeIntradosso, bulgeEstradosso),
            _ => Curve.CreateBlendCurve(profiloAperto, profiloAperto, BlendContinuity.Curvature, bulgeIntradosso, bulgeEstradosso),
        };

        if (chiusura is null)
        {
            RegistraLog(diario, "Bordo d'uscita: chiusura non riuscita, profilo lasciato aperto");
            return profiloAperto;
        }

        /* I due tratti si uniscono in ordine fisso, profilo e poi chiusura, con dominio della chiusura lungo 1:
           Curve.JoinCurves poteva partire dalla chiusura e darle un dominio dipendente dallo spessore, e due
           profili diversi non avrebbero avuto gli stessi parametri (servono uguali alla superficie dell'ala). */
        chiusura.Domain = new Interval(profiloAperto.Domain.T1, profiloAperto.Domain.T1 + 1.0);
        PolyCurve unita = new();
        if (chiusura.PointAtStart.DistanceTo(profiloAperto.PointAtEnd) > tolleranza
            || chiusura.PointAtEnd.DistanceTo(profiloAperto.PointAtStart) > tolleranza
            || !unita.Append(profiloAperto) || !unita.Append(chiusura)
            || unita.ToNurbsCurve() is not { IsValid: true } chiuso)
        {
            RegistraLog(diario, "Bordo d'uscita: unione non riuscita, profilo lasciato aperto");
            return profiloAperto;
        }

        RegistraLog(diario, $"Bordo d'uscita: chiuso ({modalita}), spessore {FormattaNumero(spessoreBordoUscita)}");
        return chiuso;
    }

    #endregion

    #region Bordo d'entrata, scostamenti e ondulazioni della curva ricostruita

    /// <summary>
    /// Punto della curva piu lontano da un punto dato: il bordo d'entrata, se il punto e il TE.
    /// </summary>
    /// <remarks>
    /// Definizione classica del bordo d'entrata: il punto del contorno piu lontano dal bordo
    /// d'uscita; la corda e il segmento che li unisce. Passi: campioni lungo tutta la curva per
    /// trovare la zona, poi sezione aurea fra i due campioni vicini per la precisione.
    /// </remarks>
    private static Point3d PuntoPiuLontano(Curve curva, Point3d riferimento)
    {
        const int campioni = 2000;
        int migliore = 0;
        double distanzaMassima = double.MinValue;
        for (int i = 0; i <= campioni; i++)
        {
            double distanza = curva.PointAt(curva.Domain.ParameterAt((double)i / campioni)).DistanceToSquared(riferimento);
            if (distanza > distanzaMassima)
            {
                distanzaMassima = distanza;
                migliore = i;
            }
        }

        // Sezione aurea: restringe l'intervallo tenendo la parte con il punto piu lontano.
        double inizioIntervallo = curva.Domain.ParameterAt(Math.Max(0, migliore - 1) / (double)campioni);
        double fineIntervallo = curva.Domain.ParameterAt(Math.Min(campioni, migliore + 1) / (double)campioni);
        double rapporto = (Math.Sqrt(5.0) - 1.0) / 2.0;
        for (int iterazione = 0; iterazione < 60; iterazione++)
        {
            double internoSinistro = fineIntervallo - rapporto * (fineIntervallo - inizioIntervallo);
            double internoDestro = inizioIntervallo + rapporto * (fineIntervallo - inizioIntervallo);
            if (curva.PointAt(internoSinistro).DistanceToSquared(riferimento) > curva.PointAt(internoDestro).DistanceToSquared(riferimento))
                fineIntervallo = internoDestro;
            else
                inizioIntervallo = internoSinistro;
        }
        return curva.PointAt(0.5 * (inizioIntervallo + fineIntervallo));
    }

    /// <summary>
    /// Scostamento massimo dei punti del file dalla curva, in percento di corda.
    /// </summary>
    /// <remarks>
    /// Input: curva, punti del file con la loro x/c, corda.
    /// Output: scostamento su tutti i punti e solo sui punti con x/c sotto
    /// <see cref="AscissaZonaBordoEntrata"/>. Per ogni punto si prende la distanza dal punto
    /// piu vicino della curva.
    /// </remarks>
    private static (double Massimo, double BordoEntrata) MisuraScostamenti(Curve curva, List<PuntoDiControllo> puntiMisura, double corda)
    {
        double massimo = 0.0;
        double bordoEntrata = 0.0;

        foreach (PuntoDiControllo punto in puntiMisura)
        {
            if (!curva.ClosestPoint(punto.Punto, out double parametro))
                continue;

            double distanza = punto.Punto.DistanceTo(curva.PointAt(parametro));
            massimo = Math.Max(massimo, distanza);
            if (punto.AscissaNormalizzata < AscissaZonaBordoEntrata)
                bordoEntrata = Math.Max(bordoEntrata, distanza);
        }

        return (100.0 * massimo / corda, 100.0 * bordoEntrata / corda);
    }

    /// <summary>
    /// Conta le ondulazioni: quante volte la derivata della curvatura cambia segno.
    /// </summary>
    /// <remarks>
    /// Input: curva (si usa il profilo aperto, senza la chiusura del bordo d'uscita).
    /// Output: numero di cambi di segno di dk/ds. Un profilo liscio ne ha pochi: la curvatura
    /// sale verso il bordo d'entrata, ha il picco e riscende. Ogni coppia di cambi in piu e
    /// una gobba nel grafico di curvatura. La curvatura e con segno (positiva se la curva
    /// gira in senso antiorario nella vista del profilo) e campionata a lunghezza d'arco costante. Le variazioni
    /// sotto un millesimo della piu grande non contano, per non contare il rumore numerico.
    /// </remarks>
    private static int ContaOndulazioni(Curve curva)
    {
        double[]? parametri = curva.DivideByCount(CampioniOndulazioni, true);
        if (parametri is null || parametri.Length < 3)
            return 0;

        double[] curvatura = [.. parametri.Select(parametro =>
        {
            Vector3d vettoreCurvatura = curva.CurvatureAt(parametro);
            // Il profilo sta nel piano YZ: il prodotto vettoriale tangente x curvatura e
            // lungo X. La curvatura e positiva quando la curva gira in senso antiorario
            // guardando il profilo con il LE a sinistra e il dorso in alto (la mappa
            // x -> Y, y -> Z porta la normale del disegno, x per y, su +X).
            double segno = Math.Sign(Vector3d.CrossProduct(curva.TangentAt(parametro), vettoreCurvatura).X);
            return segno * vettoreCurvatura.Length;
        })];

        double[] variazioni = [.. curvatura.Zip(curvatura.Skip(1), (prima, dopo) => dopo - prima)];
        double soglia = 1e-3 * variazioni.Max(variazione => Math.Abs(variazione));

        int cambi = 0;
        int segnoPrecedente = 0;
        foreach (double variazione in variazioni)
        {
            if (Math.Abs(variazione) <= soglia)
                continue;

            int segno = Math.Sign(variazione);
            if (segnoPrecedente != 0 && segno != segnoPrecedente)
                cambi++;
            segnoPrecedente = segno;
        }

        return cambi;
    }

    #endregion

    #region Punti per l'esportazione .dat

    /// <summary>
    /// Punti sulla curva ricostruita, in ordine Selig (TE -> estradosso -> LE -> intradosso -> TE),
    /// pronti per scrivere un nuovo file .dat.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto, bordo d'entrata, numero totale di punti.
    /// Output: punti in coordinate di sezione (corda e incidenza applicate). La curva si
    /// divide al bordo d'entrata e ogni meta si campiona con <see cref="CampionaRamo"/>; il
    /// punto del bordo d'entrata compare una sola volta.
    /// </remarks>
    private static List<Point3d> CampionaPerDat(Curve profiloAperto, Point3d bordoEntrata, int numeroPunti)
    {
        profiloAperto.ClosestPoint(bordoEntrata, out double parametroBordoEntrata);
        Curve[]? meta = profiloAperto.Split(parametroBordoEntrata);

        if (meta is null || meta.Length != 2)
        {
            // Ripiego: campionamento uniforme di tutta la curva.
            double[]? parametri = profiloAperto.DivideByCount(numeroPunti - 1, true);
            return parametri is null ? [] : [.. parametri.Select(profiloAperto.PointAt)];
        }

        int puntiEstradosso = (numeroPunti + 1) / 2;
        int puntiIntradosso = numeroPunti - puntiEstradosso + 1;

        List<Point3d> punti = CampionaRamo(meta[0], puntiEstradosso);
        punti.AddRange(CampionaRamo(meta[1], puntiIntradosso).Skip(1));
        return punti;
    }

    /// <summary>
    /// Campiona un ramo dal suo inizio alla sua fine.
    /// </summary>
    /// <remarks>
    /// Input: ramo (una meta del profilo) e numero di punti, estremi inclusi.
    /// Output: punti sul ramo, ordinati.
    /// </remarks>
    private static List<Point3d> CampionaRamo(Curve ramo, int numeroPunti)
    {
        double lunghezza = ramo.GetLength();
        List<Point3d> punti = new(numeroPunti);

        for (int i = 0; i < numeroPunti; i++)
        {
            // ESERCIZIO (Luca): oggi i punti sono equidistanti lungo l'arco.
            // Trasformalo in campionamento a coseno, che infittisce i punti ai due estremi
            // del ramo (bordo d'entrata e bordo d'uscita), dove la curvatura cambia di piu:
            //     s = L * (1 - cos(pi * i / (n - 1))) / 2
            // Suggerimenti: Math.Cos, Math.PI; attenzione alla divisione fra interi.
            double frazione = (double)i / (numeroPunti - 1);
            double ascissaCurvilinea = lunghezza * frazione;

            if (ramo.LengthParameter(ascissaCurvilinea, out double parametro))
                punti.Add(ramo.PointAt(parametro));
        }

        return punti;
    }

    #endregion
}
