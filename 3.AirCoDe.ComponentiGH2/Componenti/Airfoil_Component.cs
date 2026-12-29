using Rhino.Geometry;
using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Profili;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using AirCoDe.Interfaccia;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using Grasshopper2.UI.InputPanel;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Importa un profilo aerodinamico da file DAT o AF e lo ricostruisce come curva liscia (G2).
/// </summary>
/// <remarks>
/// Input: cartella dei profili e indice del file, sezione (corda, incidenza e suo centro),
/// parametri della ricostruzione (punti tolti a LE e TE, bulge dei raccordi, chiusura del
/// TE, tolleranza di fit) e numero di punti per l'export .dat.
/// Output: elenco profili, curve originale e ricostruita, punti per il .dat, corda e punti
/// notevoli, misure di qualita e diario. Le curve portano con se nome del profilo e corda
/// come metadati.
/// Nomi visibili: in inglese, allineati a OpenVSP (Chord, Incidence/Twist Loc, TE Close)
/// e al Raymer cap. 4 (leading/trailing edge, upper/lower surface, chord line). Le
/// descrizioni portano la spiegazione italiana fra parentesi.
/// Gli algoritmi stanno in <see cref="RicostruttoreProfilo"/>: qui c'e solo il cablaggio.
/// </remarks>
[IoId("e34baf40-9b12-4acc-b820-68850b728c0f")]
public sealed class Airfoil_Component : ComponenteAirCoDe
{
    #region Nome, icona e calcolo in parallelo del componente

    public Airfoil_Component()
        : base(
            "Airfoil From File",
            "Builds a smooth (G2) airfoil from a .dat or .af file.\n(Costruisce un profilo liscio G2 da un file .dat o .af.)",
            "Draw")
    {
        // La ricostruzione e deterministica e non tocca stato condiviso: le iterazioni
        // possono essere risolte in parallelo da Grasshopper 2.
        Threading = ThreadingState.MultiThreaded;
    }

    public Airfoil_Component(IReader lettore) : base(lettore)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "profilo.png";

    #endregion

    #region Parametri regolabili (una sola fonte per ingressi e finestra)

    /// <summary>Indice dell'ingresso "Airfoil": lo sceglie la lista della finestra, non uno slider.</summary>
    private const int IngressoProfilo = 1;

    /// <summary>
    /// Gli ingressi regolabili dalla finestra, con nome, limiti, predefinito e decimali.
    /// </summary>
    /// <remarks>
    /// Usata due volte: da AddInputs per gli hint degli ingressi GH2 e da
    /// <see cref="FinestraProfilo"/> per gli slider. Cambiare un limite qui lo cambia ovunque.
    /// </remarks>
    private static readonly ParametroFinestra[] ParametriFinestra =
    [
        new(2, "Chord (m)", TipoParametroFinestra.Numero, 0.001m, 1000m, 1.0m, 3),
        new(3, "Incidence (deg)", TipoParametroFinestra.AngoloGradi, -30m, 30m, 0m, 2),
        new(4, "Incidence Loc", TipoParametroFinestra.Numero, 0m, 1m, 0.25m, 3),
        new(5, "LE Points Removed", TipoParametroFinestra.Intero, 0m, 10m, 0m, 0),
        new(6, "LE Blend Bulge Upper", TipoParametroFinestra.Numero, 0m, 5m, 0m, 3),
        new(7, "LE Blend Bulge Lower", TipoParametroFinestra.Numero, 0m, 5m, 0m, 3),
        new(8, "TE Points Removed", TipoParametroFinestra.Intero, 0m, 10m, 0m, 0),
        new(9, "TE Close", TipoParametroFinestra.Scelta, 1m, 3m, 0m, 0, Enum.GetNames<ModalitaChiusuraProfilo>()),
        new(10, "TE Blend Bulge Upper", TipoParametroFinestra.Numero, 0.05m, 5m, 1m, 3),
        new(11, "TE Blend Bulge Lower", TipoParametroFinestra.Numero, 0.05m, 5m, 1m, 3),
        new(12, "Fit Tolerance", TipoParametroFinestra.Numero, 0.00001m, 0.01m, 0.001m, 5),
        new(13, "DAT Export Points", TipoParametroFinestra.Intero, 8m, 400m, 121m, 0),
    ];

    /// <summary>La voce della tabella per questo ingresso.</summary>
    private static ParametroFinestra Parametro(int indiceIngresso) =>
        ParametriFinestra.First(parametro => parametro.IndiceIngresso == indiceIngresso);

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    /// <remarks>
    /// Gli hint UiInteger e UiNumber portano valore predefinito e intervallo dentro al
    /// parametro, cosi il componente si regola dal suo pannello senza cablare slider.
    /// Non sostituiscono la validazione: un filo da monte puo sempre portare valori fuori
    /// scala e di quelli si occupa <see cref="RicostruttoreProfilo"/>.
    /// </remarks>
    protected override void AddInputs(InputAdder inputs)
    {
        // Limiti e predefiniti vengono dalla tabella ParametriFinestra (una sola fonte):
        // la stessa tabella costruisce gli slider della finestra.
        /* 0  */ inputs.AddText("Folder Path", "Folder",
            "Folder containing the airfoil files.\n(Cartella che contiene i file dei profili.)");
        /* 1  */ inputs.AddInteger("Airfoil", "Airfoil",
            "Airfoil to build, as its index in the folder: double-click the component (or right-click > Airfoil Settings) to pick it by name and set all parameters, or wire an index.\n(Profilo da costruire, come indice nella cartella: doppio clic sul componente, oppure tasto destro > Airfoil Settings, per sceglierlo per nome e regolare tutti i parametri; oppure si collega un indice.)").Set(0);
        /* 2  */ inputs.AddNumber("Chord", "c",
            "Chord length in metres, from leading edge to trailing edge; drawn in the Rhino document units.\n(Lunghezza della corda in metri, dal bordo d'entrata al bordo d'uscita; disegnata nelle unita del documento Rhino.)",
            Parametro(2).ComeUiNumber());
        /* 3  */ inputs.AddAngle("Incidence", "Inc",
            "This angle tilts only this airfoil, in the drawing: with a positive value the leading edge ends up higher than the trailing edge, with a negative one lower. The airfoil turns about the point chosen with Incidence Loc. The wing does not tilt: Wing puts the airfoil back along the chord of each section, and the angles of the wing are written in Root Twist, Tip Twist and Incidence of Wing Definition. The aerodynamic calculations do not change either, because XFOIL and OpenVSP read the points of the file. For an airfoil that goes into a wing the angle can stay at 0, the default.\n(Questo angolo inclina solo questo profilo, nel disegno: con un valore positivo il bordo d'entrata sta piu in alto del bordo d'uscita, con uno negativo piu in basso. Il profilo gira attorno al punto scelto con Incidence Loc. L'ala non si inclina: Wing rimette il profilo lungo la corda di ogni sezione. Gli angoli dell'ala si scrivono in Root Twist, Tip Twist e Incidence di Wing Definition. Non cambiano neanche i calcoli aerodinamici, perche XFOIL e OpenVSP leggono i punti del file. Per un profilo che va in un'ala l'angolo puo restare a 0, il valore di partenza.)").Set(Angle.Zero);
        /* 4  */ inputs.AddNumber("Incidence Loc", "IncLoc",
            "Rotation point for the incidence, as a fraction of chord (OpenVSP Twist Loc).\n(Centro di rotazione dell'incidenza, in frazione di corda.)",
            Parametro(4).ComeUiNumber());
        /* 5  */ inputs.AddInteger("LE Points Removed", "LERem",
            "This input says how many points of the file are left out near the leading edge, on each side and counting the leading edge itself: in their place a single smooth curve is drawn, which passes close to them without copying their small errors. With 0, the default, the program chooses: it tries from 1 to 5 points and keeps the number with which the front of the airfoil, the nose, stays closest to the file. A larger number makes the smooth part longer and can move it away from the file: the output LE Deviation tells by how much. A number that would distort the nose is replaced by the automatic choice, with a warning. If a warning of Wing asks for the same points removed in all the airfoils, the same number, other than 0, is written in all of them. The aerodynamic calculations do not change, because XFOIL and OpenVSP read the points of the file.\n(Questo ingresso dice quanti punti del file si tolgono vicino al bordo d'entrata, su ogni lato e contando anche il bordo d'entrata stesso: al loro posto si disegna una sola curva liscia, che passa vicino a loro senza copiarne i piccoli errori. Con 0, il valore di partenza, sceglie il programma: prova da 1 a 5 punti e tiene il numero con cui la parte davanti del profilo, il naso, resta piu vicina al file. Un numero piu grande allunga la parte liscia e puo allontanarla dal file: di quanto lo dice l'uscita LE Deviation. Un numero che darebbe un naso storto viene sostituito dalla scelta automatica, con un avviso. Se un avviso di Wing chiede di togliere gli stessi punti in tutti i profili, si scrive in tutti lo stesso numero, diverso da 0. I calcoli aerodinamici non cambiano, perche XFOIL e OpenVSP leggono i punti del file.)",
            Parametro(5).ComeUiInteger());
        /* 6  */ inputs.AddNumber("LE Blend Bulge Upper", "LEBgU",
            "This number shapes the upper side of the nose, that is of the smooth curve that takes the place of the points left out with LE Points Removed. It says for how long this curve keeps going in the direction of the upper surface before it bends towards the leading edge: with a small value it bends at once, with a large value it bends later. With 0, the default, the program tries values from 0.2 to 3 and keeps the one that passes closest to the points of the file. A value greater than 0 is used as it is, for this side only. If that value distorts the nose, the program goes back to the automatic choice for the whole nose, with a warning. The aerodynamic calculations do not change, because XFOIL and OpenVSP read the points of the file.\n(Questo numero regola la forma del lato superiore del naso, cioe della curva liscia che prende il posto dei punti tolti con LE Points Removed. Dice per quanto questa curva prosegue nella direzione della faccia superiore del profilo prima di piegare verso il bordo d'entrata: con un valore piccolo piega subito, con uno grande piega piu tardi. Con 0, il valore di partenza, il programma prova valori da 0.2 a 3 e tiene quello che passa piu vicino ai punti del file. Un valore maggiore di 0 si usa cosi com'e, solo per questo lato. Se con quel valore il naso viene storto, il programma torna alla scelta automatica per tutto il naso, con un avviso. I calcoli aerodinamici non cambiano, perche XFOIL e OpenVSP leggono i punti del file.)",
            Parametro(6).ComeUiNumber());
        /* 7  */ inputs.AddNumber("LE Blend Bulge Lower", "LEBgL",
            "Bulge of the lower half of the leading edge nose, on the surface side (handle length in multiples of the distance to the LE). 0 = automatic, best fit to the file points; a value that would make the nose kink is replaced by the automatic one.\n(Bulge della meta intradosso del naso, lato ramo: lunghezza della maniglia in multipli della distanza dal LE. 0 = automatico, il piu vicino ai punti del file; un valore che darebbe un naso con flesso o spigolo viene sostituito dall'automatico.)",
            Parametro(7).ComeUiNumber());
        /* 8  */ inputs.AddInteger("TE Points Removed", "TERem",
            "Data points removed just before the trailing edge on each surface; the TE point itself is always kept, so every airfoil ends at x = chord.\n(Punti del file tolti subito prima del bordo d'uscita su ogni lato; il punto del bordo d'uscita resta sempre, cosi ogni profilo finisce a x = corda.)",
            Parametro(8).ComeUiInteger());
        /* 9  */ inputs.AddEnum("TE Close", "TEClose",
            "How the trailing edge is closed: None, Line, Tangency (G1), Curvature (G2). A wing becomes a closed solid only with closed airfoils; an edge that is already sharp does not change.\n(Come si chiude il bordo d'uscita. L'ala diventa un solido chiuso solo con profili chiusi; un bordo gia affilato non cambia.)",
            ModalitaChiusuraProfilo.Line);
        /* 10 */ inputs.AddNumber("TE Blend Bulge Upper", "TEBgU",
            "This number shapes the small curve that closes the trailing edge, on the side of the upper surface. It works only with TE Close on Tangency or on Curvature: with Line, the default, and with None this input does nothing. It says for how long the closing curve keeps going in the direction of the upper surface before it turns towards the lower one: with a small value the edge is blunter, with a large value it sticks out further behind. The default is 1, the neutral value. With a trailing edge that is already sharp nothing changes, because nothing is left to close. The aerodynamic calculations do not change, because XFOIL and OpenVSP read the points of the file.\n(Questo numero regola la forma della piccola curva che chiude il bordo d'uscita, dal lato della faccia superiore del profilo. Funziona solo con TE Close su Tangency o su Curvature: con Line (il valore di partenza) e con None questo ingresso non fa niente. Dice per quanto la curva di chiusura prosegue nella direzione della faccia superiore prima di girare verso quella inferiore: con un valore piccolo il bordo viene piu tozzo, con uno grande sporge di piu all'indietro. Di partenza vale 1, il valore neutro. Con un bordo d'uscita gia affilato non cambia niente, perche non resta niente da chiudere. I calcoli aerodinamici non cambiano, perche XFOIL e OpenVSP leggono i punti del file.)",
            Parametro(10).ComeUiNumber());
        /* 11 */ inputs.AddNumber("TE Blend Bulge Lower", "TEBgL",
            "Bulge of the trailing edge closure on the lower surface.\n(Bulge della chiusura al bordo d'uscita, lato intradosso.)",
            Parametro(11).ComeUiNumber());
        /* 12 */ inputs.AddNumber("Fit Tolerance", "Tol",
            "The component draws a smooth curve that passes close to the points of the file, not necessarily through all of them: this number says how far from them it may stay, on the upper and on the lower surface of the airfoil. It is written as a fraction of the chord: 0.001, the default, means 1 mm on a chord of 1 m. A larger value gives a simpler curve, but further from the file; a smaller one follows the points more closely, but can also copy their small errors. If a warning says that the two surfaces cross near the trailing edge a smaller value is needed, for example 0.0001. The largest distance really obtained is in the output Max Deviation, in percent of the chord. The aerodynamic calculations do not change, because XFOIL and OpenVSP read the points of the file.\n(Il componente disegna una curva liscia che passa vicino ai punti del file, non per forza su tutti: questo numero dice quanto puo starne lontana, sulla faccia superiore e su quella inferiore del profilo. Si scrive come frazione della corda: 0.001, il valore di partenza, vuol dire 1 mm su una corda di 1 m. Un valore piu grande produce una curva piu semplice, ma piu lontana dal file; uno piu piccolo segue i punti piu da vicino, ma puo copiarne anche i piccoli errori. Se un avviso dice che le due facce si incrociano vicino al bordo d'uscita serve un valore piu piccolo, per esempio 0.0001. La distanza massima davvero ottenuta si legge nell'uscita Max Deviation, in percento della corda. I calcoli aerodinamici non cambiano, perche XFOIL e OpenVSP leggono i punti del file.)",
            Parametro(12).ComeUiNumber());
        /* 13 */ inputs.AddInteger("DAT Export Points", "DatPts",
            "Number of points sampled on the rebuilt curve to write a new .dat file. They do not change the curve.\n(Punti campionati sulla curva ricostruita per scrivere un nuovo .dat. Non cambiano la curva.)",
            Parametro(13).ComeUiInteger());
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0  */ outputs.AddText("Airfoil List", "List", "Airfoils found in the folder.\n(Profili presenti nella cartella.)", Access.Twig);
        /* 1  */ outputs.AddText("Selected Airfoil", "Name", "Name of the selected airfoil.\n(Nome del profilo selezionato.)");
        /* 2  */ outputs.AddText("Original Coordinates", "Txt", "Coordinate lines read from the file.\n(Righe di coordinate lette dal file.)", Access.Twig);
        /* 3  */ outputs.AddPoint("Original Points", "OPts", "File points after chord and incidence.\n(Punti del file dopo corda e incidenza.)", Access.Twig);
        /* 4  */ outputs.AddCurve("Original Curve", "OCrv", "Cubic curve through all file points, for reference.\n(Cubica per tutti i punti del file, come riferimento.)");
        /* 5  */ outputs.AddCurve("Rebuilt Curve", "RCrv", "Smooth G2 airfoil curve.\n(Curva di profilo liscia, G2.)");
        /* 6  */ outputs.AddPoint("DAT Export Points", "DatPts", "Points on the rebuilt curve in Selig order, TE-upper-LE-lower-TE.\n(Punti sulla curva ricostruita in ordine Selig.)", Access.Twig);
        /* 7  */ outputs.AddCurve("Chord Line", "Chord", "Chord line from leading edge to trailing edge.\n(Linea di corda dal bordo d'entrata al bordo d'uscita.)");
        /* 8  */ outputs.AddPoint("Incidence Loc", "IncLoc", "Rotation point of the incidence on the chord line.\n(Centro di rotazione dell'incidenza sulla corda.)");
        /* 9  */ outputs.AddPoint("Quarter-Chord Point", "QC", "Point at 25 % of the chord.\n(Punto al quarto di corda.)");
        /* 10 */ outputs.AddNumber("Chord", "c", "Chord length in metres.\n(Lunghezza della corda in metri.)");
        /* 11 */ outputs.AddPoint("Leading Edge", "LE", "Leading edge point of the file.\n(Bordo d'entrata del file.)");
        /* 12 */ outputs.AddPoint("Trailing Edge", "TE", "Trailing edge point: midpoint of the TE thickness.\n(Bordo d'uscita: punto medio dello spessore.)");
        /* 13 */ outputs.AddText("Log", "Log", "Step by step report of the rebuild.\n(Diario passo per passo della ricostruzione.)", Access.Twig);
        /* 14 */ outputs.AddNumber("Max Deviation", "Dev", "Largest distance of the file points from the rebuilt curve, in % of chord.\n(Scostamento massimo, in % di corda.)");
        /* 15 */ outputs.AddNumber("LE Deviation", "LEDev", "Largest distance near the leading edge (x/c < 0.05), in % of chord.\n(Scostamento al bordo d'entrata, in % di corda.)");
        /* 16 */ outputs.AddInteger("Curvature Wiggles", "Wig", "Sign changes of the curvature derivative: fewer is smoother.\n(Cambi di segno di dk/ds: meno sono, piu la curva e liscia.)");
        /* 17 */ outputs.AddGeneric("Airfoil", "Af",
            "The airfoil for a wing section: file, rebuilt curve and chord line on one wire. Connect it to Root Airfoil or Tip Airfoil of Wing Definition.\n(Il profilo per una sezione d'ala: file, curva ricostruita e corda su un solo filo. Va collegato a Root Airfoil o Tip Airfoil di Wing Definition.)");
    }

    #endregion

    #region Ricostruzione del profilo e scrittura delle uscite

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string percorsoCartella)) return;
        _ultimaCartella = percorsoCartella;
        AggiornaMenuProfili(percorsoCartella);
        if (!accesso.GetItem(1, out int indiceProfilo)) return;
        if (!accesso.GetItem(2, out double cordaMetri)) return;
        if (!accesso.GetItem(3, out Angle incidenza)) return;
        if (!accesso.GetItem(4, out double centroIncidenza)) return;

        accesso.GetItem(5, out int taglioBordoEntrata);
        accesso.GetItem(6, out double bulgeEntrataEstradosso);
        accesso.GetItem(7, out double bulgeEntrataIntradosso);
        accesso.GetItem(8, out int taglioBordoUscita);

        // Il parametro dichiarato con AddEnum si rilegge direttamente come enum.
        accesso.GetItem(9, out ModalitaChiusuraProfilo chiusura);

        accesso.GetItem(10, out double bulgeUscitaEstradosso);
        accesso.GetItem(11, out double bulgeUscitaIntradosso);
        accesso.GetItem(12, out double tolleranzaFit);
        accesso.GetItem(13, out int puntiDat);

        // La corda arriva in metri; il profilo si disegna nelle unita del documento.
        double unMetro = UnitaDocumento.UnMetro();
        double corda = cordaMetri * unMetro;

        OpzioniProfilo opzioni = new(
            percorsoCartella,
            indiceProfilo,
            corda,
            incidenza.Radians,
            centroIncidenza,
            taglioBordoEntrata,
            bulgeEntrataEstradosso,
            bulgeEntrataIntradosso,
            taglioBordoUscita,
            chiusura,
            bulgeUscitaEstradosso,
            bulgeUscitaIntradosso,
            tolleranzaFit,
            puntiDat);

        // RicostruttoreProfilo e una classe statica: non si istanzia, si chiama.
        // Costruisci fa tutto il lavoro e restituisce un unico record con i risultati,
        // oppure null se qualcosa e andato storto (il motivo e gia nella diagnostica).
        RisultatoProfilo? risultato = RicostruttoreProfilo.Costruisci(
            opzioni,
            diagnostica,
            new AvanzamentoGrasshopper(accesso),
            annullamento);

        if (risultato is null)
            return;

        Label = risultato.Etichetta;

        // Nome del profilo e corda viaggiano insieme alla geometria: a valle si leggono
        // senza doverli ricablare dal componente.
        MetaData identita = DatiAggiuntivi.Da(
            ("profilo", risultato.NomeSelezionato),
            ("corda", risultato.LunghezzaCorda / unMetro));

        accesso.SetTwig(0, [.. risultato.NomiProfili], null, null);
        accesso.SetItem(1, risultato.NomeSelezionato);
        accesso.SetTwig(2, [.. risultato.TestoPuntiOriginali], null, null);
        accesso.SetTwig(3, [.. risultato.PuntiOriginali], DatiAggiuntivi.Ripeti(risultato.PuntiOriginali.Count, identita), null);
        accesso.SetItem(4, risultato.CurvaOriginale, identita);
        accesso.SetItem(5, risultato.CurvaRicostruita, identita);

        /* Bordi d'uscita sottili (63-006): con una tolleranza larga dorso e ventre si incrociano e il profilo
           incrociato non da un solido. Soglia in frazione di corda: un incrocio piu piccolo non conta. */
        if (risultato.CurvaRicostruita is Curve ricostruita
            && Rhino.Geometry.Intersect.Intersection.CurveSelf(ricostruita, 1e-7 * ricostruita.GetBoundingBox(true).Diagonal.Length) is { Count: > 0 })
            diagnostica.Avviso("Fit Tolerance", "Dorso e ventre della curva ricostruita si incrociano vicino al bordo d'uscita: riduci Fit Tolerance (per esempio 0.0001).");
        accesso.SetTwig(6, [.. risultato.PuntiEsportazioneDat], DatiAggiuntivi.Ripeti(risultato.PuntiEsportazioneDat.Count, identita), null);
        accesso.SetItem(7, risultato.Corda, identita);
        accesso.SetItem(8, risultato.CentroIncidenza);
        accesso.SetItem(9, risultato.QuartoCorda);
        accesso.SetItem(10, risultato.LunghezzaCorda / unMetro);
        accesso.SetItem(11, risultato.BordoEntrata);
        accesso.SetItem(12, risultato.BordoUscita);
        accesso.SetTwig(13, [.. risultato.Diario], null, null);
        accesso.SetItem(14, risultato.ScostamentoMassimoPercento);
        accesso.SetItem(15, risultato.ScostamentoBordoEntrataPercento);
        accesso.SetItem(16, risultato.Ondulazioni);
        accesso.SetItem(17, new ProfiloAla(
            risultato.NomeSelezionato,
            risultato.PercorsoFile,
            risultato.CurvaRicostruita,
            new Rhino.Geometry.Line(risultato.Corda.PointAtStart, risultato.Corda.PointAtEnd)));

        // Anteprima nella finestra, se e aperta. Esegui gira fuori dal thread
        // dell'interfaccia: AsyncInvoke porta la chiamata sul thread giusto, senza aspettare.
        if (_finestra is FinestraProfilo finestra)
        {
            string anteprima = string.Format(
                CultureInfo.InvariantCulture,
                "{0}   LE dev {1:0.000} %c   max dev {2:0.000} %c   wiggles {3}",
                risultato.NomeSelezionato, risultato.ScostamentoBordoEntrataPercento, risultato.ScostamentoMassimoPercento, risultato.Ondulazioni);
            Eto.Forms.Application.Instance.AsyncInvoke(() => finestra.MostraAnteprima(anteprima));
        }
    }

    #endregion

    #region Menu a tendina dell'ingresso Airfoil

    /// <summary>Cartella con cui e stato riempito il menu: evita di rifarlo a ogni calcolo.</summary>
    private string? _cartellaMenu;

    /// <summary>Lucchetto per _cartellaMenu: con piu profili scelti Esegui gira su piu thread insieme.</summary>
    private readonly Lock _bloccoMenu = new();

    /// <summary>
    /// Riempie il menu a tendina dell'ingresso Airfoil con i nomi dei profili della cartella.
    /// </summary>
    /// <remarks>
    /// In GH2 il menu a tendina di un ingresso sono i suoi "Presets": coppie nome -> valore.
    /// Qui il nome e quello del profilo e il valore e il suo indice nella cartella, cioe
    /// proprio il numero che l'ingresso Airfoil si aspetta. Un Preset Picker collegato
    /// all'ingresso legge questi preset e mostra la lista.
    /// Si rifa solo quando cambia la cartella (1554 voci: rifarlo a ogni slider sarebbe spreco).
    ///
    /// THREAD: con la selezione multipla del Preset Picker (piu profili insieme) GH2 chiama
    /// Esegui una volta per profilo, anche in parallelo. Due thread che svuotano e riempiono
    /// lo stesso elenco insieme facevano cadere Rhino. Quindi: il lucchetto fa passare un solo
    /// thread e l'elenco si modifica sul thread dell'interfaccia (AsyncInvoke), dove il
    /// Preset Picker lo legge.
    /// </remarks>
    private void AggiornaMenuProfili(string percorsoCartella)
    {
        lock (_bloccoMenu)
        {
            if (percorsoCartella == _cartellaMenu) return;
            _cartellaMenu = percorsoCartella;
        }

        if (Parameters.Input(IngressoProfilo) is not Parameter<int> ingresso) return;
        if (ingresso.Presets is not { } menu) return;

        string[] nomi = [.. CatalogoProfili.Elenca(percorsoCartella).Select(CatalogoProfili.NomeProfilo)];

        Eto.Forms.Application.Instance.AsyncInvoke(() =>
        {
            menu.Clear();
            for (int indice = 0; indice < nomi.Length; indice++)
                menu.Add(nomi[indice], string.Empty, indice);
        });
    }

    #endregion

    #region Finestra del profilo

    /// <summary>Ultima cartella letta dall'ingresso 0: serve alla finestra, che si apre fuori dalla soluzione.</summary>
    private volatile string? _ultimaCartella;

    /// <summary>La finestra aperta per questo componente, oppure null.</summary>
    private volatile FinestraProfilo? _finestra;

    /// <inheritdoc />
    /// <remarks>
    /// Due vie per aprire la finestra del profilo:
    ///   1. DOPPIO CLIC sul componente, vedi <see cref="AttributiProfilo"/>;
    ///   2. tasto destro > "Airfoil Settings", in fondo al menu.
    ///
    /// Pattern: AppendToInputPanel e il punto in cui GH2 lascia a ogni oggetto aggiungere i
    /// propri controlli Eto al menu del tasto destro (lo chiama Canvas.PopulateDocumentObjectMenu);
    /// si chiama prima la base, poi si aggiunge il nostro.
    /// </remarks>
    public override void AppendToInputPanel(InputPanel pannello)
    {
        base.AppendToInputPanel(pannello);

        using (pannello.BeginCategory("Airfoil"))
        {
            Eto.Forms.Button pulsante = new() { Text = "Airfoil Settings", ToolTip = "Choose the airfoil and set the parameters. Shortcut: double-click the component.\n(Scegli il profilo e regola i parametri. Scorciatoia: doppio clic sul componente.)" };
            pulsante.Click += (_, _) => ApriFinestra();
            pannello.Add(pulsante);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Gli "attributi" sono la parte grafica del componente sul canvas: disegno, clic,
    /// doppio clic. Sostituiamo quelli standard con <see cref="AttributiProfilo"/>, che
    /// sono identici ma aprono la finestra al doppio clic.
    /// </remarks>
    protected override Grasshopper2.Doc.IAttributes CreateAttributes() => new AttributiProfilo(this);

    /// <summary>
    /// Attributi del componente: come quelli standard, piu il doppio clic che apre la finestra.
    /// </summary>
    /// <remarks>
    /// Pattern: EREDITARIETA + EVENTO. ComponentAttributes fa gia tutto (disegno,
    /// ingressi, uscite); noi aggiungiamo un solo comportamento, il doppio clic.
    ///
    /// Attenzione: sul canvas di GH2 il doppio clic su un componente NON passa da
    /// HandleDoubleClick, ma dal "Responder" (l'oggetto che gestisce mouse e tastiera).
    /// Il Responder offre l'evento MouseDoubleClickHook, che scatta quando il canvas non ha
    /// gia usato il doppio clic per altro: ci si iscrive li, come fa GH2 per i suoi componenti.
    ///
    /// E una classe annidata (dentro Airfoil_Component) cosi puo chiamare il metodo privato
    /// ApriFinestra senza renderlo pubblico.
    /// </remarks>
    private sealed class AttributiProfilo : Grasshopper2.Doc.Attributes.ComponentAttributes
    {
        public AttributiProfilo(Airfoil_Component componente) : base(componente)
        {
            // Lambda: riceve gli argomenti del mouse (non ci servono, "_") e restituisce
            // Handled = "gestito, GH2 non faccia altro".
            Responder.MouseDoubleClickHook += _ =>
            {
                componente.ApriFinestra();
                return Grasshopper2.UI.Flex.Response.Handled;
            };
        }
    }

    /// <summary>
    /// Apre la finestra del profilo, oppure la porta davanti se e gia aperta.
    /// </summary>
    /// <remarks>
    /// La finestra e figlia dell'editor di Grasshopper (Editor.Instance) e non modale:
    /// Grasshopper resta utilizzabile mentre si muovono gli slider.
    /// </remarks>
    private void ApriFinestra()
    {
        if (_finestra is FinestraProfilo aperta)
        {
            aperta.BringToFront();
            return;
        }

        string[] nomi = [.. CatalogoProfili.Elenca(_ultimaCartella).Select(CatalogoProfili.NomeProfilo)];

        FinestraProfilo finestra = new("Airfoil From File", nomi, IngressoProfilo, ParametriFinestra, new SorgenteIngressi(this))
        {
            Owner = Editor.Instance,
        };
        finestra.Closed += (_, _) => _finestra = null;
        _finestra = finestra;
        finestra.Show();
    }

    /// <summary>
    /// Il componente visto dalla finestra: legge e scrive i valori interni degli ingressi.
    /// </summary>
    /// <remarks>
    /// Pattern: ADATTATORE. La finestra conosce solo <see cref="ISorgenteParametri"/>; qui si
    /// traduce in Parameter&lt;T&gt; di GH2. Il valore "interno" di un ingresso (PersistentData)
    /// e quello che GH2 usa quando l'ingresso non ha fili ed e salvato nel file .ghz:
    /// la finestra non tiene copie, quindi non puo andare fuori sincrono.
    /// </remarks>
    private sealed class SorgenteIngressi(Airfoil_Component componente) : ISorgenteParametri
    {
        public bool IngressoCollegato(int indiceIngresso) =>
            componente.Parameters.Input(indiceIngresso) is AbstractParameter ingresso && ingresso.Inputs.Count > 0;

        public double LeggiValore(int indiceIngresso) => componente.Parameters.Input(indiceIngresso) switch
        {
            Parameter<double> numero => Primo(numero),
            Parameter<int> intero => Primo(intero),
            Parameter<Angle> angolo => Primo(angolo).Degrees,
            _ => 0.0,
        };

        public void ScriviValore(int indiceIngresso, double valore)
        {
            switch (componente.Parameters.Input(indiceIngresso))
            {
                case Parameter<double> numero:
                    numero.Set([valore]);
                    break;
                case Parameter<int> intero:
                    intero.Set([(int)Math.Round(valore)]);
                    break;
                case Parameter<Angle> angolo:
                    angolo.Set([Angle.FromDegrees(valore)]);
                    break;
                default:
                    return;
            }

            componente.Document?.Solution.DelayedExpire(componente.Parameters.Input(indiceIngresso));
        }

        /// <summary>Primo valore interno dell'ingresso, oppure il valore predefinito del tipo.</summary>
        private static T Primo<T>(Parameter<T> ingresso) =>
            ingresso.PersistentData.AllPears.Select(pera => pera.Item).FirstOrDefault()!;
    }

    #endregion
}
