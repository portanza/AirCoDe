using AirCoDe2.Infrastruttura;
using Grasshopper2.UI.Icon;

namespace AirCoDe2;

/// <summary>
/// Scheda del plugin AirCoDe2 per Grasshopper 2.
/// </summary>
/// <remarks>
/// Input: nessuno, Grasshopper 2 istanzia la classe al caricamento del plugin.
/// Output: nome e icona mostrati nella scheda plugin. Versione, autore, descrizione e
/// copyright arrivano dagli attributi di assembly generati dal file di progetto e da
/// Directory.Build.props.
/// </remarks>
public sealed class AirCoDe2PluginInfo : Grasshopper2.Framework.Plugin
{
    public override string Name => "AirCoDe2";

    public override IIcon? Icon => Icone.Carica("velivolo.png");
}
