using AirCoDe.Aeronautica.Ali;
using AirCoDe.Geometria.Profili;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Un'ala con il profilo di ogni sezione: e il dato che esce da Wing Definition.
/// </summary>
/// <remarks>
/// Input: la definizione (dominio, solo numeri e nomi di file) e un profilo per sezione.
/// Output: valore immutabile. La definizione resta nel dominio, che non conosce Rhino;
/// le curve dei profili stanno qui, nel progetto della geometria.
/// Come in OpenVSP le sezioni sono i tratti piu uno (radice + un'estremita per tratto):
/// il loro numero non si imposta, lo danno i tratti e la catena Inboard Segment.
/// Un profilo puo mancare (null): Wing allora chiede le curve a parte, OpenVSP usa il suo
/// profilo predefinito.
/// </remarks>
public sealed record AlaConProfili(DefinizioneAla Definizione, IReadOnlyList<ProfiloAla?> Profili)
{
    /// <summary>
    /// Riconosce i dati d'ala che arrivano su un ingresso generico.
    /// </summary>
    /// <remarks>
    /// Input: oggetto letto da un ingresso (AlaConProfili da Wing Definition, oppure
    /// DefinizioneAla da OpenVSP Import). Output: l'ala con i profili (tutti null se non ce
    /// n'erano), false se l'oggetto non e un'ala.
    /// </remarks>
    public static bool Prova(object? dato, out AlaConProfili ala)
    {
        switch (dato)
        {
            case AlaConProfili conProfili:
                ala = conProfili;
                return true;
            case DefinizioneAla definizione:
                ala = new AlaConProfili(definizione, new ProfiloAla?[definizione.NumeroSezioni]);
                return true;
            default:
                ala = null!;
                return false;
        }
    }

    /// <inheritdoc />
    public override string ToString() => Definizione.ToString();
}
