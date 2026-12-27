using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Legge le superfici che arrivano da un parametro Surface di Grasshopper 2.
/// </summary>
/// <remarks>
/// Input: dato del parametro. Output: una copia come Brep (la si porta in metri senza toccare
/// l'originale), anche da una Surface o da una Extrusion, che sono gia superfici; null per tutto il
/// resto (SubD e mesh si convertono con i componenti di GH2, per scelta dell'utente).
/// </remarks>
internal static class SuperficiInIngresso
{
    /// <summary>Copia del dato come Brep; null se non e una superficie.</summary>
    internal static Brep? ComeBrep(object? dato) => dato switch
    {
        Brep polisuperficie => polisuperficie.DuplicateBrep(),
        Surface superficie => superficie.ToBrep(),
        _ => null,
    };
}
