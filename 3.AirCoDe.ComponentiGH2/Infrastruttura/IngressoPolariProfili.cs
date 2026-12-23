using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Xfoil;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Ingresso Airfoil Polars dei componenti VSPAERO: le polari di XFOIL che danno la resistenza di profilo alle strisce.
/// </summary>
/// <remarks>La correzione la fa <see cref="ResistenzaProfilo"/>; ogni polare vale per le sezioni con lo stesso file di profilo.</remarks>
internal static class IngressoPolariProfili
{
    #region Ingresso Airfoil Polars

    /// <summary>Aggiunge l'ingresso facoltativo, dopo quelli gia presenti nel componente.</summary>
    internal static void Aggiungi(InputAdder ingressi)
        => ingressi.AddGeneric("Airfoil Polars", "APol",
            "Optional: the Polars output of Airfoil Polar, for all the airfoils of the aircraft. The profile drag of every VSPAERO strip is then that of XFOIL, at the lift and Reynolds number of the strip; lift does not change. VSPAERO alone uses one turbulent formula for every airfoil. Reynolds numbers in Airfoil Polar should span from the smallest tip chord to the root chord.\n(Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremita piu piccola a quello della corda alla radice.)",
            Access.Tree, Requirement.MayBeMissing);

    /// <summary>
    /// Legge le polari. Output: null se l'ingresso non e collegato o e vuoto: vale la stima di VSPAERO.
    /// </summary>
    internal static PolariProfili? Leggi(IDataAccess accesso, int indice, IDiagnostica diagnostica)
    {
        if (!accesso.GetTree(indice, out Tree<object> albero) || albero is null)
            return null;
        object[] dati = [.. albero.AllItems.Where(dato => dato is not null)];
        if (dati.Length == 0)
            return null;
        PolareProfilo[] polari = [.. dati.OfType<PolareProfilo>()];
        if (polari.Length < dati.Length)
            diagnostica.Avviso("Airfoil Polars", "Serve l'uscita Polars di Airfoil Polar: gli altri dati si ignorano.");
        return polari.Length > 0 ? new PolariProfili(polari) : null;
    }

    #endregion

    #region Avvisi

    /// <summary>Segnala quello che manca nelle polari; rapporto nullo = strisce non attribuite, correzione non fatta.</summary>
    internal static void Segnala(RapportoResistenza? rapporto, IDiagnostica diagnostica)
    {
        if (rapporto is null)
            diagnostica.Avviso("Airfoil Polars", "VSPAERO non ha stampato la resistenza di tutte le strisce: resta la sua stima. Vedi Log.");
        foreach (string avviso in rapporto?.Avvisi ?? [])
            diagnostica.Avviso("Airfoil Polars", avviso);
    }

    #endregion
}
