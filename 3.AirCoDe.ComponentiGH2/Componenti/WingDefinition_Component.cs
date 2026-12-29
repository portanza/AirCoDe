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
            "This component describes a wing with numbers: chords, span, sweep, dihedral, twist and airfoils. It draws nothing: its output goes to Wing, which draws the wing in Rhino, and to the VSPAERO components, which do the aerodynamic calculation. From the root to the tip the wing is divided into pieces, called segments: one is enough for a simple wing, more are needed when the shape changes along the span. The number of values written in Segment Span decides how many segments there are. The inputs that describe a segment, such as Tip Chord, Sweep, Dihedral and Tip Twist, take one value for each segment, in order from the root, or a single value that holds for all. With Symmetric on only one half wing is described, and the other is added automatically.\n(Questo componente descrive un'ala con i numeri: corde, apertura, freccia, diedro, svergolamento e profili. Non disegna niente: la sua uscita va a Wing (che disegna l'ala in Rhino) e ai componenti VSPAERO, che fanno il calcolo aerodinamico. Dalla radice alla punta l'ala si divide in pezzi, chiamati tratti: per un'ala semplice ne basta uno, per un'ala che cambia forma lungo l'apertura ne servono di piu. Il numero di valori scritti in Segment Span decide quanti sono i tratti. Gli ingressi che descrivono un tratto, come Tip Chord, Sweep, Dihedral e Tip Twist, vogliono un valore per ogni tratto, in ordine dalla radice, oppure uno solo che vale per tutti. Con Symmetric acceso si descrive solo una semiala; l'altra si aggiunge in automatico.)",
            "Draw")
    {
    }

    public WingDefinition_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "legge-alare.png";

    /// <inheritdoc />
    protected override string NomePredefinito => "Wing";
}
