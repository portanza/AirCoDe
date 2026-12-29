using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Colloca i profili sulle sezioni dell'ala: i dati vengono da Wing Definition, le curve
/// da Airfoil From File. Le superfici di dettaglio si costruiscono a valle (loft, raccordi).
/// </summary>
/// <remarks>
/// Input: definizione dell'ala con il profilo di ogni sezione (o profili sostitutivi), superficie si/no.
/// Output: profili collocati (semiala destra e sinistra), piani di sezione, corde; profili e
/// corde di radice ed estremita; bordi d'entrata e d'uscita, linea dei fuochi (c/4);
/// superfici; corda media aerodinamica collocata e fuoco stimato; dati dell'ala in metri
/// (S, b, AR, rastremazione, MAC, sua stazione, X del fuoco, superficie bagnata). Gli algoritmi stanno in
/// <see cref="CalcolatoreSezioniAla"/> (dove vanno le sezioni) e <see cref="CostruttoreAla"/>
/// (come ci si portano le curve): qui c'e solo il cablaggio.
/// </remarks>
[IoId("6d1c0f7a-2b8e-4c55-9e0d-8a4b1f3c7e21")]
public sealed class Wing_Component : ComponenteAirCoDe
{
    #region Identita del componente

    public Wing_Component()
        : base(
            "Wing",
            "This component draws a wing or a tail surface in Rhino, from the numbers of Wing Definition, Horizontal Tail or Vertical Tail. It puts each airfoil in its place, with its chord and its twist; with Build Surface on, it also builds the surface between one section and the next, and cuts and turns the control surfaces. The output Surfaces reaches the root section, usually inside the fuselage, and serves Karman Fairing; the output Half Wings begins at Root Station, as on the real aircraft, and serves for the finished drawing. The moving parts come out separately, in Control Surfaces. The component also gives the main measures, such as area, span and mean chord. Lift and drag are not calculated here: the VSPAERO components do it, and they start from the definition, not from this drawing.\n(Questo componente disegna in Rhino un'ala o un piano di coda, a partire dai numeri di Wing Definition, Horizontal Tail o Vertical Tail. Mette ogni profilo al suo posto, con la sua corda e il suo svergolamento; con Build Surface acceso costruisce anche la superficie fra una sezione e la successiva, poi taglia e ruota le superfici mobili. L'uscita Surfaces arriva fino alla sezione di radice, di solito dentro la fusoliera: serve a Karman Fairing; l'uscita Half Wings comincia da Root Station, come sul velivolo vero: serve per il disegno finito. Le parti che si muovono escono a parte, in Control Surfaces. Il componente fornisce anche le misure principali, come area, apertura e corda media. Portanza e resistenza non si calcolano qui: lo fanno i componenti VSPAERO, che partono dalla definizione e non da questo disegno.)",
            "Draw")
    {
        // La costruzione e deterministica e non tocca stato condiviso.
        Threading = ThreadingState.MultiThreaded;
    }

    public Wing_Component(IReader lettore) : base(lettore)
    {
        Threading = ThreadingState.MultiThreaded;
    }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition (with the airfoil of each section) or OpenVSP Import.\n(Dati dell'ala da Wing Definition, con il profilo di ogni sezione, o da OpenVSP Import.)");
        /* 1 */ inputs.AddGeneric("Airfoils", "Af",
            "Optional: airfoils (Airfoil From File, output Airfoil) that replace those of the definition, 1 for all sections or one per section. Needed after OpenVSP Import, which brings no curves.\n(Facoltativo: profili che sostituiscono quelli della definizione, 1 per tutte le sezioni o uno per sezione. Servono dopo OpenVSP Import, che non porta curve.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 2 */ inputs.AddBoolean("Build Surface", "Srf",
            "Build a straight (ruled) loft between the sections, as OpenVSP does between its cross sections.\n(Costruisce un loft rigato fra le sezioni, come OpenVSP fra le sue sezioni.)").Set(true);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        #region Sezioni

        /* 0 */ outputs.AddCurve("Sections", "Sec", "Airfoil curves placed on the right wing sections, root to tip.\n(Profili collocati sulle sezioni della semiala destra, dalla radice.)", Access.Twig);
        /* 1 */ outputs.AddCurve("Mirrored Sections", "SecM", "Same sections on the left wing; empty if not symmetric.\n(Le stesse sezioni sulla semiala sinistra; vuoto se non simmetrica.)", Access.Twig);
        /* 2 */ outputs.AddPlane("Section Planes", "Pln", "Section planes: origin at LE, X along the chord, Y towards the upper surface.\n(Piani di sezione: origine nel LE, X lungo la corda, Y verso l'estradosso.)", Access.Twig);
        /* 3 */ outputs.AddLine("Chords", "C", "Chord line of each section, LE to TE.\n(Corda di ogni sezione, dal LE al TE.)", Access.Twig);
        /* 4 */ outputs.AddCurve("Root Airfoil", "RAf", "Airfoil placed at the root section.\n(Profilo collocato sulla sezione di radice.)");
        /* 5 */ outputs.AddCurve("Tip Airfoil", "TAf", "Airfoil placed at the tip section of the right wing.\n(Profilo collocato sulla sezione di estremita della semiala destra.)");
        /* 6 */ outputs.AddLine("Root Chord", "Cr", "Root chord line, LE to TE.\n(Corda di radice, dal LE al TE.)");
        /* 7 */ outputs.AddLine("Tip Chord", "Ct", "Tip chord line of the right wing, LE to TE.\n(Corda di estremita della semiala destra, dal LE al TE.)");

        #endregion

        #region Linee in apertura e superfici

        /* 8  */ outputs.AddCurve("Leading Edge", "LE", "Leading edge of the right wing (straight on each segment).\n(Bordo d'entrata della semiala destra.)");
        /* 9  */ outputs.AddCurve("Trailing Edge", "TE", "Trailing edge of the right wing.\n(Bordo d'uscita della semiala destra.)");
        /* 10 */ outputs.AddCurve("Quarter Chord Line", "C/4",
            "Line of the section aerodynamic centres, at 25% of each chord (thin airfoil theory, subsonic).\n(Linea dei fuochi dei profili, al 25% di ogni corda: teoria dei profili sottili, subsonico.)");
        /* 11 */ outputs.AddSurface("Surfaces", "Srf", "Ruled loft between the sections, closed at the ends: one solid per half wing, if Build Surface is on.\n(Loft rigato fra le sezioni, chiuso alle estremita: un solido per semiala, con Build Surface attivo.)", Access.Twig);

        #endregion

        #region Corda media e centro aerodinamico

        /* 12 */ outputs.AddLine("MAC Line", "MACl",
            "Mean aerodynamic chord placed on the right wing, LE to TE (Raymer 4.3).\n(Corda media aerodinamica collocata sulla semiala destra, dal LE al TE.)");
        /* 13 */ outputs.AddPoint("Aerodynamic Centre", "AC",
            "Estimated wing aerodynamic centre: 25% of the MAC, on the plane of symmetry if symmetric. Subsonic estimate, no fuselage; not the centre of pressure, which needs CL and Cm (VSPAERO).\n(Fuoco dell'ala stimato: 25% della MAC, sul piano di simmetria se simmetrica. Stima subsonica senza fusoliera; non e il centro di pressione, che richiede CL e Cm.)");

        #endregion

        #region Dati dell'ala (metri)

        /* 14 */ outputs.AddNumber("Area", "S", "Planform (projected) area in m2, whole wing if symmetric.\n(Superficie in pianta in m2, ala intera se simmetrica.)");
        /* 15 */ outputs.AddNumber("Projected Span", "B", "Projected span in metres, whole wing if symmetric.\n(Apertura proiettata in metri, ala intera se simmetrica.)");
        /* 16 */ outputs.AddNumber("Aspect Ratio", "AR", "b^2 / S.\n(Allungamento.)");
        /* 17 */ outputs.AddNumber("Taper Ratio", "TR", "Tip chord / root chord.\n(Rastremazione.)");
        /* 18 */ outputs.AddNumber("MAC", "MAC", "Mean aerodynamic chord length in metres.\n(Lunghezza della corda media aerodinamica, in metri.)");
        /* 19 */ outputs.AddNumber("MAC Station", "Ymac", "Spanwise distance of the MAC from the root, in plan, in metres.\n(Distanza in pianta della MAC dalla radice, in metri.)");
        /* 20 */ outputs.AddNumber("AC Location", "Xac",
            "Aerodynamic centre X in metres, OpenVSP axes (from the datum, positive aft).\n(X del fuoco in metri, assi OpenVSP: dal datum, positivo verso coda.)");
        /* 21 */ outputs.AddNumber("Wetted Area", "Swet", "Area of the outer skin in m2 (upper and lower side; no end faces, no hinge cuts, no fuselage cut-out); empty without surfaces.\n(Area della pelle esterna in m2, dorso e ventre; senza le facce di radice ed estremita e i tagli di cerniera, senza togliere la fusoliera; vuota senza superfici.)");

        #endregion

        #region Superfici mobili

        /* 22 */ outputs.AddSurface("Control Surfaces", "CSrf",
            "Moving parts of the control surfaces (Control Surfaces of the definition), cut from Surfaces and turned by their deflection; one per half wing. Empty without control surfaces or with Build Surface off.\n(Parti mobili delle superfici mobili, tagliate da Surfaces e ruotate della loro deflessione; una per semiala.)",
            Access.Twig);
        /* 23 */ outputs.AddLine("Hinge Lines", "Hng",
            "Hinge line of each control surface, inboard to outboard, one per half wing.\n(Cerniera di ogni superficie mobile, dall'interno all'esterno, una per semiala.)",
            Access.Twig);

        #endregion

        /* 24 */ outputs.AddSurface("Half Wings", "Half",
            "The half wings as they are in the aircraft: from Root Station of the definition to the tip, cut on the plane of the first rib, closed solids. For drawing, Bake and the structure. Surfaces goes on to the root section, as the aerodynamic calculation, Karman Fairing and Aircraft Solids need.\n(Le semiali come sono nel velivolo: da Root Station della definizione all'estremita, tagliate sul piano della prima centina, solidi chiusi. Per il disegno, il Bake e la struttura. Surfaces continua fino alla sezione di radice, come serve al calcolo aerodinamico, a Karman Fairing e ad Aircraft Solids.)",
            Access.Twig);
    }

    #endregion

    #region Costruzione dell'ala e scrittura delle uscite

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out object dato)) return;
        if (!AlaConProfili.Prova(dato, out AlaConProfili alaConProfili))
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition o OpenVSP Import.");
            return;
        }

        DefinizioneAla ala = alaConProfili.Definizione;
        object[] sostituti = accesso.GetTree(1, out Tree<object> alberoProfili) && alberoProfili is not null
            ? [.. alberoProfili.AllItems.Where(elemento => elemento is not null)]
            : [];
        accesso.GetItem(2, out bool costruisciSuperficie);

        if (!alaConProfili.ProvaProfiliSezioni(sostituti, diagnostica, out ProfiloAla[] profiliSezioni))
            return;

        accesso.GetTolerance(out double tolleranza, out _);

        /*
         * Unita: la definizione e in metri, le curve arrivano nelle unita del documento.
         * CostruttoreAla porta tutto in metri e costruisce; il risultato si riporta nel documento.
         */
        RisultatoAla? risultatoMetri = CostruttoreAla.CostruisciInMetri(
            alaConProfili, profiliSezioni, costruisciSuperficie, tolleranza, diagnostica, out IReadOnlyList<SezioneAla> sezioni);

        if (risultatoMetri is null)
            return;

        /* Area bagnata: la pelle dell'ala intera, prima dei tagli e delle facce di chiusura, che l'aria non tocca. */
        double areaPelle = risultatoMetri.Superfici.Sum(superficie => superficie.GetArea());

        /* Superfici mobili: si tagliano in metri, come il resto della costruzione. */
        IReadOnlyList<SuperficieMobileCostruita> mobiliCostruite = [];
        if (ala.Mobili.Count > 0 && risultatoMetri.Superfici.Count > 0)
        {
            AlaConSuperficiMobili? tagliata = CostruttoreSuperficiMobili.Costruisci(
                ala, risultatoMetri, tolleranza / UnitaDocumento.UnMetro(), diagnostica);
            /* Se il taglio non riesce l'errore e gia segnalato: si esce con la superficie intera, non con niente. */
            if (tagliata is not null)
            {
                risultatoMetri = risultatoMetri with { Superfici = tagliata.Fissa };
                mobiliCostruite = tagliata.Mobili;
            }
        }

        /* Ogni superficie esce come polisuperficie chiusa, cosi il bake da un solido (con le superfici mobili lo e gia). */
        List<Brep> solidi = [];
        foreach (Brep superficie in risultatoMetri.Superfici)
        {
            Brep? solido = CostruttoreSuperficiMobili.Solido(superficie, tolleranza / UnitaDocumento.UnMetro());
            if (solido is null)
                diagnostica.Avviso("Surfaces", "La superficie dell'ala non si chiude in un solido: servono profili chiusi e piani. Metti TE Close = Line in Airfoil From File.");
            solidi.Add(solido ?? superficie);
        }
        risultatoMetri = risultatoMetri with { Superfici = solidi };
        IReadOnlyList<Brep>? semiali = SemialaVera.Taglia(ala, risultatoMetri, solidi, tolleranza / UnitaDocumento.UnMetro());
        if (semiali is null)
            diagnostica.Avviso("Root Station", "Le semiali non si tagliano alla stazione di radice: Half Wings esce intera. Sposta di poco Root Station.");

        RisultatoAla risultato = CostruttoreAla.Trasforma(risultatoMetri, UnitaDocumento.DaMetri());
        Transform inDocumento = UnitaDocumento.DaMetri();
        Brep[] partiMobili = [.. mobiliCostruite.Select(mobile => mobile.Parte.CopiaTrasformata(inDocumento))];
        Line[] cerniere = [.. mobiliCostruite.Select(mobile =>
        {
            Line cerniera = mobile.Cerniera;
            cerniera.Transform(inDocumento);
            return cerniera;
        })];
        MetaData[] metadatiMobili = [.. mobiliCostruite.Select(mobile => DatiAggiuntivi.Da(
            ("nome", mobile.Mobile.Nome),
            ("tipo", mobile.Mobile.Tipo.ToString()),
            ("semiala", mobile.Destra ? "destra" : "sinistra"),
            ("deflessione", mobile.DeflessioneGradi)))];

        // Ogni sezione porta con se i propri dati: si leggono dalla geometria senza ricablare liste.
        MetaData[] metadatiSezioni =
        [
            .. sezioni.Select(sezione => DatiAggiuntivi.Da(
                ("sezione", sezione.Indice),
                ("corda", sezione.Corda),
                ("twist", sezione.TwistGradi),
                ("profilo", sezione.Profilo)))
        ];

        int ultima = risultato.ProfiliDestra.Count - 1;

        accesso.SetTwig(0, [.. risultato.ProfiliDestra], metadatiSezioni, null);
        accesso.SetTwig(1, [.. risultato.ProfiliSinistra], risultato.ProfiliSinistra.Count == 0 ? [] : metadatiSezioni, null);
        accesso.SetTwig(2, [.. risultato.PianiSezione], metadatiSezioni, null);
        accesso.SetTwig(3, [.. risultato.Corde], metadatiSezioni, null);
        accesso.SetItem(4, risultato.ProfiliDestra[0], metadatiSezioni[0]);
        accesso.SetItem(5, risultato.ProfiliDestra[ultima], metadatiSezioni[ultima]);
        accesso.SetItem(6, risultato.Corde[0], metadatiSezioni[0]);
        accesso.SetItem(7, risultato.Corde[ultima], metadatiSezioni[ultima]);

        accesso.SetItem(8, risultato.BordoEntrata);
        accesso.SetItem(9, risultato.BordoUscita);
        accesso.SetItem(10, risultato.LineaQuartiCorda);
        /* Con la superficie viaggia la sua radice: Karman Fairing finisce sul piano della prima centina. */
        accesso.SetTwig(11, [.. risultato.Superfici], [.. solidi.Select(solido => MetadatiRadice.Da(ala, risultatoMetri, solido))], null);
        accesso.SetTwig(22, partiMobili, metadatiMobili, null);
        accesso.SetTwig(24, [.. (semiali ?? solidi).Select(semiala => semiala.CopiaTrasformata(inDocumento))], null, null);
        accesso.SetTwig(23, cerniere, metadatiMobili, null);

        #region Corda media, fuoco e dati

        /* Calcolati nel dominio (metri, terna OpenVSP), portati in Rhino solo per disegnarli. */
        CordaMediaAerodinamica cordaMedia = CordaMediaAerodinamica.Calcola(sezioni, ala.AsseApertura);
        Aeronautica.Geometria.Punto3D fuocoVsp = cordaMedia.CentroAerodinamico(ala.Simmetrica);
        Transform daMetri = UnitaDocumento.DaMetri();

        Line lineaCordaMedia = CostruttoreAla.LineaCordaMedia(cordaMedia);
        lineaCordaMedia.Transform(daMetri);
        Point3d fuoco = CostruttoreAla.PuntoRhino(fuocoVsp);
        fuoco.Transform(daMetri);

        CaratteristicheAla caratteristiche = CaratteristicheAla.Calcola(ala);

        accesso.SetItem(12, lineaCordaMedia);
        accesso.SetItem(13, fuoco);
        accesso.SetItem(14, caratteristiche.Superficie);
        accesso.SetItem(15, caratteristiche.Apertura);
        accesso.SetItem(16, caratteristiche.Allungamento);
        accesso.SetItem(17, caratteristiche.Rastremazione);
        accesso.SetItem(18, cordaMedia.Lunghezza);
        accesso.SetItem(19, cordaMedia.StazioneApertura);
        accesso.SetItem(20, fuocoVsp.X);

        if (risultato.Superfici.Count > 0)
            accesso.SetItem(21, areaPelle);

        #endregion
    }

    #endregion
}
