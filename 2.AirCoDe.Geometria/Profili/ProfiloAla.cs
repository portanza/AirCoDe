using Rhino.Geometry;

namespace AirCoDe.Geometria.Profili;

/// <summary>
/// Un profilo pronto per una sezione d'ala: il file da cui viene, la sua curva e la sua corda.
/// </summary>
/// <remarks>
/// Input: prodotto da Airfoil From File (uscita "Airfoil").
/// Output: valore immutabile che viaggia su un solo filo. Prima file, curva e corda andavano
/// collegati separatamente e potevano disallinearsi; cosi ogni sezione riceve un profilo
/// completo, come ogni XSec di OpenVSP ha il suo.
/// Curva e corda sono nelle unita del documento Rhino, come escono dal componente: la
/// dimensione non conta, Wing le riscala sulla corda della sezione.
/// </remarks>
public sealed record ProfiloAla(
    /* Nome del profilo (nome del file senza estensione). */
    string Nome,
    /* Percorso completo del file .dat, per OpenVSP. */
    string File,
    /* Curva del profilo, nel suo piano. */
    Curve Curva,
    /* Linea di corda, dal bordo d'entrata al bordo d'uscita. */
    Line Corda)
{
    /// <inheritdoc />
    /// <remarks>Quello che GH2 mostra in un Panel collegato all'uscita.</remarks>
    public override string ToString() => $"Airfoil {Nome}";
}
