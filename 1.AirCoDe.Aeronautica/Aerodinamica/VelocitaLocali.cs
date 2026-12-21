using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Velocita dei punti del velivolo (corpo rigido): uguale ovunque in volo rettilineo, diversa in virata.
/// </summary>
/// <remarks>
/// Input: condizione di volo (velocita del baricentro da Vinf, alfa, beta; polo = baricentro; virata
/// facoltativa) e un punto in assi OpenVSP, metri. Output: velocita del punto in assi corpo [m/s] e
/// angolo d'attacco cinematico locale.
/// E la stessa velocita che VSPAERO aggiunge alla corrente quando ruota il modello attorno a
/// Xcg, Ycg, Zcg (VSP_Solver.C, Calculate_FreeStream_Velocity_From_RotationRates), col segno opposto:
/// la corrente vista dal punto e -V_P.
/// </remarks>
public static class VelocitaLocali
{
    /// <summary>
    /// Velocita del punto in assi corpo: V_P = V_CG + omega x (P - CG).
    /// </summary>
    public static Vettore3D VelocitaPuntoCorpo(CondizioneVolo condizione, Punto3D puntoVsp)
    {
        Punto3D polo = condizione.PoloMomenti;
        Vettore3D distanzaVsp = new(puntoVsp.X - polo.X, puntoVsp.Y - polo.Y, puntoVsp.Z - polo.Z);
        Vettore3D distanzaCorpo = TerneVelivolo.DaRhinoACorpo(TerneVelivolo.DaVspARhino(distanzaVsp));

        Vettore3D velocitaBaricentro = condizione.VelocitaCorpo;
        return condizione.Virata is VirataStazionaria virata
            ? virata.VelocitaPunto(velocitaBaricentro, distanzaCorpo)
            : velocitaBaricentro;
    }

    /// <summary>
    /// Angolo d'attacco cinematico locale [rad]: atan(w / u) della velocita del punto.
    /// </summary>
    /// <remarks>
    /// Solo cinematica: non contiene lo svergolamento ne l'incidenza indotta dalla scia (che calcola VSPAERO).
    /// In rollata (p > 0) la semiala destra scende: w cresce e l'incidenza locale aumenta.
    /// </remarks>
    public static double IncidenzaCinematica(Vettore3D velocitaCorpo) => Math.Atan2(velocitaCorpo.Z, velocitaCorpo.X);
}
