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
    /// Input: ala distesa (senza rotazione attorno a X) con la sua geometria, in metri; la prima superficie e la semiala destra.
    /// Output: un divisore per superficie mobile, sulla semiala destra; vuoto se non ce ne sono o se l'ala non si chiude in un solido.
    /// </remarks>
    public static IReadOnlyList<Divisore> Divisori(DefinizioneAla ala, RisultatoAla risultato, double tolleranza, IDiagnostica diagnostica)
    {
        if (ala.Mobili.Count == 0 || risultato.Superfici.Count == 0)
            return [];

        if (Solido(risultato.Superfici[0], tolleranza) is not { } semiala)
        {
            diagnostica.Avviso("Control Surfaces", "La superficie dell'ala non si chiude in un solido: la struttura resta intera e non segue le superfici mobili.");
            return [];
        }

        return [.. ala.Mobili.Select(mobile => new Divisore(ala, risultato, mobile, semiala))];
    }

    #endregion

    /// <summary>
    /// Divide i pezzi della struttura fra parte fissa e parte mobile, con lo stesso taglio della superficie dell'ala.
    /// </summary>
    /// <remarks>
    /// Input: pezzi della semiala destra distesa, in metri, con la superficie mobile a zero.
    /// Output: cio che resta fuori dall'incavo (fisso) e cio che sta nella parte mobile, non ancora ruotato: fra i due c'e la
    /// luce del taglio. Per ruotare la parte mobile c'e <see cref="Rotazione"/>.
    /// Lungo l'apertura le misure sono distanze dalla radice, positive verso l'estremita.
    /// </remarks>
    public sealed class Divisore
    {
        #region Margini e tolleranze dei pezzi di struttura

        /// <summary>Sotto questa distanza un pezzo che entra nello spazio della superficie mobile non si taglia: ai fianchi la luce e piu grande.</summary>
        private const double Sfioramento = 1e-4;

        /// <summary>Distanza dei pezzi spostati dai fianchi della parte mobile, in metri: i fianchi si stringono a ogni ritocco.</summary>
        private const double MargineFianchi = RitoccoFianco * RitocchiMassimi + 2e-4;

        /* Pezzi spessi pochi millimetri: tolleranze piu strette di quelle dell'ala. */
        private static readonly double[] Tolleranze = [1e-5, 1e-4, 1e-6];

        #endregion

        #region Ala, superficie mobile e spazio che occupa in apertura

        private readonly DefinizioneAla _ala;
        private readonly RisultatoAla _risultato;
        private readonly Brep _semiala;
        private readonly Dictionary<int, Taglio> _tagli = [];

        internal Divisore(DefinizioneAla ala, RisultatoAla risultato, SuperficieMobile mobile, Brep semiala)
        {
            (_ala, _risultato, _semiala, Mobile) = (ala, risultato, semiala, mobile);

            double radice = risultato.Corde[0].From.X, verso = Math.Sign(risultato.Corde[^1].From.X - radice);
            double Distanza(Point3d punto) => (punto.X - radice) * verso;

            Inizio = mobile.InizioApertura <= 1e-9 ? double.NegativeInfinity : Distanza(StazioneA(ala, risultato, mobile.InizioApertura).BordoEntrata);
            Fine = mobile.FineApertura >= 1.0 - 1e-9 ? double.PositiveInfinity : Distanza(StazioneA(ala, risultato, mobile.FineApertura).BordoEntrata);

            (_distanzaInizio, _distanzaFine) = (double.NegativeInfinity, double.PositiveInfinity);
            foreach ((Point3d punto, Vector3d fuori) in TaglioA(0).Fianchi)
                if (fuori.X * verso < 0.0) _distanzaInizio = Math.Max(_distanzaInizio, Distanza(punto) + MargineFianchi);
                else _distanzaFine = Math.Min(_distanzaFine, Distanza(punto) - MargineFianchi);

            _fessura = mobile.MetaUnite(ala) && mobile.ProfonditaFessura > 1e-9 && mobile.LarghezzaFessura > 1e-9 ? 0.5 * mobile.LarghezzaFessura : 0.0;
        }

        /* Tratto di apertura in cui un pezzo mobile non tocca i fianchi, e bordo della fessura al centro (0 = non c'e). */
        private readonly double _distanzaInizio, _distanzaFine, _fessura;

        /// <summary>La superficie mobile di questo divisore.</summary>
        public SuperficieMobile Mobile { get; }

        /// <summary>Bordo interno della superficie mobile, distanza dalla radice; meno infinito se parte dalla radice.</summary>
        private double Inizio { get; }

        /// <summary>Bordo esterno della superficie mobile, distanza dalla radice; infinito se arriva all'estremita.</summary>
        private double Fine { get; }

        #endregion

        #region Pezzi che entrano nello spazio della superficie mobile

        /// <summary>Vero se una lastra, fra le due distanze dalla radice, entra nello spazio della superficie mobile.</summary>
        public bool Incontra(double distanzaInizio, double distanzaFine) => distanzaFine > Inizio + Sfioramento && distanzaInizio < Fine - Sfioramento;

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
            double minimo = _fessura > 0.0 && distanzaInizio < _fessura + Sfioramento && distanzaInizio + spessore > _fessura - Sfioramento ? Math.Max(_distanzaInizio, _fessura + MargineFianchi) : _distanzaInizio;
            double inizio = Math.Min(Math.Max(distanzaInizio, minimo), _distanzaFine - spessore);
            return inizio >= minimo ? inizio : null;
        }

        #endregion

        #region Taglio e rotazione della superficie mobile

        /// <summary>Rotazione della parte mobile attorno alla cerniera, sulla semiala destra: positiva con il bordo d'uscita in basso.</summary>
        public Transform Rotazione(double gradi) => CostruttoreSuperficiMobili.Rotazione(TaglioA(0), gradi);

        /// <summary>Il solido di taglio al ritocco dato, costruito una volta sola.</summary>
        private Taglio TaglioA(int ritocco)
        {
            if (!_tagli.TryGetValue(ritocco, out Taglio? taglio))
                _tagli[ritocco] = taglio = TaglioDi(_ala, _risultato, Mobile, [_semiala], ritocco, null);
            return taglio;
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
                Taglio taglio = TaglioA(ritocco);
                if (Parte(solido, intero, taglio.Solido, false) is not { } resto)
                    continue;

                IReadOnlyList<Brep>? preso = [];
                if (!OltreUnFianco(solido, taglio.Fianchi))
                    preso = FraFianchi(solido, taglio.Fianchi) is { } fetta ? Parte(fetta, fetta.GetVolume(), taglio.SolidoMobile, true) : null;

                /* La parte mobile non puo superare cio che manca alla parte fissa: fra le due c'e la luce. */
                if (preso is null || preso.Sum(pezzo => pezzo.GetVolume()) > 1.001 * (intero - resto.Sum(pezzo => pezzo.GetVolume())) + 1e-12)
                    continue;

                (fisse, mobili) = (resto, preso);
                return true;
            }

            return false;
        }

        /// <summary>Vero se il pezzo sta tutto oltre uno dei fianchi della parte mobile.</summary>
        private static bool OltreUnFianco(Brep pezzo, IReadOnlyList<(Point3d Punto, Vector3d Fuori)> fianchi)
            => fianchi.Any(fianco => pezzo.GetBoundingBox(new Plane(fianco.Punto, fianco.Fuori)).Min.Z >= 0.0);

        /// <summary>
        /// La parte di un solido dentro (o fuori) il solido di taglio; lista vuota se non ce n'e, null se non riesce.
        /// </summary>
        /// <remarks>
        /// Se le superfici non si incontrano il pezzo sta tutto da una parte, e non serve una booleana. Altrimenti si controlla
        /// che la parte e il suo complemento, quando riesce anche quello, diano insieme il volume di partenza.
        /// Un pezzo puo anche solo toccare il taglio: la testa di un longherone sta sul fianco se la superficie mobile
        /// comincia dove cambia il tratto dell'ala. Allora una delle due booleane e vuota, e decidono i punti del pezzo.
        /// </remarks>
        private static IReadOnlyList<Brep>? Parte(Brep solido, double intero, Brep tagliente, bool dentro)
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
                        if (pezzo.SolidOrientation == BrepSolidOrientation.Inward) pezzo.Flip();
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
        /// Divide una superficie (un rivestimento). Output: false se il taglio non riesce (allora va lasciata intera).
        /// </summary>
        public bool DividiSuperficie(Brep superficie, out IReadOnlyList<Brep> fisse, out IReadOnlyList<Brep> mobili)
        {
            (fisse, mobili) = ([superficie], []);
            Taglio taglio = TaglioA(0);
            if (Ritaglio(superficie, taglio.Solido, false) is not { } resto || Ritaglio(superficie, taglio.SolidoMobile, true) is not { } preso)
                return false;

            List<Brep> fraFianchi = [];
            foreach (Brep pezzo in preso)
            {
                List<Brep> pezzi = [pezzo];
                foreach ((Point3d punto, Vector3d fuori) in taglio.Fianchi)
                {
                    Plane piano = new(punto, fuori);
                    List<Brep> tenuti = [];
                    foreach (Brep parte in pezzi)
                    {
                        BoundingBox ingombro = parte.GetBoundingBox(piano);
                        if (ingombro.Min.Z >= 0.0) continue;
                        if (ingombro.Max.Z <= 0.0) tenuti.Add(parte);
                        else if (parte.Trim(piano, Tolleranze[0]) is { Length: > 0 } rifilati) tenuti.AddRange(rifilati);
                        else return false;
                    }
                    pezzi = tenuti;
                }
                fraFianchi.AddRange(pezzi);
            }

            (fisse, mobili) = (resto, fraFianchi);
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
                (Interval dominioU, Interval dominioV) = (faccia.Domain(0), faccia.Domain(1));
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
