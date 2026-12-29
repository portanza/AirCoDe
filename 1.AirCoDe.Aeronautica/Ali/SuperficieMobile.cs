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
    /* Timone, sulla deriva: superficie singola; con due derive, i due timoni dallo stesso lato. Comando d'imbardata. */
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
///   CernieraInizio/Fine -> Length_C_Start = 1 - CernieraInizio, Length_C_End = 1 - CernieraInFondo
///                          (Abs_Rel_Flag = REL, SE_Const_Flag = 0, LE_Flag = 0): OpenVSP vuole la
///                          profondita dal bordo d'uscita; AirCoDe, come il master (foglio 07) e
///                          AirCoDe 1, la posizione della cerniera dal bordo d'entrata
///   RaggioCerniera      -> nessuno: OpenVSP non cambia la forma (il sub-surface "labels part of
///                          it", help SubTab), VSPAERO ruota la zona attorno alla linea di cerniera.
///                          Il raggio serve solo alla geometria Rhino (naso convesso della parte
///                          mobile, incavo concavo della parte fissa).
///   DeflessioneGradi    -> DeflectionAngle del gruppo di comando VSPAERO
///   AltezzaCorno        -> un sub-surface in piu, profondo quasi tutta la corda, nello stesso gruppo (<see cref="TrattiCerniera"/>)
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
    /* Cerniera alla sua fine (FineCerniera, lato estremita) o, se la superficie entra nell'elemento di punta, alla centina dove la punta comincia,
       in frazione della corda locale dal bordo d'entrata. */
    double CernieraFine,
    /* Raggio del naso attorno alla cerniera, in frazione della corda locale. Solo geometria. */
    double RaggioCerniera,
    /* Deflessione, positiva con il bordo d'uscita in basso. */
    double DeflessioneGradi,
    /* Fessura al centro fra le due meta: profondita dal bordo d'uscita, in frazione della profondita mobile alla radice. Solo geometria. */
    double ProfonditaFessura = 0.5,
    /* Fessura al centro fra le due meta: larghezza totale, in metri. Solo geometria. */
    double LarghezzaFessura = 0.005,
    /* Luce fra parte mobile e parte fissa, attorno al naso e ai fianchi, in metri. Solo geometria. */
    double Luce = 0.002,
    /* Corsa del comando, uguale nei due versi, in gradi: dice se il comando basta per l'equilibrio. */
    double DeflessioneMassimaGradi = 25.0,
    /* La punta gira con il comando: la cerniera si ferma alla centina dove comincia l'elemento di punta, che ruota tutto intero (compensazione a corno). */
    bool PuntaMobile = false,
    /* Altezza della punta che gira, in frazione della semiapertura. La mette DefinizioneAla.Mobili, che conosce gli elementi dell'ala; 0 = niente corno. */
    double AltezzaCorno = 0.0,
    /* Dove arriva la cerniera a FineCerniera, prolungata dritta nell'elemento di punta, in frazione di corda. La mette DefinizioneAla.Mobili; null = CernieraFine. */
    double? CernieraProlungata = null)
{
    #region Profondita e fine della superficie mobile

    /// <summary>Profondita all'inizio, dal bordo d'uscita (Length_C_Start di OpenVSP).</summary>
    public double ProfonditaInizio => 1.0 - CernieraInizio;

    /// <summary>Profondita alla fine, dal bordo d'uscita (Length_C_End di OpenVSP).</summary>
    public double ProfonditaFine => 1.0 - CernieraInFondo;

    /// <summary>Cerniera dove finisce davvero (<see cref="FineCerniera"/>), in frazione della corda locale dal bordo d'entrata.</summary>
    public double CernieraInFondo => CernieraProlungata ?? CernieraFine;

    /// <summary>Fine, lato estremita, in frazione della semiapertura.</summary>
    public double FineApertura => InizioApertura + LarghezzaApertura;

    #endregion

    #region Compensazione a corno

    /// <summary>
    /// Vero se in punta si muove tutta la corda con la superficie mobile.
    /// </summary>
    /// <remarks>
    /// Con PuntaMobile e l'elemento di punta intero, un timone a L rovesciata. Senza PuntaMobile e solo l'ultima parte di una punta che va cosi
    /// indietro da stare tutta dietro la cerniera (<see cref="TrattiCerniera.AltezzaOltreCerniera"/>).
    /// La parte davanti alla cerniera, spinta dall'aria, aiuta il pilota: e la compensazione aerodinamica a corno. Offre anche il posto,
    /// lontano davanti alla cerniera, per i pesi di equilibramento contro il flutter.
    /// </remarks>
    public bool HaCorno => AltezzaCorno > 0.0;

    /// <summary>Dove finisce la cerniera, in frazione della semiapertura: alla fine della superficie mobile o, con il corno, dove comincia la punta che gira.</summary>
    public double FineCerniera => FineApertura - AltezzaCorno;

    #endregion

    #region Movimento delle due semiali

    /// <summary>
    /// Vero se le due meta non sono una lo specchio dell'altra: gli alettoni (uno giu e uno su) e i timoni di due derive, tutti e due dallo stesso lato.
    /// </summary>
    /// <remarks>In OpenVSP: guadagno +1 su entrambe le copie; altrimenti -1 sulla copia speculare.</remarks>
    public bool Antisimmetrica => Tipo is TipoSuperficieMobile.Aileron or TipoSuperficieMobile.Rudder;

    /// <summary>
    /// Vero se le due meta sono un pezzo solo: si muovono insieme e arrivano tutte e due al piano di simmetria.
    /// </summary>
    /// <remarks>
    /// Input: la superficie portante. Solo Elevator e Flap e solo se la radice sta sul piano di simmetria: due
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

        else if (CernieraInFondo is not (>= TrattiCerniera.VicinoAlBordo and < 0.95))
            problemi.Add($"{quale}: la cerniera va dritta oltre la centina dove comincia la punta. In fondo cade al {CernieraInFondo * 100.0:0}% della corda, troppo vicino al bordo. Accendi Moving Tip, cambia Hinge End o la freccia della punta.");

        if (RaggioCerniera < 0.0 || RaggioCerniera >= 0.5 * Math.Min(ProfonditaInizio, ProfonditaFine))
            problemi.Add($"{quale}: il raggio della cerniera deve essere positivo e minore di meta della profondita della superficie mobile.");

        if (PuntaMobile)
        {
            if (FineApertura < 1.0 - 1e-6)
                problemi.Add($"{quale}: per muovere tutta la punta la superficie mobile deve arrivare al 100% della semiapertura.");
            if (HaCorno && FineCerniera <= InizioApertura + 1e-3)
                problemi.Add($"{quale}: la superficie mobile deve cominciare prima dell'elemento di punta, se no non ha dove incernierarsi.");
        }
        if (HaCorno && RaggioCerniera <= 1e-9)
            problemi.Add($"{quale}: dove la punta si muove tutta serve il naso rotondo, cioe Hinge Radius maggiore di zero.");

        if (!(ProfonditaFessura is >= 0.0 and <= 1.0))
            problemi.Add($"{quale}: la profondita della fessura al centro deve stare fra 0 e 100% della superficie mobile.");

        if (!(LarghezzaFessura is >= 0.0 and < 1.0))
            problemi.Add($"{quale}: la larghezza della fessura al centro deve stare fra 0 e 1000 mm.");

        if (!(Luce is >= 1e-4 and <= 0.05))
            problemi.Add($"{quale}: la luce deve stare fra 0.1 e 50 mm.");

        if (!(DeflessioneMassimaGradi is > 0.0 and < 60.0))
            problemi.Add($"{quale}: la corsa massima deve stare fra 0 e 60 gradi.");

        if (Math.Abs(DeflessioneGradi) >= 60.0)
            problemi.Add($"{quale}: deflessione di {DeflessioneGradi} gradi fuori dal campo fisico (|d| < 60).");

        return problemi;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString() =>
        $"{Nome} ({Tipo}): {InizioApertura * 100.0:0.#}-{FineApertura * 100.0:0.#}% b/2, cerniera {CernieraInizio * 100.0:0.#}-{CernieraFine * 100.0:0.#}% c dal LE, r {RaggioCerniera * 100.0:0.#}% c, d = {DeflessioneGradi:0.#} deg{(PuntaMobile ? ", con la punta" : "")}";
}
