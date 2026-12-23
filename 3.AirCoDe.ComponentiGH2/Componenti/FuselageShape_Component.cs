using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// La forma della fusoliera da curve disegnate: sopra e sotto in vista laterale, fianco in pianta.
/// </summary>
/// <remarks>
/// Input: le curve, numero di sezioni, pienezza delle sezioni. Output: la superficie chiusa, da dare a Fuselage, Canopy, Wood
/// Fuselage Structure e Karman Fairing. La costruzione e in <see cref="CostruttoreCorpo"/>.
/// Chi ha gia una superficie (SubD, loft) la da direttamente a quei componenti: questo non serve.
/// </remarks>
[IoId("8e5c2d74-61ba-4f0e-9a3d-f7046b1c8e92")]
public sealed class FuselageShape_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public FuselageShape_Component()
        : base("Fuselage Shape",
            "Builds the fuselage body from curves traced over a three-view drawing: top and bottom line in side view, one side in plan view.\n(Costruisce il corpo della fusoliera da curve ricalcate su un trittico: linea superiore e inferiore in vista laterale, un fianco in pianta.)",
            "Draw") { }

    public FuselageShape_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "forma-fusoliera.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddCurve("Top", "Top",
            "Upper line of the fuselage in side view, canopy included, from nose to tail; the length runs along the Rhino Y axis, nose at minimum Y.\n(Linea superiore della fusoliera in vista laterale, capottina compresa, dal naso alla coda; la lunghezza va lungo l'asse Y di Rhino, naso a Y minima.)");
        /* 1 */ inputs.AddCurve("Bottom", "Bot",
            "Lower line in side view. Where it meets Top the fuselage ends in a point, otherwise in a flat face.\n(Linea inferiore in vista laterale. Dove incontra Top la fusoliera finisce a punta, altrimenti con una faccia piana.)");
        /* 2 */ inputs.AddCurve("Side", "Side",
            "One side in plan view: its distance from the plane of symmetry (X = 0) is half the width.\n(Un fianco in pianta: la sua distanza dal piano di simmetria, X = 0, e la meta larghezza.)");
        /* 3 */ inputs.AddCurve("Widest Line", "Wide",
            "Optional, side view: height of the widest point of every section. Empty = halfway between Top and Bottom.\n(Facoltativa, in vista laterale: altezza del punto piu largo di ogni sezione. Vuota = a meta fra Top e Bottom.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddInteger("Section Count", "N",
            "Number of sections the surface passes through, denser at nose and tail. Few = smoother, many = closer to the curves. At least 5.\n(Numero di sezioni per cui passa la superficie, piu fitte a naso e coda. Poche = piu liscia, tante = piu aderente alle curve. Almeno 5.)").Set(CostruttoreCorpo.SezioniPredefinite);
        /* 5 */ inputs.AddNumber("Fullness", "n",
            "Shape of the sections: 2 = ellipse, more = squarer, up to 5.\n(Forma delle sezioni: 2 = ellisse, di piu = piu squadrata, fino a 5.)").Set(2.0);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Body", "Body", "Fuselage surface, a closed solid, for Fuselage, Canopy, Wood Fuselage Structure and Karman Fairing.\n(Superficie della fusoliera, un solido chiuso, per Fuselage, Canopy, Wood Fuselage Structure e Karman Fairing.)");
    }

    #endregion

    #region Costruzione della fusoliera

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out Curve sopra) || !accesso.GetItem(1, out Curve sotto) || !accesso.GetItem(2, out Curve fianco)) return;
        Curve? linea = accesso.GetItem(3, out Curve lineaLetta) ? lineaLetta : null;
        accesso.GetItem(4, out int sezioni);
        accesso.GetItem(5, out double pienezza);
        if (!(pienezza is >= 1.5 and <= 5.0))
        {
            diagnostica.Avviso("Fullness", "La pienezza va da 1.5 a 5: uso il valore piu vicino.");
            pienezza = double.IsFinite(pienezza) ? Math.Clamp(pienezza, 1.5, 5.0) : 2.0;
        }
        if (sezioni < 5)
            diagnostica.Avviso("Section Count", "Servono almeno 5 sezioni: ne uso 5.");

        static Curve InMetri(Curve curva)
        {
            Curve copia = curva.DuplicateCurve();
            copia.Transform(UnitaDocumento.AMetri());
            return copia;
        }

        accesso.GetTolerance(out double tolleranza, out _);
        ContorniFusoliera contorni = new(InMetri(sopra), InMetri(sotto), InMetri(fianco), linea is null ? null : InMetri(linea));
        if (CostruttoreCorpo.DaContorni(contorni, sezioni, pienezza, tolleranza / UnitaDocumento.UnMetro(), diagnostica) is not Brep corpo)
            return;

        corpo.Transform(UnitaDocumento.DaMetri());
        accesso.SetItem(0, corpo);
    }

    #endregion
}
