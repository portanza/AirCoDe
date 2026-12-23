using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Struttura in legno di una superficie portante (ala, stabilizzatore, deriva): centine, longheroni,
/// rivestimenti, con massa e baricentro di ogni pezzo e i controlli di gioco. Un componente per superficie.
/// </summary>
/// <remarks>
/// Input: Wing Definition (la stessa di Wing), campate per tratto oppure numero di centine, spessore e materiale delle
/// centine, longheroni (Spar), rivestimenti (Skin), gioco minimo.
/// Output: solidi e superfici con i metadati di massa, gli elementi di massa (per il futuro calcolo del CG),
/// i controlli di gioco. Gli algoritmi sono in <see cref="CostruttoreStrutturaLegno"/>:
/// qui c'e solo il cablaggio. E il primo tipo di struttura; gli altri (composito) avranno
/// un componente loro con gli stessi ingressi principali.
/// </remarks>
[IoId("4f0bca44-de36-44a7-8b5d-047bc36ed433")]
public sealed class WoodWingStructure_Component : ComponenteAirCoDe
{
    #region Costruttori e icona del componente

    public WoodWingStructure_Component()
        : base(
            "Wood Wing Structure",
            "Builds the wooden structure (ribs, spars, skins) of a wing, a horizontal tail or a fin, with mass and CG of every part. One component per surface.\n(Costruisce la struttura in legno di un'ala, di uno stabilizzatore o di una deriva, con massa e baricentro di ogni pezzo. Un componente per superficie.)",
            "Structure")
    {
    }

    public WoodWingStructure_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ala.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Wing data from Wing Definition, Horizontal Tail or Vertical Tail (with the airfoil of each section), the same that goes to Wing.\n(Dati della superficie da Wing Definition, Horizontal Tail o Vertical Tail, con il profilo di ogni sezione: gli stessi che vanno a Wing.)");
        /* 1 */ inputs.AddInteger("Bays per Segment", "Bays",
            "Rib bays (spaces between ribs) in each wing segment: 1 value for all, or one per segment.\n(Campate fra le centine in ogni tratto: 1 valore per tutti, o uno per tratto.)",
            Access.Twig).Set(4);
        /* 2 */ inputs.AddNumber("Rib Thickness", "tRib",
            "Rib thickness in metres.\n(Spessore delle centine in metri.)").Set(0.003);
        /* 3 */ inputs.AddGeneric("Rib Material", "MatRib", "Rib material from the Material component.\n(Materiale delle centine.)");
        /* 4 */ inputs.AddGeneric("Spars", "Spars",
            "Spars from the Spar component.\n(Longheroni dal componente Spar.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 5 */ inputs.AddGeneric("Skins", "Skins",
            "Skins from the Skin component.\n(Rivestimenti dal componente Skin.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 6 */ inputs.AddNumber("Min Clearance", "Clr",
            "Minimum material left between a spar and the airfoil, in metres; below it the check gives Warning.\n(Materiale minimo fra longherone e profilo, in metri; sotto si ha un Warning.)").Set(0.0);
        /* 7 */ inputs.AddInteger("Rib Count", "NRib",
            "Optional: ribs in each half wing (in the whole wing if it is not symmetric), root and tip included. They are shared among the segments to keep the bays as even as possible, with a rib on every wing section, and Bays per Segment is ignored.\n(Facoltativo: centine di ogni semiala, o di tutta l'ala se non e simmetrica, radice ed estremita comprese. Si ripartiscono fra i tratti con campate il piu possibile uguali, una centina su ogni sezione dell'ala, e Bays per Segment non si usa.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Ribs", "Ribs", "Rib solids with spar slots; mass and CG in the metadata. Behind a hinge the ribs are cut and turn with the control surface.\n(Centine con le asole dei longheroni; massa e baricentro nei metadati. Dietro una cerniera le centine sono tagliate e ruotano con la superficie mobile.)", Access.Twig);
        /* 1 */ outputs.AddSurface("Spars", "Spars", "Spar solids, one per wing segment; for I, C, T and Box one per cap and per web.\n(Longheroni, un solido per tratto; per I, C, T e cassone uno per soletta e per anima.)", Access.Twig);
        /* 2 */ outputs.AddSurface("Skins", "Skins", "Skin surfaces.\n(Superfici dei rivestimenti.)", Access.Twig);
        /* 3 */ outputs.AddGeneric("Elements", "El",
            "Mass and CG of every part, for the aircraft CG.\n(Massa e baricentro di ogni pezzo, per il baricentro del velivolo.)", Access.Twig);
        /* 4 */ outputs.AddText("Clearances", "Clr",
            "Spar to airfoil clearance at every rib: top, bottom, Ok / Warning / Error.\n(Gioco fra longherone e profilo su ogni centina.)", Access.Twig);
    }

    #endregion

    #region Costruzione della struttura in legno

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        if (!accesso.GetItem(0, out object datoAla)) return;
        if (!AlaConProfili.Prova(datoAla, out AlaConProfili alaConProfili))
        {
            diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition.");
            return;
        }

        if (!accesso.GetItemArray(1, out int[] campate)) return;
        if (!accesso.GetItem(2, out double spessoreCentine)) return;
        if (!accesso.GetItem(3, out object datoMateriale)) return;
        accesso.GetItem(6, out double giocoMinimo);
        int? numeroCentine = accesso.GetItem(7, out int centineLette) ? centineLette : null;

        if (datoMateriale is not Materiale materialeCentine)
        {
            diagnostica.Errore("Rib Material", "Collega l'uscita del componente Material.");
            return;
        }

        if (!(spessoreCentine > 0.0))
        {
            diagnostica.Errore("Rib Thickness", "Lo spessore delle centine deve essere positivo.");
            return;
        }

        List<Longherone> longheroni = Elementi<Longherone>(accesso, 4, "Spars", "Spar", diagnostica, out bool longheroniValidi);
        List<Rivestimento> rivestimenti = Elementi<Rivestimento>(accesso, 5, "Skins", "Skin", diagnostica, out bool rivestimentiValidi);
        if (!longheroniValidi || !rivestimentiValidi) return;

        /* I tratti del progettista: una punta raccordata conta uno. Le posizioni dei longheroni si danno su quelle sezioni. */
        IReadOnlyList<TrattoAla> trattiAla = alaConProfili.Definizione.Tratti;
        IReadOnlyList<(int Primo, int Numero)> gruppi = RaccordoEstremita.Gruppi(trattiAla);
        int numeroSezioni = gruppi.Count + 1;
        IReadOnlyList<string> problemi = [.. longheroni.SelectMany(longherone => longherone.Valida(numeroSezioni))];
        if (problemi.Count > 0)
        {
            diagnostica.Errore("Spars", string.Join("\n", problemi));
            return;
        }
        longheroni = [.. longheroni.Select(longherone => longherone with { PosizioniCorda = RaccordoEstremita.PerSezione(trattiAla, longherone.PosizioniCorda) })];

        #endregion

        #region Ala e struttura in metri

        /* Una superficie ruotata (la deriva) si costruisce distesa e si rialza alla fine, attorno alla sua
           radice. L'asse X di OpenVSP e l'asse Y di Rhino, con lo stesso verso. */
        Transform? inPosizione = null;
        if (alaConProfili.Definizione.RotazioneXGradi is var rotazione and not 0.0)
        {
            inPosizione = Transform.Rotation(rotazione * Math.PI / 180.0, Vector3d.YAxis, CostruttoreAla.PuntoRhino(alaConProfili.Definizione.PosizioneRadice));
            alaConProfili = alaConProfili with { Definizione = alaConProfili.Definizione with { RotazioneXGradi = 0.0 } };
        }

        if (!alaConProfili.ProvaProfiliSezioni([], diagnostica, out ProfiloAla[] profili))
            return;

        accesso.GetTolerance(out double tolleranza, out _);
        double unMetro = UnitaDocumento.UnMetro();

        RisultatoAla? alaMetri = CostruttoreAla.CostruisciInMetri(alaConProfili, profili, true, tolleranza, diagnostica, out IReadOnlyList<SezioneAla> sezioni);
        if (alaMetri is null) return;

        RisultatoStruttura? struttura = CostruttoreStrutturaLegno.Costruisci(
            alaMetri,
            [.. sezioni.Select(sezione => sezione.Corda)],
            new ParametriCentine(campate, spessoreCentine, materialeCentine, numeroCentine),
            longheroni,
            rivestimenti,
            giocoMinimo,
            alaConProfili.Definizione.Simmetrica,
            tolleranza / unMetro,
            diagnostica,
            inPosizione,
            CostruttoreSuperficiMobili.Divisori(alaConProfili.Definizione, alaMetri, tolleranza / unMetro, diagnostica),
            gruppi);

        if (struttura is null) return;

        CostruttoreSuperficiMobili.ControllaLongheroni(alaConProfili.Definizione, alaMetri, longheroni, diagnostica);

        #endregion

        #region Uscite

        Transform daMetri = UnitaDocumento.DaMetri();
        PezziInUscita.Scrivi(accesso, 0, struttura.Centine, daMetri);
        PezziInUscita.Scrivi(accesso, 1, struttura.Longheroni, daMetri);
        PezziInUscita.Scrivi(accesso, 2, struttura.Rivestimenti, daMetri);

        ElementoMassa[] elementi = [.. struttura.Centine.Concat(struttura.Longheroni).Concat(struttura.Rivestimenti).Select(pezzo => pezzo.Dati)];
        accesso.SetTwig(3, elementi);
        accesso.SetTwig(4, [.. struttura.Giochi.Select(gioco => gioco.ToString())]);

        int errori = struttura.Giochi.Count(gioco => gioco.Esito == EsitoGioco.Error);
        int avvisi = struttura.Giochi.Count(gioco => gioco.Esito == EsitoGioco.Warning);
        if (errori > 0)
            diagnostica.Avviso("Longherone fuori dal profilo", $"{errori} controlli di gioco in Error: il longherone esce dal profilo. Vedi l'uscita Clearances.");
        else if (avvisi > 0)
            diagnostica.Avviso("Gioco sotto il minimo", $"{avvisi} controlli di gioco sotto Min Clearance. Vedi l'uscita Clearances.");

        #endregion
    }

    #endregion

    #region Lettura di longheroni e rivestimenti

    /// <summary>
    /// Legge da un ingresso ad albero gli oggetti di un tipo (longheroni o rivestimenti).
    /// </summary>
    /// <remarks>
    /// Output: la lista (vuota se l'ingresso non e collegato); valido = false con errore se
    /// arriva un oggetto di un altro tipo.
    /// </remarks>
    private static List<T> Elementi<T>(IDataAccess accesso, int indice, string ingresso, string componente, IDiagnostica diagnostica, out bool valido)
    {
        valido = true;
        if (!accesso.GetTree(indice, out Tree<object> albero) || albero is null)
            return [];

        object[] oggetti = [.. albero.AllItems.Where(oggetto => oggetto is not null)];
        if (oggetti.Any(oggetto => oggetto is not T))
        {
            diagnostica.Errore(ingresso, $"Collega le uscite del componente {componente}.");
            valido = false;
            return [];
        }

        return [.. oggetti.Cast<T>()];
    }

    #endregion
}
