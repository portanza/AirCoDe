using System.Threading;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// La sella dello stabilizzatore: il posto scavato in coda, in cui si infila da dietro.
/// </summary>
/// <remarks>
/// Input: fusoliera finita, da Canopy; definizione dello stabilizzatore; pezzi della deriva, se non sono uniti alla fusoliera; gioco.
/// Output: gli stessi pezzi con il vano, il solido del vano e i dati per la struttura. Il vano lo costruisce <see cref="CostruttoreSella"/>.
/// Va dopo Canopy: i raccordi di Karman si uniscono solo a una fusoliera ancora intera.
/// </remarks>
[IoId("7c2e5b94-18d3-4f6a-b0c7-e59a3d61f824")]
public sealed class TailplaneSeat_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public TailplaneSeat_Component()
        : base("Tailplane Seat",
            "Cuts in the rear fuselage, and in the fin above it, the seat of a one piece tailplane: it slides in from behind, with room for the elevator travel.\n(Scava nella coda della fusoliera, e nella deriva sopra, la sella di uno stabilizzatore fatto in un pezzo solo: si infila da dietro, con lo spazio per la corsa dell'equilibratore.)",
            "Draw") { }

    public TailplaneSeat_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "sella.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Sella, 3)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Fuselage", "Fus",
            "The finished fuselage: output Fuselage of Canopy, already joined to its fairings. Without a canopy, the Body.\n(La fusoliera finita: uscita Fuselage di Canopy, gia unita ai suoi raccordi. Senza capottina, il Body.)", Access.Twig);
        /* 1 */ inputs.AddGeneric("Tailplane", "HT",
            "Output Definition of Horizontal Tail, with its elevator. The seat follows its shape and the Max Deflection of the elevator.\n(Uscita Definition di Horizontal Tail, con il suo equilibratore. La sella segue la sua forma e la Max Deflection dell'equilibratore.)");
        /* 2 */ inputs.AddSurface("Fin Parts", "Fin",
            "Optional: fixed fin and rudder, when they are not already joined to the fuselage. The seat cuts them too, where they stand in the way.\n(Facoltativi: deriva fissa e timone, quando non sono gia uniti alla fusoliera. La sella taglia anche loro, dove sono di mezzo.)",
            Access.Twig, Requirement.MayBeMissing);
        /* 3 */ inputs.AddNumber("Clearance", "Clr", "Free space all around the tailplane, in metres. From 0.001 to 0.05.\n(Spazio libero tutto attorno allo stabilizzatore, in metri. Da 0,001 a 0,05.)").Set(0.003);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Fuselage", "Fus", "The fuselage with the seat, for Bake Aircraft.\n(La fusoliera con la sella, per Bake Aircraft.)", Access.Twig);
        /* 1 */ outputs.AddSurface("Fin Parts", "Fin", "The Fin Parts with the seat.\n(I Fin Parts con la sella.)", Access.Twig);
        /* 2 */ outputs.AddSurface("Seat", "Seat", "The space taken away, a closed solid.\n(Lo spazio tolto, un solido chiuso.)");
        /* 3 */ outputs.AddGeneric("Seat Data", "Data",
            "For Seat Data of the structures (in AirCoDe Pro). Wood Fuselage Structure finds it by itself, without a wire.\n(Per Seat Data delle strutture (in AirCoDe Pro). Wood Fuselage Structure lo trova da solo, senza filo.)");
        /* 4 */ outputs.AddText("Summary", "Sum", "Size of the seat, and how much fuselage is left under it.\n(Misure della sella, e quanta fusoliera resta sotto.)");
    }

    #endregion

    #region Sella e taglio dei pezzi

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (!Leggi(accesso, 0, "Fuselage", diagnostica, out List<(Brep Forma, MetaData Dati)> corpo) || corpo.Count == 0) return;
        if (!accesso.GetItem(1, out object dato) || dato is null) return;
        if (!AlaConProfili.Prova(dato, out AlaConProfili coda))
        {
            diagnostica.Errore("Tailplane", "Collega l'uscita Definition di Horizontal Tail.");
            return;
        }
        if (!Leggi(accesso, 2, "Fin Parts", diagnostica, out List<(Brep Forma, MetaData Dati)> deriva)) return;
        accesso.GetItem(3, out double gioco);
        if (!(gioco is >= SagomaSella.GiocoMinimo and <= 0.05))
        {
            diagnostica.Errore("Clearance", "Il gioco si scrive in metri: va da 0,001 a 0,05. Tre millimetri sono 0,003.");
            return;
        }
        accesso.GetTolerance(out double tolleranza, out _);
        tolleranza /= UnitaDocumento.UnMetro();

        if (CostruttoreSella.Costruisci(coda, [.. corpo.Select(pezzo => pezzo.Forma)], gioco, tolleranza, diagnostica) is not { } sella)
        {
            /* Senza sella i pezzi passano com'erano: il resto del velivolo si disegna lo stesso. */
            Scrivi(accesso, 0, corpo);
            Scrivi(accesso, 1, deriva);
            return;
        }

        List<(Brep Forma, MetaData Dati)> Scavati(List<(Brep Forma, MetaData Dati)> pezzi, string nome)
        {
            List<(Brep Forma, MetaData Dati)> dopo = [];
            foreach ((Brep forma, MetaData dati) in pezzi)
            {
                annullamento.ThrowIfCancellationRequested();
                dopo.AddRange(CostruttoreSella.Scava(forma, sella.Vano, nome, tolleranza, diagnostica).Select(resto => (resto, dati)));
            }
            return dopo;
        }
        Scrivi(accesso, 0, Scavati(corpo, "Fuselage"));
        Scrivi(accesso, 1, Scavati(deriva, "Fin Parts"));

        Brep vano = sella.Vano.DuplicateBrep();
        vano.Transform(UnitaDocumento.DaMetri());
        accesso.SetItem(2, vano);
        accesso.SetItem(3, sella);
        (double davanti, double alto) = (sella.Contorno.Min(punto => punto.X), sella.Contorno.Max(punto => punto.Y) - sella.Contorno.Min(punto => punto.Y));
        accesso.SetItem(4, $"{sella.Ala}: the seat starts at {davanti:0.000} m, {alto * 1000.0:0} mm high at the back, {sella.Fondo * 1000.0:0} mm of fuselage left under it at {sella.PostoFondo:0.00} m / la sella comincia a {davanti:0.000} m, dietro e alta {alto * 1000.0:0} mm, sotto restano {sella.Fondo * 1000.0:0} mm di fusoliera a {sella.PostoFondo:0.00} m");
    }

    /// <summary>Legge delle superfici con i loro metadati, in metri; false, con un errore, se un dato non e una superficie.</summary>
    private static bool Leggi(IDataAccess accesso, int ingresso, string nome, IDiagnostica diagnostica, out List<(Brep Forma, MetaData Dati)> pezzi)
    {
        pezzi = [];
        if (!accesso.GetIPears(ingresso, out IPear[] letti) || letti is null) return true;
        foreach (IPear dato in letti.Where(dato => dato?.Item is not null))
        {
            if (SuperficiInIngresso.ComeBrep(dato.Item) is not { } forma)
            {
                diagnostica.Errore(nome, "Un elemento non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
                return false;
            }
            forma.Transform(UnitaDocumento.AMetri());
            pezzi.Add((forma, dato.Meta ?? MetaData.Empty));
        }
        return true;
    }

    /// <summary>Scrive i pezzi con i loro metadati, nelle unita del documento.</summary>
    private static void Scrivi(IDataAccess accesso, int uscita, List<(Brep Forma, MetaData Dati)> pezzi)
    {
        foreach ((Brep forma, _) in pezzi)
            forma.Transform(UnitaDocumento.DaMetri());
        accesso.SetTwig(uscita, [.. pezzi.Select(pezzo => pezzo.Forma)], [.. pezzi.Select(pezzo => pezzo.Dati)], null);
    }

    #endregion
}
