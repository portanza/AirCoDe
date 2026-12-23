using AirCoDe.Aeronautica.Diagnostica;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Dimensione delle etichette (TextDot) disegnate dai componenti: ingresso, lettura e scrittura.
/// </summary>
/// <remarks>
/// Grasshopper 2 ignora l'altezza scritta nel TextDot e disegna tutto a 12, a meno che il dato non
/// porti il metadato <c>Display.FontSize</c> (verificato in Rhino 9.1 su DisplayText). Qui si scrivono
/// tutti e due: il metadato per l'anteprima, l'altezza per il TextDot portato nel documento.
/// </remarks>
internal static class Etichette
{
    #region Limiti dell'altezza del testo

    /// <summary>Altezza con cui Grasshopper 2 disegna le etichette se non si dice altro.</summary>
    private const int Predefinita = 12;

    /// <summary>Altezze ammesse, in punti sullo schermo.</summary>
    private const int Minima = 4, Massima = 200;

    #endregion

    #region Ingresso Label Size

    /// <summary>Aggiunge l'ingresso facoltativo Label Size, dopo quelli gia presenti nel componente.</summary>
    internal static void AggiungiIngresso(InputAdder ingressi)
        => ingressi.AddNumber("Label Size", "LblS",
            $"Optional: height of the label text, in points on the screen. If empty, {Predefinita}.\n(Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, {Predefinita}.)",
            Access.Item, Requirement.MayBeMissing);

    /// <summary>Legge Label Size; fuori dai limiti si riporta al limite piu vicino, con un avviso.</summary>
    internal static int LeggiAltezza(IDataAccess accesso, int indice, IDiagnostica diagnostica)
    {
        if (!accesso.GetItem(indice, out double letta)) return Predefinita;
        if (letta is >= Minima and <= Massima) return (int)Math.Round(letta);

        int usata = letta > Massima ? Massima : Minima;
        diagnostica.Avviso("Label Size", $"L'altezza delle etichette va da {Minima} a {Massima}: uso {usata}.");
        return usata;
    }

    #endregion

    #region Scrittura delle etichette con la loro altezza

    /// <summary>Metadati con l'altezza del testo aggiunta.</summary>
    internal static MetaData ConAltezza(this MetaData dati, int altezza) => dati.Add(StandardNames.Display.FontSize, altezza);

    /// <summary>
    /// Scrive le etichette su un'uscita, tutte con la stessa altezza tranne le ultime <paramref name="piccole"/>, a tre quarti.
    /// </summary>
    /// <remarks>Input: metadati per etichetta (per esempio il colore), oppure null.</remarks>
    internal static void Scrivi(IDataAccess accesso, int uscita, TextDot[] etichette, MetaData[]? dati, int altezza, int piccole = 0)
    {
        int Altezza(int i) => i < etichette.Length - piccole ? altezza : Math.Max(Minima, (int)Math.Round(0.75 * altezza));
        for (int i = 0; i < etichette.Length; i++)
            etichette[i].FontHeight = Altezza(i);
        accesso.SetTwig(uscita, etichette,
            [.. etichette.Select((_, i) => (dati is null ? MetaData.Empty : dati[i]).ConAltezza(Altezza(i)))], null);
    }

    #endregion
}
