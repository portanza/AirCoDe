using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Special;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Nomi dei dati che un componente AirCoDe mette a disposizione di tutta la definizione, senza fili.
/// </summary>
internal static class Voci
{
    internal const string CondizioneVolo = "Flight Condition", TernaTerra = "Earth Frame", MotoAria = "Air Motion", CarichiStrisce = "Strip Loads", TabellaAerodinamica = "Aero Table",
        PlanataEquilibrata = "Glide Trim", Sollecitazioni = "Internal Loads", Fusoliera = "Fuselage", AttaccoAla = "Joint", AppoggiRuote = "Wheel Supports", RuoteEsposte = "Exposed Wheels",
        Raccordi = "Fairing Data", Masse = "Elements", Piloti = "Pilot", CasiDiCarico = "Load Cases", Polare = "Polar", Sella = "Seat Data";
}

/// <summary>
/// Un ingresso che, senza filo, prende la voce dal componente che la pubblica.
/// </summary>
/// <remarks>Tutti = da ognuno di quelli che la pubblicano. AncheConFilo = il filo si aggiunge a cio che si sente, non lo sostituisce.</remarks>
internal readonly record struct Ascolto(int Ingresso, string Voce, bool Tutti = false, bool AncheConFilo = false);

/// <summary>Cio che un ingresso ha sentito.</summary>
/// <remarks>
/// Valori: i dati. Da: i componenti che pubblicano la voce. Vuoti: quelli, fra loro, che non hanno dato niente, di solito per un errore.
/// InGiro: quelli lasciati fuori perche dipendono da chi ascolta.
/// </remarks>
internal sealed record Sentito(IReadOnlyList<object> Valori, IReadOnlyList<string> Da, IReadOnlyList<string> Vuoti, IReadOnlyList<string> InGiro)
{
    /// <summary>Niente: l'ingresso non ascolta, o nessuno pubblica la voce.</summary>
    internal static readonly Sentito Niente = new([], [], [], []);
}

/// <summary>
/// Trova nel documento chi pubblica una voce e ne prende i valori, nell'ordine di calcolo giusto.
/// </summary>
/// <remarks>
/// E lo stesso modo in cui Grasshopper 2 fa funzionare Shout e Listen: chi ascolta chiede il risultato alla sorgente, e se non e ancora
/// pronto la sorgente si calcola in quel momento. Prima si controlla che la sorgente non dipenda da chi ascolta, altrimenti i due
/// aspetterebbero per sempre.
/// </remarks>
internal static class RicercaVoci
{
    #region Sorgenti di una voce

    /// <summary>Componenti accesi che pubblicano la voce, senza le analisi spente, con il numero dell'uscita, in ordine di posizione sul canvas.</summary>
    internal static List<(ComponenteAirCoDe Componente, int Uscita)> Sorgenti(Document documento, string voce, ComponenteAirCoDe ascoltatore)
        => [.. documento.Objects.ActiveObjects.OfType<ComponenteAirCoDe>()
            .Where(componente => !ReferenceEquals(componente, ascoltatore) && componente.Activity == ObjectActivity.Enabled && !componente.Spenta)
            .SelectMany(componente => componente.Pubblica.Where(offerta => offerta.Voce == voce).Select(offerta => (componente, offerta.Uscita)))
            .OrderBy(sorgente => sorgente.componente.Attributes?.Pivot.Y ?? 0f)];

    #endregion

    #region Componenti che questa edizione non sa leggere

    /// <summary>
    /// Nomi dei componenti di AirCoDe rimasti segnaposto: il file viene da AirCoDe Pro, o da una versione piu nuova.
    /// </summary>
    /// <remarks>
    /// Grasshopper li conserva con i loro fili, ma non calcolano: le voci che pubblicherebbero, come le masse, mancano senza che nessuno lo dica.
    /// Il suo tipo IPlaceholder non e pubblico: la proprieta si legge per nome, e AirCoDe.ProveComponenti controlla che ci sia ancora.
    /// </remarks>
    internal static List<string> NonLetti(Document documento)
        => [.. documento.Objects.ObjectsByDrawOrder(false, false)
            .Where(oggetto => oggetto.GetType().GetProperty("OriginalPluginName")?.GetValue(oggetto) is string nome && nome.StartsWith("AirCoDe", StringComparison.OrdinalIgnoreCase))
            .Select(oggetto => oggetto.Nomen.Name)];

    #endregion

    #region Giri chiusi

    /// <summary>
    /// Vero se il calcolo di un oggetto ha bisogno, anche alla lontana, di un altro: attraverso i fili, le voci ascoltate o Listen.
    /// </summary>
    internal static bool DipendeDa(Document documento, Connectivity rete, IDocumentObject oggetto, ComponenteAirCoDe cercato)
    {
        HashSet<Guid> visti = [];
        Stack<IDocumentObject> daVedere = new([oggetto]);
        while (daVedere.TryPop(out IDocumentObject? corrente))
        {
            /* Un parametro di un componente vale come il componente. */
            corrente = corrente.ParentObject ?? corrente;
            if (corrente.InstanceId == cercato.InstanceId) return true;
            if (!visti.Add(corrente.InstanceId)) continue;

            foreach (ConnectiveObject prima in rete.FindImmediateInputs(corrente.InstanceId))
                if (documento.Objects.Find(prima.Id) is { } trovato) daVedere.Push(trovato);
            if (corrente is ComponenteAirCoDe componente)
                foreach (Ascolto ascolto in componente.Ascolta.Where(componente.InAscolto))
                    foreach ((ComponenteAirCoDe sorgente, _) in Sorgenti(documento, ascolto.Voce, componente))
                        daVedere.Push(sorgente);
            /* Listen cerca per nome solo se non ha gia il numero del suo Shout. */
            if (corrente is Listen { ShoutId: var numero } && numero != Guid.Empty && documento.Objects.Find(numero) is { } legato)
                daVedere.Push(legato);
            if (corrente is Listen orecchio)
                foreach (Shout voce in documento.Globals.FindShouts(orecchio.DisplayName))
                    daVedere.Push(voce);
        }
        return false;
    }

    #endregion

    #region Lettura dei valori

    /// <summary>Calcola, se serve, le sorgenti di una voce e ne raccoglie i valori.</summary>
    internal static Sentito Leggi(Document documento, Connectivity rete, Ascolto ascolto, ComponenteAirCoDe ascoltatore, Solution soluzione, CallStack pila)
    {
        List<object> valori = [];
        List<string> da = [], vuoti = [], inGiro = [];
        foreach ((ComponenteAirCoDe sorgente, int uscita) in Sorgenti(documento, ascolto.Voce, ascoltatore))
        {
            soluzione.Token.ThrowIfCancellationRequested();
            if (DipendeDa(documento, rete, sorgente, ascoltatore))
            {
                inGiro.Add(sorgente.DisplayName);
                continue;
            }
            IParameter parametro = sorgente.Parameters.Output(uscita);
            da.Add(sorgente.DisplayName);
            object[] suoi = parametro.Compute(soluzione, pila).Tree() is { } albero ? [.. albero.AllItems.Where(valore => valore is not null)] : [];
            if (suoi.Length == 0) vuoti.Add(sorgente.DisplayName);
            valori.AddRange(suoi);
        }
        return new Sentito(valori, da, vuoti, inGiro);
    }

    #endregion
}
