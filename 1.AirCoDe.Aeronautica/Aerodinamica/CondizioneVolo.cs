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
    #region Volo prima di una raffica

    /// <summary>
    /// Il volo un istante prima della raffica, se questo e il primo istante di una raffica; null in aria ferma o con vento costante.
    /// </summary>
    /// <remarks>
    /// Lo scrive <see cref="MotoAria.Applica"/>. Incidenza, derapata e Vinf sono quelle nuove e danno le forze; il moto del baricentro
    /// (traiettoria, accelerazione omega x V) e ancora quello di prima.
    /// </remarks>
    public CondizioneVolo? PrimaDellaRaffica { get; init; }

    /// <summary>Velocita del baricentro che conta per l'inerzia, in assi corpo [m/s]: quella di prima della raffica, se c'e.</summary>
    /// <remarks>Un vento costante si somma e basta: non cambia l'accelerazione, quindi qui non serve.</remarks>
    public Vettore3D VelocitaInerziale => (PrimaDellaRaffica ?? this).VelocitaCorpo;

    #endregion

    #region Velocita in assi corpo e virata

    /// <summary>Oltre questa incidenza [gradi] si avvisa che lo stallo e vicino: VSPAERO non lo vede.</summary>
    public const double IncidenzaDiAvviso = 10.0;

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

    /// <summary>
    /// Lo stesso volo con un'altra velocita rispetto all'aria: ne ricava incidenza, derapata e Vinf.
    /// </summary>
    /// <remarks>Input: velocita in assi corpo [m/s]. Output: null se non va in avanti, perche l'aria arriverebbe da dietro. E il contrario di <see cref="VelocitaCorpo"/>; nove decimali, cosi andata e ritorno danno lo stesso numero e VSPAERO non ricalcola.</remarks>
    public CondizioneVolo? ConVelocita(Vettore3D velocita)
    {
        if (!(velocita.X > 0.0))
            return null;
        double modulo = velocita.Modulo;
        return this with
        {
            IncidenzaGradi = Math.Round(Math.Atan2(velocita.Z, velocita.X) * 180.0 / Math.PI, 9),
            DerapataGradi = Math.Round(Math.Asin(Math.Clamp(velocita.Y / modulo, -1.0, 1.0)) * 180.0 / Math.PI, 9),
            Corrente = Corrente with { Vinf = Math.Round(modulo, 9) },
        };
    }

    /// <summary>Lo stesso volo in virata; con una raffica la rotazione e quella di prima, per inerzia, quindi vale per tutti e due gli istanti.</summary>
    public CondizioneVolo ConVirata(VirataStazionaria virata)
        => this with { Virata = virata, PrimaDellaRaffica = PrimaDellaRaffica is { } prima ? prima with { Virata = virata } : null };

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
           + (PrimaDellaRaffica is { } prima ? $", gust (before: AoA {prima.IncidenzaGradi:0.##} deg, Beta {prima.DerapataGradi:0.##} deg, V {prima.Corrente.Vinf:0.##} m/s)" : "")
           + (InVirata ? $", turn rate {Virata!.VelocitaAngolare * 180.0 / Math.PI:0.##} deg/s (R {Virata.Raggio(Virata.VelocitaOrizzontale(VelocitaInerziale)):0.#} m)" : "");

    #endregion
}
