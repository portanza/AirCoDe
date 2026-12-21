using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Geometria.Ali;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Polare aerodinamica del velivolo con VSPAERO: sweep in alfa per ogni deflessione dell'equilibratore,
/// e la tabella aerodinamica pronta per il solutore della planata.
/// </summary>
/// <remarks>
/// Input: superfici (Wing Definition; la prima e l'ala di riferimento: Sref = S, bref = b, cref = S/b),
/// condizione di volo (Wind Frame: Vinf, Rho, Mach e Reynolds della quota, polo dei momenti = baricentro),
/// incidenze da/a e numero, deflessioni del gruppo di comando (vuote = nessuno sweep in deflessione),
/// nome del gruppo (vuoto = il primo Elevator), Stability, cartella di OpenVSP, cartella di lavoro, Run.
/// Output: tabella aerodinamica (<see cref="TabellaAerodinamica"/>, alfa_B = Alpha di VSPAERO, delta_e,
/// CL = CLtot, CD = CDtot, Cm = CMytot al baricentro), polare (<see cref="PolareVspAero"/>), alberi di
/// Alpha, CL, CD, Cm con un ramo per deflessione, riferimenti, punto neutro X_np e margine statico SM
/// del .stab (solo con Stability), diario, sintesi.
/// Funzionamento, come VSPAERO Span Load: scrive lo script (<see cref="ScrittoreScriptVspAero.ScriviPolare"/>),
/// lo esegue con vspscript.exe (<see cref="EsecutoreVspScript"/>) senza aprire finestre e legge le righe
/// stampate (<see cref="PolareVspAero.Leggi"/>, che rifiuta l'uscita se lo script ha segnalato un
/// gruppo di comando non trovato o copie sbagliate). Qui c'e solo il cablaggio.
/// L'ultimo calcolo resta in memoria: se superfici, condizione e sweep non cambiano VSPAERO non riparte
/// (il nome dei file e fisso, cosi lo script e uguale a parita di dati).
/// </remarks>
[IoId("b9ef6b2e-0f58-4816-9d18-0aefe021378b")]
public sealed class VspAeroPolar_Component : ComponenteAirCoDe
{
    /// <summary>Radice fissa dei file nella cartella di lavoro: lo script resta uguale a parita di dati.</summary>
    private const string NomeFile = "AirCoDe_VSPAERO_Polar";

    #region Ultimo calcolo

    /* Script dell'ultimo calcolo riuscito e suoi risultati: chiave e valore della memoria. */
    private string? _scriptCalcolato;
    private PolareVspAero? _polareCalcolata;
    private string[] _diarioCalcolo = [];

    #endregion

    public VspAeroPolar_Component()
        : base(
            "VSPAERO Polar",
            "Aircraft aerodynamic polar with VSPAERO (vortex lattice) in the background: an alpha sweep for each elevator deflection, and the aero table for the glide trim.\n(Polare aerodinamica del velivolo con VSPAERO, vortex lattice, in sottofondo: uno sweep in alfa per ogni deflessione dell'equilibratore, e la tabella aerodinamica per l'equilibrio della planata.)",
            "VSP")
    {
    }

    public VspAeroPolar_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "polare-vspaero.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Surfaces", "Srf",
            "Lifting surfaces from Wing Definition, Horizontal Tail, Vertical Tail. The FIRST is the reference wing: Sref = S, bref = b, cref = S/b. Names must differ.\n(Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail. La PRIMA e l'ala di riferimento: Sref = S, bref = b, cref = S/b. I nomi devono essere diversi.)",
            Access.Twig);
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: Vinf, Rho, Mach and Reynolds (from Altitude if given), the frame Origin (CG) is the moment reference. Its AoA is not used: the sweep sets alpha.\n(Condizione di volo dal Wind Frame: Vinf, Rho, Mach e Reynolds, dalla quota se data; l'origine della terna, il baricentro, e il polo dei momenti. La sua incidenza non si usa: l'alfa la da lo sweep.)");
        /* 2 */ inputs.AddAngle("Alpha From", "A0",
            "First angle of attack of the sweep (AlphaStart).\n(Prima incidenza dello sweep, AlphaStart.)").Set(Angle.FromDegrees(-2.0));
        /* 3 */ inputs.AddAngle("Alpha To", "A1",
            "Last angle of attack of the sweep (AlphaEnd), included.\n(Ultima incidenza dello sweep, AlphaEnd, compresa.)").Set(Angle.FromDegrees(12.0));
        /* 4 */ inputs.AddInteger("Alpha Count", "An",
            "Number of angles of attack, equally spaced, ends included (AlphaNpts).\n(Numero di incidenze, a passo costante, estremi compresi, AlphaNpts.)").Set(8);
        /* 5 */ inputs.AddAngle("Elevator Deflections", "De",
            "Deflections of the control group, positive trailing edge down: one alpha sweep each. Empty = one sweep with the deflections written in the control surfaces (no Aero Table: it needs at least two).\n(Deflessioni del gruppo di comando, positive con il bordo d'uscita in basso: uno sweep in alfa per ciascuna. Vuoto = un solo sweep con le deflessioni scritte nelle superfici mobili; niente Aero Table, che ne vuole almeno due.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 6 */ inputs.AddText("Control Group", "Grp",
            "Name of the control surface (VSPAERO control group) to deflect. Empty = the first Elevator.\n(Nome della superficie mobile, gruppo di comando VSPAERO, da deflettere. Vuoto = il primo Elevator.)",
            Access.Item, Requirement.MayBeMissing);
        /* 7 */ inputs.AddBoolean("Stability", "Stab",
            "Also compute the stability derivatives (-stab) at every point: neutral point X_np and static margin SM. Much slower: one extra VSPAERO case per derivative (alpha, beta, p, q, r, Mach, U) at every point.\n(Calcola anche le derivate di stabilita, -stab, in ogni punto: punto neutro X_np e margine statico SM. Molto piu lento: in ogni punto VSPAERO risolve un caso in piu per derivata, alfa, beta, p, q, r, Mach, U.)").Set(false);
        /* 8 */ inputs.AddText("OpenVSP Folder", "VspDir",
            "Folder of the OpenVSP installation, containing vspscript.exe and vspaero.exe.\n(Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe.)");
        /* 9 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the script, the .vsp3 and the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)",
            Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddBoolean("Run", "Run",
            "Run VSPAERO. A polar takes from tens of seconds to minutes (with Stability): use a button, or a toggle you switch off after the run.\n(Esegue VSPAERO. Una polare richiede da decine di secondi a minuti, con Stability: usa un pulsante, o un interruttore da spegnere dopo il calcolo.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Aero Table", "Aero",
            "Aerodynamic table CL, CD, Cm (alpha_B, delta_e) about the CG, Sref and cref = S/b, for the glide trim solver. Empty with fewer than two deflections.\n(Tabella aerodinamica CL, CD, Cm in funzione di alfa_B e delta_e, al baricentro, con Sref e cref = S/b, per il solutore della planata. Vuota con meno di due deflessioni.)");
        /* 1 */ outputs.AddGeneric("Polar", "Pol",
            "The VSPAERO polar: every point (deflection, alpha, CL, CDo, CDi, CD, CMy), the references and, with Stability, the derivatives.\n(La polare di VSPAERO: ogni punto, deflessione, alfa, CL, CDo, CDi, CD, CMy, i riferimenti e, con Stability, le derivate.)");
        /* 2 */ outputs.AddNumber("Alpha", "A",
            "Angle of attack in degrees: one branch per deflection, in the order of Deflections (ascending).\n(Incidenza in gradi: un ramo per deflessione, in ordine crescente di deflessione.)", Access.Tree);
        /* 3 */ outputs.AddNumber("CL", "CL",
            "Lift coefficient CLtot on Sref, same tree as Alpha.\n(Coefficiente di portanza CLtot su Sref, stesso albero di Alpha.)", Access.Tree);
        /* 4 */ outputs.AddNumber("CD", "CD",
            "Drag coefficient CDtot = CDo + CDi on Sref, same tree as Alpha. Fuselage drag is not included.\n(Coefficiente di resistenza CDtot = CDo + CDi su Sref, stesso albero di Alpha. La fusoliera non c'e.)", Access.Tree);
        /* 5 */ outputs.AddNumber("Cm", "Cm",
            "Pitching moment coefficient CMytot about the CG (moment reference), on Sref and cref, positive nose up; same tree as Alpha.\n(Coefficiente di momento di beccheggio CMytot attorno al baricentro, su Sref e cref, positivo cabrante; stesso albero di Alpha.)", Access.Tree);
        /* 6 */ outputs.AddNumber("Sref", "Sref", "Reference area in m2: area of the first surface.\n(Superficie di riferimento in m2: quella della prima superficie.)");
        /* 7 */ outputs.AddNumber("bref", "bref", "Reference span in m: span of the first surface.\n(Apertura di riferimento in m: quella della prima superficie.)");
        /* 8 */ outputs.AddNumber("cref", "cref", "Reference chord in m: S/b of the first surface (not the MAC).\n(Corda di riferimento in m: S/b della prima superficie, non la MAC.)");
        /* 9 */ outputs.AddNumber("Neutral Point X", "Xnp",
            "Neutral point X_np in metres, OpenVSP axes (X aft, from the model origin), from the VSPAERO .stab; one branch per deflection, one value per alpha. Only with Stability.\n(Punto neutro X_np in metri, terna OpenVSP, X verso coda dall'origine del modello, dal .stab di VSPAERO; un ramo per deflessione, un valore per alfa. Solo con Stability.)", Access.Tree);
        /* 10 */ outputs.AddNumber("Static Margin", "SM",
            "Static margin SM = (X_np - X_cg) / cref, fraction of cref, from the VSPAERO .stab; same tree as Neutral Point X. Only with Stability.\n(Margine statico SM = (X_np - X_cg) / cref, in frazione di cref, dal .stab di VSPAERO; stesso albero di Neutral Point X. Solo con Stability.)", Access.Tree);
        /* 11 */ outputs.AddText("Log", "Log",
            "Files written and what OpenVSP / VSPAERO printed.\n(File scritti e cosa hanno stampato OpenVSP e VSPAERO.)", Access.Twig);
        /* 12 */ outputs.AddText("Summary", "Sum",
            "Short summary: references, flight condition, and per deflection CL_alpha, maximum L/D and -dCm/dCL (static margin from the polar).\n(Sintesi: riferimenti, condizione di volo e, per deflessione, CL_alfa, efficienza massima e -dCm/dCL, margine statico dalla polare.)");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        if (!accesso.GetIPears(0, out IPear[] datiSuperfici)) return;
        List<DefinizioneAla> superfici = [];
        foreach (IPear dato in datiSuperfici)
        {
            if (!AlaConProfili.Prova(dato?.Item, out AlaConProfili superficie))
            {
                diagnostica.Errore("Surfaces", "Un elemento non e una definizione di superficie: collega Wing Definition, Horizontal Tail o Vertical Tail.");
                return;
            }
            superfici.Add(superficie.Definizione);
        }

        if (!accesso.GetItem(1, out object datoCondizione)) return;
        if (datoCondizione is not CondizioneVolo condizione)
        {
            diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame (con Vinf).");
            return;
        }

        accesso.GetItem(2, out Angle alfaDa);
        accesso.GetItem(3, out Angle alfaA);
        accesso.GetItem(4, out int numeroAlfa);
        double[] deflessioni = accesso.GetItemArray(5, out Angle[] angoli) ? [.. angoli.Select(angolo => angolo.Degrees)] : [];
        string? gruppo = accesso.GetItem(6, out string testoGruppo) && !string.IsNullOrWhiteSpace(testoGruppo) ? testoGruppo.Trim() : null;
        accesso.GetItem(7, out bool stabilita);
        accesso.GetItem(8, out string cartellaOpenVsp);
        if (!accesso.GetItem(9, out string cartellaLavoro) || string.IsNullOrWhiteSpace(cartellaLavoro))
            cartellaLavoro = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", "VSPAERO");
        accesso.GetItem(10, out bool esegui);

        #endregion

        #region Script e calcolo (o ultimo calcolo, se nulla e cambiato)

        ScriptPolareVspAero script;
        try
        {
            script = ScrittoreScriptVspAero.ScriviPolare(superfici, condizione, alfaDa.Degrees, alfaA.Degrees, numeroAlfa,
                deflessioni, gruppo, cartellaLavoro, calcolaDerivate: stabilita, nomeFile: NomeFile);
        }
        catch (ArgumentException eccezione)
        {
            diagnostica.Errore("Dati della polare", eccezione.Message);
            return;
        }

        if (script.Testo != _scriptCalcolato)
        {
            if (!esegui)
            {
                diagnostica.Avviso("Run", "Superfici, condizione o sweep cambiati: attiva Run per calcolare la polare con VSPAERO.");
                return;
            }

            if (string.IsNullOrWhiteSpace(cartellaOpenVsp))
            {
                diagnostica.Errore("OpenVSP Folder", "Serve la cartella di installazione di OpenVSP.");
                return;
            }

            if (!Calcola(script, cartellaOpenVsp, diagnostica))
            {
                accesso.SetTwig(11, _diarioCalcolo, null, null);
                return;
            }
        }

        PolareVspAero polare = _polareCalcolata!;

        #endregion

        #region Uscite

        IReadOnlyList<string> problemiTabella = polare.ValidaTabella();
        if (problemiTabella.Count == 0)
            accesso.SetItem(0, polare.Tabella(0.0, "VSPAERO"));
        else
            diagnostica.Avviso("Aero Table", "Tabella non costruita: " + string.Join(" ", problemiTabella) + " Servono almeno due Elevator Deflections.");

        accesso.SetItem(1, polare);

        IReadOnlyList<double> valoriDeflessione = polare.Deflessioni;
        RigaPolareVspAero[][] curve = [.. valoriDeflessione.Select(d => polare.Curva(d).ToArray())];
        accesso.SetTree(2, Garden.TreeFromArrays(curve.Select(c => c.Select(r => r.IncidenzaGradi).ToArray()).ToArray(), null, null));
        accesso.SetTree(3, Garden.TreeFromArrays(curve.Select(c => c.Select(r => r.CL).ToArray()).ToArray(), null, null));
        accesso.SetTree(4, Garden.TreeFromArrays(curve.Select(c => c.Select(r => r.CD).ToArray()).ToArray(), null, null));
        accesso.SetTree(5, Garden.TreeFromArrays(curve.Select(c => c.Select(r => r.CMy).ToArray()).ToArray(), null, null));
        accesso.SetItem(6, polare.Riferimenti.Sref);
        accesso.SetItem(7, polare.Riferimenti.Bref);
        accesso.SetItem(8, polare.Riferimenti.Cref);

        /* Curve con meno incidenze di quelle chieste: punti che VSPAERO non ha restituito (righe "nan" saltate). */
        int incompleti = curve.Count(c => c.Length != numeroAlfa);
        if (incompleti > 0)
            diagnostica.Avviso("Polar", $"{incompleti} curve su {curve.Length} non hanno tutte le {numeroAlfa} incidenze: vedi il diario.");

        if (stabilita)
        {
            PuntoDerivateVspAero[][] punti = [.. valoriDeflessione.Select(d => polare.Derivate
                .Where(p => Math.Abs(p.DeflessioneGradi - d) < 1e-9).OrderBy(p => p.IncidenzaGradi).ToArray())];
            accesso.SetTree(9, Garden.TreeFromArrays(punti.Select(c => c.Select(p => p.PuntoNeutroX ?? double.NaN).ToArray()).ToArray(), null, null));
            accesso.SetTree(10, Garden.TreeFromArrays(punti.Select(c => c.Select(p => p.MargineStatico ?? double.NaN).ToArray()).ToArray(), null, null));
            if (punti.Any(c => c.Length == 0 || c.Any(p => p.PuntoNeutroX is null || p.MargineStatico is null)))
                diagnostica.Avviso("Stability", "VSPAERO non ha restituito X_np e SM in tutti i punti: vedi il diario (righe AIRCODE;DERIV).");
        }

        accesso.SetTwig(11, _diarioCalcolo, null, null);
        accesso.SetItem(12, Sintesi(polare, condizione, curve));

        #endregion
    }

    #region Esecuzione di VSPAERO

    /// <summary>
    /// Scrive lo script, lo esegue e conserva la polare come ultimo calcolo.
    /// </summary>
    /// <remarks>
    /// Input: script della polare, cartella di OpenVSP, diagnostica.
    /// Output: true se la polare e leggibile e lo script non ha segnalato errori; altrimenti false con
    /// errore (i problemi di <see cref="PolareVspAero.Leggi"/>) e diario.
    /// </remarks>
    private bool Calcola(ScriptPolareVspAero script, string cartellaOpenVsp, IDiagnostica diagnostica)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(script.PercorsoScript)!);
        File.WriteAllText(script.PercorsoScript, script.Testo);

        /* Una polare con le derivate fa decine di casi VSPAERO: un'ora come limite. */
        EsitoVspScript esito = EsecutoreVspScript.Esegui(cartellaOpenVsp, script.PercorsoScript, secondiMassimi: 3600);

        List<string> diario = [$"Script: {script.PercorsoScript}", $"Model: {script.PercorsoVsp3}"];
        diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        IReadOnlyList<string> problemi = [];
        PolareVspAero? polare = esito.Riuscita ? PolareVspAero.Leggi(esito.Uscita, out problemi) : null;
        if (polare is null)
        {
            /* Il diario resta visibile anche quando il calcolo non riesce. */
            _scriptCalcolato = null;
            _polareCalcolata = null;
            _diarioCalcolo = [.. diario];
            diagnostica.Errore("VSPAERO", esito.Riuscita
                ? string.Join(" ", problemi)
                : $"vspscript terminato con codice {esito.CodiceUscita}: {diario.LastOrDefault()}");
            return false;
        }

        _scriptCalcolato = script.Testo;
        _polareCalcolata = polare;
        _diarioCalcolo = [.. diario];
        return true;
    }

    #endregion

    #region Sintesi

    /// <summary>
    /// Testo di sintesi: riferimenti, condizione di volo e una riga per deflessione.
    /// </summary>
    /// <remarks>
    /// Input: polare, condizione di volo, curve per deflessione (incidenza crescente).
    /// Output: righe di testo. Per ogni deflessione: CL_alfa [1/grado] e -dCm/dCL dalla retta dei
    /// minimi quadrati sui punti della curva (per un velivolo lineare -dCm/dCL = (X_np - X_cg)/cref,
    /// il margine statico), efficienza massima CL/CD fra i punti e la sua incidenza; con Stability,
    /// X_np e SM medi di VSPAERO.
    /// </remarks>
    private static string Sintesi(PolareVspAero polare, CondizioneVolo condizione, RigaPolareVspAero[][] curve)
    {
        System.Text.StringBuilder testo = new();
        RiferimentiVspAero riferimenti = polare.Riferimenti;
        CorrenteAsintotica corrente = condizione.Corrente;

        testo.AppendLine("VSPAERO POLAR / POLARE (VLM, thin surfaces / superfici sottili)");
        testo.AppendLine($"  Sref {riferimenti.Sref:F3} m2   bref {riferimenti.Bref:F3} m   cref {riferimenti.Cref:F4} m (S/b)");
        testo.AppendLine($"  Moment ref. / polo (CG): ({riferimenti.Polo.X:F3}, {riferimenti.Polo.Y:F3}, {riferimenti.Polo.Z:F3}) m, VSP axes");
        testo.AppendLine($"  Vinf {corrente.Vinf:F2} m/s   Rho {corrente.Rho:F5} kg/m3   Mach {corrente.Mach:F4}   Re(cref) {corrente.Reynolds(riferimenti.Cref):0}"
                         + (corrente.Quota is double quota ? $"   ISA h {quota:0} m" : "   (sea level a, mu / a, mu al livello del mare)"));
        testo.AppendLine();
        testo.AppendLine("  de [deg]  CL_alpha [1/deg]  -dCm/dCL   (L/D)max  at alpha" + (polare.Derivate.Count > 0 ? "   X_np [m]   SM" : ""));

        foreach (RigaPolareVspAero[] curva in curve)
        {
            if (curva.Length == 0) continue;
            double deflessione = curva[0].DeflessioneGradi;
            double pendenzaCL = curva.Length > 1 ? Pendenza(curva.Select(r => r.IncidenzaGradi), curva.Select(r => r.CL)) : double.NaN;
            double pendenzaCm = curva.Length > 1 ? Pendenza(curva.Select(r => r.CL), curva.Select(r => r.CMy)) : double.NaN;
            RigaPolareVspAero migliore = curva.Where(r => r.CD > 0).MaxBy(r => r.CL / r.CD) ?? curva[0];

            string riga = $"  {deflessione,7:0.##}   {pendenzaCL,12:F5}     {-pendenzaCm,8:F4}   {migliore.CL / migliore.CD,8:F2}  {migliore.IncidenzaGradi,6:0.##}";
            PuntoDerivateVspAero[] punti = [.. polare.Derivate.Where(p => Math.Abs(p.DeflessioneGradi - deflessione) < 1e-9 && p.PuntoNeutroX is not null && p.MargineStatico is not null)];
            if (punti.Length > 0)
                riga += $"   {punti.Average(p => p.PuntoNeutroX!.Value),8:F4}   {punti.Average(p => p.MargineStatico!.Value),6:F4}";
            testo.AppendLine(riga);
        }

        testo.Append("  CD without fuselage / senza fusoliera: add DeltaCD0 in the trim if needed");
        return testo.ToString();
    }

    /// <summary>Pendenza della retta dei minimi quadrati y = a + b x; NaN se le x coincidono.</summary>
    private static double Pendenza(IEnumerable<double> x, IEnumerable<double> y)
    {
        double[] xs = [.. x], ys = [.. y];
        double mediaX = xs.Average(), mediaY = ys.Average();
        double sxx = xs.Sum(v => (v - mediaX) * (v - mediaX));
        double sxy = xs.Zip(ys, (a, b) => (a - mediaX) * (b - mediaY)).Sum();
        return sxx > 0.0 ? sxy / sxx : double.NaN;
    }

    #endregion
}
