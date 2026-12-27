using AirCoDe.Aeronautica.Ali;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Raccordi;
using Grasshopper2.Data.Meta;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// La radice della semiala, che viaggia nei metadati della sua superficie.
/// </summary>
/// <remarks>
/// La scrive Wing nell'uscita Surfaces e la legge Karman Fairing: cosi il piano su cui comincia la semiala si dice una volta sola, con
/// Root Station di Wing Definition. Il verso e la distanza non dipendono da dove sta la superficie: valgono anche se viene spostata.
/// </remarks>
internal static class MetadatiRadice
{
    #region Nomi delle due voci

    private const string Apertura = "verso apertura", Stazione = "stazione radice";

    #endregion

    #region Scrittura e lettura

    /// <summary>I metadati di una superficie in metri dell'ala.</summary>
    internal static MetaData Da(DefinizioneAla definizione, RisultatoAla ala, Brep superficieMetri)
    {
        Plane radice = SemialaVera.PianoRadice(definizione, ala, superficieMetri);
        double distanza = definizione.StazioneRadice > 0.0
            ? (Vector3d)radice.Origin * radice.ZAxis - PortanteKarman.EstremoInterno(superficieMetri, radice.ZAxis) : 0.0;
        return DatiAggiuntivi.Da((Apertura, radice.ZAxis), (Stazione, distanza));
    }

    /// <summary>La superficie, in metri, con la sua radice; senza radice se non viene da Wing.</summary>
    internal static PortanteKarman Leggi(MetaData? dati, Brep superficieMetri)
        => dati is not null && dati.Get(new MetaName(Apertura), out Vector3d fuori) && dati.Get(new MetaName(Stazione), out double stazione)
            ? new PortanteKarman(superficieMetri, fuori, stazione) : new PortanteKarman(superficieMetri);

    #endregion
}
