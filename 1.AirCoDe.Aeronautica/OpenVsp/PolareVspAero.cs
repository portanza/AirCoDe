using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Grandezze di riferimento di un calcolo VSPAERO: superficie, apertura, corda e polo dei momenti.
/// </summary>
/// <remarks>
/// Input: Sref [m^2], bref [m], cref [m], polo dei momenti (Xcg, Ycg, Zcg) in metri, terna OpenVSP.
/// Output: valore immutabile. AirCoDe le passa a VSPAERO in modo esplicito (RefFlag = 0, ingressi
/// Sref, bref, cref di VSPAEROSweep, nomi verificati con PrintAnalysisInputs su OpenVSP 3.57.1):
/// con RefFlag = 1 VSPAERO le ricava da solo dall'ala e sul modello dell'utente la cref non era S/b.
/// Convenzione degli appunti di meccanica del volo: Sref = S dell'ala, cref = S/b, polo = baricentro.
/// </remarks>
public sealed record RiferimentiVspAero(double Sref, double Bref, double Cref, Punto3D Polo)
{
    /// <summary>
    /// Riferimenti presi dall'ala di riferimento: Sref = S, bref = b, cref = S/b.
    /// </summary>
    /// <remarks>
    /// Input: ala di riferimento valida (l'ala principale), polo dei momenti (di solito il baricentro).
    /// Output: riferimenti. S e b sono quelli in pianta di <see cref="CaratteristicheAla"/>
    /// (ala intera se simmetrica). cref = S/b e la corda media geometrica, non la MAC.
    /// </remarks>
    public static RiferimentiVspAero Da(DefinizioneAla alaRiferimento, Punto3D polo)
    {
        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(alaRiferimento);
        return new RiferimentiVspAero(
            caratteristiche.Superficie,
            caratteristiche.Apertura,
            caratteristiche.Superficie / caratteristiche.Apertura,
            polo);
    }

    /// <summary>Riassunto leggibile.</summary>
    public override string ToString()
        => $"Sref {Sref:G5} m2, bref {Bref:G5} m, cref {Cref:G5} m, moment ref. ({Polo.X:0.###}, {Polo.Y:0.###}, {Polo.Z:0.###}) m";
}

/// <summary>
/// Una riga della polare VSPAERO: un'incidenza a una deflessione del gruppo di comando.
/// </summary>
/// <remarks>
/// Input: campi del risultato "VSPAERO_Polar" dell'API di OpenVSP 3.57.1 (nomi verificati con
/// GetAllDataNames, 21 dic 2026: Alpha, CLtot, CDo, CDi, CDtot, CMytot e L_D per l'efficienza;
/// riverificati il 21 dic 2026 su un modello ala, orizzontale e deriva: nell'API ci sono Alpha e
/// L_D, non AoA e L/D). Nel file .polar le stesse grandezze stanno nelle colonne AoA, CLtot, CDo,
/// CDi, CDtot, CMytot e L/D (intestazione letta sul file): e l'API che rinomina AoA in Alpha e
/// L/D in L_D. Questa polare viene dall'API (righe stampate dallo script); il file .polar lo legge
/// <see cref="LettorePolareVspAero"/>, con i nomi del file.
/// Output: valore immutabile. Coefficienti riferiti a Sref e cref di <see cref="RiferimentiVspAero"/>,
/// CMy attorno al polo, positivo cabrante (a muso in su). CDo e la stima di VSPAERO della resistenza
/// d'attrito delle superfici portanti: la resistenza che VSPAERO non vede (fusoliera) va aggiunta a parte.
/// </remarks>
public sealed record RigaPolareVspAero(
    /* Deflessione del gruppo di comando (DeflectionAngle), positiva con il bordo d'uscita in basso. */
    double DeflessioneGradi,
    /* Alpha: incidenza della corrente. */
    double IncidenzaGradi,
    /* CLtot. */
    double CL,
    /* CDo: resistenza di attrito stimata. */
    double CDo,
    /* CDi: resistenza indotta. */
    double CDi,
    /* CDtot = CDo + CDi. */
    double CD,
    /* CMytot: momento di beccheggio attorno al polo. */
    double CMy);

/// <summary>
/// Derivate di stabilita VSPAERO in un punto della polare (una deflessione, un'incidenza).
/// </summary>
/// <remarks>
/// Input: deflessione, incidenza (campo FC_AoA_ del risultato "VSPAERO_Stab"), derivate.
/// Output: valore immutabile; punto neutro e margine statico come li scrive VSPAERO nel .stab, con passi di 0.01 gradi piu piccoli
/// del suo rumore: i valori buoni sono quelli di <see cref="PolareVspAero.PuntiNeutri"/>.
/// </remarks>
public sealed record PuntoDerivateVspAero(double DeflessioneGradi, double IncidenzaGradi, DerivateStabilitaVspAero Derivate)
{
    /// <summary>X_np: ascissa del punto neutro [m], terna OpenVSP (X verso coda); null se manca.</summary>
    public double? PuntoNeutroX => Derivate.Valori.TryGetValue(DerivateStabilitaVspAero.NomePuntoNeutro, out double ascissa) ? ascissa : null;

    /// <summary>SM: margine statico (X_np - Xcg) / cref, in frazione di cref; null se manca.</summary>
    public double? MargineStatico => Derivate.Valori.TryGetValue(DerivateStabilitaVspAero.NomeMargineStatico, out double margine) ? margine : null;
}

/// <summary>Le strisce di tutte le superfici in un punto della polare: una deflessione, un'incidenza.</summary>
public sealed record CaricoPolareVspAero(double DeflessioneGradi, double IncidenzaGradi, RisultatoCaricoApertura Carico);

/// <summary>
/// Polare del velivolo calcolata da VSPAERO: righe (deflessione, alfa, CL, CDo, CDi, CD, CMy) e riferimenti.
/// </summary>
/// <remarks>
/// Input: prodotta da <see cref="Leggi"/> sull'uscita dello script di
/// <see cref="ScrittoreScriptVspAero.ScriviPolare"/>.
/// Output: valore immutabile; righe ordinate per deflessione e poi per incidenza. Derivate vuote
/// se il calcolo -stab non e stato chiesto. Parassita: resistenza parassita per componente
/// dell'analisi ParasiteDrag eseguita nello stesso script (<see cref="ResistenzaParassitaVsp"/>),
/// null se lo script non l'ha stampata. Carichi: le strisce di ogni punto, null se lo script non le ha stampate.
/// Righe lette (prefisso <see cref="ScrittoreScriptVspAero.Prefisso"/>):
///   "AIRCODE;REF;Sref;bref;cref;Xcg;Ycg;Zcg"
///   "AIRCODE;POLAR;de;alfa;CL;CDo;CDi;CD;CMy"
///   "AIRCODE;DERIV;de;alfa;nome;valore" (nome come "CL_Alpha", "CMm_q", "X_np", "SM")
///   "AIRCODE;PLOAD;de;alfa;..." una striscia (<see cref="LettoreUscitaVspAero.LeggiStriscia"/>)
/// Le righe "ERRORE AirCoDe" (<see cref="ScrittoreScriptVsp.PrefissoErrore"/>) dicono che lo
/// script non ha fatto quello che gli e stato chiesto (gruppo di comando non trovato, copie
/// simmetriche di una superficie mobile non trovate): <see cref="Leggi"/> allora non restituisce
/// nessuna polare, perche le deflessioni scritte nelle righe POLAR non sarebbero state applicate.
/// </remarks>
public sealed record PolareVspAero(
    RiferimentiVspAero Riferimenti,
    IReadOnlyList<RigaPolareVspAero> Righe,
    IReadOnlyList<PuntoDerivateVspAero> Derivate,
    ResistenzaParassitaVsp? Parassita = null,
    IReadOnlyList<CaricoPolareVspAero>? Carichi = null)
{
    /// <summary>Le superfici del calcolo, nell'ordine dello script; vuoto se chi ha letto la polare non le ha aggiunte.</summary>
    public IReadOnlyList<DefinizioneAla> Superfici { get; init; } = [];

    #region Curve della polare per deflessione

    /// <summary>Deflessioni calcolate, in ordine crescente.</summary>
    public IReadOnlyList<double> Deflessioni => [.. Righe.Select(riga => riga.DeflessioneGradi).Distinct().Order()];

    /// <summary>
    /// Righe di una deflessione, per incidenza crescente.
    /// </summary>
    /// <remarks>Input: deflessione in gradi (confronto a meno di 1e-9). Output: righe, vuote se la deflessione non c'e.</remarks>
    public IReadOnlyList<RigaPolareVspAero> Curva(double deflessioneGradi)
        => [.. Righe.Where(riga => Math.Abs(riga.DeflessioneGradi - deflessioneGradi) < 1e-9).OrderBy(riga => riga.IncidenzaGradi)];

    /// <summary>
    /// Punto neutro e margine statico in ogni punto di una curva, dalla pendenza della polare.
    /// </summary>
    /// <remarks>
    /// Input: deflessione in gradi. Output: per ogni incidenza della curva SM = - (dCm/dalfa) / (dCL/dalfa) e X_np = Xcg + SM cref [m], terna
    /// OpenVSP; not-a-number se la curva ha un punto solo. Le pendenze sono quelle della parabola per il punto e i due vicini, della retta
    /// per due punti alle estremita. Con la fusoliera nella polare (<see cref="ConFusoliera"/>) e compresa.
    /// </remarks>
    public IReadOnlyList<(double X, double Margine)> PuntiNeutri(double deflessioneGradi)
    {
        IReadOnlyList<RigaPolareVspAero> curva = Curva(deflessioneGradi);
        double Pendenza(int i, Func<RigaPolareVspAero, double> valore)
        {
            double Fra(int a, int b) => (valore(curva[b]) - valore(curva[a])) / (curva[b].IncidenzaGradi - curva[a].IncidenzaGradi);
            if (curva.Count < 2) return double.NaN;
            if (i == 0) return Fra(0, 1);
            if (i == curva.Count - 1) return Fra(i - 1, i);
            double prima = curva[i].IncidenzaGradi - curva[i - 1].IncidenzaGradi, dopo = curva[i + 1].IncidenzaGradi - curva[i].IncidenzaGradi;
            return (Fra(i - 1, i) * dopo + Fra(i, i + 1) * prima) / (prima + dopo);
        }
        return [.. Enumerable.Range(0, curva.Count).Select(i =>
        {
            double margine = -Pendenza(i, riga => riga.CMy) / Pendenza(i, riga => riga.CL);
            return (Riferimenti.Polo.X + margine * Riferimenti.Cref, margine);
        })];
    }

    /// <summary>
    /// Il punto neutro a una incidenza qualunque: il fuoco del velivolo intero, da segnare nel disegno.
    /// </summary>
    /// <remarks>
    /// Input: incidenza in gradi. Output: punto nella terna OpenVSP [m], con X_np interpolata fra le incidenze della curva con la deflessione piu
    /// vicina a zero e con Y e Z del polo dei momenti; fuori dalla polare vale l'estremo. null se la polare ha meno di due incidenze.
    /// </remarks>
    public Punto3D? PuntoNeutro(double incidenzaGradi)
    {
        if (Righe.Count == 0) return null;
        double deflessione = Deflessioni.MinBy(gradi => Math.Abs(gradi));
        (double Incidenza, double X)[] punti = [.. Curva(deflessione).Zip(PuntiNeutri(deflessione), (riga, neutro) => (riga.IncidenzaGradi, neutro.X)).Where(punto => double.IsFinite(punto.X))];
        if (punti.Length < 2) return null;
        (int tratto, double frazione) = Interpolazione.Tratto(punti, punto => punto.Incidenza, incidenzaGradi);
        return Riferimenti.Polo with { X = punti[tratto].X + frazione * (punti[tratto + 1].X - punti[tratto].X) };
    }

    /// <summary>
    /// Vero se VSPAERO ha restituito tutto quello che gli e stato chiesto.
    /// </summary>
    /// <remarks>
    /// Input: deflessioni e incidenze chieste, presenza della fusoliera. Output: vero se ogni deflessione ha tutte le
    /// incidenze e la resistenza parassita c'e senza valori scartati (con la fusoliera, anche quella delle sole superfici).
    /// </remarks>
    public bool Completa(int numeroDeflessioni, int numeroIncidenze, bool conFusoliera)
        => Deflessioni.Count == numeroDeflessioni
           && Deflessioni.All(deflessione => Curva(deflessione).Count == numeroIncidenze)
           && Parassita is { RigheScartate: 0 } parassita && (!conFusoliera || parassita.SoleSuperfici is not null);

    #endregion

    #region Lettura dell'uscita di VSPAERO

    /// <summary>
    /// Ricostruisce la polare dall'uscita di vspscript.
    /// </summary>
    /// <remarks>
    /// Input: tutto il testo stampato (anche il diario di OpenVSP e di VSPAERO).
    /// Output: polare, oppure null con i problemi in italiano se lo script ha stampato righe
    /// "ERRORE AirCoDe" (i problemi le riportano tutte), se manca la riga REF o se non c'e
    /// nessuna riga POLAR. Righe illeggibili o con numeri non finiti (per esempio "nan") si
    /// saltano. problemi e vuoto se e solo se la polare non e null.
    /// </remarks>
    public static PolareVspAero? Leggi(string uscita, out IReadOnlyList<string> problemi)
    {
        RiferimentiVspAero? riferimenti = null;
        List<RigaPolareVspAero> righe = [];
        Dictionary<(double Deflessione, double Incidenza), Dictionary<string, double>> derivate = [];
        Dictionary<(double Deflessione, double Incidenza), List<StazioneCarico>> strisce = [];
        List<string> errori = [];

        foreach (string riga in (uscita ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            /* Errori dello script: il calcolo e partito, ma non con il modello o le deflessioni chieste. */
            int errore = riga.IndexOf(ScrittoreScriptVsp.PrefissoErrore, StringComparison.Ordinal);
            if (errore >= 0)
            {
                errori.Add("Lo script ha segnalato: " + riga[errore..]);
                continue;
            }

            string[] campi = riga.Split(';');
            if (campi.Length < 3 || campi[0] != ScrittoreScriptVspAero.Prefisso)
                continue;

            switch (campi[1])
            {
                case "REF" when campi.Length >= 8 && LettoreUscitaVspAero.Numeri(campi, 2, 6) is double[] valoriRiferimenti:
                    riferimenti = new RiferimentiVspAero(valoriRiferimenti[0], valoriRiferimenti[1], valoriRiferimenti[2], new Punto3D(valoriRiferimenti[3], valoriRiferimenti[4], valoriRiferimenti[5]));
                    break;

                case "POLAR" when campi.Length >= 9 && LettoreUscitaVspAero.Numeri(campi, 2, 7) is double[] valoriPolare:
                    righe.Add(new RigaPolareVspAero(valoriPolare[0], valoriPolare[1], valoriPolare[2], valoriPolare[3], valoriPolare[4], valoriPolare[5], valoriPolare[6]));
                    break;

                case "PLOAD" when campi.Length >= 7 && LettoreUscitaVspAero.Numeri(campi, 2, 2) is double[] caso && LettoreUscitaVspAero.LeggiStriscia(campi.AsSpan(4)) is { } striscia:
                    if (!strisce.TryGetValue((caso[0], caso[1]), out List<StazioneCarico>? delCaso))
                        strisce[(caso[0], caso[1])] = delCaso = [];
                    delCaso.Add(striscia);
                    break;

                case "DERIV" when campi.Length >= 6 && LettoreUscitaVspAero.Numeri(campi, 2, 2) is double[] punto && LettoreUscitaVspAero.Numero(campi[5], out double valore):
                    (double, double) chiave = (punto[0], punto[1]);
                    if (!derivate.TryGetValue(chiave, out Dictionary<string, double>? valori))
                        derivate[chiave] = valori = [];
                    valori[campi[4].Trim()] = valore;
                    break;
            }
        }

        if (riferimenti is null)
            errori.Add("Manca la riga AIRCODE;REF con i riferimenti: lo script non e arrivato al calcolo (vedi il diario).");
        if (righe.Count == 0)
            errori.Add("Nessuna riga AIRCODE;POLAR: VSPAERO non ha restituito la polare (vedi il diario).");

        problemi = errori;
        if (errori.Count > 0)
            return null;

        return new PolareVspAero(
            riferimenti!,
            [.. righe.OrderBy(riga => riga.DeflessioneGradi).ThenBy(riga => riga.IncidenzaGradi)],
            [.. derivate.OrderBy(gruppo => gruppo.Key.Deflessione).ThenBy(gruppo => gruppo.Key.Incidenza)
                .Select(gruppo => new PuntoDerivateVspAero(gruppo.Key.Deflessione, gruppo.Key.Incidenza, new DerivateStabilitaVspAero(gruppo.Value)))],
            ResistenzaParassitaVsp.Leggi(uscita!),
            strisce.Count == 0 ? null : [.. strisce.Select(caso => new CaricoPolareVspAero(caso.Key.Deflessione, caso.Key.Incidenza,
                new RisultatoCaricoApertura(righe.FirstOrDefault(riga => StessoPunto(riga, caso.Key.Deflessione, caso.Key.Incidenza))?.CL ?? double.NaN,
                    [.. caso.Value.OrderBy(stazione => stazione.Y)], riferimenti!.Cref)))]);
    }

    /// <summary>Vero se la riga e di quella deflessione e di quella incidenza [gradi].</summary>
    private static bool StessoPunto(RigaPolareVspAero riga, double deflessioneGradi, double incidenzaGradi)
        => Math.Abs(riga.DeflessioneGradi - deflessioneGradi) < 1e-6 && Math.Abs(riga.IncidenzaGradi - incidenzaGradi) < 1e-4;

    /// <summary>Le strisce di una riga della polare; null se lo script non le ha stampate.</summary>
    public RisultatoCaricoApertura? CaricoDi(RigaPolareVspAero riga)
        => Carichi?.FirstOrDefault(caso => StessoPunto(riga, caso.DeflessioneGradi, caso.IncidenzaGradi))?.Carico;

    #endregion

    #region Superfici a contatto

    /// <summary>
    /// La stessa polare senza i picchi locali dove due superfici si toccano (<see cref="ContattoSuperfici"/>), come in VSPAERO Span Load.
    /// </summary>
    /// <remarks>Input: superfici del calcolo. Output: righe e strisce corrette, quante righe sono cambiate e se in una la correzione e grande; la stessa polare se non c'e niente da correggere.</remarks>
    public (PolareVspAero Polare, int RigheCorrette, bool Grande) SenzaContatto(IReadOnlyList<DefinizioneAla> superfici)
    {
        List<RigaPolareVspAero> righe = [];
        List<CaricoPolareVspAero> carichi = [];
        int corrette = 0;
        bool grande = false;
        foreach (RigaPolareVspAero riga in Righe)
        {
            RisultatoCaricoApertura? carico = CaricoDi(riga);
            RigaPolareVspAero nuova = riga;
            if (ContattoSuperfici.Applica(carico, superfici, Riferimenti.Polo, riga.IncidenzaGradi) is { } contatto)
            {
                corrette++;
                grande |= contatto.Grande;
                double cd = contatto.DeltaCD(Riferimenti), cdo = contatto.AreaProfilo / Riferimenti.Sref;
                nuova = riga with
                {
                    CL = riga.CL + contatto.AreaPortanza / Riferimenti.Sref, CDo = riga.CDo + cdo, CDi = riga.CDi + cd - cdo, CD = riga.CD + cd, CMy = riga.CMy + contatto.DeltaCM(Riferimenti).Y,
                };
                carico = contatto.Carico with { CL = nuova.CL };
            }
            righe.Add(nuova);
            if (carico is not null) carichi.Add(new CaricoPolareVspAero(riga.DeflessioneGradi, riga.IncidenzaGradi, carico));
        }
        return corrette == 0 ? (this, 0, false) : (this with { Righe = righe, Carichi = carichi }, corrette, grande);
    }

    #endregion

    #region Resistenza dei corpi e attrito nascosto nella fusoliera

    /// <summary>
    /// Attrito contato da VSPAERO sulle parti di superficie dentro la fusoliera, dove l'aria non passa.
    /// </summary>
    /// <remarks>
    /// Output: CD su Sref = <see cref="ResistenzaParassitaVsp.FrazioneNascosta"/> per il CDo minimo della
    /// polare (l'attrito, senza la parte che cresce con l'incidenza); 0 senza fusoliera, o se la sua
    /// resistenza manca: togliere l'attrito nascosto senza aggiungere il corpo renderebbe il velivolo migliore del vero.
    /// </remarks>
    public double CDNascosto => Parassita is not { ConFusoliera: true } || Righe.Count == 0 ? 0.0 : Parassita.FrazioneNascosta * Righe.Min(riga => riga.CDo);

    /// <summary>
    /// CD0 da aggiungere alla polare di VSPAERO: i corpi, meno l'attrito contato dentro di loro.
    /// </summary>
    public double CD0Aggiunto => (Parassita?.CDCorpi ?? 0.0) - CDNascosto;

    /// <summary>
    /// CD0 del velivolo intero, come lo usa la tabella aerodinamica: l'attrito minimo delle superfici piu i corpi. NaN se la polare e vuota.
    /// </summary>
    public double CD0Velivolo => Righe.Select(riga => riga.CDo).DefaultIfEmpty(double.NaN).Min() + CD0Aggiunto;

    #endregion

    #region Momento della fusoliera

    /// <summary>
    /// La stessa polare con il momento di beccheggio della fusoliera, che VSPAERO non calcola.
    /// </summary>
    /// <remarks>
    /// Input: momento della fusoliera e derapata del calcolo [gradi]. Output: cambiano CMy di ogni riga e le derivate di stabilita
    /// (<see cref="DerivateStabilitaVspAero.ConFusoliera"/>); portanza e resistenza restano quelle.
    /// </remarks>
    public PolareVspAero ConFusoliera(MomentoFusoliera fusoliera, double derapataGradi) => this with
    {
        Righe = [.. Righe.Select(riga => riga with { CMy = riga.CMy + fusoliera.Momento(1.0, riga.IncidenzaGradi, derapataGradi).Y / (Riferimenti.Sref * Riferimenti.Cref) })],
        Derivate = [.. Derivate.Select(punto => punto with { Derivate = punto.Derivate.ConFusoliera(fusoliera, punto.IncidenzaGradi, derapataGradi, Riferimenti) })],
    };

    #endregion

    #region Tabella aerodinamica per il solutore della planata

    /// <summary>
    /// Tabella aerodinamica del velivolo per il solutore della planata.
    /// </summary>
    /// <remarks>
    /// Input: resistenza aggiuntiva DeltaCD0 (parti che VSPAERO non vede, per esempio la fusoliera),
    /// nome della fonte. Output: <see cref="TabellaAerodinamica"/> con le righe della polare e, fra due incidenze, quelle intermedie di
    /// <see cref="Infittite"/>:
    /// alfa_B = Alpha (l'asse X di OpenVSP e l'asse del corpo), delta_e = deflessione del gruppo,
    /// CL = CLtot, CD = CDtot, Cm = CMytot attorno al polo (il baricentro); Sref e cref dei riferimenti.
    /// Lancia ArgumentException con i problemi in italiano se le righe non formano una griglia completa
    /// (servono almeno due deflessioni e due incidenze: <see cref="TabellaAerodinamica.ValidaRighe"/>).
    /// </remarks>
    public TabellaAerodinamica Tabella(double deltaCD0 = 0.0, string fonte = "VSPAERO")
        => TabellaAerodinamica.DaRighe(Infittite(), Riferimenti.Sref, Riferimenti.Cref, deltaCD0, fonte, Riferimenti.Polo.X);

    /// <summary>
    /// Problemi che impedirebbero di costruire la <see cref="Tabella"/>.
    /// </summary>
    /// <remarks>Output: problemi in italiano, vuoto se la griglia (alfa, delta_e) e completa.</remarks>
    public IReadOnlyList<string> ValidaTabella() => TabellaAerodinamica.ValidaRighe(RigheAerodinamiche());

    /// <summary>In quante parti si divide ogni passo di incidenza della polare.</summary>
    private const int PartiPerPasso = 4;

    /// <summary>
    /// Righe della tabella con incidenze intermedie, dove la resistenza indotta segue la sua parabola.
    /// </summary>
    /// <remarks>
    /// La tabella interpola con rette e la corda di una parabola sta sopra la curva: con incidenze ogni 2 gradi l'efficienza massima
    /// dell'MDM usciva 28.95 invece di circa 29.4 e a una velocita sbagliata di 7 km/h. Fra due punti: CL, Cm e CDo in linea retta,
    /// CDi sulla parabola in CL per i due punti e per il vicino. Con meno di tre incidenze restano le righe della polare.
    /// </remarks>
    private RigaAerodinamica[] Infittite()
    {
        List<RigaAerodinamica> righe = [];
        foreach (double deflessione in Deflessioni)
        {
            IReadOnlyList<RigaPolareVspAero> curva = Curva(deflessione);
            for (int i = 0; i < curva.Count; i++)
            {
                RigaPolareVspAero da = curva[i];
                righe.Add(new RigaAerodinamica(da.IncidenzaGradi, da.DeflessioneGradi, da.CL, da.CD, da.CMy));
                if (i == curva.Count - 1 || curva.Count < 3) continue;
                RigaPolareVspAero a = curva[i + 1];
                double curvatura = i > 0 && i + 2 < curva.Count ? 0.5 * (Curvatura(curva[i - 1], da, a) + Curvatura(da, a, curva[i + 2]))
                    : i > 0 ? Curvatura(curva[i - 1], da, a) : Curvatura(da, a, curva[i + 2]);
                for (int k = 1; k < PartiPerPasso; k++)
                {
                    double t = (double)k / PartiPerPasso, salto = a.CL - da.CL;
                    double Fra(double prima, double dopo) => prima + t * (dopo - prima);
                    double indotta = Fra(da.CDi, a.CDi) - curvatura * t * (1.0 - t) * salto * salto;
                    /* CD - CDi e la parte di profilo, anche se una correzione ha cambiato solo il totale. */
                    righe.Add(new RigaAerodinamica(Fra(da.IncidenzaGradi, a.IncidenzaGradi), da.DeflessioneGradi, Fra(da.CL, a.CL), Fra(da.CD - da.CDi, a.CD - a.CDi) + indotta, Fra(da.CMy, a.CMy)));
                }
            }
        }
        return [.. righe];

        /* Meta della derivata seconda di CDi rispetto a CL; una portanza quasi uguale non da una parabola. */
        static double Curvatura(RigaPolareVspAero prima, RigaPolareVspAero mezzo, RigaPolareVspAero dopo)
        {
            double primo = mezzo.CL - prima.CL, secondo = dopo.CL - mezzo.CL;
            return Math.Abs(primo) < 1e-3 || Math.Abs(secondo) < 1e-3 ? 0.0
                : ((dopo.CDi - mezzo.CDi) / secondo - (mezzo.CDi - prima.CDi) / primo) / (primo + secondo);
        }
    }

    /// <summary>Righe della polare come righe della tabella: (Alpha, deflessione, CLtot, CDtot, CMytot).</summary>
    private RigaAerodinamica[] RigheAerodinamiche()
        => [.. Righe.Select(riga => new RigaAerodinamica(riga.IncidenzaGradi, riga.DeflessioneGradi, riga.CL, riga.CD, riga.CMy))];

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"VSPAERO polar: {Righe.Count} point(s), {Deflessioni.Count} deflection(s); {Riferimenti}"
           + (Derivate.Count > 0 ? $"; stability derivatives at {Derivate.Count} point(s)" : "")
           + (Parassita is not null ? $"; parasite drag of {Parassita.Voci.Count} component(s)" : "");
}
