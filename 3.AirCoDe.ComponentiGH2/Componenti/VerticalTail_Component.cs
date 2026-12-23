using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Definizione della deriva (piano verticale di coda): in OpenVSP e un Wing ruotato di 90 gradi
/// attorno a X e senza simmetria.
/// </summary>
/// <remarks>
/// Fonte: APITestSuiteVSPAERO.cpp di OpenVSP, dove la deriva ("Vert") e un AddGeom("WING") con
/// X_Rel_Rotation = 90 e Sym_Planar_Flag = 0. Con la rotazione la Y locale (apertura) diventa
/// +Z: Segment Span e l'altezza della deriva, Dihedral la inclina di lato, Sweep e la freccia.
/// L'incidenza (Y Rotation) si applica prima della rotazione X, come in OpenVSP: per la
/// deriva ruota il profilo attorno all'asse verticale (calettamento in imbardata).
/// Due derive gemelle: Symmetric acceso e Root LE Position fuori dal piano di simmetria.
/// </remarks>
[IoId("e9521a85-7c6e-40b8-bfa2-49c7810e76ee")]
public sealed class VerticalTail_Component : ComponenteDefinizioneSuperficie
{
    public VerticalTail_Component()
        : base(
            "Vertical Tail",
            "Vertical tail (fin) as an OpenVSP wing turned 90 deg about X, no symmetry: Segment Span is the fin height. Same inputs as Wing Definition.\n(Deriva come un Wing di OpenVSP ruotato di 90 gradi attorno a X, senza simmetria: Segment Span e l'altezza. Stessi ingressi di Wing Definition.)",
            "Draw")
    {
    }

    public VerticalTail_Component(IReader lettore) : base(lettore) { }

    #region Valori propri della deriva

    /// <inheritdoc />
    protected override string NomeIcona => "deriva.png";

    /// <inheritdoc />
    protected override string NomePredefinito => "Vertical Tail";

    /// <inheritdoc />
    protected override bool SimmetricaPredefinita => false;

    /// <inheritdoc />
    protected override double RotazioneXGradi => 90.0;

    #endregion
}
