using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Base comune dei tre componenti delle terne aeronautiche: terra, corpo, vento.
/// </summary>
/// <remarks>
/// Input comuni: origine della terna e scala; dopo questi ogni terna aggiunge
/// i propri angoli canonici (<see cref="AggiungiAngoli"/>) e li legge in <see cref="CreaTerna"/>.
/// Output comuni: il piano della terna, i fusti degli assi (X, Y, Z), le punte delle frecce
/// (coni) e le etichette, tutti con il colore di anteprima della terna.
/// Si disegna nella terna di Rhino (X a sinistra del pilota, Y verso coda, Z in alto).
/// Le convenzioni sono in <see cref="TerneVelivolo"/>; qui c'e solo il cablaggio.
/// Ogni terna ha una lunghezza propria (frazione della scala) cosi, con la stessa scala,
/// le terne nella stessa origine non si sovrappongono.
/// </remarks>
public abstract class ComponenteTerna : ComponenteAirCoDe
{
    /// <summary>Indice del primo ingresso riservato agli angoli della terna.</summary>
    protected const int PrimoIngressoAngoli = 2;

    protected ComponenteTerna(string nome, string descrizione) : base(nome, descrizione, "Draw") { }

    protected ComponenteTerna(IReader reader) : base(reader) { }

    #region Caratteristiche della singola terna

    /// <summary>Lunghezza degli assi in frazione della scala (terra 1, corpo 0.8, vento 0.65).</summary>
    protected abstract double FrazioneScala { get; }

    /// <summary>Colore di anteprima di assi, punte ed etichette.</summary>
    protected abstract Eto.Drawing.Color Colore { get; }

    /// <summary>Aggiunge gli ingressi degli angoli canonici, dall'indice <see cref="PrimoIngressoAngoli"/>.</summary>
    protected abstract void AggiungiAngoli(InputAdder inputs);

    /// <summary>Legge gli angoli dagli ingressi e costruisce la terna.</summary>
    protected abstract TernaRiferimento CreaTerna(IDataAccess accesso);

    #endregion

    /// <inheritdoc />
    protected override string NomeIcona => "velivolo.png";

    /// <inheritdoc />
    protected sealed override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddPoint("Origin", "O",
            "Origin of the frame, usually the CG; Rhino origin if not connected.\n(Origine della terna, di solito il baricentro; senza, l'origine di Rhino.)").Set(Point3d.Origin);
        /* 1 */ inputs.AddNumber("Scale", "S",
            "Frame scale in model units; Earth axes are 1, body 0.8 and wind 0.65 of it, so frames at the same origin do not overlap. Connect the airfoil Chord to match it; if empty, 1 m in model units (1000 in a mm file).\n(Scala in unita del modello; assi terra 1, corpo 0.8, vento 0.65 della scala, cosi le terne nella stessa origine non si sovrappongono. Collega la Chord del profilo per usare la corda; se vuoto, 1 m nelle unita del modello.)",
            Access.Item, Requirement.MayBeNull);
        /* 2.. */ AggiungiAngoli(inputs);
    }

    /// <inheritdoc />
    protected sealed override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddPlane("Frame", "F", "Frame as a plane at the origin.\n(La terna come piano nell'origine.)");
        /* 1 */ outputs.AddCurve("Axes", "Ax", "Axes X, Y, Z.\n(Assi X, Y, Z.)", Access.Twig);
        /* 2 */ outputs.AddMesh("Arrow Heads", "Tip", "Arrow heads (cones) of X, Y, Z.\n(Punte delle frecce, coni, di X, Y, Z.)", Access.Twig);
        /* 3 */ outputs.AddDot("Axis Labels", "Lbl",
            "Axis and frame names at the arrow tips, e.g. \"X Body\".\n(Nome dell'asse e della terna sulla punta, per esempio \"X Body\".)", Access.Twig);
    }

    /// <inheritdoc />
    protected sealed override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out Point3d origine)) return;
        // Scala vuota: 1 m convertito nelle unita del documento (1000 se in mm).
        if (!accesso.GetItem(1, out double scala)) scala = UnMetroNelleUnitaDelModello();
        if (scala <= 0.0)
        {
            diagnostica.Avviso("Scala non valida", "La scala della terna deve essere positiva: impostata a 1 m.");
            scala = UnMetroNelleUnitaDelModello();
        }

        TernaRiferimento terna = CreaTerna(accesso);
        double lunghezza = FrazioneScala * scala;

        // Metadato "colore di anteprima": GH2 lo legge e disegna l'elemento con quel colore.
        MetaData meta = MetaData.Empty.Add(StandardNames.Display.Colour, Colore);

        Curve[] assi = [.. terna.Assi(origine, lunghezza).Select(asse => (Curve)new LineCurve(asse))];
        Mesh[] punte = terna.PunteFrecce(origine, lunghezza);
        TextDot[] etichette = terna.Etichette(origine, lunghezza);

        accesso.SetItem(0, terna.AlPiano(origine));
        accesso.SetTwig(1, assi, DatiAggiuntivi.Ripeti(assi.Length, meta), null);
        accesso.SetTwig(2, punte, DatiAggiuntivi.Ripeti(punte.Length, meta), null);
        accesso.SetTwig(3, etichette, DatiAggiuntivi.Ripeti(etichette.Length, meta), null);
    }

    /// <summary>
    /// Un metro espresso nelle unita del documento Rhino attivo (1000 in mm, 1 in m).
    /// Senza documento attivo vale 1.
    /// </summary>
    private static double UnMetroNelleUnitaDelModello()
    {
        UnitSystem unitaModello = RhinoDoc.ActiveDoc?.ModelUnitSystem ?? UnitSystem.Meters;
        // UnitScale(da, a): fattore che converte una lunghezza dalle unita "da" alle unita "a".
        return RhinoMath.UnitScale(UnitSystem.Meters, unitaModello);
    }
}
