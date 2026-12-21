using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Una superficie mobile costruita: la parte che si muove, gia deflessa, e la sua cerniera.
/// </summary>
/// <remarks>Una voce per semiala: l'ala simmetrica ne ha due per ogni superficie mobile.</remarks>
public sealed record SuperficieMobileCostruita(SuperficieMobile Mobile, bool Destra, Brep Parte, Line Cerniera, double DeflessioneGradi);

/// <summary>
/// Ala tagliata dalle superfici mobili: parte fissa e parti mobili.
/// </summary>
public sealed record AlaConSuperficiMobili(IReadOnlyList<Brep> Fissa, IReadOnlyList<SuperficieMobileCostruita> Mobili);

/// <summary>
/// Taglia la superficie dell'ala lungo le cerniere delle superfici mobili e ruota le parti mobili.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala (con le superfici mobili), risultato di <see cref="CostruttoreAla"/>
/// in metri e nella terna Rhino, tolleranza in metri.
/// Output: <see cref="AlaConSuperficiMobili"/>, in metri.
///
/// Geometria, come in OpenVSP:
/// - posizione in apertura: frazione Eta della semiapertura, misurata lungo i tratti (somma degli
///   Span) dalla radice. Dentro un tratto il loft e rigato, quindi bordo d'entrata, bordo d'uscita
///   e piano di sezione si interpolano linearmente fra le due sezioni del tratto;
/// - cerniera: alla profondita data dal bordo d'uscita, sulla corda locale (a meta spessore);
/// - deflessione positiva = bordo d'uscita in basso, cioe verso il lato opposto all'asse Y del
///   piano di sezione (che punta all'estradosso). Il verso della rotazione non si deduce dalla
///   terna: si prova sul bordo d'uscita e, se sale, si inverte.
/// Sulla semiala sinistra i piani si specchiano; l'alettone devia al contrario, il flap uguale.
/// </remarks>
public static class CostruttoreSuperficiMobili
{
    /// <summary>
    /// Taglia e deflette. Restituisce null (con errore) se un taglio non riesce.
    /// </summary>
    public static AlaConSuperficiMobili? Costruisci(DefinizioneAla ala, RisultatoAla risultato, double tolleranza, IDiagnostica diagnostica)
    {
        if (ala.Mobili.Count == 0 || risultato.Superfici.Count == 0)
            return new AlaConSuperficiMobili(risultato.Superfici, []);

        /* Specchio del piano di simmetria: e il piano XZ di OpenVSP, portato nella terna Rhino. */
        Point3d origine = CostruttoreAla.PuntoRhino(new Punto3D(0.0, 0.0, 0.0));
        Vector3d normaleSimmetria = CostruttoreAla.PuntoRhino(new Punto3D(0.0, 1.0, 0.0)) - origine;
        Transform specchio = Transform.Mirror(new Plane(origine, normaleSimmetria));

        /* Lato di ogni superficie: la semiala destra e quella delle corde. */
        Point3d centroDestra = risultato.Corde[^1].PointAt(0.5);
        double latoDestra = (centroDestra - origine) * normaleSimmetria;

        List<Brep> destra = [], sinistra = [];
        foreach (Brep superficie in risultato.Superfici)
        {
            Point3d centro = superficie.GetBoundingBox(true).Center;
            ((centro - origine) * normaleSimmetria * latoDestra >= 0.0 ? destra : sinistra).Add(superficie.DuplicateBrep());
        }

        List<SuperficieMobileCostruita> mobili = [];
        /* Le lame devono attraversare tutta la semiala: lunghe quanto apertura e corde insieme. */
        double misura = 2.0 * (ala.Tratti.Sum(tratto => tratto.Apertura) + risultato.Corde.Max(corda => corda.Length));

        foreach (SuperficieMobile mobile in ala.Mobili)
        {
            Stazione inizio = StazioneA(ala, risultato, mobile.InizioApertura);
            Stazione fine = StazioneA(ala, risultato, mobile.FineApertura);

            Point3d cernieraInizio = inizio.BordoUscita + mobile.ProfonditaCorda * (inizio.BordoEntrata - inizio.BordoUscita);
            Point3d cernieraFine = fine.BordoUscita + mobile.ProfonditaCorda * (fine.BordoEntrata - fine.BordoUscita);
            Vector3d alto = inizio.Alto + fine.Alto;
            alto.Unitize();

            Tagli tagli = new(
                PianoStazione(inizio, cernieraInizio),
                PianoStazione(fine, cernieraFine),
                new Plane(cernieraInizio, cernieraFine - cernieraInizio, alto),
                new Line(cernieraInizio, cernieraFine),
                alto,
                (inizio.BordoUscita + fine.BordoUscita) * 0.5);

            if (!Ritaglia(destra, tagli, misura, tolleranza, mobile.DeflessioneGradi, out Brep? parteDestra, out double angoloDestra))
            {
                diagnostica.Errore("Control Surfaces", $"{mobile.Nome}: il taglio della semiala destra non e riuscito.");
                return null;
            }
            mobili.Add(new SuperficieMobileCostruita(mobile, true, parteDestra!, tagli.Cerniera, angoloDestra));

            if (!ala.Simmetrica || sinistra.Count == 0)
                continue;

            double deflessioneSinistra = mobile.Antisimmetrica ? -mobile.DeflessioneGradi : mobile.DeflessioneGradi;
            Tagli tagliSinistra = tagli.Trasforma(specchio);
            if (!Ritaglia(sinistra, tagliSinistra, misura, tolleranza, deflessioneSinistra, out Brep? parteSinistra, out double angoloSinistra))
            {
                diagnostica.Errore("Control Surfaces", $"{mobile.Nome}: il taglio della semiala sinistra non e riuscito.");
                return null;
            }
            mobili.Add(new SuperficieMobileCostruita(mobile, false, parteSinistra!, tagliSinistra.Cerniera, angoloSinistra));
        }

        return new AlaConSuperficiMobili([.. destra, .. sinistra], mobili);
    }

    #region Stazioni in apertura

    /// <summary>Corda e verso dell'estradosso a una stazione dell'apertura.</summary>
    private readonly record struct Stazione(Point3d BordoEntrata, Point3d BordoUscita, Vector3d Alto);

    /// <summary>
    /// Stazione alla frazione eta della semiapertura, misurata lungo i tratti dalla radice.
    /// </summary>
    private static Stazione StazioneA(DefinizioneAla ala, RisultatoAla risultato, double eta)
    {
        double totale = ala.Tratti.Sum(tratto => tratto.Apertura);
        double resto = Math.Clamp(eta, 0.0, 1.0) * totale;

        int tratto = 0;
        while (tratto < ala.Tratti.Count - 1 && resto > ala.Tratti[tratto].Apertura)
        {
            resto -= ala.Tratti[tratto].Apertura;
            tratto++;
        }

        double t = Math.Clamp(resto / ala.Tratti[tratto].Apertura, 0.0, 1.0);
        Line interna = risultato.Corde[tratto], esterna = risultato.Corde[tratto + 1];
        Vector3d alto = (1.0 - t) * risultato.PianiSezione[tratto].YAxis + t * risultato.PianiSezione[tratto + 1].YAxis;
        alto.Unitize();

        return new Stazione(
            interna.From + t * (esterna.From - interna.From),
            interna.To + t * (esterna.To - interna.To),
            alto);
    }

    /// <summary>Piano di taglio in apertura: contiene la corda locale e il verso dell'estradosso.</summary>
    private static Plane PianoStazione(Stazione stazione, Point3d puntoCerniera)
        => new(puntoCerniera, stazione.BordoUscita - stazione.BordoEntrata, stazione.Alto);

    #endregion

    #region Taglio e rotazione

    /// <summary>I tre piani di taglio di una superficie mobile, con cerniera e riferimenti.</summary>
    private sealed record Tagli(Plane Inizio, Plane Fine, Plane Cerniera3D, Line Cerniera, Vector3d Alto, Point3d BordoUscita)
    {
        public Tagli Trasforma(Transform trasformazione)
        {
            Plane inizio = Inizio, fine = Fine, cerniera3D = Cerniera3D;
            inizio.Transform(trasformazione);
            fine.Transform(trasformazione);
            cerniera3D.Transform(trasformazione);
            Line cerniera = Cerniera;
            cerniera.Transform(trasformazione);
            Vector3d alto = Alto;
            alto.Transform(trasformazione);
            Point3d bordo = BordoUscita;
            bordo.Transform(trasformazione);
            return new Tagli(inizio, fine, cerniera3D, cerniera, alto, bordo);
        }
    }

    /// <summary>
    /// Taglia le superfici della semiala, toglie la parte mobile e la ruota attorno alla cerniera.
    /// </summary>
    /// <remarks>
    /// Le superfici passano per riferimento: alla fine contengono la sola parte fissa.
    /// La parte mobile e quella fra i due piani in apertura e dal lato del bordo d'uscita
    /// rispetto al piano della cerniera.
    /// </remarks>
    private static bool Ritaglia(List<Brep> superfici, Tagli tagli, double misura, double tolleranza, double deflessioneGradi, out Brep? parte, out double angoloGradi)
    {
        parte = null;
        angoloGradi = deflessioneGradi;

        Brep[] lame =
        [
            Lama(tagli.Inizio, misura),
            Lama(tagli.Fine, misura),
            Lama(tagli.Cerniera3D, misura),
        ];

        /* Verso "dentro" per ogni piano: dalla parte del pezzo mobile. */
        Point3d interno = tagli.Cerniera.PointAt(0.5) + 0.5 * (tagli.BordoUscita - tagli.Cerniera.PointAt(0.5));
        bool DentroLaSuperficie(Point3d punto) =>
            Lato(tagli.Inizio, punto) * Lato(tagli.Inizio, interno) > 0.0
            && Lato(tagli.Fine, punto) * Lato(tagli.Fine, interno) > 0.0
            && Lato(tagli.Cerniera3D, punto) * Lato(tagli.Cerniera3D, interno) > 0.0;

        List<Brep> fisse = [], mobili = [];
        foreach (Brep superficie in superfici)
        {
            Brep[] pezzi = superficie.Split(lame, tolleranza);
            if (pezzi.Length == 0)
                pezzi = [superficie];

            foreach (Brep pezzo in pezzi)
            {
                AreaMassProperties? proprieta = AreaMassProperties.Compute(pezzo);
                Point3d centro = proprieta?.Centroid ?? pezzo.GetBoundingBox(true).Center;
                (DentroLaSuperficie(centro) ? mobili : fisse).Add(pezzo);
            }
        }

        if (mobili.Count == 0)
            return false;

        Brep[] unite = Brep.JoinBreps(mobili, tolleranza) ?? [.. mobili];
        parte = unite.Length == 1 ? unite[0] : unite.OrderByDescending(brep => brep.GetArea()).First();

        Brep[] fisseUnite = Brep.JoinBreps(fisse, tolleranza) ?? [.. fisse];
        superfici.Clear();
        superfici.AddRange(fisseUnite);

        if (Math.Abs(deflessioneGradi) < 1e-9)
            return true;

        /* Il verso si prova: con deflessione positiva il bordo d'uscita deve scendere (contro "Alto"). */
        Vector3d asse = tagli.Cerniera.Direction;
        Transform rotazione = Transform.Rotation(deflessioneGradi * Math.PI / 180.0, asse, tagli.Cerniera.From);
        Point3d prova = tagli.BordoUscita;
        prova.Transform(rotazione);
        double discesa = -((prova - tagli.BordoUscita) * tagli.Alto);
        if (discesa * deflessioneGradi < 0.0)
            rotazione = Transform.Rotation(-deflessioneGradi * Math.PI / 180.0, asse, tagli.Cerniera.From);

        parte.Transform(rotazione);
        return true;
    }

    /// <summary>Superficie piana quadrata, centrata sul piano, per tagliare.</summary>
    private static Brep Lama(Plane piano, double misura)
        => new PlaneSurface(piano, new Interval(-misura, misura), new Interval(-misura, misura)).ToBrep();

    /// <summary>Distanza con segno di un punto dal piano.</summary>
    private static double Lato(Plane piano, Point3d punto) => piano.DistanceTo(punto);

    #endregion
}
