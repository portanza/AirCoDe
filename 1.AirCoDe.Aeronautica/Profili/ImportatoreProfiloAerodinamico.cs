using System.Globalization;
using System.Text.RegularExpressions;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Profili;

/// <summary>
/// Importa profili aerodinamici da file DAT/AF o da testo, producendo un <see cref="ProfiloAerodinamico"/> normalizzato.
/// </summary>
/// <remarks>
/// Input: righe di testo con coordinate del profilo, eventuale codice, descrizione e numero di righe iniziali da ignorare.
/// Output: profilo con punti sorgente puliti, punti normalizzati, estradosso, intradosso, bordo d'entrata, bordo d'uscita, corda originale, gap al bordo d'uscita e metadati.
/// La classe non dipende da RhinoCommon o Grasshopper: costruisce solo dati aeronautici, lasciando la visualizzazione agli adattatori.
/// </remarks>
public sealed class ImportatoreProfiloAerodinamico
{
    #region Spazi nelle righe e scarto sulla corda unitaria

    private static readonly Regex SpaziMultipli = new(@"\s+", RegexOptions.Compiled);

    /// <summary>
    /// Scarto ammesso su x minima = 0 e x massima = 1 per considerare il file gia a corda unitaria.
    /// </summary>
    /// <remarks>
    /// Tarato sulla cartella airfoils: con 0.002 risultano normalizzati 1547 file su 1554.
    /// </remarks>
    private const double TolleranzaCordaUnitaria = 2e-3;

    #endregion

    #region Importazione da file o da testo

    public ProfiloAerodinamico ImportaDaFile(string percorsoFile, string? codice = null, string? descrizione = null, int righeDaIgnorare = 0)
    {
        if (string.IsNullOrWhiteSpace(percorsoFile))
            throw new ArgumentException("Il percorso del file profilo non può essere vuoto.", nameof(percorsoFile));

        if (!File.Exists(percorsoFile))
            throw new FileNotFoundException("Il file profilo non esiste.", percorsoFile);

        string[] righe = File.ReadAllLines(percorsoFile);
        string codiceProfilo = string.IsNullOrWhiteSpace(codice)
            ? Path.GetFileNameWithoutExtension(percorsoFile)
            : codice;

        return ImportaDaRighe(righe, codiceProfilo, descrizione, percorsoFile, righeDaIgnorare);
    }

    public ProfiloAerodinamico ImportaDaTesto(string testo, string codice, string? descrizione = null)
    {
        if (testo is null)
            throw new ArgumentNullException(nameof(testo));

        string[] righe = testo.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        return ImportaDaRighe(righe, codice, descrizione, null, 0);
    }

    private static ProfiloAerodinamico ImportaDaRighe(
        IReadOnlyList<string> righe,
        string codice,
        string? descrizione,
        string? percorsoFile,
        int righeDaIgnorare)
    {
        List<Punto2D> puntiGrezzi = new();
        List<string> intestazioni = new();
        int righeCoordinate = 0;

        for (int i = Math.Max(0, righeDaIgnorare); i < righe.Count; i++)
        {
            string riga = NormalizzaRiga(righe[i]);
            if (string.IsNullOrWhiteSpace(riga))
                continue;

            if (!ProvaLeggiCoordinate(riga, out Punto2D punto))
            {
                if (puntiGrezzi.Count == 0)
                    intestazioni.Add(riga);
                continue;
            }

            if (puntiGrezzi.Count == 0 && SembraRigaConteggioPunti(riga, punto))
                continue;

            puntiGrezzi.Add(punto);
            righeCoordinate++;
        }

        List<Punto2D> puntiPuliti = RimuoviDuplicatiConsecutivi(puntiGrezzi, CostantiNumeriche.TolleranzaGeometrica);
        bool fileChiuso = puntiPuliti.Count >= 2 && puntiPuliti[0].DistanzaDa(puntiPuliti[^1]) <= CostantiNumeriche.TolleranzaGeometrica;
        if (fileChiuso)
            puntiPuliti.RemoveAt(puntiPuliti.Count - 1);

        if (puntiPuliti.Count < 3)
            throw new InvalidDataException("Il file non contiene abbastanza coordinate valide per definire un profilo.");

        RiferimentiProfilo riferimenti = TrovaRiferimenti(puntiPuliti);
        List<Punto2D> puntiNormalizzati = puntiPuliti.Select(punto => Normalizza(punto, riferimenti)).ToList();

        (List<Punto2D> estradosso, List<Punto2D> intradosso) = SeparaSuperfici(puntiPuliti, puntiNormalizzati, riferimenti);

        /* File chiuso che parte dal bordo d'uscita (Selig, es. naca643418: primo e ultimo
           punto in (1, 0)): togliendo l'ultimo punto doppio l'intradosso restava senza il
           bordo d'uscita e finiva a x = 0.95. Il profilo sembrava aperto (gap 0.05 c) e la
           chiusura al bordo d'uscita faceva uno spigolo. Si rimette quel punto in fondo all'intradosso. */
        bool iniziaDalBordoUscita = puntiPuliti.Count > 0 && Math.Abs(puntiPuliti[0].X - riferimenti.XMax) <= riferimenti.TolleranzaX;
        if (fileChiuso && iniziaDalBordoUscita && estradosso.Count > 0 && intradosso.Count > 0
            && intradosso[^1].DistanzaDa(estradosso[^1]) > CostantiNumeriche.TolleranzaGeometrica)
        {
            intradosso.Add(estradosso[^1]);
        }
        double gapBordoUscita = CalcolaGapBordoUscita(estradosso, intradosso);

        MetadatiProfilo metadati = new()
        {
            PercorsoFile = percorsoFile,
            NomeFile = percorsoFile is null ? null : Path.GetFileName(percorsoFile),
            Intestazione = intestazioni.Count == 0 ? null : string.Join(Environment.NewLine, intestazioni),
            RigheLette = righe.Count,
            RigheCoordinate = righeCoordinate,
            RiferimentoDelFile = riferimenti.RiferimentoDelFile
        };

        /* I bordi d'entrata (LE) e d'uscita (TE) si restituiscono come sono davvero dopo la normalizzazione, non come
           (0,0) e (1,0) fissi: se il file e gia nel suo riferimento, il LE puo stare
           poco sopra o sotto l'asse x (es. e374: y = -0.00121) e un punto fittizio in
           (0,0) aggiungerebbe uno spigolo al naso del profilo. */
        return new ProfiloAerodinamico(
            codice,
            descrizione,
            puntiPuliti,
            puntiNormalizzati,
            estradosso,
            intradosso,
            Normalizza(riferimenti.BordoEntrata, riferimenti),
            Normalizza(riferimenti.BordoUscita, riferimenti),
            riferimenti.Corda,
            gapBordoUscita,
            metadati);
    }

    #endregion

    #region Lettura delle righe di coordinate

    private static string NormalizzaRiga(string riga)
    {
        /* Alcuni file separano le coordinate con la virgola ("1.000000,   0.001600",
           es. naca23015.dat): la virgola diventa uno spazio come il tabulatore. */
        string pulita = riga.Trim().Replace('\t', ' ').Replace(',', ' ');
        pulita = SpaziMultipli.Replace(pulita, " ");
        return pulita.Replace(" .", " 0.")
            .Replace(" -.", " -0.")
            .Replace(" +.", " +0.");
    }

    private static bool ProvaLeggiCoordinate(string riga, out Punto2D punto)
    {
        punto = default;
        if (string.IsNullOrWhiteSpace(riga))
            return false;

        char primo = riga[0];
        if (!char.IsDigit(primo) && primo != '-' && primo != '+' && primo != '.')
            return false;

        string[] campi = riga.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (campi.Length < 2)
            return false;

        if (!double.TryParse(campi[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x))
            return false;

        if (!double.TryParse(campi[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
            return false;

        punto = new Punto2D(x, y);
        return true;
    }

    /// <summary>Riconosce la riga con il numero di punti delle due superfici, che non e una coordinata: due interi, almeno 2.</summary>
    private static bool SembraRigaConteggioPunti(string riga, Punto2D punto)
    {
        string[] campi = riga.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (campi.Length != 2)
            return false;

        return SembraInteroPositivo(punto.X)
            && SembraInteroPositivo(punto.Y)
            && (Math.Abs(punto.X) > 1.0 || Math.Abs(punto.Y) > 1.0);
    }

    private static bool SembraInteroPositivo(double valore)
    {
        return valore >= 2.0 && Math.Abs(valore - Math.Round(valore)) <= 1e-8;
    }

    public static List<Punto2D> RimuoviDuplicatiConsecutivi(IReadOnlyList<Punto2D> punti, double tolleranza)
    {
        List<Punto2D> risultato = new();
        if (punti.Count == 0)
            return risultato;

        risultato.Add(punti[0]);
        for (int i = 1; i < punti.Count; i++)
        {
            if (punti[i].DistanzaDa(risultato[^1]) > tolleranza)
                risultato.Add(punti[i]);
        }

        return risultato;
    }

    #endregion

    #region Corda di riferimento e normalizzazione

    private static RiferimentiProfilo TrovaRiferimenti(IReadOnlyList<Punto2D> punti)
    {
        double xMin = punti.Min(punto => punto.X);
        double xMax = punti.Max(punto => punto.X);
        double scala = Math.Max(Math.Abs(xMax - xMin), CostantiNumeriche.TolleranzaGeometrica);
        double tolleranzaX = Math.Max(CostantiNumeriche.TolleranzaBordi, scala * 1e-6);

        List<Punto2D> candidatiBordoEntrata = punti.Where(punto => Math.Abs(punto.X - xMin) <= tolleranzaX).ToList();
        List<Punto2D> candidatiBordoUscita = punti.Where(punto => Math.Abs(punto.X - xMax) <= tolleranzaX).ToList();

        Punto2D bordoEntrata = new(
            candidatiBordoEntrata.Average(punto => punto.X),
            candidatiBordoEntrata.Average(punto => punto.Y));

        Punto2D bordoUscita = new(
            candidatiBordoUscita.Average(punto => punto.X),
            candidatiBordoUscita.Average(punto => punto.Y));

        /* Caso 1: file gia normalizzato (x da 0 a 1). E il caso di 1547 profili su 1554
           della cartella airfoils. L'asse x del file E la corda di riferimento: e quella
           rispetto a cui sono misurati gli angoli d'attacco delle polari pubblicate.
           Non si ruota nulla: si trasla solo in x e si scala per (xMax - xMin). */
        if (Math.Abs(xMin) <= TolleranzaCordaUnitaria && Math.Abs(xMax - 1.0) <= TolleranzaCordaUnitaria)
        {
            double cordaFile = xMax - xMin;

            return new RiferimentiProfilo(
                bordoEntrata, bordoUscita,
                Origine: new Punto2D(xMin, 0.0),
                DirezioneCordaX: 1.0, DirezioneCordaY: 0.0,
                Corda: cordaFile,
                xMin, xMax, tolleranzaX,
                RiferimentoDelFile: true);
        }

        /* Caso 2: coordinate in un riferimento qualsiasi (scalate, ruotate, traslate).
           La corda si ricava come congiungente LE-TE e il profilo viene riportato con
           LE in (0,0) e TE in (1,0). */
        double distanzaX = bordoUscita.X - bordoEntrata.X;
        double distanzaY = bordoUscita.Y - bordoEntrata.Y;
        double corda = Math.Sqrt(distanzaX * distanzaX + distanzaY * distanzaY);
        if (corda <= CostantiNumeriche.TolleranzaGeometrica)
            throw new InvalidDataException("Impossibile ricavare una corda valida dal profilo.");

        return new RiferimentiProfilo(
            bordoEntrata, bordoUscita,
            Origine: bordoEntrata,
            DirezioneCordaX: distanzaX / corda, DirezioneCordaY: distanzaY / corda,
            Corda: corda,
            xMin, xMax, tolleranzaX,
            RiferimentoDelFile: false);
    }

    /// <summary>
    /// Porta un punto dal riferimento del file al riferimento normalizzato a corda unitaria.
    /// </summary>
    /// <remarks>
    /// Input: punto nel riferimento del file e riferimenti del profilo.
    /// Output: punto con x lungo la corda e y normale alla corda, entrambi divisi per la corda.
    /// </remarks>
    private static Punto2D Normalizza(Punto2D punto, RiferimentiProfilo riferimenti)
    {
        /* u = versore della corda, n = versore normale (u ruotato di +90 gradi).
           Le nuove coordinate sono le proiezioni di (punto - origine) su u e su n. */
        double ux = riferimenti.DirezioneCordaX;
        double uy = riferimenti.DirezioneCordaY;
        double nx = -uy;
        double ny = ux;

        double distanzaX = punto.X - riferimenti.Origine.X;
        double distanzaY = punto.Y - riferimenti.Origine.Y;

        return new Punto2D(
            (distanzaX * ux + distanzaY * uy) / riferimenti.Corda,
            (distanzaX * nx + distanzaY * ny) / riferimenti.Corda);
    }

    #endregion

    #region Separazione fra estradosso e intradosso

    /// <summary>
    /// Divide i punti nelle due superfici, tutte e due ordinate dal bordo d'entrata al bordo d'uscita.
    /// </summary>
    /// <remarks>Il file puo partire dal bordo d'entrata o da quello d'uscita: lo dice il primo punto.</remarks>
    private static (List<Punto2D> Estradosso, List<Punto2D> Intradosso) SeparaSuperfici(
        IReadOnlyList<Punto2D> puntiSorgente,
        IReadOnlyList<Punto2D> puntiNormalizzati,
        RiferimentiProfilo riferimenti)
    {
        List<int> indiciBordoEntrata = TrovaIndiciConX(puntiSorgente, riferimenti.XMin, riferimenti.TolleranzaX);
        List<int> indiciBordoUscita = TrovaIndiciConX(puntiSorgente, riferimenti.XMax, riferimenti.TolleranzaX);

        int primo = 0;
        int ultimo = puntiSorgente.Count - 1;
        bool iniziaDalBordoEntrata = indiciBordoEntrata.Contains(primo);
        bool iniziaDalBordoUscita = indiciBordoUscita.Contains(primo);

        List<Punto2D> estradosso;
        List<Punto2D> intradosso;

        if (iniziaDalBordoEntrata)
        {
            int fineEstradosso = indiciBordoUscita.FirstOrDefault(i => i > primo);
            if (fineEstradosso <= primo)
                fineEstradosso = puntiSorgente.Count / 2;

            int inizioIntradosso = indiciBordoEntrata.FirstOrDefault(i => i > fineEstradosso);
            if (inizioIntradosso <= fineEstradosso)
                inizioIntradosso = fineEstradosso;

            estradosso = CopiaIntervallo(puntiNormalizzati, primo, fineEstradosso, inverti: false);
            intradosso = CopiaIntervallo(puntiNormalizzati, inizioIntradosso, ultimo, inverti: false);
        }
        else if (iniziaDalBordoUscita)
        {
            int indiceBordoEntrata = indiciBordoEntrata.Count == 0 ? puntiSorgente.Count / 2 : indiciBordoEntrata[0];
            estradosso = CopiaIntervallo(puntiNormalizzati, primo, indiceBordoEntrata, inverti: true);
            intradosso = CopiaIntervallo(puntiNormalizzati, indiceBordoEntrata, ultimo, inverti: false);
        }
        else
        {
            int indiceBordoEntrata = indiciBordoEntrata.Count == 0 ? puntiSorgente.Count / 2 : indiciBordoEntrata[0];
            estradosso = CopiaIntervallo(puntiNormalizzati, primo, indiceBordoEntrata, inverti: true);
            intradosso = CopiaIntervallo(puntiNormalizzati, indiceBordoEntrata, ultimo, inverti: false);
        }

        return (estradosso, intradosso);
    }

    private static List<int> TrovaIndiciConX(IReadOnlyList<Punto2D> punti, double x, double tolleranza)
    {
        List<int> indici = new();
        for (int i = 0; i < punti.Count; i++)
        {
            if (Math.Abs(punti[i].X - x) <= tolleranza)
                indici.Add(i);
        }

        return indici;
    }

    private static List<Punto2D> CopiaIntervallo(IReadOnlyList<Punto2D> punti, int inizio, int fine, bool inverti)
    {
        inizio = Math.Clamp(inizio, 0, punti.Count - 1);
        fine = Math.Clamp(fine, 0, punti.Count - 1);

        if (fine < inizio)
            (inizio, fine) = (fine, inizio);

        List<Punto2D> risultato = new();
        for (int i = inizio; i <= fine; i++)
            risultato.Add(punti[i]);

        if (inverti)
            risultato.Reverse();

        return risultato;
    }

    private static double CalcolaGapBordoUscita(IReadOnlyList<Punto2D> estradosso, IReadOnlyList<Punto2D> intradosso)
    {
        if (estradosso.Count == 0 || intradosso.Count == 0)
            return 0.0;

        return estradosso[^1].DistanzaDa(intradosso[^1]);
    }

    #endregion

    #region Riferimenti del profilo sorgente

    /// <summary>
    /// Raggruppa i riferimenti geometrici ricavati dai punti sorgente per normalizzare il profilo.
    /// </summary>
    /// <param name="BordoEntrata">Punto medio del bordo d'entrata nel sistema sorgente.</param>
    /// <param name="BordoUscita">Punto medio del bordo d'uscita nel sistema sorgente.</param>
    /// <param name="Origine">Punto del sistema sorgente che diventa l'origine del profilo normalizzato.</param>
    /// <param name="DirezioneCordaX">Componente X del versore della corda di riferimento.</param>
    /// <param name="DirezioneCordaY">Componente Y del versore della corda di riferimento.</param>
    /// <param name="Corda">Lunghezza della corda di riferimento nel sistema sorgente.</param>
    /// <param name="XMin">Coordinata X minima dei punti sorgente.</param>
    /// <param name="XMax">Coordinata X massima dei punti sorgente.</param>
    /// <param name="TolleranzaX">Tolleranza usata per riconoscere i punti del bordo d'entrata e del bordo d'uscita.</param>
    /// <param name="RiferimentoDelFile">Vero se il file era gia a corda unitaria e il suo asse x e stato conservato.</param>
    /// <remarks>
    /// Input: punti sorgente del profilo. Output: riferimenti interni usati dall'importatore per normalizzazione e separazione delle superfici.
    /// </remarks>
    private sealed record RiferimentiProfilo(
        Punto2D BordoEntrata,
        Punto2D BordoUscita,
        Punto2D Origine,
        double DirezioneCordaX,
        double DirezioneCordaY,
        double Corda,
        double XMin,
        double XMax,
        double TolleranzaX,
        bool RiferimentoDelFile);

    #endregion
}
