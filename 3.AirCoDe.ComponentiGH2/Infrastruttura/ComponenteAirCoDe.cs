using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Equipaggio;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Extensions;
using Grasshopper2.UI;
using Grasshopper2.UI.Icon;
using GrasshopperIO;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Base comune dei componenti AirCoDe: raccoglie tutto cio che altrimenti andrebbe
/// ripetuto in ogni componente.
/// </summary>
/// <remarks>
/// Input: nome visualizzato, descrizione e sezione della scheda; l'icona la dichiara la
/// classe derivata con <see cref="NomeIcona"/>.
/// Output: componente con capitolo "AirCoDe" gia impostato, icona risolta dai PNG
/// incorporati e un gancio sicuro per l'esecuzione. Le classi derivate implementano solo
/// <see cref="Esegui"/>, che riceve anche il gettone di annullamento della soluzione:
/// i calcoli lunghi possono interrompersi quando l'utente ferma il ricalcolo.
/// Le eccezioni non gestite non risalgono mai fino al risolutore di Grasshopper.
/// </remarks>
public abstract class ComponenteAirCoDe : Component
{
    #region Collocazione nella scheda, creazione e lettura da file

    /// <summary>Nome del capitolo della scheda, condiviso da tutti i componenti del plugin.</summary>
    protected const string Capitolo = "AirCoDe";

    /// <summary>
    /// Crea il componente con la sua descrizione e la sua collocazione nella scheda.
    /// </summary>
    /// <remarks>
    /// Input: nome sul canvas, descrizione estesa e nome della sezione.
    /// Output: componente configurato, pronto a registrare i propri parametri.
    /// </remarks>
    protected ComponenteAirCoDe(string nome, string descrizione, string sezione)
        : base(new Nomen(nome, descrizione, Capitolo, sezione))
    {
        AscoltaRimozione();
        AscoltaDocumento();
    }

    /// <summary>
    /// Ricostruisce il componente durante la lettura di un file Grasshopper 2.
    /// </summary>
    /// <remarks>
    /// Input: lettore del file. Output: componente ripristinato e, se era stato salvato con una
    /// versione che aveva meno ingressi o uscite, completato con quelli nuovi (vedi
    /// <see cref="AggiungiParametriMancanti"/>).
    /// </remarks>
    protected ComponenteAirCoDe(IReader lettore) : base(lettore)
    {
        AggiungiParametriMancanti();
        AscoltaRimozione();
        AscoltaDocumento();
    }

    #endregion

    #region Fermo dei calcoli quando il componente lascia il documento

    /// <summary>Chiama <see cref="FermaCalcoli"/> quando il componente lascia il documento.</summary>
    private void AscoltaRimozione() => DocumentChanged += (_, _) =>
    {
        if (Document is null)
            FermaCalcoli();
    };

    /// <summary>
    /// Ferma i calcoli lunghi avviati dal componente; chiamato quando viene tolto dal documento.
    /// </summary>
    /// <remarks>Di base non fa nulla: la ridefiniscono i componenti che lanciano VSPAERO.</remarks>
    protected virtual void FermaCalcoli() { }

    #endregion

    #region Etichette disegnate tutte insieme, leggibili anche da lontano

    /// <summary>Numeri delle uscite che contengono etichette: le disegna <see cref="DisegnoEtichette"/> e non Grasshopper.</summary>
    internal virtual IReadOnlyList<int> UsciteEtichette => [];

    /// <summary>Che cosa dicono le etichette di un'uscita: decide quale interruttore le mostra. Di base nessuno in particolare.</summary>
    internal virtual TipoEtichetta TipoEtichette(int uscita) => TipoEtichetta.Altro;

    /// <summary>true se le etichette hanno senso solo al loro posto, come i nomi sui pezzi di un foglio: si possono nascondere, non spostare.</summary>
    internal virtual bool EtichetteFerme => false;

    /// <summary>true se le etichette dicono dove sta un punto, come il baricentro: restano accanto al simbolo anche quando le altre escono dal disegno.</summary>
    internal virtual bool EtichetteAccanto => false;

    /// <summary>Il tipo il cui interruttore spegne tutto il disegno del componente, superfici e frecce comprese; null = spegne solo le etichette.</summary>
    internal virtual TipoEtichetta? DisegnoDelTipo => null;

    /// <summary>Vero se l'interruttore di <see cref="DisegnoDelTipo"/> e spento.</summary>
    private bool DisegnoSpento => DisegnoDelTipo is { } tipo && InterruttoriCanvas.EtichetteSpente(Document).Contains(tipo);

    /// <summary>Uscite il cui disegno si spegne con l'interruttore di un tipo, come la distribuzione di portanza; il resto del componente si vede ancora.</summary>
    internal virtual IReadOnlyDictionary<int, TipoEtichetta> DisegnoDelleUscite => new Dictionary<int, TipoEtichetta>();

    /// <summary>Le uscite di <see cref="DisegnoDelleUscite"/> con l'interruttore spento.</summary>
    private IReadOnlySet<Grasshopper2.Parameters.IParameter> UsciteSpente(IReadOnlySet<TipoEtichetta> spenti)
        => DisegnoDelleUscite.Where(uscita => uscita.Key < Parameters.OutputCount && spenti.Contains(uscita.Value)).Select(uscita => Parameters.Output(uscita.Key)).ToHashSet();

    /// <inheritdoc />
    public override void DisplayFaces(Rhino.Display.DisplayPipeline pipeline, Grasshopper2.Display.Guises guises, ref Rhino.Geometry.BoundingBox box)
    {
        if (DisegnoSpento)
            return;
        if (DisegnoDelleUscite.Count == 0 || UsciteSpente(InterruttoriCanvas.EtichetteSpente(Document)) is not { Count: > 0 } spente)
        {
            base.DisplayFaces(pipeline, guises, ref box);
            return;
        }
        foreach (Grasshopper2.Parameters.IParameter parametro in DisplayParameters)
            if (!spente.Contains(parametro))
                parametro.DisplayFaces(pipeline, guises, ref box);
    }

    /// <inheritdoc />
    public override void DisplayWires(Rhino.Display.DisplayPipeline pipeline, Grasshopper2.Display.Guises guises, ref Rhino.Geometry.BoundingBox box)
    {
        if (DisegnoSpento)
            return;
        if (UsciteEtichette.Count == 0)
        {
            base.DisplayWires(pipeline, guises, ref box);
            return;
        }

        bool visibili = DisegnoEtichette.Visibili(Document);
        double ingrandimento = DisegnoEtichette.Ingrandimento(Document);
        IReadOnlySet<TipoEtichetta> spenti = InterruttoriCanvas.EtichetteSpente(Document);
        IReadOnlySet<Grasshopper2.Parameters.IParameter> spente = UsciteSpente(spenti);
        foreach (Grasshopper2.Parameters.IParameter parametro in DisplayParameters)
        {
            if (spente.Contains(parametro))
                continue;
            int uscita = UsciteEtichette.FirstOrDefault(numero => numero < Parameters.OutputCount && ReferenceEquals(Parameters.Output(numero), parametro), -1);
            if (uscita < 0 || (visibili && EtichetteFerme))
                parametro.DisplayWires(pipeline, guises, ref box);
            else if (visibili)
                DisegnoEtichette.Consegna(pipeline, InstanceId, uscita, parametro, Selected ? guises.Selected.Curves.Colour.ToGdi() : null, ingrandimento, EtichetteAccanto, TipoEtichette(uscita), spenti);
        }
    }

    #endregion

    #region Analisi, tutte accese o tutte spente da un solo interruttore

    /// <summary>Vero per i componenti di meccanica del volo e di verifica della struttura, che partono solo con l'interruttore <see cref="InterruttoriCanvas.Analisi"/>.</summary>
    internal virtual bool Analisi => false;

    /// <summary>Gli interruttori del canvas che fanno ricalcolare il componente. Di base quello delle analisi, per chi ne fa.</summary>
    internal virtual IReadOnlyList<string> InterruttoriDiCalcolo => Analisi ? [InterruttoriCanvas.Analisi] : [];

    /// <summary>Un interruttore del canvas e cambiato, comparso o sparito. Di base non fa nulla.</summary>
    /// <remarks>Lo riceve solo chi segue il documento (<see cref="AscoltaDocumento"/>). Lo stato puo essere ancora quello di prima.</remarks>
    protected virtual void InterruttoreToccato(Grasshopper2.Parameters.Special.ToggleObject interruttore) { }

    /// <summary>Vero se il componente e un'analisi e le analisi sono spente: non calcola e per gli altri e come se non ci fosse.</summary>
    internal bool Spenta => Analisi && InterruttoriCanvas.Stato(Document, InterruttoriCanvas.Analisi) is not true;

    /// <summary>Cosa si legge su un'analisi spenta.</summary>
    protected const string TestoSpenta = $"Analyses are off: switch on the toggle \"{InterruttoriCanvas.Analisi}\".\n(Analisi spente: si accendono tutte insieme con l'interruttore \"{InterruttoriCanvas.Analisi}\", un Boolean Toggle con questo nome, in qualunque punto del canvas e senza fili.)";

    #endregion

    #region Dati presi e dati offerti senza fili

    /// <summary>Le voci che questo componente mette a disposizione di tutta la definizione, con il numero dell'uscita.</summary>
    internal virtual IReadOnlyList<(string Voce, int Uscita)> Pubblica => [];

    /// <summary>Gli ingressi che, senza filo, si riempiono da soli con una voce pubblicata da altri. Devono essere facoltativi per Grasshopper.</summary>
    internal virtual IReadOnlyList<Ascolto> Ascolta => [];

    /// <summary>Le voci sentite nell'ultimo calcolo, per numero d'ingresso.</summary>
    private Dictionary<int, Sentito> _sentiti = [];

    /// <summary>Vero se un ingresso non ha fili: solo allora ascolta. Il filo ha sempre la precedenza.</summary>
    internal bool SenzaFilo(int ingresso) => ingresso < Parameters.InputCount && Parameters.Input(ingresso).Inputs.Count == 0;

    /// <summary>Vero se in questo momento l'ingresso prende la voce dagli altri componenti.</summary>
    internal bool InAscolto(Ascolto ascolto) => ascolto.AncheConFilo || SenzaFilo(ascolto.Ingresso);

    /// <summary>Documento di cui si seguono gli eventi.</summary>
    private Document? _documentoSeguito;

    /// <summary>
    /// Tiene aggiornato chi ascolta: quando una sorgente scade, compare, sparisce o si accende, scade anche lui.
    /// </summary>
    private void AscoltaDocumento()
    {
        if (Ascolta.Count == 0 && !Analisi && DisegnoDelTipo is null && DisegnoDelleUscite.Count == 0) return;
        DocumentChanged += (_, _) =>
        {
            if (_documentoSeguito is { } vecchio)
            {
                vecchio.Objects.ObjectExpired -= SorgenteCambiata;
                vecchio.Objects.ObjectEnabledChanged -= SorgenteCambiata;
                vecchio.Objects.ObjectAdded -= SorgenteAggiunta;
                vecchio.Objects.ObjectRemoved -= SorgenteTolta;
            }
            _documentoSeguito = Document;
            if (_documentoSeguito is not { } nuovo) return;
            nuovo.Objects.ObjectExpired += SorgenteCambiata;
            nuovo.Objects.ObjectEnabledChanged += SorgenteCambiata;
            nuovo.Objects.ObjectAdded += SorgenteAggiunta;
            nuovo.Objects.ObjectRemoved += SorgenteTolta;
        };
    }

    private void SorgenteCambiata(object? mittente, ObjectEventArgs evento) => Segui(evento.Object);

    private void SorgenteAggiunta(object? mittente, AfterAddObjectEventArgs evento) => Segui(evento.Object);

    private void SorgenteTolta(object? mittente, AfterRemoveObjectEventArgs evento) => Segui(evento.Object);

    /// <summary>Un oggetto del documento e cambiato, comparso o sparito: forse c'e da ricalcolare, forse solo da ridisegnare.</summary>
    private void Segui(IDocumentObject? oggetto)
    {
        ScadiSeAscolto(oggetto);
        RidisegnaSeInterruttore(oggetto);
        if (oggetto is Grasshopper2.Parameters.Special.ToggleObject interruttore)
            InterruttoreToccato(interruttore);
    }

    /// <summary>
    /// Fa ridisegnare superfici e nastri quando si tocca un interruttore che li spegne.
    /// </summary>
    /// <remarks>
    /// Grasshopper tiene le facce in un elenco e lo rifa solo se cambia il disegno di qualche oggetto; le linee invece le ridisegna sempre. L'interruttore non
    /// ha fili e il componente non ricalcola: senza questo passo il nastro resterebbe com'era. Si rifa solo il disegno, i risultati restano.
    /// </remarks>
    private void RidisegnaSeInterruttore(IDocumentObject? oggetto)
    {
        if (oggetto is not Grasshopper2.Parameters.Special.ToggleObject interruttore || Document is not { } documento) return;
        if (!InterruttoriCanvas.EtichettePerTipo.Any(tipo => (tipo.Key == DisegnoDelTipo || DisegnoDelleUscite.Values.Contains(tipo.Key)) && InterruttoriCanvas.SiChiama(interruttore, tipo.Value))) return;
        foreach (Grasshopper2.Parameters.IParameter parametro in DisplayParameters)
            if (parametro.State.Data is { } dati)
                parametro.UpdateDisplay(dati, documento.Display.CurrentRuleSet, CancellationToken.None);
    }

    /// <summary>Vero mentre il componente sta scadendo.</summary>
    private bool _staScadendo;

    /// <summary>Scade se l'oggetto pubblica una voce che un ingresso senza filo sta ascoltando, o se e un interruttore che lo fa ricalcolare.</summary>
    /// <remarks>Se la sorgente dipende a sua volta da questo componente, scadendo farebbe scadere lui di nuovo, senza fine: la seconda volta non si risponde.</remarks>
    private void ScadiSeAscolto(IDocumentObject? oggetto)
    {
        if (_staScadendo || ReferenceEquals(oggetto, this)) return;
        bool riguarda = oggetto switch
        {
            ComponenteAirCoDe sorgente => Ascolta.Any(ascolto => InAscolto(ascolto) && sorgente.Pubblica.Any(offerta => offerta.Voce == ascolto.Voce)),
            Grasshopper2.Parameters.Special.ToggleObject interruttore => InterruttoriDiCalcolo.Any(nome => InterruttoriCanvas.SiChiama(interruttore, nome)),
            _ => false,
        };
        if (!riguarda) return;
        _staScadendo = true;
        try
        {
            Expire();
        }
        finally
        {
            _staScadendo = false;
        }
    }

    /// <inheritdoc />
    /// <remarks>Prima del calcolo raccoglie le voci degli ingressi in ascolto: qui, perche serve la soluzione in corso.</remarks>
    protected override SolutionData ComputeInternal(Solution solution, CallStack stack)
    {
        Dictionary<int, Sentito> sentiti = [];
        if (Ascolta.Count > 0 && !Spenta && Document is { } documento)
        {
            Connectivity rete = documento.Objects.Connectivity;
            foreach (Ascolto ascolto in Ascolta.Where(InAscolto))
                sentiti[ascolto.Ingresso] = RicercaVoci.Leggi(documento, rete, ascolto, this, solution, stack);
        }
        _sentiti = sentiti;
        return base.ComputeInternal(solution, stack);
    }

    /// <summary>
    /// Legge un dato singolo: dal filo se c'e, altrimenti dall'unico componente che lo pubblica.
    /// </summary>
    /// <remarks>
    /// Output: false se non c'e niente. Se i componenti che lo pubblicano sono piu d'uno non sceglie a caso: avvisa e chiede il filo.
    /// </remarks>
    protected bool LeggiOAscolta(IDataAccess accesso, int indice, IDiagnostica diagnostica, out object dato)
    {
        if (accesso.GetItem(indice, out dato) && dato is not null) return true;
        if (!_sentiti.TryGetValue(indice, out Sentito? sentito)) return false;
        string nome = Parameters.Input(indice).Nomen.Name;
        if (sentito.Da.Count > 1)
        {
            diagnostica.Avviso(nome, $"Nella definizione ci sono {sentito.Da.Count} componenti che danno {nome}: {string.Join(", ", sentito.Da)}. Per scegliere serve un filo.");
            return false;
        }
        AvvisaSeManca(sentito, nome, diagnostica);
        if (sentito.Valori.Count == 0) return false;
        dato = sentito.Valori[0];
        return true;
    }

    /// <summary>
    /// Applica alla condizione di volo la raffica di Earth Frame, se c'e: lo stesso modo per tutti i componenti che la usano.
    /// </summary>
    /// <remarks>
    /// Input: indice dell'ingresso Air Motion, volo di Wind Frame. Output: il volo nel primo istante della raffica, oppure quello dato
    /// se l'aria e ferma o il vento e costante; null, con un errore, se il dato collegato non e di Earth Frame.
    /// Senza raffiche attive non avvisa nemmeno con piu Earth Frame: darebbero tutti lo stesso risultato. Con una raffica e piu assetti
    /// serve il filo: Vwind_ass e in assi corpo e ogni assetto vuole la sua.
    /// </remarks>
    private protected Aeronautica.Aerodinamica.CondizioneVolo? ConRaffica(IDataAccess accesso, int indice, IDiagnostica diagnostica, Aeronautica.Aerodinamica.CondizioneVolo volo)
    {
        const string nome = "Air Motion";
        if (!accesso.GetItem(indice, out object dato) || dato is null)
        {
            if (!_sentiti.TryGetValue(indice, out Sentito? sentito) || !sentito.Valori.Any(valore => valore is Aeronautica.Aerodinamica.MotoAria { Raffica: true } aria && (!aria.AriaFerma || aria.Trascinamento is not null)))
                return volo;
            if (sentito.Da.Count > 1 || sentito.Valori.Count > 1)
            {
                diagnostica.Avviso(nome, "C'e una raffica, ma piu di un assetto in Earth Frame: collega con un filo l'uscita Air Motion di quello che serve. Qui si calcola senza raffica.");
                return volo;
            }
            dato = sentito.Valori[0];
        }
        if (dato is not Aeronautica.Aerodinamica.MotoAria aria)
        {
            diagnostica.Errore(nome, "Collega l'uscita Air Motion di Earth Frame.");
            return null;
        }
        if (aria.Applica(volo) is { } dopo)
            return dopo;
        diagnostica.Avviso(nome, "Con questa raffica l'aria arriverebbe da dietro: riduci Wind Speed in Earth Frame. Qui si calcola senza raffica.");
        return aria.SenzaRaffica(volo);
    }

    /// <summary>
    /// Il moto dell'aria di Earth Frame, senza applicarlo: a chi cerca un assetto o una polare serve solo sapere qual era il volo prima della raffica.
    /// </summary>
    /// <remarks>Input: indice dell'ingresso Air Motion. Output: null se non c'e, o se e di piu assetti; <see cref="Aeronautica.Aerodinamica.MotoAria.SenzaRaffica"/> da il volo.</remarks>
    private protected Aeronautica.Aerodinamica.MotoAria? LeggiMotoAria(IDataAccess accesso, int indice)
        => (accesso.GetItem(indice, out object collegato) && collegato is not null ? collegato
            : _sentiti.TryGetValue(indice, out Sentito? sentito) && sentito.Valori.Count == 1 ? sentito.Valori[0] : null) as Aeronautica.Aerodinamica.MotoAria;

    /// <summary>Tutto cio che un ingresso ha sentito, da ognuno dei componenti che pubblicano la voce; avvisa se uno non ha dato niente.</summary>
    private protected IReadOnlyList<object> Sentiti(int indice, IDiagnostica diagnostica)
    {
        Sentito sentito = _sentiti.GetValueOrDefault(indice) ?? Sentito.Niente;
        AvvisaSeManca(sentito, Parameters.Input(indice).Nomen.Name, diagnostica);
        return sentito.Valori;
    }

    /// <summary>Dice quali sorgenti mancano dal risultato e perche: senza l'avviso il conto sembrerebbe completo.</summary>
    private static void AvvisaSeManca(Sentito sentito, string nome, IDiagnostica diagnostica)
    {
        if (sentito.Vuoti.Count > 0)
            diagnostica.Avviso(nome, $"Senza risultato, quindi non contati qui: {string.Join(", ", sentito.Vuoti)}. Guarda prima i loro avvisi.");
        if (sentito.InGiro.Count > 0)
            diagnostica.Avviso(nome, $"Lasciati fuori: {string.Join(", ", sentito.InGiro.Distinct())}. Per calcolarsi usano il risultato di questo componente: il conto girerebbe in tondo.");
    }

    #endregion

    #region Icona del componente

    /// <summary>
    /// Nome del file PNG incorporato da usare come icona del componente.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: nome del file, estensione compresa, fra quelli in Icons/png.
    /// </remarks>
    protected abstract string NomeIcona { get; }

    /// <inheritdoc />
    /// <remarks>
    /// Grasshopper 2 accetta un'icona assente e mostra quella generica, ma il suo assembly
    /// non e annotato per il nullable: da qui il punto esclamativo.
    /// </remarks>
    protected override IIcon IconInternal => Icone.Carica(NomeIcona)!;

    #endregion

    #region Lettura degli ingressi facoltativi

    /// <summary>
    /// Legge una lista che puo mancare.
    /// </summary>
    /// <remarks>
    /// Input: accesso ai dati e numero dell'ingresso, con Access.Twig. Output: i valori, oppure una lista vuota se
    /// l'ingresso e vuoto. Grasshopper 2, con un ingresso a lista senza fili e senza valori, non risponde "manca" ma
    /// cade cercando il primo ramo di un albero vuoto: qui quel caso vale come lista vuota.
    /// </remarks>
    protected static T[] LeggiLista<T>(IDataAccess accesso, int ingresso)
    {
        try
        {
            return accesso.GetItemArray(ingresso, out T[] valori) && valori is not null ? valori : [];
        }
        catch (System.IndexOutOfRangeException)
        {
            return [];
        }
    }

    /// <summary>
    /// Cartella dove un programma esterno scrive i suoi file.
    /// </summary>
    /// <remarks>Input: accesso ai dati, numero dell'ingresso Working Folder, nome del programma. Output: la cartella scritta dall'utente; vuota, quella temporanea del programma.</remarks>
    protected static string LeggiCartellaLavoro(IDataAccess accesso, int ingresso, string programma)
        => accesso.GetItem(ingresso, out string scelta) && !string.IsNullOrWhiteSpace(scelta) ? scelta
            : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", programma);

    /// <summary>
    /// Legge da un ingresso ad albero gli oggetti di un tipo, per esempio longheroni o rivestimenti.
    /// </summary>
    /// <remarks>
    /// Output: la lista (vuota se l'ingresso non e collegato); valido = false con errore se arriva un oggetto di un altro tipo.
    /// </remarks>
    protected List<T> Elementi<T>(IDataAccess accesso, int indice, string ingresso, string componente, IDiagnostica diagnostica, out bool valido)
    {
        valido = true;
        if (!accesso.GetTree(indice, out Grasshopper2.Data.Tree<object> albero) || albero is null)
            return [];

        object[] oggetti = [.. albero.AllItems.Where(oggetto => oggetto is not null)];
        if (oggetti.Length == 0)
            AvvisaSeVuoto(indice, ingresso, componente, diagnostica);
        if (oggetti.Any(oggetto => oggetto is not T))
        {
            diagnostica.Errore(ingresso, $"Collega le uscite del componente {componente}.");
            valido = false;
            return [];
        }

        return [.. oggetti.Cast<T>()];
    }

    /// <summary>
    /// Legge un dato singolo che puo mancare, dal filo o, se l'ingresso ascolta, dal componente che lo pubblica.
    /// </summary>
    /// <remarks>
    /// Input: sorgente = l'uscita da collegare, come "del componente Material". Output: true con il dato, o con null se l'ingresso e vuoto;
    /// false con errore se arriva un oggetto di un altro tipo.
    /// </remarks>
    protected bool LeggiFacoltativo<T>(IDataAccess accesso, int indice, string ingresso, string sorgente, IDiagnostica diagnostica, out T? dato) where T : class
    {
        dato = null;
        if (!LeggiOAscolta(accesso, indice, diagnostica, out object letto)) return true;
        dato = letto as T;
        if (dato is null)
            diagnostica.Errore(ingresso, $"Collega l'uscita {sorgente}.");
        return dato is not null;
    }

    /// <summary>Le definizioni delle superfici portanti lette da un ingresso a lista, nell'ordine dato; null, con l'errore, se un elemento non lo e.</summary>
    /// <remarks>Input: elementi letti, nome dell'ingresso, componenti da collegare per il testo dell'errore. Output: lista vuota se non c'e nessun elemento.</remarks>
    private protected static List<DefinizioneAla>? ComeSuperfici(IEnumerable<object?> elementi, string ingresso, string sorgenti, IDiagnostica diagnostica)
    {
        List<DefinizioneAla> superfici = [];
        foreach (object? elemento in elementi)
        {
            if (!AlaConProfili.Prova(elemento, out AlaConProfili superficie))
            {
                diagnostica.Errore(ingresso, $"Un elemento non e una definizione di superficie: collega {sorgenti}.");
                return null;
            }
            superfici.Add(superficie.Definizione);
        }
        return superfici;
    }

    /// <summary>I posti dei piloti, dal naso alla coda; null, con l'errore, se mancano o se arriva un altro dato.</summary>
    /// <remarks>Input: indice dell'ingresso Pilots, testo dell'errore quando non c'e nessun pilota. Senza fili prende tutti i Pilot.</remarks>
    private protected PostoPilota[]? LeggiPiloti(IDataAccess accesso, int indice, string seManca, IDiagnostica diagnostica)
    {
        List<object> dati = accesso.GetTree(indice, out Grasshopper2.Data.Tree<object> albero) && albero is not null ? [.. albero.AllItems.Where(dato => dato is not null)] : [];
        if (dati.Count == 0) dati = [.. Sentiti(indice, diagnostica)];
        if (dati.Count == 0 || dati.Any(dato => dato is not PostoPilota))
        {
            diagnostica.Errore("Pilots", dati.Count == 0 ? seManca : "Collega l'uscita Seat del componente Pilot.");
            return null;
        }
        return [.. dati.Cast<PostoPilota>().OrderBy(posto => posto.Anche.Y)];
    }

    /// <summary>
    /// Avvisa se un ingresso facoltativo ha un filo ma il filo non porta niente.
    /// </summary>
    /// <remarks>Senza l'avviso il componente calcola come se l'ingresso non ci fosse e il risultato sembra giusto.</remarks>
    protected void AvvisaSeVuoto(int indice, string ingresso, string componente, IDiagnostica diagnostica)
    {
        if (Parameters.Input(indice).Inputs.Count > 0)
            diagnostica.Avviso(ingresso, $"{ingresso} e collegato ma non da un risultato: guarda prima il componente {componente}. Qui si calcola senza.");
    }

    /// <summary>
    /// Legge la condizione di volo per un'analisi; null con l'errore se manca.
    /// </summary>
    /// <remarks>
    /// L'ingresso e facoltativo per Grasshopper, cosi quando e vuoto il componente parte lo stesso e puo dire che cosa manca.
    /// Avvisa anche se il baricentro e rimasto nell'origine di Rhino, dove di solito sta il naso o la radice dell'ala.
    /// </remarks>
    protected CondizioneVolo? LeggiCondizione(IDataAccess accesso, int indice, IDiagnostica diagnostica)
    {
        if (!LeggiOAscolta(accesso, indice, diagnostica, out object dato))
        {
            diagnostica.Errore("Flight Condition", "Manca la condizione di volo: serve un componente Wind Frame, con la velocita in Vinf in m/s. Con piu di un Wind Frame serve anche il filo.");
            return null;
        }
        if (dato is not CondizioneVolo condizione)
        {
            diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame (con Vinf).");
            return null;
        }
        if (condizione.PoloNelDatum)
            diagnostica.Avviso("Origin", "Il baricentro e nell'origine di Rhino: momenti e stabilita sono calcolati li. Se non e voluto, collega un punto a Origin del Wind Frame; per cominciare va bene Aerodynamic Centre di Wing.");
        return condizione;
    }

    #endregion

    #region Esecuzione delle iterazioni ed errori mostrati sul componente

    /// <summary>
    /// Esegue il lavoro del componente.
    /// </summary>
    /// <remarks>
    /// Input: accesso ai dati della soluzione, canale di diagnostica da passare agli
    /// algoritmi e gettone di annullamento. Output: le uscite scritte sull'accesso ai dati.
    /// </remarks>
    protected abstract void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento);

    /// <inheritdoc />
    /// <remarks>
    /// Esiste solo perche Grasshopper 2 la richiede: il lavoro passa sempre dalla versione
    /// a lotti, che e quella che porta con se il gettone di annullamento.
    /// </remarks>
    protected sealed override void Process(IDataAccess access) => Process([access], CancellationToken.None);

    /// <inheritdoc />
    /// <remarks>
    /// Input: una iterazione per ramo da risolvere e il gettone di annullamento.
    /// Output: ogni iterazione viene eseguita in sequenza, fermandosi se la soluzione viene
    /// annullata. Grasshopper 2 chiama questa versione quando Threading lo consente.
    /// </remarks>
    protected sealed override void Process(IDataAccess[] iterations, CancellationToken token)
    {
        ApriGiro(token, iterations.Length);
        foreach (IDataAccess accesso in iterations)
        {
            if (token.IsCancellationRequested)
                return;

            EseguiProtetto(accesso, token);
        }

        ChiudiGiro(token);
    }

    /// <summary>
    /// Chiamato prima delle iterazioni di una soluzione.
    /// </summary>
    /// <remarks>Input: gettone della soluzione, numero di iterazioni (0 se manca un ingresso). Di base nulla.</remarks>
    protected virtual void ApriGiro(CancellationToken gettone, int iterazioni) { }

    /// <summary>Chiamato quando tutte le iterazioni sono state eseguite, non se la soluzione e annullata.</summary>
    protected virtual void ChiudiGiro(CancellationToken gettone) { }

    /// <summary>
    /// Esegue una iterazione trasformando ogni eccezione in un errore sul componente.
    /// </summary>
    /// <remarks>
    /// Input: accesso ai dati della singola iterazione e gettone di annullamento.
    /// Output: le uscite scritte; un annullamento non viene segnalato come errore, perche
    /// e una scelta dell'utente e non un guasto.
    /// </remarks>
    private void EseguiProtetto(IDataAccess accesso, CancellationToken annullamento)
    {
        try
        {
            if (!IngressiAggiornati())
            {
                accesso.AddError("Componente di una versione precedente",
                    "Ingressi o uscite sono cambiati in questa versione di AirCoDe: trascina di nuovo il componente dalla barra e ricollega i fili.");
                return;
            }

            if (Spenta)
            {
                accesso.AddRemark(InterruttoriCanvas.Analisi, TestoSpenta);
                return;
            }

            Esegui(accesso, new DiagnosticaGrasshopper(accesso), annullamento);
        }
        catch (OperationCanceledException)
        {
            // Ricalcolo fermato dall'utente: non e un errore del componente.
        }
        catch (Exception eccezione)
        {
            // Un componente che solleva una eccezione fa comparire a Grasshopper un
            // messaggio generico: meglio mostrare il tipo, il testo dell'errore e i primi
            // metodi attraversati, cosi si capisce dove e successo senza il debugger.
            accesso.AddError($"Errore interno ({eccezione.GetType().Name})", $"{eccezione.Message}\n{PrimeRigheStack(eccezione)}");
        }
    }

    /// <summary>
    /// Prime righe della pila delle chiamate di un'eccezione, per il messaggio sul componente.
    /// </summary>
    /// <remarks>
    /// Input: eccezione. Output: al massimo 4 righe "at Metodo(...)", senza i percorsi dei file.
    /// </remarks>
    private static string PrimeRigheStack(Exception eccezione)
    {
        string[] righe = (eccezione.StackTrace ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return string.Join("\n", righe.Take(4).Select(riga =>
        {
            // Da " in " comincia il percorso del file sorgente, che all'utente non serve.
            int inizioPercorso = riga.IndexOf(" in ", StringComparison.Ordinal);
            return (inizioPercorso > 0 ? riga[..inizioPercorso] : riga).Trim();
        }));
    }

    #endregion

    #region Aggiornamento dei componenti salvati con una versione precedente

    /// <summary>Firma degli ingressi e delle uscite di un componente appena creato, per tipo.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, string> FirmeAttuali = new();

    /// <summary>
    /// Dice se ingressi e uscite di questo componente sono quelli della versione installata.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: true se coincidono (o se il confronto non si puo fare).
    /// GH2 rilegge dal file .ghz gli ingressi cosi come erano salvati (nome, tipo di accesso):
    /// un componente salvato con una versione precedente tiene i vecchi ingressi anche dopo
    /// l'aggiornamento e leggerli con gli indici nuovi darebbe errori incomprensibili.
    /// Si confronta quindi la firma (nomi e accessi) con quella di un componente nuovo dello
    /// stesso tipo, creato una sola volta per tipo.
    /// </remarks>
    private bool IngressiAggiornati()
    {
        string attuale = FirmeAttuali.GetOrAdd(GetType(), tipo =>
        {
            try
            {
                return Activator.CreateInstance(tipo) is ComponenteAirCoDe nuovo ? nuovo.Firma() : string.Empty;
            }
            catch (Exception)
            {
                // Se non si riesce a creare un componente di confronto, non si blocca nulla.
                return string.Empty;
            }
        });

        return attuale.Length == 0 || attuale == Firma();
    }

    /// <summary>
    /// Nomi degli ingressi che le versioni precedenti avevano e questa non ha piu: aprendo un vecchio file si tolgono da soli, con i loro fili.
    /// </summary>
    /// <remarks>Si dichiarano qui perche un ingresso non sparisca mai per sbaglio, per esempio dopo un cambio di nome.</remarks>
    internal virtual IReadOnlyList<string> IngressiTolti => [];

    /// <summary>Lo stesso per le uscite: nomi di quelle che la versione installata non ha piu.</summary>
    internal virtual IReadOnlyList<string> UsciteTolte => [];

    /// <summary>Ingressi tolti da ogni componente che li aveva: l'altezza delle etichette e una sola per tutto il canvas (<see cref="DisegnoEtichette"/>).</summary>
    private static readonly string[] ToltiDaTutti = ["Label Size"];

    /// <summary>
    /// Aggiorna un componente letto da un file salvato con una versione precedente.
    /// </summary>
    /// <remarks>
    /// Input: nessuno (il componente appena letto). Output: gli ingressi di <see cref="IngressiTolti"/> e le uscite di <see cref="UsciteTolte"/> spariscono; quelli che la versione
    /// installata ha in piu vengono aggiunti al loro posto, le uscite in piu in coda, con i loro valori predefiniti; fili e
    /// valori interni degli altri restano intatti.
    /// Il componente prende dalla versione installata il suo nome e la sua spiegazione, che GH2 salva nel file: senza, un vecchio
    /// file mostrerebbe per sempre il testo di quando fu creato. Il nome scritto a mano dall'utente resta.
    /// Gli ingressi esistenti prendono dalla versione installata descrizione, obbligo e voci dei menu, che GH2
    /// salva nel file: senza, una voce nuova di un menu non si vedrebbe.
    /// Si aggiorna solo se gli ingressi salvati, senza quelli tolti, stanno tutti fra quelli attuali con lo stesso nome, lo stesso
    /// accesso e nello stesso ordine e le uscite salvate sono l'inizio di quelle attuali. Solo un'uscita puo passare da un valore a piu
    /// valori: prende l'accesso nuovo e tiene i suoi fili. In ogni altro caso non si tocca nulla e resta il blocco di
    /// <see cref="IngressiAggiornati"/>, che chiede di sostituire il componente a mano.
    /// I parametri mancanti si prendono da un componente nuovo dello stesso tipo: si staccano da
    /// quello e si attaccano a questo con Parameters.AddInput/AddOutput (API di GH2).
    /// </remarks>
    private void AggiungiParametriMancanti()
    {
        try
        {
            if (Activator.CreateInstance(GetType()) is not ComponenteAirCoDe nuovo)
                return;

            RiallineaTesto(this, nuovo);

            Grasshopper2.Parameters.IParameter[] usciteTolte = [.. Parameters.Outputs.Where(uscita => UsciteTolte.Contains(uscita.Nomen.Name))];
            string[] usciteTenute = [.. Parameters.Outputs.Except(usciteTolte).Select(uscita => uscita.Nomen.Name)];
            if (!usciteTenute.SequenceEqual(nuovo.Parameters.Outputs.Take(usciteTenute.Length).Select(uscita => uscita.Nomen.Name)))
                return;

            /* Prima si controlla che i salvati trovino tutti il loro posto; solo dopo si tocca il componente. */
            Grasshopper2.Parameters.IParameter[] attuali = [.. nuovo.Parameters.Inputs], salvati = [.. Parameters.Inputs];
            Grasshopper2.Parameters.IParameter[] tolti = [.. salvati.Where(salvato => IngressiTolti.Concat(ToltiDaTutti).Contains(salvato.Nomen.Name) && !attuali.Any(attuale => Uguale(salvato, attuale)))];
            Grasshopper2.Parameters.IParameter[] tenuti = [.. salvati.Except(tolti)];
            bool[] mancanti = new bool[attuali.Length];
            int trovati = 0;
            for (int i = 0; i < attuali.Length; i++)
                if (trovati < tenuti.Length && Uguale(tenuti[trovati], attuali[i])) trovati++;
                else mancanti[i] = true;
            if (trovati != tenuti.Length)
                return;

            foreach (var parametro in tolti)
                Parameters.RemoveInput(parametro, null);
            foreach (var parametro in usciteTolte)
                Parameters.RemoveOutput(parametro, null);
            for (int i = 0; i < attuali.Length; i++)
                if (mancanti[i])
                {
                    nuovo.Parameters.RemoveInput(attuali[i], null);
                    Parameters.AddInput(attuali[i], i, null);
                }
                else
                    Riallinea(Parameters.Input(i), attuali[i]);

            for (int i = 0; i < Parameters.OutputCount; i++)
            {
                RiallineaTesto(Parameters.Output(i), nuovo.Parameters.Output(i));
                if (Parameters.Output(i).Access != nuovo.Parameters.Output(i).Access && Parameters.Output(i) is Grasshopper2.Parameters.AbstractParameter uscita)
                    uscita.OverrideAccess(nuovo.Parameters.Output(i).Access);
            }

            var uscite = nuovo.Parameters.Outputs.Skip(Parameters.OutputCount).ToList();

            foreach (var parametro in uscite)
            {
                nuovo.Parameters.RemoveOutput(parametro, null);
                Parameters.AddOutput(parametro, null);
            }
        }
        catch (Exception)
        {
            // Se l'aggiornamento non riesce resta il controllo IngressiAggiornati, che lo segnala.
        }

        static bool Uguale(Grasshopper2.Parameters.IParameter salvato, Grasshopper2.Parameters.IParameter attuale)
            => salvato.Nomen.Name == attuale.Nomen.Name && salvato.Access == attuale.Access;

        static void RiallineaTesto(Grasshopper2.Doc.IDocumentObject salvato, Grasshopper2.Doc.IDocumentObject attuale)
        {
            if (salvato.Nomen.Info != attuale.Nomen.Info)
                salvato.ModifyNameAndInfo(attuale.Nomen.Name, attuale.Nomen.Info);
        }

        static void Riallinea(Grasshopper2.Parameters.IParameter salvato, Grasshopper2.Parameters.IParameter attuale)
        {
            RiallineaTesto(salvato, attuale);
            salvato.Requirement = attuale.Requirement;

            /* Solo i menu dei componenti: senza voci nella versione installata non si tocca nulla. */
            if (attuale.PresetsWeak is { Count: > 0 } voci && salvato.PresetsWeak is { } vecchie && !vecchie.Names.SequenceEqual(voci.Names))
            {
                vecchie.Clear();
                vecchie.TryCopyFrom(voci);
            }
        }
    }

    /// <summary>Nomi e accessi di ingressi e uscite, in ordine, in una stringa.</summary>
    private string Firma()
    {
        IEnumerable<string> ingressi = Enumerable.Range(0, Parameters.InputCount)
            .Select(i => $"{Parameters.Input(i).Nomen.Name}:{Parameters.Input(i).Access}");
        IEnumerable<string> uscite = Enumerable.Range(0, Parameters.OutputCount)
            .Select(i => $"{Parameters.Output(i).Nomen.Name}:{Parameters.Output(i).Access}");
        return string.Join("|", ingressi) + "=>" + string.Join("|", uscite);
    }

    #endregion
}
