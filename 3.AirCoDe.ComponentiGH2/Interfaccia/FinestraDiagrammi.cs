using AirCoDe.Aeronautica.Diagrammi;
using Eto.Drawing;
using Eto.Forms;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Finestra dei diagrammi di analisi: una scheda per diagramma attivo.
/// </summary>
/// <remarks>
/// Input: i diagrammi calcolati dal componente Diagrams (<see cref="Mostra"/>).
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
    #region Campi

    private readonly TabControl _schede = new();
    private readonly Dictionary<string, PannelloDiagramma> _pannelli = [];
    private readonly UITimer _lampeggio = new() { Interval = 0.5 };
    private bool _acceso = true;

    #endregion

    public FinestraDiagrammi(string titolo)
    {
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

    /// <summary>
    /// Mostra i diagrammi; le schede gia aperte con lo stesso titolo si aggiornano e basta.
    /// </summary>
    /// <remarks>Va chiamato sul thread dell'interfaccia (Application.Instance.AsyncInvoke).</remarks>
    public void Mostra(IReadOnlyList<Diagramma> diagrammi)
    {
        bool stesseSchede = diagrammi.Count == _pannelli.Count
            && diagrammi.All(diagramma => _pannelli.ContainsKey(diagramma.Titolo));

        if (!stesseSchede)
        {
            string? schedaAperta = _schede.SelectedPage?.Text;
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

            TabPage? daRiaprire = _schede.Pages.FirstOrDefault(pagina => pagina.Text == schedaAperta);
            if (daRiaprire is not null) _schede.SelectedPage = daRiaprire;
        }

        foreach (Diagramma diagramma in diagrammi)
            _pannelli[diagramma.Titolo].Mostra(diagramma);
    }

    /// <summary>Alterna acceso/spento l'avviso della scheda visibile.</summary>
    private void Lampeggia()
    {
        _acceso = !_acceso;
        if (_schede.SelectedPage?.Content is PannelloDiagramma pannello && pannello.Avviso is not null)
        {
            pannello.LampeggioAcceso = _acceso;
            pannello.Invalidate();
        }
    }
}
