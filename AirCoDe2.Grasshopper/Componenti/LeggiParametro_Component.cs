using System;
using System.Collections.Generic;
using System.IO;
using AirCoDe2.Aeronautica.Diagnostica;
using AirCoDe2.Aeronautica.MasterDati;
using AirCoDe2.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;

namespace AirCoDe2.Componenti;

/// <summary>
/// Legge un parametro dal master dati Excel di AirCoDe2.
/// </summary>
/// <remarks>
/// Input: percorso del workbook .xlsx e codice stabile del parametro nel foglio 02_PARAMETRI.
/// Output: codice, descrizione, valore testuale e numerico, formula, unita, tipo, revisione,
/// uso e note. La lettura del file e la mappatura della riga restano in AirCoDe2.Aeronautica:
/// qui c'e solo il cablaggio dei parametri.
/// </remarks>
[IoId("7c8f8d52-17f9-4c80-81f3-38402e64064e")]
public sealed class LeggiParametro_Component : ComponenteAirCoDe
{
    public LeggiParametro_Component()
        : base("Leggi Parametro", "Legge un parametro dal master dati Excel AirCoDe2.", "Data", NomeIcona)
    {
    }

    public LeggiParametro_Component(IReader reader) : base(reader) { }

    private const string NomeIcona = "master-leggi.png";

    /// <inheritdoc />
    protected override string NomeIconaPredefinito => NomeIcona;

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */
        inputs.AddText("Workbook Path", "Path", "Percorso del file master .xlsx di AirCoDe2.");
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

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica)
    {
        if (!accesso.GetItem(0, out string percorsoWorkbook))
            return;

        if (!accesso.GetItem(1, out string codiceParametro))
            return;

        if (!GuardiaMasterDati.ProvaValidaAccesso(percorsoWorkbook, codiceParametro, diagnostica))
            return;

        ParametroAeronautico parametro;

        try
        {
            parametro = new LettoreMasterDatiExcel().LeggiParametro(percorsoWorkbook, codiceParametro);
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
}
