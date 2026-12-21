using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Una superficie mobile di bordo d'uscita: alettone, flap, equilibratore o timone.
/// </summary>
/// <remarks>
/// Input: tipo, posizione e larghezza in percento della semiapertura (dal piano di simmetria),
/// profondita in percento della corda locale, deflessione.
/// Output: <see cref="SuperficieMobile"/>, da collegare all'ingresso Control Surfaces di Wing
/// Definition, Horizontal Tail o Vertical Tail. Da li va a OpenVSP come sub-surface SS_CONTROL
/// e a VSPAERO come gruppo di comando con la sua deflessione.
/// </remarks>
[IoId("a5d23301-1a3b-4976-a213-ef4c38639861")]
public sealed class ControlSurface_Component : ComponenteAirCoDe
{
    public ControlSurface_Component()
        : base(
            "Control Surface",
            "A trailing-edge control surface (aileron, flap, elevator, rudder): spanwise position and width in % of the half span from the plane of symmetry, depth in % of the local chord, deflection. Connect it to Control Surfaces of Wing Definition.\n(Superficie mobile di bordo d'uscita: posizione e larghezza in % della semiapertura dal piano di simmetria, profondita in % della corda locale, deflessione. Collegala a Control Surfaces di Wing Definition.)",
            "Draw")
    {
    }

    public ControlSurface_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "superficie-mobile.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddText("Name", "Name",
            "Unique name on the wing, e.g. Aileron, Flap_In. It becomes the OpenVSP sub-surface and the VSPAERO control group.\n(Nome unico sull'ala: diventa il sub-surface di OpenVSP e il gruppo di comando di VSPAERO.)").Set("Aileron");
        /* 1 */ inputs.AddEnum("Type", "Type",
            "Aileron: the two sides move opposite. Flap and Elevator: both sides together. Rudder: single surface on the fin.\n(Aileron: le due semiali in opposizione. Flap ed Elevator: insieme. Rudder: superficie singola sulla deriva.)",
            TipoSuperficieMobile.Aileron);
        /* 2 */ inputs.AddNumber("Start", "Start%",
            "Inboard edge in % of the half span, measured along the surface from the plane of symmetry (0) to the tip (100). OpenVSP EtaStart.\n(Bordo interno in % della semiapertura, misurato lungo la superficie dal piano di simmetria (0) all'estremita (100).)").Set(60.0);
        /* 3 */ inputs.AddNumber("Width", "Width%",
            "Spanwise width in % of the half span. Start + Width must not exceed 100.\n(Larghezza in apertura in % della semiapertura. Start + Width non oltre 100.)").Set(35.0);
        /* 4 */ inputs.AddNumber("Chord Depth", "Depth%",
            "Depth in % of the local chord, from the trailing edge to the hinge line. OpenVSP Length_C.\n(Profondita in % della corda locale, dal bordo d'uscita alla cerniera.)").Set(25.0);
        /* 5 */ inputs.AddAngle("Deflection", "Defl",
            "Deflection, positive trailing edge down. For an aileron it is the right one; the left moves opposite.\n(Deflessione, positiva con il bordo d'uscita in basso. Per l'alettone vale il destro; il sinistro si muove al contrario.)").Set(Angle.Zero);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Control Surface", "CS",
            "The control surface, for Control Surfaces of Wing Definition, Horizontal Tail or Vertical Tail.\n(La superficie mobile, per l'ingresso Control Surfaces della definizione.)");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string nome)) return;
        accesso.GetItem(1, out TipoSuperficieMobile tipo);
        if (!accesso.GetItem(2, out double inizio)) return;
        if (!accesso.GetItem(3, out double larghezza)) return;
        if (!accesso.GetItem(4, out double profondita)) return;
        accesso.GetItem(5, out Angle deflessione);

        /* Ingressi in percento, dominio in frazione (come Eta e Length_C di OpenVSP). */
        SuperficieMobile mobile = new(nome, tipo, inizio / 100.0, larghezza / 100.0, profondita / 100.0, deflessione.Degrees);

        IReadOnlyList<string> problemi = mobile.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Control Surface", string.Join("\n", problemi));
            return;
        }

        accesso.SetItem(0, mobile);
    }
}
