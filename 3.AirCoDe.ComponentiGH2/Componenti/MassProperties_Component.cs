using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Massa totale e baricentro di un insieme di pezzi e di masse concentrate.
/// </summary>
/// <remarks>
/// Input: elementi (da Wood Wing Structure, e domani da coda e fusoliera), masse concentrate
/// come punti con la loro massa (pilota, batteria, zavorra).
/// Output: massa totale, punto CG nel documento (da collegare a Origin delle terne),
/// Xcg Ycg Zcg in metri nella terna OpenVSP (gli stessi numeri di VSPAERO), riepilogo per tipo.
/// La somma sta nel dominio (<see cref="ElementoMassa.ProvaSomma"/>): qui solo cablaggio.
/// </remarks>
[IoId("76dff4b4-90e3-4366-9c63-65e396b16208")]
public sealed class MassProperties_Component : ComponenteAirCoDe
{
    public MassProperties_Component()
        : base(
            "Mass Properties",
            "Total mass and centre of gravity of structure elements and point masses.\n(Massa totale e baricentro di pezzi strutturali e masse concentrate.)",
            "Mass")
    {
    }

    public MassProperties_Component(IReader reader) : base(reader) { }

    /// <inheritdoc />
    protected override string NomeIcona => "baricentro.png";

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Elements", "El",
            "Elements from Wood Wing Structure (or other AirCoDe structure components).\n(Elementi da Wood Wing Structure o altri componenti di struttura.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 1 */ inputs.AddPoint("Point Masses", "Pts",
            "Optional: positions of point masses (pilot, battery, ballast) in the Rhino document.\n(Facoltativo: posizioni delle masse concentrate nel documento Rhino.)",
            Access.Tree, Requirement.MayBeMissing);
        /* 2 */ inputs.AddNumber("Masses", "M",
            "Mass of each point, in kg, same order as Point Masses.\n(Massa di ogni punto in kg, nello stesso ordine.)",
            Access.Tree, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddNumber("Total Mass", "M", "Total mass in kg.\n(Massa totale in kg.)");
        /* 1 */ outputs.AddPoint("CG", "CG", "Centre of gravity in the Rhino document; connect it to Origin of the frames.\n(Baricentro nel documento Rhino; collegalo a Origin delle terne.)");
        /* 2 */ outputs.AddNumber("Xcg", "Xcg", "CG X in metres, OpenVSP frame (X aft), as VSPAERO Xcg.\n(X del baricentro in metri, terna OpenVSP, come Xcg di VSPAERO.)");
        /* 3 */ outputs.AddNumber("Ycg", "Ycg", "CG Y in metres, OpenVSP frame (Y right wing).\n(Y del baricentro in metri, terna OpenVSP.)");
        /* 4 */ outputs.AddNumber("Zcg", "Zcg", "CG Z in metres, OpenVSP frame (Z up).\n(Z del baricentro in metri, terna OpenVSP.)");
        /* 5 */ outputs.AddText("Breakdown", "Brk", "Mass by type of part, with share of the total and Xcg.\n(Massa per tipo di pezzo, con quota del totale e Xcg.)", Access.Twig);
    }

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        List<ElementoMassa> elementi = [];

        if (accesso.GetTree(0, out Tree<object> alberoElementi) && alberoElementi is not null)
        {
            foreach (object? oggetto in alberoElementi.AllItems)
            {
                if (oggetto is null) continue;
                if (oggetto is not ElementoMassa elemento)
                {
                    diagnostica.Errore("Elements", "Collega l'uscita Elements di un componente di struttura.");
                    return;
                }

                elementi.Add(elemento);
            }
        }

        if (!AggiungiMasseConcentrate(accesso, elementi, diagnostica))
            return;

        if (!ElementoMassa.ProvaSomma(elementi, out double massaTotale, out Punto3D baricentro))
        {
            diagnostica.Errore("Massa totale nulla", "Non ci sono masse, o la loro somma e zero: il baricentro non e definito.");
            return;
        }

        Point3d puntoCg = TerneVelivolo.DaVspARhino(baricentro).AlPunto3d();
        puntoCg.Transform(UnitaDocumento.DaMetri());

        accesso.SetItem(0, massaTotale);
        accesso.SetItem(1, puntoCg);
        accesso.SetItem(2, baricentro.X);
        accesso.SetItem(3, baricentro.Y);
        accesso.SetItem(4, baricentro.Z);
        accesso.SetTwig(5, Riepilogo(elementi, massaTotale));
    }

    #region Supporto

    /// <summary>
    /// Aggiunge agli elementi le masse concentrate (punti nel documento + masse in kg).
    /// </summary>
    /// <remarks>Output: false con errore se le due liste hanno lunghezza diversa.</remarks>
    private static bool AggiungiMasseConcentrate(IDataAccess accesso, List<ElementoMassa> elementi, IDiagnostica diagnostica)
    {
        Point3d[] punti = accesso.GetTree(1, out Tree<Point3d> alberoPunti) && alberoPunti is not null ? [.. alberoPunti.AllItems] : [];
        double[] masse = accesso.GetTree(2, out Tree<double> alberoMasse) && alberoMasse is not null ? [.. alberoMasse.AllItems] : [];

        if (punti.Length != masse.Length)
        {
            diagnostica.Errore("Point Masses", $"I punti sono {punti.Length} e le masse {masse.Length}: servono liste della stessa lunghezza.");
            return false;
        }

        double unMetro = UnitaDocumento.UnMetro();
        for (int i = 0; i < punti.Length; i++)
        {
            /* Punto del documento -> metri -> terna OpenVSP. */
            Punto3D inMetri = new(punti[i].X / unMetro, punti[i].Y / unMetro, punti[i].Z / unMetro);
            elementi.Add(new ElementoMassa($"Point Mass {i + 1:00}", "Point Mass", string.Empty, masse[i], TerneVelivolo.DaRhinoAVsp(inMetri)));
        }

        return true;
    }

    /// <summary>Una riga per tipo di pezzo: massa, quota del totale, Xcg del gruppo.</summary>
    private static string[] Riepilogo(List<ElementoMassa> elementi, double massaTotale)
        => [.. elementi
            .GroupBy(elemento => elemento.Tipo)
            .Select(gruppo =>
            {
                ElementoMassa.ProvaSomma(gruppo, out double massa, out Punto3D baricentro);
                return $"{gruppo.Key} ({gruppo.Count()}): {massa * 1000.0:0.#} g, {100.0 * massa / massaTotale:0.#} %, Xcg {baricentro.X:0.####} m";
            })];

    #endregion
}
