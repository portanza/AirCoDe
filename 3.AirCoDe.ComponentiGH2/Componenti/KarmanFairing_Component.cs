using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Raccordi;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Raccordo di Karman fra una superficie portante e il corpo su cui si innesta.
/// </summary>
/// <remarks>
/// Input: superfici portanti (ala, stabilizzatore o deriva) e corpo (fusoliera, o la deriva per lo
/// stabilizzatore) come Brep nelle unita del documento; raggio e lunghezza della coda in metri.
/// Output: raccordi, corpo unico con ala e corpo tagliati, linee di giunzione, bordi, diario.
/// L'algoritmo sta in <see cref="CostruttoreKarman"/>: qui c'e solo il cablaggio.
/// </remarks>
[IoId("b7c0a4d2-5e0f-4c1b-9a3e-2f6d81c97e45")]
public sealed class KarmanFairing_Component : ComponenteAirCoDe
{
    #region Identita del componente

    public KarmanFairing_Component()
        : base(
            "Karman Fairing",
            "The smooth fairing between a wing (or tail surface) and the body it enters: tangent to both, longer behind the trailing edge. Trims wing and body and joins everything.\n(Il raccordo morbido fra un'ala (o un piano di coda) e il corpo in cui entra: tangente a tutti e due, piu lungo dietro il bordo d'uscita. Taglia ala e corpo e unisce tutto.)",
            "Draw")
    {
        // Il calcolo lavora su copie e non tocca stato condiviso.
        Threading = ThreadingState.MultiThreaded;
    }

    public KarmanFairing_Component(IReader lettore) : base(lettore)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "raccordo-karman.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Raccordi, 5)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Wing", "W",
            "Surfaces of the wing, horizontal tail or fin (Surfaces output of Wing). The root must be inside the body. A control surface must not reach the root: use a Wing without Control Surfaces there.\n(Superfici dell'ala, del piano orizzontale o della deriva: uscita Surfaces di Wing. La radice deve stare dentro il corpo. Una superficie mobile non deve arrivare alla radice: in quel caso serve una Wing senza Control Surfaces.)",
            Access.Twig);
        /* 1 */ inputs.AddSurface("Body", "Body",
            "Surface of the body the wing enters: the fuselage, or the fin for a tail mounted on it. A Brep: convert a SubD with Grasshopper first. Length along the Rhino Y axis, nose at minimum Y.\n(Superficie del corpo in cui entra l'ala: la fusoliera, o la deriva per uno stabilizzatore montato su di lei. Un Brep: una SubD va prima convertita con Grasshopper. Lunghezza lungo l'asse Y di Rhino, naso a Y minima.)");
        /* 2 */ inputs.AddNumber("Radius", "R",
            "Optional: size of the fairing on the body, around the wing, in metres. If empty, 10% of the chord at the junction. On the wing the fairing ends at the first rib, at Root Station of Wing Definition; with Root Station 0 it ends at this distance too.\n(Facoltativo: ampiezza del raccordo sul corpo, attorno all'ala, in metri. Se vuoto, il 10% della corda alla giunzione. Sull'ala il raccordo finisce alla prima centina, a Root Station di Wing Definition; con Root Station 0 finisce anche li a questa distanza.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddNumber("Tail Length", "Tail",
            "Optional: length of the fairing behind the trailing edge, in metres. If empty, 2.5 times Radius, shorter where the body ends.\n(Facoltativo: lunghezza del raccordo dietro il bordo d'uscita, in metri. Se vuoto, 2,5 volte Radius, meno dove il corpo finisce.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Fairings", "Fair", "The fairings, one per junction.\n(I raccordi, uno per giunzione.)", Access.Twig);
        /* 1 */ outputs.AddSurface("Joined", "Join",
            "Wing, fairings and body trimmed and joined in one Brep.\n(Ala, raccordi e corpo tagliati e uniti in un solo Brep.)", Access.Twig);
        /* 2 */ outputs.AddCurve("Junctions", "Jun",
            "Lines where the wing meets the body, before the fairing.\n(Linee in cui l'ala incontra il corpo, prima del raccordo.)", Access.Twig);
        /* 3 */ outputs.AddCurve("Edges", "Edge",
            "Edges of every fairing: on the wing, then on the body.\n(Bordi di ogni raccordo: sull'ala, poi sul corpo.)", Access.Twig);
        /* 4 */ outputs.AddText("Log", "Log",
            "Radius, tail length and largest gap of each fairing.\n(Raggio, coda e scarto massimo di ogni raccordo.)", Access.Twig);
        /* 5 */ outputs.AddGeneric("Fairing Data", "Data",
            "For Fairing Data of Wood Fuselage Structure (in AirCoDe Pro): the frames follow the fairing.\n(Per Fairing Data di Wood Fuselage Structure (in AirCoDe Pro): le ordinate seguono il raccordo.)");
        /* 6 */ outputs.AddSurface("Trimmed Wing", "Trim",
            "The wing, or the fin, without the part under the fairing: it ends where the fairing starts, tangent to it. A surface without fairing comes out whole. For a wing: to Wing Surfaces of Bake Aircraft. For the fin: to Fairings of Canopy, which fuses fuselage, fairing and fin in one surface.\n(L'ala, o la deriva, senza la parte sotto il raccordo: finisce dove il raccordo comincia, tangente a lui. Una superficie senza raccordo esce intera. Per un'ala: a Wing Surfaces di Bake Aircraft. Per la deriva: a Fairings di Canopy, che fonde fusoliera, raccordo e deriva in una superficie sola.)", Access.Twig);
    }

    #endregion

    #region Costruzione dei raccordi

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        if (!accesso.GetIPears(0, out IPear[] ingressiAla) || ingressiAla is null) return;
        if (!accesso.GetIPear(1, out IPear ingressoCorpo)) return;

        Brep?[] lette = [.. ingressiAla.Select(dato => SuperficiInIngresso.ComeBrep(dato?.Item))];
        Brep[] portanti = [.. lette.Where(superficie => superficie is not null).Select(superficie => superficie!)];
        Brep? corpo = SuperficiInIngresso.ComeBrep(ingressoCorpo?.Item);
        if (portanti.Length == 0 || corpo is null)
        {
            diagnostica.Errore(corpo is null ? "Body" : "Wing", "Serve una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
            return;
        }
        if (portanti.Length < lette.Length)
            diagnostica.Avviso("Wing", $"{lette.Length - portanti.Length} elementi non sono superfici e sono stati ignorati.");

        if (!LeggiMisura(accesso, 2, "Radius", diagnostica, out double? raggio)) return;
        if (!LeggiMisura(accesso, 3, "Tail Length", diagnostica, out double? coda)) return;

        #endregion

        #region Calcolo in metri

        Transform inMetri = UnitaDocumento.AMetri();
        foreach (Brep portante in portanti)
            portante.Transform(inMetri);
        corpo.Transform(inMetri);

        PortanteKarman[] definite = [.. ingressiAla.Zip(lette).Where(coppia => coppia.Second is not null)
            .Select(coppia => MetadatiRadice.Leggi(coppia.First?.Meta, coppia.Second!))];
        RisultatoKarman risultato = CostruttoreKarman.Costruisci(definite, corpo, raggio, coda, annullamento);
        foreach ((bool errore, string testo) in risultato.Problemi)
        {
            /* Errore solo se non c'e nessun raccordo: con almeno uno il risultato resta utile. */
            if (errore && risultato.Raccordi.Count == 0) diagnostica.Errore("Karman Fairing", testo);
            else diagnostica.Avviso("Karman Fairing", testo);
        }
        if (risultato.Raccordi.Count == 0) return;

        IReadOnlyList<Brep> tagliate = CostruttoreKarman.Tagliate(portanti, risultato.Raccordi, out int intere);
        if (intere > 0)
            diagnostica.Avviso("Trimmed Wing", $"Superfici che escono intere, fin dentro il corpo: {intere}. Il loro raccordo manca, o il taglio non e riuscito.");

        #endregion

        #region Uscite

        Transform inDocumento = UnitaDocumento.DaMetri();

        MetaData[] metadatiRaccordi = [.. risultato.Raccordi.Select(raccordo => DatiAggiuntivi.Da(
            ("raggio", raccordo.Raggio), ("coda", raccordo.Coda), ("corda", raccordo.Corda)))];

        accesso.SetTwig(0, [.. risultato.Raccordi.Select(raccordo => raccordo.Superficie.CopiaTrasformata(inDocumento))], metadatiRaccordi, null);
        accesso.SetTwig(1, [.. risultato.Uniti.Select(unito => unito.CopiaTrasformata(inDocumento))], null, null);
        accesso.SetTwig(6, [.. tagliate.Select(superficie => superficie.CopiaTrasformata(inDocumento))], null, null);
        accesso.SetTwig(2, [.. risultato.Raccordi.Select(raccordo => raccordo.Giunzione.CopiaTrasformata(inDocumento))], metadatiRaccordi, null);
        accesso.SetTwig(3, [.. risultato.Raccordi.SelectMany(raccordo => new[] { raccordo.BordoAla.CopiaTrasformata(inDocumento), raccordo.BordoCorpo.CopiaTrasformata(inDocumento) })], null, null);
        accesso.SetItem(5, new RaccordiPerOrdinate([.. risultato.Raccordi.Select(raccordo => new RaccordoPerOrdinate(raccordo.Superficie, portanti[raccordo.IndicePortante]))]));
        accesso.SetTwig(4, [.. risultato.Raccordi.Select((raccordo, i) =>
                $"Fairing {i + 1}: chord {raccordo.Corda:0.000} m, radius {raccordo.Raggio:0.000} m, tail {raccordo.Coda:0.000} m, max gap wing {raccordo.ScartoAla * 1000.0:0.00} mm, body {raccordo.ScartoCorpo * 1000.0:0.00} mm"),
            .. risultato.Uniti.Select(unito => unito.IsSolid ? "Joined: closed solid." : "Joined: open surface.")], null, null);

        #endregion
    }

    #endregion

    #region Lettura delle misure facoltative

    /// <summary>Misura facoltativa in metri: null se manca; falso, con errore, se non e positiva.</summary>
    private static bool LeggiMisura(IDataAccess accesso, int indice, string nome, IDiagnostica diagnostica, out double? misura)
    {
        misura = accesso.GetItem(indice, out double letta) ? letta : null;
        if (misura is null or > 0.0) return true;
        diagnostica.Errore(nome, "La misura deve essere positiva.");
        return false;
    }

    #endregion
}
