using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Strutture;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Scrittura dei pezzi di una struttura (centine, longheroni, ordinate...) su un'uscita.
/// </summary>
internal static class PezziInUscita
{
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
            MetaData dati = DatiAggiuntivi.Da(
                ("elemento", pezzo.Dati.Nome),
                ("tipo", pezzo.Dati.Tipo),
                ("materiale", pezzo.Dati.Materiale),
                ("massa kg", pezzo.Dati.Massa),
                ("cg x m", pezzo.Dati.Baricentro.X),
                ("cg y m", pezzo.Dati.Baricentro.Y),
                ("cg z m", pezzo.Dati.Baricentro.Z),
                ("superficie mobile", pezzo.SuperficieMobile)).ConColore(pezzo.Materiale?.Colore);

            foreach (Brep solido in pezzo.Geometria)
            {
                Brep copia = solido.DuplicateBrep();
                copia.Transform(daMetri);
                geometrie.Add(copia);
                metadati.Add(dati);
            }
        }

        accesso.SetTwig(uscita, [.. geometrie], [.. metadati], null);
    }
}
