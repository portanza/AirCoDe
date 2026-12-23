using AirCoDe.Aeronautica.Aerodinamica;

namespace AirCoDe.Prove;

/// <summary>
/// Traduzione in C# della funzione aero() degli appunti R19 (cella 1 del notebook): modello
/// longitudinale ridotto di ala e coda dell'aliante MDM-01, usato come SORGENTE dei dati.
/// </summary>
/// <remarks>
/// Input: geometria con i default degli appunti (S 12.34 m2, b 14 m, SH 1.873 m2, bH 3.16 m,
/// lh 4 m, cg 0.05 m, iw = ih = 0, e 0.85, cd0 0.014, a0 0.1097 /grado, alpha0 -3.15 gradi,
/// zW = zH = 0); alfa_B e delta_e in gradi.
/// Output: CL, CD (assi vento) e Cm al baricentro, adimensionali con q S e cref = S/b, come
/// d['CL'], d['CD'], d['Cm'] di aero(). Riga per riga lo stesso calcolo, stesso ordine:
///   AR = b^2/S, aw = wing_slope(S, b, a0), ah = wing_slope(SH, bH) (con a0 di default!)
///   cw = aw (alfa + iw - alpha0), ai = deg(cw / (pi AR)), eps = 2 ai
///   ch = ah (alfa + ih - eps + 0.55 de)
///   dh = 0.008 + ch^2 / (pi ARh e),  dw = cd0 + cw^2 / (pi AR e)
///   FW_W = [dw, 0, cw],  FH_H = 0.9 SH/S [dh, 0, ch],  FH_W = Ry(eps) FH_H
///   FW_B = Ry(-alfa) FW_W,  FH_B = Ry(-alfa) FH_W,  F_W = FW_W + FH_W
///   M = [0, -0.06 mac, 0] + rw x FW_B + rh x FH_B,  rw = [-cg, 0, zW],  rh = [lh - cg, 0, zH]
///   CL = F_W.z,  CD = F_W.x,  Cm = M.y / mac,  mac = S/b
/// Ry(a) e la rotazione attorno a y di a gradi (scipy Rotation.from_rotvec([0, rad(a), 0])):
///   Ry(a) [x, 0, z] = [x cos a + z sin a, 0, -x sin a + z cos a].
/// Nomi nel codice: aw, ah = pendenzaAla, pendenzaCoda; cw, ch = portanzaAla, portanzaCoda; dw, dh = resistenzaAla,
/// resistenzaCoda; ai = incidenzaIndotta; eps = deflusso; FW_W, FW_B = forzaAlaVento, forzaAlaCorpo;
/// FH_H, FH_W, FH_B = forzaCodaPropria, forzaCodaVento, forzaCodaCorpo; mac = cordaMedia.
/// Il modello e definito per ogni alfa: <see cref="CoefficientiAerodinamici.NelCampo"/> e sempre vero.
/// </remarks>
public sealed record ModelloAppuntiR19(
    double S = 12.34, double B = 14.0, double SH = 1.873, double BH = 3.16, double Lh = 4.0, double Cg = 0.05,
    double Iw = 0.0, double Ih = 0.0, double E = 0.85, double Cd0 = 0.014, double A0 = 0.1097, double Alpha0 = -3.15,
    double ZW = 0.0, double ZH = 0.0) : IModelloAerodinamico
{
    #region Superficie e corda di riferimento degli appunti

    /// <summary>Superficie di riferimento: quella dell'ala, S.</summary>
    public double SuperficieRiferimento => S;

    /// <summary>Corda di riferimento degli appunti: mac = S/b (non la MAC del trapezio).</summary>
    public double CordaRiferimento => S / B;

    #endregion

    #region Coefficienti di ala e coda, come aero()

    /// <summary>wing_slope(S, b, a0) degli appunti: a0 / (1 + deg(a0) / AR), pendenze per grado.</summary>
    public static double PendenzaAla(double superficie, double apertura, double pendenzaProfilo = 0.1097)
        => pendenzaProfilo / (1.0 + pendenzaProfilo * 180.0 / Math.PI / (Math.PI * apertura * apertura / superficie));

    /// <summary>Coefficienti di aero(alfa, de) con la geometria del record.</summary>
    public CoefficientiAerodinamici Coefficienti(double alfaGradi, double deflessioneGradi)
    {
        double allungamento = B * B / S;
        double pendenzaAla = PendenzaAla(S, B, A0);
        double pendenzaCoda = PendenzaAla(SH, BH);
        double alfaAla = alfaGradi + Iw;
        double portanzaAla = pendenzaAla * (alfaAla - Alpha0);
        double incidenzaIndotta = portanzaAla / (Math.PI * allungamento) * 180.0 / Math.PI;
        double deflusso = 2.0 * incidenzaIndotta;
        double alfaCoda = alfaGradi + Ih - deflusso;
        double portanzaCoda = pendenzaCoda * (alfaCoda + 0.55 * deflessioneGradi);
        double resistenzaCoda = 0.008 + portanzaCoda * portanzaCoda / (Math.PI * (BH * BH / SH) * E);
        double resistenzaAla = Cd0 + portanzaAla * portanzaAla / (Math.PI * allungamento * E);

        (double X, double Z) forzaAlaVento = (resistenzaAla, portanzaAla);
        double fattoreCoda = 0.9 * SH / S;
        (double X, double Z) forzaCodaPropria = (fattoreCoda * resistenzaCoda, fattoreCoda * portanzaCoda);
        (double X, double Z) forzaCodaVento = RuotaAttornoY(deflusso, forzaCodaPropria);
        (double X, double Z) forzaAlaCorpo = RuotaAttornoY(-alfaGradi, forzaAlaVento);
        (double X, double Z) forzaCodaCorpo = RuotaAttornoY(-alfaGradi, forzaCodaVento);

        double cl = forzaAlaVento.Z + forzaCodaVento.Z;
        double cd = forzaAlaVento.X + forzaCodaVento.X;

        /* Componente y di r x F con r = (rx, 0, rz), F = (Fx, 0, Fz): rz Fx - rx Fz. */
        static double MomentoY(double braccioX, double braccioZ, (double X, double Z) forza) => braccioZ * forza.X - braccioX * forza.Z;
        double cordaMedia = S / B;
        double momento = -0.06 * cordaMedia + MomentoY(-Cg, ZW, forzaAlaCorpo) + MomentoY(Lh - Cg, ZH, forzaCodaCorpo);

        return new CoefficientiAerodinamici(cl, cd, momento / cordaMedia, true);
    }

    /// <summary>Ry(a) applicata a un vettore del piano xz, a in gradi.</summary>
    private static (double X, double Z) RuotaAttornoY(double gradi, (double X, double Z) vettore)
    {
        double radianti = gradi * Math.PI / 180.0;
        double coseno = Math.Cos(radianti), seno = Math.Sin(radianti);
        return (coseno * vettore.X + seno * vettore.Z, -seno * vettore.X + coseno * vettore.Z);
    }

    #endregion

    #region Atmosfera e gravita degli appunti

    /// <summary>
    /// isa(h) degli appunti, identica: g = 9.81, R = 287.05.
    /// </summary>
    /// <remarks>Output: (T [K], p [Pa], rho [kg/m3], mu [Pa s]).</remarks>
    public static (double T, double P, double Rho, double Mu) IsaAppunti(double quota)
    {
        double temperatura = 288.15 - 0.0065 * quota;
        double pressione = 101325.0 * Math.Pow(temperatura / 288.15, GravitaAppunti / (287.05 * 0.0065));
        double rho = pressione / (287.05 * temperatura);
        double mu = 1.458e-6 * Math.Pow(temperatura, 1.5) / (temperatura + 110.4);
        return (temperatura, pressione, rho, mu);
    }

    /// <summary>G degli appunti [m/s2].</summary>
    public const double GravitaAppunti = 9.81;

    #endregion
}
