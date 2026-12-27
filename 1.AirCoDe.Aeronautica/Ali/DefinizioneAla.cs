using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Definizione completa di un'ala: radice, tratti, posizione nel velivolo.
/// </summary>
/// <remarks>
/// Input: i dati di progetto, come stanno nel master Excel o in un'ala OpenVSP.
/// Output: valore immutabile che e la fonte unica dell'ala. Da qui partono sia la geometria
/// Rhino (<see cref="CalcolatoreSezioniAla"/>) sia lo scambio con OpenVSP, nei due versi.
///
/// Corrispondenza con OpenVSP (gruppo del parametro fra parentesi):
///   CordaRadice      -> Root_Chord (XSec_1)
///   TwistRadiceGradi -> Twist (XSec_0)
///   PosizioneTwist   -> Twist_Location (tutte le XSec)
///   Tratti[i-1]    -> XSec_i
///   PosizioneRadice  -> X/Y/Z_Rel_Location (XForm), in terna OpenVSP
///   IncidenzaGradi   -> Y_Rel_Rotation (XForm), positiva cabra
///   RotazioneXGradi  -> X_Rel_Rotation (XForm): 0 per ala e piano orizzontale, 90 per la deriva
///   Simmetrica       -> Sym_Planar_Flag = XZ (Sym)
///   SuperficiMobili  -> sub-surface SS_CONTROL e gruppi di comando VSPAERO (vedi SuperficieMobile)
///
/// La terna e quella di OpenVSP (X verso coda, Y verso l'ala destra, Z in alto): la mappa
/// dei parametri resta un'identita, e il passaggio alla terna Rhino si fa una volta sola,
/// nella geometria.
/// </remarks>
public sealed record DefinizioneAla(
    /* Nome dell'ala, come il nome del Geom in OpenVSP. */
    string Nome,
    /* Corda della sezione di radice. */
    double CordaRadice,
    /* Svergolamento assoluto della radice, positivo cabra. */
    double TwistRadiceGradi,
    /* File del profilo di radice (.dat); null = nessun profilo indicato. */
    string? ProfiloRadice,
    /* Punto di rotazione del twist in frazione di corda, uguale per tutte le sezioni. */
    double PosizioneTwist,
    /* Tratti dalla radice all'estremita: almeno uno. */
    IReadOnlyList<TrattoAla> Tratti,
    /* Bordo d'entrata della radice (prima del twist), in terna OpenVSP. */
    Punto3D PosizioneRadice,
    /* Calettamento dell'intera ala, positivo cabra, attorno al bordo d'entrata di radice. */
    double IncidenzaGradi,
    /* true = ala simmetrica rispetto al piano XZ (si costruisce anche la semiala sinistra). */
    bool Simmetrica,
    /* Rotazione dell'intera superficie attorno all'asse X (rollio), positiva destrorsa, attorno al LE
       di radice. 90 = deriva: l'apertura (Y locale) diventa verticale verso l'alto (+Z), come
       X_Rel_Rotation = 90 di OpenVSP. Facoltativa: le ali gia scritte restano a 0. */
    double RotazioneXGradi = 0.0,
    /* Superfici mobili di bordo d'uscita (alettoni, flap, equilibratore, timone), come i
       sub-surface SS_CONTROL di OpenVSP. Facoltative: null = nessuna. */
    IReadOnlyList<SuperficieMobile>? SuperficiMobili = null)
{
    /// <summary>
    /// Dove comincia davvero la semiala: distanza dalla sezione di radice lungo l'apertura, in metri.
    /// </summary>
    /// <remarks>
    /// 0 = dalla sezione di radice. Di solito e il fianco della fusoliera, o la fine del raccordo di Karman: il tratto piu interno serve
    /// al calcolo aerodinamico e al raccordo, ma nel velivolo vero non c'e, passano solo i monconi dei longheroni.
    /// </remarks>
    public double StazioneRadice { get; init; }

    /// <summary>Spessore della pelle, cioe del rivestimento esterno di resina o vetroresina, in metri; 0 = la struttura arriva fino alla superficie.</summary>
    /// <remarks>
    /// La superficie dell'ala e l'esterno della pelle: centine, longheroni e D-box stanno sotto, piu in dentro di questo spessore. Sta qui,
    /// e non nei componenti della struttura, perche lo leggono in tanti: la struttura, l'attacco dell'ala, i flussi di taglio.
    /// </remarks>
    public double SpessorePelle { get; init; }

    /// <summary>Vero se le centine stanno parallele alla corrente, sul piano delle sezioni; falso se sono perpendicolari alla linea dei fuochi.</summary>
    /// <remarks>
    /// Vero per la deriva: corta e a forte freccia, avrebbe perpendicolare solo la centina di mezzo e le altre a ventaglio. Non si ricava da
    /// RotazioneXGradi, perche la struttura si costruisce con la deriva distesa, dove quella rotazione e zero.
    /// </remarks>
    public bool CentineSullaCorrente { get; init; }

    #region Superfici mobili e simmetria

    /// <summary>Le superfici mobili, mai null.</summary>
    /// <remarks>
    /// Ricevono qui cio che dipende dagli elementi dell'ala: l'altezza della punta che gira, cioe dell'ultimo elemento dato dal progettista,
    /// raccordo compreso, o della parte che resta tutta dietro la cerniera (<see cref="TrattiCerniera.AltezzaOltreCerniera"/>), e il punto in cui la cerniera, diretta sulla centina di punta, arriva in fondo (<see cref="TrattiCerniera.Prolungata"/>).
    /// </remarks>
    public IReadOnlyList<SuperficieMobile> Mobili => SuperficiMobili is not { } mobili ? [] : [.. mobili.Select(mobile =>
    {
        SuperficieMobile sua = mobile with { AltezzaCorno = mobile.PuntaMobile ? AltezzaPunta : TrattiCerniera.AltezzaOltreCerniera(this, mobile) };
        return sua with { CernieraProlungata = TrattiCerniera.Prolungata(this, sua) };
    })];

    /// <summary>Altezza dell'ultimo elemento, in frazione della semiapertura; 0 se l'ala ha un elemento solo, e allora una punta non c'e.</summary>
    internal double AltezzaPunta => RaccordoEstremita.Gruppi(Tratti) is { Count: > 1 } gruppi
        ? Tratti.Skip(gruppi[^1].Primo).Sum(tratto => tratto.Apertura) / Tratti.Sum(tratto => tratto.Apertura) : 0.0;

    /// <summary>Vero se l'ultimo elemento e una punta: piu corto della corda da cui parte. Un pannello esterno vero e molto piu lungo.</summary>
    internal bool HaElementoDiPunta => RaccordoEstremita.Gruppi(Tratti) is { Count: > 1 } gruppi
        && Tratti.Skip(gruppi[^1].Primo).Sum(tratto => tratto.Apertura) < Corda(gruppi[^1].Primo);

    /// <summary>Vero se le due semiali si toccano sul piano di simmetria; falso anche per una superficie non simmetrica.</summary>
    public bool RadiceSulPianoDiSimmetria => Simmetrica && Math.Abs(PosizioneRadice.Y) <= CostantiNumeriche.TolleranzaGeometrica;

    #endregion

    #region Orientamento dell'apertura

    /// <summary>
    /// Direzione dell'apertura della semiala destra nella terna OpenVSP, prima di diedro e freccia.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: l'asse Y ruotato di <see cref="RotazioneXGradi"/> attorno a X:
    /// (0, cos r, sin r). Per un'ala e (0, 1, 0), per una deriva (0, 0, 1). Serve per misurare
    /// l'apertura "in pianta" nel piano della superficie, qualunque sia il suo orientamento.
    /// </remarks>
    public Vettore3D AsseApertura
    {
        get
        {
            double rotazione = RotazioneXGradi * Math.PI / 180.0;
            return new Vettore3D(0.0, Math.Cos(rotazione), Math.Sin(rotazione));
        }
    }

    #endregion

    #region Corda, svergolamento e profilo di ogni sezione

    /// <summary>Numero di sezioni: una in piu dei tratti (la radice).</summary>
    public int NumeroSezioni => Tratti.Count + 1;

    /// <summary>Corda della sezione indicata (0 = radice).</summary>
    public double Corda(int indiceSezione)
        => indiceSezione == 0 ? CordaRadice : Tratti[indiceSezione - 1].CordaEstremita;

    /// <summary>Svergolamento assoluto della sezione indicata (0 = radice), in gradi.</summary>
    public double TwistGradi(int indiceSezione)
        => indiceSezione == 0 ? TwistRadiceGradi : Tratti[indiceSezione - 1].TwistEstremitaGradi;

    /// <summary>File del profilo della sezione indicata (0 = radice), oppure null.</summary>
    public string? Profilo(int indiceSezione)
        => indiceSezione == 0 ? ProfiloRadice : Tratti[indiceSezione - 1].ProfiloEstremita;

    #endregion

    #region Controllo che l'ala sia costruibile

    /// <summary>
    /// Controlla che la definizione descriva un'ala costruibile.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: elenco dei problemi trovati, vuoto se l'ala e valida.
    /// Restituisce messaggi invece di sollevare eccezioni: chi chiama (un componente, un
    /// lettore di file) decide come mostrarli.
    /// </remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];

        if (Tratti is null || Tratti.Count == 0)
        {
            problemi.Add("Serve almeno un tratto.");
            return problemi;
        }

        if (!(CordaRadice > CostantiNumeriche.TolleranzaGeometrica))
            problemi.Add("La corda di radice deve essere maggiore di zero.");

        if (PosizioneTwist is < 0.0 or > 1.0)
            problemi.Add("La posizione del twist deve stare fra 0 e 1 (frazione di corda).");

        /* Due derive dritte nello stesso posto: la copia a specchio cade sull'originale. Con un diedro si aprono a V e va bene. */
        if (RadiceSulPianoDiSimmetria && Math.Abs(Math.Abs(RotazioneXGradi) - 90.0) < 0.01 && Tratti.All(tratto => Math.Abs(tratto.DiedroGradi) < 0.01))
            problemi.Add($"{Nome}: con Symmetric acceso le derive sono due e qui coincidono. Sposta Root LE Position di lato, oppure spegni Symmetric per una deriva sola.");

        for (int i = 0; i < Tratti.Count; i++)
        {
            TrattoAla tratto = Tratti[i];
            string nomeTratto = $"Tratto {i + 1}";

            if (!(tratto.Apertura > CostantiNumeriche.TolleranzaGeometrica))
                problemi.Add($"{nomeTratto}: l'apertura (Span) deve essere maggiore di zero.");

            if (!(tratto.CordaEstremita > CostantiNumeriche.TolleranzaGeometrica))
                problemi.Add($"{nomeTratto}: la corda di estremita deve essere maggiore di zero.");

            if (tratto.PosizioneFreccia is < 0.0 or > 1.0)
                problemi.Add($"{nomeTratto}: la posizione della freccia deve stare fra 0 e 1.");

            if (Math.Abs(tratto.FrecciaGradi) >= 89.0)
                problemi.Add($"{nomeTratto}: freccia di {tratto.FrecciaGradi} gradi non costruibile.");

            if (Math.Abs(tratto.DiedroGradi) >= 90.0)
                problemi.Add($"{nomeTratto}: diedro di {tratto.DiedroGradi} gradi non costruibile.");
        }

        /* La linea di cerniera si ricava dalla forma dell'ala: se la forma non va, prima si corregge quella. */
        if (problemi.Count > 0)
            return problemi;

        #region Superfici mobili

        List<SuperficieMobile> mobili = [.. Mobili];
        foreach (SuperficieMobile mobile in mobili)
        {
            problemi.AddRange(mobile.Valida());
            if (mobile.PuntaMobile && !mobile.HaCorno)
                problemi.Add($"{mobile.Nome}: per muovere la punta l'ala deve avere almeno due elementi. La punta e l'ultimo.");
        }

        /* Il nome identifica il sub-surface e il suo gruppo di comando in OpenVSP. */
        foreach (IGrouping<string, SuperficieMobile> doppio in mobili.GroupBy(mobile => mobile.Nome, StringComparer.OrdinalIgnoreCase).Where(omonime => omonime.Count() > 1))
            problemi.Add($"Due superfici mobili si chiamano \"{doppio.Key}\": i nomi devono essere diversi.");

        /* Un nome contenuto in un altro ("Flap" e "Flap_Out") va bene: lo script OpenVSP sceglie le
           superfici del gruppo di comando con il nome esatto (ScrittoreScriptVsp.AggiungiComandi). */

        /* Due superfici non possono occupare lo stesso tratto di apertura. */
        List<SuperficieMobile> ordinate = [.. mobili.OrderBy(mobile => mobile.InizioApertura)];
        for (int i = 1; i < ordinate.Count; i++)
            if (ordinate[i].InizioApertura < ordinate[i - 1].FineApertura - 1e-9)
                problemi.Add($"{ordinate[i - 1].Nome} e {ordinate[i].Nome} si sovrappongono in apertura.");

        #endregion

        return problemi;
    }

    #endregion

    /// <summary>
    /// Riassunto leggibile, mostrato da Grasshopper quando si guarda il dato.
    /// </summary>
    public override string ToString()
        => $"Wing \"{Nome}\": {Tratti.Count} segment(s), root chord {CordaRadice:G4}" + (Simmetrica ? ", symmetric" : "")
           + (RotazioneXGradi != 0.0 ? $", X rotation {RotazioneXGradi:G4} deg" : "");
}
