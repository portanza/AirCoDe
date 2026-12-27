using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Moto dell'aria rispetto al suolo: vento, termica o raffica.
/// </summary>
/// <remarks>
/// VelocitaAssoluta: Vwind_ass, velocita dell'aria vista dal suolo [m/s], con le componenti in assi corpo.
/// Raffica: dice quale velocita resta fissa quando l'aria si muove.
///   Falso = aria in moto da tempo (vento costante, dentro una termica). Il velivolo e gia adattato: cambia la velocita rispetto al suolo.
///     Forze ed equilibrio non cambiano.
///   Vero = l'aria arriva di colpo (raffica, ingresso in una termica). Per inerzia nel primo istante restano la velocita rispetto al suolo
///     e l'assetto di prima, quando l'aria era ferma: le forze sono quelle del primo istante.
/// Con la raffica gli slider del vento e della corrente si seguono (<see cref="LegameVelocita"/>), e Wind Frame da la corrente vera, quella
/// della raffica. Se non si possono seguire, Wind Frame da il volo di prima.
/// </remarks>
public sealed record MotoAria(Vettore3D VelocitaAssoluta, bool Raffica)
{
    /// <summary>V0 in assi corpo [m/s], quando la tiene ferma <see cref="LegameVelocita"/>; null = con la raffica e quella del volo di Wind Frame, in aria ferma.</summary>
    public Vettore3D? Trascinamento { get; init; }

    #region Costruzione da intensita, direzione ed elevazione

    /// <summary>
    /// Vwind_ass in coordinate polari, un'intensita e due angoli, portata in assi corpo con l'assetto del velivolo.
    /// </summary>
    /// <remarks>
    /// Input: terna terra NED con le componenti nella terna di Rhino (<see cref="TerneVelivolo.Terra"/>: contiene rollio, beccheggio e
    /// imbardata); intensita, cioe modulo di Vwind_ass [m/s]; direzione DA CUI l'aria arriva [gradi], in senso orario dal nord (asse X terra), come
    /// nei bollettini; elevazione [gradi], altezza sull'orizzonte del punto da cui arriva: 0 = orizzontale, 90 = dall'alto, -90 = dal basso, una
    /// termica; raffica o no.
    /// Il passaggio da assi terra ad assi corpo e una rotazione: spostare l'origine non cambia le componenti di un vettore velocita.
    /// </remarks>
    public static MotoAria Da(TernaRiferimento terra, double intensita, double direzioneGradi, double elevazioneGradi, bool raffica)
    {
        (double seno, double coseno) = Math.SinCos(direzioneGradi * Math.PI / 180.0);
        (double alto, double orizzontale) = Math.SinCos(elevazioneGradi * Math.PI / 180.0);
        /* L'aria va dal punto da cui arriva verso il velivolo; l'asse Z della terra guarda in basso. */
        Vettore3D rhino = (terra.AsseX * (-orizzontale * coseno) + terra.AsseY * (-orizzontale * seno) + terra.AsseZ * alto) * intensita;
        return new MotoAria(TerneVelivolo.DaRhinoACorpo(rhino), raffica);
    }

    /// <summary>Vero se l'aria e ferma rispetto al suolo.</summary>
    public bool AriaFerma => VelocitaAssoluta.Modulo < 1e-6;

    #endregion

    #region Effetto sul volo

    /// <summary>
    /// Condizione di volo con cui calcolare le forze.
    /// </summary>
    /// <remarks>
    /// Input: volo di Wind Frame. Output: lo stesso volo se l'aria non arriva di colpo; con la raffica quello con V = V0 - Vwind_ass, che ricorda il
    /// volo di prima (<see cref="CondizioneVolo.PrimaDellaRaffica"/>). Non conta se gli slider hanno gia seguito: si parte da V0, esatta.
    /// Null se la raffica rovescia la corrente: l'aria arriverebbe da dietro.
    /// </remarks>
    public CondizioneVolo? Applica(CondizioneVolo volo)
    {
        if (!Raffica || volo.PrimaDellaRaffica is not null)
            return volo;
        CondizioneVolo prima = SenzaRaffica(volo);
        return AriaFerma ? prima
            : volo.ConVelocita((Trascinamento ?? volo.VelocitaCorpo) - VelocitaAssoluta) is { } dopo ? dopo with { PrimaDellaRaffica = prima } : null;
    }

    /// <summary>Il volo in aria ferma, prima che arrivi la raffica: quello di Wind Frame, se gli slider non la seguono.</summary>
    public CondizioneVolo SenzaRaffica(CondizioneVolo volo)
        => Raffica && Trascinamento is { } ferma && volo.ConVelocita(ferma) is { } prima ? prima : volo;

    #endregion
}

/// <summary>
/// Triangolo delle velocita: Vwind_rel = Vwind_ass - V0_wind.
/// </summary>
/// <remarks>
/// Componenti in assi corpo, [m/s].
///   Assoluta: Vwind_ass, velocita dell'aria vista dal suolo;
///   Trascinamento: V0_wind, velocita del baricentro vista dal suolo;
///   Relativa: Vwind_rel, velocita dell'aria vista dal velivolo. Con il segno cambiato e la V di Wind Frame, che guarda in avanti.
///   Basso: verticale verso il basso, versore; Nord: asse X della terna terra, versore.
/// </remarks>
public sealed record TriangoloVelocita(Vettore3D Assoluta, Vettore3D Trascinamento, Vettore3D Basso, Vettore3D Nord)
{
    #region Calcolo

    /// <summary>Triangolo di un volo nell'aria data.</summary>
    /// <remarks>
    /// Input: volo di adesso da Wind Frame, moto dell'aria, terna terra con le componenti nella terna di Rhino. Con il vento costante
    /// V0_wind si ricava dalle altre due; con la raffica e quella di prima, in aria ferma.
    /// </remarks>
    public static TriangoloVelocita Da(CondizioneVolo volo, MotoAria aria, TernaRiferimento terra)
        => new(aria.VelocitaAssoluta, aria.Raffica ? aria.Trascinamento ?? volo.VelocitaCorpo : volo.VelocitaCorpo + aria.VelocitaAssoluta,
            TerneVelivolo.DaRhinoACorpo(terra.AsseZ), TerneVelivolo.DaRhinoACorpo(terra.AsseX));

    /// <summary>Vwind_rel, velocita dell'aria vista dal velivolo.</summary>
    public Vettore3D Relativa => Assoluta - Trascinamento;

    #endregion

    #region Valori letti sul triangolo

    /// <summary>Velocita verticale rispetto al suolo [m/s], positiva in salita.</summary>
    public double Salita => -Trascinamento.Scalare(Basso);

    /// <summary>Velocita orizzontale rispetto al suolo [m/s].</summary>
    public double VelocitaSuolo => Orizzontale(Trascinamento).Modulo;

    /// <summary>Rotta: direzione della velocita al suolo, gradi da 0 a 360 in senso orario dal nord; null se il velivolo e fermo rispetto al suolo.</summary>
    public double? RottaGradi => Direzione(Trascinamento);

    /// <summary>Angolo fra la direzione di V nell'aria e la rotta [gradi], positivo se il vento porta a destra; null se una delle due manca. Non e la derapata.</summary>
    public double? DerivaGradi
        => Direzione(Relativa * -1.0) is double nellAria && RottaGradi is double alSuolo ? Math.IEEERemainder(alSuolo - nellAria, 360.0) : null;

    /// <summary>Efficienza rispetto al suolo, strada orizzontale su quota persa; null se il velivolo non scende.</summary>
    public double? EfficienzaSuolo => Salita < -1e-6 ? VelocitaSuolo / -Salita : null;

    /// <summary>Parte orizzontale di un vettore.</summary>
    private Vettore3D Orizzontale(Vettore3D vettore) => vettore - Basso * vettore.Scalare(Basso);

    /// <summary>Direzione orizzontale di un vettore, in senso orario dal nord [gradi, 0 - 360]; null se e verticale o nullo.</summary>
    private double? Direzione(Vettore3D vettore)
    {
        Vettore3D orizzontale = Orizzontale(vettore), est = Basso.Vettoriale(Nord);
        if (orizzontale.Modulo < 1e-6) return null;
        double gradi = Math.Atan2(orizzontale.Scalare(est), orizzontale.Scalare(Nord)) * 180.0 / Math.PI;
        return gradi < 0.0 ? gradi + 360.0 : gradi;
    }

    #endregion
}
