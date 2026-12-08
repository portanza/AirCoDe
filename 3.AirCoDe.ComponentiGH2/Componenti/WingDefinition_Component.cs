using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using GrasshopperIO;
using AirCoDe.Geometria.Unita;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Raccoglie i dati di un'ala in una <see cref="DefinizioneAla"/>: la fonte unica da cui
/// partono la geometria Rhino (Wing) e lo scambio con OpenVSP.
/// </summary>
/// <remarks>
/// Input: radice (corda, twist), pannelli come liste (un elemento per pannello, come le
/// sezioni XSec_i di OpenVSP), profili, posizione, calettamento, simmetria.
/// Una lista con un solo elemento vale per tutti i pannelli; la lunghezza di Span decide
/// quanti pannelli ci sono.
/// Output: la definizione e le grandezze di pianta (S, b, AR, MAC, rastremazione).
/// </remarks>
[IoId("0b6f2d0e-8f3a-4f61-a1e4-3c2f7d9b5a10")]
public sealed class WingDefinition_Component : ComponenteAirCoDe
{
    public WingDefinition_Component()
        : base(
            "Wing Definition",
            "Wing data as OpenVSP wing sections: one list item per panel.\n(Dati dell'ala come le sezioni OpenVSP: un elemento per pannello.)",
            "Draw")
    {
    }

    public WingDefinition_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "legge-alare.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0  */ inputs.AddText("Name", "Name",
            "Wing name, as the OpenVSP component name.\n(Nome dell'ala, come il componente OpenVSP.)").Set("Wing");
        /* 1  */ inputs.AddNumber("Root Chord", "Cr",
            "Chord of the root section, in metres.\n(Corda della sezione di radice, in metri.)").Set(1.0);
        /* 2  */ inputs.AddAngle("Root Twist", "TwR",
            "Absolute twist of the root section, positive nose up.\n(Svergolamento assoluto della radice, positivo cabra.)").Set(Angle.Zero);
        /* 3  */ inputs.AddNumber("Span", "b",
            "Span of each panel along its dihedral (OpenVSP section Span), half wing, in metres. One item per panel.\n(Apertura di ogni pannello lungo il diedro, semiala, in metri. Un elemento per pannello.)",
            Access.Twig);
        /* 4  */ inputs.AddNumber("Tip Chord", "Ct",
            "Chord at the outer end of each panel, in metres.\n(Corda all'estremita esterna di ogni pannello, in metri.)", Access.Twig);
        /* 5  */ inputs.AddAngle("Sweep", "Swp",
            "Sweep of each panel, measured at Sweep Location.\n(Freccia di ogni pannello, misurata a Sweep Location.)", Access.Twig).Set(Angle.Zero);
        /* 6  */ inputs.AddNumber("Sweep Location", "SwpLoc",
            "Chord fraction where the sweep is measured: 0 = LE, 0.25 = quarter chord, 1 = TE.\n(Frazione di corda dove si misura la freccia.)", Access.Twig).Set(0.25);
        /* 7  */ inputs.AddAngle("Dihedral", "Dih",
            "Absolute dihedral of each panel, positive tip up.\n(Diedro assoluto di ogni pannello, positivo estremita in alto.)", Access.Twig).Set(Angle.Zero);
        /* 8  */ inputs.AddAngle("Tip Twist", "TwT",
            "Absolute twist at the outer end of each panel, positive nose up; about an axis parallel to the pitch axis, so it is streamwise twist.\n(Svergolamento assoluto all'estremita di ogni pannello, positivo cabra; attorno a un asse parallelo a quello di beccheggio, quindi e lo svergolamento nella direzione del volo.)",
            Access.Twig).Set(Angle.Zero);
        /* 9  */ inputs.AddNumber("Twist Location", "TwLoc",
            "Chord fraction of the twist axis, same for all sections.\n(Frazione di corda dell'asse del twist, uguale per tutte le sezioni.)").Set(0.25);
        /* 10 */ inputs.AddText("Airfoil Files", "Files",
            "Airfoil .dat file of each section: 1 for all, or root + one per panel. Used by OpenVSP.\n(File .dat del profilo di ogni sezione: 1 per tutte, oppure radice + uno per pannello. Li usa OpenVSP.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 11 */ inputs.AddPoint("Root LE Position", "Pos",
            "Root leading edge (before twist), as a point of the Rhino document; converted to metres.\n(Bordo d'entrata della radice, prima del twist, come punto del documento Rhino; convertito in metri.)").Set(Point3d.Origin);
        /* 12 */ inputs.AddAngle("Incidence", "Inc",
            "Incidence of the whole wing about the root LE, positive nose up (OpenVSP Y Rotation).\n(Calettamento dell'ala attorno al LE di radice, positivo cabra.)").Set(Angle.Zero);
        /* 13 */ inputs.AddBoolean("Symmetric", "Sym",
            "Mirror the wing about the aircraft plane of symmetry.\n(Specchia l'ala rispetto al piano di simmetria del velivolo.)").Set(true);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Wing Definition", "WDef", "Wing data for Wing and OpenVSP Export.\n(Dati dell'ala per Wing e OpenVSP Export.)");
        /* 1 */ outputs.AddNumber("Area", "S", "Planform (projected) area in m2, whole wing if symmetric.\n(Superficie in pianta in m2, ala intera se simmetrica.)");
        /* 2 */ outputs.AddNumber("Projected Span", "B", "Projected span in metres, whole wing if symmetric.\n(Apertura proiettata in metri, ala intera se simmetrica.)");
        /* 3 */ outputs.AddNumber("Aspect Ratio", "AR", "b^2 / S.\n(Allungamento.)");
        /* 4 */ outputs.AddNumber("Mean Aerodynamic Chord", "MAC", "(1/S) integral of c^2 dy, in metres.\n(Corda media aerodinamica, in metri.)");
        /* 5 */ outputs.AddNumber("Taper Ratio", "TR", "Tip chord / root chord.\n(Rastremazione.)");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        accesso.GetItem(0, out string nome);
        if (!accesso.GetItem(1, out double cordaRadice)) return;
        accesso.GetItem(2, out Angle twistRadice);
        if (!accesso.GetItemArray(3, out double[] aperture)) return;
        if (!accesso.GetItemArray(4, out double[] cordeEstremita)) return;
        accesso.GetItemArray(5, out Angle[] frecce);
        accesso.GetItemArray(6, out double[] posizioniFreccia);
        accesso.GetItemArray(7, out Angle[] diedri);
        accesso.GetItemArray(8, out Angle[] twistEstremita);
        accesso.GetItem(9, out double posizioneTwist);
        if (!accesso.GetItemArray(10, out string[] profili)) profili = [];
        accesso.GetItem(11, out Point3d posizioneRhino);
        accesso.GetItem(12, out Angle incidenza);
        accesso.GetItem(13, out bool simmetrica);

        #endregion

        #region Pannelli

        int numeroPannelli = aperture.Length;

        /* Ogni lista deve avere un elemento per pannello, oppure uno solo che vale per tutti. */
        if (!ControllaLunghezza("Tip Chord", cordeEstremita, numeroPannelli, diagnostica)
            || !ControllaLunghezza("Sweep", frecce, numeroPannelli, diagnostica)
            || !ControllaLunghezza("Sweep Location", posizioniFreccia, numeroPannelli, diagnostica)
            || !ControllaLunghezza("Dihedral", diedri, numeroPannelli, diagnostica)
            || !ControllaLunghezza("Tip Twist", twistEstremita, numeroPannelli, diagnostica))
            return;

        if (profili.Length is not (0 or 1) && profili.Length != numeroPannelli + 1)
        {
            diagnostica.Errore("Airfoil Files", $"Servono 0, 1 oppure {numeroPannelli + 1} file (radice + uno per pannello).");
            return;
        }

        PannelloAla[] pannelli = new PannelloAla[numeroPannelli];
        for (int i = 0; i < numeroPannelli; i++)
        {
            pannelli[i] = new PannelloAla(
                aperture[i],
                Elemento(cordeEstremita, i),
                Elemento(frecce, i).Degrees,
                Elemento(posizioniFreccia, i),
                Elemento(diedri, i).Degrees,
                Elemento(twistEstremita, i).Degrees,
                Profilo(profili, i + 1));
        }

        #endregion

        // Il punto viene dal documento Rhino: si riporta in metri come tutti gli altri dati.
        Point3d posizioneMetri = posizioneRhino / UnitaDocumento.UnMetro();

        DefinizioneAla ala = new(
            nome,
            cordaRadice,
            twistRadice.Degrees,
            Profilo(profili, 0),
            posizioneTwist,
            pannelli,
            TerneVelivolo.DaRhinoAVsp(new Punto3D(posizioneMetri.X, posizioneMetri.Y, posizioneMetri.Z)),
            incidenza.Degrees,
            simmetrica);

        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
        {
            foreach (string problema in problemi)
                diagnostica.Errore("Ala non valida", problema);
            return;
        }

        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(ala);

        accesso.SetItem(0, ala);
        accesso.SetItem(1, caratteristiche.Superficie);
        accesso.SetItem(2, caratteristiche.Apertura);
        accesso.SetItem(3, caratteristiche.Allungamento);
        accesso.SetItem(4, caratteristiche.CordaMediaAerodinamica);
        accesso.SetItem(5, caratteristiche.Rastremazione);
    }

    #region Appoggio

    /// <summary>
    /// Controlla che una lista abbia un elemento per pannello, oppure uno solo.
    /// </summary>
    /// <remarks>Input: nome dell'ingresso, lista, numero di pannelli. Output: false con errore se non va.</remarks>
    private static bool ControllaLunghezza<T>(string nomeIngresso, T[] valori, int numeroPannelli, IDiagnostica diagnostica)
    {
        if (valori.Length == 1 || valori.Length == numeroPannelli)
            return true;

        diagnostica.Errore(nomeIngresso, $"Servono 1 oppure {numeroPannelli} valori (uno per pannello); ne sono arrivati {valori.Length}.");
        return false;
    }

    /// <summary>Elemento i della lista; con un solo elemento, quello vale per tutti.</summary>
    private static T Elemento<T>(T[] valori, int indice) => valori.Length == 1 ? valori[0] : valori[indice];

    /// <summary>File del profilo della sezione indicata, o null se non ci sono file.</summary>
    private static string? Profilo(string[] profili, int indiceSezione)
        => profili.Length == 0 ? null : Elemento(profili, indiceSezione);

    #endregion
}
