using System.Text;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Cio che serve per dire se il velivolo e in equilibrio: forze e momenti in assi corpo, comandi, stabilita.
/// </summary>
/// <remarks>
/// Forze [N], null senza massa o Earth Frame: Peso, Inerzia = - m (a radiale + a tangenziale), Residua = R + W + inerzia. Momenti [N m]: rollio, beccheggio,
/// imbardata. Tutti sulla stessa terna corpo. Fusoliera = la parte di MomentoAerodinamico dovuta alla fusoliera, null se non e collegata. Comandi vuoti e PuntoNeutro null se VSPAERO non ha dato le derivate. Ascisse e corda in metri, terna OpenVSP.
/// </remarks>
internal sealed record StatoEquilibrio(
    Vettore3D? Peso, Vettore3D? Inerzia, Vettore3D? Residua,
    Vettore3D MomentoAerodinamico, Vettore3D MomentoInerzia, InerziaVelivolo? Momenti, bool InVirata,
    IReadOnlyList<ComandoVerificato> Comandi, double? PuntoNeutro, double Baricentro, double Corda, Vettore3D? Fusoliera = null)
{
    /// <summary>Accelerazione radiale e tangenziale del baricentro [m/s^2].</summary>
    public (double Radiale, double Tangenziale) Accelerazioni { get; init; }

    /// <summary>Condizione di volo del calcolo: se e il primo istante di una raffica, forze e momenti residui vanno letti in un altro modo.</summary>
    public Aeronautica.Aerodinamica.CondizioneVolo? Condizione { get; init; }
}

/// <summary>Scrive lo stato di equilibrio in parole: prima in inglese, poi in italiano.</summary>
internal static class TestoEquilibrio
{
    #region Soglie del giudizio

    /// <summary>Margine statico consigliato, in frazione della corda di riferimento.</summary>
    private const double MargineConsigliato = 0.05;

    #endregion

    #region Testo nelle due lingue

    internal static string Scrivi(StatoEquilibrio stato) => Scrivi(stato, false) + "\r\n\r\n" + Scrivi(stato, true);

    private static string Scrivi(StatoEquilibrio stato, bool italiano)
    {
        string T(string inglese, string testoItaliano) => italiano ? testoItaliano : inglese;
        /* Con + 0.0 un valore piccolo e negativo non si scrive "-0". */
        static double Intero(double valore) => Math.Round(valore) + 0.0;
        /* Un modello in scala pesa pochi newton: con valori piccoli servono i decimali. */
        static string Terna(Vettore3D valore, double massimo) => massimo switch
        {
            >= 500.0 or 0.0 => $"{Intero(valore.X),9:F0} {Intero(valore.Y),9:F0} {Intero(valore.Z),9:F0}",
            >= 50.0 => $"{valore.X,9:F1} {valore.Y,9:F1} {valore.Z,9:F1}",
            _ => $"{valore.X,9:F2} {valore.Y,9:F2} {valore.Z,9:F2}",
        };
        double pesoMassimo = stato.Peso?.Modulo ?? 0.0;
        /* Per i momenti la misura e il peso per la corda. */
        double momentoMassimo = pesoMassimo * stato.Corda;
        StringBuilder testo = new();

        #region Forze

        testo.AppendLine(T("AIRCRAFT EQUILIBRIUM", "EQUILIBRIO DEL VELIVOLO"));
        bool raffica = stato.Condizione?.PrimaDellaRaffica is not null;
        if (raffica)
            testo.AppendLine(T("GUST, FIRST INSTANT: the aircraft is not in equilibrium. The residual force and moment are what starts to move it.",
                "RAFFICA, PRIMO ISTANTE: il velivolo non e in equilibrio. Forza e momento residui sono cio che comincia a muoverlo."));
        if (stato is { Peso: { } peso, Inerzia: { } inerzia, Residua: { } residua })
        {
            /* Il pilota sente la spinta del sedile, cioe la forza aerodinamica: in equilibrio e uguale e opposta al peso apparente. */
            Vettore3D apparente = peso + inerzia;
            double fattore = (residua - apparente).Modulo / peso.Modulo;
            testo.AppendLine(T("Forces, body axes [N]    forward     right      down", "Forze, assi corpo [N]     avanti    destra     basso"));
            testo.AppendLine($"  {T("Weight", "Peso"),-19}{Terna(peso, pesoMassimo)}");
            testo.AppendLine($"  {T("Inertia force", "Forza d'inerzia"),-19}{Terna(inerzia, pesoMassimo)}");
            testo.AppendLine($"  {T("Apparent weight", "Peso apparente"),-19}{Terna(apparente, pesoMassimo)}   {T($"the pilot feels {fattore:F2} g", $"il pilota sente {fattore:F2} g")}");
            testo.AppendLine($"  {T("Residual force", "Forza residua"),-19}{Terna(residua, pesoMassimo)}   {T("0 with constant speed = equilibrium", "0 e velocita costante = equilibrio")}");
            string tendenza = Math.Abs(stato.Accelerazioni.Tangenziale) < 0.05 ? T("constant speed", "velocita costante")
                : stato.Accelerazioni.Tangenziale > 0.0 ? T("speeding up", "la velocita aumenta") : T("slowing down", "la velocita diminuisce");
            testo.AppendLine(T($"  Acceleration: radial {stato.Accelerazioni.Radiale:F2}, tangential {stato.Accelerazioni.Tangenziale:F2} m/s2 ({tendenza}). The inertia force is their sum times the mass, reversed.",
                $"  Accelerazione: radiale {stato.Accelerazioni.Radiale:F2}, tangenziale {stato.Accelerazioni.Tangenziale:F2} m/s2 ({tendenza}). La forza d'inerzia e la loro somma per la massa, con verso opposto."));
            if (raffica)
            {
                static string Accelerazione(double g) => $"{Math.Abs(g) * Aeronautica.Aerodinamica.AtmosferaIsa.GravitaStandard:F1} m/s2 ({Math.Abs(g):F2} g)";
                double verticale = residua.Z / peso.Modulo, laterale = residua.Y / peso.Modulo;
                testo.AppendLine(T($"  Acceleration that begins, body axes: {Accelerazione(verticale)} {(verticale < 0.0 ? "upwards" : "downwards")}, {Accelerazione(laterale)} to the {(laterale > 0.0 ? "right" : "left")}.",
                    $"  Accelerazione che comincia, assi corpo: {Accelerazione(verticale)} verso {(verticale < 0.0 ? "l'alto" : "il basso")}, {Accelerazione(laterale)} verso {(laterale > 0.0 ? "destra" : "sinistra")}."));
            }
        }
        else
            testo.AppendLine(T("Forces: connect Earth Frame and Mass.", "Forze: collega Earth Frame e Mass."));

        #endregion

        #region Momenti

        testo.AppendLine();
        testo.AppendLine(T("Moments about CG [N m]      roll     pitch       yaw", "Momenti sul CG [N m]      rollio  becchegg. imbardata"));
        testo.AppendLine($"  {T("Aerodynamic", "Aerodinamici"),-19}{Terna(stato.MomentoAerodinamico, momentoMassimo)}");
        if (stato.Fusoliera is { } fusoliera)
            testo.AppendLine($"  {T("  of it, fuselage", "  la fusoliera"),-19}{Terna(fusoliera, momentoMassimo)}");
        testo.AppendLine($"  {T("Inertia", "D'inerzia"),-19}{Terna(stato.MomentoInerzia, momentoMassimo)}");
        testo.AppendLine($"  {T("Residual moment", "Momento residuo"),-19}{Terna(stato.MomentoAerodinamico + stato.MomentoInerzia, momentoMassimo)}   {T("0 = equilibrium", "0 = equilibrio")}");
        testo.AppendLine(T("  Inertia: from the mass already turning, -omega x (I omega), there also in a steady turn. Residual = aerodynamic + inertia: what starts to turn the aircraft.",
            "  D'inerzia: dalla massa che gia ruota, -omega x (I omega), c'e anche in virata stazionaria. Residuo = aerodinamici + inerzia: cio che comincia a ruotare il velivolo."));
        if (stato.InVirata)
            testo.AppendLine(stato.Momenti is { } valori
                ? $"  Ixx {valori.Ixx:F0}  Iyy {valori.Iyy:F0}  Izz {valori.Izz:F0} kg m2" + (valori.Stimata ? T(" (estimated, Raymer)", " (stimati, Raymer)") : "")
                : T("  Inertia moment left out: connect Mass or Moments of Inertia.", "  Momento d'inerzia non contato: collega Mass o Moments of Inertia."));

        /* Conta il momento aggiunto dalla raffica, non quello totale, che comprende un comando non ancora a punto: il suo segno e quello della stabilita. */
        if (raffica && stato.Condizione is { PrimaDellaRaffica: { } prima } dopo && Math.Abs(dopo.IncidenzaGradi - prima.IncidenzaGradi) > 0.1 && stato.PuntoNeutro is double neutroRaffica)
            testo.AppendLine(neutroRaffica > stato.Baricentro
                ? T("  The pitching moment added by the gust works against the change of angle of attack: the aircraft reduces the gust by itself.", "  Il momento di beccheggio aggiunto dalla raffica si oppone al cambio di incidenza: il velivolo smorza la raffica da solo.")
                : T("  The pitching moment added by the gust increases the change of angle of attack: the aircraft makes the gust worse.", "  Il momento di beccheggio aggiunto dalla raffica aumenta il cambio di incidenza: il velivolo peggiora la raffica."));

        #endregion

        #region Comandi

        testo.AppendLine();
        testo.AppendLine(raffica ? T("Controls that would bring the residual moment to zero in this instant; the pilot has not reacted yet", "Comandi che annullerebbero il momento residuo in questo istante; il pilota non ha ancora reagito")
            : T("Controls that bring the residual moment to zero", "Comandi che annullano il momento residuo"));
        if (stato.Comandi.Count == 0)
            testo.AppendLine(stato.PuntoNeutro is null
                ? T("  Not computed: switch Stability on.", "  Non calcolati: accendi Stability.")
                : T("  Not computed: the surfaces have no Aileron, Elevator or Rudder, or VSPAERO did not give their effect.", "  Non calcolati: sulle superfici non c'e nessun Aileron, Elevator o Rudder, o VSPAERO non ne ha dato l'effetto."));
        foreach (ComandoVerificato comando in stato.Comandi)
        {
            testo.Append($"  {comando.Nome,-10} {T("now", "ora")} {comando.AttualeGradi,5:F1}   {T("needed", "serve")} {comando.NecessariaGradi,6:F1}   {T("travel", "corsa")} {comando.MassimaGradi:F0} {T("deg", "gradi")}: ");
            testo.AppendLine(comando.Basta
                ? T($"enough ({comando.Impegno:P0} of the travel)", $"basta ({comando.Impegno:P0} della corsa)")
                : T($"NOT ENOUGH. {Rimedio(comando.Tipo, false)}: at least {comando.Ingrandimento:F1} times", $"NON BASTA. {Rimedio(comando.Tipo, true)}: almeno {comando.Ingrandimento:F1} volte"));
        }

        #endregion

        #region Stabilita in beccheggio

        testo.AppendLine();
        /* Il punto neutro viene da due incidenze distanti un grado, quindi vale anche in virata. */
        if (stato.PuntoNeutro is double neutro)
        {
            double distanza = neutro - stato.Baricentro, margine = distanza / stato.Corda, manca = (MargineConsigliato - margine) * stato.Corda;
            testo.Append(distanza < 0.0
                ? T($"Pitch stability: UNSTABLE. The CG is {-distanza * 1000.0:F0} mm behind the neutral point.", $"Stabilita in beccheggio: INSTABILE. Il baricentro e {-distanza * 1000.0:F0} mm dietro il punto neutro.")
                : T($"Pitch stability: stable, static margin {margine:P1}. The CG is {distanza * 1000.0:F0} mm ahead of the neutral point.", $"Stabilita in beccheggio: stabile, margine statico {margine:P1}. Il baricentro e {distanza * 1000.0:F0} mm davanti al punto neutro."));
            if (manca > 0.0)
            {
                testo.AppendLine();
                testo.Append(T($"  For a {MargineConsigliato:P0} margin move the CG {manca * 1000.0:F0} mm forward, or enlarge the horizontal tail or its arm; if there is none yet, connect Horizontal Tail when you have it.", $"  Per un margine del {MargineConsigliato:P0} porta il baricentro {manca * 1000.0:F0} mm piu avanti, o aumenta superficie o braccio dello stabilizzatore; se non c'e ancora, collega Horizontal Tail quando lo avrai."));
            }
            testo.AppendLine();
            testo.Append(stato.Fusoliera is null
                ? T("  Without the fuselage, which takes some stability away: when you have it, connect Fuselage.", "  Senza la fusoliera, che toglie un po' di stabilita: quando c'e, collega Fuselage.")
                : T("  The fuselage is included.", "  La fusoliera e compresa."));
        }
        else
            testo.Append(T("Pitch stability: switch Stability on.", "Stabilita in beccheggio: accendi Stability."));

        #endregion

        return testo.ToString();
    }

    /// <summary>Che cosa ingrandire quando un comando non basta.</summary>
    private static string Rimedio(TipoSuperficieMobile tipo, bool italiano) => tipo switch
    {
        TipoSuperficieMobile.Aileron => italiano ? "Aumenta superficie dell'alettone x distanza dal piano di simmetria" : "Increase aileron area x distance from the symmetry plane",
        TipoSuperficieMobile.Elevator => italiano ? "Aumenta superficie dell'equilibratore x braccio di coda" : "Increase elevator area x tail arm",
        _ => italiano ? "Aumenta superficie del timone x braccio della deriva" : "Increase rudder area x fin arm",
    };

    #endregion
}
