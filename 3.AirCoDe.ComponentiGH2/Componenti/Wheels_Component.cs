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
        /* 7 */ inputs.AddNumber("Exposed", "Exp", "This number sets how much of each wheel stays out in the air, below its fairing, the bump under the fuselage that covers the upper part of the wheel. It is a part of the wheel diameter, from 0.1 to 0.9, and it holds for both the main wheel and the tail wheel. With 0.5, the starting value, the fairing ends at the height of the axle and half of the wheel sticks out. A larger value makes the fairing end higher up: the bump is less tall, more of the wheel is in the air, and its drag in VSPAERO Polar grows. The wheel itself does not move, because Main Axle and Tail Axle decide where it stands. If the value is too large, the steel side plates that hold the axle no longer fit through the hole of the fairing: they are not built, and a warning says so.\n(Questo numero dice quanta parte di ogni ruota resta fuori, nell'aria, sotto la sua carenatura, cioe il bozzo sotto la fusoliera che ne copre la parte alta. Si scrive come frazione del diametro, da 0.1 a 0.9; vale sia per la ruota principale sia per il ruotino di coda. Con 0.5, il valore di partenza, la carenatura finisce all'altezza dell'asse e sporge mezza ruota. Con un valore piu grande la carenatura finisce piu in alto: il bozzo e meno alto, resta nell'aria piu ruota e cresce la sua resistenza all'aria in VSPAERO Polar. La ruota non si sposta, perche la sua posizione viene da Main Axle e Tail Axle. Se il valore e troppo grande, le fiancate d'acciaio che reggono l'asse non passano piu dal foro della carenatura: non vengono costruite: un avviso lo dice.)").Set(0.5);
        /* 8 */ inputs.AddNumber("Fairing Size", "Size", "This number sets how far the fairing of each wheel spreads over the belly of the fuselage, forwards, backwards and sideways together. The fairing is the bump that covers the upper part of the wheel; its height does not change, because it depends on the axle, the diameter and Exposed. The starting value is 1, with the proportions of a glider with a fixed wheel, and the value can go from 0.2 to 4. A larger value gives a longer and gentler bump, a smaller one gives a short and steep bump. The wheel, its hole and the part that stays in the air do not change. Front Length lengthens only the front.\n(Questo numero dice quanto la carenatura di ogni ruota si allarga sulla pancia della fusoliera, insieme in avanti, all'indietro e sui fianchi. La carenatura e il bozzo che copre la parte alta della ruota; la sua altezza non cambia, perche dipende dall'asse, dal diametro e da Exposed. Il valore di partenza e 1, con le proporzioni di un aliante a ruota fissa; si va da 0.2 a 4. Con un valore piu grande il bozzo e piu lungo e dolce, con uno piu piccolo diventa corto e ripido. La ruota, il suo foro e la parte che resta nell'aria non cambiano. Per allungare soltanto il davanti c'e Front Length.)").Set(1.0);
        /* 9 */ inputs.AddNumber("Main Mass", "m", "Mass of the main wheel with its brake, in kg, for Centre of Gravity. Axle and side plates are added by themselves. 0 = not counted.\n(Massa della ruota principale con il freno, in kg, per Centre of Gravity. Asse e fiancate si aggiungono da soli. 0 = non si conta.)").Set(0.0);
        /* 10 */ inputs.AddNumber("Tail Mass", "mt", "Mass of the tail wheel, in kg. Axle and side plates are added by themselves. 0 = not counted.\n(Massa del ruotino di coda, in kg. Asse e fiancate si aggiungono da soli. 0 = non si conta.)").Set(0.0);
        /* 11 */ inputs.AddNumber("Front Length", "Front", "This number sets how far ahead of the wheel hole the bump of the fairing begins, for both wheels. It counts in heights of the bump, that is in how much the bump comes down below the belly: with Fairing Size at 1 and a bump that comes down 10 centimetres, 1.8 makes it begin about 18 centimetres ahead of the hole. A larger value makes the front longer and gentler, a smaller one makes it short and steep, and the value can go from 0.5 to 8. The starting value, 1.8, is the one of the drawing of the MDM-1 Fox glider. Behind the wheel nothing changes: there the length stays 2.4 heights, and only Fairing Size changes it, because it stretches front, back and sides together.\n(Questo numero dice quanto prima del foro della ruota comincia il bozzo della carenatura, per tutte e due le ruote. Si conta in altezze del bozzo, cioe in quanto il bozzo scende sotto la pancia: con Fairing Size a 1 e un bozzo che scende di 10 centimetri, 1.8 lo fa cominciare circa 18 centimetri davanti al foro. Un valore piu grande rende il davanti piu lungo e dolce, uno piu piccolo lo rende corto e ripido; si va da 0.5 a 8. Il valore di partenza (1.8) e quello del disegno dell'aliante MDM-1 Fox. Dietro la ruota non cambia niente: li la lunghezza resta di 2.4 altezze: la cambia solo Fairing Size, che allunga insieme davanti, dietro e fianchi.)").Set(CostruttoreRuote.Davanti);
    }

    /// <inheritdoc />
    protected override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddSurface("Body", "Body", "Fuselage with bumps, elliptical holes and wheel wells, one closed solid: for Canopy, Aircraft Solids and Bake Aircraft. Wood Fuselage Structure and Fuselage keep the smooth one.\n(Fusoliera con bozzi, fori ellittici e vani delle ruote, un solo solido chiuso: per Canopy, Aircraft Solids e Bake Aircraft. Wood Fuselage Structure e Fuselage tengono quella liscia.)");
        /* 1 */ outputs.AddSurface("Fairings", "Fair", "The bumps alone.\n(I soli bozzi.)", Access.Twig);
        /* 2 */ outputs.AddSurface("Wheels", "Whl", "Tyres, rims, axles and the steel side plates that carry the axles, closed solids, for Wheels of Bake Aircraft.\n(Gomme, cerchi, assi e fiancate d'acciaio che reggono gli assi, solidi chiusi, per Wheels di Bake Aircraft.)", Access.Twig);
        /* 3 */ outputs.AddGeneric("Elements", "El", "Masses of the wheels, of their axles and side plates.\n(Masse delle ruote, dei loro assi e fiancate.)", Access.Twig);
        /* 4 */ outputs.AddText("Summary", "Sum", "Where each wheel stands, its hole, and the ground attitude.\n(Dove sta ogni ruota, il suo foro e l'assetto a terra.)");
        /* 5 */ outputs.AddGeneric("Supports", "Sup", "Where the side plates of each wheel meet the fuselage. Wood Fuselage Structure (in AirCoDe Pro) finds it without a wire and puts there its reinforced frames.\n(Dove le fiancate di ogni ruota incontrano la fusoliera. Wood Fuselage Structure (in AirCoDe Pro) lo trova senza filo e li mette le sue ordinate rinforzate.)");
        /* 6 */ outputs.AddGeneric("Exposed Wheels", "Exp", "The fuselage with its bumps and closed holes, and the part of each wheel that stays in the air. Fuselage finds it without a wire and passes it to OpenVSP, so the wheels count in the drag.\n(La fusoliera con i bozzi e i fori chiusi e la parte di ogni ruota che resta nell'aria. Fuselage la trova senza filo e la passa a OpenVSP: cosi le ruote contano nella resistenza.)");
    }

    #endregion

    #region Lettura, costruzione e uscite

    /// <summary>Colori di gomme, cerchi e acciaio di assi e fiancate.</summary>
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
