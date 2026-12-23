using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Condizione di volo di un calcolo: angoli della corrente, corrente asintotica e polo dei momenti.
/// </summary>
/// <remarks>
/// Input: incidenza e derapata in gradi, come AoA e Beta di VSPAERO; corrente (Vinf, Rho, e
/// velocita del suono e viscosita per Mach e Reynolds, vedi <see cref="CorrenteAsintotica"/>);
/// polo dei momenti in metri, assi OpenVSP (X verso coda, Y a destra, Z su), di solito il
/// baricentro: e l'origine del Wind Frame, passata a VSPAERO come Xcg, Ycg, Zcg. Se manca,
/// l'origine del modello (datum).
/// Output: valore immutabile, prodotto dal Wind Frame e usato dalle analisi (VSPAERO).
/// Convenzioni (verificate con VSPAERO 3.57.1, 8 dic 2026): AoA positiva cabra; Beta positiva
/// con il vento relativo da destra. Con Beta = +5 gradi e diedro 5 gradi la semiala destra
/// e piu caricata e la forza laterale va verso sinistra: effetto diedro stabile, come atteso.
/// Virata: facoltativa. Non ha un componente suo (una virata e solo una condizione di volo, decisione
/// di Luca): se presente, le analisi chiedono le derivate di stabilita e aggiungono l'effetto di p, q, r
/// attorno al polo dei momenti. La ricava <see cref="VirataStazionaria.DaAssetto"/> dal rollio di Earth Frame,
/// quando la derapata e nulla.
/// </remarks>
public sealed record CondizioneVolo(double IncidenzaGradi, double DerapataGradi, CorrenteAsintotica Corrente,
    Punto3D PoloMomenti = default, VirataStazionaria? Virata = null)
{
    #region Velocita in assi corpo e virata

    /// <summary>
    /// Velocita del baricentro in assi corpo [m/s]: u = V cos(a) cos(b), v = V sin(b), w = V sin(a) cos(b).
    /// </summary>
    /// <remarks>Stesse formule di <see cref="Riferimenti.TerneVelivolo.Vento"/> (asse X vento in assi corpo) per V.</remarks>
    public Vettore3D VelocitaCorpo
    {
        get
        {
            double alfa = IncidenzaGradi * Math.PI / 180.0, beta = DerapataGradi * Math.PI / 180.0;
            double velocita = Corrente.Vinf;
            return new Vettore3D(velocita * Math.Cos(alfa) * Math.Cos(beta), velocita * Math.Sin(beta), velocita * Math.Sin(alfa) * Math.Cos(beta));
        }
    }

    /// <summary>Vero se c'e una virata con velocita angolare non nulla.</summary>
    public bool InVirata => Virata is { VelocitaAngolare: not 0.0 };

    #endregion

    #region Numeri di Mach e di Reynolds

    /// <summary>Viscosita dinamica dell'aria ISA al livello del mare [Pa s] (ISA, 15 gradi C).</summary>
    public const double ViscositaLivelloMare = CorrenteAsintotica.ViscositaLivelloMare;

    /// <summary>Numero di Mach, come in <see cref="CorrenteAsintotica.Mach"/>: con la velocita del suono della corrente.</summary>
    public double Mach => Corrente.Mach;

    /// <summary>
    /// Numero di Reynolds riferito alla lunghezza indicata: Re = Rho Vinf L / mu.
    /// </summary>
    /// <remarks>
    /// Input: lunghezza di riferimento in metri (per VSPAERO la cref). Output: Re, con la mu della
    /// corrente (<see cref="CorrenteAsintotica.Reynolds"/>): quella della quota ISA se la corrente
    /// viene dall'atmosfera, altrimenti quella del livello del mare.
    /// </remarks>
    public double Reynolds(double lunghezza) => Corrente.Reynolds(lunghezza);

    #endregion

    #region Polo dei momenti e riassunto

    /// <summary>Vero se il polo dei momenti e l'origine del modello (datum), cioe nessun baricentro dato.</summary>
    public bool PoloNelDatum => PoloMomenti == default;

    /// <summary>Riassunto leggibile, mostrato da Grasshopper.</summary>
    public override string ToString()
        => $"Flight condition: AoA {IncidenzaGradi:0.##} deg, Beta {DerapataGradi:0.##} deg, Vinf {Corrente.Vinf:0.##} m/s, Rho {Corrente.Rho:0.####} kg/m3, Mach {Mach:0.###}{(Corrente.Quota is double quota ? $" (ISA h {quota:0.#} m)" : "")}, moment ref. ({PoloMomenti.X:0.###}, {PoloMomenti.Y:0.###}, {PoloMomenti.Z:0.###}) m"
           + (InVirata ? $", turn rate {Virata!.VelocitaAngolare * 180.0 / Math.PI:0.##} deg/s (R {Virata.Raggio(Virata.VelocitaOrizzontale(VelocitaCorpo)):0.#} m)" : "");

    #endregion
}
