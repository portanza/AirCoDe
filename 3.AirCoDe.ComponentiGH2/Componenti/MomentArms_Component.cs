using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Equilibrio;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Quote 3D dei bracci di ala e piani di coda rispetto al punto di riferimento dei momenti,
/// con i valori numerici dei bracci e i coefficienti di volume di coda.
/// </summary>
/// <remarks>
/// Input: le definizioni di ala, piano orizzontale e deriva (uscite di Wing Definition,
/// Horizontal Tail, Vertical Tail) e, se c'e, il baricentro.
/// Output: la quotatura da vedere in Rhino (linee di quota, richiami, frecce, testi) e i numeri
/// che servono per scrivere l'equilibrio dei momenti attorno al riferimento.
///
/// Ogni braccio va dal riferimento al centro aerodinamico stimato della superficie (quarto
/// della sua MAC). Senza baricentro il riferimento e il centro aerodinamico dell'ala (scelta
/// di Luca, 21 dic 2026). Le quote sono nel piano di simmetria:
///   - longitudinali (l) lungo l'asse X del velivolo, sotto il velivolo per ala e piano
///     orizzontale, sopra per la deriva, cosi non si sovrappongono;
///   - verticali (h) lungo Z, dietro la coda, una dopo l'altra.
/// La distanza si misura dalla sagoma del velivolo (<see cref="Ingombro"/>), non dal riferimento: le quote restano fuori.
/// Il calcolo e nel dominio (<see cref="BracciMomento"/>), il disegno in
/// <see cref="GeometriaQuote"/>: qui si legge, si chiama e si scrive.
/// </remarks>
[IoId("ec33adeb-90a0-4595-bc9d-307595d56024")]
public sealed class MomentArms_Component : ComponenteAirCoDe
{
    #region Identita del componente

    public MomentArms_Component()
        : base(
            "Moment Arms",
            "3D dimensions of the wing and tail moment arms about the CG (or the wing aerodynamic centre if no CG), with arm values and tail volume coefficients.\n(Quote 3D dei bracci di ala e piani di coda rispetto al baricentro, o al centro aerodinamico dell'ala se manca, con i valori dei bracci e i coefficienti di volume di coda.)",
            "Layout")
    {
    }

    public MomentArms_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "bracci-momento.png";

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(6, Voci.Fusoliera)];

    #endregion

    #region Colori delle quote

    /* Uno per superficie, cosi si capisce a colpo d'occhio di chi e la quota. */
    /* Quote nere, come nel disegno tecnico (scelta dell'utente): si distinguono dal pedice W, H, V. */
    private static readonly Eto.Drawing.Color ColoreAla = Eto.Drawing.Colors.Black;
    private static readonly Eto.Drawing.Color ColoreOrizzontale = Eto.Drawing.Colors.Black;
    private static readonly Eto.Drawing.Color ColoreDeriva = Eto.Drawing.Colors.Black;
    private static readonly Eto.Drawing.Color ColoreRiferimento = Eto.Drawing.Colors.Black;

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing", "W",
            "Wing Definition output of the wing.\n(Uscita di Wing Definition dell'ala.)");
        /* 1 */ inputs.AddGeneric("Horizontal Tail", "HT",
            "Optional: Horizontal Tail output.\n(Facoltativo: uscita di Horizontal Tail.)", Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddGeneric("Vertical Tail", "VT",
            "Optional: Vertical Tail output.\n(Facoltativo: uscita di Vertical Tail.)", Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddPoint("Centre of Gravity", "CG",
            "Optional: CG point in the Rhino document (same point as the Wind Frame Origin). If empty, the wing aerodynamic centre (quarter MAC) is the reference.\n(Facoltativo: baricentro, punto del documento Rhino, lo stesso dell'Origin del Wind Frame. Se vuoto, il riferimento e il centro aerodinamico dell'ala, quarto della MAC.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Dimension Offset [m]", "Off",
            "Distance in metres between the aircraft outline (below, above, behind the tail) and the dimension lines, and between one line and the next.\n(Distanza in metri fra la sagoma del velivolo (sotto, sopra e dietro la coda) e le linee di quota, come pure fra una linea e la successiva.)").Set(0.5);
        /* 5 */ inputs.AddNumber("Arrow Size", "Tip",
            "Optional: length of the arrow heads (cones) in metres, as Arrow Size of the frames; the cone radius is one third of it. If empty, one tenth of the wing root chord. On a short dimension the arrows stay outside and point inwards.\n(Facoltativo: lunghezza delle punte delle frecce, i coni, in metri, come Arrow Size delle terne; il raggio e un terzo. Se vuoto, un decimo della corda di radice dell'ala. Su una quota corta le frecce stanno fuori e puntano verso l'interno.)",
            Access.Item, Requirement.MayBeMissing);
        /* 6 */ inputs.AddGeneric("Fuselage", "Fus",
            "Optional: Fuselage output, so the dimensions stay outside it too. It does not change the arms.\n(Facoltativo: uscita Fuselage, cosi le quote restano fuori anche dalla fusoliera. I bracci non cambiano.)", Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    internal override IReadOnlyList<int> UsciteEtichette => [5];

    /// <inheritdoc />
    internal override TipoEtichetta TipoEtichette(int uscita) => TipoEtichetta.Quote;

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        #region Disegno

        /* 0 */ outputs.AddPoint("Reference Point", "Ref", "Reference point of the moments, in the document.\n(Punto di riferimento dei momenti, nel documento.)");
        /* 1 */ outputs.AddPoint("Aerodynamic Centres", "AC", "Aerodynamic centres (quarter MAC) of wing, horizontal tail, vertical tail.\n(Centri aerodinamici, quarto della MAC, di ala, piano orizzontale, deriva.)", Access.Twig);
        /* 2 */ outputs.AddCurve("Dimension Lines", "Dim", "Dimension lines, coloured per surface.\n(Linee di quota, colorate per superficie.)", Access.Twig);
        /* 3 */ outputs.AddCurve("Extension Lines", "Ext", "Extension lines from the measured points.\n(Linee di richiamo dai punti misurati.)", Access.Twig);
        /* 4 */ outputs.AddMesh("Arrow Heads", "Tip", "Arrow heads of the dimension lines.\n(Frecce delle linee di quota.)", Access.Twig);
        /* 5 */ outputs.AddDot("Labels", "Lbl", "Dimension values and reference name.\n(Valori delle quote e nome del riferimento.)", Access.Twig);

        #endregion

        #region Numeri (metri, assi OpenVSP: l positivo verso coda, h positivo verso l'alto)

        /* 6  */ outputs.AddNumber("Wing Arm [m]", "lW", "x_ac wing - x_ref, positive aft: arm of the wing lift.\n(x_ac ala - x_rif, positivo verso coda: braccio della portanza dell'ala.)");
        /* 7  */ outputs.AddNumber("Wing Height [m]", "hW", "z_ac wing - z_ref, positive up: arm of the wing drag.\n(z_ac ala - z_rif, positivo in alto: braccio della resistenza dell'ala.)");
        /* 8  */ outputs.AddNumber("Horizontal Tail Arm [m]", "lH", "x_ac tail - x_ref, positive aft.\n(x_ac coda - x_rif, positivo verso coda.)");
        /* 9  */ outputs.AddNumber("Horizontal Tail Height [m]", "hH", "z_ac tail - z_ref, positive up.\n(z_ac coda - z_rif, positivo in alto.)");
        /* 10 */ outputs.AddNumber("Vertical Tail Arm [m]", "lV", "x_ac fin - x_ref, positive aft: yaw arm of the fin.\n(x_ac deriva - x_rif, positivo verso coda: braccio d'imbardata della deriva.)");
        /* 11 */ outputs.AddNumber("Vertical Tail Height [m]", "hV", "z_ac fin - z_ref, positive up: roll arm of the fin side force.\n(z_ac deriva - z_rif, positivo in alto: braccio di rollio della forza laterale della deriva.)");
        /* 12 */ outputs.AddNumber("Horizontal Tail Volume", "cHT", "This number, without unit, compares the horizontal tail with the wing, and takes into account both how large the tail is and how far back it sits. To obtain it, the area of the tail is multiplied by its distance from the wing, the area of the wing is multiplied by its mean aerodynamic chord, which is an average of its chords, and the first result is divided by the second. It grows with a larger tail or with one further back: a higher number means a tail that acts more strongly on pitch, that is on the nose going up and down. The distance is measured along the aircraft between two points, one on the wing and one on the tail, each at one quarter of the mean aerodynamic chord: so the number does not change when the centre of gravity moves. In the book by Raymer on aircraft design it is called tail volume coefficient.\n(Questo numero, senza unita, confronta il piano orizzontale con l'ala e tiene conto sia di quanto il piano e grande sia di quanto e arretrato. Per ottenerlo si moltiplica la superficie del piano per la sua distanza dall'ala, si moltiplica la superficie dell'ala per la sua corda media aerodinamica (una media delle sue corde); poi si divide il primo risultato per il secondo. Cresce con un piano piu grande o piu arretrato: un numero piu alto vuol dire un piano che agisce con piu forza sul beccheggio, cioe sul muso che sale e scende. La distanza si misura lungo il velivolo fra due punti, uno sull'ala e uno sul piano, ognuno a un quarto della corda media aerodinamica: quindi il numero non cambia quando si sposta il baricentro. Nel libro di Raymer sul progetto dei velivoli si chiama tail volume coefficient, cioe coefficiente di volume di coda.)");
        /* 13 */ outputs.AddNumber("Vertical Tail Volume", "cVT", "This number, without unit, compares the fin with the wing, and takes into account both how large the fin is and how far back it sits. To obtain it, the area of the fin is multiplied by its distance from the wing, the area of the wing is multiplied by its span, and the first result is divided by the second. It grows with a larger fin or with one further back: a higher number means a fin that acts more strongly on yaw, that is on the nose turning left and right. The distance is measured along the aircraft between two points, one on the wing and one on the fin, each at one quarter of the mean aerodynamic chord, which is an average of the chords: so the number does not change when the centre of gravity moves. In the book by Raymer on aircraft design it is called tail volume coefficient.\n(Questo numero, senza unita, confronta la deriva con l'ala e tiene conto sia di quanto la deriva e grande sia di quanto e arretrata. Per ottenerlo si moltiplica la superficie della deriva per la sua distanza dall'ala, si moltiplica la superficie dell'ala per la sua apertura; poi si divide il primo risultato per il secondo. Cresce con una deriva piu grande o piu arretrata: un numero piu alto vuol dire una deriva che agisce con piu forza sull'imbardata, cioe sul muso che gira a destra e a sinistra. La distanza si misura lungo il velivolo fra due punti, uno sull'ala e uno sulla deriva, ognuno a un quarto della corda media aerodinamica, che e una media delle corde: quindi il numero non cambia quando si sposta il baricentro. Nel libro di Raymer sul progetto dei velivoli si chiama tail volume coefficient, cioe coefficiente di volume di coda.)");

        #endregion
    }

    #endregion

    #region Calcolo dei bracci e disegno delle quote

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        if (!LeggiSuperficie(accesso, 0, "Wing", diagnostica, out DefinizioneAla? ala) || ala is null)
            return;
        if (!LeggiSuperficie(accesso, 1, "Horizontal Tail", diagnostica, out DefinizioneAla? orizzontale))
            return;
        if (!LeggiSuperficie(accesso, 2, "Vertical Tail", diagnostica, out DefinizioneAla? deriva))
            return;

        double unMetro = UnitaDocumento.UnMetro();

        /* Il baricentro e un punto del documento: si porta in metri e negli assi OpenVSP, come
           fa il Wind Frame con la sua origine (polo dei momenti di VSPAERO). */
        Aeronautica.Geometria.Punto3D? baricentro = accesso.GetItem(3, out Point3d puntoBaricentro)
            ? TerneVelivolo.DaRhinoAVsp(new Aeronautica.Geometria.Punto3D(
                puntoBaricentro.X / unMetro, puntoBaricentro.Y / unMetro, puntoBaricentro.Z / unMetro))
            : null;

        accesso.GetItem(4, out double scostamentoMetri);
        if (!(scostamentoMetri > 0.0))
        {
            diagnostica.Avviso("Dimension Offset", "Lo scostamento delle quote deve essere positivo: uso 0.5 m.");
            scostamentoMetri = 0.5;
        }

        DefinizioneFusoliera? fusoliera = null;
        if (LeggiOAscolta(accesso, 6, diagnostica, out object datoFusoliera))
        {
            fusoliera = datoFusoliera as DefinizioneFusoliera;
            if (fusoliera is null)
                diagnostica.Avviso("Fuselage", "Collega l'uscita Fuselage del componente Fuselage: per ora le quote non ne tengono conto.");
        }

        /* Coni: un decimo della corda di radice dell'ala, salvo valore dato. */
        double puntaMetri = ala.CordaRadice / 10.0;
        if (accesso.GetItem(5, out double puntaLetta))
        {
            if (puntaLetta > 0.0)
                puntaMetri = puntaLetta;
            else
                diagnostica.Avviso("Arrow Size", "La lunghezza delle punte deve essere positiva: uso quella predefinita.");
        }

        #endregion

        #region Calcolo (dominio, metri, assi OpenVSP)

        BracciMomento bracci = BracciMomento.Calcola(ala, orizzontale, deriva, baricentro);
        Ingombro ingombro = Ingombro.Di(new[] { ala, orizzontale, deriva }.OfType<DefinizioneAla>(), fusoliera);

        #endregion

        #region Disegno (unita del documento, assi Rhino)

        Point3d riferimento = NelDocumento(bracci.Riferimento, unMetro);
        double scostamento = scostamentoMetri * unMetro;
        double punta = puntaMetri * unMetro;
        double tolleranza = 1e-6 * unMetro;

        /* Asse longitudinale (X OpenVSP, verso coda) = +Y di Rhino; verticale = +Z di Rhino. */
        Vector3d longitudinale = Vector3d.YAxis;
        Vector3d verticale = Vector3d.ZAxis;

        List<(Quota Quota, Eto.Drawing.Color Colore)> quote = [];

        /* Posti gia presi sotto, sopra e dietro: una quota nulla non si disegna e non occupa il suo. */
        int sotto = 0, inAlto = 0, dietro = 0;
        void AggiungiQuote(BraccioSuperficie braccio, string pedice, bool sopra, Eto.Drawing.Color colore)
        {
            int livello = (sopra ? inAlto : sotto) + 1, posizioneDietro = dietro + 1;
            Point3d fuoco = NelDocumento(braccio.CentroAerodinamico, unMetro);

            /* Quota longitudinale: sotto (o sopra) la sagoma, a "livello" scostamenti. Il baricentro puo stare fuori dalla sagoma. */
            double dislivello = Math.Max(0.0, sopra ? ingombro.ZMassimo * unMetro - riferimento.Z : riferimento.Z - ingombro.ZMinimo * unMetro);
            Quota? quotaLongitudinale = GeometriaQuote.Lineare(riferimento, fuoco, longitudinale, sopra ? verticale : -verticale,
                dislivello + livello * scostamento, FormattableString.Invariant($"l_{pedice} = {braccio.BraccioLongitudinale:0.000} m"), tolleranza, punta);

            /* Quota verticale: dietro la coda, una posizione per superficie. */
            double distanzaCoda = Math.Max(0.0, ingombro.XMassimo * unMetro - riferimento.Y);
            Quota? quotaVerticale = GeometriaQuote.Lineare(riferimento, fuoco, verticale, longitudinale,
                distanzaCoda + posizioneDietro * scostamento, FormattableString.Invariant($"h_{pedice} = {braccio.BraccioVerticale:0.000} m"), tolleranza, punta);

            if (quotaLongitudinale is not null)
            {
                quote.Add((quotaLongitudinale, colore));
                if (sopra) inAlto++; else sotto++;
            }
            if (quotaVerticale is not null)
            {
                quote.Add((quotaVerticale, colore));
                dietro++;
            }
        }

        AggiungiQuote(bracci.Ala, "W", false, ColoreAla);
        if (bracci.PianoOrizzontale is not null) AggiungiQuote(bracci.PianoOrizzontale, "H", false, ColoreOrizzontale);
        if (bracci.Deriva is not null) AggiungiQuote(bracci.Deriva, "V", true, ColoreDeriva);

        string nomeRiferimento = bracci.RiferimentoSulCentroAerodinamicoAla ? "Ref = AC wing" : "CG";
        TextDot etichettaRiferimento = GeometriaTerne.Etichetta(nomeRiferimento, riferimento - verticale * (0.5 * scostamento));

        MetaData Colore(Eto.Drawing.Color colore) => MetaData.Empty.Add(StandardNames.Display.Colour, colore);

        Point3d[] fuochi =
        [
            NelDocumento(bracci.Ala.CentroAerodinamico, unMetro),
            .. bracci.PianoOrizzontale is null ? [] : new[] { NelDocumento(bracci.PianoOrizzontale.CentroAerodinamico, unMetro) },
            .. bracci.Deriva is null ? [] : new[] { NelDocumento(bracci.Deriva.CentroAerodinamico, unMetro) },
        ];

        Curve[] lineeQuota = [.. quote.Select(voce => (Curve)new LineCurve(voce.Quota.LineaQuota))];
        MetaData[] metadatiQuota = [.. quote.Select(voce => Colore(voce.Colore))];

        List<Curve> richiami = [];
        List<MetaData> metadatiRichiami = [];
        List<Mesh> frecce = [];
        List<MetaData> metadatiFrecce = [];
        foreach ((Quota quota, Eto.Drawing.Color colore) in quote)
        {
            richiami.AddRange(quota.LineeRichiamo.Select(linea => (Curve)new LineCurve(linea)));
            metadatiRichiami.AddRange(DatiAggiuntivi.Ripeti(quota.LineeRichiamo.Length, Colore(colore)));
            frecce.AddRange(quota.Frecce);
            metadatiFrecce.AddRange(DatiAggiuntivi.Ripeti(quota.Frecce.Length, Colore(colore)));
        }

        TextDot[] etichette = [.. quote.Select(voce => voce.Quota.Testo), etichettaRiferimento];
        MetaData[] metadatiEtichette = [.. metadatiQuota, Colore(ColoreRiferimento)];

        accesso.SetItem(0, riferimento);
        accesso.SetTwig(1, fuochi, null, null);
        accesso.SetTwig(2, lineeQuota, metadatiQuota, null);
        accesso.SetTwig(3, [.. richiami], [.. metadatiRichiami], null);
        accesso.SetTwig(4, [.. frecce], [.. metadatiFrecce], null);
        Etichette.Scrivi(accesso, 5, etichette, metadatiEtichette);

        #endregion

        #region Numeri

        accesso.SetItem(6, bracci.Ala.BraccioLongitudinale);
        accesso.SetItem(7, bracci.Ala.BraccioVerticale);
        if (bracci.PianoOrizzontale is not null)
        {
            accesso.SetItem(8, bracci.PianoOrizzontale.BraccioLongitudinale);
            accesso.SetItem(9, bracci.PianoOrizzontale.BraccioVerticale);
            accesso.SetItem(12, bracci.VolumeCodaOrizzontale!.Value);
        }
        if (bracci.Deriva is not null)
        {
            accesso.SetItem(10, bracci.Deriva.BraccioLongitudinale);
            accesso.SetItem(11, bracci.Deriva.BraccioVerticale);
            accesso.SetItem(13, bracci.VolumeCodaVerticale!.Value);
        }

        #endregion
    }

    #endregion

    #region Lettura delle superfici e passaggio al documento

    /// <summary>
    /// Legge una superficie da un ingresso generico e ne controlla la validita.
    /// </summary>
    /// <remarks>
    /// Input: indice e nome dell'ingresso. Output: la definizione (null se l'ingresso e vuoto);
    /// false con errore se il dato non e una superficie o non e valida.
    /// </remarks>
    private static bool LeggiSuperficie(IDataAccess accesso, int indice, string nome, IDiagnostica diagnostica, out DefinizioneAla? definizione)
    {
        definizione = null;
        if (!accesso.GetItem(indice, out object dato))
            return true;

        if (!AlaConProfili.Prova(dato, out AlaConProfili superficie))
        {
            diagnostica.Errore(nome, $"L'ingresso {nome} non e una definizione di superficie: collega Wing Definition, Horizontal Tail o Vertical Tail.");
            return false;
        }

        IReadOnlyList<string> problemi = superficie.Definizione.Valida();
        foreach (string problema in problemi)
            diagnostica.Errore(nome, problema);

        definizione = superficie.Definizione;
        return problemi.Count == 0;
    }

    /// <summary>Punto del dominio (metri, assi OpenVSP) come punto del documento (unita del documento, assi Rhino).</summary>
    private static Point3d NelDocumento(Aeronautica.Geometria.Punto3D puntoVsp, double unMetro)
        => CostruttoreAla.PuntoRhino(puntoVsp) * unMetro;

    #endregion
}
