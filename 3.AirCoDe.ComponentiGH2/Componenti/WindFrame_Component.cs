using AirCoDe.Aeronautica.Riferimenti;
using Grasshopper2.Components;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna vento: X lungo la velocita rispetto all'aria.
/// </summary>
/// <remarks>
/// Angoli canonici: incidenza alfa e derapata beta, che portano la terna corpo nella terna
/// vento. Con angoli nulli coincide con la terna corpo. Colore blu, lunghezza 0.65 x scala.
/// </remarks>
[IoId("80b0e3d4-6d2b-499f-9d75-9b32e35c1cee")]
public sealed class WindFrame_Component : ComponenteTerna
{
    public WindFrame_Component()
        : base("Wind Frame", "Wind frame: X along the airspeed, from angle of attack and sideslip.\n(Terna vento: X lungo la velocita, da incidenza e derapata.)") { }

    public WindFrame_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-vento.png";

    /// <inheritdoc />
    protected override double FrazioneScala => 0.65;

    /// <inheritdoc />
    /// <remarks>Blu, come l'aria.</remarks>
    protected override Eto.Drawing.Color Colore => Eto.Drawing.Colors.Blue;

    /// <inheritdoc />
    protected override void AggiungiAngoli(InputAdder inputs)
    {
        /* 2 */ inputs.AddAngle("Angle of Attack", "Alpha",
            "Angle of attack alpha, positive with wind from below the nose.\n(Incidenza, positiva con vento da sotto il muso.)").Set(Angle.Zero);
        /* 3 */ inputs.AddAngle("Sideslip", "Beta",
            "Sideslip angle beta, positive with wind from the right.\n(Derapata, positiva con vento da destra.)").Set(Angle.Zero);
    }

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso)
    {
        accesso.GetItem(PrimoIngressoAngoli, out Angle incidenza);
        accesso.GetItem(PrimoIngressoAngoli + 1, out Angle derapata);
        return TerneVelivolo.Vento(incidenza.Radians, derapata.Radians);
    }
}
