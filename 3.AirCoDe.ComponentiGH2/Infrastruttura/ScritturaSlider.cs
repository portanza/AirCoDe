using Grasshopper2.Doc;
using Grasshopper2.Parameters.Special;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Scrive valori negli slider del canvas cercandoli per nome: i dati passano senza un filo.
/// </summary>
/// <remarks>
/// Serve quando il filo chiuderebbe un anello (assetto -> comandi -> ala -> assetto), che Grasshopper non accetta.
/// Lo slider resta dell'utente: dopo la scrittura si puo spostare a mano, e il valore si salva col file.
/// Il nome conta fino alla prima parentesi: "Alpha [deg]" e "Alpha" sono lo stesso slider, "Alpha From [deg]" no.
/// </remarks>
public static class ScritturaSlider
{
    #region Ricerca degli slider per nome

    /// <summary>Nome senza unita e note, per il confronto.</summary>
    private static string Essenziale(string? nome)
    {
        string testo = nome ?? string.Empty;
        int parentesi = testo.IndexOfAny(['[', '(']);
        return (parentesi >= 0 ? testo[..parentesi] : testo).Trim();
    }

    /// <summary>Gli slider del canvas con quel nome, unita e note escluse.</summary>
    internal static IEnumerable<NumberSliderObject> ConNome(Document documento, string nome)
        => documento.Objects.ActiveObjects.OfType<NumberSliderObject>()
            .Where(slider => string.Equals(Essenziale(slider.UserName), Essenziale(nome), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Trova uno slider per ogni nome.
    /// </summary>
    /// <remarks>Output: slider nello stesso ordine dei nomi, e i problemi: un nome che manca o che portano piu slider.</remarks>
    public static (NumberSliderObject?[] Slider, string[] Problemi) Trova(Document documento, IReadOnlyList<string> nomi)
    {
        List<string> problemi = [];
        NumberSliderObject?[] trovati = new NumberSliderObject?[nomi.Count];
        for (int i = 0; i < nomi.Count; i++)
        {
            NumberSliderObject[] uguali = [.. ConNome(documento, nomi[i])];
            if (uguali.Length == 1)
                trovati[i] = uguali[0];
            else
                problemi.Add(uguali.Length == 0 ? $"manca lo slider \"{nomi[i]}\"" : $"{uguali.Length} slider si chiamano \"{nomi[i]}\"");
        }
        return (trovati, [.. problemi]);
    }

    #endregion

    #region Scrittura dei valori

    /// <summary>
    /// Scrive i valori: ognuno arrotondato ai decimali del suo slider e tenuto nei suoi limiti.
    /// </summary>
    /// <remarks>
    /// Va chiamato dal thread dell'interfaccia. Output: una riga "nome: vecchio -> nuovo" per ogni slider cambiato; se il valore
    /// non ci sta, la riga lo dice. Il documento risulta modificato: alla chiusura Grasshopper chiede di salvare.
    /// allarga: se un valore non ci sta si spostano i limiti dello slider, invece di fermarsi li.
    /// </remarks>
    public static string[] Scrivi(Document documento, IReadOnlyList<(NumberSliderObject Slider, double Valore)> valori, bool allarga = false)
    {
        List<string> righe = [];
        foreach ((NumberSliderObject slider, double valore) in valori)
        {
            var limiti = slider.InternalSlider.Limits;
            if (allarga && Arrotondato(slider, valore) is decimal chiesto && (chiesto < limiti.Lower || chiesto > limiti.Upper))
                limiti = limiti.WithLimits(Math.Min(chiesto, limiti.Lower), Math.Max(chiesto, limiti.Upper));
            decimal arrotondato = Arrotondato(slider, valore), nuovo = Math.Clamp(arrotondato, limiti.Lower, limiti.Upper);
            string fuori = nuovo == arrotondato ? string.Empty : $" (serviva {arrotondato}: fuori dai limiti dello slider)";
            if (nuovo == limiti.Value)
            {
                if (fuori.Length > 0)
                    righe.Add($"{slider.UserName}: {nuovo}{fuori}");
                continue;
            }
            righe.Add($"{slider.UserName}: {limiti.Value} -> {nuovo}{fuori}");
            slider.InternalSlider.SetLimits(limiti.WithValue(nuovo));
        }
        if (righe.Count > 0)
            documento.Modify();
        return [.. righe];
    }

    /// <summary>Il valore con i decimali dello slider: e quello che lo slider avra dopo la scrittura.</summary>
    internal static decimal Arrotondato(NumberSliderObject slider, double valore) => Math.Round((decimal)valore, slider.InternalSlider.Limits.Decimals);

    #endregion
}
