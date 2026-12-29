using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Profili;
using AirCoDe.Aeronautica.Xfoil;
using AirCoDe.Geometria.Profili;
using AirCoDe.Infrastruttura;
using AirCoDe.Interfaccia;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Polare di un profilo con XFOIL: cl, cd, cm e transizione in funzione dell'incidenza, per uno o piu Reynolds.
/// </summary>
/// <remarks>
/// Input: profilo (Airfoil From File), numeri di Reynolds, Ncrit, incidenze da/a e passo, cartella di XFOIL, cartella di
/// lavoro. Output: polari (<see cref="PolareProfilo"/>), alberi dei valori con un ramo per Reynolds, cl massimo,
/// sintesi e diario. I diagrammi si vedono dentro il componente e, con doppio clic, in una finestra con zoom.
///
/// Sono coefficienti di sezione: niente resistenza indotta. VSPAERO non puo darli, perche stima l'attrito con una
/// formula uguale per tutti i profili. Il profilo e quello del file .dat, lo stesso che riceve OpenVSP.
/// Il calcolo sta in <see cref="EsecutoreXfoil"/> e gira in secondo piano (<see cref="GestoreCalcoli{T}"/>); l'ultimo
/// riuscito resta su disco (<see cref="ArchivioCalcolo"/>): riaprendo il file la polare c'e subito. Qui c'e solo il cablaggio.
/// </remarks>
[IoId("3c7e52d4-9a0b-4d1f-8f63-b1d5a9e0c274")]
public sealed class AirfoilPolar_Component : ComponenteAirCoDe
{
    #region Indici degli ingressi

    private const int IngressoProfilo = 0;
    private const int IngressoReynolds = 1;
    private const int IngressoNcrit = 2;
    private const int IngressoAlfaDa = 3;
    private const int IngressoAlfaA = 4;
    private const int IngressoPasso = 5;
    private const int IngressoCartellaXfoil = 6;
    private const int IngressoCartellaLavoro = 7;
    private const int IngressoMostrato = 8;

    /// <summary>Reynolds usati se l'ingresso e vuoto: quelli delle corde di un aliante, dalla punta alla radice.</summary>
    private static readonly double[] ReynoldsPredefiniti = [1e6, 2e6, 3e6];

    #endregion

    #region Nome, descrizione e icona del componente

    public AirfoilPolar_Component()
        : base(
            "Airfoil Polar",
            "Section polar of an airfoil with XFOIL in the background: cl, cd, cm and boundary layer transition, one curve per Reynolds number. Double-click to open the diagrams in a window.\n(Polare di un profilo con XFOIL, in sottofondo: cl, cd, cm e transizione dello strato limite, una curva per numero di Reynolds. Doppio clic per aprire i diagrammi in una finestra.)",
            "Analysis")
    {
    }

    public AirfoilPolar_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "polare-profilo.png";

    /// <inheritdoc />
    internal override bool Analisi => true;

    /// <inheritdoc />
    internal override IReadOnlyList<string> IngressiTolti => ["Run"];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Airfoil", "Af",
            "Airfoil from Airfoil From File. The points of its .dat file are used, the same that OpenVSP reads.\n(Profilo da Airfoil From File. Si usano i punti del suo file .dat, gli stessi che legge OpenVSP.)");
        /* 1 */ inputs.AddNumber("Reynolds", "Re",
            "The Reynolds number puts together the speed and the size of the airfoil: the drag and the stall of the same airfoil change with it. At sea level it is the speed in m/s times the chord in metres times 68 500: for example 30 m/s and a chord of 0.8 m give about 1.6 million. Several values can be given, and each one draws its own curve. If the input is empty, 1, 2 and 3 million are used, the values of the chords of a sailplane from tip to root. If these polars go to the input Airfoil Polars of the VSPAERO components, the values must go from that of the smallest tip chord to that of the root chord.\n(Il numero di Reynolds mette insieme la velocita e la grandezza del profilo: con lui cambiano la resistenza e lo stallo dello stesso profilo. Al livello del mare si trova moltiplicando la velocita in m/s per la corda in metri e per 68 500: per esempio 30 m/s e una corda di 0.8 m danno circa 1.6 milioni. Si possono dare piu valori: ognuno disegna la sua curva. Se l'ingresso resta vuoto si usano 1, 2 e 3 milioni, i valori delle corde di un aliante dall'estremita alla radice. Se queste polari vanno all'ingresso Airfoil Polars dei componenti VSPAERO, i valori devono andare da quello della corda di estremita piu piccola a quello della corda alla radice.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 2 */ inputs.AddNumber("Ncrit", "Ncr",
            "How calm the air is (e^n transition method): 9 = average wind tunnel, 11 to 13 = sailplane in calm air, 4 to 8 = turbulent air or dirty surface.\n(Quanto e calma l'aria, metodo e^n per la transizione: 9 = galleria del vento media, da 11 a 13 = aliante in aria calma, da 4 a 8 = aria turbolenta o superficie sporca.)").Set(9.0);
        /* 3 */ inputs.AddAngle("Alpha From", "A0",
            "First angle of attack.\n(Prima incidenza.)").Set(Angle.FromDegrees(-6.0));
        /* 4 */ inputs.AddAngle("Alpha To", "A1",
            "Last angle of attack: go beyond the stall to find cl max.\n(Ultima incidenza: vai oltre lo stallo per trovare il cl massimo.)").Set(Angle.FromDegrees(18.0));
        /* 5 */ inputs.AddAngle("Alpha Step", "dA",
            "Step between angles of attack; small steps help XFOIL to converge.\n(Passo fra le incidenze; passi piccoli aiutano XFOIL a convergere.)").Set(Angle.FromDegrees(0.5));
        /* 6 */ inputs.AddText("XFOIL Folder", "XfDir",
            "Folder that contains xfoil.exe.\n(Cartella che contiene xfoil.exe.)");
        /* 7 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the XFOIL files; empty = %TEMP%\\AirCoDe\\XFOIL.\n(Cartella per i file di XFOIL; vuoto = %TEMP%\\AirCoDe\\XFOIL.)",
            Access.Item, Requirement.MayBeMissing);
        /* 8 */ inputs.AddInteger("Shown Airfoil", "Show",
            "With several airfoils, the one drawn in the diagrams: 1 = the first, 2 = the second and so on; 0 = compare them all, one curve each at the middle Reynolds number. It changes the drawing only: Polars always gives them all.\n(Con piu profili, quello disegnato nei diagrammi: 1 = il primo, 2 = il secondo e cosi via; 0 = il confronto fra tutti, una curva ciascuno al Reynolds di mezzo. Cambia solo il disegno: Polars li da sempre tutti.)").Set(1);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Polars", "Pol", "The section polars, one per Reynolds number.\n(Le polari di sezione, una per numero di Reynolds.)", Access.Twig);
        /* 1 */ outputs.AddNumber("Alpha", "A", "Converged angles of attack in degrees: one branch per Reynolds number.\n(Incidenze convergenti in gradi: un ramo per numero di Reynolds.)", Access.Tree);
        /* 2 */ outputs.AddNumber("cl", "cl", "Section lift coefficient, same tree as Alpha.\n(Coefficiente di portanza di sezione, stesso albero di Alpha.)", Access.Tree);
        /* 3 */ outputs.AddNumber("cd", "cd", "Section drag coefficient, friction plus pressure, same tree as Alpha.\n(Coefficiente di resistenza di sezione, attrito piu pressione, stesso albero di Alpha.)", Access.Tree);
        /* 4 */ outputs.AddNumber("cm", "cm", "Section moment coefficient about the quarter chord, positive nose up, same tree as Alpha.\n(Coefficiente di momento di sezione al quarto di corda, positivo cabrante, stesso albero di Alpha.)", Access.Tree);
        /* 5 */ outputs.AddNumber("Transition Upper", "XtrU", "Transition point on the upper surface, x/c; 1 = laminar to the trailing edge. Same tree as Alpha.\n(Punto di transizione sul dorso, x/c; 1 = laminare fino al bordo d'uscita. Stesso albero di Alpha.)", Access.Tree);
        /* 6 */ outputs.AddNumber("Transition Lower", "XtrL", "Transition point on the lower surface, x/c. Same tree as Alpha.\n(Punto di transizione sul ventre, x/c. Stesso albero di Alpha.)", Access.Tree);
        /* 7 */ outputs.AddNumber("cl max", "clmax", "Maximum section lift coefficient, one per Reynolds number; see Summary if the stall was not reached.\n(Coefficiente di portanza massimo di sezione, uno per numero di Reynolds; vedi Summary se lo stallo non e stato raggiunto.)", Access.Twig);
        /* 8 */ outputs.AddText("Summary", "Sum", "Notable values of each polar.\n(Valori notevoli di ogni polare.)");
        /* 9 */ outputs.AddText("Log", "Log", "Files used and what XFOIL reported.\n(File usati e cosa ha detto XFOIL.)", Access.Twig);
    }

    #endregion

    #region Calcoli in secondo piano e polari della soluzione in corso

    /// <summary>Calcoli in secondo piano e memoria dei casi gia calcolati.</summary>
    /// <remarks>Riuscito solo se completo: un risultato a meta si mostra e al ricalcolo si rifa.</remarks>
    private readonly GestoreCalcoli<EsitoPolariProfilo> _calcoli = new(esito => esito.Completo);

    /* Polari di tutti i profili della soluzione in corso: finiscono negli stessi diagrammi. */
    private readonly List<PolareProfilo> _polari = [];

    /* Profilo da disegnare: 1 = il primo, 0 = il confronto. */
    private int _mostrato = 1;

    /* Ultimi diagrammi (per la finestra che si apre fuori dalla soluzione) e il messaggio che li sostituisce. */
    private volatile IReadOnlyList<Diagramma> _ultimiDiagrammi = [];
    private volatile string? _messaggio;

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni)
    {
        /* Una soluzione gia annullata puo arrivare dopo quella nuova: non deve toccarne le polari. */
        if (gettone.IsCancellationRequested) return;
        _polari.Clear();
        _messaggio = Spenta ? TestoSpenta : null;
        _calcoli.ApriGiro(gettone, iterazioni);
    }

    /// <inheritdoc />
    /// <remarks>Canvas e finestra vivono sul thread dell'interfaccia: AsyncInvoke ci porta le chiamate.</remarks>
    protected override void ChiudiGiro(CancellationToken gettone)
    {
        _calcoli.ChiudiGiro(gettone);
        /* Soluzione annullata: restano i diagrammi di prima, in attesa di quella nuova. */
        if (gettone.IsCancellationRequested) return;
        (IReadOnlyList<PolareProfilo> scelte, string? posto) = DiagrammiProfilo.Scegli([.. _polari], _mostrato);
        IReadOnlyList<Diagramma> diagrammi = DiagrammiProfilo.Costruisci(scelte, posto);
        string? messaggio = _messaggio;
        _ultimiDiagrammi = diagrammi;
        Eto.Forms.Application.Instance.AsyncInvoke(() =>
        {
            _finestra?.Mostra(diagrammi, messaggio);
            (Attributes as AttributiDiagrammi)?.Mostra(diagrammi, messaggio);
        });
    }

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcoli.Ferma();

    #endregion

    #region Polare: dagli ingressi alle uscite

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        if (!accesso.GetItem(IngressoProfilo, out object datoProfilo)) return;
        if (datoProfilo is not ProfiloAla profiloAla)
        {
            diagnostica.Errore("Airfoil", "Serve l'uscita Airfoil di Airfoil From File.");
            return;
        }

        double[] reynolds = LeggiLista<double>(accesso, IngressoReynolds) is { Length: > 0 } letti ? [.. letti.Distinct()] : ReynoldsPredefiniti;
        accesso.GetItem(IngressoNcrit, out double ncrit);
        accesso.GetItem(IngressoAlfaDa, out Angle alfaDa);
        accesso.GetItem(IngressoAlfaA, out Angle alfaA);
        accesso.GetItem(IngressoPasso, out Angle passo);
        accesso.GetItem(IngressoCartellaXfoil, out string cartellaXfoil);
        string cartellaLavoro = LeggiCartellaLavoro(accesso, IngressoCartellaLavoro, "XFOIL");
        accesso.GetItem(IngressoMostrato, out int mostrato);

        ProfiloAerodinamico profilo;
        try
        {
            profilo = new ImportatoreProfiloAerodinamico().ImportaDaFile(profiloAla.File, profiloAla.Nome);
        }
        catch (Exception eccezione) when (eccezione is System.IO.IOException or UnauthorizedAccessException or ArgumentException or System.IO.InvalidDataException)
        {
            diagnostica.Errore("Airfoil", $"File del profilo non letto: {eccezione.Message}");
            return;
        }

        RichiestaPolareProfilo richiesta = new(profilo, reynolds, ncrit, alfaDa.Degrees, alfaA.Degrees, passo.Degrees);
        if (richiesta.Valida() is { Count: > 0 } problemi)
        {
            diagnostica.Errore("Dati della polare", string.Join(" ", problemi));
            return;
        }

        #endregion

        #region Calcolo, o ultimo calcolo se nulla e cambiato

        /* La chiave e tutto quello che XFOIL riceve: profilo e comandi. Ogni chiave ha la sua cartella, cosi due
           componenti non si scambiano i file. */
        string chiave = richiesta.FileProfilo() + string.Join("\n", reynolds.SelectMany(valore => Enumerable.Range(0, richiesta.NumeroSerie).Select(serie => richiesta.Comandi(valore, "", "", serie))));
        string cartella = System.IO.Path.Combine(cartellaLavoro, NomeCartella(profilo.Codice, chiave));
        string archivio = System.IO.Path.Combine(cartella, "calcolo.saved.txt");
        if (!_calcoli.Conosce(chiave) && ArchivioCalcolo.Leggi(archivio, chiave) is string salvato
            && EsecutoreXfoil.Rileggi(salvato.Split(ArchivioCalcolo.Separatore), richiesta) is { } rilette)
            _calcoli.Ricorda(chiave, new EsitoPolariProfilo(rilette, [], [$"Folder: {cartella}", "Stored result, XFOIL not run / risultato salvato, XFOIL non eseguito"], null, true));

        string? eseguibile = EsecutoreXfoil.Trova(cartellaXfoil);
        if (eseguibile is null && !_calcoli.Conosce(chiave))
        {
            _messaggio = "XFOIL not found: write its folder in XFOIL Folder.\n(XFOIL non trovato: scrivi la sua cartella in XFOIL Folder.)";
            diagnostica.Avviso("XFOIL Folder", $"{EsecutoreXfoil.NomeEseguibile} non trovato in questa cartella. Si scarica dal sito di Mark Drela al MIT: web.mit.edu/drela/Public/web/xfoil");
            return;
        }

        EsitoPolariProfilo esito = _calcoli.Chiedi(chiave, eseguibile is not null, arresto =>
        {
            EsitoPolariProfilo nuovo = EsecutoreXfoil.Calcola(richiesta, eseguibile!, cartella, arresto);
            /* Si salva solo un calcolo arrivato in fondo: gli altri si possono rifare. */
            if (nuovo.Completo)
                ArchivioCalcolo.Salva(archivio, chiave, string.Join(ArchivioCalcolo.Separatore, nuovo.Testi));
            return nuovo;
        }, annullamento).Valore!;

        accesso.SetTwig(9, [.. esito.Diario], null, null);
        if (esito.Errore is not null)
        {
            _messaggio = "XFOIL gave no result: see Log.\n(XFOIL non ha dato risultati: vedi Log.)";
            diagnostica.Errore("XFOIL", esito.Errore);
            return;
        }

        #endregion

        #region Uscite

        /* Il file del profilo lega le polari alle sezioni delle ali che lo usano (ingresso Airfoil Polars). */
        IReadOnlyList<PolareProfilo> polari = [.. esito.Polari.Select(polare => polare with { File = profiloAla.File })];
        if (!esito.Completo)
            diagnostica.Avviso("XFOIL", "XFOIL non e arrivato in fondo per tutti i numeri di Reynolds: alcune curve mancano o sono incomplete. Vedi Log.");
        if (polari.Where(polare => !polare.StalloRaggiunto).Select(polare => polare.EtichettaReynolds).ToArray() is { Length: > 0 } senzaStallo)
            diagnostica.Avviso("cl max", $"Stallo non raggiunto per {string.Join(", ", senzaStallo)}: il cl massimo vero e piu alto. Alza Alpha To; se XFOIL non converge oltre, riduci Alpha Step.");

        accesso.SetTwig(0, [.. polari.Cast<object>()], null, null);
        void Albero(int uscita, Func<PuntoPolareProfilo, double> valore) =>
            accesso.SetTree(uscita, Garden.TreeFromArrays(polari.Select(polare => polare.Punti.Select(valore).ToArray()).ToArray(), null, null));
        Albero(1, punto => punto.AlfaGradi);
        Albero(2, punto => punto.Cl);
        Albero(3, punto => punto.Cd);
        Albero(4, punto => punto.Cm);
        Albero(5, punto => punto.TransizioneDorso);
        Albero(6, punto => punto.TransizioneVentre);
        accesso.SetTwig(7, [.. polari.Select(polare => polare.ClMassimo.Cl)], null, null);
        accesso.SetItem(8, Sintesi(polari, ncrit));

        annullamento.ThrowIfCancellationRequested();
        _polari.AddRange(polari);
        _mostrato = mostrato;

        #endregion
    }

    /// <summary>Nome della cartella di un calcolo: il profilo (per riconoscerla) e un'impronta degli ingressi.</summary>
    private static string NomeCartella(string profilo, string chiave)
    {
        string leggibile = new([.. profilo.Where(carattere => char.IsAsciiLetterOrDigit(carattere) || carattere is '-' or '_').Take(24)]);
        return $"{leggibile}_{ArchivioCalcolo.Impronta(chiave)[..12]}";
    }

    #endregion

    #region Testo di sintesi

    /// <summary>Una riga per Reynolds con i valori notevoli della polare.</summary>
    private static string Sintesi(IReadOnlyList<PolareProfilo> polari, double ncrit)
    {
        CultureInfo formato = CultureInfo.InvariantCulture;
        System.Text.StringBuilder testo = new();
        testo.AppendLine(string.Format(formato, "AIRFOIL POLAR / POLARE DEL PROFILO {0}   (XFOIL, section values / valori di sezione, Ncrit {1:0.#}, Mach 0)", polari[0].Nome, ncrit));
        testo.AppendLine("  Re           cl max  at alpha   cd min    at cl   (cl/cd)max  at cl   alpha0 [deg]  cl_alpha [1/deg]");
        foreach (PolareProfilo polare in polari)
        {
            (PuntoPolareProfilo massimo, PuntoPolareProfilo minimo, PuntoPolareProfilo efficienza) = (polare.ClMassimo, polare.CdMinimo, polare.EfficienzaMassima);
            testo.AppendLine(string.Format(formato, "  {0,-10} {1}{2,6:0.000}  {3,6:0.0}    {4:0.00000}  {5,6:0.000}     {6,6:0.0}   {7,6:0.000}      {8,6}         {9,6}",
                polare.EtichettaReynolds, polare.StalloRaggiunto ? " " : ">", massimo.Cl, massimo.AlfaGradi, minimo.Cd, minimo.Cl, efficienza.Efficienza, efficienza.Cl,
                polare.AlfaPortanzaNulla?.ToString("0.00", formato) ?? "-", polare.PendenzaPortanza?.ToString("0.0000", formato) ?? "-"));
        }
        if (polari.Any(polare => !polare.StalloRaggiunto))
            testo.AppendLine("  > = stall not reached, the true cl max is higher / stallo non raggiunto, il cl massimo vero e piu alto");
        return testo.ToString().TrimEnd();
    }

    #endregion

    #region Finestra dei diagrammi

    /// <summary>La finestra aperta per questo componente, oppure null.</summary>
    private volatile FinestraDiagrammi? _finestra;

    /// <inheritdoc />
    /// <remarks>Diagrammi dentro il componente; doppio clic = apri la finestra (vedi <see cref="AttributiDiagrammi"/>).</remarks>
    protected override Grasshopper2.Doc.IAttributes CreateAttributes() => new AttributiDiagrammi(this, ApriFinestra);

    /// <summary>Apre la finestra dei diagrammi, oppure la porta davanti se e gia aperta.</summary>
    private void ApriFinestra()
    {
        if (_finestra is FinestraDiagrammi aperta)
        {
            aperta.BringToFront();
            return;
        }

        FinestraDiagrammi finestra = new("AirCoDe Airfoil Polar", () => State.Phase != Grasshopper2.Doc.Phase.Completed) { Owner = Editor.Instance };
        finestra.Closed += (_, _) => _finestra = null;
        _finestra = finestra;
        finestra.Mostra(_ultimiDiagrammi, _messaggio);
        finestra.Show();
    }

    #endregion
}
