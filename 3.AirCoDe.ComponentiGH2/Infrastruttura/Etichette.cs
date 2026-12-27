using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Dimensione delle etichette (TextDot) disegnate dai componenti, e loro scrittura.
/// </summary>
/// <remarks>
/// Grasshopper 2 ignora l'altezza scritta nel TextDot e disegna tutto a 12, a meno che il dato non
/// porti il metadato <c>Display.FontSize</c> (verificato in Rhino 9.1 su DisplayText). Qui si scrivono
/// tutti e due: il metadato per l'anteprima, l'altezza per il TextDot portato nel documento.
/// </remarks>
internal static class Etichette
{
    #region Altezza del testo

    /// <summary>Altezza delle etichette in uscita dai componenti, in punti: quella con cui Grasshopper 2 le disegna se non si dice altro.</summary>
    /// <remarks>Nel viewport la cambia, per tutte insieme, lo slider di <see cref="DisegnoEtichette.NomeAltezza"/>.</remarks>
    internal const int Altezza = 12;

    #endregion

    #region Etichette nello stesso posto

    /// <summary>
    /// Riunisce in una sola, su piu righe, le etichette dello stesso colore che cadrebbero una sopra l'altra.
    /// </summary>
    /// <remarks>
    /// Input: etichette e distanza sotto cui due punti sono lo stesso posto, nelle unita del documento. Output: nello stesso ordine; una riga ripetuta si scrive una volta.
    /// Colori diversi vogliono dire elementi diversi: restano separate, e nel viewport le allontana <see cref="DisegnoEtichette"/>.
    /// </remarks>
    internal static EtichettaColorata[] Riunite(IEnumerable<EtichettaColorata> etichette, double distanza)
    {
        List<EtichettaColorata> riunite = [];
        foreach (EtichettaColorata etichetta in etichette)
        {
            int vicina = riunite.FindIndex(altra => altra.Colore == etichetta.Colore && altra.Tipo == etichetta.Tipo && altra.Punto.Point.DistanceTo(etichetta.Punto.Point) < distanza);
            if (vicina < 0)
                riunite.Add(etichetta);
            else if (!riunite[vicina].Punto.Text.Split('\n').Contains(etichetta.Punto.Text))
                riunite[vicina].Punto.Text += "\n" + etichetta.Punto.Text;
        }
        return [.. riunite];
    }

    #endregion

    #region Scrittura delle etichette con la loro altezza e il colore dell'elemento

    /// <summary>Scrive le etichette, ognuna con il fondo del colore dell'elemento a cui si riferisce.</summary>
    internal static void Scrivi(IDataAccess accesso, int uscita, IReadOnlyList<EtichettaColorata> etichette, int altezza = Altezza, int piccole = 0)
        => Scrivi(accesso, uscita, [.. etichette.Select(etichetta => etichetta.Punto)], [.. etichette.Select(etichetta => etichetta.Tipo is { } tipo ? MetaData.Empty.ConColore(etichetta.Colore).ConTipo(tipo) : MetaData.Empty.ConColore(etichetta.Colore))], altezza, piccole);

    /// <summary>Nome del metadato con il tipo dell'etichetta, dove un'uscita ne contiene di tipi diversi.</summary>
    private static readonly MetaName NomeTipo = new("AirCoDeLabelType");

    /// <summary>Metadati con il tipo dell'etichetta aggiunto.</summary>
    internal static MetaData ConTipo(this MetaData dati, TipoEtichetta tipo) => dati.Add(NomeTipo, tipo.ToString());

    /// <summary>Tipo scritto nei metadati; null se vale quello dell'uscita.</summary>
    internal static TipoEtichetta? Tipo(this MetaData dati)
        => dati.Get(NomeTipo, out string nome) && Enum.TryParse(nome, out TipoEtichetta tipo) ? tipo : null;

    /// <summary>Metadati con l'altezza del testo aggiunta.</summary>
    internal static MetaData ConAltezza(this MetaData dati, int altezza) => dati.Add(StandardNames.Display.FontSize, altezza);

    /// <summary>
    /// Scrive le etichette su un'uscita, tutte con la stessa altezza tranne le ultime <paramref name="piccole"/>, a tre quarti.
    /// </summary>
    /// <remarks>Input: metadati per etichetta (per esempio il colore), oppure null.</remarks>
    internal static void Scrivi(IDataAccess accesso, int uscita, TextDot[] etichette, MetaData[]? dati, int altezza = Altezza, int piccole = 0)
    {
        int AltezzaDi(int i) => i < etichette.Length - piccole ? altezza : (int)Math.Round(0.75 * altezza);
        for (int i = 0; i < etichette.Length; i++)
            etichette[i].FontHeight = AltezzaDi(i);
        accesso.SetTwig(uscita, etichette,
            [.. etichette.Select((_, i) => (dati is null ? MetaData.Empty : dati[i]).ConAltezza(AltezzaDi(i)))], null);
    }

    #endregion
}

/// <summary>Etichetta con il colore dell'elemento a cui si riferisce: diventa il fondo del testo. Tipo: solo se non e quello delle altre della stessa uscita.</summary>
internal readonly record struct EtichettaColorata(TextDot Punto, System.Drawing.Color Colore, TipoEtichetta? Tipo = null)
{
    /// <summary>Etichetta con un testo, in un punto.</summary>
    internal EtichettaColorata(string testo, Point3d dove, System.Drawing.Color colore, TipoEtichetta? tipo = null) : this(new TextDot(testo, dove), colore, tipo) { }
}
