using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Aeronautica.Geometria;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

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
///    tronco di cono attorno all'asse di cerniera, alto quanto il profilo (il raggio dato e il minimo);
/// 3. parte mobile = ala INTERSECATO taglio: il cono le da il naso convesso (ai fianchi il suo taglio
///    e piu stretto del gioco necessario a ruotare senza toccare la parte fissa);
///    parte fissa = ala MENO taglio: il cono, piu grande di <see cref="GiocoMinimo"/>, le lascia l'incavo concavo.
///    Le due meta che si muovono insieme e partono dal piano di simmetria (equilibratore) sono un pezzo solo:
///    arrivano al piano e fra loro resta la fessura, dal bordo d'uscita fino alla profondita data;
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
public static partial class CostruttoreSuperficiMobili
{
    #region Giochi, raggio del naso e ritocchi del taglio

    /// <summary>Deflessione, nei due versi, fino a cui la parte mobile non tocca quella fissa.</summary>
    private const double DeflessioneLiberaGradi = 35.0;

    /// <summary>
    /// Raggio del naso in mezzi spessori. Il rivestimento della parte mobile tocca il labbro dell'incavo
    /// dopo una rotazione di 2 acos(1 / margine): 1.05 da 35.5 gradi, quanto <see cref="DeflessioneLiberaGradi"/>.
    /// </summary>
    private const double MargineRaggio = 1.05;

    /// <summary>Oltre questo ingrandimento del raggio l'ala non e diritta lungo la cerniera: si avvisa.</summary>
    private const double IngrandimentoMassimo = 1.5;

    /// <summary>Luce minima fra parte mobile e parte fissa, in metri: fra naso e incavo e ai fianchi (Luca, 22 dic 2026).</summary>
    private const double GiocoMinimo = 1e-3;

    /// <summary>Quanto si puo accorciare il naso perche l'unione con il blocco riesca, in metri: si aggiunge al gioco dei fianchi.</summary>
    private const double ScartoMassimo = 5e-4;

    /// <summary>Quante volte si riprova un taglio non riuscito, ogni volta con una geometria appena diversa.</summary>
    private const int RitocchiMassimi = 4;

    /// <summary>Quanto cresce il raggio del naso a ogni ritocco, in frazione.</summary>
    private const double RitoccoRaggio = 0.01;

    /// <summary>Quanto si stringono i fianchi della parte mobile a ogni ritocco, in metri.</summary>
    private const double RitoccoFianco = 2e-4;

    /// <summary>Oltre questa sovrapposizione, in metri, fra le due meta unite e deflesse si avvisa.</summary>
    private const double SovrapposizioneMassima = 1e-3;

    #endregion

    #region Taglio e deflessione delle superfici mobili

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

        /* Il taglio si prova a 0.1 mm: con la tolleranza del documento (anche 1 cm) i pezzi sottili verrebbero
           approssimati. Se una booleana non riesce si cambia tolleranza; per ultima quella del documento. */
        double[] tolleranze = [.. new[] { 1e-4, 1e-5, 1e-3 }.Where(valore => valore <= Math.Max(tolleranza, 1e-4)), .. tolleranza > 1e-3 ? new[] { tolleranza } : []];
        bool Taglia(List<Brep> solidi, Taglio taglioRichiesto, double deflessione, out Brep? parte, out double angolo)
            => Ritaglia(solidi, taglioRichiesto, tolleranze, deflessione, out parte, out angolo);

        /* Lo spessore si misura sulla semiala intera, non su quella gia tagliata da un'altra superficie. */
        Brep[] intera = [.. destra];
        List<SuperficieMobileCostruita> mobili = [];
        foreach (SuperficieMobile mobile in ala.Mobili)
        {
            if (Math.Abs(mobile.DeflessioneGradi) > DeflessioneLiberaGradi)
                diagnostica.Avviso("Control Surfaces", $"{mobile.Nome}: oltre {DeflessioneLiberaGradi:0} gradi la parte mobile puo toccare quella fissa.");

            /* Le due semiali insieme: stesso taglio, specchiato. Se una booleana non riesce si riprova con il naso
               appena piu grande e i fianchi appena piu stretti: le linee di intersezione si spostano di qualche decimo di mm. */
            bool haSinistra = ala.Simmetrica && sinistra.Count > 0, riuscito = false;
            for (int ritocco = 0; ritocco <= RitocchiMassimi && !riuscito; ritocco++)
            {
                Taglio taglio = TaglioDi(ala, risultato, mobile, intera, ritocco, ritocco == 0 ? diagnostica : null);
                List<Brep> nuovaDestra = [.. destra], nuovaSinistra = [.. sinistra];
                if (!Taglia(nuovaDestra, taglio, mobile.DeflessioneGradi, out Brep? parteDestra, out double angoloDestra))
                    continue;

                Taglio taglioSinistra = taglio.Trasforma(specchio);
                Brep? parteSinistra = null;
                double angoloSinistra = 0.0;
                if (haSinistra && !Taglia(nuovaSinistra, taglioSinistra, mobile.Antisimmetrica ? -mobile.DeflessioneGradi : mobile.DeflessioneGradi, out parteSinistra, out angoloSinistra))
                    continue;

                (destra, sinistra, riuscito) = (nuovaDestra, nuovaSinistra, true);
                mobili.Add(new SuperficieMobileCostruita(mobile, true, parteDestra!, taglio.Cerniera, angoloDestra));
                if (parteSinistra is not null)
                    mobili.Add(new SuperficieMobileCostruita(mobile, false, parteSinistra, taglioSinistra.Cerniera, angoloSinistra));
            }

            if (!riuscito)
            {
                diagnostica.Errore("Control Surfaces", $"{mobile.Nome}: il taglio solido non e riuscito (operazione booleana). Sposta di poco la cerniera, Start o Width.");
                return null;
            }
        }

        return new AlaConSuperficiMobili([.. destra, .. sinistra], mobili);
    }

    #endregion

    #region Solido chiuso di una semiala

    /// <summary>Il loft di una semiala chiuso alle estremita; null se non diventa un solido.</summary>
    /// <remarks>Input: superficie di una semiala (o un solido) e tolleranza, nelle stesse unita. Output: solido con le normali verso l'esterno.</remarks>
    public static Brep? Solido(Brep superficie, double tolleranza)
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

    #region Stazioni in apertura: corda e verso dell'estradosso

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
        (int tratto, double frazione) = TrattoA(ala, eta);
        Line interna = risultato.Corde[tratto], esterna = risultato.Corde[tratto + 1];
        Vector3d alto = (1.0 - frazione) * risultato.PianiSezione[tratto].YAxis + frazione * risultato.PianiSezione[tratto + 1].YAxis;
        alto.Unitize();

        return new Stazione(
            interna.From + frazione * (esterna.From - interna.From),
            interna.To + frazione * (esterna.To - interna.To),
            alto);
    }

    /// <summary>Tratto in cui cade la frazione eta della semiapertura, e frazione dentro il tratto.</summary>
    private static (int Tratto, double T) TrattoA(DefinizioneAla ala, double eta)
    {
        double resto = Math.Clamp(eta, 0.0, 1.0) * ala.Tratti.Sum(tratto => tratto.Apertura);

        int indice = 0;
        while (indice < ala.Tratti.Count - 1 && resto > ala.Tratti[indice].Apertura)
        {
            resto -= ala.Tratti[indice].Apertura;
            indice++;
        }

        return (indice, Math.Clamp(resto / ala.Tratti[indice].Apertura, 0.0, 1.0));
    }

    #endregion

    #region Longheroni davanti alla parte mobile

    /// <summary>
    /// Avvisa se un longherone entra nell'incavo di una superficie mobile, e dice fin dove puo arrivare.
    /// </summary>
    /// <remarks>
    /// Input: ala distesa (senza rotazione attorno a X) con la sua geometria e i longheroni, in metri. L'incavo comincia
    /// davanti alla cerniera di un raggio del naso piu la luce (<see cref="GiocoMinimo"/>); il longherone finisce mezza
    /// larghezza dietro il suo asse. Si confrontano lungo la corda, in piu stazioni della superficie mobile. Un longherone
    /// tutto dietro la cerniera e della superficie mobile, e non si segnala.
    /// Output: solo avvisi. La posizione consigliata, in frazione di corda, vale per tutta l'apertura della superficie mobile.
    /// </remarks>
    public static void ControllaLongheroni(DefinizioneAla ala, RisultatoAla risultato, IReadOnlyList<Longherone> longheroni, IDiagnostica diagnostica)
    {
        const int campioni = 21;

        foreach (SuperficieMobile mobile in ala.Mobili)
        {
            (Line cerniera, double raggioInizio, double raggioFine) = AsseNaso(mobile,
                StazioneA(ala, risultato, mobile.InizioApertura), StazioneA(ala, risultato, mobile.FineApertura), risultato.Superfici, null);
            Vector3d asse = cerniera.Direction;
            if (!asse.Unitize())
                continue;

            foreach (Longherone longherone in longheroni)
            {
                double invasione = 0.0, posizioneMassima = 1.0;
                for (int i = 0; i < campioni; i++)
                {
                    double frazione = i / (campioni - 1.0);
                    double eta = mobile.InizioApertura + frazione * mobile.LarghezzaApertura;
                    Stazione stazione = StazioneA(ala, risultato, eta);
                    (Point3d centro, Vector3d asseLongherone) = LongheroneA(ala, risultato, longherone, eta);
                    Vector3d corda = stazione.VersoCorda;

                    /* Un cilindro obliquo rispetto alla corda la taglia per una lunghezza maggiore: si divide per il seno dell'angolo. */
                    double raggio = mobile.RaggioCerniera > 1e-9 ? (1.0 - frazione) * raggioInizio + frazione * raggioFine + GiocoMinimo : 0.0;
                    double posizioneCerniera = (cerniera.PointAt(frazione) - stazione.BordoEntrata) * corda, limite = posizioneCerniera - raggio / Seno(corda, asse);
                    double mezzaLarghezza = 0.5 * longherone.Larghezza / Seno(corda, asseLongherone), posizione = (centro - stazione.BordoEntrata) * corda;
                    posizioneMassima = Math.Min(posizioneMassima, (limite - mezzaLarghezza) / stazione.Corda);
                    if (posizione - mezzaLarghezza < posizioneCerniera)
                        invasione = Math.Max(invasione, posizione + mezzaLarghezza - limite);
                }

                if (invasione > 1e-4)
                    diagnostica.Avviso("Chord Position", $"{longherone.Nome}: entra di {invasione * 1000.0:0.#} mm nello spazio di {mobile.Nome}, davanti alla cerniera. "
                        + (posizioneMassima > 0.0 ? $"Porta Chord Position a {Math.Floor(posizioneMassima * 100.0) / 100.0:0.00} o meno." : "Riduci Width."));
            }
        }

        static double Seno(Vector3d primoVerso, Vector3d secondoVerso) => Math.Max(Vector3d.CrossProduct(primoVerso, secondoVerso).Length, 0.1);
    }

    /// <summary>Punto dell'asse di un longherone, sulla corda, e verso dell'asse, alla frazione eta della semiapertura.</summary>
    private static (Point3d Centro, Vector3d Asse) LongheroneA(DefinizioneAla ala, RisultatoAla risultato, Longherone longherone, double eta)
    {
        (int tratto, double frazione) = TrattoA(ala, eta);
        Point3d interno = risultato.Corde[tratto].PointAt(longherone.PosizioneCorda(tratto));
        Point3d esterno = risultato.Corde[tratto + 1].PointAt(longherone.PosizioneCorda(tratto + 1));
        Vector3d asse = esterno - interno;
        asse.Unitize();
        return (interno + frazione * (esterno - interno), asse);
    }

    #endregion

    #region Solido di taglio: blocco dietro la cerniera, naso e fessura

    /// <summary>Il solido di taglio di una superficie mobile, con la cerniera e i riferimenti per il verso.</summary>
    /// <remarks>
    /// Il solido della parte mobile sporge ai lati: sono i Fianchi (un punto e il verso esterno di ogni piano) a
    /// delimitarla. Cosi nessuna faccia laterale del blocco o del naso cade quasi su quella voluta, dove le booleane falliscono.
    /// </remarks>
    private sealed record Taglio(Brep Solido, Brep SolidoMobile, IReadOnlyList<(Point3d Punto, Vector3d Fuori)> Fianchi, Line Cerniera, Vector3d Alto, Point3d BordoUscita)
    {
        public Taglio Trasforma(Transform trasformazione)
        {
            Brep Trasformato(Brep originale)
            {
                Brep solido = originale.DuplicateBrep();
                solido.Transform(trasformazione);
                /* Lo specchio rovescia l'orientamento: le normali devono restare verso l'esterno. */
                if (solido.SolidOrientation == BrepSolidOrientation.Inward)
                    solido.Flip();
                return solido;
            }
            (Point3d Punto, Vector3d Fuori)[] fianchi = [.. Fianchi.Select(fianco =>
            {
                (Point3d punto, Vector3d fuori) = fianco;
                punto.Transform(trasformazione);
                fuori.Transform(trasformazione);
                return (punto, fuori);
            })];
            Line cerniera = Cerniera;
            cerniera.Transform(trasformazione);
            Vector3d alto = Alto;
            alto.Transform(trasformazione);
            Point3d bordo = BordoUscita;
            bordo.Transform(trasformazione);
            return new Taglio(Trasformato(Solido), Trasformato(SolidoMobile), fianchi, cerniera, alto, bordo);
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
    /// Per la parte mobile il solido e piu corto alle estremita che ruotano accanto a un'altra parte: vedi <see cref="GiocoFianco"/>.
    /// Se le due meta sono un pezzo solo (<see cref="SuperficieMobile.MetaUnite"/>) gli si toglie la fessura al centro.
    /// Con il naso, la cerniera va a meta spessore e il raggio arriva al rivestimento: vedi <see cref="NasoPieno"/>.
    /// Ritocco: 0 = geometria esatta, poi vedi <see cref="RitoccoRaggio"/> e <see cref="RitoccoFianco"/>. Diagnostica null = nessun avviso.
    /// </remarks>
    private static Taglio TaglioDi(DefinizioneAla ala, RisultatoAla risultato, SuperficieMobile mobile, IReadOnlyList<Brep> semiala, int ritocco, IDiagnostica? diagnostica)
    {
        Stazione inizio = StazioneA(ala, risultato, mobile.InizioApertura);
        Stazione fine = StazioneA(ala, risultato, mobile.FineApertura);

        (Line cerniera, double raggioInizio, double raggioFine) = AsseNaso(mobile, inizio, fine, semiala, diagnostica);
        (Point3d cernieraInizio, Point3d cernieraFine) = (cerniera.From, cerniera.To);
        raggioInizio *= 1.0 + RitoccoRaggio * ritocco;
        raggioFine *= 1.0 + RitoccoRaggio * ritocco;
        Vector3d asse = cerniera.Direction;
        asse.Unitize();

        /* Sporgenza alle estremita dell'ala, solo dove la superficie arriva al bordo dell'ala. */
        double sporgenza = 0.05 * Math.Max(inizio.Corda, fine.Corda);
        bool dallaRadice = mobile.InizioApertura <= 1e-9, finoAllEstremita = mobile.FineApertura >= 1.0 - 1e-9;
        double oltreInizio = dallaRadice ? sporgenza : 0.0, oltreFine = finoAllEstremita ? sporgenza : 0.0;

        /* Parte mobile: gioco ai fianchi, anche sul piano di simmetria se di la c'e una meta che si muove al
           contrario. Le due meta che si muovono insieme sono invece un pezzo solo e arrivano al piano. */
        bool metaUnite = mobile.MetaUnite(ala);
        double mobileInizio = dallaRadice && (!ala.RadiceSulPianoDiSimmetria || metaUnite) ? sporgenza : -GiocoFianco(inizio, cernieraInizio, asse, raggioInizio) - RitoccoFianco * ritocco;
        double mobileFine = finoAllEstremita ? sporgenza : -GiocoFianco(fine, cernieraFine, asse, raggioFine) - RitoccoFianco * ritocco;
        if (metaUnite && 2.0 * UscitaFianco(inizio, cernieraInizio, asse, raggioInizio, Math.Abs(mobile.DeflessioneGradi)) is var uscita and > SovrapposizioneMassima)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: la cerniera cambia direzione al piano di simmetria, quindi le due meta unite, a questa deflessione, si scostano o si sovrappongono al centro fino a {uscita * 1000.0:0.0} mm. Con una cerniera diritta da un'estremita all'altra non succede.");

        /* Quadrilatero del blocco in una stazione: dalla cerniera, verso l'alto e il basso di una
           corda, e verso poppa fino a mezza corda oltre il bordo d'uscita. La mezza corda e quella piu grande delle due
           stazioni: fra le due il bordo d'uscita puo sporgere, con piu tratti o con la punta raccordata. */
        double oltreBordo = 0.5 * Math.Max(inizio.Corda, fine.Corda);
        Point3d[] Quadrilatero(Stazione stazione, Point3d puntoCerniera, Vector3d spinta)
        {
            Vector3d alto = stazione.Alto * stazione.Corda;
            Vector3d dietro = stazione.VersoCorda * (puntoCerniera.DistanceTo(stazione.BordoUscita) + oltreBordo);
            Point3d puntoSpostato = puntoCerniera + spinta;
            return [puntoSpostato - alto, puntoSpostato - alto + dietro, puntoSpostato + alto + dietro, puntoSpostato + alto];
        }

        static Brep Esaedro(Point3d[] primaFaccia, Point3d[] secondaFaccia)
        {
            Brep solido = Brep.CreateFromBox([primaFaccia[0], primaFaccia[1], secondaFaccia[1], secondaFaccia[0], primaFaccia[3], primaFaccia[2], secondaFaccia[2], secondaFaccia[3]])
                ?? throw new InvalidOperationException("Blocco di taglio non costruibile.");
            if (solido.SolidOrientation == BrepSolidOrientation.Inward)
                solido.Flip();
            return solido;
        }

        /* Blocco dietro la cerniera; oltre positivo = sporge dalla stazione, negativo = rientra; arretra = distanza dal piano di cerniera. */
        Brep Blocco(double primaDellInizio, double dopoLaFine, double arretra)
        {
            Vector3d Indietro(Stazione stazione)
            {
                Vector3d normale = Vector3d.CrossProduct(asse, stazione.Alto);
                return normale.Unitize() && Math.Abs(normale * stazione.VersoCorda) > 0.1
                    ? stazione.VersoCorda * (arretra / Math.Abs(normale * stazione.VersoCorda)) : stazione.VersoCorda * arretra;
            }
            return Esaedro(Quadrilatero(inizio, cernieraInizio, Indietro(inizio) - asse * primaDellInizio),
                Quadrilatero(fine, cernieraFine, Indietro(fine) + asse * dopoLaFine));
        }

        /* Blocco unito al naso, con il raggio aumentato della luce data; null se non riesce. */
        Brep? ConNaso(double primaDellInizio, double dopoLaFine, double luce)
        {
            if (mobile.RaggioCerniera <= 1e-9)
                return null;

            /* La luce e la distanza fra i due coni: lungo il raggio e un poco di piu. */
            double pendenza = (raggioFine - raggioInizio) / cerniera.Length;
            double luceRadiale = luce * Math.Sqrt(1.0 + pendenza * pendenza);
            Brep blocco = Blocco(primaDellInizio, dopoLaFine, 0.0);

            /* Con le basi del naso e del blocco quasi sullo stesso piano l'unione puo non riuscire: dove
               il blocco sporge il naso e piu corto, altrove si riprova accorciandolo di pochi decimi di mm. */
            foreach (double scarto in new[] { 0.0, 2e-4, ScartoMassimo })
            {
                double Accorcia(double oltre) => oltre > 0.0 ? 0.8 * oltre : oltre - scarto;
                if (Naso(cerniera, raggioInizio + luceRadiale, raggioFine + luceRadiale, Accorcia(primaDellInizio), Accorcia(dopoLaFine), inizio.VersoCorda) is not Brep naso)
                    continue;
                foreach (double tolleranza in new[] { 1e-6, 1e-5, 1e-4 })
                    if (Brep.CreateBooleanUnion([blocco, naso], tolleranza) is { Length: 1 } uniti && uniti[0].IsSolid)
                        return uniti[0];
            }
            return null;
        }

        /* Fianchi della parte mobile che non arrivano al bordo dell'ala: piani di sezione arretrati del gioco. */
        List<(Point3d Punto, Vector3d Fuori)> fianchi = [];
        void Fianco(Stazione stazione, Point3d punto, double oltre, Vector3d versoFuori)
        {
            if (oltre > 0.0)
                return;
            Vector3d normale = Vector3d.CrossProduct(stazione.VersoCorda, stazione.Alto);
            fianchi.Add((punto + versoFuori * oltre, normale * versoFuori < 0.0 ? -normale : normale));
        }
        Fianco(inizio, cernieraInizio, mobileInizio, -asse);
        Fianco(fine, cernieraFine, mobileFine, asse);

        /* Naso e incavo vanno insieme: se uno dei due non riesce, taglio dritto per tutti e due. L'incavo e piu
           grande del naso di GiocoMinimo; nel taglio dritto e la faccia della parte mobile che arretra. */
        Brep? incavo = ConNaso(oltreInizio, oltreFine, GiocoMinimo), convesso = ConNaso(sporgenza, sporgenza, 0.0);
        bool conNaso = incavo is not null && convesso is not null;
        if (!conNaso && mobile.RaggioCerniera > 1e-9)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: il naso attorno alla cerniera non e costruibile, il taglio resta dritto.");
        if (!conNaso && Math.Abs(mobile.DeflessioneGradi) > 1e-9)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: con il taglio dritto lo spigolo della parte mobile, ruotando, puo entrare in quella fissa.{(mobile.RaggioCerniera > 1e-9 ? "" : " Con Hinge Radius maggiore di zero c'e il naso rotondo.")}");

        Brep taglioFisso = conNaso ? incavo! : Blocco(oltreInizio, oltreFine, 0.0);
        Brep taglioMobile = conNaso ? convesso! : Blocco(sporgenza, sporgenza, GiocoMinimo);

        #region Fessura al centro

        if (metaUnite && mobile.ProfonditaFessura > 1e-9 && mobile.LarghezzaFessura > 1e-9)
        {
            /* Dal bordo d'uscita verso la cerniera, larga meta per parte; oltre il piano di simmetria, il bordo
               d'uscita e lo spessore il solido sporge, cosi le booleane non lavorano su facce complanari. */
            Vector3d fuori = Vector3d.CrossProduct(inizio.VersoCorda, inizio.Alto);
            fuori.Unitize();
            if (fuori * asse < 0.0) fuori = -fuori;
            Vector3d alto = inizio.Alto * (1.5 * inizio.Corda), dietro = inizio.VersoCorda * inizio.Corda;
            Point3d fondo = inizio.BordoUscita - inizio.VersoCorda * (mobile.ProfonditaFessura * (1.0 - mobile.CernieraInizio) * inizio.Corda);
            Point3d[] Faccia(double distanza)
            {
                Point3d puntoFaccia = fondo + fuori * distanza;
                return [puntoFaccia - alto, puntoFaccia - alto + dietro, puntoFaccia + alto + dietro, puntoFaccia + alto];
            }

            Brep fessura = Esaedro(Faccia(-2.0 * sporgenza), Faccia(0.5 * mobile.LarghezzaFessura));
            Brep? conFessura = null;
            foreach (double tolleranza in new[] { 1e-6, 1e-5, 1e-4 })
                if (Brep.CreateBooleanDifference(taglioMobile, fessura, tolleranza) is { Length: 1 } resto && resto[0].IsSolid)
                {
                    conFessura = resto[0];
                    break;
                }
            if (conFessura is null)
                diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: la fessura al centro non e costruibile, le due meta restano unite fino al bordo d'uscita.");
            else
                taglioMobile = conFessura;
        }

        #endregion

        return new Taglio(taglioFisso, taglioMobile, fianchi,
            cerniera, (inizio.Alto + fine.Alto) / 2.0, (inizio.BordoUscita + fine.BordoUscita) * 0.5);
    }

    #endregion

    #region Asse di cerniera a meta spessore e raggi del naso

    /// <summary>
    /// Asse di cerniera e raggi del naso alle due estremita della superficie mobile.
    /// </summary>
    /// <remarks>
    /// Con il naso la cerniera sta a meta spessore e il raggio arriva al rivestimento (<see cref="NasoPieno"/>); senza, sta
    /// sulla corda e i raggi sono zero. Metri. Diagnostica null = nessun avviso.
    /// </remarks>
    private static (Line Cerniera, double RaggioInizio, double RaggioFine) AsseNaso(
        SuperficieMobile mobile, Stazione inizio, Stazione fine, IReadOnlyList<Brep> semiala, IDiagnostica? diagnostica)
    {
        Line cerniera = new(
            inizio.BordoEntrata + mobile.CernieraInizio * (inizio.BordoUscita - inizio.BordoEntrata),
            fine.BordoEntrata + mobile.CernieraFine * (fine.BordoUscita - fine.BordoEntrata));
        double raggioInizio = mobile.RaggioCerniera * inizio.Corda, raggioFine = mobile.RaggioCerniera * fine.Corda;
        if (mobile.RaggioCerniera <= 1e-9)
            return (cerniera, raggioInizio, raggioFine);

        if (NasoPieno(semiala, cerniera, inizio, fine) is not { } pieno)
        {
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: spessore dell'ala alla cerniera non misurabile, il naso ha il raggio dato (Hinge Radius) e puo lasciare un gradino.");
            return (cerniera, raggioInizio, raggioFine);
        }

        if (pieno.Ingrandimento > IngrandimentoMassimo)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: l'ala non e diritta lungo la cerniera (per esempio cambia il diedro), il naso e {pieno.Ingrandimento:0.0} volte il mezzo spessore. Dividi la superficie mobile dove cambia il tratto.");
        return (pieno.Cerniera, Math.Max(raggioInizio, pieno.RaggioInizio), Math.Max(raggioFine, pieno.RaggioFine));
    }

    #endregion

    #region Gioco ai fianchi, per ruotare senza toccare la parte fissa

    /// <summary>
    /// Gioco, lungo la cerniera, perche il fianco della parte mobile ruoti senza toccare la parte fissa.
    /// </summary>
    /// <remarks>
    /// Fino a <see cref="DeflessioneLiberaGradi"/> nei due versi (<see cref="UscitaFianco"/>), piu la luce minima, misurata
    /// normale al fianco, e lo scarto con cui si puo accorciare il naso. Metri.
    /// </remarks>
    private static double GiocoFianco(Stazione stazione, Point3d cerniera, Vector3d asse, double raggio)
    {
        Vector3d normale = Vector3d.CrossProduct(stazione.VersoCorda, stazione.Alto);
        double luce = GiocoMinimo + ScartoMassimo;
        if (!normale.Unitize() || Math.Abs(normale * asse) < 0.1) return luce;
        return (luce + UscitaFianco(stazione, cerniera, asse, raggio, DeflessioneLiberaGradi)) / Math.Abs(normale * asse);
    }

    /// <summary>
    /// Quanto il fianco della parte mobile esce dal suo piano ruotando fino all'angolo dato, nei due versi. Metri.
    /// </summary>
    /// <remarks>
    /// Il fianco sta nel piano di sezione (parallelo alla corda), che con una cerniera a freccia non e
    /// normale all'asse: ruotando esce dal suo piano. Si prova con il bordo d'uscita e con i due lati del naso.
    /// </remarks>
    private static double UscitaFianco(Stazione stazione, Point3d cerniera, Vector3d asse, double raggio, double angoloGradi)
    {
        Vector3d normale = Vector3d.CrossProduct(stazione.VersoCorda, stazione.Alto);
        if (!normale.Unitize()) return 0.0;

        double uscita = 0.0;
        foreach (Vector3d braccio in new[] { stazione.BordoUscita - cerniera, stazione.Alto * raggio, -stazione.Alto * raggio })
            for (int i = -7; i <= 7; i++)
            {
                Vector3d ruotato = braccio;
                ruotato.Rotate(i / 7.0 * angoloGradi * Math.PI / 180.0, asse);
                uscita = Math.Max(uscita, Math.Abs((ruotato - braccio) * normale));
            }
        return uscita;
    }

    #endregion

    #region Naso attorno alla cerniera, alto quanto il profilo

    /// <summary>
    /// Cerniera a meta spessore e raggi alle due estremita perche il naso sia alto quanto il profilo.
    /// </summary>
    /// <remarks>
    /// Input: semiala destra intera (solidi), cerniera sulla corda, stazioni alle estremita; metri.
    /// Un raggio minore del mezzo spessore lascia un gradino verticale fra il naso e il rivestimento.
    /// Il mezzo spessore si misura in piu punti lungo la cerniera; il raggio varia in modo lineare e
    /// supera ovunque del 5% quello misurato: cosi il cono attraversa il rivestimento con un angolo
    /// netto, invece di esserne tangente (le booleane sulle tangenze non sono affidabili), e la parte
    /// mobile ruota di circa 35 gradi prima che il suo rivestimento tocchi il labbro dell'incavo.
    /// La parte oltre il rivestimento non esiste: la parte mobile e l'intersezione con l'ala.
    /// Ingrandimento: quanto il raggio e cresciuto perche l'ala non e diritta lungo la cerniera (1 = diritta).
    /// Output: null se la verticale alla cerniera non incontra dorso e ventre.
    /// </remarks>
    private static (Line Cerniera, double RaggioInizio, double RaggioFine, double Ingrandimento)? NasoPieno(IReadOnlyList<Brep> semiala, Line cerniera, Stazione inizio, Stazione fine)
    {
        const int campioni = 21;

        /* Quote di ventre e dorso dalla cerniera, lungo la verticale della sezione. Le estremita si
           leggono appena all'interno: li l'ala finisce con una faccia piana. */
        (double Sotto, double Sopra)? Quote(double frazione)
        {
            Point3d punto = cerniera.PointAt(frazione);
            Vector3d alto = (1.0 - frazione) * inizio.Alto + frazione * fine.Alto;
            alto.Unitize();
            double portata = Math.Max(inizio.Corda, fine.Corda);
            LineCurve verticale = new(punto - alto * portata, punto + alto * portata);
            List<double> quote = [];
            foreach (Brep solido in semiala)
                if (Intersection.CurveBrep(verticale, solido, 1e-6, out _, out Point3d[] punti))
                    quote.AddRange(punti.Select(incrocio => (incrocio - punto) * alto));
            if (quote.Count < 2) return null;
            (double sotto, double sopra) = (quote.Min(), quote.Max());
            return sopra - sotto > 1e-6 ? (sotto, sopra) : null;
        }

        const double bordo = 1e-3;
        if (Quote(bordo) is not { } primo || Quote(1.0 - bordo) is not { } ultimo) return null;

        double centroInizio = 0.5 * (primo.Sotto + primo.Sopra), centroFine = 0.5 * (ultimo.Sotto + ultimo.Sopra);
        double raggioInizio = 0.5 * (primo.Sopra - primo.Sotto), raggioFine = 0.5 * (ultimo.Sopra - ultimo.Sotto);

        double fattore = 1.0;
        for (int i = 1; i < campioni - 1; i++)
        {
            double frazione = i / (campioni - 1.0);
            if (Quote(frazione) is not { } quota) return null;
            double centro = (1.0 - frazione) * centroInizio + frazione * centroFine, raggio = (1.0 - frazione) * raggioInizio + frazione * raggioFine;
            fattore = Math.Max(fattore, Math.Max(quota.Sopra - centro, centro - quota.Sotto) / raggio);
        }

        return (new Line(cerniera.From + inizio.Alto * centroInizio, cerniera.To + fine.Alto * centroFine),
            MargineRaggio * fattore * raggioInizio, MargineRaggio * fattore * raggioFine, fattore);
    }

    /// <summary>
    /// Naso della parte mobile: tronco di cono attorno all'asse di cerniera, chiuso alle estremita.
    /// </summary>
    /// <remarks>
    /// Input: cerniera, raggi alle sue due estremita, sporgenze oltre l'ala, verso della corda; metri.
    /// Il raggio cambia lungo la cerniera: con un raggio costante, su un piano rastremato il cilindro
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
        Point3d baseInizio = cerniera.From - asse * sporgenzaInizio, baseFine = cerniera.To + asse * sporgenzaFine;
        double raggioBaseInizio = raggioInizio - pendenza * sporgenzaInizio, raggioBaseFine = raggioFine + pendenza * sporgenzaFine;
        if (raggioBaseInizio < 1e-9 || raggioBaseFine < 1e-9) return null;

        RevSurface? superficie = RevSurface.Create(new Line(baseInizio + radiale * raggioBaseInizio, baseFine + radiale * raggioBaseFine), new Line(baseInizio, baseFine));
        Brep? naso = superficie is null ? null : Brep.CreateFromRevSurface(superficie, true, true);
        if (naso is null || !naso.IsSolid) return null;
        if (naso.SolidOrientation == BrepSolidOrientation.Inward)
            naso.Flip();
        return naso;
    }

    #endregion

    #region Booleane: parte fissa e parte mobile

    /// <summary>
    /// La parte di un solido fra i piani dei fianchi, chiusa da facce piane; null se non ne resta niente.
    /// </summary>
    private static Brep? FraFianchi(Brep solido, IReadOnlyList<(Point3d Punto, Vector3d Fuori)> fianchi)
    {
        Brep resto = solido;
        foreach ((Point3d punto, Vector3d fuori) in fianchi)
        {
            Plane piano = new(punto, fuori);
            BoundingBox ingombro = resto.GetBoundingBox(piano);
            if (ingombro.Max.Z <= 0.0) continue;
            if (ingombro.Min.Z >= 0.0) return null;

            /* Trim tiene la parte dal lato opposto alla normale. */
            Brep? tagliato = null;
            foreach (double tolleranza in new[] { 1e-5, 1e-4, 1e-3 })
                if (resto.Trim(piano, tolleranza) is { Length: 1 } pezzi && pezzi[0].CapPlanarHoles(tolleranza) is { IsSolid: true } chiuso)
                {
                    tagliato = chiuso;
                    break;
                }
            if (tagliato is null) return null;
            if (tagliato.SolidOrientation == BrepSolidOrientation.Inward)
                tagliato.Flip();
            resto = tagliato;
        }
        return resto;
    }

    /// <summary>
    /// Toglie dalla semiala il solido di taglio: le parti fisse restano in <paramref name="solidi"/>,
    /// la parte mobile esce ruotata attorno alla cerniera.
    /// </summary>
    /// <remarks>
    /// Differenza e intersezione si provano ciascuna con le tolleranze date, nell'ordine. Un risultato vale se sono
    /// tutti solidi chiusi e se i volumi tornano: la parte mobile non supera cio che manca alla parte fissa, e ne e piu della meta (il resto e la luce).
    /// </remarks>
    private static bool Ritaglia(List<Brep> solidi, Taglio taglio, double[] tolleranze, double deflessioneGradi, out Brep? parte, out double angoloGradi)
    {
        parte = null;
        angoloGradi = deflessioneGradi;

        List<Brep> fisse = [], mobili = [];
        foreach (Brep solido in solidi)
        {
            double intero = solido.GetVolume();
            (Brep[] Pezzi, double Volume)? Prova(Func<double, Brep[]?> operazione, Func<double, bool> accettabile)
            {
                foreach (double tolleranza in tolleranze)
                {
                    /* Ogni pezzo deve restare una polisuperficie chiusa: altrimenti il taglio non e riuscito. */
                    if (operazione(tolleranza) is not { Length: > 0 } pezzi || !pezzi.All(pezzo => pezzo.IsSolid))
                        continue;
                    foreach (Brep pezzo in pezzi)
                        if (pezzo.SolidOrientation == BrepSolidOrientation.Inward) pezzo.Flip();
                    double volume = pezzi.Sum(pezzo => pezzo.GetVolume());
                    if (accettabile(volume))
                        return (pezzi, volume);
                }
                return null;
            }

            /* Il taglio puo non toccare questo pezzo (gia tagliato da un'altra superficie): allora l'intersezione e vuota. */
            if (FraFianchi(solido, taglio.Fianchi) is not { } fetta
                || Prova(tolleranza => Brep.CreateBooleanIntersection(fetta, taglio.SolidoMobile, tolleranza), volume => volume > 0.0 && volume < intero) is not { } esitoMobile)
            {
                fisse.Add(solido);
                continue;
            }

            if (Prova(tolleranza => Brep.CreateBooleanDifference(solido, taglio.Solido, tolleranza),
                    volume => volume < intero && esitoMobile.Volume <= 1.001 * (intero - volume) && esitoMobile.Volume >= 0.5 * (intero - volume)) is not { } esitoFissa)
                return false;

            Brep[] mobile = esitoMobile.Pezzi, fissa = esitoFissa.Pezzi;
            mobili.AddRange(mobile);
            fisse.AddRange(fissa);
        }

        if (mobili.Count == 0)
            return false;

        parte = mobili.Count == 1 ? mobili[0] : mobili.OrderByDescending(pezzo => pezzo.GetVolume()).First();
        solidi.Clear();
        solidi.AddRange(fisse);

        if (Math.Abs(deflessioneGradi) >= 1e-9)
            parte.Transform(Rotazione(taglio, deflessioneGradi));
        return true;
    }

    #endregion

    #region Rotazione della parte mobile attorno alla cerniera

    /// <summary>Rotazione attorno alla cerniera: con deflessione positiva il bordo d'uscita scende.</summary>
    private static Transform Rotazione(Taglio taglio, double deflessioneGradi)
    {
        /* Il verso si prova: con deflessione positiva il bordo d'uscita deve scendere (contro "Alto"). */
        Vector3d asse = taglio.Cerniera.Direction;
        Transform rotazione = Transform.Rotation(deflessioneGradi * Math.PI / 180.0, asse, taglio.Cerniera.From);
        Point3d prova = taglio.BordoUscita;
        prova.Transform(rotazione);
        double discesa = -((prova - taglio.BordoUscita) * taglio.Alto);
        return discesa * deflessioneGradi < 0.0 ? Transform.Rotation(-deflessioneGradi * Math.PI / 180.0, asse, taglio.Cerniera.From) : rotazione;
    }

    #endregion
}
