using Rhino.Geometry;

namespace AirCoDe.Geometria;

/// <summary>
/// Verso delle normali di un solido.
/// </summary>
internal static class OrientamentoSolidi
{
    /// <summary>
    /// Il solido con le normali verso l'esterno, come serve alle booleane e al volume.
    /// </summary>
    /// <remarks>
    /// Input: un Brep. Output: lo stesso oggetto, girato se le normali erano verso l'interno: chi deve lasciare intatto il suo passa una copia.
    /// Una superficie aperta non ha un dentro e resta com'e.
    /// </remarks>
    internal static Brep InFuori(this Brep solido)
    {
        if (solido.SolidOrientation == BrepSolidOrientation.Inward)
            solido.Flip();
        return solido;
    }

    /// <summary>
    /// La superficie chiusa in un solido alle sue estremita piane, con le normali verso l'esterno; null se non si chiude.
    /// </summary>
    /// <remarks>
    /// Input: una superficie aperta (o gia un solido) e la tolleranza nelle sue unita. Si prova prima molto piu fine: un'estremita sottile quanto
    /// la tolleranza, come la punta di una coda in un documento in metri con 0.01, altrimenti non si chiude.
    /// </remarks>
    internal static Brep? Chiuso(this Brep forma, double tolleranza)
    {
        if (forma.IsSolid)
            return forma.InFuori();
        foreach (double prova in new[] { 0.01 * tolleranza, 0.1 * tolleranza, tolleranza })
            if (forma.CapPlanarHoles(prova) is { IsSolid: true } solido)
                return solido.InFuori();
        return null;
    }
}
