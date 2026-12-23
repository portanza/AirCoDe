using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Unita;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Geometria Rhino di un'ala: profili collocati, piani di sezione, bordi, superficie facoltativa.
/// </summary>
/// <remarks>
/// Tutto e nella terna di Rhino. Le liste per sezione vanno dalla radice all'estremita della
/// semiala destra; i profili della semiala sinistra (se l'ala e simmetrica) sono a parte,
/// cosi chi costruisce la propria superficie sceglie cosa usare.
/// </remarks>
public sealed record RisultatoAla(
    IReadOnlyList<Curve> ProfiliDestra,
    IReadOnlyList<Curve> ProfiliSinistra,
    IReadOnlyList<Plane> PianiSezione,
    IReadOnlyList<Line> Corde,
    Curve BordoEntrata,
    Curve BordoUscita,
    Curve LineaQuartiCorda,
    IReadOnlyList<Brep> Superfici);

/// <summary>
/// Costruisce la geometria Rhino di un'ala dalle sezioni calcolate nel dominio e dalle curve dei profili.
/// </summary>
/// <remarks>
/// Input: sezioni di <see cref="CalcolatoreSezioniAla"/> (terna OpenVSP), curve dei profili
/// con la loro linea di corda (come escono da Airfoil From File), simmetria, scelta della superficie.
/// Output: <see cref="RisultatoAla"/>.
/// Le curve dei profili NON vengono ricampionate: ogni curva viene solo scalata in modo
/// uniforme e spostata rigidamente, quindi conserva la sua qualita (continuita, naso) e i
/// suoi punti di controllo.
/// </remarks>
public static class CostruttoreAla
{
    #region Collocazione dei profili e costruzione dell'ala

    /// <summary>
    /// Colloca i profili sulle sezioni e, se richiesto, costruisce la superficie.
    /// </summary>
    /// <remarks>
    /// Input: sezioni (NumeroSezioni), profili e corde (una coppia per sezione, oppure una
    /// sola coppia valida per tutte), simmetria, superficie si/no, tolleranza del documento.
    /// Output: risultato, o null se un dato impedisce di costruire (spiegato in diagnostica).
    /// </remarks>
    public static RisultatoAla? Costruisci(
        IReadOnlyList<SezioneAla> sezioni,
        IReadOnlyList<Curve> profili,
        IReadOnlyList<Line> lineeCorda,
        bool simmetrica,
        bool costruisciSuperficie,
        double tolleranza,
        IDiagnostica diagnostica)
    {
        if (profili.Count != lineeCorda.Count)
        {
            diagnostica.Errore("Profili e corde", "Serve una linea di corda per ogni curva di profilo.");
            return null;
        }

        if (profili.Count != 1 && profili.Count != sezioni.Count)
        {
            diagnostica.Errore("Numero di profili",
                $"Servono 1 profilo (uguale per tutte le sezioni) oppure {sezioni.Count} (radice + uno per tratto); ne sono arrivati {profili.Count}.");
            return null;
        }

        List<Curve> profiliDestra = new(sezioni.Count);
        List<Plane> piani = new(sezioni.Count);
        List<Line> corde = new(sezioni.Count);

        for (int i = 0; i < sezioni.Count; i++)
        {
            /* Un profilo solo: vale per tutte le sezioni. */
            int indiceProfilo = profili.Count == 1 ? 0 : i;

            if (!ProvaPianoProfilo(profili[indiceProfilo], lineeCorda[indiceProfilo], tolleranza, out Plane pianoOrigine))
            {
                diagnostica.Errore("Profilo non piano",
                    $"Il profilo {indiceProfilo} non sta in un piano o la sua corda e nulla: non si sa come orientarlo.");
                return null;
            }

            Plane pianoSezione = PianoSezione(sezioni[i]);
            double scala = sezioni[i].Corda / lineeCorda[indiceProfilo].Length;

            /* Prima la scala attorno al bordo d'entrata del profilo, poi lo spostamento
               (rotazione + traslazione) dal piano del profilo al piano della sezione.
               Nel prodotto di trasformazioni si applica per prima quella a destra. */
            Transform collocazione = Transform.PlaneToPlane(pianoOrigine, pianoSezione) * Transform.Scale(pianoOrigine.Origin, scala);

            Curve profilo = profili[indiceProfilo].DuplicateCurve();
            profilo.Transform(collocazione);

            profiliDestra.Add(profilo);
            piani.Add(pianoSezione);
            corde.Add(new Line(pianoSezione.Origin, pianoSezione.Origin + pianoSezione.XAxis * sezioni[i].Corda));
        }

        /* I bordi sono rettilinei su ogni tratto: una polilinea li descrive esattamente. */
        Curve bordoEntrata = new PolylineCurve(corde.Select(corda => corda.From));
        Curve bordoUscita = new PolylineCurve(corde.Select(corda => corda.To));

        /* Linea dei fuochi dei profili: il quarto di corda di ogni sezione (teoria dei profili
           sottili, subsonico). Anche lei e rettilinea su ogni tratto. */
        Curve lineaQuartiCorda = new PolylineCurve(corde.Select(corda => corda.PointAt(0.25)));

        List<Curve> profiliSinistra = simmetrica ? [.. profiliDestra.Select(Specchia)] : [];

        List<Brep> superfici = costruisciSuperficie
            ? CostruisciSuperfici(profiliDestra, profiliSinistra, corde, diagnostica)
            : [];

        return new RisultatoAla(profiliDestra, profiliSinistra, piani, corde, bordoEntrata, bordoUscita, lineaQuartiCorda, superfici);
    }

    /// <summary>
    /// Costruisce l'ala in metri partendo dai dati di Wing Definition e dai profili scelti.
    /// </summary>
    /// <remarks>
    /// Input: ala con profili, un profilo per sezione (curve nelle unita del documento),
    /// superficie si/no, tolleranza del documento, diagnostica.
    /// Output: risultato in metri, terna Rhino (o null), e le sezioni del dominio usate.
    /// Le curve arrivano nelle unita del documento: si portano in metri come la definizione,
    /// si costruisce, e chi chiama riporta il risultato nel documento con <see cref="Trasforma"/>
    /// quando deve disegnarlo. Lo usano Wing e i componenti della struttura: cosi la stessa
    /// definizione da sempre la stessa ala.
    /// </remarks>
    public static RisultatoAla? CostruisciInMetri(
        AlaConProfili ala,
        IReadOnlyList<ProfiloAla> profiliSezioni,
        bool costruisciSuperficie,
        double tolleranzaDocumento,
        IDiagnostica diagnostica,
        out IReadOnlyList<SezioneAla> sezioni)
    {
        double unMetro = UnitaDocumento.UnMetro();
        Transform aMetri = UnitaDocumento.AMetri();

        Curve[] profiliMetri = [.. profiliSezioni.Select(profilo =>
        {
            Curve copia = profilo.Curva.DuplicateCurve();
            copia.Transform(aMetri);
            return copia;
        })];

        /* Le corde dei profili, portate in metri come le curve. */
        Line[] lineeCorda = [.. profiliSezioni.Select(profilo => new Line(profilo.Corda.From / unMetro, profilo.Corda.To / unMetro))];

        sezioni = CalcolatoreSezioniAla.Calcola(ala.Definizione);

        return Costruisci(sezioni, profiliMetri, lineeCorda, ala.Definizione.Simmetrica, costruisciSuperficie, tolleranzaDocumento / unMetro, diagnostica);
    }

    #endregion

    #region Piani di profilo e sezione, corda media

    /// <summary>
    /// Piano del profilo come e stato disegnato: origine nel bordo d'entrata, X lungo la
    /// corda, Y verso l'estradosso.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo, sua linea di corda (dal LE al TE), tolleranza.
    /// Output: il piano, false se la curva non e piana o la corda e nulla.
    /// L'estradosso e il lato verso +Z di Rhino: e cosi che Airfoil From File disegna i
    /// profili. L'incidenza data al profilo in Airfoil From File non conta: il piano segue
    /// la corda, e l'orientamento finale lo decidono solo twist e incidenza dell'ala.
    /// </remarks>
    private static bool ProvaPianoProfilo(Curve profilo, Line lineaCorda, double tolleranza, out Plane piano)
    {
        piano = Plane.Unset;

        Vector3d direzioneCorda = lineaCorda.Direction;
        if (!direzioneCorda.Unitize())
            return false;

        if (!profilo.TryGetPlane(out Plane pianoCurva, tolleranza))
            return false;

        Vector3d direzioneSpessore = Vector3d.CrossProduct(pianoCurva.Normal, direzioneCorda);
        if (!direzioneSpessore.Unitize())
            return false;

        if (direzioneSpessore.Z < 0.0)
            direzioneSpessore.Reverse();

        piano = new Plane(lineaCorda.From, direzioneCorda, direzioneSpessore);
        return piano.IsValid;
    }

    /// <summary>
    /// Piano della sezione dell'ala nella terna di Rhino: origine nel bordo d'entrata,
    /// X lungo la corda, Y verso l'estradosso.
    /// </summary>
    public static Plane PianoSezione(SezioneAla sezione)
        => new(
            TerneVelivolo.DaVspARhino(sezione.BordoEntrata).AlPunto3d(),
            TerneVelivolo.DaVspARhino(sezione.DirezioneCorda).AlVettore3d(),
            TerneVelivolo.DaVspARhino(sezione.DirezioneSpessore).AlVettore3d());

    /// <summary>
    /// Corda media aerodinamica come segmento nella terna di Rhino, dal bordo d'entrata al bordo d'uscita.
    /// </summary>
    /// <remarks>Input: MAC calcolata nel dominio (terna OpenVSP). Output: linea in metri, terna Rhino.</remarks>
    public static Line LineaCordaMedia(CordaMediaAerodinamica cordaMedia)
        => new(
            TerneVelivolo.DaVspARhino(cordaMedia.BordoEntrata).AlPunto3d(),
            TerneVelivolo.DaVspARhino(cordaMedia.BordoUscita).AlPunto3d());

    /// <summary>Un punto del dominio (terna OpenVSP) come punto della terna di Rhino.</summary>
    public static Point3d PuntoRhino(Punto3D puntoVsp) => TerneVelivolo.DaVspARhino(puntoVsp).AlPunto3d();

    #endregion

    #region Specchio della semiala e superficie fra le sezioni

    /// <summary>
    /// Specchia una curva rispetto al piano di simmetria del velivolo.
    /// </summary>
    /// <remarks>
    /// Il piano di simmetria XZ di OpenVSP e, nella terna di Rhino, il piano YZ (X = 0).
    /// </remarks>
    private static Curve Specchia(Curve curva)
    {
        Curve specchiata = curva.DuplicateCurve();
        specchiata.Transform(Transform.Mirror(Plane.WorldYZ));
        return specchiata;
    }

    /// <summary>
    /// Superficie di ogni semiala: rigata fra le sezioni.
    /// </summary>
    /// <remarks>
    /// Rigata (<see cref="Rigata"/>) o, se le curve non sono confrontabili, loft "Straight": fra due
    /// sezioni consecutive la superficie e rigata, cioe varia in modo lineare come un tratto trapezio di OpenVSP. Serve da controllo: per la
    /// superficie di dettaglio si usano i profili in uscita con i propri loft.
    /// </remarks>
    private static List<Brep> CostruisciSuperfici(List<Curve> profiliDestra, List<Curve> profiliSinistra, IReadOnlyList<Line> corde, IDiagnostica diagnostica)
    {
        List<Brep> superfici = [];

        /* La rigata unisce i punti allo stesso parametro: oltre il 2% di corda di scarto si avvisa. */
        if (ScartoCorda(profiliDestra, corde) is double scarto and > 0.02)
            diagnostica.Avviso("Superficie", $"A pari parametro i profili delle sezioni differiscono fino al {scarto * 100.0:0.#}% della corda: fra le sezioni la forma e approssimata. Dai a tutti gli Airfoil From File gli stessi punti tolti al bordo d'entrata (LE Points Removed).");

        foreach (List<Curve> semiala in new[] { profiliDestra, profiliSinistra })
        {
            if (semiala.Count < 2)
                continue;

            if (Rigata(semiala) is Brep rigata)
            {
                superfici.Add(rigata);
                continue;
            }

            /* Domini diversi: un profilo chiuso al bordo d'uscita e uno aguzzo o aperto, o una curva di altra origine. */
            diagnostica.Avviso("Superficie", "I profili delle sezioni non sono confrontabili punto per punto (per esempio bordo d'uscita chiuso su uno e aguzzo o aperto sull'altro): uso il loft di Rhino, che puo spostare il bordo d'entrata. Usa la stessa chiusura del bordo d'uscita per tutti i profili.");

            Brep[] superficiLoft = Brep.CreateFromLoft(semiala, Point3d.Unset, Point3d.Unset, LoftType.Straight, false);

            if (superficiLoft is null || superficiLoft.Length == 0)
                diagnostica.Avviso("Loft non riuscito", "Non e stato possibile costruire la superficie fra le sezioni.");
            else
                superfici.AddRange(superficiLoft);
        }

        return superfici;
    }

    /// <summary>
    /// Massima differenza di frazione di corda fra sezioni consecutive allo stesso parametro.
    /// </summary>
    /// <remarks>
    /// Input: sezioni e corde (da bordo d'entrata a bordo d'uscita) nello stesso ordine.
    /// Output: 0-1; zero se i domini sono diversi (la rigata non si usa e c'e gia il suo avviso).
    /// Sui profili dell'MDM-01 vale al massimo 0.7% (22 dic 2026); arriva al 15% se il ricostruttore toglie
    /// un numero di punti molto diverso al bordo d'entrata dei due profili.
    /// </remarks>
    private static double ScartoCorda(List<Curve> sezioni, IReadOnlyList<Line> corde)
    {
        double massimo = 0.0;
        for (int i = 0; i + 1 < Math.Min(sezioni.Count, corde.Count); i++)
        {
            if (!sezioni[i].Domain.EpsilonEquals(sezioni[i + 1].Domain, 1e-9))
                continue;
            for (int k = 0; k <= 60; k++)
            {
                double parametro = sezioni[i].Domain.ParameterAt(k / 60.0);
                massimo = Math.Max(massimo, Math.Abs(
                    corde[i].ClosestParameter(sezioni[i].PointAt(parametro)) - corde[i + 1].ClosestParameter(sezioni[i + 1].PointAt(parametro))));
            }
        }
        return massimo;
    }

    /// <summary>
    /// Superficie rigata che unisce i punti allo stesso parametro di sezioni consecutive.
    /// </summary>
    /// <remarks>
    /// Input: sezioni dalla radice all'estremita. Output: una superficie sola, oppure null se le curve non hanno
    /// tutte lo stesso dominio o se i pezzi non si uniscono (allora si usa il loft).
    /// I profili di Airfoil From File sono costruiti tutti allo stesso modo (dorso 0-1, naso 1-2, ventre 2-3): a
    /// pari parametro stanno a pari frazione di corda, entro lo 0.7%. Il loft di Rhino invece, con profili diversi
    /// a radice ed estremita, abbina male i punti: sulla deriva dell'MDM-01 (63(2)-015 e 63(1)-012, 22 dic 2026) il
    /// bordo d'entrata usciva di 117 mm dalla retta; con la rigata 0.06 mm.
    /// </remarks>
    private static Brep? Rigata(List<Curve> sezioni)
    {
        if (sezioni.Any(curva => !curva.Domain.EpsilonEquals(sezioni[0].Domain, 1e-9)))
            return null;

        List<Brep> pezzi = [];
        for (int i = 0; i + 1 < sezioni.Count; i++)
        {
            if (NurbsSurface.CreateRuledSurface(sezioni[i], sezioni[i + 1])?.ToBrep() is not { IsValid: true } pezzo)
                return null;
            pezzi.Add(pezzo);
        }

        if (pezzi.Count == 1)
            return pezzi[0];
        return Brep.JoinBreps(pezzi, 1e-6) is { Length: 1 } uniti ? uniti[0] : null;
    }

    #endregion

    #region Passaggio alle unita del documento

    /// <summary>
    /// Copia del risultato con tutta la geometria trasformata (di solito la scala metri -> unita del documento).
    /// </summary>
    /// <remarks>
    /// La costruzione lavora in metri come il dominio; il componente poi chiama questo metodo con
    /// <c>UnitaDocumento.DaMetri()</c>. Curve e superfici si duplicano prima di trasformarle,
    /// piani e linee sono strutture e si trasformano sulla copia.
    /// </remarks>
    public static RisultatoAla Trasforma(RisultatoAla risultato, Transform trasformazione)
    {
        Curve CopiaCurva(Curve curva)
        {
            Curve copia = curva.DuplicateCurve();
            copia.Transform(trasformazione);
            return copia;
        }

        Plane CopiaPiano(Plane piano)
        {
            piano.Transform(trasformazione);
            return piano;
        }

        Line CopiaLinea(Line linea)
        {
            linea.Transform(trasformazione);
            return linea;
        }

        Brep CopiaSuperficie(Brep superficie)
        {
            Brep copia = superficie.DuplicateBrep();
            copia.Transform(trasformazione);
            return copia;
        }

        return new RisultatoAla(
            [.. risultato.ProfiliDestra.Select(CopiaCurva)],
            [.. risultato.ProfiliSinistra.Select(CopiaCurva)],
            [.. risultato.PianiSezione.Select(CopiaPiano)],
            [.. risultato.Corde.Select(CopiaLinea)],
            CopiaCurva(risultato.BordoEntrata),
            CopiaCurva(risultato.BordoUscita),
            CopiaCurva(risultato.LineaQuartiCorda),
            [.. risultato.Superfici.Select(CopiaSuperficie)]);
    }

    #endregion
}
