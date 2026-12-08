using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Colloca nello spazio le sezioni di un'ala con le stesse regole di OpenVSP.
/// </summary>
/// <remarks>
/// Input: una <see cref="DefinizioneAla"/> valida.
/// Output: le sezioni (radice + una per pannello) della semiala destra, in terna OpenVSP:
/// X verso coda, Y verso l'ala destra, Z in alto.
///
/// Regole (OpenVSP, profili non ruotati sul diedro, twist e diedro assoluti):
/// 1. Pianta senza twist: la freccia lega i punti alla frazione di corda PosizioneFreccia
///    di due sezioni consecutive; il diedro ruota il pannello attorno all'asse X.
///    Spostamento del pannello: (b tan(freccia), b cos(diedro), b sin(diedro)).
/// 2. Twist: ogni sezione ruota attorno a un asse parallelo a Y che passa per il punto a
///    PosizioneTwist della sua corda. Il profilo resta nel piano XZ, quindi lo
///    svergolamento letto nella direzione del volo e esattamente quello impostato.
/// 3. Incidenza: tutta l'ala ruota attorno al bordo d'entrata di radice, poi trasla in
///    PosizioneRadice.
/// Cabrare (LE in alto) e una rotazione positiva attorno a +Y: con X verso coda la corda
/// passa da (1, 0, 0) a (cos a, 0, -sin a), cioe il bordo d'uscita scende.
/// </remarks>
public static class CalcolatoreSezioniAla
{
    #region Sezioni

    /// <summary>
    /// Calcola le sezioni della semiala destra.
    /// </summary>
    /// <remarks>
    /// Input: definizione dell'ala, gia validata con <see cref="DefinizioneAla.Valida"/>.
    /// Output: NumeroSezioni sezioni, dalla radice all'estremita.
    /// </remarks>
    public static IReadOnlyList<SezioneAla> Calcola(DefinizioneAla ala)
    {
        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
            throw new ArgumentException(string.Join(" ", problemi), nameof(ala));

        Punto3D[] bordiEntrataPianta = BordiEntrataSenzaTwist(ala);
        double incidenza = Radianti(ala.IncidenzaGradi);

        SezioneAla[] sezioni = new SezioneAla[ala.NumeroSezioni];

        for (int i = 0; i < ala.NumeroSezioni; i++)
        {
            double corda = ala.Corda(i);
            double twist = Radianti(ala.TwistGradi(i));

            /* Punto fisso del twist: sulla corda non ancora ruotata. */
            Punto3D centroTwist = bordiEntrataPianta[i].Trasla(Vettore3D.AsseX, ala.PosizioneTwist * corda);

            /* Corda e spessore ruotati dal solo twist. */
            Vettore3D direzioneCorda = Cabra(Vettore3D.AsseX, twist);
            Vettore3D direzioneSpessore = Cabra(Vettore3D.AsseZ, twist);
            Punto3D bordoEntrata = centroTwist.Trasla(direzioneCorda, -ala.PosizioneTwist * corda);

            /* Incidenza dell'ala attorno all'origine locale (LE di radice), poi traslazione. */
            bordoEntrata = Colloca(Cabra(bordoEntrata, incidenza), ala.PosizioneRadice);
            direzioneCorda = Cabra(direzioneCorda, incidenza);
            direzioneSpessore = Cabra(direzioneSpessore, incidenza);

            sezioni[i] = new SezioneAla(
                i,
                bordoEntrata,
                bordoEntrata.Trasla(direzioneCorda, corda),
                corda,
                ala.TwistGradi(i),
                direzioneCorda,
                direzioneSpessore,
                ala.Profilo(i));
        }

        return sezioni;
    }

    /// <summary>
    /// Bordi d'entrata di tutte le sezioni nella pianta senza twist, con origine nella radice.
    /// </summary>
    /// <remarks>
    /// Input: definizione dell'ala. Output: un punto per sezione (regola 1 sopra).
    /// Si passa dal bordo d'entrata al punto della freccia sulla sezione interna, si
    /// percorre il pannello, e si torna al bordo d'entrata sulla sezione esterna.
    /// </remarks>
    private static Punto3D[] BordiEntrataSenzaTwist(DefinizioneAla ala)
    {
        Punto3D[] bordi = new Punto3D[ala.NumeroSezioni];
        bordi[0] = new Punto3D(0.0, 0.0, 0.0);

        for (int i = 1; i < ala.NumeroSezioni; i++)
        {
            PannelloAla pannello = ala.Pannelli[i - 1];
            double freccia = Radianti(pannello.FrecciaGradi);
            double diedro = Radianti(pannello.DiedroGradi);

            Vettore3D spostamentoPannello = new(
                pannello.Apertura * Math.Tan(freccia),
                pannello.Apertura * Math.Cos(diedro),
                pannello.Apertura * Math.Sin(diedro));

            Punto3D puntoFrecciaInterno = bordi[i - 1].Trasla(Vettore3D.AsseX, pannello.PosizioneFreccia * ala.Corda(i - 1));
            Punto3D puntoFrecciaEsterno = puntoFrecciaInterno.Trasla(spostamentoPannello, 1.0);
            bordi[i] = puntoFrecciaEsterno.Trasla(Vettore3D.AsseX, -pannello.PosizioneFreccia * ala.Corda(i));
        }

        return bordi;
    }

    #endregion

    #region Rotazione di cabrata

    /// <summary>
    /// Ruota un vettore attorno a +Y (terna OpenVSP) dell'angolo indicato: positivo cabra.
    /// </summary>
    /// <remarks>
    /// Input: vettore e angolo in radianti. Output: (x cos a + z sin a, y, -x sin a + z cos a).
    /// E la rotazione destrorsa attorno a Y; la stessa formula serve per twist e incidenza.
    /// </remarks>
    public static Vettore3D Cabra(Vettore3D vettore, double angoloRadianti)
    {
        double coseno = Math.Cos(angoloRadianti);
        double seno = Math.Sin(angoloRadianti);

        return new Vettore3D(
            vettore.X * coseno + vettore.Z * seno,
            vettore.Y,
            -vettore.X * seno + vettore.Z * coseno);
    }

    /// <summary>Come <see cref="Cabra(Vettore3D, double)"/>, per un punto attorno all'origine.</summary>
    private static Punto3D Cabra(Punto3D punto, double angoloRadianti)
    {
        Vettore3D ruotato = Cabra(new Vettore3D(punto.X, punto.Y, punto.Z), angoloRadianti);
        return new Punto3D(ruotato.X, ruotato.Y, ruotato.Z);
    }

    /// <summary>Trasla un punto locale nella posizione dell'ala.</summary>
    private static Punto3D Colloca(Punto3D puntoLocale, Punto3D origine)
        => new(puntoLocale.X + origine.X, puntoLocale.Y + origine.Y, puntoLocale.Z + origine.Z);

    /// <summary>Da gradi a radianti.</summary>
    internal static double Radianti(double gradi) => gradi * Math.PI / 180.0;

    #endregion
}
