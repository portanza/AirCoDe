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

    /// <summary>
    /// Scrive la geometria di un gruppo di pezzi nelle unita del documento, con i metadati di
    /// massa del pezzo e il colore del materiale su ognuno dei suoi solidi o superfici.
    /// </summary>
    internal static void Scrivi(IDataAccess accesso, int uscita, IReadOnlyList<PezzoStrutturale> pezzi, Transform daMetri)
    {
        List<Brep> geometrie = [];
        List<MetaData> metadati = [];

        foreach (PezzoStrutturale pezzo in pezzi)
        {
            MetaData dati = Metadati(pezzo);

            foreach (Brep solido in pezzo.Geometria)
            {
                geometrie.Add(solido.CopiaTrasformata(daMetri));
                metadati.Add(dati);
            }
        }

        accesso.SetTwig(uscita, [.. geometrie], [.. metadati], null);
    }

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
