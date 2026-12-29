using System.Globalization;
using System.Text;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Le righe OpenVSP (.vspscript, linguaggio AngelScript) che costruiscono un'ala o una fusoliera, comuni a tutti gli script.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala o della fusoliera e script in costruzione. Gli script interi li scrivono <see cref="ScrittoreScriptVelivolo"/>,
/// il modello da aprire in OpenVSP e <see cref="ScrittoreScriptVspAero"/>, i calcoli. Si eseguono con "vspscript -script file.vspscript"
/// (oppure da OpenVSP: File > Run Script) e usano solo funzioni dell'API documentata:
/// AddGeom, InsertXSec, SetDriverGroup, SetParmVal, ChangeXSecShape, ReadFileAirfoil,
/// WriteVSPFile. Il .vsp3 non si scrive mai a mano: lo salva OpenVSP stesso.
/// Nomi dei parametri verificati su OpenVSP 3.57.1 (esempio Swept_Wing_API e script Wing).
/// </remarks>
public static class ScrittoreScriptVsp
{
    /// <summary>
    /// Inizio delle righe d'errore che gli script di AirCoDe stampano quando non trovano quello che cercano.
    /// </summary>
    /// <remarks>
    /// Superficie mobile con un numero di copie simmetriche diverso dall'atteso, gruppo di comando
    /// non trovato: lo script prosegue (AngelScript non si ferma), ma i risultati non sono quelli
    /// chiesti. Chi legge l'uscita (<see cref="PolareVspAero.Leggi"/>) deve rifiutarla.
    /// </remarks>
    public const string PrefissoErrore = "ERRORE AirCoDe";

    #region Costruzione dell'ala: sezioni, profili, tratti e superfici mobili (riusata dagli script di analisi)

    /// <summary>
    /// Aggiunge allo script le righe che costruiscono l'ala nella variabile AngelScript "ala".
    /// </summary>
    /// <remarks>
    /// Input: script in costruzione, gia dentro main(); ala valida.
    /// Output: nessuno (le righe si aggiungono allo script). Il modello e i calcoli costruiscono
    /// la stessa ala: le regole di traduzione verso OpenVSP stanno in un posto solo (DRY).
    /// Le variabili AngelScript ("ala", "superficie", "mobili", poi "impostazioniVspAero" di
    /// <see cref="AggiungiComandi"/>) hanno nomi fissi: per mettere piu superfici nello stesso
    /// script ognuna va nel suo blocco { } (vedi <see cref="AggiungiBlocco"/>), dove le variabili
    /// nascono e muoiono senza scontrarsi con quelle della superficie successiva.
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

        /* Gli ID dei sub-surface restano nell'array "mobili", nello stesso ordine di Pezzi:
           li usa AggiungiComandi per i gruppi di VSPAERO. */
        script.AppendLine("    array<string> mobili;");
        foreach ((_, TrattoCerniera pezzo, int k, string nome) in Pezzi(ala))
        {
            script.AppendLine("    mobili.push_back( AddSubSurf( ala, SS_CONTROL, 0 ) );");
            script.AppendLine($"    SetSubSurfName( ala, mobili[{k}], {Testo(nome)} );");
            /* Posizione in apertura come frazione dalla radice all'estremita (Eta). */
            script.AppendLine(ParametroMobile(k, "EtaFlag", 1.0));
            script.AppendLine(ParametroMobile(k, "EtaStart", pezzo.InizioApertura));
            script.AppendLine(ParametroMobile(k, "EtaEnd", pezzo.FineApertura));
            /* Profondita dal bordo d'uscita, in frazione della corda locale, diversa fra inizio e
               fine: e 1 - posizione della cerniera dal bordo d'entrata. */
            script.AppendLine(ParametroMobile(k, "LE_Flag", 0.0));
            script.AppendLine($"    SetParmVal( mobili[{k}], \"Abs_Rel_Flag\", \"SS_Control\", REL );");
            script.AppendLine(ParametroMobile(k, "SE_Const_Flag", 0.0));
            script.AppendLine(ParametroMobile(k, "Length_C_Start", pezzo.ProfonditaInizio));
            script.AppendLine(ParametroMobile(k, "Length_C_End", pezzo.ProfonditaFine));
        }
        if (ala.Mobili.Count > 0)
            script.AppendLine("    Update();");

        #endregion
    }

    #endregion

    #region Gruppi di comando VSPAERO delle superfici mobili

    /// <summary>
    /// I sub-surface dell'ala, tutti in fila: superficie mobile, pezzo, posto nell'array "mobili" dello script e nome.
    /// </summary>
    /// <remarks>
    /// Il primo pezzo ha il nome della superficie mobile, gli altri quel nome con "_2", "_3"... (<see cref="TrattiCerniera"/>). Se quel
    /// nome e gia di un'altra superficie mobile si allunga con "_": i gruppi di comando si scelgono per nome esatto.
    /// </remarks>
    private static List<(SuperficieMobile Mobile, TrattoCerniera Pezzo, int Posto, string Nome)> Pezzi(DefinizioneAla ala)
    {
        HashSet<string> usati = new(ala.Mobili.Select(mobile => mobile.Nome), StringComparer.OrdinalIgnoreCase);
        List<(SuperficieMobile, TrattoCerniera, int, string)> pezzi = [];
        foreach (SuperficieMobile mobile in ala.Mobili)
            foreach ((TrattoCerniera pezzo, int i) in TrattiCerniera.Calcola(ala, mobile).Select((pezzo, i) => (pezzo, i)))
            {
                string nome = i == 0 ? mobile.Nome : $"{mobile.Nome}_{i + 1}";
                while (i > 0 && !usati.Add(nome)) nome += "_";
                pezzi.Add((mobile, pezzo, pezzi.Count, nome));
            }
        return pezzi;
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
    ///
    /// Scelta delle superfici: confronto ESATTO con il nome che OpenVSP da a ogni copia,
    /// "&lt;Geom&gt;_Surf&lt;k&gt;_&lt;sub-surface&gt;" (k = 0 la superficie, k = 1 la copia
    /// simmetrica). Formato stampato da GetAvailableCSNameVec con vspscript 3.57.1 (21 dic 2026):
    /// "Ala_Surf0_Equilibratore", "Ala_Surf1_Equilibratore", "Piano Orizz_1_Surf0_Equil sx_A",
    /// "Deriva_Surf0_Timone" (spazi e trattini bassi restano come sono). Cosi un nome contenuto in
    /// un altro ("Flap" in "Flap_Out") non prende la superficie sbagliata. Se le copie trovate
    /// non sono quante ci si aspetta, lo script stampa un errore.
    /// </remarks>
    internal static void AggiungiComandi(StringBuilder script, DefinizioneAla ala)
    {
        if (ala.Mobili.Count == 0)
            return;

        int copie = ala.Simmetrica ? 2 : 1;

        script.AppendLine("    string impostazioniVspAero = FindContainer( \"VSPAEROSettings\", 0 );");
        foreach (var pezzi in Pezzi(ala).GroupBy(voce => voce.Mobile))
        {
            SuperficieMobile mobile = pezzi.Key;
            double guadagnoCopia = mobile.Antisimmetrica ? 1.0 : -1.0;
            int attese = copie * pezzi.Count();
            IEnumerable<string> nomiCopie = pezzi.SelectMany(voce => Enumerable.Range(0, copie).Select(copia => $"disponibili[i] == {Testo($"{ala.Nome}_Surf{copia}_{voce.Nome}")}"));

            script.AppendLine("    {");
            script.AppendLine("        int gruppo = CreateVSPAEROControlSurfaceGroup();");
            script.AppendLine($"        SetVSPAEROControlGroupName( {Testo(mobile.Nome)}, gruppo );");
            /* Le superfici disponibili si scelgono per nome esatto, una per copia simmetrica. */
            script.AppendLine("        array<string> disponibili = GetAvailableCSNameVec( gruppo );");
            script.AppendLine("        array<int> scelte;");
            script.AppendLine("        for ( uint i = 0; i < disponibili.size(); i++ )");
            script.AppendLine($"            if ( {string.Join(" || ", nomiCopie)} ) scelte.push_back( i + 1 );");
            script.AppendLine($"        if ( scelte.size() != {attese} ) Print( {Testo($"{PrefissoErrore}: superficie mobile {mobile.Nome} di {ala.Nome}: trovate ")} + scelte.size() + {Testo($" copie su {attese}.")} );");
            script.AppendLine("        AddSelectedToCSGroup( scelte, gruppo );");
            script.AppendLine("        Update();");
            script.AppendLine("        string nomeGruppo = \"ControlSurfaceGroup_\" + gruppo;");
            foreach ((_, _, int k, _) in pezzi)
            {
                script.AppendLine($"        SetParmVal( FindParm( impostazioniVspAero, \"Surf_\" + mobili[{k}] + \"_0_Gain\", nomeGruppo ), 1 );");
                if (ala.Simmetrica)
                    script.AppendLine($"        SetParmVal( FindParm( impostazioniVspAero, \"Surf_\" + mobili[{k}] + \"_1_Gain\", nomeGruppo ), {Numero(guadagnoCopia)} );");
            }
            script.AppendLine($"        SetParmVal( FindParm( impostazioniVspAero, \"DeflectionAngle\", nomeGruppo ), {Numero(mobile.DeflessioneGradi)} );");
            script.AppendLine("    }");
        }
        script.AppendLine("    Update();");
    }

    #endregion

    #region Blocchi, parametri delle superfici mobili ed errori dello script

    /// <summary>
    /// Aggiunge allo script un blocco { } con le righe scritte da <paramref name="contenuto"/>, rientrate di un livello.
    /// </summary>
    /// <remarks>
    /// Input: script in costruzione, gia dentro main(); azione che scrive il contenuto del blocco
    /// (con il rientro di main, quattro spazi). Output: nessuno. In AngelScript le variabili
    /// dichiarate nel blocco valgono solo li: due superfici costruite in due blocchi possono
    /// usare entrambe la variabile "ala" (regole di visibilita del C++, che AngelScript segue).
    /// </remarks>
    internal static void AggiungiBlocco(StringBuilder script, Action<StringBuilder> contenuto)
    {
        StringBuilder blocco = new();
        contenuto(blocco);

        script.AppendLine("    {");
        foreach (string riga in blocco.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
            script.AppendLine("    " + riga);
        script.AppendLine("    }");
    }

    /// <summary>Riga SetParmVal per il sub-surface k dell'array "mobili", gruppo SS_Control.</summary>
    private static string ParametroMobile(int k, string nome, double valore)
        => $"    SetParmVal( mobili[{k}], \"{nome}\", \"SS_Control\", {Numero(valore)} );";

    /// <summary>Comincia uno script: titolo e apertura di main().</summary>
    /// <remarks>
    /// Input: che cosa e lo script, per esempio "Polare VSPAERO generata". Il testo fa parte della chiave dei calcoli salvati: cambiandolo si
    /// rifanno tutti.
    /// </remarks>
    internal static StringBuilder Comincia(string titolo)
    {
        StringBuilder script = new();
        script.AppendLine($"// {titolo} da AirCoDe: non modificare a mano, rigenerare da Grasshopper.");
        script.AppendLine("void main()");
        script.AppendLine("{");
        return script;
    }

    /// <summary>Finisce uno script: stampa gli errori accumulati dall'API di OpenVSP e chiude main(). Output: il testo.</summary>
    /// <remarks>Senza la stampa degli errori un parametro sbagliato passerebbe in silenzio.</remarks>
    internal static string Finisci(StringBuilder script)
    {
        script.AppendLine("    while ( GetNumTotalErrors() > 0 )");
        script.AppendLine("    {");
        script.AppendLine("        ErrorObj errore = PopLastError();");
        script.AppendLine("        Print( errore.GetErrorString() );");
        script.AppendLine("    }");
        script.AppendLine("}");
        return script.ToString();
    }

    #endregion

    #region Fusoliera (Geom FUSELAGE con sezioni da punti)

    /// <summary>Punti di tassellazione attorno alla sezione (Tess_W): 33 al posto dei 17 predefiniti.</summary>
    /// <remarks>
    /// La superficie bagnata di ParasiteDrag si misura sulla tassellazione: con 16 lati un cerchio
    /// perde lo 0.64% di perimetro (sin(pi/16) / (pi/16)), con 32 lo 0.16%.
    /// </remarks>
    public const int TassellazioneFusoliera = 33;

    /// <summary>
    /// Aggiunge allo script le righe che costruiscono la fusoliera nella variabile AngelScript "fusoliera".
    /// </summary>
    /// <remarks>
    /// Input: script in costruzione, gia dentro main() (di solito in un blocco { }, vedi
    /// <see cref="AggiungiBlocco"/>); fusoliera valida.
    /// Output: nessuno (le righe si aggiungono allo script). Passi, verificati con vspscript 3.57.1
    /// (21 dic 2026, scratchpad fase-b/vsp2):
    /// 1. AddGeom("FUSELAGE"): nasce con 5 sezioni (XSec_0 e XSec_4 punti, tre ellissi);
    ///    InsertXSec dopo la sezione 1 fino a N sezioni, oppure CutXSec fino a N;
    /// 2. OrderPolicy = FUSE_FREE: con il predefinito FUSE_MONOTONIC ogni XLocPercent resta fra
    ///    quelli delle sezioni vicine ancora da spostare (prova: 0.12 chiesto, 0.25 ottenuto);
    /// 3. per ogni sezione: XS_POINT se degenere, altrimenti XS_FILE_FUSE con SetXSecPnts dei punti
    ///    centrati (<see cref="SezioneFusoliera.PuntiPerOpenVsp"/>); XLocPercent = stazione / L,
    ///    YLocPercent e ZLocPercent = centro / L;
    /// 4. Length, posizione del naso (XForm), Tess_W e Density = 0 (gruppo Mass_Props): con il
    ///    predefinito 1 la fusoliera avrebbe una massa di volume in MassProp.
    /// Le variabili "fusoliera", "sezioniFusoliera" e "punti" hanno nomi fissi: una fusoliera per blocco.
    /// </remarks>
    internal static void AggiungiFusoliera(StringBuilder script, DefinizioneFusoliera fusoliera)
    {
        #region Geom e numero di sezioni

        int numeroSezioni = fusoliera.Sezioni.Count;
        script.AppendLine("    string fusoliera = AddGeom( \"FUSELAGE\", \"\" );");
        script.AppendLine($"    SetGeomName( fusoliera, {Testo(fusoliera.Nome)} );");
        script.AppendLine("    SetParmVal( fusoliera, \"OrderPolicy\", \"Design\", FUSE_FREE );");
        script.AppendLine(ParametroDi("fusoliera", "Length", "Design", fusoliera.Lunghezza));

        /* Una FUSELAGE nuova ha 5 sezioni: se ne aggiungono dopo la sezione 1, o se ne tolgono. */
        for (int i = 5; i < numeroSezioni; i++)
            script.AppendLine("    InsertXSec( fusoliera, 1, XS_FILE_FUSE );");
        for (int i = numeroSezioni; i < 5; i++)
            script.AppendLine("    CutXSec( fusoliera, 1 );");
        script.AppendLine("    Update();");
        script.AppendLine("    string sezioniFusoliera = GetXSecSurf( fusoliera, 0 );");

        #endregion

        #region Sezioni

        for (int i = 0; i < numeroSezioni; i++)
        {
            SezioneFusoliera sezione = fusoliera.Sezioni[i];
            Punto2D centro;
            if (sezione.Degenere)
            {
                centro = sezione.Centro;
                script.AppendLine($"    ChangeXSecShape( sezioniFusoliera, {i}, XS_POINT );");
            }
            else
            {
                (centro, IReadOnlyList<Punto2D> punti) = sezione.PuntiPerOpenVsp();
                script.AppendLine($"    ChangeXSecShape( sezioniFusoliera, {i}, XS_FILE_FUSE );");
                script.AppendLine("    {");
                script.AppendLine("    array<vec3d> punti;");
                foreach (Punto2D punto in punti)
                    script.AppendLine($"    punti.push_back( vec3d( {Numero(punto.X)}, {Numero(punto.Y)}, 0 ) );");
                script.AppendLine($"    SetXSecPnts( GetXSec( sezioniFusoliera, {i} ), punti );");
                script.AppendLine("    }");
            }

            /* Posizione della sezione in frazione della lunghezza: stazione e centro del contorno. */
            script.AppendLine(ParametroSezione(i, "XLocPercent", sezione.Stazione / fusoliera.Lunghezza));
            script.AppendLine(ParametroSezione(i, "YLocPercent", centro.X / fusoliera.Lunghezza));
            script.AppendLine(ParametroSezione(i, "ZLocPercent", centro.Y / fusoliera.Lunghezza));
        }
        script.AppendLine("    Update();");

        #endregion

        #region Posizione, tassellazione, massa

        script.AppendLine(ParametroDi("fusoliera", "X_Rel_Location", "XForm", fusoliera.PosizioneNaso.X));
        script.AppendLine(ParametroDi("fusoliera", "Y_Rel_Location", "XForm", fusoliera.PosizioneNaso.Y));
        script.AppendLine(ParametroDi("fusoliera", "Z_Rel_Location", "XForm", fusoliera.PosizioneNaso.Z));
        script.AppendLine(ParametroDi("fusoliera", "Tess_W", "Shape", TassellazioneFusoliera));
        script.AppendLine(ParametroDi("fusoliera", "Density", "Mass_Props", 0.0));
        script.AppendLine("    Update();");

        #endregion
    }

    /// <summary>Riga SetParmVal per un parametro della sezione i della fusoliera (variabile "sezioniFusoliera").</summary>
    private static string ParametroSezione(int i, string nome, double valore)
        => $"    SetParmVal( GetXSecParm( GetXSec( sezioniFusoliera, {i} ), \"{nome}\" ), {Numero(valore)} );";

    #endregion

    #region Righe SetParmVal, numeri e testi in AngelScript

    /// <summary>Una riga SetParmVal sulla variabile "ala"; il numero e scritto con il punto decimale, qualunque sia la lingua di Windows.</summary>
    internal static string Parametro(string nome, string gruppo, double valore) => ParametroDi("ala", nome, gruppo, valore);

    /// <summary>Una riga SetParmVal sul Geom della variabile AngelScript indicata ("ala", "fusoliera").</summary>
    internal static string ParametroDi(string variabile, string nome, string gruppo, double valore)
        => $"    SetParmVal( {variabile}, \"{nome}\", \"{gruppo}\", {Numero(valore)} );";

    /// <summary>Un numero AngelScript: punto decimale e tutte le cifre, qualunque sia la lingua di Windows.</summary>
    internal static string Numero(double valore) => valore.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Una stringa AngelScript fra virgolette. Le barre rovesciate dei percorsi Windows
    /// diventano barre normali (Windows le accetta e in AngelScript "\" e un carattere di escape).
    /// </summary>
    internal static string Testo(string valore)
        => "\"" + valore.Replace('\\', '/').Replace("\"", "\\\"") + "\"";

    #endregion
}
