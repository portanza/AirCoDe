using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Posizionamento;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Assistant;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Sposta un gruppo del velivolo (ala, piani di coda, motore...) nel piano di simmetria.
/// </summary>
/// <remarks>
/// Input: il gruppo (qualsiasi dato trasformabile: curve, superfici, mesh, piani, punti,
/// blocchi), X Location verso coda e Z Location verso l'alto, in metri come in OpenVSP
/// e facoltativamente la terna corpo (Body Frame) a cui rendere il gruppo solidale.
/// Output: il gruppo spostato, con la stessa struttura e gli stessi metadati, piu la
/// traslazione usata, da riapplicare ad altri oggetti con il Transform di Grasshopper.
/// Ogni ramo dell'albero in ingresso diventa un ramo in uscita (accesso Twig), cosi un
/// gruppo organizzato in sottogruppi resta organizzato. Gli spostamenti sono pensati per
/// essere esplorati da un ottimizzatore (Galapagos, Anemone...) oltre che a mano.
/// </remarks>
[IoId("e3b6f0a2-5c4d-4f81-9a37-2d8c1b7e6f40")]
public sealed class MoveGroup_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public MoveGroup_Component()
        : base("Move Group",
            "This component moves the shapes connected to Group, for example the fuselage, a wing or an engine, forwards, backwards, up or down. X Location is the shift towards the tail and Z Location the shift upwards, in metres, from where the group is drawn; a negative value goes forwards or down, and the group never moves sideways. A fuselage moved in this way and then connected to Fuselage is in its new place in the calculations too. For a wing or a tail surface only the drawing moves: VSPAERO Polar, OpenVSP Export and Moment Arms keep reading the position given in Root LE Position of Wing Definition, Horizontal Tail and Vertical Tail, and that is the input to change to move it in the calculations too.\n(Questo componente sposta le forme collegate a Group, per esempio la fusoliera, un'ala o un motore, in avanti, all'indietro, in alto o in basso. X Location e lo spostamento verso la coda e Z Location quello verso l'alto, in metri, a partire da dove il gruppo e disegnato; un valore negativo sposta in avanti o in basso. Di lato il gruppo non si muove mai. Una fusoliera spostata cosi e poi collegata a Fuselage sta nel posto nuovo anche nei calcoli. Di un'ala o di un piano di coda si sposta invece solo il disegno: VSPAERO Polar, OpenVSP Export e Moment Arms continuano a leggere la posizione data in Root LE Position di Wing Definition, Horizontal Tail e Vertical Tail: e quell'ingresso che va cambiato per spostarli anche nei calcoli.)",
            "Layout") { }

    public MoveGroup_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "sposta-gruppo.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Group", "G",
            "Geometry of the group to move (curves, surfaces, meshes, planes, points, blocks); each branch is moved as it is.\n(Geometria del gruppo da spostare: curve, superfici, mesh, piani, punti, blocchi; ogni ramo si sposta cosi com'e.)",
            Access.Twig, Requirement.MustExist);
        /* 1 */ inputs.AddNumber("X Location [m]", "X",
            "Longitudinal shift in metres, positive aft (OpenVSP X).\n(Spostamento longitudinale in metri, positivo verso coda, come X di OpenVSP.)").Set(0.0);
        /* 2 */ inputs.AddNumber("Z Location [m]", "Z",
            "Vertical shift in metres, positive up (OpenVSP Z).\n(Spostamento verticale in metri, positivo verso l'alto, come Z di OpenVSP.)").Set(0.0);
        /* 3 */ inputs.AddPlane("Body Frame", "BF",
            "This optional input takes the output Frame of Body Frame, that is the three axes fixed to the aircraft. It is needed only when those axes are drawn tilted, with Datum Angle of Body Frame different from 0: the group turns by the same angle, around the origin of the axes, and stays in line with them. The shift of X Location and Z Location comes first, the rotation comes after. When the axes are not tilted nothing changes. For a wing or a tail surface only the drawing turns, because VSPAERO and the export to OpenVSP do not take this rotation into account; a fuselage turned here and then connected to Fuselage would instead enter the calculations turned, while wing and tail would not.\n(Questo ingresso facoltativo riceve l'uscita Frame di Body Frame, cioe i tre assi fissi al velivolo. Serve solo quando quegli assi sono disegnati inclinati, cioe con Datum Angle di Body Frame diverso da 0: il gruppo ruota dello stesso angolo, attorno all'origine degli assi, restando allineato con loro. Prima si applica lo spostamento di X Location e Z Location, poi la rotazione. Se gli assi non sono inclinati non cambia niente. Di un'ala o di un piano di coda ruota solo il disegno, perche VSPAERO e l'esportazione verso OpenVSP non tengono conto di questa rotazione; una fusoliera ruotata qui e poi collegata a Fuselage entrerebbe invece ruotata nei calcoli, mentre ala e coda no.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Group", "G", "The moved group, same structure and metadata.\n(Il gruppo spostato, stessa struttura e stessi metadati.)", Access.Twig);
        /* 1 */ outputs.AddTransform("Transform", "T",
            "The transform applied (translation, then Body Frame if given), to move other objects the same way.\n(La trasformazione applicata, traslazione e poi terna corpo se collegata, per spostare allo stesso modo altri oggetti.)");
    }

    #endregion

    #region Spostamento del gruppo nel piano di simmetria

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetIPears(0, out IPear[] gruppo)) return;
        if (!accesso.GetItem(1, out double xMetri)) return;
        if (!accesso.GetItem(2, out double zMetri)) return;

        // Prima la posizione nel velivolo (datum orizzontale), poi, se c'e, la terna corpo.
        Transform traslazione = PosizionamentoVelivolo.TraslazioneNelPianoDiSimmetria(xMetri, zMetri);
        if (accesso.GetItem(3, out Plane ternaCorpo))
            traslazione = PosizionamentoVelivolo.SolidaleAllaTernaCorpo(ternaCorpo) * traslazione;

        int nonSpostati = 0;
        IPear[] spostati = new IPear[gruppo.Length];
        for (int i = 0; i < gruppo.Length; i++)
        {
            annullamento.ThrowIfCancellationRequested();
            spostati[i] = Sposta(gruppo[i], traslazione, ref nonSpostati);
        }

        if (nonSpostati > 0)
            diagnostica.Avviso("Elementi non spostati",
                $"{nonSpostati} elementi non sono geometria trasformabile: escono come sono entrati.");

        accesso.SetTwig(0, Garden.ITwigFromPears(spostati));
        accesso.SetItem(1, traslazione);
    }

    #endregion

    #region Trasformazione del singolo elemento

    /// <summary>
    /// Sposta un elemento del gruppo conservando i suoi metadati.
    /// </summary>
    /// <remarks>
    /// Input: elemento (anche nullo), traslazione, contatore degli elementi non trasformabili.
    /// Output: l'elemento spostato. Prima si chiede a Grasshopper (il "type assistant" e
    /// lo stesso meccanismo del suo componente Move: conosce tutti i tipi registrati, punti
    /// e piani compresi); se non lo conosce ma e geometria di Rhino (per esempio un blocco)
    /// si sposta una copia con RhinoCommon. Se nessuna delle due strade funziona l'elemento
    /// passa invariato e viene contato.
    /// </remarks>
    private static IPear Sposta(IPear elemento, Transform traslazione, ref int nonSpostati)
    {
        if (elemento is null) return elemento!;

        if (TypeAssistantServer.Transform(elemento, traslazione, out IPear spostato))
            return spostato;

        if (elemento.Item is GeometryBase geometria)
        {
            GeometryBase copia = geometria.Duplicate();
            if (copia.Transform(traslazione))
                return Garden.IPear(copia, elemento.Meta);
        }

        nonSpostati++;
        return elemento;
    }

    #endregion
}
