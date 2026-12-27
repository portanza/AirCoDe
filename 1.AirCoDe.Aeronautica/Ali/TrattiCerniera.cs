using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>Un pezzo di superficie mobile: da dove a dove va in apertura e quanto e profondo ai due capi, in frazione della corda locale.</summary>
public readonly record struct TrattoCerniera(double InizioApertura, double FineApertura, double ProfonditaInizio, double ProfonditaFine);

/// <summary>
/// Divide una superficie mobile nei pezzi che servono a descrivere la sua cerniera diritta.
/// </summary>
/// <remarks>
/// La cerniera vera, quella disegnata in Rhino, e una retta fra i due capi. Il sub-surface di OpenVSP tiene invece la profondita in
/// frazione di corda: su un'ala a piu tratti, o con la punta raccordata, i due non coincidono. Sull'equilibratore dell'MDM un solo
/// sub-surface aveva il 13% di area in piu. Con un pezzo per tratto la profondita ai capi di ognuno e quella della retta.
/// </remarks>
public static class TrattiCerniera
{
    #region Pezzi della superficie mobile

    /// <summary>Profondita minima di un pezzo: vicino a una punta stretta la retta puo uscire dal bordo d'uscita.</summary>
    private const double ProfonditaMinima = 0.02;

    /// <summary>Profondita del corno, che si muove tutto intero: un filo meno della corda, perche il sub-surface non arrivi sul bordo d'entrata.</summary>
    public const double ProfonditaCorno = 0.98;

    /// <summary>
    /// I pezzi della superficie mobile, dalla radice all'estremita; uno solo se la cerniera sta in un tratto.
    /// </summary>
    /// <remarks>
    /// Input: ala valida, una sua superficie mobile. Una punta raccordata, fatta di molti tratti corti, conta due pezzi: basta a seguirne la
    /// curva, e tanti pezzi piccoli non cadrebbero sui pannelli di VSPAERO.
    /// Il corno (<see cref="SuperficieMobile.AltezzaCorno"/>) comincia un pezzo suo, profondo quasi tutta la corda. VSPAERO inclina i pannelli
    /// di un sub-surface attorno al suo bordo davanti: per il corno e il bordo d'entrata, non la cerniera vera. Se il bordo d'entrata ha piu
    /// freccia della cerniera l'effetto del corno viene un poco piu piccolo del vero.
    /// </remarks>
    public static IReadOnlyList<TrattoCerniera> Calcola(DefinizioneAla ala, SuperficieMobile mobile)
    {
        (double[] posti, Func<double, (Punto3D BordoEntrata, Vettore3D Corda)> stazione) = Stazioni(ala);
        (Punto3D inizio, Vettore3D verso) = Retta(stazione, mobile.InizioApertura, mobile.CernieraInizio, mobile.FineCerniera, mobile.CernieraInFondo);
        double Profondita(double posto) => Math.Max(ProfonditaMinima, 1.0 - Frazione(stazione, posto, inizio.Trasla(verso, posto - mobile.InizioApertura)));

        /* Una divisione dell'ala appena accanto al corno farebbe un pezzo sottilissimo: vale solo il corno. */
        List<double> capi = [mobile.InizioApertura, .. Divisioni(ala, posti).Where(posto => posto > mobile.InizioApertura + 1e-3 && posto < mobile.FineApertura - 1e-3
            && !(mobile.HaCorno && Math.Abs(posto - mobile.FineCerniera) < 0.01)), mobile.FineApertura];
        if (mobile.HaCorno)
        {
            capi.Add(mobile.FineCerniera);
            capi.Sort();
        }
        return [.. capi.Skip(1).Zip(capi, (dopo, prima) => mobile.HaCorno && prima >= mobile.FineCerniera - 1e-9
            ? new TrattoCerniera(prima, dopo, ProfonditaCorno, ProfonditaCorno)
            : new TrattoCerniera(prima, dopo, Profondita(prima), Profondita(dopo)))];
    }

    /* Dove la cerniera, dritta, arriva cosi vicino al bordo d'entrata della punta non ci sta piu; la parte che si muove tutta comincia un poco prima. */
    internal const double VicinoAlBordo = 0.1;
    private const double InizioParteIntera = 0.2;

    /// <summary>
    /// Altezza della parte di punta che sta tutta dietro la cerniera, in frazione della semiapertura; 0 se la cerniera arriva in fondo.
    /// </summary>
    /// <remarks>
    /// Input: ala, superficie mobile che arriva all'estremita. In una punta che va molto indietro il bordo d'entrata raggiunge la cerniera,
    /// che e dritta, prima della fine: oltre quel punto non resta niente davanti, e la punta si muove tutta con la superficie mobile.
    /// </remarks>
    public static double AltezzaOltreCerniera(DefinizioneAla ala, SuperficieMobile mobile)
    {
        if (mobile.FineApertura < 1.0 - 1e-6 || Prolungata(ala, mobile, 1.0) is not < VicinoAlBordo)
            return 0.0;
        double dentro = 1.0 - ala.AltezzaPunta, fuori = 1.0;
        if (Prolungata(ala, mobile, dentro + 1e-6) is not > InizioParteIntera)
            return 0.0;
        for (int i = 0; i < 40; i++)
            if (0.5 * (dentro + fuori) is var mezzo && Prolungata(ala, mobile, mezzo) is > InizioParteIntera) dentro = mezzo; else fuori = mezzo;
        return 1.0 - dentro;
    }

    /// <summary>
    /// Dove arriva in fondo una cerniera diretta sulla centina dove comincia la punta, in frazione della corda; null se non ci entra.
    /// </summary>
    /// <remarks>
    /// Input: ala, superficie mobile con il suo corno gia messo. In una punta la corda si accorcia e va indietro in pochi centimetri: puntare
    /// alla sua ultima corda inclinerebbe tutta la cerniera. La direzione la danno quindi le due centine dell'elemento principale, e da li in
    /// poi la cerniera va dritta. Vale solo per un elemento corto (<see cref="DefinizioneAla.HaElementoDiPunta"/>), non per un pannello esterno.
    /// </remarks>
    public static double? Prolungata(DefinizioneAla ala, SuperficieMobile mobile) => Prolungata(ala, mobile, mobile.FineCerniera);

    /// <summary>La stessa cerniera, letta a una frazione della semiapertura.</summary>
    private static double? Prolungata(DefinizioneAla ala, SuperficieMobile mobile, double posto)
    {
        double centina = 1.0 - ala.AltezzaPunta;
        if (!ala.HaElementoDiPunta || mobile.InizioApertura > centina - 1e-3 || posto < centina + 1e-9)
            return null;
        (_, Func<double, (Punto3D BordoEntrata, Vettore3D Corda)> stazione) = Stazioni(ala);
        (Punto3D inizio, Vettore3D verso) = Retta(stazione, mobile.InizioApertura, mobile.CernieraInizio, centina, mobile.CernieraFine);
        return Frazione(stazione, posto, inizio.Trasla(verso, posto - mobile.InizioApertura));
    }

    /// <summary>Bordo d'entrata e corda a ogni frazione della semiapertura, e le frazioni a cui stanno le sezioni.</summary>
    private static (double[] Posti, Func<double, (Punto3D BordoEntrata, Vettore3D Corda)> Stazione) Stazioni(DefinizioneAla ala)
    {
        /* Le sezioni non dipendono dalle superfici mobili, che passano di qui per sapere dove arriva la loro cerniera: senza toglierle si girerebbe in tondo. */
        IReadOnlyList<SezioneAla> sezioni = CalcolatoreSezioniAla.Calcola(ala with { SuperficiMobili = null });
        double[] posti = new double[sezioni.Count];
        double apertura = ala.Tratti.Sum(tratto => tratto.Apertura);
        for (int i = 1; i < posti.Length; i++)
            posti[i] = posti[i - 1] + ala.Tratti[i - 1].Apertura / apertura;
        return (posti, posto =>
        {
            int tratto = Math.Clamp(Array.FindIndex(posti, valore => valore >= posto - 1e-12) - 1, 0, posti.Length - 2);
            double t = Math.Clamp((posto - posti[tratto]) / (posti[tratto + 1] - posti[tratto]), 0.0, 1.0);
            SezioneAla interna = sezioni[tratto], esterna = sezioni[tratto + 1];
            Punto3D bordo = interna.BordoEntrata.Trasla(esterna.BordoEntrata.Meno(interna.BordoEntrata), t);
            return (bordo, interna.BordoUscita.Trasla(esterna.BordoUscita.Meno(interna.BordoUscita), t).Meno(bordo));
        });
    }

    /// <summary>La cerniera per due punti, dati in frazione di apertura e di corda: primo punto, e spostamento per tutta la semiapertura.</summary>
    private static (Punto3D Inizio, Vettore3D Verso) Retta(Func<double, (Punto3D BordoEntrata, Vettore3D Corda)> stazione, double posto1, double corda1, double posto2, double corda2)
    {
        ((Punto3D bordo1, Vettore3D verso1), (Punto3D bordo2, Vettore3D verso2)) = (stazione(posto1), stazione(posto2));
        Punto3D inizio = bordo1.Trasla(verso1, corda1);
        return (inizio, bordo2.Trasla(verso2, corda2).Meno(inizio) * (1.0 / (posto2 - posto1)));
    }

    /// <summary>Frazione di corda, dal bordo d'entrata, a cui cade un punto.</summary>
    private static double Frazione(Func<double, (Punto3D BordoEntrata, Vettore3D Corda)> stazione, double posto, Punto3D punto)
    {
        (Punto3D bordo, Vettore3D corda) = stazione(posto);
        return punto.Meno(bordo).Scalare(corda) / corda.Scalare(corda);
    }

    /// <summary>Stazioni in cui l'ala cambia forma: le sezioni date dal progettista e, in una punta raccordata, quella di mezzo.</summary>
    private static IEnumerable<double> Divisioni(DefinizioneAla ala, double[] posti)
    {
        int prima = 0;
        for (int i = 1; i < posti.Length; i++)
        {
            if (ala.Tratti[i - 1].Intermedio && i < posti.Length - 1)
                continue;
            if (i - prima > 1)
                yield return posti[(prima + i) / 2];
            yield return posti[i];
            prima = i;
        }
    }

    #endregion
}
