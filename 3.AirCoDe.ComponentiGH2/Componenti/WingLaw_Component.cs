using AirCoDe2.Aeronautica.Ali;
using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Geometria.Ali;
using AirCoDe2.ComponentiGH2.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino;

namespace AirCoDe2.ComponentiGH2.Componenti;

/// <summary>
/// Genera la legge geometrica di una semiala lungo la linea del quarto di corda.
/// </summary>
/// <remarks>
/// Input: apertura alare, freccia al quarto di corda, diedro, corde di radice ed estremita,
/// twist di radice ed estremita e numero di stazioni.
/// Output: eta, coordinate lungo l'apertura, punti di quarto di corda, corde e twist locali,
/// piani sezione, linea del quarto di corda e punti di bordo d'entrata e d'uscita.
/// La matematica sta in <see cref="GeneratoreLeggeAla"/> e la traduzione in geometria Rhino
/// in <see cref="GeometriaLeggeAla"/>: qui c'e solo il cablaggio dei parametri.
/// </remarks>
[IoId("d8d74f00-c7d9-4e30-8e5b-3b611e65a1c3")]
public sealed class WingLaw_Component : ComponenteAirCoDe
{
    public WingLaw_Component()
        : base("Wing Law", "Costruisce le leggi di corda e svergolamento lungo la linea del quarto di corda.", "Draw")
    {
        // Ogni stazione e indipendente e il calcolo e puro: le iterazioni possono andare in parallelo.
        Threading = ThreadingState.MultiThreaded;
    }

    public WingLaw_Component(IReader reader) : base(reader)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "legge-alare.png";

    /// <summary>Numero minimo di stazioni che rende definita una legge alare.</summary>
    private const int StazioniMinime = 2;

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddNumber("Wing Span", "b", "Apertura alare totale.", new UiNumber(3, 10.0m, 0.1m, 1000m));
        /* 1 */
        inputs.AddAngle("Sweep 25%", "L25", "Angolo di freccia al quarto di corda.").Set(Angle.Zero);
        /* 2 */
        inputs.AddAngle("Dihedral Angle", "G", "Angolo di diedro.").Set(Angle.Zero);
        /* 3 */
        inputs.AddNumber("Root Chord Length", "Cr", "Corda alla radice.", new UiNumber(3, 2.0m, 0.01m, 100m));
        /* 4 */
        inputs.AddNumber("Tip Chord Length", "Ct", "Corda all'estremita.", new UiNumber(3, 1.0m, 0.01m, 100m));
        /* 5 */
        inputs.AddAngle("Root Twist", "Tr", "Svergolamento alla radice.").Set(Angle.Zero);
        /* 6 */
        inputs.AddAngle("Tip Twist", "Tt", "Svergolamento all'estremita.").Set(Angle.Zero);
        /* 7 */
        inputs.AddInteger("Stations", "N", "Numero di stazioni lungo la semiapertura.", new UiInteger(11, 2, 200));
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddNumber("Eta", "eta", "Coordinata normalizzata lungo la semiapertura.", Access.Twig);
        /* 1 */ outputs.AddNumber("Spanwise Coordinate", "Y", "Coordinata lungo la semiapertura.", Access.Twig);
        /* 2 */ outputs.AddPoint("Quarter-Chord Points", "QC", "Punti al quarto di corda.", Access.Twig);
        /* 3 */ outputs.AddNumber("Chord Values", "C(y)", "Distribuzione di corda.", Access.Twig);
        /* 4 */ outputs.AddNumber("Twist Values", "Tw(y)", "Distribuzione di svergolamento, in radianti.", Access.Twig);
        /* 5 */ outputs.AddPlane("Section Planes", "Pln", "Piani delle sezioni.", Access.Twig);
        /* 6 */ outputs.AddCurve("Quarter-Chord Line", "QCLine", "Linea di riferimento al quarto di corda.");
        /* 7 */ outputs.AddPoint("Leading Edge Points", "LE", "Punti di riferimento del bordo d'entrata.", Access.Twig);
        /* 8 */ outputs.AddPoint("Trailing Edge Points", "TE", "Punti di riferimento del bordo d'uscita.", Access.Twig);
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out double aperturaAlare)) return;
        if (!accesso.GetItem(1, out Angle frecciaQuarti)) return;
        if (!accesso.GetItem(2, out Angle diedro)) return;
        if (!accesso.GetItem(3, out double cordaRadice)) return;
        if (!accesso.GetItem(4, out double cordaEstremita)) return;
        if (!accesso.GetItem(5, out Angle twistRadice)) return;
        if (!accesso.GetItem(6, out Angle twistEstremita)) return;
        if (!accesso.GetItem(7, out int numeroStazioni)) return;

        if (aperturaAlare <= RhinoMath.ZeroTolerance)
        {
            diagnostica.Errore("Apertura non valida", "L'apertura alare deve essere maggiore di zero.");
            return;
        }

        if (cordaRadice <= RhinoMath.ZeroTolerance || cordaEstremita <= RhinoMath.ZeroTolerance)
        {
            diagnostica.Errore("Corde non valide", "Le corde di radice ed estremita devono essere maggiori di zero.");
            return;
        }

        if (numeroStazioni < StazioniMinime)
        {
            diagnostica.Avviso(
                "Stazioni insufficienti",
                $"Il numero di stazioni era {numeroStazioni} ed e stato portato a {StazioniMinime}.");
            numeroStazioni = StazioniMinime;
        }

        LeggeAla leggeAla;

        try
        {
            leggeAla = new GeneratoreLeggeAla().Genera(
                aperturaAlare,
                frecciaQuarti.Radians,
                diedro.Radians,
                cordaRadice,
                cordaEstremita,
                twistRadice.Radians,
                twistEstremita.Radians,
                numeroStazioni);
        }
        catch (Exception eccezione) when (eccezione is ArgumentOutOfRangeException or InvalidOperationException)
        {
            diagnostica.Errore("Legge alare non generabile", eccezione.Message);
            return;
        }

        RappresentazioneLeggeAla rappresentazione = GeometriaLeggeAla.Costruisci(leggeAla);

        // Ogni stazione porta con se i propri dati: a valle si leggono dalla geometria
        // senza dover ricablare le tre liste in parallelo.
        MetaData[] perStazione = DatiPerStazione(rappresentazione);

        accesso.SetTwig(0, [.. rappresentazione.Eta], perStazione, null);
        accesso.SetTwig(1, [.. rappresentazione.CoordinateApertura], perStazione, null);
        accesso.SetTwig(2, [.. rappresentazione.PuntiQuartoCorda], perStazione, null);
        accesso.SetTwig(3, [.. rappresentazione.Corde], perStazione, null);
        accesso.SetTwig(4, [.. rappresentazione.TwistRadianti], perStazione, null);
        accesso.SetTwig(5, [.. rappresentazione.PianiSezione], perStazione, null);
        accesso.SetItem(6, rappresentazione.LineaQuartoCorda);
        accesso.SetTwig(7, [.. rappresentazione.PuntiBordoEntrata], perStazione, null);
        accesso.SetTwig(8, [.. rappresentazione.PuntiBordoUscita], perStazione, null);
    }

    /// <summary>
    /// Costruisce i metadati di ogni stazione della legge alare.
    /// </summary>
    /// <remarks>
    /// Input: la rappresentazione Rhino della legge alare.
    /// Output: un metadato per stazione, con indice, eta, corda e svergolamento in gradi.
    /// </remarks>
    private static MetaData[] DatiPerStazione(RappresentazioneLeggeAla rappresentazione)
    {
        MetaData[] dati = new MetaData[rappresentazione.Eta.Count];

        for (int indice = 0; indice < dati.Length; indice++)
        {
            dati[indice] = DatiAggiuntivi.Da(
                ("stazione", indice),
                ("eta", rappresentazione.Eta[indice]),
                ("corda", rappresentazione.Corde[indice]),
                ("twist", RhinoMath.ToDegrees(rappresentazione.TwistRadianti[indice])));
        }

        return dati;
    }
}
