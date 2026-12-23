using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using Grasshopper2.Components;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna corpo: X avanti, Y a destra, Z in basso, origine nel baricentro.
/// </summary>
/// <remarks>
/// Un solo angolo: l'inclinazione del datum della fusoliera rispetto all'asse Y di Rhino
/// (vuoto = 0, datum parallelo a Y). Le altre terne si orientano rispetto alla terna corpo
/// orizzontale (terra con l'assetto, vento con incidenza e derapata).
/// Colore nero, lunghezza 0.8 x scala.
/// </remarks>
[IoId("78d50cb3-c3db-470e-af01-70af3c0dd2db")]
public sealed class BodyFrame_Component : ComponenteTerna
{
    #region Nome, icona e aspetto della terna

    public BodyFrame_Component()
        : base("Body Frame", "Body frame: X forward, Y right, Z down, origin at the CG.\n(Terna corpo: X avanti, Y destra, Z in basso, origine nel baricentro.)") { }

    public BodyFrame_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-corpo.png";

    /// <inheritdoc />
    protected override int? IngressoCondizione => PrimoIngressoAngoli + 1;

    /// <inheritdoc />
    protected override double FrazioneScala => 0.8;

    /// <inheritdoc />
    protected override Eto.Drawing.Color Colore => ColoreCorpo;

    /// <summary>Colore della terna corpo; anche la traiettoria del velivolo si disegna cosi.</summary>
    internal static Eto.Drawing.Color ColoreCorpo => Eto.Drawing.Colors.Black;

    #endregion

    #region Angolo del datum e terna corpo

    /// <inheritdoc />
    /// <remarks>L'unico angolo e quello del datum della fusoliera.</remarks>
    protected override void AggiungiAngoli(InputAdder inputs)
    {
        /* 3 */ inputs.AddAngle("Datum Angle", "Dtm",
            "Inclination of the fuselage datum (X Body) from the Rhino Y axis in the symmetry plane, positive nose up; 0 = datum parallel to Rhino Y.\n(Inclinazione del datum della fusoliera, X corpo, rispetto all'asse Y di Rhino nel piano di simmetria, positiva a muso in su; 0 = datum parallelo a Y di Rhino.)").Set(Angle.Zero);
    }

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso)
    {
        accesso.GetItem(PrimoIngressoAngoli, out Angle angoloDatum);
        return TerneVelivolo.Corpo(angoloDatum.Radians);
    }

    #endregion

    #region Simbolo del baricentro

    /// <inheritdoc />
    protected override void AggiungiUscite(OutputAdder outputs)
    {
        /* 4 */ outputs.AddMesh("CG Symbol", "CG",
            "Centre of gravity symbol, the circle in four black and white quarters, at the origin of the frame; seen from the side, the front or above it is always the same. Its diameter is Arrow Size.\n(Simbolo del baricentro, il cerchio in quattro quarti bianchi e neri, nell'origine della terna; di lato, di fronte o dall'alto e sempre lo stesso. Il diametro e Arrow Size.)");
    }

    /// <inheritdoc />
    protected override void CompletaUscite(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna,
        Point3d origine, double lunghezza, double lunghezzaPunta, int altezzaEtichette)
        => accesso.SetItem(4, GeometriaTerne.SimboloBaricentro(terna, origine, 0.5 * lunghezzaPunta));

    #endregion
}
