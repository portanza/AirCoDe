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
/// </remarks>
[IoId("c7a41e5b-2f86-4d39-8b10-6e93d5fa7c24")]
public sealed class BakeAircraft_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public BakeAircraft_Component()
        : base("Bake Aircraft",
            "Bakes the whole aircraft into Rhino, each part on its own layer: Velivolo > Fusoliera, Ali, Stab, Deriva, Ruote; fixed and moving surfaces, skin and structure apart. Baking again replaces what it baked before.\n(Porta il velivolo intero in Rhino, ogni parte sul suo livello: Velivolo > Fusoliera, Ali, Stab, Deriva, Ruote; superfici fisse e mobili, superfici e struttura separate. Un nuovo bake sostituisce quello precedente.)",
            "Layout") { }

    public BakeAircraft_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "bake-velivolo.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <summary>Ingressi di geometria nell'ordine dei parametri: nome, percorso del livello, percorso dei pezzi mobili (solo per le strutture).</summary>
    private static readonly (string Nome, string Sigla, string Livello, string? LivelloMobili, string Inglese, string Italiano)[] Parti =
    [
        ("Fuselage", "Fus", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Superfici), null, "Fuselage body.", "Corpo della fusoliera."),
        ("Fuselage Structure", "FusS", LivelliVelivolo.Percorso(LivelliVelivolo.Fusoliera, LivelliVelivolo.Struttura), null, "Frames from Wood Fuselage Structure.", "Ordinate da Wood Fuselage Structure."),
        .. Superficie("Wing", "W", LivelliVelivolo.Ali, "ala"),
        .. Superficie("Tail", "T", LivelliVelivolo.Stab, "stabilizzatore"),
        .. Superficie("Fin", "V", LivelliVelivolo.Deriva, "deriva"),
        ("Wheels", "Whl", LivelliVelivolo.Ruote, null, "Wheels, any geometry.", "Ruote, qualsiasi geometria."),
    ];

    /// <summary>I tre ingressi di una superficie portante: parte fissa, parti mobili, struttura.</summary>
    private static (string, string, string, string?, string, string)[] Superficie(string nome, string sigla, string livello, string italiano)
    {
        string fissa = LivelliVelivolo.Percorso(livello, LivelliVelivolo.Fisse), mobile = LivelliVelivolo.Percorso(livello, LivelliVelivolo.Mobili);
        return
        [
            ($"{nome} Surfaces", sigla, LivelliVelivolo.Percorso(fissa, LivelliVelivolo.Superfici), null,
                "Fixed surfaces: output Surfaces of Wing; also the fairings.", $"Superfici fisse, {italiano}: uscita Surfaces di Wing; anche i raccordi."),
            ($"{nome} Control Surfaces", sigla + "C", LivelliVelivolo.Percorso(mobile, LivelliVelivolo.Superfici), null,
                "Moving surfaces: output Control Surfaces of Wing.", $"Superfici mobili, {italiano}: uscita Control Surfaces di Wing."),
            ($"{nome} Structure", sigla + "S", LivelliVelivolo.Percorso(fissa, LivelliVelivolo.Struttura), LivelliVelivolo.Percorso(mobile, LivelliVelivolo.Struttura),
                "Ribs, Spars and Skins of Wood Wing Structure, all together: the parts that turn with a control surface go on the moving layer by themselves.",
                $"Ribs, Spars e Skins di Wood Wing Structure, {italiano}, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili."),
        ];
    }

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 - 11 */
        foreach (var parte in Parti)
            inputs.AddGeneric(parte.Nome, parte.Sigla, $"Optional. {parte.Inglese}\n(Facoltativo. {parte.Italiano})", Access.Tree, Requirement.MayBeMissing);
        /* 12 */ inputs.AddText("Root Layer", "Root",
            "Name of the top layer.\n(Nome del livello principale.)").Set(LivelliVelivolo.RadicePredefinita);
        /* 13 */ inputs.AddBoolean("Bake", "Bake",
            "Bakes once each time it goes from false to true: use a button. It replaces what this component baked before under Root Layer; anything you drew yourself, or moved to another layer, stays. One Ctrl+Z in Rhino undoes it.\n(Fa il bake una volta, ogni volta che passa da falso a vero: usa un pulsante. Sostituisce cio che questo componente ha portato prima sotto Root Layer; quello che hai disegnato tu, o spostato su un altro livello, resta. Un Ctrl+Z in Rhino lo annulla.)").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Log", "Log",
            "Objects for each layer, and how many are not closed solids.\n(Oggetti per ogni livello, e quanti non sono solidi chiusi.)", Access.Twig);
    }

    #endregion

    #region Lettura delle parti e bake

    /// <summary>Ultimo valore di Bake; null finche il componente non e stato calcolato (un file salvato con Bake acceso non scrive all'apertura).</summary>
    private bool? _bakePrecedente;

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        accesso.GetItem(Parti.Length, out string radice);
        accesso.GetItem(Parti.Length + 1, out bool bake);
        bool scrivi = bake && _bakePrecedente == false;
        _bakePrecedente = bake;

        radice = radice?.Trim() ?? string.Empty;
        if (!LivelliVelivolo.RadiceValida(radice))
        {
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
                bool mobile = Parti[i].LivelloMobili is not null && elemento.Meta is { } dati && dati.Get(new MetaName("superficie mobile"), out string _);
                oggetti[mobile ? Parti[i].LivelloMobili! : Parti[i].Livello].Add(Oggetto(geometria, elemento.Meta));
            }
            if (scartati > 0)
                diagnostica.Avviso(Parti[i].Nome, $"{scartati} elementi non sono geometria valida di Rhino: non vanno nel bake.");
        }

        accesso.SetTwig(0, [.. oggetti.Select(gruppo => Riga(radice, gruppo.Key, gruppo.Value))], null, null);

        int totale = oggetti.Values.Sum(gruppo => gruppo.Count);
        Label = $"{totale} objects";
        if (!scrivi)
            return;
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
        RhinoApp.InvokeOnUiThread(new Action(() =>
        {
            try
            {
                EsitoLivelli esito = LivelliVelivolo.Scrivi(documento, radice, pronti);
                RhinoApp.WriteLine($"AirCoDe: {esito.Scritti} oggetti sotto {radice}, {esito.Sostituiti} vecchi sostituiti{(esito.Rifiutati > 0 ? $", {esito.Rifiutati} rifiutati da Rhino" : "")}.");
            }
            catch (Exception eccezione)
            {
                RhinoApp.WriteLine($"AirCoDe: bake non riuscito, {eccezione.Message}");
            }
        }));
    }

    /// <summary>Oggetto da scrivere: nome, colore del materiale, massa e baricentro dai metadati del pezzo.</summary>
    private static OggettoLivello Oggetto(GeometryBase geometria, MetaData? dati)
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
        if (dati.Get(StandardNames.Rhino.Colour, out Colour tinta) && tinta is not null)
        {
            Eto.Drawing.Color eto = tinta.ToEto();
            colore = System.Drawing.Color.FromArgb(eto.Rb, eto.Gb, eto.Bb);
        }
        return new OggettoLivello(geometria, dati.Get(new MetaName("elemento"), out string nome) ? nome : null, colore, testi);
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
