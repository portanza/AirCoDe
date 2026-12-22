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
/// Ala tagliata dalle superfici mobili: parte fissa (solidi) e parti mobili.
/// </summary>
public sealed record AlaConSuperficiMobili(IReadOnlyList<Brep> Fissa, IReadOnlyList<SuperficieMobileCostruita> Mobili);

/// <summary>
/// Taglia l'ala come solido lungo le cerniere delle superfici mobili e ruota le parti mobili.
/// </summary>
/// <remarks>
/// Input: definizione dell'ala (con le superfici mobili), risultato di <see cref="CostruttoreAla"/>
/// in metri e nella terna Rhino, tolleranza in metri.
/// Output: <see cref="AlaConSuperficiMobili"/>, in metri.
///
/// Metodo dell'utente (definizione GH di AirCoDe 1, poi Aileron_Component):
/// 1. l'ala di ogni semiala diventa un solido (loft chiuso alle estremita con CapPlanarHoles);
/// 2. solido di taglio = blocco dietro la cerniera, fra le due stazioni in apertura, UNITO a un
///    tronco di cono attorno all'asse di cerniera (raggio in frazione della corda locale);
/// 3. parte mobile = ala INTERSECATO taglio: il cono le da il naso convesso;
///    parte fissa = ala MENO taglio: il cono le lascia l'incavo concavo;
/// 4. la parte mobile ruota della deflessione attorno all'asse di cerniera.
/// OpenVSP non vede nulla di tutto questo: il sub-surface non cambia la forma, VSPAERO ruota la
/// zona attorno alla sola linea di cerniera. La geometria qui serve a Rhino.
///
/// Stazioni come in OpenVSP: frazione Eta della semiapertura, misurata lungo i tratti (somma degli
/// Span) dalla radice; dentro un tratto il loft e rigato, quindi bordo d'entrata, bordo d'uscita e
/// piano di sezione si interpolano linearmente fra le due sezioni.
/// Deflessione positiva = bordo d'uscita in basso, cioe contro l'asse Y del piano di sezione (che
/// punta all'estradosso): il verso della rotazione si prova sul bordo d'uscita, non si deduce.
/// Sulla semiala sinistra il taglio si specchia; l'alettone devia al contrario, il flap uguale.
/// </remarks>
public static class CostruttoreSuperficiMobili
{
    /// <summary>
    /// Taglia e deflette. Restituisce null (con errore) se un'operazione booleana non riesce.
    /// </summary>
    public static AlaConSuperficiMobili? Costruisci(DefinizioneAla ala, RisultatoAla risultato, double tolleranza, IDiagnostica diagnostica)
    {
        if (ala.Mobili.Count == 0 || risultato.Superfici.Count == 0)
            return new AlaConSuperficiMobili(risultato.Superfici, []);

        /* Specchio del piano di simmetria: il piano XZ di OpenVSP, portato nella terna Rhino. */
        Point3d origine = CostruttoreAla.PuntoRhino(new Punto3D(0.0, 0.0, 0.0));
        Vector3d normaleSimmetria = CostruttoreAla.PuntoRhino(new Punto3D(0.0, 1.0, 0.0)) - origine;
        Transform specchio = Transform.Mirror(new Plane(origine, normaleSimmetria));

        /* Lato di ogni superficie: la semiala destra e quella delle corde. */
        double latoDestra = (risultato.Corde[^1].PointAt(0.5) - origine) * normaleSimmetria;

        List<Brep> destra = [], sinistra = [];
        foreach (Brep superficie in risultato.Superfici)
        {
            Brep? solido = Solido(superficie, tolleranza);
            if (solido is null)
            {
                diagnostica.Errore("Control Surfaces", "La superficie dell'ala non si chiude in un solido: il taglio delle superfici mobili richiede profili chiusi.");
                return null;
            }
            Point3d centro = solido.GetBoundingBox(true).Center;
            ((centro - origine) * normaleSimmetria * latoDestra >= 0.0 ? destra : sinistra).Add(solido);
        }

        /* Il taglio si fa a 0.1 mm: con la tolleranza del documento (anche 1 cm) i pezzi sottili verrebbero
           approssimati. Se cosi non riesce si riprova con quella del documento. */
        double tolleranzaFine = Math.Min(tolleranza, 1e-4);
        bool Taglia(List<Brep> solidi, Taglio con, double deflessione, out Brep? parte, out double angolo)
            => Ritaglia(solidi, con, tolleranzaFine, deflessione, out parte, out angolo)
               || (tolleranzaFine < tolleranza && Ritaglia(solidi, con, tolleranza, deflessione, out parte, out angolo));

        List<SuperficieMobileCostruita> mobili = [];
        foreach (SuperficieMobile mobile in ala.Mobili)
        {
            Taglio taglio = TaglioDi(ala, risultato, mobile);

            if (!Taglia(destra, taglio, mobile.DeflessioneGradi, out Brep? parteDestra, out double angoloDestra))
            {
                diagnostica.Errore("Control Surfaces", $"{mobile.Nome}: il taglio solido della semiala destra non e riuscito (operazione booleana).");
                return null;
            }
            mobili.Add(new SuperficieMobileCostruita(mobile, true, parteDestra!, taglio.Cerniera, angoloDestra));

            if (!ala.Simmetrica || sinistra.Count == 0)
                continue;

            double deflessioneSinistra = mobile.Antisimmetrica ? -mobile.DeflessioneGradi : mobile.DeflessioneGradi;
            Taglio taglioSinistra = taglio.Trasforma(specchio);
            if (!Taglia(sinistra, taglioSinistra, deflessioneSinistra, out Brep? parteSinistra, out double angoloSinistra))
            {
                diagnostica.Errore("Control Surfaces", $"{mobile.Nome}: il taglio solido della semiala sinistra non e riuscito (operazione booleana).");
                return null;
            }
            mobili.Add(new SuperficieMobileCostruita(mobile, false, parteSinistra!, taglioSinistra.Cerniera, angoloSinistra));
        }

        return new AlaConSuperficiMobili([.. destra, .. sinistra], mobili);
    }

    #region Solido dell'ala

    /// <summary>Il loft di una semiala chiuso alle estremita; null se non diventa un solido.</summary>
    private static Brep? Solido(Brep superficie, double tolleranza)
    {
        if (superficie.IsSolid)
            return superficie.DuplicateBrep();

        Brep? chiuso = superficie.CapPlanarHoles(tolleranza);
        if (chiuso is null || !chiuso.IsSolid)
            return null;

        /* Normali verso l'esterno: necessario per le booleane. */
        if (chiuso.SolidOrientation == BrepSolidOrientation.Inward)
            chiuso.Flip();
        return chiuso;
    }

    #endregion

    #region Stazioni in apertura

    /// <summary>Corda e verso dell'estradosso a una stazione dell'apertura.</summary>
    private readonly record struct Stazione(Point3d BordoEntrata, Point3d BordoUscita, Vector3d Alto)
    {
        public double Corda => BordoEntrata.DistanceTo(BordoUscita);

        public Vector3d VersoCorda
        {
            get
            {
                Vector3d verso = BordoUscita - BordoEntrata;
                verso.Unitize();
                return verso;
            }
        }
    }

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

    #endregion

    #region Solido di taglio

    /// <summary>Il solido di taglio di una superficie mobile, con la cerniera e i riferimenti per il verso.</summary>
    private sealed record Taglio(Brep Solido, Line Cerniera, Vector3d Alto, Point3d BordoUscita)
    {
        public Taglio Trasforma(Transform trasformazione)
        {
            Brep solido = Solido.DuplicateBrep();
            solido.Transform(trasformazione);
            /* Lo specchio rovescia l'orientamento: le normali devono restare verso l'esterno. */
            if (solido.SolidOrientation == BrepSolidOrientation.Inward)
                solido.Flip();
            Line cerniera = Cerniera;
            cerniera.Transform(trasformazione);
            Vector3d alto = Alto;
            alto.Transform(trasformazione);
            Point3d bordo = BordoUscita;
            bordo.Transform(trasformazione);
            return new Taglio(solido, cerniera, alto, bordo);
        }
    }

    /// <summary>
    /// Solido di taglio: blocco dietro la cerniera fra le due stazioni, unito al naso attorno alla cerniera.
    /// </summary>
    /// <remarks>
    /// Il blocco ha le facce laterali nei piani di sezione delle due stazioni, la faccia anteriore
    /// nel piano della cerniera (asse di cerniera + verso dell'estradosso) e va oltre il bordo
    /// d'uscita e oltre lo spessore. Se la superficie arriva alla radice o all'estremita, il blocco
    /// sporge un poco oltre l'ala, cosi le booleane non lavorano su facce complanari.
    /// </remarks>
    private static Taglio TaglioDi(DefinizioneAla ala, RisultatoAla risultato, SuperficieMobile mobile)
    {
        Stazione inizio = StazioneA(ala, risultato, mobile.InizioApertura);
        Stazione fine = StazioneA(ala, risultato, mobile.FineApertura);

        Point3d cernieraInizio = inizio.BordoEntrata + mobile.CernieraInizio * (inizio.BordoUscita - inizio.BordoEntrata);
        Point3d cernieraFine = fine.BordoEntrata + mobile.CernieraFine * (fine.BordoUscita - fine.BordoEntrata);
        Line cerniera = new(cernieraInizio, cernieraFine);
        Vector3d asse = cerniera.Direction;
        asse.Unitize();

        /* Sporgenza alle estremita dell'ala, solo dove la superficie arriva al bordo dell'ala. */
        double sporgenza = 0.05 * Math.Max(inizio.Corda, fine.Corda);
        Vector3d versoInterno = mobile.InizioApertura <= 1e-9 ? -asse * sporgenza : Vector3d.Zero;
        Vector3d versoEsterno = mobile.FineApertura >= 1.0 - 1e-9 ? asse * sporgenza : Vector3d.Zero;

        /* Quadrilatero del blocco in una stazione: dalla cerniera, verso l'alto e il basso di una
           corda, e verso poppa fino a mezza corda oltre il bordo d'uscita. */
        Point3d[] Quadrilatero(Stazione stazione, Point3d puntoCerniera, Vector3d spinta)
        {
            Vector3d alto = stazione.Alto * stazione.Corda;
            Vector3d dietro = stazione.VersoCorda * (puntoCerniera.DistanceTo(stazione.BordoUscita) + 0.5 * stazione.Corda);
            Point3d p = puntoCerniera + spinta;
            return [p - alto, p - alto + dietro, p + alto + dietro, p + alto];
        }

        Point3d[] a = Quadrilatero(inizio, cernieraInizio, versoInterno);
        Point3d[] b = Quadrilatero(fine, cernieraFine, versoEsterno);
        Brep blocco = Brep.CreateFromBox([a[0], a[1], b[1], b[0], a[3], a[2], b[2], b[3]])
            ?? throw new InvalidOperationException("Blocco di taglio non costruibile.");
        if (blocco.SolidOrientation == BrepSolidOrientation.Inward)
            blocco.Flip();

        Brep solido = blocco;
        if (mobile.RaggioCerniera > 1e-9
            && Naso(cerniera, mobile.RaggioCerniera * inizio.Corda, mobile.RaggioCerniera * fine.Corda,
                versoInterno.Length, versoEsterno.Length, inizio.VersoCorda) is Brep naso
            && Brep.CreateBooleanUnion([blocco, naso], 1e-6) is { Length: 1 } unione)
            solido = unione[0];

        return new Taglio(solido, cerniera, (inizio.Alto + fine.Alto) / 2.0, (inizio.BordoUscita + fine.BordoUscita) * 0.5);
    }

    /// <summary>
    /// Naso della parte mobile: tronco di cono attorno all'asse di cerniera, chiuso alle estremita.
    /// </summary>
    /// <remarks>
    /// Input: cerniera, raggi alle sue due estremita, sporgenze oltre l'ala, verso della corda; metri.
    /// Il raggio segue la corda locale: con un raggio costante, su un piano rastremato il cilindro
    /// usciva dal rivestimento verso l'estremita e la linea di cerniera appariva spezzata.
    /// Resta una superficie di rotazione attorno alla cerniera, quindi la parte mobile ruota nel suo incavo.
    /// La giunzione della superficie sta dietro la cerniera, dentro il blocco: sparisce nell'unione.
    /// Output: solido, o null se non costruibile.
    /// </remarks>
    private static Brep? Naso(Line cerniera, double raggioInizio, double raggioFine, double sporgenzaInizio, double sporgenzaFine, Vector3d versoCorda)
    {
        Vector3d asse = cerniera.Direction;
        double lunghezza = asse.Length;
        if (lunghezza < 1e-9) return null;
        asse.Unitize();
        Vector3d radiale = versoCorda - versoCorda * asse * asse;
        if (!radiale.Unitize()) return null;

        double pendenza = (raggioFine - raggioInizio) / lunghezza;
        Point3d da = cerniera.From - asse * sporgenzaInizio, a = cerniera.To + asse * sporgenzaFine;
        double raggioDa = raggioInizio - pendenza * sporgenzaInizio, raggioA = raggioFine + pendenza * sporgenzaFine;
        if (raggioDa < 1e-9 || raggioA < 1e-9) return null;

        RevSurface? superficie = RevSurface.Create(new Line(da + radiale * raggioDa, a + radiale * raggioA), new Line(da, a));
        Brep? naso = superficie is null ? null : Brep.CreateFromRevSurface(superficie, true, true);
        if (naso is null || !naso.IsSolid) return null;
        if (naso.SolidOrientation == BrepSolidOrientation.Inward)
            naso.Flip();
        return naso;
    }

    #endregion

    #region Booleane e rotazione

    /// <summary>
    /// Toglie dalla semiala il solido di taglio: le parti fisse restano in <paramref name="solidi"/>,
    /// la parte mobile esce ruotata attorno alla cerniera.
    /// </summary>
    private static bool Ritaglia(List<Brep> solidi, Taglio taglio, double tolleranza, double deflessioneGradi, out Brep? parte, out double angoloGradi)
    {
        parte = null;
        angoloGradi = deflessioneGradi;

        List<Brep> fisse = [], mobili = [];
        foreach (Brep solido in solidi)
        {
            /* Il taglio puo non toccare questo pezzo (gia tagliato da un'altra superficie). */
            Brep[]? mobile = Brep.CreateBooleanIntersection(solido, taglio.Solido, tolleranza);
            if (mobile is not { Length: > 0 })
            {
                fisse.Add(solido);
                continue;
            }

            Brep[]? fissa = Brep.CreateBooleanDifference(solido, taglio.Solido, tolleranza);
            if (fissa is not { Length: > 0 })
                return false;

            mobili.AddRange(mobile);
            fisse.AddRange(fissa);
        }

        if (mobili.Count == 0)
            return false;

        parte = mobili.Count == 1 ? mobili[0] : mobili.OrderByDescending(brep => brep.GetVolume()).First();
        solidi.Clear();
        solidi.AddRange(fisse);

        if (Math.Abs(deflessioneGradi) < 1e-9)
            return true;

        /* Il verso si prova: con deflessione positiva il bordo d'uscita deve scendere (contro "Alto"). */
        Vector3d asse = taglio.Cerniera.Direction;
        Transform rotazione = Transform.Rotation(deflessioneGradi * Math.PI / 180.0, asse, taglio.Cerniera.From);
        Point3d prova = taglio.BordoUscita;
        prova.Transform(rotazione);
        double discesa = -((prova - taglio.BordoUscita) * taglio.Alto);
        if (discesa * deflessioneGradi < 0.0)
            rotazione = Transform.Rotation(-deflessioneGradi * Math.PI / 180.0, asse, taglio.Cerniera.From);

        parte.Transform(rotazione);
        return true;
    }

    #endregion
}
