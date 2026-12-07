namespace AirCoDe.Geometria.Profili;

/// <summary>
/// Modo in cui il profilo viene chiuso al bordo d'uscita.
/// </summary>
/// <remarks>
/// Input: scelta dell'utente sul componente.
/// Output: guida <see cref="RicostruttoreProfilo"/> nella costruzione del tratto di chiusura.
/// I nomi dei valori sono in inglese perche compaiono nel menu a tendina del componente,
/// cioe li legge l'utente. I valori numerici sono quelli di sempre (0..3): le definizioni
/// gia salvate continuano a significare la stessa cosa.
/// </remarks>
public enum ModalitaChiusuraProfilo
{
    /// <summary>Il profilo resta aperto al bordo d'uscita.</summary>
    None = 0,

    /// <summary>I due lembi vengono uniti da un segmento.</summary>
    Line = 1,

    /// <summary>La chiusura rispetta la tangenza dei due lembi (G1).</summary>
    Tangency = 2,

    /// <summary>La chiusura rispetta anche la curvatura dei due lembi (G2).</summary>
    Curvature = 3,
}
