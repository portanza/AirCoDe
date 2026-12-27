using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Definizione del piano orizzontale di coda: in OpenVSP e un Wing come l'ala, simmetrico
/// rispetto al piano XZ, posizionato con X/Z Location.
/// </summary>
/// <remarks>
/// Fonte: APITestSuiteVSPAERO.cpp di OpenVSP, dove il piano orizzontale ("Horiz") e un
/// AddGeom("WING") con la sola posizione cambiata. Ingressi e uscite sono quelli di Wing
/// Definition (<see cref="ComponenteDefinizioneSuperficie"/>); l'uscita va a Wing per la
/// geometria e a Moment Arms per bracci e volume di coda.
/// </remarks>
[IoId("f324c393-2aa2-44ee-a94b-6705e68a91a8")]
public sealed class HorizontalTail_Component : ComponenteDefinizioneSuperficie
{
    public HorizontalTail_Component()
        : base(
            "Horizontal Tail",
            "Horizontal tail as an OpenVSP wing (symmetric about XZ): same inputs as Wing Definition. Set its Root LE Position behind the wing.\n(Piano orizzontale di coda come un Wing di OpenVSP, simmetrico rispetto a XZ: stessi ingressi di Wing Definition. Root LE Position dietro l'ala.)",
            "Draw")
    {
    }

    public HorizontalTail_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "coda-orizzontale.png";

    /// <inheritdoc />
    protected override bool PianoDiCoda => true;

    /// <inheritdoc />
    protected override string NomePredefinito => "Horizontal Tail";
}
