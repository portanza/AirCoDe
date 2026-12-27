using System.Text;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Scrive lo script OpenVSP che costruisce il velivolo intero e lo salva: superfici portanti, fusoliera e ruote.
/// </summary>
/// <remarks>
/// Input: superfici (la prima e l'ala di riferimento), fusoliera con le sue ruote e corrente, facoltative; percorso del .vsp3.
/// Output: testo dello script, da eseguire con vspscript. Le forme sono le stesse di VSPAERO Polar (<see cref="ScrittoreScriptVsp"/>, stessa
/// tassellazione), quindi Parasite Drag aperto a mano in OpenVSP da lo stesso CD0 della polare.
/// </remarks>
public static class ScrittoreScriptVelivolo
{
    #region Script del velivolo

    /// <summary>Insieme di OpenVSP con cio che da attrito: tutto meno le ruote, che contano come area di resistenza. E il primo libero.</summary>
    private const string InsiemeResistenza = "SET_FIRST_USER", NomeInsieme = "Parasite Drag";

    /// <summary>Scrive lo script completo.</summary>
    /// <remarks>
    /// Input: come nel remarks della classe; percorsoVsp3 null = lo script non salva. Solleva ArgumentException con i problemi in italiano se i
    /// dati non sono validi. Il modello salvato ha gia pronte le impostazioni di Parasite Drag: unita SI, Sref, insieme senza le ruote disegnate e,
    /// con la corrente, velocita e aria.
    /// </remarks>
    public static string Scrivi(IReadOnlyList<DefinizioneAla> superfici, DefinizioneFusoliera? fusoliera, CorrenteAsintotica? corrente, string? percorsoVsp3)
    {
        List<string> problemi = [.. ScrittoreScriptVspAero.ControllaSuperfici(superfici), .. ScrittoreScriptVspAero.ControllaFusoliera(superfici, fusoliera)];
        if (problemi.Count > 0)
            throw new ArgumentException(string.Join(" ", problemi));

        StringBuilder script = new();
        script.AppendLine("// Velivolo generato da AirCoDe: non modificare a mano, rigenerare da Grasshopper.");
        script.AppendLine("void main()");
        script.AppendLine("{");

        foreach (DefinizioneAla superficie in superfici)
            ScrittoreScriptVspAero.AggiungiSuperficie(script, superficie, ScrittoreScriptVspAero.StrisceSemialaPolare);
        if (fusoliera is not null)
            ScrittoreScriptVsp.AggiungiBlocco(script, blocco => ScrittoreScriptVsp.AggiungiFusoliera(blocco, fusoliera));

        #region Insieme per la resistenza, poi le ruote, che ne restano fuori: un ellissoide, solo per vederle

        script.AppendLine($"    SetSetName( {InsiemeResistenza}, {ScrittoreScriptVsp.Testo(NomeInsieme)} );");
        script.AppendLine("    array<string> @conAttrito = FindGeoms();");
        script.AppendLine($"    for ( uint i = 0; i < conAttrito.size(); i++ ) SetSetFlag( conAttrito[i], {InsiemeResistenza}, true );");
        foreach (RuotaEsposta ruota in fusoliera?.Ruote ?? [])
            ScrittoreScriptVsp.AggiungiBlocco(script, blocco =>
            {
                blocco.AppendLine("    string ruota = AddGeom( \"ELLIPSOID\", \"\" );");
                blocco.AppendLine($"    SetGeomName( ruota, {ScrittoreScriptVsp.Testo(ruota.Nome)} );");
                foreach ((string nome, string gruppo, double valore) in new[]
                {
                    ("A_Radius", "Design", 0.5 * ruota.Diametro), ("B_Radius", "Design", 0.5 * ruota.Larghezza), ("C_Radius", "Design", 0.5 * ruota.Diametro),
                    ("X_Rel_Location", "XForm", ruota.Centro.X), ("Y_Rel_Location", "XForm", ruota.Centro.Y), ("Z_Rel_Location", "XForm", ruota.Centro.Z),
                    ("Density", "Mass_Props", 0.0),
                })
                    blocco.AppendLine(ScrittoreScriptVsp.ParametroDi("ruota", nome, gruppo, valore));
                blocco.AppendLine($"    SetSetFlag( ruota, {InsiemeResistenza}, false );");
            });
        AggiungiRuote(script, fusoliera);

        #endregion

        #region Impostazioni di Parasite Drag, salvataggio, errori

        script.AppendLine("    string impostazioni = FindContainer( \"ParasiteDragSettings\", 0 );");
        foreach (ImpostazioneParassita voce in CondizioneParassita(corrente, CaratteristicheAla.Calcola(superfici[0]).Superficie))
        {
            script.AppendLine($"    SetParmVal( FindParm( impostazioni, \"{voce.NelModello}\", \"ParasiteDrag\" ), {voce.Valore} );");
            /* Cambiando unita OpenVSP converte i valori che ha gia: si aggiorna subito, prima di scrivere i nuovi. */
            if (voce.NelModello.Contains("Unit")) script.AppendLine("    Update();");
        }
        script.AppendLine($"    SetParmVal( FindParm( impostazioni, \"Set\", \"ParasiteDrag\" ), {InsiemeResistenza} );");
        script.AppendLine("    Update();");

        if (!string.IsNullOrWhiteSpace(percorsoVsp3))
            script.AppendLine($"    WriteVSPFile( {ScrittoreScriptVsp.Testo(percorsoVsp3)}, SET_ALL );");
        ScrittoreScriptVsp.AggiungiControlloErrori(script);
        script.AppendLine("}");

        #endregion

        return script.ToString();
    }

    #endregion

    #region Parti comuni con la polare: ruote e condizioni di Parasite Drag

    /// <summary>
    /// Aggiunge la resistenza delle ruote come "excrescence" di OpenVSP: un'area di resistenza che Parasite Drag somma al totale.
    /// </summary>
    /// <remarks>
    /// EXCRESCENCE_DRAGAREA: CD = valore / Sref, nella stessa unita di Sref. Prova con vspscript 3.57.1 (27 dic 2026): 0.01 m2 su 15.769 m2
    /// aumentano Total_CD_Total di 0.000634, e la voce resta nel .vsp3 salvato.
    /// </remarks>
    internal static void AggiungiRuote(StringBuilder script, DefinizioneFusoliera? fusoliera)
    {
        foreach (RuotaEsposta ruota in fusoliera?.Ruote ?? [])
            script.AppendLine($"    AddExcrescence( {ScrittoreScriptVsp.Testo(ruota.Nome)}, EXCRESCENCE_DRAGAREA, {ScrittoreScriptVsp.Numero(ruota.AreaResistenza)} );");
    }

    /// <summary>Un'impostazione di Parasite Drag: il nome fra gli ingressi dell'analisi, quello del parametro nel modello, il valore in AngelScript.</summary>
    internal readonly record struct ImpostazioneParassita(bool Intera, string NellAnalisi, string NelModello, string Valore);

    /// <summary>
    /// Unita SI, aria, velocita e superficie di riferimento per Parasite Drag.
    /// </summary>
    /// <remarks>
    /// I predefiniti sono imperiali e in quota (prova con PrintAnalysisInputs su OpenVSP 3.57.1, 21 dic 2026): LengthUnit 4 (piedi), Vinf 500,
    /// Altitude 20000. Si danno quindi tutti, prima le unita.
    /// Atmosfera: con la quota nota (corrente dall'ISA, Altitude del Wind Frame) atmosfera standard US 1976 (uguale all'ISA sotto gli 11 km);
    /// senza quota, o con una Rho data a mano diversa da quella della quota, ATMOS_TYPE_MANUAL_R_T con la Rho della corrente e la temperatura
    /// che da la sua velocita del suono, T = a^2 / (gamma R), gamma 1.4, R 287.05287 J/(kg K).
    /// Senza corrente: solo unita e superficie di riferimento.
    /// </remarks>
    internal static IReadOnlyList<ImpostazioneParassita> CondizioneParassita(CorrenteAsintotica? corrente, double sref)
    {
        List<ImpostazioneParassita> voci =
        [
            new(true, "LengthUnit", "LengthUnit", "LEN_M"),
            new(true, "VelocityUnit", "VinfUnitType", "V_UNIT_M_S"),
            new(true, "TempUnit", "TempUnit", "TEMP_UNIT_K"),
            new(true, "PresUnit", "PresUnit", "PRES_UNIT_PA"),
            new(true, "AltLengthUnit", "AltLengthUnit", "PD_UNITS_METRIC"),
        ];
        if (corrente is not null)
            voci.AddRange(Aria(corrente));
        voci.AddRange([new(true, "RefFlag", "RefFlag", "MANUAL_REF"), Numero("Sref", "Sref", sref)]);
        return voci;
    }

    /// <summary>Velocita, densita e temperatura della corrente, come le vuole Parasite Drag.</summary>
    private static List<ImpostazioneParassita> Aria(CorrenteAsintotica corrente)
    {
        List<ImpostazioneParassita> voci = [Numero("Vinf", "Vinf", corrente.Vinf)];
        /* L'atmosfera standard di OpenVSP ha la densita della quota: con una Rho data a mano, che prevale sulla quota, si passano Rho e la
           temperatura della quota. */
        if (corrente.Quota is double quota && Math.Abs(corrente.Rho / AtmosferaIsa.Da(quota).Densita - 1.0) < 1e-6)
            voci.AddRange([new(true, "FreestreamPropChoice", "FreestreamType", "ATMOS_TYPE_US_STANDARD_1976"), Numero("Altitude", "Alt", quota), new(false, "DeltaTemp", "DeltaTemp", "0.0")]);
        else
            voci.AddRange([new(true, "FreestreamPropChoice", "FreestreamType", "ATMOS_TYPE_MANUAL_R_T"), new(false, "Altitude", "Alt", "0.0"), Numero("Density", "Density", corrente.Rho),
                Numero("Temperature", "Temp", corrente.VelocitaSuono * corrente.VelocitaSuono / (1.4 * 287.05287))]);
        return voci;
    }

    private static ImpostazioneParassita Numero(string nellAnalisi, string nelModello, double valore) => new(false, nellAnalisi, nelModello, ScrittoreScriptVsp.Numero(valore));

    #endregion
}
