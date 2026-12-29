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
/// cerniera in percento della corda locale dal bordo d'entrata (all'inizio e alla fine, come nel
/// master, foglio 07), raggio della cerniera, deflessione, fessura al centro (profondita e larghezza), punta che gira con il comando.
/// Output: <see cref="SuperficieMobile"/>, da collegare all'ingresso Control Surfaces di Wing
/// Definition, Horizontal Tail o Vertical Tail. Da li va a OpenVSP come sub-surface SS_CONTROL
/// e a VSPAERO come gruppo di comando con la sua deflessione.
/// </remarks>
[IoId("a5d23301-1a3b-4976-a213-ef4c38639861")]
public sealed class ControlSurface_Component : ComponenteAirCoDe
{
    #region Nome, icona e costruttori del componente

    public ControlSurface_Component()
        : base(
            "Control Surface",
            "A trailing-edge control surface (aileron, flap, elevator, rudder): spanwise position and width in % of the half span from the plane of symmetry, hinge line in % of the local chord from the leading edge, hinge radius, deflection. Wing cuts it as a solid: convex nose on the moving part, concave cove on the fixed part. Connect it to Control Surfaces of Wing Definition.\n(Superficie mobile di bordo d'uscita: posizione e larghezza in % della semiapertura dal piano di simmetria, cerniera in % della corda locale dal bordo d'entrata, raggio della cerniera, deflessione. Wing la taglia come solido: naso convesso sulla parte mobile, incavo concavo su quella fissa. Collegala a Control Surfaces di Wing Definition.)",
            "Draw")
    {
    }

    public ControlSurface_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "superficie-mobile.png";

    #endregion

    #region Ingressi e uscite del componente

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
        /* 4 */ inputs.AddNumber("Hinge Start", "Hng%",
            "Hinge line at the inboard edge, in % of the local chord from the leading edge (e.g. 75: the moving part is the last 25%).\n(Cerniera al bordo interno, in % della corda locale dal bordo d'entrata: 75 vuol dire che si muove l'ultimo 25%.)").Set(75.0);
        /* 5 */ inputs.AddNumber("Hinge End", "HngE%",
            "Optional: hinge line at its outboard end, in % of the local chord from the leading edge. If the surface runs into a short tip element, it is measured at the rib where the tip begins: the hinge aims at that point and then goes straight on. If empty, the same as Hinge Start.\n(Facoltativo: cerniera al suo capo esterno, in % della corda locale dal bordo d'entrata. Se la superficie entra in un elemento di punta corto, si misura alla centina dove la punta comincia: la cerniera punta li e poi va dritta. Se vuoto, uguale a Hinge Start.)",
            Access.Item, Requirement.MayBeMissing);
        /* 6 */ inputs.AddNumber("Hinge Radius", "R%",
            "The moving part has a round nose in front, which turns inside a hollow in the fixed part: this number is the smallest radius allowed for that nose, in percent of the chord at that point. The program already makes the nose as high as the wing at the hinge, so that no step is left: as long as the value stays below half the thickness of the wing there, or a little more, the drawing does not change. A larger value carries the nose further forward, into the fixed part, and leaves less room for the spar, the main beam of the wing, in front of it. With 0 the nose is missing and a straight cut is left: its corner can enter the fixed part when the surface turns, and Moving Tip does not work. The default is 1.5. The aerodynamic calculation does not change, because VSPAERO does not see the nose.\n(La parte mobile ha davanti un naso rotondo, che gira dentro un incavo della parte fissa: questo numero indica il raggio minimo di quel naso, in percento della corda in quel punto. Il programma fa gia il naso alto quanto l'ala alla cerniera, perche non resti un gradino: finche il valore resta sotto mezzo spessore dell'ala in quel punto, o poco piu, il disegno non cambia. Un valore piu grande porta il naso piu avanti dentro la parte fissa e lascia meno posto al longherone, la trave principale dell'ala, che sta li davanti. Con 0 il naso manca e resta un taglio dritto: il suo spigolo puo entrare nella parte fissa quando la superficie ruota. Inoltre Moving Tip non funziona. Di partenza vale 1.5. Il calcolo aerodinamico non cambia, perche VSPAERO non vede il naso.)").Set(1.5);
        /* 7 */ inputs.AddAngle("Deflection", "Defl",
            "Deflection, positive trailing edge down. For an aileron it is the right one; the left moves opposite. For a rudder on Vertical Tail, positive yaws the nose to the right.\n(Deflessione, positiva con il bordo d'uscita in basso. Per l'alettone vale il destro; il sinistro si muove al contrario. Per il timone su Vertical Tail, positiva porta il muso a destra.)").Set(Angle.Zero);
        /* 8 */ inputs.AddNumber("Centre Slot Depth", "Slot%",
            "Only for an Elevator or Flap that starts at the plane of symmetry: the two halves move together and are one piece, joined near the hinge. Depth of the slot between them, from the trailing edge towards the hinge, in % of the moving chord: 0 = no slot, 100 = up to the hinge line. Geometry only.\n(Solo per Elevator o Flap che partono dal piano di simmetria: le due meta si muovono insieme e sono un pezzo solo, unite vicino alla cerniera. Profondita della fessura fra le due, dal bordo d'uscita verso la cerniera, in % della corda mobile: 0 = nessuna fessura, 100 = fino alla cerniera. Solo geometria.)").Set(50.0);
        /* 9 */ inputs.AddNumber("Centre Slot Width", "SlotW",
            "Total width of the centre slot, in mm. 0 = no slot.\n(Larghezza totale della fessura al centro, in mm. 0 = nessuna fessura.)").Set(5.0);
        /* 10 */ inputs.AddNumber("Gap", "Gap",
            "Gap between the moving and the fixed part, around the nose and at the two sides, in mm. The sides are cut as surfaces of revolution about the hinge, so the gap stays the same at every deflection. Geometry only: VSPAERO does not see it.\n(Luce fra parte mobile e parte fissa, attorno al naso e ai due fianchi, in mm. I fianchi sono superfici di rotazione attorno alla cerniera: la luce resta uguale a ogni deflessione. Solo geometria: VSPAERO non la vede.)").Set(2.0);
        /* 11 */ inputs.AddNumber("Max Deflection", "Max",
            "Travel of the control, the same both ways, in degrees. VSPAERO Span Load compares it with the deflection needed for equilibrium and tells if the surface is large enough.\n(Corsa del comando, uguale nei due versi, in gradi. VSPAERO Span Load la confronta con la deflessione che serve per l'equilibrio e dice se la superficie basta.)").Set(25.0);
        /* 12 */ inputs.AddBoolean("Moving Tip", "Tip",
            "Off: the hinge runs straight to the very end of the surface, and only the part behind it moves. On: the hinge stops at the rib where the tip element begins, and the whole tip turns with the control as one piece: a rudder shaped like an upside-down L. The air on the tip, ahead of the hinge, helps the pilot (horn balance). The surface must reach the end (Start + Width = 100).\n(Spento: la cerniera arriva dritta fino in fondo e si muove solo la parte dietro. Acceso: la cerniera si ferma alla centina dove comincia l'elemento di punta e tutta la punta ruota con il comando come un pezzo solo: un timone a L rovesciata. L'aria sulla punta, davanti alla cerniera, aiuta il pilota (compensazione a corno). La superficie deve arrivare in fondo, cioe Start + Width = 100.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Control Surface", "CS",
            "The control surface, for Control Surfaces of Wing Definition, Horizontal Tail or Vertical Tail.\n(La superficie mobile, per l'ingresso Control Surfaces della definizione.)");
    }

    #endregion

    #region Costruzione della superficie mobile

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string nome)) return;
        accesso.GetItem(1, out TipoSuperficieMobile tipo);
        if (!accesso.GetItem(2, out double inizio)) return;
        if (!accesso.GetItem(3, out double larghezza)) return;
        if (!accesso.GetItem(4, out double cernieraInizio)) return;
        double cernieraFine = accesso.GetItem(5, out double cernieraFineLetta) ? cernieraFineLetta : cernieraInizio;
        accesso.GetItem(6, out double raggio);
        accesso.GetItem(7, out Angle deflessione);
        double profonditaFessura = accesso.GetItem(8, out double profonditaLetta) ? profonditaLetta : 50.0;
        double larghezzaFessura = accesso.GetItem(9, out double larghezzaLetta) ? larghezzaLetta : 5.0;
        double luce = accesso.GetItem(10, out double luceLetta) ? luceLetta : 2.0;
        double corsa = accesso.GetItem(11, out double corsaLetta) ? corsaLetta : 25.0;
        accesso.GetItem(12, out bool puntaMobile);

        /* Ingressi in percento, dominio in frazione (come Eta e Length_C di OpenVSP). */
        SuperficieMobile mobile = new(nome, tipo, inizio / 100.0, larghezza / 100.0,
            cernieraInizio / 100.0, cernieraFine / 100.0, raggio / 100.0, deflessione.Degrees,
            profonditaFessura / 100.0, larghezzaFessura / 1000.0, luce / 1000.0, corsa, puntaMobile);

        IReadOnlyList<string> problemi = mobile.Valida();
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Control Surface", string.Join("\n", problemi));
            return;
        }

        if (Math.Abs(mobile.DeflessioneGradi) > corsa)
            diagnostica.Avviso("Max Deflection", $"{nome}: deflessione di {mobile.DeflessioneGradi:0.#} gradi oltre la corsa massima ({corsa:0.#}).");

        accesso.SetItem(0, mobile);
    }

    #endregion
}
