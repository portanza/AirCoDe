using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Aerodinamica;

/// <summary>
/// Punto dell'ala a una data stazione in apertura: fuoco della sezione (c/4) e corda.
/// </summary>
/// <remarks>Terna OpenVSP, metri. Prodotto da <see cref="CaricoApertura.Stazione"/>.</remarks>
public readonly record struct StazioneAla(Punto3D QuartoCorda, double Corda);

/// <summary>
/// Calcoli sul carico in apertura: dove sta una striscia sull'ala, il carico ellittico di
/// confronto, il CL ottenuto integrando il carico.
/// </summary>
/// <remarks>
/// Il carico di una sezione si rappresenta come cl c (portanza per unita di apertura divisa
/// per la pressione dinamica, L' = q cl c). E la grandezza che si integra in apertura:
///   CL S = integrale di cl c dy   (Raymer cap. 12; Anderson, Fundamentals of Aerodynamics cap. 5).
/// </remarks>
public static class CaricoApertura
{
    #region Fuoco, corda e diedro alla stazione

    /// <summary>
    /// Fuoco (c/4) e corda dell'ala alla coordinata Y indicata.
    /// </summary>
    /// <remarks>
    /// Input: sezioni della semiala destra (<see cref="CalcolatoreSezioniAla"/>, terna OpenVSP),
    /// coordinata Y della stazione (negativa = semiala sinistra, specchiata).
    /// Output: punto a c/4 e corda, interpolati linearmente fra le due sezioni che
    /// racchiudono |Y|. L'interpolazione e esatta: ogni tratto e una superficie rigata, quindi
    /// i punti a c/4 stanno su un segmento e la corda varia linearmente con Y.
    /// Fuori dall'ala si usa la sezione piu vicina.
    /// </remarks>
    public static StazioneAla Stazione(IReadOnlyList<SezioneAla> sezioni, double y)
    {
        double ySemiala = Math.Abs(y);

        int ultimo = sezioni.Count - 2;
        int tratto = 0;
        while (tratto < ultimo && ySemiala > sezioni[tratto + 1].BordoEntrata.Y)
            tratto++;

        SezioneAla interna = sezioni[tratto];
        SezioneAla esterna = sezioni[tratto + 1];

        double larghezza = esterna.BordoEntrata.Y - interna.BordoEntrata.Y;
        double frazione = larghezza > CostantiNumeriche.TolleranzaGeometrica
            ? Math.Clamp((ySemiala - interna.BordoEntrata.Y) / larghezza, 0.0, 1.0)
            : 0.0;

        Punto3D fuocoInterno = interna.BordoEntrata.Trasla(interna.DirezioneCorda, 0.25 * interna.Corda);
        Punto3D fuocoEsterno = esterna.BordoEntrata.Trasla(esterna.DirezioneCorda, 0.25 * esterna.Corda);

        Punto3D fuoco = new(
            fuocoInterno.X + frazione * (fuocoEsterno.X - fuocoInterno.X),
            fuocoInterno.Y + frazione * (fuocoEsterno.Y - fuocoInterno.Y),
            fuocoInterno.Z + frazione * (fuocoEsterno.Z - fuocoInterno.Z));

        /* Semiala sinistra: specchio rispetto al piano XZ. */
        if (y < 0.0)
            fuoco = fuoco with { Y = -fuoco.Y };

        double corda = interna.Corda + frazione * (esterna.Corda - interna.Corda);
        return new StazioneAla(fuoco, corda);
    }

    /// <summary>
    /// Coseno del diedro alla coordinata Y: larghezza in pianta diviso larghezza lungo l'apertura.
    /// </summary>
    /// <remarks>Input: sezioni della semiala destra, Y (negativa = semiala sinistra). Output: 1 senza diedro.</remarks>
    public static double CosenoDiedro(IReadOnlyList<SezioneAla> sezioni, double y)
    {
        int tratto = 0;
        while (tratto < sezioni.Count - 2 && Math.Abs(y) > sezioni[tratto + 1].BordoEntrata.Y)
            tratto++;

        /* A c/4, come Stazione: il twist sposta poco il punto e non si scambia per diedro. */
        Punto3D interno = sezioni[tratto].BordoEntrata.Trasla(sezioni[tratto].DirezioneCorda, 0.25 * sezioni[tratto].Corda);
        Punto3D esterno = sezioni[tratto + 1].BordoEntrata.Trasla(sezioni[tratto + 1].DirezioneCorda, 0.25 * sezioni[tratto + 1].Corda);
        double larghezzaPianta = esterno.Y - interno.Y, lunghezza = Math.Sqrt(larghezzaPianta * larghezzaPianta + (esterno.Z - interno.Z) * (esterno.Z - interno.Z));
        return lunghezza > CostantiNumeriche.TolleranzaGeometrica && larghezzaPianta > 0.0 ? larghezzaPianta / lunghezza : 1.0;
    }

    #endregion

    #region Carico ellittico di confronto

    /// <summary>
    /// Carico cl c della distribuzione ellittica con lo stesso CL, alla coordinata Y.
    /// </summary>
    /// <remarks>
    /// Input: Y (dal piano di simmetria), superficie S e apertura b dell'ala intera, CL.
    /// Output: cl c(y) = (4 S CL / (pi b)) sqrt(1 - (2y/b)^2); zero fuori dall'apertura.
    /// La costante viene da CL S = integrale di cl c dy: l'integrale dell'ellisse
    /// sqrt(1 - (2y/b)^2) fra -b/2 e b/2 vale pi b / 4. E la distribuzione di minima
    /// resistenza indotta (Prandtl), il riferimento con cui si giudica quella calcolata.
    /// </remarks>
    public static double CaricoEllittico(double y, double superficie, double apertura, double coefficientePortanza)
    {
        double rapporto = 2.0 * y / apertura;
        if (Math.Abs(rapporto) >= 1.0)
            return 0.0;

        return 4.0 * superficie * coefficientePortanza / (Math.PI * apertura) * Math.Sqrt(1.0 - rapporto * rapporto);
    }

    #endregion

    #region CL per integrazione del carico

    /// <summary>
    /// CL ottenuto sommando il carico cl c delle strisce: controllo di coerenza con CLtot.
    /// </summary>
    /// <remarks>
    /// Input: coppie (Y del centro della striscia, cl c), Y della radice (bordo interno della
    /// prima striscia), superficie S. Output: (1/S) somma di cl c * larghezza della striscia.
    /// Le strisce di VSPAERO sono contigue e Y e il loro centro: partendo dalla radice, il
    /// bordo esterno di ogni striscia e il simmetrico del bordo interno rispetto al centro,
    /// b_k = 2 Y_k - b_(k-1). Cosi la larghezza si ricava senza leggerla.
    /// Verificato sull'MDM (8 dic 2026, 5 strisce per semiala): somma 0.19264 = CLtot 0.19264.
    /// La regola dei trapezi con carico nullo all'estremita dava 0.1862 (-3%).
    /// </remarks>
    public static double CoefficienteIntegrato(IReadOnlyList<(double Y, double Carico)> carichi, double yRadice, double superficie)
    {
        double somma = 0.0;

        /* Le due semiali separatamente, dalla radice verso l'estremita. */
        foreach (IGrouping<bool, (double Y, double Carico)> semiala in carichi.GroupBy(striscia => striscia.Y >= 0.0))
        {
            double bordoInterno = yRadice;
            foreach ((double Y, double Carico) striscia in semiala.OrderBy(striscia => Math.Abs(striscia.Y)))
            {
                double larghezza = 2.0 * (Math.Abs(striscia.Y) - bordoInterno);
                somma += striscia.Carico * larghezza;
                bordoInterno += larghezza;
            }
        }

        return somma / superficie;
    }

    #endregion

    #region Centro di pressione

    /// <summary>
    /// Ascissa del centro di pressione dell'ala, dal momento di beccheggio.
    /// </summary>
    /// <remarks>
    /// Input: X del punto di riferimento dei momenti, Cm attorno a quel punto, CL, corda di
    /// riferimento del Cm (cref di VSPAERO). Output: X del centro di pressione, stessa terna
    /// (OpenVSP: X verso coda).
    /// Una portanza L applicata in x_cp, dietro al riferimento, da un momento picchiante:
    /// M = -L (x_cp - x_ref), cioe Cm cref = -CL (x_cp - x_ref), da cui
    ///   x_cp = x_ref - Cm cref / CL.
    /// Ipotesi: si trascura il contributo della resistenza al momento (alfa piccolo, D << L).
    /// Con CL vicino a zero il centro di pressione va all'infinito: si restituisce null.
    /// Verifica MDM (profilo simmetrico, 8 dic 2026): Cm -0.0619, CL 0.193, cref 0.9515 ->
    /// x_cp = 0.306 m, vicino al quarto della MAC come atteso per un profilo simmetrico.
    /// </remarks>
    public static double? AscissaCentroPressione(double xRiferimento, double cm, double coefficientePortanza, double cordaRiferimento)
    {
        if (Math.Abs(coefficientePortanza) < 1e-4)
            return null;

        return xRiferimento - cm * cordaRiferimento / coefficientePortanza;
    }

    /// <summary>
    /// Posizione in apertura del centro di pressione della semiala destra (baricentro del carico).
    /// </summary>
    /// <remarks>
    /// Input: coppie (Y, cl c) delle strisce, Y della radice. Output: Y del baricentro del
    /// carico della semiala destra, oppure null se il carico e nullo. Stesse larghezze delle
    /// strisce di <see cref="CoefficienteIntegrato"/>. Per un carico ellittico vale
    /// 4 (b/2) / (3 pi) = 0.424 (b/2): e il braccio del momento flettente alla radice.
    /// </remarks>
    public static double? AperturaCentroPressione(IReadOnlyList<(double Y, double Carico)> carichi, double yRadice)
    {
        double forza = 0.0;
        double momento = 0.0;
        double bordoInterno = yRadice;

        foreach ((double Y, double Carico) striscia in carichi.Where(striscia => striscia.Y > 0.0).OrderBy(striscia => striscia.Y))
        {
            double larghezza = 2.0 * (striscia.Y - bordoInterno);
            forza += striscia.Carico * larghezza;
            momento += striscia.Carico * larghezza * striscia.Y;
            bordoInterno += larghezza;
        }

        return Math.Abs(forza) > CostantiNumeriche.TolleranzaGeometrica ? momento / forza : null;
    }

    #endregion
}
