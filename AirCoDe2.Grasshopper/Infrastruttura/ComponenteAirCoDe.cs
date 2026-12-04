using System;
using AirCoDe2.Aeronautica.Diagnostica;
using Grasshopper2.Components;
using Grasshopper2.UI;
using Grasshopper2.UI.Icon;
using GrasshopperIO;

namespace AirCoDe2.Infrastruttura;

/// <summary>
/// Base comune dei componenti AirCoDe2: raccoglie tutto cio che altrimenti andrebbe
/// ripetuto in ogni componente.
/// </summary>
/// <remarks>
/// Input: nome visualizzato, descrizione, sezione della scheda e nome del file icona.
/// Output: componente con capitolo "AirCoDe2" gia impostato, icona risolta dai PNG
/// incorporati e un gancio sicuro per l'esecuzione. Le classi derivate implementano solo
/// Esegui, mentre Process si occupa di adattare la diagnostica e di non lasciare mai
/// risalire una eccezione fino al risolutore di Grasshopper.
/// </remarks>
public abstract class ComponenteAirCoDe : Component
{
    /// <summary>Nome del capitolo della scheda, condiviso da tutti i componenti del plugin.</summary>
    protected const string Capitolo = "AirCoDe2";

    private readonly string nomeIcona;

    /// <summary>
    /// Crea il componente con la sua descrizione e la sua icona.
    /// </summary>
    /// <remarks>
    /// Input: nome sul canvas, descrizione estesa, nome della sezione nella scheda e
    /// nome del file PNG incorporato da usare come icona.
    /// Output: componente configurato, pronto a registrare i propri parametri.
    /// </remarks>
    protected ComponenteAirCoDe(string nome, string descrizione, string sezione, string nomeIcona)
        : base(new Nomen(nome, descrizione, Capitolo, sezione))
    {
        this.nomeIcona = nomeIcona;
    }

    /// <summary>
    /// Ricostruisce il componente durante la lettura di un file Grasshopper 2.
    /// </summary>
    /// <remarks>
    /// Input: lettore del file. Output: componente ripristinato. Il nome dell'icona viene
    /// riletto dalla classe derivata tramite <see cref="NomeIconaPredefinito"/>, perche in
    /// questo percorso il costruttore con i parametri descrittivi non viene invocato.
    /// </remarks>
    protected ComponenteAirCoDe(IReader reader) : base(reader)
    {
        nomeIcona = NomeIconaPredefinito;
    }

    /// <summary>
    /// Nome del file PNG incorporato da usare quando il componente viene ricostruito da file.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: nome del file icona della classe derivata.
    /// </remarks>
    protected abstract string NomeIconaPredefinito { get; }

    /// <inheritdoc />
    /// <remarks>
    /// Grasshopper 2 accetta un'icona assente e mostra quella generica, ma il suo assembly
    /// non e annotato per il nullable: da qui il punto esclamativo.
    /// </remarks>
    protected override IIcon IconInternal => Icone.Carica(nomeIcona ?? NomeIconaPredefinito)!;

    /// <summary>
    /// Esegue il lavoro del componente.
    /// </summary>
    /// <remarks>
    /// Input: accesso ai dati della soluzione e canale di diagnostica da passare agli
    /// algoritmi geometrici. Output: le uscite scritte sull'accesso ai dati. Le eccezioni
    /// non gestite vengono intercettate da Process e trasformate in un errore sul componente.
    /// </remarks>
    protected abstract void Esegui(IDataAccess accesso, IDiagnostica diagnostica);

    /// <inheritdoc />
    protected sealed override void Process(IDataAccess access)
    {
        DiagnosticaGrasshopper diagnostica = new(access);

        try
        {
            Esegui(access, diagnostica);
        }
        catch (Exception eccezione)
        {
            // Un componente che solleva una eccezione fa comparire a Grasshopper un
            // messaggio generico: meglio mostrare il tipo e il testo dell'errore.
            access.AddError(
                $"Errore interno ({eccezione.GetType().Name})",
                eccezione.Message);
        }
    }
}
