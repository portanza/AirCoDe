using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Posizionamento;

/// <summary>
/// Spostamenti dei gruppi del velivolo (ala, piani di coda, motore...) nel piano di simmetria.
/// </summary>
/// <remarks>
/// Input: due quote in metri con le convenzioni di OpenVSP (X Location verso coda,
/// Z Location verso l'alto), cosi i numeri sono gli stessi dei campi XLoc/ZLoc di VSP.
/// Output: la traslazione da applicare nella terna di Rhino e nelle unita del documento.
/// Il piano di simmetria e il piano YZ di Rhino: lo spostamento non ha mai componente X,
/// quindi un gruppo simmetrico resta simmetrico.
/// </remarks>
public static class PosizionamentoVelivolo
{
    #region Traslazione nel piano di simmetria

    /// <summary>
    /// Vettore di spostamento in unita del documento, dalla terna OpenVSP alla terna di Rhino.
    /// </summary>
    /// <remarks>
    /// Input: xMetri positivo verso coda, zMetri positivo verso l'alto.
    /// Output: (0, x, z) moltiplicato per il fattore metri -> unita del documento.
    /// La conversione di terna passa da <see cref="TerneVelivolo.DaVspARhino(Vettore3D)"/>,
    /// l'unico posto dove e scritta.
    /// </remarks>
    public static Vector3d SpostamentoNelPianoDiSimmetria(double xMetri, double zMetri)
    {
        Vettore3D spostamentoVsp = new(xMetri, 0.0, zMetri);
        return TerneVelivolo.DaVspARhino(spostamentoVsp).AlVettore3d() * UnitaDocumento.UnMetro();
    }

    /// <summary>Traslazione Rhino corrispondente a <see cref="SpostamentoNelPianoDiSimmetria"/>.</summary>
    public static Transform TraslazioneNelPianoDiSimmetria(double xMetri, double zMetri) =>
        Transform.Translation(SpostamentoNelPianoDiSimmetria(xMetri, zMetri));

    #endregion

    #region Solidale alla terna corpo

    /// <summary>
    /// Trasformazione che rende un gruppo solidale alla terna corpo: lo ruota del datum attorno all'origine della terna.
    /// </summary>
    /// <remarks>
    /// Input: la terna corpo come piano Rhino (uscita Frame del Body Frame), nelle unita del documento.
    /// Output: la trasformazione dalla terna corpo con datum orizzontale, nella stessa origine,
    /// alla terna data. La geometria si disegna sempre con il datum orizzontale (come la vede
    /// OpenVSP); qui si porta nella posizione della terna. L'origine (il baricentro) e un punto
    /// del velivolo: spostarla non sposta il gruppo, perche le due terne hanno la stessa origine.
    /// Vale solo per il disegno in Rhino: le analisi (VSPAERO, export) restano in assi corpo.
    /// </remarks>
    public static Transform SolidaleAllaTernaCorpo(Plane ternaCorpo)
    {
        Plane datumOrizzontale = TerneVelivolo.Corpo().AlPiano(ternaCorpo.Origin);
        return Transform.PlaneToPlane(datumOrizzontale, ternaCorpo);
    }

    #endregion
}
