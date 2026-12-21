namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Che cosa fa una superficie mobile: decide se le due semiali si muovono insieme o in opposizione.
/// </summary>
/// <remarks>Valori in inglese: compaiono cosi nel menu del componente Grasshopper.</remarks>
public enum TipoSuperficieMobile
{
    /* Alettone: le due semiali in opposizione, una scende e l'altra sale. Comando di rollio. */
    Aileron,
    /* Flap: le due semiali insieme, verso il basso; aumentano portanza e resistenza. */
    Flap,
    /* Equilibratore, sul piano orizzontale: le due semiali insieme. Comando di beccheggio. */
    Elevator,
    /* Timone, sulla deriva: superficie singola. Comando d'imbardata. */
    Rudder,
}

/// <summary>
/// Superficie mobile di bordo d'uscita (alettone, flap, equilibratore, timone) su un'ala.
/// </summary>
/// <remarks>
/// Input: posizione e dimensioni in frazione, deflessione in gradi.
/// Output: valore immutabile, parte della <see cref="DefinizioneAla"/>.
///
/// Corrispondenza con OpenVSP 3.57.1 (sub-surface SS_CONTROL, gruppo "SS_Control";
/// verificata sull'help SubTab.html e sullo script VSPAERO_ActuatorDisk_CSGroup):
///   InizioApertura      -> EtaStart (con EtaFlag = 1): frazione dell'apertura della semiala,
///                          misurata lungo la superficie dalla radice (piano di simmetria) all'estremita
///   FineApertura        -> EtaEnd
///   ProfonditaCorda     -> Length_C_Start = Length_C_End (Abs_Rel_Flag = REL, SE_Const_Flag = 1):
///                          frazione della corda locale, dal bordo d'uscita alla cerniera
///   DeflessioneGradi    -> DeflectionAngle del gruppo di comando VSPAERO
///   Tipo                -> guadagno della copia speculare: +1 alettone, -1 flap ed equilibratore
///
/// Convenzione del segno (OpenVSP): deflessione positiva = bordo d'uscita in basso. Per
/// l'alettone vale sulla semiala destra (+Y); la sinistra si muove al contrario.
/// </remarks>
public sealed record SuperficieMobile(
    /* Nome, unico sull'ala: diventa il nome del sub-surface in OpenVSP. */
    string Nome,
    TipoSuperficieMobile Tipo,
    /* Inizio, lato radice, in frazione della semiapertura (0 = piano di simmetria). */
    double InizioApertura,
    /* Larghezza in frazione della semiapertura. */
    double LarghezzaApertura,
    /* Profondita in frazione della corda locale, misurata dal bordo d'uscita. */
    double ProfonditaCorda,
    /* Deflessione, positiva con il bordo d'uscita in basso. */
    double DeflessioneGradi)
{
    /// <summary>Fine, lato estremita, in frazione della semiapertura.</summary>
    public double FineApertura => InizioApertura + LarghezzaApertura;

    /// <summary>
    /// Vero se le due semiali si muovono in opposizione (alettone).
    /// </summary>
    /// <remarks>In OpenVSP: guadagno +1 su entrambe le copie; altrimenti -1 sulla copia speculare.</remarks>
    public bool Antisimmetrica => Tipo == TipoSuperficieMobile.Aileron;

    /// <summary>
    /// Controlla che la superficie stia sull'ala e abbia dimensioni costruibili.
    /// </summary>
    /// <remarks>Output: elenco dei problemi in italiano; vuoto se e valida.</remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        string quale = string.IsNullOrWhiteSpace(Nome) ? "Superficie mobile" : Nome;

        if (string.IsNullOrWhiteSpace(Nome))
            problemi.Add("La superficie mobile deve avere un nome.");

        if (InizioApertura is < 0.0 or >= 1.0)
            problemi.Add($"{quale}: l'inizio deve stare fra 0 e 100% della semiapertura.");

        if (!(LarghezzaApertura > 0.0))
            problemi.Add($"{quale}: la larghezza deve essere maggiore di zero.");
        else if (FineApertura > 1.0 + 1e-9)
            problemi.Add($"{quale}: inizio + larghezza supera l'estremita ({FineApertura * 100.0:0.#}% della semiapertura).");

        if (ProfonditaCorda is <= 0.0 or >= 1.0)
            problemi.Add($"{quale}: la profondita deve stare fra 0 e 100% della corda, estremi esclusi.");

        if (Math.Abs(DeflessioneGradi) >= 60.0)
            problemi.Add($"{quale}: deflessione di {DeflessioneGradi} gradi fuori dal campo fisico (|d| < 60).");

        return problemi;
    }

    /// <inheritdoc />
    public override string ToString() =>
        $"{Nome} ({Tipo}): {InizioApertura * 100.0:0.#}-{FineApertura * 100.0:0.#}% b/2, {ProfonditaCorda * 100.0:0.#}% c, d = {DeflessioneGradi:0.#} deg";
}
