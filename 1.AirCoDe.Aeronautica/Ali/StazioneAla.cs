using AirCoDe2.Aeronautica.Geometria;

namespace AirCoDe2.Aeronautica.Ali;

/// <summary>
/// Descrive una stazione di semiala generata lungo la linea di riferimento scelta.
/// </summary>
/// <remarks>
/// Input: parametri locali della stazione, punto di riferimento, direzioni e punti bordo d'entrata/uscita.
/// Output: record immutabile usato da componenti Grasshopper, loft e analisi successive per ricostruire la geometria alare.
/// </remarks>
public sealed record StazioneAla(
    double Eta,
    double CoordinataApertura,
    Punto3D PuntoQuartoCorda,
    double Corda,
    double TwistRadianti,
    Vettore3D DirezioneCorda,
    Vettore3D DirezioneApertura,
    Punto3D BordoEntrata,
    Punto3D BordoUscita);
