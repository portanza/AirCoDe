using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Numeric;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Virata stazionaria livellata: dal raggio (o dalla velocita angolare) calcola p, q, r, banco e fattore
/// di carico della virata coordinata e aggiunge la virata alla condizione di volo per VSPAERO.
/// </summary>
/// <remarks>
/// Input: Flight Condition del Wind Frame (alfa, beta, Vinf, baricentro), raggio OPPURE velocita
/// angolare di virata, rollio e beccheggio facoltativi, massa facoltativa.
/// Output: condizione di volo con la virata, p q r, Omega, raggio, banco e n coordinati, assetto usato,
/// centro e cerchio di virata, portanza richiesta, sintesi.
/// Il calcolo e in <see cref="VirataStazionaria"/>: qui c'e solo il cablaggio e il disegno.
/// </remarks>
[IoId("3f6c1b9e-58d2-4a7e-9c41-d2e07a8b5f13")]
public sealed class SteadyTurn_Component : ComponenteAirCoDe
{
    public SteadyTurn_Component()
        : base(
            "Steady Turn",
            "Steady level turn from turn radius or turn rate: body rates p, q, r, coordinated bank and load factor; adds the turn to the Flight Condition for VSPAERO.\n(Virata stazionaria livellata dal raggio o dalla velocita angolare: p, q, r, banco e fattore di carico coordinati; aggiunge la virata alla condizione di volo per VSPAERO.)",
            "Frames")
    {
    }

    public SteadyTurn_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    /// <remarks>Provvisoria: la terna vento, finche non c'e un'icona della virata.</remarks>
    protected override string NomeIcona => "terna-vento.png";

    /// <summary>Colore del cerchio e del centro di virata: viola, distinto dalle terne.</summary>
    private static readonly Eto.Drawing.Color ColoreVirata = Eto.Drawing.Color.FromArgb(150, 60, 200);

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Flight Condition", "FC",
            "Flight condition from Wind Frame: AoA, Beta, Vinf and the CG (frame origin), centre of the body rotation.\n(Condizione di volo dal Wind Frame: incidenza, derapata, Vinf e baricentro, origine della terna, centro della rotazione del velivolo.)");
        /* 1 */ inputs.AddNumber("Turn Radius", "R",
            "Turn radius in metres, horizontal, from the CG to the turn centre; positive = right turn. Leave empty to give Turn Rate instead.\n(Raggio di virata in metri, orizzontale, dal baricentro al centro di virata; positivo = virata a destra. Vuoto per dare invece Turn Rate.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddNumber("Turn Rate", "Omega",
            "Turn rate in deg/s about the vertical; positive = right turn. Used only if Turn Radius is empty. Omega = V / R.\n(Velocita angolare di virata in gradi/s attorno alla verticale; positiva = a destra. Usata solo senza Turn Radius. Omega = V / R.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3 */ inputs.AddAngle("Roll", "Phi",
            "Bank angle phi, positive right wing down. If empty, the coordinated bank tan(phi) = V^2 / (g R).\n(Rollio, positivo ala destra in basso. Se vuoto, il banco della virata coordinata.)",
            Access.Item, Requirement.MayBeMissing);
        /* 4 */ inputs.AddAngle("Pitch", "Theta",
            "Pitch angle theta, positive nose up. If empty, the one that gives level flight with this AoA, Beta and Roll.\n(Beccheggio, positivo muso in alto. Se vuoto, quello del volo livellato con queste incidenza, derapata e rollio.)",
            Access.Item, Requirement.MayBeMissing);
        /* 5 */ inputs.AddNumber("Mass", "m",
            "Aircraft mass in kg. Optional: with it, lift required L = n m g and CL required in VSPAERO Span Load.\n(Massa del velivolo in kg. Facoltativa: con la massa, portanza richiesta L = n m g e CL richiesto in VSPAERO Span Load.)",
            Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddGeneric("Flight Condition", "FC",
            "Flight condition with the turn, for VSPAERO Span Load.\n(Condizione di volo con la virata, per VSPAERO Span Load.)");
        /* 1 */ outputs.AddNumber("Body Rates", "pqr",
            "Roll, pitch and yaw rates p, q, r in deg/s, body axes (X forward, Y right, Z down).\n(Velocita di rollio, beccheggio e imbardata p, q, r in gradi/s, assi corpo.)", Access.Twig);
        /* 2 */ outputs.AddNumber("Turn Rate", "Omega", "Turn rate in deg/s.\n(Velocita angolare di virata in gradi/s.)");
        /* 3 */ outputs.AddNumber("Turn Radius", "R", "Turn radius in metres.\n(Raggio di virata in metri.)");
        /* 4 */ outputs.AddNumber("Coordinated Bank", "PhiC",
            "Bank angle of the coordinated turn in degrees: tan(phi) = V Omega / g.\n(Banco della virata coordinata in gradi.)");
        /* 5 */ outputs.AddNumber("Load Factor", "n",
            "Load factor of the coordinated level turn: n = 1 / cos(phi_c).\n(Fattore di carico della virata coordinata livellata.)");
        /* 6 */ outputs.AddNumber("Roll", "Phi", "Bank angle used, in degrees: connect it to Earth Frame.\n(Rollio usato, in gradi: collegalo all'Earth Frame.)");
        /* 7 */ outputs.AddNumber("Pitch", "Theta", "Pitch angle used, in degrees: connect it to Earth Frame.\n(Beccheggio usato, in gradi: collegalo all'Earth Frame.)");
        /* 8 */ outputs.AddPoint("Turn Centre", "C", "Centre of the turn, at the CG height.\n(Centro di virata, alla quota del baricentro.)");
        /* 9 */ outputs.AddCurve("Turn Circle", "Circ", "Horizontal circle travelled by the CG.\n(Cerchio orizzontale percorso dal baricentro.)");
        /* 10 */ outputs.AddNumber("Lift Required", "Lreq", "Lift required L = n m g in newton; empty without Mass.\n(Portanza richiesta in newton; vuota senza massa.)");
        /* 11 */ outputs.AddText("Summary", "Sum", "Turn summary.\n(Sintesi della virata.)");
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Ingressi

        if (!accesso.GetItem(0, out object dato)) return;
        if (dato is not CondizioneVolo condizione)
        {
            diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame (con Vinf).");
            return;
        }

        double velocita = condizione.Corrente.Vinf;
        if (velocita <= 0.0)
        {
            diagnostica.Errore("Vinf", "Serve una velocita positiva per la virata.");
            return;
        }

        /* Omega dal raggio (Omega = V / R) o, senza raggio, dalla velocita angolare data. */
        double omega;
        if (accesso.GetItem(1, out double raggio))
        {
            if (raggio == 0.0)
            {
                diagnostica.Errore("Turn Radius", "Il raggio di virata non puo essere nullo.");
                return;
            }
            omega = VirataStazionaria.VelocitaAngolareDaRaggio(velocita, raggio);
        }
        else if (accesso.GetItem(2, out double omegaGradi))
        {
            omega = omegaGradi * Math.PI / 180.0;
        }
        else
        {
            diagnostica.Avviso("Turn", "Dai Turn Radius oppure Turn Rate: senza, volo rettilineo.");
            omega = 0.0;
        }

        double alfa = condizione.IncidenzaGradi * Math.PI / 180.0;
        double beta = condizione.DerapataGradi * Math.PI / 180.0;

        /* Assetto: rollio dato o coordinato; beccheggio dato o quello del volo livellato. */
        double bancoCoordinato = Math.Atan(velocita * omega / VirataStazionaria.Gravita);
        double rollio = accesso.GetItem(3, out Angle rollioDato) ? rollioDato.Radians : bancoCoordinato;
        double beccheggio = accesso.GetItem(4, out Angle beccheggioDato)
            ? beccheggioDato.Radians
            : VirataStazionaria.BeccheggioVoloLivellato(alfa, beta, rollio);

        double? massa = accesso.GetItem(5, out double massaData) ? massaData : null;
        if (massa is <= 0.0)
        {
            diagnostica.Avviso("Mass", "La massa deve essere positiva: ignorata.");
            massa = null;
        }

        #endregion

        #region Calcolo

        VirataStazionaria virata = new(omega, rollio, beccheggio, massa);
        Vettore3D pqr = virata.VelocitaAngolareCorpo;
        double fattoreCarico = virata.FattoreCaricoCoordinato(velocita);

        if (Math.Abs(rollio - bancoCoordinato) > 0.5 * Math.PI / 180.0)
            diagnostica.Avviso("Roll", $"Rollio {Gradi(rollio):0.#} deg diverso dal banco coordinato {Gradi(bancoCoordinato):0.#} deg: virata non coordinata (scivolata o derapata).");

        #endregion

        #region Uscite numeriche

        accesso.SetItem(0, condizione with { Virata = virata });
        accesso.SetTwig(1, [Gradi(pqr.X), Gradi(pqr.Y), Gradi(pqr.Z)], null, null);
        accesso.SetItem(2, Gradi(omega));
        accesso.SetItem(3, virata.Raggio(velocita));
        accesso.SetItem(4, Gradi(bancoCoordinato));
        accesso.SetItem(5, fattoreCarico);
        accesso.SetItem(6, Gradi(rollio));
        accesso.SetItem(7, Gradi(beccheggio));
        if (virata.PortanzaRichiesta(velocita) is double portanza)
            accesso.SetItem(10, portanza);

        #endregion

        #region Disegno: centro e cerchio di virata

        if (omega != 0.0)
        {
            /* Baricentro (origine del Wind Frame) dagli assi OpenVSP in metri al documento Rhino. */
            double unMetro = UnitaDocumento.UnMetro();
            Point3d baricentro = TerneVelivolo.DaVspARhino(condizione.PoloMomenti).AlPunto3d();
            baricentro = new Point3d(baricentro.X * unMetro, baricentro.Y * unMetro, baricentro.Z * unMetro);

            /* Verticale verso il basso (Z terra) e velocita (X vento) nella terna di Rhino.
               Il centro sta a destra della velocita per una virata a destra: basso x V punta a destra. */
            Vector3d basso = TerneVelivolo.Terra(rollio, beccheggio, 0.0).AsseZ.AlVettore3d();
            Vector3d direzioneVelocita = TerneVelivolo.Vento(alfa, beta).AsseX.AlVettore3d();
            Vector3d versoCentro = Vector3d.CrossProduct(basso, direzioneVelocita);

            if (versoCentro.Unitize())
            {
                double raggioDocumento = virata.Raggio(velocita) * unMetro;
                Point3d centro = baricentro + versoCentro * raggioDocumento;
                MetaData meta = MetaData.Empty.Add(StandardNames.Display.Colour, ColoreVirata);
                accesso.SetItem(8, centro, meta);
                accesso.SetItem(9, new ArcCurve(new Circle(new Plane(centro, basso), Math.Abs(raggioDocumento))), meta);
            }
        }

        #endregion

        accesso.SetItem(11, Sintesi(condizione, virata, bancoCoordinato, fattoreCarico));
    }

    #region Appoggio

    /// <summary>Da radianti a gradi.</summary>
    private static double Gradi(double radianti) => radianti * 180.0 / Math.PI;

    /// <summary>Testo di sintesi della virata.</summary>
    private static string Sintesi(CondizioneVolo condizione, VirataStazionaria virata, double bancoCoordinato, double fattoreCarico)
    {
        double velocita = condizione.Corrente.Vinf;
        Vettore3D pqr = virata.VelocitaAngolareCorpo;
        System.Text.StringBuilder testo = new();
        testo.AppendLine("STEADY TURN / VIRATA STAZIONARIA (level / livellata)");
        testo.AppendLine($"  V {velocita:F2} m/s   Omega {Gradi(virata.VelocitaAngolare):F2} deg/s   R {virata.Raggio(velocita):F1} m");
        testo.AppendLine($"  p {Gradi(pqr.X):F2}   q {Gradi(pqr.Y):F2}   r {Gradi(pqr.Z):F2} deg/s (body axes / assi corpo)");
        testo.AppendLine($"  Roll {Gradi(virata.RollioRadianti):F1} deg   Pitch {Gradi(virata.BeccheggioRadianti):F2} deg");
        testo.AppendLine($"  Coordinated / coordinata: bank {Gradi(bancoCoordinato):F1} deg, n {fattoreCarico:F3}");
        if (virata.PortanzaRichiesta(velocita) is double portanza)
            testo.AppendLine($"  Lift required / portanza richiesta {portanza:F0} N ({portanza / VirataStazionaria.Gravita:F1} kgf)");
        testo.Append("  Rotation centre for VSPAERO / centro di rotazione: CG (Wind Frame origin)");
        return testo.ToString();
    }

    #endregion
}
