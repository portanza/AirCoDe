namespace AirCoDe.Aeronautica.Strutture;

/// <summary>Colore del materiale nel viewport, 0-255.</summary>
public readonly record struct ColoreMateriale(byte R, byte G, byte B);

/// <summary>
/// Un materiale da costruzione: densita, moduli elastici, resistenze, colore.
/// </summary>
/// <remarks>
/// Input: nome, densita in kg/m3 e fonte del dato (scheda tecnica, manuale, misura); il resto e
/// facoltativo, null se non si conosce. Output: valore immutabile, usato per passare dal volume di un
/// pezzo alla sua massa e per i futuri controlli di resistenza.
/// I valori vengono dall'utente o da <see cref="LibreriaMateriali"/>, che dice per ognuno la fonte: la densita
/// del legno cambia molto da un pezzo all'altro. Dove la fonte non da un valore resta null,
/// mai un numero "tipico".
/// Materiali con le fibre (legno, compositi unidirezionali): modulo e resistenze lungo la fibra.
/// </remarks>
public sealed record Materiale(
    /* Nome leggibile, es. "Balsa media" o "Abete Sitka". */
    string Nome,
    /* Densita in kg/m3. */
    double Densita,
    /* Da dove vengono i dati; puo essere vuota. */
    string? Fonte,
    /* Modulo di Young e modulo di taglio, in GPa. */
    double? ModuloYoung = null,
    double? ModuloTaglio = null,
    /* Resistenze a rottura in MPa: flessione (modulo di rottura), trazione, compressione, taglio. */
    double? ResistenzaFlessione = null,
    double? ResistenzaTrazione = null,
    double? ResistenzaCompressione = null,
    double? ResistenzaTaglio = null,
    ColoreMateriale? Colore = null)
{
    #region Controllo dei dati del materiale

    /// <summary>
    /// Elenca i problemi del materiale.
    /// </summary>
    /// <remarks>Input: nessuno. Output: messaggi in italiano, lista vuota se il materiale va bene.</remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];

        if (string.IsNullOrWhiteSpace(Nome))
            problemi.Add("Il materiale non ha un nome.");

        if (!(Densita > 0.0) || double.IsInfinity(Densita))
            problemi.Add($"La densita del materiale {Nome} deve essere un numero positivo (kg/m3): vale {Densita}.");

        foreach ((string nome, double? valore, _) in Proprieta())
            if (valore is { } dato && !(dato > 0.0))
                problemi.Add($"{nome} del materiale {Nome} deve essere positivo: vale {dato}.");

        return problemi;
    }

    #endregion

    #region Proprieta con unita e riassunto

    /// <summary>Moduli e resistenze con nome e unita, anche quelli che mancano (null).</summary>
    public IReadOnlyList<(string Nome, double? Valore, string Unita)> Proprieta() =>
    [
        ("Young modulus E", ModuloYoung, "GPa"),
        ("Shear modulus G", ModuloTaglio, "GPa"),
        ("Bending strength", ResistenzaFlessione, "MPa"),
        ("Tensile strength", ResistenzaTrazione, "MPa"),
        ("Compressive strength", ResistenzaCompressione, "MPa"),
        ("Shear strength", ResistenzaTaglio, "MPa"),
    ];

    /// <inheritdoc />
    public override string ToString()
        => string.IsNullOrWhiteSpace(Fonte)
            ? $"Material {Nome}: {Densita:0.#} kg/m3"
            : $"Material {Nome}: {Densita:0.#} kg/m3 ({Fonte})";

    #endregion
}
