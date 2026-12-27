using System.Security.Cryptography;
using System.Text;
using AirCoDe.Aeronautica.Ali;

namespace AirCoDe.Aeronautica.Xfoil;

/// <summary>Resistenza letta dalle polari di un profilo.</summary>
/// <remarks>
/// Cl e quello chiesto; ClMinimo e ClMassimo gli estremi della polare. MinimoVero e MassimoVero: vero se li il profilo stalla,
/// falso se la polare finisce prima dello stallo. Fuori dagli estremi il cd e quello dell'estremo.
/// </remarks>
public readonly record struct ResistenzaSezione(double Cd, double Cl, double ClMinimo, double ClMassimo, bool MinimoVero, bool MassimoVero)
{
    #region Dove sta il cl rispetto alla polare

    /// <summary>Vero se il cl e fuori dalla polare.</summary>
    public bool Oltre => Cl > ClMassimo || Cl < ClMinimo;

    /// <summary>Vero se il cl supera quello di stallo, dritto o rovescio.</summary>
    public bool Stallo => (Cl > ClMassimo && MassimoVero) || (Cl < ClMinimo && MinimoVero);

    #endregion
}

/// <summary>
/// Le polari dei profili del velivolo, cercate per file del profilo e interpolate fra i numeri di Reynolds.
/// </summary>
/// <remarks>
/// Input: polari di <see cref="EsecutoreXfoil"/> con il file del profilo; quelle senza file o con meno di due punti non si usano.
/// Fra due Reynolds il cd si interpola in scala logaritmica (ln cd su ln Re: una legge di potenza diventa una retta), il cl
/// massimo su ln Re. Fuori dai Reynolds calcolati vale la polare piu vicina.
/// </remarks>
public sealed class PolariProfili
{
    #region Raccolta delle polari

    /// <summary>Polari di ogni profilo, per Reynolds crescente. La chiave e il percorso completo del file.</summary>
    private readonly Dictionary<string, PolareProfilo[]> _perFile = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raccoglie le polari. Con due polari dello stesso profilo allo stesso Reynolds vale la prima.</summary>
    public PolariProfili(IEnumerable<PolareProfilo> polari)
    {
        foreach (IGrouping<string, PolareProfilo> gruppo in polari.Where(polare => !string.IsNullOrWhiteSpace(polare.File) && polare.Punti.Count >= 2)
            .GroupBy(polare => Chiave(polare.File!), StringComparer.OrdinalIgnoreCase))
            _perFile[gruppo.Key] = [.. gruppo.DistinctBy(polare => polare.Reynolds).OrderBy(polare => polare.Reynolds)];
    }

    private static string Chiave(string file) => Path.GetFullPath(file);

    /// <summary>Vero se non c'e nessuna polare utilizzabile.</summary>
    public bool Vuote => _perFile.Count == 0;

    /// <summary>Tutte le polari raccolte.</summary>
    public IEnumerable<PolareProfilo> Tutte => _perFile.Values.SelectMany(polari => polari);

    /// <summary>Le polari di un profilo, per Reynolds crescente; null se non ci sono.</summary>
    public IReadOnlyList<PolareProfilo>? Di(string? file)
        => !string.IsNullOrWhiteSpace(file) && _perFile.TryGetValue(Chiave(file), out PolareProfilo[]? polari) ? polari : null;

    /// <summary>Impronta del contenuto: cambia se cambia una polare qualsiasi.</summary>
    public string Impronta
    {
        get
        {
            StringBuilder testo = new();
            foreach ((string file, PolareProfilo[] polari) in _perFile.OrderBy(voce => voce.Key, StringComparer.OrdinalIgnoreCase))
                foreach (PolareProfilo polare in polari)
                    testo.Append(FormattableString.Invariant($"{file}|{polare.Reynolds:R}|{string.Join(";", polare.Punti.Select(punto => FormattableString.Invariant($"{punto.Cl:R},{punto.Cd:R}")))}\n"));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(testo.ToString())));
        }
    }

    #endregion

    #region Resistenza di una sezione

    /// <summary>
    /// Resistenza del profilo a un numero di Reynolds e a un coefficiente di portanza.
    /// </summary>
    /// <remarks>Input: file del profilo, Reynolds sulla corda, cl della sezione. Output: null se il profilo non ha polari.</remarks>
    public ResistenzaSezione? Resistenza(string? file, double reynolds, double cl)
    {
        if (Di(file) is not { } polari)
            return null;
        (PolareProfilo sotto, PolareProfilo sopra, double frazione) = Vicine(polari, reynolds);
        (double cdSotto, double cdSopra) = (CdDi(sotto, cl), CdDi(sopra, cl));
        double clMassimo = Media(sotto.ClMassimo.Cl, sopra.ClMassimo.Cl, frazione);
        double clMinimo = Media(sotto.Punti.Min(punto => punto.Cl), sopra.Punti.Min(punto => punto.Cl), frazione);
        return new ResistenzaSezione(Math.Exp(Media(Math.Log(cdSotto), Math.Log(cdSopra), frazione)), cl, clMinimo, clMassimo,
            sotto.StalloRovescioRaggiunto && sopra.StalloRovescioRaggiunto, sotto.StalloRaggiunto && sopra.StalloRaggiunto);
    }

    /// <summary>
    /// Resistenza di una polare al cl dato, fra il punto di cl minimo e quello di cl massimo; oltre, quella dell'estremo.
    /// </summary>
    /// <remarks>
    /// Dopo lo stallo lo stesso cl si ritrova con molta piu resistenza: quel ramo non si usa. I punti che XFOIL non ha
    /// trovato mancano, e li si attraversa con una retta.
    /// </remarks>
    private static double CdDi(PolareProfilo polare, double cl)
    {
        PuntoPolareProfilo[] punti = [.. polare.Punti];
        int minimo = Array.IndexOf(punti, punti.MinBy(punto => punto.Cl)), massimo = Array.IndexOf(punti, punti.MaxBy(punto => punto.Cl));
        if (cl <= punti[minimo].Cl) return punti[minimo].Cd;
        if (cl >= punti[massimo].Cl) return punti[massimo].Cd;
        /* Con il minimo dopo il massimo (polare di soli punti stallati) non c'e un ramo da percorrere. */
        for (int i = minimo; i < massimo; i++)
            if (cl >= punti[i].Cl && cl <= punti[i + 1].Cl)
                return Media(punti[i].Cd, punti[i + 1].Cd, punti[i + 1].Cl > punti[i].Cl ? (cl - punti[i].Cl) / (punti[i + 1].Cl - punti[i].Cl) : 0.0);
        return punti.MinBy(punto => Math.Abs(punto.Cl - cl)).Cd;
    }

    /// <summary>Le due polari che racchiudono il Reynolds e la frazione fra loro in ln Re; agli estremi la stessa due volte.</summary>
    private static (PolareProfilo Sotto, PolareProfilo Sopra, double Frazione) Vicine(IReadOnlyList<PolareProfilo> polari, double reynolds)
    {
        int sopra = 0;
        while (sopra < polari.Count && polari[sopra].Reynolds < reynolds)
            sopra++;
        if (sopra == 0) return (polari[0], polari[0], 0.0);
        if (sopra == polari.Count) return (polari[^1], polari[^1], 0.0);
        (PolareProfilo prima, PolareProfilo dopo) = (polari[sopra - 1], polari[sopra]);
        return (prima, dopo, Math.Log(reynolds / prima.Reynolds) / Math.Log(dopo.Reynolds / prima.Reynolds));
    }

    private static double Media(double primo, double secondo, double frazione) => primo + frazione * (secondo - primo);

    #endregion
}
