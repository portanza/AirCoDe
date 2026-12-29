using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>Prove della traiettoria del baricentro: planata dritta, elica in virata, scivolata.</summary>
internal static class ProveTraiettoria
{
    private const double RadiantiPerGrado = Math.PI / 180.0;

    /// <summary>Esegue le prove.</summary>
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Traiettoria del velivolo");

        /* Terna terra in assi corpo, con imbardata qualunque: la traiettoria non deve dipenderne. */
        static Vettore3D Giu(double phi, double theta) => TerneVelivolo.DaRhinoACorpo(TerneVelivolo.Terra(phi * RadiantiPerGrado, theta * RadiantiPerGrado, 0.6).AsseZ);
        static double Scalare(Vettore3D a, Vettore3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        static CondizioneVolo Volo(double alfa, double beta) => new(alfa, beta, new CorrenteAsintotica(36.3, 1.225));
        static double Distanza(Vettore3D a, Vettore3D b) => (a - b).Modulo;

        #region Volo dritto

        /* Theta 0.5 e alfa 4: discesa di 3.5 gradi. */
        Vettore3D giu = Giu(0.0, 0.5);
        Traiettoria planata = Traiettoria.DaAssetto(giu, Volo(4.0, 0.0))!;
        double discesa = Math.Asin(Scalare(planata.Spostamento(10.0), giu) / 363.0) / RadiantiPerGrado;
        esito.Verifica("ali orizzontali: retta, in discesa di alfa meno theta", Math.Abs(discesa - 3.5) < 1e-9 && Distanza(planata.Spostamento(10.0), planata.Spostamento(5.0) * 2.0) < 1e-9, $"{discesa:0.000} gradi");
        esito.Verifica("rollio con derapata: scivolata rettilinea", Traiettoria.DaAssetto(Giu(20.0, 0.5), Volo(4.0, 5.0)) is { VelocitaAngolare: 0.0 }, "");
        esito.Verifica("volo dritto: nessun cerchio osculatore", planata.Osculatore() is null, "raggio infinito");

        #endregion

        #region Virata

        foreach (double rollio in new[] { 30.0, -30.0 })
        {
            giu = Giu(rollio, 0.5);
            CondizioneVolo volo = Volo(4.0, 0.0);
            Traiettoria virata = Traiettoria.DaAssetto(giu, volo)!;
            VirataStazionaria moto = VirataStazionaria.DaAssetto(giu, volo.VelocitaCorpo)!;

            /* La derivata nello spazio e la velocita, la derivata seconda omega x V: confronto con le differenze. */
            const double passo = 1e-3;
            Vettore3D velocita = (virata.Spostamento(passo) - virata.Spostamento(-passo)) * (0.5 / passo);
            Vettore3D accelerazione = (virata.Spostamento(passo) + virata.Spostamento(-passo)) * (1.0 / (passo * passo));
            esito.Verifica($"rollio {rollio:0}: parte tangente alla velocita e accelera come la virata",
                Distanza(velocita, volo.VelocitaCorpo) < 1e-5 && Distanza(accelerazione, moto.AccelerazioneBaricentro(volo.VelocitaCorpo)) < 1e-4, $"{accelerazione.Modulo:0.00} m/s2");

            /* Mezzo giro: due raggi di lato; un giro intero: sopra il punto di partenza. */
            double raggio = Math.Abs(moto.Raggio(moto.VelocitaOrizzontale(volo.VelocitaCorpo)));
            Vettore3D mezzo = virata.Spostamento(0.5 * moto.Periodo), giro = virata.Spostamento(moto.Periodo);
            double diLato = (mezzo - giu * Scalare(mezzo, giu)).Modulo, scarto = (giro - giu * Scalare(giro, giu)).Modulo;
            esito.Verifica($"rollio {rollio:0}: elica con il raggio della virata, dalla parte dell'ala bassa",
                Math.Abs(diLato - 2.0 * raggio) < 1e-6 && scarto < 1e-6 && Math.Sign(mezzo.Y) == Math.Sign(rollio), $"R {raggio:0.0} m, giro in {moto.Periodo:0.0} s, scende di {Scalare(giro, giu):0.0} m");

            /* Cerchio osculatore: passa per il baricentro, dalla parte della virata; in un centesimo di secondo la strada non se ne stacca; con il vento cambia raggio. */
            foreach (Vettore3D vento in new Vettore3D[] { default, new(-8.0, 3.0, 1.0) })
            {
                Traiettoria strada = virata with { Vento = vento };
                CerchioOsculatore cerchio = strada.Osculatore()!.Value;
                double stacco = new[] { -0.01, 0.01 }.Max(tempo => Math.Abs(Distanza(strada.Spostamento(tempo), cerchio.Centro) - cerchio.Raggio));
                double inPianta = moto.VelocitaOrizzontale(volo.VelocitaCorpo), atteso = raggio * Math.Pow(volo.VelocitaCorpo.Modulo / inPianta, 2);
                esito.Verifica($"rollio {rollio:0}, vento {vento.Modulo:0.0} m/s: cerchio osculatore",
                    Math.Abs(cerchio.Centro.Modulo - cerchio.Raggio) < 1e-9 && Math.Abs(Scalare(cerchio.Centro, cerchio.Tangente)) < 1e-9 && Math.Sign(cerchio.Centro.Y) == Math.Sign(rollio)
                    && stacco < 1e-5 && (vento == default ? Math.Abs(cerchio.Raggio - atteso) < 1e-6 : Math.Abs(cerchio.Raggio - atteso) > 1.0), $"R {cerchio.Raggio:0.0} m");
            }
        }

        esito.Verifica("rollio oltre 80 gradi: nessuna traiettoria", Traiettoria.DaAssetto(Giu(85.0, 0.0), Volo(4.0, 0.0)) is null, "");

        #endregion
    }
}
