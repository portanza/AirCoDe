using Colore = System.Drawing.Color;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// I colori del disegno nel viewport: uno per ogni tipo di grandezza, lo stesso in tutti i componenti.
/// </summary>
/// <remarks>
/// Il colore dice che cosa si guarda, non quale componente l'ha disegnato: aria, massa, inerzia, moto, struttura. Le tinte sono smorzate,
/// perche tante insieme non si disturbino. Il rosso e uno solo e segnala qualcosa che non torna: il velivolo non e in equilibrio.
/// Quanto e grande un valore lo dice invece la scala di <see cref="Geometria.Aerodinamica.GeometriaCaricoApertura.ColoreScala"/>, che va dal chiaro allo scuro della stessa tinta.
/// </remarks>
internal static class Tavolozza
{
    #region Un colore per ogni tipo di grandezza

    /// <summary>Blu: cio che fa l'aria. Portanza, risultanti e momenti aerodinamici, terna vento.</summary>
    internal static readonly Colore Aria = Geometria.Aerodinamica.GeometriaCaricoApertura.ColoreAria;

    /// <summary>Azzurro: la velocita dell'aria rispetto al velivolo, che si disegna accanto alla terna vento.</summary>
    internal static readonly Colore VelocitaAria = Colore.FromArgb(96, 146, 184);

    /// <summary>Nero: masse e pesi, dei piloti e del velivolo.</summary>
    internal static readonly Colore Massa = Colore.FromArgb(0, 0, 0);

    /// <summary>Ocra: forze e momenti d'inerzia, e la velocita V0_wind che li genera.</summary>
    internal static readonly Colore Inerzia = Colore.FromArgb(186, 118, 44);

    /// <summary>Verde: come si muove il velivolo o l'aria intorno. Velocita angolari, accelerazioni, vento rispetto al suolo.</summary>
    internal static readonly Colore Moto = Colore.FromArgb(58, 118, 92);

    /// <summary>Viola: sollecitazioni e sforzi nella struttura.</summary>
    internal static readonly Colore Struttura = Geometria.Aerodinamica.GeometriaCaricoApertura.ColoreStruttura;

    /// <summary>Grigio: la terna corpo e la traiettoria.</summary>
    internal static readonly Colore Corpo = Colore.FromArgb(120, 123, 128);

    /// <summary>Marrone: la terna terra.</summary>
    internal static readonly Colore Terra = Colore.FromArgb(122, 78, 42);

    /// <summary>Grigio chiaro: confronti e valori che non chiedono attenzione.</summary>
    internal static readonly Colore Neutro = Colore.FromArgb(168, 171, 175);

    /// <summary>Rosso: cio che resta quando il velivolo non e in equilibrio.</summary>
    internal static readonly Colore Attenzione = Colore.FromArgb(176, 52, 44);

    #endregion

    #region Residui: rossi solo se contano

    /// <summary>Forza residua, in frazione del peso, e coefficiente del momento residuo sotto cui il velivolo si considera in equilibrio.</summary>
    internal const double ForzaTrascurabile = 0.02, MomentoTrascurabile = 0.01;

    /// <summary>Colore di un residuo: rosso se supera la soglia, grigio chiaro se il velivolo e in pratica in equilibrio.</summary>
    internal static Colore Residuo(double valore, double soglia) => Math.Abs(valore) > soglia ? Attenzione : Neutro;

    #endregion

    /// <summary>Lo stesso colore per le uscite che vogliono quello di Eto.</summary>
    internal static Eto.Drawing.Color InEto(this Colore colore) => Eto.Drawing.Color.FromArgb(colore.R, colore.G, colore.B);
}
