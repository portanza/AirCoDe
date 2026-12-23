using System.Globalization;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Coefficienti e derivate di stabilita di un calcolo VSPAERO "-stab" (risultato "VSPAERO_Stab", file .stab).
/// </summary>
/// <remarks>
/// Input: coppie nome -> valore come le crea OpenVSP leggendo la tabella del .stab
/// (VSPAEROMgr::ReadStabFile): "riga_colonna", per esempio "CL_Total", "CL_Alpha", "CMl_p", "CMn_r".
/// Righe: CFx CFy CFz CMx CMy CMz CL CD CS CMl CMm CMn. Colonne: Total (caso base), Alpha, Beta,
/// p, q, r, Mach, U.
/// Le derivate rispetto a p, q, r sono per le velocita angolari adimensionali
/// p^ = p b/2V, q^ = q c/2V, r^ = r b/2V (vspaero.C, calcolo delle derivate), con differenze in avanti
/// di 0.01 rad/s attorno al caso base: valgono per piccole velocita angolari (modello lineare).
/// I momenti sono attorno a Xcg, Ycg, Zcg del calcolo.
/// </remarks>
public sealed record DerivateStabilitaVspAero(IReadOnlyDictionary<string, double> Valori)
{
    #region Nomi dei risultati di VSPAERO

    /// <summary>Nome del punto neutro nel .stab e nei risultati "VSPAERO_Stab": X_np [m], terna OpenVSP.</summary>
    public const string NomePuntoNeutro = "X_np";

    /// <summary>Nome del margine statico nel .stab e nei risultati "VSPAERO_Stab": SM, in frazione di cref.</summary>
    public const string NomeMargineStatico = "SM";

    /// <summary>Coefficienti usati in virata: portanza, resistenza, forza laterale, rollio, beccheggio, imbardata.</summary>
    public static readonly string[] CoefficientiVirata = ["CL", "CD", "CS", "CMl", "CMm", "CMn"];

    #endregion

    #region Coefficienti e forze in virata

    /// <summary>Valore di un coefficiente o di una derivata; null se VSPAERO non l'ha scritto.</summary>
    public double? Valore(string coefficiente, string colonna)
        => Valori.TryGetValue($"{coefficiente}_{colonna}", out double valore) ? valore : null;

    /// <summary>
    /// Coefficiente in virata, sviluppo lineare attorno al caso base: C = C0 + C_p p^ + C_q q^ + C_r r^.
    /// </summary>
    /// <remarks>
    /// Input: nome del coefficiente (CL, CD, ...), velocita angolari adimensionali (p^, q^, r^).
    /// Output: coefficiente, oppure null se manca il caso base o una delle derivate.
    /// </remarks>
    public double? InVirata(string coefficiente, Vettore3D adimensionali)
    {
        if (Valore(coefficiente, "Total") is not double valoreBase
            || Valore(coefficiente, "p") is not double rispettoP
            || Valore(coefficiente, "q") is not double rispettoQ
            || Valore(coefficiente, "r") is not double rispettoR)
            return null;

        return valoreBase + rispettoP * adimensionali.X + rispettoQ * adimensionali.Y + rispettoR * adimensionali.Z;
    }

    /// <summary>Vero se ci sono caso base e derivate rispetto a p, q, r di tutti i coefficienti usati in virata.</summary>
    public bool Completa => CoefficientiVirata.Concat(ForzeVsp).Concat(MomentiVsp).All(coefficiente => InVirata(coefficiente, default) is not null);

    /// <summary>Forza in assi OpenVSP (X coda, Y destra, Z su): le righe del .stab.</summary>
    private static readonly string[] ForzeVsp = ["CFx", "CFy", "CFz"];

    /// <summary>Momenti destrorsi attorno agli assi OpenVSP: CMx e CMz divisi per bref, CMy per cref, come nel .polar.</summary>
    private static readonly string[] MomentiVsp = ["CMx", "CMy", "CMz"];

    /// <summary>
    /// Quanto cambiano i coefficienti di forza e di momento, in assi OpenVSP, per le velocita angolari date.
    /// </summary>
    /// <remarks>
    /// Input: velocita angolari adimensionali (p^, q^, r^). Output: C_p p^ + C_q q^ + C_r r^ di CFx, CFy, CFz e di
    /// CMx, CMy, CMz; null se manca una derivata. Si sommano al caso base, letto dalle strisce e dal .polar.
    /// </remarks>
    public (Vettore3D Forza, Vettore3D Momento)? IncrementiVirata(Vettore3D adimensionali)
    {
        if (!Completa) return null;
        double Incremento(string coefficiente) => InVirata(coefficiente, adimensionali)!.Value - InVirata(coefficiente, default)!.Value;
        return (new Vettore3D(Incremento(ForzeVsp[0]), Incremento(ForzeVsp[1]), Incremento(ForzeVsp[2])),
            new Vettore3D(Incremento(MomentiVsp[0]), Incremento(MomentiVsp[1]), Incremento(MomentiVsp[2])));
    }

    #endregion

    #region Correzione della resistenza

    /// <summary>
    /// Le stesse derivate con forza e momento del caso base cambiati (resistenza di profilo di XFOIL).
    /// </summary>
    /// <remarks>
    /// Input: variazione di CD e di (CFx, CFy, CFz), (CMx, CMy, CMz) in assi OpenVSP, con le lunghezze del .stab (bref, cref, bref).
    /// Output: cambiano solo le colonne Total, le derivate restano quelle di VSPAERO. CMl = -CMx, CMm = CMy, CMn = -CMz
    /// (vspaero.C 3.57.1); CL e CS non cambiano, perche la resistenza e lungo la corrente.
    /// </remarks>
    public DerivateStabilitaVspAero ConVariazione(double cd, Vettore3D forza, Vettore3D momento)
    {
        Dictionary<string, double> valori = new(Valori);
        foreach ((string coefficiente, double variazione) in new[]
        {
            ("CD", cd), ("CFx", forza.X), ("CFy", forza.Y), ("CFz", forza.Z), ("CMx", momento.X), ("CMy", momento.Y), ("CMz", momento.Z),
            ("CMl", -momento.X), ("CMm", momento.Y), ("CMn", -momento.Z),
        })
            if (valori.TryGetValue($"{coefficiente}_Total", out double valore))
                valori[$"{coefficiente}_Total"] = valore + variazione;
        return new DerivateStabilitaVspAero(valori);
    }

    #endregion

    #region Lettura dell'uscita dello script

    /// <summary>
    /// Legge le righe "AIRCODE;STAB;nome;valore" stampate dallo script.
    /// </summary>
    /// <remarks>
    /// Input: uscita di vspscript. Output: derivate, oppure null se non c'e nessuna riga STAB.
    /// </remarks>
    public static DerivateStabilitaVspAero? Leggi(string uscita)
    {
        Dictionary<string, double> valori = [];
        foreach (string riga in uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] campi = riga.Split(';');
            if (campi.Length < 4 || campi[0] != ScrittoreScriptVspAero.Prefisso || campi[1] != "STAB")
                continue;
            if (double.TryParse(campi[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double valore) && double.IsFinite(valore))
                valori[campi[2].Trim()] = valore;
        }

        return valori.Count == 0 ? null : new DerivateStabilitaVspAero(valori);
    }

    #endregion
}
