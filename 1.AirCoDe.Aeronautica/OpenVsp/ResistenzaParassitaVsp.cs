using System.Globalization;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Resistenza parassita di un componente del modello OpenVSP, come la calcola l'analisi ParasiteDrag.
/// </summary>
/// <remarks>
/// Input: campi del risultato "ParasiteDrag" dell'API di OpenVSP 3.57.1 (nomi verificati con
/// GetAllDataNames, 21 dic 2026): Comp_Label, tipo del Geom di Comp_ID (GetGeomTypeName: "Wing",
/// "Fuselage", ...), Comp_Swet, Comp_Lref, Comp_FineRat, Comp_FFOut, Comp_Re, Comp_PercLam,
/// Comp_Cf, Comp_Q, Comp_CD.
/// Output: valore immutabile. Metodo della resistenza per componenti (component build-up,
/// Raymer par. 12.5): CD = Cf FF Q Swet / Sref, con Cf della lastra piana al Reynolds della
/// lunghezza di riferimento, FF fattore di forma (spessore o snellezza), Q interferenza.
/// </remarks>
public sealed record VoceResistenzaParassita(
    /* Nome del Geom (Comp_Label). */
    string Nome,
    /* Tipo del Geom: "Wing" per le superfici portanti, "Fuselage", ... */
    string TipoGeom,
    /* Swet [m2], misurata da OpenVSP sulla tassellazione, tolte le intersezioni. */
    double SuperficieBagnata,
    /* Lunghezza di riferimento del Reynolds [m] (corda media per le ali, lunghezza per i corpi). */
    double LunghezzaRiferimento,
    /* Snellezza: t/c per le ali, l/d per i corpi (Comp_FineRat). */
    double Snellezza,
    /* Fattore di forma FF applicato. */
    double FattoreForma,
    /* Reynolds sulla lunghezza di riferimento. */
    double Reynolds,
    /* Percentuale di flusso laminare (0 = tutto turbolento). */
    double PercentualeLaminare,
    /* Coefficiente d'attrito della lastra piana. */
    double Cf,
    /* Fattore d'interferenza Q. */
    double Q,
    /* CD del componente riferito a Sref. */
    double CD)
{
    /// <summary>Tipo OpenVSP delle superfici portanti (GetGeomTypeName di una Geom WING).</summary>
    public const string TipoAla = "Wing";

    /// <summary>Tipo delle aree di resistenza aggiunte a mano ("excrescence" di OpenVSP): le ruote. Hanno solo nome e CD.</summary>
    public const string TipoAggiunta = "Drag area";

    /// <summary>true per un'area di resistenza, che non ha superficie bagnata.</summary>
    public bool Aggiunta => string.Equals(TipoGeom, TipoAggiunta, StringComparison.Ordinal);

    /// <summary>
    /// true per le superfici portanti (Geom WING): VSPAERO ne stima gia la resistenza d'attrito nel suo CDo.
    /// </summary>
    public bool SuperficiePortante => string.Equals(TipoGeom, TipoAla, StringComparison.Ordinal);

    /// <summary>Riga leggibile, una per componente.</summary>
    public override string ToString()
        => Aggiunta ? $"{Nome} (drag area on its frontal area): CD {CD:0.000000}"
           : $"{Nome} ({TipoGeom}): CD {CD:0.000000}, Swet {SuperficieBagnata:0.###} m2, Lref {LunghezzaRiferimento:0.###} m, "
           + $"{(SuperficiePortante ? "t/c" : "l/d")} {Snellezza:0.###}, FF {FattoreForma:0.###}, Re {Reynolds:0.###e+0}, lam. {PercentualeLaminare:0.#}%, Cf {Cf:0.000000}, Q {Q:0.##}";
}

/// <summary>
/// Esito dell'analisi ParasiteDrag di OpenVSP: CD per componente, totale e condizione di volo usata.
/// </summary>
/// <remarks>
/// Input: righe stampate dallo script della polare (<see cref="ScrittoreScriptVspAero.ScriviPolare"/>):
///   "AIRCODE;PARASITE;tipo;Swet;Lref;FineRat;FF;Re;PercLam;Cf;Q;CD;nome" (nome per ultimo: puo
///   contenere anche ";"), "AIRCODE;PARASITE_EXTRA;CD;nome" per ogni ruota, "AIRCODE;PARASITE_FC;rho;T;Vinf;Mach;Sref;CDtot".
/// Output: valore immutabile, coefficienti riferiti a Sref.
///
/// Divisione dei compiti con VSPAERO (decisione dell'utente: nessuna superficie contata due volte):
/// VSPAERO stima nel suo CDo la resistenza d'attrito delle sole superfici che vede (superfici
/// sottili). ParasiteDrag la calcola per tutti i Geom: per le superfici portanti resta un
/// confronto, per gli altri (la fusoliera e le ruote) e la resistenza da aggiungere alla polare
/// (<see cref="CDCorpi"/>, il DeltaCD0 di <see cref="Aerodinamica.TabellaAerodinamica"/>).
/// </remarks>
public sealed record ResistenzaParassitaVsp(
    IReadOnlyList<VoceResistenzaParassita> Voci,
    /* Total_CD_Total: somma dei componenti e delle ruote. */
    double CDTotale,
    /* Densita usata da ParasiteDrag [kg/m3] (FC_Rho). */
    double Densita,
    /* Temperatura [K] (FC_Temp). */
    double Temperatura,
    /* Velocita [m/s] (FC_Vinf). */
    double Vinf,
    /* Mach (FC_Mach). */
    double Mach,
    /* Superficie di riferimento [m2] (FC_Sref). */
    double Sref,
    /* Le superfici portanti calcolate senza la fusoliera; null se lo script non le ha stampate. */
    IReadOnlyList<VoceResistenzaParassita>? SoleSuperfici = null,
    /* Righe di componenti illeggibili (numeri non finiti): il loro CD manca. */
    int RigheScartate = 0)
{
    #region Resistenza delle superfici portanti e dei corpi

    /// <summary>Quali corpi hanno dato la loro resistenza, in inglese: "fuselage", "wheels" o tutti e due.</summary>
    public string NomeCorpi => string.Join(" and ", new[] { ConFusoliera ? "fuselage" : null, Voci.Any(voce => voce.Aggiunta) ? "wheels" : null }.OfType<string>());

    /// <summary>
    /// Frazione dell'attrito delle superfici portanti che sta dentro la fusoliera, da 0 a 1.
    /// </summary>
    /// <remarks>
    /// VSPAERO calcola l'ala intera, anche il pezzo dentro la fusoliera, che l'aria non tocca;
    /// ParasiteDrag invece taglia le superfici dove si intersecano. Confrontando le superfici da sole e
    /// con la fusoliera: f = 1 - somma(CD con fusoliera) / somma(CD da sole). Sul modello tipo MDM-01
    /// (21 dic 2026): Swet dell'ala 25.01 m2 da sola e 23.43 con la fusoliera, f circa 0.06.
    /// Output: 0 senza fusoliera, o se le superfici dei due calcoli non sono le stesse (righe mancanti).
    /// </remarks>
    public double FrazioneNascosta
    {
        get
        {
            VoceResistenzaParassita[] daSole = [.. (SoleSuperfici ?? []).Where(voce => voce.SuperficiePortante)];
            if (!daSole.Select(voce => voce.Nome).Order().SequenceEqual(Voci.Where(voce => voce.SuperficiePortante).Select(voce => voce.Nome).Order()))
                return 0.0;
            double attritoDaSole = daSole.Sum(voce => voce.CD);
            return attritoDaSole > 0.0 ? Math.Clamp(1.0 - CDSuperficiPortanti / attritoDaSole, 0.0, 1.0) : 0.0;
        }
    }

    /// <summary>CD delle superfici portanti secondo ParasiteDrag (solo confronto con il CDo di VSPAERO).</summary>
    public double CDSuperficiPortanti => Voci.Where(voce => voce.SuperficiePortante).Sum(voce => voce.CD);

    /// <summary>CD dei componenti che non sono superfici portanti (la fusoliera e le ruote): VSPAERO non li conta nel suo CDo.</summary>
    public double CDCorpi => Voci.Where(voce => !voce.SuperficiePortante).Sum(voce => voce.CD);

    /// <summary>Vero se fra i componenti c'e la fusoliera.</summary>
    public bool ConFusoliera => Voci.Any(voce => !voce.SuperficiePortante && !voce.Aggiunta);

    #endregion

    #region Lettura dell'uscita di ParasiteDrag

    /// <summary>
    /// Ricostruisce la resistenza parassita dall'uscita di vspscript.
    /// </summary>
    /// <remarks>
    /// Input: tutto il testo stampato. Output: la resistenza parassita, oppure null se manca la
    /// riga PARASITE_FC (analisi non eseguita o non arrivata alla stampa). Le righe con numeri non
    /// finiti si saltano e si contano in RigheScartate.
    /// </remarks>
    public static ResistenzaParassitaVsp? Leggi(string uscita)
    {
        List<VoceResistenzaParassita> voci = [], soleSuperfici = [];
        int scartate = 0;
        double[]? condizione = null;
        string prefisso = ScrittoreScriptVspAero.Prefisso + ";";

        foreach (string riga in (uscita ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!riga.StartsWith(prefisso, StringComparison.Ordinal))
                continue;

            string[] campi = riga.Split(';');
            if (campi[1] is "PARASITE" or "PARASITE_ALONE")
            {
                if (campi.Length >= 13 && Numeri(campi, 3, 9) is double[] numeriVoce)
                    (campi[1] == "PARASITE" ? voci : soleSuperfici).Add(new VoceResistenzaParassita(string.Join(";", campi[12..]), campi[2], numeriVoce[0], numeriVoce[1], numeriVoce[2], numeriVoce[3], numeriVoce[4], numeriVoce[5], numeriVoce[6], numeriVoce[7], numeriVoce[8]));
                else
                    scartate++;
            }
            else if (campi[1] == "PARASITE_EXTRA")
            {
                if (campi.Length >= 4 && Numeri(campi, 2, 1) is [double cd])
                    voci.Add(new VoceResistenzaParassita(string.Join(";", campi[3..]), VoceResistenzaParassita.TipoAggiunta, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0, cd));
                else
                    scartate++;
            }
            else if (campi[1] == "PARASITE_FC" && campi.Length >= 8 && Numeri(campi, 2, 6) is double[] numeriCondizione)
                condizione = numeriCondizione;
        }

        return condizione is null
            ? null
            : new ResistenzaParassitaVsp(voci, condizione[5], condizione[0], condizione[1], condizione[2], condizione[3], condizione[4],
                soleSuperfici.Count > 0 ? soleSuperfici : null, scartate);
    }

    /// <summary>Legge <paramref name="quanti"/> numeri dal campo <paramref name="primo"/>; null se uno non e un numero finito.</summary>
    private static double[]? Numeri(string[] campi, int primo, int quanti)
    {
        double[] valori = new double[quanti];
        for (int i = 0; i < quanti; i++)
            if (!double.TryParse(campi[primo + i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out valori[i]) || !double.IsFinite(valori[i]))
                return null;
        return valori;
    }

    #endregion

    /// <summary>Riassunto leggibile.</summary>
    public override string ToString()
        => $"ParasiteDrag: CD total {CDTotale:0.000000} (lifting surfaces {CDSuperficiPortanti:0.000000}, bodies {CDCorpi:0.000000}) on Sref {Sref:0.###} m2; "
           + $"rho {Densita:0.#####} kg/m3, T {Temperatura:0.##} K, Vinf {Vinf:0.##} m/s, Mach {Mach:0.####}";
}
