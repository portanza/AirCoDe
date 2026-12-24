using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using Grasshopper2.Components;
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

    #region Lettura delle liste facoltative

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
    /// Legge da un ingresso ad albero gli oggetti di un tipo, per esempio longheroni o rivestimenti.
    /// </summary>
    /// <remarks>
    /// Output: la lista (vuota se l'ingresso non e collegato); valido = false con errore se arriva un oggetto di un altro tipo.
    /// </remarks>
    protected static List<T> Elementi<T>(IDataAccess accesso, int indice, string ingresso, string componente, IDiagnostica diagnostica, out bool valido)
    {
        valido = true;
        if (!accesso.GetTree(indice, out Grasshopper2.Data.Tree<object> albero) || albero is null)
            return [];

        object[] oggetti = [.. albero.AllItems.Where(oggetto => oggetto is not null)];
        if (oggetti.Any(oggetto => oggetto is not T))
        {
            diagnostica.Errore(ingresso, $"Collega le uscite del componente {componente}.");
            valido = false;
            return [];
        }

        return [.. oggetti.Cast<T>()];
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
    /// l'aggiornamento, e leggerli con gli indici nuovi darebbe errori incomprensibili.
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
    /// Aggiorna un componente letto da un file salvato con una versione precedente.
    /// </summary>
    /// <remarks>
    /// Input: nessuno (il componente appena letto). Output: ingressi e uscite che la versione
    /// installata ha in piu IN CODA vengono aggiunti, con i loro valori predefiniti; fili e
    /// valori interni di quelli esistenti restano intatti.
    /// Gli ingressi esistenti prendono dalla versione installata descrizione, obbligo e voci dei menu, che GH2
    /// salva nel file: senza, una voce nuova di un menu non si vedrebbe.
    /// Regola del progetto: i parametri nuovi si aggiungono sempre in coda. Si aggiorna quindi
    /// solo se ingressi e uscite salvati sono l'inizio esatto (stessi nomi, stesso accesso, stesso
    /// ordine) di quelli attuali. Solo un'uscita puo passare da un valore a piu valori: prende l'accesso nuovo e
    /// tiene i suoi fili. Se qualcosa e stato tolto, rinominato o spostato, non si tocca
    /// nulla e resta il blocco di <see cref="IngressiAggiornati"/>, che chiede di sostituire il
    /// componente a mano.
    /// I parametri mancanti si prendono da un componente nuovo dello stesso tipo: si staccano da
    /// quello e si attaccano a questo con Parameters.AddInput/AddOutput (API di GH2).
    /// </remarks>
    private void AggiungiParametriMancanti()
    {
        try
        {
            if (Activator.CreateInstance(GetType()) is not ComponenteAirCoDe nuovo)
                return;

            int ingressiNuovi = nuovo.Parameters.InputCount - Parameters.InputCount;
            int usciteNuove = nuovo.Parameters.OutputCount - Parameters.OutputCount;
            if (ingressiNuovi < 0 || usciteNuove < 0)
                return;

            for (int i = 0; i < Parameters.InputCount; i++)
                if (!Uguale(Parameters.Input(i), nuovo.Parameters.Input(i)))
                    return;
            for (int i = 0; i < Parameters.OutputCount; i++)
                if (Parameters.Output(i).Nomen.Name != nuovo.Parameters.Output(i).Nomen.Name)
                    return;

            for (int i = 0; i < Parameters.InputCount; i++)
                Riallinea(Parameters.Input(i), nuovo.Parameters.Input(i));
            for (int i = 0; i < Parameters.OutputCount; i++)
            {
                RiallineaTesto(Parameters.Output(i), nuovo.Parameters.Output(i));
                if (Parameters.Output(i).Access != nuovo.Parameters.Output(i).Access && Parameters.Output(i) is Grasshopper2.Parameters.AbstractParameter uscita)
                    uscita.OverrideAccess(nuovo.Parameters.Output(i).Access);
            }

            var ingressi = Enumerable.Range(Parameters.InputCount, ingressiNuovi).Select(i => nuovo.Parameters.Input(i)).ToList();
            var uscite = Enumerable.Range(Parameters.OutputCount, usciteNuove).Select(i => nuovo.Parameters.Output(i)).ToList();

            foreach (var parametro in ingressi)
                nuovo.Parameters.RemoveInput(parametro, null);
            foreach (var parametro in uscite)
                nuovo.Parameters.RemoveOutput(parametro, null);

            foreach (var parametro in ingressi)
                Parameters.AddInput(parametro, null);
            foreach (var parametro in uscite)
                Parameters.AddOutput(parametro, null);
        }
        catch (Exception)
        {
            // Se l'aggiornamento non riesce resta il controllo IngressiAggiornati, che lo segnala.
        }

        static bool Uguale(Grasshopper2.Parameters.IParameter salvato, Grasshopper2.Parameters.IParameter attuale)
            => salvato.Nomen.Name == attuale.Nomen.Name && salvato.Access == attuale.Access;

        static void RiallineaTesto(Grasshopper2.Parameters.IParameter salvato, Grasshopper2.Parameters.IParameter attuale)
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
