using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>Prove del confronto fra risultante aerodinamica e peso (Earth Frame e Mass di VSPAERO Span Load).</summary>
/// <remarks>Forze del calcolo vero nel file dell'utente, 22 dic 2026: L 5723.0 N, D 264.1 N, AoA 4.1 gradi, 34.7 m/s, 530 kg.</remarks>
internal static class ProveBilancio
{
    #region Dati del calcolo di riferimento e forze in assi vento

    private const double Gradi = Math.PI / 180.0, L = 5723.0, D = 264.1, Massa = 530.0, Peso = 530.0 * 9.80665;

    private static CondizioneVolo Condizione(double alfa, double beta, double velocita) => new(alfa, beta, new CorrenteAsintotica(velocita, 1.225));

    /// <summary>Forza in assi vento (resistenza, laterale, portanza) scritta nella terna di Rhino.</summary>
    private static Vettore3D DaVento(double alfa, double beta, double resistenza, double laterale, double portanza)
    {
        TernaRiferimento vento = TerneVelivolo.Vento(alfa * Gradi, beta * Gradi);
        return vento.AsseX * -resistenza + vento.AsseY * laterale + vento.AsseZ * -portanza;
    }

    #endregion

    #region Prove di residuo, rampa, assetto e velocita di equilibrio

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Risultante aerodinamica e peso (terna terra)");

        #region Volo livellato: assetto = incidenza

        Vettore3D risultante = DaVento(4.1, 0, D, 0, L);
        BilancioForze livellato = BilancioForze.Calcola(risultante, TerneVelivolo.Terra(0, 4.1 * Gradi, 0).AsseZ, Massa, Condizione(4.1, 0, 34.7))!;
        esito.Verifica("peso = m g0", Math.Abs(livellato.Peso - Peso) < 1e-9, $"{livellato.Peso:0.0} N");
        esito.Verifica("theta = alfa: rampa nulla, resta la resistenza e L - W", Math.Abs(livellato.RampaGradi) < 1e-9
            && Math.Abs(livellato.Residuo.X + D) < 1e-6 && Math.Abs(livellato.Residuo.Y) < 1e-6 && Math.Abs(livellato.Residuo.Z - (Peso - L)) < 1e-6,
            $"X {livellato.Residuo.X:0.0}, Z {livellato.Residuo.Z:0.0} N");

        double gammaPlanata = Math.Atan(D / L) / Gradi;
        esito.Verifica("planata: gamma = -atan(D/L), theta = alfa + gamma", Math.Abs(livellato.RampaEquilibrioGradi + gammaPlanata) < 1e-9
            && Math.Abs(livellato.BeccheggioEquilibrioGradi - (4.1 - gammaPlanata)) < 1e-9 && Math.Abs(livellato.RollioEquilibrioGradi) < 1e-9,
            $"gamma {livellato.RampaEquilibrioGradi:0.00}, theta {livellato.BeccheggioEquilibrioGradi:0.00} gradi");
        esito.Verifica("velocita di planata: V radice(W / R)", Math.Abs(livellato.VelocitaEquilibrio - 34.7 * Math.Sqrt(Peso / Math.Sqrt(L * L + D * D))) < 1e-9, $"{livellato.VelocitaEquilibrio:0.00} m/s");

        #endregion

        #region Salita e discesa: le equazioni degli appunti

        foreach (double gamma in new[] { -10.0, 6.0 })
        {
            BilancioForze bilancio = BilancioForze.Calcola(risultante, TerneVelivolo.Terra(0, (4.1 + gamma) * Gradi, 0).AsseZ, Massa, Condizione(4.1, 0, 34.7))!;
            esito.Verifica($"gamma {gamma:0}: X = -D - W sin(gamma), Z = -L + W cos(gamma)", Math.Abs(bilancio.RampaGradi - gamma) < 1e-9
                && Math.Abs(bilancio.Residuo.X - (-D - Peso * Math.Sin(gamma * Gradi))) < 1e-6 && Math.Abs(bilancio.Residuo.Z - (-L + Peso * Math.Cos(gamma * Gradi))) < 1e-6,
                $"X {bilancio.Residuo.X:0.0}, Z {bilancio.Residuo.Z:0.0} N");
        }

        #endregion

        #region Andata e ritorno: con l'assetto e la velocita trovati il residuo e zero

        foreach ((double alfa, double beta, double laterale) in new[] { (4.1, 0.0, 0.0), (4.1, 5.0, -300.0), (-2.0, -8.0, 450.0), (12.0, 3.0, 800.0) })
        {
            Vettore3D forza = DaVento(alfa, beta, D, laterale, L);
            CondizioneVolo condizione = Condizione(alfa, beta, 34.7);
            BilancioForze primo = BilancioForze.Calcola(forza, TerneVelivolo.Terra(0, 0, 0).AsseZ, Massa, condizione)!;

            /* Imbardata qualsiasi: la direzione del peso non deve dipenderne. */
            Vettore3D verticale = TerneVelivolo.Terra(primo.RollioEquilibrioGradi * Gradi, primo.BeccheggioEquilibrioGradi * Gradi, 37.0 * Gradi).AsseZ;
            double scala = Math.Pow(primo.VelocitaEquilibrio / 34.7, 2);
            BilancioForze secondo = BilancioForze.Calcola(forza * scala, verticale, Massa, Condizione(alfa, beta, primo.VelocitaEquilibrio))!;
            esito.Verifica($"alfa {alfa:0.0}, beta {beta:0.0}: residuo nullo in equilibrio", secondo.Residuo.Modulo < 1e-6
                && Math.Abs(secondo.RampaGradi - primo.RampaEquilibrioGradi) < 1e-7 && Math.Abs(secondo.VelocitaEquilibrio - primo.VelocitaEquilibrio) < 1e-9,
                $"theta {primo.BeccheggioEquilibrioGradi:0.00}, phi {primo.RollioEquilibrioGradi:0.00}, gamma {primo.RampaEquilibrioGradi:0.00} gradi, V {primo.VelocitaEquilibrio:0.00} m/s");
        }

        #endregion

        #region Segni con derapata e rollio: forza data in assi corpo, senza passare da Vento

        /* Valori attesi ricavati a parte: alfa 4, beta 5, phi 10, theta 3 gradi, forza (100, -300, -5700) N. */
        BilancioForze storto = BilancioForze.Calcola(TerneVelivolo.DaCorpoARhino(new Vettore3D(100, -300, -5700)),
            TerneVelivolo.Terra(10 * Gradi, 3 * Gradi, 0).AsseZ, Massa, Condizione(4, 5, 34.7))!;
        esito.Verifica("derapata e rollio: le tre componenti del residuo e la rampa", Math.Abs(storto.Residuo.X + 159.4305) < 1e-3
            && Math.Abs(storto.Residuo.Y - 617.5490) < 1e-3 && Math.Abs(storto.Residuo.Z + 575.0196) < 1e-3 && Math.Abs(storto.RampaGradi + 1.80199) < 1e-4,
            $"X {storto.Residuo.X:0.0}, Y {storto.Residuo.Y:0.0}, Z {storto.Residuo.Z:0.0} N, gamma {storto.RampaGradi:0.00} gradi");

        #endregion

        esito.Verifica("massa, risultante o verticale non valide: null",
            BilancioForze.Calcola(risultante, new Vettore3D(0, 0, -1), 0, Condizione(4.1, 0, 34.7)) is null
            && BilancioForze.Calcola(risultante, new Vettore3D(0, 0, -1), double.NaN, Condizione(4.1, 0, 34.7)) is null
            && BilancioForze.Calcola(new Vettore3D(0, 0, 0), new Vettore3D(0, 0, -1), Massa, Condizione(4.1, 0, 34.7)) is null
            && BilancioForze.Calcola(risultante, new Vettore3D(0, 0, 0), Massa, Condizione(4.1, 0, 34.7)) is null, "null");
    }

    #endregion
}
