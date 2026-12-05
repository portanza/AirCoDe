using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using Grasshopper2.Components;
using Grasshopper2.UI;
using Grasshopper2.UI.Icon;
using GrasshopperIO;

namespace AirCoDe2.ComponentiGH2.Infrastruttura;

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
    }

    /// <summary>
    /// Ricostruisce il componente durante la lettura di un file Grasshopper 2.
    /// </summary>
    /// <remarks>Input: lettore del file. Output: componente ripristinato.</remarks>
    protected ComponenteAirCoDe(IReader reader) : base(reader)
    {
    }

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
    protected sealed override void Process(IDataAccess access) => EseguiProtetto(access, CancellationToken.None);

    /// <inheritdoc />
    /// <remarks>
    /// Input: una iterazione per ramo da risolvere e il gettone di annullamento.
    /// Output: ogni iterazione viene eseguita in sequenza, fermandosi se la soluzione viene
    /// annullata. Grasshopper 2 chiama questa versione quando Threading lo consente.
    /// </remarks>
    protected sealed override void Process(IDataAccess[] iterations, CancellationToken token)
    {
        foreach (IDataAccess accesso in iterations)
        {
            if (token.IsCancellationRequested)
                return;

            EseguiProtetto(accesso, token);
        }
    }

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
            Esegui(accesso, new DiagnosticaGrasshopper(accesso), annullamento);
        }
        catch (OperationCanceledException)
        {
            // Ricalcolo fermato dall'utente: non e un errore del componente.
        }
        catch (Exception eccezione)
        {
            // Un componente che solleva una eccezione fa comparire a Grasshopper un
            // messaggio generico: meglio mostrare il tipo e il testo dell'errore.
            accesso.AddError($"Errore interno ({eccezione.GetType().Name})", eccezione.Message);
        }
    }
}
