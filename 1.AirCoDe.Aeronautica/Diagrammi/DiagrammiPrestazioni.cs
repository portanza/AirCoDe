using System.Globalization;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Equilibrio;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Dati per i diagrammi di prestazione: polare, superficie, punto di lavoro, limiti.
/// </summary>
/// <remarks>
/// SI: m, m/s, N. La polare porta gia carico alare W/S e densita.
/// VelocitaEsercizio null = volo librato al CL di esercizio (V dalla polare).
/// CLmin null = ramo negativo della polare e stallo negativo del V-n non disegnati.
/// VNE null = calcolata con la norma degli alianti (<see cref="VelocitaMassime"/>).
/// Planata: planata equilibrata (Glide Trim) facoltativa. Se c'e, la polare e di norma quella
/// equilibrata interpolata sui suoi punti (<see cref="PolareEquilibrata"/>), i diagrammi disegnano
/// sopra le curve anche i punti in trim veri e c'e il diagramma dell'equilibratore
/// (<see cref="DiagrammiPrestazioni.Equilibratore"/>); null = diagrammi come prima, polare a mano.
/// </remarks>
public sealed record DatiPrestazioni(
    PolareParabolica Polare,
    double SuperficieAlare,
    double CLEsercizio,
    double? VelocitaEsercizio,
    double FattoreCaricoPositivo,
    double FattoreCaricoNegativo,
    double? CLmin,
    double? VNE,
    PlanataEquilibrata? Planata = null)
{
    /// <summary>
    /// Velocita prima della raffica [m/s], se il punto di lavoro e il primo istante di una raffica; null altrimenti.
    /// </summary>
    /// <remarks>
    /// Quell'istante non e una planata stabile: odografa ed equilibratore mostrano quella di prima, le altre il CL, la resistenza e il fattore di carico della raffica.
    /// </remarks>
    public double? VelocitaPrimaDellaRaffica { get; init; }

    /// <summary>
    /// Velocita a cui il punto di lavoro si disegna [m/s], la stessa in tutti i diagrammi: quella di volo; null senza velocita.
    /// </summary>
    /// <remarks>
    /// In una raffica l'aria arriva piu veloce o piu lenta (<see cref="VelocitaEsercizio"/>, con cui si calcolano forze e n), ma il velivolo vola
    /// ancora alla velocita di prima: e quella dell'asse V, come per le raffiche della norma nel diagramma V-n.
    /// </remarks>
    public double? VelocitaDiVolo => VelocitaPrimaDellaRaffica ?? VelocitaEsercizio;

    /// <summary>Nome del punto di lavoro sui diagrammi.</summary>
    public string NomePunto => VelocitaPrimaDellaRaffica is null ? "Operating point" : string.Create(CultureInfo.InvariantCulture, $"Operating point, first instant of the gust (air speed {VelocitaEsercizio:0.0} m/s)");

    /// <summary>Peso W = (W/S) S [N].</summary>
    public double Peso => Polare.CaricoAlare * SuperficieAlare;

    /// <summary>Velocita vera da non superare [m/s]: quella data, altrimenti quella della CS-22 per questo carico alare e questi limiti di carico.</summary>
    /// <remarks>Quella data e del manuale di volo, quindi equivalente: in quota la vera e piu grande, a pari pressione dinamica.</remarks>
    public double VelocitaDaNonSuperare => VNE is double data ? data * Math.Sqrt(CorrenteAsintotica.RhoLivelloMare / Polare.Densita) : VelocitaMassime.DaNonSuperare(Polare.CaricoAlare, Polare.CDmin, FattoreCaricoPositivo, Polare.Densita);

    /// <summary>Da dove viene la VNE, per le etichette.</summary>
    public string OrigineVNE => VNE is not null ? "given in input" : $"CS-22, 0.9 VD, category {(VelocitaMassime.Acrobatico(FattoreCaricoPositivo) ? "A" : "U")}";

    /// <summary>
    /// Velocita vera [m/s] a cui il CL dato regge il fattore di carico dato: V = radice(2 (W/S) n / (rho CL)).
    /// </summary>
    /// <remarks>Con il CL di stallo e la velocita di stallo a quel fattore di carico. In volo rovescio n e CL sono tutti e due negativi: contano i moduli.</remarks>
    public double VelocitaStallo(double fattoreCarico, double cl) => Math.Sqrt(2.0 * Polare.CaricoAlare * Math.Abs(fattoreCarico) / (Polare.Densita * Math.Abs(cl)));

    /// <summary>VD, velocita massima di progetto [m/s]: la piu piccola che la norma ammette per questa VNE.</summary>
    public double VelocitaProgetto => VelocitaDaNonSuperare / VelocitaMassime.RapportoVneVdf;

    /// <summary>VA, velocita di manovra [m/s]: lo stallo al fattore di carico limite positivo, al piu VD.</summary>
    public double VelocitaManovra => Math.Min(VelocitaStallo(FattoreCaricoPositivo, Polare.CLmax), VelocitaProgetto);

    /// <summary>
    /// Punto di lavoro con la velocita data: resistenza D = q S CD(CL), discesa Vz = D V / W, fattore di carico n = q CL / (W/S).
    /// </summary>
    /// <remarks>Null senza velocita: allora e volo librato ad ali livellate, e V viene dalla polare.</remarks>
    public (double Velocita, double Resistenza, double Discesa, double FattoreCarico)? PuntoConVelocita
    {
        get
        {
            if (VelocitaEsercizio is not double velocita || !(velocita > 0.0)) return null;
            double pressioneDinamica = 0.5 * Polare.Densita * velocita * velocita;
            double resistenza = pressioneDinamica * SuperficieAlare * Polare.Punto("Operating point", CLEsercizio).CD;
            return (velocita, resistenza, resistenza * velocita / Peso, pressioneDinamica * CLEsercizio / Polare.CaricoAlare);
        }
    }

    /// <summary>
    /// Raffiche di progetto della CS-22; null senza planata, che porta corda media e pendenza della portanza.
    /// </summary>
    /// <remarks>Pendenza: la mediana sulle planate in trim.</remarks>
    public InviluppoRaffica? Raffiche
    {
        get
        {
            double[] pendenze = [.. (Planata?.PuntiNeutri ?? []).OfType<PuntoNeutro>().Select(punto => punto.PendenzaPortanza * 180.0 / Math.PI).Where(pendenza => pendenza > 0.0).Order()];
            if (Planata is null || pendenze.Length == 0 || !(Planata.CordaRiferimento > 0.0)) return null;
            /* VB = VA anche sopra la VNE: la norma non la vuole piu piccola. Il tetto e VD. */
            return new InviluppoRaffica(Polare.CaricoAlare, Polare.Densita, Planata.CordaRiferimento, pendenze[pendenze.Length / 2],
                VelocitaManovra, VelocitaProgetto, VelocitaStallo(1.0, Polare.CLmax));
        }
    }

    /// <summary>Tolleranza sul CL per dire "sei su un punto notevole": 2% di CLmax.</summary>
    public double ToleranzaCL => 0.02 * Polare.CLmax;
}

/// <summary>
/// Costruisce i diagrammi di prestazione: polare parabolica, odografa, resistenze, V-n.
/// </summary>
/// <remarks>
/// Formule dagli appunti di Luca (polare parabolica, volo librato, odografa) e Raymer cap. 12 e 17.
/// Ogni metodo restituisce un <see cref="Diagramma"/>: solo dati, il disegno e altrove.
/// Velocita: TAS alla densita della polare (con rho0 coincide con la EAS).
/// Con la planata equilibrata (<see cref="DatiPrestazioni.Planata"/>) polare, odografa e resistenze
/// hanno in piu la serie dei punti in trim veri (<see cref="RuoloSerie.PuntiCalcolati"/>), e
/// <see cref="Equilibratore"/> da il diagramma delta_e(V).
/// </remarks>
public static class DiagrammiPrestazioni
{
    private static readonly CultureInfo Formato = CultureInfo.InvariantCulture;

    #region Polare parabolica con punti notevoli e tangente

    /// <summary>
    /// La curva della polare come serie; con la planata equilibrata, piena solo dove ci sono planate in trim.
    /// </summary>
    /// <remarks>
    /// Input: dati, nome della serie, CL iniziale, numero di punti, infittimento vicino all'inizio (picchiata),
    /// coordinate di un punto. Output: una serie, oppure la parte interpolata sulle planate piu i tratti
    /// estrapolati sotto il CL minimo e sopra il massimo, tratteggiati: verso CL = 0 la parabola non ha
    /// nessun punto calcolato che la sostenga.
    /// </remarks>
    private static IEnumerable<SerieDiagramma> SeriePolare(DatiPrestazioni dati, string nome, double clInizio, int numeroPunti,
        bool infittisciInizio, Func<PuntoPolare, PuntoDiagramma> comePunto)
    {
        PolareParabolica polare = dati.Polare;
        PuntoDiagramma[] Tratto(double clIniziale, double clFinale, bool infittisci) => [.. polare.Curva(clIniziale, clFinale, numeroPunti, infittisci).Select(comePunto)];

        if (dati.Planata?.Polare is not PolareEquilibrata interpolazione)
        {
            yield return new SerieDiagramma(nome, RuoloSerie.Principale, Tratto(clInizio, polare.CLmax, infittisciInizio));
            yield break;
        }

        double minimo = Math.Clamp(interpolazione.CLMinimo, clInizio, polare.CLmax), massimo = Math.Clamp(interpolazione.CLMassimo, minimo, polare.CLmax);
        PuntoDiagramma[] Estrapolato(double clIniziale, double clFinale, bool infittisci) =>
            [.. Tratto(clIniziale, clFinale, infittisci).Select(punto => punto with { Descrizione = "EXTRAPOLATED: no trimmed glide here\n" + punto.Descrizione })];

        yield return new SerieDiagramma(nome, RuoloSerie.Principale, Tratto(minimo, massimo, false));
        if (minimo - clInizio > 1e-6)
            yield return new SerieDiagramma("Extrapolated (low CL)", RuoloSerie.FuoriCampo, Estrapolato(clInizio, minimo, infittisciInizio));
        if (polare.CLmax - massimo > 1e-6)
            yield return new SerieDiagramma("Extrapolated (high CL)", RuoloSerie.FuoriCampo, Estrapolato(massimo, polare.CLmax, false));
    }

    /// <summary>
    /// Polare: CL in ordinata, CD in ascissa, con punti notevoli e tangente dall'origine (Emax).
    /// </summary>
    public static Diagramma Polare(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double clInizio = Math.Min(dati.CLmin ?? 0.0, 0.0);

        PuntoDiagramma ComePunto(PuntoPolare punto) => new(punto.CD, punto.CL, Descrivi(punto));

        IEnumerable<SerieDiagramma> curva = SeriePolare(dati, "Parabolic polar", clInizio, 300, false, ComePunto);

        IReadOnlyList<PuntoPolare> notevoli = polare.PuntiNotevoli();
        PuntoPolare efficienzaMassima = notevoli.First(punto => punto.Nome == "Emax");
        var tangente = new SerieDiagramma("Tangent from origin (Emax, gamma min)", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 0, "Origin"), new PuntoDiagramma(1.4 * efficienzaMassima.CD, 1.4 * efficienzaMassima.CL, "Tangent")]);

        PuntoPolare esercizio = polare.Punto(dati.NomePunto, dati.CLEsercizio);
        /* Nel primo istante di una raffica non e una planata: niente gamma, Vx e Vz, e la velocita e quella di volo. */
        PuntoDiagramma lavoro = dati.VelocitaPrimaDellaRaffica is double prima
            ? new(esercizio.CD, esercizio.CL, string.Format(Formato, "{0}\nV = {1:0.0} m/s ({2:0} km/h)\nCL = {3:0.000}\nCD = {4:0.0000}", dati.NomePunto, prima, prima * 3.6, esercizio.CL, esercizio.CD))
            : ComePunto(esercizio);

        return new Diagramma(
            "Parabolic Polar", "CD", "CL", false,
            [.. curva, tangente, .. SerieTrim(dati, punto => (punto.CD, punto.CL))],
            [.. notevoli.Select(punto => new PuntoNotevoleDiagramma(punto.Nome, ComePunto(punto)))],
            lavoro,
            AvvisoSuNotevoli(dati, notevoli));
    }

    #endregion

    #region Odografa del volo librato

    /// <summary>
    /// Odografa del volo librato: Vx in ascissa, Vz (discesa) verso il basso.
    /// </summary>
    /// <remarks>
    /// Da CL = 0 (picchiata in candela, tutta verticale: velocita teorica, non la VNE) a CLmax (stallo).
    /// La retta dall'origine tangente alla curva tocca il punto di Emax (gamma minimo).
    /// </remarks>
    public static Diagramma Odografa(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;

        PuntoDiagramma ComePunto(PuntoPolare punto) => new(punto.VelocitaOrizzontale, punto.VelocitaDiscesa, Descrivi(punto));

        IEnumerable<SerieDiagramma> curva = SeriePolare(dati, "Hodograph", 0.0, 400, true, ComePunto);

        PuntoPolare picchiata = polare.Punto("Vertical dive (CL = 0)", 0.0);
        PuntoPolare efficienzaMassima = polare.Punto("Emax", polare.CLIndiceMassimo(1.0));
        PuntoPolare discesaMinima = polare.DiscesaMinima();
        PuntoPolare stallo = polare.Punto("Stall (CLmax)", polare.CLmax);
        PuntoPolare[] notevoli = [picchiata, efficienzaMassima, discesaMinima, stallo];

        var tangente = new SerieDiagramma("Tangent from origin (gamma min)", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 0, "Origin"),
             new PuntoDiagramma(1.3 * efficienzaMassima.VelocitaOrizzontale, 1.3 * efficienzaMassima.VelocitaDiscesa, "Tangent")]);

        /* Con la velocita data il punto sta fuori dalla curva, che e ad ali livellate: in virata si scende di piu. */
        PuntoDiagramma? esercizio = dati.VelocitaPrimaDellaRaffica is double prima ? PlanataA(polare, prima) : dati.PuntoConVelocita is { } volo && volo.Discesa < volo.Velocita
            ? new PuntoDiagramma(Math.Sqrt(volo.Velocita * volo.Velocita - volo.Discesa * volo.Discesa), volo.Discesa,
                string.Format(Formato, "Operating point, n = {0:0.00}\nV = {1:0.0} m/s ({2:0} km/h)\nCL = {3:0.000}\nVz = {4:0.00} m/s", volo.FattoreCarico, volo.Velocita, volo.Velocita * 3.6, dati.CLEsercizio, volo.Discesa))
            : ComePunto(polare.Punto("Operating point", dati.CLEsercizio));

        return new Diagramma(
            "Hodograph", "Vx [m/s]", "Vz sink [m/s]", true,
            [.. curva, tangente, .. SerieTrim(dati, punto => (punto.VelocitaOrizzontale, punto.VelocitaDiscesa))],
            [.. notevoli.Select(punto => new PuntoNotevoleDiagramma(punto.Nome, ComePunto(punto)))],
            esercizio,
            dati.VelocitaPrimaDellaRaffica is not null ? null : AvvisoSuNotevoli(dati, notevoli));
    }

    /// <summary>
    /// Planata stabile ad ali livellate alla velocita data, sulla curva dell'odografa. Se prima della raffica si virava, la discesa vera era piu grande.
    /// </summary>
    /// <remarks>V scende sempre al crescere di CL: si dimezza l'intervallo fra CL = 0 e CLmax. Null se a quella velocita non si plana: sotto lo stallo o oltre la picchiata.</remarks>
    private static PuntoDiagramma? PlanataA(PolareParabolica polare, double velocita)
    {
        double veloce = 0.0, lento = polare.CLmax;
        if (!(polare.Punto(string.Empty, veloce).Velocita >= velocita && velocita >= polare.Punto(string.Empty, lento).Velocita)) return null;
        for (int i = 0; i < 60; i++)
        {
            double mezzo = 0.5 * (veloce + lento);
            if (polare.Punto(string.Empty, mezzo).Velocita > velocita) veloce = mezzo;
            else lento = mezzo;
        }
        PuntoPolare planata = polare.Punto("Operating point, wings-level glide at the flight speed", lento);
        return new PuntoDiagramma(planata.VelocitaOrizzontale, planata.VelocitaDiscesa, Descrivi(planata));
    }

    #endregion

    #region Coefficiente di portanza, velocita e incidenza

    /// <summary>Rolli delle curve [gradi]: ali livellate e due virate.</summary>
    private static readonly (double Rollio, RuoloSerie Ruolo)[] RolliPortanza = [(0.0, RuoloSerie.Principale), (30.0, RuoloSerie.Secondaria), (60.0, RuoloSerie.Terziaria)];

    /// <summary>
    /// CL necessario a ogni velocita, ad ali livellate e in virata, e l'incidenza che lo da.
    /// </summary>
    /// <remarks>
    /// Portanza = n W, con n = 1 / cos(rollio): CL = 2 n (W/S) / (rho V^2). Ogni curva comincia allo stallo, V = VS1 radice(n),
    /// dove CL = CLmax, e finisce alla VNE. In planata n = cos(gamma), meno dell'1% sotto 1 oltre E = 7.
    /// Asse di destra: alfa, legata a CL dalla retta dei minimi quadrati sulle planate in trim (equilibratore compreso);
    /// senza Glide Trim non c'e, perche la polare parabolica non sa nulla dell'incidenza.
    /// </remarks>
    public static Diagramma Portanza(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double velocitaStallo = VelocitaOrizzontale(dati, polare.CLmax);
        double velocitaFinale = Math.Max(dati.VelocitaDaNonSuperare, 1.5 * velocitaStallo);
        (double Inizio, double Pendenza)? retta = RettaIncidenza(dati);

        PuntoDiagramma ComePunto(string titolo, double velocita, double cl) => new(velocita, cl, titolo + string.Format(Formato,
            "\nV = {0:0.0} m/s ({1:0} km/h)\nCL = {2:0.000}", velocita, velocita * 3.6, cl)
            + (retta is { } r ? string.Format(Formato, "\nAoA = {0:0.00} deg", r.Inizio + r.Pendenza * cl) : string.Empty));
        double CLa(double velocita, double n) => 2.0 * n * polare.CaricoAlare / (polare.Densita * velocita * velocita);

        List<SerieDiagramma> serie = [];
        List<PuntoNotevoleDiagramma> notevoli = [];
        foreach ((double rollio, RuoloSerie ruolo) in RolliPortanza)
        {
            double n = 1.0 / Math.Cos(rollio * Math.PI / 180.0), inizio = velocitaStallo * Math.Sqrt(n);
            if (inizio >= velocitaFinale)
                continue;
            string nome = rollio == 0.0 ? "Wings level (n = 1)" : string.Format(Formato, "Bank {0:0} deg (n = {1:0.00})", rollio, n);
            const int NumeroPunti = 200;
            serie.Add(new SerieDiagramma(nome, ruolo, [.. Enumerable.Range(0, NumeroPunti).Select(i =>
            {
                double velocita = inizio + (velocitaFinale - inizio) * i / (NumeroPunti - 1.0);
                return ComePunto(nome, velocita, CLa(velocita, n));
            })]));
            notevoli.Add(new(rollio == 0.0 ? "Stall VS1" : string.Format(Formato, "Stall {0:0} deg", rollio), ComePunto("Stall, " + nome, inizio, polare.CLmax)));
        }
        serie.Add(new SerieDiagramma("CLmax", RuoloSerie.Riferimento, [new(0.0, polare.CLmax, "CLmax"), new(velocitaFinale, polare.CLmax, "CLmax")]));

        double clEfficienzaMassima = polare.CLIndiceMassimo(1.0), clDiscesaMinima = polare.DiscesaMinima().CL;
        notevoli.Add(new("Emax", ComePunto("Emax", VelocitaOrizzontale(dati, clEfficienzaMassima), clEfficienzaMassima)));
        notevoli.Add(new("Min sink", ComePunto("Min sink", VelocitaOrizzontale(dati, clDiscesaMinima), clDiscesaMinima)));

        PuntoDiagramma? esercizio = dati.CLEsercizio > 0.0 || dati.VelocitaEsercizio is not null
            ? ComePunto(dati.NomePunto, dati.VelocitaDiVolo ?? VelocitaOrizzontale(dati, dati.CLEsercizio), dati.CLEsercizio) : null;

        return new Diagramma("Lift Coefficient, Speed and AoA", "V [m/s]", "CL", false,
            [.. serie, .. SerieTrim(dati, punto => (punto.VelocitaVera, punto.CL))], notevoli, esercizio,
            dati.CLEsercizio > polare.CLmax ? "STALL: CL > CLmax" : null,
            retta is { } asse ? new AsseDestro("AoA [deg]", asse.Inizio, asse.Pendenza) : null);
    }

    /// <summary>
    /// Retta alfa(CL) dei minimi quadrati sulle planate in trim ammissibili.
    /// </summary>
    /// <remarks>Output: alfa a CL = 0 [gradi] e gradi per unita di CL; null senza planata o con meno di due CL diversi.</remarks>
    private static (double Inizio, double Pendenza)? RettaIncidenza(DatiPrestazioni dati)
    {
        if (dati.Planata?.Curva.Ammissibili is not { Count: >= 2 } punti)
            return null;
        double clMedio = punti.Average(punto => punto.CL), alfaMedia = punti.Average(punto => punto.AlfaGradi);
        double varianza = punti.Sum(punto => (punto.CL - clMedio) * (punto.CL - clMedio));
        if (varianza < 1e-9)
            return null;
        double pendenza = punti.Sum(punto => (punto.CL - clMedio) * (punto.AlfaGradi - alfaMedia)) / varianza;
        return (alfaMedia - pendenza * clMedio, pendenza);
    }

    #endregion

    #region Resistenze in volo orizzontale

    /// <summary>
    /// Resistenze in volo orizzontale (n = 1) al variare di V: totale, di profilo e indotta.
    /// </summary>
    /// <remarks>
    /// CL = (W/S) / q; D_profilo = q S CDmin; D_indotta = q S k (CL - CLmd)^2 (con polare
    /// asimmetrica e la parte che dipende dalla portanza). Da VS1 a 4 VS1: con la rotellina
    /// si allarga la vista.
    /// Con la planata equilibrata, i suoi punti hanno D = q S CD = W sin(gamma) alla loro V: in planata
    /// CL = W cos(gamma) / (q S) invece di W / (q S), una differenza sotto lo 0.1% per gamma &lt; 2.5 gradi.
    /// </remarks>
    public static Diagramma Resistenze(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double velocitaStallo = VelocitaOrizzontale(dati, polare.CLmax);

        const int numeroPunti = 300;
        var totale = new List<PuntoDiagramma>(numeroPunti);
        var profilo = new List<PuntoDiagramma>(numeroPunti);
        var indotta = new List<PuntoDiagramma>(numeroPunti);
        for (int i = 0; i < numeroPunti; i++)
        {
            double velocita = velocitaStallo * (1.0 + 3.0 * i / (numeroPunti - 1.0));
            (double resistenzaTotale, double resistenzaProfilo, double resistenzaIndotta, string testo) = ResistenzeA(dati, velocita);
            totale.Add(new PuntoDiagramma(velocita, resistenzaTotale, testo));
            profilo.Add(new PuntoDiagramma(velocita, resistenzaProfilo, testo));
            indotta.Add(new PuntoDiagramma(velocita, resistenzaIndotta, testo));
        }

        PuntoNotevoleDiagramma Notevole(string nome, double cl)
        {
            double velocita = VelocitaOrizzontale(dati, cl);
            (double resistenzaTotale, _, _, string testo) = ResistenzeA(dati, velocita);
            return new PuntoNotevoleDiagramma(nome, new PuntoDiagramma(velocita, resistenzaTotale, testo));
        }

        double clEfficienzaMassima = polare.CLIndiceMassimo(1.0);
        double clPotenzaMinima = polare.CLIndiceMassimo(1.5);

        /* Con la velocita data la resistenza e quella del CL di lavoro, non del CL di volo orizzontale: in virata sta sopra la curva n = 1. */
        double velocitaEsercizio = dati.VelocitaDiVolo ?? VelocitaOrizzontale(dati, Math.Max(dati.CLEsercizio, 1e-6));
        (double resistenzaEsercizio, _, _, string testoEsercizio) = ResistenzeA(dati, velocitaEsercizio);
        if (dati.PuntoConVelocita is { } volo)
            (resistenzaEsercizio, testoEsercizio) = (volo.Resistenza, string.Format(Formato, "n = {0:0.00}\nV = {1:0.0} m/s ({2:0} km/h)\nCL = {3:0.000}\nD = {4:0.0} N", volo.FattoreCarico, velocitaEsercizio, velocitaEsercizio * 3.6, dati.CLEsercizio, volo.Resistenza));
        double clVolo = dati.VelocitaEsercizio is null ? polare.CaricoAlare / (0.5 * polare.Densita * velocitaEsercizio * velocitaEsercizio) : dati.CLEsercizio;

        PuntoPolare[] puntiPerAvviso =
        [
            polare.Punto("Dmin (Emax)", clEfficienzaMassima),
            polare.Punto("Min power", clPotenzaMinima),
            polare.Punto("Stall VS1", polare.CLmax),
        ];

        return new Diagramma(
            "Drag (level flight, n = 1)", "V [m/s]", "D [N]", false,
            [
                new SerieDiagramma("Total drag", RuoloSerie.Principale, totale),
                new SerieDiagramma("Profile drag (CDmin)", RuoloSerie.Secondaria, profilo),
                new SerieDiagramma("Induced drag (lift dependent)", RuoloSerie.Terziaria, indotta),
                .. SerieTrim(dati, punto => (punto.VelocitaVera, 0.5 * punto.Densita * punto.VelocitaVera * punto.VelocitaVera * dati.SuperficieAlare * punto.CD)),
            ],
            [Notevole("Stall VS1", polare.CLmax), Notevole("Dmin (Emax)", clEfficienzaMassima), Notevole("Min power", clPotenzaMinima)],
            new PuntoDiagramma(velocitaEsercizio, resistenzaEsercizio, dati.NomePunto + "\n" + testoEsercizio),
            clVolo > polare.CLmax ? "STALL: CL > CLmax" : PolareParabolica.PuntoVicino(puntiPerAvviso, clVolo, dati.ToleranzaCL)?.Nome);
    }

    /// <summary>Velocita di volo orizzontale (n = 1) al CL dato: V = sqrt(2 (W/S) / (rho CL)).</summary>
    private static double VelocitaOrizzontale(DatiPrestazioni dati, double cl) => dati.VelocitaStallo(1.0, cl);

    /// <summary>Resistenze in volo orizzontale alla velocita V, con il testo per il mouse.</summary>
    private static (double Totale, double Profilo, double Indotta, string Testo) ResistenzeA(DatiPrestazioni dati, double velocita)
    {
        PolareParabolica polare = dati.Polare;
        double pressioneDinamica = 0.5 * polare.Densita * velocita * velocita;
        double cl = polare.CaricoAlare / pressioneDinamica;
        double scarto = cl - polare.CLResistenzaMinima;
        double profilo = pressioneDinamica * dati.SuperficieAlare * polare.CDmin;
        double indotta = pressioneDinamica * dati.SuperficieAlare * polare.K * scarto * scarto;
        double totale = profilo + indotta;
        string testo = string.Format(Formato,
            "V = {0:0.0} m/s ({1:0} km/h)\nCL = {2:0.000}\nD = {3:0.0} N\nD profile = {4:0.0} N\nD induced = {5:0.0} N\nE = {6:0.0}\nP req = {7:0.00} kW",
            velocita, velocita * 3.6, cl, totale, profilo, indotta, dati.Peso / totale, totale * velocita / 1000.0);
        return (totale, profilo, indotta, testo);
    }

    #endregion

    #region Inviluppo di manovra V-n

    /// <summary>
    /// Inviluppo di manovra semplificato (V-n) e fattore di carico del punto di lavoro.
    /// </summary>
    /// <remarks>
    /// Stallo positivo n = rho V^2 CLmax / (2 W/S) fino a VA (dove tocca n+), poi n+ fino a VNE,
    /// lato VNE fino a n-, n- fino a VG e stallo negativo con CLmin (se dato).
    /// Non comprende raffiche ne la distinzione VD/VNE delle norme (CS-22): e il limite
    /// aerodinamico e strutturale di base.
    /// Punto di lavoro: con V data, n = q CL / (W/S) (manovra); senza, volo librato (n = cos gamma).
    /// </remarks>
    public static Diagramma InviluppoVn(DatiPrestazioni dati)
    {
        PolareParabolica polare = dati.Polare;
        double caricoAlare = polare.CaricoAlare;
        double rho = polare.Densita;
        double nPositivo = dati.FattoreCaricoPositivo;
        double nNegativo = dati.FattoreCaricoNegativo;
        double vne = dati.VelocitaDaNonSuperare;

        double FattoreStallo(double velocita, double cl) => rho * velocita * velocita * cl / (2.0 * caricoAlare);
        string Testo(double velocita, double n) => string.Format(Formato, "V = {0:0.0} m/s ({1:0} km/h)\nn = {2:0.00}", velocita, velocita * 3.6, n);

        var bordo = new List<PuntoDiagramma>();

        // Stallo positivo da V = 0 a VA (o a VNE se l'aereo stalla prima di n+).
        double velocitaManovra = Math.Min(dati.VelocitaStallo(nPositivo, polare.CLmax), vne), velocitaStallo = dati.VelocitaStallo(1.0, polare.CLmax);
        const int passi = 80;
        for (int i = 0; i <= passi; i++)
        {
            double velocita = velocitaManovra * i / passi;
            double n = FattoreStallo(velocita, polare.CLmax);
            bordo.Add(new PuntoDiagramma(velocita, n, Testo(velocita, n) + "\nPositive stall (CLmax)"));
        }
        bordo.Add(new PuntoDiagramma(vne, nPositivo, Testo(vne, nPositivo) + "\nn+ limit at VNE"));
        bordo.Add(new PuntoDiagramma(vne, nNegativo, Testo(vne, nNegativo) + "\nn- limit at VNE"));

        var notevoli = new List<PuntoNotevoleDiagramma>
        {
            new("VS1", new PuntoDiagramma(velocitaStallo, 1.0, Testo(velocitaStallo, 1.0) + "\nStall speed at n = 1")),
            new("VA", new PuntoDiagramma(velocitaManovra, FattoreStallo(velocitaManovra, polare.CLmax), Testo(velocitaManovra, FattoreStallo(velocitaManovra, polare.CLmax)) + "\nManoeuvring speed")),
            new("VNE", new PuntoDiagramma(vne, nPositivo, Testo(vne, nPositivo) + "\nNever exceed speed (" + dati.OrigineVNE + ")")),
        };

        if (dati.CLmin is double clMin && clMin < 0)
        {
            // n- fino a VG, poi stallo negativo fino a V = 0.
            double velocitaManovraNegativa = Math.Min(dati.VelocitaStallo(nNegativo, clMin), vne);
            for (int i = passi; i >= 0; i--)
            {
                double velocita = velocitaManovraNegativa * i / passi;
                double n = FattoreStallo(velocita, clMin);
                bordo.Add(new PuntoDiagramma(velocita, n, Testo(velocita, n) + "\nNegative stall (CL min)"));
            }
            notevoli.Add(new("VG", new PuntoDiagramma(velocitaManovraNegativa, nNegativo, Testo(velocitaManovraNegativa, nNegativo) + "\nNegative manoeuvring speed")));
        }
        else
        {
            // Senza CLmin: solo la linea n- fino a V = 0 (stallo negativo non noto).
            bordo.Add(new PuntoDiagramma(0, nNegativo, Testo(0, nNegativo) + "\nn- limit (negative stall unknown: give CL min)"));
        }

        var unitario = new SerieDiagramma("n = 1", RuoloSerie.Riferimento,
            [new PuntoDiagramma(0, 1, "n = 1"), new PuntoDiagramma(vne, 1, "n = 1")]);

        List<SerieDiagramma> serie = [new SerieDiagramma("Manoeuvre envelope", RuoloSerie.Principale, bordo), unitario];
        if (dati.Raffiche is { } raffiche)
        {
            PuntoDiagramma quiete = new(0, 1, "n = 1");
            PuntoDiagramma[] vertici = [.. raffiche.Vertici.Select(vertice => new PuntoDiagramma(vertice.Velocita, vertice.FattoreCarico,
                Testo(vertice.Velocita, vertice.FattoreCarico) + string.Format(Formato, "\nGust {0:+0.0;-0.0} m/s (CS 22.341), k = {1:0.00}", vertice.Raffica, raffiche.Attenuazione)))];
            serie.Add(new SerieDiagramma("Gust envelope (CS-22)", RuoloSerie.Terziaria, [quiete, .. vertici, quiete]));
        }

        // Punto di lavoro.
        double velocitaEsercizio;
        double nEsercizio;
        if (dati.VelocitaEsercizio is double velocitaData)
        {
            velocitaEsercizio = dati.VelocitaDiVolo ?? velocitaData;
            nEsercizio = FattoreStallo(velocitaData, dati.CLEsercizio);
        }
        else
        {
            PuntoPolare librato = polare.Punto("Glide", dati.CLEsercizio);
            velocitaEsercizio = librato.Velocita;
            nEsercizio = Math.Cos(librato.Gamma);
        }

        return new Diagramma(
            dati.Raffiche is null ? "V-n Diagram (manoeuvre)" : "V-n Diagram (manoeuvre and gust)", "V [m/s]", "n", false,
            serie,
            notevoli,
            new PuntoDiagramma(velocitaEsercizio, nEsercizio, dati.NomePunto + "\n" + Testo(velocitaEsercizio, nEsercizio) + string.Format(Formato, "\nCL = {0:0.000}", dati.CLEsercizio)),
            AvvisoVn(dati, velocitaEsercizio, nEsercizio, vne, velocitaManovra));
    }

    #endregion

    #region Deflessione dell'equilibratore di trim

    /// <summary>
    /// Deflessione dell'equilibratore di trim in funzione della velocita, dalla planata equilibrata.
    /// </summary>
    /// <remarks>
    /// Input: dati con la planata equilibrata (<see cref="DatiPrestazioni.Planata"/>); null se manca.
    /// Output: delta_e [gradi] dei punti ammissibili in funzione di V [m/s] (linea e punti), i punti
    /// convergenti ma non ammissibili tratteggiati in grigio (lenti e veloci separati), punti notevoli
    /// Emax e discesa minima.
    /// Punto di lavoro: alla V data (interpolazione lineare fra i punti ammissibili) o, senza V,
    /// al CL di esercizio (interpolazione lineare in CL); assente se cade fuori dai punti ammissibili,
    /// e allora l'avviso lo dice. Segno di delta_e come negli appunti R19 (positivo con il bordo
    /// d'uscita in basso, a picchiare): in un velivolo stabile cresce con V.
    /// </remarks>
    public static Diagramma? Equilibratore(DatiPrestazioni dati)
    {
        if (dati.Planata is not PlanataEquilibrata planata) return null;

        PuntoPlanata[] ammissibili = [.. planata.Curva.Ammissibili.OrderBy(punto => punto.VelocitaVera)];
        PuntoPlanata[] altri = [.. planata.Curva.Punti.Where(punto => punto.Convergente && !punto.Ammissibile).OrderBy(punto => punto.VelocitaVera)];

        PuntoDiagramma ComePunto(PuntoPlanata punto, string titolo) => new(punto.VelocitaVera, punto.DeflessioneGradi, titolo + "\n" + DescriviTrim(punto));

        List<SerieDiagramma> serie =
        [
            new SerieDiagramma("Elevator to trim", RuoloSerie.Principale, [.. ammissibili.Select(punto => ComePunto(punto, "Trimmed glide"))]),
            new SerieDiagramma("Trimmed glides (Glide Trim)", RuoloSerie.PuntiCalcolati, [.. ammissibili.Select(punto => ComePunto(punto, "Trimmed glide"))]),
        ];
        /* Non ammissibili in due tratti separati (sotto e sopra i punti ammissibili): una sola spezzata li unirebbe. */
        double velocitaMinimaAmmissibile = ammissibili.Length > 0 ? ammissibili[0].VelocitaVera : double.PositiveInfinity;
        PuntoPlanata[] lenti = [.. altri.Where(punto => punto.VelocitaVera < velocitaMinimaAmmissibile)];
        PuntoPlanata[] veloci = [.. altri.Where(punto => punto.VelocitaVera >= velocitaMinimaAmmissibile)];
        if (lenti.Length > 0)
            serie.Add(new SerieDiagramma("NOT admissible (slow)", RuoloSerie.FuoriCampo, [.. lenti.Select(punto => ComePunto(punto, "NOT admissible: " + string.Join(" ", punto.Motivi)))]));
        if (veloci.Length > 0)
            serie.Add(new SerieDiagramma("NOT admissible (fast)", RuoloSerie.FuoriCampo, [.. veloci.Select(punto => ComePunto(punto, "NOT admissible: " + string.Join(" ", punto.Motivi)))]));

        List<PuntoNotevoleDiagramma> notevoli = [];
        if (planata.EfficienzaMassima is PuntoPlanata efficienzaMassima) notevoli.Add(new("Emax", ComePunto(efficienzaMassima, "Emax")));
        if (planata.DiscesaMinima is PuntoPlanata discesaMinima) notevoli.Add(new("Min sink", ComePunto(discesaMinima, "Min sink")));

        /* Punto di lavoro: interpolazione lineare in V (se data) o in CL fra i punti ammissibili. */
        PuntoDiagramma? esercizio = null;
        string? avviso = ammissibili.Length == 0 ? "NO TRIMMED GLIDE" : null;
        if (ammissibili.Length >= 2)
        {
            double? velocitaLavoro = dati.VelocitaDiVolo;
            double? deflessione = null;
            if (velocitaLavoro is double velocita)
            {
                deflessione = Interpola(ammissibili, punto => punto.VelocitaVera, velocita, punto => punto.DeflessioneGradi);
            }
            else
            {
                /* CL decresce con V: si cerca il tratto che contiene il CL di esercizio. */
                velocitaLavoro = Interpola(ammissibili, punto => punto.CL, dati.CLEsercizio, punto => punto.VelocitaVera);
                deflessione = Interpola(ammissibili, punto => punto.CL, dati.CLEsercizio, punto => punto.DeflessioneGradi);
            }

            if (velocitaLavoro is double velocitaEsercizio && deflessione is double deflessioneEsercizio)
                esercizio = new PuntoDiagramma(velocitaEsercizio, deflessioneEsercizio, string.Format(Formato,
                    "Operating point (interpolated)\nV = {0:0.0} m/s ({1:0} km/h)\ndelta_e = {2:0.00} deg", velocitaEsercizio, velocitaEsercizio * 3.6, deflessioneEsercizio));
            else
                avviso = "OUTSIDE TRIMMED RANGE";
        }

        return new Diagramma(
            "Elevator to Trim", "V [m/s]", "delta_e [deg]", false,
            serie, notevoli, esercizio, avviso);
    }

    /// <summary>
    /// Interpolazione lineare di y(x) sui punti, nel primo tratto che contiene x; null se x e fuori.
    /// </summary>
    private static double? Interpola(IReadOnlyList<PuntoPlanata> punti, Func<PuntoPlanata, double> ascissa, double x, Func<PuntoPlanata, double> ordinata)
    {
        for (int i = 1; i < punti.Count; i++)
        {
            double ascissaPrecedente = ascissa(punti[i - 1]), ascissaSuccessiva = ascissa(punti[i]);
            if (x < Math.Min(ascissaPrecedente, ascissaSuccessiva) || x > Math.Max(ascissaPrecedente, ascissaSuccessiva) || ascissaPrecedente == ascissaSuccessiva) continue;
            double frazione = (x - ascissaPrecedente) / (ascissaSuccessiva - ascissaPrecedente);
            return ordinata(punti[i - 1]) + frazione * (ordinata(punti[i]) - ordinata(punti[i - 1]));
        }
        return null;
    }

    /// <summary>
    /// Punti in trim della planata equilibrata come serie di punti (vuota senza planata).
    /// </summary>
    /// <remarks>Input: dati e coordinate (x, y) di ogni punto ammissibile. Output: zero o una serie.</remarks>
    private static IEnumerable<SerieDiagramma> SerieTrim(DatiPrestazioni dati, Func<PuntoPlanata, (double X, double Y)> coordinate)
    {
        if (dati.Planata is not PlanataEquilibrata planata || planata.Curva.Ammissibili.Count == 0) yield break;
        yield return new SerieDiagramma("Trimmed glides (Glide Trim)", RuoloSerie.PuntiCalcolati,
            [.. planata.Curva.Ammissibili.Select(punto =>
            {
                (double x, double y) = coordinate(punto);
                return new PuntoDiagramma(x, y, "Trimmed glide\n" + DescriviTrim(punto));
            })]);
    }

    /// <summary>Testo del mouse per una planata equilibrata: tutti i valori, una riga ciascuno.</summary>
    private static string DescriviTrim(PuntoPlanata punto) => string.Format(Formato,
        "V = {0:0.0} m/s ({1:0} km/h)\nAoA = {2:0.00} deg\ndelta_e = {3:0.00} deg\ngamma = {4:0.00} deg (down)\ntheta = {5:0.00} deg\nVz = {6:0.000} m/s\nE = {7:0.00}\nCL = {8:0.0000}\nCD = {9:0.00000}",
        punto.VelocitaVera, punto.VelocitaVera * 3.6, punto.AlfaGradi, punto.DeflessioneGradi, punto.GammaGradi, punto.ThetaGradi, punto.VelocitaDiscesa, punto.Efficienza, punto.CL, punto.CD);

    #endregion

    #region Testi del mouse e avvisi

    /// <summary>Testo del mouse per un punto della polare: tutti i valori, una riga ciascuno.</summary>
    private static string Descrivi(PuntoPolare punto)
    {
        string testo = string.Format(Formato,
            "{0}CL = {1:0.0000}\nCD = {2:0.00000}\nE = CL/CD = {3:0.00}\ngamma = {4:0.00} deg (down)",
            string.IsNullOrEmpty(punto.Nome) ? string.Empty : punto.Nome + "\n",
            punto.CL, punto.CD, punto.Efficienza, punto.GammaDiscesa * 180.0 / Math.PI);

        if (punto.Velocita > 0)
            testo += string.Format(Formato, "\nV = {0:0.0} m/s ({1:0} km/h)\nVx = {2:0.00} m/s\nVz = {3:0.000} m/s",
                punto.Velocita, punto.Velocita * 3.6, punto.VelocitaOrizzontale, punto.VelocitaDiscesa);
        return testo;
    }

    /// <summary>Stallo se CL supera CLmax, altrimenti il punto notevole vicino (entro il 2% di CLmax).</summary>
    private static string? AvvisoSuNotevoli(DatiPrestazioni dati, IEnumerable<PuntoPolare> notevoli)
    {
        if (dati.CLEsercizio > dati.Polare.CLmax) return "STALL: CL > CLmax";
        if (dati.CLmin is double clMin && dati.CLEsercizio < clMin) return "STALL: CL < CL min";
        return PolareParabolica.PuntoVicino(notevoli, dati.CLEsercizio, dati.ToleranzaCL)?.Nome;
    }

    /// <summary>Avviso del V-n: limiti superati, poi vicinanza a VA.</summary>
    private static string? AvvisoVn(DatiPrestazioni dati, double velocita, double n, double vne, double velocitaManovra)
    {
        if (dati.CLEsercizio > dati.Polare.CLmax) return "STALL: CL > CLmax";
        if (n > dati.FattoreCaricoPositivo) return "OVER n+ LIMIT";
        if (n < dati.FattoreCaricoNegativo) return "OVER n- LIMIT";
        if (Math.Max(velocita, dati.VelocitaEsercizio ?? velocita) > vne) return "OVER VNE";
        if (Math.Abs(velocita - velocitaManovra) < 0.02 * velocitaManovra) return "VA";
        return null;
    }

    #endregion
}
