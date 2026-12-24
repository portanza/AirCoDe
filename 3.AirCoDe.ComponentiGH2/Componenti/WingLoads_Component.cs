using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Diagrammi;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Ali;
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
/// Carichi sull'ala: vettori di carico aerodinamici e di massa, e i diagrammi di taglio, momento flettente e torcente.
/// </summary>
/// <remarks>
/// Input: Strip Loads di VSPAERO Span Load, la superficie da studiare, le masse della sua struttura, fattore di carico e coefficiente di
/// sicurezza. Output: sollecitazioni per Shear Flow, frecce dei carichi, valori per stazione, sintesi.
/// Il calcolo sta in <see cref="CalcolatoreSollecitazioni"/>, i diagrammi in <see cref="DiagrammiStruttura"/>: qui c'e solo il cablaggio.
/// </remarks>
[IoId("b2f0c4a7-6d31-4e58-9a72-1c85e3d7f604")]
public sealed class WingLoads_Component : ComponenteConDiagrammi
{
    #region Nome, descrizione e icona del componente

    private const int IngressoCarichi = 0, IngressoAla = 1, IngressoMasse = 2, IngressoFattore = 3, IngressoSicurezza = 4, IngressoStazioni = 5, IngressoScala = 6, IngressoEtichette = 7;

    public WingLoads_Component()
        : base(
            "Wing Loads",
            "Load vectors on a wing and what they do to it: shear T2, bending moment M1 and torsion Mt along the span, from the VSPAERO strips and the mass of the structure. Double-click to open the diagrams in a window.\n(Vettori di carico su un'ala e il loro effetto: taglio T2, momento flettente M1 e momento torcente Mt lungo l'apertura, dalle strisce di VSPAERO e dalla massa della struttura. Doppio clic per aprire i diagrammi in una finestra.)",
            "Structure") { }

    public WingLoads_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "carichi-ala.png";

    /// <inheritdoc />
    protected override string TitoloFinestra => "AirCoDe Wing Loads";

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Strip Loads", "SLd",
            "Output Strip Loads of VSPAERO Span Load.\n(Uscita Strip Loads di VSPAERO Span Load.)");
        /* 1 */ inputs.AddGeneric("Wing Definition", "WDef",
            "Optional: the surface to study, one of those given to VSPAERO Span Load: wing, tail or fin. Empty = the wing.\n(Facoltativa: la superficie da studiare, una di quelle date a VSPAERO Span Load: ala, stabilizzatore o deriva. Vuoto = l'ala.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddGeneric("Elements", "El",
            "Optional: output Elements of the Wood Wing Structure of this surface. Its mass, pushed down by the acceleration of the aircraft, unloads the wing. Needs Mass in VSPAERO Span Load.\n(Facoltativa: uscita Elements di Wood Wing Structure di questa superficie. La sua massa, spinta in basso dall'accelerazione del velivolo, scarica l'ala. Serve Mass in VSPAERO Span Load.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 3 */ inputs.AddNumber("Load Factor", "n",
            "Optional: load factor to study, for example 5.3 for a utility sailplane, 7 for an aerobatic one (CS 22.337). The loads of the VSPAERO run are multiplied to reach it, with the same shape along the span. Empty = the attitude as computed. Needs Mass in VSPAERO Span Load.\n(Facoltativo: fattore di carico da studiare, per esempio 5,3 per un aliante di categoria utility, 7 per uno acrobatico, CS 22.337. I carichi del calcolo VSPAERO si moltiplicano fino a raggiungerlo, con la stessa forma lungo l'apertura. Vuoto = l'assetto calcolato. Serve Mass in VSPAERO Span Load.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddNumber("Safety Factor", "SF",
            "Multiplies all the loads: 1 = the loads that are really there (limit loads), 1.5 = ultimate loads, the usual factor between the two for sailplanes.\n(Moltiplica tutti i carichi: 1 = quelli che ci sono davvero, carichi limite; 1,5 = carichi di rottura, il coefficiente usuale fra i due per gli alianti.)").Set(1.5);
        /* 5 */ inputs.AddInteger("Stations", "N",
            "Number of sections along each half wing, root and tip included.\n(Numero di sezioni lungo ogni semiala, radice ed estremita comprese.)").Set(41);
        /* 6 */ inputs.AddNumber("Scale", "Scl",
            "Drawn length, in metres, of the largest load vector; the others are in proportion.\n(Lunghezza disegnata, in metri, del vettore di carico piu grande; gli altri sono in proporzione.)").Set(1.0);
        /* 7 */ Etichette.AggiungiIngresso(inputs);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Internal Loads", "ILd", "Shear, bending and torsion in every section, for Shear Flow.\n(Taglio, flessione e torsione in ogni sezione, per Shear Flow.)");
        /* 1 */ outputs.AddLine("Aerodynamic Loads", "Aer", "Aerodynamic load per metre of span, at the quarter chord, blue.\n(Carico aerodinamico per metro di apertura, al quarto di corda, blu.)", Access.Twig);
        /* 2 */ outputs.AddLine("Inertia Loads", "Ine", "Load of the mass of the structure per metre of span, orange: in free flight every kilogram pulls against the aerodynamic resultant.\n(Carico della massa della struttura per metro di apertura, arancio: in volo libero ogni chilogrammo tira contro la risultante aerodinamica.)", Access.Twig);
        /* 3 */ outputs.AddMesh("Arrow Heads", "Tip", "Arrow heads of the load vectors.\n(Punte dei vettori di carico.)", Access.Twig);
        /* 4 */ outputs.AddNumber("Stations", "Y", "Distance of every section from the root, in metres: one branch per half wing, right and then left.\n(Distanza di ogni sezione dalla radice, in metri: un ramo per semiala, destra e poi sinistra.)", Access.Tree);
        /* 5 */ outputs.AddNumber("Shear", "T2", "Shear force T2 in N, positive towards the upper surface; same tree as Stations.\n(Taglio T2 in N, positivo verso il dorso; stesso albero di Stations.)", Access.Tree);
        /* 6 */ outputs.AddNumber("Bending Moment", "M1", "Bending moment M1 in N m, positive if it lifts the tip.\n(Momento flettente M1 in N m, positivo se alza l'estremita.)", Access.Tree);
        /* 7 */ outputs.AddNumber("Torsion", "Mt", "Torsion Mt about the quarter chord in N m, positive nose up.\n(Momento torcente Mt attorno al quarto di corda in N m, positivo cabrante.)", Access.Tree);
        /* 8 */ outputs.AddGeneric("Labels", "Tag", "T2, M1 and Mt at the root of each half wing.\n(T2, M1 e Mt alla radice di ogni semiala.)", Access.Twig);
        /* 9 */ outputs.AddText("Summary", "Sum", "Load factor, loads at the root, what is not included.\n(Fattore di carico, carichi alla radice, cosa non e compreso.)");
    }

    #endregion

    #region Carichi e sollecitazioni

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        if (!accesso.GetItem(IngressoCarichi, out object datoCarichi)) return;
        if (datoCarichi is not CarichiVelivolo carichi)
        {
            diagnostica.Errore("Strip Loads", "Collega l'uscita Strip Loads di VSPAERO Span Load.");
            return;
        }

        int indice = 0;
        if (accesso.GetItem(IngressoAla, out object datoAla))
        {
            if (!AlaConProfili.Prova(datoAla, out AlaConProfili richiesta))
            {
                diagnostica.Errore("Wing Definition", "L'ingresso non e una definizione d'ala: collega Wing Definition, Horizontal Tail o Vertical Tail.");
                return;
            }
            if (carichi.Superfici.Count(superficie => superficie.Nome == richiesta.Definizione.Nome) > 1)
            {
                diagnostica.Errore("Wing Definition", $"Due superfici di VSPAERO Span Load si chiamano {richiesta.Definizione.Nome}: dai nomi diversi in Name.");
                return;
            }
            indice = carichi.Superfici.ToList().FindIndex(superficie => superficie.Nome == richiesta.Definizione.Nome);
            if (indice < 0)
            {
                diagnostica.Errore("Wing Definition", $"{richiesta.Definizione.Nome} non e fra le superfici calcolate da VSPAERO: {string.Join(", ", carichi.Superfici.Select(superficie => superficie.Nome))}. Collegala a VSPAERO Span Load.");
                return;
            }
        }

        List<ElementoMassa> masse = Elementi<ElementoMassa>(accesso, IngressoMasse, "Elements", "Wood Wing Structure", diagnostica, out bool masseValide);
        if (!masseValide) return;
        double? fattoreRichiesto = accesso.GetItem(IngressoFattore, out double letto) ? letto : null;
        accesso.GetItem(IngressoSicurezza, out double sicurezza);
        accesso.GetItem(IngressoStazioni, out int stazioni);
        accesso.GetItem(IngressoScala, out double lunghezza);
        if (!(sicurezza > 0.0))
        {
            diagnostica.Errore("Safety Factor", "Il coefficiente di sicurezza deve essere positivo.");
            return;
        }
        stazioni = Math.Clamp(stazioni, 5, 201);

        #endregion

        #region Fattore di carico

        double? fattoreCalcolo = carichi.Massa is double massa ? CalcolatoreSollecitazioni.FattoreCarico(carichi, massa) : null;
        double moltiplicatore = 1.0;
        if (fattoreRichiesto is double richiesto)
        {
            if (fattoreCalcolo is not double calcolato || Math.Abs(calcolato) < 0.05)
            {
                diagnostica.Errore("Load Factor", carichi.Massa is null
                    ? "Per arrivare a un fattore di carico serve la massa del velivolo: collega Mass a VSPAERO Span Load."
                    : "Nel calcolo VSPAERO la portanza e quasi nulla: non si puo moltiplicare fino al fattore di carico. Dai piu incidenza.");
                return;
            }
            moltiplicatore = richiesto / calcolato;
            if (moltiplicatore < 0.0)
                diagnostica.Avviso("Load Factor", "Il fattore di carico ha segno opposto a quello del calcolo: anche la forma del carico in volo rovescio e diversa. Calcola un assetto con incidenza negativa.");
        }
        if (masse.Count > 0 && carichi.Massa is null)
            diagnostica.Avviso("Elements", "Senza la massa del velivolo non si conosce l'accelerazione: il peso della struttura non si conta. Collega Mass a VSPAERO Span Load.");

        #endregion

        DefinizioneAla definizione = carichi.Superfici[indice];
        double totale = moltiplicatore * sicurezza;
        if (CalcolatoreSollecitazioni.Calcola(carichi, indice, masse, masse.Count > 0 ? carichi.Massa : null, totale, stazioni) is not { } semiali)
        {
            diagnostica.Errore("Strip Loads", "VSPAERO non ha dato le forze delle strisce di questa superficie.");
            return;
        }
        SollecitazioniAla ala = new(definizione, semiali, fattoreCalcolo * moltiplicatore, sicurezza, totale, masse.Sum(elemento => elemento.Massa));

        #region Vettori di carico

        const int Intervalli = 40;
        Transform daMetri = UnitaDocumento.DaMetri();
        double massimo = semiali.SelectMany(semiala => new[] { semiala.Aerodinamici, semiala.Inerziali }.SelectMany(lista => GeometriaFlussi.PerMetro(lista, semiala.Apertura, Intervalli))).Select(carico => carico.Forza.Modulo).DefaultIfEmpty().Max();
        if (massimo > 0.0 && lunghezza > 0.0)
        {
            System.Drawing.Color blu = System.Drawing.Color.FromArgb(30, 90, 200), arancio = System.Drawing.Color.FromArgb(230, 120, 20);
            List<Mesh> punte = [];
            List<MetaData> coloriPunte = [];
            void Frecce(int uscita, System.Drawing.Color colore, Func<SemialaSollecitata, IReadOnlyList<CaricoElementare>> lista)
            {
                FrecciaCarico[] frecce = [.. semiali.SelectMany(semiala => GeometriaFlussi.Carichi(lista(semiala), semiala.Apertura, Intervalli, lunghezza / massimo, massimo))];
                accesso.SetTwig(uscita, [.. frecce.Select(freccia => { Line linea = freccia.Linea; linea.Transform(daMetri); return linea; })], [.. frecce.Select(_ => MetaData.Empty.ConColore(colore))], null);
                foreach (FrecciaCarico freccia in frecce)
                {
                    freccia.Punta.Transform(daMetri);
                    punte.Add(freccia.Punta);
                    coloriPunte.Add(MetaData.Empty.ConColore(colore));
                }
            }
            Frecce(1, blu, semiala => semiala.Aerodinamici);
            Frecce(2, arancio, semiala => semiala.Inerziali);
            accesso.SetTwig(3, [.. punte], [.. coloriPunte], null);
        }

        #endregion

        #region Uscite, etichette e diagrammi

        accesso.SetItem(0, ala);
        void Albero(int uscita, Func<StazioneSollecitata, double> valore)
            => accesso.SetTree(uscita, Garden.TreeFromArrays(semiali.Select(semiala => semiala.Stazioni.Select(valore).ToArray()).ToArray(), null, null));
        Albero(4, stazione => stazione.Eta);
        Albero(5, stazione => stazione.T2);
        Albero(6, stazione => stazione.M1);
        Albero(7, stazione => stazione.Mt);

        CultureInfo formato = CultureInfo.InvariantCulture;
        TextDot[] etichette = [.. semiali.Select(semiala =>
        {
            /* Le due radici coincidono: l'etichetta sta a un decimo della semiala. */
            StazioneSollecitata radice = semiala.Stazioni[0], dove = semiala.Stazioni[(stazioni - 1) / 10];
            Point3d punto = GeometriaFlussi.NelloSpazio(dove, 0.25 * dove.Corda, 0.0);
            punto.Transform(daMetri);
            return new TextDot(string.Format(formato, "{0} root: T2 {1:0} N, M1 {2:0} N m, Mt {3:0} N m", semiala.Nome, radice.T2, radice.M1, radice.Mt), punto);
        })];
        Etichette.Scrivi(accesso, 8, etichette, null, Etichette.LeggiAltezza(accesso, IngressoEtichette, diagnostica));
        accesso.SetItem(9, Sintesi(ala, carichi, fattoreCalcolo));
        Mostra(DiagrammiStruttura.Sollecitazioni(ala), annullamento);

        #endregion
    }

    /// <summary>Testo di sintesi: con quali carichi, quanto valgono alla radice, cosa manca.</summary>
    private static string Sintesi(SollecitazioniAla ala, CarichiVelivolo carichi, double? fattoreCalcolo)
    {
        CultureInfo formato = CultureInfo.InvariantCulture;
        System.Text.StringBuilder testo = new();
        testo.AppendLine($"LOADS / CARICHI: {ala.Definizione.Nome}");
        testo.AppendLine(fattoreCalcolo is double calcolato
            ? string.Format(formato, "  Load factor / fattore di carico: VSPAERO run {0:0.00}, studied / studiato {1:0.00}; safety factor / sicurezza {2:0.00}; loads x {3:0.000}", calcolato, ala.FattoreCarico, ala.CoefficienteSicurezza, ala.FattoreTotale)
            : string.Format(formato, "  Load factor unknown: no Mass in VSPAERO Span Load / sconosciuto: manca Mass; safety factor / sicurezza {0:0.00}", ala.CoefficienteSicurezza));
        testo.AppendLine(string.Format(formato, "  Structure mass that unloads the wing / massa della struttura che scarica l'ala: {0:0.0} kg", carichi.Massa is null ? 0.0 : ala.MassaStruttura));
        testo.AppendLine("  At the root / alla radice:     T2 [N]    M1 [N m]    Mt [N m]    T1 [N]    M2 [N m]");
        foreach (SemialaSollecitata semiala in ala.Semiali)
        {
            StazioneSollecitata radice = semiala.Stazioni[0];
            testo.AppendLine(string.Format(formato, "    {0,-22} {1,10:0} {2,11:0} {3,11:0} {4,9:0} {5,11:0}", semiala.Nome, radice.T2, radice.M1, radice.Mt, radice.T1, radice.M2));
        }
        testo.AppendLine("  T2 + towards the upper surface, M1 + lifts the tip, Mt + nose up about c/4, T1 and M2 in the chord plane, + aft.");
        testo.AppendLine("  / T2 + verso il dorso, M1 + alza l'estremita, Mt + cabrante attorno a c/4, T1 e M2 nel piano della corda, + verso coda.");
        testo.AppendLine("  The wing is held at its root section: the fuselage fittings are not modelled. / L'ala e incastrata nella sezione di radice: gli attacchi in fusoliera non ci sono.");
        if (carichi.InVirata)
            testo.AppendLine("  Turn: the strips do not include p, q, r / virata: le strisce non comprendono p, q, r.");
        return testo.ToString().TrimEnd();
    }

    #endregion
}
