using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>
/// Una sezione trasversale della fusoliera: la sua stazione lungo l'asse e il contorno chiuso.
/// </summary>
/// <remarks>
/// Input:
///   Stazione: distanza dal naso lungo l'asse longitudinale [m] (X di OpenVSP, verso coda);
///   Punti: contorno nel piano trasversale, (Y, Z) di OpenVSP [m] (Y verso l'ala destra, Z in alto)
///     misurati dall'asse della fusoliera, cioe dalla retta parallela a X che passa per il naso.
///     Contorno chiuso: l'ultimo punto coincide con il primo. Un solo punto = sezione degenere
///     (la punta del naso o della coda).
/// Output: valore immutabile e le sue grandezze (larghezza, altezza, area, perimetro, centro).
/// Il verso di percorrenza e il punto di partenza sono liberi: le regole di OpenVSP le applica
/// <see cref="PuntiPerOpenVsp"/>.
/// </remarks>
public sealed record SezioneFusoliera(double Stazione, IReadOnlyList<Punto2D> Punti)
{
    /// <summary>Sotto questa larghezza e altezza [m] la sezione e un punto (punta del naso o della coda).</summary>
    public const double DimensioneMinima = 1e-6;

    #region Dimensioni, centro, area e perimetro

    /// <summary>Larghezza: estensione in Y [m].</summary>
    public double Larghezza => Punti.Count == 0 ? 0.0 : Punti.Max(punto => punto.X) - Punti.Min(punto => punto.X);

    /// <summary>Altezza: estensione in Z [m].</summary>
    public double Altezza => Punti.Count == 0 ? 0.0 : Punti.Max(punto => punto.Y) - Punti.Min(punto => punto.Y);

    /// <summary>Centro del rettangolo che contiene la sezione, (Y, Z) dall'asse [m].</summary>
    public Punto2D Centro => Punti.Count == 0
        ? new Punto2D(0.0, 0.0)
        : new Punto2D((Punti.Max(punto => punto.X) + Punti.Min(punto => punto.X)) / 2.0, (Punti.Max(punto => punto.Y) + Punti.Min(punto => punto.Y)) / 2.0);

    /// <summary>true se la sezione e un punto: larghezza e altezza sotto <see cref="DimensioneMinima"/>.</summary>
    public bool Degenere => Larghezza < DimensioneMinima && Altezza < DimensioneMinima;

    /// <summary>
    /// Area racchiusa [m2], sempre positiva.
    /// </summary>
    /// <remarks>Formula di Gauss (dell'area del poligono, "shoelace"): A = |somma(y_i z_i+1 - y_i+1 z_i)| / 2.</remarks>
    public double Area => Math.Abs(AreaConSegno(Punti));

    /// <summary>Perimetro del contorno [m]: somma dei lati del poligono.</summary>
    public double Perimetro
    {
        get
        {
            double perimetro = 0.0;
            for (int i = 1; i < Punti.Count; i++)
                perimetro += Punti[i].DistanzaDa(Punti[i - 1]);
            return perimetro;
        }
    }

    #endregion

    #region Validazione

    /// <summary>
    /// Controlla che la sezione si possa passare a OpenVSP.
    /// </summary>
    /// <remarks>
    /// Input: nessuno. Output: problemi in italiano, vuoto se la sezione e valida. Una sezione
    /// non degenere vuole almeno 4 punti (tre distinti piu la chiusura), contorno chiuso e area
    /// non nulla; tutte le coordinate finite.
    /// </remarks>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        string nomeSezione = $"Sezione a x = {Stazione:0.###} m";

        if (!double.IsFinite(Stazione))
            problemi.Add($"{nomeSezione}: la stazione non e un numero finito.");

        if (Punti is null || Punti.Count == 0)
        {
            problemi.Add($"{nomeSezione}: nessun punto.");
            return problemi;
        }

        if (Punti.Any(punto => !double.IsFinite(punto.X) || !double.IsFinite(punto.Y)))
        {
            problemi.Add($"{nomeSezione}: coordinate non finite.");
            return problemi;
        }

        if (Degenere)
            return problemi;

        if (Punti.Count < 4)
            problemi.Add($"{nomeSezione}: servono almeno 4 punti (tre distinti e la chiusura).");
        else if (Punti[0].DistanzaDa(Punti[^1]) > DimensioneMinima)
            problemi.Add($"{nomeSezione}: il contorno non e chiuso (l'ultimo punto deve coincidere con il primo).");

        if (Area < DimensioneMinima * DimensioneMinima)
            problemi.Add($"{nomeSezione}: area nulla.");

        return problemi;
    }

    #endregion

    #region Regole di OpenVSP (XS_FILE_FUSE)

    /// <summary>
    /// Punti come li vuole SetXSecPnts di OpenVSP per una sezione XS_FILE_FUSE, e il centro da cui partono.
    /// </summary>
    /// <remarks>
    /// Input: nessuno (sezione valida, non degenere).
    /// Output: (Centro, Punti): punti (Y, Z) riferiti al <see cref="Centro"/> della sezione, chiusi,
    /// che partono dal punto destro (dove il contorno taglia la semiretta Z = 0, Y &gt; 0 dal centro)
    /// e scendono, poi il fianco sinistro e sopra: verso orario guardando da dietro con Y a destra.
    /// Il centro va a OpenVSP come YLocPercent e ZLocPercent della sezione.
    ///
    /// Regole verificate con vspscript 3.57.1 (21 dic 2026, scratchpad fase-b/vsp2/e2): i punti
    /// stanno nel piano XY della sezione (X = Y di OpenVSP, Y = Z di OpenVSP); un contorno
    /// percorso al contrario, o che non contiene l'origine (spostato in alto di 0.7 m), o spostato
    /// a destra di 0.2 m su una larghezza di 0.6, da l'errore 22 ("The points must form a closed
    /// section in the XY plane, running from the right-hand point down through the bottom, round
    /// the side and over the top"); centrato, anche se non simmetrico (0.4 a destra e 0.2 a
    /// sinistra), e accettato cosi com'e, senza ricentrarlo, e Width e Height diventano
    /// l'estensione dei punti. Per questo i punti si centrano sempre e la posizione la danno
    /// YLocPercent e ZLocPercent.
    /// </remarks>
    public (Punto2D Centro, IReadOnlyList<Punto2D> Punti) PuntiPerOpenVsp()
    {
        Punto2D centro = Centro;

        /* Contorno centrato, senza il punto di chiusura. */
        List<Punto2D> punti = [.. Punti.Select(punto => new Punto2D(punto.X - centro.X, punto.Y - centro.Y))];
        if (punti.Count > 1 && punti[0].DistanzaDa(punti[^1]) <= DimensioneMinima)
            punti.RemoveAt(punti.Count - 1);

        /* Verso orario (destra, giu, sinistra, su): area con segno negativa con Y a destra e Z in alto. */
        if (AreaConSegno([.. punti, punti[0]]) > 0.0)
            punti.Reverse();

        /* Punto di partenza: il taglio piu a destra del contorno con la semiretta Z = 0, Y > 0. */
        int indiceLato = -1;
        double migliore = double.NegativeInfinity;
        Punto2D partenza = default;
        for (int i = 0; i < punti.Count; i++)
        {
            Punto2D inizioLato = punti[i], fineLato = punti[(i + 1) % punti.Count];
            bool taglia = (inizioLato.Y <= 0.0 && fineLato.Y > 0.0) || (inizioLato.Y > 0.0 && fineLato.Y <= 0.0) || (inizioLato.Y == 0.0 && fineLato.Y == 0.0);
            if (!taglia) continue;
            double frazione = fineLato.Y == inizioLato.Y ? 0.0 : -inizioLato.Y / (fineLato.Y - inizioLato.Y);
            double y = inizioLato.X + frazione * (fineLato.X - inizioLato.X);
            if (y > migliore)
            {
                migliore = y;
                indiceLato = i;
                partenza = new Punto2D(y, 0.0);
            }
        }

        List<Punto2D> ordinati = [partenza];
        for (int k = 1; k <= punti.Count; k++)
        {
            Punto2D puntoContorno = punti[(indiceLato + k) % punti.Count];
            if (puntoContorno.DistanzaDa(ordinati[^1]) > DimensioneMinima)
                ordinati.Add(puntoContorno);
        }
        if (ordinati[^1].DistanzaDa(partenza) <= DimensioneMinima)
            ordinati.RemoveAt(ordinati.Count - 1);
        ordinati.Add(partenza);

        return (centro, ordinati);
    }

    #endregion

    #region Area con segno del poligono

    /// <summary>Area con segno del poligono chiuso (positiva in verso antiorario con Y a destra e Z in alto).</summary>
    private static double AreaConSegno(IReadOnlyList<Punto2D> punti)
    {
        double doppiaArea = 0.0;
        for (int i = 1; i < punti.Count; i++)
            doppiaArea += punti[i - 1].X * punti[i].Y - punti[i].X * punti[i - 1].Y;
        return doppiaArea / 2.0;
    }

    #endregion

    /// <summary>Riassunto leggibile.</summary>
    public override string ToString()
        => Degenere
            ? $"Fuselage section at x = {Stazione:0.###} m: point"
            : $"Fuselage section at x = {Stazione:0.###} m: {Larghezza:0.###} x {Altezza:0.###} m, area {Area:0.####} m2";
}
