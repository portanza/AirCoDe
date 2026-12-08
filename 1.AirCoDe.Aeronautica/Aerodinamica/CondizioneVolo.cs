namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Condizione di volo di un calcolo: angoli della corrente e corrente asintotica.
/// </summary>
/// <remarks>
/// Input: incidenza e derapata in gradi, come AoA e Beta di VSPAERO; corrente (Vinf, Rho).
/// Output: valore immutabile, prodotto dal Wind Frame e usato dalle analisi (VSPAERO).
/// Convenzioni (verificate con VSPAERO 3.57.1, 8 dic 2026): AoA positiva cabra; Beta positiva
/// con il vento relativo da destra. Con Beta = +5 gradi e diedro 5 gradi la semiala destra
/// e piu caricata e la forza laterale va verso sinistra: effetto diedro stabile, come atteso.
/// </remarks>
public sealed record CondizioneVolo(double IncidenzaGradi, double DerapataGradi, CorrenteAsintotica Corrente)
{
    /// <summary>Viscosita dinamica dell'aria ISA al livello del mare [Pa s] (ISA, 15 gradi C).</summary>
    public const double ViscositaLivelloMare = 1.7894e-5;

    /// <summary>Numero di Mach, come in <see cref="CorrenteAsintotica"/>.</summary>
    public double Mach => Corrente.Mach;

    /// <summary>
    /// Numero di Reynolds riferito alla lunghezza indicata: Re = Rho Vinf L / mu.
    /// </summary>
    /// <remarks>
    /// Input: lunghezza di riferimento in metri (per VSPAERO la cref). Output: Re.
    /// mu e quella ISA al livello del mare: con Rho di quota e una stima (mu dipende dalla
    /// temperatura, non dalla densita).
    /// </remarks>
    public double Reynolds(double lunghezza) => Corrente.Rho * Corrente.Vinf * lunghezza / ViscositaLivelloMare;

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Flight condition: AoA {IncidenzaGradi:0.##} deg, Beta {DerapataGradi:0.##} deg, Vinf {Corrente.Vinf:0.##} m/s, Rho {Corrente.Rho:0.####} kg/m3, Mach {Mach:0.###}";
}
