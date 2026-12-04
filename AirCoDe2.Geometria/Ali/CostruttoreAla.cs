using System;
using System.Threading;
using AirCoDe2.Aeronautica.Diagnostica;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe2.Geometria.Ali;

/// <summary>
/// Parametri di costruzione di una superficie alare per interpolazione fra due profili.
/// </summary>
/// <remarks>
/// Input: profili di radice ed estremita con le rispettive linee di corda e punti al quarto
/// di corda, le serie per stazione prodotte dalla legge alare, e i parametri di campionamento.
/// Output: valore immutabile passato a <see cref="CostruttoreAla.Costruisci"/>.
/// Le tolleranze arrivano dall'esterno perche la libreria non dipende dal documento Rhino attivo.
/// </remarks>
public sealed record OpzioniAla(
    Curve ProfiloRadice,
    Curve LineaCordaRadice,
    Point3d QuartoCordaRadice,
    Curve ProfiloEstremita,
    Curve LineaCordaEstremita,
    Point3d QuartoCordaEstremita,
    IReadOnlyList<Point3d> PuntiQuartoCorda,
    IReadOnlyList<double> ValoriCorda,
    IReadOnlyList<double> ValoriTwist,
    IReadOnlyList<Plane> PianiSezione,
    int NumeroCampioniProfilo,
    int PassoGuideLongitudinali,
    bool ChiudiSezioni,
    bool CostruisciSuperficieNetwork,
    double TolleranzaAssoluta,
    double TolleranzaAngolare);

/// <summary>
/// Geometria prodotta dalla costruzione della superficie alare.
/// </summary>
/// <remarks>
/// Input: prodotto da <see cref="CostruttoreAla.Costruisci"/>.
/// Output: curve di sezione chiuse, superfici dell'ala, matrice dei punti per stazione,
/// curve di bordo d'entrata, d'uscita e del quarto di corda, e guide longitudinali.
/// La matrice dei punti e una lista per stazione: chi la usa decide come ramificarla.
/// </remarks>
public sealed record RisultatoAla(
    IReadOnlyList<Curve> CurveSezione,
    IReadOnlyList<Brep> SuperficiAla,
    IReadOnlyList<IReadOnlyList<Point3d>> PuntiPerSezione,
    Curve? CurvaBordoEntrata,
    Curve? CurvaBordoUscita,
    Curve? CurvaQuartoCorda,
    IReadOnlyList<Curve> CurveGuida);

/// <summary>
/// Costruisce la superficie di una semiala interpolando il profilo di radice e quello di estremita.
/// </summary>
/// <remarks>
/// Input: una <see cref="OpzioniAla"/> e un canale di diagnostica.
/// Output: un <see cref="RisultatoAla"/>, oppure null se i dati di ingresso non sono coerenti.
/// Questa meta della classe contiene validazione e sequenza delle operazioni; gli algoritmi
/// geometrici stanno in CostruttoreAla.Algoritmi.cs, portati senza modifiche dal componente
/// Grasshopper 1 perche la superficie generata resti identica.
/// </remarks>
public static partial class CostruttoreAla
{
    /// <summary>Numero minimo di campioni per profilo che rende stabile il ricampionamento.</summary>
    private const int CampioniMinimi = 20;

    /// <summary>
    /// Costruisce le sezioni, le guide longitudinali e la superficie dell'ala.
    /// </summary>
    /// <remarks>
    /// Input: opzioni di costruzione e canale di diagnostica su cui finiscono avvisi ed errori.
    /// Output: risultato completo; null se profili, corde o serie per stazione non sono validi.
    /// Se vengono generate meno di due sezioni valide il risultato contiene solo le sezioni
    /// riuscite e le curve principali restano nulle, come nel componente Grasshopper 1.
    /// </remarks>
    public static RisultatoAla? Costruisci(
        OpzioniAla opzioni,
        IDiagnostica diagnostica,
        IProgress<int>? avanzamento = null,
        CancellationToken annullamento = default)
    {
        if (!ValidaIngressi(opzioni, diagnostica))
            return null;

        int numeroCampioniProfilo = opzioni.NumeroCampioniProfilo;
        int passoGuide = opzioni.PassoGuideLongitudinali;

        if (numeroCampioniProfilo < CampioniMinimi)
        {
            diagnostica.Avviso("Pochi campioni di profilo", $"Il numero di campioni era troppo basso ed e stato portato a {CampioniMinimi}.");
            numeroCampioniProfilo = CampioniMinimi;
        }

        if (passoGuide < 1)
        {
            diagnostica.Avviso("Passo guide troppo basso", "Il passo delle guide longitudinali e stato portato a 1.");
            passoGuide = 1;
        }

        if (!ProvaOttieniLineaDaCurva(opzioni.LineaCordaRadice, out Line lineaRadice))
        {
            diagnostica.Errore("Corda di radice", "Non e stato possibile estrarre la linea di corda di radice.");
            return null;
        }

        if (!ProvaOttieniLineaDaCurva(opzioni.LineaCordaEstremita, out Line lineaEstremita))
        {
            diagnostica.Errore("Corda di estremita", "Non e stato possibile estrarre la linea di corda di estremita.");
            return null;
        }

        double lunghezzaCordaRadice = lineaRadice.Length;
        double lunghezzaCordaEstremita = lineaEstremita.Length;

        if (lunghezzaCordaRadice <= RhinoMath.ZeroTolerance || lunghezzaCordaEstremita <= RhinoMath.ZeroTolerance)
        {
            diagnostica.Errore("Corde nulle", "Le corde di radice ed estremita devono essere maggiori di zero.");
            return null;
        }

        Vector3d direzioneCordaRadice = lineaRadice.Direction;
        Vector3d direzioneCordaEstremita = lineaEstremita.Direction;

        if (!direzioneCordaRadice.Unitize() || !direzioneCordaEstremita.Unitize())
        {
            diagnostica.Errore("Direzione corda", "Non e stato possibile normalizzare la direzione di corda di radice o di estremita.");
            return null;
        }

        Curve profiloRadicePreparato = PreparaProfiloPerSezioni(opzioni.ProfiloRadice, lineaRadice, numeroCampioniProfilo, false);
        Curve profiloEstremitaPreparato = PreparaProfiloPerSezioni(opzioni.ProfiloEstremita, lineaEstremita, numeroCampioniProfilo, false);

        if (profiloRadicePreparato == null || !profiloRadicePreparato.IsValid)
        {
            diagnostica.Errore("Profilo di radice", "Non e stato possibile preparare il profilo di radice.");
            return null;
        }

        if (profiloEstremitaPreparato == null || !profiloEstremitaPreparato.IsValid)
        {
            diagnostica.Errore("Profilo di estremita", "Non e stato possibile preparare il profilo di estremita.");
            return null;
        }

        AllineaVersoCurve(profiloRadicePreparato, profiloEstremitaPreparato);

        if (!ProvaOttieniDirezioneSpessore(profiloRadicePreparato, direzioneCordaRadice, out Vector3d direzioneSpessoreRadice))
        {
            diagnostica.Errore("Riferimento di radice", "Non e stato possibile costruire il sistema locale del profilo di radice.");
            return null;
        }

        if (!ProvaOttieniDirezioneSpessore(profiloEstremitaPreparato, direzioneCordaEstremita, out Vector3d direzioneSpessoreEstremita))
        {
            diagnostica.Errore("Riferimento di estremita", "Non e stato possibile costruire il sistema locale del profilo di estremita.");
            return null;
        }

        if (direzioneSpessoreRadice * direzioneSpessoreEstremita < 0.0)
            direzioneSpessoreEstremita = -direzioneSpessoreEstremita;

        List<Point3d> puntiCampionatiRadice = CampionaCurvaPerLunghezza(profiloRadicePreparato, numeroCampioniProfilo, false);
        List<Point3d> puntiCampionatiEstremita = CampionaCurvaPerLunghezza(profiloEstremitaPreparato, numeroCampioniProfilo, false);

        if (puntiCampionatiRadice.Count == 0 || puntiCampionatiEstremita.Count == 0)
        {
            diagnostica.Errore("Campionamento fallito", "Non e stato possibile campionare il profilo di radice o quello di estremita.");
            return null;
        }

        if (puntiCampionatiRadice.Count != puntiCampionatiEstremita.Count)
        {
            diagnostica.Errore("Campioni disallineati", "Il numero di campioni di radice ed estremita non coincide.");
            return null;
        }

        int numeroPuntiProfilo = puntiCampionatiRadice.Count;

        List<Point2d> profiloNormalizzatoRadice = new(numeroPuntiProfilo);
        List<Point2d> profiloNormalizzatoEstremita = new(numeroPuntiProfilo);

        for (int indice = 0; indice < numeroPuntiProfilo; indice++)
        {
            Vector3d vettoreRadice = puntiCampionatiRadice[indice] - opzioni.QuartoCordaRadice;
            Vector3d vettoreEstremita = puntiCampionatiEstremita[indice] - opzioni.QuartoCordaEstremita;

            profiloNormalizzatoRadice.Add(new Point2d(
                (vettoreRadice * direzioneCordaRadice) / lunghezzaCordaRadice,
                (vettoreRadice * direzioneSpessoreRadice) / lunghezzaCordaRadice));

            profiloNormalizzatoEstremita.Add(new Point2d(
                (vettoreEstremita * direzioneCordaEstremita) / lunghezzaCordaEstremita,
                (vettoreEstremita * direzioneSpessoreEstremita) / lunghezzaCordaEstremita));
        }

        List<Curve> curveSezione = [];
        List<Curve> curveSezioneNetwork = [];
        List<Brep> superficiAla = [];
        List<IReadOnlyList<Point3d>> matricePuntiSezione = [];
        List<Point3d> puntiBordoEntrata = [];
        List<Point3d> puntiBordoUscita = [];
        List<Point3d> puntiQuartoCorda = [];

        int numeroSezioni = opzioni.PuntiQuartoCorda.Count;

        for (int indiceSezione = 0; indiceSezione < numeroSezioni; indiceSezione++)
        {
            annullamento.ThrowIfCancellationRequested();
            avanzamento?.Report(10 + 70 * indiceSezione / numeroSezioni);

            double eta = numeroSezioni == 1 ? 0.0 : (double)indiceSezione / (numeroSezioni - 1);
            double cordaLocale = opzioni.ValoriCorda[indiceSezione];
            Plane pianoLocale = opzioni.PianiSezione[indiceSezione];

            // Il twist e gia contenuto nell'orientamento del piano locale.
            List<Point3d> puntiSezioneGrezzi = new(numeroPuntiProfilo);

            for (int indicePunto = 0; indicePunto < numeroPuntiProfilo; indicePunto++)
            {
                Point2d puntoRadice = profiloNormalizzatoRadice[indicePunto];
                Point2d puntoEstremita = profiloNormalizzatoEstremita[indicePunto];

                double coordinataLocaleX = InterpolaLineare(puntoRadice.X, puntoEstremita.X, eta) * cordaLocale;
                double coordinataLocaleZ = InterpolaLineare(puntoRadice.Y, puntoEstremita.Y, eta) * cordaLocale;

                puntiSezioneGrezzi.Add(
                    pianoLocale.Origin +
                    pianoLocale.XAxis * coordinataLocaleX +
                    pianoLocale.ZAxis * coordinataLocaleZ);
            }

            Curve curvaSezioneAperta = CostruisciCurvaInterpolata(puntiSezioneGrezzi, false);

            if (curvaSezioneAperta == null || !curvaSezioneAperta.IsValid)
            {
                diagnostica.Avviso("Sezione non costruita", $"Costruzione della sezione aperta fallita alla stazione {indiceSezione}.");
                continue;
            }

            List<Point3d> puntiSezioneFinali = CampionaCurvaPerLunghezza(curvaSezioneAperta, numeroCampioniProfilo, false);

            if (puntiSezioneFinali == null || puntiSezioneFinali.Count != numeroPuntiProfilo)
            {
                diagnostica.Avviso("Ricampionamento fallito", $"Ricampionamento della sezione aperta fallito alla stazione {indiceSezione}.");
                continue;
            }

            Curve curvaSezioneApertaFinale = CostruisciCurvaInterpolata(puntiSezioneFinali, false);

            if (curvaSezioneApertaFinale == null || !curvaSezioneApertaFinale.IsValid)
            {
                diagnostica.Avviso("Sezione non costruita", $"Costruzione finale della sezione aperta fallita alla stazione {indiceSezione}.");
                continue;
            }

            Curve curvaSezioneChiusaFinale = CostruisciCurvaInterpolata(puntiSezioneFinali, opzioni.ChiudiSezioni);

            if (curvaSezioneChiusaFinale == null || !curvaSezioneChiusaFinale.IsValid)
            {
                diagnostica.Avviso("Sezione non costruita", $"Costruzione finale della sezione chiusa fallita alla stazione {indiceSezione}.");
                continue;
            }

            curveSezione.Add(curvaSezioneChiusaFinale);
            curveSezioneNetwork.Add(curvaSezioneApertaFinale);
            matricePuntiSezione.Add(puntiSezioneFinali);

            if (ProvaOttieniBordoEntrataUscitaSezione(curvaSezioneChiusaFinale, pianoLocale, out Point3d puntoLE, out Point3d puntoTE))
            {
                puntiBordoEntrata.Add(puntoLE);
                puntiBordoUscita.Add(puntoTE);
            }

            // La posizione al quarto di corda resta quella imposta dalla legge alare.
            puntiQuartoCorda.Add(pianoLocale.Origin);
        }

        if (curveSezione.Count < 2 || curveSezioneNetwork.Count < 2)
        {
            diagnostica.Errore("Sezioni insufficienti", "Sono state generate meno di due sezioni alari valide.");
            return new RisultatoAla(curveSezione, superficiAla, matricePuntiSezione, null, null, null, []);
        }

        Curve? curvaBordoEntrata = puntiBordoEntrata.Count >= 2 ? Curve.CreateInterpolatedCurve(puntiBordoEntrata, 3) : null;
        Curve? curvaBordoUscita = puntiBordoUscita.Count >= 2 ? Curve.CreateInterpolatedCurve(puntiBordoUscita, 3) : null;
        Curve? curvaQuartoCorda = puntiQuartoCorda.Count >= 2 ? Curve.CreateInterpolatedCurve(puntiQuartoCorda, 3) : null;

        annullamento.ThrowIfCancellationRequested();
        avanzamento?.Report(85);

        List<Curve> curveGuida = CostruisciGuideLongitudinali(matricePuntiSezione, passoGuide);

        if (opzioni.CostruisciSuperficieNetwork)
            CostruisciSuperficieNetwork(curveSezioneNetwork, curveGuida, opzioni, superficiAla, diagnostica);

        avanzamento?.Report(100);

        return new RisultatoAla(
            curveSezione,
            superficiAla,
            matricePuntiSezione,
            curvaBordoEntrata,
            curvaBordoUscita,
            curvaQuartoCorda,
            curveGuida);
    }

    /// <summary>
    /// Verifica che profili, corde, punti e serie per stazione siano coerenti fra loro.
    /// </summary>
    /// <remarks>
    /// Input: opzioni e canale di diagnostica. Output: true se si puo procedere, false con
    /// l'errore gia segnalato.
    /// </remarks>
    private static bool ValidaIngressi(OpzioniAla opzioni, IDiagnostica diagnostica)
    {
        if (opzioni.ProfiloRadice is null || !opzioni.ProfiloRadice.IsValid)
        {
            diagnostica.Errore("Profilo di radice non valido", "Il profilo di radice manca o non e una curva valida.");
            return false;
        }

        if (opzioni.ProfiloEstremita is null || !opzioni.ProfiloEstremita.IsValid)
        {
            diagnostica.Errore("Profilo di estremita non valido", "Il profilo di estremita manca o non e una curva valida.");
            return false;
        }

        if (opzioni.LineaCordaRadice is null || !opzioni.LineaCordaRadice.IsValid)
        {
            diagnostica.Errore("Corda di radice non valida", "La linea di corda di radice manca o non e valida.");
            return false;
        }

        if (opzioni.LineaCordaEstremita is null || !opzioni.LineaCordaEstremita.IsValid)
        {
            diagnostica.Errore("Corda di estremita non valida", "La linea di corda di estremita manca o non e valida.");
            return false;
        }

        if (!opzioni.QuartoCordaRadice.IsValid)
        {
            diagnostica.Errore("Quarto di corda di radice", "Il punto al quarto di corda di radice non e valido.");
            return false;
        }

        if (!opzioni.QuartoCordaEstremita.IsValid)
        {
            diagnostica.Errore("Quarto di corda di estremita", "Il punto al quarto di corda di estremita non e valido.");
            return false;
        }

        int numeroStazioni = opzioni.PuntiQuartoCorda?.Count ?? 0;

        if (numeroStazioni < 2)
        {
            diagnostica.Errore("Stazioni insufficienti", "L'elenco dei punti al quarto di corda deve contenere almeno due stazioni.");
            return false;
        }

        if (opzioni.ValoriCorda is null || opzioni.ValoriCorda.Count != numeroStazioni)
        {
            diagnostica.Errore("Corde disallineate", "Il numero di valori di corda deve coincidere con il numero di stazioni.");
            return false;
        }

        if (opzioni.ValoriTwist is null || opzioni.ValoriTwist.Count != numeroStazioni)
        {
            diagnostica.Errore("Twist disallineati", "Il numero di valori di svergolamento deve coincidere con il numero di stazioni.");
            return false;
        }

        if (opzioni.PianiSezione is null || opzioni.PianiSezione.Count != numeroStazioni)
        {
            diagnostica.Errore("Piani disallineati", "Il numero di piani sezione deve coincidere con il numero di stazioni.");
            return false;
        }

        for (int indice = 0; indice < opzioni.ValoriCorda.Count; indice++)
        {
            if (opzioni.ValoriCorda[indice] <= RhinoMath.ZeroTolerance)
            {
                diagnostica.Errore("Corda nulla", $"Il valore di corda alla stazione {indice} deve essere maggiore di zero.");
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Costruisce le guide longitudinali che attraversano le sezioni nodo per nodo.
    /// </summary>
    /// <remarks>
    /// Input: matrice dei punti per stazione e passo di campionamento dei nodi.
    /// Output: curve guida senza duplicati, con l'ultimo nodo sempre incluso anche quando
    /// il passo non ci arriva.
    /// </remarks>
    private static List<Curve> CostruisciGuideLongitudinali(
        List<IReadOnlyList<Point3d>> matricePuntiSezione,
        int passoGuide)
    {
        List<Curve> curveGuida = [];

        if (matricePuntiSezione.Count < 2)
            return curveGuida;

        int numeroNodi = matricePuntiSezione[0].Count;

        for (int indiceNodo = 0; indiceNodo < numeroNodi; indiceNodo += passoGuide)
            AggiungiGuida(matricePuntiSezione, indiceNodo, curveGuida);

        // Forza anche l'ultima guida, se il passo non ci arriva.
        int ultimoNodo = numeroNodi - 1;

        if (ultimoNodo >= 0 && ultimoNodo % passoGuide != 0)
            AggiungiGuida(matricePuntiSezione, ultimoNodo, curveGuida);

        return RimuoviCurveDuplicate(curveGuida);
    }

    /// <summary>
    /// Aggiunge la guida che attraversa tutte le sezioni in corrispondenza di un nodo.
    /// </summary>
    /// <remarks>
    /// Input: matrice dei punti per stazione, indice del nodo e lista di destinazione.
    /// Output: la curva viene aggiunta solo se valida.
    /// </remarks>
    private static void AggiungiGuida(
        List<IReadOnlyList<Point3d>> matricePuntiSezione,
        int indiceNodo,
        List<Curve> curveGuida)
    {
        List<Point3d> puntiGuida = new(matricePuntiSezione.Count);

        foreach (IReadOnlyList<Point3d> puntiSezione in matricePuntiSezione)
            puntiGuida.Add(puntiSezione[indiceNodo]);

        Curve curvaGuida = CostruisciCurvaInterpolata(puntiGuida, false);

        if (curvaGuida != null && curvaGuida.IsValid)
            curveGuida.Add(curvaGuida);
    }

    /// <summary>
    /// Costruisce la superficie dell'ala come rete fra sezioni e guide longitudinali.
    /// </summary>
    /// <remarks>
    /// Input: sezioni aperte, guide longitudinali, opzioni con le tolleranze, lista di
    /// destinazione e canale di diagnostica.
    /// Output: la superficie convertita in Brep viene aggiunta alla lista; ogni fallimento
    /// produce un avviso e lascia la lista invariata.
    /// </remarks>
    private static void CostruisciSuperficieNetwork(
        List<Curve> curveSezioneNetwork,
        List<Curve> curveGuida,
        OpzioniAla opzioni,
        List<Brep> superficiAla,
        IDiagnostica diagnostica)
    {
        if (curveSezioneNetwork.Count < 2)
        {
            diagnostica.Avviso("Rete incompleta", "Non ci sono abbastanza curve di sezione per costruire la superficie di rete.");
            return;
        }

        if (curveGuida.Count < 2)
        {
            diagnostica.Avviso("Rete incompleta", "Non ci sono abbastanza guide longitudinali per costruire la superficie di rete.");
            return;
        }

        const int continuitaSezioni = 0;
        const int bordoSezioni = 0;
        const int continuitaGuide = 0;
        const int bordoGuide = 0;

        NurbsSurface superficieNetwork = NurbsSurface.CreateNetworkSurface(
            curveSezioneNetwork,
            continuitaSezioni,
            bordoSezioni,
            curveGuida,
            continuitaGuide,
            bordoGuide,
            opzioni.TolleranzaAssoluta,
            opzioni.TolleranzaAssoluta,
            opzioni.TolleranzaAngolare,
            out int codiceErrore);

        if (superficieNetwork is null || !superficieNetwork.IsValid)
        {
            diagnostica.Avviso("Superficie non generata", $"La generazione della superficie di rete e fallita. Codice errore: {codiceErrore}.");
            return;
        }

        Brep brepNetwork = superficieNetwork.ToBrep();

        if (brepNetwork is null || !brepNetwork.IsValid)
        {
            diagnostica.Avviso("Conversione fallita", "La superficie di rete e stata creata ma la conversione in Brep non e riuscita.");
            return;
        }

        superficiAla.Add(brepNetwork);
    }
}
