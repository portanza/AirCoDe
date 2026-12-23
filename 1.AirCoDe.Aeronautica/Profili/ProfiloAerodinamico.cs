using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Profili;

/// <summary>
/// Descrive un profilo aerodinamico come entita del nucleo AirCoDe, separata da qualsiasi rappresentazione Rhino.
/// </summary>
/// <remarks>
/// Input: codice, descrizione, punti sorgente, punti normalizzati, superfici, bordi, corda originale, gap al bordo d'uscita e metadati.
/// Output: dati aeronautici immutabili utilizzabili da Grasshopper, OpenVSP, test automatici o altri adattatori senza ricostruire la geometria da una NURBS.
/// </remarks>
public sealed class ProfiloAerodinamico
{
    #region Costruzione del profilo

    public ProfiloAerodinamico(
        string codice,
        string? descrizione,
        IReadOnlyList<Punto2D> puntiSorgente,
        IReadOnlyList<Punto2D> puntiNormalizzati,
        IReadOnlyList<Punto2D> estradossoNormalizzato,
        IReadOnlyList<Punto2D> intradossoNormalizzato,
        Punto2D bordoEntrata,
        Punto2D bordoUscita,
        double cordaOriginale,
        double gapBordoUscita,
        MetadatiProfilo metadati)
    {
        Codice = codice;
        Descrizione = descrizione;
        PuntiSorgente = puntiSorgente;
        PuntiNormalizzati = puntiNormalizzati;
        EstradossoNormalizzato = estradossoNormalizzato;
        IntradossoNormalizzato = intradossoNormalizzato;
        BordoEntrata = bordoEntrata;
        BordoUscita = bordoUscita;
        CordaOriginale = cordaOriginale;
        GapBordoUscita = gapBordoUscita;
        Metadati = metadati;
    }

    #endregion

    #region Punti, superfici e misure del profilo

    public string Codice { get; }

    public string? Descrizione { get; }

    public IReadOnlyList<Punto2D> PuntiSorgente { get; }

    public IReadOnlyList<Punto2D> PuntiNormalizzati { get; }

    public IReadOnlyList<Punto2D> EstradossoNormalizzato { get; }

    public IReadOnlyList<Punto2D> IntradossoNormalizzato { get; }

    public Punto2D BordoEntrata { get; }

    public Punto2D BordoUscita { get; }

    public double CordaOriginale { get; }

    public double GapBordoUscita { get; }

    public MetadatiProfilo Metadati { get; }

    #endregion
}
