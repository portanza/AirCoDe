using AirCoDe.Aeronautica.Profili;
using Eto.Drawing;
using Eto.Forms;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Pannello Eto per scegliere il profilo: casella di ricerca e lista scorrevole dei nomi.
/// </summary>
/// <remarks>
/// Input: nomi di tutti i profili (ordine della cartella) e indice gia scelto.
/// Output: evento <see cref="ProfiloScelto"/> con l'indice nella cartella, a ogni clic.
/// E un pezzo della <see cref="FinestraProfilo"/>, non una finestra a se.
/// La logica del filtro sta in <see cref="CatalogoProfili.Filtra"/>: il pannello mostra
/// soltanto quello che il dominio gli dice di mostrare.
/// </remarks>
public sealed class PannelloSceltaProfilo : Panel
{
    #region Elementi grafici e stato della lista

    private readonly IReadOnlyList<string> _nomi;
    private readonly SearchBox _ricerca = new() { PlaceholderText = "Search (e.g. naca64)" };
    private readonly ListBox _lista = new() { Size = new Size(260, 420) };
    private readonly Label _conteggio = new();

    /// <summary>Indici (nella lista completa) delle voci mostrate ora, nello stesso ordine della lista.</summary>
    private int[] _indiciMostrati = [];

    /// <summary>Vero mentre il codice riempie la lista: i cambi di selezione non vengono dall'utente.</summary>
    private bool _aggiornando;

    #endregion

    #region Costruzione e blocco del pannello

    /// <summary>L'utente ha cliccato un profilo: indice nella cartella.</summary>
    public event Action<int>? ProfiloScelto;

    public PannelloSceltaProfilo(IReadOnlyList<string> nomi, int indiceIniziale)
    {
        _nomi = nomi;

        _ricerca.TextChanged += (_, _) => AggiornaLista();
        _lista.SelectedIndexChanged += (_, _) => NotificaScelta();

        Content = new TableLayout
        {
            Spacing = new Size(6, 6),
            Rows =
            {
                _ricerca,
                new TableRow(_lista) { ScaleHeight = true },
                _conteggio,
            },
        };

        AggiornaLista();
        SelezionaIndice(indiceIniziale);
    }

    /// <summary>Abilita o blocca la scelta (bloccata quando l'ingresso Airfoil e collegato a un filo).</summary>
    public void ImpostaBloccato(bool bloccato)
    {
        _ricerca.Enabled = !bloccato;
        _lista.Enabled = !bloccato;
    }

    #endregion

    #region Filtro della lista e scelta del profilo

    /// <summary>Rifa la lista con i nomi che passano il filtro, senza cambiare il profilo scelto.</summary>
    private void AggiornaLista()
    {
        int? sceltoPrima = IndiceSelezionato();

        _aggiornando = true;
        _indiciMostrati = CatalogoProfili.Filtra(_nomi, _ricerca.Text);
        _lista.Items.Clear();
        foreach (int indice in _indiciMostrati)
            _lista.Items.Add(_nomi[indice]);
        _conteggio.Text = $"{_indiciMostrati.Length} / {_nomi.Count} airfoils";
        _aggiornando = false;

        if (sceltoPrima is int indicePrima)
            SelezionaIndice(indicePrima);
    }

    /// <summary>Evidenzia il profilo con questo indice della cartella, se e mostrato.</summary>
    private void SelezionaIndice(int indiceCartella)
    {
        int posizione = Array.IndexOf(_indiciMostrati, indiceCartella);
        if (posizione < 0)
            return;

        _aggiornando = true;
        _lista.SelectedIndex = posizione;
        _aggiornando = false;
    }

    /// <summary>Indice nella cartella della voce selezionata, oppure null.</summary>
    private int? IndiceSelezionato()
    {
        int posizione = _lista.SelectedIndex;
        return posizione >= 0 && posizione < _indiciMostrati.Length ? _indiciMostrati[posizione] : null;
    }

    /// <summary>Un clic dell'utente: avvisa chi ascolta (la finestra).</summary>
    private void NotificaScelta()
    {
        if (!_aggiornando && IndiceSelezionato() is int indice)
            ProfiloScelto?.Invoke(indice);
    }

    #endregion
}
