using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Infrastruttura;
using Eto.Drawing;
using Grasshopper2.Components;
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
/// Input: <see cref="Mostra"/> con i diagrammi calcolati; elenco vuoto = componente normale, con la sua icona.
/// Il riquadro centrale cresce attorno al centro del componente; ingressi e uscite li dispone Grasshopper ai suoi lati.
/// </remarks>
public sealed class AttributiDiagrammi(Component componente, Action azione) : AttributiDoppioClic(componente, azione)
{
    /* Riquadro di un diagramma e spazio attorno, in unita del canvas. */
    private const float Larghezza = 470, Altezza = 320, Spazio = 8;

    private readonly List<DisegnoDiagramma> _disegni = [];


    /// <summary>Cambia i diagrammi disegnati.</summary>
    /// <remarks>Va chiamato sul thread dell'interfaccia. La disposizione si rifa solo se cambia il loro numero.</remarks>
    public void Mostra(IReadOnlyList<Diagramma> diagrammi)
    {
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

        if (altroNumero) InvalidateLayout();
        InvalidateDisplay();
    }

    /// <summary>Colonne della griglia: 1, 2 fino a quattro diagrammi, poi 3.</summary>
    private int Colonne => _disegni.Count switch { <= 1 => 1, <= 4 => 2, _ => 3 };

    /// <inheritdoc />
    protected override void LayoutCentralBox(Font font)
    {
        base.LayoutCentralBox(font);
        if (_disegni.Count == 0) return;

        int righe = (_disegni.Count + Colonne - 1) / Colonne;
        SizeF griglia = new(Colonne * (Larghezza + Spazio) + Spazio, righe * (Altezza + Spazio) + Spazio);
        CentralBox = RectangleF.FromCenter(CentralBox.Center, new SizeF(griglia.Width, Math.Max(griglia.Height, CentralBox.Height)));
        ContentBox = RectangleF.FromCenter(CentralBox.Center, griglia);
    }

    /// <inheritdoc />
    protected override void DrawContent(Contesto context, Skin skin, Capsule capsule, Shade shade)
    {
        if (_disegni.Count == 0)
        {
            base.DrawContent(context, skin, capsule, shade);
            return;
        }

        Graphics g = context.Graphics;
        for (int i = 0; i < _disegni.Count; i++)
        {
            g.SaveTransform();
            g.TranslateTransform(ContentBox.X + Spazio + i % Colonne * (Larghezza + Spazio), ContentBox.Y + Spazio + i / Colonne * (Altezza + Spazio));
            _disegni[i].Disegna(g, null, true);
            g.RestoreTransform();
        }
    }
}
