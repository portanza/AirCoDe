using AirCoDe.Geometria.Riferimenti;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Equilibrio;

/// <summary>
/// Una quota lineare disegnata in 3D: linea di quota, linee di richiamo, frecce, testo.
/// </summary>
/// <remarks>
/// Come una quota del disegno tecnico, ma fatta di geometria semplice (linee, coni, TextDot)
/// cosi GH2 la mostra in anteprima con il colore dei metadati e si legge da ogni vista.
/// </remarks>
public sealed record Quota(Line LineaQuota, Line[] LineeRichiamo, Mesh[] Frecce, TextDot Testo);

/// <summary>
/// Costruisce quote lineari fra due punti, misurate lungo un asse.
/// </summary>
/// <remarks>
/// Input: punti, asse di misura, direzione e distanza dello scostamento, testo; tutto nelle
/// unita del documento. Output: <see cref="Quota"/>, oppure null se la misura e nulla.
/// </remarks>
public static class GeometriaQuote
{
    /// <summary>Lunghezza delle frecce, in frazione dello scostamento della quota.</summary>
    public const double FrazioneFreccia = 0.35;

    /// <summary>Le linee di richiamo superano la linea di quota di questa frazione dello scostamento.</summary>
    private const double FrazioneSporgenza = 0.15;

    /// <summary>
    /// Quota della distanza fra <paramref name="da"/> e <paramref name="a"/> misurata lungo <paramref name="asse"/>.
    /// </summary>
    /// <remarks>
    /// Input:
    ///   da, a           punti misurati (il primo e di solito il riferimento dei momenti);
    ///   asse            direzione di misura (versore), per esempio l'asse longitudinale;
    ///   verso           direzione in cui si sposta la linea di quota (perpendicolare all'asse);
    ///   scostamento     distanza della linea di quota da <paramref name="da"/>, lungo <paramref name="verso"/>;
    ///   testo           cosa scrivere ("l_H = 4.512 m");
    ///   punta           lunghezza dei coni delle frecce (null = 35% dello scostamento), come
    ///                   Arrow Size delle terne; il raggio del cono e un terzo.
    /// Output: la quota; null se la distanza lungo l'asse e minore della tolleranza.
    /// La linea di quota va da P1 = da + verso*scostamento a P2 = P1 + asse*(a - da)·asse:
    /// la sua lunghezza e proprio la componente della distanza lungo l'asse, cioe il braccio.
    /// </remarks>
    public static Quota? Lineare(Point3d da, Point3d a, Vector3d asse, Vector3d verso, double scostamento, string testo, double tolleranza, double? punta = null)
    {
        asse.Unitize();
        verso.Unitize();

        double misura = (a - da) * asse;
        if (Math.Abs(misura) < tolleranza)
            return null;

        Point3d p1 = da + verso * scostamento;
        Point3d p2 = p1 + asse * misura;

        /* Le linee di richiamo partono dai punti misurati e superano di poco la linea di quota. */
        double sporgenza = FrazioneSporgenza * Math.Abs(scostamento);
        Vector3d oltre = verso * Math.Sign(scostamento == 0.0 ? 1.0 : scostamento) * sporgenza;
        Line[] richiami = [new Line(da, p1 + oltre), new Line(a, p2 + oltre)];

        /* Frecce dentro la quota, con il vertice sulle linee di richiamo. Se la quota e piu corta
           di due frecce si accorciano, cosi non si sovrappongono. */
        Vector3d versoMisura = asse * Math.Sign(misura);
        double lunghezzaFreccia = Math.Min(punta ?? FrazioneFreccia * Math.Abs(scostamento), 0.4 * Math.Abs(misura));
        Mesh[] frecce = lunghezzaFreccia > tolleranza
            ? [GeometriaTerne.Punta(p1, -versoMisura, lunghezzaFreccia), GeometriaTerne.Punta(p2, versoMisura, lunghezzaFreccia)]
            : [];

        TextDot etichetta = GeometriaTerne.Etichetta(testo, p1 + (p2 - p1) * 0.5);

        return new Quota(new Line(p1, p2), richiami, frecce, etichetta);
    }
}
