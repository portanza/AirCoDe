using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace AirCoDe.Geometria.Ali;

public static partial class CostruttoreSuperficiMobili
{
    #region Divisori delle superfici mobili di un'ala

    /// <summary>
    /// I divisori delle superfici mobili di un'ala: servono a separare la struttura che resta ferma da quella che ruota.
    /// </summary>
    /// <remarks>
    /// Input: ala distesa (senza rotazione attorno a X) con la sua geometria, in metri; la prima superficie e la semiala destra. Bordo: spessore
    /// dello strato che orla ogni taglio (<see cref="Divisore.Bordi"/>), 0 = nessuno.
    /// Output: un divisore per superficie mobile, sulla semiala destra; vuoto se non ce ne sono o se l'ala non si chiude in un solido.
    /// </remarks>
    public static IReadOnlyList<Divisore> Divisori(DefinizioneAla ala, RisultatoAla risultato, double tolleranza, IDiagnostica diagnostica, double bordo = 0.0)
    {
        if (ala.Mobili.Count == 0 || risultato.Superfici.Count == 0)
            return [];

        if (Solido(risultato.Superfici[0], tolleranza) is not { } semiala)
        {
            diagnostica.Avviso("Control Surfaces", "La superficie dell'ala non si chiude in un solido: la struttura resta intera e non segue le superfici mobili.");
            return [];
        }

        List<Divisore> divisori = [];
        foreach (SuperficieMobile mobile in ala.Mobili)
        {
            Divisore divisore = new(ala, risultato, mobile, semiala, bordo);
            if (divisore.Riuscito) divisori.Add(divisore);
            else diagnostica.Avviso("Control Surfaces", $"{mobile.Nome}: il solido di taglio non e costruibile, la struttura non segue questa superficie mobile.");
        }
        return divisori;
    }

    #endregion

    /// <summary>
    /// Divide i pezzi della struttura fra parte fissa e parte mobile, con lo stesso taglio della superficie dell'ala.
    /// </summary>
    /// <remarks>
    /// Input: pezzi della semiala destra distesa, in metri, con la superficie mobile a zero.
    /// Output: cio che resta fuori dall'incavo (fisso) e cio che sta nella parte mobile, non ancora ruotato: fra i due c'e la
    /// luce del taglio, piu lo strato che lo orla da una parte e dall'altra. Per ruotare la parte mobile c'e <see cref="Rotazione"/>.
    /// Lungo l'apertura le misure sono distanze di centina (<see cref="PianiCentine"/>), dalla radice verso l'estremita.
    /// </remarks>
    public sealed class Divisore
    {
        #region Margini e tolleranze dei pezzi di struttura

        /// <summary>Sotto questa distanza un pezzo che entra nello spazio della superficie mobile non si taglia: la luce e piu grande.</summary>
        private const double Sfioramento = 1e-4;

        /// <summary>Distanza dei pezzi spostati dai fianchi della parte mobile, in metri.</summary>
        private const double MargineFianchi = 2e-4;

        /* Pezzi spessi pochi millimetri: tolleranze piu strette di quelle dell'ala. */
        private static readonly double[] Tolleranze = [1e-5, 1e-4, 1e-6];

        #endregion

        #region Ala, superficie mobile e spazio che occupa in apertura

        private readonly DefinizioneAla _ala;
        private readonly RisultatoAla _risultato;
        private readonly Brep _semiala;
        private readonly Dictionary<(int Ritocco, bool ConBordo), Taglio?> _tagli = [];

        /// <summary>Spessore dello strato che orla il taglio, sulla parte fissa e su quella mobile, in metri; 0 = nessuno.</summary>
        internal double Bordo { get; }

        /* Il primo taglio che si costruisce; null se nessuno. */
        private readonly Taglio? _primo;

        /// <summary>Vero se il solido di taglio si costruisce.</summary>
        internal bool Riuscito => _primo is not null;

        internal Divisore(DefinizioneAla ala, RisultatoAla risultato, SuperficieMobile mobile, Brep semiala, double bordo)
        {
            (_ala, _risultato, _semiala, Mobile, Bordo) = (ala, risultato, semiala, mobile, bordo);

            for (int ritocco = 0; ritocco <= RitocchiMassimi && _primo is null; ritocco++)
                _primo = TaglioA(ritocco);
            (Inizio, Fine) = (double.NegativeInfinity, double.PositiveInfinity);
            (_distanzaInizio, _distanzaFine) = (double.NegativeInfinity, double.PositiveInfinity);
            if (_primo is not { } taglio)
                return;

            double Distanza(Point3d punto) => risultato.Centine.Distanza(punto);
            /* La cerniera si ferma sotto la punta che gira, la superficie mobile no. */
            Estensione = (Distanza(taglio.Cerniera.From), mobile.HaCorno ? risultato.Centine.Distanze[^1] : Distanza(taglio.Cerniera.To));
            if (mobile.InizioApertura > 1e-9) Inizio = Estensione.Interna;
            if (mobile.FineApertura < 1.0 - 1e-9) Fine = Estensione.Esterna;

            foreach ((Point3d punto, Vector3d fuori, double rientro) in taglio.Fianchi)
                if (fuori * taglio.Cerniera.Direction < 0.0) _distanzaInizio = Math.Max(_distanzaInizio, Distanza(punto) + rientro + MargineFianchi);
                else _distanzaFine = Math.Min(_distanzaFine, Distanza(punto) - rientro - MargineFianchi);

            /* La fessura e parallela al piano di simmetria, le centine no: il suo bordo ne incontra piu d'una, dal fondo al bordo d'uscita. */
            if (mobile.MetaUnite(ala) && mobile.ProfonditaFessura > 1e-9 && mobile.LarghezzaFessura > 1e-9)
            {
                Stazione radice = StazioneA(ala, risultato, 0.0);
                Vector3d mezza = risultato.Centine.A(0.0).ZAxis * (0.5 * mobile.LarghezzaFessura);
                double alFondo = Distanza(FondoFessura(mobile, radice) + mezza), allUscita = Distanza(radice.BordoUscita + mezza);
                _fessura = (Math.Min(alFondo, allUscita), Math.Max(alFondo, allUscita));
            }

            /* La base del corno sta nel piano di una centina solo sulla corda: vicino al naso se ne scosta, al massimo del rientro. */
            if (taglio.Corno is { } corno)
            {
                double qui = Distanza(corno.Punto), rientro = corno.Fianco.Rientro * (corno.Normale * taglio.Cerniera.UnitTangent), pendenza = corno.Fianco.Pendenza;
                Corno = (qui - (pendenza < 0.0 ? rientro : 0.0) - bordo - MargineFianchi, qui + corno.Luce + bordo + (pendenza > 0.0 ? rientro : 0.0) + MargineFianchi);
            }
        }

        /* Tratto di apertura in cui un pezzo mobile non tocca i fianchi. */
        private readonly double _distanzaInizio, _distanzaFine;

        /* Centine che incontrano il bordo della fessura al centro, dalla prima all'ultima (0 = non c'e fessura). */
        private readonly (double Prima, double Ultima) _fessura;

        /// <summary>La superficie mobile di questo divisore.</summary>
        public SuperficieMobile Mobile { get; }

        /// <summary>Bordo interno della superficie mobile, distanza dalla radice; meno infinito se parte dalla radice.</summary>
        private double Inizio { get; }

        /// <summary>Bordo esterno della superficie mobile, distanza dalla radice; infinito se arriva all'estremita.</summary>
        private double Fine { get; }

        /// <summary>Distanze dalla radice, in metri, dei due bordi della superficie mobile, anche quando coincidono con la radice o con l'estremita.</summary>
        internal (double Interna, double Esterna) Estensione { get; }

        /// <summary>
        /// Il taglio alla base del corno, in distanze dalla radice: fin dove arriva una centina ferma e da dove comincia una del corno; null senza corno.
        /// </summary>
        internal (double Ferma, double Mobile)? Corno { get; }

        /// <summary>
        /// L'estensione, un filo dentro i fianchi: dove finisce un pezzo lungo quanto la superficie mobile, prima del taglio.
        /// </summary>
        /// <remarks>
        /// Un pezzo che finisce proprio sul piano di un fianco e quasi complanare al taglio, e le booleane non riescono. Alla radice e
        /// all'estremita dell'ala non c'e un fianco: li resta l'estensione.
        /// </remarks>
        internal (double Interna, double Esterna) EntroIFianchi => (
            double.IsFinite(Inizio) ? Inizio + MargineFianchi : Estensione.Interna,
            double.IsFinite(Fine) ? Fine - MargineFianchi : Estensione.Esterna);

        #endregion

        #region Rette parallele alla cerniera, per i correnti

        /// <summary>
        /// Una retta dietro la cerniera, da un capo all'altro di questa, sul piano delle corde.
        /// </summary>
        /// <remarks>Input: posto in frazione della corda mobile (0 = cerniera, 1 = bordo d'uscita) e distanza da aggiungere, in metri.</remarks>
        internal Line Parallela(double frazione, double oltre)
        {
            Point3d Punto(double eta, double cerniera)
            {
                Stazione stazione = StazioneA(_ala, _risultato, eta);
                return stazione.BordoEntrata + ((cerniera + frazione * (1.0 - cerniera)) * stazione.Corda + oltre) * stazione.VersoCorda;
            }
            return new Line(Punto(Mobile.InizioApertura, Mobile.CernieraInizio), Punto(Mobile.FineCerniera, Mobile.CernieraInFondo));
        }

        #endregion

        #region Pezzi che entrano nello spazio della superficie mobile

        /// <summary>Vero se una lastra, fra le due distanze dalla radice, entra nello spazio della superficie mobile.</summary>
        public bool Incontra(double distanzaInizio, double distanzaFine) => distanzaFine > Inizio + Sfioramento && distanzaInizio < Fine - Sfioramento;

        /// <summary>Vero se un pezzo piccolo, come un listello o un fazzoletto, entra nello spazio della superficie mobile: li non si puo mettere.</summary>
        internal bool Tocca(Brep pezzo) => _primo is { Solido: var spazio } && BoundingBox.Intersection(spazio.GetBoundingBox(true), pezzo.GetBoundingBox(true)).IsValid
            && (pezzo.Vertices.Any(vertice => spazio.IsPointInside(vertice.Location, Sfioramento, true))
                || pezzo.Edges.Any(spigolo => Enumerable.Range(1, 9).Any(i => spazio.IsPointInside(spigolo.PointAt(spigolo.Domain.ParameterAt(0.1 * i)), Sfioramento, true))));

        /// <summary>
        /// Dove comincia, sulla parte mobile, una centina che sull'ala comincia alla distanza data.
        /// </summary>
        /// <remarks>
        /// Una centina a cavallo di un fianco o della fessura verrebbe tagliata nello spessore: si sposta di pochi millimetri,
        /// quanto basta perche stia tutta sulla parte mobile. Una centina tutta dentro la fessura invece resta dov'e: la
        /// fessura le toglie solo la coda. Output: null se la parte mobile e piu stretta della centina.
        /// </remarks>
        public double? InizioCentina(double distanzaInizio, double spessore)
        {
            bool aCavallo = _fessura.Ultima > 0.0 && distanzaInizio < _fessura.Ultima + Sfioramento && distanzaInizio + spessore > _fessura.Prima - Sfioramento;
            double minimo = aCavallo ? Math.Max(_distanzaInizio, _fessura.Ultima + MargineFianchi) : _distanzaInizio;
            double inizio = Math.Min(Math.Max(distanzaInizio, minimo), _distanzaFine - spessore);
            return inizio >= minimo ? inizio : null;
        }

        #endregion

        #region Taglio e rotazione della superficie mobile

        /// <summary>Rotazione della parte mobile attorno alla cerniera, sulla semiala destra: positiva con il bordo d'uscita in basso.</summary>
        public Transform Rotazione(double gradi) => CostruttoreSuperficiMobili.Rotazione(_primo!, gradi);

        /// <summary>Il solido di taglio al ritocco dato, costruito una volta sola; null se non riesce. ConBordo: quello della struttura, che lascia posto allo strato.</summary>
        private Taglio? TaglioA(int ritocco, bool conBordo = true)
        {
            conBordo &= Bordo > 0.0;
            if (!_tagli.TryGetValue((ritocco, conBordo), out Taglio? taglio))
                _tagli[(ritocco, conBordo)] = taglio = TaglioDi(_ala, _risultato, Mobile, [_semiala], ritocco, null, conBordo ? Bordo : 0.0);
            return taglio;
        }

        #endregion

        #region Strato che orla il taglio

        /// <summary>
        /// Lo strato sottile che gira attorno al taglio, dentro l'ala: incavo e fianchi della parte fissa, o naso e fianchi di quella mobile.
        /// </summary>
        /// <remarks>
        /// Input: solido dell'ala sotto la pelle, in metri; quale delle due parti. E cio che sta fra il taglio della superficie e lo stesso taglio
        /// spostato dello spessore. Output: solidi, con la superficie mobile a zero; vuoto se non c'e bordo, null se le booleane non riescono.
        /// </remarks>
        internal IReadOnlyList<Brep>? Bordi(Brep interno, bool mobile)
        {
            if (!(Bordo > 0.0))
                return [];

            for (int ritocco = 0; ritocco <= RitocchiMassimi; ritocco++)
            {
                if (TaglioA(ritocco) is not { } spostato || TaglioA(ritocco, false) is not { } esatto)
                    continue;
                (Brep grande, Brep piccolo) = mobile ? (esatto.SolidoMobile, spostato.SolidoMobile) : (spostato.Solido, esatto.Solido);
                foreach (double tolleranza in Tolleranze)
                {
                    if (Brep.CreateBooleanIntersection(interno, grande, tolleranza) is not { Length: > 0 } pieni || pieni.Any(pieno => !pieno.IsSolid))
                        continue;
                    Brep[]? strati = Brep.CreateBooleanDifference(pieni, [piccolo], tolleranza);
                    if (strati is not { Length: > 0 } || strati.Any(strato => !strato.IsSolid))
                        continue;
                    foreach (Brep strato in strati)
                        strato.InFuori();
                    /* Se la differenza rende il complemento, il volume non e quello di uno strato sottile. */
                    double intero = pieni.Sum(pieno => Math.Abs(pieno.GetVolume())), volume = strati.Sum(strato => strato.GetVolume());
                    if (volume > 0.0 && volume < 0.5 * intero)
                        return strati;
                }
            }
            return null;
        }

        #endregion

        #region Divisione dei solidi (centine, longheroni)

        /// <summary>
        /// Divide un solido. Output: false se le booleane non riescono (allora il pezzo va lasciato intero).
        /// </summary>
        public bool Dividi(Brep solido, out IReadOnlyList<Brep> fisse, out IReadOnlyList<Brep> mobili)
        {
            (fisse, mobili) = ([solido], []);
            double intero = solido.GetVolume();

            for (int ritocco = 0; ritocco <= RitocchiMassimi; ritocco++)
            {
                if (TaglioA(ritocco) is not { } taglio || Parte(solido, intero, taglio.Solido, false) is not { } resto)
                    continue;

                IReadOnlyList<Brep>? preso = Parte(solido, intero, taglio.SolidoMobile, true);

                /* La parte mobile non puo superare cio che manca alla parte fissa: fra le due c'e la luce. */
                if (preso is null || preso.Sum(pezzo => pezzo.GetVolume()) > 1.001 * (intero - resto.Sum(pezzo => pezzo.GetVolume())) + 1e-12)
                    continue;

                (fisse, mobili) = (resto, preso);
                return true;
            }

            return false;
        }


        /// <summary>
        /// La parte di un solido dentro (o fuori) il solido di taglio; lista vuota se non ce n'e, null se non riesce.
        /// </summary>
        /// <remarks>
        /// Se le superfici non si incontrano il pezzo sta tutto da una parte, e non serve una booleana. Altrimenti si controlla
        /// che la parte e il suo complemento, quando riesce anche quello, diano insieme il volume di partenza.
        /// Un pezzo puo anche solo toccare il taglio: la testa di un longherone sta sul fianco se la superficie mobile
        /// comincia dove cambia il tratto dell'ala. Allora una delle due booleane e vuota, e decidono i punti del pezzo.
        /// </remarks>
        internal static IReadOnlyList<Brep>? Parte(Brep solido, double intero, Brep tagliente, bool dentro)
        {
            BoundingBox comune = BoundingBox.Intersection(solido.GetBoundingBox(true), tagliente.GetBoundingBox(true));
            if (!comune.IsValid)
                return dentro ? [] : [solido];

            /* Punti del pezzo oltre la superficie del taglio, da una parte e dall'altra: quelli sulla superficie non contano. */
            Point3d[] punti = [.. solido.Vertices.Select(vertice => vertice.Location), .. solido.Edges.SelectMany(spigolo => Enumerable.Range(1, 7).Select(i => spigolo.PointAt(spigolo.Domain.ParameterAt(i / 8.0))))];
            bool niente = !punti.Any(punto => tagliente.IsPointInside(punto, 1e-5, true)), tutto = !niente && punti.All(punto => tagliente.IsPointInside(punto, 1e-5, false));
            IReadOnlyList<Brep> Intero(bool interno) => interno == dentro ? [solido] : [];

            if (Intersection.BrepBrep(solido, tagliente, 1e-6, out Curve[] curve, out _) && curve.Length == 0)
                return Intero(tutto);

            foreach (double tolleranza in Tolleranze)
            {
                Brep[]? Prova(bool interna)
                {
                    Brep[]? pezzi = interna ? Brep.CreateBooleanIntersection(solido, tagliente, tolleranza) : Brep.CreateBooleanDifference(solido, tagliente, tolleranza);
                    if (pezzi is not { Length: > 0 } || pezzi.Any(pezzo => !pezzo.IsSolid)) return null;
                    foreach (Brep pezzo in pezzi)
                        pezzo.InFuori();
                    return pezzi;
                }

                Brep[]? parte = Prova(dentro), altra = Prova(!dentro);
                double volume = parte?.Sum(pezzo => pezzo.GetVolume()) ?? 0.0, resto = altra?.Sum(pezzo => pezzo.GetVolume()) ?? 0.0;

                /* Solo un contatto: una parte e il pezzo intero, l'altra non c'e. */
                double interno = dentro ? volume : resto, esterno = dentro ? resto : volume;
                if (tutto && esterno == 0.0 && Math.Abs(interno - intero) < 1e-6 * intero) return Intero(true);
                if (niente && interno == 0.0 && Math.Abs(esterno - intero) < 1e-6 * intero) return Intero(false);

                if (parte is null || !(volume > 0.0 && volume < intero)) continue;
                if (altra is not null && Math.Abs(volume + resto - intero) > 1e-3 * intero) continue;
                return parte;
            }

            /* Nessuna booleana riuscita e nessun punto fuori: il pezzo sta tutto nel taglio e ne tocca un fianco. */
            return tutto ? Intero(true) : null;
        }

        #endregion

        #region Divisione delle superfici (rivestimenti)

        /// <summary>
        /// Divide una superficie (un rivestimento), che copre anche lo strato attorno al taglio. Output: false se il taglio non riesce (allora va lasciata intera).
        /// </summary>
        public bool DividiSuperficie(Brep superficie, out IReadOnlyList<Brep> fisse, out IReadOnlyList<Brep> mobili)
        {
            (fisse, mobili) = ([superficie], []);
            if (Enumerable.Range(0, RitocchiMassimi + 1).Select(ritocco => TaglioA(ritocco, false)).FirstOrDefault(prova => prova is not null) is not { } taglio || Ritaglio(superficie, taglio.Solido, false) is not { } resto || Ritaglio(superficie, taglio.SolidoMobile, true) is not { } preso)
                return false;

            (fisse, mobili) = (resto, preso);
            return true;
        }

        /// <summary>La parte di una superficie dentro (o fuori) il solido di taglio; null se non riesce.</summary>
        private static IReadOnlyList<Brep>? Ritaglio(Brep superficie, Brep tagliente, bool dentro)
        {
            Brep[]? pezzi = [superficie];
            if (!Intersection.BrepBrep(superficie, tagliente, 1e-6, out Curve[] curve, out _) || curve.Length > 0)
                pezzi = Tolleranze.Select(tolleranza => superficie.Split(tagliente, tolleranza)).FirstOrDefault(tagliati => tagliati is { Length: > 1 });
            if (pezzi is null) return null;

            List<Brep> tenuti = [];
            foreach (Brep pezzo in pezzi)
            {
                if (PuntoInterno(pezzo) is not { } punto) return null;
                if (tagliente.IsPointInside(punto, 1e-6, true) == dentro) tenuti.Add(pezzo);
            }
            return tenuti;
        }

        /// <summary>Un punto della superficie lontano dal suo bordo; null se non si trova.</summary>
        private static Point3d? PuntoInterno(Brep superficie)
        {
            const int campioni = 24;
            foreach (BrepFace faccia in superficie.Faces)
            {
                /* I confini del pezzo, non della superficie intera da cui viene: su quella un pezzetto cadrebbe fra un campione e l'altro. */
                BoundingBox confini = faccia.OuterLoop.To2dCurve().GetBoundingBox(true);
                (Interval dominioU, Interval dominioV) = (new Interval(confini.Min.X, confini.Max.X), new Interval(confini.Min.Y, confini.Max.Y));
                Point3d? migliore = null;
                double distanza = 0.0;
                for (int i = 1; i < campioni; i++)
                    for (int j = 1; j < campioni; j++)
                    {
                        (double parametroU, double parametroV) = (dominioU.ParameterAt(i / (double)campioni), dominioV.ParameterAt(j / (double)campioni));
                        if (faccia.IsPointOnFace(parametroU, parametroV) != PointFaceRelation.Interior) continue;
                        Point3d punto = faccia.PointAt(parametroU, parametroV);
                        double bordo = superficie.Edges.Min(spigolo => spigolo.ClosestPoint(punto, out double parametroSpigolo) ? spigolo.PointAt(parametroSpigolo).DistanceTo(punto) : double.PositiveInfinity);
                        if (bordo > distanza) (migliore, distanza) = (punto, bordo);
                    }
                if (migliore is not null) return migliore;
            }
            return null;
        }

        #endregion
    }
}
