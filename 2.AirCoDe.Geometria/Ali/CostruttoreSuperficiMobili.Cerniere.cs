using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Profili;
using AirCoDe.Geometria.Unita;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// La linea di cerniera di una superficie mobile, al suo posto sul velivolo, con la superficie a zero.
/// </summary>
/// <remarks>
/// Metri, terna Rhino. Ala = nome della superficie portante. Asse: dal lato radice al lato estremita, o alla centina dove comincia la punta che gira. Indietro: unitario, normale all'asse,
/// verso il bordo d'uscita. Alto: unitario, normale ai due, verso il dorso; per la deriva e il dorso della superficie distesa, portato in opera.
/// Raggi: quelli del naso ai due capi, 0 = senza naso. Il naso vero puo essere piu grande fino al 4%, se il taglio dell'ala ha
/// avuto bisogno di un ritocco.
/// </remarks>
public sealed record LineaCerniera(string Ala, SuperficieMobile Mobile, bool Destra, Line Asse, Vector3d Indietro, Vector3d Alto, double RaggioInizio, double RaggioFine)
{
    #region Punti e raggi lungo la cerniera

    /// <summary>Punto della cerniera, in frazione della sua lunghezza dal lato radice.</summary>
    public Point3d Punto(double frazione) => Asse.PointAt(frazione);

    /// <summary>Raggio del naso, in frazione della lunghezza della cerniera dal lato radice.</summary>
    public double Raggio(double frazione) => (1.0 - frazione) * RaggioInizio + frazione * RaggioFine;

    #endregion

    #region Deflessione e spostamento

    /// <summary>Deflessione con il segno di questa semiala: l'alettone sinistro va al contrario del destro.</summary>
    public double DeflessioneGradi => !Destra && Mobile.Antisimmetrica ? -Mobile.DeflessioneGradi : Mobile.DeflessioneGradi;

    /// <summary>Rotazione attorno alla cerniera: positiva con il bordo d'uscita verso il ventre, su tutte e due le semiali.</summary>
    public Transform Rotazione(double gradi)
    {
        /* Una rotazione positiva attorno all'asse sposta Indietro verso asse x Indietro: deve andare contro Alto. */
        double verso = Vector3d.CrossProduct(Asse.Direction, Indietro) * Alto > 0.0 ? -1.0 : 1.0;
        return Transform.Rotation(verso * gradi * Math.PI / 180.0, Asse.Direction, Asse.From);
    }

    /// <summary>La stessa linea spostata, ruotata o specchiata.</summary>
    internal LineaCerniera Trasformata(Transform trasformazione)
    {
        Line asse = Asse;
        asse.Transform(trasformazione);
        Vector3d indietro = Indietro, alto = Alto;
        indietro.Transform(trasformazione);
        alto.Transform(trasformazione);
        return this with { Asse = asse, Indietro = indietro, Alto = alto };
    }

    #endregion
}

public static partial class CostruttoreSuperficiMobili
{
    #region Linee di cerniera in opera

    /// <summary>
    /// Le linee di cerniera di una superficie portante, al loro posto sul velivolo.
    /// </summary>
    /// <remarks>
    /// Input: i dati di Wing Definition, Horizontal Tail o Vertical Tail; tolleranza in METRI. Output: una linea per superficie mobile e per
    /// semiala, prima la destra e poi la sinistra; vuoto se non ci sono superfici mobili o se l'ala non si costruisce (spiegato in diagnostica).
    /// Sono le stesse linee attorno a cui <see cref="Costruisci"/> taglia e ruota le parti mobili.
    /// </remarks>
    public static IReadOnlyList<LineaCerniera> LineeCerniera(AlaConProfili dato, double tolleranza, IDiagnostica diagnostica)
    {
        if (dato.Definizione.Mobili.Count == 0)
            return [];

        AlaConProfili distesa = Distesa(dato, out Transform? inPosizione);
        if (!distesa.ProvaProfiliSezioni([], diagnostica, out ProfiloAla[] profili)
            || CostruttoreAla.CostruisciInMetri(distesa, profili, true, tolleranza * UnitaDocumento.UnMetro(), diagnostica, out _) is not { } risultato)
            return [];

        /* Il piano XZ di OpenVSP e, nella terna Rhino, il piano YZ. */
        Transform specchio = Transform.Mirror(Plane.WorldYZ);
        List<LineaCerniera> linee = [];
        foreach (LineaCerniera linea in LineeDistese(distesa.Definizione, risultato, diagnostica))
        {
            LineaCerniera destra = inPosizione is { } posizione ? linea.Trasformata(posizione) : linea;
            linee.Add(destra);
            if (distesa.Definizione.Simmetrica)
                linee.Add(destra.Trasformata(specchio) with { Destra = false });
        }
        return linee;
    }

    /// <summary>
    /// La stessa superficie portante distesa, cioe senza la rotazione attorno a X della deriva.
    /// </summary>
    /// <remarks>
    /// Output: dati con RotazioneXGradi = 0 e movimento che riporta in opera cio che si costruisce su di loro, null se non serve.
    /// La superficie ruota attorno alla sua radice; l'asse X di OpenVSP e l'asse Y di Rhino, con lo stesso verso.
    /// </remarks>
    public static AlaConProfili Distesa(AlaConProfili dato, out Transform? inPosizione)
    {
        inPosizione = null;
        DefinizioneAla ala = dato.Definizione;
        if (ala.RotazioneXGradi == 0.0)
            return dato;

        inPosizione = Transform.Rotation(ala.RotazioneXGradi * Math.PI / 180.0, Vector3d.YAxis, CostruttoreAla.PuntoRhino(ala.PosizioneRadice));
        return dato with { Definizione = ala with { RotazioneXGradi = 0.0 } };
    }

    #endregion

    #region Linee di cerniera della semiala destra distesa

    /// <summary>Le linee di cerniera sulla semiala destra distesa, una per superficie mobile.</summary>
    /// <remarks>Input: ala distesa con la sua geometria, in metri, superficie compresa. Output: vuoto se manca la superficie.</remarks>
    internal static IReadOnlyList<LineaCerniera> LineeDistese(DefinizioneAla ala, RisultatoAla risultato, IDiagnostica diagnostica)
    {
        if (risultato.Superfici.Count == 0)
            return [];

        List<LineaCerniera> linee = [];
        foreach (SuperficieMobile mobile in ala.Mobili)
        {
            Stazione inizio = StazioneA(ala, risultato, mobile.InizioApertura), fine = StazioneA(ala, risultato, mobile.FineCerniera);
            (Line cerniera, double raggioInizio, double raggioFine) = AsseNaso(mobile, inizio, fine, [risultato.Superfici[0]], diagnostica);
            Vector3d asse = cerniera.Direction, corda = inizio.VersoCorda + fine.VersoCorda;
            if (!asse.Unitize())
                continue;
            Vector3d indietro = corda - (corda * asse) * asse;
            if (!indietro.Unitize())
                continue;
            Vector3d alto = Vector3d.CrossProduct(asse, indietro);
            if (alto * (inizio.Alto + fine.Alto) < 0.0)
                alto = -alto;
            linee.Add(new LineaCerniera(ala.Nome, mobile, true, cerniera, indietro, alto, raggioInizio, raggioFine));
        }
        return linee;
    }

    /// <summary>
    /// Quote di ventre e dorso su una retta, misurate da un suo punto.
    /// </summary>
    /// <remarks>
    /// Input: superfici o solidi della semiala, punto, verso unitario, quanto cercare sopra e sotto; metri. Output: null se la retta non
    /// incontra dorso e ventre.
    /// </remarks>
    internal static (double Sotto, double Sopra)? QuoteSuVerticale(IReadOnlyList<Brep> semiala, Point3d punto, Vector3d alto, double portata)
    {
        LineCurve verticale = new(punto - alto * portata, punto + alto * portata);
        List<double> quote = [];
        foreach (Brep forma in semiala)
            if (Intersection.CurveBrep(verticale, forma, 1e-6, out _, out Point3d[] punti))
                quote.AddRange(punti.Select(incrocio => (incrocio - punto) * alto));
        if (quote.Count < 2) return null;
        (double sotto, double sopra) = (quote.Min(), quote.Max());
        return sopra - sotto > 1e-6 ? (sotto, sopra) : null;
    }

    #endregion
}
