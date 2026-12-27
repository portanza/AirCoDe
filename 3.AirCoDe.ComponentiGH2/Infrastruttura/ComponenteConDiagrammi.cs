using System.Threading;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Interfaccia;
using Grasshopper2.UI;
using GrasshopperIO;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Base dei componenti che mostrano diagrammi dentro di se e, con doppio clic, in una finestra con zoom.
/// </summary>
/// <remarks>
/// Pattern: METODO MODELLO. La classe derivata, in Esegui, chiama <see cref="Mostra"/> con i diagrammi o <see cref="Messaggio"/> con il
/// motivo per cui mancano; qui si porta tutto sul thread dell'interfaccia a fine soluzione.
/// </remarks>
public abstract class ComponenteConDiagrammi : ComponenteAirCoDe
{
    #region Creazione e lettura da file

    protected ComponenteConDiagrammi(string nome, string descrizione, string sezione) : base(nome, descrizione, sezione) { }

    protected ComponenteConDiagrammi(IReader lettore) : base(lettore) { }

    #endregion

    #region Diagrammi della soluzione in corso

    /* Una soluzione annullata puo essere ancora in corso quando comincia quella nuova: la lista vale per un gettone solo. */
    private readonly object _serratura = new();
    private readonly List<Diagramma> _calcolati = [];
    private CancellationToken _gettone;
    private string? _motivo;
    private volatile IReadOnlyList<Diagramma> _ultimi = [];
    private volatile string? _ultimoMotivo;
    private volatile FinestraDiagrammi? _finestra;

    /// <summary>Titolo della finestra dei diagrammi.</summary>
    protected abstract string TitoloFinestra { get; }

    /// <summary>Aggiunge i diagrammi di questa iterazione.</summary>
    /// <remarks>Input: diagrammi e gettone ricevuto da Esegui. La finestra li distingue dal titolo: dalla seconda iterazione ha un numero.</remarks>
    protected void Mostra(IEnumerable<Diagramma> diagrammi, CancellationToken gettone)
    {
        lock (_serratura)
        {
            if (gettone.IsCancellationRequested || gettone != _gettone) return;
            foreach (Diagramma diagramma in diagrammi)
            {
                string titolo = diagramma.Titolo;
                for (int numero = 2; _calcolati.Any(altro => altro.Titolo == titolo); numero++)
                    titolo = $"{diagramma.Titolo} ({numero})";
                _calcolati.Add(diagramma with { Titolo = titolo });
            }
        }
    }

    /// <summary>Testo al posto dei diagrammi: cosa manca per averli. In inglese, poi in italiano fra parentesi.</summary>
    protected void Messaggio(string testo, CancellationToken gettone)
    {
        lock (_serratura)
            if (!gettone.IsCancellationRequested && gettone == _gettone) _motivo = testo;
    }

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni)
    {
        lock (_serratura)
        {
            /* Una soluzione gia annullata puo arrivare dopo quella nuova: non deve toccarne i diagrammi. */
            if (gettone.IsCancellationRequested) return;
            _gettone = gettone;
            _calcolati.Clear();
            _motivo = null;
        }
    }

    /// <inheritdoc />
    /// <remarks>Canvas e finestra vivono sul thread dell'interfaccia: AsyncInvoke ci porta le chiamate.</remarks>
    protected override void ChiudiGiro(CancellationToken gettone)
    {
        IReadOnlyList<Diagramma> diagrammi;
        string? motivo;
        lock (_serratura)
        {
            if (gettone.IsCancellationRequested || gettone != _gettone) return;
            diagrammi = [.. _calcolati];
            motivo = diagrammi.Count > 0 ? null : _motivo;
            (_ultimi, _ultimoMotivo) = (diagrammi, motivo);
        }
        Eto.Forms.Application.Instance.AsyncInvoke(() =>
        {
            _finestra?.Mostra(diagrammi, motivo);
            (Attributes as AttributiDiagrammi)?.Mostra(diagrammi, motivo);
        });
    }

    #endregion

    #region Finestra dei diagrammi

    /// <inheritdoc />
    protected override Grasshopper2.Doc.IAttributes CreateAttributes() => new AttributiDiagrammi(this, ApriFinestra);

    /// <summary>Apre la finestra dei diagrammi, oppure la porta davanti se e gia aperta.</summary>
    private void ApriFinestra()
    {
        if (_finestra is FinestraDiagrammi aperta)
        {
            aperta.BringToFront();
            return;
        }
        FinestraDiagrammi finestra = new(TitoloFinestra, () => State.Phase != Grasshopper2.Doc.Phase.Completed) { Owner = Editor.Instance };
        finestra.Closed += (_, _) => _finestra = null;
        _finestra = finestra;
        finestra.Mostra(_ultimi, _ultimoMotivo);
        finestra.Show();
    }

    #endregion
}
