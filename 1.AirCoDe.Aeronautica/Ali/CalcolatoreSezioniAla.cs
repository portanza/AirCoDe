using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Colloca nello spazio le sezioni di un'ala con le stesse regole di OpenVSP.
/// </summary>
/// <remarks>
/// Input: una <see cref="DefinizioneAla"/> valida.
/// Output: le sezioni (radice + una per tratto) della semiala destra, in terna OpenVSP:
/// X verso coda, Y verso l'ala destra, Z in alto.
///
/// Regole (OpenVSP, profili non ruotati sul diedro, twist e diedro assoluti):
/// 1. Pianta senza twist: la freccia lega i punti alla frazione di corda PosizioneFreccia
///    di due sezioni consecutive; il diedro ruota il tratto attorno all'asse X.
///    Spostamento del tratto: (b tan(freccia), b cos(diedro), b sin(diedro)).
/// 2. Twist: ogni sezione ruota attorno a un asse parallelo a Y che passa per il punto a
///    PosizioneTwist della sua corda. Il profilo resta nel piano XZ, quindi lo
///    svergolamento letto nella direzione del volo e esattamente quello impostato.
/// 3. Incidenza: tutta l'ala ruota attorno al bordo d'entrata di radice.
/// 4. Rotazione attorno a X (RotazioneXGradi, 90 per la deriva), sempre attorno al LE di
///    radice, poi traslazione in PosizioneRadice. L'ordine 3-4 e quello di OpenVSP: le
///    rotazioni del gruppo XForm si applicano nell'ordine Z, Y, X (manuale XForm di OpenVSP).
/// Cabrare (LE in alto) e una rotazione positiva attorno a +Y: con X verso coda la corda
/// passa da (1, 0, 0) a (cos a, 0, -sin a), cioe il bordo d'uscita scende.
/// </remarks>
public static class CalcolatoreSezioniAla
{
    #region Collocazione delle sezioni: pianta, twist, incidenza, rotazione X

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
        double rotazioneX = Radianti(ala.RotazioneXGradi);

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

            /* Incidenza, poi rotazione attorno a X, entrambe attorno all'origine locale (LE di
               radice); infine la traslazione nella posizione della superficie. */
            bordoEntrata = Colloca(RuotaAttornoX(Cabra(bordoEntrata, incidenza), rotazioneX), ala.PosizioneRadice);
            direzioneCorda = Cabra(direzioneCorda, incidenza).RuotaAttorno(Vettore3D.AsseX, rotazioneX);
            direzioneSpessore = Cabra(direzioneSpessore, incidenza).RuotaAttorno(Vettore3D.AsseX, rotazioneX);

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
    /// percorre il tratto, e si torna al bordo d'entrata sulla sezione esterna.
    /// </remarks>
    private static Punto3D[] BordiEntrataSenzaTwist(DefinizioneAla ala)
    {
        Punto3D[] bordi = new Punto3D[ala.NumeroSezioni];
        bordi[0] = new Punto3D(0.0, 0.0, 0.0);

        for (int i = 1; i < ala.NumeroSezioni; i++)
        {
            TrattoAla tratto = ala.Tratti[i - 1];
            double freccia = Radianti(tratto.FrecciaGradi);
            double diedro = Radianti(tratto.DiedroGradi);

            Vettore3D spostamentoTratto = new(
                tratto.Apertura * Math.Tan(freccia),
                tratto.Apertura * Math.Cos(diedro),
                tratto.Apertura * Math.Sin(diedro));

            Punto3D puntoFrecciaInterno = bordi[i - 1].Trasla(Vettore3D.AsseX, tratto.PosizioneFreccia * ala.Corda(i - 1));
            Punto3D puntoFrecciaEsterno = puntoFrecciaInterno.Trasla(spostamentoTratto, 1.0);
            bordi[i] = puntoFrecciaEsterno.Trasla(Vettore3D.AsseX, -tratto.PosizioneFreccia * ala.Corda(i));
        }

        return bordi;
    }

    #endregion

    #region Rotazioni e traslazione nella terna OpenVSP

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

    /// <summary>
    /// Ruota un punto attorno all'asse X passante per l'origine, regola della mano destra.
    /// </summary>
    /// <remarks>
    /// Input: punto locale e angolo in radianti. Output: punto ruotato. Con 90 gradi l'asse Y
    /// va in +Z: e cosi che OpenVSP rende verticale una deriva (X_Rel_Rotation = 90).
    /// </remarks>
    private static Punto3D RuotaAttornoX(Punto3D punto, double angoloRadianti)
    {
        Vettore3D ruotato = new Vettore3D(punto.X, punto.Y, punto.Z).RuotaAttorno(Vettore3D.AsseX, angoloRadianti);
        return new Punto3D(ruotato.X, ruotato.Y, ruotato.Z);
    }

    /// <summary>Trasla un punto locale nella posizione dell'ala.</summary>
    private static Punto3D Colloca(Punto3D puntoLocale, Punto3D origine)
        => new(puntoLocale.X + origine.X, puntoLocale.Y + origine.Y, puntoLocale.Z + origine.Z);

    /// <summary>Da gradi a radianti.</summary>
    internal static double Radianti(double gradi) => gradi * Math.PI / 180.0;

    #endregion
}
