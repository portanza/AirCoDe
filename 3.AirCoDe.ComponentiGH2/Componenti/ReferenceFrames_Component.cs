using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Mostra le tre terne aeronautiche del velivolo: terra, corpo, vento.
/// </summary>
/// <remarks>
/// Input: baricentro (origine delle terne), scala (lunghezza degli assi), assetto (rollio,
/// beccheggio, imbardata), angoli aerodinamici (incidenza, derapata) e tre interruttori
/// che scelgono quali terne disegnare.
/// Output: i tre piani (sempre, anche per le terne nascoste: sono dati, non disegno),
/// i fusti degli assi di ogni terna (X, Y, Z), le punte delle frecce (coni) e le etichette.
/// Si disegna nella terna di Rhino (X a sinistra del pilota, Y verso coda, Z in alto,
/// origine al datum), che pero non viene piu mostrata. La terna corpo (X avanti, Y destra,
/// Z in basso) ha origine nel baricentro; senza baricentro collegato coincide con l'origine
/// di Rhino. Le convenzioni sono spiegate in <see cref="TerneVelivolo"/>; qui c'e solo il cablaggio.
/// </remarks>
[IoId("ced44acf-7d08-4610-9e2b-41248928369e")]
public sealed class ReferenceFrames_Component : ComponenteAirCoDe
{
    public ReferenceFrames_Component()
        : base(
            "Reference Frames",
            "Earth (NED), body and wind frames. Body: X forward, Y right, Z down.\n(Terne terra, corpo e vento.)",
            "Draw")
    {
    }

    public ReferenceFrames_Component(IReader reader) : base(reader) { }

    #region Proporzioni fra le terne

    /// <summary>Lunghezza degli assi della terna terra, in frazione della scala.</summary>
    private const double FrazioneScalaTerra = 1.0;

    /// <summary>Lunghezza degli assi della terna corpo, in frazione della scala.</summary>
    private const double FrazioneScalaCorpo = 0.8;

    /// <summary>Lunghezza degli assi della terna vento, in frazione della scala.</summary>
    private const double FrazioneScalaVento = 0.65;

    #endregion

    #region Colori delle terne

    /* Colore di anteprima della terna terra: marrone, come il suolo. */
    /// <summary>Colore di anteprima della terna terra (marrone).</summary>
    private static readonly Eto.Drawing.Color ColoreTerra = Eto.Drawing.Color.FromArgb(139, 69, 19);

    /* Colore di anteprima della terna corpo: nero. */
    /// <summary>Colore di anteprima della terna corpo (nero).</summary>
    private static readonly Eto.Drawing.Color ColoreCorpo = Eto.Drawing.Colors.Black;

    /* Colore di anteprima della terna vento: blu, come l'aria. */
    /// <summary>Colore di anteprima della terna vento (blu).</summary>
    private static readonly Eto.Drawing.Color ColoreVento = Eto.Drawing.Colors.Blue;

    #endregion

    /// <inheritdoc />
    protected override string NomeIcona => "velivolo.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddPoint("Centre of Gravity", "CG",
            "Origin of the body, Earth and wind frames; Rhino origin if not connected.\n(Baricentro: origine delle terne corpo, terra e vento; senza, l'origine di Rhino.)").Set(Point3d.Origin);
        /* 1 */ inputs.AddNumber("Scale", "S",
            "Frame scale: length of the Earth axes in model units; body 0.8 and wind 0.65 of it. Connect the airfoil Chord to match it; if empty, 1 m in model units (1000 in a mm file).\n(Scala delle terne: lunghezza degli assi terra in unita del modello; corpo 0.8 e vento 0.65 di essa. Collega la Chord del profilo per usare la corda; se vuoto, 1 m nelle unita del modello.)",
            Access.Item, Requirement.MayBeNull);
        /* 2 */ inputs.AddAngle("Roll", "Phi",
            "Bank angle phi, positive right wing down.\n(Rollio, positivo ala destra in basso.)").Set(Angle.Zero);
        /* 3 */ inputs.AddAngle("Pitch", "Theta",
            "Pitch angle theta, positive nose up.\n(Beccheggio, positivo muso in alto.)").Set(Angle.Zero);
        /* 4 */ inputs.AddAngle("Yaw", "Psi",
            "Heading angle psi, positive nose right.\n(Imbardata, positiva muso a destra.)").Set(Angle.Zero);
        /* 5 */ inputs.AddAngle("Angle of Attack", "Alpha",
            "Angle of attack alpha, positive with wind from below the nose.\n(Incidenza, positiva con vento da sotto il muso.)").Set(Angle.Zero);
        /* 6 */ inputs.AddAngle("Sideslip", "Beta",
            "Sideslip angle beta, positive with wind from the right.\n(Derapata, positiva con vento da destra.)").Set(Angle.Zero);
        /* 7 */ inputs.AddBoolean("Show Earth", "ShE",
            "Draw the Earth frame (NED).\n(Disegna la terna terra.)").Set(true);
        /* 8 */ inputs.AddBoolean("Show Body", "ShB",
            "Draw the body frame.\n(Disegna la terna corpo.)").Set(true);
        /* 9 */ inputs.AddBoolean("Show Wind", "ShW",
            "Draw the wind frame.\n(Disegna la terna vento.)").Set(true);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddPlane("Earth Frame", "E", "Earth frame, North-East-Down.\n(Terna terra: nord, est, basso.)");
        /* 1 */ outputs.AddPlane("Body Frame", "B", "Body frame: X forward, Y right, Z down.\n(Terna corpo.)");
        /* 2 */ outputs.AddPlane("Wind Frame", "W", "Wind frame: X along the airspeed.\n(Terna vento: X lungo la velocita.)");
        /* 3 */ outputs.AddCurve("Earth Axes", "EAx", "Earth axes X, Y, Z; empty if hidden.\n(Assi della terna terra; vuoto se nascosta.)", Access.Twig);
        /* 4 */ outputs.AddCurve("Body Axes", "BAx", "Body axes X, Y, Z; empty if hidden.\n(Assi della terna corpo; vuoto se nascosta.)", Access.Twig);
        /* 5 */ outputs.AddCurve("Wind Axes", "WAx", "Wind axes X, Y, Z; empty if hidden.\n(Assi della terna vento; vuoto se nascosta.)", Access.Twig);
        /* 6 */ outputs.AddMesh("Arrow Heads", "Tip",
            "Arrow heads (cones) of the shown frames, each X, Y, Z.\n(Punte delle frecce, coni, delle terne mostrate, ognuna X, Y, Z.)", Access.Twig);
        /* 7 */ outputs.AddDot("Axis Labels", "Lbl",
            "Axis and frame names at the arrow tips, e.g. \"X Body\".\n(Nome dell'asse e della terna sulla punta, per esempio \"X Body\".)", Access.Twig);
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out Point3d baricentro)) return;
        // Scala vuota: 1 m convertito nelle unita del documento (1000 se in mm).
        if (!accesso.GetItem(1, out double scala)) scala = UnMetroNelleUnitaDelModello();
        accesso.GetItem(2, out Angle rollio);
        accesso.GetItem(3, out Angle beccheggio);
        accesso.GetItem(4, out Angle imbardata);
        accesso.GetItem(5, out Angle incidenza);
        accesso.GetItem(6, out Angle derapata);
        accesso.GetItem(7, out bool mostraTerra);
        accesso.GetItem(8, out bool mostraCorpo);
        accesso.GetItem(9, out bool mostraVento);

        if (scala <= 0.0)
        {
            diagnostica.Avviso("Scala non valida", "La scala delle terne deve essere positiva: impostata a 1 m.");
            scala = UnMetroNelleUnitaDelModello();
        }

        TernaRiferimento terra = TerneVelivolo.Terra(rollio.Radians, beccheggio.Radians, imbardata.Radians);
        TernaRiferimento corpo = TerneVelivolo.Corpo();
        TernaRiferimento vento = TerneVelivolo.Vento(incidenza.Radians, derapata.Radians);

        // I piani escono sempre: servono come dati anche se la terna non e disegnata.
        accesso.SetItem(0, terra.AlPiano(baricentro));
        accesso.SetItem(1, corpo.AlPiano(baricentro));
        accesso.SetItem(2, vento.AlPiano(baricentro));

        // Ogni terna con il suo interruttore e la sua frazione della scala: lunghezze diverse
        // perche le terne, tutte nel baricentro, non si sovrappongano (terra la piu grande).
        // Il quarto campo e il colore di anteprima della terna.
        (TernaRiferimento Terna, bool Mostra, double Lunghezza, Eto.Drawing.Color Colore)[] terne =
        [
            (terra, mostraTerra, FrazioneScalaTerra * scala, ColoreTerra),
            (corpo, mostraCorpo, FrazioneScalaCorpo * scala, ColoreCorpo),
            (vento, mostraVento, FrazioneScalaVento * scala, ColoreVento),
        ];

        /* Liste che raccolgono punte ed etichette di tutte le terne mostrate, con accanto
           (stesso indice) i metadati del colore: GH2 colora ogni elemento con il suo. */
        List<Mesh> punte = [];
        List<MetaData> metaPunte = [];
        List<TextDot> etichette = [];
        List<MetaData> metaEtichette = [];

        for (int i = 0; i < terne.Length; i++)
        {
            // Metadato "colore di anteprima": GH2 lo legge e disegna l'elemento con quel colore.
            MetaData meta = MetaData.Empty.Add(StandardNames.Display.Colour, terne[i].Colore);

            // Uscite 3..5: i fusti degli assi, una terna per uscita; lista vuota se nascosta.
            Curve[] assi = terne[i].Mostra ? ComeCurve(terne[i].Terna, baricentro, terne[i].Lunghezza) : [];
            accesso.SetTwig(3 + i, assi, DatiAggiuntivi.Ripeti(assi.Length, meta), null);

            // Terna nascosta: niente punte ne etichette.
            if (!terne[i].Mostra) continue;

            Mesh[] punteTerna = terne[i].Terna.PunteFrecce(baricentro, terne[i].Lunghezza);
            punte.AddRange(punteTerna);
            metaPunte.AddRange(DatiAggiuntivi.Ripeti(punteTerna.Length, meta));

            TextDot[] etichetteTerna = terne[i].Terna.Etichette(baricentro, terne[i].Lunghezza);
            etichette.AddRange(etichetteTerna);
            metaEtichette.AddRange(DatiAggiuntivi.Ripeti(etichetteTerna.Length, meta));
        }

        // Uscite 6 e 7: punte ed etichette delle sole terne mostrate, in una lista sola.
        accesso.SetTwig(6, [.. punte], [.. metaPunte], null);
        accesso.SetTwig(7, [.. etichette], [.. metaEtichette], null);
    }

    /// <summary>
    /// Un metro espresso nelle unita del documento Rhino attivo (1000 in mm, 1 in m).
    /// Senza documento attivo vale 1.
    /// </summary>
    private static double UnMetroNelleUnitaDelModello()
    {
        UnitSystem unitaModello = Rhino.RhinoDoc.ActiveDoc?.ModelUnitSystem ?? UnitSystem.Meters;
        // UnitScale(da, a): fattore che converte una lunghezza dalle unita "da" alle unita "a".
        return Rhino.RhinoMath.UnitScale(UnitSystem.Meters, unitaModello);
    }

    /// <summary>Gli assi di una terna come curve, pronte per l'uscita.</summary>
    private static Curve[] ComeCurve(TernaRiferimento terna, Point3d origine, double lunghezza)
        => [.. terna.Assi(origine, lunghezza).Select(asse => (Curve)new LineCurve(asse))];
}
