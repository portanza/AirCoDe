using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Carichi aerodinamici calcolati da VSPAERO, striscia per striscia e superficie per superficie.
/// </summary>
/// <remarks>
/// Prodotto da VSPAERO Span Load. Polo: quello dei momenti delle strisce [m], terna OpenVSP. Strisce: nell'ordine di Superfici, come
/// le stampa VSPAERO. In virata mancano gli effetti di p, q, r, che VSPAERO da per tutto il velivolo e non per striscia.
/// </remarks>
public sealed record CarichiVelivolo(Punto3D Polo, double PressioneDinamica, IReadOnlyList<DefinizioneAla> Superfici, IReadOnlyList<RisultatoCaricoApertura> Strisce, double? Massa, bool InVirata)
{
    /// <summary>Risultante aerodinamica di tutte le superfici [N], terna OpenVSP; null se VSPAERO non ha stampato le forze.</summary>
    public Vettore3D? Risultante
    {
        get
        {
            Vettore3D?[] forze = [.. Strisce.Where(carico => carico.Stazioni.Count > 0).Select(carico => carico.Risultante(PressioneDinamica))];
            return forze.Length == 0 || forze.Any(forza => forza is null) ? null : forze.Aggregate(default(Vettore3D), (somma, forza) => somma + forza!.Value);
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"Strip Loads: {string.Join(", ", Superfici.Select((superficie, i) => $"{superficie.Nome} {Strisce[i].Stazioni.Count} strips"))}, q {PressioneDinamica:0.#} Pa";
}
