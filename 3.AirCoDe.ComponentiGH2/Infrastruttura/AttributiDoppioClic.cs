using Grasshopper2.Components;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Attributi di un componente: come quelli standard, piu un'azione al doppio clic.
/// </summary>
/// <remarks>
/// Pattern: EREDITARIETA + EVENTO, come AttributiProfilo di Airfoil From File, ma generico:
/// riceve l'azione da eseguire, cosi lo stesso codice serve a ogni componente che apre una
/// finestra (DRY). Airfoil From File potra usarlo al posto della sua classe annidata.
///
/// Sul canvas di GH2 il doppio clic su un componente passa dal "Responder": ci si iscrive
/// all'evento MouseDoubleClickHook e si risponde Handled, cosi GH2 non fa altro.
/// </remarks>
public sealed class AttributiDoppioClic : Grasshopper2.Doc.Attributes.ComponentAttributes
{
    public AttributiDoppioClic(Component componente, Action azione) : base(componente)
    {
        Responder.MouseDoubleClickHook += _ =>
        {
            azione();
            return Grasshopper2.UI.Flex.Response.Handled;
        };
    }
}
