using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Aeronautica.Strutture;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Masse;

/// <summary>
/// Massa e baricentro di un pezzo a partire dalla sua geometria Rhino in metri.
/// </summary>
/// <remarks>
/// Input: geometria in METRI nella terna Rhino, densita (solidi) o massa areale (gusci).
/// Output: <see cref="ElementoMassa"/> con il baricentro in terna OpenVSP.
/// Si lavora in metri perche la densita e in kg/m3: volume in m3 x kg/m3 = kg, senza
/// fattori di scala. Con la geometria nelle unita del documento (per esempio mm) servirebbe
/// una densita in kg/mm3, ed e facile sbagliare di un fattore 10^9.
/// Il volume e il baricentro li calcola RhinoCommon (VolumeMassProperties,
/// AreaMassProperties), integrando sulla geometria vera: nessuna formula approssimata.
/// </remarks>
public static class MassaPezzo
{
    #region Massa dei pezzi solidi

    /// <summary>
    /// Massa e baricentro di un pezzo fatto di uno o piu solidi dello stesso materiale.
    /// </summary>
    /// <remarks>
    /// Input: nome, tipo, materiale, solidi chiusi in metri, diagnostica.
    /// Output: l'elemento, o null se nessun solido permette il calcolo (con avviso).
    /// Piu solidi servono quando un pezzo e diviso in parti, per esempio una centina tagliata
    /// in due da un longherone alto quanto il profilo.
    /// </remarks>
    public static ElementoMassa? DaSolidi(string nome, string tipo, Materiale materiale, IEnumerable<Brep> solidiMetri, IDiagnostica diagnostica)
    {
        List<ElementoMassa> parti = [];

        foreach (Brep solido in solidiMetri)
        {
            VolumeMassProperties? proprieta = solido.IsSolid ? VolumeMassProperties.Compute(solido) : null;

            if (proprieta is null)
            {
                diagnostica.Avviso("Volume non calcolabile", $"{nome}: una parte non e un solido chiuso ed e stata esclusa dalla massa.");
                continue;
            }

            /* Un solido con le normali verso l'interno da volume negativo: conta il valore assoluto. */
            double massa = Math.Abs(proprieta.Volume) * materiale.Densita;
            parti.Add(new ElementoMassa(nome, tipo, materiale.Nome, massa, InTernaVsp(proprieta.Centroid)));
        }

        return Somma(nome, tipo, materiale.Nome, parti);
    }

    #endregion

    #region Massa dei gusci sottili

    /// <summary>
    /// Massa e baricentro di un guscio sottile (rivestimento) dalla sua superficie.
    /// </summary>
    /// <remarks>
    /// Input: nome, tipo, materiale, massa areale in kg/m2, superfici in metri, diagnostica.
    /// Output: l'elemento (massa = massa areale x area, baricentro dell'area), o null.
    /// </remarks>
    public static ElementoMassa? DaSuperfici(string nome, string tipo, string materiale, double massaAreale, IEnumerable<Brep> superficiMetri, IDiagnostica diagnostica)
    {
        List<ElementoMassa> parti = [];

        foreach (Brep superficie in superficiMetri)
        {
            AreaMassProperties? proprieta = AreaMassProperties.Compute(superficie);

            if (proprieta is null)
            {
                diagnostica.Avviso("Area non calcolabile", $"{nome}: una superficie non permette il calcolo dell'area ed e stata esclusa.");
                continue;
            }

            parti.Add(new ElementoMassa(nome, tipo, materiale, proprieta.Area * massaAreale, InTernaVsp(proprieta.Centroid)));
        }

        return Somma(nome, tipo, materiale, parti);
    }

    #endregion

    #region Terna OpenVSP e somma delle parti

    /// <summary>Un punto Rhino (metri) nella terna OpenVSP, quella dei dati di massa.</summary>
    public static Punto3D InTernaVsp(Point3d puntoRhino)
        => TerneVelivolo.DaRhinoAVsp(puntoRhino.AlDominio());

    /// <summary>
    /// Massa e baricentro di una geometria qualsiasi, con la massa data o con la densita.
    /// </summary>
    /// <remarks>
    /// Input: Brep e mesh in metri; massa totale in kg, oppure densita in kg/m3; spessore in metri (0 = la geometria e piena).
    /// I pezzi chiusi, senza spessore, contano per il volume; quelli aperti, o con uno spessore, per l'area.
    /// Output: l'elemento, o null se manca un dato (con errore): superfici aperte senza spessore, geometria senza volume o area.
    /// </remarks>
    public static ElementoMassa? DaGeometria(string nome, string materiale, IReadOnlyList<GeometryBase> geometrie, double? massa, double densita, double spessore, IDiagnostica diagnostica)
    {
        bool pieni = !(spessore > 0.0) && geometrie.All(geometria => geometria is Brep { IsSolid: true } or Mesh { IsClosed: true });
        if (!pieni && !(spessore > 0.0) && massa is null)
        {
            diagnostica.Errore("Thickness", "La geometria e aperta: scrivi lo spessore in metri, oppure la massa in Mass.");
            return null;
        }
        double somma = 0.0;
        Vector3d momento = Vector3d.Zero;
        foreach (GeometryBase geometria in geometrie)
        {
            (double Quanto, Point3d Dove)? misura = (pieni, geometria) switch
            {
                (true, Brep solido) => VolumeMassProperties.Compute(solido) is { } volume ? (Math.Abs(volume.Volume), volume.Centroid) : null,
                (true, Mesh mesh) => VolumeMassProperties.Compute(mesh) is { } volume ? (Math.Abs(volume.Volume), volume.Centroid) : null,
                (false, Brep guscio) => AreaMassProperties.Compute(guscio) is { } area ? (area.Area, area.Centroid) : null,
                (false, Mesh mesh) => AreaMassProperties.Compute(mesh) is { } area ? (area.Area, area.Centroid) : null,
                _ => null,
            };
            if (misura is not { } vera)
            {
                diagnostica.Avviso("Geometry", $"{nome}: di un elemento non si calcola il volume o l'area, non entra nella massa.");
                continue;
            }
            somma += vera.Quanto;
            momento += vera.Quanto * (Vector3d)vera.Dove;
        }
        if (!(somma > 0.0))
        {
            diagnostica.Errore("Geometry", $"{nome}: la geometria non ha ne volume ne area.");
            return null;
        }
        return new ElementoMassa(nome, "Part", materiale, massa ?? somma * densita * (pieni ? 1.0 : spessore), InTernaVsp(Point3d.Origin + momento / somma)) { Gruppo = nome };
    }

    /// <summary>Riunisce le parti di un pezzo in un solo elemento (null se la massa e nulla).</summary>
    private static ElementoMassa? Somma(string nome, string tipo, string materiale, List<ElementoMassa> parti)
        => ElementoMassa.ProvaSomma(parti, out double massa, out Punto3D baricentro)
            ? new ElementoMassa(nome, tipo, materiale, massa, baricentro)
            : null;

    #endregion
}
