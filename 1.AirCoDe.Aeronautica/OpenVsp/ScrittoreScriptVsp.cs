using System.Globalization;
using System.Text;
using AirCoDe.Aeronautica.Ali;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Scrive lo script OpenVSP (.vspscript, linguaggio AngelScript) che costruisce un'ala.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala e percorso del file .vsp3 che lo script dovra salvare.
/// Output: il testo dello script. Lo script si esegue con "vspscript -script file.vspscript"
/// (oppure da OpenVSP: File > Run Script) e usa solo funzioni dell'API documentata:
/// AddGeom, InsertXSec, SetDriverGroup, SetParmVal, ChangeXSecShape, ReadFileAirfoil,
/// WriteVSPFile. Il .vsp3 non si scrive mai a mano: lo salva OpenVSP stesso.
/// Nomi dei parametri verificati su OpenVSP 3.57.1 (esempio Swept_Wing_API e script Wing).
/// </remarks>
public static class ScrittoreScriptVsp
{
    /// <summary>
    /// Genera lo script completo.
    /// </summary>
    /// <remarks>
    /// Input: ala valida e percorso del .vsp3 da salvare (null = lo script non salva).
    /// Output: testo dello script, pronto da scrivere su file.
    /// </remarks>
    public static string Scrivi(DefinizioneAla ala, string? percorsoVsp3)
    {
        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
            throw new ArgumentException(string.Join(" ", problemi), nameof(ala));

        StringBuilder script = new();
        script.AppendLine("// Ala generata da AirCoDe: non modificare a mano, rigenerare da Grasshopper.");
        script.AppendLine("void main()");
        script.AppendLine("{");

        AggiungiAla(script, ala);
        AggiungiComandi(script, ala);

        #region Salvataggio ed errori

        if (!string.IsNullOrWhiteSpace(percorsoVsp3))
            script.AppendLine($"    WriteVSPFile( {Testo(percorsoVsp3)}, SET_ALL );");

        AggiungiControlloErrori(script);
        script.AppendLine("}");

        #endregion

        return script.ToString();
    }

    #region Ala (riusata anche dagli script di analisi)

    /// <summary>
    /// Aggiunge allo script le righe che costruiscono l'ala nella variabile AngelScript "ala".
    /// </summary>
    /// <remarks>
    /// Input: script in costruzione, gia dentro main(); ala valida.
    /// Output: nessuno (le righe si aggiungono allo script). Separata da <see cref="Scrivi"/>
    /// perche anche <see cref="ScrittoreScriptVspAero"/> deve costruire la stessa ala:
    /// cosi le regole di traduzione verso OpenVSP stanno in un posto solo (DRY).
    /// </remarks>
    internal static void AggiungiAla(StringBuilder script, DefinizioneAla ala)
    {
        #region Geom e sezioni

        script.AppendLine("    string ala = AddGeom( \"WING\", \"\" );");
        script.AppendLine($"    SetGeomName( ala, {Testo(ala.Nome)} );");

        /* Un'ala nuova ha due sezioni (XSec_0 e XSec_1), cioe un tratto: se ne
           aggiungono tante quante i tratti in piu, ciascuna dopo l'ultima. */
        for (int i = 1; i < ala.Tratti.Count; i++)
            script.AppendLine($"    InsertXSec( ala, {i}, XS_FOUR_SERIES );");

        script.AppendLine("    Update();");

        #endregion

        #region Opzioni dell'ala: profili verticali, twist e diedro assoluti, simmetria

        script.AppendLine(Parametro("RotateAirfoilMatchDideralFlag", "WingGeom", 0.0));
        script.AppendLine(Parametro("RelativeTwistFlag", "WingGeom", 0.0));
        script.AppendLine(Parametro("RelativeDihedralFlag", "WingGeom", 0.0));
        /* Sym_Planar_Flag e una maschera di bit: 2 = SYM_XZ. */
        script.AppendLine(Parametro("Sym_Planar_Flag", "Sym", ala.Simmetrica ? 2.0 : 0.0));

        #endregion

        #region Profili da file

        script.AppendLine("    string superficie = GetXSecSurf( ala, 0 );");
        for (int i = 0; i < ala.NumeroSezioni; i++)
        {
            string? profilo = ala.Profilo(i);
            if (string.IsNullOrWhiteSpace(profilo))
                continue;

            script.AppendLine($"    ChangeXSecShape( superficie, {i}, XS_FILE_AIRFOIL );");
            script.AppendLine($"    ReadFileAirfoil( GetXSec( superficie, {i} ), {Testo(profilo)} );");
        }
        script.AppendLine("    Update();");

        #endregion

        #region Radice e tratti

        /* Twist della radice: sta nel gruppo XSec_0. */
        script.AppendLine(Parametro("Twist", "XSec_0", ala.TwistRadiceGradi));
        script.AppendLine(Parametro("Twist_Location", "XSec_0", ala.PosizioneTwist));

        for (int i = 1; i < ala.NumeroSezioni; i++)
        {
            TrattoAla tratto = ala.Tratti[i - 1];
            string gruppo = $"XSec_{i}";

            /* I tre parametri che comandano la forma del tratto: apertura e due corde. */
            script.AppendLine($"    SetDriverGroup( ala, {i}, SPAN_WSECT_DRIVER, ROOTC_WSECT_DRIVER, TIPC_WSECT_DRIVER );");
            script.AppendLine(Parametro("Span", gruppo, tratto.Apertura));
            script.AppendLine(Parametro("Root_Chord", gruppo, ala.Corda(i - 1)));
            script.AppendLine(Parametro("Tip_Chord", gruppo, tratto.CordaEstremita));
            script.AppendLine(Parametro("Sweep", gruppo, tratto.FrecciaGradi));
            script.AppendLine(Parametro("Sweep_Location", gruppo, tratto.PosizioneFreccia));
            script.AppendLine(Parametro("Dihedral", gruppo, tratto.DiedroGradi));
            script.AppendLine(Parametro("Twist", gruppo, tratto.TwistEstremitaGradi));
            script.AppendLine(Parametro("Twist_Location", gruppo, ala.PosizioneTwist));

            /* Le sezioni sono collegate: si aggiorna dopo ogni tratto (come negli esempi OpenVSP). */
            script.AppendLine("    Update();");
        }

        #endregion

        #region Posizione e calettamento

        script.AppendLine(Parametro("X_Rel_Location", "XForm", ala.PosizioneRadice.X));
        script.AppendLine(Parametro("Y_Rel_Location", "XForm", ala.PosizioneRadice.Y));
        script.AppendLine(Parametro("Z_Rel_Location", "XForm", ala.PosizioneRadice.Z));
        script.AppendLine(Parametro("Y_Rel_Rotation", "XForm", ala.IncidenzaGradi));
        /* 90 per la deriva: e cosi che OpenVSP fa un piano verticale (APITestSuiteVSPAERO). */
        script.AppendLine(Parametro("X_Rel_Rotation", "XForm", ala.RotazioneXGradi));
        script.AppendLine("    Update();");

        #endregion

        #region Superfici mobili (sub-surface SS_CONTROL)

        /* Gli ID dei sub-surface restano nell'array "mobili", nello stesso ordine di ala.Mobili:
           li usa AggiungiComandi per i gruppi di VSPAERO. */
        script.AppendLine("    array<string> mobili;");
        for (int k = 0; k < ala.Mobili.Count; k++)
        {
            SuperficieMobile mobile = ala.Mobili[k];
            script.AppendLine("    mobili.push_back( AddSubSurf( ala, SS_CONTROL, 0 ) );");
            script.AppendLine($"    SetSubSurfName( ala, mobili[{k}], {Testo(mobile.Nome)} );");
            /* Posizione in apertura come frazione dalla radice all'estremita (Eta). */
            script.AppendLine(ParametroMobile(k, "EtaFlag", 1.0));
            script.AppendLine(ParametroMobile(k, "EtaStart", mobile.InizioApertura));
            script.AppendLine(ParametroMobile(k, "EtaEnd", mobile.FineApertura));
            /* Profondita costante, in frazione della corda locale, dal bordo d'uscita. */
            script.AppendLine(ParametroMobile(k, "LE_Flag", 0.0));
            script.AppendLine($"    SetParmVal( mobili[{k}], \"Abs_Rel_Flag\", \"SS_Control\", REL );");
            script.AppendLine(ParametroMobile(k, "SE_Const_Flag", 1.0));
            script.AppendLine(ParametroMobile(k, "Length_C_Start", mobile.ProfonditaCorda));
            script.AppendLine(ParametroMobile(k, "Length_C_End", mobile.ProfonditaCorda));
        }
        if (ala.Mobili.Count > 0)
            script.AppendLine("    Update();");

        #endregion
    }

    /// <summary>
    /// Aggiunge un gruppo di comando VSPAERO per ogni superficie mobile, con la sua deflessione.
    /// </summary>
    /// <remarks>
    /// Input: script in costruzione, dopo <see cref="AggiungiAla"/> (che riempie l'array "mobili").
    /// Output: nessuno. Ricetta dello script ufficiale VSPAERO_ActuatorDisk_CSGroup di OpenVSP
    /// 3.57.1: CreateVSPAEROControlSurfaceGroup, AddSelectedToCSGroup (indici da 1), poi
    /// guadagni e DeflectionAngle nel contenitore "VSPAEROSettings". Ogni copia simmetrica e una
    /// superficie a se: guadagno +1 su entrambe = alettone; -1 sulla copia = flap/equilibratore.
    /// Va chiamata prima di WriteVSPFile, cosi i gruppi restano salvati nel .vsp3.
    /// </remarks>
    internal static void AggiungiComandi(StringBuilder script, DefinizioneAla ala)
    {
        if (ala.Mobili.Count == 0)
            return;

        script.AppendLine("    string impostazioniVspAero = FindContainer( \"VSPAEROSettings\", 0 );");
        for (int k = 0; k < ala.Mobili.Count; k++)
        {
            SuperficieMobile mobile = ala.Mobili[k];
            double guadagnoCopia = mobile.Antisimmetrica ? 1.0 : -1.0;

            script.AppendLine("    {");
            script.AppendLine("        int gruppo = CreateVSPAEROControlSurfaceGroup();");
            script.AppendLine($"        SetVSPAEROControlGroupName( {Testo(mobile.Nome)}, gruppo );");
            /* Le superfici disponibili si scelgono per nome: le due copie simmetriche portano lo stesso. */
            script.AppendLine("        array<string> disponibili = GetAvailableCSNameVec( gruppo );");
            script.AppendLine("        array<int> scelte;");
            script.AppendLine("        for ( uint i = 0; i < disponibili.size(); i++ )");
            script.AppendLine($"            if ( disponibili[i].findFirst( {Testo(mobile.Nome)} ) >= 0 ) scelte.push_back( i + 1 );");
            script.AppendLine("        AddSelectedToCSGroup( scelte, gruppo );");
            script.AppendLine("        Update();");
            script.AppendLine("        string nomeGruppo = \"ControlSurfaceGroup_\" + gruppo;");
            script.AppendLine($"        SetParmVal( FindParm( impostazioniVspAero, \"Surf_\" + mobili[{k}] + \"_0_Gain\", nomeGruppo ), 1 );");
            if (ala.Simmetrica)
                script.AppendLine($"        SetParmVal( FindParm( impostazioniVspAero, \"Surf_\" + mobili[{k}] + \"_1_Gain\", nomeGruppo ), {Numero(guadagnoCopia)} );");
            script.AppendLine($"        SetParmVal( FindParm( impostazioniVspAero, \"DeflectionAngle\", nomeGruppo ), {Numero(mobile.DeflessioneGradi)} );");
            script.AppendLine("    }");
        }
        script.AppendLine("    Update();");
    }

    /// <summary>Riga SetParmVal per il sub-surface k dell'array "mobili", gruppo SS_Control.</summary>
    private static string ParametroMobile(int k, string nome, double valore)
        => $"    SetParmVal( mobili[{k}], \"{nome}\", \"SS_Control\", {Numero(valore)} );";

    /// <summary>
    /// Aggiunge il ciclo che stampa gli errori accumulati dall'API di OpenVSP.
    /// </summary>
    /// <remarks>Senza questo ciclo un parametro sbagliato passerebbe in silenzio.</remarks>
    internal static void AggiungiControlloErrori(StringBuilder script)
    {
        script.AppendLine("    while ( GetNumTotalErrors() > 0 )");
        script.AppendLine("    {");
        script.AppendLine("        ErrorObj errore = PopLastError();");
        script.AppendLine("        Print( errore.GetErrorString() );");
        script.AppendLine("    }");
    }

    #endregion

    #region Appoggio

    /// <summary>Una riga SetParmVal sulla variabile "ala"; il numero e scritto con il punto decimale, qualunque sia la lingua di Windows.</summary>
    internal static string Parametro(string nome, string gruppo, double valore)
        => $"    SetParmVal( ala, \"{nome}\", \"{gruppo}\", {Numero(valore)} );";

    /// <summary>Un numero AngelScript: punto decimale e tutte le cifre, qualunque sia la lingua di Windows.</summary>
    internal static string Numero(double valore) => valore.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Una stringa AngelScript fra virgolette. Le barre rovesciate dei percorsi Windows
    /// diventano barre normali (Windows le accetta, e in AngelScript "\" e un carattere di escape).
    /// </summary>
    internal static string Testo(string valore)
        => "\"" + valore.Replace('\\', '/').Replace("\"", "\\\"") + "\"";

    #endregion
}
