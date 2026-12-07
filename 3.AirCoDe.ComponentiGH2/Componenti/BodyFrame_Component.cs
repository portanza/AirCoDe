using AirCoDe.Aeronautica.Riferimenti;
using Grasshopper2.Components;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna corpo: X avanti, Y a destra, Z in basso, origine nel baricentro.
/// </summary>
/// <remarks>
/// Nessun angolo: e la terna di riferimento del velivolo, fissa nel disegno. Le altre
/// terne si orientano rispetto a lei (terra con l'assetto, vento con incidenza e derapata).
/// Colore nero, lunghezza 0.8 x scala.
/// </remarks>
[IoId("78d50cb3-c3db-470e-af01-70af3c0dd2db")]
public sealed class BodyFrame_Component : ComponenteTerna
{
    public BodyFrame_Component()
        : base("Body Frame", "Body frame: X forward, Y right, Z down, origin at the CG.\n(Terna corpo: X avanti, Y destra, Z in basso, origine nel baricentro.)") { }

    public BodyFrame_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-corpo.png";

    /// <inheritdoc />
    protected override double FrazioneScala => 0.8;

    /// <inheritdoc />
    protected override Eto.Drawing.Color Colore => Eto.Drawing.Colors.Black;

    /// <inheritdoc />
    /// <remarks>La terna corpo non ha angoli propri: nessun ingresso.</remarks>
    protected override void AggiungiAngoli(InputAdder inputs) { }

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso) => TerneVelivolo.Corpo();
}
