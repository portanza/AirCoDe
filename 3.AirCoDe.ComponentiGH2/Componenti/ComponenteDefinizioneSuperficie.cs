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
/// tratti dopo l'estremita di quella; radice, posizione, calettamento, simmetria,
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
            "The Sweep angle says how much the wing leans backwards, and this number says on which line of the wing that angle is measured. It is written as a fraction of the chord: 0 is the leading edge, 0.25 is the line at a quarter of the chord, 1 is the trailing edge. The choice matters because, in a segment that narrows towards the tip, these lines do not have the same angle: with Sweep at 0, the value 0 puts the leading edge at right angles to the direction of flight, the value 1 does the same with the trailing edge. In such a segment a larger value moves the tip section backwards and a smaller one forwards, while span, chords and Sweep stay as written. If the chord does not change along the segment this input has no effect. The default is 0.25.\n(L'angolo Sweep dice quanto l'ala si inclina all'indietro; questo numero dice su quale linea dell'ala si misura quell'angolo. Si scrive come frazione della corda: 0 indica il bordo d'entrata, 0.25 la linea a un quarto della corda, 1 il bordo d'uscita. La scelta conta perche, in un tratto che si stringe verso la punta, queste linee non hanno lo stesso angolo: con Sweep a 0, il valore 0 mette il bordo d'entrata ad angolo retto con la direzione del volo, il valore 1 fa lo stesso con il bordo d'uscita. In un tratto cosi un valore piu grande sposta la sezione d'estremita all'indietro e uno piu piccolo in avanti, mentre apertura, corde e Sweep restano quelli scritti. Se la corda non cambia lungo il tratto questo ingresso non ha effetto. Di partenza vale 0.25.)", Access.Twig).Set(0.25);
        /* 8  */ inputs.AddAngle("Dihedral", "Dih",
            "Absolute dihedral of each segment, positive tip up.\n(Diedro assoluto di ogni tratto, positivo estremita in alto.)", Access.Twig).Set(Angle.Zero);
        /* 9  */ inputs.AddAngle("Tip Twist", "TwT",
            "This angle turns the section at the outer end of each segment, and serves to twist the wing, that is to make the angle of its sections change from the root to the tip. With a positive value the leading edge ends up higher than the trailing edge, with a negative one lower; on Vertical Tail a positive value puts it further to the left than the trailing edge. The angle is measured from the same zero as Root Twist and is not added to it: with 2 degrees at the root and 0 here, the wing loses 2 degrees from the root to the tip. Between one section and the next the surface passes gradually from one angle to the other. If the root and all the outer ends have the same value the wing is not twisted: to turn the whole wing there is Incidence. The value changes both the drawing and the aerodynamic calculation.\n(Questo angolo ruota la sezione all'estremita esterna di ogni tratto e serve a svergolare l'ala, cioe a far cambiare l'angolo delle sue sezioni dalla radice alla punta. Con un valore positivo il bordo d'entrata sta piu in alto del bordo d'uscita, con uno negativo piu in basso; su Vertical Tail un valore positivo lo porta piu a sinistra del bordo d'uscita. L'angolo si misura dallo stesso zero di Root Twist e non si aggiunge a quello: con 2 gradi alla radice e 0 qui, l'ala perde 2 gradi dalla radice alla punta. Fra una sezione e la successiva la superficie passa gradualmente da un angolo all'altro. Se la radice e tutte le estremita hanno lo stesso valore l'ala non si svergola: per ruotare l'ala intera si usa Incidence. Il valore cambia sia il disegno sia il calcolo aerodinamico.)",
            Access.Twig).Set(Angle.Zero);
        /* 10 */ inputs.AddGeneric("Tip Airfoil", "AfT",
            "Airfoil at the outer end of each segment (Airfoil From File, output Airfoil): 1 for all segments or one per segment. If empty, each tip keeps the airfoil of the section before it.\n(Profilo all'estremita di ogni tratto: 1 per tutti o uno per tratto. Se vuoto, ogni estremita tiene il profilo della sezione precedente.)",
            Access.Tree, Requirement.MayBeMissing);

        #endregion

        #region Ala intera

        /* 11 */ inputs.AddNumber("Twist Location", "TwLoc",
            "This number marks the point of the chord that stays still when Root Twist or Tip Twist turns a section. It is written as a fraction of the chord, from 0 to 1: 0 is the leading edge, 0.25 is a point at a quarter of the way to the trailing edge, 1 is the trailing edge. With 0 only the trailing edge moves, with 1 only the leading edge moves, and in between both move. One value holds for all the sections, and the default is 0.25. If Root Twist and Tip Twist are all 0 this input changes nothing. It does not concern Incidence, which always turns the whole wing about the leading edge of the root.\n(Questo numero indica il punto della corda che resta fermo quando Root Twist o Tip Twist ruotano una sezione. Si scrive come frazione della corda, da 0 a 1: 0 indica il bordo d'entrata, 0.25 un punto a un quarto della strada verso il bordo d'uscita, 1 il bordo d'uscita. Con 0 si muove solo il bordo d'uscita, con 1 solo il bordo d'entrata; nel mezzo si muovono tutti e due. Un solo valore vale per tutte le sezioni e di partenza si trova 0.25. Se Root Twist e Tip Twist sono tutti a 0 questo ingresso non cambia niente. Non riguarda Incidence, che ruota sempre l'ala intera attorno al bordo d'entrata della radice.)").Set(0.25);
        /* 12 */ inputs.AddPoint("Root LE Position", "Pos",
            "This point puts the whole surface in its place on the aircraft, because it says where the leading edge of the root section is, before Root Twist turns it. The three coordinates are always in metres, even if the Rhino document is in millimetres. The first coordinate measures the sideways distance from the plane of symmetry, negative towards the right wing, and it is 0 for a surface that starts in the middle; the second measures the distance towards the tail; the third measures the height, positive upwards. For example 0, 4, 0.5 puts the root 4 m behind the origin and half a metre higher: tail surfaces need a value, because at 0, 0, 0 they would sit where the wing usually begins. The surface moves as a whole and its shape does not change. With Inboard Segment connected this input is not used, because the position comes from that segment.\n(Questo punto mette tutta la superficie al suo posto sul velivolo, perche indica dove sta il bordo d'entrata della sezione di radice, prima che Root Twist la ruoti. Le tre coordinate sono sempre in metri, anche con un documento di Rhino in millimetri. La prima coordinata misura la distanza di lato dal piano di simmetria, negativa verso l'ala destra: vale 0 per una superficie che parte dal centro; la seconda misura la distanza verso la coda; la terza misura l'altezza, positiva verso l'alto. Per esempio 0, 4, 0.5 mette la radice 4 m dietro l'origine e mezzo metro piu in alto: ai piani di coda serve un valore, perche a 0, 0, 0 starebbero dove di solito comincia l'ala. La superficie si sposta tutta intera e la sua forma non cambia. Con Inboard Segment collegato questo ingresso non si usa, perche la posizione viene da quel tratto.)").Set(Point3d.Origin);
        /* 13 */ inputs.AddAngle("Incidence", "Inc",
            "Incidence of the whole wing about the root LE, positive nose up (OpenVSP Y Rotation).\n(Calettamento dell'ala attorno al LE di radice, positivo cabra.)").Set(Angle.Zero);
        /* 14 */ inputs.AddBoolean("Symmetric", "Sym",
            "Mirror the surface about the aircraft plane of symmetry (off for a single fin on the centreline).\n(Specchia la superficie rispetto al piano di simmetria del velivolo; spento per una deriva singola sul piano di simmetria.)").Set(SimmetricaPredefinita);
        /* 15 */ inputs.AddGeneric("Inboard Segment", "In",
            "This input continues a wing begun by another component of the same kind, so that a wing can be made of several pieces, each with its own component. The output Wing Definition of the piece nearer the root goes here: this component starts where that one ends, with the same chord, twist and airfoil, and adds its own segments further out. Name, Root Chord, Root Twist, Root Airfoil, Twist Location, Root LE Position, Incidence, Symmetric and Skin Thickness of this component are then ignored, because the first piece decides them. The output of the outermost piece holds the whole wing, and that is the one to connect to Wing and to OpenVSP Export. The input stays empty on the piece at the root, and also when all the segments are written as lists in a single component.\n(Questo ingresso prosegue un'ala cominciata da un altro componente dello stesso tipo, per fare un'ala in piu pezzi, ognuno con il suo componente. Qui va l'uscita Wing Definition del pezzo piu vicino alla radice: questo componente parte da dove finisce quello, con la stessa corda, lo stesso svergolamento e lo stesso profilo, poi aggiunge i suoi tratti verso l'esterno. Name, Root Chord, Root Twist, Root Airfoil, Twist Location, Root LE Position, Incidence, Symmetric e Skin Thickness di questo componente allora non contano, perche li decide il primo pezzo. L'uscita del pezzo piu esterno contiene l'ala intera: a Wing e a OpenVSP Export si collega quella. L'ingresso resta vuoto nel pezzo di radice e anche quando tutti i tratti si scrivono come liste in un componente solo.)",
            Access.Item, Requirement.MayBeMissing);
        /* 16 */ inputs.AddGeneric("Control Surfaces", "CS",
            "Optional: control surfaces (output of Control Surface) on this wing: ailerons, flaps, elevator, rudder. Positions are fractions of the whole half span, so connect them to the outermost segment; those of the Inboard Segment are kept.\n(Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto piu esterno; quelle dell'Inboard Segment restano.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 17 */ inputs.AddInteger("Tip Blend", "Blend",
            "This input rounds the tip of the wing: the last segment no longer joins the one before it with a corner, but continues it in a soft curve up to the last Tip Chord. With 0, the default, or 1 the tip stays straight, with the corner; any number from 2 to 20 turns the curve on, and the surface drawn in Rhino stays the same with all of them. The number only says into how many short straight pieces the curve is divided for VSPAERO and for the structure: more pieces follow the curve better but can slow the calculation down, and 6 is usually enough. At least two segments are needed, because the last one makes the tip. LE Softness and TE Softness decide how much the two edges bend, and a small last Tip Chord makes the tip rounder.\n(Questo ingresso arrotonda la punta dell'ala: l'ultimo tratto non si attacca piu a quello prima con uno spigolo, ma lo prosegue con una curva morbida fino all'ultima Tip Chord. Con 0, il valore di partenza, o con 1 la punta resta dritta, con lo spigolo; un numero da 2 a 20 accende la curva. La superficie disegnata in Rhino resta la stessa con tutti. Il numero dice solo in quanti pezzi corti e dritti si divide la curva per VSPAERO e per la struttura: piu pezzi la seguono meglio ma possono rallentare il calcolo: 6 di solito basta. Servono almeno due tratti, perche l'ultimo fa da punta. LE Softness e TE Softness decidono quanto si piegano i due bordi e con un'ultima Tip Chord piccola la punta viene piu tonda.)").Set(0);
        /* 18 */ inputs.AddNumber("LE Softness", "SoftLE",
            "With Tip Blend: how softly the leading edge bends at the tip. 0 = straight line to the tip section, with a corner where the tip begins; 1 = starts tangent to the segment before it, no corner; values between for a sharper bend. Seen from above: a change of dihedral still bends both edges.\n(Con Tip Blend: quanto e morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremita, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega piu decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi.)").Set(1.0);
        /* 19 */ inputs.AddNumber("TE Softness", "SoftTE",
            "The same for the trailing edge, on its own: 0 = straight line to the tip section, 1 = starts tangent to the segment before it.\n(Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremita, 1 = parte tangente al tratto prima.)").Set(1.0);

        /* 20 */ inputs.AddNumber("Root Station", "Yroot",
            "The drawn wing goes on inside the fuselage, because the aerodynamic calculation and Karman Fairing need that part, but on the aircraft the half wing begins further out: at the side of the fuselage, or at the end of the fairing that joins the two smoothly. This number measures the distance between the root section and that place, in metres, along the span, on the line at a quarter of the chord; with several definitions joined by Inboard Segment it is written in the one at the root. At that place the wing is cut for the output Half Wings of Wing, the structure begins with the first rib, and the fairing made by Karman Fairing ends. A larger value moves all this outwards; with 0, the default, the half wing begins at the root section. If the value is not enough for the fairing, a warning of Karman Fairing says by how much to raise it. The aerodynamic calculation does not change, because it always uses the whole surface.\n(L'ala disegnata prosegue dentro la fusoliera, perche quella parte serve al calcolo aerodinamico e a Karman Fairing, ma sul velivolo la semiala comincia piu in fuori: al fianco della fusoliera, oppure alla fine del raccordo che le unisce in modo morbido. Questo numero misura la distanza fra la sezione di radice e quel punto, in metri, lungo l'apertura, sulla linea a un quarto della corda; con piu definizioni unite da Inboard Segment si scrive in quella di radice. In quel punto l'ala si taglia per l'uscita Half Wings di Wing, la struttura comincia con la prima centina e finisce il raccordo fatto da Karman Fairing. Un valore piu grande sposta tutto questo verso l'esterno; con 0, il valore di partenza, la semiala comincia dalla sezione di radice. Se il valore non basta per il raccordo, un avviso di Karman Fairing dice di quanto va aumentato. Il calcolo aerodinamico non cambia, perche usa sempre la superficie intera.)").Set(0.0);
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
