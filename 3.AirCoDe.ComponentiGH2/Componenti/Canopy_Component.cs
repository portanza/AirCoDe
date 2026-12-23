using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// La capottina: il vetro ritagliato dalla fusoliera con una curva disegnata in vista laterale.
/// </summary>
/// <remarks>
/// Input: superficie della fusoliera, la stessa di Fuselage; curva del taglio. Output: vetro, fusoliera senza vetro, bordo del
/// taglio, area del vetro. Il taglio lo fa <see cref="CostruttoreCapottina"/>.
/// Serve al disegno e alla struttura: per l'aerodinamica la fusoliera resta intera, quindi a Fuselage va Body com'era.
/// </remarks>
[IoId("d1f0b7a2-93c4-4e58-a6d7-2b8c41e95f30")]
public sealed class Canopy_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Canopy_Component()
        : base("Canopy",
            "Cuts the canopy glass out of the fuselage with a curve drawn in side view.\n(Ritaglia il vetro della capottina dalla fusoliera con una curva disegnata in vista laterale.)",
            "Draw") { }

    public Canopy_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "capottina.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Body", "Body",
            "Whole fuselage surface as a Brep, the same that goes to Fuselage: length along the Rhino Y axis, nose at minimum Y.\n(Superficie della fusoliera intera come Brep, la stessa di Fuselage: lunghezza lungo l'asse Y di Rhino, naso a Y minima.)");
        /* 1 */ inputs.AddCurve("Cut Curve", "Cut",
            "The canopy cut drawn in side view (Right or Left view), on the fuselage where it stands. Open curve: everything above it, between its ends, is glass. Closed curve: everything inside it is glass. It cuts straight across, the same on both sides.\n(Il taglio della capottina disegnato in vista laterale, sulla fusoliera dove si trova. Curva aperta: e vetro tutto cio che le sta sopra, fra i suoi estremi. Curva chiusa: e vetro cio che sta dentro. Taglia da parte a parte, uguale sui due fianchi.)");
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Glass", "Glass", "Canopy glass, transparent in the preview.\n(Vetro della capottina, trasparente nell'anteprima.)", Access.Twig);
        /* 1 */ outputs.AddSurface("Fuselage", "Fus", "Fuselage without the glass, open at the cockpit. For drawing only: Fuselage and Wood Fuselage Structure need the whole Body.\n(Fusoliera senza il vetro, aperta all'abitacolo. Solo per il disegno: a Fuselage e Wood Fuselage Structure va Body intera.)", Access.Twig);
        /* 2 */ outputs.AddCurve("Edge", "Edge", "Edge between glass and fuselage, for the canopy frame.\n(Bordo fra vetro e fusoliera, per il telaio della capottina.)", Access.Twig);
        /* 3 */ outputs.AddNumber("Glass Area", "S", "Area of the glass in m2.\n(Area del vetro in m2.)");
    }

    #endregion

    #region Taglio della capottina

    /// <summary>Colore e opacita del vetro nell'anteprima.</summary>
    private static readonly System.Drawing.Color ColoreVetro = System.Drawing.Color.FromArgb(150, 200, 225);
    private const double OpacitaVetro = 0.3;

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        object? datoCorpo = accesso.GetIPear(0, out IPear ingressoCorpo) ? ingressoCorpo?.Item : null;
        if (datoCorpo is null) return;
        if (!accesso.GetItem(1, out Curve curva) || curva is null) return;

        Brep? corpo = SuperficiInIngresso.ComeBrep(datoCorpo);
        if (corpo is null)
        {
            diagnostica.Errore("Body", "Body non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
            return;
        }

        Transform aMetri = UnitaDocumento.AMetri(), daMetri = UnitaDocumento.DaMetri();
        corpo.Transform(aMetri);
        Curve taglio = curva.DuplicateCurve();
        taglio.Transform(aMetri);

        accesso.GetTolerance(out double tolleranza, out _);
        if (CostruttoreCapottina.Dividi(corpo, taglio, tolleranza / UnitaDocumento.UnMetro(), diagnostica) is not { } divisa)
            return;

        double area = divisa.Vetro.Sum(vetro => vetro.GetArea());
        foreach (GeometryBase geometria in divisa.Vetro.Concat<GeometryBase>(divisa.Corpo).Concat(divisa.Bordo))
            geometria.Transform(daMetri);

        accesso.SetTwig(0, [.. divisa.Vetro], [.. divisa.Vetro.Select(_ => MetaData.Empty.ConColore(ColoreVetro, OpacitaVetro))], null);
        accesso.SetTwig(1, [.. divisa.Corpo], null, null);
        accesso.SetTwig(2, [.. divisa.Bordo], null, null);
        accesso.SetItem(3, area);
    }

    #endregion
}
