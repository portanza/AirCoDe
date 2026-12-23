using System;
using System.Collections.Generic;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Costruisce i metadati che viaggiano insieme alla geometria prodotta dai componenti.
/// </summary>
/// <remarks>
/// Input: coppie nome e valore, per esempio la stazione di un'ala o il nome di un profilo.
/// Output: un <see cref="MetaData"/> pronto da passare a SetItem o SetTwig. I valori nulli
/// e quelli di tipo non supportato vengono saltati invece di far fallire il componente.
/// Esiste perche costruire un MetaData a mano richiede tre passaggi ogni volta.
/// </remarks>
internal static class DatiAggiuntivi
{
    #region Metadati dalle coppie nome e valore

    /// <summary>
    /// Crea i metadati a partire dalle coppie indicate.
    /// </summary>
    /// <remarks>
    /// Input: coppie di nome e valore. Output: i metadati corrispondenti, oppure
    /// <see cref="MetaData.Empty"/> se nessuna coppia e utilizzabile.
    /// </remarks>
    internal static MetaData Da(params (string Nome, object? Valore)[] voci)
    {
        List<(MetaName, MetaValue)> coppie = new(voci.Length);

        foreach ((string nome, object? valore) in voci)
        {
            if (valore is null)
                continue;

            if (MetaValue.TryCreate(valore, out MetaValue convertito, out _))
                coppie.Add((new MetaName(nome), convertito));
        }

        return coppie.Count == 0 ? MetaData.Empty : new MetaData([.. coppie]);
    }

    #endregion

    #region Metadati ripetuti su una serie

    /// <summary>
    /// Ripete gli stessi metadati per ogni elemento di una serie.
    /// </summary>
    /// <remarks>
    /// Input: numero di elementi e metadati da applicare.
    /// Output: array della lunghezza richiesta, da passare a SetTwig.
    /// </remarks>
    internal static MetaData[] Ripeti(int quantita, MetaData dati)
    {
        MetaData[] serie = new MetaData[quantita];
        Array.Fill(serie, dati);
        return serie;
    }

    #endregion
}

/// <summary>
/// Riporta a Grasshopper 2 l'avanzamento di un calcolo lungo.
/// </summary>
/// <remarks>
/// Input: l'accesso ai dati dell'iterazione in corso e una percentuale fra 0 e 100.
/// Output: la percentuale finisce sulla barra di avanzamento del componente.
/// Si usa al posto di System.Progress, che rimanderebbe la notifica a un altro thread.
/// </remarks>
internal sealed class AvanzamentoGrasshopper : IProgress<int>
{
    private readonly IDataAccess _accesso;

    /// <summary>
    /// Crea il riportatore sopra l'accesso ai dati di una iterazione.
    /// </summary>
    /// <remarks>Input: accesso ai dati. Output: istanza pronta all'uso.</remarks>
    internal AvanzamentoGrasshopper(IDataAccess accesso) => _accesso = accesso;

    /// <inheritdoc />
    public void Report(int percentuale) => _accesso.SetProgress(percentuale);
}
