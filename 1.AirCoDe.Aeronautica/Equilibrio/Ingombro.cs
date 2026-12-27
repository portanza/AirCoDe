using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equilibrio;

/// <summary>
/// Ingombro del velivolo visto di fianco: serve a mettere le quote fuori dalla sagoma.
/// </summary>
/// <remarks>Metri, terna OpenVSP: X verso coda, Z in alto.</remarks>
public readonly record struct Ingombro(double XMinimo, double XMassimo, double ZMinimo, double ZMassimo)
{
    /// <summary>
    /// Calcola l'ingombro di superfici portanti e fusoliera.
    /// </summary>
    /// <remarks>
    /// Input: almeno una superficie; la fusoliera puo mancare. Delle superfici si guardano i bordi delle sezioni, senza lo
    /// spessore del profilo ne la deflessione delle superfici mobili.
    /// </remarks>
    public static Ingombro Di(IEnumerable<DefinizioneAla> superfici, DefinizioneFusoliera? fusoliera)
    {
        List<Punto3D> punti = [.. superfici.SelectMany(CalcolatoreSezioniAla.Calcola).SelectMany(sezione => new[] { sezione.BordoEntrata, sezione.BordoUscita })];
        if (fusoliera is not null)
            punti.AddRange(fusoliera.Sezioni.SelectMany(sezione => sezione.Punti.Select(punto => new Punto3D(
                fusoliera.PosizioneNaso.X + sezione.Stazione, fusoliera.PosizioneNaso.Y + punto.X, fusoliera.PosizioneNaso.Z + punto.Y))));
        return new Ingombro(punti.Min(punto => punto.X), punti.Max(punto => punto.X), punti.Min(punto => punto.Z), punti.Max(punto => punto.Z));
    }
}
