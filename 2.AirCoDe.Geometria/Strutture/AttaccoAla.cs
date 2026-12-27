using Rhino.Geometry;

namespace AirCoDe.Geometria.Strutture;

/// <summary>Una faccia su cui appoggia un'ordinata rinforzata: Y della faccia [m, terna Rhino] e verso in cui si trova l'ordinata.</summary>
public readonly record struct AppoggioAttacco(string Nome, double Y, int Verso);

/// <summary>
/// L'attacco dell'ala visto dalla fusoliera. Metri, terna di Rhino.
/// </summary>
/// <remarks>
/// Spinotti: i loro assi. Appoggi: dove vanno le ordinate rinforzate che li reggono. Passaggi: i volumi occupati dai monconi, da lasciare
/// liberi da correnti e ordinate. Lo costruisce Wing Joint, che sta in AirCoDe Pro: qui c'e solo cio che serve all'abitacolo.
/// </remarks>
public sealed partial record AttaccoAla(IReadOnlyList<Line> Spinotti, double Diametro, IReadOnlyList<AppoggioAttacco> Appoggi, IReadOnlyList<BoundingBox> Passaggi)
{
    /// <summary>Quanto l'ordinata rinforzata va oltre l'asse dello spinotto, in diametri: lo circonda con un diametro di materiale.</summary>
    internal const double OltreSpinotto = 1.5;
}
