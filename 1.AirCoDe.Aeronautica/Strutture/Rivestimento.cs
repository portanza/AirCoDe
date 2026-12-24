namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Un rivestimento sottile dell'ala: tela, film termoretraibile, compensato del cassone (D-box).
/// </summary>
/// <remarks>
/// Input: nome, estensione in frazione di corda a partire dal bordo d'entrata (sopra e sotto),
/// massa per unita di superficie in kg/m2, nome del materiale, e il materiale stesso se c'e.
/// Output: valore immutabile.
/// Estensione 1 = tutto il profilo (tela o film); per esempio 0.3 = dal bordo d'entrata al
/// 30 % della corda su dorso e ventre, come il compensato del cassone davanti al longherone.
/// Il rivestimento e trattato come un guscio sottile: massa = massa areale x area, con il
/// baricentro della superficie esterna (si trascura lo spostamento di meta spessore verso
/// l'interno, dell'ordine del millimetro).
/// </remarks>
public sealed record Rivestimento(
    string Nome,
    /* x/c fin dove arriva il rivestimento, dal bordo d'entrata: (0, 1]. */
    double EstensioneCorda,
    /* Massa per unita di superficie in kg/m2 (densita x spessore, oppure dato del fornitore). */
    double MassaAreale,
    /* Nome del materiale, o testo vuoto. */
    string Materiale,
    /* Il materiale, se il rivestimento e dato con materiale e spessore. */
    Strutture.Materiale? DatiMateriale = null)
{
    /// <summary>Spessore [m]: massa per unita di superficie diviso densita del materiale; 0 se il materiale non c'e.</summary>
    public double Spessore => DatiMateriale is { Densita: > 0.0 } materiale ? MassaAreale / materiale.Densita : 0.0;

    #region Controllo dei dati del rivestimento

    /// <summary>Elenca i problemi del rivestimento.</summary>
    /// <remarks>Input: nessuno. Output: messaggi, lista vuota se va bene.</remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];

        if (!(EstensioneCorda > 0.0 && EstensioneCorda <= 1.0))
            problemi.Add($"{Nome}: l'estensione in corda deve stare in (0, 1]; vale {EstensioneCorda}.");

        if (!(MassaAreale > 0.0))
            problemi.Add($"{Nome}: la massa per unita di superficie deve essere positiva (kg/m2).");

        return problemi;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString()
        => $"Skin {Nome}: LE to {EstensioneCorda:0.###} c, {MassaAreale * 1000.0:0.#} g/m2";
}
