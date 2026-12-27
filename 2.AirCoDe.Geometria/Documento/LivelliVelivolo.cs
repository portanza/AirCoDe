using System.Drawing;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Render;

namespace AirCoDe.Geometria.Documento;

/// <summary>Un oggetto da scrivere nel documento Rhino.</summary>
/// <remarks>Geometria nelle unita del documento; nome, colore e testi (per esempio massa e baricentro) facoltativi. Plexiglass: il
/// materiale di rendering e <see cref="MaterialePlexiglass"/>; altrimenti e quello scritto nel testo "materiale", <see cref="MaterialePezzo"/>,
/// e senza quel testo quello del livello. Tinta: senza materiale si usa un materiale semplice del colore dell'oggetto, perche i colori si
/// vedano anche nella vista Rendered.</remarks>
public sealed record OggettoLivello(GeometryBase Geometria, string? Nome = null, Color? Colore = null, IReadOnlyList<(string Chiave, string Valore)>? Testi = null, bool Plexiglass = false, bool Tinta = false);

/// <summary>Cosa ha fatto la scrittura: oggetti nuovi, oggetti vecchi sostituiti, oggetti che Rhino ha rifiutato.</summary>
public sealed record EsitoLivelli(int Scritti, int Sostituiti, int Rifiutati);

/// <summary>
/// Scrive il velivolo nel documento Rhino, ogni parte sul suo livello.
/// </summary>
/// <remarks>
/// L'albero dei livelli e quello deciso da Luca il 23 dic 2026:
///   Velivolo
///     Fusoliera: Superfici, Intera (spento: il corpo prima dei tagli), Struttura, Struttura intera (spento: ordinate e correnti prima dei tagli),
///       Capottina, Abitacolo, Curve (le curve di disegno)
///     Ali, Stab, Deriva: Superfici fisse (Superfici, Struttura), Superfici mobili (Superfici, Struttura),
///       Struttura intera (spento: per costruire tutto attaccato), con dentro Centine in comune (quelle che uniscono parte fissa e mobile)
///     Ruote
///     Equipaggio
/// Gli oggetti scritti portano una firma nei testi utente: la scrittura successiva sostituisce solo quelli, e solo se
/// stanno ancora sotto lo stesso livello radice. Cio che si disegna a mano nei livelli, o si sposta altrove, non si tocca.
/// </remarks>
public static class LivelliVelivolo
{
    #region Nomi dei livelli

    public const string RadicePredefinita = "Velivolo";
    public const string Fusoliera = "Fusoliera", Ali = "Ali", Stab = "Stab", Deriva = "Deriva", Ruote = "Ruote", Equipaggio = "Equipaggio";
    public const string Fisse = "Superfici fisse", Mobili = "Superfici mobili", Superfici = "Superfici", Struttura = "Struttura", Capottina = "Capottina", Abitacolo = "Abitacolo", Intera = "Intera", StrutturaIntera = "Struttura intera", CentineInComune = "Centine in comune", Curve = "Curve";

    /// <summary>Separatore dei livelli di Rhino nel percorso completo.</summary>
    private const string Separatore = "::";

    /// <summary>Chiave del testo utente con cui si riconoscono gli oggetti scritti da qui; il valore e il livello radice.</summary>
    private const string Firma = "AirCoDe.Bake";

    /// <summary>Percorso di un livello sotto la radice, per esempio Ali::Superfici fisse::Struttura.</summary>
    public static string Percorso(params string[] nomi) => string.Join(Separatore, nomi);

    /// <summary>Tutti i livelli finali, nell'ordine dell'albero: si creano sempre, anche vuoti.</summary>
    public static IReadOnlyList<string> Tutti { get; } =
    [
        Percorso(Fusoliera, Superfici), Percorso(Fusoliera, Intera), Percorso(Fusoliera, Struttura), Percorso(Fusoliera, StrutturaIntera), Percorso(Fusoliera, Capottina), Percorso(Fusoliera, Abitacolo), Percorso(Fusoliera, Curve),
        .. new[] { Ali, Stab, Deriva }.SelectMany(parte => (string[])
        [
            .. new[] { Fisse, Mobili }.SelectMany(tipo => new[] { Percorso(parte, tipo, Superfici), Percorso(parte, tipo, Struttura) }),
            Percorso(parte, StrutturaIntera), Percorso(parte, StrutturaIntera, CentineInComune),
        ]),
        Ruote, Equipaggio,
    ];

    /// <summary>Il livello della struttura senza tagli per la parte del velivolo a cui appartiene il percorso dato, per esempio Ali::Struttura intera.</summary>
    public static string DellaStrutturaIntera(string percorso, bool inComune)
    {
        string intera = Percorso(percorso.Split(Separatore)[0], StrutturaIntera);
        return inComune ? Percorso(intera, CentineInComune) : intera;
    }

    /// <summary>Vero se il nome puo essere un livello radice: non vuoto e senza il separatore di Rhino.</summary>
    public static bool RadiceValida(string? radice) => !string.IsNullOrWhiteSpace(radice) && !radice.Contains(':');

    #endregion

    #region Scrittura nel documento

    /// <summary>
    /// Sostituisce nel documento il velivolo scritto l'ultima volta con quello dato.
    /// </summary>
    /// <remarks>
    /// Input: documento, nome del livello radice, oggetti per percorso (<see cref="Tutti"/>); conservati = percorsi i cui
    /// vecchi oggetti restano; avanzamento, facoltativo, riceve
    /// quanti oggetti sono gia passati. Output: conteggi.
    /// Va chiamato dal thread dell'interfaccia. Tutto sta in un solo passo di Annulla: Ctrl+Z riporta il documento com'era.
    /// I vecchi oggetti si tolgono solo dopo aver scritto i nuovi: se qualcosa va storto non si perde nulla.
    /// </remarks>
    public static EsitoLivelli Scrivi(RhinoDoc documento, string radice, IReadOnlyDictionary<string, IReadOnlyList<OggettoLivello>> oggetti, IReadOnlyCollection<string> conservati, Action<int>? avanzamento = null)
    {
        uint annulla = documento.BeginUndoRecord("AirCoDe Bake");
        try
        {
            HashSet<string> fermi = [.. conservati.Select(percorso => Percorso(radice, percorso))];
            RhinoObject[] vecchi = [.. GiaScritti(documento, radice).Where(vecchio => !fermi.Contains(documento.Layers[vecchio.Attributes.LayerIndex].FullPath))];
            int scritti = 0, rifiutati = 0, passati = 0;
            foreach (string percorso in Tutti)
            {
                int livello = Livello(documento, Percorso(radice, percorso));
                foreach (OggettoLivello oggetto in oggetti.TryGetValue(percorso, out var gruppo) ? gruppo : [])
                {
                    avanzamento?.Invoke(++passati);
                    using ObjectAttributes attributi = documento.CreateDefaultAttributes();
                    attributi.LayerIndex = livello;
                    attributi.Name = oggetto.Nome ?? string.Empty;
                    attributi.ColorSource = oggetto.Colore is null ? ObjectColorSource.ColorFromLayer : ObjectColorSource.ColorFromObject;
                    if (oggetto.Colore is { } colore)
                        attributi.ObjectColor = colore;
                    foreach ((string chiave, string valore) in oggetto.Testi ?? [])
                        attributi.SetUserString(chiave, valore);
                    attributi.SetUserString(Firma, radice);

                    Guid nuovo = documento.Objects.Add(oggetto.Geometria, attributi);
                    if (nuovo == Guid.Empty)
                    {
                        rifiutati++;
                        continue;
                    }
                    scritti++;
                    if (MaterialeProprio(documento, livello, oggetto) is { } materiale && documento.Objects.FindId(nuovo) is { } scritto)
                    {
                        scritto.RenderMaterial = materiale;
                        scritto.CommitChanges();
                    }
                }
            }

            /* Senza nemmeno un oggetto nuovo i vecchi restano: meglio un disegno vecchio che nessuno. */
            int sostituiti = scritti == 0 ? 0 : vecchi.Count(vecchio => documento.Objects.Delete(vecchio, quiet: true, ignoreModes: true));
            documento.Views.Redraw();
            return new EsitoLivelli(scritti, sostituiti, rifiutati);
        }
        finally
        {
            documento.EndUndoRecord(annulla);
        }
    }

    /// <summary>Materiale di rendering da dare all'oggetto; null = basta quello del livello, che e lo stesso o l'unico che si sa.</summary>
    private static RenderMaterial? MaterialeProprio(RhinoDoc documento, int livello, OggettoLivello oggetto)
    {
        if (oggetto.Plexiglass)
            return MaterialePlexiglass.Prendi(documento);
        string? nome = oggetto.Testi?.FirstOrDefault(testo => testo.Chiave == "materiale").Valore;
        if (string.IsNullOrEmpty(nome) && oggetto.Tinta && oggetto.Colore is { } tinta)
            return MaterialePezzo.Prendi(documento, $"Colour #{tinta.R:X2}{tinta.G:X2}{tinta.B:X2}", tinta);
        return string.IsNullOrEmpty(nome) || documento.Layers[livello].RenderMaterial?.Name == nome ? null : MaterialePezzo.Prendi(documento, nome, oggetto.Colore);
    }

    /// <summary>Gli oggetti scritti da qui con questa radice e ancora sotto di essa, anche nascosti o bloccati.</summary>
    private static RhinoObject[] GiaScritti(RhinoDoc documento, string radice)
    {
        ObjectEnumeratorSettings tutti = new() { NormalObjects = true, HiddenObjects = true, LockedObjects = true, DeletedObjects = false };
        return [.. documento.Objects.GetObjectList(tutti).Where(oggetto => oggetto.Attributes.GetUserString(Firma) == radice
            && documento.Layers[oggetto.Attributes.LayerIndex].FullPath.StartsWith(radice + Separatore, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Indice del livello con quel percorso; crea quelli che mancano, senza toccare quelli che ci sono. Intera e Struttura intera nascono spenti: coprirebbero la fusoliera e la struttura tagliate.</summary>
    private static int Livello(RhinoDoc documento, string percorso)
    {
        int indice = -1;
        string parziale = string.Empty;
        foreach (string nome in percorso.Split(Separatore))
        {
            Guid padre = indice < 0 ? Guid.Empty : documento.Layers[indice].Id;
            parziale = parziale.Length == 0 ? nome : parziale + Separatore + nome;
            indice = documento.Layers.FindByFullPath(parziale, -1);
            if (indice < 0)
                indice = documento.Layers.Add(new Layer { Name = nome, ParentLayerId = padre, Color = ColoreLivello(parziale), IsVisible = nome is not (Intera or StrutturaIntera) });
            if (indice < 0)
                throw new InvalidOperationException($"Rhino non ha creato il livello {parziale}.");
        }
        return indice;
    }

    /// <summary>Colore di un livello nuovo: legno per la struttura, azzurro per le parti mobili, grigio per il resto.</summary>
    private static Color ColoreLivello(string percorso)
        => percorso.EndsWith(Struttura, StringComparison.Ordinal) ? Color.FromArgb(181, 125, 66)
        : percorso.Contains(StrutturaIntera, StringComparison.Ordinal) ? ColoreLivello(Struttura)
        : percorso.Contains(Mobili, StringComparison.Ordinal) ? Color.FromArgb(79, 145, 205)
        : Color.FromArgb(120, 120, 120);

    #endregion
}
