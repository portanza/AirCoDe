using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Geometria.Ali;
using AirCoDe2.ComponentiGH2.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe2.ComponentiGH2.Componenti;

/// <summary>
/// Costruisce la superficie di una semiala interpolando il profilo di radice e quello di estremita
/// lungo le stazioni della legge alare.
/// </summary>
/// <remarks>
/// Input: profili di radice ed estremita con le rispettive linee di corda e punti al quarto di
/// corda, le serie per stazione prodotte da Wing Law, e i parametri di campionamento.
/// Output: curve di sezione, superficie dell'ala, albero dei punti per stazione, curve di bordo
/// d'entrata e d'uscita, curva del quarto di corda e guide longitudinali.
/// Gli algoritmi stanno in <see cref="CostruttoreAla"/>: qui c'e solo il cablaggio dei parametri.
/// </remarks>
[IoId("f3a78517-5d74-4b50-96d4-66b8d0c4f2a9")]
public sealed class Wing_Component : ComponenteAirCoDe
{
    public Wing_Component()
        : base("Wing", "Costruisce l'ala dai profili di radice ed estremita e dalla legge alare.", "Draw")
    {
        // La costruzione e deterministica e non tocca stato condiviso.
        Threading = ThreadingState.MultiThreaded;
    }

    public Wing_Component(IReader reader) : base(reader)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0  */ inputs.AddCurve("Root Profile", "Root", "Profilo di radice.");
        /* 1  */ inputs.AddCurve("Root Chord Line", "RChord", "Linea di corda di radice.");
        /* 2  */ inputs.AddPoint("Root Quarter-Chord Point", "RQC", "Punto al quarto di corda di radice.");
        /* 3  */ inputs.AddCurve("Tip Profile", "Tip", "Profilo di estremita.");
        /* 4  */ inputs.AddCurve("Tip Chord Line", "TChord", "Linea di corda di estremita.");
        /* 5  */ inputs.AddPoint("Tip Quarter-Chord Point", "TQC", "Punto al quarto di corda di estremita.");
        /* 6  */ inputs.AddPoint("Quarter-Chord Points", "QC", "Punti al quarto di corda lungo la semiapertura.", Access.Twig);
        /* 7  */ inputs.AddNumber("Chord Values", "C(y)", "Distribuzione di corda.", Access.Twig);
        /* 8  */ inputs.AddNumber("Twist Values", "Tw(y)", "Distribuzione di svergolamento.", Access.Twig);
        /* 9  */ inputs.AddPlane("Section Planes", "Pln", "Piani delle sezioni.", Access.Twig);
        /* 10 */ inputs.AddInteger("Profile Samples", "S", "Numero di punti campionati su ogni profilo.", new UiInteger(80, 20, 500));
        /* 11 */ inputs.AddInteger("Spanwise Guide Step", "G", "Usa una guida longitudinale ogni G punti di sezione.", new UiInteger(4, 1, 50));
        /* 12 */ inputs.AddBoolean("Close Sections", "Close", "Chiude le curve di sezione generate.").Set(true);
        /* 13 */ inputs.AddBoolean("Build Network Surface", "Net", "Costruisce la superficie dell'ala con le curve di rete.").Set(true);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddCurve("Section Curves", "Sec", "Curve di sezione generate.", Access.Twig);
        /* 1 */ outputs.AddSurface("Wing Surface", "Wing", "Superficie dell'ala costruita come rete.", Access.Twig);
        /* 2 */ outputs.AddPoint("Section Points", "Pts", "Punti campionati sulle curve di sezione finali, un ramo per stazione.", Access.Tree);
        /* 3 */ outputs.AddCurve("Leading Edge Curve", "LE", "Curva interpolata del bordo d'entrata.");
        /* 4 */ outputs.AddCurve("Trailing Edge Curve", "TE", "Curva interpolata del bordo d'uscita.");
        /* 5 */ outputs.AddCurve("Quarter-Chord Curve", "QC", "Curva interpolata del quarto di corda.");
        /* 6 */ outputs.AddCurve("Spanwise Guide Curves", "Guides", "Guide longitudinali costruite sui punti ricampionati.", Access.Twig);
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out Curve profiloRadice)) return;
        if (!accesso.GetItem(1, out Curve lineaCordaRadice)) return;
        if (!accesso.GetItem(2, out Point3d quartoCordaRadice)) return;
        if (!accesso.GetItem(3, out Curve profiloEstremita)) return;
        if (!accesso.GetItem(4, out Curve lineaCordaEstremita)) return;
        if (!accesso.GetItem(5, out Point3d quartoCordaEstremita)) return;

        if (!accesso.GetItemArray(6, out Point3d[] puntiQuartoCorda)) return;
        if (!accesso.GetItemArray(7, out double[] valoriCorda)) return;
        if (!accesso.GetItemArray(8, out double[] valoriTwist)) return;
        if (!accesso.GetItemArray(9, out Plane[] pianiSezione)) return;

        if (!accesso.GetItem(10, out int numeroCampioniProfilo)) return;
        if (!accesso.GetItem(11, out int passoGuide)) return;
        if (!accesso.GetItem(12, out bool chiudiSezioni)) return;
        if (!accesso.GetItem(13, out bool costruisciSuperficie)) return;

        // Le tolleranze vengono dal documento tramite Grasshopper: la libreria non
        // interroga RhinoDoc.ActiveDoc, cosi resta usabile anche fuori dal canvas.
        accesso.GetTolerance(out double tolleranzaAssoluta, out double tolleranzaAngolare);

        OpzioniAla opzioni = new(
            profiloRadice,
            lineaCordaRadice,
            quartoCordaRadice,
            profiloEstremita,
            lineaCordaEstremita,
            quartoCordaEstremita,
            puntiQuartoCorda,
            valoriCorda,
            valoriTwist,
            pianiSezione,
            numeroCampioniProfilo,
            passoGuide,
            chiudiSezioni,
            costruisciSuperficie,
            tolleranzaAssoluta,
            tolleranzaAngolare);

        RisultatoAla? risultato = CostruttoreAla.Costruisci(
            opzioni,
            diagnostica,
            new AvanzamentoGrasshopper(accesso),
            annullamento);

        if (risultato is null)
            return;

        // Ogni sezione porta con se la stazione da cui nasce, con corda e svergolamento.
        MetaData[] perSezione = DatiPerSezione(risultato.CurveSezione.Count, valoriCorda, valoriTwist);

        accesso.SetTwig(0, [.. risultato.CurveSezione], perSezione, null);
        accesso.SetTwig(1, [.. risultato.SuperficiAla], null, null);
        accesso.SetTree(2, CostruisciAlberoPunti(risultato.PuntiPerSezione, perSezione));
        accesso.SetItem(3, risultato.CurvaBordoEntrata);
        accesso.SetItem(4, risultato.CurvaBordoUscita);
        accesso.SetItem(5, risultato.CurvaQuartoCorda);
        accesso.SetTwig(6, [.. risultato.CurveGuida], null, null);
    }

    /// <summary>
    /// Ramifica i punti di sezione in un albero Grasshopper, un ramo per stazione.
    /// </summary>
    /// <remarks>
    /// Input: matrice dei punti, una lista per stazione.
    /// Output: albero con percorso pari all'indice della stazione, come faceva il
    /// componente Grasshopper 1 con GH_Path.
    /// </remarks>
    private static ITree CostruisciAlberoPunti(
        IReadOnlyList<IReadOnlyList<Point3d>> puntiPerSezione,
        MetaData[] perSezione)
    {
        int numeroSezioni = puntiPerSezione.Count;

        Grasshopper2.Data.Path[] percorsi = new Grasshopper2.Data.Path[numeroSezioni];
        Point3d[][] punti = new Point3d[numeroSezioni][];
        MetaData[][] dati = new MetaData[numeroSezioni][];

        for (int indiceSezione = 0; indiceSezione < numeroSezioni; indiceSezione++)
        {
            percorsi[indiceSezione] = new Grasshopper2.Data.Path(indiceSezione);
            punti[indiceSezione] = [.. puntiPerSezione[indiceSezione]];
            dati[indiceSezione] = DatiAggiuntivi.Ripeti(
                punti[indiceSezione].Length,
                indiceSezione < perSezione.Length ? perSezione[indiceSezione] : MetaData.Empty);
        }

        return Garden.TreeFromArrays(new Paths(percorsi), punti, dati);
    }

    /// <summary>
    /// Costruisce i metadati di ogni sezione generata.
    /// </summary>
    /// <remarks>
    /// Input: numero di sezioni riuscite e le serie di corda e svergolamento per stazione.
    /// Output: un metadato per sezione, con indice, corda e svergolamento in gradi. Se una
    /// stazione e stata scartata le serie sono piu lunghe delle sezioni, e i valori in
    /// eccesso vengono semplicemente ignorati.
    /// </remarks>
    private static MetaData[] DatiPerSezione(int numeroSezioni, double[] valoriCorda, double[] valoriTwist)
    {
        MetaData[] dati = new MetaData[numeroSezioni];

        for (int indice = 0; indice < numeroSezioni; indice++)
        {
            dati[indice] = DatiAggiuntivi.Da(
                ("sezione", indice),
                ("corda", indice < valoriCorda.Length ? valoriCorda[indice] : (object?)null),
                ("twist", indice < valoriTwist.Length ? RhinoMath.ToDegrees(valoriTwist[indice]) : (object?)null));
        }

        return dati;
    }
}
