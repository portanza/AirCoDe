using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Colloca i profili sulle sezioni dell'ala: i dati vengono da Wing Definition, le curve
/// da Airfoil From File. Le superfici di dettaglio si costruiscono a valle (loft, raccordi).
/// </summary>
/// <remarks>
/// Input: definizione dell'ala, curve dei profili con le loro linee di corda, superficie si/no.
/// Output: profili collocati (semiala destra e sinistra), piani di sezione, corde, bordi
/// d'entrata e d'uscita, superficie di controllo facoltativa. Gli algoritmi stanno in
/// <see cref="CalcolatoreSezioniAla"/> (dove vanno le sezioni) e <see cref="CostruttoreAla"/>
/// (come ci si portano le curve): qui c'e solo il cablaggio.
/// </remarks>
[IoId("6d1c0f7a-2b8e-4c55-9e0d-8a4b1f3c7e21")]
public sealed class Wing_Component : ComponenteAirCoDe
{
    public Wing_Component()
        : base(
            "Wing",
            "Places the airfoil curves on the wing sections, ready for your own lofts.\n(Colloca le curve dei profili sulle sezioni dell'ala, pronte per i propri loft.)",
            "Draw")
    {
        // La costruzione e deterministica e non tocca stato condiviso.
        Threading = ThreadingState.MultiThreaded;
    }

    public Wing_Component(IReader reader) : base(reader)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition or OpenVSP Import.\n(Dati dell'ala da Wing Definition o OpenVSP Import.)");
        /* 1 */ inputs.AddCurve("Airfoil Curves", "Crv",
            "Airfoil curves (Airfoil From File, Rebuilt Curve), in document units; their size does not matter, each is scaled to the section chord. 1 for all sections, or root + one per panel.\n(Curve dei profili, nelle unita del documento; la dimensione non conta, ognuna e scalata sulla corda della sezione. 1 per tutte le sezioni, oppure radice + una per pannello.)",
            Access.Twig);
        /* 2 */ inputs.AddCurve("Chord Lines", "Chord",
            "Chord line of each airfoil curve, LE to TE (Airfoil From File, Chord Line).\n(Linea di corda di ogni curva, dal LE al TE.)",
            Access.Twig);
        /* 3 */ inputs.AddBoolean("Build Surface", "Srf",
            "Also build a straight (ruled) loft between the sections, as a check.\n(Costruisce anche un loft rigato fra le sezioni, come controllo.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddCurve("Sections", "Sec", "Airfoil curves placed on the right wing sections, root to tip.\n(Profili collocati sulle sezioni della semiala destra, dalla radice.)", Access.Twig);
        /* 1 */ outputs.AddCurve("Mirrored Sections", "SecM", "Same sections on the left wing; empty if not symmetric.\n(Le stesse sezioni sulla semiala sinistra; vuoto se non simmetrica.)", Access.Twig);
        /* 2 */ outputs.AddPlane("Section Planes", "Pln", "Section planes: origin at LE, X along the chord, Y towards the upper surface.\n(Piani di sezione: origine nel LE, X lungo la corda, Y verso l'estradosso.)", Access.Twig);
        /* 3 */ outputs.AddLine("Chords", "C", "Chord line of each section.\n(Corda di ogni sezione.)", Access.Twig);
        /* 4 */ outputs.AddCurve("Leading Edge", "LE", "Leading edge of the right wing (straight on each panel).\n(Bordo d'entrata della semiala destra.)");
        /* 5 */ outputs.AddCurve("Trailing Edge", "TE", "Trailing edge of the right wing.\n(Bordo d'uscita della semiala destra.)");
        /* 6 */ outputs.AddSurface("Check Surface", "Srf", "Ruled loft between the sections, only if Build Surface is on.\n(Loft rigato fra le sezioni, solo con Build Surface attivo.)", Access.Twig);
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out object dato)) return;
        if (dato is not DefinizioneAla ala)
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition o OpenVSP Import.");
            return;
        }

        if (!accesso.GetItemArray(1, out Curve[] profili)) return;
        if (!accesso.GetItemArray(2, out Curve[] curveCorda)) return;
        accesso.GetItem(3, out bool costruisciSuperficie);

        /*
         * Unita: la definizione e in metri, le curve arrivano nelle unita del documento.
         * Si porta tutto in metri, si costruisce, e il risultato si riporta nel documento.
         */
        double unMetro = UnitaDocumento.UnMetro();
        Transform aMetri = UnitaDocumento.AMetri();

        Curve[] profiliMetri = [.. profili.Select(curva =>
        {
            Curve copia = curva.DuplicateCurve();
            copia.Transform(aMetri);
            return copia;
        })];

        /* Le linee di corda arrivano come curve: servono come segmenti dal LE al TE. */
        Line[] lineeCorda = [.. curveCorda.Select(curva => new Line(curva.PointAtStart / unMetro, curva.PointAtEnd / unMetro))];

        accesso.GetTolerance(out double tolleranza, out _);

        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala);
        RisultatoAla? risultatoMetri = CostruttoreAla.Costruisci(
            sezioni, profiliMetri, lineeCorda, ala.Simmetrica, costruisciSuperficie, tolleranza / unMetro, diagnostica);

        if (risultatoMetri is null)
            return;

        RisultatoAla risultato = CostruttoreAla.Trasforma(risultatoMetri, UnitaDocumento.DaMetri());

        // Ogni sezione porta con se i propri dati: si leggono dalla geometria senza ricablare liste.
        MetaData[] perSezione =
        [
            .. sezioni.Select(sezione => DatiAggiuntivi.Da(
                ("sezione", sezione.Indice),
                ("corda", sezione.Corda),
                ("twist", sezione.TwistGradi),
                ("profilo", sezione.Profilo)))
        ];

        accesso.SetTwig(0, [.. risultato.ProfiliDestra], perSezione, null);
        accesso.SetTwig(1, [.. risultato.ProfiliSinistra], risultato.ProfiliSinistra.Count == 0 ? [] : perSezione, null);
        accesso.SetTwig(2, [.. risultato.PianiSezione], perSezione, null);
        accesso.SetTwig(3, [.. risultato.Corde], perSezione, null);
        accesso.SetItem(4, risultato.BordoEntrata);
        accesso.SetItem(5, risultato.BordoUscita);
        accesso.SetTwig(6, [.. risultato.Superfici], null, null);
    }
}
