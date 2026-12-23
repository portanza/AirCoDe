using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Xfoil;
using AirCoDe.Geometria.Ali;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino;

namespace AirCoDe.Componenti;

/// <summary>Assetti fra cui scegliere. Valori in inglese: compaiono cosi nel menu del componente.</summary>
public enum TipoAssetto
{
    /* Planata diritta ad ali livellate. */
    StraightGlide,
    /* Virata coordinata a destra: rollio Bank, derapata nulla. */
    RightTurn,
    /* Virata coordinata a sinistra. */
    LeftTurn,
    /* Scivolata rettilinea con il vento da destra: derapata Sideslip, il rollio lo trova l'equilibrio. */
    RightSideslip,
    /* Scivolata con il vento da sinistra. */
    LeftSideslip,
}

/// <summary>
/// Trova l'assetto e i comandi in equilibrio per il volo scelto e, a richiesta, li scrive negli slider del canvas.
/// </summary>
/// <remarks>
/// Input: superfici (la prima e l'ala), condizione di volo (corrente e baricentro: i suoi angoli non contano), massa, assetto scelto,
/// rollio della virata, derapata della scivolata, velocita, strisce, cartelle, Run, Apply, nomi degli slider.
/// Output: nomi e valori degli slider, sintesi dell'equilibrio, diario.
/// Il procedimento e in <see cref="SolutoreAssetto"/>; VSPAERO da le derivate, comprese quelle rispetto ai comandi. Le deflessioni
/// scritte nelle superfici collegate non contano: il risultato non cambia quando si muovono gli slider.
/// Apply scrive negli slider per nome (<see cref="ScritturaSlider"/>), senza fili: un filo chiuderebbe un anello. Dopo, le piccole
/// modifiche si fanno sugli slider; VSPAERO Span Load mostra quanto ci si allontana dall'equilibrio.
/// </remarks>
[IoId("5d0f3b9a-71c4-4e2e-a6b8-94c2e1d7f035")]
public sealed class FlightAttitudes_Component : ComponenteAirCoDe
{
    #region Calcoli di VSPAERO in secondo piano

    /// <summary>Radice dei file nella cartella di lavoro, diversa da quella di Span Load e Polar.</summary>
    private const string NomeFile = "AirCoDe_Attitude";

    /// <summary>Un assetto cercato: il risultato o il motivo per cui manca, il diario e come e andata con le polari di XFOIL nell'ultimo calcolo.</summary>
    private sealed record CasoCalcolato(AssettoTrovato? Trovato, string? Errore, string[] Diario, RapportoResistenza? Resistenza);

    /// <summary>Calcoli in secondo piano e memoria degli assetti gia trovati.</summary>
    private readonly GestoreCalcoli<CasoCalcolato> _calcoli = new(caso => caso.Trovato is not null);

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _calcoli.ApriGiro(gettone, iterazioni);

    /// <inheritdoc />
    protected override void ChiudiGiro(CancellationToken gettone) => _calcoli.ChiudiGiro(gettone);

    /// <inheritdoc />
    protected override void FermaCalcoli() => _calcoli.Ferma();

    #endregion

    #region Nome, descrizione e icona del componente

    public FlightAttitudes_Component()
        : base("Flight Attitudes",
            "Finds the attitude and the control deflections that keep the aircraft in steady flight (glide, coordinated turn, sideslip) with VSPAERO, and writes them into the sliders of the canvas, without wires.\n(Trova con VSPAERO l'assetto e le deflessioni dei comandi che tengono il velivolo in volo stazionario, planata, virata coordinata o scivolata, e li scrive negli slider del canvas, senza fili.)",
            "Analysis") { }

    public FlightAttitudes_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "assetti-volo.png";

    #endregion

    #region Ingressi e uscite del componente

    /// <summary>Nomi degli slider, nell'ordine dei valori: alfa, beta, rollio, beccheggio, alettone, equilibratore, timone, velocita.</summary>
    private static readonly string[] NomiPredefiniti =
        ["Alpha", "Beta", "Earth Frame Roll", "Earth Frame Pitch", "Aileron Deflection", "Elevator Deflection", "Rudder Deflection", "Vinf"];

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Surfaces", "Srf",
            "Lifting surfaces from Wing Definition, Horizontal Tail, Vertical Tail; the FIRST is the wing. They need one Aileron, one Elevator and one Rudder. Their present deflections do not matter.\n(Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail; la PRIMA e l'ala. Servono un Aileron, un Elevator e un Rudder. Le loro deflessioni attuali non contano.)",
            Access.Twig);
        /* 1 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: air density, speed and CG. Its angles do not matter.\n(Condizione di volo dal Wind Frame: densita dell'aria, velocita e baricentro. I suoi angoli non contano.)");
        /* 2 */ inputs.AddNumber("Mass", "m", "Aircraft mass in kg.\n(Massa del velivolo in kg.)");
        /* 3 */ inputs.AddEnum("Attitude", "Att",
            "Straight glide, coordinated turn (Bank) or straight sideslip (Sideslip; the bank comes from the balance).\n(Planata diritta, virata coordinata con rollio Bank, o scivolata rettilinea con derapata Sideslip; il rollio lo trova l'equilibrio.)",
            TipoAssetto.StraightGlide);
        /* 4 */ inputs.AddAngle("Bank", "Bank", "Bank angle of the turns.\n(Rollio delle virate.)").Set(Angle.FromDegrees(30.0));
        /* 5 */ inputs.AddAngle("Sideslip", "Beta", "Sideslip angle of the sideslips.\n(Derapata delle scivolate.)").Set(Angle.FromDegrees(5.0));
        /* 6 */ inputs.AddNumber("Speed", "V",
            "Airspeed in m/s. If empty, the speed of Flight Condition, and the Vinf slider is left alone.\n(Velocita in m/s. Se vuota, quella di Flight Condition, e lo slider Vinf non si tocca.)", Access.Item, Requirement.MayBeMissing);
        /* 7 */ inputs.AddInteger("Span Strips", "N",
            "VSPAERO strips along each half wing: use the same number as VSPAERO Span Load, to find there the same balance.\n(Strisce di VSPAERO lungo ogni semiala: usa lo stesso numero di VSPAERO Span Load, per ritrovare la lo stesso equilibrio.)").Set(24);
        /* 8 */ inputs.AddText("OpenVSP Folder", "VspDir",
            "Folder of the OpenVSP installation, containing vspscript.exe and vspaero.exe.\n(Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe.)");
        /* 9 */ inputs.AddText("Work Folder", "Dir",
            "Folder for the VSPAERO files; empty = %TEMP%\\AirCoDe\\VSPAERO.\n(Cartella per i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO.)", Access.Item, Requirement.MayBeMissing);
        /* 10 */ inputs.AddBoolean("Run", "Run",
            "Find the attitude. VSPAERO runs two or three times in the background; attitudes already found are remembered until Rhino is closed.\n(Cerca l'assetto. VSPAERO lavora due o tre volte in sottofondo; gli assetti gia trovati restano in memoria finche Rhino e aperto.)").Set(false);
        /* 11 */ inputs.AddBoolean("Apply", "Apply",
            "Writes the values into the sliders once, each time it goes from false to true: use a button. Then fine-tune by hand on the sliders.\n(Scrive i valori negli slider una volta, ogni volta che passa da falso a vero: usa un pulsante. Poi le piccole modifiche si fanno a mano sugli slider.)").Set(false);
        /* 12 */ inputs.AddText("Slider Names", "Names",
            "Optional: the names of the eight sliders, in the order of Names. What follows a bracket does not count: Alpha = Alpha [deg].\n(Facoltativo: i nomi degli otto slider, nell'ordine di Names. Quello che segue una parentesi non conta: Alpha = Alpha [deg].)",
            Access.Twig, Requirement.MayBeMissing);
        /* 13 */ IngressoPolariProfili.Aggiungi(inputs);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddText("Names", "Names", "Names of the sliders.\n(Nomi degli slider.)", Access.Twig);
        /* 1 */ outputs.AddNumber("Values", "Val", "Values found, in the order of Names: degrees, and m/s for the speed.\n(Valori trovati, nell'ordine di Names: gradi, e m/s per la velocita.)", Access.Twig);
        /* 2 */ outputs.AddText("Summary", "Sum", "The attitude and its balance.\n(L'assetto e il suo equilibrio.)");
        /* 3 */ outputs.AddText("Log", "Log", "Every VSPAERO run of the search.\n(Ogni calcolo di VSPAERO della ricerca.)", Access.Twig);
    }

    #endregion

    #region Ricerca dell'assetto e uscite

    /// <summary>Ultimo valore di Apply; null finche il componente non e stato calcolato (un file salvato con Apply acceso non scrive all'apertura).</summary>
    private bool? _applicaPrecedente;

    /// <summary>Apply premuto e non ancora eseguito: il pulsante si rilascia prima che VSPAERO finisca.</summary>
    private bool _daApplicare;

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        accesso.GetItem(11, out bool applica);
        if (applica && _applicaPrecedente == false)
            _daApplicare = true;
        _applicaPrecedente = applica;

        if (!accesso.GetIPears(0, out IPear[] datiSuperfici)) return;
        List<DefinizioneAla> superfici = [];
        foreach (IPear dato in datiSuperfici)
        {
            if (!AlaConProfili.Prova(dato?.Item, out AlaConProfili superficie))
            {
                diagnostica.Errore("Surfaces", "Un elemento non e una definizione di superficie: collega Wing Definition, Horizontal Tail o Vertical Tail.");
                return;
            }
            superfici.Add(superficie.Definizione);
        }
        if (superfici.Count == 0) return;

        if (!accesso.GetItem(1, out object datoCondizione)) return;
        if (datoCondizione is not CondizioneVolo condizione)
        {
            diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame (con Vinf).");
            return;
        }
        if (!accesso.GetItem(2, out double massa)) return;
        accesso.GetItem(3, out TipoAssetto tipo);
        accesso.GetItem(4, out Angle rollio);
        accesso.GetItem(5, out Angle derapata);
        bool velocitaData = accesso.GetItem(6, out double velocita);
        if (!velocitaData)
            velocita = condizione.Corrente.Vinf;
        accesso.GetItem(7, out int strisce);
        accesso.GetItem(8, out string cartellaOpenVsp);
        if (!accesso.GetItem(9, out string cartellaLavoro) || string.IsNullOrWhiteSpace(cartellaLavoro))
            cartellaLavoro = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AirCoDe", "VSPAERO");
        accesso.GetItem(10, out bool esegui);
        string[] nomi = accesso.GetItemArray(12, out string[] nomiDati) && nomiDati.Length > 0 ? nomiDati : NomiPredefiniti;
        if (nomi.Length != NomiPredefiniti.Length)
        {
            diagnostica.Errore("Slider Names", $"Servono {NomiPredefiniti.Length} nomi, in questo ordine: {string.Join(", ", NomiPredefiniti)}.");
            return;
        }

        string? Comando(TipoSuperficieMobile cercato) => superfici.SelectMany(superficie => superficie.Mobili).FirstOrDefault(mobile => mobile.Tipo == cercato)?.Nome;
        if (Comando(TipoSuperficieMobile.Aileron) is not string alettone || Comando(TipoSuperficieMobile.Elevator) is not string equilibratore || Comando(TipoSuperficieMobile.Rudder) is not string timone)
        {
            diagnostica.Errore("Surfaces", "Servono i tre comandi: un Aileron sull'ala, un Elevator sul piano orizzontale e un Rudder sulla deriva.");
            return;
        }

        /* Le stesse polari di VSPAERO Span Load, per ritrovare la lo stesso equilibrio: la resistenza decide la discesa. */
        PolariProfili? polari = IngressoPolariProfili.Leggi(accesso, 13, diagnostica);

        #endregion

        #region Ricerca con VSPAERO (o assetto gia trovato)

        double rollioGradi = Math.Abs(rollio.Degrees), derapataGradi = Math.Abs(derapata.Degrees);
        AssettoVolo chiesto = tipo switch
        {
            TipoAssetto.RightTurn => new AssettoVolo(velocita, 0.0, RollioGradi: rollioGradi),
            TipoAssetto.LeftTurn => new AssettoVolo(velocita, 0.0, RollioGradi: -rollioGradi),
            TipoAssetto.RightSideslip => new AssettoVolo(velocita, 0.0, derapataGradi),
            TipoAssetto.LeftSideslip => new AssettoVolo(velocita, 0.0, -derapataGradi),
            _ => new AssettoVolo(velocita, 0.0),
        };
        VelivoloDaEquilibrare velivolo = new(RiferimentiVspAero.Da(superfici[0], condizione.PoloMomenti), condizione.Corrente with { Vinf = velocita }, massa, alettone, equilibratore, timone);

        string modello = System.IO.Path.Combine(cartellaLavoro, NomeFile + ".vsp3"), percorsoScript = System.IO.Path.ChangeExtension(modello, ".vspscript");
        CondizioneVolo Condizione(AssettoVolo assetto) => new(assetto.IncidenzaGradi, assetto.DerapataGradi, velivolo.Corrente, condizione.PoloMomenti);
        string Script(AssettoVolo assetto)
        {
            IReadOnlyList<DefinizioneAla> comandate = SolutoreAssetto.ConComandi(superfici, velivolo, assetto);
            return ScrittoreScriptVspAero.ScriviCaricoApertura(comandate[0], Condizione(assetto),
                modello, Math.Max(strisce, 2), calcolaDerivate: true, altreSuperfici: [.. comandate.Skip(1)]);
        }

        /* La chiave e lo script del primo calcolo, con i comandi a zero: geometria, corrente, baricentro. */
        string chiave;
        try
        {
            chiave = string.Join("\n", polari?.Impronta, cartellaOpenVsp, EsecutoreVspScript.ImprontaProgrammi(cartellaOpenVsp), EsecutoreVspScript.ImprontaProfili(superfici), massa.ToString("R", CultureInfo.InvariantCulture), chiesto, Script(chiesto));
        }
        catch (ArgumentException eccezione)
        {
            diagnostica.Errore("Surfaces", eccezione.Message);
            return;
        }

        (StatoCalcolo stato, CasoCalcolato? caso) = _calcoli.Chiedi(chiave, esegui, arresto =>
        {
            List<string> diario = [$"Script: {percorsoScript}"];
            RapportoResistenza? rapporto = null;
            (AssettoTrovato? trovato, string? errore) = SolutoreAssetto.Cerca(chiesto, velivolo, assetto =>
            {
                diario.Add($"VSPAERO: {Riga(assetto)}");
                (EsitoVspScript esito, _) = EsecutoreVspScript.ScriviEdEsegui(cartellaOpenVsp, percorsoScript, Script(assetto), modello, null, 600, arresto);
                if (esito.Riuscita)
                {
                    DerivateStabilitaVspAero? derivate = DerivateStabilitaVspAero.Leggi(esito.Uscita);
                    if (derivate is null || polari is null)
                        return derivate;
                    /* La resistenza di profilo di XFOIL, come in VSPAERO Span Load. */
                    CaricoConResistenza? corretto = LettoreUscitaVspAero.Leggi(esito.Uscita) is { } carico ? ResistenzaProfilo.Applica(carico, superfici, Condizione(assetto), polari) : null;
                    rapporto = corretto?.Rapporto;
                    return corretto is null ? derivate
                        : derivate.ConVariazione(corretto.DeltaCD(velivolo.Riferimenti), corretto.DeltaCF(velivolo.Riferimenti), corretto.DeltaCM(velivolo.Riferimenti));
                }
                diario.AddRange(esito.Uscita.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(15));
                return null;
            });
            return new CasoCalcolato(trovato, errore, [.. diario], rapporto);
        }, annullamento);

        accesso.SetTwig(0, nomi, null, null);
        if (caso is null)
        {
            diagnostica.Avviso("Run", stato == StatoCalcolo.Fermato ? "Ricerca fermata: Run e stato spento." : "Assetto non ancora calcolato: attiva Run.");
            return;
        }
        accesso.SetTwig(3, caso.Diario, null, null);
        if (caso.Trovato is not { } soluzione)
        {
            _daApplicare = false;
            diagnostica.Errore("Attitude", caso.Errore ?? "Assetto non trovato: vedi Log.");
            return;
        }

        #endregion

        #region Uscite e scrittura negli slider

        AssettoVolo a = soluzione.Assetto;
        double[] valori = [a.IncidenzaGradi, a.DerapataGradi, a.RollioGradi, a.BeccheggioGradi, a.AlettoneGradi, a.EquilibratoreGradi, a.TimoneGradi, a.Velocita];
        accesso.SetTwig(1, valori, null, null);
        if (polari is not null)
            IngressoPolariProfili.Segnala(caso.Resistenza, diagnostica);
        accesso.SetItem(2, Sintesi(tipo, soluzione) + (caso.Resistenza is { ConPolare: > 0 } resistenza
            ? "\r\nPROFILE DRAG FROM XFOIL / RESISTENZA DI PROFILO DA XFOIL\r\n" + resistenza.Testo() : ""));
        Label = tipo.ToString();

        if (a.IncidenzaGradi > IncidenzaDiAvviso)
            diagnostica.Avviso("Speed", $"Incidenza {a.IncidenzaGradi:0.#} gradi: vicina o oltre lo stallo, che VSPAERO non vede. Serve piu velocita o meno rollio.");

        if (!_daApplicare)
            return;
        _daApplicare = false;

        if (Document is not { } documento)
            return;
        /* Senza Speed la velocita e gia quella dello slider: non serve cercarlo. */
        int quanti = velocitaData ? nomi.Length : nomi.Length - 1;
        (var slider, string[] problemi) = ScritturaSlider.Trova(documento, nomi[..quanti]);
        if (problemi.Length > 0)
        {
            diagnostica.Errore("Apply", $"Nessuno slider cambiato: {string.Join("; ", problemi)}. Rinominali, o scrivi i nomi in Slider Names.");
            return;
        }
        var daScrivere = slider.Select((elemento, i) => (elemento!, valori[i])).ToArray();
        /* Gli slider si toccano solo dal thread dell'interfaccia; cambiarli fa ripartire la soluzione da se. */
        RhinoApp.InvokeOnUiThread(new Action(() =>
        {
            string[] righe = ScritturaSlider.Scrivi(documento, daScrivere);
            RhinoApp.WriteLine($"AirCoDe {tipo}: " + (righe.Length == 0 ? "slider gia su questi valori." : string.Join("; ", righe)));
        }));

        #endregion
    }

    /// <summary>Oltre questa incidenza [gradi] si avvisa che lo stallo e vicino.</summary>
    private const double IncidenzaDiAvviso = 10.0;

    #endregion

    #region Testo di sintesi

    /// <summary>Un assetto su una riga, per il diario.</summary>
    private static string Riga(AssettoVolo a) => string.Format(CultureInfo.InvariantCulture,
        "alpha {0:0.00}, beta {1:0.00}, aileron {2:0.00}, elevator {3:0.00}, rudder {4:0.00}", a.IncidenzaGradi, a.DerapataGradi, a.AlettoneGradi, a.EquilibratoreGradi, a.TimoneGradi);

    /// <summary>Assetto, traiettoria, virata e cio che resta di forze e momenti.</summary>
    private static string Sintesi(TipoAssetto tipo, AssettoTrovato soluzione)
    {
        AssettoVolo a = soluzione.Assetto;
        CultureInfo formato = CultureInfo.InvariantCulture;
        List<string> righe =
        [
            $"{tipo} - STEADY FLIGHT / VOLO STAZIONARIO",
            string.Format(formato, "  V {0:0.0} m/s ({1:0} km/h)   alpha {2:0.00}   beta {3:0.00}   roll / rollio {4:0.00}   pitch / beccheggio {5:0.00} deg", a.Velocita, a.Velocita * 3.6, a.IncidenzaGradi, a.DerapataGradi, a.RollioGradi, a.BeccheggioGradi),
            string.Format(formato, "  aileron / alettone {0:0.00}   elevator / equilibratore {1:0.00}   rudder / timone {2:0.00} deg", a.AlettoneGradi, a.EquilibratoreGradi, a.TimoneGradi),
            string.Format(formato, "  flight path / traiettoria {0:0.00} deg, sink / discesa {1:0.00} m/s (no fuselage drag, as in VSPAERO Span Load / senza la resistenza della fusoliera)", soluzione.Bilancio.RampaGradi, -a.Velocita * Math.Sin(soluzione.Bilancio.RampaGradi * Math.PI / 180.0)),
        ];
        if (soluzione.Condizione is { InVirata: true, Virata: { } virata } condizione)
            righe.Add(string.Format(formato, "  turn / virata: n {0:0.000}, radius / raggio {1:0} m, 360 deg in {2:0.0} s", virata.FattoreCarico(condizione.VelocitaCorpo),
                Math.Abs(virata.Raggio(virata.VelocitaOrizzontale(condizione.VelocitaCorpo))), virata.Periodo));
        righe.Add(string.Format(formato, "  left over / resto: forces / forze ({0:0.0}, {1:0.0}, {2:0.0}) N wind axes / assi vento, moments / momenti ({3:0.0}, {4:0.0}, {5:0.0}) N m",
            soluzione.Bilancio.Residuo.X, soluzione.Bilancio.Residuo.Y, soluzione.Bilancio.Residuo.Z, soluzione.Momento.X, soluzione.Momento.Y, soluzione.Momento.Z));
        righe.Add($"  VSPAERO runs / calcoli: {soluzione.Calcoli}. The sliders round the values: a few N and N m remain. / Gli slider arrotondano: restano pochi N e N m.");
        return string.Join("\r\n", righe);
    }

    #endregion
}
