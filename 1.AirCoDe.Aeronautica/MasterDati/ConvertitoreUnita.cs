using System.Globalization;

namespace AirCoDe.Aeronautica.MasterDati;

/// <summary>
/// Converte i valori fra l'unita del modello geometrico e quella dichiarata dal master dati.
/// </summary>
/// <remarks>
/// Input: valore, unita di partenza e unita di arrivo scritte come compaiono nel master.
/// Output: valore convertito, oppure un messaggio che spiega perche la conversione non e possibile.
/// Il master resta la fonte di verita sulle unita: il modello dichiara le proprie e il convertitore adatta.
/// Sono riconosciute lunghezze, aree, angoli e grandezze adimensionali; una conversione fra categorie diverse e rifiutata.
/// </remarks>
public static class ConvertitoreUnita
{
    #region Unita riconosciute e fattori di conversione

    private enum Categoria
    {
        Adimensionale,
        Lunghezza,
        Area,
        Angolo,
    }

    /// <summary>
    /// Fattore verso l'unita di riferimento della categoria: metri per le lunghezze,
    /// metri quadrati per le aree, gradi per gli angoli.
    /// </summary>
    private static readonly Dictionary<string, (Categoria Categoria, double Fattore)> Unita =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["mm"] = (Categoria.Lunghezza, 0.001),
            ["cm"] = (Categoria.Lunghezza, 0.01),
            ["dm"] = (Categoria.Lunghezza, 0.1),
            ["m"] = (Categoria.Lunghezza, 1.0),
            ["km"] = (Categoria.Lunghezza, 1000.0),

            ["mm2"] = (Categoria.Area, 1e-6),
            ["cm2"] = (Categoria.Area, 1e-4),
            ["dm2"] = (Categoria.Area, 1e-2),
            ["m2"] = (Categoria.Area, 1.0),

            ["deg"] = (Categoria.Angolo, 1.0),
            ["gradi"] = (Categoria.Angolo, 1.0),
            ["rad"] = (Categoria.Angolo, 180.0 / Math.PI),

            ["-"] = (Categoria.Adimensionale, 1.0),
            [""] = (Categoria.Adimensionale, 1.0),
        };

    /// <summary>
    /// Indica se l'unita indicata e gestita dal convertitore.
    /// </summary>
    public static bool UnitaRiconosciuta(string? unita)
    {
        return Unita.ContainsKey(Normalizza(unita));
    }

    #endregion

    #region Conversione fra unita

    /// <summary>
    /// Converte un valore fra due unita, spiegando l'esito.
    /// </summary>
    /// <remarks>
    /// Input: valore nell'unita di partenza, unita di partenza e di arrivo. Output: true e valore convertito se le due unita appartengono alla stessa categoria.
    /// Se l'unita di arrivo e adimensionale il valore passa invariato: sono i casi come rastremazione o allungamento.
    /// </remarks>
    public static bool ProvaConverti(double valore, string? unitaPartenza, string? unitaArrivo, out double valoreConvertito, out string messaggio)
    {
        string partenza = Normalizza(unitaPartenza);
        string arrivo = Normalizza(unitaArrivo);

        if (!Unita.TryGetValue(partenza, out var origine))
        {
            valoreConvertito = valore;
            messaggio = $"Unita di partenza non riconosciuta: {unitaPartenza}.";
            return false;
        }

        if (!Unita.TryGetValue(arrivo, out var destinazione))
        {
            valoreConvertito = valore;
            messaggio = $"Unita del master non riconosciuta: {unitaArrivo}.";
            return false;
        }

        // Una grandezza adimensionale nel master accetta il valore com'e: e il caso
        // di rapporti come la rastremazione, dove il modello non ha unita da dichiarare.
        if (destinazione.Categoria == Categoria.Adimensionale || origine.Categoria == Categoria.Adimensionale)
        {
            valoreConvertito = valore;
            messaggio = destinazione.Categoria == origine.Categoria
                ? $"Valore adimensionale: {Formatta(valore)}"
                : $"Valore scritto senza conversione: {Formatta(valore)}";
            return true;
        }

        if (origine.Categoria != destinazione.Categoria)
        {
            valoreConvertito = valore;
            messaggio = $"Conversione impossibile da {partenza} a {arrivo}: grandezze di tipo diverso.";
            return false;
        }

        valoreConvertito = valore * origine.Fattore / destinazione.Fattore;
        messaggio = string.Equals(partenza, arrivo, StringComparison.OrdinalIgnoreCase)
            ? $"Valore scritto nel master: {Formatta(valoreConvertito)} {arrivo}"
            : $"Convertito da {Formatta(valore)} {partenza} a {Formatta(valoreConvertito)} {arrivo}";

        return true;
    }

    #endregion

    #region Scrittura di unita e valori

    /// <summary>
    /// Riporta la scrittura dell'unita a una forma confrontabile.
    /// </summary>
    /// <remarks>
    /// Input: unita come compare nel master. Output: forma normalizzata; gli esponenti scritti con l'apice o con l'accento circonflesso diventano una cifra.
    /// </remarks>
    private static string Normalizza(string? unita)
    {
        if (unita is null)
            return string.Empty;

        return unita.Trim()
            .Replace("²", "2")
            .Replace("^2", "2")
            .Replace("³", "3")
            .Replace("^3", "3");
    }

    private static string Formatta(double valore)
    {
        return valore.ToString("0.######", CultureInfo.InvariantCulture);
    }

    #endregion
}
