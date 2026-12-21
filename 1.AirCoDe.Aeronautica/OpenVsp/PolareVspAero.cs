using System.Globalization;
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
/// GetAllDataNames, 21 dic 2026: Alpha, CLtot, CDo, CDi, CDtot, CMytot; nel file .polar le stesse
/// colonne si chiamano AoA, CLtot, ..., e L/D diventa L_D).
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
/// Output: valore immutabile.
/// </remarks>
public sealed record PuntoDerivateVspAero(double DeflessioneGradi, double IncidenzaGradi, DerivateStabilitaVspAero Derivate);

/// <summary>
/// Polare del velivolo calcolata da VSPAERO: righe (deflessione, alfa, CL, CDo, CDi, CD, CMy) e riferimenti.
/// </summary>
/// <remarks>
/// Input: prodotta da <see cref="Leggi"/> sull'uscita dello script di
/// <see cref="ScrittoreScriptVspAero.ScriviPolare"/>.
/// Output: valore immutabile; righe ordinate per deflessione e poi per incidenza. Derivate vuote
/// se il calcolo -stab non e stato chiesto.
/// Righe lette (prefisso <see cref="ScrittoreScriptVspAero.Prefisso"/>):
///   "AIRCODE;REF;Sref;bref;cref;Xcg;Ycg;Zcg"
///   "AIRCODE;POLAR;de;alfa;CL;CDo;CDi;CD;CMy"
///   "AIRCODE;DERIV;de;alfa;nome;valore" (nome come "CL_Alpha", "CMm_q", "X_np", "SM")
/// </remarks>
public sealed record PolareVspAero(
    RiferimentiVspAero Riferimenti,
    IReadOnlyList<RigaPolareVspAero> Righe,
    IReadOnlyList<PuntoDerivateVspAero> Derivate)
{
    /// <summary>Deflessioni calcolate, in ordine crescente.</summary>
    public IReadOnlyList<double> Deflessioni => [.. Righe.Select(riga => riga.DeflessioneGradi).Distinct().Order()];

    /// <summary>
    /// Righe di una deflessione, per incidenza crescente.
    /// </summary>
    /// <remarks>Input: deflessione in gradi (confronto a meno di 1e-9). Output: righe, vuote se la deflessione non c'e.</remarks>
    public IReadOnlyList<RigaPolareVspAero> Curva(double deflessioneGradi)
        => [.. Righe.Where(riga => Math.Abs(riga.DeflessioneGradi - deflessioneGradi) < 1e-9).OrderBy(riga => riga.IncidenzaGradi)];

    /// <summary>
    /// Ricostruisce la polare dall'uscita di vspscript.
    /// </summary>
    /// <remarks>
    /// Input: tutto il testo stampato (anche il diario di OpenVSP e di VSPAERO).
    /// Output: polare, oppure null se manca la riga REF o non c'e nessuna riga POLAR.
    /// Righe illeggibili o con numeri non finiti (per esempio "nan") si saltano.
    /// </remarks>
    public static PolareVspAero? Leggi(string uscita)
    {
        RiferimentiVspAero? riferimenti = null;
        List<RigaPolareVspAero> righe = [];
        Dictionary<(double De, double Alfa), Dictionary<string, double>> derivate = [];

        foreach (string riga in uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] campi = riga.Split(';');
            if (campi.Length < 3 || campi[0] != ScrittoreScriptVspAero.Prefisso)
                continue;

            switch (campi[1])
            {
                case "REF" when campi.Length >= 8 && Numeri(campi, 2, 6) is double[] r:
                    riferimenti = new RiferimentiVspAero(r[0], r[1], r[2], new Punto3D(r[3], r[4], r[5]));
                    break;

                case "POLAR" when campi.Length >= 9 && Numeri(campi, 2, 7) is double[] p:
                    righe.Add(new RigaPolareVspAero(p[0], p[1], p[2], p[3], p[4], p[5], p[6]));
                    break;

                case "DERIV" when campi.Length >= 6 && Numeri(campi, 2, 2) is double[] punto && Numero(campi[5], out double valore):
                    (double, double) chiave = (punto[0], punto[1]);
                    if (!derivate.TryGetValue(chiave, out Dictionary<string, double>? valori))
                        derivate[chiave] = valori = [];
                    valori[campi[4].Trim()] = valore;
                    break;
            }
        }

        if (riferimenti is null || righe.Count == 0)
            return null;

        return new PolareVspAero(
            riferimenti,
            [.. righe.OrderBy(riga => riga.DeflessioneGradi).ThenBy(riga => riga.IncidenzaGradi)],
            [.. derivate.OrderBy(d => d.Key.De).ThenBy(d => d.Key.Alfa)
                .Select(d => new PuntoDerivateVspAero(d.Key.De, d.Key.Alfa, new DerivateStabilitaVspAero(d.Value)))]);
    }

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

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"VSPAERO polar: {Righe.Count} point(s), {Deflessioni.Count} deflection(s); {Riferimenti}"
           + (Derivate.Count > 0 ? $"; stability derivatives at {Derivate.Count} point(s)" : "");
}
