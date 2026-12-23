using Eto.Drawing;
using Eto.Forms;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Finestra unica del profilo: scelta del profilo a sinistra, parametri a destra, anteprima sotto.
/// </summary>
/// <remarks>
/// Input: nomi dei profili, i parametri regolabili (<see cref="ParametroFinestra"/>) e il
/// componente visto come <see cref="ISorgenteParametri"/>.
/// Output: nessuno da restituire. Ogni modifica va subito nell'ingresso del componente,
/// che ricalcola: la finestra e solo un'interfaccia sopra gli stessi valori.
///
/// Regola (Luca, dic 2026): gli ingressi GH restano sempre utilizzabili. Se un ingresso e
/// collegato a un filo, vince il filo e il suo controllo qui appare bloccato ("wired").
///
/// E una Form NON modale: Grasshopper resta utilizzabile e il viewport si aggiorna mentre
/// si muovono gli slider. Si chiude con Close o con la X.
/// </remarks>
public sealed class FinestraProfilo : Form
{
    #region Sorgente dei valori e controlli della finestra

    private readonly ISorgenteParametri _sorgente;
    private readonly int _indiceIngressoProfilo;
    private readonly PannelloSceltaProfilo _pannelloProfili;
    private readonly List<RigaParametro> _righe = [];
    private readonly Label _anteprima = new() { Text = "-" };

    #endregion

    #region Composizione della finestra

    public FinestraProfilo(
        string titolo,
        IReadOnlyList<string> nomiProfili,
        int indiceIngressoProfilo,
        IReadOnlyList<ParametroFinestra> parametri,
        ISorgenteParametri sorgente)
    {
        _sorgente = sorgente;
        _indiceIngressoProfilo = indiceIngressoProfilo;

        Title = titolo;
        Resizable = true;
        Minimizable = false;
        Maximizable = false;
        Padding = new Padding(10);

        // A sinistra: la scelta del profilo. Un clic scrive l'indice nell'ingresso "Airfoil".
        int indiceAttuale = (int)Math.Round(sorgente.LeggiValore(indiceIngressoProfilo));
        _pannelloProfili = new PannelloSceltaProfilo(nomiProfili, indiceAttuale);
        _pannelloProfili.ProfiloScelto += indice => _sorgente.ScriviValore(_indiceIngressoProfilo, indice);

        // A destra: una riga per parametro, tutte nella stessa griglia (etichetta, slider, valore).
        TableLayout griglia = new() { Spacing = new Size(8, 4) };
        foreach (ParametroFinestra parametro in parametri)
        {
            RigaParametro riga = new(parametro, sorgente);
            _righe.Add(riga);
            griglia.Rows.Add(riga.ComeRigaTabella());
        }
        griglia.Rows.Add(new TableRow { ScaleHeight = true });

        Button pulsanteChiudi = new() { Text = "Close" };
        pulsanteChiudi.Click += (_, _) => Close();
        // Esc chiude la finestra. AbortButton esiste solo nei Dialog (modali): questa e una
        // Form non modale, quindi intercettiamo il tasto a mano.
        KeyDown += (_, tasto) =>
        {
            if (tasto.Key == Keys.Escape)
            {
                Close();
                tasto.Handled = true;
            }
        };

        Content = new TableLayout
        {
            Spacing = new Size(10, 10),
            Rows =
            {
                new TableRow(_pannelloProfili, griglia) { ScaleHeight = true },
                new TableLayout
                {
                    Spacing = new Size(6, 0),
                    Rows = { new TableRow(new TableCell(_anteprima, true), pulsanteChiudi) },
                },
            },
        };

        AggiornaStato();
    }

    #endregion

    #region Anteprima e stato dei fili

    /// <summary>
    /// Chiamato dal componente dopo ogni calcolo: aggiorna l'anteprima e lo stato dei fili.
    /// </summary>
    /// <remarks>Va chiamato sul thread dell'interfaccia (Application.Instance.AsyncInvoke).</remarks>
    public void MostraAnteprima(string testo)
    {
        _anteprima.Text = testo;
        AggiornaStato();
    }

    /// <summary>Blocca i controlli degli ingressi collegati a un filo, sblocca gli altri.</summary>
    private void AggiornaStato()
    {
        _pannelloProfili.ImpostaBloccato(_sorgente.IngressoCollegato(_indiceIngressoProfilo));
        foreach (RigaParametro riga in _righe)
            riga.AggiornaStato();
    }

    #endregion

    #region Riga di un parametro

    /// <summary>
    /// Una riga della griglia: nome, slider e casella numerica (oppure menu per le scelte).
    /// </summary>
    /// <remarks>
    /// Lo slider di Eto lavora solo con interi: per i numeri decimali lo si fa andare da 0 a
    /// <see cref="PassiSlider"/> e si converte in modo lineare fra minimo e massimo. Il valore
    /// esatto si legge e si scrive nella casella numerica accanto. Slider e casella si
    /// tengono allineati a vicenda; <see cref="_aggiornando"/> evita che si rincorrano.
    /// </remarks>
    private sealed class RigaParametro
    {
        #region Parametro e controlli della riga

        /// <summary>Risoluzione degli slider dei numeri decimali.</summary>
        private const int PassiSlider = 1000;

        private readonly ParametroFinestra _parametro;
        private readonly ISorgenteParametri _sorgente;
        private readonly Label _etichetta;
        private readonly Slider? _slider;
        private readonly NumericStepper? _casella;
        private readonly DropDown? _menu;
        private bool _aggiornando;

        #endregion

        #region Composizione della riga

        public RigaParametro(ParametroFinestra parametro, ISorgenteParametri sorgente)
        {
            _parametro = parametro;
            _sorgente = sorgente;
            _etichetta = new Label { Text = parametro.Nome, VerticalAlignment = VerticalAlignment.Center };

            double valore = sorgente.LeggiValore(parametro.IndiceIngresso);

            if (parametro.Tipo == TipoParametroFinestra.Scelta)
            {
                _menu = new DropDown();
                foreach (string voce in parametro.Voci ?? Array.Empty<string>())
                    _menu.Items.Add(voce);
                _menu.SelectedIndex = (int)Math.Round(valore);
                _menu.SelectedIndexChanged += (_, _) => Scrivi(_menu.SelectedIndex);
                return;
            }

            bool intero = parametro.Tipo == TipoParametroFinestra.Intero;
            _slider = new Slider
            {
                MinValue = intero ? (int)parametro.Minimo : 0,
                MaxValue = intero ? (int)parametro.Massimo : PassiSlider,
                Width = 220,
            };
            _casella = new NumericStepper
            {
                MinValue = (double)parametro.Minimo,
                MaxValue = (double)parametro.Massimo,
                DecimalPlaces = parametro.Decimali,
                Increment = Math.Pow(10, -parametro.Decimali),
                Width = 90,
            };

            MostraValore(valore);

            _slider.ValueChanged += (_, _) =>
            {
                if (_aggiornando) return;
                double nuovoValore = DaSlider(_slider.Value);
                MostraValore(nuovoValore);
                Scrivi(nuovoValore);
            };
            _casella.ValueChanged += (_, _) =>
            {
                if (_aggiornando) return;
                MostraValore(_casella.Value);
                Scrivi(_casella.Value);
            };
        }

        /// <summary>La riga per la griglia: etichetta, poi slider e casella (o il menu).</summary>
        public TableRow ComeRigaTabella() =>
            _menu is not null
                ? new TableRow(_etichetta, new TableCell(_menu, true), null)
                : new TableRow(_etichetta, new TableCell(_slider, true), _casella);

        #endregion

        #region Blocco, valore mostrato e scrittura nell'ingresso

        /// <summary>Bloccata se l'ingresso e collegato: allora comanda il filo.</summary>
        public void AggiornaStato()
        {
            bool collegato = _sorgente.IngressoCollegato(_parametro.IndiceIngresso);
            _etichetta.Text = collegato ? $"{_parametro.Nome} (wired)" : _parametro.Nome;
            if (_slider is not null) _slider.Enabled = !collegato;
            if (_casella is not null) _casella.Enabled = !collegato;
            if (_menu is not null) _menu.Enabled = !collegato;
        }

        /// <summary>Porta slider e casella su questo valore senza riscriverlo nell'ingresso.</summary>
        private void MostraValore(double valore)
        {
            _aggiornando = true;
            if (_casella is not null) _casella.Value = valore;
            if (_slider is not null) _slider.Value = ASlider(valore);
            _aggiornando = false;
        }

        /// <summary>Scrive il valore nell'ingresso, tranne mentre si allineano slider e casella.</summary>
        private void Scrivi(double valore)
        {
            if (!_aggiornando)
                _sorgente.ScriviValore(_parametro.IndiceIngresso, valore);
        }

        #endregion

        #region Conversione slider <-> valore

        private double Minimo => (double)_parametro.Minimo;
        private double Ampiezza => (double)(_parametro.Massimo - _parametro.Minimo);

        /// <summary>Posizione dello slider -> valore. Gli interi passano diretti.</summary>
        private double DaSlider(int posizione) =>
            _parametro.Tipo == TipoParametroFinestra.Intero
                ? posizione
                : Math.Round(Minimo + Ampiezza * posizione / PassiSlider, _parametro.Decimali);

        /// <summary>Valore -> posizione dello slider, limitata all'intervallo.</summary>
        private int ASlider(double valore)
        {
            if (_parametro.Tipo == TipoParametroFinestra.Intero)
                return (int)Math.Clamp(Math.Round(valore), (double)_parametro.Minimo, (double)_parametro.Massimo);

            double frazione = Ampiezza > 0.0 ? (valore - Minimo) / Ampiezza : 0.0;
            return (int)Math.Round(Math.Clamp(frazione, 0.0, 1.0) * PassiSlider);
        }

        #endregion
    }

    #endregion
}
