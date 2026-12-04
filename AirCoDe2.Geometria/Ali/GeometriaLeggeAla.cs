using System.Collections.Generic;
using System.Linq;
using AirCoDe2.Aeronautica.Ali;
using Rhino.Geometry;

namespace AirCoDe2.Geometria.Ali;

/// <summary>
/// Rappresentazione in geometria Rhino di una legge alare calcolata dal dominio.
/// </summary>
/// <remarks>
/// Input: prodotta da <see cref="GeometriaLeggeAla.Costruisci"/> a partire da una
/// <see cref="LeggeAla"/>. Output: le serie per stazione gia pronte per i parametri di
/// uscita di un componente, piu la linea del quarto di corda.
/// </remarks>
public sealed record RappresentazioneLeggeAla(
    IReadOnlyList<double> Eta,
    IReadOnlyList<double> CoordinateApertura,
    IReadOnlyList<Point3d> PuntiQuartoCorda,
    IReadOnlyList<double> Corde,
    IReadOnlyList<double> TwistRadianti,
    IReadOnlyList<Plane> PianiSezione,
    IReadOnlyList<Point3d> PuntiBordoEntrata,
    IReadOnlyList<Point3d> PuntiBordoUscita,
    Curve LineaQuartoCorda);

/// <summary>
/// Traduce una legge alare del dominio nella geometria Rhino corrispondente.
/// </summary>
/// <remarks>
/// Input: la legge alare prodotta da <see cref="GeneratoreLeggeAla"/>.
/// Output: punti, piani sezione e linea del quarto di corda. La classe non dipende da
/// Grasshopper, quindi la traduzione resta verificabile fuori dal canvas e riutilizzabile
/// dai componenti che costruiscono la superficie alare.
/// </remarks>
public static class GeometriaLeggeAla
{
    /// <summary>
    /// Costruisce la rappresentazione Rhino di una legge alare.
    /// </summary>
    /// <remarks>
    /// Input: legge alare con almeno due stazioni.
    /// Output: tutte le serie per stazione e la linea del quarto di corda che unisce la
    /// prima all'ultima stazione.
    /// </remarks>
    public static RappresentazioneLeggeAla Costruisci(LeggeAla leggeAla)
    {
        StazioneAla[] stazioni = [.. leggeAla.Stazioni];

        Point3d[] puntiQuartoCorda = [.. stazioni.Select(stazione => stazione.PuntoQuartoCorda.AlPunto3d())];

        Plane[] pianiSezione =
        [
            .. stazioni.Select(stazione => new Plane(
                stazione.PuntoQuartoCorda.AlPunto3d(),
                stazione.DirezioneCorda.AlVettore3d(),
                stazione.DirezioneApertura.AlVettore3d()))
        ];

        Curve lineaQuartoCorda = new LineCurve(new Line(puntiQuartoCorda[0], puntiQuartoCorda[^1]));

        return new RappresentazioneLeggeAla(
            [.. stazioni.Select(stazione => stazione.Eta)],
            [.. stazioni.Select(stazione => stazione.CoordinataApertura)],
            puntiQuartoCorda,
            [.. stazioni.Select(stazione => stazione.Corda)],
            [.. stazioni.Select(stazione => stazione.TwistRadianti)],
            pianiSezione,
            [.. stazioni.Select(stazione => stazione.BordoEntrata.AlPunto3d())],
            [.. stazioni.Select(stazione => stazione.BordoUscita.AlPunto3d())],
            lineaQuartoCorda);
    }
}
