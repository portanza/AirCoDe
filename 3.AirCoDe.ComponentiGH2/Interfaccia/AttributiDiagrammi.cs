using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Infrastruttura;
using Eto.Drawing;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.UI.Primitives;
using Grasshopper2.UI.Skinning;
using Contesto = Grasshopper2.Eto.Drawing.Context;

namespace AirCoDe.Interfaccia;

/// <summary>
/// Attributi del componente Diagrams: i diagrammi si vedono sul canvas, dentro il componente, fra gli ingressi e le uscite.
/// </summary>
/// <remarks>
/// Pattern: EREDITARIETA, da <see cref="AttributiDoppioClic"/> (il doppio clic apre la finestra con zoom e valori):
/// qui si aggiunge il riquadro centrale allargato.
/// Input: <see cref="Mostra"/> con i diagrammi calcolati. Elenco vuoto con un messaggio = riquadro con il messaggio;
/// senza messaggio = componente normale, con la sua icona.
/// Mentre il componente aspetta dati nuovi (VSPAERO sta calcolando) i diagrammi sono quelli di prima: una scritta lo dice.
/// Il riquadro centrale cresce attorno al centro del componente; ingressi e uscite li dispone Grasshopper ai suoi lati.
/// </remarks>
public sealed class AttributiDiagrammi(Component componente, Action azione) : AttributiDoppioClic(componente, azione)
{
    #region Misure e colori dei riquadri

    /* Riquadro di un diagramma e spazio attorno, in unita del canvas. */
    private const float Larghezza = 470, Altezza = 320, Spazio = 8;

    /* Oltre questo zoom del canvas i diagrammi si ingrandiscono e basta. */
    private const float IngrandimentoMassimo = 12;

    /* Striscia libera sopra i diagrammi, per la scritta "in aggiornamento". */
    private const float Fascia = 28;

    /* Riquadro del messaggio, al posto dei diagrammi che non si possono disegnare. */
    private const float AltezzaMessaggio = 90;
    private static readonly Font CarattereMessaggio = new(FontFamilies.Sans, 13, FontStyle.Bold);
    private static readonly Color ColoreMessaggio = Color.FromArgb(200, 50, 0);

    #endregion

    #region Diagrammi e messaggio da mostrare

    private readonly List<DisegnoDiagramma> _disegni = [];
    private string? _messaggio;

    /// <summary>Cambia i diagrammi disegnati, o il messaggio che spiega perche mancano.</summary>
    /// <remarks>Va chiamato sul thread dell'interfaccia. La disposizione si rifa solo se cambiano il loro numero o il messaggio.</remarks>
    public void Mostra(IReadOnlyList<Diagramma> diagrammi, string? messaggio = null)
    {
        bool altroMessaggio = messaggio != _messaggio;
        _messaggio = messaggio;
        bool altroNumero = diagrammi.Count != _disegni.Count;
        if (altroNumero)
        {
            _disegni.Clear();
            _disegni.AddRange(diagrammi.Select(_ => new DisegnoDiagramma { Dimensioni = new SizeF(Larghezza, Altezza) }));
        }

        for (int i = 0; i < diagrammi.Count; i++)
        {
            _disegni[i].Diagramma = diagrammi[i];
            _disegni[i].AdattaVista(soloCalcolati: true);
        }

        if (altroNumero || altroMessaggio) InvalidateLayout();
        InvalidateDisplay();
    }

    #endregion

    #region Disposizione e disegno dentro il componente

    /// <summary>Colonne della griglia: 1, 2 fino a quattro diagrammi, poi 3.</summary>
    private int Colonne => _disegni.Count switch { <= 1 => 1, <= 4 => 2, _ => 3 };

    /// <inheritdoc />
    protected override void LayoutCentralBox(Font font)
    {
        base.LayoutCentralBox(font);
        if (_disegni.Count == 0 && _messaggio is null) return;

        int righe = (_disegni.Count + Colonne - 1) / Colonne;
        SizeF griglia = _disegni.Count == 0
            ? new(_messaggio!.Split('\n').Max(linea => CarattereMessaggio.MeasureString(linea).Width) + 40 + 2 * Spazio, AltezzaMessaggio + 2 * Spazio)
            : new(Colonne * (Larghezza + Spazio) + Spazio, righe * (Altezza + Spazio) + Spazio + Fascia);
        CentralBox = RectangleF.FromCenter(CentralBox.Center, new SizeF(griglia.Width, Math.Max(griglia.Height, CentralBox.Height)));
        ContentBox = RectangleF.FromCenter(CentralBox.Center, griglia);
    }

    /// <inheritdoc />
    protected override void DrawContent(Contesto context, Skin skin, Capsule capsule, Shade shade)
    {
        Graphics grafica = context.Graphics;
        if (_disegni.Count == 0)
        {
            if (_messaggio is null)
            {
                base.DrawContent(context, skin, capsule, shade);
                return;
            }

            RectangleF riquadro = RectangleF.Inflate(ContentBox, new SizeF(-Spazio, -Spazio));
            grafica.FillRectangle(Colors.White, riquadro);
            string[] linee = _messaggio.Split('\n');
            float altezzaRiga = CarattereMessaggio.LineHeight + 4, y = riquadro.Center.Y - linee.Length * altezzaRiga / 2;
            foreach (string linea in linee)
            {
                grafica.DrawText(CarattereMessaggio, ColoreMessaggio, riquadro.Center.X - grafica.MeasureString(CarattereMessaggio, linea).Width / 2, y, linea);
                y += altezzaRiga;
            }
            return;
        }

        for (int i = 0; i < _disegni.Count; i++)
        {
            float sinistra = ContentBox.X + Spazio + i % Colonne * (Larghezza + Spazio), alto = ContentBox.Y + Fascia + Spazio + i / Colonne * (Altezza + Spazio);
            /* Avvicinandosi col canvas il diagramma si ridisegna piu grande e si rimpicciolisce della stessa misura: tratti,
               pallini e testi restano uguali sullo schermo, la maglia si infittisce e fra le curve si legge meglio. */
            float ingrandimento = Math.Clamp(MathF.Round(4 * context.Zoom) / 4, 1, IngrandimentoMassimo);
            RectangleF visibile = grafica.ClipBounds;
            _disegni[i].Dimensioni = new SizeF(Larghezza * ingrandimento, Altezza * ingrandimento);
            _disegni[i].ParteVisibile = visibile.Width > 0 && visibile.Height > 0
                ? new RectangleF((visibile.X - sinistra) * ingrandimento, (visibile.Y - alto) * ingrandimento, visibile.Width * ingrandimento, visibile.Height * ingrandimento) : null;

            grafica.SaveTransform();
            grafica.TranslateTransform(sinistra, alto);
            grafica.ScaleTransform(1 / ingrandimento, 1 / ingrandimento);
            _disegni[i].Disegna(grafica, null, true);
            grafica.RestoreTransform();
        }

        if (Owner.State.Phase != Phase.Completed)
        {
            const string InCorso = "UPDATING: these are the previous diagrams  (in aggiornamento: questi sono i diagrammi di prima)";
            SizeF misura = grafica.MeasureString(CarattereMessaggio, InCorso);
            RectangleF banda = new(ContentBox.X + Spazio, ContentBox.Y + Spazio, ContentBox.Width - 2 * Spazio, Fascia - 4);
            grafica.FillRectangle(ColoreMessaggio, banda);
            /* Con un diagramma solo la scritta e piu larga della striscia: si stringe. */
            float scala = Math.Min(1, (banda.Width - 8) / misura.Width);
            grafica.SaveTransform();
            grafica.TranslateTransform(banda.Center.X, banda.Center.Y);
            grafica.ScaleTransform(scala, scala);
            grafica.DrawText(CarattereMessaggio, Colors.White, -misura.Width / 2, -misura.Height / 2, InCorso);
            grafica.RestoreTransform();
        }
    }

    #endregion
}
