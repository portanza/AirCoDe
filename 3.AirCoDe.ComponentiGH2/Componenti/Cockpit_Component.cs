using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Equipaggio;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Strutture;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Il guscio interno dell'abitacolo, con i sedili, i comandi e gli strumenti.
/// </summary>
/// <remarks>
/// Input: fusoliera intera, curva della capottina, posti dei piloti (senza fili, da ogni Pilot), distanza dalla superficie esterna, spessore,
/// materiale, attacco dell'ala (senza fili). Output: vasca, sedili, masse, riassunto con lo spazio di ogni pilota. La geometria la fa
/// <see cref="CostruttoreAbitacolo"/>, barra, leva, cruscotti e poggiatesta <see cref="CostruttoreComandi"/>.
/// </remarks>
[IoId("5e8a1c37-94d2-4b60-a7f1-3c0d6e92b845")]
public sealed class Cockpit_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Cockpit_Component()
        : base("Cockpit",
            "Inner shell of the cockpit, the tub that holds the pilots, with seats, stick, airbrake lever and instrument panels. It is glued to the frames and, along the canopy edge, to the outer shell. It also tells how much room each pilot has.\n(Guscio interno dell'abitacolo, la vasca che accoglie i piloti, con sedili, barra, leva dei diruttori e cruscotti. Si incolla alle ordinate e, lungo il bordo della capottina, al guscio esterno. Dice anche quanto spazio ha ogni pilota.)",
            "Structure") { }

    public Cockpit_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "abitacolo.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Masse, 2)];

    /// <inheritdoc />
    internal override IReadOnlyList<Ascolto> Ascolta => [new(2, Voci.Piloti, Tutti: true), new(6, Voci.AttaccoAla), new(7, Voci.AppoggiRuote)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddGeneric("Body", "Body", "Whole fuselage, closed, the same given to Canopy.\n(Fusoliera intera, chiusa, la stessa data a Canopy.)");
        /* 1 */ inputs.AddCurve("Canopy Cut", "Cut", "Side curve of the canopy, the same given to Canopy.\n(Curva laterale della capottina, la stessa data a Canopy.)");
        /* 2 */ inputs.AddGeneric("Pilots", "Pilot", "Output Seat of Pilot. Without wires it finds every Pilot by itself.\n(Uscita Seat di Pilot. Senza fili trova da solo ogni Pilot.)", Access.Tree, Requirement.MayBeMissing);
        /* 3 */ inputs.AddNumber("Clearance", "Gap", "This is the space left between the outer surface of the fuselage and the tub, the inner shell where the pilots sit, in metres. It leaves room for the frames, the rings that stiffen the fuselage, so it has to be at least as large as Ring Width of Wood Fuselage Structure, in AirCoDe Pro. The starting value, 0.035, is 3.5 centimetres. A larger value makes the tub narrower and raises its floor, so the pilots have less room; a smaller one gives them more room, but the frames may no longer fit. Near the edge of the canopy, in the last 10 centimetres, the tub goes back towards the outer shell, because the two are glued there. The outer shape of the fuselage does not change.\n(Questo e lo spazio fra la superficie esterna della fusoliera e la vasca, cioe il guscio interno in cui siedono i piloti, in metri. Lascia il posto alle ordinate, gli anelli che irrigidiscono la fusoliera, quindi deve essere almeno quanto Ring Width di Wood Fuselage Structure, in AirCoDe Pro. Il valore di partenza, 0.035, corrisponde a 3.5 centimetri. Con un valore piu grande la vasca si stringe e il suo fondo si alza, quindi i piloti hanno meno spazio; con uno piu piccolo ne hanno di piu, ma le ordinate possono non starci. Vicino al bordo della capottina, negli ultimi 10 centimetri, la vasca torna verso il guscio esterno, perche li i due si incollano. La forma esterna della fusoliera non cambia.)").Set(0.035);
        /* 4 */ inputs.AddNumber("Thickness", "t", "Thickness of tub and seats, in metres.\n(Spessore di vasca e sedili, in metri.)").Set(0.002);
        /* 5 */ inputs.AddGeneric("Material", "Mat", "Optional: material, from the Material component. Empty = glass fabric and epoxy.\n(Facoltativo: materiale, dal componente Material. Vuoto = tessuto di vetro ed epossidica.)", Access.Item, Requirement.MayBeMissing);
        /* 6 */ inputs.AddGeneric("Wing Joint", "Joint", "Optional: output Joint of Wing Joint (in AirCoDe Pro), to stop the tub in front of spar stubs and frames and to check that they do not cross a pilot. Without a wire it is found by itself.\n(Facoltativa: uscita Joint di Wing Joint (in AirCoDe Pro), per fermare la vasca davanti a monconi e ordinate e controllare che non attraversino un pilota. Senza filo si trova da sola.)", Access.Item, Requirement.MayBeMissing);
        /* 7 */ inputs.AddGeneric("Wheel Supports", "Wheels", "Optional: output Supports of Wheels, to open the floor of the tub around a wheel well that rises above it, and to check that it does not cross a seat. Without a wire it is found by itself.\n(Facoltativa: uscita Supports di Wheels, per aprire il fondo della vasca attorno al vano di una ruota che lo supera e controllare che non attraversi un sedile. Senza filo si trova da sola.)", Access.Item, Requirement.MayBeMissing);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Shell", "Shell", "The tub, a closed solid.\n(La vasca, un solido chiuso.)", Access.Twig);
        /* 1 */ outputs.AddSurface("Seats", "Seats", "One seat for each pilot, with the step that carries it when it sits high above the floor; closed solids.\n(Un sedile per ogni pilota, con il gradino che lo regge quando sta alto sul fondo; solidi chiusi.)", Access.Twig);
        /* 2 */ outputs.AddGeneric("Elements", "El", "Mass and centre of gravity of tub and seats.\n(Massa e baricentro di vasca e sedili.)", Access.Twig);
        /* 3 */ outputs.AddText("Summary", "Sum", "Masses, and room around head and shoulders of each pilot.\n(Masse e spazio attorno alla testa e alle spalle di ogni pilota.)");
        /* 4 */ outputs.AddSurface("Fittings", "Fit", "Stick and airbrake lever in the hands of each pilot, instrument panels, headrests with their cross tube. They follow the seats. Shapes only: their mass is not counted, add it with Part Mass.\n(Barra e leva dei diruttori nelle mani di ogni pilota, cruscotti, poggiatesta con il tubo di traverso. Seguono i sedili. Solo forme: la loro massa non e contata, si aggiunge con Part Mass.)", Access.Twig);
    }

    #endregion

    #region Costruzione

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Lettura degli ingressi

        object? datoCorpo = accesso.GetIPear(0, out IPear ingressoCorpo) ? ingressoCorpo?.Item : null;
        if (datoCorpo is null || !accesso.GetItem(1, out Curve curva) || curva is null) return;
        if (SuperficiInIngresso.ComeBrep(datoCorpo) is not { IsSolid: true } corpo)
        {
            diagnostica.Errore("Body", "Serve la fusoliera intera, una superficie chiusa: la stessa collegata a Canopy.");
            return;
        }
        Transform aMetri = UnitaDocumento.AMetri();
        corpo.Transform(aMetri);
        Curve taglio = curva.CopiaTrasformata(aMetri);

        if (LeggiPiloti(accesso, 2, "Manca il pilota: metti nella definizione un componente Pilot, con il suo Seat Point.", diagnostica) is not { } posti) return;

        accesso.GetItem(3, out double distanza);
        accesso.GetItem(4, out double spessore);
        if (!(distanza >= 0.0) || !(spessore > 0.0))
        {
            diagnostica.Errore("Thickness", "Lo spessore deve essere positivo e la distanza non negativa, in metri.");
            return;
        }
        if (!LeggiFacoltativo(accesso, 5, "Material", "del componente Material", diagnostica, out Materiale? scelto)) return;
        Materiale materiale = scelto ?? LibreriaMateriali.Leggi(MaterialeLibreria.GlassEpoxyFabric)!;

        #endregion

        accesso.GetTolerance(out double tolleranza, out _);
        AttaccoAla? attacco = LeggiOAscolta(accesso, 6, diagnostica, out object datoAttacco) ? datoAttacco as AttaccoAla : null;
        if (attacco is null && Document is { } definizione && RicercaVoci.NonLetti(definizione).Contains("Wing Joint"))
            diagnostica.Avviso("Wing Joint", "Wing Joint cannot be read: it needs AirCoDe Pro. Tub and seats are not cut in front of the wing joint. / "
                + "Wing Joint non si legge: serve AirCoDe Pro. Vasca e sedili non si fermano davanti all'attacco dell'ala.");
        AppoggiRuote? ruote = LeggiOAscolta(accesso, 7, diagnostica, out object datoRuote) ? datoRuote as AppoggiRuote : null;
        if (CostruttoreAbitacolo.Costruisci(corpo, taglio, posti, distanza, spessore, materiale, tolleranza / UnitaDocumento.UnMetro(), diagnostica, attacco, ruote?.Passaggi) is not { } abitacolo) return;

        PezzoStrutturale[] pezzi = [abitacolo.Guscio, .. abitacolo.Sedili];
        PezziInUscita.Scrivi(accesso, 0, [abitacolo.Guscio], UnitaDocumento.DaMetri());
        PezziInUscita.Scrivi(accesso, 1, abitacolo.Sedili, UnitaDocumento.DaMetri());
        accesso.SetTwig(2, [.. pezzi.Select(pezzo => pezzo.Dati with { Gruppo = "Cockpit" })]);

        #region Comandi, cruscotti e poggiatesta

        IReadOnlyList<PezzoArredo> arredo = CostruttoreComandi.Costruisci(corpo, taglio, posti, distanza, spessore, tolleranza / UnitaDocumento.UnMetro(), diagnostica);
        Transform daMetri = UnitaDocumento.DaMetri();
        foreach (PezzoArredo pezzo in arredo) pezzo.Forma.Transform(daMetri);
        accesso.SetTwig(4, [.. arredo.Select(pezzo => pezzo.Forma)], [.. arredo.Select(pezzo => DatiAggiuntivi.Da(("elemento", pezzo.Nome), ("tipo", "Cockpit")).ConColore(pezzo.Colore))], null);

        #endregion

        #region Spazio dei piloti

        CultureInfo formato = CultureInfo.InvariantCulture;
        System.Text.StringBuilder testo = new(string.Format(formato, "COCKPIT / ABITACOLO\n  From / da {0:0.00} to / a {1:0.00} m aft / verso coda, {2:0.00} kg, {3}\n",
            abitacolo.Inizio, abitacolo.Fine, pezzi.Sum(pezzo => pezzo.Dati.Massa), materiale.Nome));
        for (int i = 0; i < posti.Length; i++)
        {
            SpazioPilota spazio = abitacolo.Spazi[i];
            testo.AppendLine(string.Format(formato, "  Pilot / pilota {0}: head to canopy / testa-capottina {1:0} mm, shoulders to outer surface / spalle-superficie esterna {2:0} mm, feet to outer surface / piedi-superficie esterna {3:0} mm",
                i + 1, spazio.Testa * 1000.0, spazio.Spalle * 1000.0, spazio.Piedi * 1000.0));
            if (spazio.Testa < 0.0)
                diagnostica.Avviso("Pilots", $"Pilota {i + 1}: la testa esce dalla capottina di {-spazio.Testa * 1000.0:0} mm. Abbassa Seat Point, aumenta Back Angle o alza la fusoliera.");
            if (spazio.Spalle < 0.0)
                diagnostica.Avviso("Pilots", $"Pilota {i + 1}: le spalle non stanno nella fusoliera per {-spazio.Spalle * 1000.0:0} mm da un lato. Allarga la fusoliera o sposta Seat Point.");
            if (spazio.Piedi < distanza + spessore)
                diagnostica.Avviso("Pilots", $"Pilota {i + 1}: i piedi non stanno nella vasca, il muso li e stretto. Sposta Seat Point piu indietro o piu in alto.");
            if (spazio.SedileSotto > 0.001)
                diagnostica.Avviso("Pilots", $"Pilota {i + 1}: il sedile affonda nella vasca di {spazio.SedileSotto * 1000.0:0} mm. Alza Seat Point di altrettanto, o riduci Clearance.");
            if (attacco is not null && attacco.Passaggi.Count > 0 && attacco.Passaggi.Min(passaggio => CostruttoreAbitacolo.DistanzaDaPilota(posti[i], passaggio)) is double vicino)
            {
                testo.AppendLine(string.Format(formato, "    to the wing joint / dall'attacco dell'ala {0:0} mm", vicino * 1000.0));
                if (vicino < 0.0)
                    diagnostica.Avviso("Wing Joint", $"Pilota {i + 1}: l'attacco dell'ala gli passa addosso. Sposta Seat Point, o il longherone.");
            }
        }
        accesso.SetItem(3, testo.ToString().TrimEnd());

        #endregion
    }

    #endregion
}
