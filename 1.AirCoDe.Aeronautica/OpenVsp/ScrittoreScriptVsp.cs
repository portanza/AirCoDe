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

        #region Geom e sezioni

        script.AppendLine("    string ala = AddGeom( \"WING\", \"\" );");
        script.AppendLine($"    SetGeomName( ala, {Testo(ala.Nome)} );");

        /* Un'ala nuova ha due sezioni (XSec_0 e XSec_1), cioe un pannello: se ne
           aggiungono tante quante i pannelli in piu, ciascuna dopo l'ultima. */
        for (int i = 1; i < ala.Pannelli.Count; i++)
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

        #region Radice e pannelli

        /* Twist della radice: sta nel gruppo XSec_0. */
        script.AppendLine(Parametro("Twist", "XSec_0", ala.TwistRadiceGradi));
        script.AppendLine(Parametro("Twist_Location", "XSec_0", ala.PosizioneTwist));

        for (int i = 1; i < ala.NumeroSezioni; i++)
        {
            PannelloAla pannello = ala.Pannelli[i - 1];
            string gruppo = $"XSec_{i}";

            /* I tre parametri che comandano la forma del pannello: apertura e due corde. */
            script.AppendLine($"    SetDriverGroup( ala, {i}, SPAN_WSECT_DRIVER, ROOTC_WSECT_DRIVER, TIPC_WSECT_DRIVER );");
            script.AppendLine(Parametro("Span", gruppo, pannello.Apertura));
            script.AppendLine(Parametro("Root_Chord", gruppo, ala.Corda(i - 1)));
            script.AppendLine(Parametro("Tip_Chord", gruppo, pannello.CordaEstremita));
            script.AppendLine(Parametro("Sweep", gruppo, pannello.FrecciaGradi));
            script.AppendLine(Parametro("Sweep_Location", gruppo, pannello.PosizioneFreccia));
            script.AppendLine(Parametro("Dihedral", gruppo, pannello.DiedroGradi));
            script.AppendLine(Parametro("Twist", gruppo, pannello.TwistEstremitaGradi));
            script.AppendLine(Parametro("Twist_Location", gruppo, ala.PosizioneTwist));

            /* Le sezioni sono collegate: si aggiorna dopo ogni pannello (come negli esempi OpenVSP). */
            script.AppendLine("    Update();");
        }

        #endregion

        #region Posizione e calettamento

        script.AppendLine(Parametro("X_Rel_Location", "XForm", ala.PosizioneRadice.X));
        script.AppendLine(Parametro("Y_Rel_Location", "XForm", ala.PosizioneRadice.Y));
        script.AppendLine(Parametro("Z_Rel_Location", "XForm", ala.PosizioneRadice.Z));
        script.AppendLine(Parametro("Y_Rel_Rotation", "XForm", ala.IncidenzaGradi));
        script.AppendLine("    Update();");

        #endregion

        #region Salvataggio ed errori

        if (!string.IsNullOrWhiteSpace(percorsoVsp3))
            script.AppendLine($"    WriteVSPFile( {Testo(percorsoVsp3)}, SET_ALL );");

        script.AppendLine("    while ( GetNumTotalErrors() > 0 )");
        script.AppendLine("    {");
        script.AppendLine("        ErrorObj errore = PopLastError();");
        script.AppendLine("        Print( errore.GetErrorString() );");
        script.AppendLine("    }");
        script.AppendLine("}");

        #endregion

        return script.ToString();
    }

    #region Appoggio

    /// <summary>Una riga SetParmVal; il numero e scritto con il punto decimale, qualunque sia la lingua di Windows.</summary>
    private static string Parametro(string nome, string gruppo, double valore)
        => $"    SetParmVal( ala, \"{nome}\", \"{gruppo}\", {valore.ToString("R", CultureInfo.InvariantCulture)} );";

    /// <summary>
    /// Una stringa AngelScript fra virgolette. Le barre rovesciate dei percorsi Windows
    /// diventano barre normali (Windows le accetta, e in AngelScript "\" e un carattere di escape).
    /// </summary>
    private static string Testo(string valore)
        => "\"" + valore.Replace('\\', '/').Replace("\"", "\\\"") + "\"";

    #endregion
}
