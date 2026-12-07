using AirCoDe.Aeronautica.Riferimenti;
using Grasshopper2.Components;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna terra (NED: nord, est, basso) vista dal velivolo.
/// </summary>
/// <remarks>
/// Angoli canonici: gli angoli di Eulero dell'assetto, sequenza 3-2-1 (imbardata psi,
/// beccheggio theta, rollio phi), che portano la terra nella terna corpo. Con angoli nulli
/// la terra coincide con la terna corpo. Colore marrone, lunghezza 1 x scala.
/// </remarks>
[IoId("967d90a7-aaac-48b7-b209-44471721abfa")]
public sealed class EarthFrame_Component : ComponenteTerna
{
    public EarthFrame_Component()
        : base("Earth Frame", "Earth frame, North-East-Down, from the attitude Euler angles (3-2-1).\n(Terna terra NED, dagli angoli di Eulero dell'assetto.)") { }

    public EarthFrame_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-terra.png";

    /// <inheritdoc />
    protected override double FrazioneScala => 1.0;

    /// <inheritdoc />
    /// <remarks>Marrone, come il suolo.</remarks>
    protected override Eto.Drawing.Color Colore => Eto.Drawing.Color.FromArgb(139, 69, 19);

    /// <inheritdoc />
    protected override void AggiungiAngoli(InputAdder inputs)
    {
        /* 2 */ inputs.AddAngle("Roll", "Phi",
            "Bank angle phi, positive right wing down.\n(Rollio, positivo ala destra in basso.)").Set(Angle.Zero);
        /* 3 */ inputs.AddAngle("Pitch", "Theta",
            "Pitch angle theta, positive nose up.\n(Beccheggio, positivo muso in alto.)").Set(Angle.Zero);
        /* 4 */ inputs.AddAngle("Yaw", "Psi",
            "Heading angle psi, positive nose right.\n(Imbardata, positiva muso a destra.)").Set(Angle.Zero);
    }

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso)
    {
        accesso.GetItem(PrimoIngressoAngoli, out Angle rollio);
        accesso.GetItem(PrimoIngressoAngoli + 1, out Angle beccheggio);
        accesso.GetItem(PrimoIngressoAngoli + 2, out Angle imbardata);
        return TerneVelivolo.Terra(rollio.Radians, beccheggio.Radians, imbardata.Radians);
    }
}
