using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.OpenVsp;
using Grasshopper2.Components;
using Grasshopper2.Parameters;

namespace AirCoDe.Infrastruttura;

/// <summary>
/// Ingresso OpenVSP Folder dei componenti che usano VSPAERO: dove l'utente ha installato OpenVSP.
/// </summary>
/// <remarks>
/// OpenVSP non fa parte di AirCoDe: si installa a parte. L'ingresso e facoltativo per Grasshopper, cosi quando manca il componente
/// puo dire cosa installare e dove scriverlo, invece del solo "ingresso mancante".
/// </remarks>
internal static class IngressoOpenVsp
{
    /// <summary>Aggiunge l'ingresso, dopo quelli gia presenti nel componente.</summary>
    internal static void Aggiungi(InputAdder ingressi)
        => ingressi.AddText("OpenVSP Folder", "VspDir",
            "Folder of OpenVSP, with vspscript.exe and vspaero.exe. OpenVSP is free and installed apart: openvsp.org.\n(Cartella di OpenVSP, con vspscript.exe e vspaero.exe. OpenVSP e gratuito e si installa a parte: openvsp.org.)",
            Access.Item, Requirement.MayBeMissing);

    /// <summary>La cartella dei programmi di OpenVSP; null, con l'errore che dice come rimediare, se non ci sono.</summary>
    internal static string? Leggi(IDataAccess accesso, int indice, IDiagnostica diagnostica)
    {
        string? scritta = accesso.GetItem(indice, out string cartella) ? cartella : null;
        if (EsecutoreVspScript.Trova(scritta) is { } trovata)
            return trovata;
        diagnostica.Errore("OpenVSP Folder", EsecutoreVspScript.TestoMancante(scritta));
        return null;
    }
}
