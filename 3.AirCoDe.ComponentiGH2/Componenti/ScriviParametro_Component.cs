using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.MasterDati;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Scrive un parametro nel master dati Excel di AirCoDe.
/// </summary>
/// <remarks>
/// Input: percorso del file Excel, codice del parametro, valore nelle unita del modello Rhino
/// e metadati di tracciabilita. Con Write a falso mostra soltanto cosa verrebbe scritto.
/// Output: diario dell'operazione, valore precedente e conferma dell'avvenuta scrittura.
/// Lettura, conversione di unita e aggiornamento delle celle stanno in
/// <see cref="ServizioScritturaParametro"/>: qui c'e solo il cablaggio dei parametri.
/// </remarks>
[IoId("b4e1c0a7-5d62-4f3b-9a18-7c4e2d0f6b31")]
public sealed class ScriviParametro_Component : ComponenteAirCoDe
{
    #region Creazione, lettura da file e icona del componente

    public ScriviParametro_Component()
        : base("Scrivi Parametro", "Scrive un parametro nel master dati Excel AirCoDe.", "Data")
    {
        // La scrittura tocca un file condiviso: le iterazioni non devono sovrapporsi.
        Threading = ThreadingState.SingleThreaded;
    }

    public ScriviParametro_Component(IReader lettore) : base(lettore)
    {
        Threading = ThreadingState.SingleThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "master-scrivi.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddText("Workbook Path", "Path", "Percorso del file master .xlsx di AirCoDe.");
        /* 1 */
        inputs.AddText("Parameter Code", "Code", "Codice del parametro da scrivere, ad esempio WNG.GEO.DIHEDRAL.");
        /* 2 */
        inputs.AddNumber("Value", "Value", "Valore da scrivere, espresso nelle unita del modello Rhino.");
        /* 3 */
        inputs.AddText("Model Unit", "Unit", "Unita del modello Rhino per questo valore: mm, cm, m, deg o rad.").Set("mm");
        /* 4 */
        inputs.AddText("Source Code", "Source", "Codice della fonte del valore, come indicato nel foglio 12_FONTI.").Set("SRC.RILIEVO.RHINO");
        /* 5 */
        inputs.AddText("Reliability", "Rel", "Affidabilita: A documento ufficiale, B disegno di terzi, C ricavato dal modello.").Set("C");
        /* 6 */
        inputs.AddText("Revision", "Rev", "Revisione da annotare accanto al valore. Vuoto per non toccare la cella.", Access.Item, Requirement.MayBeNull).Set(string.Empty);
        /* 7 */
        inputs.AddText("Note", "Note", "Nota che spiega come e stato ricavato il valore. Vuoto per non toccare la cella.", Access.Item, Requirement.MayBeNull).Set(string.Empty);
        /* 8 */
        inputs.AddBoolean("Write", "Write", "Falso mostra solo l'anteprima. Vero scrive davvero nel master.").Set(false);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */
        outputs.AddText("Log", "Log", "Descrizione dell'operazione, riga per riga.", Access.Twig);
        /* 1 */
        outputs.AddText("Previous Value", "Prev", "Valore presente nel master prima della scrittura.");
        /* 2 */
        outputs.AddBoolean("Written", "Done", "Vero se il master e stato effettivamente modificato.");
    }

    #endregion

    #region Scrittura del parametro nel master dati

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string percorsoMaster))
            return;

        if (!accesso.GetItem(1, out string codiceParametro))
            return;

        if (!accesso.GetItem(2, out double valore))
            return;

        accesso.GetItem(3, out string unitaModello);
        accesso.GetItem(4, out string codiceFonte);
        accesso.GetItem(5, out string affidabilita);
        accesso.GetItem(6, out string revisione);
        accesso.GetItem(7, out string nota);
        accesso.GetItem(8, out bool scrivi);

        RichiestaScritturaParametro richiesta = new(
            percorsoMaster,
            codiceParametro,
            valore,
            unitaModello,
            codiceFonte,
            affidabilita,
            revisione,
            nota,
            scrivi);

        EsitoScritturaParametro esito = new ServizioScritturaParametro().Esegui(richiesta, diagnostica);

        Label = esito.Stato;

        accesso.SetTwig(0, esito.Diario.ToArray(), null, null);
        accesso.SetItem(1, esito.ValorePrecedente);
        accesso.SetItem(2, esito.Scritto);
    }

    #endregion
}
