using AirCoDe.Aeronautica.Riferimenti;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Riferimenti;

/// <summary>
/// Rappresentazione Rhino di una terna di riferimento.
/// </summary>
/// <remarks>
/// Input: una <see cref="TernaRiferimento"/> (componenti nella terna di Rhino), un'origine e una
/// lunghezza degli assi. Output: piano Rhino, fusti e punte (coni) delle frecce, etichette.
/// Le componenti sono gia nella terna di Rhino, quindi si copiano direttamente.
/// </remarks>
public static class GeometriaTerne
{
    /// <summary>
    /// Piano Rhino con gli assi X e Y della terna; la Z del piano (X x Y) e la Z della terna.
    /// </summary>
    public static Plane AlPiano(this TernaRiferimento terna, Point3d origine)
        => new(origine, terna.AsseX.AlVettore3d(), terna.AsseY.AlVettore3d());

    #region Proporzioni della freccia

    /// <summary>Lunghezza della punta (cono), in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneLunghezzaPunta = 0.15;

    /// <summary>Raggio di base della punta, in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneRaggioPunta = 0.05;

    /// <summary>Distanza dell'etichetta oltre la punta, in frazione della lunghezza dell'asse.</summary>
    public const double FrazioneDistanzaEtichetta = 0.08;

    /// <summary>Facce attorno al cono: 24 bastano perche sembri tondo anche da vicino.</summary>
    private const int FacceAttornoPunta = 24;

    /// <summary>Nomi degli assi, nell'ordine X, Y, Z.</summary>
    private static readonly string[] NomiAssi = ["X", "Y", "Z"];

    #endregion

    /// <summary>
    /// I tre fusti delle frecce, nell'ordine X, Y, Z: dall'origine alla base della punta.
    /// </summary>
    /// <remarks>
    /// Il fusto si ferma dove comincia il cono, cosi la linea non attraversa la punta.
    /// Fusto + punta = lunghezza dell'asse.
    /// </remarks>
    public static Line[] Assi(this TernaRiferimento terna, Point3d origine, double lunghezza) =>
    [
        .. Direzioni(terna).Select(direzione =>
            new Line(origine, origine + direzione * (lunghezza * (1.0 - FrazioneLunghezzaPunta)))),
    ];

    /// <summary>
    /// Le tre punte delle frecce come coni chiusi (mesh), nell'ordine X, Y, Z.
    /// </summary>
    /// <remarks>
    /// In RhinoCommon il piano di un <see cref="Cone"/> ha l'origine nel VERTICE e l'asse Z
    /// che va verso la base. Quindi: piano con origine nella punta dell'asse e Z rivolto
    /// all'indietro (-direzione); la base cade a "altezza" dalla punta, dove finisce il fusto.
    /// </remarks>
    public static Mesh[] PunteFrecce(this TernaRiferimento terna, Point3d origine, double lunghezza)
    {
        double altezza = FrazioneLunghezzaPunta * lunghezza;
        double raggio = FrazioneRaggioPunta * lunghezza;

        return
        [
            .. Direzioni(terna).Select(direzione =>
            {
                Point3d punta = origine + direzione * lunghezza;
                Cone cono = new(new Plane(punta, -direzione), altezza, raggio);
                return Mesh.CreateFromCone(cono, 1, FacceAttornoPunta, true) ?? new Mesh();
            }),
        ];
    }

    /// <summary>
    /// Etichette degli assi, nell'ordine X, Y, Z: "X Body", "Y Body", "Z Body" e cosi via.
    /// </summary>
    /// <remarks>
    /// Sono TextDot: restano leggibili e rivolti verso chi guarda da qualunque vista.
    /// Il nome dell'asse e della terna stanno insieme perche corpo, terra e vento hanno
    /// tutte l'origine nel baricentro: un'etichetta della terna sola si sovrapporrebbe.
    /// </remarks>
    public static TextDot[] Etichette(this TernaRiferimento terna, Point3d origine, double lunghezza)
    {
        Vector3d[] direzioni = Direzioni(terna);
        double distanza = lunghezza * (1.0 + FrazioneDistanzaEtichetta);

        return
        [
            .. direzioni.Select((direzione, indice) =>
                new TextDot($"{NomiAssi[indice]} {terna.Nome}", origine + direzione * distanza)),
        ];
    }

    /// <summary>Versori X, Y, Z della terna come vettori Rhino.</summary>
    private static Vector3d[] Direzioni(TernaRiferimento terna) =>
        [terna.AsseX.AlVettore3d(), terna.AsseY.AlVettore3d(), terna.AsseZ.AlVettore3d()];
}
