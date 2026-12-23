using System.Globalization;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Aeronautica.Xfoil;

/// <summary>
/// Che cosa e successo mettendo la resistenza di XFOIL sulle strisce di VSPAERO.
/// </summary>
/// <remarks>
/// Strisce: tutte; ConPolare: quelle il cui profilo ha una polare; Oltre: quelle oltre lo stallo del profilo. Reynolds minimo e
/// massimo delle strisce con polare, e delle polari usate. SenzaPolare: nomi dei profili (o delle superfici senza profilo) che non l'hanno.
/// IncidenzaOltre [gradi]: la piu vicina a zero fra quelle con strisce stallate, cioe dove comincia lo stallo; null se nessuna.
/// FuoriDati: strisce con il cl fuori da una polare che finisce prima dello stallo: non si sa se stallano.
/// StrisceFuoriReynolds: strisce con un Reynolds fuori dalle polari del loro profilo (un altro profilo puo coprirlo, ma non serve).
/// </remarks>
public sealed record RapportoResistenza(int Strisce, int ConPolare, int Oltre, double ReynoldsMinimo, double ReynoldsMassimo,
    double ReynoldsPolariMinimo, double ReynoldsPolariMassimo, IReadOnlyList<string> SenzaPolare, double? IncidenzaOltre = null, int FuoriDati = 0, int StrisceFuoriReynolds = 0)
{
    #region Unione di piu rapporti

    /// <summary>Un rapporto solo per piu calcoli o piu superfici.</summary>
    public static RapportoResistenza Unisci(IReadOnlyCollection<RapportoResistenza> rapporti)
        => rapporti.Count == 0 ? new(0, 0, 0, double.PositiveInfinity, 0.0, double.PositiveInfinity, 0.0, []) : new(
            rapporti.Sum(r => r.Strisce), rapporti.Sum(r => r.ConPolare), rapporti.Sum(r => r.Oltre),
            rapporti.Min(r => r.ReynoldsMinimo), rapporti.Max(r => r.ReynoldsMassimo), rapporti.Min(r => r.ReynoldsPolariMinimo), rapporti.Max(r => r.ReynoldsPolariMassimo),
            [.. rapporti.SelectMany(r => r.SenzaPolare).Distinct(StringComparer.OrdinalIgnoreCase)],
            rapporti.Where(r => r.IncidenzaOltre is not null).MinBy(r => Math.Abs(r.IncidenzaOltre!.Value))?.IncidenzaOltre, rapporti.Sum(r => r.FuoriDati), rapporti.Sum(r => r.StrisceFuoriReynolds));

    #endregion

    #region Avvisi e testo

    /// <summary>Scarto dei Reynolds oltre cui si avvisa: 10% fuori dalle polari.</summary>
    private const double TolleranzaReynolds = 1.1;

    /// <summary>Vero se delle strisce escono dai Reynolds delle polari del loro profilo.</summary>
    public bool FuoriReynolds => StrisceFuoriReynolds > 0;

    /// <summary>Vero se il Reynolds di una striscia e lontano da tutte le polari di un profilo.</summary>
    internal static bool Lontano(double reynolds, IReadOnlyList<PolareProfilo> polari)
        => reynolds * TolleranzaReynolds < polari.Min(polare => polare.Reynolds) || reynolds > TolleranzaReynolds * polari.Max(polare => polare.Reynolds);

    /// <summary>Cose da sistemare, in italiano; vuoto se tutto e coperto dalle polari.</summary>
    public IReadOnlyList<string> Avvisi
    {
        get
        {
            List<string> avvisi = [];
            if (SenzaPolare.Count > 0)
                avvisi.Add($"Nessuna polare per: {string.Join(", ", SenzaPolare)}. Su quelle strisce resta la stima di VSPAERO.");
            if (FuoriReynolds)
                avvisi.Add($"{StrisceFuoriReynolds} strisce hanno un Reynolds fuori dalle polari del loro profilo. Le strisce vanno da {Milioni(ReynoldsMinimo)} a {Milioni(ReynoldsMassimo)}: calcola tutti i profili su questi Reynolds in Airfoil Polar.");
            if (FuoriDati > 0)
                avvisi.Add($"{FuoriDati} strisce hanno un cl oltre l'inizio o la fine delle polari, che li non arrivano allo stallo: allarga Alpha From / Alpha To in Airfoil Polar.");
            return avvisi;
        }
    }

    /// <summary>Reynolds in milioni.</summary>
    private static string Milioni(double reynolds) => string.Format(CultureInfo.InvariantCulture, "Re {0:0.0#}M", reynolds / 1e6);

    /// <summary>Righe per la sintesi.</summary>
    public string Testo()
    {
        List<string> righe =
        [
            "  Smooth airfoil, natural transition: the lowest drag one can expect; insects, gaps and rough skin add to it.",
            "  / Profilo liscio, transizione naturale: la resistenza piu bassa che si puo sperare; insetti, fessure e pelle ruvida ne aggiungono.",
            "  Deflected control surfaces: the airfoil is taken clean, at the same cl / superfici mobili deflesse: il profilo e preso pulito, allo stesso cl.",
        ];
        if (ConPolare > 0)
            righe.Insert(0, $"  Strips with a polar / strisce con la polare: {ConPolare} / {Strisce}   {Milioni(ReynoldsMinimo)} - {Milioni(ReynoldsMassimo)}   (polars / polari {Milioni(ReynoldsPolariMinimo)} - {Milioni(ReynoldsPolariMassimo)})");
        if (Oltre > 0)
            righe.InsertRange(1,
            [
                string.Format(CultureInfo.InvariantCulture, "  STALL: {0} strips beyond the airfoil cl max, first at alpha {1:0.0} deg: from there on lift is too high, drag too low.", Oltre, IncidenzaOltre),
                string.Format(CultureInfo.InvariantCulture, "  / STALLO: {0} strisce oltre il cl massimo del profilo, le prime ad alfa {1:0.0} gradi: da li in poi portanza troppo alta, resistenza troppo bassa.", Oltre, IncidenzaOltre),
            ]);
        if (SenzaPolare.Count > 0)
            righe.Add($"  VSPAERO estimate kept for / resta la stima di VSPAERO per: {string.Join(", ", SenzaPolare)}");

        return string.Join("\r\n", righe);
    }

    #endregion
}

/// <summary>
/// Un calcolo di VSPAERO con la resistenza di profilo di XFOIL.
/// </summary>
/// <remarks>
/// Carico: le strisce corrette. Variazioni rispetto a VSPAERO, divise per q: AreaResistenza [m2], Forza [m2] e Momento [m3] attorno al
/// polo del calcolo, assi OpenVSP.
/// </remarks>
public sealed record CaricoConResistenza(RisultatoCaricoApertura Carico, double AreaResistenza, Vettore3D Forza, Vettore3D Momento, RapportoResistenza Rapporto)
{
    #region Variazione dei coefficienti

    /// <summary>Variazione di CD (e di CDo) su Sref.</summary>
    public double DeltaCD(RiferimentiVspAero riferimenti) => AreaResistenza / riferimenti.Sref;

    /// <summary>Variazione di (CFx, CFy, CFz).</summary>
    public Vettore3D DeltaCF(RiferimentiVspAero riferimenti) => Forza * (1.0 / riferimenti.Sref);

    /// <summary>Variazione di (CMx, CMy, CMz): divisi per bref, cref, bref come nel .polar.</summary>
    public Vettore3D DeltaCM(RiferimentiVspAero riferimenti)
        => new(Momento.X / (riferimenti.Sref * riferimenti.Bref), Momento.Y / (riferimenti.Sref * riferimenti.Cref), Momento.Z / (riferimenti.Sref * riferimenti.Bref));

    #endregion
}

/// <summary>
/// Mette la resistenza di profilo di XFOIL al posto di quella di VSPAERO, striscia per striscia.
/// </summary>
/// <remarks>
/// VSPAERO 3.57.1 stima il cdo di ogni striscia con una formula sola per tutti i profili (VSP_Solver.C):
///   cdo = 1.5 / log10(Re)^2.58 + 0.00625 cl^2, strato limite tutto turbolento,
/// e non ha un ingresso per dargliene un altro. Il cdo pero entra solo nella somma finale delle forze, dopo che la portanza e
/// gia calcolata: sostituirlo sulle strisce da lo stesso risultato che si avrebbe se VSPAERO lo leggesse.
/// Per ogni striscia: corda vera c e profilo dalla posizione in apertura; Re = rho V c / mu; cl della striscia intera
/// (ai bordi delle superfici mobili VSPAERO la spezza e da la portanza di un pezzo all'altro: si rimettono insieme);
///   cd = cd_XFOIL(profilo, Re, cl)   (fra due sezioni con profili diversi, media secondo la posizione).
/// La differenza agisce al centro della striscia lungo la corrente: cambia D e i momenti, non L.
/// </remarks>
public static class ResistenzaProfilo
{
    #region Sulle strisce di un calcolo

    /// <summary>
    /// Sostituisce la resistenza di profilo su tutte le superfici di un calcolo.
    /// </summary>
    /// <remarks>
    /// Input: strisce come le stampa VSPAERO (prima delle correzioni ai bordi, che conservano le forze), superfici nell'ordine
    /// del modello, condizione di volo del calcolo, polari. Output: null se le strisce non si possono attribuire alle superfici o se
    /// VSPAERO non ha stampato aree e cdo.
    /// </remarks>
    public static CaricoConResistenza? Applica(RisultatoCaricoApertura carico, IReadOnlyList<DefinizioneAla> superfici, CondizioneVolo condizione, PolariProfili polari)
    {
        if (carico.Stazioni.Count == 0 || carico.Stazioni.Any(striscia => striscia.Cdo is null || !(striscia.Area > 0.0)) || carico.PerSuperficie(superfici) is not { } parti)
            return null;

        double alfa = condizione.IncidenzaGradi * Math.PI / 180.0, beta = condizione.DerapataGradi * Math.PI / 180.0;
        Vettore3D corrente = new(Math.Cos(alfa) * Math.Cos(beta), -Math.Sin(beta), Math.Sin(alfa) * Math.Cos(beta));

        List<StazioneCarico> strisce = [];
        List<RapportoResistenza> rapporti = [];
        double area = 0.0;
        Vettore3D momento = default;
        for (int k = 0; k < superfici.Count; k++)
        {
            foreach ((StazioneCarico striscia, double corda, double areaVera, double cl, string? interno, string? esterno, double frazione) in Letture(parti[k], superfici[k]))
            {
                double reynolds = condizione.Reynolds(corda);
                if (Sezione(polari, interno, esterno, frazione, reynolds, cl) is not { } sezione)
                {
                    strisce.Add(striscia);
                    string[] mancanti = [.. new[] { interno, esterno }.Where(file => polari.Di(file) is null)
                        .Select(file => string.IsNullOrWhiteSpace(file) ? $"{superfici[k].Nome} (no airfoil)" : Path.GetFileNameWithoutExtension(file)).Distinct()];
                    rapporti.Add(new(1, 0, 0, double.PositiveInfinity, 0.0, double.PositiveInfinity, 0.0, mancanti));
                    continue;
                }

                /* Oltre il cl massimo XFOIL non dice piu niente: la resistenza vera e piu alta di tutte e due le stime. */
                double cd = sezione.Oltre ? Math.Max(sezione.Cd, striscia.Cdo!.Value) : sezione.Cd;
                double variazione = cd * areaVera - striscia.Cdo!.Value * striscia.Area;
                Punto3D polo = condizione.PoloMomenti;
                Vettore3D variazioneMomento = new Vettore3D(striscia.X - polo.X, striscia.Y - polo.Y, striscia.Z - polo.Z).Vettoriale(corrente) * variazione;
                double unitaria = variazione / striscia.Area;
                strisce.Add(striscia with
                {
                    Cdo = striscia.Cdo + unitaria,
                    Cd = striscia.Cd + unitaria,
                    Forza = striscia.Forza + corrente * unitaria,
                    Momento = striscia.Momento + variazioneMomento,
                });
                area += variazione;
                momento += variazioneMomento;
                PolareProfilo[] usate = [.. polari.Di(interno)!, .. polari.Di(esterno)!];
                rapporti.Add(new(1, 1, sezione.Stallo ? 1 : 0, reynolds, reynolds, usate.Min(polare => polare.Reynolds), usate.Max(polare => polare.Reynolds), [], sezione.Stallo ? condizione.IncidenzaGradi : null, sezione.Oltre && !sezione.Stallo ? 1 : 0,
                    RapportoResistenza.Lontano(reynolds, polari.Di(interno)!) || RapportoResistenza.Lontano(reynolds, polari.Di(esterno)!) ? 1 : 0));
            }
        }

        return new CaricoConResistenza(carico with { Stazioni = [.. strisce.OrderBy(striscia => striscia.Y)] }, area, corrente * area, momento, RapportoResistenza.Unisci(rapporti));
    }

    /// <summary>Resistenza fra due sezioni, media secondo la posizione; null se a uno dei due profili manca la polare.</summary>
    private static ResistenzaSezione? Sezione(PolariProfili polari, string? interno, string? esterno, double frazione, double reynolds, double cl)
    {
        if (polari.Resistenza(interno, reynolds, cl) is not { } prima || polari.Resistenza(esterno, reynolds, cl) is not { } dopo)
            return null;
        /* Anche lo stallo sta fra quelli dei due profili: vicino a una sezione conta soprattutto il suo. */
        double Fra(double a, double b) => a + frazione * (b - a);
        return new ResistenzaSezione(Fra(prima.Cd, dopo.Cd), cl, Fra(prima.ClMinimo, dopo.ClMinimo), Fra(prima.ClMassimo, dopo.ClMassimo),
            prima.MinimoVero && dopo.MinimoVero, prima.MassimoVero && dopo.MassimoVero);
    }

    #endregion

    #region Che cosa leggere sulle polari per ogni striscia

    /// <summary>
    /// Per ogni striscia stampata da VSPAERO: corda [m], area vera [m2], cl della sezione e profili fra cui sta.
    /// </summary>
    /// <remarks>
    /// Input: strisce di una superficie, la sua definizione. Le superfici girate (deriva) si leggono in piano
    /// (<see cref="RisultatoCaricoApertura.InPiano"/>). Il cl e quello della striscia intera di cui la stampata fa parte
    /// (<see cref="RisultatoCaricoApertura.Corretto"/>), l'area quella vera, corda per larghezza.
    /// </remarks>
    private static IEnumerable<(StazioneCarico Striscia, double Corda, double AreaVera, double Cl, string? Interno, string? Esterno, double Frazione)> Letture(
        RisultatoCaricoApertura parte, DefinizioneAla superficie)
    {
        List<(StazioneCarico[] Stampate, DefinizioneAla Superficie, RisultatoCaricoApertura Carico)> piane = [];
        Vettore3D asse = superficie.AsseApertura;
        double lato = superficie.PosizioneRadice.Y < 0.0 ? -1.0 : 1.0;
        if (Math.Abs(superficie.RotazioneXGradi) > 1.0 && parte.InPiano(superficie) is { Count: > 0 } meta)
        {
            /* InPiano ordina le strisce lungo l'apertura: qui le stampate nello stesso ordine. */
            foreach ((DefinizioneAla piana, RisultatoCaricoApertura carico, bool specchiata) in meta)
            {
                double verso = specchiata ? -1.0 : 1.0;
                piane.Add(([.. parte.Stazioni.Where(striscia => !superficie.Simmetrica || verso * lato * striscia.Y > 0.0)
                    .OrderBy(striscia => verso * striscia.Y * asse.Y + striscia.Z * asse.Z)], piana, carico));
            }
        }
        else
            piane.Add(([.. parte.Stazioni.OrderBy(striscia => striscia.Y)], superficie, parte));

        foreach ((StazioneCarico[] stampate, DefinizioneAla piana, RisultatoCaricoApertura carico) in piane)
        {
            SezioniSuperficie sezioni = new(piana);
            IReadOnlyList<StazioneCarico> vere = carico.ConLarghezzeVere(piana).Stazioni, intere = carico.Corretto(piana, out _).Stazioni;
            double Area(StazioneCarico striscia) => striscia.Larghezza > 0.0 ? sezioni.In(striscia).Corda * striscia.Larghezza : striscia.Area;

            StazioneCarico[] ordinate = [.. vere.OrderBy(striscia => striscia.Y)];
            for (int i = 0; i < stampate.Length; i++)
            {
                StazioneCarico vera = ordinate[i];
                StazioneCarico intera = intere.Where(striscia => striscia.Foglio == vera.Foglio)
                    .MinBy(striscia => Math.Abs(striscia.Y - vera.Y) - 0.5 * sezioni.InPianta(striscia)) ?? vera;
                (double corda, string? interno, string? esterno, double frazione, _) = sezioni.In(vera);
                yield return (stampate[i], corda, Area(vera), sezioni.Portanza(intera) * intera.Area / Area(intera), interno, esterno, frazione);
            }
        }
    }

    /// <summary>Corda, profili e portanza di sezione di una superficie.</summary>
    private sealed class SezioniSuperficie(DefinizioneAla superficie)
    {
        private readonly IReadOnlyList<SezioneAla> _sezioni = CalcolatoreSezioniAla.Calcola(superficie);
        private readonly Vettore3D _asse = superficie.AsseApertura;

        /// <summary>Lato della semiala definita: la meta specchiata ha la Y opposta.</summary>
        private readonly double _lato = superficie.PosizioneRadice.Y < 0.0 ? -1.0 : 1.0;

        /// <summary>Y riportata sulla semiala definita.</summary>
        private double YDefinita(double y) => superficie.Simmetrica ? _lato * Math.Abs(y) : y;

        /// <summary>Corda [m], profili delle due sezioni vicine, frazione fra loro e indice del tratto, al centro della striscia.</summary>
        public (double Corda, string? Interno, string? Esterno, double Frazione, int Tratto) In(StazioneCarico striscia)
        {
            double Lungo(double y, double z) => y * _asse.Y + z * _asse.Z;
            double posizione = Lungo(YDefinita(striscia.Y), striscia.Z);
            double Di(int i) => Lungo(_sezioni[i].BordoEntrata.Y, _sezioni[i].BordoEntrata.Z);

            int tratto = 0;
            while (tratto < _sezioni.Count - 2 && posizione > Di(tratto + 1))
                tratto++;
            double larghezza = Di(tratto + 1) - Di(tratto);
            double frazione = larghezza > CostantiNumeriche.TolleranzaGeometrica ? Math.Clamp((posizione - Di(tratto)) / larghezza, 0.0, 1.0) : 0.0;
            return (_sezioni[tratto].Corda + frazione * (_sezioni[tratto + 1].Corda - _sezioni[tratto].Corda), _sezioni[tratto].Profilo, _sezioni[tratto + 1].Profilo, frazione, tratto);
        }

        /// <summary>Diedro [rad] del tratto in cui sta la striscia.</summary>
        private double Diedro(StazioneCarico striscia) => superficie.Tratti[In(striscia).Tratto].DiedroGradi * Math.PI / 180.0;

        /// <summary>Larghezza della striscia vista in pianta [m]: quella vera per il coseno del diedro.</summary>
        public double InPianta(StazioneCarico striscia) => striscia.Larghezza * Math.Abs(Math.Cos(Diedro(striscia)));

        /// <summary>
        /// Cl della sezione, positivo verso il dorso del profilo.
        /// </summary>
        /// <remarks>
        /// Il cl di VSPAERO e la parte verticale. Su un tratto inclinato di f (coda a V, winglet) la sezione porta
        /// perpendicolarmente a se: cl = cl_verticale cos f - c_laterale sin f, con il segno opposto a sinistra.
        /// </remarks>
        public double Portanza(StazioneCarico striscia)
        {
            if (striscia.Forza is not { } forza)
                return striscia.Cl;
            double specchio = superficie.Simmetrica && striscia.Y * _lato < 0.0 ? -1.0 : 1.0;
            double diedro = Diedro(striscia);
            return striscia.Cl * Math.Cos(diedro) - specchio * forza.Y * Math.Sin(diedro);
        }
    }

    #endregion

    #region Sulla polare del velivolo

    /// <summary>
    /// La polare del velivolo con la resistenza di profilo di XFOIL in ogni punto.
    /// </summary>
    /// <remarks>
    /// Input: polare con le strisce di ogni punto, superfici nell'ordine del modello, condizione di volo (corrente, derapata,
    /// polo; l'incidenza e quella di ogni punto), polari. Output: polare con CDo, CD e CMy corretti e il rapporto; null se a un
    /// punto mancano le strisce: una polare corretta a meta avrebbe un gradino.
    /// </remarks>
    public static (PolareVspAero Polare, RapportoResistenza Rapporto)? Applica(PolareVspAero polare, IReadOnlyList<DefinizioneAla> superfici, CondizioneVolo condizione, PolariProfili polari)
    {
        List<RigaPolareVspAero> righe = [];
        List<CaricoPolareVspAero> carichi = [];
        List<RapportoResistenza> rapporti = [];
        foreach (RigaPolareVspAero riga in polare.Righe)
        {
            if (polare.CaricoDi(riga) is not { } carico || Applica(carico, superfici, condizione with { IncidenzaGradi = riga.IncidenzaGradi }, polari) is not { } corretto)
                return null;
            double variazione = corretto.DeltaCD(polare.Riferimenti);
            righe.Add(riga with { CDo = riga.CDo + variazione, CD = riga.CD + variazione, CMy = riga.CMy + corretto.DeltaCM(polare.Riferimenti).Y });
            carichi.Add(new CaricoPolareVspAero(riga.DeflessioneGradi, riga.IncidenzaGradi, corretto.Carico));
            rapporti.Add(corretto.Rapporto);
        }
        return (polare with { Righe = righe, Carichi = carichi }, RapportoResistenza.Unisci(rapporti));
    }

    #endregion
}
