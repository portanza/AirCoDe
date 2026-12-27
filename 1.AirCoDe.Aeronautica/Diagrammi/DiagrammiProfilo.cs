using System.Globalization;
using AirCoDe.Aeronautica.Xfoil;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Diagrammi della polare di un profilo: cl-cd, cl-alfa, cm-alfa e transizione.
/// </summary>
/// <remarks>
/// Input: una o piu polari (Reynolds o profili diversi). Output: i quattro diagrammi, con una curva per polare e lo
/// stesso colore in tutti. Ogni punto porta con se tutti i suoi valori, da leggere col mouse.
/// </remarks>
public static class DiagrammiProfilo
{
    #region Colori, etichette e limiti di lettura

    private static readonly CultureInfo Formato = CultureInfo.InvariantCulture;

    private static readonly RuoloSerie[] Ruoli =
        [RuoloSerie.Principale, RuoloSerie.Secondaria, RuoloSerie.Terziaria, RuoloSerie.Quarta, RuoloSerie.Quinta, RuoloSerie.Sesta];

    /// <summary>Oltre questo numero di curve i punti notevoli si coprirebbero: restano nella sintesi.</summary>
    private const int CurveConPuntiNotevoli = 3;

    /// <summary>
    /// La polare cl-cd si guarda fino a tante volte il cd minimo: oltre c'e lo stallo, e la zona di volo diventerebbe una riga.
    /// </summary>
    private const double VolteCdMinimo = 4.0;

    #endregion

    #region Quali polari disegnare

    /// <summary>
    /// Sceglie le polari da disegnare quando i profili sono piu di uno: tutte insieme non si leggono.
    /// </summary>
    /// <remarks>
    /// Input: tutte le polari, nell'ordine dei profili; quale profilo mostrare, 1 = il primo, 0 = il confronto fra i profili.
    /// Output: le polari del profilo scelto, con il suo nome e il suo posto (per esempio "2 of 4"); nel confronto una polare per
    /// profilo e per Ncrit, al Reynolds di mezzo fra quelli calcolati. Un numero troppo grande mostra l'ultimo profilo.
    /// La scelta riguarda solo il disegno: chi usa le polari le riceve tutte.
    /// </remarks>
    public static (IReadOnlyList<PolareProfilo> Polari, string? Posto) Scegli(IReadOnlyList<PolareProfilo> polari, int mostrato)
    {
        string[] profili = [.. polari.Select(polare => polare.Nome).Distinct()];
        if (profili.Length < 2)
            return (polari, null);

        if (mostrato <= 0)
            return ([.. polari.GroupBy(polare => (polare.Nome, polare.Ncrit)).Select(gruppo =>
            {
                PolareProfilo[] ordinate = [.. gruppo.OrderBy(polare => polare.Reynolds)];
                return ordinate[ordinate.Length / 2];
            })], null);

        int scelto = Math.Min(mostrato, profili.Length);
        return ([.. polari.Where(polare => polare.Nome == profili[scelto - 1])], $"{scelto} of {profili.Length}");
    }

    #endregion

    #region I quattro diagrammi

    /// <summary>Costruisce i diagrammi; elenco vuoto senza polari.</summary>
    /// <remarks>Input: polari da disegnare; quale profilo e fra tutti (<see cref="Scegli"/>), per il titolo, oppure null.</remarks>
    public static IReadOnlyList<Diagramma> Costruisci(IReadOnlyList<PolareProfilo> polari, string? posto = null)
    {
        if (polari.Count == 0)
            return [];

        /* Con un profilo solo il nome sta nel titolo, altrimenti in ogni curva. */
        bool unProfilo = polari.Select(polare => polare.Nome).Distinct().Count() == 1;
        bool unNcrit = polari.Select(polare => polare.Ncrit).Distinct().Count() == 1;
        string Nome(PolareProfilo polare) => (unProfilo ? "" : polare.Nome + " ") + polare.EtichettaReynolds + (unNcrit ? "" : string.Format(Formato, " Ncrit {0:0.###}", polare.Ncrit));
        string intestazione = (unProfilo ? polari[0].Nome : "Airfoils") + (posto is null ? "" : $" ({posto})");
        bool conNotevoli = polari.Count <= CurveConPuntiNotevoli;

        PuntoNotevoleDiagramma[] Notevoli(string titolo, Func<PolareProfilo, PuntoPolareProfilo> scelta, Func<PuntoPolareProfilo, (double X, double Y)> assi) =>
            conNotevoli ? [.. polari.Select(polare => new PuntoNotevoleDiagramma($"{titolo} {Nome(polare)}", ComePunto(polare, scelta(polare), assi)))] : [];

        Diagramma Grafico(string titolo, string asseX, string asseY, Func<PuntoPolareProfilo, (double X, double Y)> assi, IReadOnlyList<PuntoNotevoleDiagramma> notevoli) =>
            new($"{intestazione}: {titolo}", asseX, asseY, false,
                [.. polari.Select((polare, i) => new SerieDiagramma(Nome(polare), Ruoli[i % Ruoli.Length], [.. polare.Punti.Select(punto => ComePunto(polare, punto, assi))]))],
                notevoli, null, null);

        return
        [
            PolareClCd(polari, Nome, intestazione, Notevoli("L/D max", polare => polare.EfficienzaMassima, punto => (punto.Cd, punto.Cl))),
            Grafico("lift", "Alpha [deg]", "cl", punto => (punto.AlfaGradi, punto.Cl), Notevoli("cl max", polare => polare.ClMassimo, punto => (punto.AlfaGradi, punto.Cl))),
            Grafico("moment", "Alpha [deg]", "cm c/4", punto => (punto.AlfaGradi, punto.Cm), []),
            Transizione(polari, Nome, intestazione),
        ];
    }

    /// <summary>cl in funzione di cd, con lo stallo (cd oltre <see cref="VolteCdMinimo"/> volte il minimo) in grigio.</summary>
    private static Diagramma PolareClCd(IReadOnlyList<PolareProfilo> polari, Func<PolareProfilo, string> nome, string intestazione, IReadOnlyList<PuntoNotevoleDiagramma> notevoli)
    {
        double limite = VolteCdMinimo * polari.Max(polare => polare.CdMinimo.Cd);
        List<SerieDiagramma> serie = [], stallo = [];
        for (int i = 0; i < polari.Count; i++)
        {
            PolareProfilo polare = polari[i];
            PuntoDiagramma[] punti = [.. polare.Punti.Select(punto => ComePunto(polare, punto, valori => (valori.Cd, valori.Cl)))];

            /* Il tratto leggibile e quello continuo attorno al cd minimo. */
            int minimo = Enumerable.Range(0, punti.Length).MinBy(j => punti[j].X), primo = minimo, ultimo = minimo;
            while (primo > 0 && punti[primo - 1].X <= limite) primo--;
            while (ultimo < punti.Length - 1 && punti[ultimo + 1].X <= limite) ultimo++;

            serie.Add(new SerieDiagramma(nome(polare), Ruoli[i % Ruoli.Length], punti[primo..(ultimo + 1)]));
            if (primo > 0) stallo.Add(new SerieDiagramma("Stall", RuoloSerie.FuoriCampo, punti[..(primo + 1)]));
            if (ultimo < punti.Length - 1) stallo.Add(new SerieDiagramma("Stall", RuoloSerie.FuoriCampo, punti[ultimo..]));
        }
        return new Diagramma($"{intestazione}: polar", "cd", "cl", false, [.. serie, .. stallo], notevoli, null, null);
    }

    /// <summary>Punto in cui lo strato limite diventa turbolento: linea piena sul dorso, tratteggio sul ventre.</summary>
    private static Diagramma Transizione(IReadOnlyList<PolareProfilo> polari, Func<PolareProfilo, string> nome, string intestazione) =>
        new($"{intestazione}: transition", "x/c", "cl", false,
            [
                .. polari.Select((polare, i) => new SerieDiagramma($"{nome(polare)} upper", Ruoli[i % Ruoli.Length],
                    [.. polare.Punti.Select(punto => ComePunto(polare, punto, valori => (valori.TransizioneDorso, valori.Cl)))])),
                .. polari.Select((polare, i) => new SerieDiagramma($"{nome(polare)} lower", Ruoli[i % Ruoli.Length],
                    [.. polare.Punti.Select(punto => ComePunto(polare, punto, valori => (valori.TransizioneVentre, valori.Cl)))], Tratteggiata: true)),
            ], [], null, null);

    #endregion

    /// <summary>Punto del diagramma con tutti i valori del punto di polare.</summary>
    private static PuntoDiagramma ComePunto(PolareProfilo polare, PuntoPolareProfilo punto, Func<PuntoPolareProfilo, (double X, double Y)> assi)
    {
        (double x, double y) = assi(punto);
        return new PuntoDiagramma(x, y, string.Format(Formato,
            "{0}, {1}, Ncrit {9:0.###}\nAlpha = {2:0.00} deg\ncl = {3:0.000}   cd = {4:0.00000}\ncl/cd = {5:0.0}   cm = {6:0.0000}\nTransition x/c: upper {7:0.00}, lower {8:0.00}",
            polare.Nome, polare.EtichettaReynolds, punto.AlfaGradi, punto.Cl, punto.Cd, punto.Efficienza, punto.Cm, punto.TransizioneDorso, punto.TransizioneVentre, polare.Ncrit));
    }
}
