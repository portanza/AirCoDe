using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Il baricentro del velivolo: media dei baricentri di tutte le parti, pesata con le masse.
/// </summary>
/// <remarks>
/// Input: nessun filo necessario, raccoglie da solo ogni componente che pubblica le masse; quelle collegate si aggiungono.
/// Output: baricentro e massa totale, poi nome, massa e baricentro di ogni parte. r = somma(m r) / somma(m).
/// Se il velivolo vuoto e stato pesato, o il manuale ne da massa e baricentro, quelli valgono al posto delle parti disegnate: il guscio, gli
/// strumenti e il resto che qui non ha una massa ci sono gia dentro. I piloti si sommano sempre a parte.
/// I pesi si disegnano come frecce, tutte alla stessa scala: quello totale dal baricentro, poi velivolo vuoto e ogni pilota.
/// Una parte che per calcolarsi usa questo baricentro resta fuori, altrimenti il calcolo girerebbe in tondo: lo dice un avviso.
/// </remarks>
[IoId("9d41b6e8-27fa-4c53-8b0e-1a7c5f3d8e60")]
public sealed class CentreOfGravity_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public CentreOfGravity_Component()
        : base("Centre of Gravity",
            "Mass and centre of gravity of the whole aircraft. Drop it on the canvas: without wires it collects structures, wing joint, canopy, cockpit, pilots and every Part Mass, and gives the mean of their centres of gravity weighted by mass.\n(Massa e baricentro del velivolo intero. Basta trascinarlo sul canvas: senza fili raccoglie strutture, attacco dell'ala, capottina, abitacolo, piloti e ogni Part Mass, poi calcola la media dei loro baricentri pesata con le masse.)",
            "Structure") { }

    public CentreOfGravity_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "baricentro.png";

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(0, Voci.Masse, Tutti: true, AncheConFilo: true)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Elements", "El", "Not needed: the parts are found without wires. What is connected here is added, and never counted twice.\n(Non serve: le parti si trovano senza fili. Cio che si collega qui si aggiunge e non si conta mai due volte.)", Access.Tree, Requirement.MayBeMissing);
        /* 1 */ inputs.AddNumber("Symbol Size", "Size", "Diameter of the sphere of the whole aircraft, in metres. The volume of every sphere is proportional to its mass, so the heaviest parts stand out.\n(Diametro della sfera del velivolo intero, in metri. Il volume di ogni sfera e proporzionale alla sua massa: le parti che incidono di piu si vedono subito.)").Set(0.12);
        /* 2 */ inputs.AddNumber("Empty Mass", "m0", "Optional: mass of the empty aircraft, weighed or from its manual, in kg. With Empty CG it takes the place of every drawn part except the pilots. Empty = sum of the parts.\n(Facoltativa: massa del velivolo vuoto, pesata o dal manuale, in kg. Con Empty CG prende il posto di tutte le parti disegnate tranne i piloti. Vuoto = somma delle parti.)", Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddPoint("Empty CG", "CG0", "Optional: centre of gravity of the empty aircraft, in metres, Rhino axes: (0, distance aft, height).\n(Facoltativo: baricentro del velivolo vuoto, in metri, assi Rhino: (0, distanza verso coda, altezza).)", Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddAngle("Roll", "Phi", "Same angle as Roll of Earth Frame: with Pitch it turns the weights towards the ground when the aircraft is banked. 0 = straight down in the drawing.\n(Lo stesso angolo di Roll di Earth Frame: con Pitch volge i pesi verso terra quando il velivolo e inclinato. 0 = in verticale nel disegno.)").Set(Angle.Zero);
        /* 5 */ inputs.AddAngle("Pitch", "Theta", "Same angle as Pitch of Earth Frame.\n(Lo stesso angolo di Pitch di Earth Frame.)").Set(Angle.Zero);
        /* 6 */ inputs.AddNumber("Weight Length", "WL", "Drawn length of the total weight, in metres; the others are in proportion. 0 = no arrows.\n(Lunghezza disegnata del peso totale, in metri; gli altri sono in proporzione. 0 = niente frecce.)").Set(2.0);
    }

    /// <inheritdoc />
    internal override IReadOnlyList<int> UsciteEtichette => [6];

    /// <inheritdoc />
    internal override TipoEtichetta TipoEtichette(int uscita) => TipoEtichetta.Masse;

    /// <inheritdoc />
    internal override bool EtichetteAccanto => true;

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddPoint("CG", "CG", "Centre of gravity of the aircraft; for Origin of the frames when every part is there.\n(Baricentro del velivolo; per Origin delle terne quando ci sono tutte le parti.)");
        /* 1 */ outputs.AddNumber("Mass", "m", "Total mass in kg.\n(Massa totale in kg.)");
        /* 2 */ outputs.AddText("Parts", "Part", "Name of each part.\n(Nome di ogni parte.)", Access.Twig);
        /* 3 */ outputs.AddNumber("Part Masses", "mi", "Mass of each part in kg.\n(Massa di ogni parte in kg.)", Access.Twig);
        /* 4 */ outputs.AddPoint("Part CGs", "CGi", "Centre of gravity of each part.\n(Baricentro di ogni parte.)", Access.Twig);
        /* 5 */ outputs.AddMesh("Symbols", "Sym", "Centre of gravity symbols: first the aircraft, then the parts, each as large as its mass.\n(Simboli del baricentro: prima il velivolo, poi le parti, ognuna grande secondo la sua massa.)", Access.Twig);
        /* 6 */ outputs.AddGeneric("Labels", "Lbl", "Name and mass at each centre of gravity.\n(Nome e massa su ogni baricentro.)", Access.Twig);
        /* 7 */ outputs.AddText("Summary", "Sum", "Table of the parts and the total.\n(Tabella delle parti e totale.)");
        /* 8 */ outputs.AddLine("Weights", "W", "Weight vectors, all at the same scale: first the total one from the centre of gravity, then the empty aircraft and each pilot.\n(Vettori dei pesi, tutti alla stessa scala: prima quello totale dal baricentro, poi il velivolo vuoto e ogni pilota.)", Access.Twig);
        /* 9 */ outputs.AddMesh("Weight Tips", "WT", "Arrow heads of Weights; the total weight is a whole solid arrow, so that the earth axis along the same line does not hide it.\n(Punte delle frecce di Weights; il peso totale e una freccia piena intera, cosi l'asse terra, che scende lungo la stessa retta, non lo copre.)", Access.Twig);
        /* 10 */ outputs.AddNumber("CG Aft", "XCG", "Distance aft of the centre of gravity, in metres: the X of OpenVSP.\n(Distanza verso coda del baricentro, in metri: la X di OpenVSP.)");
    }

    #endregion

    #region Raccolta e media pesata

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Raccolta delle masse

        List<object> dati = [.. Sentiti(0, diagnostica)];
        if (accesso.GetTree(0, out Tree<object> albero) && albero is not null)
            dati.AddRange(albero.AllItems.Where(dato => dato is not null));
        if (dati.Any(dato => dato is not ElementoMassa))
        {
            diagnostica.Errore("Elements", "Collega l'uscita Elements o Element di una struttura, di Pilot o di Part Mass.");
            return;
        }
        /* Lo stesso oggetto puo arrivare sia senza filo sia con il filo: si conta una volta. */
        ElementoMassa[] elementi = [.. dati.Cast<ElementoMassa>().Distinct((IEqualityComparer<ElementoMassa>)ReferenceEqualityComparer.Instance)];

        #region Velivolo vuoto pesato

        const string NomeVuoto = "Empty aircraft";
        bool conMassa = accesso.GetItem(2, out double massaVuota), conPunto = accesso.GetItem(3, out Point3d puntoVuoto);
        double disegnata = elementi.Where(elemento => elemento.Tipo != "Pilot").Sum(elemento => elemento.Massa);
        bool pesato = conMassa && conPunto && massaVuota > 0.0;
        if (conMassa && !(massaVuota > 0.0) || conMassa != conPunto)
            diagnostica.Avviso("Empty Mass", "Servono tutte e due, Empty Mass positiva ed Empty CG: per ora si sommano le parti.");
        if (pesato)
        {
            ElementoMassa vuoto = new(NomeVuoto, "Empty", "", massaVuota, Geometria.Masse.MassaPezzo.InTernaVsp(puntoVuoto));
            elementi = [vuoto, .. elementi.Where(elemento => elemento.Tipo == "Pilot")];
        }
        else if (Document is { } documento && RicercaVoci.NonLetti(documento) is { Count: > 0 } nonLetti)
            diagnostica.Avviso("Elements", $"MISSING MASSES: {nonLetti.Count} components cannot be read ({string.Join(", ", nonLetti.Distinct())}). They need AirCoDe Pro, or a newer version; without them mass and centre of gravity can be wrong. / "
                + $"MASSE MANCANTI: {nonLetti.Count} componenti non si leggono. Servono AirCoDe Pro o una versione piu nuova; senza, massa e baricentro possono essere sbagliati.");

        #endregion

        if (!ElementoMassa.ProvaSomma(elementi, out double totale, out Punto3D baricentro))
        {
            diagnostica.Errore("Elements", "Nella definizione nessun componente da una massa. Servono strutture, Pilot o Part Mass.");
            return;
        }

        #endregion

        #region Baricentro di ogni parte

        /* Due piloti sono due parti: ogni elemento di tipo Pilot sta per conto suo. */
        int piloti = 0;
        (string Nome, double Massa, Point3d Dove)[] parti = [.. elementi
            .Select(elemento => (Elemento: elemento, Parte: elemento.Tipo == "Pilot" ? $"{elemento.Nome} {++piloti}" : elemento.Gruppo.Length > 0 ? elemento.Gruppo : elemento.Nome))
            .GroupBy(voce => voce.Parte)
            .Select(gruppo => ElementoMassa.ProvaSomma(gruppo.Select(voce => voce.Elemento), out double massa, out Punto3D suo) ? (gruppo.Key, massa, InDocumento(suo)) : (gruppo.Key, 0.0, Point3d.Origin))
            .Where(parte => parte.Item2 > 0.0)
            .OrderByDescending(parte => parte.Item2)];
        Point3d centro = InDocumento(baricentro);

        #endregion

        #region Uscite

        accesso.GetItem(1, out double diametro);
        if (!(diametro > 0.0))
        {
            diagnostica.Avviso("Symbol Size", "Il diametro deve essere positivo: uso 0.12 m.");
            diametro = 0.12;
        }
        TernaRiferimento terna = TerneVelivolo.Corpo(0.0);
        double raggio = 0.5 * diametro * UnitaDocumento.UnMetro();
        /* Volume proporzionale alla massa, come sfere dello stesso materiale: il raggio va con la radice cubica. */
        Mesh Sfera(double massa, Point3d dove) => GeometriaTerne.SimboloBaricentro(terna, dove, raggio * Math.Cbrt(massa / totale));
        accesso.SetItem(0, centro);
        accesso.SetItem(1, totale);
        accesso.SetTwig(2, [.. parti.Select(parte => parte.Nome)]);
        accesso.SetTwig(3, [.. parti.Select(parte => parte.Massa)]);
        accesso.SetTwig(4, [.. parti.Select(parte => parte.Dove)]);
        accesso.SetTwig(5, [Sfera(totale, centro), .. parti.Select(parte => Sfera(parte.Massa, parte.Dove))]);

        CultureInfo formato = CultureInfo.InvariantCulture;
        Etichette.Scrivi(accesso, 6, Etichette.Riunite([new EtichettaColorata(string.Format(formato, "CG {0:0.0} kg", totale), centro, Tavolozza.Massa),
            .. parti.Select(parte => new EtichettaColorata(string.Format(formato, "{0} {1:0.0} kg", parte.Nome, parte.Massa), parte.Dove, Tavolozza.Massa))], 0.5 * raggio));

        #region Vettori dei pesi

        accesso.SetItem(10, baricentro.X);
        accesso.GetItem(6, out double lunga);
        if (lunga > 0.0)
        {
            /* Angoli e non la terna terra: quella riceve il baricentro da qui e i due fili farebbero un anello. */
            accesso.GetItem(4, out Angle rollio);
            accesso.GetItem(5, out Angle beccheggio);
            Vettore3D asseTerra = TerneVelivolo.Terra(rollio.Radians, beccheggio.Radians, 0.0).AsseZ;
            Vector3d basso = new(asseTerra.X, asseTerra.Y, asseTerra.Z);
            basso.Unitize();
            /* Le parti disegnate sono tante: per le frecce stanno insieme, come velivolo vuoto. */
            ElementoMassa[] vuote = [.. elementi.Where(elemento => elemento.Tipo != "Pilot")];
            List<(double Massa, Point3d Dove)> pesi = [(totale, centro)];
            if (ElementoMassa.ProvaSomma(vuote, out double tutte, out Punto3D loro)) pesi.Add((tutte, InDocumento(loro)));
            pesi.AddRange(elementi.Where(elemento => elemento.Tipo == "Pilot" && elemento.Massa > 0.0).Select(elemento => (elemento.Massa, InDocumento(elemento.Baricentro))));
            double perChilo = lunga / totale * UnitaDocumento.UnMetro(), puntaMassima = 0.10 * lunga * UnitaDocumento.UnMetro();
            Grasshopper2.Data.Meta.MetaData[] tinte = [.. pesi.Select(peso => DatiAggiuntivi.Da(("peso N", peso.Massa * AtmosferaIsa.GravitaStandard)).ConColore(Tavolozza.Massa))];
            accesso.SetTwig(8, [.. pesi.Select(peso => new Line(peso.Dove, basso * (peso.Massa * perChilo)))], tinte, null);
            /* Il peso totale scende lungo la verticale, come l'asse Z della terna terra che parte dallo stesso punto: una linea si perderebbe, una freccia piena no. */
            Mesh intera = GeometriaTerne.FrecciaPiena(centro, basso * (totale * perChilo), RaggioPesoTotale * lunga * UnitaDocumento.UnMetro(), puntaMassima);
            accesso.SetTwig(9, [intera, .. pesi.Skip(1).Select(peso => GeometriaTerne.Punta(peso.Dove + basso * (peso.Massa * perChilo), basso, Math.Min(puntaMassima, 0.35 * peso.Massa * perChilo)))], tinte, null);
        }

        #endregion

        System.Text.StringBuilder testo = new("CENTRE OF GRAVITY / BARICENTRO\n");
        testo.AppendLine(string.Format(formato, "  {0,-24} {1,9} {2,9} {3,9}", "Part / parte", "kg", "aft [m]", "up [m]"));
        double unMetro = UnitaDocumento.UnMetro();
        foreach ((string nome, double massa, Point3d dove) in parti)
            testo.AppendLine(string.Format(formato, "  {0,-24} {1,9:0.00} {2,9:0.000} {3,9:0.000}", nome, massa, dove.Y / unMetro, dove.Z / unMetro));
        testo.AppendLine(string.Format(formato, "  {0,-24} {1,9:0.00} {2,9:0.000} {3,9:0.000}", "Total / totale", totale, centro.Y / unMetro, centro.Z / unMetro));
        testo.AppendLine(string.Format(formato, "  Weight / peso {0:0} N", totale * AtmosferaIsa.GravitaStandard));
        if (pesato)
            testo.Append(string.Format(formato, "  Empty aircraft: given mass; the parts drawn so far weigh {0:0.0} kg. / Velivolo vuoto: massa assegnata; le parti disegnate finora pesano {0:0.0} kg.", disegnata));
        else testo.Append("  Only what has a mass here is counted: add the rest with Part Mass (outer shell, instruments, wheel). / Conta solo cio che qui ha una massa: il resto si aggiunge con Part Mass (guscio esterno, strumenti, ruota).");
        accesso.SetItem(7, testo.ToString());

        #endregion
    }

    /// <summary>Raggio del gambo della freccia del peso totale, in frazione della sua lunghezza.</summary>
    private const double RaggioPesoTotale = 0.012;

    /// <summary>Da metri in terna OpenVSP a unita del documento in terna Rhino.</summary>
    private static Point3d InDocumento(Punto3D puntoVsp)
    {
        Point3d punto = CostruttoreAla.PuntoRhino(puntoVsp);
        punto.Transform(UnitaDocumento.DaMetri());
        return punto;
    }

    #endregion
}
