using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Aerodinamica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Flussi di taglio nella struttura dell'ala: anime, D-box, solette, con centro di taglio, tensioni e riserve.
/// </summary>
/// <remarks>
/// Input: sollecitazioni di Wing Loads, la stessa ala con i profili, gli stessi longheroni e rivestimenti di Wood Wing Structure.
/// Output: nastri e frecce dei flussi in alcune sezioni, centri di taglio, tensioni e riserve, freccia e rotazione dell'estremita.
/// Il calcolo sta in <see cref="SezioneAlare"/> e <see cref="SezioneSottile"/> (Navier, Jourawski, Bredt, congruenza delle celle).
/// </remarks>
[IoId("e7a91d35-0c4f-4b26-8d13-5f62b8c0a9d7")]
public sealed class ShearFlow_Component : ComponenteConDiagrammi
{
    #region Nome, descrizione e icona del componente

    private const int IngressoSollecitazioni = 0, IngressoAla = 1, IngressoLongheroni = 2, IngressoRivestimenti = 3, IngressoSezioni = 4, IngressoScala = 5, IngressoEtichette = 6;

    /// <summary>Opacita dei nastri: dietro si deve vedere la struttura.</summary>
    private const double OpacitaNastri = 0.7;

    public ShearFlow_Component()
        : base(
            "Shear Flow",
            "Shear flows in the wing structure: spar webs, D-box and spar caps share shear, bending and torsion. Gives the flows drawn on the sections, the shear centre, the stresses and how much margin is left. Double-click to open the diagrams in a window.\n(Flussi di taglio nella struttura dell'ala: anime, D-box e solette dei longheroni si dividono taglio, flessione e torsione. Da i flussi disegnati sulle sezioni, il centro di taglio, le tensioni e quanto margine resta. Doppio clic per aprire i diagrammi in una finestra.)",
            "Structure") { }

    public ShearFlow_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "flussi-taglio.png";

    /// <inheritdoc />
    protected override string TitoloFinestra => "AirCoDe Shear Flow";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Internal Loads", "ILd", "Output Internal Loads of Wing Loads.\n(Uscita Internal Loads di Wing Loads.)");
        /* 1 */ inputs.AddGeneric("Wing Definition", "WDef", "The same surface given to Wing Loads, with its airfoils.\n(La stessa superficie data a Wing Loads, con i suoi profili.)");
        /* 2 */ inputs.AddGeneric("Spars", "Sp", "The same spars of Wood Wing Structure. Cap material needs Young Modulus, web material needs Shear Modulus.\n(Gli stessi longheroni di Wood Wing Structure. Il materiale delle solette deve avere Young Modulus, quello delle anime Shear Modulus.)", Access.Tree);
        /* 3 */ inputs.AddGeneric("Skins", "Sk", "Optional: the same skins of Wood Wing Structure. Only rigid ones, with material and thickness, carry load: the plywood of the D-box closes the cell that takes the torsion. Fabric and film do not count.\n(Facoltativi: gli stessi rivestimenti di Wood Wing Structure. Portano carico solo quelli rigidi, con materiale e spessore: il compensato del D-box chiude la cella che prende la torsione. Tela e film non contano.)", Access.Tree, Requirement.MayBeMissing);
        /* 4 */ inputs.AddInteger("Sections", "N", "Number of sections of each half wing on which the flows are drawn; the calculation uses all the stations of Wing Loads.\n(Numero di sezioni di ogni semiala su cui si disegnano i flussi; il calcolo usa tutte le stazioni di Wing Loads.)").Set(6);
        /* 5 */ inputs.AddNumber("Scale", "Scl", "Drawn height, in metres, of the largest shear flow; the others are in proportion.\n(Altezza disegnata, in metri, del flusso di taglio piu grande; gli altri sono in proporzione.)").Set(0.15);
        /* 6 */ Etichette.AggiungiIngresso(inputs);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddMesh("Shear Flow", "q", "Ribbons on the walls of the section, as high as the shear flow, blue (lowest) to red (highest).\n(Nastri sulle pareti della sezione, alti quanto il flusso di taglio, dal blu, minimo, al rosso, massimo.)", Access.Twig);
        /* 1 */ outputs.AddLine("Flow Direction", "Dir", "Arrows in the direction of the flow.\n(Frecce nel verso del flusso.)", Access.Twig);
        /* 2 */ outputs.AddMesh("Arrow Heads", "Tip", "Arrow heads of Flow Direction.\n(Punte di Flow Direction.)", Access.Twig);
        /* 3 */ outputs.AddCurve("Elastic Axis", "EA", "Line of the shear centres: a load on it bends the wing without twisting it. One per half wing.\n(Linea dei centri di taglio: un carico su di lei flette l'ala senza torcerla. Una per semiala.)", Access.Twig);
        /* 4 */ outputs.AddNumber("Tip Deflection", "v", "How much the tip rises, in metres, under these loads: one value per half wing. Bending only.\n(Quanto si alza l'estremita, in metri, con questi carichi: un valore per semiala. Solo flessione.)", Access.Twig);
        /* 5 */ outputs.AddNumber("Tip Twist", "Tw", "How much the tip turns, in degrees, positive nose up: one value per half wing.\n(Quanto ruota l'estremita, in gradi, positivo cabrante: un valore per semiala.)", Access.Twig);
        /* 6 */ outputs.AddNumber("Reserve Factor", "RF", "Smallest strength / stress of all the parts: below 1 something breaks. Buckling is not checked.\n(Il piu piccolo rapporto resistenza / tensione fra tutti i pezzi: sotto 1 qualcosa cede. L'instabilita non si verifica.)");
        /* 7 */ outputs.AddGeneric("Labels", "Tag", "Largest shear flow of every drawn section.\n(Flusso di taglio massimo di ogni sezione disegnata.)", Access.Twig);
        /* 8 */ outputs.AddText("Summary", "Sum", "Stresses and reserve factors of every part, where they are worst.\n(Tensioni e riserve di ogni pezzo, dove sono peggiori.)");
    }

    #endregion

    #region Flussi, tensioni e disegno

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        if (!accesso.GetItem(IngressoSollecitazioni, out object datoSollecitazioni) || !accesso.GetItem(IngressoAla, out object datoAla)) return;
        if (datoSollecitazioni is not SollecitazioniAla sollecitazioni)
        {
            diagnostica.Errore("Internal Loads", "Collega l'uscita Internal Loads di Wing Loads.");
            return;
        }
        if (!AlaConProfili.Prova(datoAla, out AlaConProfili ala))
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition.");
            return;
        }
        if (ala.Definizione.Nome != sollecitazioni.Definizione.Nome)
        {
            diagnostica.Errore("Wing Definition", $"I carichi sono di {sollecitazioni.Definizione.Nome}, l'ala collegata e {ala.Definizione.Nome}.");
            return;
        }

        List<Longherone> longheroni = Elementi<Longherone>(accesso, IngressoLongheroni, "Spars", "Spar", diagnostica, out bool longheroniValidi);
        List<Rivestimento> rivestimenti = Elementi<Rivestimento>(accesso, IngressoRivestimenti, "Skins", "Skin", diagnostica, out bool rivestimentiValidi);
        if (!longheroniValidi || !rivestimentiValidi) return;
        if (longheroni.Count == 0)
        {
            diagnostica.Errore("Spars", "Serve almeno un longherone.");
            return;
        }
        /* Verifiche, sintesi e diagrammi distinguono i pezzi dal nome: due longheroni con il nome predefinito si confonderebbero. */
        HashSet<string> nomi = [];
        string Unico(string nome)
        {
            string unico = nome;
            for (int numero = 2; !nomi.Add(unico); numero++) unico = $"{nome} {numero}";
            return unico;
        }
        longheroni = [.. longheroni.Select(longherone => longherone with { Nome = Unico(longherone.Nome) })];
        rivestimenti = [.. rivestimenti.Select(rivestimento => rivestimento with { Nome = Unico(rivestimento.Nome) })];
        accesso.GetItem(IngressoSezioni, out int sezioniDisegnate);
        accesso.GetItem(IngressoScala, out double altezza);

        IReadOnlyList<TrattoAla> tratti = ala.Definizione.Tratti;
        int numeroSezioni = RaccordoEstremita.Gruppi(tratti).Count + 1;
        string[] problemi = [.. longheroni.SelectMany(longherone => longherone.Valida(numeroSezioni)), .. longheroni.SelectMany(SezioneAlare.Mancanti).Distinct()];
        if (problemi.Length > 0)
        {
            diagnostica.Errore("Spars", string.Join("\n", problemi) + (longheroni.SelectMany(SezioneAlare.Mancanti).Any() ? "\nScrivi il valore che manca nel componente Material." : ""));
            Messaggio("A spar cannot be computed: see the message of the component.\n(Un longherone non si puo calcolare: leggi il messaggio del componente.)", annullamento);
            return;
        }
        longheroni = [.. longheroni.Select(longherone => longherone with { PosizioniCorda = RaccordoEstremita.PerSezione(tratti, longherone.PosizioniCorda) })];
        string[] esclusi = [.. rivestimenti.Select(SezioneAlare.Escluso).OfType<string>()];
        foreach (string escluso in esclusi.Where(testo => testo.Contains("Shear Modulus")))
            diagnostica.Avviso("Skins", escluso + " Scrivilo nel componente Material.");

        #endregion

        #region Sezione resistente in ogni stazione

        if (!ala.ProvaProfiliSezioni([], diagnostica, out ProfiloAla[] profili)) return;
        accesso.GetTolerance(out double tolleranza, out _);
        /* Distesa, come la struttura: per la deriva la rotazione la mettono gli assi delle stazioni. */
        AlaConProfili distesa = ala with { Definizione = ala.Definizione with { RotazioneXGradi = 0.0 } };
        if (CostruttoreAla.CostruisciInMetri(distesa, profili, false, tolleranza, diagnostica, out IReadOnlyList<SezioneAla> sezioniAla) is not { } alaMetri) return;
        double[] posizioni = [.. sezioniAla.Select(sezione => sezione.BordoEntrata.Y - sezioniAla[0].BordoEntrata.Y)];
        if (Math.Abs(posizioni[^1] - sollecitazioni.Semiali[0].Apertura) > 0.002)
        {
            diagnostica.Errore("Wing Definition", "L'apertura dell'ala collegata non e quella con cui sono stati calcolati i carichi.");
            return;
        }

        double[] distanze = [.. sollecitazioni.Semiali[0].Stazioni.Select(stazione => stazione.Eta)];
        IReadOnlyList<ContornoSezione?> contorni = GeometriaFlussi.Contorni(alaMetri, distanze, distesa.Definizione.AsseApertura);
        /* Un valore dato sulle sezioni dell'ala, a una distanza dalla radice. */
        double Fra(double eta, Func<int, double> valore)
        {
            int i = 0;
            while (i < posizioni.Length - 2 && eta > posizioni[i + 1]) i++;
            double f = Math.Clamp((eta - posizioni[i]) / (posizioni[i + 1] - posizioni[i]), 0.0, 1.0);
            return valore(i) + f * (valore(i + 1) - valore(i));
        }
        double Posizione(Longherone longherone, double eta) => Fra(eta, longherone.PosizioneCorda);
        if (sollecitazioni.Semiali[0].Stazioni.Any(stazione => Math.Abs(stazione.Corda - Fra(stazione.Eta, i => sezioniAla[i].Corda)) > 0.002))
        {
            diagnostica.Errore("Wing Definition", "Le corde dell'ala collegata non sono quelle con cui sono stati calcolati i carichi.");
            return;
        }

        /* Le due semiali hanno la stessa struttura e carichi diversi. L'ultima stazione e l'estremita: li non c'e carico. */
        SezioneAlare?[] resistenti = new SezioneAlare?[distanze.Length - 1];
        for (int i = 0; i < resistenti.Length; i++)
        {
            annullamento.ThrowIfCancellationRequested();
            double corda = sollecitazioni.Semiali[0].Stazioni[i].Corda;
            resistenti[i] = contorni[i] is { } contorno
                ? SezioneAlare.Costruisci(contorno, corda, [.. longheroni.Select(longherone => (longherone, Posizione(longherone, distanze[i])))], rivestimenti) : null;
        }
        List<IReadOnlyList<SezioneRisolta>> risolte = [.. sollecitazioni.Semiali.Select(semiala => (IReadOnlyList<SezioneRisolta>)
            [.. Enumerable.Range(0, resistenti.Length).Where(i => resistenti[i] is not null).Select(i => SezioneRisolta.Da(semiala.Stazioni[i], resistenti[i]!))])];
        if (risolte.All(semiala => semiala.Count < 2))
        {
            diagnostica.Errore("Spars", "I longheroni non stanno nel profilo: nessuna sezione da calcolare.");
            return;
        }
        SezioneRisolta[] tutte = [.. risolte.SelectMany(semiala => semiala)];
        if (tutte.Any(sezione => !sezione.Sezione.Sezione.Chiusa))
            diagnostica.Avviso("Torsion", "Non c'e una cella chiusa: il momento torcente non lo porta nessuno e qui non si conta. Aggiungi un rivestimento rigido davanti al longherone (D-box) o un longherone a cassone.");

        #endregion

        #region Disegno dei flussi

        double flussoMassimo = tutte.SelectMany(sezione => sezione.Stato.Flussi).Max(flusso => Math.Abs(flusso.Massimo));
        Transform daMetri = UnitaDocumento.DaMetri();
        List<TextDot> etichette = [];
        if (flussoMassimo > 0.0 && altezza > 0.0 && sezioniDisegnate > 0)
        {
            Mesh nastri = new();
            List<FrecciaCarico> frecce = [];
            foreach (IReadOnlyList<SezioneRisolta> semiala in risolte.Where(semiala => semiala.Count > 0))
            {
                /* Dalla radice, a distanza uguale, senza l'estremita dove il flusso e nullo. */
                int[] scelte = [.. Enumerable.Range(0, sezioniDisegnate).Select(k => (int)Math.Round((semiala.Count - 1) * k / (double)sezioniDisegnate)).Distinct()];
                foreach (int k in scelte)
                {
                    SezioneRisolta sezione = semiala[k];
                    (Mesh nastro, IReadOnlyList<FrecciaCarico> verso) = GeometriaFlussi.Flussi(sezione, altezza / flussoMassimo, flussoMassimo);
                    nastri.Append(nastro);
                    frecce.AddRange(verso);
                    double massimo = sezione.Stato.Flussi.Max(flusso => Math.Abs(flusso.Massimo));
                    Point3d punto = GeometriaFlussi.NelloSpazio(sezione.Stazione, sezione.CentroTaglio.X, sezione.CentroTaglio.Y);
                    punto.Transform(daMetri);
                    etichette.Add(new TextDot($"q max {massimo.ToString("0", CultureInfo.InvariantCulture)} N/m", punto));
                }
            }
            nastri.Transform(daMetri);
            var perColore = GeometriaCaricoApertura.PerColore(nastri);
            accesso.SetTwig(0, [.. perColore.Select(pezzo => pezzo.Mesh)], [.. perColore.Select(pezzo => MetaData.Empty.ConColore(pezzo.Colore, OpacitaNastri))], null);
            MetaData[] colori = [.. frecce.Select(freccia => MetaData.Empty.ConColore(GeometriaCaricoApertura.ColoreScala(freccia.Frazione)))];
            accesso.SetTwig(1, [.. frecce.Select(freccia => { Line linea = freccia.Linea; linea.Transform(daMetri); return linea; })], colori, null);
            accesso.SetTwig(2, [.. frecce.Select(freccia => { freccia.Punta.Transform(daMetri); return freccia.Punta; })], colori, null);
        }
        Curve[] assi = [.. risolte.Where(semiala => semiala.Count > 1).Select(semiala =>
        {
            PolylineCurve asse = new(semiala.Select(sezione => GeometriaFlussi.NelloSpazio(sezione.Stazione, sezione.CentroTaglio.X, sezione.CentroTaglio.Y)));
            asse.Transform(daMetri);
            return (Curve)asse;
        })];
        accesso.SetTwig(3, assi, null, null);

        #endregion

        #region Numeri, sintesi e diagrammi

        (double Freccia, double RotazioneGradi)[] estremita = [.. risolte.Select((semiala, i) => SezioneRisolta.Estremita(semiala, sollecitazioni.Semiali[i].Apertura))];
        accesso.SetTwig(4, [.. estremita.Select(valori => valori.Freccia)], null, null);
        accesso.SetTwig(5, [.. estremita.Select(valori => valori.RotazioneGradi)], null, null);
        double[] riserve = [.. tutte.SelectMany(sezione => sezione.Verifiche).Select(verifica => verifica.Riserva).OfType<double>()];
        if (riserve.Length > 0)
        {
            accesso.SetItem(6, riserve.Min());
            if (riserve.Min() < 1.0)
                diagnostica.Avviso("Reserve Factor", $"Con questi carichi un pezzo supera la sua resistenza: riserva {riserve.Min().ToString("0.00", CultureInfo.InvariantCulture)}. Vedi Summary.");
        }
        Etichette.Scrivi(accesso, 7, [.. etichette], null, Etichette.LeggiAltezza(accesso, IngressoEtichette, diagnostica));
        accesso.SetItem(8, Sintesi(sollecitazioni, risolte, estremita, esclusi));
        Mostra(DiagrammiStruttura.Flussi(risolte), annullamento);

        #endregion
    }

    /// <summary>Per ogni pezzo la verifica peggiore, con il punto in cui cade; poi rigidezze, ipotesi, cosa non si verifica.</summary>
    private static string Sintesi(SollecitazioniAla carichi, IReadOnlyList<IReadOnlyList<SezioneRisolta>> semiali, (double Freccia, double RotazioneGradi)[] estremita, string[] esclusi)
    {
        CultureInfo formato = CultureInfo.InvariantCulture;
        System.Text.StringBuilder testo = new();
        testo.AppendLine($"SHEAR FLOWS AND STRESSES / FLUSSI DI TAGLIO E TENSIONI: {carichi.Definizione.Nome}");
        testo.AppendLine(string.Format(formato, "  Loads / carichi: n {0}, safety factor / sicurezza {1:0.00}", carichi.FattoreCarico?.ToString("0.00", formato) ?? "?", carichi.CoefficienteSicurezza));
        testo.AppendLine("  part / pezzo              stress / tensione     MPa   strength / resistenza   reserve / riserva   at / a");
        var verifiche = semiali.SelectMany((semiala, i) => semiala.SelectMany(sezione => sezione.Verifiche.Select(verifica => (Verifica: verifica, sezione.Stazione.Eta, carichi.Semiali[i].Nome))));
        foreach (var gruppo in verifiche.GroupBy(voce => (voce.Verifica.Pezzo, voce.Verifica.Grandezza)))
        {
            var peggiore = gruppo.MaxBy(voce => Math.Abs(voce.Verifica.Tensione));
            testo.AppendLine(string.Format(formato, "  {0,-25} {1,-18} {2,7:0.00}   {3,12}   {4,20}   y {5:0.00} m {6}", gruppo.Key.Pezzo, gruppo.Key.Grandezza, peggiore.Verifica.Tensione,
                peggiore.Verifica.Resistenza?.ToString("0.0", formato) ?? "?", peggiore.Verifica.Riserva?.ToString("0.00", formato) ?? "-", peggiore.Eta, peggiore.Nome));
        }
        for (int i = 0; i < semiali.Count; i++)
            if (semiali[i].Count > 0)
                testo.AppendLine(string.Format(formato, "  {0}: tip rises / l'estremita si alza di {1:0.000} m, turns / ruota di {2:0.00} deg (+ nose up / cabrante)", carichi.Semiali[i].Nome, estremita[i].Freccia, estremita[i].RotazioneGradi));
        SezioneRisolta radice = semiali.First(semiala => semiala.Count > 0)[0];
        testo.AppendLine(string.Format(formato, "  At the root / alla radice: shear centre / centro di taglio x/c {0:0.000}; EI {1:0} N m2; GJ {2:0} N m2", radice.CentroTaglio.X / radice.Stazione.Corda, radice.Sezione.Sezione.RigidezzeFlessionali.XX, radice.Sezione.Sezione.RigidezzaTorsionale));
        foreach (string escluso in esclusi)
            testo.AppendLine("  Not counted / non conta: " + escluso);
        testo.AppendLine("  Not checked: buckling of webs and skins, glue, ribs, fittings. Material values are averages or characteristic values, not design allowables.");
        testo.AppendLine("  / Non verificati: instabilita di anime e rivestimenti, incollaggi, centine, attacchi. I dati dei materiali sono medi o caratteristici, non ammissibili di progetto.");
        return testo.ToString().TrimEnd();
    }

    #endregion
}
