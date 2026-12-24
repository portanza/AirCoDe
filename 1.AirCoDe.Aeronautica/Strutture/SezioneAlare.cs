namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Contorno del profilo in una sezione dell'ala, in metri: x dal bordo d'entrata lungo la corda, y verso il dorso.
/// </summary>
/// <remarks>Dorso e Ventre: punti con x crescente dal bordo d'entrata al bordo d'uscita, il primo in comune.</remarks>
public sealed record ContornoSezione(IReadOnlyList<(double X, double Y)> Dorso, IReadOnlyList<(double X, double Y)> Ventre)
{
    /// <summary>
    /// Contorno da una fila di punti attorno al profilo.
    /// </summary>
    /// <remarks>Input: punti in fila, da un bordo d'uscita all'altro passando dal bordo d'entrata, in un verso qualunque. Null se non bastano.</remarks>
    public static ContornoSezione? DaPunti(IReadOnlyList<(double X, double Y)> punti)
    {
        if (punti.Count < 7) return null;
        int entrata = Enumerable.Range(0, punti.Count).MinBy(i => punti[i].X);
        List<(double X, double Y)> primo = Crescente(punti.Take(entrata + 1).Reverse()), secondo = Crescente(punti.Skip(entrata));
        if (primo.Count < 3 || secondo.Count < 3) return null;
        return Media(primo) >= Media(secondo) ? new(primo, secondo) : new(secondo, primo);

        static double Media(List<(double X, double Y)> ramo) => ramo.Average(punto => punto.Y);
        static List<(double X, double Y)> Crescente(IEnumerable<(double X, double Y)> ramo)
        {
            List<(double X, double Y)> tenuti = [];
            foreach ((double X, double Y) punto in ramo)
                if (tenuti.Count == 0 || punto.X > tenuti[^1].X + 1e-9) tenuti.Add(punto);
            return tenuti;
        }
    }

    public double YDorso(double x) => Leggi(Dorso, x);
    public double YVentre(double x) => Leggi(Ventre, x);

    /// <summary>Fin dove arrivano tutti e due i rami.</summary>
    public double Fine => Math.Min(Dorso[^1].X, Ventre[^1].X);

    private static double Leggi(IReadOnlyList<(double X, double Y)> ramo, double x)
    {
        int i = 0;
        while (i < ramo.Count - 2 && x > ramo[i + 1].X) i++;
        double f = Math.Clamp((x - ramo[i].X) / (ramo[i + 1].X - ramo[i].X), 0.0, 1.0);
        return ramo[i].Y + f * (ramo[i + 1].Y - ramo[i].Y);
    }
}

/// <summary>Uno strato di una parete: il pezzo a cui appartiene, il suo spessore [m], il materiale.</summary>
public readonly record struct StratoParete(string Pezzo, double Spessore, Materiale Materiale);

/// <summary>Una soletta concentrata in un nodo: area [m2], spessore [m], lato (1 = dorso, -1 = ventre).</summary>
/// <remarks>Area 0: la soletta e gia una parete, come nel cassone; qui serve solo a verificare la sua fibra piu lontana.</remarks>
public readonly record struct SolettaConcentrata(string Pezzo, int Nodo, double Area, double Spessore, int Lato, Materiale Materiale);

/// <summary>Tensione piu grande di un pezzo in una sezione, e quanto margine resta. Tensioni in MPa.</summary>
/// <remarks>Riserva: resistenza diviso tensione, sotto 1 il pezzo cede; null se il materiale non ha quella resistenza.</remarks>
public sealed record VerificaPezzo(string Pezzo, string Grandezza, double Tensione, double? Resistenza)
{
    public double? Riserva => Resistenza is double limite && Math.Abs(Tensione) > 1e-9 ? limite / Math.Abs(Tensione) : null;
}

/// <summary>
/// La sezione resistente dell'ala: solette, anime e rivestimenti rigidi come pareti sottili.
/// </summary>
/// <remarks>
/// Schema del semiguscio: le solette di I, C e T sono aree concentrate nel loro baricentro, unite dall'anima; il rivestimento rigido
/// davanti al longherone chiude con l'anima la cella che porta la torsione (D-box). Il cassone ha le sue quattro pareti, il listello
/// e una parete sola, il tubo un anello. Un longherone fuori dal rivestimento rigido e una parte separata, unita dalle sole centine.
/// Non contano: tela e film, le centine, le superfici mobili.
/// </remarks>
public sealed class SezioneAlare
{
    #region Dati

    public SezioneSottile Sezione { get; }

    /// <summary>Strati di ogni parete, nello stesso ordine di <see cref="SezioneSottile.Pareti"/>.</summary>
    public IReadOnlyList<IReadOnlyList<StratoParete>> Strati { get; }

    public IReadOnlyList<SolettaConcentrata> Solette { get; }

    /// <summary>Vero per le pareti che stanno sul contorno del profilo.</summary>
    public IReadOnlyList<bool> SulContorno { get; }

    private SezioneAlare(SezioneSottile sezione, IReadOnlyList<IReadOnlyList<StratoParete>> strati, IReadOnlyList<SolettaConcentrata> solette, IReadOnlyList<bool> sulContorno)
        => (Sezione, Strati, Solette, SulContorno) = (sezione, strati, solette, sulContorno);

    #endregion

    #region Materiali che mancano di un dato

    /// <summary>Perche un rivestimento non conta come struttura, oppure null se conta.</summary>
    public static string? Escluso(Rivestimento rivestimento) => rivestimento switch
    {
        { Spessore: <= 0.0 } => $"{rivestimento.Nome}: senza materiale e spessore non porta carico (tela o film).",
        { DatiMateriale.ModuloTaglio: null } => $"{rivestimento.Nome}: il materiale {rivestimento.DatiMateriale!.Nome} non ha Shear Modulus, quindi non conta come struttura.",
        _ => null,
    };

    /// <summary>I dati che mancano a un longherone per il calcolo; vuoto se ci sono tutti.</summary>
    public static IEnumerable<string> Mancanti(Longherone longherone)
    {
        Materiale anima = longherone.Composto ? longherone.MaterialeAnima ?? longherone.Materiale : longherone.Materiale;
        if (longherone.Materiale.ModuloYoung is null)
            yield return $"{longherone.Nome}: il materiale {longherone.Materiale.Nome} non ha Young Modulus.";
        if (anima.ModuloTaglio is null)
            yield return $"{longherone.Nome}: il materiale {anima.Nome} non ha Shear Modulus.";
        if (longherone.Sezione == SezioneLongherone.T && anima.ModuloYoung is null && !ReferenceEquals(anima, longherone.Materiale))
            yield return $"{longherone.Nome}: nella T l'anima fa da seconda soletta, e il materiale {anima.Nome} non ha Young Modulus.";
        if (longherone.Sezione == SezioneLongherone.Box && longherone.Materiale.ModuloTaglio is null && !ReferenceEquals(anima, longherone.Materiale))
            yield return $"{longherone.Nome}: nel cassone anche le solette portano la torsione, e il materiale {longherone.Materiale.Nome} non ha Shear Modulus.";
        if (longherone.Sezione == SezioneLongherone.Tube && longherone.SpessoreParete <= 0.0)
            yield return $"{longherone.Nome}: un tondino pieno non e una parete sottile. Dai uno spessore di parete.";
    }

    #endregion

    #region Costruzione della sezione

    /// <summary>
    /// Costruisce la sezione resistente.
    /// </summary>
    /// <remarks>
    /// Input: contorno, corda [m], longheroni con la loro posizione x/c in questa sezione, rivestimenti; i dati dei materiali devono esserci
    /// (<see cref="Mancanti"/>), i rivestimenti che non contano si saltano. Output: la sezione; null se nessun longherone ci sta.
    /// </remarks>
    public static SezioneAlare? Costruisci(ContornoSezione contorno, double corda, IReadOnlyList<(Longherone Longherone, double Posizione)> longheroni, IReadOnlyList<Rivestimento> rivestimenti)
    {
        List<NodoSezione> nodi = [];
        List<ParetePiana> pareti = [];
        List<IReadOnlyList<StratoParete>> strati = [];
        List<bool> sulContorno = [];
        List<SolettaConcentrata> solette = [];
        /* Dove il rivestimento si attacca a un longherone: x del nodo, x in cui comincia il contatto, nodo sul dorso, nodo sul ventre. */
        List<(double X, double Inizio, int Dorso, int Ventre)> attacchi = [];

        int Nodo(double x, double y, double rigidezza = 0.0)
        {
            nodi.Add(new NodoSezione(x, y, rigidezza));
            return nodi.Count - 1;
        }
        void Parete(int da, int a, IReadOnlyList<StratoParete> composizione, bool contornoProfilo)
        {
            pareti.Add(new ParetePiana(da, a, composizione.Sum(strato => 1e9 * (strato.Materiale.ModuloYoung ?? 0.0) * strato.Spessore), composizione.Sum(strato => 1e9 * strato.Materiale.ModuloTaglio!.Value * strato.Spessore)));
            strati.Add(composizione);
            sulContorno.Add(contornoProfilo);
        }

        #region Longheroni

        foreach ((Longherone longherone, double posizione) in longheroni)
        {
            double x = posizione * corda, mezza = 0.5 * longherone.Larghezza;
            if (x - mezza <= 0.0 || x + mezza >= contorno.Fine) continue;
            string nome = longherone.Nome;

            if (longherone.Sezione == SezioneLongherone.Tube)
            {
                const int Lati = 24;
                double centro = 0.5 * (contorno.YDorso(x) + contorno.YVentre(x)), raggio = 0.5 * (longherone.Larghezza - longherone.SpessoreParete);
                int primo = nodi.Count;
                for (int i = 0; i < Lati; i++)
                    Nodo(x + raggio * Math.Cos(2.0 * Math.PI * i / Lati), centro + raggio * Math.Sin(2.0 * Math.PI * i / Lati));
                for (int i = 0; i < Lati; i++)
                    Parete(primo + i, primo + (i + 1) % Lati, [new(nome, longherone.SpessoreParete, longherone.Materiale)], false);
                continue;
            }

            /* Altezza che sta nel profilo per tutta la larghezza del longherone. */
            double[] prove = [x - mezza, x, x + mezza];
            double alto = prove.Min(contorno.YDorso), basso = prove.Max(contorno.YVentre);
            /* Un longherone piu basso del profilo non tocca il rivestimento: resta una parte separata. Luce ammessa 1 mm per lato. */
            bool tocca = longherone.Altezza <= 0.0 || longherone.Altezza >= alto - basso - 0.002;
            if (longherone.Altezza > 0.0)
                (alto, basso) = (0.5 * (alto + basso + longherone.Altezza), 0.5 * (alto + basso - longherone.Altezza));
            double altezza = alto - basso;
            if (!(altezza > 1e-3)) continue;

            if (!longherone.Composto)
            {
                (int sotto, int sopra) = (Nodo(x, basso), Nodo(x, alto));
                Parete(sotto, sopra, [new(nome, longherone.Larghezza, longherone.Materiale)], false);
                if (tocca) attacchi.Add((x, x - mezza, sopra, sotto));
                continue;
            }

            double soletta = longherone.SolettaPer(altezza), area = longherone.Larghezza * soletta, rigidezza = 1e9 * longherone.Materiale.ModuloYoung!.Value * area;
            Materiale anima = longherone.MaterialeAnima ?? longherone.Materiale;
            StratoParete[] stratoAnima = [new(nome + " web", longherone.SpessoreAnima, anima)];

            if (longherone.Sezione == SezioneLongherone.Box)
            {
                /* Solette come pareti fra le mezzerie delle anime, con lo spessore che conserva la loro area. */
                double passo = longherone.Larghezza - longherone.SpessoreAnima, spessore = area / passo;
                int[] angoli = [Nodo(x - 0.5 * passo, basso + 0.5 * soletta), Nodo(x + 0.5 * passo, basso + 0.5 * soletta), Nodo(x + 0.5 * passo, alto - 0.5 * soletta), Nodo(x - 0.5 * passo, alto - 0.5 * soletta)];
                StratoParete[] stratoSoletta = [new(nome + " caps", spessore, longherone.Materiale)];
                Parete(angoli[0], angoli[1], stratoSoletta, false);
                Parete(angoli[1], angoli[2], stratoAnima, false);
                Parete(angoli[2], angoli[3], stratoSoletta, false);
                Parete(angoli[3], angoli[0], stratoAnima, false);
                foreach ((int angolo, int lato) in new[] { (angoli[2], 1), (angoli[3], 1), (angoli[0], -1), (angoli[1], -1) })
                    solette.Add(new(nome + " caps", angolo, 0.0, soletta, lato, longherone.Materiale));
                if (tocca)
                {
                    attacchi.Add((x - 0.5 * passo, x - mezza, angoli[3], angoli[0]));
                    attacchi.Add((x + 0.5 * passo, x + 0.5 * passo, angoli[2], angoli[1]));
                }
                continue;
            }

            double xAnima = longherone.Sezione switch
            {
                SezioneLongherone.C => x - mezza + 0.5 * longherone.SpessoreAnima,
                SezioneLongherone.CAft => x + mezza - 0.5 * longherone.SpessoreAnima,
                _ => x,
            };
            bool conVentre = longherone.Sezione != SezioneLongherone.T;
            int nodoDorso = Nodo(xAnima, alto - 0.5 * soletta, rigidezza), nodoVentre = conVentre ? Nodo(xAnima, basso + 0.5 * soletta, rigidezza) : Nodo(xAnima, basso);
            solette.Add(new(nome + " caps", nodoDorso, area, soletta, 1, longherone.Materiale));
            if (conVentre)
                solette.Add(new(nome + " caps", nodoVentre, area, soletta, -1, longherone.Materiale));
            Parete(nodoVentre, nodoDorso, stratoAnima, false);
            /* Il rivestimento si incolla sulla soletta: basta che ne raggiunga il bordo anteriore. */
            if (tocca) attacchi.Add((xAnima, x - mezza, nodoDorso, nodoVentre));
        }
        if (pareti.Count == 0) return null;

        #endregion

        #region Rivestimenti rigidi lungo il contorno

        Rivestimento[] rigidi = [.. rivestimenti.Where(rivestimento => Escluso(rivestimento) is null)];
        if (rigidi.Length > 0)
        {
            double fine = Math.Min(contorno.Fine, rigidi.Max(rivestimento => rivestimento.EstensioneCorda) * corda), vicino = 0.004 * corda;
            (double X, double Inizio, int Dorso, int Ventre)[] uniti = [.. attacchi.Where(attacco => attacco.Inizio <= fine + 1e-9).OrderBy(attacco => attacco.X)];
            double[] estremi = [.. rigidi.Select(rivestimento => Math.Min(contorno.Fine, rivestimento.EstensioneCorda * corda)).Distinct()];

            /* Un ramo dal bordo d'entrata alla fine: i punti del profilo, i nodi dei longheroni, le fini dei rivestimenti. */
            List<(double X, int Nodo)> Ramo(IReadOnlyList<(double X, double Y)> profilo, Func<double, double> quota, Func<(double X, double Inizio, int Dorso, int Ventre), int> attacco, int entrata)
            {
                List<(double X, int Nodo)> ramo = [.. uniti.Select(unito => (unito.X, attacco(unito)))];
                foreach (double estremo in estremi)
                    if (ramo.All(punto => Math.Abs(punto.X - estremo) > 1e-6))
                        ramo.Add((estremo, Nodo(estremo, quota(estremo))));
                double[] fissi = [.. ramo.Select(punto => punto.X)];
                foreach ((double x, double y) in profilo.Skip(1))
                    if (x < fine && fissi.All(fisso => Math.Abs(fisso - x) > vicino))
                        ramo.Add((x, Nodo(x, y)));
                return [(0.0, entrata), .. ramo.OrderBy(punto => punto.X)];
            }

            int nodoEntrata = Nodo(contorno.Dorso[0].X, contorno.Dorso[0].Y);
            List<(double X, int Nodo)> dorso = Ramo(contorno.Dorso, contorno.YDorso, unito => unito.Dorso, nodoEntrata), ventre = Ramo(contorno.Ventre, contorno.YVentre, unito => unito.Ventre, nodoEntrata);

            StratoParete[] Composizione(double x) => [.. rigidi.Where(rivestimento => rivestimento.EstensioneCorda * corda >= x - 1e-6)
                .Select(rivestimento => new StratoParete(rivestimento.Nome, rivestimento.Spessore, rivestimento.DatiMateriale!))];
            /* In fila: dal dorso, per il bordo d'entrata, al ventre. */
            for (int i = dorso.Count - 1; i > 0; i--)
                Parete(dorso[i].Nodo, dorso[i - 1].Nodo, Composizione(Math.Min(dorso[i].X, fine)), true);
            for (int i = 1; i < ventre.Count; i++)
                Parete(ventre[i - 1].Nodo, ventre[i].Nodo, Composizione(Math.Min(ventre[i].X, fine)), true);

            /* Rivestimento fino al bordo d'uscita: li dorso e ventre si toccano. */
            if (rigidi.Any(rivestimento => rivestimento.EstensioneCorda * corda >= contorno.Fine - vicino))
            {
                (int ultimoDorso, int ultimoVentre) = (dorso[^1].Nodo, ventre[^1].Nodo);
                if (Math.Abs(nodi[ultimoDorso].Y - nodi[ultimoVentre].Y) > 1e-6)
                    Parete(ultimoVentre, ultimoDorso, Composizione(fine), true);
                else
                    pareti = [.. pareti.Select(parete => parete.A == ultimoVentre ? parete with { A = ultimoDorso } : parete)];
            }
        }

        #endregion

        /* Nodi rimasti senza pareti: il ventre unito al dorso nel bordo d'uscita. */
        bool[] usati = new bool[nodi.Count];
        foreach (ParetePiana parete in pareti) usati[parete.Da] = usati[parete.A] = true;
        int[] nuovi = new int[nodi.Count];
        for (int i = 0, n = 0; i < nodi.Count; i++) nuovi[i] = usati[i] ? n++ : -1;
        return new SezioneAlare(
            new SezioneSottile([.. nodi.Where((_, i) => usati[i])], [.. pareti.Select(parete => parete with { Da = nuovi[parete.Da], A = nuovi[parete.A] })]),
            strati, [.. solette.Select(soletta => soletta with { Nodo = nuovi[soletta.Nodo] })], sulContorno);
    }

    #endregion

    #region Tensioni e riserve dei pezzi

    /// <summary>
    /// Tensioni piu grandi di ogni pezzo, con la resistenza del suo materiale.
    /// </summary>
    /// <remarks>
    /// Input: stato della sezione. Output, per pezzo: tau delle pareti (il flusso si divide fra gli strati come G t), sigma di trazione
    /// e di compressione, sulla fibra piu lontana per le solette. Se manca la resistenza a trazione si usa quella a flessione, come per i
    /// legni, dove e la fibra tesa a cedere. Non si verifica l'instabilita di anime e rivestimenti.
    /// </remarks>
    public IReadOnlyList<VerificaPezzo> Verifiche(StatoSezione stato)
    {
        Dictionary<string, (double Tau, double Trazione, double Compressione, Materiale Materiale, bool Parete)> pezzi = [];
        void Segna(string pezzo, Materiale materiale, double tau, double sigma, bool parete)
        {
            var prima = pezzi.GetValueOrDefault(pezzo, (0.0, 0.0, 0.0, materiale, false));
            pezzi[pezzo] = (Math.Max(prima.Item1, Math.Abs(tau)), Math.Max(prima.Item2, sigma), Math.Max(prima.Item3, -sigma), materiale, prima.Item5 || parete);
        }

        for (int k = 0; k < Strati.Count; k++)
        {
            double flusso = stato.Flussi[k].Massimo, somma = Strati[k].Sum(strato => strato.Materiale.ModuloTaglio!.Value * strato.Spessore);
            foreach (StratoParete strato in Strati[k])
            {
                double tau = flusso * strato.Materiale.ModuloTaglio!.Value / somma / 1e6, modulo = 1e3 * (strato.Materiale.ModuloYoung ?? 0.0);
                foreach (int nodo in new[] { Sezione.Pareti[k].Da, Sezione.Pareti[k].A })
                    Segna(strato.Pezzo, strato.Materiale, tau, modulo * stato.Deformazioni[nodo], true);
            }
        }
        foreach (SolettaConcentrata soletta in Solette)
            Segna(soletta.Pezzo, soletta.Materiale, 0.0, 1e3 * soletta.Materiale.ModuloYoung!.Value * (stato.Deformazioni[soletta.Nodo] + stato.DerivataDeformazioneY * 0.5 * soletta.Lato * soletta.Spessore), false);

        List<VerificaPezzo> verifiche = [];
        foreach ((string pezzo, var valori) in pezzi)
        {
            if (valori.Parete)
                verifiche.Add(new(pezzo, "shear", valori.Tau, valori.Materiale.ResistenzaTaglio));
            if (valori.Materiale.ModuloYoung is null) continue;
            verifiche.Add(new(pezzo, "tension", valori.Trazione, valori.Materiale.ResistenzaTrazione ?? valori.Materiale.ResistenzaFlessione));
            verifiche.Add(new(pezzo, "compression", valori.Compressione, valori.Materiale.ResistenzaCompressione));
        }
        return verifiche;
    }

    #endregion
}

/// <summary>Una sezione risolta: sollecitazioni, sezione resistente, flussi, centro di taglio e verifiche.</summary>
public sealed record SezioneRisolta(StazioneSollecitata Stazione, SezioneAlare Sezione, StatoSezione Stato, (double X, double Y) CentroTaglio, IReadOnlyList<VerificaPezzo> Verifiche)
{
    /// <summary>Risolve una stazione. Input: sezione resistente nella stazione. Output: tutto cio che serve a disegni e diagrammi.</summary>
    public static SezioneRisolta Da(StazioneSollecitata stazione, SezioneAlare sezione)
    {
        StatoSezione stato = sezione.Sezione.Risolvi(stazione.PerSezione());
        return new(stazione, sezione, stato, sezione.Sezione.CentroTaglio(), sezione.Verifiche(stato));
    }

    /// <summary>Flusso piu grande in modulo di un pezzo [N/m]; 0 se il pezzo non c'e.</summary>
    public double FlussoMassimo(string pezzo)
        => Enumerable.Range(0, Sezione.Strati.Count).Where(k => Sezione.Strati[k].Any(strato => strato.Pezzo == pezzo)).Select(k => Math.Abs(Stato.Flussi[k].Massimo)).DefaultIfEmpty().Max();

    #region Freccia e rotazione dell'estremita

    /// <summary>
    /// Quanto si alza e quanto ruota l'estremita di una semiala incastrata alla radice.
    /// </summary>
    /// <remarks>
    /// Input: sezioni dalla radice in fuori, apertura della semiala [m]. Output: freccia [m], positiva verso il dorso, da
    /// v'' = -e'y; rotazione [gradi], positiva cabrante, da theta'. Integrali con la regola dei trapezi. Non conta lo scorrimento per taglio.
    /// </remarks>
    public static (double Freccia, double RotazioneGradi) Estremita(IReadOnlyList<SezioneRisolta> sezioni, double apertura)
    {
        double freccia = 0.0, rotazione = 0.0;
        for (int i = 0; i + 1 < sezioni.Count; i++)
        {
            (SezioneRisolta a, SezioneRisolta b) = (sezioni[i], sezioni[i + 1]);
            double passo = b.Stazione.Eta - a.Stazione.Eta;
            freccia -= 0.5 * passo * (a.Stato.DerivataDeformazioneY * (apertura - a.Stazione.Eta) + b.Stato.DerivataDeformazioneY * (apertura - b.Stazione.Eta));
            rotazione -= 0.5 * passo * (a.Stato.RotazioneUnitaria + b.Stato.RotazioneUnitaria);
        }
        return (freccia, rotazione * 180.0 / Math.PI);
    }

    #endregion
}
