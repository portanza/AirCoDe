using System.Globalization;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.OpenVsp;

/// <summary>
/// Coefficienti globali di un caso VSPAERO, letti dal file .polar.
/// </summary>
/// <remarks>
/// Riferiti a Sref, cref, bref di VSPAERO; momenti attorno al punto Xcg, Ycg, Zcg del calcolo.
/// CDo e la stima di resistenza parassita di VSPAERO, CDi la resistenza indotta (dalle superfici; quella dalla scia e CDiw, non letta),
/// E il fattore di Oswald, L/D = CLtot / CDtot. Con piu superfici sono i coefficienti di tutte insieme.
/// Cm, CmX, CmZ sono CMytot, CMxtot, CMztot: momenti destrorsi attorno agli assi OpenVSP (X verso coda,
/// Y verso l'ala destra, Z in alto), Cm diviso per cref e gli altri due per bref. Segni e lunghezze
/// controllati con le forze delle strisce (22 dic 2026, alettone a 5 gradi: CMx 0.02196 contro 0.02199).
/// CmX e CmZ sono null se il file non ha quelle colonne.
/// </remarks>
public sealed record CoefficientiVspAero(
    double IncidenzaGradi,
    double Mach,
    double CL,
    double CDo,
    double CDi,
    double CD,
    double Efficienza,
    double FattoreOswald,
    double Cm,
    double? CmX = null,
    double? CmZ = null)
{
    /// <summary>
    /// Gli stessi coefficienti con la resistenza cambiata (resistenza di profilo di XFOIL), o senza le forze false del contatto fra superfici.
    /// </summary>
    /// <remarks>
    /// Input: variazione di CDo e dei momenti (CMx, CMy, CMz), con le stesse lunghezze del .polar; di CL e CDi, che con XFOIL non cambiano.
    /// Il fattore di Oswald va come CL^2 / CDi.
    /// </remarks>
    public CoefficientiVspAero ConVariazione(double cdo, Vettore3D momento, double cl = 0.0, double cdi = 0.0) => this with
    {
        CL = CL + cl, CDi = CDi + cdi, FattoreOswald = (cl == 0.0 && cdi == 0.0) || CL == 0.0 || CDi + cdi == 0.0 ? FattoreOswald : FattoreOswald * Math.Pow((CL + cl) / CL, 2) * CDi / (CDi + cdi),
        CDo = CDo + cdo, CD = CD + cdo + cdi, Efficienza = (CL + cl) / (CD + cdo + cdi), Cm = Cm + momento.Y, CmX = CmX + momento.X, CmZ = CmZ + momento.Z,
    };

    /// <summary>
    /// Momenti attorno al polo del calcolo, sugli assi di una terna del velivolo.
    /// </summary>
    /// <remarks>
    /// Input: pressione dinamica [Pa], Sref [m2], bref [m], cref [m], terna (di solito la terna corpo: X
    /// avanti, Y destra, Z in basso). Output: componenti in N m lungo X, Y, Z della terna; in assi corpo sono
    /// rollio (positivo con l'ala destra in basso), beccheggio (positivo a cabrare), imbardata (positiva con
    /// il muso a destra). Null se mancano CmX e CmZ.
    /// </remarks>
    public Vettore3D? Momenti(double pressioneDinamica, double superficie, double apertura, double corda, TernaRiferimento terna)
    {
        if (CmX is not double cmX || CmZ is not double cmZ)
            return null;

        double pressionePerSuperficie = pressioneDinamica * superficie;
        Vettore3D momento = TerneVelivolo.DaVspARhino(new Vettore3D(pressionePerSuperficie * apertura * cmX, pressionePerSuperficie * corda * Cm, pressionePerSuperficie * apertura * cmZ));
        double Lungo(Vettore3D asse) => momento.X * asse.X + momento.Y * asse.Y + momento.Z * asse.Z;
        return new Vettore3D(Lungo(terna.AsseX), Lungo(terna.AsseY), Lungo(terna.AsseZ));
    }
}

/// <summary>
/// Legge il file .polar che VSPAERO scrive accanto al modello.
/// </summary>
/// <remarks>
/// Formato verificato su OpenVSP 3.57.1 (prova sull'MDM, 8 dic 2026): due righe di titolo,
/// poi la riga di intestazione che comincia con "Beta" (Beta Mach AoA Re/1e6 CLo CLi CLtot
/// CDo CDi CDtot ... L/D E ... CMytot ...), poi una riga di numeri per caso.
/// Le colonne si cercano per nome, non per posizione: se una versione futura ne aggiunge,
/// la lettura non si sposta.
/// </remarks>
public static class LettorePolareVspAero
{
    #region Lettura dell'ultimo caso dal file .polar

    /// <summary>
    /// Legge l'ultimo caso del file.
    /// </summary>
    /// <remarks>
    /// Input: testo del file .polar. Output: coefficienti, oppure null se manca l'intestazione,
    /// una riga di dati o una delle colonne usate.
    /// </remarks>
    public static CoefficientiVspAero? Leggi(string testo)
    {
        string[] righe = testo.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        int indiceIntestazione = Array.FindIndex(righe, riga => riga.StartsWith("Beta ", StringComparison.Ordinal));
        if (indiceIntestazione < 0 || indiceIntestazione == righe.Length - 1)
            return null;

        string[] nomi = Campi(righe[indiceIntestazione]);
        string[] valori = Campi(righe[^1]);
        if (valori.Length != nomi.Length)
            return null;

        /* Nome della colonna -> valore. */
        Dictionary<string, double> colonne = [];
        for (int i = 0; i < nomi.Length; i++)
            if (double.TryParse(valori[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double valore))
                colonne[nomi[i]] = valore;

        string[] colonneNecessarie = ["AoA", "Mach", "CLtot", "CDo", "CDi", "CDtot", "L/D", "E", "CMytot"];
        if (colonneNecessarie.Any(nome => !colonne.ContainsKey(nome)))
            return null;

        return new CoefficientiVspAero(
            colonne["AoA"], colonne["Mach"], colonne["CLtot"], colonne["CDo"], colonne["CDi"],
            colonne["CDtot"], colonne["L/D"], colonne["E"], colonne["CMytot"],
            colonne.TryGetValue("CMxtot", out double cmX) ? cmX : null,
            colonne.TryGetValue("CMztot", out double cmZ) ? cmZ : null);
    }

    #endregion

    /// <summary>Divide una riga in campi separati da spazi (anche multipli).</summary>
    private static string[] Campi(string riga) => riga.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
