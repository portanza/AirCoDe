using AirCoDe.Aeronautica.Ali;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Le semiali come sono nel velivolo: dalla stazione di radice in fuori.
/// </summary>
/// <remarks>
/// Input: definizione con <see cref="DefinizioneAla.StazioneRadice"/>, ala in metri e superfici fisse in metri, terna Rhino, estese fino alla
/// sezione di radice. Output: le stesse superfici tagliate dal piano della prima centina e richiuse con la faccia di radice.
/// Su quel piano, inclinato come tutte le centine (<see cref="PianiCentine"/>), cominciano la struttura e il rivestimento e finisce il
/// raccordo di Karman.
/// </remarks>
public static class SemialaVera
{
    /// <summary>Piano di radice della semiala a cui appartiene una superficie, in metri: Z e il verso dell'apertura, dalla radice in fuori.</summary>
    public static Plane PianoRadice(DefinizioneAla definizione, RisultatoAla ala, Brep superficieMetri)
    {
        Plane piano = ala.Centine.A(definizione.StazioneRadice), specchiato = GiacituraCentine.Specchiato(piano);
        /* Da che lato sta la semiala: dove cade il centro del suo ingombro. */
        Point3d centro = superficieMetri.GetBoundingBox(true).Center;
        return definizione.Simmetrica && specchiato.DistanceTo(centro) > piano.DistanceTo(centro) ? specchiato : piano;
    }

    /// <summary>Taglia le semiali; null se il taglio di una non riesce.</summary>
    public static IReadOnlyList<Brep>? Taglia(DefinizioneAla definizione, RisultatoAla ala, IReadOnlyList<Brep> superficiMetri, double tolleranza)
    {
        if (!(definizione.StazioneRadice > 0.0)) return superficiMetri;
        List<Brep> tagliate = [];
        foreach (Brep superficie in superficiMetri)
        {
            Plane radice = PianoRadice(definizione, ala, superficie);
            /* Trim tiene la parte opposta alla normale: la normale guarda la radice. */
            if (superficie.Trim(new Plane(radice.Origin, -radice.ZAxis), tolleranza) is not { Length: > 0 } pezzi) return null;
            foreach (Brep pezzo in pezzi)
            {
                if (pezzo.Chiuso(tolleranza) is not { } solido) return null;
                tagliate.Add(solido);
            }
        }
        return tagliate;
    }
}
