using System.Drawing;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Aerodinamica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Riferimenti;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Strutture;

/// <summary>Una freccia: linea, punta, e la frazione del valore piu grande, per il colore.</summary>
public readonly record struct FrecciaCarico(Line Linea, Mesh Punta, double Frazione);

/// <summary>
/// Disegno dei carichi distribuiti e dei flussi di taglio, in metri, terna Rhino.
/// </summary>
public static class GeometriaFlussi
{
    #region Contorno del profilo a una distanza dalla radice

    /// <summary>
    /// Contorni del profilo alle distanze date dalla radice.
    /// </summary>
    /// <remarks>
    /// Input: ala costruita in metri, distanze dalla radice [m] in pianta, asse dell'apertura della semiala destra (terna OpenVSP).
    /// Output: un contorno per distanza, null dove i punti non bastano. Fra due sezioni la superficie e rigata: il punto allo stesso
    /// parametro si interpola in modo lineare nelle coordinate della sezione, senza tagliare la superficie.
    /// </remarks>
    public static IReadOnlyList<ContornoSezione?> Contorni(RisultatoAla ala, IReadOnlyList<double> distanze, Vettore3D asseApertura)
    {
        const int Punti = 120;
        /* Il segmento che chiude un bordo d'uscita spesso sta in fondo al dominio, e un profilo aguzzo non ce l'ha: si usa la parte
           che hanno tutti, altrimenti si accoppierebbero punti diversi. */
        double lunghezza = ala.ProfiliDestra.Min(profilo => profilo.Domain.Length);
        /* Piu fitti dove il profilo curva: la curva di Airfoil From File e gia parametrizzata cosi. */
        (double X, double Y)[][] sezioni = [.. ala.ProfiliDestra.Select((profilo, i) => Enumerable.Range(0, Punti + 1).Select(k =>
        {
            ala.PianiSezione[i].ClosestParameter(profilo.PointAt(profilo.Domain.T0 + lunghezza * k / Punti), out double x, out double y);
            return (x, y);
        }).ToArray())];
        Vector3d asse = TerneVelivolo.DaVspARhino(asseApertura).AlVettore3d();
        double[] posizioni = [.. ala.PianiSezione.Select(piano => (piano.Origin - ala.PianiSezione[0].Origin) * asse)];

        return [.. distanze.Select(distanza =>
        {
            int i = 0;
            while (i < posizioni.Length - 2 && distanza > posizioni[i + 1]) i++;
            double f = Math.Clamp((distanza - posizioni[i]) / (posizioni[i + 1] - posizioni[i]), 0.0, 1.0);
            return ContornoSezione.DaPunti([.. sezioni[i].Zip(sezioni[i + 1], (a, b) => (a.X + f * (b.X - a.X), a.Y + f * (b.Y - a.Y)))]);
        })];
    }

    #endregion

    #region Vettori di carico

    /// <summary>
    /// Carichi distribuiti di una semiala come frecce, una per intervallo, applicate al quarto di corda.
    /// </summary>
    /// <remarks>
    /// Input: carichi elementari, apertura della semiala [m], numero di intervalli, lunghezza disegnata per N/m, carico piu grande
    /// [N/m] per il colore. Output: frecce lunghe quanto il carico per unita di apertura.
    /// </remarks>
    public static IReadOnlyList<FrecciaCarico> Carichi(IReadOnlyList<CaricoElementare> carichi, double apertura, int intervalli, double scala, double massimo)
        => [.. PerMetro(carichi, apertura, intervalli).Where(carico => carico.Forza.Modulo > 1e-3 * massimo).Select(carico =>
        {
            Point3d punto = CostruttoreAla.PuntoRhino(carico.Punto);
            return Freccia(punto, TerneVelivolo.DaVspARhino(carico.Forza).AlVettore3d() * scala, carico.Forza.Modulo / massimo, 0.12);
        })];

    /// <summary>Carico per metro di apertura [N/m] in ogni intervallo, con il suo punto di applicazione medio.</summary>
    public static IReadOnlyList<(Vettore3D Forza, Punto3D Punto)> PerMetro(IReadOnlyList<CaricoElementare> carichi, double apertura, int intervalli)
    {
        double passo = apertura / intervalli;
        return [.. carichi.GroupBy(carico => Math.Clamp((int)(carico.Eta / passo), 0, intervalli - 1)).OrderBy(gruppo => gruppo.Key).Select(gruppo =>
        {
            Vettore3D forza = gruppo.Aggregate(default(Vettore3D), (somma, carico) => somma + carico.Forza) * (1.0 / passo);
            return (forza, new Punto3D(gruppo.Average(carico => carico.Punto.X), gruppo.Average(carico => carico.Punto.Y), gruppo.Average(carico => carico.Punto.Z)));
        })];
    }

    private static FrecciaCarico Freccia(Point3d origine, Vector3d vettore, double frazione, double puntaMassima)
        => new(new Line(origine, vettore), GeometriaTerne.Punta(origine + vettore, vettore, Math.Min(0.25 * vettore.Length, puntaMassima)), frazione);

    #endregion

    #region Flussi di taglio

    /// <summary>
    /// Flussi di taglio di una sezione: un nastro su ogni parete, alto quanto il flusso, e frecce nel suo verso.
    /// </summary>
    /// <remarks>
    /// Input: sezione risolta, altezza disegnata per N/m, flusso piu grande [N/m] per i colori. Output: nastro con i colori ai vertici, da
    /// dividere con <see cref="GeometriaCaricoApertura.PerColore"/>, e frecce. Sul contorno del profilo il nastro sta fuori; sulle anime
    /// verso il bordo d'uscita.
    /// </remarks>
    public static (Mesh Nastro, IReadOnlyList<FrecciaCarico> Frecce) Flussi(SezioneRisolta risolta, double scala, double massimo)
    {
        const int Parti = 4;
        SezioneSottile sezione = risolta.Sezione.Sezione;
        StazioneSollecitata stazione = risolta.Stazione;
        Mesh nastro = new();
        List<FrecciaCarico> frecce = [];
        double centroY = sezione.Nodi.Average(nodo => nodo.Y), percorso = 0.0, passoFrecce = 0.12 * stazione.Corda, prossima = 0.5 * passoFrecce;

        for (int k = 0; k < sezione.Pareti.Count; k++)
        {
            (NodoSezione da, NodoSezione a) = (sezione.Nodi[sezione.Pareti[k].Da], sezione.Nodi[sezione.Pareti[k].A]);
            FlussoParete flusso = risolta.Stato.Flussi[k];
            double tx = (a.X - da.X) / flusso.Lunghezza, ty = (a.Y - da.Y) / flusso.Lunghezza, nx = ty, ny = -tx;
            bool contorno = risolta.Sezione.SulContorno[k];
            /* Fuori dal profilo: lontano dalla linea media; vicino al bordo d'entrata, in avanti. */
            bool verticale = Math.Abs(ty) > Math.Abs(tx);
            bool gira = contorno ? (verticale ? nx > 0.0 : ny * (0.5 * (da.Y + a.Y) - centroY) < 0.0) : (verticale ? nx < 0.0 : ny * (0.5 * (da.Y + a.Y) - centroY) < 0.0);
            if (gira) (nx, ny) = (-nx, -ny);

            Point3d Punto(double s, double altezza) => NelloSpazio(stazione, da.X + tx * s + nx * altezza, da.Y + ty * s + ny * altezza);
            /* Sotto un centesimo di millimetro il nastro non si vede, e darebbe facce di area nulla. */
            const double AltezzaMinima = 1e-5;
            int primo = nastro.Vertices.Count;
            double altezzaPrima = 0.0;
            for (int i = 0; i <= Parti; i++)
            {
                double s = flusso.Lunghezza * i / Parti, valore = Math.Abs(flusso.In(s));
                Color colore = GeometriaCaricoApertura.ColoreScala(valore / massimo);
                nastro.Vertices.Add(Punto(s, 0.0));
                nastro.Vertices.Add(Punto(s, valore * scala));
                nastro.VertexColors.Add(colore);
                nastro.VertexColors.Add(colore);
                bool conPrima = altezzaPrima > AltezzaMinima, conQuesta = valore * scala > AltezzaMinima;
                if (i > 0 && conPrima && conQuesta)
                    nastro.Faces.AddFace(primo + 2 * i - 2, primo + 2 * i, primo + 2 * i + 1, primo + 2 * i - 1);
                else if (i > 0 && (conPrima || conQuesta))
                    nastro.Faces.AddFace(primo + 2 * i - 2, primo + 2 * i, conQuesta ? primo + 2 * i + 1 : primo + 2 * i - 1);
                altezzaPrima = valore * scala;
            }
            nastro.Compact();

            /* Frecce a passo costante lungo il contorno; una a meta di ogni anima. */
            void Freccia(double s)
            {
                double valore = flusso.In(s), lunghezza = Math.Min(0.6 * passoFrecce, contorno ? double.MaxValue : 0.5 * flusso.Lunghezza) * Math.Sign(valore);
                if (Math.Abs(valore) < 0.02 * massimo) return;
                Point3d inizio = Punto(s - 0.5 * lunghezza, Math.Abs(valore) * scala), fine = Punto(s + 0.5 * lunghezza, Math.Abs(valore) * scala);
                frecce.Add(GeometriaFlussi.Freccia(inizio, fine - inizio, Math.Abs(valore) / massimo, 0.03));
            }
            if (!contorno)
            {
                Freccia(0.5 * flusso.Lunghezza);
                continue;
            }
            /* Accanto a una soletta il rivestimento scende al suo baricentro: li la freccia andrebbe di traverso. */
            bool allaSoletta = da.RigidezzaAssiale > 0.0 || a.RigidezzaAssiale > 0.0;
            for (; prossima <= percorso + flusso.Lunghezza; prossima += passoFrecce)
                if (!allaSoletta) Freccia(prossima - percorso);
            percorso += flusso.Lunghezza;
        }
        nastro.Normals.ComputeNormals();
        return (nastro, frecce);
    }

    /// <summary>Un punto della sezione nella terna di Rhino [m]. Input: x lungo la corda e y verso il dorso, dal bordo d'entrata.</summary>
    public static Point3d NelloSpazio(StazioneSollecitata stazione, double x, double y)
        => CostruttoreAla.PuntoRhino(stazione.Origine.Trasla(stazione.AsseCorda, x).Trasla(stazione.AsseSpessore, y));

    #endregion
}
