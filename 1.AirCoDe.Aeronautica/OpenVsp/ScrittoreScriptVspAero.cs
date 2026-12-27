using System.Text;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Script di un calcolo VSPAERO pronto da scrivere ed eseguire, con i percorsi dei suoi file.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="ScrittoreScriptVspAero.ScriviPolare"/> o da <see cref="ScrittoreScriptVspAero.ScriviCalcoli"/>.
/// Output: testo dello script; percorso dove scriverlo (.vspscript); percorso del modello (.vsp3),
/// accanto al quale VSPAERO scrive i suoi file (.vspaero, .polar, .lod, .stab, ...); riferimenti
/// passati a VSPAERO. I nomi dei file sono unici per chiamata: due polari non si sovrascrivono.
/// Parti: con piu deflessioni, gli stessi sweep in uno script per deflessione, da eseguire insieme
/// (<see cref="EsecutoreVspScript.EseguiParti"/>); vuoto con una sola. Testo descrive sempre tutta la polare.
/// Lo stesso per i calcoli a un punto con le derivate (<see cref="ScrittoreScriptVspAero.ScriviCalcoli"/>): una parte per calcolo, il caso base per ultimo.
/// </remarks>
public sealed record ScriptVspAero(string Testo, string PercorsoScript, string PercorsoVsp3, RiferimentiVspAero Riferimenti)
{
    /// <summary>Uno script per sweep, nell'ordine in cui si leggono; vuoto se lo sweep e uno solo.</summary>
    public IReadOnlyList<ScriptVspAero> Parti { get; init; } = [];

    /// <summary>Gli script da eseguire: le parti, o questo se non e diviso.</summary>
    public IReadOnlyList<ScriptVspAero> DaEseguire => Parti.Count > 0 ? Parti : [this];
}

/// <summary>
/// Scrive gli script OpenVSP che costruiscono le superfici portanti, le analizzano con VSPAERO e stampano i risultati.
/// </summary>
/// <remarks>
/// Input: definizioni delle superfici, condizioni di volo, percorsi di lavoro.
/// Output: testo dello script (.vspscript), da eseguire con <see cref="EsecutoreVspScript"/>.
///
/// Passi dello script, gli stessi degli script di prova di OpenVSP 3.57.1
/// (scripts/TestAnalysisVSPAERO, scripts/Master_VSP_VV_Script, vspaero_ex/Swept_Wing_API):
/// 1. costruisce ogni superficie nel suo blocco { } (stesse righe di <see cref="ScrittoreScriptVsp"/>),
///    con i gruppi di comando delle superfici mobili, e infittisce le strisce in apertura
///    (SectTess_U di ogni tratto): con il default di OpenVSP sono 5 per semiala, troppo poche per
///    disegnare il carico (prova sull'MDM, 8 dic 2026);
/// 2. salva e rilegge il .vsp3: VSPAERO lavora sui file accanto al modello, e
///    ReadVSPFile fissa il nome del modello;
/// 3. VSPAEROComputeGeometry con le superfici sottili (vortex lattice, VLM) dell'insieme SET_SHOWN,
///    con il Cp slicer spento (CpSliceFlag = 0: AirCoDe non usa le sezioni di Cp);
/// 4. VSPAEROSweep con Vinf, Rho e Reynolds della condizione di volo, il polo dei momenti
///    (Xcg, Ycg, Zcg, di solito il baricentro) e i riferimenti espliciti Sref, bref, cref
///    (RefFlag = 0, vedi <see cref="RiferimentiVspAero"/>);
/// 5. stampa i risultati, una riga per dato, con il prefisso <see cref="Prefisso"/>;
/// 6. solo nella polare: analisi ParasiteDrag di tutti i Geom, compresa la fusoliera facoltativa,
///    che sta nel modello nascosta e non entra nel VLM (<see cref="AggiungiResistenzaParassita"/>).
/// Si stampa invece di leggere i file .lod/.history perche i nomi dei campi dell'API
/// (Yavg, cl, cdi, CLtot, Alpha, CMytot) sono verificati con vspscript, il formato dei file no.
///
/// Insieme delle superfici: SET_SHOWN, non SET_ALL. Prova con vspscript 3.57.1 (21 dic 2026): con
/// ThinGeomSet = SET_ALL, VSPAEROComputeGeometry svuota l'elenco delle superfici mobili
/// (GetCompleteCSNameVec passa da 2 a 0) e il .vspaero esce con NumberOfControlGroups = 0, sia con
/// ComputeGeometry dopo WriteVSPFile/ClearVSPModel/ReadVSPFile sia prima (anche lo script ufficiale
/// VSPAERO_ActuatorDisk_CSGroup da 0 gruppi). Con SET_SHOWN l'elenco resta e NumberOfControlGroups = 1.
/// Le superfici create dallo script sono tutte visibili, quindi SET_SHOWN le comprende tutte.
/// </remarks>
public static class ScrittoreScriptVspAero
{
    #region Prefisso delle righe e strisce predefinite

    /// <summary>Prefisso delle righe di risultato: le distingue dal resto della stampa di OpenVSP.</summary>
    public const string Prefisso = "AIRCODE";

    /// <summary>Strisce per semiala predefinite della polare.</summary>
    public const int StrisceSemialaPolare = 20;

    #endregion

    #region Carico in apertura (una superficie, un punto)

    /// <summary>
    /// Genera lo script del calcolo del carico in apertura.
    /// </summary>
    /// <remarks>
    /// Input: ala valida, condizioni di volo, percorso assoluto del .vsp3 di lavoro, numero
    /// di strisce in apertura per semiala (ripartite fra i tratti in proporzione all'apertura),
    /// calcolaDerivate = true per stampare anche le derivate di stabilita (-stab, righe
    /// "AIRCODE;STAB;nome;valore" lette da <see cref="DerivateStabilitaVspAero.Leggi"/>): servono
    /// per la virata, ma le chiede chi chiama, non le decide la condizione di volo.
    /// Output: testo dello script. Righe stampate: "AIRCODE;CL;valore" (CLtot, ultimo valore della
    /// storia delle iterazioni) e "AIRCODE;LOAD;" con i campi di <see cref="AggiungiStampaStrisce"/>
    /// per ogni striscia (risultato VSPAERO_Load). altreSuperfici: piani di coda e deriva nello stesso
    /// calcolo, cosi la coda sente la scia dell'ala; il riferimento resta l'ala.
    /// Con derapata le pendenze con l'incidenza e con i comandi si misurano con passi veri, un calcolo per ogni comando (<see cref="PassoComandoGradi"/>):
    /// righe "AIRCODE;PASSO;". senzaRotazioni = true: in volo rettilineo p, q, r non servono, e con quei calcoli il -stab si salta.
    /// Riferimenti: Sref = S, bref = b, cref = S/b dell'ala (<see cref="RiferimentiVspAero.Da"/>);
    /// VSPAERO li stampa nel diario ("Setting Cref to: ...").
    /// </remarks>
    public static string ScriviCaricoApertura(DefinizioneAla ala, CondizioneVolo condizioni, string percorsoVsp3, int strisceSemiala, bool calcolaDerivate,
        IReadOnlyList<DefinizioneAla>? altreSuperfici = null, bool senzaRotazioni = false)
        => ScriviCalcoli(ala, condizioni, percorsoVsp3, strisceSemiala, calcolaDerivate, altreSuperfici, senzaRotazioni).Testo;

    /// <summary>
    /// Lo stesso calcolo di <see cref="ScriviCaricoApertura"/>, anche diviso in parti da eseguire insieme.
    /// </summary>
    /// <remarks>
    /// Input: gli stessi. Output: Testo = lo script intero; Parti = uno script per calcolo (rotazioni, incidenza, un comando per volta, caso base),
    /// vuoto se il calcolo e uno solo. Nessun calcolo usa i risultati di un altro, e ogni parte rifa il modello: i risultati sono gli stessi.
    /// L'ordine delle parti e quello dello script intero, perche chi legge prende come caso base l'ultimo. Il caso base tiene i file
    /// (.vsp3, .polar) dello script intero; gli altri stanno ognuno nella sua cartella (<see cref="CartellaEsclusiva.ModelloDiParte"/>).
    /// </remarks>
    public static ScriptVspAero ScriviCalcoli(DefinizioneAla ala, CondizioneVolo condizioni, string percorsoVsp3, int strisceSemiala, bool calcolaDerivate,
        IReadOnlyList<DefinizioneAla>? altreSuperfici = null, bool senzaRotazioni = false)
    {
        IReadOnlyList<string> problemi = [.. ala.Valida(), .. (altreSuperfici ?? []).SelectMany(superficie => superficie.Valida())];
        if (problemi.Count > 0)
            throw new ArgumentException(string.Join(" ", problemi), nameof(ala));

        RiferimentiVspAero riferimenti = RiferimentiVspAero.Da(ala, condizioni.PoloMomenti);
        IntervalloIncidenze unaIncidenza = new(condizioni.IncidenzaGradi, condizioni.IncidenzaGradi, 1);

        bool conPassi = calcolaDerivate && Math.Abs(condizioni.DerapataGradi) >= Traiettoria.DerapataNullaGradi;

        #region Derivate di stabilita (a richiesta) e calcolo a un punto

        /* VSPAERO non accetta p, q, r come ingresso: per la virata si calcolano le derivate di stabilita
           (-stab, UnsteadyType = STABILITY_DEFAULT) e si stampano. Nello script intero va PRIMA del calcolo normale:
           OpenVSP cancella i file di uscita (.polar, .lod, .stab) a ogni esecuzione, e il .polar e il
           carico letti dopo devono essere quelli del caso base. Blocco { } a parte: le variabili
           dello script non si scontrano con quelle del calcolo normale. */
        void Rotazioni(StringBuilder script)
        {
            script.AppendLine("    {");
            AggiungiCalcolo(script, condizioni, riferimenti, unaIncidenza, stabilita: true);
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

        /* Secondo punto per la pendenza con l'incidenza: i passi di -stab (0.01 gradi) sono piu piccoli del rumore di
           VSPAERO, e Cm_alfa ne usciva perfino con il segno sbagliato. */
        void Incidenza(StringBuilder script)
        {
            double vicina = condizioni.IncidenzaGradi + PassoIncidenzaGradi;
            script.AppendLine("    {");
            AggiungiCalcolo(script, condizioni, riferimenti, new IntervalloIncidenze(vicina, vicina, 1), stabilita: false);
            AggiungiStampaIncidenza(script);
            script.AppendLine("    }");
            if (conPassi)
                AggiungiStampaPasso(script, "Alpha", PassoIncidenzaGradi);
        }

        /* Il comando si sposta di un passo e poi torna dov'era: l'ultimo calcolo, quello che resta nei file, e il caso base. */
        void Comando(StringBuilder script, SuperficieMobile comando)
        {
            script.AppendLine("    {");
            AggiungiRicercaGruppo(script, comando.Nome);
            script.AppendLine($"    SetParmVal( deflessione, {ScrittoreScriptVsp.Numero(comando.DeflessioneGradi + PassoComandoGradi)} );");
            AggiungiCalcolo(script, condizioni, riferimenti, unaIncidenza, stabilita: false);
            script.AppendLine($"    SetParmVal( deflessione, {ScrittoreScriptVsp.Numero(comando.DeflessioneGradi)} );");
            script.AppendLine("    }");
            AggiungiStampaPasso(script, comando.Nome, PassoComandoGradi);
        }

        void CasoBase(StringBuilder script)
        {
            AggiungiCalcolo(script, condizioni, riferimenti, unaIncidenza, stabilita: false);
            if (calcolaDerivate)
            {
                script.AppendLine("    {");
                AggiungiStampaIncidenza(script);
                script.AppendLine("    }");
                if (conPassi)
                    AggiungiStampaPasso(script, DerivateStabilitaVspAero.CasoBase, 0.0);
            }

            /* CLtot e un vettore: un valore per iterazione della scia; vale l'ultimo. */
            script.AppendLine("    array<string> casi = GetStringResults( risultati, \"ResultsVec\" );");
            script.AppendLine("    array<double> cl = GetDoubleResults( casi[0], \"CLtot\" );");
            script.AppendLine($"    Print( \"{Prefisso};CL;\" + cl[ cl.length() - 1 ] );");

            script.AppendLine("    string carichi = FindLatestResultsID( \"VSPAERO_Load\" );");
            AggiungiStampaStrisce(script, $"\"{Prefisso};LOAD;\"");
        }

        #endregion

        #region Script intero e sue parti

        /* Ala per prima (foglio 1, superficie di riferimento), poi le altre nell'ordine dato:
           piano orizzontale, deriva... VSPAERO numera i VortexSheet nello stesso ordine. */
        DefinizioneAla[] superfici = [ala, .. altreSuperfici ?? []];
        List<Action<StringBuilder>> calcoli = [];
        if (calcolaDerivate && !(conPassi && senzaRotazioni))
            calcoli.Add(Rotazioni);
        if (calcolaDerivate)
            calcoli.Add(Incidenza);
        if (conPassi)
            calcoli.AddRange(superfici.SelectMany(superficie => superficie.Mobili).DistinctBy(mobile => mobile.Nome).Select(comando => (Action<StringBuilder>)(script => Comando(script, comando))));
        calcoli.Add(CasoBase);

        ScriptVspAero Script(IEnumerable<Action<StringBuilder>> scelti, string modello)
        {
            StringBuilder script = new();
            script.AppendLine("// Calcolo VSPAERO generato da AirCoDe: non modificare a mano, rigenerare da Grasshopper.");
            script.AppendLine("void main()");
            script.AppendLine("{");
            AggiungiModello(script, superfici, null, modello, strisceSemiala);
            foreach (Action<StringBuilder> calcolo in scelti)
                calcolo(script);
            ScrittoreScriptVsp.AggiungiControlloErrori(script);
            script.AppendLine("}");
            return new ScriptVspAero(script.ToString(), Path.ChangeExtension(modello, ".vspscript"), modello, riferimenti);
        }

        string Modello(int parte) => parte == calcoli.Count - 1 ? percorsoVsp3 : CartellaEsclusiva.ModelloDiParte(percorsoVsp3, parte);
        return Script(calcoli, percorsoVsp3) with { Parti = calcoli.Count < 2 ? [] : [.. calcoli.Select((calcolo, i) => Script([calcolo], Modello(i)))] };

        #endregion
    }

    /// <summary>Distanza fra le due incidenze da cui si ricavano CL_alfa e Cm_alfa [gradi].</summary>
    public const double PassoIncidenzaGradi = 1.0;

    /// <summary>
    /// Passo con cui si misura l'effetto di un comando in derapata [gradi].
    /// </summary>
    /// <remarks>
    /// Il -stab usa 0.1 gradi, e il suo caso base esce spostato dagli altri. A derapata nulla lo si riconosce dalla simmetria
    /// (<see cref="DerivateStabilitaVspAero.SenzaRumore"/>), con derapata no. MDM-01, alfa 3.5, derapata 25, per radiante (27 dic 2026):
    ///   CMz del timone +0.012 con il -stab, -0.035 con 2 gradi veri: il segno sbagliato, e la ricerca dell'assetto si fermava;
    ///   CFz dell'equilibratore -0.037 e +0.338; CMx dell'alettone 0.236 e 0.203.
    /// </remarks>
    public const double PassoComandoGradi = 2.0;

    /// <summary>Stampa "AIRCODE;PASSO;colonna;passo;CFx;CFy;CFz;CMx;CMy;CMz" dell'ultimo calcolo a un punto, lette da <see cref="DerivateStabilitaVspAero.Leggi"/>.</summary>
    private static void AggiungiStampaPasso(StringBuilder script, string colonna, double passoGradi)
    {
        script.AppendLine("    {");
        script.AppendLine("    string punto = FindLatestResultsID( \"VSPAERO_Polar\" );");
        script.AppendLine($"    Print( {ScrittoreScriptVsp.Testo($"{Prefisso};PASSO;{colonna};{ScrittoreScriptVsp.Numero(passoGradi)}")}"
            + string.Concat(DerivateStabilitaVspAero.ForzeEMomenti.Select(nome => " + \";\" + " + Cifre($"GetDoubleResults( punto, \"{nome}tot\" )[0]"))) + " );");
        script.AppendLine("    }");
    }

    /// <summary>
    /// Trova il parametro della deflessione di un gruppo di comando: variabile "deflessione" dello script.
    /// </summary>
    /// <remarks>
    /// I gruppi di comando sono salvati nel .vsp3 con il loro nome (ControlSurfaceGroupCount e Control_Surface_Group nel file):
    /// dopo ReadVSPFile si ritrovano per nome.
    /// </remarks>
    private static void AggiungiRicercaGruppo(StringBuilder script, string gruppo)
    {
        script.AppendLine("    string impostazioniVspAero = FindContainer( \"VSPAEROSettings\", 0 );");
        script.AppendLine("    string deflessione = \"\";");
        script.AppendLine("    for ( int i = 0; i < GetNumControlSurfaceGroups(); i++ )");
        script.AppendLine($"        if ( GetVSPAEROControlGroupName( i ) == {ScrittoreScriptVsp.Testo(gruppo)} )");
        script.AppendLine("            deflessione = FindParm( impostazioniVspAero, \"DeflectionAngle\", \"ControlSurfaceGroup_\" + i );");
        script.AppendLine($"    if ( deflessione == \"\" ) Print( {ScrittoreScriptVsp.Testo($"{ScrittoreScriptVsp.PrefissoErrore}: gruppo di comando {gruppo} non trovato.")} );");
    }

    /// <summary>Stampa "AIRCODE;ALFA;incidenza;CL;CD;CDi;CMy" dell'ultimo calcolo a un punto: due righe danno le pendenze con l'incidenza.</summary>
    private static void AggiungiStampaIncidenza(StringBuilder script)
    {
        script.AppendLine("    string punto = FindLatestResultsID( \"VSPAERO_Polar\" );");
        string[] campi = ["Alpha", "CLtot", "CDtot", "CDi", "CMytot"];
        for (int i = 0; i < campi.Length; i++)
            script.AppendLine($"    array<double> campo{i} = GetDoubleResults( punto, \"{campi[i]}\" );");
        script.AppendLine($"    if ( {string.Join(" && ", campi.Select((_, i) => $"campo{i}.length() > 0"))} )");
        script.AppendLine($"        Print( \"{Prefisso};ALFA;\" + {string.Join(" + \";\" + ", campi.Select((_, i) => Cifre($"campo{i}[0]")))} );");
    }

    /// <summary>
    /// Stampa le strisce di un risultato VSPAERO_Load, una riga per striscia.
    /// </summary>
    /// <remarks>
    /// Input: script con la variabile "carichi" (identificativo del risultato), espressione AngelScript con cui comincia ogni riga.
    /// Output: righe "...Yavg;cl;cdi;VortexSheet;Xavg;Zavg;dSpan;dArea;cd;cx;cy;cz;cmx;cmy;cmz;cdo", lette da
    /// <see cref="LettoreUscitaVspAero.LeggiStriscia"/>.
    /// </remarks>
    private static void AggiungiStampaStrisce(StringBuilder script, string inizioRiga)
    {
        script.AppendLine("    array<double> y = GetDoubleResults( carichi, \"Yavg\" );");
        script.AppendLine("    array<double> clSezione = GetDoubleResults( carichi, \"cl\" );");
        script.AppendLine("    array<double> cdiSezione = GetDoubleResults( carichi, \"cdi\" );");
        /* Campi per separare le superfici e pesare le strisce (nomi dalla documentazione interna di
           vspscript 3.57.1). VortexSheet puo essere salvato come intero: si prova anche cosi. */
        script.AppendLine("    array<double> foglio = GetDoubleResults( carichi, \"VortexSheet\" );");
        script.AppendLine("    if ( foglio.length() == 0 ) { array<int> fogliInteri = GetIntResults( carichi, \"VortexSheet\" ); for ( uint k = 0; k < fogliInteri.length(); k++ ) foglio.push_back( fogliInteri[k] ); }");
        script.AppendLine("    array<double> xStriscia = GetDoubleResults( carichi, \"Xavg\" );");
        script.AppendLine("    array<double> zStriscia = GetDoubleResults( carichi, \"Zavg\" );");
        script.AppendLine("    array<double> larghezza = GetDoubleResults( carichi, \"dSpan\" );");
        script.AppendLine("    array<double> area = GetDoubleResults( carichi, \"dArea\" );");
        script.AppendLine("    array<double> cdSezione = GetDoubleResults( carichi, \"cd\" );");
        /* Forza della striscia lungo gli assi del modello: sommata su una superficie da la sua risultante. */
        script.AppendLine("    array<double> cxSezione = GetDoubleResults( carichi, \"cx\" );");
        script.AppendLine("    array<double> cySezione = GetDoubleResults( carichi, \"cy\" );");
        script.AppendLine("    array<double> czSezione = GetDoubleResults( carichi, \"cz\" );");
        /* Momento della striscia attorno al polo del calcolo: sommato da i momenti di ogni superficie e i centri di pressione. */
        script.AppendLine("    array<double> cmxSezione = GetDoubleResults( carichi, \"cmx\" );");
        script.AppendLine("    array<double> cmySezione = GetDoubleResults( carichi, \"cmy\" );");
        script.AppendLine("    array<double> cmzSezione = GetDoubleResults( carichi, \"cmz\" );");
        /* Resistenza del solo profilo: la parte che la polare di XFOIL sostituisce. */
        script.AppendLine("    array<double> cdoSezione = GetDoubleResults( carichi, \"cdo\" );");
        script.AppendLine("    for ( uint i = 0; i < y.length(); i++ )");
        script.AppendLine("    {");
        script.AppendLine("        string extra = \";\" + ( i < foglio.length() ? foglio[i] : 0 ) + \";\" + ( i < xStriscia.length() ? xStriscia[i] : 0 ) + \";\" + ( i < zStriscia.length() ? zStriscia[i] : 0 )");
        script.AppendLine("            + \";\" + ( i < larghezza.length() ? larghezza[i] : 0 ) + \";\" + ( i < area.length() ? area[i] : 0 ) + \";\" + ( i < cdSezione.length() ? cdSezione[i] : 0 );");
        script.AppendLine("        if ( i < cxSezione.length() && i < cySezione.length() && i < czSezione.length() )");
        script.AppendLine("        {");
        script.AppendLine("            extra += \";\" + cxSezione[i] + \";\" + cySezione[i] + \";\" + czSezione[i];");
        script.AppendLine("            if ( i < cmxSezione.length() && i < cmySezione.length() && i < cmzSezione.length() )");
        script.AppendLine("            {");
        script.AppendLine("                extra += \";\" + cmxSezione[i] + \";\" + cmySezione[i] + \";\" + cmzSezione[i];");
        script.AppendLine("                if ( i < cdoSezione.length() ) extra += \";\" + cdoSezione[i];");
        script.AppendLine("            }");
        script.AppendLine("        }");
        script.AppendLine($"        Print( {inizioRiga} + y[i] + \";\" + clSezione[i] + \";\" + cdiSezione[i] + extra );");
        script.AppendLine("    }");
    }

    #endregion

    #region Polare del velivolo (piu superfici, sweep in alfa, piu deflessioni)

    /// <summary>
    /// Genera lo script della polare del velivolo: per ogni deflessione del gruppo di comando, uno sweep in alfa.
    /// </summary>
    /// <remarks>
    /// Input:
    ///   superfici: ala, piani di coda, ...; la PRIMA e l'ala di riferimento (Sref, bref, cref = S/b);
    ///   condizioni: Vinf, Rho, Mach, derapata e polo dei momenti (il baricentro); l'incidenza no,
    ///     la danno alfaDaGradi, alfaAGradi, numeroAlfa (passo costante, estremi compresi:
    ///     AlphaStart, AlphaEnd, AlphaNpts di VSPAEROSweep);
    ///   deflessioniGradi: valori di DeflectionAngle del gruppo di comando, uno sweep per valore;
    ///     vuota = un solo sweep con le deflessioni scritte nelle superfici mobili;
    ///   gruppoComando: nome della superficie mobile (= gruppo di comando VSPAERO) da muovere;
    ///     null = la prima superficie mobile di tipo Elevator;
    ///   cartellaLavoro: dove vanno script, modello e file di VSPAERO;
    ///   strisceSemiala: strisce in apertura per semiala, per ogni superficie;
    ///   calcolaDerivate: true = per ogni deflessione anche uno sweep -stab (derivate di stabilita in
    ///     ogni punto, compresi punto neutro X_np e margine statico SM di VSPAERO);
    ///   nomeFile: radice dei nomi dei file; null = nome unico generato (data, ora e un codice casuale);
    ///   resistenzaParassita: false = senza l'analisi ParasiteDrag (la fa un altro script della stessa polare);
    ///   fusoliera: facoltativa. Entra nel modello nascosta (fuori da SET_SHOWN, quindi fuori dalle
    ///     superfici sottili del VLM) e serve solo all'analisi ParasiteDrag (vedi <see cref="AggiungiModello"/>).
    /// Alla fine dello script, dopo gli sweep, l'analisi ParasiteDrag su tutti i Geom (SET_ALL), in SI
    /// espliciti (<see cref="AggiungiResistenzaParassita"/>): righe lette da <see cref="ResistenzaParassitaVsp.Leggi"/>.
    /// Output: <see cref="ScriptVspAero"/>; chi chiama scrive il testo in PercorsoScript, lo
    /// esegue (<see cref="EsecutoreVspScript"/>) e legge l'uscita con <see cref="PolareVspAero.Leggi"/>,
    /// che rifiuta l'uscita se lo script ha stampato righe <see cref="ScrittoreScriptVsp.PrefissoErrore"/>.
    /// Righe stampate: "AIRCODE;REF;Sref;bref;cref;Xcg;Ycg;Zcg", "AIRCODE;POLAR;de;alfa;CL;CDo;CDi;CD;CMy"
    /// (campi Alpha, CLtot, CDo, CDi, CDtot, CMytot del risultato VSPAERO_Polar), "AIRCODE;PLOAD;de;alfa;" con i campi
    /// di <see cref="AggiungiStampaStrisce"/> per ogni striscia di ogni punto (servono a <see cref="Xfoil.ResistenzaProfilo"/>) e, a richiesta,
    /// "AIRCODE;DERIV;de;alfa;nome;valore" (risultati VSPAERO_Stab, uno per alfa, alfa dal campo FC_AoA_).
    /// Con piu deflessioni il risultato contiene anche gli stessi sweep divisi in uno script per deflessione
    /// (<see cref="ScriptVspAero.Parti"/>), da eseguire insieme.
    /// Solleva ArgumentException con i problemi in italiano se i dati non sono validi.
    /// </remarks>
    public static ScriptVspAero ScriviPolare(
        IReadOnlyList<DefinizioneAla> superfici,
        CondizioneVolo condizioni,
        double alfaDaGradi,
        double alfaAGradi,
        int numeroAlfa,
        IReadOnlyList<double> deflessioniGradi,
        string? gruppoComando,
        string cartellaLavoro,
        int strisceSemiala = StrisceSemialaPolare,
        bool calcolaDerivate = false,
        string? nomeFile = null,
        DefinizioneFusoliera? fusoliera = null,
        bool resistenzaParassita = true)
    {
        IntervalloIncidenze incidenze = new(alfaDaGradi, alfaAGradi, numeroAlfa);
        (SuperficieMobile? gruppo, List<string> problemi) = ControllaPolare(superfici, incidenze, deflessioniGradi, gruppoComando, cartellaLavoro, strisceSemiala);
        problemi.AddRange(ControllaFusoliera(superfici, fusoliera));
        if (problemi.Count > 0)
            throw new ArgumentException(string.Join(" ", problemi));

        string radice = string.IsNullOrWhiteSpace(nomeFile)
            ? $"AirCoDe_Polare_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}"
            : nomeFile;
        string cartella = Path.GetFullPath(cartellaLavoro);
        string percorsoVsp3 = Path.Combine(cartella, radice + ".vsp3");
        string percorsoScript = Path.Combine(cartella, radice + ".vspscript");

        RiferimentiVspAero riferimenti = RiferimentiVspAero.Da(superfici[0], condizioni.PoloMomenti);

        /* Senza deflessioni chieste: un solo sweep, con la deflessione gia scritta nel gruppo (o 0). */
        bool muovi = deflessioniGradi.Count > 0;
        /* Una deflessione chiesta due volte si calcola una volta: due sweep uguali darebbero strisce doppie allo stesso punto. */
        IReadOnlyList<double> deflessioni = muovi ? [.. deflessioniGradi.Distinct()] : [gruppo?.DeflessioneGradi ?? 0.0];

        /* Il gruppo mosso riceve i valori dello sweep: la sua deflessione di partenza non conta. Scritta 0, lo script
           resta uguale quando si muove l'equilibratore e la polare gia calcolata resta valida. */
        if (muovi)
            superfici = [.. superfici.Select(superficie => superficie.Mobili.Any(mobile => mobile.Nome == gruppo!.Nome)
                ? superficie with { SuperficiMobili = [.. superficie.Mobili.Select(mobile => mobile.Nome == gruppo!.Nome ? mobile with { DeflessioneGradi = 0.0 } : mobile)] }
                : superficie)];

        StringBuilder script = new();
        script.AppendLine("// Polare VSPAERO generata da AirCoDe: non modificare a mano, rigenerare da Grasshopper.");
        script.AppendLine("void main()");
        script.AppendLine("{");

        AggiungiModello(script, superfici, fusoliera, percorsoVsp3, strisceSemiala);

        script.AppendLine($"    Print( {Riga("REF", riferimenti.Sref, riferimenti.Bref, riferimenti.Cref, riferimenti.Polo.X, riferimenti.Polo.Y, riferimenti.Polo.Z)} );");

        #region Parametro della deflessione del gruppo, trovato per nome dopo la rilettura del .vsp3

        if (muovi)
            AggiungiRicercaGruppo(script, gruppo!.Nome);

        #endregion

        #region Uno sweep in alfa per deflessione

        foreach (double deflessioneGradi in deflessioni)
        {
            string testoDeflessione = ScrittoreScriptVsp.Numero(deflessioneGradi);

            /* Blocco { } per deflessione: le variabili del calcolo rinascono a ogni giro. */
            script.AppendLine("    {");
            if (muovi)
            {
                script.AppendLine($"    SetParmVal( deflessione, {testoDeflessione} );");
                script.AppendLine("    Update();");
            }

            script.AppendLine("    int primoCarico = GetNumResults( \"VSPAERO_Load\" );");
            AggiungiCalcolo(script, condizioni, riferimenti, incidenze, stabilita: false);
            script.AppendLine("    string polare = FindLatestResultsID( \"VSPAERO_Polar\" );");
            script.AppendLine("    array<double> alfaPolare = GetDoubleResults( polare, \"Alpha\" );");
            script.AppendLine("    array<double> clPolare = GetDoubleResults( polare, \"CLtot\" );");
            script.AppendLine("    array<double> cdoPolare = GetDoubleResults( polare, \"CDo\" );");
            script.AppendLine("    array<double> cdiPolare = GetDoubleResults( polare, \"CDi\" );");
            script.AppendLine("    array<double> cdPolare = GetDoubleResults( polare, \"CDtot\" );");
            script.AppendLine("    array<double> cmyPolare = GetDoubleResults( polare, \"CMytot\" );");
            script.AppendLine("    for ( uint i = 0; i < alfaPolare.length(); i++ )");
            script.AppendLine($"        Print( \"{Prefisso};POLAR;{testoDeflessione};\" + {Cifre("alfaPolare[i]")} + \";\" + {Cifre("clPolare[i]")} + \";\" + {Cifre("cdoPolare[i]")} + \";\" + {Cifre("cdiPolare[i]")} + \";\" + {Cifre("cdPolare[i]")} + \";\" + {Cifre("cmyPolare[i]")} );");
            /* Un risultato VSPAERO_Load per alfa: quelli nati in questo giro, dall'indice "primoCarico" in poi. */
            script.AppendLine("    for ( int k = primoCarico; k < GetNumResults( \"VSPAERO_Load\" ); k++ )");
            script.AppendLine("    {");
            script.AppendLine("    string carichi = FindResultsID( \"VSPAERO_Load\", k );");
            script.AppendLine("    array<double> alfaCarico = GetDoubleResults( carichi, \"FC_AoA_\" );");
            script.AppendLine("    if ( alfaCarico.length() == 0 ) continue;");
            AggiungiStampaStrisce(script, $"\"{Prefisso};PLOAD;{testoDeflessione};\" + {Cifre("alfaCarico[0]")} + \";\"");
            script.AppendLine("    }");
            script.AppendLine("    }");

            if (calcolaDerivate)
            {
                /* Lo sweep -stab non da il risultato VSPAERO_Polar ma un VSPAERO_Stab per alfa (prova
                   vspscript 3.57.1): si stampano quelli nati in questo giro, dall'indice "primo" in poi. */
                script.AppendLine("    {");
                script.AppendLine("    int primo = GetNumResults( \"VSPAERO_Stab\" );");
                AggiungiCalcolo(script, condizioni, riferimenti, incidenze, stabilita: true);
                script.AppendLine("    for ( int k = primo; k < GetNumResults( \"VSPAERO_Stab\" ); k++ )");
                script.AppendLine("    {");
                script.AppendLine("        string stab = FindResultsID( \"VSPAERO_Stab\", k );");
                script.AppendLine("        array<double> alfaStab = GetDoubleResults( stab, \"FC_AoA_\" );");
                script.AppendLine("        array<string> nomiStab = GetAllDataNames( stab );");
                script.AppendLine("        for ( uint i = 0; i < nomiStab.length(); i++ )");
                script.AppendLine("        {");
                script.AppendLine("            if ( GetResultsType( stab, nomiStab[i] ) != DOUBLE_DATA ) continue;");
                script.AppendLine("            array<double> valore = GetDoubleResults( stab, nomiStab[i] );");
                script.AppendLine($"            if ( valore.length() > 0 && alfaStab.length() > 0 ) Print( \"{Prefisso};DERIV;{testoDeflessione};\" + {Cifre("alfaStab[0]")} + \";\" + nomiStab[i] + \";\" + {Cifre("valore[0]")} );");
                script.AppendLine("        }");
                script.AppendLine("    }");
                script.AppendLine("    }");
            }
        }

        #endregion

        /* Dopo gli sweep: ParasiteDrag rifa la geometria (CompGeom) e non deve toccare il modello di VSPAERO. Prima si rilegge il modello pulito:
           la geometria preparata per VSPAERO resta fra i Geom e falsa l'area bagnata dell'ala. Sull'MDM-01 30.14 m2 invece di 30.34, che con
           una maglia quattro volte piu fitta sono 30.37 (prova con vspscript 3.57.1, 27 dic 2026). */
        if (resistenzaParassita)
        {
            AggiungiRilettura(script, percorsoVsp3);
            AggiungiResistenzaParassita(script, condizioni, riferimenti, fusoliera);
        }

        ScrittoreScriptVsp.AggiungiControlloErrori(script);
        script.AppendLine("}");

        /* Gli sweep non dipendono l'uno dall'altro: uno script per deflessione, nella sua cartella. La resistenza parassita
           non dipende dalla deflessione e la calcola solo il primo. */
        ScriptVspAero[] parti = deflessioni.Count < 2 ? [] : [.. deflessioni.Select((deflessioneGradi, i) => ScriviPolare(superfici, condizioni,
            alfaDaGradi, alfaAGradi, numeroAlfa, [deflessioneGradi], gruppo!.Nome, Path.GetDirectoryName(CartellaEsclusiva.ModelloDiParte(percorsoVsp3, i))!, strisceSemiala, calcolaDerivate, radice, fusoliera, i == 0))];

        return new ScriptVspAero(script.ToString(), percorsoScript, percorsoVsp3, riferimenti) { Parti = parti };
    }

    /// <summary>
    /// Controlla i dati della polare e trova il gruppo di comando da muovere.
    /// </summary>
    /// <remarks>
    /// Input: gli stessi di <see cref="ScriviPolare"/>. Output: superficie mobile del gruppo (null se
    /// non c'e) e problemi in italiano, vuoti se tutto va bene.
    /// </remarks>
    private static (SuperficieMobile? Gruppo, List<string> Problemi) ControllaPolare(
        IReadOnlyList<DefinizioneAla> superfici, IntervalloIncidenze incidenze, IReadOnlyList<double> deflessioni,
        string? gruppoComando, string cartellaLavoro, int strisceSemiala)
    {
        List<string> problemi = [];

        if (superfici is null || superfici.Count == 0)
        {
            problemi.Add("Serve almeno una superficie (la prima e l'ala di riferimento).");
            return (null, problemi);
        }

        problemi.AddRange(ControllaSuperfici(superfici));
        problemi.AddRange(incidenze.Valida());

        if (deflessioni.Any(deflessione => !double.IsFinite(deflessione) || Math.Abs(deflessione) >= 60.0))
            problemi.Add("Le deflessioni devono essere numeri finiti con |d| < 60 gradi.");

        if (strisceSemiala < 2)
            problemi.Add("Servono almeno 2 strisce per semiala.");

        if (string.IsNullOrWhiteSpace(cartellaLavoro))
            problemi.Add("Serve la cartella di lavoro.");

        List<SuperficieMobile> mobili = [.. superfici.SelectMany(superficie => superficie.Mobili)];
        string? nomeGruppo = gruppoComando ?? mobili.FirstOrDefault(mobile => mobile.Tipo == TipoSuperficieMobile.Elevator)?.Nome;
        if (nomeGruppo is null)
        {
            if (deflessioni.Count > 0)
                problemi.Add("Deflessioni chieste ma nessun equilibratore (superficie mobile di tipo Elevator): indica il gruppo di comando per nome.");
            return (null, problemi);
        }

        /* Il gruppo si ritrova nello script per nome esatto: deve esserci una volta sola. */
        List<SuperficieMobile> trovati = [.. mobili.Where(mobile => string.Equals(mobile.Nome, nomeGruppo, StringComparison.Ordinal))];
        if (trovati.Count == 0)
            problemi.Add($"Nessuna superficie mobile si chiama \"{nomeGruppo}\".");
        else if (trovati.Count > 1)
            problemi.Add($"Piu superfici mobili si chiamano \"{nomeGruppo}\": il gruppo di comando da muovere deve essere unico.");

        return (trovati.FirstOrDefault(), problemi);
    }

    /// <summary>Controlla forma e nomi delle superfici di un modello OpenVSP. Output: problemi in italiano.</summary>
    internal static List<string> ControllaSuperfici(IReadOnlyList<DefinizioneAla> superfici)
        /* Il nome del Geom entra nei nomi delle superfici mobili ("<Geom>_Surf0_<nome>"): deve essere unico. */
        => [.. superfici.SelectMany(superficie => superficie.Valida().Select(problema => $"{superficie.Nome}: {problema}")),
            .. superfici.GroupBy(superficie => superficie.Nome, StringComparer.OrdinalIgnoreCase).Where(omonime => omonime.Count() > 1).Select(doppio => $"Due superfici si chiamano \"{doppio.Key}\": i nomi devono essere diversi.")];

    /// <summary>
    /// Controlla la fusoliera facoltativa del modello.
    /// </summary>
    /// <remarks>
    /// Input: superfici, fusoliera (null = nessuna).
    /// Output: problemi in italiano: quelli della fusoliera (<see cref="DefinizioneFusoliera.Valida"/>)
    /// e un nome uguale a quello di una superficie (i Geom si distinguono per nome nei risultati).
    /// </remarks>
    internal static List<string> ControllaFusoliera(IReadOnlyList<DefinizioneAla> superfici, DefinizioneFusoliera? fusoliera)
    {
        List<string> problemi = [];
        if (fusoliera is null)
            return problemi;

        problemi.AddRange(fusoliera.Valida().Select(problema => $"Fusoliera {fusoliera.Nome}: {problema}"));
        if (superfici is not null && superfici.Any(superficie => string.Equals(superficie.Nome, fusoliera.Nome, StringComparison.OrdinalIgnoreCase)))
            problemi.Add($"La fusoliera e una superficie si chiamano entrambe \"{fusoliera.Nome}\": i nomi devono essere diversi.");
        return problemi;
    }

    #endregion

    #region Modello, geometria e calcolo comuni ai due script

    /// <summary>
    /// Aggiunge una superficie nel suo blocco: ala, superfici mobili con i loro gruppi di comando, tassellazione dei tratti.
    /// </summary>
    internal static void AggiungiSuperficie(StringBuilder script, DefinizioneAla superficie, int strisceSemiala)
        => ScrittoreScriptVsp.AggiungiBlocco(script, blocco =>
        {
            ScrittoreScriptVsp.AggiungiAla(blocco, superficie);
            ScrittoreScriptVsp.AggiungiComandi(blocco, superficie);

            int[] puntiTratti = PuntiTassellazione(superficie, strisceSemiala);
            for (int i = 0; i < puntiTratti.Length; i++)
                blocco.AppendLine(ScrittoreScriptVsp.Parametro("SectTess_U", $"XSec_{i + 1}", puntiTratti[i]));
            blocco.AppendLine("    Update();");
        });

    /// <summary>
    /// Costruisce le superfici, le salva e le rilegge, e prepara la geometria VLM di VSPAERO.
    /// </summary>
    /// <remarks>
    /// Input: script dentro main(), superfici valide, fusoliera (null = nessuna), percorso del .vsp3,
    /// strisce per semiala.
    /// Output: nessuno. Ogni superficie sta nel suo blocco { }: ala, superfici mobili con i loro
    /// gruppi di comando, SectTess_U dei tratti. I gruppi si creano prima di WriteVSPFile, cosi
    /// restano nel .vsp3 riletto; VSPAEROComputeGeometry usa SET_SHOWN (vedi il remarks della classe).
    ///
    /// La fusoliera (<see cref="ScrittoreScriptVsp.AggiungiFusoliera"/>) va nel suo blocco e si
    /// nasconde (via da SET_SHOWN, dentro SET_NOT_SHOWN): le superfici sottili del VLM restano
    /// quelle di SET_SHOWN, gia verificate con i gruppi di comando, e GeomSet (corpi spessi) resta
    /// SET_NONE. La fusoliera serve solo a ParasiteDrag: prova con vspscript 3.57.1 sul modello tipo
    /// MDM-01 (21 dic 2026, scratchpad fase-b/vsp2, modo "spesso"), che polare e polo stessi, con
    /// la fusoliera nascosta, CL, CD e CMy restano identici a quelli senza fusoliera.
    ///
    /// Fusoliera come corpo spesso in VSPAERO (GeomSet = SET_NOT_SHOWN, maglia mista spessa e
    /// sottile): NON supportata. Stessa prova: VSPAERO accetta la maglia mista (7736 triangoli spessi,
    /// 3350 sottili) e tiene il gruppo di comando, ma il calcolo e 7 volte piu lento (133 s contro
    /// 19 s, 3 alfa x 2 deflessioni) e il margine statico non regge: con -stab ad alfa 4 il margine
    /// SM passa da 0.441 a 0.454 con delta_e -5 e da 0.442 a 0.487 con delta_e 0 (X_np 0.799 e
    /// 0.828 m: senza fusoliera 0.788 e 0.789). Cresce, e in modo diverso con la deflessione, mentre
    /// una fusoliera e destabilizzante (Raymer eq. 16.25, stima per questo modello circa -0.015);
    /// CL_alfa cala da 5.92 a 5.55 per radiante. Il CDo di VSPAERO non conteneva l'attrito del corpo.
    /// </remarks>
    private static void AggiungiModello(StringBuilder script, IReadOnlyList<DefinizioneAla> superfici, DefinizioneFusoliera? fusoliera, string percorsoVsp3, int strisceSemiala)
    {
        #region 1-2. Superfici, salvate e rilette

        foreach (DefinizioneAla superficie in superfici)
            AggiungiSuperficie(script, superficie, strisceSemiala);

        if (fusoliera is not null)
        {
            ScrittoreScriptVsp.AggiungiBlocco(script, blocco =>
            {
                ScrittoreScriptVsp.AggiungiFusoliera(blocco, fusoliera);
                blocco.AppendLine("    SetSetFlag( fusoliera, SET_SHOWN, false );");
                blocco.AppendLine("    SetSetFlag( fusoliera, SET_NOT_SHOWN, true );");
                blocco.AppendLine("    Update();");
            });
        }

        script.AppendLine($"    WriteVSPFile( {ScrittoreScriptVsp.Testo(percorsoVsp3)}, SET_ALL );");
        AggiungiRilettura(script, percorsoVsp3);

        #endregion

        #region 3. Geometria per VSPAERO (superfici sottili, VLM), senza Cp slicer

        script.AppendLine("    {");
        /* CpSliceFlag (contenitore VSPAEROSettings, gruppo VSPAERO) vale 1 e il modello ha una sezione
           di Cp predefinita: dopo ogni VSPAEROSweep OpenVSP lancia "vsploads -slice" sul .adb. AirCoDe
           non usa le sezioni di Cp. Prova con vspscript 3.57.1 (21 dic 2026, ala + orizzontale + deriva,
           8 incidenze con -stab, .adb di 40 MB): vsploads ha girato 14 minuti a una CPU senza finire. */
        script.AppendLine("    SetParmVal( FindParm( FindContainer( \"VSPAEROSettings\", 0 ), \"CpSliceFlag\", \"VSPAERO\" ), 0 );");
        script.AppendLine("    string geometria = \"VSPAEROComputeGeometry\";");
        script.AppendLine("    SetAnalysisInputDefaults( geometria );");
        script.AppendLine("    SetIntAnalysisInput( geometria, \"GeomSet\", {SET_NONE}, 0 );");
        script.AppendLine("    SetIntAnalysisInput( geometria, \"ThinGeomSet\", {SET_SHOWN}, 0 );");
        script.AppendLine("    ExecAnalysis( geometria );");
        script.AppendLine("    }");

        #endregion
    }

    /// <summary>Svuota il modello e rilegge quello salvato.</summary>
    private static void AggiungiRilettura(StringBuilder script, string percorsoVsp3)
    {
        script.AppendLine("    ClearVSPModel();");
        script.AppendLine($"    ReadVSPFile( {ScrittoreScriptVsp.Testo(percorsoVsp3)} );");
        script.AppendLine("    Update();");
    }

    /// <summary>
    /// Imposta ed esegue VSPAEROSweep sulle incidenze indicate, a un solo beta e Mach (variabili "calcolo", "risultati").
    /// </summary>
    /// <remarks>
    /// Input: script, condizioni, riferimenti espliciti, incidenze, stabilita = true per il calcolo delle
    /// derivate (UnsteadyType = STABILITY_DEFAULT, file .stab). Output: righe aggiunte allo script.
    /// Il modello di stallo di VSPAERO (StallModel, CLMax2D) resta spento: ai bordi delle superfici mobili le strisce hanno
    /// cl non veri, e le crede stallate gia in volo normale. Sull'MDM-01 a 4 gradi, con il CLMax2D di XFOIL (1.49), una
    /// striscia arrivava a cdo 1.34, CL passava da 0.4579 a 0.4516 e CDo da 0.0159 a 0.0170 (24 dic 2026).
    /// VSPAERO non ha un ingresso per il cd del profilo: quello di XFOIL lo mette <see cref="Xfoil.ResistenzaProfilo"/> sulle strisce.
    /// Nomi degli ingressi di VSPAEROSweep verificati con PrintAnalysisInputs (OpenVSP 3.57.1):
    /// RefFlag, Sref, bref, cref, AlphaStart, AlphaEnd, AlphaNpts, MachStart, BetaStart, Vinf, Rho,
    /// Xcg, Ycg, Zcg, ReCref, UnsteadyType.
    /// </remarks>
    private static void AggiungiCalcolo(StringBuilder script, CondizioneVolo condizioni, RiferimentiVspAero riferimenti, IntervalloIncidenze incidenze, bool stabilita)
    {
        script.AppendLine("    string calcolo = \"VSPAEROSweep\";");
        script.AppendLine("    SetAnalysisInputDefaults( calcolo );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"GeomSet\", {SET_NONE}, 0 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"ThinGeomSet\", {SET_SHOWN}, 0 );");
        /* RefFlag = 0: Sref, bref e cref sono quelli scritti qui, non quelli che OpenVSP ricaverebbe da un'ala. */
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"RefFlag\", {0}, 0 );");
        AggiungiNumero(script, "Sref", riferimenti.Sref);
        AggiungiNumero(script, "bref", riferimenti.Bref);
        AggiungiNumero(script, "cref", riferimenti.Cref);
        AggiungiNumero(script, "AlphaStart", incidenze.DaGradi);
        AggiungiNumero(script, "AlphaEnd", incidenze.Numero > 1 ? incidenze.AGradi : incidenze.DaGradi);
        script.AppendLine($"    array<int> puntiAlfa( 1, {incidenze.Numero} );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"AlphaNpts\", puntiAlfa, 0 );");
        /* Mach con la velocita del suono della corrente: quella della quota ISA se la corrente viene
           dall'atmosfera (Altitude del Wind Frame), altrimenti quella del livello del mare. */
        AggiungiNumero(script, "MachStart", condizioni.Mach);
        AggiungiNumero(script, "BetaStart", condizioni.DerapataGradi);
        /* Corrente in SI: i coefficienti non cambiano, ma il Reynolds (stima di CDo) e le
           grandezze dimensionali di VSPAERO si. */
        AggiungiNumero(script, "Vinf", condizioni.Corrente.Vinf);
        AggiungiNumero(script, "Rho", condizioni.Corrente.Rho);
        /* Polo dei momenti (Xcg, Ycg, Zcg): Cm, Cl e Cn escono attorno a questo punto. */
        AggiungiNumero(script, "Xcg", riferimenti.Polo.X);
        AggiungiNumero(script, "Ycg", riferimenti.Polo.Y);
        AggiungiNumero(script, "Zcg", riferimenti.Polo.Z);
        /* Il Reynolds si riferisce alla stessa lunghezza dei coefficienti, cref = S/b, con Rho e mu della corrente. */
        AggiungiNumero(script, "ReCref", condizioni.Reynolds(riferimenti.Cref));
        script.AppendLine("    array<int> unPunto( 1, 1 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"MachNpts\", unPunto, 0 );");
        script.AppendLine("    SetIntAnalysisInput( calcolo, \"BetaNpts\", unPunto, 0 );");
        if (stabilita)
            script.AppendLine("    SetIntAnalysisInput( calcolo, \"UnsteadyType\", {STABILITY_DEFAULT}, 0 );");
        script.AppendLine("    Update();");
        script.AppendLine("    string risultati = ExecAnalysis( calcolo );");
    }

    #endregion

    #region Resistenza parassita (analisi ParasiteDrag)

    /// <summary>
    /// Aggiunge l'analisi ParasiteDrag di tutto il modello, in unita SI esplicite, e la stampa dei risultati.
    /// </summary>
    /// <remarks>
    /// Input: script dentro main(), dopo gli sweep di VSPAERO; condizione di volo; riferimenti (Sref).
    /// Output: righe "AIRCODE;PARASITE;tipo;Swet;Lref;FineRat;FF;Re;PercLam;Cf;Q;CD;nome" per Geom e
    /// "AIRCODE;PARASITE_FC;rho;T;Vinf;Mach;Sref;CDtot", lette da <see cref="ResistenzaParassitaVsp.Leggi"/>.
    /// Con la fusoliera l'analisi si fa due volte; quella delle sole superfici stampa le stesse righe
    /// con PARASITE_ALONE e PARASITE_ALONE_FC.
    ///
    /// Unita, aria e Sref: <see cref="ScrittoreScriptVelivolo.CondizioneParassita"/>. GeomSet predefinito 1 e SET_SHOWN, che escluderebbe la
    /// fusoliera nascosta: si chiede SET_ALL.
    /// Le ruote che escono dalla fusoliera entrano solo nella seconda analisi, come aree di resistenza
    /// (<see cref="ScrittoreScriptVelivolo.AggiungiRuote"/>): righe "AIRCODE;PARASITE_EXTRA;CD;nome".
    /// Il tipo di ogni Geom (GetGeomTypeName di Comp_ID) distingue le superfici portanti ("Wing").
    /// ParasiteDrag rifa la geometria con CompGeom: per questo sta dopo gli sweep (il numero di Geom
    /// del modello non cambia, prova del 21 dic 2026, ma VSPAERO ha gia finito).
    /// </remarks>
    private static void AggiungiResistenzaParassita(StringBuilder script, CondizioneVolo condizioni, RiferimentiVspAero riferimenti, DefinizioneFusoliera? fusoliera)
    {
        /* Prima le sole superfici (SET_SHOWN: la fusoliera e nascosta), poi tutto il modello: la
           differenza di area bagnata e la parte di superfici dentro la fusoliera. */
        if (fusoliera is not null)
            AggiungiResistenzaParassita(script, condizioni, riferimenti, "SET_SHOWN", "PARASITE_ALONE");
        ScrittoreScriptVelivolo.AggiungiRuote(script, fusoliera);
        AggiungiResistenzaParassita(script, condizioni, riferimenti, "SET_ALL", "PARASITE");
    }

    /// <summary>Una analisi ParasiteDrag su un insieme di Geom.</summary>
    /// <remarks>Input: come sopra, piu l'insieme (costante di OpenVSP) e il tipo delle righe stampate.</remarks>
    private static void AggiungiResistenzaParassita(StringBuilder script, CondizioneVolo condizioni, RiferimentiVspAero riferimenti, string insieme, string tipoRiga)
    {
        script.AppendLine("    {");
        script.AppendLine("    string parassita = \"ParasiteDrag\";");
        script.AppendLine("    SetAnalysisInputDefaults( parassita );");
        script.AppendLine("    SetIntAnalysisInput( parassita, \"GeomSet\", {" + insieme + "}, 0 );");
        foreach (ScrittoreScriptVelivolo.ImpostazioneParassita voce in ScrittoreScriptVelivolo.CondizioneParassita(condizioni.Corrente, riferimenti.Sref))
            script.AppendLine($"    Set{(voce.Intera ? "Int" : "Double")}AnalysisInput( parassita, \"{voce.NellAnalisi}\", {{{voce.Valore}}}, 0 );");
        script.AppendLine("    string esitoParassita = ExecAnalysis( parassita );");

        string[] campi = ["Comp_Swet", "Comp_Lref", "Comp_FineRat", "Comp_FFOut", "Comp_Re", "Comp_PercLam", "Comp_Cf", "Comp_Q", "Comp_CD"];
        script.AppendLine("    array<string> @etichette = GetStringResults( esitoParassita, \"Comp_Label\", 0 );");
        script.AppendLine("    array<string> @geom = GetStringResults( esitoParassita, \"Comp_ID\", 0 );");
        for (int k = 0; k < campi.Length; k++)
            script.AppendLine($"    array<double> @campo{k} = GetDoubleResults( esitoParassita, \"{campi[k]}\", 0 );");
        script.AppendLine("    for ( uint i = 0; i < etichette.size(); i++ )");
        string valori = string.Join(" + \";\" + ", Enumerable.Range(0, campi.Length).Select(k => Cifre($"campo{k}[i]")));
        script.AppendLine($"        Print( \"{Prefisso};{tipoRiga};\" + GetGeomTypeName( geom[i] ) + \";\" + {valori} + \";\" + etichette[i] );");

        script.AppendLine("    for ( int i = 0; i < GetIntResults( esitoParassita, \"Num_Excres\", 0 )[0]; i++ )");
        script.AppendLine($"        Print( \"{Prefisso};{tipoRiga}_EXTRA;\" + {Cifre("GetDoubleResults( esitoParassita, \"Excres_Amount\", 0 )[i]")} + \";\" + GetStringResults( esitoParassita, \"Excres_Label\", 0 )[i] );");

        string[] condizione = ["FC_Rho", "FC_Temp", "FC_Vinf", "FC_Mach", "FC_Sref", "Total_CD_Total"];
        string valoriCondizione = string.Join(" + \";\" + ", condizione.Select(nome => Cifre($"GetDoubleResults( esitoParassita, \"{nome}\", 0 )[0]")));
        script.AppendLine($"    Print( \"{Prefisso};{tipoRiga}_FC;\" + {valoriCondizione} );");
        script.AppendLine("    }");
    }

    #endregion

    #region Scrittura degli ingressi numerici e delle righe di risultato

    /// <summary>Imposta un ingresso numerico di VSPAERO con un solo valore.</summary>
    private static void AggiungiNumero(StringBuilder script, string nome, double valore)
    {
        string variabile = "ingresso" + nome;
        script.AppendLine($"    array<double> {variabile}( 1, {ScrittoreScriptVsp.Numero(valore)} );");
        script.AppendLine($"    SetDoubleAnalysisInput( calcolo, \"{nome}\", {variabile}, 0 );");
    }

    /// <summary>
    /// Espressione AngelScript che scrive un numero con 13 cifre significative.
    /// </summary>
    /// <remarks>
    /// Input: espressione double dello script. Output: formatFloat( x, "e", 0, 12 ), per esempio
    /// "3.824194473070e-01". La concatenazione semplice ("" + x) da solo 6 cifre ("0.382419"):
    /// prova con vspscript 3.57.1. Il formato esponenziale si legge con NumberStyles.Float.
    /// </remarks>
    private static string Cifre(string espressione) => $"formatFloat( {espressione}, \"e\", 0, 12 )";

    /// <summary>Riga di risultato con numeri noti gia in C#: stringa AngelScript "AIRCODE;tipo;n1;n2;...".</summary>
    private static string Riga(string tipo, params double[] valori)
        => ScrittoreScriptVsp.Testo($"{Prefisso};{tipo};" + string.Join(";", valori.Select(ScrittoreScriptVsp.Numero)));

    #endregion

    #region Ripartizione delle strisce in apertura fra i tratti

    /// <summary>
    /// Ripartisce le strisce della semiala fra i tratti, in proporzione all'apertura di ciascuno.
    /// </summary>
    /// <remarks>
    /// Input: ala, strisce volute per semiala. Output: SectTess_U di ogni tratto.
    /// SectTess_U conta i punti di tassellazione del tratto, estremi compresi, quindi le
    /// strisce di un tratto sono SectTess_U - 1 (almeno 2 strisce per tratto). I pezzi di una punta raccordata
    /// contano come un tratto solo, con almeno una striscia ciascuno.
    /// </remarks>
    private static int[] PuntiTassellazione(DefinizioneAla ala, int strisceSemiala)
    {
        double aperturaTotale = ala.Tratti.Sum(tratto => tratto.Apertura);
        return [.. RaccordoEstremita.Gruppi(ala.Tratti).SelectMany(gruppo =>
        {
            double apertura = ala.Tratti.Skip(gruppo.Primo).Take(gruppo.Numero).Sum(tratto => tratto.Apertura);
            int strisce = Math.Max(Math.Max(2, gruppo.Numero), (int)Math.Round(strisceSemiala * apertura / aperturaTotale));
            return Enumerable.Range(0, gruppo.Numero).Select(i => strisce / gruppo.Numero + (i < strisce % gruppo.Numero ? 1 : 0) + 1);
        })];
    }

    #endregion
}
