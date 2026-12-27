using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equipaggio;

/// <summary>
/// Come sta seduta una persona ai comandi. Metri e radianti, terna Rhino: naso verso Y negative, sinistra verso X positive, Z in alto.
/// </summary>
/// <remarks>
/// Anche: punto fra le due articolazioni. Inclinazione: dello schienale dalla verticale. Pedali: punto fra le due caviglie. PresaBarra e PresaLeva: centro dei due pugni, la mano destra sulla barra, la sinistra sulla leva.
/// </remarks>
public sealed record DatiPosa(Punto3D Anche, double Statura, double Inclinazione, double MezzaDistanzaPiedi, Punto3D Pedali, Punto3D PresaBarra, Punto3D PresaLeva);

/// <summary>
/// La figura messa seduta: i vertici nuovi di ogni parte, nello stesso ordine, il punto fra gli occhi, le articolazioni, e dove stanno
/// davvero i centri dei due pugni: se il braccio non arriva alla presa chiesta si fermano prima.
/// </summary>
public sealed record FiguraSeduta(IReadOnlyList<IReadOnlyList<Punto3D>> Vertici, Punto3D Occhi, IReadOnlyList<Punto3D> Articolazioni, Punto3D PresaBarra, Punto3D PresaLeva);

/// <summary>
/// Mette seduta ai comandi una figura con lo scheletro.
/// </summary>
/// <remarks>
/// Ogni osso importante ha una rotazione rispetto alla posa di partenza: si trova portando la sua direzione, e un secondo verso che dice
/// quanto e girato su se stesso, dove servono. Le ossa piccole seguono quella da cui dipendono; le dita si chiudono sull'impugnatura.
/// La pelle segue le ossa con i pesi del file: ogni vertice e la media dei posti in cui lo porterebbe ciascun osso.
/// La figura si scala tutta insieme alla statura chiesta. Gomiti e ginocchia si trovano dalle lunghezze vere delle sue ossa.
/// </remarks>
public static class PosaSeduta
{
    #region Misure della posa

    /// <summary>Quanto il collo e la testa restano inclinati, in frazione dello schienale: chi e sdraiato tiene lo sguardo avanti.</summary>
    private const double ParteCollo = 0.45, ParteTesta = 0.22;

    /// <summary>
    /// Curva della schiena da seduti [rad]: il bacino gira piu indietro dello schienale, il torace resta piu avanti, e fra i due la colonna
    /// si piega un poco per vertebra. In piedi la zona dei lombi e incavata, da seduti si spiana e la schiena fa una C.
    /// </summary>
    private const double GiroBacino = 0.28, GiroTorace = -0.22;

    /// <summary>Di quanto le spalle vengono avanti, con le mani sui comandi [rad].</summary>
    private const double SpalleAvanti = 0.20;

    /// <summary>Distanza anca-caviglia in frazione della gamba tutta distesa: la piu corta e la piu lunga possibile.</summary>
    public const double DistensioneMinima = 0.35, DistensioneMassima = 0.985;

    /// <summary>Quanto i gomiti vanno in fuori mentre scendono.</summary>
    private const double AperturaGomiti = 0.15;

    /// <summary>Di quanto si piega ogni falange sull'impugnatura, dalla prima all'ultima [rad]; il pollice meno.</summary>
    private static readonly double[] Dita = [0.95, 1.15, 0.70], Pollice = [0.10, 0.45, 0.50];

    /// <summary>Dal polso al centro dell'impugnatura, in frazione della statura: lungo la mano e verso il palmo.</summary>
    private const double PresaLungo = 0.050, PresaPalmo = 0.020;

    #endregion

    #region Posa

    /// <summary>Mette seduta la figura. Le ossa necessarie devono esserci (<see cref="FiguraArticolata.Mancanti"/>).</summary>
    public static FiguraSeduta Applica(FiguraArticolata figura, DatiPosa posa)
    {
        double scala = posa.Statura / figura.Statura;
        Punto3D[] prima = [.. figura.Ossa.Select(osso => new Punto3D(osso.Articolazione.X * scala, osso.Articolazione.Y * scala, osso.Articolazione.Z * scala))];
        Movimento?[] movimenti = new Movimento?[prima.Length];
        Vettore3D avanti = new(0.0, -1.0, 0.0), dietro = new(0.0, 1.0, 0.0), alto = new(0.0, 0.0, 1.0), sinistra = new(1.0, 0.0, 0.0);

        /* Dove sta un osso dopo il movimento di quello da cui dipende. */
        Punto3D Portato(int osso)
        {
            for (int padre = figura.Ossa[osso].Padre; padre >= 0; padre = figura.Ossa[padre].Padre)
                if (movimenti[padre] is { } movimento) return movimento.Porta(prima[osso]);
            return prima[osso];
        }
        void Muovi(int osso, Rotazione rotazione, Punto3D? dove = null)
        {
            if (osso >= 0) movimenti[osso] = new Movimento(prima[osso], rotazione, dove ?? Portato(osso));
        }

        #region Busto, collo e testa

        int bacino = figura.Radice();
        Punto3D mezzoAnche = Mezzo(prima[figura.Trova(OssoCorpo.Coscia, 1)], prima[figura.Trova(OssoCorpo.Coscia, -1)]);
        /* Il bacino si sposta perche il punto fra le anche vada dove chiesto. */
        movimenti[bacino] = new Movimento(mezzoAnche, Rotazione.AttornoX(posa.Inclinazione + GiroBacino), posa.Anche);
        /* La colonna: le ossa fra il bacino e il collo (o la testa), dal basso in alto, ognuna un poco piu avanti di quella sotto. */
        List<int> colonna = [];
        int cima = figura.Trova(OssoCorpo.Collo) is >= 0 and var collo ? collo : figura.Trova(OssoCorpo.Testa);
        for (int osso = figura.Ossa[cima].Padre; osso >= 0 && osso != bacino; osso = figura.Ossa[osso].Padre) colonna.Insert(0, osso);
        for (int i = 0; i < colonna.Count; i++)
            Muovi(colonna[i], Rotazione.AttornoX(posa.Inclinazione + GiroBacino + (GiroTorace - GiroBacino) * (i + 1.0) / colonna.Count));
        Muovi(figura.Trova(OssoCorpo.Collo), Rotazione.AttornoX(ParteCollo * posa.Inclinazione));
        Muovi(figura.Trova(OssoCorpo.Testa), Rotazione.AttornoX(ParteTesta * posa.Inclinazione));

        #endregion

        #region Gambe

        foreach (int lato in new[] { 1, -1 })
        {
            int coscia = figura.Trova(OssoCorpo.Coscia, lato), gamba = figura.Trova(OssoCorpo.Gamba, lato), piede = figura.Trova(OssoCorpo.Piede, lato), punta = figura.Trova(OssoCorpo.Punta, lato);
            double sopra = prima[coscia].DistanzaDa(prima[gamba]), sotto = prima[gamba].DistanzaDa(prima[piede]);
            Punto3D anca = Portato(coscia), caviglia = Caviglia(anca, posa, lato, sopra + sotto);
            Punto3D ginocchio = Piega(anca, caviglia, sopra, sotto, alto + sinistra * (0.25 * lato), out Vettore3D rotula);

            Muovi(coscia, Rotazione.Fra(prima[gamba].Meno(prima[coscia]), avanti, ginocchio.Meno(anca), rotula), anca);
            Muovi(gamba, Rotazione.Fra(prima[piede].Meno(prima[gamba]), avanti, caviglia.Meno(ginocchio), rotula), ginocchio);
            /* La pianta del piede sul pedale: la punta guarda in alto e in avanti. */
            Vettore3D versoPunta = punta >= 0 ? prima[punta].Meno(prima[piede]) : avanti * 0.9 - alto * 0.4;
            Vettore3D orizzontale = new(versoPunta.X, versoPunta.Y, 0.0);
            Muovi(piede, Rotazione.Fra(orizzontale, alto, avanti * 0.55 + alto * 0.83, dietro), caviglia);
        }

        #endregion

        #region Braccia e mani

        Punto3D presaBarra = posa.PresaBarra, presaLeva = posa.PresaLeva;
        foreach ((int lato, Punto3D presa) in new[] { (-1, posa.PresaBarra), (1, posa.PresaLeva) })
        {
            int braccio = figura.Trova(OssoCorpo.Braccio, lato), avambraccio = figura.Trova(OssoCorpo.Avambraccio, lato), mano = figura.Trova(OssoCorpo.Mano, lato);
            double sopra = prima[braccio].DistanzaDa(prima[avambraccio]), sotto = prima[avambraccio].DistanzaDa(prima[mano]);
            if (figura.Trova(OssoCorpo.Clavicola, lato) is >= 0 and var clavicola && figura.Ossa[clavicola].Padre is >= 0 and var torace && movimenti[torace] is { } sopraTorace)
                Muovi(clavicola, sopraTorace.Rotazione.Dopo(Rotazione.Attorno(alto, -lato * SpalleAvanti)));
            Punto3D spalla = Portato(braccio);
            Vettore3D pollice = (alto + dietro * 0.25).Normalizza(), versoMano = avanti;
            Punto3D polso = presa, gomito = spalla;
            Vettore3D punta = dietro;
            /* La mano continua l'avambraccio, che dipende da dove sta il polso: pochi giri bastano. */
            for (int giro = 0; giro < 6; giro++)
            {
                versoMano = Perpendicolare(versoMano, pollice);
                Vettore3D palmo = lato < 0 ? pollice.Vettoriale(versoMano) : versoMano.Vettoriale(pollice);
                polso = presa.Trasla(versoMano, -PresaLungo * posa.Statura).Trasla(palmo, -PresaPalmo * posa.Statura);
                Vettore3D braccioTeso = polso.Meno(spalla);
                double massimo = 0.985 * (sopra + sotto);
                if (braccioTeso.Modulo > massimo) polso = spalla.Trasla(braccioTeso.Normalizza(), massimo);
                gomito = Piega(spalla, polso, sopra, sotto, alto * -1.0 + sinistra * (AperturaGomiti * lato), out punta);
                versoMano = (polso.Meno(gomito).Normalizza() + avanti * 0.5).Normalizza();
            }
            versoMano = Perpendicolare(versoMano, pollice);
            Punto3D pugno = polso.Trasla(versoMano, PresaLungo * posa.Statura).Trasla(lato < 0 ? pollice.Vettoriale(versoMano) : versoMano.Vettoriale(pollice), PresaPalmo * posa.Statura);
            if (lato < 0) presaBarra = pugno; else presaLeva = pugno;
            Muovi(braccio, Rotazione.Fra(prima[avambraccio].Meno(prima[braccio]), dietro, gomito.Meno(spalla), punta), spalla);
            Muovi(avambraccio, Rotazione.Fra(prima[mano].Meno(prima[avambraccio]), dietro, polso.Meno(gomito), punta), gomito);

            int indice = figura.Trova(OssoCorpo.Indice, lato), medio = figura.Trova(OssoCorpo.Medio, lato), mignolo = figura.Trova(OssoCorpo.Mignolo, lato);
            if (indice < 0 || medio < 0 || mignolo < 0)
            {
                Muovi(mano, movimenti[avambraccio]!.Value.Rotazione, polso);
                continue;
            }
            Vettore3D dito = prima[medio].Meno(prima[mano]).Normalizza(), versoIndice = Perpendicolare(prima[indice].Meno(prima[mignolo]), dito);
            Muovi(mano, Rotazione.Fra(dito, versoIndice, versoMano, pollice), polso);

            /* Le dita girano attorno all'asse che va dal mignolo all'indice, verso il palmo. */
            Vettore3D palmoPrima = lato < 0 ? versoIndice.Vettoriale(dito) : dito.Vettoriale(versoIndice), asse = dito.Vettoriale(palmoPrima);
            int radicePollice = figura.Trova(OssoCorpo.Pollice, lato);
            int[] prime = [indice, medio, mignolo];
            List<int> radici = [];
            foreach (int osso in Enumerable.Range(0, prima.Length).Where(osso => figura.Ossa[osso].Padre == mano))
                /* Qualche scheletro ha anche le ossa del palmo: quelle restano ferme e si piega da quelle dopo. */
                if (prime.Any(dita => figura.Ossa[dita].Padre == osso) || figura.Ossa[osso].Nome.Contains("metacarpal", StringComparison.OrdinalIgnoreCase))
                    radici.AddRange(Enumerable.Range(0, prima.Length).Where(figlio => figura.Ossa[figlio].Padre == osso));
                else
                    radici.Add(osso);
            foreach (int radice in radici)
                Chiudi(radice, 0, radice == radicePollice ? Pollice : Dita, movimenti[mano]!.Value.Rotazione);

            void Chiudi(int osso, int falange, double[] angoli, Rotazione finora)
            {
                if (falange >= angoli.Length) return;
                Rotazione piegata = finora.Dopo(Rotazione.Attorno(asse, angoli[falange]));
                Muovi(osso, piegata);
                foreach (int figlio in Enumerable.Range(0, prima.Length).Where(altro => figura.Ossa[altro].Padre == osso)) Chiudi(figlio, falange + 1, angoli, piegata);
            }
        }

        #endregion

        #region Pelle

        Movimento[] tutti = [.. Enumerable.Range(0, prima.Length).Select(osso =>
        {
            for (int altro = osso; altro >= 0; altro = figura.Ossa[altro].Padre)
                if (movimenti[altro] is { } movimento) return movimento;
            return movimenti[bacino]!.Value;
        })];
        Punto3D Vertice(Punto3D vertice, (int Osso, double Peso)[] pesi)
        {
            Punto3D scalato = new(vertice.X * scala, vertice.Y * scala, vertice.Z * scala);
            double somma = pesi.Sum(voce => voce.Peso);
            if (!(somma > 0.0)) return tutti[bacino].Porta(scalato);
            double x = 0.0, y = 0.0, z = 0.0;
            foreach ((int osso, double peso) in pesi)
            {
                Punto3D portato = tutti[osso].Porta(scalato);
                x += peso * portato.X;
                y += peso * portato.Y;
                z += peso * portato.Z;
            }
            return new Punto3D(x / somma, y / somma, z / somma);
        }
        IReadOnlyList<Punto3D>[] vertici = [.. figura.Parti.Select(parte => (IReadOnlyList<Punto3D>)[.. parte.Vertici.Select((vertice, i) => Vertice(vertice, parte.Pesi[i]))])];

        /* Senza una parte che sia gli occhi: a meta altezza della testa, davanti. */
        Punto3D[] occhi = [.. Enumerable.Range(0, figura.Parti.Count).Where(i => figura.Parti[i].Tipo == TipoParteFigura.Occhi && vertici[i].Count > 0)
            .Select(i => new Punto3D(vertici[i].Average(p => p.X), vertici[i].Average(p => p.Y), vertici[i].Average(p => p.Z)))];
        Punto3D testa = tutti[figura.Trova(OssoCorpo.Testa)].Porta(prima[figura.Trova(OssoCorpo.Testa)]);
        Rotazione versoTesta = tutti[figura.Trova(OssoCorpo.Testa)].Rotazione;
        Punto3D sguardo = occhi.Length > 0 ? new Punto3D(occhi.Average(p => p.X), occhi.Average(p => p.Y), occhi.Average(p => p.Z))
            : testa.Trasla(versoTesta.Gira(alto), 0.045 * posa.Statura).Trasla(versoTesta.Gira(avanti), 0.05 * posa.Statura);

        #endregion

        return new FiguraSeduta(vertici, sguardo, [.. prima.Select((punto, i) => tutti[i].Porta(punto))], presaBarra, presaLeva);
    }

    #endregion

    #region Articolazioni e rotazioni

    /// <summary>Dove va una caviglia: sui pedali, se la gamba ci arriva, altrimenti piu vicino sulla stessa retta.</summary>
    private static Punto3D Caviglia(Punto3D anca, DatiPosa posa, int lato, double gamba)
    {
        Vettore3D verso = posa.Pedali.Trasla(new Vettore3D(1.0, 0.0, 0.0), lato * posa.MezzaDistanzaPiedi).Meno(anca);
        return anca.Trasla(verso.Normalizza(), Math.Clamp(verso.Modulo, DistensioneMinima * gamba, DistensioneMassima * gamba));
    }

    /// <summary>Gomito o ginocchio: a distanza prima da un capo e seconda dall'altro, dalla parte di verso; fuori = da che parte sporge.</summary>
    private static Punto3D Piega(Punto3D da, Punto3D a, double prima, double seconda, Vettore3D verso, out Vettore3D fuori)
    {
        Vettore3D asse = a.Meno(da);
        double distanza = asse.Modulo, lungo = (distanza * distanza + prima * prima - seconda * seconda) / (2.0 * distanza);
        fuori = Perpendicolare(verso, asse);
        return da.Trasla(asse, lungo / distanza).Trasla(fuori, Math.Sqrt(Math.Max(0.0, prima * prima - lungo * lungo)));
    }

    private static Punto3D Mezzo(Punto3D primo, Punto3D secondo) => primo.Trasla(secondo.Meno(primo), 0.5);

    /// <summary>La parte di un vettore perpendicolare a un altro, lunga 1.</summary>
    private static Vettore3D Perpendicolare(Vettore3D vettore, Vettore3D asse)
    {
        Vettore3D versore = asse.Normalizza();
        return (vettore - versore * vettore.Scalare(versore)).Normalizza();
    }

    /// <summary>Una rotazione, scritta con i tre versori in cui porta gli assi coordinati.</summary>
    private readonly record struct Rotazione(Vettore3D X, Vettore3D Y, Vettore3D Z)
    {
        internal Vettore3D Gira(Vettore3D v) => X * v.X + Y * v.Y + Z * v.Z;

        /// <summary>Prima l'altra, poi questa.</summary>
        internal Rotazione Dopo(Rotazione altra) => new(Gira(altra.X), Gira(altra.Y), Gira(altra.Z));

        internal static Rotazione Attorno(Vettore3D asse, double angolo)
            => new(new Vettore3D(1.0, 0.0, 0.0).RuotaAttorno(asse, angolo), new Vettore3D(0.0, 1.0, 0.0).RuotaAttorno(asse, angolo), new Vettore3D(0.0, 0.0, 1.0).RuotaAttorno(asse, angolo));

        /// <summary>Da in piedi a sdraiato sulla schiena: Z va verso Y.</summary>
        internal static Rotazione AttornoX(double angolo) => Attorno(new Vettore3D(1.0, 0.0, 0.0), -angolo);

        /// <summary>Quella che porta una direzione in un'altra, e il verso di fianco nell'altro verso di fianco.</summary>
        internal static Rotazione Fra(Vettore3D direzione, Vettore3D fianco, Vettore3D nuovaDirezione, Vettore3D nuovoFianco)
        {
            (Vettore3D a, Vettore3D b, Vettore3D c) = Terna(direzione, fianco);
            (Vettore3D d, Vettore3D e, Vettore3D f) = Terna(nuovaDirezione, nuovoFianco);
            return new(d * a.X + e * b.X + f * c.X, d * a.Y + e * b.Y + f * c.Y, d * a.Z + e * b.Z + f * c.Z);
        }

        private static (Vettore3D, Vettore3D, Vettore3D) Terna(Vettore3D direzione, Vettore3D fianco)
        {
            Vettore3D primo = direzione.Normalizza(), secondo = Perpendicolare(fianco, primo);
            return (primo, secondo, primo.Vettoriale(secondo));
        }
    }

    /// <summary>Rotazione attorno a un'articolazione, che intanto si sposta in un altro posto.</summary>
    private readonly record struct Movimento(Punto3D Prima, Rotazione Rotazione, Punto3D Dopo)
    {
        internal Punto3D Porta(Punto3D punto) => Dopo.Trasla(Rotazione.Gira(punto.Meno(Prima)), 1.0);
    }

    #endregion
}
