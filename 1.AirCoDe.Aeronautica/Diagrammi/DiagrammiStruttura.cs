using System.Globalization;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>
/// Diagrammi della struttura lungo l'ala: sollecitazioni, flussi di taglio, sfruttamento dei materiali.
/// </summary>
/// <remarks>Ascissa: distanza dalla radice [m]. Con due semiali una curva ciascuna: con gli alettoni deflessi non sono uguali.</remarks>
public static class DiagrammiStruttura
{
    private const string Ascissa = "distance from the root [m]";
    private static readonly RuoloSerie[] Ruoli = [RuoloSerie.Principale, RuoloSerie.Secondaria, RuoloSerie.Terziaria, RuoloSerie.Quarta, RuoloSerie.Quinta, RuoloSerie.Sesta];

    private static string Numero(double valore, string formato) => valore.ToString(formato, CultureInfo.InvariantCulture);

    #region Taglio, momento flettente e momento torcente

    /// <summary>T2, M1 e Mt lungo ogni semiala.</summary>
    public static IReadOnlyList<Diagramma> Sollecitazioni(SollecitazioniAla ala)
    {
        Diagramma Uno(string titolo, string asse, string sigla, string unita, Func<StazioneSollecitata, double> valore) => new(titolo, Ascissa, asse, false,
            [.. ala.Semiali.Select((semiala, i) => new SerieDiagramma(semiala.Nome, Ruoli[i],
                [.. semiala.Stazioni.Select(stazione => new PuntoDiagramma(stazione.Eta, valore(stazione), $"{semiala.Nome}\ny = {Numero(stazione.Eta, "0.00")} m\n{sigla} = {Numero(valore(stazione), "0")} {unita}"))]))],
            [], null, null);

        return
        [
            Uno("Shear T2", "T2 [N]", "T2", "N", stazione => stazione.T2),
            Uno("Bending moment M1", "M1 [N m]", "M1", "N m", stazione => stazione.M1),
            Uno("Torsion Mt about c/4 (+ nose up)", "Mt [N m]", "Mt", "N m", stazione => stazione.Mt),
        ];
    }

    #endregion

    #region Flussi di taglio e sfruttamento

    /// <summary>
    /// Flusso di taglio massimo e sfruttamento (tensione diviso resistenza) dei pezzi, il peggiore fra le due semiali.
    /// </summary>
    /// <remarks>Input: sezioni risolte per semiala. Lo sfruttamento e l'inverso della riserva: 1 = il pezzo cede.</remarks>
    public static IReadOnlyList<Diagramma> Flussi(IReadOnlyList<IReadOnlyList<SezioneRisolta>> semiali)
    {
        SezioneRisolta[] tutte = [.. semiali.SelectMany(semiala => semiala)];
        double[] distanze = [.. tutte.Select(sezione => Math.Round(sezione.Stazione.Eta, 6)).Distinct().Order()];
        IGrouping<double, SezioneRisolta>[] gruppi = [.. tutte.GroupBy(sezione => Math.Round(sezione.Stazione.Eta, 6)).OrderBy(gruppo => gruppo.Key)];

        SerieDiagramma Serie(string nome, int indice, string testo, string formato, Func<SezioneRisolta, double?> valore)
        {
            List<PuntoDiagramma> punti = [];
            foreach (IGrouping<double, SezioneRisolta> gruppo in gruppi)
                if (gruppo.Select(valore).Max() is double massimo)
                    punti.Add(new(gruppo.Key, massimo, $"{nome}\ny = {Numero(gruppo.Key, "0.00")} m\n{testo} = {Numero(massimo, formato)}"));
            return new(nome, Ruoli[indice % Ruoli.Length], punti, indice >= Ruoli.Length);
        }

        string[] pareti = [.. tutte.SelectMany(sezione => sezione.Sezione.Strati).SelectMany(strati => strati).Select(strato => strato.Pezzo).Distinct()];
        (string Pezzo, string Grandezza)[] verifiche = [.. tutte.SelectMany(sezione => sezione.Verifiche).Where(verifica => verifica.Resistenza is not null).Select(verifica => (verifica.Pezzo, verifica.Grandezza)).Distinct()];
        /* Per ogni pezzo la sola grandezza che lo sfrutta di piu: le altre stanno sotto e riempirebbero il diagramma. */
        double? Sfruttamento(SezioneRisolta sezione, string pezzo) => sezione.Verifiche.Where(verifica => verifica.Pezzo == pezzo && verifica.Resistenza is not null)
            .Select(verifica => (double?)(Math.Abs(verifica.Tensione) / verifica.Resistenza!.Value)).Max();

        List<Diagramma> diagrammi =
        [
            new("Largest shear flow q", Ascissa, "q [N/m]", false, [.. pareti.Select((pezzo, i) => Serie(pezzo, i, "q [N/m]", "0", sezione => sezione.FlussoMassimo(pezzo)))], [], null, null),
        ];
        SerieDiagramma[] sfruttamenti = [.. verifiche.Select(verifica => verifica.Pezzo).Distinct().Select((pezzo, i) => Serie(pezzo, i, "stress / strength", "0.00", sezione => Sfruttamento(sezione, pezzo)))];
        if (sfruttamenti.Length > 0 && distanze.Length > 1)
        {
            double massimo = sfruttamenti.SelectMany(serie => serie.Punti).Select(punto => punto.Y).DefaultIfEmpty().Max();
            SerieDiagramma limite = new("limit", RuoloSerie.Riferimento, [new(distanze[0], 1.0, ""), new(distanze[^1], 1.0, "")]);
            diagrammi.Add(new("Stress / strength (1 = failure)", Ascissa, "stress / strength", false, massimo > 0.5 ? [.. sfruttamenti, limite] : sfruttamenti, [], null, massimo > 1.0 ? "Beyond the strength" : null));
        }
        return diagrammi;
    }

    #endregion
}
