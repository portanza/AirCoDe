using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Riferimenti;

/// <summary>
/// Una terna di riferimento: tre versori ortonormali, destrorsi, espressi nella terna di Rhino.
/// </summary>
/// <remarks>
/// Input: nome e i tre versori. Output: valore immutabile.
/// Tutte le terne sono scritte con le componenti nella terna di Rhino (di costruzione),
/// cioe nello spazio in cui si disegna: cosi si mostrano senza altre conversioni.
/// </remarks>
public readonly record struct TernaRiferimento(string Nome, Vettore3D AsseX, Vettore3D AsseY, Vettore3D AsseZ);

/// <summary>
/// La terna di Rhino e le tre terne della meccanica del volo: terra, corpo, vento.
/// </summary>
/// <remarks>
/// Convenzioni (Etkin, "Dynamics of Flight"; Raymer cap. 16; ISO 1151 / LN 9300):
///
/// TERNA DI RHINO - quella in cui si disegna, scelta (Luca, dic 2026) perche le viste
///   standard di Rhino mostrino il velivolo: Right = vista laterale (muso a sinistra),
///   Top = pianta, Front = vista frontale (muso verso chi guarda). Quindi:
///   X verso la sinistra del pilota, Y verso coda, Z verso l'alto. Origine al datum.
///   I profili stanno nel piano YZ (vista Right), con il LE verso -Y.
///   Da OpenVSP (X coda, Y destra, Z su): X_rhino = -Y_vsp, Y_rhino = X_vsp, Z_rhino = Z_vsp.
///
/// TERNA CORPO (body) - solidale al velivolo, origine nel baricentro:
///   X in avanti, dove guarda il pilota; Y verso la destra del pilota; Z verso il basso.
///   Nella terna di Rhino: X_corpo = -Y_rhino, Y_corpo = -X_rhino, Z_corpo = -Z_rhino.
///   Incidenza, twist e beccheggio positivi cabrano (rotazione positiva attorno a Y corpo).
///
/// TERNA TERRA (earth, NED) - fissa al suolo, supposto piatto e fermo:
///   X verso nord, Y verso est, Z verso il basso (lungo la gravita).
///   Da terra a corpo con gli angoli di Eulero 3-2-1: imbardata psi attorno a Z, poi
///   beccheggio theta attorno al nuovo Y, poi rollio phi attorno al nuovo X.
///   Theta positivo = muso in alto, phi positivo = ala destra in basso, psi positivo =
///   muso verso destra.
///
/// TERNA VENTO (wind) - legata alla velocita relativa all'aria:
///   X lungo la velocita; Z nel piano di simmetria, verso il basso; Y completa la terna.
///   Da corpo a vento con l'incidenza alfa e la derapata beta. Alfa positivo = vento da
///   sotto il muso; beta positivo = vento da destra. Portanza lungo -Z vento, resistenza
///   lungo -X vento.
/// </remarks>
public static class TerneVelivolo
{
    #region Passaggio fra terna corpo e terna di Rhino

    /// <summary>
    /// Riscrive un vettore dato in assi corpo con le componenti della terna di Rhino.
    /// </summary>
    /// <remarks>
    /// Un vettore (x, y, z) in assi corpo vale x X_corpo + y Y_corpo + z Z_corpo, con
    /// X_corpo = (0, -1, 0), Y_corpo = (-1, 0, 0), Z_corpo = (0, 0, -1) in Rhino; quindi
    /// diventa (-y, -x, -z). Applicata due volte la formula restituisce il vettore di
    /// partenza, quindi la stessa vale anche da Rhino a corpo.
    /// </remarks>
    public static Vettore3D DaCorpoARhino(Vettore3D vettoreCorpo) => new(-vettoreCorpo.Y, -vettoreCorpo.X, -vettoreCorpo.Z);

    /// <summary>Riscrive un vettore dato nella terna di Rhino con le componenti in assi corpo.</summary>
    public static Vettore3D DaRhinoACorpo(Vettore3D vettoreRhino) => DaCorpoARhino(vettoreRhino);

    #endregion

    #region Passaggio fra terna OpenVSP e terna di Rhino

    /* OpenVSP: X verso coda, Y verso l'ala destra, Z in alto.
       Rhino:   X verso la sinistra del pilota, Y verso coda, Z in alto.
       Quindi X_rhino = -Y_vsp, Y_rhino = X_vsp, Z_rhino = Z_vsp (rotazione di 90 gradi
       attorno a Z, nessuno specchio: entrambe le terne sono destrorse). */

    /// <summary>Riscrive un vettore dato in terna OpenVSP con le componenti della terna di Rhino.</summary>
    public static Vettore3D DaVspARhino(Vettore3D vettoreVsp) => new(-vettoreVsp.Y, vettoreVsp.X, vettoreVsp.Z);

    /// <summary>Riscrive un punto dato in terna OpenVSP con le coordinate della terna di Rhino.</summary>
    public static Punto3D DaVspARhino(Punto3D puntoVsp) => new(-puntoVsp.Y, puntoVsp.X, puntoVsp.Z);

    /// <summary>Riscrive un punto dato nella terna di Rhino con le coordinate della terna OpenVSP.</summary>
    /// <remarks>E l'inversa di <see cref="DaVspARhino(Punto3D)"/>: X_vsp = Y_rhino, Y_vsp = -X_rhino.</remarks>
    public static Punto3D DaRhinoAVsp(Punto3D puntoRhino) => new(puntoRhino.Y, -puntoRhino.X, puntoRhino.Z);

    #endregion

    #region Terne di Rhino, corpo, terra e vento

    /// <summary>Terna di Rhino: nella terna di Rhino e l'identita.</summary>
    public static TernaRiferimento Rhino() => new(
        "Rhino",
        new Vettore3D(1.0, 0.0, 0.0),
        new Vettore3D(0.0, 1.0, 0.0),
        new Vettore3D(0.0, 0.0, 1.0));

    /// <summary>Terna corpo: X avanti, Y destra, Z in basso, con il datum della fusoliera orizzontale.</summary>
    public static TernaRiferimento Corpo() => Corpo(0.0);

    /// <summary>
    /// Terna corpo con il datum della fusoliera inclinato nel piano di simmetria.
    /// </summary>
    /// <remarks>
    /// Input: angolo del datum in radianti, positivo con il muso in su (cabrata), misurato
    /// rispetto all'asse Y di Rhino (asse fusoliera del disegno).
    /// Output: versori della terna corpo nella terna di Rhino.
    /// E una rotazione attorno a Y corpo (l'ala destra): X e Z ruotano nel piano di simmetria,
    /// Y non cambia. Con Z in basso, cabrare porta X verso -Z: X = (cos, 0, -sin), Z = (sin, 0, cos).
    /// </remarks>
    public static TernaRiferimento Corpo(double angoloDatumRadianti)
    {
        double coseno = Math.Cos(angoloDatumRadianti), seno = Math.Sin(angoloDatumRadianti);

        return DaAssiCorpo(
            "Body",
            new Vettore3D(coseno, 0.0, -seno),
            new Vettore3D(0.0, 1.0, 0.0),
            new Vettore3D(seno, 0.0, coseno));
    }

    /// <summary>
    /// Terna terra (NED), dato l'assetto del velivolo.
    /// </summary>
    /// <remarks>
    /// Input: rollio phi, beccheggio theta, imbardata psi, in radianti (Eulero 3-2-1).
    /// Output: versori nord, est e basso nella terna di Rhino.
    /// La matrice C da terra a corpo ha per righe gli assi corpo scritti in assi terra.
    /// Gli assi terra scritti in assi corpo sono le colonne di C (C e ortogonale:
    /// l'inversa e la trasposta); poi si passa da corpo a Rhino.
    /// </remarks>
    public static TernaRiferimento Terra(double rollioRadianti, double beccheggioRadianti, double imbardataRadianti)
    {
        double cosenoRollio = Math.Cos(rollioRadianti), senoRollio = Math.Sin(rollioRadianti);
        double cosenoBeccheggio = Math.Cos(beccheggioRadianti), senoBeccheggio = Math.Sin(beccheggioRadianti);
        double cosenoImbardata = Math.Cos(imbardataRadianti), senoImbardata = Math.Sin(imbardataRadianti);

        // Colonne della matrice C da terra a corpo: gli assi terra in assi corpo.
        Vettore3D nord = new(cosenoBeccheggio * cosenoImbardata, senoRollio * senoBeccheggio * cosenoImbardata - cosenoRollio * senoImbardata, cosenoRollio * senoBeccheggio * cosenoImbardata + senoRollio * senoImbardata);
        Vettore3D est = new(cosenoBeccheggio * senoImbardata, senoRollio * senoBeccheggio * senoImbardata + cosenoRollio * cosenoImbardata, cosenoRollio * senoBeccheggio * senoImbardata - senoRollio * cosenoImbardata);
        Vettore3D basso = new(-senoBeccheggio, senoRollio * cosenoBeccheggio, cosenoRollio * cosenoBeccheggio);

        return DaAssiCorpo("Earth", nord, est, basso);
    }

    /// <summary>
    /// Terna vento, date incidenza e derapata.
    /// </summary>
    /// <remarks>
    /// Input: incidenza alfa e derapata beta, in radianti.
    /// Output: versori della terna vento nella terna di Rhino.
    /// In assi corpo X vento e il versore della velocita: u = V cos(alfa) cos(beta),
    /// v = V sin(beta), w = V sin(alfa) cos(beta). Z vento sta nel piano di simmetria;
    /// Y vento = Z vento x X vento.
    /// </remarks>
    public static TernaRiferimento Vento(double incidenzaRadianti, double derapataRadianti)
    {
        double cosenoIncidenza = Math.Cos(incidenzaRadianti), senoIncidenza = Math.Sin(incidenzaRadianti);
        double cosenoDerapata = Math.Cos(derapataRadianti), senoDerapata = Math.Sin(derapataRadianti);

        Vettore3D asseX = new(cosenoIncidenza * cosenoDerapata, senoDerapata, senoIncidenza * cosenoDerapata);
        Vettore3D asseY = new(-cosenoIncidenza * senoDerapata, cosenoDerapata, -senoIncidenza * senoDerapata);
        Vettore3D asseZ = new(-senoIncidenza, 0.0, cosenoIncidenza);

        return DaAssiCorpo("Wind", asseX, asseY, asseZ);
    }

    #endregion

    #region Terna da versori scritti in assi corpo

    /// <summary>Costruisce una terna da versori scritti in assi corpo, riscrivendoli nella terna di Rhino.</summary>
    private static TernaRiferimento DaAssiCorpo(string nome, Vettore3D asseX, Vettore3D asseY, Vettore3D asseZ)
        => new(nome, DaCorpoARhino(asseX), DaCorpoARhino(asseY), DaCorpoARhino(asseZ));

    #endregion
}
