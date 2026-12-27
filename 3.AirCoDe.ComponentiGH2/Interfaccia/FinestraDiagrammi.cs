using AirCoDe.Aeronautica.Diagrammi;
using Eto.Drawing;
using Eto.Forms;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Finestra dei diagrammi di analisi: una scheda per diagramma attivo.
/// </summary>
/// <remarks>
/// Input: i diagrammi calcolati dal componente Diagrams (<see cref="Mostra"/>), o il messaggio che spiega perche
/// mancano; una funzione che dice se il componente aspetta dati nuovi: allora il titolo avverte che i diagrammi
/// sono quelli di prima.
/// Output: nessuno, solo disegno. E una Form NON modale: Grasshopper resta utilizzabile e i
/// grafici si aggiornano mentre si muovono gli slider. Sta sempre parallela allo schermo
/// perche e una finestra, non geometria nella vista di Rhino.
///
/// Le schede si ricreano solo se cambia l'insieme dei diagrammi accesi: a ogni ricalcolo
/// normale si aggiornano i dati e ogni scheda conserva il suo zoom.
/// Il lampeggio dell'avviso e un timer dell'interfaccia (mezzo secondo acceso, mezzo spento)
/// che ridisegna solo la scheda visibile, e solo se ha un avviso.
/// </remarks>
public sealed class FinestraDiagrammi : Form
{
    #region Elementi della finestra e stato dell'avviso

    private readonly TabControl _schede = new();
    private readonly Dictionary<string, PannelloDiagramma> _pannelli = [];
    private readonly UITimer _lampeggio = new() { Interval = 0.5 };
    private readonly Label _spiegazione = new() { TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly string _titolo;
    private readonly Func<bool> _inAggiornamento;
    private bool _acceso = true;

    #endregion

    #region Costruzione della finestra

    /// <summary>Crea la finestra. Input: titolo; funzione che dice se il componente sta aspettando dati nuovi.</summary>
    public FinestraDiagrammi(string titolo, Func<bool> inAggiornamento)
    {
        _titolo = titolo;
        _inAggiornamento = inAggiornamento;
        Title = titolo;
        Resizable = true;
        Minimizable = true;
        Maximizable = true;
        ClientSize = new Size(900, 620);
        Content = _schede;

        _lampeggio.Elapsed += (_, _) => Lampeggia();
        _lampeggio.Start();
        Closed += (_, _) => _lampeggio.Stop();
    }

    #endregion

    #region Schede dei diagrammi

    /// <summary>
    /// Mostra i diagrammi; le schede gia aperte con lo stesso titolo si aggiornano e basta.
    /// </summary>
    /// <remarks>
    /// Va chiamato sul thread dell'interfaccia (Application.Instance.AsyncInvoke). Senza diagrammi ma con un messaggio
    /// si vede il messaggio; le schede restano da parte con il loro zoom, pronte per i diagrammi che arrivano dopo.
    /// </remarks>
    public void Mostra(IReadOnlyList<Diagramma> diagrammi, string? messaggio = null)
    {
        bool soloMessaggio = diagrammi.Count == 0 && messaggio is not null;
        _spiegazione.Text = messaggio ?? "";
        Control contenuto = soloMessaggio ? _spiegazione : _schede;
        if (Content != contenuto) Content = contenuto;
        if (soloMessaggio) return;

        bool stesseSchede = diagrammi.Count == _pannelli.Count
            && diagrammi.All(diagramma => _pannelli.ContainsKey(diagramma.Titolo));

        if (!stesseSchede)
        {
            string? schedaAperta = _schede.SelectedPage?.Text;
            int posizioneAperta = _schede.SelectedIndex, schedePrima = _schede.Pages.Count;
            _schede.Pages.Clear();
            Dictionary<string, PannelloDiagramma> vecchi = new(_pannelli);
            _pannelli.Clear();

            foreach (Diagramma diagramma in diagrammi)
            {
                // Un pannello gia esistente si riusa: conserva il suo zoom.
                PannelloDiagramma pannello = vecchi.TryGetValue(diagramma.Titolo, out PannelloDiagramma? esistente)
                    ? esistente
                    : new PannelloDiagramma();
                _pannelli[diagramma.Titolo] = pannello;
                _schede.Pages.Add(new TabPage(pannello) { Text = diagramma.Titolo });
            }

            /* Stesse schede con altri titoli (un altro profilo): resta aperta quella allo stesso posto. */
            TabPage? daRiaprire = _schede.Pages.FirstOrDefault(pagina => pagina.Text == schedaAperta)
                ?? (schedePrima == _schede.Pages.Count && posizioneAperta >= 0 ? _schede.Pages[posizioneAperta] : null);
            if (daRiaprire is not null) _schede.SelectedPage = daRiaprire;
        }

        foreach (Diagramma diagramma in diagrammi)
            _pannelli[diagramma.Titolo].Mostra(diagramma);
    }

    #endregion

    #region Lampeggio e stato di aggiornamento

    /// <summary>Alterna acceso/spento l'avviso della scheda visibile e aggiorna il titolo.</summary>
    private void Lampeggia()
    {
        string titolo = _inAggiornamento() ? $"{_titolo} - UPDATING: previous diagrams (in aggiornamento: diagrammi di prima)" : _titolo;
        if (Title != titolo) Title = titolo;

        _acceso = !_acceso;
        if (_schede.SelectedPage?.Content is PannelloDiagramma pannello && pannello.Avviso is not null)
        {
            pannello.LampeggioAcceso = _acceso;
            pannello.Invalidate();
        }
    }

    #endregion
}
