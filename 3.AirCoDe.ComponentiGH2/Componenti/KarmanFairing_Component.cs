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
            "The smooth fairing between a wing (or tail surface) and the body it enters: tangent to both, longer behind the trailing edge. Trims wing and body and joins everything.\n(Il raccordo morbido fra un'ala, o un piano di coda, e il corpo in cui entra: tangente a tutti e due, piu lungo dietro il bordo d'uscita. Taglia ala e corpo e unisce tutto.)",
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

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Wing", "W",
            "Surfaces of the wing, horizontal tail or fin (Surface output of Wing). The root must be inside the body. A control surface must not reach the root: use a Wing without Control Surfaces there.\n(Superfici dell'ala, del piano orizzontale o della deriva: uscita Surface di Wing. La radice deve stare dentro il corpo. Una superficie mobile non deve arrivare alla radice: in quel caso usa una Wing senza Control Surfaces.)",
            Access.Twig);
        /* 1 */ inputs.AddSurface("Body", "Body",
            "Surface of the body the wing enters: the fuselage, or the fin for a tail mounted on it. A Brep: convert a SubD with Grasshopper first. Length along the Rhino Y axis, nose at minimum Y.\n(Superficie del corpo in cui entra l'ala: la fusoliera, o la deriva per uno stabilizzatore montato su di lei. Un Brep: una SubD va prima convertita con Grasshopper. Lunghezza lungo l'asse Y di Rhino, naso a Y minima.)");
        /* 2 */ inputs.AddNumber("Radius", "R",
            "Optional: size of the fairing around the wing, in metres. If empty, 10% of the chord at the junction.\n(Facoltativo: ampiezza del raccordo attorno all'ala, in metri. Se vuoto, il 10% della corda alla giunzione.)",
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

        RisultatoKarman risultato = CostruttoreKarman.Costruisci(portanti, corpo, raggio, coda, annullamento);
        foreach ((bool errore, string testo) in risultato.Problemi)
        {
            /* Errore solo se non c'e nessun raccordo: con almeno uno il risultato resta utile. */
            if (errore && risultato.Raccordi.Count == 0) diagnostica.Errore("Karman Fairing", testo);
            else diagnostica.Avviso("Karman Fairing", testo);
        }
        if (risultato.Raccordi.Count == 0) return;

        #endregion

        #region Uscite

        Transform inDocumento = UnitaDocumento.DaMetri();
        T NelDocumento<T>(T geometria) where T : GeometryBase
        {
            T copia = (T)geometria.Duplicate();
            copia.Transform(inDocumento);
            return copia;
        }

        MetaData[] metadatiRaccordi = [.. risultato.Raccordi.Select(raccordo => DatiAggiuntivi.Da(
            ("raggio", raccordo.Raggio), ("coda", raccordo.Coda), ("corda", raccordo.Corda)))];

        accesso.SetTwig(0, [.. risultato.Raccordi.Select(raccordo => NelDocumento(raccordo.Superficie))], metadatiRaccordi, null);
        accesso.SetTwig(1, [.. risultato.Uniti.Select(NelDocumento)], null, null);
        accesso.SetTwig(2, [.. risultato.Raccordi.Select(raccordo => NelDocumento(raccordo.Giunzione))], metadatiRaccordi, null);
        accesso.SetTwig(3, [.. risultato.Raccordi.SelectMany(raccordo => new[] { NelDocumento(raccordo.BordoAla), NelDocumento(raccordo.BordoCorpo) })], null, null);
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
