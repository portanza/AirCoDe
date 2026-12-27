using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Definizione dell'ala: un Wing di OpenVSP con simmetria XZ e senza rotazione attorno a X.
/// </summary>
/// <remarks>
/// Tutto il lavoro (ingressi, controlli, uscite) sta in <see cref="ComponenteDefinizioneSuperficie"/>,
/// condiviso con Horizontal Tail e Vertical Tail. Qui restano solo l'identita del componente
/// (IoId, invariato: i file .ghz salvati continuano ad aprirsi), il nome e l'icona.
/// </remarks>
[IoId("0b6f2d0e-8f3a-4f61-a1e4-3c2f7d9b5a10")]
public sealed class WingDefinition_Component : ComponenteDefinizioneSuperficie
{
    public WingDefinition_Component()
        : base(
            "Wing Definition",
            "Wing data as OpenVSP wing sections: one list item per segment.\n(Dati dell'ala come le sezioni OpenVSP: un elemento per tratto.)",
            "Draw")
    {
    }

    public WingDefinition_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "legge-alare.png";

    /// <inheritdoc />
    protected override string NomePredefinito => "Wing";
}
