using System.Globalization;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;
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
    /// <summary>I valori misurati con passi veri (<see cref="ConPassi"/>): non hanno il rumore di -stab, e <see cref="SenzaRumore"/> non li tocca.</summary>
    private IReadOnlySet<string> Misurate { get; init; } = new HashSet<string>();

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

    /// <summary>Tutti e sei, nell'ordine delle righe PASSO.</summary>
    internal static readonly string[] ForzeEMomenti = [.. ForzeVsp, .. MomentiVsp];

    /// <summary>Nome della riga PASSO senza spostamenti.</summary>
    internal const string CasoBase = "Base";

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

    #region Derivate senza il rumore di VSPAERO

    /// <summary>Resistenza indotta del caso base, nelle stesse chiavi delle altre: c'e solo se lo script ha stampato le due incidenze.</summary>
    private const string NomeIndotta = "CDi_Total";

    /// <summary>Coefficienti che, per simmetria, non dipendono da derapata, p, r, alettoni e timone (al primo ordine, a derapata nulla).</summary>
    private static readonly string[] Simmetrici = ["CFx", "CFz", "CMy", "CL", "CD", "CMm"];

    /// <summary>Coefficienti che, per simmetria, non dipendono da incidenza, q, equilibratore e flap.</summary>
    private static readonly string[] Antisimmetrici = ["CFy", "CMx", "CMz", "CS", "CMl", "CMn"];

    /// <summary>
    /// Il velivolo ha la meta destra uguale alla sinistra? Superfici con la loro copia simmetrica, oppure una deriva in mezzo.
    /// </summary>
    /// <remarks>Input: superfici del calcolo. Output: vero se ognuna e simmetrica, o verticale (90 gradi) sul piano di simmetria.</remarks>
    public static bool VelivoloSimmetrico(IEnumerable<DefinizioneAla> superfici) => superfici.All(superficie => superficie.Simmetrica
        || (Math.Abs(superficie.PosizioneRadice.Y) <= CostantiNumeriche.TolleranzaGeometrica && Math.Abs(Math.Abs(superficie.RotazioneXGradi) - 90.0) < 0.01));

    /// <summary>
    /// Le stesse derivate ripulite dal rumore dei passi di VSPAERO, con i vincoli della simmetria.
    /// </summary>
    /// <remarks>
    /// VSPAERO fa le differenze con passi piccolissimi: 0.01 gradi per gli angoli, 0.01 rad/s per p, q, r, 0.1 gradi per i comandi. Il
    /// caso base esce spostato di 1-5 decimillesimi rispetto agli altri (la scia si assesta in modo diverso), quanto l'effetto da
    /// misurare: sull'MDM Cm_alfa dava +0.15 invece di -1.1, Cm_q -6.3, -7.6, -5.3 in tre calcoli uguali. Piu iterazioni della scia
    /// (20 invece di 5) costano il triplo e non cambiano niente (prove del 25 dic 2026).
    /// Rimedi, a derapata nulla:
    ///   derapata, p, r, alettoni e timone non cambiano portanza, resistenza e beccheggio: quei casi sono ripetizioni del caso base, e la
    ///   loro media e la base buona per le altre differenze (Cm_q -7.2, -8.4, -8.5); le loro derivate su questi coefficienti sono 0,
    ///   come quelle di incidenza, q ed equilibratore su rollio, imbardata e forza laterale;
    ///   CL_alfa, CD_alfa, Cm_alfa vengono dalle due incidenze stampate dallo script, distanti un grado (<see cref="Leggi"/>);
    ///   CD_q di VSPAERO, dalla scia, ha segno impossibile (meno resistenza con piu portanza): si usa quella indotta, che va col
    ///   quadrato di CL, CD_q = 2 CDi CL_q / CL.
    /// Punto neutro e margine statico si rifanno da Cm_alfa e CL_alfa, SM = - Cm_alfa / CL_alfa.
    /// Input: riferimenti, velocita [m/s], incidenza e derapata del calcolo [gradi], nomi dei comandi che muovono le due semiali o la
    /// deriva in modo antisimmetrico (alettoni, timoni), velivolo simmetrico o no (<see cref="VelivoloSimmetrico"/>). Con derapata, o senza
    /// simmetria (una semiala sola), si rifanno solo punto neutro e margine.
    /// Con una raffica in virata la derapata nasce dopo: le pendenze di incidenza e comandi sono misurate con passi veri e restano come sono.
    /// Resta incerto Cm_q: la sola coda, stimata a mano, darebbe circa -10; fra -8 e -10 l'equilibratore in virata cambia di 0.15 gradi.
    /// </remarks>
    public DerivateStabilitaVspAero SenzaRumore(RiferimentiVspAero riferimenti, double velocita, double incidenzaGradi, double derapataGradi, IEnumerable<string> comandiLaterali, bool simmetrico = true)
    {
        Dictionary<string, double> valori = new(Valori);

        if (simmetrico && Math.Abs(derapataGradi) < Traiettoria.DerapataNullaGradi && velocita > 0.0)
        {
            const double radianti = Math.PI / 180.0;
            string[] lateraliNoti = ["Beta", "p", "r", .. comandiLaterali];
            double Passo(string colonna) => colonna switch
            {
                "Alpha" or "Beta" => 0.01 * radianti,
                "p" or "r" => 0.01 * riferimenti.Bref / (2.0 * velocita),
                "q" => 0.01 * riferimenti.Cref / (2.0 * velocita),
                _ => 0.1 * radianti,
            };
            string[] Colonne(string coefficiente) => [.. Valori.Keys.Where(nome => nome.StartsWith(coefficiente + "_", StringComparison.Ordinal) && !Misurate.Contains(nome))
                .Select(nome => nome[(coefficiente.Length + 1)..]).Where(colonna => colonna is not ("Total" or "Mach" or "U"))];

            foreach (string coefficiente in Simmetrici)
            {
                string[] colonne = Colonne(coefficiente), laterali = [.. colonne.Where(lateraliNoti.Contains)];
                if (laterali.Length == 0) continue;
                double scarto = laterali.Average(colonna => Valori[$"{coefficiente}_{colonna}"] * Passo(colonna));
                foreach (string colonna in colonne)
                    if (laterali.Contains(colonna))
                        valori[$"{coefficiente}_{colonna}"] = 0.0;
                    else if (colonna != "Alpha" || !Valori.ContainsKey(NomeIndotta))
                        valori[$"{coefficiente}_{colonna}"] -= scarto / Passo(colonna);
            }
            foreach (string coefficiente in Antisimmetrici)
                foreach (string colonna in Colonne(coefficiente).Where(colonna => !lateraliNoti.Contains(colonna)))
                    valori[$"{coefficiente}_{colonna}"] = 0.0;

            if (valori.TryGetValue(NomeIndotta, out double indotta) && valori.TryGetValue("CL_Total", out double portanzaBase) && valori.TryGetValue("CL_q", out double portanzaQ)
                && valori.ContainsKey("CD_q") && valori.ContainsKey("CFx_q") && valori.ContainsKey("CFz_q"))
            {
                double resistenzaQ = Math.Abs(portanzaBase) > PortanzaMinima ? 2.0 * indotta * portanzaQ / portanzaBase : 0.0;
                (double seno, double coseno) = Math.SinCos(incidenzaGradi * radianti);
                (valori["CD_q"], valori["CFx_q"], valori["CFz_q"]) = (resistenzaQ, resistenzaQ * coseno - portanzaQ * seno, portanzaQ * coseno + resistenzaQ * seno);
            }
        }

        if (valori.TryGetValue("CMm_Alpha", out double beccheggio) && valori.TryGetValue("CL_Alpha", out double portanza) && portanza != 0.0)
        {
            valori[NomeMargineStatico] = -beccheggio / portanza;
            valori[NomePuntoNeutro] = riferimenti.Polo.X - beccheggio / portanza * riferimenti.Cref;
        }
        return this with { Valori = valori };
    }

    /// <summary>Sotto questo CL la resistenza indotta non si scala piu con la portanza.</summary>
    private const double PortanzaMinima = 0.05;

    /// <summary>
    /// Mette nelle derivate le pendenze con l'incidenza ricavate da due calcoli interi, l'ultimo dei quali e il caso base.
    /// </summary>
    /// <remarks>
    /// Input: valori letti dal .stab, righe (incidenza [gradi], CL, CD, CDi, CMy). Output: CL_Alpha, CMm_Alpha, CMy_Alpha dalla differenza;
    /// CD_Alpha dalla parabola CD = a + k CL^2 per i due punti, tangente nel caso base; CFx_Alpha e CFz_Alpha dalla rotazione di CL e CD
    /// (la corrente gira con l'incidenza). Niente se le righe non sono due o le incidenze coincidono.
    /// </remarks>
    private static void ConDueIncidenze(Dictionary<string, double> valori, List<double[]> righe)
    {
        if (righe.Count != 2 || Math.Abs(righe[0][0] - righe[1][0]) < 1e-3) return;
        (double[] altra, double[] caso) = (righe[0], righe[1]);
        double passo = (altra[0] - caso[0]) * Math.PI / 180.0;
        double portanza = (altra[1] - caso[1]) / passo, beccheggio = (altra[4] - caso[4]) / passo, quadrati = altra[1] * altra[1] - caso[1] * caso[1];
        double resistenza = Math.Abs(quadrati) > 1e-6 ? 2.0 * caso[1] * portanza * (altra[2] - caso[2]) / quadrati : (altra[2] - caso[2]) / passo;
        (double seno, double coseno) = Math.SinCos(caso[0] * Math.PI / 180.0);
        foreach ((string nome, double valore) in new[]
        {
            ("CL_Alpha", portanza), ("CD_Alpha", resistenza), ("CMm_Alpha", beccheggio), ("CMy_Alpha", beccheggio),
            ("CFx_Alpha", resistenza * coseno - portanza * seno - (caso[1] * coseno + caso[2] * seno)),
            ("CFz_Alpha", portanza * coseno + resistenza * seno + (caso[2] * coseno - caso[1] * seno)),
        })
            if (valori.ContainsKey(nome))
                valori[nome] = valore;
        valori[NomeIndotta] = caso[3];
    }

    /// <summary>
    /// Mette nelle derivate le pendenze misurate con passi veri: un calcolo intero per l'incidenza e uno per ogni comando.
    /// </summary>
    /// <remarks>
    /// Input: valori gia letti, righe (passo [gradi], CFx, CFy, CFz, CMx, CMy, CMz) per colonna, con <see cref="CasoBase"/>.
    /// Output: colonna Total dal caso base e, per ogni passo, C_colonna = (C - C base) / passo [1/rad]; i nomi delle pendenze misurate. Niente
    /// senza il caso base.
    /// </remarks>
    private static HashSet<string> ConPassi(Dictionary<string, double> valori, Dictionary<string, double[]> passi)
    {
        HashSet<string> misurate = [];
        if (!passi.TryGetValue(CasoBase, out double[]? caso)) return misurate;
        for (int i = 0; i < ForzeEMomenti.Length; i++)
        {
            valori[$"{ForzeEMomenti[i]}_Total"] = caso[i + 1];
            foreach ((string colonna, double[] spostato) in passi.Where(passo => passo.Value[0] != 0.0))
            {
                valori[$"{ForzeEMomenti[i]}_{colonna}"] = (spostato[i + 1] - caso[i + 1]) / (spostato[0] * Math.PI / 180.0);
                misurate.Add($"{ForzeEMomenti[i]}_{colonna}");
            }
        }
        return misurate;
    }

    #endregion

    #region Forze del caso base, dalle strisce

    /// <summary>
    /// Le stesse derivate con le forze del caso base prese dalle strisce, come le da il .polar.
    /// </summary>
    /// <remarks>
    /// VSPAERO integra le forze in due modi: sulle superfici (.lod, CDi e CDtot del .polar) e nella scia (CDiw e CDwtot del .polar, colonna
    /// Total del .stab). La portanza e la stessa, la resistenza indotta no: sull'MDM a 3.9 gradi CD 0.0213 contro 0.0203. Qui si usa ovunque
    /// la prima, cosi l'assetto trovato, Span Load e la polare parlano della stessa resistenza. I momenti sono gia uguali nei due file;
    /// le derivate restano quelle del .stab.
    /// Input: strisce di tutte le superfici come le stampa VSPAERO, Sref [m2], incidenza e derapata del calcolo [gradi].
    /// Output: cambiano CFx, CFy, CFz, CL, CD, CS nella colonna Total; niente, se VSPAERO non ha stampato aree o forze.
    /// </remarks>
    public DerivateStabilitaVspAero ConStrisce(RisultatoCaricoApertura? carico, double sref, double incidenzaGradi, double derapataGradi)
    {
        if (carico?.Risultante(1.0) is not { } somma) return this;
        Vettore3D forza = somma * (1.0 / sref);
        (double senoAlfa, double cosenoAlfa) = Math.SinCos(incidenzaGradi * Math.PI / 180.0);
        (double senoBeta, double cosenoBeta) = Math.SinCos(derapataGradi * Math.PI / 180.0);
        double lungoCorrente = forza.X * cosenoAlfa + forza.Z * senoAlfa;
        Dictionary<string, double> valori = new(Valori);
        foreach ((string coefficiente, double valore) in new[]
        {
            ("CFx", forza.X), ("CFy", forza.Y), ("CFz", forza.Z), ("CL", forza.Z * cosenoAlfa - forza.X * senoAlfa),
            ("CD", lungoCorrente * cosenoBeta - forza.Y * senoBeta), ("CS", lungoCorrente * senoBeta + forza.Y * cosenoBeta),
        })
            if (valori.ContainsKey($"{coefficiente}_Total"))
                valori[$"{coefficiente}_Total"] = valore;
        return this with { Valori = valori };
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
        return this with { Valori = valori };
    }

    #endregion

    #region Momento della fusoliera

    /// <summary>
    /// Le stesse derivate con il momento della fusoliera, che VSPAERO non calcola.
    /// </summary>
    /// <remarks>
    /// Input: momento della fusoliera, incidenza e derapata del caso base [gradi], riferimenti dei coefficienti.
    /// Output: cambiano beccheggio (CMm, CMy) e imbardata (CMn = -CMz) nelle colonne Total, Alpha e Beta, e di conseguenza il punto
    /// neutro e il margine statico: SM diminuisce di dCm/dalfa della fusoliera diviso CL_alfa, X_np dello stesso per cref.
    /// </remarks>
    public DerivateStabilitaVspAero ConFusoliera(MomentoFusoliera fusoliera, double incidenzaGradi, double derapataGradi, RiferimentiVspAero riferimenti)
    {
        Dictionary<string, double> valori = new(Valori);
        void Somma(string nome, double variazione)
        {
            if (valori.TryGetValue(nome, out double valore))
                valori[nome] = valore + variazione;
        }
        Vettore3D momento = fusoliera.Momento(1.0, incidenzaGradi, derapataGradi);
        double perCorda = 1.0 / (riferimenti.Sref * riferimenti.Cref), perApertura = 1.0 / (riferimenti.Sref * riferimenti.Bref);
        double beccheggio = fusoliera.PendenzaBeccheggio(incidenzaGradi) * perCorda, imbardata = fusoliera.PendenzaImbardata(derapataGradi) * perApertura;
        foreach (string coefficiente in new[] { "CMm", "CMy" })
        {
            Somma($"{coefficiente}_Total", momento.Y * perCorda);
            Somma($"{coefficiente}_Alpha", beccheggio);
        }
        foreach ((string coefficiente, double segno) in new[] { ("CMn", 1.0), ("CMz", -1.0) })
        {
            Somma($"{coefficiente}_Total", segno * momento.Z * perApertura);
            Somma($"{coefficiente}_Beta", segno * imbardata);
        }
        if (Valore("CL", "Alpha") is double portanza && portanza != 0.0)
        {
            Somma(NomeMargineStatico, -beccheggio / portanza);
            Somma(NomePuntoNeutro, -beccheggio / portanza * riferimenti.Cref);
        }
        return this with { Valori = valori };
    }

    #endregion

    #region Lettura dell'uscita dello script

    /// <summary>
    /// Legge le righe "AIRCODE;STAB;nome;valore", "AIRCODE;ALFA;incidenza;CL;CD;CDi;CMy" e "AIRCODE;PASSO;" stampate dallo script.
    /// </summary>
    /// <remarks>
    /// Input: uscita di vspscript. Output: derivate, con quelle rispetto all'incidenza prese dalle due righe ALFA se ci sono, oppure
    /// null se non ci sono ne righe STAB ne righe PASSO. Con le righe PASSO le pendenze con incidenza e comandi sono quelle misurate.
    /// </remarks>
    public static DerivateStabilitaVspAero? Leggi(string uscita)
    {
        Dictionary<string, double> valori = [];
        List<double[]> incidenze = [];
        Dictionary<string, double[]> passi = [];
        foreach (string riga in uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] campi = riga.Split(';');
            if (campi.Length >= 7 && campi[0] == ScrittoreScriptVspAero.Prefisso && campi[1] == "ALFA")
            {
                double[] numeri = [.. campi[2..7].Select(campo => double.TryParse(campo, NumberStyles.Float, CultureInfo.InvariantCulture, out double numero) ? numero : double.NaN)];
                if (numeri.All(double.IsFinite))
                    incidenze.Add(numeri);
                continue;
            }
            if (campi.Length == 4 + ForzeEMomenti.Length && campi[0] == ScrittoreScriptVspAero.Prefisso && campi[1] == "PASSO")
            {
                double[] numeri = [.. campi[3..].Select(campo => double.TryParse(campo, NumberStyles.Float, CultureInfo.InvariantCulture, out double numero) ? numero : double.NaN)];
                if (numeri.All(double.IsFinite))
                    passi[campi[2]] = numeri;
                continue;
            }
            if (campi.Length < 4 || campi[0] != ScrittoreScriptVspAero.Prefisso || campi[1] != "STAB")
                continue;
            if (double.TryParse(campi[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double valore) && double.IsFinite(valore))
                valori[campi[2].Trim()] = valore;
        }

        if (valori.Count > 0)
            ConDueIncidenze(valori, incidenze);
        HashSet<string> misurate = ConPassi(valori, passi);
        return valori.Count == 0 ? null : new DerivateStabilitaVspAero(valori) { Misurate = misurate };
    }

    #endregion
}
