using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Traiettoria del baricentro in volo stazionario: una retta, o un'elica ad asse verticale in virata.
/// </summary>
/// <remarks>
/// Input: velocita del baricentro [m/s], verticale verso il basso (si normalizza), velocita angolare di virata Omega [rad/s]
/// attorno alla verticale, positiva a destra (0 = volo rettilineo). Velocita e verticale nella stessa terna, destrorsa.
/// Output: spostamento del baricentro [m] dopo il tempo t, nella stessa terna.
/// Ipotesi: assetto, velocita e comandi costanti. Velocita e quella rispetto all'aria; se l'aria si muove (<see cref="Vento"/>), lo spostamento
/// rispetto al suolo ha in piu Vento per tempo: in virata il cerchio viene trascinato.
///
/// Con k la verticale e V = Vk k + Vo (parte verticale e parte orizzontale), Vo gira attorno a k con Omega costante;
/// integrando nel tempo:
///   s(t) = Vk t k + Vo sin(Omega t) / Omega + (k x Vo) (1 - cos(Omega t)) / Omega.
/// Il raggio e |Vo| / Omega. Per Omega che tende a zero torna s = V t.
/// </remarks>
public sealed record Traiettoria(Vettore3D Velocita, Vettore3D Basso, double VelocitaAngolare)
{
    /// <summary>Velocita dell'aria rispetto al suolo, costante [m/s], nella stessa terna; nulla = aria ferma.</summary>
    public Vettore3D Vento { get; init; }

    #region Traiettoria di una condizione di volo

    /// <summary>Sopra questa derapata, in gradi, il rollio e una scivolata rettilinea e non una virata; come in VSPAERO Span Load.</summary>
    public const double DerapataNullaGradi = 0.05;

    /// <summary>
    /// Traiettoria dall'assetto e dalla condizione di volo, in assi corpo.
    /// </summary>
    /// <remarks>
    /// Input: verticale verso il basso in assi corpo (asse Z della terna terra), condizione di volo. Con derapata nulla il
    /// rollio e quello di una virata coordinata (<see cref="VirataStazionaria.DaAssetto"/>), come nelle analisi; con derapata
    /// il volo e rettilineo. Output: null se con quel rollio la virata coordinata non si calcola.
    /// </remarks>
    public static Traiettoria? DaAssetto(Vettore3D giuCorpo, CondizioneVolo condizione)
    {
        double rollioGradi = Math.Abs(VirataStazionaria.RollioGradi(giuCorpo));
        if (Math.Abs(condizione.DerapataGradi) >= DerapataNullaGradi || rollioGradi < VirataStazionaria.RollioMinimoGradi)
            return new Traiettoria(condizione.VelocitaCorpo, giuCorpo, 0.0);
        return VirataStazionaria.DaAssetto(giuCorpo, condizione.VelocitaCorpo) is { } virata
            ? new Traiettoria(condizione.VelocitaCorpo, giuCorpo, virata.VelocitaAngolare) : null;
    }

    #endregion

    #region Posizione nel tempo

    /// <summary>Spostamento del baricentro [m] al tempo t [s]; t negativo = strada gia fatta.</summary>
    public Vettore3D Spostamento(double tempo)
    {
        double angolo = VelocitaAngolare * tempo;
        if (Math.Abs(angolo) < 1e-9)
            return (Velocita + Vento) * tempo;

        Vettore3D verticale = Basso * (1.0 / Basso.Modulo);
        double discesa = Velocita.Scalare(verticale);
        Vettore3D orizzontale = Velocita - verticale * discesa;
        return verticale * (discesa * tempo) + orizzontale * (Math.Sin(angolo) / VelocitaAngolare)
            + verticale.Vettoriale(orizzontale) * ((1.0 - Math.Cos(angolo)) / VelocitaAngolare) + Vento * tempo;
    }

    #endregion

    #region Cerchio osculatore

    /// <summary>
    /// Il cerchio che segue meglio la traiettoria nella posizione attuale del baricentro; null se la strada e una retta.
    /// </summary>
    /// <remarks>
    /// Siano V la velocita rispetto al suolo (Vento compreso) e a = Omega k x Vo l'accelerazione: solo la parte di a perpendicolare a V, a_n, curva la strada.
    /// Il raggio e V^2 / |a_n| e il centro sta dal lato di a_n. In aria ferma a e tutta perpendicolare a V e il raggio e V^2 / (Omega |Vo|): scendendo e un
    /// po' piu grande di quello dell'elica, |Vo| / Omega, visto dall'alto. Vento costante: non cambia a, ma cambia V, quindi il raggio.
    /// </remarks>
    public CerchioOsculatore? Osculatore()
    {
        Vettore3D verticale = Basso * (1.0 / Basso.Modulo), alSuolo = Velocita + Vento;
        double velocita = alSuolo.Modulo;
        if (!(velocita > 1e-6))
            return null;
        Vettore3D tangente = alSuolo * (1.0 / velocita), accelerazione = verticale.Vettoriale(Velocita) * VelocitaAngolare;
        Vettore3D normale = accelerazione - tangente * accelerazione.Scalare(tangente);
        /* Sotto un milionesimo di m/s2 la strada e diritta: il raggio supererebbe ogni disegno. */
        if (!(normale.Modulo > 1e-6))
            return null;
        double raggio = velocita * velocita / normale.Modulo;
        return new CerchioOsculatore(normale * (raggio / normale.Modulo), tangente, raggio);
    }

    #endregion
}

/// <summary>Cerchio osculatore di una traiettoria: centro visto dal baricentro [m], versore della velocita rispetto al suolo, raggio [m].</summary>
/// <remarks>Stessa terna della traiettoria. Il piano e quello di centro e tangente.</remarks>
public readonly record struct CerchioOsculatore(Vettore3D Centro, Vettore3D Tangente, double Raggio);
