using System.Globalization;
using System.Xml.Linq;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Risultato della lettura di un'ala da un file .vsp3.
/// </summary>
/// <remarks>
/// Ala: la definizione letta, o null se non e stato possibile. NomiProfili: il nome del
/// profilo di ogni sezione come lo scrive OpenVSP (AirfoilName), o null per le sezioni che
/// non vengono da file. Avvisi: cio che non e stato possibile riportare fedelmente.
/// </remarks>
public sealed record LetturaAlaVsp(
    DefinizioneAla? Ala,
    IReadOnlyList<string?> NomiProfili,
    IReadOnlyList<string> Avvisi);

/// <summary>
/// Legge un'ala da un modello OpenVSP salvato (.vsp3), senza eseguire OpenVSP.
/// </summary>
/// <remarks>
/// Input: testo XML del .vsp3 e, facoltativo, nome dell'ala da cercare.
/// Output: <see cref="LetturaAlaVsp"/>. Il file viene solo letto, mai modificato.
///
/// Struttura del .vsp3 (verificata su OpenVSP 3.57.1, esempio Swept_Wing_API):
///   Vehicle / Geom                         un elemento per componente
///     ParmContainer / Name                 nome del componente
///     ParmContainer / XForm, Sym, WingGeom gruppi di parametri: &lt;Nome Value="..."/&gt;
///     GeomBase / TypeName                  "Wing" per le ali
///     WingGeom / XSecSurf / XSec           una per sezione, dalla radice
///       ParmContainer / XSec               parametri del tratto: Span, Tip_Chord, ...
///       ... / FileAirfoil / AirfoilName    nome del profilo, se viene da file
/// </remarks>
public static class LettoreVsp3
{
    #region Lettura dell'ala dal modello

    /// <summary>
    /// Legge l'ala con il nome indicato, oppure la prima ala del modello.
    /// </summary>
    /// <remarks>
    /// Input: contenuto del file .vsp3 e nome dell'ala (null o vuoto = la prima).
    /// Output: definizione, nomi dei profili e avvisi.
    /// </remarks>
    public static LetturaAlaVsp Leggi(string testoVsp3, string? nomeAla)
    {
        List<string> avvisi = [];
        XDocument documento = XDocument.Parse(testoVsp3);

        #region Ricerca dell'ala

        List<XElement> ali = [.. documento.Descendants("Geom")
            .Where(geom => (string?)geom.Element("GeomBase")?.Element("TypeName") == "Wing")];

        if (ali.Count == 0)
            return Fallita("Il file non contiene ali (Geom di tipo Wing).");

        XElement? geomAla = string.IsNullOrWhiteSpace(nomeAla)
            ? ali[0]
            : ali.FirstOrDefault(geom => NomeGeom(geom) == nomeAla);

        if (geomAla is null)
            return Fallita($"Nessuna ala chiamata \"{nomeAla}\". Ali presenti: {string.Join(", ", ali.Select(NomeGeom))}.");

        if (string.IsNullOrWhiteSpace(nomeAla) && ali.Count > 1)
            avvisi.Add($"Il file contiene {ali.Count} ali: letta la prima, \"{NomeGeom(geomAla)}\".");

        #endregion

        XElement contenitore = geomAla.Element("ParmContainer")!;
        XElement? gruppoAla = contenitore.Element("WingGeom");

        #region Opzioni che il modello AirCoDe non rappresenta

        if (Valore(gruppoAla, "RotateAirfoilMatchDideralFlag") != 0.0)
            avvisi.Add("In OpenVSP i profili sono ruotati sul diedro: in AirCoDe restano verticali.");

        bool twistRelativo = Valore(gruppoAla, "RelativeTwistFlag") != 0.0;
        bool diedroRelativo = Valore(gruppoAla, "RelativeDihedralFlag") != 0.0;

        #endregion

        #region Sezioni

        List<XElement> sezioni = [.. geomAla.Element("WingGeom")?.Element("XSecSurf")?.Elements("XSec") ?? []];
        if (sezioni.Count < 2)
            return Fallita("L'ala ha meno di due sezioni.");

        XElement? parametriRadice = ParametriSezione(sezioni[0]);
        XElement? parametriPrimoTratto = ParametriSezione(sezioni[1]);

        double posizioneTwist = Valore(parametriPrimoTratto, "Twist_Location");
        double twistRadice = Valore(parametriRadice, "Twist");
        double twistPrecedente = twistRadice;
        double diedroPrecedente = 0.0;

        List<TrattoAla> tratti = [];
        List<string?> nomiProfili = [NomeProfilo(sezioni[0])];

        for (int i = 1; i < sezioni.Count; i++)
        {
            XElement? parametri = ParametriSezione(sezioni[i]);

            /* Twist e diedro relativi: OpenVSP li somma a quelli della sezione precedente. */
            double twist = Valore(parametri, "Twist") + (twistRelativo ? twistPrecedente : 0.0);
            double diedro = Valore(parametri, "Dihedral") + (diedroRelativo ? diedroPrecedente : 0.0);
            twistPrecedente = twist;
            diedroPrecedente = diedro;

            if (Math.Abs(Valore(parametri, "Twist_Location") - posizioneTwist) > 1e-9)
                avvisi.Add($"XSec_{i}: Twist_Location diversa dalla prima; AirCoDe ne usa una sola ({posizioneTwist}).");

            nomiProfili.Add(NomeProfilo(sezioni[i]));

            tratti.Add(new TrattoAla(
                Valore(parametri, "Span"),
                Valore(parametri, "Tip_Chord"),
                Valore(parametri, "Sweep"),
                Valore(parametri, "Sweep_Location"),
                diedro,
                twist,
                /* Il .vsp3 conserva il nome del profilo, non il file: il file lo sceglie l'utente. */
                null));
        }

        #endregion

        #region Posizione, calettamento, simmetria

        XElement? posizione = contenitore.Element("XForm");
        XElement? simmetria = contenitore.Element("Sym");

        if (Valore(posizione, "Z_Rel_Rotation") != 0.0)
            avvisi.Add("Rotazione attorno a Z ignorata: AirCoDe usa Y_Rel_Rotation (calettamento) e X_Rel_Rotation (deriva).");

        int bitSimmetria = (int)Valore(simmetria, "Sym_Planar_Flag");
        if ((bitSimmetria & ~2) != 0)
            avvisi.Add("Simmetrie diverse da XZ ignorate.");

        #endregion

        DefinizioneAla ala = new(
            NomeGeom(geomAla),
            Valore(parametriPrimoTratto, "Root_Chord"),
            twistRadice,
            null,
            posizioneTwist,
            tratti,
            new Punto3D(
                Valore(posizione, "X_Rel_Location"),
                Valore(posizione, "Y_Rel_Location"),
                Valore(posizione, "Z_Rel_Location")),
            Valore(posizione, "Y_Rel_Rotation"),
            (bitSimmetria & 2) != 0,
            Valore(posizione, "X_Rel_Rotation"));

        IReadOnlyList<string> problemi = ala.Valida();
        if (problemi.Count > 0)
            return new LetturaAlaVsp(null, nomiProfili, [.. avvisi, .. problemi]);

        return new LetturaAlaVsp(ala, nomiProfili, avvisi);
    }

    #endregion

    #region Nomi, profili e parametri letti dall'XML

    /// <summary>Lettura fallita: nessuna ala e un solo avviso che spiega perche.</summary>
    private static LetturaAlaVsp Fallita(string motivo) => new(null, [], [motivo]);

    /// <summary>Nome del componente OpenVSP.</summary>
    private static string NomeGeom(XElement geom)
        => (string?)geom.Element("ParmContainer")?.Element("Name") ?? "";

    /// <summary>Gruppo dei parametri di tratto di una sezione (ParmContainer / XSec).</summary>
    private static XElement? ParametriSezione(XElement sezione)
        => sezione.Element("ParmContainer")?.Element("XSec");

    /// <summary>Nome del profilo da file della sezione, o null se il profilo non viene da file.</summary>
    private static string? NomeProfilo(XElement sezione)
    {
        string? nome = sezione.Descendants("FileAirfoil").Select(profilo => (string?)profilo.Element("AirfoilName")).FirstOrDefault();
        return string.IsNullOrWhiteSpace(nome) ? null : nome;
    }

    /// <summary>
    /// Valore di un parametro &lt;Nome Value="..."/&gt; dentro un gruppo; 0 se manca.
    /// </summary>
    /// <remarks>
    /// OpenVSP scrive i numeri con il punto decimale: si legge con la cultura invariante,
    /// altrimenti su un Windows in italiano "2.5" diventerebbe 25.
    /// </remarks>
    private static double Valore(XElement? gruppo, string nome)
    {
        string? testo = (string?)gruppo?.Element(nome)?.Attribute("Value");
        return testo is not null && double.TryParse(testo, NumberStyles.Float, CultureInfo.InvariantCulture, out double valore)
            ? valore
            : 0.0;
    }

    #endregion
}
