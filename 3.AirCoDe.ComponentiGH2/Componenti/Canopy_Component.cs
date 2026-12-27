using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Documento;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Raccordi;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// La capottina: il vetro ritagliato dalla fusoliera con una curva disegnata in vista laterale.
/// </summary>
/// <remarks>
/// Input: superficie della fusoliera, la stessa di Fuselage; curva del taglio; raccordi di Karman, se ci sono. Output: vetro,
/// fusoliera senza vetro, bordo del taglio, area del vetro, raccordi senza la parte che sta nell'apertura.
/// Il taglio lo fa <see cref="CostruttoreCapottina"/>.
/// Serve al disegno e alla struttura: per l'aerodinamica la fusoliera resta intera, quindi a Fuselage va Body com'era.
/// </remarks>
[IoId("d1f0b7a2-93c4-4e58-a6d7-2b8c41e95f30")]
public sealed class Canopy_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Canopy_Component()
        : base("Canopy",
            "Cuts the canopy glass out of the fuselage with a curve drawn in side view.\n(Ritaglia il vetro della capottina dalla fusoliera con una curva disegnata in vista laterale.)",
            "Draw") { }

    public Canopy_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "capottina.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Masse, 5)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Body", "Body",
            "Whole fuselage surface as a Brep, the same that goes to Fuselage: length along the Rhino Y axis, nose at minimum Y.\n(Superficie della fusoliera intera come Brep, la stessa di Fuselage: lunghezza lungo l'asse Y di Rhino, naso a Y minima.)");
        /* 1 */ inputs.AddCurve("Cut Curve", "Cut",
            "The canopy cut drawn in side view (Right or Left view), on the fuselage where it stands. Open curve: everything above it, between its ends, is glass. Closed curve: everything inside it is glass. It cuts straight across, the same on both sides.\n(Il taglio della capottina disegnato in vista laterale, sulla fusoliera dove si trova. Curva aperta: e vetro tutto cio che le sta sopra, fra i suoi estremi. Curva chiusa: e vetro cio che sta dentro. Taglia da parte a parte, uguale sui due fianchi.)");
        /* 2 */ inputs.AddNumber("Glass Thickness", "t",
            "Thickness of the plexiglass, inwards, in metres. 0 = surface without thickness: the refraction is then wrong.\n(Spessore del plexiglass, verso l'interno, in metri. 0 = superficie senza spessore: la rifrazione allora e sbagliata.)").Set(0.003);
        /* 3 */ inputs.AddSurface("Fairings", "Fair",
            "Optional: output Fairings of Karman Fairing. Give here those of the wing and of the fin: the output Fuselage joins them to the body in one surface. Add the output Trimmed Wing of the fin to fuse the fin too.\n(Facoltativa: uscita Fairings di Karman Fairing. Qui vanno quelli dell'ala e della deriva: l'uscita Fuselage li unisce al corpo in una superficie sola. Con l'uscita Trimmed Wing della deriva si fonde anche la deriva.)",
            Access.Tree, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Glass", "Glass", "Plexiglass canopy with its thickness, a closed solid, transparent in the preview. Through Bake Aircraft it gets a real plexiglass material in Rhino, refractive index 1.49.\n(Capottina in plexiglass con il suo spessore, un solido chiuso, trasparente nell'anteprima. Con Bake Aircraft prende in Rhino il materiale vero del plexiglass, indice di rifrazione 1.49.)", Access.Twig);
        /* 1 */ outputs.AddSurface("Fuselage", "Fus", "Fuselage without the glass, open at the cockpit and joined to the fairings. For drawing only: Fuselage and Wood Fuselage Structure need the whole Body.\n(Fusoliera senza il vetro, aperta all'abitacolo e unita ai raccordi. Solo per il disegno: a Fuselage e Wood Fuselage Structure va Body intera.)", Access.Twig);
        /* 2 */ outputs.AddCurve("Edge", "Edge", "Edge between glass and fuselage, for the canopy frame.\n(Bordo fra vetro e fusoliera, per il telaio della capottina.)", Access.Twig);
        /* 3 */ outputs.AddNumber("Glass Area", "S", "Area of the glass in m2.\n(Area del vetro in m2.)");
        /* 4 */ outputs.AddSurface("Fairings", "Fair", "The fairings not joined to the output Fuselage, without the pieces inside the canopy opening: those that do not touch the fuselage, like the fairing of a tailplane on the fin, or all of them if the joint fails. Empty when all are joined.\n(I raccordi non uniti all'uscita Fuselage, senza i pezzi dentro l'apertura della capottina: quelli che non toccano la fusoliera, come il raccordo di uno stabilizzatore sulla deriva, o tutti se l'unione non riesce. Vuota quando sono tutti uniti.)", Access.Twig);
        /* 5 */ outputs.AddGeneric("Element", "El", "Mass and centre of gravity of the glass, for Centre of Gravity; it needs Glass Thickness.\n(Massa e baricentro del vetro, per Centre of Gravity; serve Glass Thickness.)", Access.Twig);
    }

    #endregion

    #region Taglio della capottina

    /// <summary>
    /// Colore e opacita del vetro nell'anteprima.
    /// </summary>
    /// <remarks>L'anteprima non sa rifrangere: il materiale vero, con il suo indice di rifrazione, lo mette Bake Aircraft.</remarks>
    private static readonly System.Drawing.Color ColoreVetro = System.Drawing.Color.FromArgb(185, 215, 228);
    private const double OpacitaVetro = 0.22;

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        object? datoCorpo = accesso.GetIPear(0, out IPear ingressoCorpo) ? ingressoCorpo?.Item : null;
        if (datoCorpo is null) return;
        if (!accesso.GetItem(1, out Curve curva) || curva is null) return;

        Brep? corpo = SuperficiInIngresso.ComeBrep(datoCorpo);
        if (corpo is null)
        {
            diagnostica.Errore("Body", "Body non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
            return;
        }

        Transform aMetri = UnitaDocumento.AMetri(), daMetri = UnitaDocumento.DaMetri();
        corpo.Transform(aMetri);
        Curve taglio = curva.CopiaTrasformata(aMetri);

        accesso.GetTolerance(out double tolleranza, out _);
        if (CostruttoreCapottina.Dividi(corpo, taglio, tolleranza / UnitaDocumento.UnMetro(), diagnostica) is not { } divisa)
            return;

        accesso.GetItem(2, out double spessore);
        if (!(spessore >= 0.0))
        {
            diagnostica.Errore("Glass Thickness", "Lo spessore non puo essere negativo.");
            return;
        }
        double area = divisa.Vetro.Sum(vetro => vetro.GetArea());
        List<Brep> vetri = [];
        List<MetaData> dati = [];
        List<Aeronautica.Strutture.ElementoMassa> masse = [];
        foreach (Brep vetro in divisa.Vetro)
        {
            Brep? guscio = spessore > 0.0 ? CostruttoreCapottina.Guscio(vetro, spessore, tolleranza / UnitaDocumento.UnMetro()) : null;
            MetaData suoi = DatiAggiuntivi.Da(("elemento", "Canopy"), ("materiale", MaterialePlexiglass.Nome),
                ("massa kg", guscio is null ? null : guscio.GetVolume() * MaterialePlexiglass.Densita));
            if (guscio is null && spessore > 0.0)
                diagnostica.Avviso("Glass Thickness", "Con questo spessore il guscio non riesce: il vetro resta una superficie. Cambia di poco lo spessore o la curva.");
            vetri.Add(guscio ?? vetro);
            if (guscio is not null && Geometria.Masse.MassaPezzo.DaGeometria("Canopy glass", MaterialePlexiglass.Nome, [guscio], null, MaterialePlexiglass.Densita, 0.0, diagnostica) is { } massa)
                masse.Add(massa with { Gruppo = "Canopy" });
            dati.Add(suoi.ConColore(ColoreVetro, OpacitaVetro));
        }
        foreach (GeometryBase geometria in vetri.Concat<GeometryBase>(divisa.Corpo).Concat(divisa.Bordo))
            geometria.Transform(daMetri);

        accesso.SetTwig(0, [.. vetri], [.. dati], null);
        accesso.SetTwig(1, [.. divisa.Corpo], null, null);
        accesso.SetTwig(2, [.. divisa.Bordo], null, null);
        accesso.SetItem(3, area);
        accesso.SetTwig(5, [.. masse]);

        #region Raccordi di Karman nell'apertura

        if (!accesso.GetTree(3, out Tree<object> alberoRaccordi) || alberoRaccordi is null) return;
        IPear[] letti = [.. alberoRaccordi.AllPears.Where(dato => dato?.Item is not null)];
        if (letti.Length == 0)
        {
            AvvisaSeVuoto(3, "Fairings", "Karman Fairing", diagnostica);
            return;
        }
        double inMetri = tolleranza / UnitaDocumento.UnMetro();
        if (CostruttoreCapottina.Vano(taglio, corpo.GetBoundingBox(true), inMetri, diagnostica) is not { } vano) return;
        List<Brep> superfici = [];
        foreach (IPear dato in letti)
        {
            if (SuperficiInIngresso.ComeBrep(dato.Item) is not { } superficie)
            {
                diagnostica.Errore("Fairings", "Un elemento non e una superficie: collega l'uscita Fairings di Karman Fairing.");
                return;
            }
            superficie.Transform(aMetri);
            superfici.Add(superficie);
        }
        if (CostruttoreKarman.ConRaccordi(corpo, superfici, out IReadOnlyList<Brep> separati) is { } unita && CostruttoreCapottina.SenzaVano(unita, vano, inMetri) is { Length: > 0 } aperta)
        {
            foreach (Brep pezzo in aperta)
                pezzo.Transform(daMetri);
            accesso.SetTwig(1, [.. aperta], null, null);
            if (separati.Count == 0) return;
            diagnostica.Avviso("Fairings", $"Superfici rimaste separate, nell'uscita Fairings: {separati.Count} su {superfici.Count}. Non hanno un bordo in comune con la fusoliera, ne con un raccordo unito a lei. Per il raccordo di uno stabilizzatore montato sulla deriva e giusto cosi; per gli altri controlla che Body sia la stessa superficie data a Karman Fairing.");
        }
        else
        {
            separati = superfici;
            diagnostica.Avviso("Fairings", "La fusoliera non si unisce ai raccordi: restano separati, nell'uscita Fairings. Cambia di poco Radius in Karman Fairing.");
        }

        List<Brep> raccordi = [];
        List<MetaData> datiRaccordi = [];
        int interi = 0;
        foreach (Brep raccordo in separati)
        {
            annullamento.ThrowIfCancellationRequested();
            /* I metadati sono quelli della superficie in ingresso; se piu superfici si sono unite fra loro non ce ne sono. */
            int posto = superfici.IndexOf(raccordo);
            MetaData suoi = posto >= 0 ? letti[posto].Meta ?? MetaData.Empty : MetaData.Empty;
            Brep[]? resto = CostruttoreCapottina.SenzaVano(raccordo, vano, inMetri);
            if (resto is null) interi++;
            foreach (Brep pezzo in resto ?? [raccordo])
            {
                pezzo.Transform(daMetri);
                raccordi.Add(pezzo);
                datiRaccordi.Add(suoi);
            }
        }
        if (interi > 0)
            diagnostica.Avviso("Fairings", $"{interi} raccordi non si tagliano e restano interi: sposta di poco la curva.");
        accesso.SetTwig(4, [.. raccordi], [.. datiRaccordi], null);

        #endregion
    }

    #endregion
}
