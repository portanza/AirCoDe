namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Un materiale da costruzione, descritto dalla sola densita.
/// </summary>
/// <remarks>
/// Input: nome, densita in kg/m3 e fonte del dato (scheda tecnica, manuale, misura).
/// Output: valore immutabile, usato per passare dal volume di un pezzo alla sua massa.
/// La densita la sceglie sempre l'utente: il plugin non contiene valori "tipici" inventati,
/// perche la densita del legno cambia molto da un pezzo all'altro (la balsa, per esempio,
/// va da tavolette leggerissime ad altre molto dure). La fonte resta scritta accanto al
/// numero, cosi chi rilegge il progetto sa da dove viene.
/// </remarks>
public sealed record Materiale(
    /* Nome leggibile, es. "Balsa media" o "Abete Sitka". */
    string Nome,
    /* Densita in kg/m3. */
    double Densita,
    /* Da dove viene la densita; puo essere vuota. */
    string? Fonte)
{
    #region Controlli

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

        return problemi;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString()
        => string.IsNullOrWhiteSpace(Fonte)
            ? $"Material {Nome}: {Densita:0.#} kg/m3"
            : $"Material {Nome}: {Densita:0.#} kg/m3 ({Fonte})";
}
