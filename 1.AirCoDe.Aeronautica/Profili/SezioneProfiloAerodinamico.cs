using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Profili;

/// <summary>
/// Applica a un profilo normalizzato le trasformazioni proprie di una sezione del velivolo.
/// </summary>
/// <remarks>
/// Input: corda, incidenza in radianti, posizione del centro di svergolamento e posizione locale della sezione.
/// Output: punti 2D trasformati della sezione, ottenuti dal profilo normalizzato senza modificare il profilo originale.
/// La classe mantiene separata la definizione del profilo dalla sua collocazione nel velivolo.
/// </remarks>
public sealed class SezioneProfiloAerodinamico
{
    #region Dati della sezione

    public SezioneProfiloAerodinamico(double corda, double incidenzaRadianti = 0.0, double posizioneCentroSvergolamento = 0.25, Punto2D? posizione = null)
    {
        if (corda <= CostantiNumeriche.TolleranzaGeometrica)
            throw new ArgumentOutOfRangeException(nameof(corda), "La corda della sezione deve essere positiva.");

        Corda = corda;
        IncidenzaRadianti = incidenzaRadianti;
        PosizioneCentroSvergolamento = posizioneCentroSvergolamento;
        Posizione = posizione ?? new Punto2D(0.0, 0.0);
    }

    public double Corda { get; }

    public double IncidenzaRadianti { get; }

    public double PosizioneCentroSvergolamento { get; }

    public Punto2D Posizione { get; }

    #endregion

    #region Trasformazione del profilo nella sezione

    public IReadOnlyList<Punto2D> TrasformaProfilo(ProfiloAerodinamico profilo)
    {
        return profilo.PuntiNormalizzati.Select(TrasformaPunto).ToList();
    }

    public Punto2D TrasformaPunto(Punto2D puntoNormalizzato)
    {
        double x = (puntoNormalizzato.X - PosizioneCentroSvergolamento) * Corda;
        double y = puntoNormalizzato.Y * Corda;

        double coseno = Math.Cos(IncidenzaRadianti);
        double seno = Math.Sin(IncidenzaRadianti);

        // Convenzione di volo: incidenza positiva = cabrata (bordo d'entrata in alto).
        // Nel piano del profilo x va dal bordo d'entrata al bordo d'uscita (verso coda) e y verso l'alto: con l'asse
        // di beccheggio verso la destra del pilota, cabrare e una rotazione ORARIA vista da +Z.
        double xRuotata = x * coseno + y * seno;
        double yRuotata = -x * seno + y * coseno;

        return new Punto2D(
            Posizione.X + PosizioneCentroSvergolamento * Corda + xRuotata,
            Posizione.Y + yRuotata);
    }

    #endregion
}
