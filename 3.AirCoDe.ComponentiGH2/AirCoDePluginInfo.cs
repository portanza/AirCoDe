using AirCoDe.Infrastruttura;
using Grasshopper2.UI.Icon;

namespace AirCoDe;

/// <summary>
/// Scheda del plugin AirCoDe per Grasshopper 2.
/// </summary>
/// <remarks>
/// Input: nessuno, Grasshopper 2 istanzia la classe al caricamento del plugin.
/// Output: nome e icona mostrati nella scheda plugin. Versione, autore, descrizione e
/// copyright arrivano dagli attributi di assembly generati dal file di progetto e da
/// Directory.Build.props.
/// </remarks>
public sealed class AirCoDePluginInfo : Grasshopper2.Framework.Plugin
{
#if PRO
    public override string Name => "AirCoDe Pro";
#else
    public override string Name => "AirCoDe";
#endif

    public override IIcon? Icon => Icone.Carica("velivolo.png");
}
