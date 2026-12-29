using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Scrittura dei pezzi di una struttura (centine, longheroni, ordinate...) su un'uscita.
/// </summary>
internal static class PezziInUscita
{
    /// <summary>Nome del dato che hanno i pezzi della struttura senza tagli; il valore <see cref="CentinaInComune"/> distingue le centine che uniscono parte fissa e mobile.</summary>
    internal const string StrutturaIntera = "struttura intera", CentinaInComune = "centina in comune";

    /// <summary>Scrive i solidi di ogni pezzo nelle unita del documento, ognuno con i dati del suo pezzo.</summary>
    internal static void ScriviSolidi(IDataAccess accesso, int uscita, IEnumerable<(IReadOnlyList<Brep> Solidi, MetaData Dati)> pezzi, Transform daMetri)
    {
        (Brep Solido, MetaData Dati)[] voci = [.. pezzi.SelectMany(pezzo => pezzo.Solidi.Select(solido => (solido.CopiaTrasformata(daMetri), pezzo.Dati)))];
        accesso.SetTwig(uscita, [.. voci.Select(voce => voce.Solido)], [.. voci.Select(voce => voce.Dati)], null);
    }

    /// <summary>
    /// Scrive la geometria di un gruppo di pezzi nelle unita del documento, con i metadati di
    /// massa del pezzo e il colore del materiale su ognuno dei suoi solidi o superfici.
    /// </summary>
    internal static void Scrivi(IDataAccess accesso, int uscita, IReadOnlyList<PezzoStrutturale> pezzi, Transform daMetri)
        => ScriviSolidi(accesso, uscita, pezzi.Select(pezzo => (pezzo.Geometria, Metadati(pezzo))), daMetri);

    /// <summary>Un pezzo fatto di un solido solo, su un'uscita che ne vuole uno.</summary>
    internal static void Scrivi(IDataAccess accesso, int uscita, PezzoStrutturale pezzo, Transform daMetri)
        => accesso.SetItem(uscita, pezzo.Geometria[0].CopiaTrasformata(daMetri), Metadati(pezzo));

    /// <summary>Nome, materiale, massa e colore di un pezzo.</summary>
    private static MetaData Metadati(PezzoStrutturale pezzo) => DatiAggiuntivi.Da(
            ("elemento", pezzo.Dati.Nome),
            ("tipo", pezzo.Dati.Tipo),
            ("materiale", pezzo.Dati.Materiale),
            ("massa kg", pezzo.Dati.Massa),
            ("cg x m", pezzo.Dati.Baricentro.X),
            ("cg y m", pezzo.Dati.Baricentro.Y),
            ("cg z m", pezzo.Dati.Baricentro.Z),
            ("superficie mobile", pezzo.SuperficieMobile)).ConColore(pezzo.Materiale?.Colore);
}
