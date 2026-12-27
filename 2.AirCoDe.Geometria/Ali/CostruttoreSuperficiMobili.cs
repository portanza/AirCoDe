using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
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
/// 1. l'ala di ogni semiala diventa un solido (loft chiuso alle estremita);
/// 2. solido di taglio = blocco dietro la cerniera, fra le due stazioni in apertura, UNITO a un
///    tronco di cono attorno all'asse di cerniera, alto quanto il profilo (il raggio dato e il minimo);
/// 3. parte mobile = ala INTERSECATO taglio: il cono le da il naso convesso;
///    parte fissa = ala MENO taglio: il cono, piu grande della luce (<see cref="SuperficieMobile.Luce"/>), le lascia l'incavo concavo.
///    I fianchi, come il naso, sono superfici di rotazione attorno alla cerniera (<see cref="FraFianchi"/>): fra parte
///    mobile e parte fissa resta la stessa luce a ogni deflessione, anche con la cerniera a freccia.
///    Con la compensazione a corno (<see cref="SuperficieMobile.HaCorno"/>) si muove anche tutta l'estremita: al taglio si aggiunge un
///    solido di rotazione attorno alla cerniera (<see cref="ConCorno"/>), e anche li la luce resta la stessa a ogni deflessione;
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


    /// <summary>Quante volte si riprova un taglio non riuscito, ogni volta con una geometria appena diversa.</summary>
    private const int RitocchiMassimi = 4;

    /// <summary>Quanto cresce il raggio del naso a ogni ritocco, in frazione.</summary>
    private const double RitoccoRaggio = 0.01;

    /// <summary>Quanto diminuisce la luce a ogni ritocco, in frazione: non supera mai quella chiesta.</summary>
    private const double RitoccoLuce = 0.05;

    /// <summary>Raggio, in raggi del naso, entro cui il fianco e un disco normale alla cerniera; oltre e un cono lungo la centina.</summary>
    private const double RaggioDisco = 1.15;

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
                diagnostica.Errore("Control Surfaces", "La superficie dell'ala non si chiude in un solido: il taglio delle superfici mobili richiede profili chiusi. Metti TE Close = Line in Airfoil From File.");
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
               appena piu grande e la luce appena piu piccola: le linee di intersezione si spostano di qualche decimo di mm. */
            bool haSinistra = ala.Simmetrica && sinistra.Count > 0, riuscito = false;
            for (int ritocco = 0; ritocco <= RitocchiMassimi && !riuscito; ritocco++)
            {
                if (TaglioDi(ala, risultato, mobile, intera, ritocco, ritocco == 0 ? diagnostica : null) is not { } taglio)
                    continue;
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
    public static Brep? Solido(Brep superficie, double tolleranza) => superficie.DuplicateBrep().Chiuso(tolleranza);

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

    #region Solido di taglio: blocco dietro la cerniera, naso e fessura

    /// <summary>Il solido di taglio di una superficie mobile, con la cerniera e i riferimenti per il verso.</summary>
    /// <remarks>
    /// Fianchi: dove finisce la parte mobile sulla corda, ai lati che non arrivano al bordo dell'ala (un punto e la normale
    /// esterna del piano della centina che li lo chiude). Rientro: quanto il fianco, curvo, entra al massimo oltre quel piano, in punta al naso, in metri. Servono a
    /// mettere le centine; il taglio e gia nei due solidi. Corno: null se non c'e.
    /// </remarks>
    private sealed record Taglio(Brep Solido, Brep SolidoMobile, IReadOnlyList<(Point3d Punto, Vector3d Fuori, double Rientro)> Fianchi, Line Cerniera, Vector3d Alto, Point3d BordoUscita, BaseCorno? Corno)
    {
        public Taglio Trasforma(Transform trasformazione)
        {
            Brep Trasformato(Brep originale)
            {
                Brep solido = originale.DuplicateBrep();
                solido.Transform(trasformazione);
                /* Lo specchio rovescia l'orientamento: le normali devono restare verso l'esterno. */
                return solido.InFuori();
            }
            (Point3d Punto, Vector3d Fuori, double Rientro)[] fianchi = [.. Fianchi.Select(fianco =>
            {
                (Point3d punto, Vector3d fuori, double rientro) = fianco;
                punto.Transform(trasformazione);
                fuori.Transform(trasformazione);
                return (punto, fuori, rientro);
            })];
            Line cerniera = Cerniera;
            cerniera.Transform(trasformazione);
            Vector3d alto = Alto;
            alto.Transform(trasformazione);
            Point3d bordo = BordoUscita;
            bordo.Transform(trasformazione);
            /* La base del corno serve solo alla struttura, che si costruisce sulla semiala destra. */
            return new Taglio(Trasformato(Solido), Trasformato(SolidoMobile), fianchi, cerniera, alto, bordo, null);
        }
    }

    /// <summary>
    /// Solido di taglio: blocco dietro la cerniera fra le due stazioni, unito al naso attorno alla cerniera.
    /// </summary>
    /// <remarks>
    /// Il blocco ha la faccia anteriore nel piano della cerniera (asse di cerniera + verso dell'estradosso) e va oltre il bordo
    /// d'uscita e oltre lo spessore; ai lati sporge oltre le due stazioni, cosi le booleane non lavorano su facce complanari.
    /// Dove la superficie arriva alla radice o all'estremita finisce con l'ala; altrove la delimita il fianco di
    /// rotazione (<see cref="FraFianchi"/>), che per la parte mobile rientra della luce.
    /// Se le due meta sono un pezzo solo (<see cref="SuperficieMobile.MetaUnite"/>) gli si toglie la fessura al centro.
    /// Con il naso, la cerniera va a meta spessore e il raggio arriva al rivestimento: vedi <see cref="NasoPieno"/>.
    /// Ritocco: 0 = geometria esatta, poi vedi <see cref="RitoccoRaggio"/> e <see cref="RitoccoLuce"/>. Diagnostica null = nessun avviso.
    /// Bordo: spessore dello strato che orla il taglio dalle due parti, in metri; il taglio della parte fissa si allarga di tanto e quello della parte
    /// mobile si stringe di tanto, cosi la struttura tagliata finisce contro lo strato. Zero = il taglio della superficie.
    /// Output: null se i fianchi non si costruiscono.
    /// </remarks>
    private static Taglio? TaglioDi(DefinizioneAla ala, RisultatoAla risultato, SuperficieMobile mobile, IReadOnlyList<Brep> semiala, int ritocco, IDiagnostica? diagnostica, double bordo = 0.0)
    {
        Stazione inizio = StazioneA(ala, risultato, mobile.InizioApertura);
        Stazione fine = StazioneA(ala, risultato, mobile.FineCerniera);

        (Line cerniera, double raggioInizio, double raggioFine) = AsseNaso(mobile, inizio, fine, semiala, diagnostica);
        (Point3d cernieraInizio, Point3d cernieraFine) = (cerniera.From, cerniera.To);
        raggioInizio *= 1.0 + RitoccoRaggio * ritocco;
        raggioFine *= 1.0 + RitoccoRaggio * ritocco;
        Vector3d asse = cerniera.Direction;
        asse.Unitize();

        /* Ai lati la parte mobile finisce sul piano di una centina, come la struttura che la chiude; in fondo all'ala e la sezione stessa. */
        (Vector3d dietroInizio, Vector3d normaleInizio) = PianoFianco(risultato, inizio, cernieraInizio, asse);
        (Vector3d dietroFine, Vector3d normaleFine) = PianoFianco(risultato, fine, cernieraFine, asse);

        /* Sporgenza alle estremita dell'ala, solo dove la superficie arriva al bordo dell'ala. */
        double sporgenza = 0.05 * Math.Max(inizio.Corda, fine.Corda);
        bool dallaRadice = mobile.InizioApertura <= 1e-9, finoAllEstremita = mobile.FineApertura >= 1.0 - 1e-9;
        double luce = mobile.Luce * (1.0 - RitoccoLuce * ritocco);

        /* Un fianco c'e dove di la resta un'altra parte: anche sul piano di simmetria, se l'altra meta si muove al
           contrario. Le due meta che si muovono insieme sono invece un pezzo solo e arrivano al piano. */
        bool metaUnite = mobile.MetaUnite(ala);
        Fianco? fiancoInizio = dallaRadice && (!ala.RadiceSulPianoDiSimmetria || metaUnite) ? null : FiancoA(dietroInizio, asse, raggioInizio, luce);
        Fianco? fiancoFine = finoAllEstremita ? null : FiancoA(dietroFine, asse, raggioFine, luce);
        /* Il blocco va oltre il punto piu lontano del fianco. */
        double sporgenzaInizio = sporgenza + 3.0 * (fiancoInizio?.Rientro ?? 0.0), sporgenzaFine = sporgenza + 3.0 * (fiancoFine?.Rientro ?? 0.0);
        if (metaUnite && 2.0 * UscitaFianco(inizio, cernieraInizio, asse, raggioInizio, Math.Abs(mobile.DeflessioneGradi)) is var uscita and > SovrapposizioneMassima)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: la cerniera cambia direzione al piano di simmetria, quindi le due meta unite, a questa deflessione, si scostano o si sovrappongono al centro fino a {uscita * 1000.0:0.0} mm. Con una cerniera diritta da un'estremita all'altra non succede.");

        /* Quadrilatero del blocco in una stazione: dalla cerniera, verso l'alto e il basso di una
           corda, e verso poppa fino a mezza corda oltre il bordo d'uscita. La mezza corda e quella piu grande delle due
           stazioni: fra le due il bordo d'uscita puo sporgere, con piu tratti o con la punta raccordata. */
        double oltreBordo = 0.5 * Math.Max(inizio.Corda, fine.Corda);
        Point3d[] Quadrilatero(Stazione stazione, Point3d puntoCerniera, Vector3d versoDietro, Vector3d spinta)
        {
            Vector3d alto = stazione.Alto * stazione.Corda;
            Vector3d dietro = versoDietro * (puntoCerniera.DistanceTo(stazione.BordoUscita) + oltreBordo);
            Point3d puntoSpostato = puntoCerniera + spinta;
            return [puntoSpostato - alto, puntoSpostato - alto + dietro, puntoSpostato + alto + dietro, puntoSpostato + alto];
        }

        static Brep Esaedro(Point3d[] primaFaccia, Point3d[] secondaFaccia)
        {
            Brep solido = Brep.CreateFromBox([primaFaccia[0], primaFaccia[1], secondaFaccia[1], secondaFaccia[0], primaFaccia[3], primaFaccia[2], secondaFaccia[2], secondaFaccia[3]])
                ?? throw new InvalidOperationException("Blocco di taglio non costruibile.");
            return solido.InFuori();
        }

        /* Blocco dietro la cerniera; oltre positivo = sporge dalla stazione, negativo = rientra; arretra = distanza dal piano di cerniera. */
        Brep Blocco(double primaDellInizio, double dopoLaFine, double arretra)
        {
            Vector3d Indietro(Stazione stazione, Vector3d versoDietro)
            {
                Vector3d normale = Vector3d.CrossProduct(asse, stazione.Alto);
                return normale.Unitize() && Math.Abs(normale * versoDietro) > 0.1
                    ? versoDietro * (arretra / Math.Abs(normale * versoDietro)) : versoDietro * arretra;
            }
            return Esaedro(Quadrilatero(inizio, cernieraInizio, dietroInizio, Indietro(inizio, dietroInizio) - asse * primaDellInizio),
                Quadrilatero(fine, cernieraFine, dietroFine, Indietro(fine, dietroFine) + asse * dopoLaFine));
        }

        /* Blocco unito al naso, con il raggio aumentato della luce data; null se non riesce. */
        Brep? ConNaso(double primaDellInizio, double dopoLaFine, double distanza)
        {
            if (mobile.RaggioCerniera <= 1e-9)
                return null;

            /* La luce si misura normale ai due coni: lungo il raggio e un poco di piu. */
            double pendenza = (raggioFine - raggioInizio) / cerniera.Length;
            double luceRadiale = distanza * Math.Sqrt(1.0 + pendenza * pendenza);
            Brep blocco = Blocco(primaDellInizio, dopoLaFine, 0.0);

            /* Il naso e piu corto del blocco: con le basi quasi sullo stesso piano l'unione puo non riuscire. */
            if (Naso(cerniera, raggioInizio + luceRadiale, raggioFine + luceRadiale, 0.8 * primaDellInizio, 0.8 * dopoLaFine, inizio.VersoCorda) is Brep naso)
                foreach (double tolleranza in new[] { 1e-6, 1e-5, 1e-4 })
                    if (Brep.CreateBooleanUnion([blocco, naso], tolleranza) is { Length: 1 } uniti && uniti[0].IsSolid)
                        return uniti[0];
            return null;
        }

        /* Dove finisce la parte mobile sulla corda, ai lati con un fianco. */
        List<(Point3d Punto, Vector3d Fuori, double Rientro)> fianchi = [];
        void Aggiungi(Fianco? fianco, Point3d punto, Vector3d normale, Vector3d versoFuori)
        {
            if (fianco is null)
                return;
            if (normale * versoFuori < 0.0) normale = -normale;
            /* Il cono entra nella parte mobile se dietro la cerniera si allarga verso di lei. Entra di piu in punta al naso, che sta davanti
               alla cerniera di RaggioNaso = disco / RaggioDisco: li il disco dista dal piano della centina Pendenza x (disco + naso). */
            bool entra = fianco.Pendenza * (versoFuori * asse) < 0.0;
            fianchi.Add((punto - normale * (luce + bordo), normale, entra ? (1.0 + 1.0 / RaggioDisco) * fianco.Rientro * Math.Abs(normale * asse) : 0.0));
        }
        Aggiungi(fiancoInizio, cernieraInizio, normaleInizio, -asse);
        Aggiungi(fiancoFine, cernieraFine, normaleFine, asse);

        /* Naso e incavo vanno insieme: se uno dei due non riesce, taglio dritto per tutti e due. L'incavo e piu
           grande del naso della luce; nel taglio dritto e la faccia della parte mobile che arretra. */
        Brep? incavo = ConNaso(sporgenzaInizio, sporgenzaFine, luce + bordo), convesso = ConNaso(sporgenzaInizio, sporgenzaFine, -bordo);
        bool conNaso = incavo is not null && convesso is not null;
        if (!conNaso && mobile.RaggioCerniera > 1e-9)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: il naso attorno alla cerniera non e costruibile, il taglio resta dritto.");
        if (!conNaso && Math.Abs(mobile.DeflessioneGradi) > 1e-9)
            diagnostica?.Avviso("Control Surfaces", $"{mobile.Nome}: con il taglio dritto lo spigolo della parte mobile, ruotando, puo entrare in quella fissa.{(mobile.RaggioCerniera > 1e-9 ? "" : " Con Hinge Radius maggiore di zero c'e il naso rotondo.")}");

        Brep taglioFisso = conNaso ? incavo! : Blocco(sporgenzaInizio, sporgenzaFine, -bordo);
        Brep taglioMobile = conNaso ? convesso! : Blocco(sporgenzaInizio, sporgenzaFine, luce + bordo);

        /* Sul piano di simmetria di la non resta una parte fissa, ma l'altra meta mobile: il taglio della parte fissa va fino in fondo. */
        Fianco? fiancoFisso = dallaRadice ? null : fiancoInizio;
        if (fiancoFisso is not null || fiancoFine is not null)
        {
            if (FraFianchi(taglioFisso, cerniera, fiancoFisso, fiancoFine, -bordo) is not { } fisso)
                return null;
            taglioFisso = fisso;
        }
        if (fiancoInizio is not null || fiancoFine is not null)
        {
            if (FraFianchi(taglioMobile, cerniera, fiancoInizio, fiancoFine, luce + bordo) is not { } dentro)
                return null;
            taglioMobile = dentro;
        }

        #region Compensazione a corno

        BaseCorno? corno = null;
        if (mobile.HaCorno)
        {
            corno = CornoA(risultato, fine, cerniera, raggioFine, luce);
            if (!conNaso || !corno.Valida(fiancoInizio))
            {
                diagnostica?.Errore("Control Surfaces", conNaso
                    ? $"{mobile.Nome}: la punta e troppo alta: dietro la cerniera il suo taglio arriverebbe sotto la superficie mobile. Alza l'inizio della punta o abbassa Start."
                    : $"{mobile.Nome}: senza il naso attorno alla cerniera il corno non si costruisce.");
                return null;
            }
            if (ConCorno(taglioFisso, semiala, cerniera, corno, -bordo) is not { } fissoConCorno || ConCorno(taglioMobile, semiala, cerniera, corno, luce + bordo) is not { } mobileConCorno)
                return null;
            (taglioFisso, taglioMobile) = (fissoConCorno, mobileConCorno);
        }

        #endregion

        #region Fessura al centro

        if (metaUnite && mobile.ProfonditaFessura > 1e-9 && mobile.LarghezzaFessura > 1e-9)
        {
            /* Dal bordo d'uscita verso la cerniera, larga meta per parte; oltre il piano di simmetria, il bordo
               d'uscita e lo spessore il solido sporge, cosi le booleane non lavorano su facce complanari. */
            Vector3d fuori = Vector3d.CrossProduct(inizio.VersoCorda, inizio.Alto);
            fuori.Unitize();
            if (fuori * asse < 0.0) fuori = -fuori;
            Vector3d alto = inizio.Alto * (1.5 * inizio.Corda), dietro = inizio.VersoCorda * inizio.Corda;
            Point3d fondo = FondoFessura(mobile, inizio) - inizio.VersoCorda * bordo;
            Point3d[] Faccia(double distanza)
            {
                Point3d puntoFaccia = fondo + fuori * distanza;
                return [puntoFaccia - alto, puntoFaccia - alto + dietro, puntoFaccia + alto + dietro, puntoFaccia + alto];
            }

            Brep fessura = Esaedro(Faccia(-2.0 * sporgenza), Faccia(0.5 * mobile.LarghezzaFessura + bordo));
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
            cerniera, (inizio.Alto + fine.Alto) / 2.0, (inizio.BordoUscita + fine.BordoUscita) * 0.5, corno);
    }

    /// <summary>Dove finisce, sulla corda di radice, la fessura al centro che parte dal bordo d'uscita.</summary>
    private static Point3d FondoFessura(SuperficieMobile mobile, Stazione radice)
        => radice.BordoUscita - radice.VersoCorda * (mobile.ProfonditaFessura * (1.0 - mobile.CernieraInizio) * radice.Corda);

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
            fine.BordoEntrata + mobile.CernieraInFondo * (fine.BordoUscita - fine.BordoEntrata));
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

    #region Fianchi di rotazione attorno alla cerniera

    /// <summary>Il fianco di una superficie mobile: superficie di rotazione attorno alla cerniera.</summary>
    /// <remarks>
    /// Distanza lungo la cerniera a cui sta il fianco, in funzione del raggio dalla cerniera: Pendenza x max(raggio, RaggioDisco).
    /// Vicino alla cerniera, dove c'e il naso, e un disco normale all'asse; oltre e un cono che sulla corda sta nel
    /// piano della centina che lo chiude (<see cref="PianoFianco"/>). Con la cerniera perpendicolare alla centina la pendenza e zero: un disco solo.
    /// </remarks>
    private sealed record Fianco(double Pendenza, double RaggioDisco)
    {
        /// <summary>Quanto il disco si scosta, lungo la cerniera, dal punto in cui la corda la incontra. Metri.</summary>
        public double Rientro => Math.Abs(Pendenza) * RaggioDisco;
    }

    /// <summary>
    /// Il piano della centina che passa per un capo della cerniera, e la sua traccia sul piano della corda, verso poppa.
    /// </summary>
    /// <remarks>
    /// La traccia sta nel piano della centina e in quello di corda e cerniera: t = (n . asse) corda - (n . corda) asse, con n la normale della
    /// centina. Senza diedro e senza freccia della linea dei fuochi e la corda.
    /// </remarks>
    private static (Vector3d Dietro, Vector3d Normale) PianoFianco(RisultatoAla risultato, Stazione stazione, Point3d cerniera, Vector3d asse)
    {
        Vector3d normale = risultato.Centine.A(risultato.Centine.Distanza(cerniera)).ZAxis;
        Vector3d dietro = (normale * asse) * stazione.VersoCorda - (normale * stazione.VersoCorda) * asse;
        dietro.Unitize();
        return (dietro, normale);
    }

    /// <summary>Il fianco lungo una traccia di centina: la pendenza e la sua rispetto alla cerniera. Metri.</summary>
    private static Fianco FiancoA(Vector3d traccia, Vector3d asse, double raggioNaso, double luce)
    {
        double lungo = traccia * asse, traverso = (traccia - lungo * asse).Length;
        return new Fianco(Math.Abs(lungo) < 1e-4 || traverso < 0.1 ? 0.0 : lungo / traverso, RaggioDisco * (raggioNaso + luce) + 1e-3);
    }

    /// <summary>
    /// La parte del solido di taglio fra i due fianchi.
    /// </summary>
    /// <remarks>
    /// Input: solido di taglio che sporge oltre i fianchi, cerniera, fianchi (null = da quel lato la superficie finisce con
    /// l'ala), distanza dai fianchi, misurata normale (zero per la parte fissa, la luce per la mobile); metri.
    /// La parte mobile e quella fissa hanno fianchi paralleli e di rotazione attorno alla stessa cerniera: ruotando
    /// non si avvicinano. Output: solido, o null se la booleana non riesce.
    /// </remarks>
    private static Brep? FraFianchi(Brep solido, Line cerniera, Fianco? inizio, Fianco? fine, double distanza)
    {
        if (Rotazione(Ingombro([solido], cerniera), cerniera, inizio, 0.0, fine, distanza) is not { } rotazione)
            return null;
        foreach (double tolleranza in TolleranzeTaglio)
            if (Brep.CreateBooleanIntersection(solido, rotazione, tolleranza) is { Length: 1 } pezzi && pezzi[0].IsSolid)
                return pezzi[0].InFuori();
        return null;
    }

    /// <summary>Tolleranze delle booleane fra i solidi di taglio, in metri, nell'ordine in cui si provano.</summary>
    private static readonly double[] TolleranzeTaglio = [1e-6, 1e-5, 1e-4];

    /// <summary>Ingombro di uno o piu solidi nella terna della cerniera: origine al suo lato radice, Z lungo l'asse.</summary>
    private static BoundingBox Ingombro(IEnumerable<Brep> solidi, Line cerniera)
    {
        Plane terna = new(cerniera.From, cerniera.UnitTangent);
        return solidi.Aggregate(BoundingBox.Empty, (insieme, solido) => BoundingBox.Union(insieme, solido.GetBoundingBox(terna)));
    }

    /// <summary>
    /// Il solido di rotazione attorno alla cerniera compreso fra due fianchi, piu grande dell'ingombro dato in ogni altro verso.
    /// </summary>
    /// <remarks>
    /// Input: ingombro nella terna della cerniera (<see cref="Ingombro"/>), cerniera, fianchi (null = da quel lato non c'e limite), distanza dal lato radice della cerniera a cui sta il primo, luce
    /// misurata normale ai fianchi; metri. Output: null se i fianchi si incrociano o se il solido non si chiude.
    /// </remarks>
    private static Brep? Rotazione(BoundingBox ingombro, Line cerniera, Fianco? inizio, double origineInizio, Fianco? fine, double distanza)
    {
        Vector3d asse = cerniera.Direction;
        asse.Unitize();

        /* Il solido di rotazione e piu largo di quello di taglio: cosi lo tocca solo con i fianchi. */
        double raggio = 1.1 * new[] { ingombro.Min.X, ingombro.Max.X }.Max(x => new[] { ingombro.Min.Y, ingombro.Max.Y }.Max(y => Math.Sqrt(x * x + y * y)));

        /* Profilo del fianco, dalla cerniera verso l'esterno: distanza lungo la cerniera e raggio. Verso = +1 se la parte mobile sta oltre. */
        List<(double Lungo, double Raggio)> Profilo(Fianco? fianco, double origine, double verso, double fuori)
        {
            if (fianco is null)
                return [(fuori, 0.0), (fuori, raggio)];
            double pendenza = fianco.Pendenza, disco = origine + pendenza * fianco.RaggioDisco + verso * distanza;
            if (pendenza == 0.0)
                return [(disco, 0.0), (disco, raggio)];
            double cono = origine + verso * distanza * Math.Sqrt(1.0 + pendenza * pendenza);
            return [(disco, 0.0), (disco, (disco - cono) / pendenza), (cono + pendenza * raggio, raggio)];
        }

        double margine = 0.1 * cerniera.Length + raggio * Math.Max(Math.Abs(inizio?.Pendenza ?? 0.0), Math.Abs(fine?.Pendenza ?? 0.0));
        List<(double Lungo, double Raggio)> primo = Profilo(inizio, origineInizio, 1.0, ingombro.Min.Z - margine), ultimo = Profilo(fine, cerniera.Length, -1.0, ingombro.Max.Z + margine);
        if (primo[0].Lungo >= ultimo[0].Lungo || primo[^1].Lungo >= ultimo[^1].Lungo)
            return null;
        ultimo.Reverse();

        /* Il profilo parte dall'asse e ci torna: ruotato di un giro e un solido chiuso. */
        Vector3d radiale = Vector3d.CrossProduct(asse, Math.Abs(asse.Z) < 0.9 ? Vector3d.ZAxis : Vector3d.XAxis);
        radiale.Unitize();
        PolylineCurve profilo = new([.. primo.Concat(ultimo).Select(punto => cerniera.From + asse * punto.Lungo + radiale * punto.Raggio)]);
        if (RevSurface.Create(profilo, new Line(cerniera.From, asse, 1.0)) is not { } superficie
            || Brep.CreateFromRevSurface(superficie, false, false) is not { } rotazione)
            return null;
        rotazione.Faces.SplitKinkyFaces(1e-3, true);
        return rotazione.IsSolid ? rotazione.InFuori() : null;
    }

    /// <summary>
    /// Quanto un fianco piano, parallelo alla corda, esce dal suo piano ruotando fino all'angolo dato, nei due versi. Metri.
    /// </summary>
    /// <remarks>
    /// E il caso delle due meta unite al piano di simmetria. Con una cerniera a freccia il piano non e normale
    /// all'asse: ruotando il fianco ne esce. Si prova con il bordo d'uscita e con i due lati del naso.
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

    #region Corno: l'estremita che si muove tutta intera

    /// <summary>La base del corno, cioe il taglio fra la parte fissa e l'estremita che si muove, davanti alla cerniera.</summary>
    /// <remarks>
    /// Sta dove finisce la cerniera. Lungo: la lunghezza della cerniera, in metri. Fianco: la superficie di rotazione, come ai lati della superficie mobile, ma presa
    /// davanti alla cerniera, dove sta nel piano di una centina. Punto e Normale (verso l'estremita): quella centina. Dietro: quanto la
    /// superficie mobile si estende dietro la cerniera. Luce: distanza fra parte fissa e corno.
    /// </remarks>
    private sealed record BaseCorno(double Lungo, Fianco Fianco, Point3d Punto, Vector3d Normale, double Dietro, double Luce)
    {
        /// <summary>
        /// Vero se dietro la cerniera, dove la superficie di rotazione prosegue, tutto cio che taglia e gia della superficie mobile.
        /// </summary>
        /// <remarks>Con la cerniera a freccia davanti il taglio va verso l'estremita e dietro verso la radice, o viceversa.</remarks>
        internal bool Valida(Fianco? interno) => Lungo + Math.Min(0.0, Fianco.Pendenza - (interno?.Pendenza ?? 0.0)) * Dietro > 0.0;
    }

    /// <summary>La base del corno alla fine della cerniera: stazione e raggio del naso sono quelli di li. Metri.</summary>
    private static BaseCorno CornoA(RisultatoAla risultato, Stazione stazione, Line cerniera, double raggio, double luce)
    {
        Vector3d asse = cerniera.UnitTangent;
        (Vector3d dietro, Vector3d normale) = PianoFianco(risultato, stazione, cerniera.To, asse);
        if (normale * asse < 0.0) normale = -normale;
        return new BaseCorno(cerniera.Length, FiancoA(-dietro, asse, raggio, luce), cerniera.To, normale, 1.1 * (stazione.BordoUscita - cerniera.To).Length, luce);
    }

    /// <summary>
    /// Il solido di taglio piu tutta l'estremita dell'ala oltre la base del corno.
    /// </summary>
    /// <remarks>
    /// Semiala: serve solo per l'ingombro, che deve comprendere tutta la punta. Distanza: quanto si arretra dalla base verso l'estremita, zero per la parte fissa e la luce per quella mobile. La base e di rotazione attorno alla
    /// cerniera: il corno le gira accanto senza avvicinarsi. Output: null se la booleana non riesce.
    /// </remarks>
    private static Brep? ConCorno(Brep taglio, IReadOnlyList<Brep> semiala, Line cerniera, BaseCorno corno, double distanza)
    {
        if (Rotazione(Ingombro([taglio, .. semiala], cerniera), cerniera, corno.Fianco, corno.Lungo, null, distanza) is not { } estremita)
            return null;
        foreach (double tolleranza in TolleranzeTaglio)
            if (Brep.CreateBooleanUnion([taglio, estremita], tolleranza) is { Length: 1 } uniti && uniti[0].IsSolid)
                return uniti[0].InFuori();
        return null;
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
            return QuoteSuVerticale(semiala, punto, alto, Math.Max(inizio.Corda, fine.Corda));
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
        return naso is { IsSolid: true } ? naso.InFuori() : null;
    }

    #endregion

    #region Booleane: parte fissa e parte mobile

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
                        pezzo.InFuori();
                    double volume = pezzi.Sum(pezzo => pezzo.GetVolume());
                    if (accettabile(volume))
                        return (pezzi, volume);
                }
                return null;
            }

            /* Il taglio puo non toccare questo pezzo (gia tagliato da un'altra superficie): allora l'intersezione e vuota. */
            if (Prova(tolleranza => Brep.CreateBooleanIntersection(solido, taglio.SolidoMobile, tolleranza), volume => volume > 0.0 && volume < intero) is not { } esitoMobile)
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
