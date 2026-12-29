using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Riferimenti;
using Rhino;
using Rhino.ApplicationSettings;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Gira la vista prospettica di Rhino in modo che la terra resti orizzontale e si veda il velivolo inclinato.
/// </summary>
/// <remarks>
/// Il velivolo e disegnato sempre nella stessa posizione e la terra gli si inclina attorno (<see cref="Componenti.EarthFrame_Component"/>). Qui non si sposta
/// la geometria: si porta chi guarda, insieme al piano di costruzione e alla sua griglia, sulla terra. Calcoli e bake restano quelli.
/// Se una vista e girata (con il suo angolo) lo dice il suo piano di costruzione, che porta il nome <see cref="NomePiano"/>: cosi si sa anche riaprendo il
/// file di Rhino, dove il piano e salvato insieme alla vista.
/// </remarks>
internal static class VistaDaTerra
{
    #region Richiesta, eseguita quando Rhino e libero

    /// <summary>L'ultima richiesta di ogni componente non ancora eseguita: dice di quanto e inclinata la terra; null = vista del velivolo.</summary>
    private static readonly Dictionary<object, Func<Transform?>> Richieste = [];

    /// <summary>Il componente che ha girato le viste; null se sono quelle del velivolo, o se erano gia girate all'apertura di Rhino.</summary>
    private static object? _autore;

    /// <summary>
    /// Chiede di girare le viste. Si puo chiamare da qualunque thread; di piu richieste vicine dello stesso componente vale l'ultima.
    /// </summary>
    /// <remarks>
    /// L'inclinazione si legge quando Rhino e libero: mentre un interruttore cambia, il suo stato puo essere ancora quello di prima.
    /// Le viste tornano sul velivolo solo se lo chiede chi le ha girate: con due file aperti, quello senza interruttore non spegne la vista dell'altro.
    /// </remarks>
    internal static void Chiedi(object componente, Func<Transform?> inclinazione) => RhinoApp.InvokeOnUiThread(new Action(() =>
    {
        if (Richieste.Count == 0)
            RhinoApp.Idle += Esegui;
        Richieste[componente] = inclinazione;
    }));

    private static void Esegui(object? mittente, EventArgs evento)
    {
        RhinoApp.Idle -= Esegui;
        KeyValuePair<object, Func<Transform?>>[] richieste = [.. Richieste];
        Richieste.Clear();
        foreach ((object componente, Func<Transform?> inclinazione) in richieste)
        {
            Transform? terra = inclinazione();
            if (terra is null && _autore is not null && !ReferenceEquals(_autore, componente)) continue;
            _autore = terra is null ? null : componente;
            Applica(terra);
        }
    }

    #endregion

    #region Rotazione delle viste

    /// <summary>Nome del piano di costruzione delle viste girate.</summary>
    private const string NomePiano = "AirCoDe Earth";

    /// <summary>Piani di costruzione di prima, da rimettere tornando alla vista del velivolo.</summary>
    private static readonly Dictionary<Guid, ConstructionPlane> PianiDiPrima = [];

    /// <summary>Come girava la vista con il mouse prima; null se le viste erano gia girate all'apertura di Rhino.</summary>
    private static ViewSettings.ViewRotationStyle? _rotazioneDiPrima;

    /// <summary>Rotazione attorno al baricentro che porta la terra di un velivolo ad ali orizzontali, muso a nord, su quella data.</summary>
    internal static Transform Inclinazione(TernaRiferimento terra, Point3d baricentro)
        => Transform.PlaneToPlane(TerneVelivolo.Terra(0.0, 0.0, 0.0).AlPiano(baricentro), terra.AlPiano(baricentro));

    /// <summary>Porta le viste prospettiche sulla terra inclinata cosi; null = le riporta sul velivolo, con il piano di costruzione di prima.</summary>
    /// <remarks>
    /// Ogni vista gira solo della differenza rispetto a com'era: l'inquadratura scelta con il mouse resta. Le viste parallele e quelle bloccate non si toccano.
    /// Il mouse deve girare attorno alla verticale della terra, che e l'asse Z del piano di costruzione: e un'impostazione di Rhino e alla fine si rimette la sua.
    /// </remarks>
    private static void Applica(Transform? terra)
    {
        if (RhinoDoc.ActiveDoc is not { } documento) return;
        foreach (RhinoView vista in documento.Views.GetViewList(ViewTypeFilter.Model))
        {
            RhinoViewport finestra = vista.MainViewport;
            ConstructionPlane piano = finestra.GetConstructionPlane();
            bool girata = piano.Name == NomePiano;
            if (finestra.LockedProjection || (!girata && (terra is null || finestra.IsParallelProjection))) continue;

            Transform prima = girata ? Transform.PlaneToPlane(Plane.WorldXY, piano.Plane) : Transform.Identity;
            if (!prima.TryGetInverse(out Transform indietro)) continue;
            Plane nuovo = Plane.WorldXY;
            if (terra is { } inclinazione)
            {
                nuovo.Transform(inclinazione);
                if (girata && nuovo.EpsilonEquals(piano.Plane, 1e-9)) continue;
                if (!girata)
                {
                    PianiDiPrima[finestra.Id] = finestra.GetConstructionPlane();
                    _rotazioneDiPrima ??= ViewSettings.ViewRotation;
                }
                ViewSettings.ViewRotation = ViewSettings.ViewRotationStyle.RotateAroundCplaneZaxis;
                piano.Name = NomePiano;
                piano.Plane = nuovo;
            }
            else
            {
                if (PianiDiPrima.Remove(finestra.Id, out ConstructionPlane? diPrima))
                    piano = diPrima;
                else
                {
                    piano.Name = string.Empty;
                    piano.Plane = nuovo;
                }
                /* Vista gia girata all'apertura di Rhino: la scelta di prima non si sa e si rimette quella predefinita. */
                _rotazioneDiPrima ??= ViewSettings.ViewRotationStyle.RotateAroundWorldAxes;
            }

            Transform passo = (terra ?? Transform.Identity) * indietro;
            Point3d occhio = finestra.CameraLocation, mira = finestra.CameraTarget;
            Vector3d alto = finestra.CameraUp;
            occhio.Transform(passo);
            mira.Transform(passo);
            alto.Transform(passo);
            finestra.SetConstructionPlane(piano);
            finestra.SetCameraLocations(mira, occhio);
            finestra.CameraUp = alto;
            vista.Redraw();
        }
        /* Fuori dal ciclo: l'impostazione si rimette anche se la vista girata non c'e piu. */
        if (terra is null && _rotazioneDiPrima is { } diPrimaConIlMouse)
        {
            ViewSettings.ViewRotation = diPrimaConIlMouse;
            _rotazioneDiPrima = null;
        }
    }

    #endregion
}
