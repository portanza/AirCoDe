using System.Globalization;
using System.Threading;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Fusoliera;
using AirCoDe.Aeronautica.Strutture;
using AirCoDe.Geometria.Fusoliera;
using AirCoDe.Geometria.Masse;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Le ruote fisse di un aliante, la principale e il ruotino di coda, con i loro bozzi carenati sotto la fusoliera.
/// </summary>
/// <remarks>
/// Input: fusoliera chiusa, asse, diametro e larghezza di ogni ruota, quanta ruota resta fuori, grandezza dei bozzi, masse. Output: fusoliera
/// con bozzi, fori ellittici e vani, i soli bozzi, le ruote con cio che le regge, le masse, gli appoggi per le ordinate. La geometria la fanno
/// <see cref="CostruttoreRuote"/> e, per asse e fiancate, <see cref="CostruttoreSupportiRuota"/>.
/// La fusoliera con le ruote serve al disegno, alla capottina e alla stampa. Wood Fuselage Structure usa quella liscia e prende da qui, senza fili,
/// dove mettere le ordinate che reggono le ruote. Fuselage, sempre senza fili, prende i bozzi e la parte di ruota che resta nell'aria: cosi
/// OpenVSP li conta nella resistenza.
/// </remarks>
[IoId("c4b7e2d1-6f38-4a95-9c0e-72d5a1f86b34")]
public sealed class Wheels_Component : ComponenteAirCoDe
{
    #region Nome, descrizione e icona del componente

    public Wheels_Component()
        : base("Wheels",
            "Fixed wheels, the main one and the tail wheel, each in its fairing: a bump under the fuselage, tangent to it, with an elliptical hole from which part of the wheel comes out.\n(Ruote fisse, la principale e il ruotino di coda, ognuna nella sua carenatura: un bozzo sotto la fusoliera, tangente a lei, con un foro ellittico da cui esce parte della ruota.)",
            "Draw") { }

    public Wheels_Component(IReader lettore) : base(lettore) { }

    /// <inheritdoc />
    protected override string NomeIcona => "ruote.png";

    /// <inheritdoc />
    internal override IReadOnlyList<(string Voce, int Uscita)> Pubblica => [(Voci.Masse, 3), (Voci.AppoggiRuote, 5), (Voci.RuoteEsposte, 6)];

    #endregion

    #region Ingressi e uscite del componente

    /// <inheritdoc />
    protected override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddSurface("Body", "Body", "Whole fuselage, a closed solid: length along the Rhino Y axis, nose at minimum Y.\n(Fusoliera intera, un solido chiuso: lunghezza lungo l'asse Y di Rhino, naso a Y minima.)");
        /* 1 */ inputs.AddPoint("Main Axle", "Main", "Centre of the main wheel, in metres, Rhino axes: (0, distance aft, height). In a glider it stands about under the leading edge of the wing root.\n(Centro della ruota principale, in metri, assi Rhino: (0, distanza verso coda, altezza). In un aliante sta circa sotto il bordo d'entrata alla radice dell'ala.)");
        /* 2 */ inputs.AddNumber("Main Diameter", "D", "Diameter of the main wheel, in metres.\n(Diametro della ruota principale, in metri.)").Set(0.35);
        /* 3 */ inputs.AddNumber("Main Width", "W", "Width of the tyre of the main wheel, in metres.\n(Larghezza della gomma della ruota principale, in metri.)").Set(0.13);
        /* 4 */ inputs.AddPoint("Tail Axle", "Tail", "Optional: centre of the tail wheel, in metres. Empty = no tail wheel.\n(Facoltativo: centro del ruotino di coda, in metri. Vuoto = niente ruotino.)", Access.Item, Requirement.MayBeMissing);
        /* 5 */ inputs.AddNumber("Tail Diameter", "Dt", "Diameter of the tail wheel, in metres.\n(Diametro del ruotino di coda, in metri.)").Set(0.20);
        /* 6 */ inputs.AddNumber("Tail Width", "Wt", "Width of the tyre of the tail wheel, in metres.\n(Larghezza della gomma del ruotino di coda, in metri.)").Set(0.05);
        /* 7 */ inputs.AddNumber("Exposed", "Exp", "Part of the diameter that stays out of the fairing, from 0.1 to 0.9: 0.5 = the fairing ends at the axle. Two side plates come out of the hole beside the hub and hold the axle.\n(Parte del diametro che resta fuori dalla carenatura, da 0.1 a 0.9: 0.5 = la carenatura finisce all'altezza dell'asse. Due fiancate escono dal foro accanto al mozzo e reggono l'asse.)").Set(0.5);
        /* 8 */ inputs.AddNumber("Fairing Size", "Size", "How far the bump spreads on the fuselage: 1 = usual proportions, larger = longer and softer.\n(Quanto il bozzo si allarga sulla fusoliera: 1 = proporzioni solite, piu grande = piu lungo e morbido.)").Set(1.0);
        /* 9 */ inputs.AddNumber("Main Mass", "m", "Mass of the main wheel with its brake, in kg, for Centre of Gravity. Axle and side plates are added by themselves. 0 = not counted.\n(Massa della ruota principale con il freno, in kg, per Centre of Gravity. Asse e fiancate si aggiungono da soli. 0 = non si conta.)").Set(0.0);
        /* 10 */ inputs.AddNumber("Tail Mass", "mt", "Mass of the tail wheel, in kg. Axle and side plates are added by themselves. 0 = not counted.\n(Massa del ruotino di coda, in kg. Asse e fiancate si aggiungono da soli. 0 = non si conta.)").Set(0.0);
        /* 11 */ inputs.AddNumber("Front Length", "Front", "How far the bump starts ahead of the wheel hole, in heights of the bump: a larger value makes the front longer and softer. 1.8 = as on the drawing of the MDM-1 Fox; behind the wheel it is always 2.4. Fairing Size stretches front, back and sides together.\n(Quanto il bozzo comincia davanti al foro della ruota, in altezze del bozzo: un valore piu grande rende il davanti piu lungo e dolce. 1.8 = come sul disegno del MDM-1 Fox; dietro la ruota e sempre 2.4. Fairing Size allunga insieme davanti, dietro e fianchi.)").Set(CostruttoreRuote.Davanti);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Body", "Body", "Fuselage with bumps, elliptical holes and wheel wells, one closed solid: for Canopy, Aircraft Solids and Bake Aircraft. Wood Fuselage Structure and Fuselage keep the smooth one.\n(Fusoliera con bozzi, fori ellittici e vani delle ruote, un solo solido chiuso: per Canopy, Aircraft Solids e Bake Aircraft. Wood Fuselage Structure e Fuselage tengono quella liscia.)");
        /* 1 */ outputs.AddSurface("Fairings", "Fair", "The bumps alone.\n(I soli bozzi.)", Access.Twig);
        /* 2 */ outputs.AddSurface("Wheels", "Whl", "Tyres, rims, axles and the steel side plates that carry the axles, closed solids, for Wheels of Bake Aircraft.\n(Gomme, cerchi, assi e fiancate d'acciaio che reggono gli assi, solidi chiusi, per Wheels di Bake Aircraft.)", Access.Twig);
        /* 3 */ outputs.AddGeneric("Elements", "El", "Masses of the wheels, of their axles and side plates.\n(Masse delle ruote, dei loro assi e fiancate.)", Access.Twig);
        /* 4 */ outputs.AddText("Summary", "Sum", "Where each wheel stands, its hole, and the ground attitude.\n(Dove sta ogni ruota, il suo foro, e l'assetto a terra.)");
        /* 5 */ outputs.AddGeneric("Supports", "Sup", "Where the side plates of each wheel meet the fuselage. Wood Fuselage Structure (in AirCoDe Pro) finds it without a wire and puts there its reinforced frames.\n(Dove le fiancate di ogni ruota incontrano la fusoliera. Wood Fuselage Structure (in AirCoDe Pro) lo trova senza filo e li mette le sue ordinate rinforzate.)");
        /* 6 */ outputs.AddGeneric("Exposed Wheels", "Exp", "The fuselage with its bumps and closed holes, and the part of each wheel that stays in the air. Fuselage finds it without a wire and passes it to OpenVSP, so the wheels count in the drag.\n(La fusoliera con i bozzi e i fori chiusi, e la parte di ogni ruota che resta nell'aria. Fuselage la trova senza filo e la passa a OpenVSP: cosi le ruote contano nella resistenza.)");
    }

    #endregion

    #region Lettura, costruzione e uscite

    /// <summary>Colori di gomme, cerchi, e acciaio di assi e fiancate.</summary>
    private static readonly System.Drawing.Color ColoreGomma = System.Drawing.Color.FromArgb(45, 45, 48), ColoreCerchio = System.Drawing.Color.FromArgb(200, 203, 208), ColoreAcciaio = System.Drawing.Color.FromArgb(120, 125, 132);

    /// <inheritdoc />
    protected override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        #region Fusoliera e ruote

        object? datoCorpo = accesso.GetIPear(0, out IPear ingressoCorpo) ? ingressoCorpo?.Item : null;
        if (datoCorpo is null || !accesso.GetItem(1, out Point3d asse)) return;
        if (SuperficiInIngresso.ComeBrep(datoCorpo) is not { } corpo)
        {
            diagnostica.Errore("Body", "Body non e una superficie Brep: converti prima la SubD o la mesh con i componenti di Grasshopper.");
            return;
        }
        corpo.Transform(UnitaDocumento.AMetri());

        accesso.GetItem(2, out double diametro);
        accesso.GetItem(3, out double larghezza);
        accesso.GetItem(5, out double diametroCoda);
        accesso.GetItem(6, out double larghezzaCoda);
        accesso.GetItem(7, out double sporgenza);
        accesso.GetItem(8, out double grandezza);
        /* Un file di prima non ha questo ingresso: vale il valore di partenza. */
        double davanti = accesso.GetItem(11, out double lungoDavanti) ? lungoDavanti : CostruttoreRuote.Davanti;
        accesso.GetItem(9, out double massa);
        accesso.GetItem(10, out double massaCoda);
        bool coda = accesso.GetItem(4, out Point3d asseCoda);
        if (!(diametro > 0.0) || !(larghezza > 0.0) || coda && (!(diametroCoda > 0.0) || !(larghezzaCoda > 0.0)))
        {
            diagnostica.Errore("Main Diameter", "Diametri e larghezze devono essere positivi, in metri.");
            return;
        }
        if (!(sporgenza is >= 0.1 and <= 0.9) || !(grandezza is >= 0.2 and <= 4.0))
        {
            diagnostica.Errore("Exposed", "Exposed va da 0,1 a 0,9 e Fairing Size da 0,2 a 4.");
            return;
        }
        if (!(davanti is >= 0.5 and <= 8.0))
        {
            diagnostica.Errore("Front Length", "Front Length va da 0,5 a 8.");
            return;
        }
        if (!(massa >= 0.0) || !(massaCoda >= 0.0))
        {
            diagnostica.Errore("Main Mass", "Le masse non possono essere negative.");
            return;
        }

        /* La ruota sta nel piano di simmetria: conta solo dove, lungo la fusoliera e in altezza. */
        List<RuotaFissa> ruote = [new("Main Axle", new Point3d(0.0, asse.Y, asse.Z), diametro, larghezza, sporgenza)];
        List<double> masse = [massa];
        if (coda)
        {
            ruote.Add(new RuotaFissa("Tail Axle", new Point3d(0.0, asseCoda.Y, asseCoda.Z), diametroCoda, larghezzaCoda, sporgenza));
            masse.Add(massaCoda);
        }

        #endregion

        if (CostruttoreRuote.Costruisci(corpo, ruote, grandezza, diagnostica, davanti) is not { } esito) return;

        #region Uscite

        Transform daMetri = UnitaDocumento.DaMetri();
        /* Le masse si prendono in metri, prima di portare le forme nelle unita del documento. */
        Materiale acciaio = LibreriaMateriali.Leggi(MaterialeLibreria.Steel4130)!;
        List<(string Nome, Brep Forma)> metallo = [];
        List<ElementoMassa> massePezzi = [];
        foreach ((RuotaFissa ruota, SupportoRuota? supporto) in ruote.Zip(esito.Supporti))
        {
            if (supporto is null) continue;
            foreach ((string nome, IReadOnlyList<Brep> forme) in new[] { ($"{ruota.Etichetta} axle", (IReadOnlyList<Brep>)[supporto.Asse, .. supporto.Distanziali]), ($"{ruota.Etichetta} side plates", supporto.Fiancate) })
            {
                metallo.AddRange(forme.Select(forma => (nome, forma)));
                if (MassaPezzo.DaSolidi(nome, "Fitting", acciaio, forme, diagnostica) is { } peso) massePezzi.Add(peso with { Gruppo = "Wheels" });
            }
        }
        SupportoRuota[] fatti = [.. esito.Supporti.OfType<SupportoRuota>()];
        if (fatti.Length > 0)
            accesso.SetItem(5, new AppoggiRuote([.. fatti.SelectMany(supporto => supporto.Appoggi)], [.. fatti.Select(supporto => supporto.Passaggio)]));

        foreach (Brep forma in esito.Bozzi.Concat(esito.Gomme).Concat(esito.Cerchi).Concat(metallo.Select(pezzo => pezzo.Forma)).Append(esito.Corpo)) forma.Transform(daMetri);
        accesso.SetItem(0, esito.Corpo);
        accesso.SetTwig(1, [.. esito.Bozzi], null, null);
        accesso.SetItem(6, esito.Esposte);
        accesso.SetTwig(2, [.. esito.Gomme, .. esito.Cerchi, .. metallo.Select(pezzo => pezzo.Forma)],
            [.. esito.Gomme.Select(_ => DatiAggiuntivi.Da(("elemento", "Tyre")).ConColore(ColoreGomma)), .. esito.Cerchi.Select(_ => DatiAggiuntivi.Da(("elemento", "Rim")).ConColore(ColoreCerchio)),
                .. metallo.Select(pezzo => DatiAggiuntivi.Da(("elemento", pezzo.Nome)).ConColore(ColoreAcciaio))], null);
        accesso.SetTwig(3, [.. ruote.Zip(masse, (ruota, sua) => new ElementoMassa(ruota.Etichetta, "Wheel", "", sua, MassaPezzo.InTernaVsp(ruota.Asse)) { Gruppo = "Wheels" }), .. massePezzi]);

        CultureInfo formato = CultureInfo.InvariantCulture;
        System.Text.StringBuilder testo = new("WHEELS / RUOTE\n");
        foreach ((RuotaFissa ruota, (double lungo, double largo)) in ruote.Zip(esito.Fori))
            testo.AppendLine(string.Format(formato, "  {0}: axle / asse {1:0.000} m aft / verso coda, {2:0.000} m up / in alto; hole / foro {3:0} x {4:0} mm; out / fuori {5:0} mm",
                ruota.Nome == "Main Axle" ? "Main / principale" : "Tail / coda", ruota.Asse.Y, ruota.Asse.Z, 2000.0 * lungo, 2000.0 * largo, 1000.0 * ruota.Sporgenza * ruota.Diametro));
        foreach (RuotaEsposta ruota in esito.Esposte.Ruote)
            testo.AppendLine(string.Format(formato, "  {0}: frontal area in the air / area frontale nell'aria {1:0.0000} m2, D/q {2:0.00000} m2 (CD {3:0.00})", ruota.Nome, ruota.AreaFrontale, ruota.AreaResistenza, RuotaEsposta.CoefficienteFrontale));
        foreach (ElementoMassa pezzo in massePezzi)
            testo.AppendLine(string.Format(formato, "  {0}: {1:0.00} kg, {2}", pezzo.Nome, pezzo.Massa, acciaio.Nome));
        if (coda && Math.Abs(ruote[1].Asse.Y - ruote[0].Asse.Y) > 0.1)
            testo.AppendLine(string.Format(formato, "  On the ground, on both wheels / a terra, su tutte e due le ruote: nose up / muso in alto {0:0.0} deg",
                Math.Asin(Math.Clamp(((ruote[1].Asse.Z - ruote[1].Raggio) - (ruote[0].Asse.Z - ruote[0].Raggio)) / ruote[0].Asse.DistanceTo(ruote[1].Asse), -1.0, 1.0)) * 180.0 / Math.PI));
        accesso.SetItem(4, testo.ToString().TrimEnd());

        #endregion
    }

    #endregion
}
