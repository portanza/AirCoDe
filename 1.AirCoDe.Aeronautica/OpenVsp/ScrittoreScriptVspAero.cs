using System.Text;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Scrive lo script OpenVSP che costruisce l'ala, la analizza con VSPAERO e stampa il carico in apertura.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala, condizioni di volo, percorso del .vsp3 di lavoro.
/// Output: testo dello script (.vspscript), da eseguire con <see cref="EsecutoreVspScript"/>.
///
/// Passi dello script, gli stessi degli script di prova di OpenVSP 3.57.1
/// (scripts/TestAnalysisVSPAERO, scripts/Master_VSP_VV_Script, vspaero_ex/Swept_Wing_API):
/// 1. costruisce l'ala (stesse righe di <see cref="ScrittoreScriptVsp"/>) e infittisce le
///    strisce in apertura (SectTess_U di ogni tratto): con il default di OpenVSP sono 5 per
///    semiala, troppo poche per disegnare il carico (prova sull'MDM, 8 dic 2026);
/// 2. salva e rilegge il .vsp3: VSPAERO lavora sui file accanto al modello, e
///    ReadVSPFile fissa il nome del modello;
/// 3. VSPAEROComputeGeometry con l'ala come superficie sottile (vortex lattice, VLM);
/// 4. VSPAEROSweep a un solo alfa, beta e Mach, con Vinf, Rho e Reynolds della condizione
///    di volo, il polo dei momenti (Xcg, Ycg, Zcg, di solito il baricentro) e le grandezze di riferimento
///    (Sref, bref, cref) prese dall'ala stessa (RefFlag = 1, WingID = l'ala);
/// 5. stampa i risultati, una riga per dato, con il prefisso <see cref="Prefisso"/>:
///    "AIRCODE;CL;valore" (CLtot, ultimo valore della storia delle iterazioni) e
///    "AIRCODE;LOAD;Yavg;cl;cdi" per ogni striscia (risultato VSPAERO_Load).
/// Si stampa invece di leggere i file .lod/.history perche i nomi dei campi dell'API
/// (Yavg, cl, cdi, CLtot) sono verificati negli script di OpenVSP, il formato dei file no.
/// </remarks>
public static class ScrittoreScriptVspAero
{
    /// <summary>Prefisso delle righe di risultato: le distingue dal resto della stampa di OpenVSP.</summary>
    public const string Prefisso = "AIRCODE";

    /// <summary>
    /// Genera lo script del calcolo del carico in apertura.
    /// </summary>
    /// <remarks>
    /// Input: ala valida, condizioni di volo, percorso assoluto del .vsp3 di lavoro, numero
    /// di strisce in apertura per semiala (ripartite fra i tratti in proporzione all'apertura).
    /// Output: testo dello script.
    /// </remarks>
    public static string ScriviCaricoApertura(DefinizioneAla ala, CondizioneVolo condizioni, string percorsoVsp3, int strisceSemiala)
    {
        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
            throw new ArgumentException(string.Join(" ", problemi), nameof(ala));

        string vsp3 = ScrittoreScriptVsp.Testo(percorsoVsp3);

        /* Con RefFlag = 1 VSPAERO prende cref = Sref / bref (corda media geometrica): il
           Reynolds si riferisce alla stessa lunghezza. */
        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(ala);
        string reynolds = ScrittoreScriptVsp.Numero(condizioni.Reynolds(caratteristiche.Superficie / caratteristiche.Apertura));

        StringBuilder script = new();
        script.AppendLine("// Calcolo VSPAERO generato da AirCoDe: non modificare a mano, rigenerare da Grasshopper.");
        script.AppendLine("void main()");
        script.AppendLine("{");

        #region 1-2. Ala, salvata e riletta

        ScrittoreScriptVsp.AggiungiAla(script, ala);
        ScrittoreScriptVsp.AggiungiComandi(script, ala);

        int[] puntiTratti = PuntiTassellazione(ala, strisceSemiala);
        for (int i = 0; i < puntiTratti.Length; i++)
            script.AppendLine(ScrittoreScriptVsp.Parametro("SectTess_U", $"XSec_{i + 1}", puntiTratti[i]));
        script.AppendLine("    Update();");

        script.AppendLine($"    WriteVSPFile( {vsp3}, SET_ALL );");
        script.AppendLine("    ClearVSPModel();");
        script.AppendLine($"    ReadVSPFile( {vsp3} );");
        script.AppendLine("    Update();");

        #endregion

        #region 3. Geometria per VSPAERO (superficie sottile, VLM)

        script.AppendLine("    string geometria = \"VSPAEROComputeGeometry\";");
        script.AppendLine("    SetAnalysisInputDefaults( geometria );");
        script.AppendLine("    SetIntAnalysisInput( geometria, \"GeomSet\", {SET_NONE}, 0 );");
        script.AppendLine("    SetIntAnalysisInput( geometria, \"ThinGeomSet\", {SET_ALL}, 0 );");
        script.AppendLine("    ExecAnalysis( geometria );");

        #endregion

        #region 4. Derivate di stabilita (solo in virata) e calcolo a un punto

        /* In virata VSPAERO non accetta p, q, r come ingresso: si calcolano le derivate di stabilita
           (-stab, UnsteadyType = STABILITY_DEFAULT) e si stampano. Va PRIMA del calcolo normale:
           OpenVSP cancella i file di uscita (.polar, .lod, .stab) a ogni esecuzione, e il .polar e il
           carico letti dopo devono essere quelli del caso base. Blocco { } a parte: le variabili
           dello script non si scontrano con quelle del calcolo normale. */
        if (condizioni.InVirata)
        {
            script.AppendLine("    {");
            AggiungiCalcolo(script, ala, condizioni, reynolds, stabilita: true);
            script.AppendLine("    string stab = FindLatestResultsID( \"VSPAERO_Stab\" );");
            script.AppendLine("    array<string> nomiStab = GetAllDataNames( stab );");
            script.AppendLine("    for ( uint i = 0; i < nomiStab.length(); i++ )");
            script.AppendLine("    {");
            script.AppendLine("        if ( GetResultsType( stab, nomiStab[i] ) == DOUBLE_DATA )");
            script.AppendLine("        {");
            script.AppendLine("            array<double> valore = GetDoubleResults( stab, nomiStab[i] );");
            script.AppendLine($"            if ( valore.length() > 0 ) Print( \"{Prefisso};STAB;\" + nomiStab[i] + \";\" + valore[0] );");
            script.AppendLine("        }");
            script.AppendLine("    }");
            script.AppendLine("    }");
        }

        AggiungiCalcolo(script, ala, condizioni, reynolds, stabilita: false);

        #endregion

        #region 5. Stampa dei risultati

        /* CLtot e un vettore: un valore per iterazione della scia; vale l'ultimo. */
        script.AppendLine("    array<string> casi = GetStringResults( risultati, \"ResultsVec\" );");
        script.AppendLine("    array<double> cl = GetDoubleResults( casi[0], \"CLtot\" );");
        script.AppendLine($"    Print( \"{Prefisso};CL;\" + cl[ cl.length() - 1 ] );");

        script.AppendLine("    string carichi = FindLatestResultsID( \"VSPAERO_Load\" );");
        script.AppendLine("    array<double> y = GetDoubleResults( carichi, \"Yavg\" );");
        script.AppendLine("    array<double> clSezione = GetDoubleResults( carichi, \"cl\" );");
        script.AppendLine("    array<double> cdiSezione = GetDoubleResults( carichi, \"cdi\" );");
        script.AppendLine("    for ( uint i = 0; i < y.length(); i++ )");
        script.AppendLine("    {");
        script.AppendLine($"        Print( \"{Prefisso};LOAD;\" + y[i] + \";\" + clSezione[i] + \";\" + cdiSezione[i] );");
        script.AppendLine("    }");

        #endregion

        ScrittoreScriptVsp.AggiungiControlloErrori(script);
        script.AppendLine("}");

        return script.ToString();
    }

    #region Calcolo VSPAERO

    /// <summary>
    /// Imposta ed esegue VSPAEROSweep a un solo alfa, beta e Mach (variabile "calcolo", "risultati").
    /// </summary>
    /// <remarks>
    /// Input: script, ala, condizioni, Reynolds gia formattato, stabilita = true per il calcolo delle
    /// derivate (UnsteadyType = STABILITY_DEFAULT, file .stab). Output: righe aggiunte allo script.
    /// </remarks>
    private static void AggiungiCalcolo(StringBuilder script, DefinizioneAla ala, CondizioneVolo condizioni, string reynolds, bool stabilita)
    {
        string alfa = ScrittoreScriptVsp.Numero(condizioni.IncidenzaGradi);
        string beta = ScrittoreScriptVsp.Numero(condizioni.DerapataGradi);
        string mach = ScrittoreScriptVsp.Numero(condizioni.Mach);
        string vinf = ScrittoreScriptVsp.Numero(condizioni.Corrente.Vinf);
        string rho = ScrittoreScriptVsp.Numero(condizioni.Corrente.Rho);

        script.AppendLine("    string calcolo = \"VSPAEROSweep\";");
        script.AppendLine("    SetAnalysisInputDefaults( calcolo );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"GeomSet\", {SET_NONE}, 0 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"ThinGeomSet\", {SET_ALL}, 0 );");
        /* RefFlag = 1: Sref, bref e cref le calcola OpenVSP dall'ala indicata in WingID. */
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"RefFlag\", {1}, 0 );");
        script.AppendLine($"    array<string> idAla = FindGeomsWithName( {ScrittoreScriptVsp.Testo(ala.Nome)} );");
        script.AppendLine("    SetStringAnalysisInput( calcolo, \"WingID\", idAla, 0 );");
        script.AppendLine($"    array<double> alfa( 1, {alfa} );");
        script.AppendLine("    SetDoubleAnalysisInput( calcolo, \"AlphaStart\", alfa, 0 );");
        script.AppendLine($"    array<double> mach( 1, {mach} );");
        script.AppendLine("    SetDoubleAnalysisInput( calcolo, \"MachStart\", mach, 0 );");
        script.AppendLine($"    array<double> beta( 1, {beta} );");
        script.AppendLine("    SetDoubleAnalysisInput( calcolo, \"BetaStart\", beta, 0 );");
        /* Corrente in SI: i coefficienti non cambiano, ma il Reynolds (stima di CDo) e le
           grandezze dimensionali di VSPAERO si. Nomi dagli ingressi di VSPAEROSweep (3.57.1). */
        script.AppendLine($"    array<double> vinf( 1, {vinf} );");
        script.AppendLine("    SetDoubleAnalysisInput( calcolo, \"Vinf\", vinf, 0 );");
        script.AppendLine($"    array<double> rho( 1, {rho} );");
        script.AppendLine("    SetDoubleAnalysisInput( calcolo, \"Rho\", rho, 0 );");
        /* Polo dei momenti (Xcg, Ycg, Zcg): Cm, Cl e Cn escono attorno a questo punto. */
        AggiungiNumero(script, "Xcg", condizioni.PoloMomenti.X);
        AggiungiNumero(script, "Ycg", condizioni.PoloMomenti.Y);
        AggiungiNumero(script, "Zcg", condizioni.PoloMomenti.Z);
        script.AppendLine($"    array<double> reynolds( 1, {reynolds} );");
        script.AppendLine("    SetDoubleAnalysisInput( calcolo, \"ReCref\", reynolds, 0 );");
        script.AppendLine("    array<int> unPunto( 1, 1 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"AlphaNpts\", unPunto, 0 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"MachNpts\", unPunto, 0 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"BetaNpts\", unPunto, 0 );");
        if (stabilita)
            script.AppendLine("    SetIntAnalysisInput( calcolo, \"UnsteadyType\", {STABILITY_DEFAULT}, 0 );");
        script.AppendLine("    Update();");
        script.AppendLine("    string risultati = ExecAnalysis( calcolo );");
    }

    #endregion

    #region Ingressi

    /// <summary>Imposta un ingresso numerico di VSPAERO con un solo valore.</summary>
    private static void AggiungiNumero(StringBuilder script, string nome, double valore)
    {
        string variabile = "ingresso" + nome;
        script.AppendLine($"    array<double> {variabile}( 1, {ScrittoreScriptVsp.Numero(valore)} );");
        script.AppendLine($"    SetDoubleAnalysisInput( calcolo, \"{nome}\", {variabile}, 0 );");
    }

    #endregion

    #region Strisce in apertura

    /// <summary>
    /// Ripartisce le strisce della semiala fra i tratti, in proporzione all'apertura di ciascuno.
    /// </summary>
    /// <remarks>
    /// Input: ala, strisce volute per semiala. Output: SectTess_U di ogni tratto.
    /// SectTess_U conta i punti di tassellazione del tratto, estremi compresi, quindi le
    /// strisce di un tratto sono SectTess_U - 1 (almeno 2 strisce per tratto).
    /// </remarks>
    private static int[] PuntiTassellazione(DefinizioneAla ala, int strisceSemiala)
    {
        double aperturaTotale = ala.Tratti.Sum(tratto => tratto.Apertura);
        return [.. ala.Tratti.Select(tratto => Math.Max(2, (int)Math.Round(strisceSemiala * tratto.Apertura / aperturaTotale)) + 1)];
    }

    #endregion
}
