using AirCoDe.Componenti;
using Rhino;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Avvisa i componenti Layer Curves quando nel documento Rhino cambia qualcosa.
/// </summary>
/// <remarks>
/// Si iscrive agli eventi di Rhino una volta sola. Un bake scrive centinaia di oggetti: gli eventi segnano solo che c'e da
/// guardare, e il controllo si fa una volta, quando Rhino ha finito il comando. I componenti sono tenuti con riferimenti deboli:
/// quelli tolti dalla definizione o dei file chiusi spariscono da soli.
/// </remarks>
internal static class OsservatoreLivelli
{
    #region Componenti seguiti

    private static readonly object Chiave = new();
    private static readonly List<WeakReference<LayerCurves_Component>> Seguiti = [];
    private static bool _iscritto;

    /// <summary>Aggiunge un componente a quelli da avvisare.</summary>
    public static void Segui(LayerCurves_Component componente)
    {
        lock (Chiave)
        {
            Seguiti.RemoveAll(riferimento => !riferimento.TryGetTarget(out LayerCurves_Component? presente) || ReferenceEquals(presente, componente));
            Seguiti.Add(new WeakReference<LayerCurves_Component>(componente));
            if (_iscritto) return;
            _iscritto = true;
        }
        RhinoDoc.AddRhinoObject += (_, _) => DaGuardare();
        RhinoDoc.DeleteRhinoObject += (_, _) => DaGuardare();
        RhinoDoc.UndeleteRhinoObject += (_, _) => DaGuardare();
        RhinoDoc.ReplaceRhinoObject += (_, _) => DaGuardare();
        RhinoDoc.ModifyObjectAttributes += (_, _) => DaGuardare();
        RhinoDoc.LayerTableEvent += (_, _) => DaGuardare();
        RhinoDoc.EndOpenDocument += (_, _) => DaGuardare();
    }

    #endregion

    #region Controllo a comando finito

    private static bool _inAttesa;

    /// <summary>Prenota un controllo alla prima pausa di Rhino.</summary>
    private static void DaGuardare()
    {
        lock (Chiave)
        {
            if (_inAttesa) return;
            _inAttesa = true;
        }
        RhinoApp.Idle += Controlla;
    }

    private static void Controlla(object? mittente, EventArgs evento)
    {
        RhinoApp.Idle -= Controlla;
        LayerCurves_Component[] vivi;
        lock (Chiave)
        {
            _inAttesa = false;
            vivi = [.. Seguiti.Select(riferimento => riferimento.TryGetTarget(out LayerCurves_Component? componente) ? componente : null).OfType<LayerCurves_Component>()];
        }
        if (RhinoDoc.ActiveDoc is not { } documento) return;
        foreach (LayerCurves_Component componente in vivi)
            componente.ControllaLivelli(documento);
    }

    #endregion
}
