using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Struttura in legno di una fusoliera: le ordinate, con massa e baricentro di ognuna.
/// </summary>
/// <remarks>
/// Input: superficie della fusoliera (la stessa di Fuselage), numero, spessore, larghezza dell'anello
/// e materiale delle ordinate. Output: solidi chiusi con i metadati di massa, elementi di massa, diario.
/// Gli algoritmi sono in <see cref="CostruttoreOrdinate"/>: qui c'e solo il cablaggio.
/// </remarks>
[IoId("b1c6a0f7-3d52-4c1e-9a47-6e0f2d8b5c93")]
public sealed class WoodFuselageStructure_Component : ComponenteAirCoDe
{
    #region Identita del componente

    public WoodFuselageStructure_Component()
        : base(
            "Wood Fuselage Structure",
            "Builds the frames of a wooden fuselage, as many as you choose, with mass and CG of each.\n(Costruisce le ordinate di una fusoliera in legno, nel numero scelto, con massa e baricentro di ognuna.)",
            "Structure")
    {
    }

    public WoodFuselageStructure_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "fusoliera.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Body", "Body",
            "Fuselage surface as a Brep, the same that goes to Fuselage: length along the Rhino Y axis, nose at minimum Y. The frames touch it from inside.\n(Superficie della fusoliera come Brep, la stessa di Fuselage: lunghezza lungo l'asse Y di Rhino, naso a Y minima. Le ordinate la toccano da dentro.)");
        /* 1 */ inputs.AddInteger("Frame Count", "N",
            "Number of frames, equally spaced. An open or flat end of the surface gets a frame, a pointed end does not.\n(Numero di ordinate, a passo costante. Un estremo aperto o piano della superficie ha la sua ordinata, uno a punta no.)").Set(10);
        /* 2 */ inputs.AddNumber("Frame Thickness", "tFr",
            "Frame thickness in metres.\n(Spessore delle ordinate in metri.)").Set(0.005);
        /* 3 */ inputs.AddNumber("Ring Width", "wFr",
            "Width of the frame ring, from the surface inwards, in metres; 0 = full frame, without hole.\n(Larghezza dell'anello, dalla superficie verso l'interno, in metri; 0 = ordinata piena, senza foro.)").Set(0.03);
        /* 4 */ inputs.AddGeneric("Frame Material", "MatFr", "Frame material from the Material component.\n(Materiale delle ordinate, dal componente Material.)");
        /* 5 */ inputs.AddCurve("Canopy Cut", "Cut",
            "Optional: the side-view curve given to Canopy. Under the canopy the frames are open at the top, down to the curve. Body stays the whole fuselage.\n(Facoltativo: la curva in vista laterale data a Canopy. Sotto la capottina le ordinate sono aperte in alto, fino alla curva. Body resta la fusoliera intera.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Frames", "Frames", "Frame solids, nose to tail; mass and CG in the metadata.\n(Ordinate, solidi chiusi dal naso alla coda; massa e baricentro nei metadati.)", Access.Twig);
        /* 1 */ outputs.AddGeneric("Elements", "El",
            "Mass and CG of every frame, for the aircraft CG.\n(Massa e baricentro di ogni ordinata, per il baricentro del velivolo.)", Access.Twig);
        /* 2 */ outputs.AddText("Log", "Log",
            "One line per frame: distance of its CG from the nose, mass; then the total mass.\n(Una riga per ordinata: distanza del baricentro dal naso, massa; poi la massa totale.)", Access.Twig);
    }

    #endregion

    #region Costruzione delle ordinate

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        object? datoCorpo = accesso.GetIPear(0, out IPear ingressoCorpo) ? ingressoCorpo?.Item : null;
        if (datoCorpo is null) return;
        if (!accesso.GetItem(1, out int numero)) return;
        if (!accesso.GetItem(2, out double spessore)) return;
        if (!accesso.GetItem(3, out double larghezza)) return;
        if (!accesso.GetItem(4, out object datoMateriale)) return;

        if (numero < 1)
        {
            diagnostica.Errore("Frame Count", "Serve almeno una ordinata.");
            return;
        }
        if (!(spessore > 0.0))
        {
            diagnostica.Errore("Frame Thickness", "Lo spessore delle ordinate deve essere positivo.");
            return;
        }
        if (!(larghezza >= 0.0))
        {
            diagnostica.Errore("Ring Width", "La larghezza dell'anello non puo essere negativa (0 = ordinata piena).");
            return;
        }
        if (datoMateriale is not Materiale materiale)
        {
            diagnostica.Errore("Frame Material", "Collega l'uscita del componente Material.");
            return;
        }

        Brep? corpo = SuperficiInIngresso.ComeBrep(datoCorpo);
        if (corpo is null)
        {
            diagnostica.Errore("Body", "Body non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
            return;
        }
        corpo.Transform(UnitaDocumento.AMetri());

        #endregion

        accesso.GetTolerance(out double tolleranza, out _);
        tolleranza /= UnitaDocumento.UnMetro();

        Brep? vano = null;
        if (accesso.GetItem(5, out Curve taglio) && taglio is not null)
        {
            Curve taglioMetri = taglio.DuplicateCurve();
            taglioMetri.Transform(UnitaDocumento.AMetri());
            vano = CostruttoreCapottina.Vano(taglioMetri, corpo.GetBoundingBox(true), tolleranza, diagnostica);
            if (vano is null) return;
        }

        IReadOnlyList<PezzoStrutturale>? ordinate = CostruttoreOrdinate.Costruisci(
            corpo, new ParametriOrdinate(numero, spessore, larghezza, materiale), tolleranza, diagnostica, vano);
        if (ordinate is null) return;

        double yNaso = corpo.GetBoundingBox(true).Min.Y;
        PezziInUscita.Scrivi(accesso, 0, ordinate, UnitaDocumento.DaMetri());
        accesso.SetTwig(1, [.. ordinate.Select(pezzo => pezzo.Dati)]);
        accesso.SetTwig(2, [
            .. ordinate.Select(pezzo => $"{pezzo.Dati.Nome}: {pezzo.Dati.Baricentro.X - yNaso:0.000} m from the nose, {pezzo.Dati.Massa:0.000} kg"),
            $"Total / totale: {ordinate.Count} frames, {ordinate.Sum(pezzo => pezzo.Dati.Massa):0.000} kg"]);
    }

    #endregion
}
