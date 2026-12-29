using AirCoDe.Aeronautica.Strutture;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Strutture;

/// <summary>
/// Un pezzo della struttura: i suoi dati di massa, la sua geometria (metri, terna Rhino), il materiale (se noto) e il nome
/// della superficie mobile che lo porta con se (null se e fisso).
/// </summary>
public sealed record PezzoStrutturale(ElementoMassa Dati, IReadOnlyList<Brep> Geometria, Materiale? Materiale = null, string? SuperficieMobile = null)
{
    /// <summary>Parola aggiunta al nome della centina a traliccio per la parte che si taglia da un foglio, distinta dai listelli.</summary>
    public const string Compensato = "sheet";

    /// <summary>Vero per listelli d'angolo e fazzoletti, che tengono le centine ai longheroni.</summary>
    public bool Giunto { get; init; }

    /// <summary>Nella struttura intera, vero per una centina in comune fra la parte fissa e una superficie mobile.</summary>
    public bool InComune { get; init; }

    /// <summary>Spessore da dare ai rivestimenti rigidi [m]; 0 = resta la superficie (tela, film).</summary>
    internal double Spessore { get; init; }

    /// <summary>Il rivestimento gia con il suo spessore, un solido chiuso; null se si ricava dalla superficie.</summary>
    internal Brep? Guscio { get; init; }
}
