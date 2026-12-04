using System.Threading.Tasks;
using AirCoDe2.Aeronautica.Diagnostica;
using Rhino.Geometry;

namespace AirCoDe2.Geometria.Masse;

/// <summary>
/// Calcola baricentri e masse di insiemi di corpi, per media pesata o dalle densita dei solidi.
/// </summary>
/// <remarks>
/// Input: baricentri e masse parziali, oppure solidi chiusi e densita associate.
/// Output: baricentro complessivo con massa totale, e per i solidi anche il volume totale.
/// La classe non dipende da Grasshopper: le segnalazioni passano da <see cref="IDiagnostica"/>,
/// cosi gli algoritmi restano collaudabili senza avviare Rhino.
/// </remarks>
public static class CalcolatoreBaricentro
{
    /// <summary>
    /// Calcola il baricentro di masse concentrate come media pesata dei loro centri.
    /// </summary>
    /// <remarks>
    /// Input: baricentri parziali, masse corrispondenti nello stesso ordine e canale di
    /// diagnostica. Output: true con baricentro e massa totale valorizzati; false con un
    /// errore segnalato se le liste hanno lunghezza diversa o se la massa totale e nulla.
    /// </remarks>
    public static bool ProvaMediaPesata(
        Point3d[] baricentri,
        double[] masse,
        IDiagnostica diagnostica,
        out Point3d baricentro,
        out double massaTotale)
    {
        baricentro = Point3d.Origin;
        massaTotale = 0.0;

        if (baricentri.Length != masse.Length)
        {
            diagnostica.Errore(
                "Liste di lunghezza diversa",
                $"I baricentri sono {baricentri.Length} e le masse {masse.Length}. Le due liste devono avere la stessa lunghezza.");
            return false;
        }

        double momentoX = 0.0;
        double momentoY = 0.0;
        double momentoZ = 0.0;

        for (int indice = 0; indice < baricentri.Length; indice++)
        {
            double massa = masse[indice];
            massaTotale += massa;
            momentoX += baricentri[indice].X * massa;
            momentoY += baricentri[indice].Y * massa;
            momentoZ += baricentri[indice].Z * massa;
        }

        if (massaTotale == 0.0)
        {
            diagnostica.Errore(
                "Massa totale nulla",
                "La somma delle masse e zero, il baricentro non e definito.");
            massaTotale = 0.0;
            return false;
        }

        baricentro = new Point3d(
            momentoX / massaTotale,
            momentoY / massaTotale,
            momentoZ / massaTotale);

        return true;
    }

    /// <summary>
    /// Calcola centroide, massa e volume di un insieme di solidi dalle rispettive densita.
    /// </summary>
    /// <remarks>
    /// Input: solidi chiusi, densita corrispondenti nello stesso ordine e canale di
    /// diagnostica. Output: true con centroide, massa e volume valorizzati; false con un
    /// errore segnalato se le liste hanno lunghezza diversa o se nessun solido contribuisce.
    /// I solidi non validi vengono esclusi con un avviso. Le proprieta di volume dei singoli
    /// solidi sono calcolate in parallelo, perche indipendenti fra loro.
    /// </remarks>
    public static bool ProvaDaDensita(
        Brep?[] solidi,
        double[] densita,
        IDiagnostica diagnostica,
        out Point3d centroide,
        out double massaTotale,
        out double volumeTotale)
    {
        centroide = Point3d.Origin;
        massaTotale = 0.0;
        volumeTotale = 0.0;

        if (solidi.Length != densita.Length)
        {
            diagnostica.Errore(
                "Liste di lunghezza diversa",
                $"I solidi sono {solidi.Length} e le densita {densita.Length}. Le due liste devono avere la stessa lunghezza.");
            return false;
        }

        int numeroSolidi = solidi.Length;

        double[] volumi = new double[numeroSolidi];
        double[] masse = new double[numeroSolidi];
        double[] momentiX = new double[numeroSolidi];
        double[] momentiY = new double[numeroSolidi];
        double[] momentiZ = new double[numeroSolidi];
        bool[] scartati = new bool[numeroSolidi];

        Parallel.For(0, numeroSolidi, indice =>
        {
            Brep? solido = solidi[indice];

            if (solido is null || !solido.IsValid)
            {
                scartati[indice] = true;
                return;
            }

            VolumeMassProperties? proprieta = VolumeMassProperties.Compute(solido);

            if (proprieta is null)
            {
                scartati[indice] = true;
                return;
            }

            double massa = proprieta.Volume * densita[indice];

            volumi[indice] = proprieta.Volume;
            masse[indice] = massa;
            momentiX[indice] = proprieta.Centroid.X * massa;
            momentiY[indice] = proprieta.Centroid.Y * massa;
            momentiZ[indice] = proprieta.Centroid.Z * massa;
        });

        int numeroScartati = 0;
        double momentoX = 0.0;
        double momentoY = 0.0;
        double momentoZ = 0.0;

        for (int indice = 0; indice < numeroSolidi; indice++)
        {
            if (scartati[indice])
            {
                numeroScartati++;
                continue;
            }

            volumeTotale += volumi[indice];
            massaTotale += masse[indice];
            momentoX += momentiX[indice];
            momentoY += momentiY[indice];
            momentoZ += momentiZ[indice];
        }

        if (numeroScartati > 0)
        {
            diagnostica.Avviso(
                "Solidi scartati",
                $"{numeroScartati} solidi su {numeroSolidi} non sono validi o non permettono il calcolo delle proprieta di volume, e sono stati esclusi.");
        }

        if (massaTotale == 0.0)
        {
            diagnostica.Errore(
                "Massa totale nulla",
                "La somma delle masse e zero, il centroide non e definito.");
            massaTotale = 0.0;
            volumeTotale = 0.0;
            return false;
        }

        centroide = new Point3d(
            momentoX / massaTotale,
            momentoY / massaTotale,
            momentoZ / massaTotale);

        return true;
    }
}
