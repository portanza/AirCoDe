using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equipaggio;

/// <summary>
/// Legge una persona con il suo scheletro da un file FBX binario, o da un pacchetto di Unity che ne contiene uno.
/// </summary>
/// <remarks>
/// Input: percorso di un file .fbx o .unitypackage. Output: <see cref="FiguraArticolata"/> in metri, terna Rhino.
/// Un pacchetto di Unity e un archivio tar compresso: ogni file sta in una cartella sua e si chiama "asset". Si guarda come comincia
/// ciascuno e si tiene, fra i modelli FBX con uno scheletro, quello con piu vertici. Niente viene copiato sul disco.
/// Verso l'alto e davanti si ricavano dallo scheletro: dalle anche alla testa, dalla caviglia alla punta del piede.
/// </remarks>
public static class LettoreFigura
{
    private const string Intestazione = "Kaydara FBX Binary";

    #region Dal file alla figura

    /// <summary>Legge la figura; se non si puo, solleva <see cref="InvalidDataException"/> con la spiegazione.</summary>
    public static FiguraArticolata Leggi(string percorso)
    {
        if (!percorso.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase))
            return DaFbx(File.ReadAllBytes(percorso));

        FiguraArticolata? migliore = null;
        string motivo = "nel pacchetto non c'e nessun modello FBX binario.";
        using FileStream file = File.OpenRead(percorso);
        using GZipStream aperto = new(file, CompressionMode.Decompress);
        using TarReader archivio = new(aperto);
        byte[] inizio = new byte[Intestazione.Length];
        while (archivio.GetNextEntry() is { } voce)
        {
            if (voce.DataStream is not { } dati || dati.ReadAtLeast(inizio, inizio.Length, false) < inizio.Length || Encoding.ASCII.GetString(inizio) != Intestazione) continue;
            using MemoryStream memoria = new();
            memoria.Write(inizio);
            dati.CopyTo(memoria);
            try
            {
                FiguraArticolata letta = DaFbx(memoria.ToArray());
                if (migliore is null || letta.Parti.Sum(parte => parte.Vertici.Count) > migliore.Parti.Sum(parte => parte.Vertici.Count)) migliore = letta;
            }
            catch (InvalidDataException errore)
            {
                motivo = errore.Message;
            }
        }
        return migliore ?? throw new InvalidDataException(motivo);
    }

    /// <summary>La figura contenuta in un file FBX binario gia letto; <see cref="InvalidDataException"/> se non c'e o se il file e rovinato.</summary>
    public static FiguraArticolata DaFbx(byte[] contenuto)
    {
        try
        {
            return Interpreta(contenuto);
        }
        catch (Exception errore) when (errore is InvalidOperationException or ArgumentException or InvalidCastException or IndexOutOfRangeException or ArithmeticException or KeyNotFoundException)
        {
            throw new InvalidDataException("il modello non e fatto come ci si aspetta: manca qualche dato.", errore);
        }
    }

    private static FiguraArticolata Interpreta(byte[] contenuto)
    {
        IReadOnlyList<NodoFbx> radice = NodoFbx.Leggi(contenuto);
        NodoFbx oggetti = radice.FirstOrDefault(nodo => nodo.Nome == "Objects") ?? throw new InvalidDataException("il file FBX non contiene oggetti.");
        Dictionary<long, NodoFbx> perCodice = [];
        foreach (NodoFbx oggetto in oggetti.Figli)
            if (oggetto.Valori is [long codice, ..]) perCodice[codice] = oggetto;

        /* Collegamenti: da ogni oggetto a quello che lo contiene, e viceversa. */
        ILookup<long, long> sopra = Collegamenti(radice).ToLookup(legame => legame.Figlio, legame => legame.Padre), sotto = Collegamenti(radice).ToLookup(legame => legame.Padre, legame => legame.Figlio);
        IEnumerable<NodoFbx> Contenuti(long codice, string nome) => sotto[codice].Where(perCodice.ContainsKey).Select(figlio => perCodice[figlio]).Where(nodo => nodo.Nome == nome);

        #region Ossa e loro posizione

        Dictionary<long, Matrice> posizioni = [];
        foreach (NodoFbx posa in oggetti.Figli.Where(nodo => nodo.Nome == "Pose").SelectMany(posa => posa.Figli).Where(nodo => nodo.Nome == "PoseNode"))
            if (posa.Figlio("Node")?.Valori is [long codice, ..] && posa.Figlio("Matrix")?.Valori is [double[] { Length: 16 } valori, ..]) posizioni[codice] = new Matrice(valori);

        List<(NodoFbx Maglia, long Codice, List<(long Osso, int[] Vertici, double[] Pesi)> Gruppi, Matrice Posto)> maglie = [];
        foreach (NodoFbx maglia in oggetti.Figli.Where(nodo => nodo.Nome == "Geometry"))
        {
            long codice = (long)maglia.Valori[0];
            List<(long, int[], double[])> gruppi = [];
            Matrice? posto = null;
            foreach (NodoFbx gruppo in Contenuti(codice, "Deformer").SelectMany(pelle => Contenuti((long)pelle.Valori[0], "Deformer")))
            {
                if (Contenuti((long)gruppo.Valori[0], "Model").FirstOrDefault() is not { } osso) continue;
                long codiceOsso = (long)osso.Valori[0];
                if (gruppo.Figlio("TransformLink")?.Valori is [double[] { Length: 16 } legato, ..])
                {
                    posizioni[codiceOsso] = new Matrice(legato);
                    /* La matrice del gruppo porta dalla maglia all'osso: insieme a quella dell'osso da il posto della maglia. */
                    if (posto is null && gruppo.Figlio("Transform")?.Valori is [double[] { Length: 16 } verso, ..]) posto = new Matrice(legato).Per(new Matrice(verso));
                }
                if (gruppo.Figlio("Indexes")?.Valori is [int[] vertici, ..] && gruppo.Figlio("Weights")?.Valori is [double[] pesi, ..] && vertici.Length == pesi.Length)
                    gruppi.Add((codiceOsso, vertici, pesi));
            }
            if (gruppi.Count > 0) maglie.Add((maglia, codice, gruppi, posto ?? Matrice.Identita));
        }
        if (maglie.Count == 0) throw new InvalidDataException("il modello non ha uno scheletro che muove la pelle: serve una figura con lo scheletro (rigged).");

        long[] codiciOssa = [.. posizioni.Keys.Where(codice => perCodice.TryGetValue(codice, out NodoFbx? modello) && modello.Nome == "Model" && !maglie.Any(maglia => sopra[maglia.Codice].Contains(codice)))];
        Dictionary<long, int> indici = codiciOssa.Select((codice, i) => (codice, i)).ToDictionary(coppia => coppia.codice, coppia => coppia.i);
        int Padre(long codice)
        {
            for (int giro = 0; giro < 100; giro++)
            {
                long[] padri = [.. sopra[codice].Where(padre => perCodice.TryGetValue(padre, out NodoFbx? modello) && modello.Nome == "Model")];
                if (padri.Length == 0) return -1;
                codice = padri[0];
                if (indici.TryGetValue(codice, out int indice)) return indice;
            }
            return -1;
        }
        OssoFigura[] ossa = [.. codiciOssa.Select(codice => new OssoFigura(NomeDi(perCodice[codice]), Padre(codice), posizioni[codice].Origine))];

        #endregion

        #region Parti da tenere

        string[] nomi = [.. maglie.Select(maglia => sopra[maglia.Codice].Where(perCodice.ContainsKey).Select(codice => perCodice[codice]).FirstOrDefault(nodo => nodo.Nome == "Model") is { } modello ? NomeDi(modello) : NomeDi(maglia.Maglia))];
        List<ParteFigura> parti = [];
        for (int i = 0; i < maglie.Count; i++)
        {
            if (!DaTenere(nomi[i], nomi)) continue;
            (NodoFbx maglia, _, var gruppi, Matrice posto) = maglie[i];
            if (maglia.Figlio("Vertices")?.Valori is not [double[] coordinate, ..] || maglia.Figlio("PolygonVertexIndex")?.Valori is not [int[] giri, ..]) continue;
            Punto3D[] vertici = [.. Enumerable.Range(0, coordinate.Length / 3).Select(k => posto.Porta(new Punto3D(coordinate[3 * k], coordinate[3 * k + 1], coordinate[3 * k + 2])))];

            /* L'ultimo vertice di ogni faccia e scritto negativo. */
            List<int[]> facce = [];
            List<int> faccia = [];
            foreach (int giro in giri)
            {
                faccia.Add(giro < 0 ? ~giro : giro);
                if (giro >= 0) continue;
                if (faccia.Count >= 3 && faccia.All(vertice => vertice < vertici.Length)) facce.Add([.. faccia]);
                faccia.Clear();
            }

            List<(int, double)>[] pesi = [.. vertici.Select(_ => new List<(int, double)>())];
            foreach ((long osso, int[] mossi, double[] quanto) in gruppi)
                for (int k = 0; k < mossi.Length; k++)
                    if (quanto[k] > 0.0 && mossi[k] >= 0 && mossi[k] < pesi.Length && indici.TryGetValue(osso, out int indice)) pesi[mossi[k]].Add((indice, quanto[k]));
            parti.Add(new ParteFigura(nomi[i], Tipo(nomi[i]), vertici, facce, [.. pesi.Select(voci => voci.ToArray())]));
        }
        if (parti.Count == 0) throw new InvalidDataException("nel modello non c'e nessuna parte del corpo.");

        #endregion

        return InPiedi(new FiguraArticolata(parti, ossa));
    }

    private static IEnumerable<(long Figlio, long Padre)> Collegamenti(IReadOnlyList<NodoFbx> radice)
        => (radice.FirstOrDefault(nodo => nodo.Nome == "Connections")?.Figli ?? []).Where(nodo => nodo.Valori is [string, long, long, ..]).Select(nodo => ((long)nodo.Valori[1], (long)nodo.Valori[2]));

    /// <summary>Il nome di un oggetto, senza il tipo che il formato gli accoda.</summary>
    private static string NomeDi(NodoFbx nodo) => nodo.Valori.Count > 1 && nodo.Valori[1] is string nome ? nome.Split('\0')[0] : "";

    #endregion

    #region Quali parti e di che cosa sono

    /// <summary>Cose che un pilota seduto non porta addosso.</summary>
    private static readonly string[] Superflue = ["bag", "backpack", "balaclava", "clothface", "mask", "jacket", "coat", "weapon", "jaw", "teeth", "tongue"];
    private static readonly string[] Maglie = ["pullover", "shirt", "sweater", "top", "torso"], Pantaloni = ["pants", "trouser", "jeans", "bottom"], Scarpe = ["shoe", "boot", "sneaker"];

    /// <summary>
    /// Vero se la parte si disegna: niente zaini e cappucci, e niente pezzi di corpo che i vestiti coprono gia.
    /// </summary>
    /// <remarks>Un modello solo, senza vestiti separati, si tiene tutto. Se non resterebbe niente si tiene ogni parte.</remarks>
    private static bool DaTenere(string nome, string[] tutti)
    {
        static string Semplice(string nome) => new([.. nome.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        bool Superflua(string semplice) => Superflue.Any(semplice.Contains);
        string[] semplici = [.. tutti.Select(Semplice)];
        if (semplici.All(Superflua)) return true;
        bool Ci(string[] parole) => semplici.Any(altro => !Superflua(altro) && parole.Any(altro.Contains));
        bool Contiene(string[] parole) => parole.Any(Semplice(nome).Contains);
        string questo = Semplice(nome);
        if (Superflua(questo)) return false;
        if (questo.Contains("leg") && Ci(Pantaloni)) return false;
        if ((questo.Contains("feet") || questo.Contains("foot")) && Ci(Scarpe)) return false;
        return !(questo.Contains("body") && !Contiene(Maglie) && Ci(Maglie) && Ci(["arm", "hand"]));
    }

    private static TipoParteFigura Tipo(string nome)
    {
        string questo = nome.ToLowerInvariant();
        bool Contiene(string[] parole) => parole.Any(questo.Contains);
        return Contiene(["eye"]) && !Contiene(["brow", "lash", "wear", "glass"]) ? TipoParteFigura.Occhi : Contiene(Scarpe) ? TipoParteFigura.Scarpe : Contiene(Pantaloni) ? TipoParteFigura.Pantaloni : Contiene(Maglie) ? TipoParteFigura.Maglia
            : Contiene(["head", "arm", "hand", "leg", "body", "skin", "face", "feet"]) ? TipoParteFigura.Pelle : TipoParteFigura.Altro;
    }

    #endregion

    #region Terna e misure

    /// <summary>La stessa figura in metri, in piedi lungo Z, rivolta verso Y negative, con le anche sull'asse.</summary>
    private static FiguraArticolata InPiedi(FiguraArticolata letta)
    {
        if (letta.Mancanti() is { Count: > 0 } mancanti)
            throw new InvalidDataException($"allo scheletro mancano: {string.Join(", ", mancanti)}. Si riconoscono i nomi delle ossa di Unreal, Mixamo e Unity.");

        Punto3D Osso(OssoCorpo osso, int lato = 0) => letta.Ossa[letta.Trova(osso, lato)].Articolazione;
        Vettore3D su = Asse(Osso(OssoCorpo.Testa).Meno(Osso(OssoCorpo.Bacino)), null);
        Vettore3D sinistra = Asse(Osso(OssoCorpo.Coscia, 1).Meno(Osso(OssoCorpo.Coscia, -1)), su), davanti = sinistra.Vettoriale(su);
        Punto3D mezzo = Osso(OssoCorpo.Coscia, 1).Trasla(Osso(OssoCorpo.Coscia, -1).Meno(Osso(OssoCorpo.Coscia, 1)), 0.5);

        /* Le unita non sono sempre dichiarate: una persona e alta fra uno e due metri e mezzo. */
        IEnumerable<double> quote = letta.Parti.SelectMany(parte => parte.Vertici).Select(punto => punto.Meno(mezzo).Scalare(su));
        double alta = quote.Max() - quote.Min(), scala = 1.0;
        foreach (double prova in new[] { 1.0, 0.01, 0.001, 0.0254, 100.0 })
            if (alta * prova is > 1.0 and < 2.5)
            {
                scala = prova;
                break;
            }
        Punto3D Porta(Punto3D punto)
        {
            Vettore3D v = punto.Meno(mezzo) * scala;
            return new Punto3D(v.Scalare(sinistra), -v.Scalare(davanti), v.Scalare(su));
        }
        return new FiguraArticolata([.. letta.Parti.Select(parte => parte with { Vertici = [.. parte.Vertici.Select(Porta)] })], [.. letta.Ossa.Select(osso => osso with { Articolazione = Porta(osso.Articolazione) })]);
    }

    /// <summary>L'asse coordinato piu vicino a un vettore, escluso quello dato.</summary>
    private static Vettore3D Asse(Vettore3D vettore, Vettore3D? escluso)
    {
        Vettore3D[] assi = [new(1.0, 0.0, 0.0), new(0.0, 1.0, 0.0), new(0.0, 0.0, 1.0)];
        Vettore3D scelto = assi.Where(asse => escluso is not { } altro || Math.Abs(asse.Scalare(altro)) < 0.5).MaxBy(asse => Math.Abs(asse.Scalare(vettore)));
        return scelto * Math.Sign(scelto.Scalare(vettore));
    }

    /// <summary>Matrice 4x4 del formato FBX: assi e origine una riga dopo l'altra.</summary>
    private readonly struct Matrice(double[] valori)
    {
        private readonly double[] valori = valori;
        internal static Matrice Identita => new([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
        internal Punto3D Origine => new(valori[12], valori[13], valori[14]);
        internal Punto3D Porta(Punto3D p) => new(p.X * valori[0] + p.Y * valori[4] + p.Z * valori[8] + valori[12], p.X * valori[1] + p.Y * valori[5] + p.Z * valori[9] + valori[13], p.X * valori[2] + p.Y * valori[6] + p.Z * valori[10] + valori[14]);
        /// <summary>Prima l'altra, poi questa.</summary>
        internal Matrice Per(Matrice altra)
        {
            double[] esito = new double[16];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    for (int k = 0; k < 4; k++) esito[4 * i + j] += altra.valori[4 * i + k] * valori[4 * k + j];
            return new Matrice(esito);
        }
    }

    #endregion
}

/// <summary>Un nodo del formato FBX binario: nome, valori, nodi contenuti.</summary>
internal sealed record NodoFbx(string Nome, IReadOnlyList<object> Valori, IReadOnlyList<NodoFbx> Figli)
{
    internal NodoFbx? Figlio(string nome) => Figli.FirstOrDefault(nodo => nodo.Nome == nome);

    /// <summary>I nodi principali del file. Dalla versione 7500 le lunghezze sono scritte con 8 byte, prima con 4.</summary>
    internal static IReadOnlyList<NodoFbx> Leggi(byte[] contenuto)
    {
        const int Testa = 27;
        if (contenuto.Length < Testa || !Encoding.ASCII.GetString(contenuto, 0, 18).StartsWith("Kaydara FBX Binary", StringComparison.Ordinal))
            throw new InvalidDataException("non e un file FBX binario.");
        bool lungo = BitConverter.ToInt32(contenuto, 23) >= 7500;
        int posizione = Testa;
        List<NodoFbx> nodi = [];
        try
        {
            while (Nodo(contenuto, ref posizione, lungo, contenuto.Length, 0) is { } nodo) nodi.Add(nodo);
        }
        catch (Exception errore) when (errore is ArgumentException or IndexOutOfRangeException or OverflowException or InvalidDataException or EndOfStreamException)
        {
            throw new InvalidDataException("il file FBX e rovinato o incompleto.", errore);
        }
        return nodi;
    }

    /// <summary>
    /// Un nodo con i suoi figli; null al nodo vuoto che chiude un elenco.
    /// </summary>
    /// <remarks>Ogni nodo deve finire dopo dove comincia e dentro quello che lo contiene: cosi un file rovinato non fa girare a vuoto.</remarks>
    private static NodoFbx? Nodo(byte[] b, ref int posizione, bool lungo, int limite, int profondita)
    {
        const int ProfonditaMassima = 64;
        if (profondita > ProfonditaMassima) throw new InvalidDataException("troppi nodi uno dentro l'altro.");
        int Lunghezza(int quale, int dove) => lungo ? checked((int)BitConverter.ToInt64(b, dove + 8 * quale)) : checked((int)BitConverter.ToUInt32(b, dove + 4 * quale));
        int fine = Lunghezza(0, posizione), quanti = Lunghezza(1, posizione), byteValori = Lunghezza(2, posizione);
        posizione += lungo ? 24 : 12;
        int nome = b[posizione++];
        string testo = Encoding.ASCII.GetString(b, posizione, nome);
        posizione += nome;
        if (fine == 0) return null;

        int dopoValori = checked(posizione + byteValori);
        if (byteValori < 0 || quanti < 0 || quanti > byteValori || dopoValori > fine || fine > limite) throw new InvalidDataException("lunghezze sbagliate.");
        List<object> valori = [];
        for (int i = 0; i < quanti; i++) valori.Add(Valore(b, ref posizione));
        posizione = dopoValori;
        List<NodoFbx> figli = [];
        while (posizione < fine && Nodo(b, ref posizione, lungo, fine, profondita + 1) is { } figlio) figli.Add(figlio);
        posizione = fine;
        return new NodoFbx(testo, valori, figli);
    }

    /// <summary>Un valore: una lettera dice il tipo. Le minuscole sono elenchi, che possono essere compressi.</summary>
    private static object Valore(byte[] b, ref int posizione)
    {
        char tipo = (char)b[posizione++];
        int dove = posizione;
        switch (tipo)
        {
            case 'Y': posizione += 2; return (long)BitConverter.ToInt16(b, dove);
            case 'C': posizione += 1; return b[dove] != 0;
            case 'I': posizione += 4; return (long)BitConverter.ToInt32(b, dove);
            case 'F': posizione += 4; return (double)BitConverter.ToSingle(b, dove);
            case 'D': posizione += 8; return BitConverter.ToDouble(b, dove);
            case 'L': posizione += 8; return BitConverter.ToInt64(b, dove);
            case 'S' or 'R':
                int lunghezza = BitConverter.ToInt32(b, dove);
                posizione += checked(4 + lunghezza);
                return tipo == 'S' ? Encoding.UTF8.GetString(b, dove + 4, lunghezza) : "";
        }
        int numero = BitConverter.ToInt32(b, dove), compresso = BitConverter.ToInt32(b, dove + 4), byteScritti = BitConverter.ToInt32(b, dove + 8);
        int misura = tipo switch { 'd' or 'l' => 8, 'f' or 'i' => 4, 'b' or 'c' => 1, _ => throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"tipo {tipo} sconosciuto.")) };
        posizione = checked(dove + 12 + byteScritti);
        /* La compressione del formato non supera mille volte: un numero piu grande e un file rovinato. */
        if (numero < 0 || byteScritti < 0 || posizione > b.Length || (long)numero * misura > 1100L * byteScritti + 64) throw new InvalidDataException("elenco di lunghezza sbagliata.");
        byte[] dati;
        if (compresso == 1)
        {
            using ZLibStream aperto = new(new MemoryStream(b, dove + 12, byteScritti), CompressionMode.Decompress);
            dati = new byte[checked(numero * misura)];
            aperto.ReadExactly(dati);
        }
        else
            dati = b[(dove + 12)..posizione];
        return tipo switch
        {
            'd' => Enumerable.Range(0, numero).Select(i => BitConverter.ToDouble(dati, 8 * i)).ToArray(),
            'f' => Enumerable.Range(0, numero).Select(i => (double)BitConverter.ToSingle(dati, 4 * i)).ToArray(),
            'i' => Enumerable.Range(0, numero).Select(i => BitConverter.ToInt32(dati, 4 * i)).ToArray(),
            _ => dati,
        };
    }
}
