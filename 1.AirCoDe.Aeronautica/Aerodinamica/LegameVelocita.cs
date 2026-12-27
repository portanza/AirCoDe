using System.Globalization;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>Vwind_ass come si scrive negli slider: intensita [m/s], direzione ed elevazione DA CUI arriva [gradi].</summary>
public readonly record struct VentoPolare(double Intensita, double DirezioneGradi, double ElevazioneGradi)
{
    /// <summary>
    /// Il contrario di <see cref="MotoAria.Da"/>: intensita e angoli di un vettore in assi corpo.
    /// </summary>
    /// <remarks>
    /// Input: Vwind_ass in assi corpo, terna terra, valori di prima. Dove un angolo non e definito, cioe in aria ferma o con il vento
    /// verticale, resta quello di prima: lo slider non salta.
    /// </remarks>
    public static VentoPolare Da(Vettore3D assoluta, TernaRiferimento terra, VentoPolare prima)
    {
        double intensita = assoluta.Modulo;
        if (intensita < 1e-6)
            return prima with { Intensita = 0.0 };
        Vettore3D rhino = TerneVelivolo.DaCorpoARhino(assoluta);
        double nord = -rhino.Scalare(terra.AsseX), est = -rhino.Scalare(terra.AsseY), alto = rhino.Scalare(terra.AsseZ);
        double orizzontale = Math.Sqrt(nord * nord + est * est), direzione = Math.Atan2(est, nord) * 180.0 / Math.PI;
        /* Vicino al nord l'arrotondamento darebbe -0 o 360: si scrive 0. */
        if (direzione < -1e-9) direzione += 360.0;
        return new VentoPolare(intensita, orizzontale < 1e-6 * intensita ? prima.DirezioneGradi : Math.Max(0.0, direzione), Math.Atan2(alto, orizzontale) * 180.0 / Math.PI);
    }
}

/// <summary>La corrente come si scrive negli slider di Wind Frame: incidenza e derapata [gradi], Vinf [m/s].</summary>
public readonly record struct CorrentePolare(double IncidenzaGradi, double DerapataGradi, double Vinf)
{
    /// <summary>Incidenza, derapata e Vinf di una condizione di volo.</summary>
    public static CorrentePolare Da(CondizioneVolo volo) => new(volo.IncidenzaGradi, volo.DerapataGradi, volo.Corrente.Vinf);
}

/// <summary>Quali slider devono seguire quelli mossi dall'utente.</summary>
public enum DaSpostare
{
    /// <summary>Nessuno: tutto e gia d'accordo.</summary>
    Niente,
    /// <summary>Incidenza, derapata e Vinf: e cambiato il vento assoluto.</summary>
    Corrente,
    /// <summary>Intensita, direzione ed elevazione del vento assoluto: e cambiata la corrente.</summary>
    Vento,
    /// <summary>Nessuno: con questi valori l'aria arriverebbe da dietro.</summary>
    Impossibile,
}

/// <summary>
/// Le tre velocita legate fra loro: Vwind_rel = Vwind_ass - V0, con V0 ferma.
/// </summary>
/// <remarks>
/// Trascinamento: V0, velocita del baricentro rispetto al suolo; Assoluta: Vwind_ass. Tutte e due in assi corpo [m/s], esatte.
/// Vento, Corrente e gli angoli di assetto sono i valori letti l'ultima volta: dal confronto si capisce che cosa ha mosso l'utente.
/// Si muove il vento o l'assetto: segue la corrente. Si muove la corrente: segue il vento. Si muove tutto insieme: e un volo nuovo, e la
/// raffica lo investe da capo. Le velocita esatte si tengono a parte perche gli slider arrotondano: ricavandole ogni volta da quelli, V0 scivolerebbe via.
/// </remarks>
public sealed record LegameVelocita(Vettore3D Trascinamento, Vettore3D Assoluta, VentoPolare Vento, CorrentePolare Corrente, double RollioGradi, double BeccheggioGradi, double ImbardataGradi)
{
    #region Chi si muove e chi segue

    /// <summary>
    /// Stato nuovo e slider da spostare, dai valori letti adesso.
    /// </summary>
    /// <remarks>
    /// Input: stato di prima, null quando la raffica arriva; vento e volo letti; angoli di assetto [gradi] e terna terra che ne viene.
    /// All'arrivo della raffica il volo letto e quello in aria ferma: la sua velocita diventa V0. Output: nello stato nuovo Vento e Corrente
    /// sono i valori che gli slider devono avere, ancora da arrotondare. Se l'aria arriverebbe da dietro la corrente resta quella di prima, ma il
    /// vento letto si ricorda: chi poi muove la corrente non deve sembrare aver mosso tutto. Null se cosi non puo cominciare un volo nuovo.
    /// </remarks>
    public static (LegameVelocita? Stato, DaSpostare Seguono) Segui(LegameVelocita? prima, VentoPolare vento, CondizioneVolo volo,
        double rollioGradi, double beccheggioGradi, double imbardataGradi, TernaRiferimento terra)
    {
        CorrentePolare corrente = CorrentePolare.Da(volo);
        bool cambiaTerra = prima is not null && (Diversi(prima.Vento.Intensita, vento.Intensita)
            || AngoliDiversi(prima.Vento.DirezioneGradi, vento.DirezioneGradi) || AngoliDiversi(prima.Vento.ElevazioneGradi, vento.ElevazioneGradi)
            || AngoliDiversi(prima.RollioGradi, rollioGradi) || AngoliDiversi(prima.BeccheggioGradi, beccheggioGradi) || AngoliDiversi(prima.ImbardataGradi, imbardataGradi));
        bool cambiaCorrente = prima is not null && prima.CambiaCorrente(corrente);

        if (prima is not null && !cambiaTerra)
        {
            if (!cambiaCorrente)
                return (prima, DaSpostare.Niente);
            Vettore3D seguita = prima.Trascinamento - volo.VelocitaCorpo;
            return (prima with { Assoluta = seguita, Vento = VentoPolare.Da(seguita, terra, prima.Vento), Corrente = corrente }, DaSpostare.Vento);
        }

        LegameVelocita? stesso = cambiaCorrente ? null : prima;
        Vettore3D trascinamento = stesso?.Trascinamento ?? volo.VelocitaCorpo;
        Vettore3D assoluta = MotoAria.Da(terra, vento.Intensita, vento.DirezioneGradi, vento.ElevazioneGradi, true).VelocitaAssoluta;
        LegameVelocita nuovo = new(trascinamento, assoluta, vento, corrente, rollioGradi, beccheggioGradi, imbardataGradi);
        return volo.ConVelocita(trascinamento - assoluta) is { } dopo
            ? (nuovo with { Corrente = CorrentePolare.Da(dopo) }, DaSpostare.Corrente)
            : (stesso is null ? null : nuovo, DaSpostare.Impossibile);
    }

    /// <summary>Vero se Alpha, Beta o Vinf letti adesso non sono quelli che gli slider avevano: li ha mossi l'utente.</summary>
    public bool CambiaCorrente(CorrentePolare letta) => AngoliDiversi(Corrente.IncidenzaGradi, letta.IncidenzaGradi)
        || AngoliDiversi(Corrente.DerapataGradi, letta.DerapataGradi) || Diversi(Corrente.Vinf, letta.Vinf);

    /// <summary>Vero se due valori non sono lo stesso, a meno dell'errore dei conti: molto meno di un passo di slider.</summary>
    public static bool Diversi(double uno, double altro) => !(Math.Abs(uno - altro) <= 1e-6);

    /// <summary>Lo stesso per due angoli in gradi: 0 e 360 sono uguali.</summary>
    public static bool AngoliDiversi(double uno, double altro) => Diversi(Math.IEEERemainder(uno - altro, 360.0), 0.0);

    #endregion

    #region Salvataggio nel file

    /// <summary>Lo stato in una riga di testo, da salvare nel file con tutte le cifre.</summary>
    public string Testo() => string.Join(" ", new[]
    {
        Trascinamento.X, Trascinamento.Y, Trascinamento.Z, Assoluta.X, Assoluta.Y, Assoluta.Z, Vento.Intensita, Vento.DirezioneGradi, Vento.ElevazioneGradi,
        Corrente.IncidenzaGradi, Corrente.DerapataGradi, Corrente.Vinf, RollioGradi, BeccheggioGradi, ImbardataGradi,
    }.Select(valore => valore.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>Legge una riga scritta da <see cref="Testo"/>; null se e vuota o rovinata.</summary>
    public static LegameVelocita? DaTesto(string? testo)
    {
        string[] pezzi = (testo ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        double[] v = [.. pezzi.Select(pezzo => double.TryParse(pezzo, NumberStyles.Float, CultureInfo.InvariantCulture, out double valore) ? valore : double.NaN)];
        return v.Length == 15 && v.All(double.IsFinite)
            ? new(new(v[0], v[1], v[2]), new(v[3], v[4], v[5]), new(v[6], v[7], v[8]), new(v[9], v[10], v[11]), v[12], v[13], v[14]) : null;
    }

    #endregion
}
