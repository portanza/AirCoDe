namespace AirCoDe.Aeronautica.Strutture;

/// <summary>Nodo di una sezione in parete sottile: posizione [m] e rigidezza assiale E A dell'area concentrata li [N].</summary>
/// <remarks>L'area concentrata e una soletta o un corrente; 0 se nel nodo si incontrano solo delle pareti.</remarks>
public readonly record struct NodoSezione(double X, double Y, double RigidezzaAssiale = 0.0);

/// <summary>Parete dritta fra due nodi: E t e G t [N/m]. Il flusso di taglio e positivo dal nodo Da al nodo A.</summary>
public readonly record struct ParetePiana(int Da, int A, double RigidezzaAssiale, double RigidezzaTaglio);

/// <summary>Flusso di taglio lungo una parete [N/m]: q(s) = Inizio + Lineare s + Quadratico s^2, s da 0 a Lunghezza [m].</summary>
public readonly record struct FlussoParete(double Inizio, double Lineare, double Quadratico, double Lunghezza)
{
    /// <summary>Flusso alla distanza s dal nodo di partenza.</summary>
    public double In(double s) => Inizio + (Lineare + Quadratico * s) * s;

    /// <summary>Risultante del flusso lungo la parete [N].</summary>
    public double Risultante => (Inizio + (0.5 * Lineare + Quadratico * Lunghezza / 3.0) * Lunghezza) * Lunghezza;

    /// <summary>Il valore piu grande in modulo, con il suo segno: agli estremi o al vertice della parabola.</summary>
    public double Massimo
    {
        get
        {
            double vertice = Quadratico != 0.0 ? Math.Clamp(-0.5 * Lineare / Quadratico, 0.0, Lunghezza) : 0.0;
            FlussoParete flusso = this;
            return new[] { 0.0, vertice, Lunghezza }.Select(flusso.In).MaxBy(Math.Abs);
        }
    }
}

/// <summary>Sollecitazioni su una sezione, nei suoi assi, con tutti i momenti attorno all'origine degli assi.</summary>
/// <remarks>
/// TaglioX, TaglioY [N]; Normale [N], positivo se tira. MomentoX = integrale di sigma x dA, MomentoY = integrale di sigma y dA
/// [N m]: con y verso il dorso, MomentoY negativo comprime il dorso. Torcente [N m]: positivo da x verso y.
/// </remarks>
public readonly record struct SollecitazioniSezione(double TaglioX, double TaglioY, double Normale, double MomentoX, double MomentoY, double Torcente);

/// <summary>Flussi di taglio per parete, deformazione assiale per nodo, rotazione unitaria [rad/m].</summary>
public sealed record StatoSezione(IReadOnlyList<FlussoParete> Flussi, IReadOnlyList<double> Deformazioni, double RotazioneUnitaria, double DerivataDeformazioneY);

/// <summary>
/// Sezione in parete sottile con pareti e aree concentrate: flessione, flussi di taglio, centro di taglio e rigidezza torsionale.
/// </summary>
/// <remarks>
/// Input: nodi e pareti, con qualunque numero di celle, tratti aperti e parti separate. Output: vedi <see cref="Risolvi"/>.
///
/// Ipotesi, quelle del corso di Costruzioni Aerospaziali (esercitazioni di Luca Filippone, 2021): sezione indeformabile nel suo
/// piano, tensioni assiali con la legge di Navier, tensione di taglio costante nello spessore, ingobbamento libero.
///
/// Equazioni, con la deformazione assiale per unita di lunghezza e' = a x + b y dalla formula di Navier completa (Ixy compreso):
///   lungo una parete        dq/ds = - E t e'                          (Jourawski)
///   in un nodo              somma q uscenti - somma q entranti = - E A e'
///   scorrimento             q / (G t) = dw/ds + theta' p(s)           (w ingobbamento, p braccio dal polo)
///   momento attorno al polo somma integrale q p ds = Mt               (con q costante e Bredt: Mt = 2 A q)
/// Le incognite sono gli ingobbamenti dei nodi e theta': la congruenza di ogni cella, integrale di q/(G t) = 2 A theta', e gia
/// dentro la terza equazione, perche w torna uguale dopo un giro. Non serve quindi ne cercare le celle ne scegliere i tagli.
///
/// Parti separate (due longheroni uniti solo dalle centine): le centine impongono la stessa rotazione e la stessa curvatura, ma
/// non trasmettono forze assiali. Ogni parte si flette attorno al suo baricentro e porta il taglio in proporzione al suo E I.
/// </remarks>
public sealed class SezioneSottile
{
    #region Dati, parti separate e geometria delle masse

    /// <summary>Sotto questa frazione della rigidezza torsionale massima possibile non c'e nessuna cella chiusa.</summary>
    private const double FrazioneTorsioneNulla = 1e-9;

    private readonly int[] _parte;
    private readonly double[] _lunghezze, _settoriali;
    private readonly (double X, double Y)[] _baricentri;
    private readonly double _rigidezzaXX, _rigidezzaYY, _rigidezzaXY, _rigidezzaNormale, _staticoX, _staticoY;

    /* Inversa della matrice degli ingobbamenti, con un nodo fermo per parte. */
    private readonly double[,] _inversa;
    private readonly double[] _accoppiamento, _ingobbamentoTorsione;

    public IReadOnlyList<NodoSezione> Nodi { get; }
    public IReadOnlyList<ParetePiana> Pareti { get; }

    /// <summary>Rigidezza torsionale G J delle celle chiuse [N m2]; 0 se la sezione e aperta.</summary>
    public double RigidezzaTorsionale { get; }

    /// <summary>Vero se c'e almeno una cella chiusa: solo allora la sezione porta il momento torcente.</summary>
    public bool Chiusa => RigidezzaTorsionale > 0.0;

    /// <summary>Quante parti separate ha la sezione.</summary>
    public int NumeroParti => _baricentri.Length;

    /// <summary>Rigidezze flessionali [N m2] attorno ai baricentri: integrali di E y2, E x2, E x y.</summary>
    public (double XX, double YY, double XY) RigidezzeFlessionali => (_rigidezzaXX, _rigidezzaYY, _rigidezzaXY);

    /// <summary>Baricentro (pesato con E) della parte di un nodo.</summary>
    public (double X, double Y) Baricentro(int nodo) => _baricentri[_parte[nodo]];

    /// <remarks>Input: nodi, pareti di lunghezza non nulla con G t positivo. Solleva ArgumentException se i dati non bastano.</remarks>
    public SezioneSottile(IReadOnlyList<NodoSezione> nodi, IReadOnlyList<ParetePiana> pareti)
    {
        Nodi = nodi;
        Pareti = pareti;
        if (pareti.Count == 0 || pareti.Any(parete => !(parete.RigidezzaTaglio > 0.0) || parete.RigidezzaAssiale < 0.0))
            throw new ArgumentException("Ogni parete deve avere G t positivo.", nameof(pareti));

        _lunghezze = [.. pareti.Select(parete => Distanza(nodi[parete.Da], nodi[parete.A]))];
        if (_lunghezze.Any(lunghezza => !(lunghezza > 0.0)))
            throw new ArgumentException("Una parete ha lunghezza nulla.", nameof(pareti));
        /* Doppio dell'area spazzata dal raggio dall'origine: integrale di p ds. */
        _settoriali = [.. pareti.Select(parete => nodi[parete.Da].X * nodi[parete.A].Y - nodi[parete.A].X * nodi[parete.Da].Y)];

        _parte = Parti(nodi.Count, pareti);
        int parti = _parte.Max() + 1;

        #region Baricentro di ogni parte e rigidezze flessionali della somma

        double[] assiale = new double[parti], momentoX = new double[parti], momentoY = new double[parti];
        void Aggiungi(int parte, double rigidezza, double x, double y)
        {
            assiale[parte] += rigidezza;
            momentoX[parte] += rigidezza * x;
            momentoY[parte] += rigidezza * y;
        }
        for (int i = 0; i < nodi.Count; i++)
            Aggiungi(_parte[i], nodi[i].RigidezzaAssiale, nodi[i].X, nodi[i].Y);
        for (int k = 0; k < pareti.Count; k++)
        {
            (NodoSezione da, NodoSezione a) = (nodi[pareti[k].Da], nodi[pareti[k].A]);
            Aggiungi(_parte[pareti[k].Da], pareti[k].RigidezzaAssiale * _lunghezze[k], 0.5 * (da.X + a.X), 0.5 * (da.Y + a.Y));
        }
        _baricentri = [.. Enumerable.Range(0, parti).Select(parte => assiale[parte] > 0.0 ? (momentoX[parte] / assiale[parte], momentoY[parte] / assiale[parte]) : (0.0, 0.0))];
        (_rigidezzaNormale, _staticoX, _staticoY) = (assiale.Sum(), momentoX.Sum(), momentoY.Sum());

        for (int i = 0; i < nodi.Count; i++)
        {
            (double x, double y) = Relativa(i);
            _rigidezzaXX += nodi[i].RigidezzaAssiale * y * y;
            _rigidezzaYY += nodi[i].RigidezzaAssiale * x * x;
            _rigidezzaXY += nodi[i].RigidezzaAssiale * x * y;
        }
        for (int k = 0; k < pareti.Count; k++)
        {
            ((double x0, double y0), (double x1, double y1)) = (Relativa(pareti[k].Da), Relativa(pareti[k].A));
            double rigidezza = pareti[k].RigidezzaAssiale * _lunghezze[k];
            _rigidezzaXX += rigidezza * (y0 * y0 + y0 * y1 + y1 * y1) / 3.0;
            _rigidezzaYY += rigidezza * (x0 * x0 + x0 * x1 + x1 * x1) / 3.0;
            _rigidezzaXY += rigidezza * (2.0 * x0 * y0 + x0 * y1 + x1 * y0 + 2.0 * x1 * y1) / 6.0;
        }

        #endregion

        #region Matrice degli ingobbamenti e rigidezza torsionale

        int numero = nodi.Count;
        double[,] matrice = new double[numero, numero];
        _accoppiamento = new double[numero];
        double massima = 0.0;
        for (int k = 0; k < pareti.Count; k++)
        {
            (int da, int a) = (pareti[k].Da, pareti[k].A);
            double rigidezza = pareti[k].RigidezzaTaglio / _lunghezze[k];
            matrice[da, da] += rigidezza;
            matrice[a, a] += rigidezza;
            matrice[da, a] -= rigidezza;
            matrice[a, da] -= rigidezza;
            _accoppiamento[da] += rigidezza * _settoriali[k];
            _accoppiamento[a] -= rigidezza * _settoriali[k];
            massima += rigidezza * _settoriali[k] * _settoriali[k];
        }
        /* L'ingobbamento di ogni parte e noto a meno di una costante: il suo primo nodo sta fermo. */
        bool[] fermi = new bool[numero];
        for (int parte = 0; parte < parti; parte++)
            fermi[Array.IndexOf(_parte, parte)] = true;
        _inversa = Inversa(matrice, fermi);

        /* Con theta' = 1 e nessun taglio: K w = accoppiamento. Il lavoro che resta e la rigidezza torsionale delle celle. */
        _ingobbamentoTorsione = Prodotto(_accoppiamento);
        double torsionale = massima - Enumerable.Range(0, numero).Sum(i => _accoppiamento[i] * _ingobbamentoTorsione[i]);
        RigidezzaTorsionale = torsionale > FrazioneTorsioneNulla * massima ? torsionale : 0.0;

        #endregion
    }

    private static double Distanza(NodoSezione a, NodoSezione b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Posizione di un nodo dal baricentro della sua parte.</summary>
    private (double X, double Y) Relativa(int nodo) => (Nodi[nodo].X - _baricentri[_parte[nodo]].X, Nodi[nodo].Y - _baricentri[_parte[nodo]].Y);

    /// <summary>Numero della parte di ogni nodo: due nodi stanno nella stessa se una catena di pareti li unisce.</summary>
    private static int[] Parti(int numeroNodi, IReadOnlyList<ParetePiana> pareti)
    {
        int[] capo = [.. Enumerable.Range(0, numeroNodi)];
        int Capo(int nodo)
        {
            while (capo[nodo] != nodo) nodo = capo[nodo];
            return nodo;
        }
        foreach (ParetePiana parete in pareti)
            capo[Capo(parete.A)] = Capo(parete.Da);
        int[] radici = [.. Enumerable.Range(0, numeroNodi).Select(Capo)];
        int[] distinte = [.. radici.Distinct()];
        return [.. radici.Select(radice => Array.IndexOf(distinte, radice))];
    }

    #endregion

    #region Flessione e flussi di taglio

    /// <summary>Coefficienti a, b di e = a x + b y che danno integrale E e x dA = perX e integrale E e y dA = perY.</summary>
    private (double A, double B) Navier(double perX, double perY)
    {
        double determinante = _rigidezzaXX * _rigidezzaYY - _rigidezzaXY * _rigidezzaXY;
        /* Sezione con le aree tutte su una retta, per esempio due solette e un'anima senza E: rigida in una direzione sola. */
        if (determinante <= 1e-12 * _rigidezzaXX * _rigidezzaYY || _rigidezzaYY <= 1e-12 * _rigidezzaXX)
            return _rigidezzaXX > 0.0 ? (0.0, perY / _rigidezzaXX) : (0.0, 0.0);
        return ((perX * _rigidezzaXX - perY * _rigidezzaXY) / determinante, (perY * _rigidezzaYY - perX * _rigidezzaXY) / determinante);
    }

    /// <summary>Vero se la sezione resiste anche a taglio e flessione nel piano della corda.</summary>
    public bool ResisteLungoX => _rigidezzaXX * _rigidezzaYY - _rigidezzaXY * _rigidezzaXY > 1e-12 * _rigidezzaXX * _rigidezzaYY && _rigidezzaYY > 1e-12 * _rigidezzaXX;

    /// <summary>
    /// Risolve la sezione.
    /// </summary>
    /// <remarks>
    /// Input: sollecitazioni, con il torcente attorno all'origine degli assi. Output: flusso di ogni parete, deformazione assiale di
    /// ogni nodo, rotazione unitaria. I flussi equivalgono a taglio e torcente dati. In una sezione aperta la torsione non ha
    /// flussi: il torcente si ignora e i flussi sono quelli del taglio nel centro di taglio (vedi <see cref="Chiusa"/>).
    /// </remarks>
    public StatoSezione Risolvi(SollecitazioniSezione carico)
    {
        /* I momenti sono attorno all'origine degli assi: lo sforzo normale, uniforme, ne fa gia una parte. */
        double normale = _rigidezzaNormale > 0.0 ? carico.Normale / _rigidezzaNormale : 0.0;
        (double a, double b) = Navier(carico.MomentoX - normale * _staticoX, carico.MomentoY - normale * _staticoY);
        double[] deformazioni = [.. Enumerable.Range(0, Nodi.Count).Select(i => { (double x, double y) = Relativa(i); return normale + a * x + b * y; })];

        (double[] ingobbamenti, double[] pendenze, double momentoTaglio) = Taglio(carico.TaglioX, carico.TaglioY);
        double rotazione = Chiusa ? (carico.Torcente - momentoTaglio) / RigidezzaTorsionale : 0.0;
        for (int i = 0; i < ingobbamenti.Length; i++)
            ingobbamenti[i] += rotazione * _ingobbamentoTorsione[i];
        return new StatoSezione(Flussi(ingobbamenti, pendenze, rotazione), deformazioni, rotazione, b);
    }

    /// <summary>
    /// Centro di taglio: dove deve passare il taglio perche la sezione non ruoti.
    /// </summary>
    /// <remarks>Output: posizione [m] nei suoi assi. Con theta' = 0 il momento dei flussi e x Ty - y Tx.</remarks>
    public (double X, double Y) CentroTaglio() => (Taglio(0.0, 1.0).Momento, -Taglio(1.0, 0.0).Momento);

    /// <summary>Taglio senza rotazione: ingobbamenti, derivata della deformazione in ogni nodo, momento dei flussi attorno all'origine.</summary>
    private (double[] Ingobbamenti, double[] Pendenze, double Momento) Taglio(double taglioX, double taglioY)
    {
        (double a, double b) = Navier(taglioX, taglioY);
        double[] pendenze = [.. Enumerable.Range(0, Nodi.Count).Select(i => { (double x, double y) = Relativa(i); return a * x + b * y; })];

        /* Equilibrio dei nodi: K w = termine noto, con q = J/L + (G t/L)(wA - wDa) all'inizio della parete. */
        double[] noti = new double[Nodi.Count];
        for (int i = 0; i < noti.Length; i++)
            noti[i] = Nodi[i].RigidezzaAssiale * pendenze[i];
        for (int k = 0; k < Pareti.Count; k++)
        {
            (int da, int a1) = (Pareti[k].Da, Pareti[k].A);
            double base0 = Pareti[k].RigidezzaAssiale * _lunghezze[k], medio = base0 * (pendenze[da] / 3.0 + pendenze[a1] / 6.0), totale = base0 * 0.5 * (pendenze[da] + pendenze[a1]);
            noti[da] += medio;
            noti[a1] += totale - medio;
        }
        double[] ingobbamenti = Prodotto(noti);
        double momento = Flussi(ingobbamenti, pendenze, 0.0).Select((flusso, k) => flusso.Risultante * _settoriali[k] / _lunghezze[k]).Sum();
        return (ingobbamenti, pendenze, momento);
    }

    /// <summary>Flusso di ogni parete dagli ingobbamenti, dalle derivate della deformazione e dalla rotazione unitaria.</summary>
    private FlussoParete[] Flussi(double[] ingobbamenti, double[] pendenze, double rotazione)
        => [.. Pareti.Select((parete, k) =>
        {
            double lunghezza = _lunghezze[k], inizio = pendenze[parete.Da], fine = pendenze[parete.A];
            double medio = parete.RigidezzaAssiale * lunghezza * (inizio / 3.0 + fine / 6.0);
            double scorrimento = parete.RigidezzaTaglio / lunghezza * (ingobbamenti[parete.A] - ingobbamenti[parete.Da] + rotazione * _settoriali[k]);
            return new FlussoParete(medio + scorrimento, -parete.RigidezzaAssiale * inizio, -0.5 * parete.RigidezzaAssiale * (fine - inizio) / lunghezza, lunghezza);
        })];

    #endregion

    #region Algebra lineare

    private double[] Prodotto(double[] vettore)
    {
        int numero = vettore.Length;
        double[] risultato = new double[numero];
        for (int i = 0; i < numero; i++)
            for (int j = 0; j < numero; j++)
                risultato[i] += _inversa[i, j] * vettore[j];
        return risultato;
    }

    /// <summary>Inversa di una matrice simmetrica con alcuni nodi fermi (righe e colonne nulle), con Gauss-Jordan e scelta del perno.</summary>
    private static double[,] Inversa(double[,] matrice, bool[] fermi)
    {
        int[] liberi = [.. Enumerable.Range(0, fermi.Length).Where(i => !fermi[i])];
        int numero = liberi.Length;
        double[,] estesa = new double[numero, 2 * numero];
        for (int i = 0; i < numero; i++)
        {
            for (int j = 0; j < numero; j++) estesa[i, j] = matrice[liberi[i], liberi[j]];
            estesa[i, numero + i] = 1.0;
        }
        for (int k = 0; k < numero; k++)
        {
            int perno = Enumerable.Range(k, numero - k).MaxBy(riga => Math.Abs(estesa[riga, k]));
            for (int j = 0; j < 2 * numero; j++)
                (estesa[k, j], estesa[perno, j]) = (estesa[perno, j], estesa[k, j]);
            double diagonale = estesa[k, k];
            for (int j = k; j < 2 * numero; j++) estesa[k, j] /= diagonale;
            for (int riga = 0; riga < numero; riga++)
            {
                double fattore = estesa[riga, k];
                if (riga == k || fattore == 0.0) continue;
                for (int j = k; j < 2 * numero; j++) estesa[riga, j] -= fattore * estesa[k, j];
            }
        }
        double[,] inversa = new double[fermi.Length, fermi.Length];
        for (int i = 0; i < numero; i++)
            for (int j = 0; j < numero; j++)
                inversa[liberi[i], liberi[j]] = estesa[i, numero + j];
        return inversa;
    }

    #endregion
}
