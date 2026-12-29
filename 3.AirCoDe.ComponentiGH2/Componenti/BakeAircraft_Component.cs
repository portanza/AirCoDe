using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Documento;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Colour;
using GrasshopperIO;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;

namespace AirCoDe.Componenti;

/// <summary>
/// Porta il velivolo intero nel documento Rhino, ogni parte sul suo livello.
/// </summary>
/// <remarks>
/// Input: superfici e strutture di fusoliera, ali, stab, deriva e ruote (tutte facoltative), nome del livello radice, Bake.
/// Output: cosa va su ogni livello. La struttura si divide da sola: i pezzi di una superficie mobile portano il suo nome
/// nei metadati ("superficie mobile", <see cref="PezziInUscita"/>).
/// Scrive solo quando Bake passa da falso a vero, mai a ogni ricalcolo e mai all'apertura del file. Il disegno nel
/// documento e <see cref="LivelliVelivolo"/>: sostituisce solo gli oggetti scritti la volta prima.
/// Mentre scrive avanza la barra di stato di Rhino; alla fine la scritta sotto il componente dice quanti oggetti e a che ora.
/// </remarks>
[IoId("c7a41e5b-2f86-4d39-8b10-6e93d5fa7c24")]
public sealed class BakeAircraft_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public BakeAircraft_Component()
        : base("Bake Aircraft",
            "Bakes the whole aircraft into Rhino, each part on its own layer: Velivolo > Fusoliera, Ali, Stab, Deriva, Ruote, Equipaggio; fixed and moving surfaces, skin and structure apart. Baking again replaces what it baked before.\n(Porta il velivolo intero in Rhino, ogni parte sul suo livello: Velivolo > Fusoliera, Ali, Stab, Deriva, Ruote, Equipaggio; superfici fisse e mobili, superfici e struttura separate. Un nuovo bake sostituisce quello precedente.)",
            "Layout") { }

    public BakeAircraft_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "bake-velivolo.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <summary>Ingressi di geometria nell'ordine dei parametri: nome, percorso del livello, percorso dei pezzi mobili (solo per le strutture).</summary>
    private static readonly (string Nome, string Sigla, string Livello, string? LivelloMobili, string Inglese, string Italiano)[] Parti =
    [
        ("Fuselage", "Fus", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Superfici), null, "Output Fuselage of Canopy: open at the cockpit and joined to the fairings.", "Uscita Fuselage di Canopy: aperta all'abitacolo e unita ai raccordi."),
        ("Fuselage Structure", "FusS", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Struttura), null, "Frames, Stringers and Whole Structure of Wood Fuselage Structure, in AirCoDe Pro, all together. The whole one, to build before cutting, goes by itself on Fusoliera > Struttura intera, which starts switched off.",
            "Frames, Stringers e Whole Structure di Wood Fuselage Structure, in AirCoDe Pro, tutti insieme. Quella intera, da costruire prima dei tagli, va da sola su Fusoliera > Struttura intera, che nasce spento."),
        .. Superficie("Wing", "W", LivelliVelivolo.Ali, "ala"),
        .. Superficie("Tail", "T", LivelliVelivolo.Stab, "stabilizzatore"),
        .. Superficie("Fin", "V", LivelliVelivolo.Deriva, "deriva", "Nothing here if Canopy has already fused the fin into Fuselage. ", "Niente qui se Canopy ha gia fuso la deriva in Fuselage. "),
        ("Wheels", "Whl", LivelliVelivolo.Ruote, null, "Wheels, any geometry.", "Ruote, qualsiasi geometria."),
    ];

    /// <summary>Ingressi aggiunti dopo: abitacolo e piloti, che portano da soli i colori dei loro pezzi, corpo intero e curve di disegno.</summary>
    private static readonly (string Nome, string Sigla, string Livello, string Inglese, string Italiano)[] Interni =
    [
        ("Cockpit", "Cock", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Abitacolo),
            "Shell, Seats and Fittings of Cockpit, all together: tub, seats, sticks, instrument panels, headrests.",
            "Shell, Seats e Fittings di Cockpit, tutti insieme: vasca, sedili, barre, cruscotti, poggiatesta."),
        ("Crew", "Crew", LivelliVelivolo.Equipaggio, "Output Pilot of each Pilot component.", "Uscita Pilot di ogni componente Pilot."),
        ("Whole Fuselage", "FusW", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Intera),
            "The whole body, before canopy and fairings. It goes on the layer Fusoliera > Intera, which starts switched off.",
            "Il corpo intero, prima di capottina e raccordi. Va sul livello Fusoliera > Intera, che nasce spento."),
        ("Design Curves", "Crv", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Curve),
            "The curves the fuselage is drawn with: output Sections of Fuselage Sections, canopy cut line. They go on the layer Fusoliera > Curve; each bake replaces them, so no copies pile up.",
            "Le curve con cui si disegna la fusoliera: uscita Sections di Fuselage Sections, linea di taglio della capottina. Vanno sul livello Fusoliera > Curve; ogni bake le sostituisce, quindi non si accumulano copie."),
    ];

    /// <summary>I tre ingressi di una superficie portante: parte fissa, parti mobili, struttura. Le ultime due stringhe, nelle due lingue, aprono il testo della parte fissa.</summary>
    private static (string, string, string, string?, string, string)[] Superficie(string nome, string sigla, string livello, string italiano, string primaInglese = "", string primaItaliano = "")
    {
        string fissa = LivelliVelivolo.Percorso(livello, LivelliVelivolo.Fisse), mobile = LivelliVelivolo.Percorso(livello, LivelliVelivolo.Mobili);
        return
        [
            ($"{nome} Surfaces", sigla, LivelliVelivolo.Percorso(fissa, LivelliVelivolo.Superfici), null,
                $"{primaInglese}Fixed surfaces: output Trimmed Wing of Karman Fairing, or Surfaces of Wing without fairings. Not the fairings, which are already in Fuselage: only those that Canopy leaves in its output Fairings.",
                $"{primaItaliano}Superfici fisse, {italiano}: uscita Trimmed Wing di Karman Fairing, o Surfaces di Wing senza raccordi. Non i raccordi, che sono gia in Fuselage: solo quelli che Canopy lascia nella sua uscita Fairings."),
            ($"{nome} Control Surfaces", sigla + "C", LivelliVelivolo.Percorso(mobile, LivelliVelivolo.Superfici), null,
                "Moving surfaces: output Control Surfaces of Wing.", $"Superfici mobili, {italiano}: uscita Control Surfaces di Wing."),
            ($"{nome} Structure", sigla + "S", LivelliVelivolo.Percorso(fissa, LivelliVelivolo.Struttura), LivelliVelivolo.Percorso(mobile, LivelliVelivolo.Struttura),
                $"Ribs, Spars, Skins and Whole Structure of Wood Wing Structure (in AirCoDe Pro), all together: the parts that turn with a control surface go on the moving layer by themselves. The whole one, to build before cutting, goes on {livello} > Struttura intera, which starts switched off; the ribs shared by the fixed and the moving part go on Centine in comune, inside it.",
                $"Ribs, Spars, Skins e Whole Structure di Wood Wing Structure (in AirCoDe Pro), {italiano}, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili. Quella intera, da costruire prima del taglio, va su {livello} > Struttura intera, che nasce spento; le centine in comune fra parte fissa e mobile vanno dentro, su Centine in comune."),
        ];
    }

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 - 11 */
        foreach (var parte in Parti)
            inputs.AddGeneric(parte.Nome, parte.Sigla, $"Optional. {parte.Inglese}\n(Facoltativo. {parte.Italiano})", Access.Tree, Requirement.MayBeMissing);
        /* 12 */ inputs.AddText("Root Layer", "Root",
            "This is the name of the Rhino layer that holds the whole aircraft: under it Bake Aircraft creates the layers of fuselage, wings, tailplane, fin, wheels and crew. The starting name is Velivolo, the Italian word for aircraft. When Bake writes the aircraft into Rhino again, only the one written before under the same name is replaced. With a different name the previous aircraft stays and the new one goes on layers of its own, so two versions can be compared. The name cannot contain a colon.\n(Questo e il nome del livello di Rhino che contiene tutto il velivolo: sotto di lui Bake Aircraft crea i livelli di fusoliera, ali, stabilizzatore, deriva, ruote ed equipaggio. Il nome di partenza e Velivolo. Quando Bake scrive di nuovo il velivolo in Rhino, viene sostituito solo quello scritto prima sotto lo stesso nome. Con un nome diverso il velivolo di prima resta e quello nuovo va su livelli suoi, cosi si possono confrontare due versioni. Il nome non puo contenere i due punti.)").Set(LivelliVelivolo.RadicePredefinita);
        /* 13 */ inputs.AddBoolean("Bake", "Bake",
            "Bakes once, when the button is released: use a button. It replaces what this component baked before under Root Layer; anything you drew yourself, or moved to another layer, stays. One Ctrl+Z in Rhino undoes it. When it has finished, the component shows Baked, with the number of objects and the time.\n(Fa il bake una volta, quando il pulsante si rilascia: serve un pulsante. Sostituisce cio che questo componente ha portato prima sotto Root Layer; quello che e stato disegnato a mano, o spostato su un altro livello, resta. Un Ctrl+Z in Rhino lo annulla. Quando ha finito, sotto il componente compare Baked, con il numero di oggetti e l'ora.)").Set(false);
        /* 14 */ inputs.AddGeneric("Canopy", "Can",
            "Optional: output Glass of Canopy. It goes on Fusoliera > Capottina with a real plexiglass material, refractive index 1.49, seen in the Rendered and Raytraced views. Then connect the output Fuselage of Canopy, already cut, to Fuselage above.\n(Facoltativo: uscita Glass di Canopy. Va su Fusoliera > Capottina con il materiale vero del plexiglass, indice di rifrazione 1.49, che si vede nelle viste Rendered e Raytraced. In questo caso a Fuselage, qui sopra, va collegata l'uscita Fuselage di Canopy, gia tagliata.)", Access.Tree, Requirement.MayBeMissing);
        /* 15 - 18 */
        foreach (var parte in Interni)
            inputs.AddGeneric(parte.Nome, parte.Sigla, $"Optional. {parte.Inglese}\n(Facoltativo. {parte.Italiano})", Access.Tree, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Log", "Log",
            "Objects for each layer, and how many are not closed solids.\n(Oggetti per ogni livello e quanti non sono solidi chiusi.)", Access.Twig);
    }

    #endregion

    #region Lettura delle parti e bake

    /// <summary>Il pulsante Bake.</summary>
    private readonly ComandoPulsante _pulsante = new();

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        accesso.GetItem(Parti.Length, out string radice);
        accesso.GetItem(Parti.Length + 1, out bool bake);
        bool scrivi = _pulsante.DaEseguire(bake);
        if (bake)
            accesso.AddRemark("Bake", "The bake starts when the button is released.\n(Il bake parte quando il pulsante si rilascia.)");

        radice = radice?.Trim() ?? string.Empty;
        if (!LivelliVelivolo.RadiceValida(radice))
        {
            _pulsante.Fatto();
            diagnostica.Errore("Root Layer", "Serve un nome di livello, senza due punti.");
            return;
        }

        Dictionary<string, List<OggettoLivello>> oggetti = LivelliVelivolo.Tutti.ToDictionary(percorso => percorso, _ => new List<OggettoLivello>());
        for (int i = 0; i < Parti.Length; i++)
        {
            annullamento.ThrowIfCancellationRequested();
            if (!accesso.GetTree(i, out Tree<object> albero) || albero is null)
                continue;

            int scartati = 0;
            foreach (IPear elemento in albero.AllPears.Where(elemento => elemento?.Item is not null))
            {
                if (elemento.Item is not GeometryBase geometria || !geometria.IsValid)
                {
                    scartati++;
                    continue;
                }
                oggetti[LivelloDi(i, elemento.Meta)].Add(Oggetto(geometria, elemento.Meta, Parti[i].Livello == LivelliVelivolo.Ruote));
            }
            if (scartati > 0)
                diagnostica.Avviso(Parti[i].Nome, $"{scartati} elementi non sono geometria valida di Rhino: non vanno nel bake.");
        }

        if (accesso.GetTree(Parti.Length + 2, out Tree<object> vetri) && vetri is not null)
        {
            IPear[] letti = [.. vetri.AllPears.Where(elemento => elemento?.Item is not null)], validi = [.. letti.Where(elemento => elemento.Item is GeometryBase { IsValid: true })];
            oggetti[LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Capottina)].AddRange(validi.Select(elemento => Oggetto((GeometryBase)elemento.Item, elemento.Meta) with { Plexiglass = true }));
            if (validi.Length < letti.Length)
                diagnostica.Avviso("Canopy", $"{letti.Length - validi.Length} elementi non sono geometria valida di Rhino: non vanno nel bake.");
        }

        for (int i = 0; i < Interni.Length; i++)
        {
            if (!accesso.GetTree(Parti.Length + 3 + i, out Tree<object> pezzi) || pezzi is null) continue;
            IPear[] letti = [.. pezzi.AllPears.Where(elemento => elemento?.Item is not null)], validi = [.. letti.Where(elemento => elemento.Item is GeometryBase { IsValid: true })];
            oggetti[Interni[i].Livello].AddRange(validi.Select(elemento => Oggetto((GeometryBase)elemento.Item, elemento.Meta, true)));
            if (validi.Length < letti.Length)
                diagnostica.Avviso(Interni[i].Nome, $"{letti.Length - validi.Length} elementi non sono geometria valida di Rhino: non vanno nel bake.");
        }

        #region Parti che questa edizione non sa leggere

        /* Un ingresso con il filo ma senza niente viene da un componente di AirCoDe Pro: cio che la Pro ha portato prima in Rhino resta li. */
        List<string> conservati = [];
        if (Document is { } definizione && RicercaVoci.NonLetti(definizione).Count > 0)
        {
            (int Ingresso, string Nome, string?[] Livelli)[] ingressi =
            [
                .. Parti.Select((parte, i) => (i, parte.Nome, (string?[])[parte.Livello, parte.LivelloMobili, .. Struttura(i) ? LivelliVelivolo.Tutti.Where(livello => livello.StartsWith(LivelliVelivolo.DellaStrutturaIntera(parte.Livello, false), StringComparison.Ordinal)) : []])),
                .. Interni.Select((parte, i) => (Parti.Length + 3 + i, parte.Nome, new string?[] { parte.Livello })),
            ];
            foreach ((int ingresso, string nome, string?[] livelli) in ingressi)
            {
                if (SenzaFilo(ingresso) || accesso.GetTree(ingresso, out Tree<object> albero) && albero is not null && albero.AllPears.Any(elemento => elemento?.Item is not null)) continue;
                conservati.AddRange(livelli.OfType<string>().Where(livello => oggetti[livello].Count == 0));
                diagnostica.Avviso(nome, "These parts need AirCoDe Pro. What is already in Rhino on their layers stays as it was. / Queste parti vengono da AirCoDe Pro. Cio che c'e gia in Rhino sui loro livelli resta com'era.");
            }
        }

        #endregion

        accesso.SetTwig(0, [.. oggetti.Select(gruppo => Riga(radice, gruppo.Key, gruppo.Value))], null, null);

        int totale = oggetti.Values.Sum(gruppo => gruppo.Count);
        Label = $"{totale} objects";
        annullamento.ThrowIfCancellationRequested();
        if (!scrivi)
            return;
        _pulsante.Fatto();
        if (totale == 0)
        {
            diagnostica.Avviso("Bake", "Nessuna geometria collegata: niente bake.");
            return;
        }
        if (RhinoDoc.ActiveDoc is not { } documento)
        {
            diagnostica.Errore("Bake", "Nessun documento Rhino aperto.");
            return;
        }

        /* Il documento Rhino si tocca solo dal thread dell'interfaccia; il componente non aspetta. */
        var pronti = oggetti.ToDictionary(gruppo => gruppo.Key, gruppo => (IReadOnlyList<OggettoLivello>)gruppo.Value);
        Label = $"Baking {totale} objects...";
        RhinoApp.InvokeOnUiThread(new Action(() =>
        {
            uint numero = documento.RuntimeSerialNumber;
            StatusBar.ShowProgressMeter(numero, 0, totale, "AirCoDe bake", true, true);
            try
            {
                EsitoLivelli esito = LivelliVelivolo.Scrivi(documento, radice, pronti, conservati, passati => StatusBar.UpdateProgressMeter(numero, passati, true));
                Label = string.Format(CultureInfo.InvariantCulture, "Baked {0} objects at {1:HH:mm:ss}", esito.Scritti, DateTime.Now) + (esito.Rifiutati > 0 ? $", {esito.Rifiutati} refused by Rhino" : "");
                RhinoApp.WriteLine($"AirCoDe: {esito.Scritti} oggetti sotto {radice}, {esito.Sostituiti} vecchi sostituiti{(esito.Rifiutati > 0 ? $", {esito.Rifiutati} rifiutati da Rhino" : "")}.");
            }
            catch (Exception eccezione)
            {
                Label = "Bake failed";
                RhinoApp.WriteLine($"AirCoDe: bake non riuscito, {eccezione.Message}");
            }
            finally
            {
                StatusBar.HideProgressMeter(numero);
            }
        }));
    }

    /// <summary>Vero per gli ingressi delle strutture: li i pezzi si dividono da soli fra i livelli.</summary>
    private static bool Struttura(int ingresso) => Parti[ingresso].Livello.EndsWith(LivelliVelivolo.Struttura, StringComparison.Ordinal);

    /// <summary>Il livello di un pezzo: quello del suo ingresso, o per una struttura quello delle parti mobili o della struttura senza tagli, secondo i suoi metadati.</summary>
    private static string LivelloDi(int ingresso, MetaData? dati)
    {
        (string livello, string? mobili) = (Parti[ingresso].Livello, Parti[ingresso].LivelloMobili);
        if (dati is null || !Struttura(ingresso)) return livello;
        if (dati.Get(new MetaName(PezziInUscita.StrutturaIntera), out string quale))
            return LivelliVelivolo.DellaStrutturaIntera(livello, mobili is not null && quale == PezziInUscita.CentinaInComune);
        return mobili is not null && dati.Get(new MetaName("superficie mobile"), out string _) ? mobili : livello;
    }

    /// <summary>Oggetto da scrivere: nome, colore del materiale, massa e baricentro dai metadati del pezzo.</summary>
    /// <remarks>Conta la tinta del bake; con disegnato = true, se manca, quella con cui il pezzo si vede in Grasshopper.</remarks>
    private static OggettoLivello Oggetto(GeometryBase geometria, MetaData? dati, bool disegnato = false)
    {
        if (dati is null)
            return new OggettoLivello(geometria);

        List<(string, string)> testi = [];
        foreach (string chiave in new[] { "elemento", "tipo", "materiale", "superficie mobile" })
            if (dati.Get(new MetaName(chiave), out string testo) && !string.IsNullOrEmpty(testo))
                testi.Add((chiave, testo));
        foreach (string chiave in new[] { "massa kg", "cg x m", "cg y m", "cg z m" })
            if (dati.Get(new MetaName(chiave), out double valore))
                testi.Add((chiave, valore.ToString("0.######", CultureInfo.InvariantCulture)));

        System.Drawing.Color? colore = null;
        if ((dati.Get(StandardNames.Rhino.Colour, out Colour tinta) || disegnato && dati.Get(StandardNames.Display.Diffuse, out tinta)) && tinta is not null)
        {
            Eto.Drawing.Color eto = tinta.ToEto();
            colore = System.Drawing.Color.FromArgb(eto.Rb, eto.Gb, eto.Bb);
        }
        return new OggettoLivello(geometria, dati.Get(new MetaName("elemento"), out string nome) ? nome : null, colore, testi, Tinta: disegnato);
    }

    /// <summary>Riga del diario per un livello.</summary>
    private static string Riga(string radice, string percorso, List<OggettoLivello> gruppo)
    {
        int aperti = gruppo.Count(oggetto => oggetto.Geometria switch
        {
            Brep polisuperficie => !polisuperficie.IsSolid,
            Mesh mesh => !mesh.IsClosed,
            SubD subd => !subd.IsSolid,
            Extrusion estrusione => !estrusione.IsSolid,
            Surface => true,
            _ => false,
        });
        return $"{LivelliVelivolo.Percorso(radice, percorso)}: {gruppo.Count}{(aperti > 0 ? $" ({aperti} open / non chiusi)" : "")}";
    }

    #endregion
}
