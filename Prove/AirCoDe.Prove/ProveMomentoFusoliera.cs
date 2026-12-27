using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Prove;

/// <summary>Prove del fianco e del momento della fusoliera.</summary>
internal static class ProveMomentoFusoliera
{
    public static void Esegui(Esito esito)
    {
        FiancoDellaFusoliera(esito);
        Fusoliera(esito);
    }

    /// <summary>Il fianco della fusoliera dice quanto possono stare larghi gli spinotti: confronto con l'ellissoide.</summary>
    private static void FiancoDellaFusoliera(Esito esito)
    {
        Esito.Titolo("Fianco della fusoliera");
        /* Ellissoide 6 x 0.6 x 0.9 m: alla stazione x e quota z la meta larghezza e 0.3 radice(1 - (x/3 - 1)^2 - (z/0.45)^2). */
        DefinizioneFusoliera corpo = ProveFusoliera.Ellissoide(6.0, 0.6, 0.9, 81, 64);
        Punto3D naso = corpo.PosizioneNaso;
        double peggiore = 0.0;
        foreach (double x in new[] { 1.0, 2.2, 3.0, 4.4 })
            foreach (double z in new[] { -0.15, 0.02, 0.2 })
                peggiore = Math.Max(peggiore, Math.Abs(corpo.Fianco(naso.X + x, naso.Z + z)!.Value - 0.3 * Math.Sqrt(1.0 - Math.Pow(x / 3.0 - 1.0, 2) - Math.Pow(z / 0.45, 2))));
        esito.Verifica("meta larghezza in un punto come l'ellissoide", peggiore < 0.002, $"scarto massimo {peggiore * 1000:0.00} mm");
        esito.Verifica("fuori dalla fusoliera non c'e fianco", corpo.Fianco(naso.X - 0.1, naso.Z) is null && corpo.Fianco(naso.X + 6.1, naso.Z) is null && corpo.Fianco(naso.X + 3.0, naso.Z + 0.6) is null, "");
    }

    #region Momento della fusoliera

    private static void Fusoliera(Esito esito)
    {
        Esito.Titolo("Momento della fusoliera (Munk)");
        /* Valori tabellati di Lamb per l'ellissoide allungato: l/d 2.99: k1 0.122, k2 0.803; 6.01: 0.045, 0.918; 9.97: 0.021, 0.960. */
        esito.Verifica("k2 - k1 come la tabella di Lamb", Math.Abs(MomentoFusoliera.Munk(2.99) - 0.681) < 0.0015 && Math.Abs(MomentoFusoliera.Munk(6.01) - 0.873) < 0.0015
            && Math.Abs(MomentoFusoliera.Munk(9.97) - 0.939) < 0.0015 && MomentoFusoliera.Munk(1.0) == 0.0 && MomentoFusoliera.Munk(1e6) > 0.9999,
            $"{MomentoFusoliera.Munk(2.99):0.000}, {MomentoFusoliera.Munk(6.01):0.000}, {MomentoFusoliera.Munk(9.97):0.000}");

        /* Ellissoide 6 x 0.6 x 0.9: integrale di pi w^2 / 4 = (2/3) l pi w^2 / 4. */
        DefinizioneFusoliera corpo = ProveFusoliera.Ellissoide(6.0, 0.6, 0.9, 81, 64);
        MomentoFusoliera momento = MomentoFusoliera.Da(corpo);
        esito.Verifica("volumi per beccheggio e imbardata", Math.Abs(momento.VolumePianta / (4.0 * Math.PI * 0.09) - 1) < 0.003 && Math.Abs(momento.VolumeFianco / (4.0 * Math.PI * 0.2025) - 1) < 0.003,
            $"{momento.VolumePianta:0.000}, {momento.VolumeFianco:0.000} m3");
        Vettore3D coppia = momento.Momento(800, 5, 5);
        esito.Verifica("segni: con incidenza cabra, con vento da destra gira via dal vento; instabile", coppia.X == 0 && coppia.Y > 0 && coppia.Z < 0
            && momento.Momento(800, -5, -5).Y == -coppia.Y && Math.Abs(momento.Momento(800, 0, 0).Y) < 1e-12, $"M {coppia.Y:0.0}, N {coppia.Z:0.0} N m");
        double passo = 1e-4 * 180 / Math.PI;
        esito.Verifica("pendenze = differenze finite", Math.Abs((momento.Momento(1, 3 + passo, 0).Y - momento.Momento(1, 3 - passo, 0).Y) / 2e-4 - momento.PendenzaBeccheggio(3)) < 1e-6
            && Math.Abs((momento.Momento(1, 0, 3 + passo).Z - momento.Momento(1, 0, 3 - passo).Z) / 2e-4 - momento.PendenzaImbardata(3)) < 1e-6, "");

        #region Polare e derivate

        RiferimentiVspAero riferimenti = new(16.0, 14.0, 16.0 / 14.0, new Punto3D(2.8, 0, 0));
        double pendenzaCL = 5.5, margine = 0.15;
        Dictionary<string, double> valori = new()
        {
            ["CL_Alpha"] = pendenzaCL, ["CMm_Total"] = 0.01, ["CMy_Total"] = 0.01, ["CMm_Alpha"] = -margine * pendenzaCL, ["CMy_Alpha"] = -margine * pendenzaCL,
            ["CMn_Total"] = 0.0, ["CMz_Total"] = 0.0, ["CMn_Beta"] = 0.05, ["CMz_Beta"] = -0.05, ["SM"] = margine, ["X_np"] = 2.8 + margine * riferimenti.Cref,
        };
        DerivateStabilitaVspAero derivate = new DerivateStabilitaVspAero(valori).ConFusoliera(momento, 4.0, 0.0, riferimenti);
        esito.Verifica("derivate: SM = -CMm_alfa / CL_alfa e X_np = Xcg + SM cref anche con la fusoliera",
            derivate.Valori["SM"] < margine && Math.Abs(derivate.Valori["SM"] + derivate.Valori["CMm_Alpha"] / pendenzaCL) < 1e-12
            && Math.Abs(derivate.Valori["X_np"] - 2.8 - derivate.Valori["SM"] * riferimenti.Cref) < 1e-12, $"SM {margine:0.000} -> {derivate.Valori["SM"]:0.0000}");
        esito.Verifica("derivate: CMn e CMz opposti, imbardata meno stabile", derivate.Valori["CMn_Beta"] < 0.05 && Math.Abs(derivate.Valori["CMn_Beta"] + derivate.Valori["CMz_Beta"]) < 1e-15, $"{derivate.Valori["CMn_Beta"]:0.0000}");

        #endregion
    }

    #endregion
}
