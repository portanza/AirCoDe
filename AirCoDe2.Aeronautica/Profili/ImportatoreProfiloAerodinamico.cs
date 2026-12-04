using System.Globalization;
using System.Text.RegularExpressions;
using AirCoDe2.Aeronautica.Geometria;

namespace AirCoDe2.Aeronautica.Profili;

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
    private static readonly Regex SpaziMultipli = new(@"\s+", RegexOptions.Compiled);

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
        if (puntiPuliti.Count >= 2 && puntiPuliti[0].DistanzaDa(puntiPuliti[^1]) <= CostantiNumeriche.TolleranzaGeometrica)
            puntiPuliti.RemoveAt(puntiPuliti.Count - 1);

        if (puntiPuliti.Count < 3)
            throw new InvalidDataException("Il file non contiene abbastanza coordinate valide per definire un profilo.");

        RiferimentiProfilo riferimenti = TrovaRiferimenti(puntiPuliti);
        List<Punto2D> puntiNormalizzati = puntiPuliti.Select(p => Normalizza(p, riferimenti)).ToList();

        (List<Punto2D> estradosso, List<Punto2D> intradosso) = SeparaSuperfici(puntiPuliti, puntiNormalizzati, riferimenti);
        double gapBordoUscita = CalcolaGapBordoUscita(estradosso, intradosso);

        MetadatiProfilo metadati = new()
        {
            PercorsoFile = percorsoFile,
            NomeFile = percorsoFile is null ? null : Path.GetFileName(percorsoFile),
            Intestazione = intestazioni.Count == 0 ? null : string.Join(Environment.NewLine, intestazioni),
            RigheLette = righe.Count,
            RigheCoordinate = righeCoordinate
        };

        return new ProfiloAerodinamico(
            codice,
            descrizione,
            puntiPuliti,
            puntiNormalizzati,
            estradosso,
            intradosso,
            new Punto2D(0.0, 0.0),
            new Punto2D(1.0, 0.0),
            riferimenti.Corda,
            gapBordoUscita,
            metadati);
    }

    private static string NormalizzaRiga(string riga)
    {
        string pulita = riga.Trim().Replace('\t', ' ');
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

        string[] token = riga.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (token.Length < 2)
            return false;

        if (!double.TryParse(token[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x))
            return false;

        if (!double.TryParse(token[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
            return false;

        punto = new Punto2D(x, y);
        return true;
    }

    private static bool SembraRigaConteggioPunti(string riga, Punto2D punto)
    {
        string[] token = riga.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (token.Length != 2)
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

    private static RiferimentiProfilo TrovaRiferimenti(IReadOnlyList<Punto2D> punti)
    {
        double xMin = punti.Min(p => p.X);
        double xMax = punti.Max(p => p.X);
        double scala = Math.Max(Math.Abs(xMax - xMin), CostantiNumeriche.TolleranzaGeometrica);
        double tolleranzaX = Math.Max(CostantiNumeriche.TolleranzaBordi, scala * 1e-6);

        List<Punto2D> candidatiLe = punti.Where(p => Math.Abs(p.X - xMin) <= tolleranzaX).ToList();
        List<Punto2D> candidatiTe = punti.Where(p => Math.Abs(p.X - xMax) <= tolleranzaX).ToList();

        Punto2D bordoEntrata = new(
            candidatiLe.Average(p => p.X),
            candidatiLe.Average(p => p.Y));

        Punto2D bordoUscita = new(
            candidatiTe.Average(p => p.X),
            candidatiTe.Average(p => p.Y));

        double dx = bordoUscita.X - bordoEntrata.X;
        double dy = bordoUscita.Y - bordoEntrata.Y;
        double corda = Math.Sqrt(dx * dx + dy * dy);
        if (corda <= CostantiNumeriche.TolleranzaGeometrica)
            throw new InvalidDataException("Impossibile ricavare una corda valida dal profilo.");

        return new RiferimentiProfilo(bordoEntrata, bordoUscita, corda, xMin, xMax, tolleranzaX);
    }

    private static Punto2D Normalizza(Punto2D punto, RiferimentiProfilo riferimenti)
    {
        double ux = (riferimenti.BordoUscita.X - riferimenti.BordoEntrata.X) / riferimenti.Corda;
        double uy = (riferimenti.BordoUscita.Y - riferimenti.BordoEntrata.Y) / riferimenti.Corda;
        double nx = -uy;
        double ny = ux;

        double dx = punto.X - riferimenti.BordoEntrata.X;
        double dy = punto.Y - riferimenti.BordoEntrata.Y;

        return new Punto2D(
            (dx * ux + dy * uy) / riferimenti.Corda,
            (dx * nx + dy * ny) / riferimenti.Corda);
    }

    private static (List<Punto2D> Estradosso, List<Punto2D> Intradosso) SeparaSuperfici(
        IReadOnlyList<Punto2D> puntiSorgente,
        IReadOnlyList<Punto2D> puntiNormalizzati,
        RiferimentiProfilo riferimenti)
    {
        List<int> indiciLe = TrovaIndiciConX(puntiSorgente, riferimenti.XMin, riferimenti.TolleranzaX);
        List<int> indiciTe = TrovaIndiciConX(puntiSorgente, riferimenti.XMax, riferimenti.TolleranzaX);

        int primo = 0;
        int ultimo = puntiSorgente.Count - 1;
        bool iniziaDaLe = indiciLe.Contains(primo);
        bool iniziaDaTe = indiciTe.Contains(primo);

        List<Punto2D> estradosso;
        List<Punto2D> intradosso;

        if (iniziaDaLe)
        {
            int fineEstradosso = indiciTe.FirstOrDefault(i => i > primo);
            if (fineEstradosso <= primo)
                fineEstradosso = puntiSorgente.Count / 2;

            int inizioIntradosso = indiciLe.FirstOrDefault(i => i > fineEstradosso);
            if (inizioIntradosso <= fineEstradosso)
                inizioIntradosso = fineEstradosso;

            estradosso = CopiaIntervallo(puntiNormalizzati, primo, fineEstradosso, inverti: false);
            intradosso = CopiaIntervallo(puntiNormalizzati, inizioIntradosso, ultimo, inverti: false);
        }
        else if (iniziaDaTe)
        {
            int indiceLe = indiciLe.Count == 0 ? puntiSorgente.Count / 2 : indiciLe[0];
            estradosso = CopiaIntervallo(puntiNormalizzati, primo, indiceLe, inverti: true);
            intradosso = CopiaIntervallo(puntiNormalizzati, indiceLe, ultimo, inverti: false);
        }
        else
        {
            int indiceLe = indiciLe.Count == 0 ? puntiSorgente.Count / 2 : indiciLe[0];
            estradosso = CopiaIntervallo(puntiNormalizzati, primo, indiceLe, inverti: true);
            intradosso = CopiaIntervallo(puntiNormalizzati, indiceLe, ultimo, inverti: false);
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

    /// <summary>
    /// Raggruppa i riferimenti geometrici ricavati dai punti sorgente per normalizzare il profilo.
    /// </summary>
    /// <param name="BordoEntrata">Punto medio del bordo d'entrata nel sistema sorgente.</param>
    /// <param name="BordoUscita">Punto medio del bordo d'uscita nel sistema sorgente.</param>
    /// <param name="Corda">Distanza tra bordo d'entrata e bordo d'uscita nel sistema sorgente.</param>
    /// <param name="XMin">Coordinata X minima dei punti sorgente.</param>
    /// <param name="XMax">Coordinata X massima dei punti sorgente.</param>
    /// <param name="TolleranzaX">Tolleranza usata per riconoscere candidati LE/TE.</param>
    /// <remarks>
    /// Input: punti sorgente del profilo. Output: riferimenti interni usati dall'importatore per normalizzazione e separazione delle superfici.
    /// </remarks>
    private sealed record RiferimentiProfilo(
        Punto2D BordoEntrata,
        Punto2D BordoUscita,
        double Corda,
        double XMin,
        double XMax,
        double TolleranzaX);
}
