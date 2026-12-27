using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Infrastruttura;
using Grasshopper2.Doc;
using Grasshopper2.Parameters.Special;
using Rhino;

namespace AirCoDe.Componenti;

/// <summary>
/// Le tre velocita legate: si muove uno slider e gli altri seguono da soli.
/// </summary>
/// <remarks>
/// Quando si accende Gust la raffica investe il volo di quel momento, e la sua V0 resta ferma. Se cambia il vento assoluto si spostano Alpha,
/// Beta e Vinf; se cambiano quelli si sposta il vento (<see cref="LegameVelocita"/>). Spegnendo Gust tornano Alpha, Beta e Vinf di prima. Cosi ogni grandezza ha uno slider solo, sempre vero, e tutti i componenti leggono quello.
/// Un filo da qui a Wind Frame chiuderebbe un anello: per questo si scrive negli slider, come fa Flight Attitudes con Apply.
/// </remarks>
public sealed partial class EarthFrame_Component
{
    #region Slider da legare

    /// <summary>Nomi degli slider: prima quelli della corrente, di Wind Frame, poi quelli del vento assoluto.</summary>
    private static readonly string[] NomiCorrente = ["Alpha", "Beta", "Vinf"], NomiVento = ["Wind Speed", "Wind Direction", "Wind Elevation"],
        NomiAssetto = ["Earth Frame Roll", "Earth Frame Pitch"];

    private const string ChiaveLegame = "AirCoDeLegameVelocita";

    /// <summary>Quante iterazioni ha la soluzione in corso: con piu assetti insieme non c'e un solo volo da legare.</summary>
    private int _iterazioni;

    /// <inheritdoc />
    protected override void ApriGiro(CancellationToken gettone, int iterazioni) => _iterazioni = iterazioni;

    #endregion

    #region Legame

    /// <summary>
    /// Il moto dell'aria con V0 tenuta ferma, dopo aver chiesto agli slider di seguire quello mosso.
    /// </summary>
    /// <remarks>
    /// Input: moto dell'aria letto, con la raffica; vento letto; volo di Wind Frame; terna terra e i suoi angoli in radianti.
    /// Output: il moto dell'aria con V0 e Vwind_ass esatte, gia d'accordo: le analisi non calcolano mai uno stato a meta. Se gli slider non
    /// si possono seguire, un avviso dice perche. Allora V0 e quella gia salvata o, se la raffica non era ancora arrivata, quella di Wind Frame.
    /// </remarks>
    private MotoAria Lega(IDiagnostica diagnostica, MotoAria aria, VentoPolare vento, CondizioneVolo volo, TernaRiferimento terna, (double Phi, double Theta, double Psi) angoli)
    {
        if (Document is not { } documento)
            return aria;
        string salvato = CustomValues.Get(ChiaveLegame, string.Empty);
        LegameVelocita? prima = LegameVelocita.DaTesto(salvato);
        MotoAria ferma = aria with { Trascinamento = prima?.Trascinamento };
        string slegati = "Gli slider del vento e quelli di Wind Frame non si seguono. " + (prima is null
            ? "Alpha, Beta e Vinf valgono per il volo prima della raffica."
            : "V0_wind resta quella del volo prima della raffica, e Alpha, Beta e Vinf non contano finche non si seguono di nuovo o Gust non si spegne.");
        if (_iterazioni != 1 || RicercaVoci.Sorgenti(documento, Voci.MotoAria, this).Count > 0)
        {
            diagnostica.Avviso("Gust", $"{slegati} Motivo: ci sono piu assetti insieme.");
            return ferma;
        }
        if (Slider(documento, [.. NomiCorrente, .. NomiVento], out string[] problemi) is not { } slider)
        {
            diagnostica.Avviso("Gust", $"{slegati} Motivo: {string.Join("; ", problemi)}.");
            return ferma;
        }
        if (prima is null && !(volo.Corrente.Vinf > 0.0))
            return aria;

        const double gradi = 180.0 / Math.PI;
        double rollio = angoli.Phi * gradi, beccheggio = angoli.Theta * gradi, imbardata = angoli.Psi * gradi;
        double[] letti = [volo.IncidenzaGradi, volo.DerapataGradi, volo.Corrente.Vinf, vento.Intensita, vento.DirezioneGradi, vento.ElevazioneGradi];
        /* Mentre si trascina uno slider, o se ne scrivono piu d'uno, una soluzione puo aver letto valori gia superati: non decide niente, e
           lascia fare a quella dopo. L'assetto si controlla solo se i suoi slider hanno i nomi di Flight Attitudes, che li scrive insieme. */
        bool Aggiornati() => !Superati(slider, letti).Any()
            && (Slider(documento, NomiAssetto, out _) is not { } assetto || !Superati(assetto, [rollio, beccheggio]).Any());
        if (!Aggiornati())
        {
            diagnostica.Avviso("Gust", $"Non arrivano qui con il valore del loro slider: {string.Join(", ", Superati(slider, letti).DefaultIfEmpty("Roll o Pitch"))}. Se l'avviso resta, sul filo c'e una conversione: senza, le velocita si seguono.");
            return prima is null ? aria : ferma with { VelocitaAssoluta = prima.Assoluta };
        }

        (LegameVelocita? stato, DaSpostare seguono) = LegameVelocita.Segui(prima, vento, volo, rollio, beccheggio, imbardata, terna);
        /* Un volo nuovo che comincerebbe con l'aria da dietro: non si salva, e chi calcola avvisa. */
        if (stato is not { } nuovo)
            return aria with { Trascinamento = volo.VelocitaCorpo };

        /* I valori come li avranno gli slider: salvati insieme alla scrittura, cosi alla soluzione dopo nessuno risulta mosso dall'utente. */
        (NumberSliderObject Slider, double Valore)[] daScrivere = [];
        if (seguono == DaSpostare.Corrente)
        {
            daScrivere = Arrotondati(slider[..3], [nuovo.Corrente.IncidenzaGradi, nuovo.Corrente.DerapataGradi, nuovo.Corrente.Vinf]);
            nuovo = nuovo with { Corrente = new(daScrivere[0].Valore, daScrivere[1].Valore, daScrivere[2].Valore) };
        }
        else if (seguono == DaSpostare.Vento)
        {
            daScrivere = Arrotondati(slider[3..], [nuovo.Vento.Intensita, nuovo.Vento.DirezioneGradi, nuovo.Vento.ElevazioneGradi]);
            nuovo = nuovo with { Vento = new(daScrivere[0].Valore, daScrivere[1].Valore, daScrivere[2].Valore) };
        }
        Ricorda(documento, salvato, nuovo.Testo(), daScrivere, Aggiornati);
        return aria with { VelocitaAssoluta = nuovo.Assoluta, Trascinamento = nuovo.Trascinamento };
    }

    /// <summary>
    /// Quando si spegne Gust: Alpha, Beta e Vinf tornano quelli del volo prima della raffica, e il legame si scioglie.
    /// </summary>
    /// <remarks>
    /// Se gli slider non si trovano il volo di prima resta salvato, con un avviso che ne dice i valori: torna alla prima soluzione che li trova.
    /// Se intanto l'utente ha scelto altri valori valgono i suoi, e non si scrive niente.
    /// </remarks>
    private void Sciogli(IDiagnostica diagnostica, CondizioneVolo volo)
    {
        if (Document is not { } documento || CustomValues.Get(ChiaveLegame, string.Empty) is not { Length: > 0 } salvato)
            return;
        if (LegameVelocita.DaTesto(salvato) is not { } prima || prima.CambiaCorrente(CorrentePolare.Da(volo)) || volo.ConVelocita(prima.Trascinamento) is not { } diPrima)
        {
            Ricorda(documento, salvato, string.Empty, [], () => true);
            return;
        }
        if (Slider(documento, NomiCorrente, out string[] problemi) is not { } slider)
        {
            diagnostica.Avviso("Gust", FormattableString.Invariant($"Alpha, Beta e Vinf non tornano da soli al volo prima della raffica, che era {diPrima.IncidenzaGradi:0.##} e {diPrima.DerapataGradi:0.##} gradi a {diPrima.Corrente.Vinf:0.##} m/s: {string.Join("; ", problemi)}."));
            return;
        }
        Ricorda(documento, salvato, string.Empty, Arrotondati(slider, [diPrima.IncidenzaGradi, diPrima.DerapataGradi, diPrima.Corrente.Vinf]),
            () => !Superati(slider, [volo.IncidenzaGradi, volo.DerapataGradi, volo.Corrente.Vinf]).Any());
    }

    #endregion

    #region Lettura e scrittura degli slider

    /// <summary>Gli slider con questi nomi; null, con i problemi, se ne manca uno o se un nome e di piu slider.</summary>
    private static NumberSliderObject[]? Slider(Document documento, IReadOnlyList<string> nomi, out string[] problemi)
    {
        (NumberSliderObject?[] trovati, problemi) = ScritturaSlider.Trova(documento, nomi);
        return problemi.Length == 0 ? [.. trovati.Select(slider => slider!)] : null;
    }

    /// <summary>Nomi degli slider che adesso hanno un valore diverso da quello letto dalla soluzione in corso; gli angoli a meno di un giro.</summary>
    private static IEnumerable<string> Superati(NumberSliderObject[] slider, double[] letti)
        => slider.Where((uno, i) => LegameVelocita.AngoliDiversi((double)uno.InternalSlider.Limits.Value, letti[i])).Select(uno => uno.UserName);

    /// <summary>Ogni slider con il valore che potra avere, con i suoi decimali.</summary>
    private static (NumberSliderObject Slider, double Valore)[] Arrotondati(NumberSliderObject[] slider, double[] valori)
        => [.. slider.Select((uno, i) => (uno, (double)ScritturaSlider.Arrotondato(uno, valori[i])))];

    /// <summary>
    /// Salva lo stato e sposta gli slider, dal thread dell'interfaccia; niente se non cambia nulla.
    /// </summary>
    /// <remarks>
    /// Input: stato salvato da cui e partito il conto, stato nuovo (vuoto = legame sciolto), slider da scrivere, controllo che i valori letti
    /// siano ancora quelli. Se nel frattempo l'utente ha mosso altro non si scrive niente: ci pensa la soluzione dopo, dallo stato di prima.
    /// Non si guarda se la soluzione e annullata: se i valori letti sono ancora quelli la scrittura e giusta, e forse nessuno la rifarebbe.
    /// </remarks>
    private void Ricorda(Document documento, string salvato, string nuovo, (NumberSliderObject Slider, double Valore)[] daScrivere, Func<bool> aggiornati)
    {
        if (nuovo == salvato && daScrivere.Length == 0)
            return;
        RhinoApp.InvokeOnUiThread(new Action(() =>
        {
            if (CustomValues.Get(ChiaveLegame, string.Empty) != salvato || !aggiornati())
                return;
            CustomValues.Set(ChiaveLegame, nuovo);
            ScritturaSlider.Scrivi(documento, daScrivere, allarga: true);
        }));
    }

    #endregion
}
