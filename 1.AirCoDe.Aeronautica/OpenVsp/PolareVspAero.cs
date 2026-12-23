using System.Globalization;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Grandezze di riferimento di un calcolo VSPAERO: superficie, apertura, corda e polo dei momenti.
/// </summary>
/// <remarks>
/// Input: Sref [m^2], bref [m], cref [m], polo dei momenti (Xcg, Ycg, Zcg) in metri, terna OpenVSP.
/// Output: valore immutabile. AirCoDe le passa a VSPAERO in modo esplicito (RefFlag = 0, ingressi
/// Sref, bref, cref di VSPAEROSweep, nomi verificati con PrintAnalysisInputs su OpenVSP 3.57.1):
/// con RefFlag = 1 VSPAERO le ricava da solo dall'ala, e sul modello dell'utente la cref non era S/b.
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
/// GetAllDataNames, 21 dic 2026: Alpha, CLtot, CDo, CDi, CDtot, CMytot, e L_D per l'efficienza;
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
/// Output: valore immutabile; punto neutro e margine statico come li scrive VSPAERO nel .stab.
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
    /// Vero se VSPAERO ha restituito tutto quello che gli e stato chiesto.
    /// </summary>
    /// <remarks>
    /// Input: deflessioni e incidenze chieste, presenza della fusoliera. Output: vero se ogni deflessione ha tutte le
    /// incidenze, e la resistenza parassita c'e senza valori scartati (con la fusoliera, anche quella delle sole superfici).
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
                case "REF" when campi.Length >= 8 && Numeri(campi, 2, 6) is double[] valoriRiferimenti:
                    riferimenti = new RiferimentiVspAero(valoriRiferimenti[0], valoriRiferimenti[1], valoriRiferimenti[2], new Punto3D(valoriRiferimenti[3], valoriRiferimenti[4], valoriRiferimenti[5]));
                    break;

                case "POLAR" when campi.Length >= 9 && Numeri(campi, 2, 7) is double[] valoriPolare:
                    righe.Add(new RigaPolareVspAero(valoriPolare[0], valoriPolare[1], valoriPolare[2], valoriPolare[3], valoriPolare[4], valoriPolare[5], valoriPolare[6]));
                    break;

                case "PLOAD" when campi.Length >= 7 && Numeri(campi, 2, 2) is double[] caso && LettoreUscitaVspAero.LeggiStriscia(campi.AsSpan(4)) is { } striscia:
                    if (!strisce.TryGetValue((caso[0], caso[1]), out List<StazioneCarico>? delCaso))
                        strisce[(caso[0], caso[1])] = delCaso = [];
                    delCaso.Add(striscia);
                    break;

                case "DERIV" when campi.Length >= 6 && Numeri(campi, 2, 2) is double[] punto && Numero(campi[5], out double valore):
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

    #region Resistenza dei corpi e attrito nascosto nella fusoliera

    /// <summary>
    /// Attrito contato da VSPAERO sulle parti di superficie dentro la fusoliera, dove l'aria non passa.
    /// </summary>
    /// <remarks>
    /// Output: CD su Sref = <see cref="ResistenzaParassitaVsp.FrazioneNascosta"/> per il CDo minimo della
    /// polare (l'attrito, senza la parte che cresce con l'incidenza); 0 senza fusoliera, o se la sua
    /// resistenza manca: togliere l'attrito nascosto senza aggiungere il corpo renderebbe il velivolo migliore del vero.
    /// </remarks>
    public double CDNascosto => Parassita is null || Righe.Count == 0 || Parassita.Voci.All(voce => voce.SuperficiePortante) ? 0.0 : Parassita.FrazioneNascosta * Righe.Min(riga => riga.CDo);

    /// <summary>
    /// CD0 da aggiungere alla polare di VSPAERO: i corpi, meno l'attrito contato dentro di loro.
    /// </summary>
    public double CD0Aggiunto => (Parassita?.CDCorpi ?? 0.0) - CDNascosto;

    #endregion

    #region Tabella aerodinamica per il solutore della planata

    /// <summary>
    /// Tabella aerodinamica del velivolo per il solutore della planata.
    /// </summary>
    /// <remarks>
    /// Input: resistenza aggiuntiva DeltaCD0 (parti che VSPAERO non vede, per esempio la fusoliera),
    /// nome della fonte. Output: <see cref="TabellaAerodinamica"/> con una riga per punto della polare:
    /// alfa_B = Alpha (l'asse X di OpenVSP e l'asse del corpo), delta_e = deflessione del gruppo,
    /// CL = CLtot, CD = CDtot, Cm = CMytot attorno al polo (il baricentro); Sref e cref dei riferimenti.
    /// Lancia ArgumentException con i problemi in italiano se le righe non formano una griglia completa
    /// (servono almeno due deflessioni e due incidenze: <see cref="TabellaAerodinamica.ValidaRighe"/>).
    /// </remarks>
    public TabellaAerodinamica Tabella(double deltaCD0 = 0.0, string fonte = "VSPAERO")
        => TabellaAerodinamica.DaRighe(RigheAerodinamiche(), Riferimenti.Sref, Riferimenti.Cref, deltaCD0, fonte, Riferimenti.Polo.X);

    /// <summary>
    /// Problemi che impedirebbero di costruire la <see cref="Tabella"/>.
    /// </summary>
    /// <remarks>Output: problemi in italiano, vuoto se la griglia (alfa, delta_e) e completa.</remarks>
    public IReadOnlyList<string> ValidaTabella() => TabellaAerodinamica.ValidaRighe(RigheAerodinamiche());

    /// <summary>Righe della polare come righe della tabella: (Alpha, deflessione, CLtot, CDtot, CMytot).</summary>
    private RigaAerodinamica[] RigheAerodinamiche()
        => [.. Righe.Select(riga => new RigaAerodinamica(riga.IncidenzaGradi, riga.DeflessioneGradi, riga.CL, riga.CD, riga.CMy))];

    #endregion

    #region Lettura dei numeri nei campi di una riga

    /// <summary>Legge <paramref name="quanti"/> numeri a partire dal campo <paramref name="primo"/>; null se uno non e un numero finito.</summary>
    private static double[]? Numeri(string[] campi, int primo, int quanti)
    {
        double[] valori = new double[quanti];
        for (int i = 0; i < quanti; i++)
            if (!Numero(campi[primo + i], out valori[i]))
                return null;
        return valori;
    }

    /// <summary>Legge un numero con il punto decimale (AngelScript); false se non e un numero finito.</summary>
    private static bool Numero(string testo, out double valore)
        => double.TryParse(testo.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out valore) && double.IsFinite(valore);

    #endregion

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"VSPAERO polar: {Righe.Count} point(s), {Deflessioni.Count} deflection(s); {Riferimenti}"
           + (Derivate.Count > 0 ? $"; stability derivatives at {Derivate.Count} point(s)" : "")
           + (Parassita is not null ? $"; parasite drag of {Parassita.Voci.Count} component(s)" : "");
}
