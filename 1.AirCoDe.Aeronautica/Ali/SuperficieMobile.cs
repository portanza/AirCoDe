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
///   CernieraInizio/Fine -> Length_C_Start = 1 - CernieraInizio, Length_C_End = 1 - CernieraFine
///                          (Abs_Rel_Flag = REL, SE_Const_Flag = 0, LE_Flag = 0): OpenVSP vuole la
///                          profondita dal bordo d'uscita; AirCoDe, come il master (foglio 07) e
///                          AirCoDe 1, la posizione della cerniera dal bordo d'entrata
///   RaggioCerniera      -> nessuno: OpenVSP non cambia la forma (il sub-surface "labels part of
///                          it", help SubTab), VSPAERO ruota la zona attorno alla linea di cerniera.
///                          Il raggio serve solo alla geometria Rhino (naso convesso della parte
///                          mobile, incavo concavo della parte fissa).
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
    /* Cerniera all'inizio (lato radice), in frazione della corda locale dal bordo d'entrata. */
    double CernieraInizio,
    /* Cerniera alla fine (lato estremita), in frazione della corda locale dal bordo d'entrata. */
    double CernieraFine,
    /* Raggio del naso attorno alla cerniera, in frazione della corda locale. Solo geometria. */
    double RaggioCerniera,
    /* Deflessione, positiva con il bordo d'uscita in basso. */
    double DeflessioneGradi,
    /* Fessura al centro fra le due meta: profondita dal bordo d'uscita, in frazione della profondita mobile alla radice. Solo geometria. */
    double ProfonditaFessura = 0.5,
    /* Fessura al centro fra le due meta: larghezza totale, in metri. Solo geometria. */
    double LarghezzaFessura = 0.005)
{
    #region Profondita e fine della superficie mobile

    /// <summary>Profondita all'inizio, dal bordo d'uscita (Length_C_Start di OpenVSP).</summary>
    public double ProfonditaInizio => 1.0 - CernieraInizio;

    /// <summary>Profondita alla fine, dal bordo d'uscita (Length_C_End di OpenVSP).</summary>
    public double ProfonditaFine => 1.0 - CernieraFine;

    /// <summary>Fine, lato estremita, in frazione della semiapertura.</summary>
    public double FineApertura => InizioApertura + LarghezzaApertura;

    #endregion

    #region Movimento delle due semiali

    /// <summary>
    /// Vero se le due semiali si muovono in opposizione (alettone).
    /// </summary>
    /// <remarks>In OpenVSP: guadagno +1 su entrambe le copie; altrimenti -1 sulla copia speculare.</remarks>
    public bool Antisimmetrica => Tipo == TipoSuperficieMobile.Aileron;

    /// <summary>
    /// Vero se le due meta sono un pezzo solo: si muovono insieme e arrivano tutte e due al piano di simmetria.
    /// </summary>
    /// <remarks>
    /// Input: la superficie portante. Solo Elevator e Flap, e solo se la radice sta sul piano di simmetria: due
    /// derive, o un'ala che parte dal fianco della fusoliera, hanno due meta staccate.
    /// Fra le due meta resta solo la fessura, dal bordo d'uscita verso la cerniera.
    /// </remarks>
    public bool MetaUnite(DefinizioneAla ala) => ala.RadiceSulPianoDiSimmetria && Math.Abs(ala.RotazioneXGradi) < 1.0
        && Tipo is (TipoSuperficieMobile.Elevator or TipoSuperficieMobile.Flap) && InizioApertura <= 1e-9;

    #endregion

    #region Controllo delle dimensioni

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

        if (CernieraInizio is <= 0.0 or >= 1.0 || CernieraFine is <= 0.0 or >= 1.0)
            problemi.Add($"{quale}: la cerniera deve stare fra 0 e 100% della corda dal bordo d'entrata, estremi esclusi.");

        if (RaggioCerniera < 0.0 || RaggioCerniera >= 0.5 * Math.Min(1.0 - CernieraInizio, 1.0 - CernieraFine))
            problemi.Add($"{quale}: il raggio della cerniera deve essere positivo e minore di meta della profondita della superficie mobile.");

        if (!(ProfonditaFessura is >= 0.0 and <= 1.0))
            problemi.Add($"{quale}: la profondita della fessura al centro deve stare fra 0 e 100% della superficie mobile.");

        if (!(LarghezzaFessura is >= 0.0 and < 1.0))
            problemi.Add($"{quale}: la larghezza della fessura al centro deve stare fra 0 e 1000 mm.");

        if (Math.Abs(DeflessioneGradi) >= 60.0)
            problemi.Add($"{quale}: deflessione di {DeflessioneGradi} gradi fuori dal campo fisico (|d| < 60).");

        return problemi;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString() =>
        $"{Nome} ({Tipo}): {InizioApertura * 100.0:0.#}-{FineApertura * 100.0:0.#}% b/2, cerniera {CernieraInizio * 100.0:0.#}-{CernieraFine * 100.0:0.#}% c dal LE, r {RaggioCerniera * 100.0:0.#}% c, d = {DeflessioneGradi:0.#} deg";
}
