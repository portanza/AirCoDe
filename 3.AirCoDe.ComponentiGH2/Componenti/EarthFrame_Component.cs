using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Terna terra (NED: nord, est, basso) vista dal velivolo.
/// </summary>
/// <remarks>
/// Angoli canonici: gli angoli di Eulero dell'assetto, sequenza 3-2-1 (imbardata psi,
/// beccheggio theta, rollio phi), che portano la terra nella terna corpo. Con angoli nulli
/// la terra coincide con la terna corpo. Colore marrone, lunghezza 1 x scala.
/// Con Flight Condition disegna anche la traiettoria del baricentro (<see cref="Traiettoria"/>): e l'unica terna che ha
/// insieme l'assetto e la velocita, e segue gli slider senza calcoli.
/// </remarks>
[IoId("967d90a7-aaac-48b7-b209-44471721abfa")]
public sealed class EarthFrame_Component : ComponenteTerna
{
    #region Creazione, lettura da file e aspetto della terna

    public EarthFrame_Component()
        : base("Earth Frame", "Earth frame, North-East-Down, from the attitude Euler angles (3-2-1).\n(Terna terra NED, dagli angoli di Eulero dell'assetto.)") { }

    public EarthFrame_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    /// <remarks>Assi nel colore della terna, con la lettera iniziale.</remarks>
    protected override string NomeIcona => "terna-terra.png";

    /// <inheritdoc />
    protected override int? IngressoCondizione => PrimoIngressoAngoli + 3;

    /// <inheritdoc />
    protected override double FrazioneScala => 1.0;

    /// <inheritdoc />
    /// <remarks>Marrone, come il suolo.</remarks>
    protected override Eto.Drawing.Color Colore => Eto.Drawing.Color.FromArgb(139, 69, 19);

    #endregion

    #region Angoli di Eulero in ingresso

    /// <inheritdoc />
    protected override void AggiungiAngoli(InputAdder inputs)
    {
        /* 3 */ inputs.AddAngle("Roll", "Phi",
            "Bank angle phi, positive right wing down.\n(Rollio, positivo ala destra in basso.)").Set(Angle.Zero);
        /* 4 */ inputs.AddAngle("Pitch", "Theta",
            "Pitch angle theta, positive nose up.\n(Beccheggio, positivo muso in alto.)").Set(Angle.Zero);
        /* 5 */ inputs.AddAngle("Yaw", "Psi",
            "Heading angle psi, positive nose right.\n(Imbardata, positiva muso a destra.)").Set(Angle.Zero);
    }

    #endregion

    #region Durata della traiettoria in ingresso

    /// <summary>Durata predefinita [s], avanti e indietro: qualche decina di metri attorno al velivolo.</summary>
    private const double DurataPredefinita = 2.0;

    /// <summary>Durata massima [s], avanti e indietro.</summary>
    private const double DurataMassima = 600.0;

    /// <inheritdoc />
    protected override int IngressiInCoda => 1;

    /// <inheritdoc />
    protected override void AggiungiIngressiInCoda(InputAdder inputs)
    {
        /* 8 */ inputs.AddNumber("Trajectory Time", "tTr",
            "Seconds of flight drawn ahead of and behind the aircraft, at true scale; it needs Flight Condition. 0 = no trajectory.\n(Secondi di volo disegnati davanti e dietro al velivolo, in scala vera; serve Flight Condition. 0 = nessuna traiettoria.)").Set(DurataPredefinita);
    }

    #endregion

    #region Colori del diagramma degli angoli di Eulero

    /// <summary>Colori di psi (arancio), theta (blu) e phi (verde), per linee ed etichette.</summary>
    private static readonly Eto.Drawing.Color[] ColoriAngoli =
    [
        Eto.Drawing.Color.FromArgb(240, 130, 0),
        Eto.Drawing.Color.FromArgb(30, 90, 220),
        Eto.Drawing.Color.FromArgb(20, 150, 60),
    ];

    /// <summary>Trasparenza dei settori pieni (0 = invisibile, 255 = opaco).</summary>
    private const int OpacitaSettori = 90;

    #endregion

    #region Uscite del diagramma degli angoli di Eulero

    /// <inheritdoc />
    protected override void AggiungiUscite(OutputAdder outputs)
    {
        /* 4 */ outputs.AddCurve("Euler Lines", "ELin",
            "Dashed intermediate axes (x' y', x'' z''), body axes and angle arcs: psi orange, theta blue, phi green.\n(Assi intermedi e assi corpo tratteggiati e archi degli angoli: psi arancio, theta blu, phi verde.)", Access.Twig);
        /* 5 */ outputs.AddMesh("Euler Sectors", "ESec",
            "Semi-transparent angular sectors of psi, theta and phi.\n(Settori angolari semitrasparenti di psi, theta e phi.)", Access.Twig);
        /* 6 */ outputs.AddDot("Euler Labels", "ELbl",
            "Labels of the intermediate axes and of the angles.\n(Etichette degli assi intermedi e degli angoli.)", Access.Twig);
        /* 7 */ outputs.AddCurve("Trajectory", "Traj",
            "Dashed path of the centre of gravity at constant attitude and speed, in still air: straight, or a helix in a banked turn without sideslip. Same colour as Body Frame.\n(Traiettoria tratteggiata del baricentro con assetto e velocita costanti, in aria ferma: una retta, o un'elica in virata, cioe con rollio e senza derapata. Stesso colore di Body Frame.)", Access.Twig);
    }

    #endregion

    #region Calcolo della terna terra e del diagramma 3-2-1

    /// <inheritdoc />
    protected override TernaRiferimento CreaTerna(IDataAccess accesso)
    {
        (double phi, double theta, double psi) = LeggiAngoli(accesso);
        return TerneVelivolo.Terra(phi, theta, psi);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Diagramma della sequenza 3-2-1 dalla terra al corpo, lungo come gli assi terra.
    /// Il corpo e quello orizzontale (datum parallelo a Y di Rhino), come per gli angoli.
    /// </remarks>
    protected override void CompletaUscite(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna,
        Point3d origine, double lunghezza, double lunghezzaPunta, int altezzaEtichette)
    {
        (double phi, double theta, double psi) = LeggiAngoli(accesso);
        DiagrammaEulero diagramma = GeometriaTerne.DiagrammaAngoliEulero(terna, phi, theta, psi, origine, lunghezza);

        accesso.SetTwig(4, [.. diagramma.Linee.Select(parte => parte.Curva)],
            [.. diagramma.Linee.Select(parte => MetadatiColore(ColoriAngoli[parte.Angolo]))], null);
        accesso.SetTwig(5, [.. diagramma.Settori.Select(parte => parte.Settore)],
            [.. diagramma.Settori.Select(parte => MetadatiColore(Trasparente(ColoriAngoli[parte.Angolo])))], null);
        Etichette.Scrivi(accesso, 6, [.. diagramma.Etichette.Select(parte => parte.Etichetta)],
            [.. diagramma.Etichette.Select(parte => MetadatiColore(ColoriAngoli[parte.Angolo]))], altezzaEtichette);

        if (LeggiTraiettoria(accesso, diagnostica, terna) is not (Traiettoria traiettoria, double durata))
            return;
        Curve[] tratti = GeometriaTerne.TraiettoriaTratteggiata(traiettoria, origine, durata, 0.25 * lunghezza);
        accesso.SetTwig(7, tratti, DatiAggiuntivi.Ripeti(tratti.Length, MetadatiColore(BodyFrame_Component.ColoreCorpo)), null);
    }

    /// <summary>Traiettoria in assi corpo e sua durata [s]; null se manca Flight Condition, se la durata e 0 o se la virata non si calcola.</summary>
    private (Traiettoria Traiettoria, double Durata)? LeggiTraiettoria(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna)
    {
        if (!accesso.GetItem(IngressoCondizione!.Value, out object dato) || dato is not CondizioneVolo condizione)
            return null;
        if (!accesso.GetItem(Parameters.InputCount - 1, out double durata)) durata = DurataPredefinita;
        if (durata == 0.0)
            return null;
        if (!(durata > 0.0 && durata <= DurataMassima))
        {
            diagnostica.Avviso("Trajectory Time", $"La durata va da 0 a {DurataMassima:0} s: uso {DurataPredefinita:0} s.");
            durata = DurataPredefinita;
        }

        if (Traiettoria.DaAssetto(TerneVelivolo.DaRhinoACorpo(terna.AsseZ), condizione) is { } traiettoria)
            return (traiettoria, durata);
        diagnostica.Avviso("Trajectory", $"Rollio oltre {VirataStazionaria.RollioMassimoGradi:0} gradi, o traiettoria quasi verticale: la virata coordinata non si calcola e la traiettoria non si disegna.");
        return null;
    }

    /// <summary>Rollio, beccheggio e imbardata in radianti.</summary>
    private static (double Phi, double Theta, double Psi) LeggiAngoli(IDataAccess accesso)
    {
        accesso.GetItem(PrimoIngressoAngoli, out Angle rollio);
        accesso.GetItem(PrimoIngressoAngoli + 1, out Angle beccheggio);
        accesso.GetItem(PrimoIngressoAngoli + 2, out Angle imbardata);
        return (rollio.Radians, beccheggio.Radians, imbardata.Radians);
    }

    #endregion

    #region Colore e trasparenza delle anteprime

    /// <summary>Stesso colore con l'opacita dei settori (Eto: rosso, verde, blu, alfa).</summary>
    private static Eto.Drawing.Color Trasparente(Eto.Drawing.Color colore)
        => Eto.Drawing.Color.FromArgb(colore.Rb, colore.Gb, colore.Bb, OpacitaSettori);

    /// <summary>Metadati con il solo colore di anteprima.</summary>
    private static MetaData MetadatiColore(Eto.Drawing.Color colore) => MetaData.Empty.Add(StandardNames.Display.Colour, colore);

    #endregion
}
