using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Equipaggio;
using AirCoDe.Geometria.Equipaggio;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Colour;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Una persona seduta ai comandi, con il suo peso e il suo baricentro.
/// </summary>
/// <remarks>
/// Input: punto fra le anche in metri, statura, massa, inclinazione dello schienale, posizione dei piedi, file della figura. Output: figura,
/// punto dell'occhio, baricentro, massa come elemento. La figura e i baricentri dei segmenti li fa <see cref="CostruttorePilota"/>; il
/// personaggio con lo scheletro lo legge <see cref="LettoreFigura"/> dal suo file, che resta dove sta: non fa parte del plugin.
/// Serve a vedere se l'abitacolo basta, dove guarda il pilota e quanto sposta il baricentro del velivolo. Per un biposto: due punti.
/// Con On Board spento la persona scende: niente figura e niente massa, ma il suo posto resta, cosi l'abitacolo non cambia.
/// </remarks>
[IoId("7c2e91d4-5a0b-4f36-8e1d-b94f6a2c0d78")]
public sealed class Pilot_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Pilot_Component()
        : base("Pilot",
            "A person seated at the controls, reclined with the legs forward as in a glider, with mass and centre of gravity. Two seat points make two pilots.\n(Una persona seduta ai comandi, reclinata e con le gambe in avanti come in un aliante, con massa e baricentro. Con due punti i piloti sono due.)",
            "Draw") { }

    public Pilot_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "pilota.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Masse, 3), (Voci.Piloti, 5)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddPoint("Seat Point", "Seat",
            "Point midway between the hip joints, in metres, Rhino axes: (0, distance aft, height). The seat is about a tenth of a metre below and behind it.\n(Punto a meta fra le due anche, in metri, assi Rhino: (0, distanza verso coda, altezza). Il sedile sta circa dieci centimetri sotto e dietro.)").Set(Point3d.Origin);
        /* 1 */ inputs.AddNumber("Height", "H", "Height of the person standing, in metres.\n(Statura della persona in piedi, in metri.)").Set(1.75);
        /* 2 */ inputs.AddNumber("Mass", "m", "Mass in kg, clothes and parachute included.\n(Massa in kg, con abiti e paracadute.)").Set(80.0);
        /* 3 */ inputs.AddAngle("Back Angle", "Back", "Angle of the back from the vertical: 0 = upright, larger = more reclined.\n(Inclinazione dello schienale dalla verticale: 0 = dritto, piu grande = piu sdraiato.)").Set(Angle.FromDegrees(35.0));
        /* 4 */ inputs.AddNumber("Feet Spacing", "Feet", "Distance between the feet, in metres. 0 = natural, about 0.22. In a two seater with one seat behind the other, the rear pilot keeps the feet on the two sides of the front seat: about 0.42.\n(Distanza fra i piedi, in metri. 0 = quella naturale, circa 0.22. In un biposto con un sedile dietro l'altro, chi sta dietro tiene i piedi ai due lati del sedile davanti: circa 0.42.)").Set(0.0);
        /* 5 */ inputs.AddText("Figure File", "File",
            "Optional: file of the character to draw, .fbx or Unity package (.unitypackage), with its skeleton. It is seated by moving its bones. Empty = Adventure Character, if Unity has downloaded it on this computer, otherwise a simple figure.\n(Facoltativo: file del personaggio da disegnare, .fbx o pacchetto di Unity (.unitypackage), con il suo scheletro. Si mette seduto muovendo le ossa. Vuoto = Adventure Character, se Unity lo ha scaricato su questo computer, altrimenti una figura semplice.)", Access.Item, Requirement.MayBeMissing);
        /* 6 */ inputs.AddNumber("Pedal Distance", "Ped", "Distance forward from the hip joints to the ankles, in metres. 0 = legs almost straight, about 0.80. Smaller = knees more bent.\n(Distanza in avanti dalle anche alle caviglie, in metri. 0 = gambe quasi distese, circa 0.80. Piu piccola = ginocchia piu piegate.)").Set(0.0);
        /* 7 */ inputs.AddNumber("Pedal Height", "PedH", "Height of the ankles above the hip joints, in metres; negative = lower.\n(Altezza delle caviglie sopra le anche, in metri; negativa = piu in basso.)").Set(PostoPilota.AltezzaPedaliNormale);
        /* 8 */ inputs.AddBoolean("On Board", "On", "Off = the person gets out: no figure and no mass, so Centre of Gravity and the flight change. The seat stays, so the cockpit does not change.\n(Spento = la persona scende: niente figura e niente massa, quindi cambiano Centre of Gravity e il volo. Il posto resta, quindi l'abitacolo non cambia.)").Set(true);
        /* 9 */ inputs.AddColour("Shirt Colour", "Shirt", "Optional: colour of the shirt, to tell the two pilots apart.\n(Facoltativo: colore della maglietta, per distinguere i due piloti.)", Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddColour("Hair Colour", "Hair", "Optional: gives the character short hair of this colour. Empty = the character as it is in its file.\n(Facoltativo: da al personaggio i capelli corti di questo colore. Vuoto = il personaggio com'e nel suo file.)", Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddMesh("Pilot", "Pilot", "The seated figure: skin, clothes, shoes and eyes, each a mesh of its colour. The simple figure is one closed mesh.\n(La figura seduta: pelle, vestiti, scarpe e occhi, ognuno una mesh del suo colore. La figura semplice e una mesh sola, chiusa.)", Access.Twig);
        /* 1 */ outputs.AddPoint("Eye Point", "Eye", "Where the eyes are: from here you check what the pilot sees and the space under the canopy.\n(Dove stanno gli occhi: da qui si controlla che cosa vede il pilota e lo spazio sotto la capottina.)");
        /* 2 */ outputs.AddPoint("CG", "CG", "Centre of gravity of the person, from the mass of each part of the body.\n(Baricentro della persona, dalla massa di ogni parte del corpo.)");
        /* 3 */ outputs.AddGeneric("Element", "El", "Mass and centre of gravity in one item.\n(Massa e baricentro in un solo dato.)");
        /* 4 */ outputs.AddText("Summary", "Sum", "Mass, centre of gravity, height of the eyes.\n(Massa, baricentro, altezza degli occhi.)");
        /* 5 */ outputs.AddGeneric("Seat", "Seat", "Position of the person, for Cockpit, which finds it by itself without a wire.\n(Posizione della persona, per Cockpit, che la trova da solo senza filo.)");
    }

    #endregion

    #region Figura, occhio e baricentro

    /// <summary>Colore di ogni parte; la figura semplice ha una tuta grigio azzurra.</summary>
    private static System.Drawing.Color Tinta(TipoParteFigura tipo) => tipo switch
    {
        TipoParteFigura.Pelle => System.Drawing.Color.FromArgb(222, 172, 142),
        TipoParteFigura.Maglia => System.Drawing.Color.FromArgb(120, 134, 150),
        TipoParteFigura.Pantaloni => System.Drawing.Color.FromArgb(58, 68, 92),
        TipoParteFigura.Scarpe => System.Drawing.Color.FromArgb(82, 60, 44),
        TipoParteFigura.Occhi => System.Drawing.Color.FromArgb(245, 245, 245),
        TipoParteFigura.Capelli => System.Drawing.Color.FromArgb(84, 56, 36),
        _ => System.Drawing.Color.FromArgb(92, 112, 138),
    };

    /// <summary>Dove il negozio di Unity mette il personaggio Adventure Character quando lo si scarica.</summary>
    private static readonly string FiguraDiUnity = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Unity", "Asset Store-5.x", "Maksim Bugrimov", "3D ModelsCharactersHumanoidsHumans", "Adventure Character.unitypackage");

    /// <summary>Le figure gia lette, con la data del loro file: leggerle richiede qualche secondo.</summary>
    private static readonly Dictionary<string, (DateTime Data, FiguraArticolata Figura)> Lette = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>La figura del file dato, o quella di Unity se c'e; null = figura semplice.</summary>
    private static FiguraArticolata? Figura(string? scritto, IDiagnostica diagnostica)
    {
        string percorso = scritto?.Trim().Trim('"') ?? "";
        bool scelto = percorso.Length > 0;
        if (!scelto) percorso = FiguraDiUnity;
        if (!File.Exists(percorso))
        {
            if (scelto) diagnostica.Avviso("Figure File", $"Il file non esiste: {percorso}. Si usa la figura semplice.");
            return null;
        }
        try
        {
            DateTime data = File.GetLastWriteTimeUtc(percorso);
            lock (Lette)
            {
                if (Lette.TryGetValue(percorso, out (DateTime Data, FiguraArticolata Figura) letta) && letta.Data == data) return letta.Figura;
                FiguraArticolata figura = LettoreFigura.Leggi(percorso);
                Lette[percorso] = (data, figura);
                return figura;
            }
        }
        catch (Exception errore) when (errore is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            diagnostica.Avviso("Figure File", $"Il personaggio non si legge: {errore.Message} Si usa la figura semplice.");
            return null;
        }
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!accesso.GetItem(0, out Point3d anche)) return;
        accesso.GetItem(1, out double statura);
        accesso.GetItem(2, out double massa);
        accesso.GetItem(3, out Angle schienale);
        if (!(statura is >= 0.5 and <= 2.5))
        {
            diagnostica.Errore("Height", "La statura si scrive in metri, fra 0,5 e 2,5.");
            return;
        }
        if (!(massa > 0.0) || !double.IsFinite(massa))
        {
            diagnostica.Errore("Mass", "La massa deve essere positiva, in kg.");
            return;
        }
        if (!(schienale.Degrees is >= 0.0 and <= 75.0))
        {
            diagnostica.Errore("Back Angle", "L'inclinazione dello schienale va da 0 gradi, dritto, a 75.");
            return;
        }

        accesso.GetItem(4, out double distanzaPiedi);
        if (!(distanzaPiedi is >= 0.0 and <= 0.8))
        {
            diagnostica.Errore("Feet Spacing", "La distanza fra i piedi va da 0, quella naturale, a 0,8 metri.");
            return;
        }

        accesso.GetItem(6, out double distanzaPedali);
        accesso.GetItem(7, out double altezzaPedali);
        if (!(distanzaPedali is >= 0.0 and <= 1.5) || !(altezzaPedali is >= -1.0 and <= 1.0))
        {
            diagnostica.Errore("Pedal Distance", "La distanza dei pedali va da 0, gambe quasi distese, a 1,5 metri; l'altezza da -1 a 1 metro.");
            return;
        }

        FiguraArticolata? personaggio = Figura(accesso.GetItem(5, out string file) ? file : null, diagnostica);
        #region Maglietta, capelli, a bordo o no

        static System.Drawing.Color DaColour(Colour colore)
        {
            Aeronautica.Strutture.ColoreMateriale tinta = Colori.DaGrasshopper(colore);
            return System.Drawing.Color.FromArgb(tinta.R, tinta.G, tinta.B);
        }
        System.Drawing.Color? maglia = accesso.GetItem(9, out Colour coloreMaglia) && coloreMaglia is not null ? DaColour(coloreMaglia) : null;
        System.Drawing.Color? capelli = accesso.GetItem(10, out Colour coloreCapelli) && coloreCapelli is not null ? DaColour(coloreCapelli) : null;
        if (capelli is not null && personaggio is not null)
        {
            personaggio = Capigliatura.Aggiungi(personaggio);
            if (personaggio.Parti.All(parte => parte.Tipo != TipoParteFigura.Capelli))
                diagnostica.Avviso("Hair Colour", "In questo personaggio la testa non si riconosce: resta senza capelli.");
        }
        System.Drawing.Color Colore(TipoParteFigura tipo) => tipo switch
        {
            TipoParteFigura.Maglia or TipoParteFigura.Altro when maglia is { } sua => sua,
            TipoParteFigura.Capelli when capelli is { } suoi => suoi,
            _ => Tinta(tipo),
        };
        bool aBordo = !accesso.GetItem(8, out bool letto) || letto;

        #endregion

        PilotaSeduto pilota = CostruttorePilota.Costruisci(new PostoPilota(anche, statura, schienale.Radians, distanzaPiedi, distanzaPedali, altezzaPedali), massa, personaggio);
        if (!aBordo)
        {
            /* Massa zero e non niente: chi raccoglie le masse sa che il pilota e a terra, non che manca un dato. */
            accesso.SetItem(3, pilota.Dati with { Massa = 0.0 });
            accesso.SetItem(5, pilota.Posto);
            accesso.SetItem(4, "PILOT / PILOTA: not on board / non a bordo");
            return;
        }
        Transform daMetri = UnitaDocumento.DaMetri();
        Point3d occhio = pilota.Occhio, baricentro = pilota.Baricentro;
        foreach (ParteDisegnata parte in pilota.Figura) parte.Forma.Transform(daMetri);
        occhio.Transform(daMetri);
        baricentro.Transform(daMetri);

        accesso.SetTwig(0, [.. pilota.Figura.Select(parte => parte.Forma)], [.. pilota.Figura.Select(parte => DatiAggiuntivi.Da(("elemento", "Pilot")).ConColore(Colore(parte.Tipo)))], null);
        accesso.SetItem(1, occhio);
        accesso.SetItem(2, baricentro);
        accesso.SetItem(3, pilota.Dati);
        accesso.SetItem(5, pilota.Posto);
        accesso.SetItem(4, string.Format(CultureInfo.InvariantCulture,
            "PILOT / PILOTA: {0:0.00} m, {1:0.#} kg\n  CG {2:0.000} m aft, {3:0.000} m up / verso coda e in alto\n  Eyes / occhi {4:0.000} m aft, {5:0.000} m up / verso coda e in alto",
            statura, massa, pilota.Baricentro.Y, pilota.Baricentro.Z, pilota.Occhio.Y, pilota.Occhio.Z));
    }

    #endregion
}
