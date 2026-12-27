using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using Grasshopper2.UI;
using GrasshopperIO;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Profili;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Base comune delle superfici portanti definite come un Wing di OpenVSP: ala, piano
/// orizzontale, deriva. Raccoglie i dati in una <see cref="DefinizioneAla"/>, la fonte unica
/// da cui partono la geometria Rhino (Wing) e lo scambio con OpenVSP.
/// </summary>
/// <remarks>
/// Perche una base: in OpenVSP i piani di coda NON sono un componente a parte, sono WING
/// come l'ala (APITestSuiteVSPAERO.cpp: la deriva e un WING con X_Rel_Rotation = 90 e
/// Sym_Planar_Flag = 0). Ingressi, controlli e uscite sono quindi gli stessi: stanno qui una
/// volta sola (DRY) e le classi derivate cambiano solo nome, valori predefiniti e rotazione X.
///
/// Input: radice (corda, twist, profilo), tratti come liste (un elemento per tratto, come le
/// sezioni XSec_i di OpenVSP, ognuna con il suo profilo d'estremita), posizione, calettamento, simmetria.
/// Una lista con un solo elemento vale per tutti i tratti; la lunghezza di Span decide
/// quanti tratti ci sono.
/// Con "Inboard Segment" collegato il componente prosegue una superficie gia definita: aggiunge i suoi
/// tratti dopo l'estremita di quella, e radice, posizione, calettamento, simmetria,
/// rotazione X e Twist Location restano quelli della superficie collegata.
/// Output: la superficie intera con il profilo di ogni sezione (<see cref="AlaConProfili"/>) e le grandezze di pianta (S, b, AR, MAC, rastremazione)
/// del solo tratto di questo componente, misurate nel piano della superficie.
/// </remarks>
public abstract class ComponenteDefinizioneSuperficie : ComponenteAirCoDe
{
    #region Nome, descrizione e lettura dal file

    /// <summary>Crea il componente con nome, descrizione e sezione della barra.</summary>
    protected ComponenteDefinizioneSuperficie(string nome, string descrizione, string sezione)
        : base(nome, descrizione, sezione)
    {
    }

    /// <summary>Ricostruisce il componente dalla lettura di un file .ghz.</summary>
    protected ComponenteDefinizioneSuperficie(IReader lettore) : base(lettore) { }

    #endregion

    #region Cosa cambia fra ala, piano orizzontale e deriva

    /// <summary>Valore predefinito dell'ingresso Name.</summary>
    protected abstract string NomePredefinito { get; }

    /// <summary>Valore predefinito dell'ingresso Root Chord, in metri.</summary>
    protected virtual double CordaRadicePredefinita => 1.0;

    /// <summary>Vero per i piani di coda, che nell'origine starebbero dentro l'ala.</summary>
    protected virtual bool PianoDiCoda => false;

    /// <summary>Valore predefinito dell'ingresso Symmetric.</summary>
    protected virtual bool SimmetricaPredefinita => true;

    /// <summary>
    /// Rotazione attorno a X della superficie (OpenVSP X_Rel_Rotation): 0 ala e piano
    /// orizzontale, 90 deriva. Non e un ingresso: e cio che distingue i componenti.
    /// </summary>
    protected virtual double RotazioneXGradi => 0.0;

    /// <summary>Vero se le centine restano parallele alla corrente invece che perpendicolari alla linea dei fuochi: la deriva.</summary>
    protected virtual bool CentineSullaCorrente => false;

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected sealed override void AddInputs(InputAdder inputs)
    {
        #region Radice

        /* 0  */ inputs.AddText("Name", "Name",
            "Surface name, as the OpenVSP component name.\n(Nome della superficie, come il componente OpenVSP.)").Set(NomePredefinito);
        /* 1  */ inputs.AddNumber("Root Chord", "Cr",
            "Chord of the root section, in metres. Not used with Inboard Segment: the root is the tip of that segment.\n(Corda della sezione di radice, in metri. Non serve con Inboard Segment: la radice e l'estremita di quel tratto.)",
            Access.Item, Requirement.MayBeMissing).Set(CordaRadicePredefinita);
        /* 2  */ inputs.AddAngle("Root Twist", "TwR",
            "Absolute twist of the root section, positive nose up.\n(Svergolamento assoluto della radice, positivo cabra.)").Set(Angle.Zero);
        /* 3  */ inputs.AddGeneric("Root Airfoil", "AfR",
            "Airfoil of the root section (Airfoil From File, output Airfoil). Ignored with Inboard Segment: the root is the tip of that segment.\n(Profilo della sezione di radice. Ignorato con Inboard Segment: la radice e l'estremita di quel tratto.)",
            Access.Item, Requirement.MayBeMissing);

        #endregion

        #region Tratti (una sezione XSec di OpenVSP per tratto)

        /* 4  */ inputs.AddNumber("Segment Span", "b",
            "Span of each segment along its dihedral (OpenVSP section Span), half wing (fin: height), in metres. One item per segment: sections = segments + 1.\n(Apertura di ogni tratto lungo il diedro, semiala (deriva: altezza), in metri. Un elemento per tratto: sezioni = tratti + 1.)",
            Access.Twig);
        /* 5  */ inputs.AddNumber("Tip Chord", "Ct",
            "Chord at the outer end of each segment, in metres.\n(Corda all'estremita esterna di ogni tratto, in metri.)", Access.Twig);
        /* 6  */ inputs.AddAngle("Sweep", "Swp",
            "Sweep of each segment, measured at Sweep Location.\n(Freccia di ogni tratto, misurata a Sweep Location.)", Access.Twig).Set(Angle.Zero);
        /* 7  */ inputs.AddNumber("Sweep Location", "SwpLoc",
            "Chord fraction where the sweep is measured: 0 = LE, 0.25 = quarter chord, 1 = TE.\n(Frazione di corda dove si misura la freccia.)", Access.Twig).Set(0.25);
        /* 8  */ inputs.AddAngle("Dihedral", "Dih",
            "Absolute dihedral of each segment, positive tip up.\n(Diedro assoluto di ogni tratto, positivo estremita in alto.)", Access.Twig).Set(Angle.Zero);
        /* 9  */ inputs.AddAngle("Tip Twist", "TwT",
            "Absolute twist at the outer end of each segment, positive nose up; about an axis parallel to the pitch axis, so it is streamwise twist.\n(Svergolamento assoluto all'estremita di ogni tratto, positivo cabra; attorno a un asse parallelo a quello di beccheggio, quindi e lo svergolamento nella direzione del volo.)",
            Access.Twig).Set(Angle.Zero);
        /* 10 */ inputs.AddGeneric("Tip Airfoil", "AfT",
            "Airfoil at the outer end of each segment (Airfoil From File, output Airfoil): 1 for all segments or one per segment. If empty, each tip keeps the airfoil of the section before it.\n(Profilo all'estremita di ogni tratto: 1 per tutti o uno per tratto. Se vuoto, ogni estremita tiene il profilo della sezione precedente.)",
            Access.Tree, Requirement.MayBeMissing);

        #endregion

        #region Ala intera

        /* 11 */ inputs.AddNumber("Twist Location", "TwLoc",
            "Chord fraction of the twist axis, same for all sections.\n(Frazione di corda dell'asse del twist, uguale per tutte le sezioni.)").Set(0.25);
        /* 12 */ inputs.AddPoint("Root LE Position", "Pos",
            "Root leading edge (before twist), coordinates in METRES in Rhino axes, whatever the document units: (0, X aft, Z up), as OpenVSP X/Z Location.\n(Bordo d'entrata della radice, prima del twist, coordinate in METRI negli assi Rhino, qualunque sia l'unita del documento: (0, X verso coda, Z su), come X/Z Location di OpenVSP.)").Set(Point3d.Origin);
        /* 13 */ inputs.AddAngle("Incidence", "Inc",
            "Incidence of the whole wing about the root LE, positive nose up (OpenVSP Y Rotation).\n(Calettamento dell'ala attorno al LE di radice, positivo cabra.)").Set(Angle.Zero);
        /* 14 */ inputs.AddBoolean("Symmetric", "Sym",
            "Mirror the surface about the aircraft plane of symmetry (off for a single fin on the centreline).\n(Specchia la superficie rispetto al piano di simmetria del velivolo; spento per una deriva singola sul piano di simmetria.)").Set(SimmetricaPredefinita);
        /* 15 */ inputs.AddGeneric("Inboard Segment", "In",
            "Optional: the Wing Definition of the segment next to this one towards the root. This segment starts at its tip section (same chord, twist and airfoil) and adds its own tip section, free; position, incidence, symmetry and Twist Location also come from it. Leave empty for the root segment. Use the output of the outermost segment for Wing and OpenVSP Export.\n(Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremita (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremita, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export serve l'uscita del tratto piu esterno.)",
            Access.Item, Requirement.MayBeMissing);
        /* 16 */ inputs.AddGeneric("Control Surfaces", "CS",
            "Optional: control surfaces (output of Control Surface) on this wing: ailerons, flaps, elevator, rudder. Positions are fractions of the whole half span, so connect them to the outermost segment; those of the Inboard Segment are kept.\n(Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto piu esterno; quelle dell'Inboard Segment restano.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 17 */ inputs.AddInteger("Tip Blend", "Blend",
            "Blends the last segment (the tip) smoothly into the one before it: the surface starts tangent to that segment, with no crease, and curves to the tip section you give. The number is how many short pieces VSPAERO and the structure see: 0 = straight tip with a crease, 6 is usually enough. The surface needs at least two segments; a small Tip Chord gives a rounder tip.\n(Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto, senza spigolo, e curva fino alla sezione d'estremita data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta e piu tonda.)").Set(0);
        /* 18 */ inputs.AddNumber("LE Softness", "SoftLE",
            "With Tip Blend: how softly the leading edge bends at the tip. 0 = straight line to the tip section, with a corner where the tip begins; 1 = starts tangent to the segment before it, no corner; values between for a sharper bend. Seen from above: a change of dihedral still bends both edges.\n(Con Tip Blend: quanto e morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremita, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega piu decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi.)").Set(1.0);
        /* 19 */ inputs.AddNumber("TE Softness", "SoftTE",
            "The same for the trailing edge, on its own: 0 = straight line to the tip section, 1 = starts tangent to the segment before it.\n(Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremita, 1 = parte tangente al tratto prima.)").Set(1.0);

        /* 20 */ inputs.AddNumber("Root Station", "Yroot",
            "Where the real half wing begins, in metres from the root section: at the fairing or at the side of the fuselage. Further in there is no wing, only the spar stubs of Wing Joint. Karman Fairing ends here, on the first rib. It is measured on the 25% chord line: the rib is square to that line, so it leans with dihedral and sweep; in a Vertical Tail ribs stay parallel to the airflow. The aerodynamic calculation still uses the whole surface. 0 = from the root section. With Inboard Segment set it on the innermost one.\n(Dove comincia davvero la semiala, in metri dalla sezione di radice: al raccordo o al fianco della fusoliera. Piu all'interno l'ala non c'e, passano solo i monconi dei longheroni di Wing Joint. Karman Fairing finisce qui, sulla prima centina. Si misura sulla linea al 25% della corda: la centina e perpendicolare a quella linea, quindi inclinata con il diedro e la freccia; nella deriva le centine restano parallele alla corrente. Il calcolo aerodinamico usa sempre la superficie intera. 0 = dalla sezione di radice. Con Inboard Segment si imposta nel tratto piu interno.)").Set(0.0);
        /* 21 */ inputs.AddNumber("Skin Thickness", "tSk",
            "Thickness of the outer skin, resin or glass, in metres. The surface is the outside of the skin: ribs, spars and D-box stay under it. Wood Wing Structure, Wing Joint and Shear Flow all read it from here. 0 = the structure reaches the outer surface. With Inboard Segment set it on the innermost one.\n(Spessore della pelle esterna, resina o vetro, in metri. La superficie e l'esterno della pelle: centine, longheroni e D-box stanno sotto. Wood Wing Structure, Wing Joint e Shear Flow lo leggono tutti da qui. 0 = la struttura arriva alla superficie esterna. Con Inboard Segment si imposta nel tratto piu interno.)").Set(0.001);

        #endregion
    }

    /// <inheritdoc />
    protected sealed override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Wing Definition", "WDef", "Whole wing data, inboard segments included, for Wing, OpenVSP Export or the Inboard Segment of the next segment.\n(Dati dell'ala intera, tratti interni compresi, per Wing, OpenVSP Export o l'Inboard Segment del tratto successivo.)");
        /* 1 */ outputs.AddNumber("Area", "S", "Planform (projected) area of this segment in m2, both sides if symmetric.\n(Superficie in pianta di questo tratto in m2, entrambi i lati se simmetrica.)");
        /* 2 */ outputs.AddNumber("Projected Span", "B", "Projected span of this segment in metres, both sides if symmetric.\n(Apertura proiettata di questo tratto in metri, entrambi i lati se simmetrica.)");
        /* 3 */ outputs.AddNumber("Aspect Ratio", "AR", "b^2 / S of this segment.\n(Allungamento di questo tratto.)");
        /* 4 */ outputs.AddNumber("Mean Aerodynamic Chord", "MAC", "(1/S) integral of c^2 dy of this segment, in metres.\n(Corda media aerodinamica di questo tratto, in metri.)");
        /* 5 */ outputs.AddNumber("Taper Ratio", "TR", "Tip chord / root chord of this segment.\n(Rastremazione di questo tratto.)");
    }

    #endregion

    #region Superficie portante: dagli ingressi alla definizione

    /// <inheritdoc />
    protected sealed override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        accesso.GetItem(0, out string nome);
        bool conCordaRadice = accesso.GetItem(1, out double cordaRadice);
        accesso.GetItem(2, out Angle twistRadice);
        accesso.GetItem(3, out object datoProfiloRadice);
        if (!accesso.GetItemArray(4, out double[] aperture)) return;
        if (!accesso.GetItemArray(5, out double[] cordeEstremita)) return;
        accesso.GetItemArray(6, out Angle[] frecce);
        accesso.GetItemArray(7, out double[] posizioniFreccia);
        accesso.GetItemArray(8, out Angle[] diedri);
        accesso.GetItemArray(9, out Angle[] twistEstremita);
        object[] datiProfiliEstremita = accesso.GetTree(10, out Tree<object> alberoProfili) && alberoProfili is not null
            ? [.. alberoProfili.AllItems.Where(dato => dato is not null)]
            : [];
        accesso.GetItem(11, out double posizioneTwist);
        accesso.GetItem(12, out Point3d posizioneRhino);
        accesso.GetItem(13, out Angle incidenza);
        accesso.GetItem(14, out bool simmetrica);
        object[] datiMobili = accesso.GetTree(16, out Tree<object> alberoMobili) && alberoMobili is not null
            ? [.. alberoMobili.AllItems.Where(dato => dato is not null)]
            : [];

        accesso.GetItem(17, out int pezziRaccordo);
        if (!accesso.GetItem(18, out double morbidezzaEntrata)) morbidezzaEntrata = 1.0;
        if (!accesso.GetItem(19, out double morbidezzaUscita)) morbidezzaUscita = 1.0;

        /* Ala da proseguire: se collegata, qui si danno solo i tratti nuovi. */
        AlaConProfili? precedente = null;
        if (accesso.GetItem(15, out object attacco))
        {
            if (!AlaConProfili.Prova(attacco, out AlaConProfili collegata))
            {
                diagnostica.Errore("Inboard Segment", "L'ingresso non e una definizione d'ala: collega l'uscita di un'altra Wing Definition.");
                return;
            }
            precedente = collegata;
        }
        else if (Parameters.Input(15).Inputs.Count > 0)
        {
            diagnostica.Errore("Inboard Segment", "La Wing Definition collegata non da un risultato: guarda prima quella.");
            return;
        }
        else if (!conCordaRadice)
        {
            diagnostica.Errore("Root Chord", "Manca la corda di radice: scrivila, oppure collega Inboard Segment.");
            return;
        }
        if (PianoDiCoda && precedente is null && posizioneRhino == Point3d.Origin && Parameters.Input(12).Inputs.Count == 0)
            diagnostica.Avviso("Root LE Position", "Il piano di coda sta nell'origine, dove di solito comincia l'ala: scrivi in Root LE Position la distanza verso coda (seconda coordinata, in metri) e l'altezza (terza).");

        #endregion

        #region Profili delle sezioni

        /* Radice: quella dell'ala collegata, oppure l'ingresso Root Airfoil. */
        ProfiloAla? profiloRadice;
        if (precedente is not null)
            profiloRadice = precedente.Profili[^1];
        else if (!ProvaProfilo("Root Airfoil", datoProfiloRadice, diagnostica, out profiloRadice))
            return;

        ProfiloAla[] profiliEstremita = new ProfiloAla[datiProfiliEstremita.Length];
        for (int i = 0; i < datiProfiliEstremita.Length; i++)
            if (!ProvaProfilo("Tip Airfoil", datiProfiliEstremita[i], diagnostica, out profiliEstremita[i]!))
                return;

        #endregion

        #region Tratti e profilo d'estremita di ciascuno

        int numeroTratti = aperture.Length;

        /* Ogni lista deve avere un elemento per tratto, oppure uno solo che vale per tutti. */
        if (!ControllaLunghezza("Tip Chord", cordeEstremita, numeroTratti, diagnostica)
            || !ControllaLunghezza("Sweep", frecce, numeroTratti, diagnostica)
            || !ControllaLunghezza("Sweep Location", posizioniFreccia, numeroTratti, diagnostica)
            || !ControllaLunghezza("Dihedral", diedri, numeroTratti, diagnostica)
            || !ControllaLunghezza("Tip Twist", twistEstremita, numeroTratti, diagnostica))
            return;

        if (profiliEstremita.Length > 0 && !ControllaLunghezza("Tip Airfoil", profiliEstremita, numeroTratti, diagnostica))
            return;

        TrattoAla[] tratti = new TrattoAla[numeroTratti];
        ProfiloAla?[] profiliTratti = new ProfiloAla?[numeroTratti];
        ProfiloAla? profiloPrecedente = profiloRadice;

        for (int i = 0; i < numeroTratti; i++)
        {
            /* Senza Tip Airfoil ogni estremita tiene il profilo della sezione prima. */
            profiliTratti[i] = profiliEstremita.Length == 0 ? profiloPrecedente : Elemento(profiliEstremita, i);
            profiloPrecedente = profiliTratti[i];

            tratti[i] = new TrattoAla(
                aperture[i],
                Elemento(cordeEstremita, i),
                Elemento(frecce, i).Degrees,
                Elemento(posizioniFreccia, i),
                Elemento(diedri, i).Degrees,
                Elemento(twistEstremita, i).Degrees,
                profiliTratti[i]?.File);
        }

        #endregion

        #region Definizione della superficie e grandezze di pianta

        /* Il punto e gia in metri (regola: ingressi di lunghezza in metri), negli assi Rhino:
           non si divide per le unita del documento, cosi lo stesso file vale in m e in mm.
           Il disegno (Wing) lo riporta poi nelle unita del documento. */
        Point3d posizioneMetri = posizioneRhino;

        /* Proseguimento: stessa ala, con i tratti nuovi in coda (come aggiungere XSec in OpenVSP). */
        DefinizioneAla definizione = precedente is not null
            ? precedente.Definizione with { Tratti = [.. precedente.Definizione.Tratti, .. tratti] }
            : new(
                nome,
                cordaRadice,
                twistRadice.Degrees,
                profiloRadice?.File,
                posizioneTwist,
                tratti,
                TerneVelivolo.DaRhinoAVsp(posizioneMetri.AlDominio()),
                incidenza.Degrees,
                simmetrica,
                RotazioneXGradi) { CentineSullaCorrente = CentineSullaCorrente };

        #region Superfici mobili

        List<SuperficieMobile> mobili = [.. definizione.Mobili];
        foreach (object dato in datiMobili)
        {
            if (dato is not SuperficieMobile mobile)
            {
                diagnostica.Errore("Control Surfaces", "Serve l'uscita di Control Surface.");
                return;
            }
            mobili.Add(mobile);
        }
        definizione = definizione with { SuperficiMobili = mobili };

        accesso.GetItem(20, out double stazioneRadice);
        if (stazioneRadice < 0.0 || stazioneRadice >= definizione.Tratti.Sum(tratto => tratto.Apertura))
        {
            diagnostica.Errore("Root Station", "La stazione di radice va da 0 all'apertura della semiala.");
            return;
        }
        if (stazioneRadice > 0.0)
            definizione = definizione with { StazioneRadice = stazioneRadice };

        /* Una pelle sola per tutta la superficie: vale quella del tratto piu interno. */
        accesso.GetItem(21, out double pelle);
        if (precedente is null)
        {
            if (!(pelle is >= 0.0 and <= 0.02))
            {
                diagnostica.Errore("Skin Thickness", "Lo spessore della pelle si scrive in metri: va da 0 a 0,02. Un millimetro e 0,001.");
                return;
            }
            definizione = definizione with { SpessorePelle = pelle };
        }

        #endregion

        IReadOnlyList<string> problemi = definizione.Valida();
        if (problemi.Count > 0)
        {
            foreach (string problema in problemi)
                diagnostica.Errore("Ala non valida", problema);
            return;
        }

        /* Un profilo per sezione, come le XSec di OpenVSP: radice + uno per tratto. */
        IReadOnlyList<ProfiloAla?> profiliSezioni = precedente is not null
            ? [.. precedente.Profili, .. profiliTratti]
            : [profiloRadice, .. profiliTratti];

        #region Punta raccordata

        if (pezziRaccordo < 0 || pezziRaccordo > RaccordoEstremita.PezziMassimi)
        {
            diagnostica.Avviso("Tip Blend", $"Il numero di pezzi va da 0 a {RaccordoEstremita.PezziMassimi}.");
            pezziRaccordo = Math.Clamp(pezziRaccordo, 0, RaccordoEstremita.PezziMassimi);
        }
        foreach ((string nomeIngresso, double morbidezza) in new[] { ("LE Softness", morbidezzaEntrata), ("TE Softness", morbidezzaUscita) })
            if (!(morbidezza >= 0.0 && morbidezza <= 1.0))
                diagnostica.Avviso(nomeIngresso, "La morbidezza va da 0 a 1: uso il valore piu vicino.");
        morbidezzaEntrata = double.IsNaN(morbidezzaEntrata) ? 1.0 : Math.Clamp(morbidezzaEntrata, 0.0, 1.0);
        morbidezzaUscita = double.IsNaN(morbidezzaUscita) ? 1.0 : Math.Clamp(morbidezzaUscita, 0.0, 1.0);
        /* Due bordi dritti: e la punta a trapezio, un pezzo solo. */
        if (morbidezzaEntrata == 0.0 && morbidezzaUscita == 0.0)
            pezziRaccordo = 0;
        if (pezziRaccordo > 1 && definizione.Tratti.Count < 2)
            diagnostica.Avviso("Tip Blend", "La superficie ha un tratto solo: per una punta raccordata serve un secondo tratto, con un'altra definizione collegata a Inboard Segment o con due valori in Segment Span.");
        else if (pezziRaccordo > 1)
        {
            if (RaccordoEstremita.BordiIncrociati(definizione.Tratti, definizione.CordaRadice, definizione.TwistRadiceGradi, morbidezzaEntrata, morbidezzaUscita))
            {
                diagnostica.Errore("Tip Blend", "Dentro la punta il bordo d'entrata e quello d'uscita si incrociano. Avvicina LE Softness e TE Softness, oppure alza Tip Chord.");
                return;
            }

            definizione = definizione with { Tratti = RaccordoEstremita.Applica(definizione.Tratti, definizione.CordaRadice, definizione.TwistRadiceGradi, pezziRaccordo, morbidezzaEntrata, morbidezzaUscita) };

            /* Le sezioni dentro la punta tengono il profilo di quella da cui parte. */
            ProfiloAla? profiloInterno = profiliSezioni[^2];
            if (profiloInterno?.File != profiliSezioni[^1]?.File)
                diagnostica.Avviso("Tip Blend", "Il profilo d'estremita e diverso da quello prima: la superficie passa dall'uno all'altro lungo tutta la punta, VSPAERO nel solo ultimo pezzo.");
            profiliSezioni = [.. profiliSezioni.Take(profiliSezioni.Count - 1), .. Enumerable.Repeat(profiloInterno, pezziRaccordo - 1), profiliSezioni[^1]];

            problemi = definizione.Valida();
            if (problemi.Count > 0)
            {
                foreach (string problema in problemi)
                    diagnostica.Errore("Tip Blend", $"La punta raccordata non si puo costruire. {problema}");
                return;
            }
        }

        #endregion

        AlaConProfili ala = new(definizione, profiliSezioni);

        /* I numeri in uscita sono del solo tratto di questo componente: con Inboard Segment il tratto
           parte dall'estremita dell'ala collegata (sua corda, twist e profilo). Per l'ala intera
           li da Wing, che riceve la definizione completa. */
        DefinizioneAla tratto = precedente is null
            ? definizione
            : precedente.Definizione with
            {
                CordaRadice = precedente.Definizione.Corda(precedente.Definizione.NumeroSezioni - 1),
                TwistRadiceGradi = precedente.Definizione.TwistGradi(precedente.Definizione.NumeroSezioni - 1),
                ProfiloRadice = precedente.Definizione.Profilo(precedente.Definizione.NumeroSezioni - 1),
                Tratti = [.. definizione.Tratti.Skip(precedente.Definizione.Tratti.Count)],
            };

        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(tratto);

        accesso.SetItem(0, ala);
        accesso.SetItem(1, caratteristiche.Superficie);
        accesso.SetItem(2, caratteristiche.Apertura);
        accesso.SetItem(3, caratteristiche.Allungamento);
        accesso.SetItem(4, caratteristiche.CordaMediaAerodinamica);
        accesso.SetItem(5, caratteristiche.Rastremazione);

        #endregion
    }

    #endregion

    #region Controllo dei profili e delle liste con un valore per tratto

    /// <summary>
    /// Controlla che un dato arrivato su un ingresso di profilo sia un profilo (o niente).
    /// </summary>
    /// <remarks>
    /// Input: nome dell'ingresso, dato (anche null). Output: il profilo, null se non c'e;
    /// false con errore se e un'altra cosa (per esempio una curva collegata per sbaglio).
    /// </remarks>
    private static bool ProvaProfilo(string nomeIngresso, object? dato, IDiagnostica diagnostica, out ProfiloAla? profilo)
    {
        profilo = dato as ProfiloAla;
        if (dato is null || profilo is not null)
            return true;

        diagnostica.Errore(nomeIngresso, "Serve l'uscita Airfoil di Airfoil From File (file, curva e corda insieme).");
        return false;
    }

    /// <summary>
    /// Controlla che una lista abbia un elemento per tratto, oppure uno solo.
    /// </summary>
    /// <remarks>Input: nome dell'ingresso, lista, numero di tratti. Output: false con errore se non va.</remarks>
    private static bool ControllaLunghezza<T>(string nomeIngresso, T[] valori, int numeroTratti, IDiagnostica diagnostica)
    {
        if (valori.Length == 1 || valori.Length == numeroTratti)
            return true;

        diagnostica.Errore(nomeIngresso, $"Servono 1 oppure {numeroTratti} valori (uno per tratto); ne sono arrivati {valori.Length}.");
        return false;
    }

    /// <summary>Elemento della lista all'indice dato; con un solo elemento, quello vale per tutti.</summary>
    private static T Elemento<T>(T[] valori, int indice) => valori.Length == 1 ? valori[0] : valori[indice];

    #endregion
}
