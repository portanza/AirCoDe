using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Fusoliera;

/// <summary>I cinque punti che disegnano mezza sezione, dalla cima al fondo.</summary>
public enum PuntoSezione
{
    /// <summary>Punto piu alto, sul piano di simmetria.</summary>
    Cima,
    /// <summary>Fra la cima e il fianco: rende la parte alta piu tonda o piu squadrata.</summary>
    Spalla,
    /// <summary>Il lato: da la larghezza.</summary>
    Fianco,
    /// <summary>Fra il fianco e il fondo: rende la parte bassa piu tonda o piu squadrata.</summary>
    Ventre,
    /// <summary>Punto piu basso, sul piano di simmetria.</summary>
    Fondo,
}

/// <summary>
/// Una sezione della fusoliera disegnata con cinque punti: cima, spalla, fianco, ventre, fondo. L'altra meta e specchiata.
/// </summary>
/// <remarks>
/// Input: Stazione lungo la fusoliera [m]; Punti, i cinque punti di mezza sezione [m], X = distanza dal piano di simmetria, Y = quota.
/// La curva PASSA per i punti: e una spline cubica periodica uniforme, liscia dappertutto.
/// Cima, fianco e fondo stirano l'intera sezione, perche spalla e ventre li seguono in proporzione; spalla e ventre cambiano solo
/// la forma. I punti restano sempre in ordine dall'alto in basso: una sezione non si puo rovesciare.
/// Immutabile: ogni modifica da una sezione nuova.
/// </remarks>
public sealed record SezioneDisegnata(double Stazione, IReadOnlyList<Punto2D> Punti)
{
    #region Costanti e punti con il loro nome

    /// <summary>Punti di mezza sezione.</summary>
    public const int NumeroPunti = 5;

    /// <summary>Distanza minima fra due punti in altezza, e mezza larghezza minima [m].</summary>
    public const double Minimo = 0.002;

    public SezioneDisegnata(double stazione, double cima, Punto2D spalla, Punto2D fianco, Punto2D ventre, double fondo)
        : this(stazione, [new Punto2D(0.0, cima), spalla, fianco, ventre, new Punto2D(0.0, fondo)]) { }

    /// <summary>Uno dei cinque punti.</summary>
    public Punto2D this[PuntoSezione punto] => Punti[(int)punto];

    /// <summary>true se i punti ci sono tutti, sono finiti, in ordine dall'alto in basso e dal lato giusto.</summary>
    public bool Valida => double.IsFinite(Stazione) && Punti.Count == NumeroPunti
        && Punti.All(punto => double.IsFinite(punto.X) && double.IsFinite(punto.Y))
        && Punti[0].X == 0.0 && Punti[^1].X == 0.0 && Punti.Skip(1).Take(NumeroPunti - 2).All(punto => punto.X > 0.0)
        && Enumerable.Range(1, NumeroPunti - 1).All(i => Punti[i].Y < Punti[i - 1].Y);

    #endregion

    #region Modifica di un punto

    /// <summary>
    /// La sezione con un punto portato in una posizione nuova.
    /// </summary>
    /// <remarks>
    /// Input: quale punto e dove [m]. Output: sezione valida; se la posizione rovescerebbe la sezione, il punto si ferma prima.
    /// </remarks>
    public SezioneDisegnata Con(PuntoSezione punto, Punto2D dove)
    {
        Punto2D cima = this[PuntoSezione.Cima], spalla = this[PuntoSezione.Spalla], fianco = this[PuntoSezione.Fianco], ventre = this[PuntoSezione.Ventre], fondo = this[PuntoSezione.Fondo];
        if (punto is PuntoSezione.Spalla)
            spalla = new Punto2D(Math.Max(Minimo, dove.X), Math.Clamp(dove.Y, fianco.Y + Minimo, cima.Y - Minimo));
        else if (punto is PuntoSezione.Ventre)
            ventre = new Punto2D(Math.Max(Minimo, dove.X), Math.Clamp(dove.Y, fondo.Y + Minimo, fianco.Y - Minimo));
        else
        {
            /* Fra due punti che stirano deve restare posto per quello in mezzo. */
            double alta = punto is PuntoSezione.Cima ? Math.Max(dove.Y, fianco.Y + 2.0 * Minimo) : cima.Y;
            double bassa = punto is PuntoSezione.Fondo ? Math.Min(dove.Y, fianco.Y - 2.0 * Minimo) : fondo.Y;
            Punto2D lato = punto is PuntoSezione.Fianco ? new(Math.Max(Minimo, dove.X), Math.Clamp(dove.Y, fondo.Y + 2.0 * Minimo, cima.Y - 2.0 * Minimo)) : fianco;
            double largo = lato.X / fianco.X;
            spalla = new Punto2D(spalla.X * largo, lato.Y + (spalla.Y - fianco.Y) / (cima.Y - fianco.Y) * (alta - lato.Y));
            ventre = new Punto2D(ventre.X * largo, lato.Y - (fianco.Y - ventre.Y) / (fianco.Y - fondo.Y) * (lato.Y - bassa));
            (cima, fianco, fondo) = (new Punto2D(0.0, alta), lato, new Punto2D(0.0, bassa));
        }
        return this with { Punti = [cima, spalla, fianco, ventre, fondo] };
    }

    /// <summary>Sezione intermedia fra due: frazione 0 = la prima, 1 = la seconda.</summary>
    public static SezioneDisegnata Fra(SezioneDisegnata prima, SezioneDisegnata dopo, double frazione)
        => new(prima.Stazione + frazione * (dopo.Stazione - prima.Stazione),
            [.. prima.Punti.Zip(dopo.Punti, (da, a) => new Punto2D(da.X + frazione * (a.X - da.X), da.Y + frazione * (a.Y - da.Y)))]);

    #endregion

    #region Curva chiusa per i punti

    /// <summary>
    /// Gli otto punti di controllo della spline cubica periodica uniforme che passa per i cinque punti e i tre specchiati.
    /// </summary>
    /// <remarks>
    /// In ogni nodo la spline vale (c[i-1] + 4 c[i] + c[i+1]) / 6. Per la simmetria le incognite sono cinque: in cima e in fondo
    /// il vicino mancante e lo specchio dell'altro, uguale in quota e opposto in larghezza. Restano due sistemi tridiagonali.
    /// Output: dalla cima, lungo il lato positivo fino al fondo, e ritorno dall'altro lato.
    /// </remarks>
    public IReadOnlyList<Punto2D> PuntiControllo()
    {
        double[] larghezze = Controllo([.. Punti.Select(punto => punto.X)], -1.0), quote = Controllo([.. Punti.Select(punto => punto.Y)], 1.0);
        List<Punto2D> controllo = [.. larghezze.Zip(quote, (larghezza, quota) => new Punto2D(larghezza, quota))];
        for (int i = NumeroPunti - 2; i > 0; i--)
            controllo.Add(new Punto2D(-controllo[i].X, controllo[i].Y));
        return controllo;
    }

    /// <summary>Risolve un sistema tridiagonale (algoritmo di Thomas); specchio = segno del vicino oltre il piano di simmetria.</summary>
    private static double[] Controllo(double[] valori, double specchio)
    {
        int ultimo = valori.Length - 1;
        double[] sopra = new double[valori.Length], termine = new double[valori.Length];
        for (int i = 0; i <= ultimo; i++)
        {
            double prima = i == 0 ? 0.0 : i == ultimo ? 1.0 + specchio : 1.0, dopo = i == ultimo ? 0.0 : i == 0 ? 1.0 + specchio : 1.0;
            double perno = 4.0 - (i == 0 ? 0.0 : prima * sopra[i - 1]);
            sopra[i] = dopo / perno;
            termine[i] = (6.0 * valori[i] - (i == 0 ? 0.0 : prima * termine[i - 1])) / perno;
        }
        for (int i = ultimo - 1; i >= 0; i--)
            termine[i] -= sopra[i] * termine[i + 1];
        return termine;
    }

    /// <summary>Contorno chiuso campionato sulla curva, per disegnarlo e misurarlo: ultimo punto uguale al primo.</summary>
    public SezioneFusoliera Contorno(int puntiPerTratto = 12)
    {
        IReadOnlyList<Punto2D> controllo = PuntiControllo();
        int numero = controllo.Count;
        List<Punto2D> contorno = [];
        for (int i = 0; i < numero; i++)
            for (int k = 0; k < puntiPerTratto; k++)
            {
                double t = (double)k / puntiPerTratto, u = 1.0 - t;
                double[] pesi = [u * u * u / 6.0, (3.0 * t * t * t - 6.0 * t * t + 4.0) / 6.0, (-3.0 * t * t * t + 3.0 * t * t + 3.0 * t + 1.0) / 6.0, t * t * t / 6.0];
                double x = 0.0, y = 0.0;
                for (int j = 0; j < pesi.Length; j++)
                {
                    Punto2D vicino = controllo[(i + j - 1 + numero) % numero];
                    (x, y) = (x + pesi[j] * vicino.X, y + pesi[j] * vicino.Y);
                }
                contorno.Add(new Punto2D(x, y));
            }
        contorno.Add(contorno[0]);
        return new SezioneFusoliera(Stazione, contorno);
    }

    #endregion
}
