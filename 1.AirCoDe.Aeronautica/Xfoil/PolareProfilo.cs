namespace AirCoDe.Aeronautica.Xfoil;

/// <summary>
/// Un punto della polare di un profilo: incidenza, coefficienti di sezione e transizione.
/// </summary>
/// <remarks>
/// Cd: resistenza totale del profilo (attrito + pressione); CdPressione: la sola parte di pressione.
/// Cm: al quarto di corda, positivo cabrante. Transizione: x/c a cui lo strato limite diventa turbolento
/// (1 = laminare fino al bordo d'uscita).
/// </remarks>
public readonly record struct PuntoPolareProfilo(
    double AlfaGradi, double Cl, double Cd, double CdPressione, double Cm, double TransizioneDorso, double TransizioneVentre)
{
    /// <summary>Efficienza del profilo cl/cd.</summary>
    public double Efficienza => Cl / Cd;
}

/// <summary>
/// Polare di un profilo a un numero di Reynolds, con i punti in ordine crescente di incidenza.
/// </summary>
/// <remarks>
/// Input: nome del profilo, Reynolds sulla corda, Ncrit (e^n: quanto e calma l'aria), punti calcolati, percorso del
/// file del profilo (null se non si sa): e quello che lega la polare alle sezioni dell'ala con lo stesso profilo.
/// Output: i punti e i valori notevoli. Sono coefficienti di sezione (2D): non c'e resistenza indotta.
/// </remarks>
public sealed record PolareProfilo(string Nome, double Reynolds, double Ncrit, IReadOnlyList<PuntoPolareProfilo> Punti, string? File = null)
{
    #region Valori notevoli della polare

    /// <summary>Punto di cl massimo.</summary>
    public PuntoPolareProfilo ClMassimo => Punti.MaxBy(punto => punto.Cl);

    /// <summary>
    /// Vero se dopo il cl massimo la portanza scende: lo stallo e dentro la polare. Falso se la polare finisce mentre
    /// il cl cresce ancora: il massimo vero e piu alto (incidenze finite, o XFOIL non converge oltre).
    /// </summary>
    public bool StalloRaggiunto => Punti[^1].Cl < ClMassimo.Cl - 1e-3;

    /// <summary>Vero se la polare comincia oltre lo stallo a portanza negativa: il cl minimo e dentro la polare, non al suo inizio.</summary>
    public bool StalloRovescioRaggiunto => Punti[0].Cl > Punti.Min(punto => punto.Cl) + 1e-3;

    /// <summary>Punto di resistenza minima.</summary>
    public PuntoPolareProfilo CdMinimo => Punti.MinBy(punto => punto.Cd);

    /// <summary>Punto di efficienza massima cl/cd.</summary>
    public PuntoPolareProfilo EfficienzaMassima => Punti.MaxBy(punto => punto.Efficienza);

    /// <summary>Incidenza di portanza nulla [gradi], per interpolazione; null se il cl non cambia segno.</summary>
    public double? AlfaPortanzaNulla
    {
        get
        {
            for (int i = 1; i < Punti.Count; i++)
            {
                (PuntoPolareProfilo prima, PuntoPolareProfilo dopo) = (Punti[i - 1], Punti[i]);
                if (prima.Cl <= 0.0 && dopo.Cl > 0.0)
                    return prima.AlfaGradi - prima.Cl * (dopo.AlfaGradi - prima.AlfaGradi) / (dopo.Cl - prima.Cl);
            }
            return null;
        }
    }

    /// <summary>
    /// Pendenza cl(alfa) [1/grado]: retta dei minimi quadrati fra -2 e +4 gradi; null con meno di tre punti.
    /// </summary>
    public double? PendenzaPortanza
    {
        get
        {
            PuntoPolareProfilo[] lineari = [.. Punti.Where(punto => punto.AlfaGradi is >= -2.001 and <= 4.001)];
            if (lineari.Length < 3)
                return null;
            double alfaMedia = lineari.Average(punto => punto.AlfaGradi), clMedio = lineari.Average(punto => punto.Cl);
            return lineari.Sum(punto => (punto.AlfaGradi - alfaMedia) * (punto.Cl - clMedio))
                / lineari.Sum(punto => (punto.AlfaGradi - alfaMedia) * (punto.AlfaGradi - alfaMedia));
        }
    }

    #endregion

    /// <summary>Reynolds breve per le legende: "Re 1.5M" oppure "Re 200k".</summary>
    public string EtichettaReynolds => Reynolds >= 999_500.0
        ? FormattableString.Invariant($"Re {Reynolds / 1e6:0.##}M")
        : FormattableString.Invariant($"Re {Reynolds / 1e3:0.#}k");

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant($"{Nome} {EtichettaReynolds} Ncrit {Ncrit:0.#}: {Punti.Count} points");
}
