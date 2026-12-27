using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>Giacitura di una centina in terna OpenVSP: un punto sulla linea dei fuochi e la normale unitaria, verso l'estremita.</summary>
public readonly record struct PianoCentina(Punto3D Punto, Vettore3D Normale);

/// <summary>
/// I piani su cui stanno le centine della semiala destra: perpendicolari alla linea dei fuochi, quindi inclinati con il diedro e con la freccia.
/// </summary>
/// <remarks>
/// E l'unico posto che dice come e girata una centina: lo usano struttura, raccordo di Karman, Half Wings, fianchi delle superfici mobili e
/// attacchi. Le sezioni aerodinamiche non cambiano: restano parallele al piano di simmetria, come in OpenVSP.
///
/// Riferimento: la linea dei fuochi, al 25% della corda. La conoscono tutti, anche dove i longheroni non ci sono; dove il longherone principale
/// sta al 25% la centina e perpendicolare anche a lui.
///
/// Un piano si indica con la sua distanza: quella, lungo l'apertura, fra la sezione di radice e il punto in cui il piano taglia la linea dei
/// fuochi. E la stessa misura di Root Station e delle aperture dei tratti senza diedro.
///
/// Normale, con a = verso dell'apertura (normale alle sezioni) e u = verso unitario della linea dei fuochi nel tratto:
///   n = a + m, normalizzata,   m = u / (u . a) - a.
/// Cosi ogni punto q del profilo, misurato dalla linea dei fuochi, si sposta lungo l'apertura di -q . m.
/// Ai due confini di un tratto il piano e fissato: la sezione stessa alla radice e all'estremita, dove la superficie finisce; il piano
/// bisettore dove la linea dei fuochi cambia direzione, a pari angolo con i due tratti. Vicino a un confine m passa in modo continuo dal suo
/// valore a quello del tratto, in modo che lo spostamento non superi una parte della distanza dal confine, SpostamentoMassimo: i piani non si
/// incrociano e non escono dalla superficie. Per lo stesso motivo il bisettore si inclina meno del dovuto se un tratto accanto e molto corto.
/// Senza diedro e senza freccia della linea dei fuochi m = 0: i piani sono paralleli alle sezioni. Lo sono anche dove la definizione lo chiede,
/// <see cref="DefinizioneAla.CentineSullaCorrente"/>, come nella deriva.
/// </remarks>
public sealed class PianiCentine
{
    #region Dati e costruzione

    /// <summary>Posizione in corda della linea dei fuochi dei profili (teoria dei profili sottili, subsonico).</summary>
    public const double LineaDeiFuochi = 0.25;

    /// <summary>Meta spessore, in corde, con cui si misura quanto si sposta un piano inclinato: basta a contenere i profili usuali.</summary>
    private const double MezzoSpessore = 0.10;

    /// <summary>Uno spostamento sta entro questa parte della distanza dal confine.</summary>
    private const double SpostamentoMassimo = 0.8;

    /// <summary>Parte di semiala in cui la linea dei fuochi va in una direzione sola; le inclinazioni sono i vettori m del tratto e dei suoi due confini.</summary>
    private readonly record struct Campo(double Inizio, double Fine, Vettore3D Inclinazione, Vettore3D AlInizio, Vettore3D AllaFine);

    private readonly IReadOnlyList<SezioneAla> _sezioni;
    private readonly Vettore3D _apertura;
    private readonly double[] _distanze;
    private readonly Campo[] _campi;

    /// <summary>
    /// I piani di una semiala.
    /// </summary>
    /// <remarks>
    /// Input: sezioni di <see cref="CalcolatoreSezioniAla"/>; tratti dell'ala, null se nessuno e raccordato. Una punta raccordata
    /// (<see cref="RaccordoEstremita"/>) prosegue il tratto prima e ne tiene la direzione: li anche i longheroni vanno dritti;
    /// sullaCorrente: vero per avere i piani paralleli alle sezioni.
    /// </remarks>
    public PianiCentine(IReadOnlyList<SezioneAla> sezioni, IReadOnlyList<TrattoAla>? tratti = null, bool sullaCorrente = false)
    {
        _sezioni = sezioni;
        _apertura = sezioni[0].DirezioneSpessore.Vettoriale(sezioni[0].DirezioneCorda);
        Punto3D[] fuochi = [.. sezioni.Select(Fuoco)];
        _distanze = [.. fuochi.Select(fuoco => fuoco.Meno(fuochi[0]).Scalare(_apertura))];

        IReadOnlyList<(int Primo, int Numero)> gruppi = tratti is null ? [.. Enumerable.Range(0, sezioni.Count - 1).Select(i => (i, 1))] : RaccordoEstremita.Gruppi(tratti);
        List<(int Inizio, int Fine, Vettore3D Verso)> parti = [];
        foreach ((int primo, int numero) in gruppi)
            if (numero > 1 && parti.Count > 0)
                parti[^1] = parti[^1] with { Fine = primo + numero };
            else
                parti.Add((primo, primo + numero, sullaCorrente ? _apertura : fuochi[primo + numero].Meno(fuochi[primo]).Normalizza()));

        Vettore3D AlConfine(int prima)
        {
            if (prima < 0 || prima == parti.Count - 1) return default;
            Vettore3D bisettore = Inclinazione(parti[prima].Verso + parti[prima + 1].Verso);
            int[] vicine = [parti[prima].Inizio, parti[prima].Fine, parti[prima + 1].Fine];
            double spostamento = vicine.Max(k => Spostamento(k, k, 0.0, bisettore));
            /* I due confini di un tratto se lo dividono: a ognuno tocca meta di quanto e concesso. */
            double concesso = 0.5 * SpostamentoMassimo * Math.Min(_distanze[vicine[1]] - _distanze[vicine[0]], _distanze[vicine[2]] - _distanze[vicine[1]]);
            return bisettore * (spostamento <= concesso ? 1.0 : concesso / spostamento);
        }
        _campi = [.. parti.Select((parte, i) => new Campo(_distanze[parte.Inizio], _distanze[parte.Fine], Inclinazione(parte.Verso), AlConfine(i - 1), AlConfine(i)))];
    }

    #endregion

    #region Piano a una distanza, distanza di un punto

    /// <summary>Distanza di ogni sezione dalla radice, lungo l'apertura.</summary>
    public IReadOnlyList<double> Distanze => _distanze;

    /// <summary>
    /// Il piano della centina che taglia la linea dei fuochi a una distanza dalla radice.
    /// </summary>
    /// <remarks>Input: distanza lungo l'apertura, in metri. Oltre la radice e l'estremita i piani restano paralleli alle sezioni.</remarks>
    public PianoCentina A(double distanza)
    {
        double dentro = Math.Clamp(distanza, 0.0, _distanze[^1]);
        (int i, double frazione) = Interpolazione.Tratto(_distanze, dentro);
        Punto3D fuoco = Fra(Fuoco(_sezioni[i]), Fuoco(_sezioni[i + 1]), frazione);

        Campo campo = _campi.First(voce => dentro <= voce.Fine || voce.Fine == _distanze[^1]);
        Vettore3D confine = campo.AlInizio + (campo.AllaFine - campo.AlInizio) * ((dentro - campo.Inizio) / (campo.Fine - campo.Inizio));
        Vettore3D differenza = campo.Inclinazione - confine;

        /* Quello che e concesso lo usa gia in parte il passaggio da un confine all'altro, che avvicina i piani di altrettanto. */
        double spostamento = Spostamento(i, i + 1, frazione, differenza);
        double delConfine = Spostamento(i, i + 1, frazione, campo.AllaFine - campo.AlInizio) / (campo.Fine - campo.Inizio);
        double concesso = Math.Max(0.0, SpostamentoMassimo - delConfine) * Math.Min(dentro - campo.Inizio, campo.Fine - dentro);
        double quota = spostamento <= concesso ? 1.0 : concesso / spostamento;

        return new PianoCentina(fuoco.Trasla(_apertura, distanza - dentro), (_apertura + confine + differenza * quota).Normalizza());
    }

    /// <summary>
    /// Distanza del piano di centina che passa per un punto.
    /// </summary>
    /// <remarks>
    /// Input: punto in terna OpenVSP. Output: la distanza d per cui il punto sta su <see cref="A"/>(d). I piani non si incrociano, quindi lo
    /// scostamento del punto dal piano cala sempre con la distanza e la bisezione trova l'unico che lo contiene.
    /// </remarks>
    public double Distanza(Punto3D punto)
    {
        double Scostamento(double distanza)
        {
            PianoCentina piano = A(distanza);
            return punto.Meno(piano.Punto).Scalare(piano.Normale);
        }

        double minima = 0.0, massima = _distanze[^1];
        double primaDellaRadice = Scostamento(minima), oltreEstremita = Scostamento(massima);
        if (primaDellaRadice <= 0.0) return primaDellaRadice;
        if (oltreEstremita >= 0.0) return massima + oltreEstremita;
        while (massima - minima > CostantiNumeriche.TolleranzaGeometrica)
        {
            double mezzo = 0.5 * (minima + massima);
            if (Scostamento(mezzo) > 0.0) minima = mezzo;
            else massima = mezzo;
        }
        return 0.5 * (minima + massima);
    }

    #endregion

    #region Linea dei fuochi e inclinazione

    /// <summary>Quanto si sposta al massimo lungo l'apertura un punto del profilo, fra due sezioni, se il piano si inclina di m.</summary>
    private double Spostamento(int prima, int dopo, double frazione, Vettore3D m)
    {
        SezioneAla inizio = _sezioni[prima], fine = _sezioni[dopo];
        Punto3D fuoco = Fra(Fuoco(inizio), Fuoco(fine), frazione);
        return MezzoSpessore * (inizio.Corda + frazione * (fine.Corda - inizio.Corda)) * Math.Abs(inizio.DirezioneSpessore.Scalare(m)) + Math.Max(
            Math.Abs(Fra(inizio.BordoEntrata, fine.BordoEntrata, frazione).Meno(fuoco).Scalare(m)),
            Math.Abs(Fra(inizio.BordoUscita, fine.BordoUscita, frazione).Meno(fuoco).Scalare(m)));
    }

    private static Punto3D Fra(Punto3D inizio, Punto3D fine, double frazione) => inizio.Trasla(fine.Meno(inizio), frazione);

    private static Punto3D Fuoco(SezioneAla sezione) => sezione.BordoEntrata.Trasla(sezione.DirezioneCorda, LineaDeiFuochi * sezione.Corda);

    /// <summary>Il vettore m di un piano perpendicolare a una direzione: quanto si scosta dall'apertura, a pari cammino lungo di lei.</summary>
    private Vettore3D Inclinazione(Vettore3D verso) => verso * (1.0 / verso.Scalare(_apertura)) - _apertura;

    #endregion
}
