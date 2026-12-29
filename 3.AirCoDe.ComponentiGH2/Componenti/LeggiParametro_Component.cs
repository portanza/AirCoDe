using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.MasterDati;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe.Componenti;

/// <summary>
/// Legge un parametro dal master dati Excel di AirCoDe.
/// </summary>
/// <remarks>
/// Input: percorso del file Excel .xlsx e codice stabile del parametro nel foglio 02_PARAMETRI.
/// Output: codice, descrizione, valore testuale e numerico, formula, unita, tipo, revisione,
/// uso e note. La lettura del file e la mappatura della riga restano in AirCoDe.Aeronautica:
/// qui c'e solo il cablaggio dei parametri.
/// </remarks>
[IoId("7c8f8d52-17f9-4c80-81f3-38402e64064e")]
public sealed class LeggiParametro_Component : ComponenteAirCoDe
{
    #region Creazione, lettura da file e icona del componente

    public LeggiParametro_Component()
        : base("Leggi Parametro", "This component reads one piece of data, for example the scale, from the Excel file where the data of the project are collected, so that it does not have to be typed again on the canvas. The file needs a sheet called 02_PARAMETRI with one row for each piece of data, and in its heading a column called Codice with the code that identifies each row. Parameter Code chooses the row, and the outputs give its value, unit, description and notes. The file is only read and never changed: Scrivi Parametro is the component that writes in it.\n(Questo componente legge un dato, per esempio la scala, dal file Excel in cui sono raccolti i dati del progetto, cosi non serve riscriverlo sul canvas. Il file deve avere un foglio di nome 02_PARAMETRI con una riga per ogni dato e nell'intestazione una colonna di nome Codice con la sigla che distingue ogni riga. Parameter Code sceglie la riga e le uscite ne mostrano valore, unita di misura, descrizione e note. Il file viene solo letto e non cambia mai: per scriverci c'e Scrivi Parametro.)", "Data")
    {
    }

    public LeggiParametro_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "master-leggi.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddText("Workbook Path", "Path", "Percorso del file master .xlsx di AirCoDe.");
        /* 1 */
        inputs.AddText("Parameter Code", "Code", "Codice del parametro da leggere, ad esempio PRJ.SCALA.");
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Code", "Code", "Codice stabile del parametro.");
        /* 1 */ outputs.AddText("Description", "Desc", "Descrizione leggibile del parametro.");
        /* 2 */ outputs.AddText("Value Text", "Text", "Valore come testo letto dal workbook.");
        /* 3 */ outputs.AddNumber("Value Number", "Num", "Valore numerico, se il valore letto e convertibile.");
        /* 4 */ outputs.AddText("Formula", "Formula", "Formula Excel presente nella cella Valore, se disponibile.");
        /* 5 */ outputs.AddText("Unit", "Unit", "Unita di misura del parametro.");
        /* 6 */ outputs.AddText("Type", "Type", "Tipo del parametro, ad esempio Input o Derivato.");
        /* 7 */ outputs.AddText("Revision", "Rev", "Revisione del master dati associata al parametro.");
        /* 8 */ outputs.AddText("Used By", "Used", "Fogli o moduli che usano il parametro.");
        /* 9 */ outputs.AddText("Notes", "Notes", "Note del parametro.");
    }

    #endregion

    #region Lettura del parametro dal master dati

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out string percorsoMaster))
            return;

        if (!accesso.GetItem(1, out string codiceParametro))
            return;

        if (!GuardiaMasterDati.ProvaValidaAccesso(percorsoMaster, codiceParametro, diagnostica))
            return;

        ParametroAeronautico parametro;

        try
        {
            parametro = new LettoreMasterDatiExcel().LeggiParametro(percorsoMaster, codiceParametro);
        }
        catch (Exception eccezione)
            when (eccezione is IOException or InvalidDataException or KeyNotFoundException or ArgumentException)
        {
            diagnostica.Errore("Lettura non riuscita", eccezione.Message);
            return;
        }

        accesso.SetItem(0, parametro.Codice);
        accesso.SetItem(1, parametro.Descrizione);
        accesso.SetItem(2, parametro.ValoreTesto);

        if (parametro.ValoreNumerico.HasValue)
            accesso.SetItem(3, parametro.ValoreNumerico.Value);

        accesso.SetItem(4, parametro.Formula);
        accesso.SetItem(5, parametro.Unita);
        accesso.SetItem(6, parametro.Tipo);
        accesso.SetItem(7, parametro.Revisione);
        accesso.SetItem(8, parametro.UsatoDa);
        accesso.SetItem(9, parametro.Note);
    }

    #endregion
}
