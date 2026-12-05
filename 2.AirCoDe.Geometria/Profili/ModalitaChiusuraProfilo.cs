namespace AirCoDe2.Geometria.Profili;

/// <summary>
/// Modo in cui il profilo viene chiuso al bordo d'uscita.
/// </summary>
/// <remarks>
/// Input: scelta dell'utente sul componente.
/// Output: guida <see cref="RicostruttoreProfilo"/> nella costruzione del tratto di chiusura.
/// I valori numerici corrispondono a quelli accettati dal componente Grasshopper 1, cosi le
/// definizioni gia salvate continuano a significare la stessa cosa.
/// </remarks>
public enum ModalitaChiusuraProfilo
{
    /// <summary>Il profilo resta aperto al bordo d'uscita.</summary>
    Aperta = 0,

    /// <summary>I due lembi vengono uniti da un segmento.</summary>
    Lineare = 1,

    /// <summary>La chiusura rispetta la tangenza dei due lembi.</summary>
    Tangenza = 2,

    /// <summary>La chiusura rispetta anche la curvatura dei due lembi.</summary>
    Curvatura = 3,
}
