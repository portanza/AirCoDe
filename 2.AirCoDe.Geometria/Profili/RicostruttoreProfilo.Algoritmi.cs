// Codice portato senza modifiche dal plugin Grasshopper 1, dove il contesto nullable
// non era attivo. Il nullable resta disattivato in questo file apposta: correggere le
// annotazioni significherebbe toccare gli algoritmi, e la forma delle curve prodotte
// deve restare identica a quella di AirCoDe. La validazione e l'orchestrazione, nel
// file gemello senza suffisso Algoritmi, girano invece con il nullable attivo.
#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AirCoDe2.Aeronautica.Geometria;
using AirCoDe2.Aeronautica.Profili;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe2.Geometria.Profili;

/// <summary>
/// Algoritmi di ricostruzione del profilo aerodinamico in geometria Rhino.
/// </summary>
/// <remarks>
/// Input: i rami estradosso e intradosso ricavati da un profilo importato, con i parametri
/// di taglio, fair, bulge e chiusura scelti dall'utente.
/// Output: le curve del profilo originale e ricostruito, i bordi e i punti di controllo.
/// Questi metodi sono stati portati senza modifiche dal componente Grasshopper 1
/// Airfoil_Component: la forma delle curve, e quindi il curvature graph, resta identica.
/// L'orchestrazione e la validazione stanno nell'altra meta della classe, in
/// RicostruttoreProfilo.cs.
/// </remarks>
public static partial class RicostruttoreProfilo
{

    /// <summary>
    /// Aggiunge una riga al log della pipeline se il log e attivo.
    /// </summary>
    /// <remarks>
    /// Input: log di destinazione (null nelle valutazioni intermedie che non devono produrre righe) e messaggio. Output: riga aggiunta in coda al log.
    /// </remarks>
    private static void RegistraLog(List<string> log, string messaggio)
    {
        log?.Add(messaggio);
    }

    /// <summary>
    /// Formatta un numero per il log con cultura invariante.
    /// </summary>
    private static string FormattaNumero(double valore)
    {
        return valore.ToString("0.#####", CultureInfo.InvariantCulture);
    }

    private static bool EstensioneProfiloSupportata(string percorsoFile)
    {
        string estensione = Path.GetExtension(percorsoFile);
        return estensione.Equals(".dat", StringComparison.OrdinalIgnoreCase)
            || estensione.Equals(".af", StringComparison.OrdinalIgnoreCase);
    }

    private static List<Point3d> ConvertiPuntiRhino(IEnumerable<Punto2D> punti)
    {
        return punti.Select(ConvertiPuntoRhino).ToList();
    }

    private static Point3d ConvertiPuntoRhino(Punto2D punto)
    {
        return new Point3d(punto.X, punto.Y, 0.0);
    }

    /// <summary>
    /// Raccoglie i due rami del profilo trasformati in coordinate Rhino.
    /// </summary>
    /// <remarks>
    /// Input: profilo aeronautico normalizzato e trasformazione di sezione. Output: ramo estradosso TE-LE e ramo intradosso LE-TE.
    /// </remarks>
    private static RamiProfilo CostruisciRamiProfilo(
        ProfiloAerodinamico profilo,
        SezioneProfiloAerodinamico sezione)
    {
        Point3d bordoEntrata = ConvertiPuntoRhino(sezione.TrasformaPunto(profilo.BordoEntrata));

        List<Point3d> estradosso = ConvertiPuntiRhino(profilo.EstradossoNormalizzato.Select(sezione.TrasformaPunto));
        estradosso.Reverse();
        List<Point3d> puntiEstradosso = new List<Point3d>();
        AggiungiPuntiSenzaDuplicati(puntiEstradosso, estradosso);
        AggiungiPuntoSeDistinto(puntiEstradosso, bordoEntrata);

        List<Point3d> intradosso = ConvertiPuntiRhino(profilo.IntradossoNormalizzato.Select(sezione.TrasformaPunto));
        if (intradosso.Count > 0 && intradosso[0].DistanceTo(bordoEntrata) <= RhinoMath.ZeroTolerance)
            intradosso.RemoveAt(0);

        List<Point3d> puntiIntradosso = new List<Point3d> { bordoEntrata };
        AggiungiPuntiSenzaDuplicati(puntiIntradosso, intradosso);
        AllineaBordoUscitaComune(puntiEstradosso, puntiIntradosso);

        return new RamiProfilo(puntiEstradosso, puntiIntradosso);
    }

    /// <summary>
    /// Garantisce che il profilo inizi e finisca sullo stesso punto del bordo d'uscita.
    /// </summary>
    /// <remarks>
    /// Input: ramo estradosso TE-LE e ramo intradosso LE-TE. Output: intradosso aggiornato con il TE dell'estradosso se i due TE hanno ascissa diversa.
    /// </remarks>
    private static void AllineaBordoUscitaComune(List<Point3d> puntiEstradosso, List<Point3d> puntiIntradosso)
    {
        if (puntiEstradosso == null || puntiEstradosso.Count == 0 || puntiIntradosso == null || puntiIntradosso.Count == 0)
            return;

        Point3d bordoUscitaEstradosso = puntiEstradosso[0];
        Point3d bordoUscitaIntradosso = puntiIntradosso[puntiIntradosso.Count - 1];
        bool ascissaDiversa = !BordiUscitaQuasiAllineatiVerticalmente(bordoUscitaEstradosso, bordoUscitaIntradosso);
        bool puntoMancante = bordoUscitaEstradosso.DistanceTo(bordoUscitaIntradosso) > RhinoMath.ZeroTolerance;

        if (ascissaDiversa && puntoMancante)
            puntiIntradosso.Add(bordoUscitaEstradosso);
    }

    /// <summary>
    /// Verifica se due punti del bordo d'uscita sono quasi allineati verticalmente.
    /// </summary>
    /// <remarks>
    /// Input: punto TE superiore e punto TE inferiore. Output: true se la differenza di ascissa e piccola rispetto alla distanza fra i due punti.
    /// </remarks>
    private static bool BordiUscitaQuasiAllineatiVerticalmente(Point3d primoPunto, Point3d secondoPunto)
    {
        double aperturaVerticale = Math.Abs(primoPunto.Y - secondoPunto.Y);
        double tolleranzaAscissa = Math.Max(10.0 * RhinoMath.ZeroTolerance, 0.02 * aperturaVerticale);
        return Math.Abs(primoPunto.X - secondoPunto.X) <= tolleranzaAscissa;
    }

    /// <summary>
    /// Unisce i punti dei due rami nella sequenza DAT usata dalla curva originale.
    /// </summary>
    /// <remarks>
    /// Input: punti estradosso TE-LE e intradosso LE-TE. Output: lista continua TE-LE-TE senza duplicare il bordo d'entrata.
    /// </remarks>
    private static List<Point3d> UnisciPuntiRami(RamiProfilo ramiProfilo)
    {
        List<Point3d> punti = new List<Point3d>();
        AggiungiPuntiSenzaDuplicati(punti, ramiProfilo.PuntiEstradosso);
        AggiungiPuntiSenzaDuplicati(punti, ramiProfilo.PuntiIntradosso.Skip(1));
        return punti;
    }

    /// <summary>
    /// Costruisce una curva Rhino interpolata sui punti originali del profilo.
    /// </summary>
    /// <remarks>
    /// Input: punti ordinati e grado richiesto. Output: curva interpolante; se Rhino non riesce a interpolare, restituisce una polilinea sugli stessi punti.
    /// </remarks>
    private static Curve CostruisciCurvaInterpolata(List<Point3d> punti, int grado)
    {
        if (punti == null || punti.Count < 2)
            return null;

        if (punti.Count == 2)
            return new LineCurve(punti[0], punti[1]);

        int gradoEffettivo = Math.Clamp(grado, 1, punti.Count - 1);
        Curve curvaInterpolata = Curve.CreateInterpolatedCurve(punti, gradoEffettivo);
        if (curvaInterpolata == null || !curvaInterpolata.IsValid)
            return new PolylineCurve(punti);

        return curvaInterpolata;
    }

    /// <summary>
    /// Ricostruisce il profilo aperto separando estradosso e intradosso e raccordandoli al bordo d'entrata.
    /// </summary>
    /// <remarks>
    /// Input: rami del profilo, grado richiesto, punti da togliere vicino a LE e TE gia risolti dal chiamante e tolleranza fair. Output: curva aperta TE-LE-TE dopo il fair; la chiusura al bordo d'uscita la applica <see cref="ApplicaChiusuraRichiesta"/>.
    /// </remarks>
    private static Curve RicostruisciProfilo(
        RamiProfilo ramiProfilo,
        Curve curvaProfiloOriginale,
        int grado,
        int puntiDaTogliereBordoEntrata,
        int puntiDaTogliereBordoUscita,
        double tolleranzaFairAssoluta,
        double bulgeBordoEntrataA,
        double bulgeBordoEntrataB,
        int puntiControlloRicostruzione,
        List<string> log)
    {
        Curve profiloAperto = CostruisciProfiloAperto(
            ramiProfilo,
            curvaProfiloOriginale,
            grado,
            puntiDaTogliereBordoEntrata,
            puntiDaTogliereBordoUscita,
            bulgeBordoEntrataA,
            bulgeBordoEntrataB,
            puntiControlloRicostruzione,
            log);
        if (profiloAperto == null || !profiloAperto.IsValid)
        {
            RegistraLog(log, "Ricostruzione fallita: uso l'interpolazione dei punti originali come profilo");
            return CostruisciCurvaInterpolata(UnisciPuntiRami(ramiProfilo), grado);
        }

        profiloAperto = ApplicaFairProfilo(profiloAperto, curvaProfiloOriginale, 5, tolleranzaFairAssoluta, "Fair profilo ricostruito", log);
        if (BordoUscitaCoincidente(profiloAperto))
        {
            RegistraLog(log, "Bordo uscita gia coincidente dopo la ricostruzione: curva chiusa direttamente");
            return ChiudiCurvaCoincidente(profiloAperto);
        }

        return profiloAperto;
    }

    /// <summary>
    /// Costruisce il profilo aperto con estradosso, raccordo del bordo d'entrata e intradosso.
    /// </summary>
    /// <remarks>
    /// Input: rami del profilo, curva originale, grado, tagli LE/TE e bulge del raccordo LE richiesti dall'utente. Output: curva aperta TE-LE-TE senza chiusura al bordo d'uscita.
    /// </remarks>
    private static Curve CostruisciProfiloAperto(
        RamiProfilo ramiProfilo,
        Curve curvaProfiloOriginale,
        int grado,
        int puntiDaTogliereBordoEntrata,
        int puntiDaTogliereBordoUscita,
        double bulgeBordoEntrataA,
        double bulgeBordoEntrataB,
        int puntiControlloRicostruzione,
        List<string> log)
    {
        Curve estradosso = RicostruisciRamoBezier(
            ramiProfilo.PuntiEstradosso,
            grado,
            puntiDaTogliereBordoUscita,
            puntiDaTogliereBordoEntrata,
            curvaProfiloOriginale,
            puntiControlloRicostruzione,
            "estradosso",
            log);
        Curve intradosso = RicostruisciRamoBezier(
            ramiProfilo.PuntiIntradosso,
            grado,
            puntiDaTogliereBordoEntrata,
            puntiDaTogliereBordoUscita,
            curvaProfiloOriginale,
            puntiControlloRicostruzione,
            "intradosso",
            log);
        if (estradosso == null || intradosso == null)
        {
            RegistraLog(log, "Ricostruzione dei rami fallita: uso l'interpolazione dei punti originali");
            return CostruisciCurvaInterpolata(UnisciPuntiRami(ramiProfilo), grado);
        }

        Curve raccordoBordoEntrata = CreaRaccordoBordoEntrata(estradosso, intradosso, curvaProfiloOriginale, bulgeBordoEntrataA, bulgeBordoEntrataB, log);
        if (raccordoBordoEntrata == null || !raccordoBordoEntrata.IsValid)
        {
            RegistraLog(log, "Raccordo bordo entrata fallito: uso l'interpolazione dei punti originali");
            return CostruisciCurvaInterpolata(UnisciPuntiRami(ramiProfilo), grado);
        }

        return CreaCurvaUnitaProfilo(new List<Curve>
        {
            estradosso,
            raccordoBordoEntrata,
            intradosso
        });
    }

    /// <summary>
    /// Unisce le parti del profilo e restituisce una NURBS unica quando Rhino riesce a convertirla.
    /// </summary>
    /// <remarks>
    /// Input: rami ricostruiti e raccordi. Output: curva finale unita, preferibilmente come NurbsCurve invece che come PolyCurve.
    /// </remarks>
    private static Curve CreaCurvaUnitaProfilo(IEnumerable<Curve> partiProfilo)
    {
        Curve[] curveUnite = Curve.JoinCurves(partiProfilo, RhinoMath.ZeroTolerance);
        if (curveUnite.Length == 0 || curveUnite[0] == null || !curveUnite[0].IsValid)
            return null;

        NurbsCurve curvaNurbs = curveUnite[0].ToNurbsCurve();
        return curvaNurbs != null && curvaNurbs.IsValid
            ? curvaNurbs
            : curveUnite[0];
    }

    /// <summary>
    /// Sceglie automaticamente quanti punti togliere vicino al bordo d'entrata.
    /// </summary>
    /// <remarks>
    /// Input: rami del profilo, curva originale, grado e taglio TE. Output: numero di punti LE con miglior compromesso fra distanza e curvatura.
    /// </remarks>
    private static int ScegliPuntiDaTogliereBordoEntrata(
        RamiProfilo ramiProfilo,
        Curve curvaProfiloOriginale,
        int grado,
        int puntiDaTogliereBordoUscita,
        double bulgeBordoEntrataA,
        double bulgeBordoEntrataB,
        int puntiControlloRicostruzione)
    {
        int sceltaMigliore = 2;
        double punteggioMigliore = double.MaxValue;
        double scalaProfilo = Math.Max(curvaProfiloOriginale?.GetLength() ?? 1.0, RhinoMath.ZeroTolerance);

        for (int puntiDaTogliere = 1; puntiDaTogliere <= 5; puntiDaTogliere++)
        {
            Curve profiloAperto = CostruisciProfiloAperto(
                ramiProfilo,
                curvaProfiloOriginale,
                grado,
                puntiDaTogliere,
                puntiDaTogliereBordoUscita,
                bulgeBordoEntrataA,
                bulgeBordoEntrataB,
                puntiControlloRicostruzione,
                null);

            if (profiloAperto == null || !profiloAperto.IsValid)
                continue;

            double punteggio = CalcolaPunteggioTaglioBordoEntrata(profiloAperto, curvaProfiloOriginale, scalaProfilo);
            if (punteggio < punteggioMigliore)
            {
                punteggioMigliore = punteggio;
                sceltaMigliore = puntiDaTogliere;
            }
        }

        return sceltaMigliore;
    }

    /// <summary>
    /// Calcola il punteggio usato per scegliere automaticamente il taglio del bordo d'entrata.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto candidato, curva originale e scala del profilo. Output: punteggio; valori piu bassi indicano distanza minore e curvatura piu regolare.
    /// </remarks>
    private static double CalcolaPunteggioTaglioBordoEntrata(Curve profiloAperto, Curve curvaProfiloOriginale, double scalaProfilo)
    {
        double distanza = CalcolaDistanzaMassimaDaCurva(profiloAperto, curvaProfiloOriginale);
        int discontinuitaCurvatura = ContaDiscontinuitaCurvatura(profiloAperto);
        double variazioneCurvatura = CalcolaVariazioneCurvaturaVicinoAlBordoEntrata(profiloAperto, scalaProfilo);

        return distanza
            + discontinuitaCurvatura * 0.05 * scalaProfilo
            + variazioneCurvatura * 0.002 * scalaProfilo;
    }

    /// <summary>
    /// Sceglie se usare il profilo ricostruito o mantenere la curva originale quando la ricostruzione peggiora il bordo d'entrata o si allontana troppo.
    /// </summary>
    /// <remarks>
    /// Input: curva originale, curva ricostruita, tolleranza di ricostruzione come frazione della corda (0 = controllo distanza disattivato) e lunghezza della corda. Output: curva ricostruita se resta fedele e migliora la curvatura, altrimenti curva sui punti originali.
    /// </remarks>
    private static Curve ScegliProfiloFinale(
        Curve curvaProfiloOriginale,
        Curve curvaProfiloOriginaleCostruttiva,
        Curve curvaProfiloRicostruita,
        int modalitaChiusura,
        double bulgeBordoUscitaA,
        double bulgeBordoUscitaB,
        double tolleranzaRicostruzione,
        double lunghezzaCorda,
        List<string> log,
        out string messaggioScelta)
    {
        double scalaProfilo = Math.Max(curvaProfiloOriginale.GetLength(), RhinoMath.ZeroTolerance);
        PunteggioCurvatura punteggioOriginale = CalcolaPunteggioCurvaturaBordoEntrata(curvaProfiloOriginale, scalaProfilo);
        PunteggioCurvatura punteggioRicostruito = CalcolaPunteggioCurvaturaBordoEntrata(curvaProfiloRicostruita, scalaProfilo);
        bool costruttivaValida = curvaProfiloOriginaleCostruttiva != null && curvaProfiloOriginaleCostruttiva.IsValid;
        double corda = Math.Max(lunghezzaCorda, RhinoMath.ZeroTolerance);
        double distanzaRicostruita = CalcolaDistanzaMassimaDaCurva(curvaProfiloRicostruita, curvaProfiloOriginale);
        bool ricostruzioneTroppoLontana = tolleranzaRicostruzione > 0.0 && distanzaRicostruita > tolleranzaRicostruzione * corda;
        bool usaOriginale = costruttivaValida
            && (ricostruzioneTroppoLontana || punteggioOriginale.CompareTo(punteggioRicostruito) < 0);

        RegistraLog(log, $"Confronto curvatura bordo entrata: originale {punteggioOriginale.CambiConcavita} cambi di concavita, ricostruita {punteggioRicostruito.CambiConcavita}");
        RegistraLog(log, string.Format(
            CultureInfo.InvariantCulture,
            "Distanza ricostruita dall'originale: {0:0.###}% corda (soglia {1:0.###}%{2})",
            100.0 * distanzaRicostruita / corda,
            100.0 * tolleranzaRicostruzione,
            tolleranzaRicostruzione > 0.0 ? string.Empty : ", controllo disattivato"));
        RegistraLog(log, usaOriginale
            ? ricostruzioneTroppoLontana
                ? "Scelta: curva sui punti originali (ricostruzione oltre tolleranza)"
                : "Scelta: curva sui punti originali (curvatura migliore al bordo entrata)"
            : "Scelta: curva ricostruita");

        messaggioScelta = usaOriginale
            ? ricostruzioneTroppoLontana
                ? string.Format(CultureInfo.InvariantCulture, "Orig Dist {0:0.###}%c", 100.0 * distanzaRicostruita / corda)
                : $"Orig Curv {punteggioOriginale.CambiConcavita}/{punteggioRicostruito.CambiConcavita}"
            : $"Rebuild Curv {punteggioRicostruito.CambiConcavita}/{punteggioOriginale.CambiConcavita}";

        Curve curvaScelta = usaOriginale
            ? curvaProfiloOriginaleCostruttiva
            : curvaProfiloRicostruita;

        return ApplicaChiusuraRichiesta(curvaScelta, modalitaChiusura, curvaProfiloOriginale, bulgeBordoUscitaA, bulgeBordoUscitaB, log);
    }

    /// <summary>
    /// Costruisce una candidata basata sui punti originali ma con i tagli richiesti ai bordi.
    /// </summary>
    /// <remarks>
    /// Input: rami originali, curva originale, grado, punti da togliere a LE/TE e tolleranza fair. Output: curva aperta che conserva la curvatura originale e rispetta i tagli costruttivi.
    /// </remarks>
    private static Curve CostruisciProfiloOriginaleCostruttivo(
        RamiProfilo ramiProfilo,
        Curve curvaProfiloOriginale,
        int grado,
        int puntiDaTogliereBordoEntrata,
        int puntiDaTogliereBordoUscita,
        double tolleranzaFairAssoluta,
        List<string> log)
    {
        List<Point3d> estradosso = TagliaEstremiRamo(ramiProfilo.PuntiEstradosso, puntiDaTogliereBordoUscita, puntiDaTogliereBordoEntrata);
        List<Point3d> intradosso = TagliaEstremiRamo(ramiProfilo.PuntiIntradosso, puntiDaTogliereBordoEntrata, puntiDaTogliereBordoUscita);
        List<Point3d> punti = new List<Point3d>();
        AggiungiPuntiSenzaDuplicati(punti, estradosso);
        AggiungiPuntiSenzaDuplicati(punti, intradosso.Skip(1));

        Curve curva = CostruisciCurvaInterpolata(punti, grado);
        return curva != null && curva.IsValid
            ? ApplicaFairProfilo(curva, curvaProfiloOriginale, 5, tolleranzaFairAssoluta, "Fair curva sui punti originali", log)
            : null;
    }

    /// <summary>
    /// Applica la chiusura richiesta dall'utente alla curva scelta dal confronto di curvatura.
    /// </summary>
    /// <remarks>
    /// Input: curva scelta, modalita di chiusura e curva originale di riferimento. Output: curva aperta, chiusa con linea, blend di tangenza o blend di curvatura.
    /// </remarks>
    private static Curve ApplicaChiusuraRichiesta(Curve curvaScelta, int modalitaChiusura, Curve curvaProfiloOriginale, double bulgeBordoUscitaA, double bulgeBordoUscitaB, List<string> log)
    {
        if (curvaScelta == null || !curvaScelta.IsValid)
            return curvaScelta;

        if (BordoUscitaCoincidente(curvaScelta))
        {
            RegistraLog(log, "Chiusura: estremi del bordo uscita gia coincidenti, curva chiusa senza raccordo");
            return ChiudiCurvaCoincidente(curvaScelta);
        }

        if (modalitaChiusura == 0)
        {
            RegistraLog(log, "Chiusura: nessuna (modalita 0), curva lasciata aperta");
            return curvaScelta;
        }

        if (modalitaChiusura >= 2)
            curvaScelta = PreservaTangenzeBordoUscita(curvaScelta, curvaProfiloOriginale, log);

        Curve raccordoBordoUscita = CreaChiusuraBordoUscita(curvaScelta, modalitaChiusura, curvaProfiloOriginale, bulgeBordoUscitaA, bulgeBordoUscitaB, log);
        if (raccordoBordoUscita == null || !raccordoBordoUscita.IsValid)
        {
            RegistraLog(log, "Chiusura fallita: curva lasciata aperta");
            return curvaScelta;
        }

        Curve curvaChiusa = CreaCurvaUnitaProfilo(new[] { curvaScelta, raccordoBordoUscita });
        if (curvaChiusa != null && curvaChiusa.IsValid)
        {
            RegistraLog(log, $"Chiusura completata: modalita {modalitaChiusura} ({(modalitaChiusura == 1 ? "linea" : modalitaChiusura == 2 ? "tangenza" : "curvatura")})");
            return curvaChiusa;
        }

        RegistraLog(log, "Unione della chiusura fallita: curva lasciata aperta");
        return curvaScelta;
    }

    /// <summary>
    /// Riporta le tangenze del bordo d'uscita della curva scelta a quelle del profilo originale.
    /// </summary>
    /// <remarks>
    /// Input: curva aperta TE-LE-TE e curva originale di riferimento. Output: curva con tangenza iniziale e finale riallineate ai dati, cosi il blend di chiusura al TE aggancia le direzioni vere del profilo e non quelle alterate dalla ricostruzione.
    /// </remarks>
    private static Curve PreservaTangenzeBordoUscita(Curve curvaScelta, Curve curvaProfiloOriginale, List<string> log)
    {
        if (curvaScelta == null || !curvaScelta.IsValid || curvaProfiloOriginale == null || !curvaProfiloOriginale.IsValid)
            return curvaScelta;

        NurbsCurve curvaNurbs = curvaScelta.ToNurbsCurve();
        if (curvaNurbs == null || !curvaNurbs.IsValid)
            return curvaScelta;

        bool inizioAllineato = AllineaTangenteEstremo(curvaNurbs, curvaProfiloOriginale, impostaFine: false);
        bool fineAllineata = AllineaTangenteEstremo(curvaNurbs, curvaProfiloOriginale, impostaFine: true);
        RegistraLog(log, $"Tangenze bordo uscita riallineate all'originale prima della chiusura: inizio {(inizioAllineato ? "si" : "no")}, fine {(fineAllineata ? "si" : "no")}");

        return (inizioAllineato || fineAllineata) && curvaNurbs.IsValid
            ? curvaNurbs
            : curvaScelta;
    }

    /// <summary>
    /// Impone su un estremo della curva la tangente letta dal profilo originale nello stesso punto.
    /// </summary>
    /// <remarks>
    /// Input: curva NURBS da correggere, curva originale di riferimento e scelta inizio/fine. Output: true se la tangente e stata imposta senza spostare il punto estremo.
    /// </remarks>
    private static bool AllineaTangenteEstremo(NurbsCurve curva, Curve curvaProfiloOriginale, bool impostaFine)
    {
        Point3d puntoEstremo = impostaFine ? curva.PointAtEnd : curva.PointAtStart;
        if (!curvaProfiloOriginale.ClosestPoint(puntoEstremo, out double parametroOriginale))
            return false;

        Vector3d tangenteOriginale = curvaProfiloOriginale.TangentAt(parametroOriginale);
        Vector3d tangenteAttuale = impostaFine ? curva.TangentAtEnd : curva.TangentAtStart;
        if (!tangenteOriginale.Unitize() || !tangenteAttuale.Unitize())
            return false;

        if (tangenteOriginale * tangenteAttuale < 0.0)
            tangenteOriginale.Reverse();

        return curva.SetEndCondition(
            impostaFine,
            NurbsCurve.NurbsCurveEndConditionType.Tangency,
            puntoEstremo,
            tangenteOriginale);
    }

    /// <summary>
    /// Calcola il punteggio della curva di curvatura nella zona del bordo d'entrata.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo e scala del profilo. Output: numero cambi di concavita e rugosita della curva di curvatura.
    /// </remarks>
    private static PunteggioCurvatura CalcolaPunteggioCurvaturaBordoEntrata(Curve curva, double scalaProfilo)
    {
        List<Point3d> curvaAnalisi = EstraiCurvaAnalisiCurvaturaVicinoAlBordoEntrata(curva, scalaProfilo);
        if (curvaAnalisi.Count < 3)
            return new PunteggioCurvatura(int.MaxValue, double.MaxValue);

        int cambiConcavita = ContaCambiConcavitaPolilinea(curvaAnalisi);
        double rugosita = CalcolaRugositaPolilinea(curvaAnalisi, scalaProfilo);
        return new PunteggioCurvatura(cambiConcavita, rugosita);
    }

    /// <summary>
    /// Estrae una polilinea equivalente alla curva di analisi della curvatura vicino al bordo d'entrata.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo e scala geometrica. Output: punti finali dei vettori di curvatura, usati come curva di analisi.
    /// </remarks>
    private static List<Point3d> EstraiCurvaAnalisiCurvaturaVicinoAlBordoEntrata(Curve curva, double scalaProfilo)
    {
        double[] parametri = EstraiParametriCampionamento(curva, 81);
        List<Point3d> punti = parametri.Select(curva.PointAt).ToList();
        List<Point3d> curvaAnalisi = new List<Point3d>();
        if (punti.Count < 5)
            return curvaAnalisi;

        int indiceBordoEntrata = TrovaIndiceAscissaMinima(punti);
        int inizio = Math.Max(0, indiceBordoEntrata - 12);
        int fine = Math.Min(punti.Count - 1, indiceBordoEntrata + 12);
        double scalaCurvatura = scalaProfilo * scalaProfilo * 0.025;

        for (int i = inizio; i <= fine; i++)
            curvaAnalisi.Add(punti[i] + curva.CurvatureAt(parametri[i]) * scalaCurvatura);

        return curvaAnalisi;
    }

    /// <summary>
    /// Conta i cambi di concavita sulla polilinea di analisi della curvatura.
    /// </summary>
    /// <remarks>
    /// Input: punti della curva di analisi. Output: numero di inversioni del segno della curvatura discreta.
    /// </remarks>
    private static int ContaCambiConcavitaPolilinea(List<Point3d> punti)
    {
        int cambi = 0;
        int segnoPrecedente = 0;

        for (int i = 1; i < punti.Count - 1; i++)
        {
            Vector3d prima = punti[i] - punti[i - 1];
            Vector3d seconda = punti[i + 1] - punti[i];
            double prodottoVettoriale = prima.X * seconda.Y - prima.Y * seconda.X;
            int segno = SegnoConTolleranza(prodottoVettoriale, prima.Length * seconda.Length);
            if (segno == 0)
                continue;

            if (segnoPrecedente != 0 && segno != segnoPrecedente)
                cambi++;

            segnoPrecedente = segno;
        }

        return cambi;
    }

    /// <summary>
    /// Calcola la rugosita della curva di analisi della curvatura.
    /// </summary>
    /// <remarks>
    /// Input: punti della curva di analisi e scala del profilo. Output: somma normalizzata delle variazioni angolari.
    /// </remarks>
    private static double CalcolaRugositaPolilinea(List<Point3d> punti, double scalaProfilo)
    {
        double rugosita = 0.0;
        for (int i = 1; i < punti.Count - 1; i++)
        {
            Vector3d prima = punti[i] - punti[i - 1];
            Vector3d seconda = punti[i + 1] - punti[i];
            if (!prima.Unitize() || !seconda.Unitize())
                continue;

            rugosita += 1.0 - Math.Clamp(prima * seconda, -1.0, 1.0);
        }

        return rugosita;
    }

    /// <summary>
    /// Conta le discontinuita di curvatura rilevate da Rhino sulla curva aperta candidata.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo aperto. Output: numero di punti in cui Rhino rileva perdita di continuita G2.
    /// </remarks>
    private static int ContaDiscontinuitaCurvatura(Curve curva)
    {
        int conteggio = 0;
        double parametro = curva.Domain.T0;
        double fine = curva.Domain.T1;
        double passo = curva.Domain.Length * 1e-8;

        while (curva.GetNextDiscontinuity(Continuity.G2_continuous, parametro, fine, out double parametroDiscontinuita))
        {
            if (parametroDiscontinuita > curva.Domain.T0 + passo && parametroDiscontinuita < curva.Domain.T1 - passo)
                conteggio++;

            parametro = parametroDiscontinuita + passo;
            if (parametro >= fine)
                break;
        }

        return conteggio;
    }

    /// <summary>
    /// Misura quanto varia la curvatura nella zona del bordo d'entrata.
    /// </summary>
    /// <remarks>
    /// Input: curva candidata e scala del profilo. Output: somma normalizzata dei salti di curvatura attorno al punto di ascissa minima.
    /// </remarks>
    private static double CalcolaVariazioneCurvaturaVicinoAlBordoEntrata(Curve curva, double scalaProfilo)
    {
        double[] parametri = EstraiParametriCampionamento(curva, 81);
        List<Point3d> punti = parametri.Select(curva.PointAt).ToList();
        if (punti.Count < 5)
            return double.MaxValue;

        int indiceBordoEntrata = TrovaIndiceAscissaMinima(punti);
        int inizio = Math.Max(0, indiceBordoEntrata - 8);
        int fine = Math.Min(punti.Count - 1, indiceBordoEntrata + 8);
        Vector3d curvaturaPrecedente = Vector3d.Unset;
        double variazione = 0.0;

        for (int i = inizio; i <= fine; i++)
        {
            Vector3d curvatura = curva.CurvatureAt(parametri[i]);
            if (curvaturaPrecedente.IsValid)
                variazione += (curvatura - curvaturaPrecedente).Length * scalaProfilo;

            curvaturaPrecedente = curvatura;
        }

        return variazione;
    }

    /// <summary>
    /// Applica il fair di Rhino piu volte alla curva finale senza accettare deformazioni eccessive.
    /// </summary>
    /// <remarks>
    /// Input: profilo ricostruito, curva originale di riferimento, numero di passate fair e tolleranza in unita modello con lo stesso significato del comando Fair di Rhino. Output: curva fair se resta entro tolleranza dall'originale, altrimenti la curva di partenza; con tolleranza zero il fair e disattivato.
    /// </remarks>
    private static Curve ApplicaFairProfilo(Curve curvaProfilo, Curve curvaProfiloOriginale, int numeroPassate, double tolleranzaDistanza, string etichetta, List<string> log)
    {
        if (curvaProfilo == null || !curvaProfilo.IsValid || numeroPassate <= 0 || tolleranzaDistanza <= 0.0)
        {
            if (tolleranzaDistanza <= 0.0)
                RegistraLog(log, $"{etichetta}: disattivato (tolleranza 0)");

            return curvaProfilo;
        }

        Curve curvaFair = curvaProfilo;
        double tolleranzaAngolo = RhinoMath.ToRadians(1.0);
        int passateAccettate = 0;

        for (int i = 0; i < numeroPassate; i++)
        {
            Curve candidata = curvaFair.Fair(
                tolleranzaDistanza,
                tolleranzaAngolo,
                1,
                1,
                10);

            if (candidata == null || !candidata.IsValid)
                break;

            if (CalcolaDistanzaMassimaDaCurva(candidata, curvaProfiloOriginale) > tolleranzaDistanza)
                break;

            curvaFair = candidata;
            passateAccettate++;
        }

        RegistraLog(log, $"{etichetta}: {passateAccettate} passate accettate su {numeroPassate}, scostamento dall'originale {FormattaNumero(CalcolaDistanzaMassimaDaCurva(curvaFair, curvaProfiloOriginale))}");

        return curvaFair;
    }

    /// <summary>
    /// Ricostruisce un ramo con il numero di punti di controllo richiesto e sceglie la soluzione piu vicina al profilo originale.
    /// </summary>
    /// <remarks>
    /// Input: punti del ramo ordinati, grado richiesto, punti da togliere a inizio/fine ramo, curva originale e punti di controllo della ricostruzione. Output: curva ricostruita del ramo, oppure null se non ci sono abbastanza punti. Con 9 punti di controllo si ottiene la Bezier singola storica.
    /// </remarks>
    private static Curve RicostruisciRamoBezier(
        List<Point3d> puntiRamo,
        int grado,
        int puntiDaTogliereInizio,
        int puntiDaTogliereFine,
        Curve curvaProfiloOriginale,
        int puntiControlloRicostruzione,
        string nomeRamo,
        List<string> log)
    {
        List<Point3d> puntiTagliati = TagliaEstremiRamo(puntiRamo, puntiDaTogliereInizio, puntiDaTogliereFine);
        Curve curvaRamo = CostruisciCurvaInterpolata(puntiTagliati, grado);
        if (curvaRamo == null || !curvaRamo.IsValid)
        {
            RegistraLog(log, $"Ramo {nomeRamo}: interpolazione fallita");
            return null;
        }

        int puntiControllo = Math.Max(4, puntiControlloRicostruzione);
        int gradoRicostruzione = Math.Min(8, puntiControllo - 1);

        List<Curve> candidate = new List<Curve>();
        Curve curvaRicostruita = curvaRamo.Rebuild(puntiControllo, gradoRicostruzione, preserveTangents: true);
        if (curvaRicostruita != null && curvaRicostruita.IsValid)
            candidate.Add(curvaRicostruita);

        Curve curvaRicostruitaSenzaTangenti = curvaRamo.Rebuild(puntiControllo, gradoRicostruzione, preserveTangents: false);
        if (curvaRicostruitaSenzaTangenti != null && curvaRicostruitaSenzaTangenti.IsValid)
            candidate.Add(curvaRicostruitaSenzaTangenti);

        List<Point3d> puntiBezier = CampionaPuntiEquidistanti(curvaRamo, puntiControllo);
        Curve curvaBezier = NurbsCurve.Create(false, gradoRicostruzione, puntiBezier);
        if (curvaBezier != null && curvaBezier.IsValid)
            candidate.Add(curvaBezier);

        Curve curvaScelta = ScegliCurvaPiuVicina(candidate, curvaProfiloOriginale);
        if (curvaScelta == null)
        {
            RegistraLog(log, $"Ramo {nomeRamo}: nessuna candidata valida");
            return null;
        }

        string tipoCandidata = curvaScelta == curvaRicostruita
            ? "rebuild con tangenti"
            : curvaScelta == curvaRicostruitaSenzaTangenti
                ? "rebuild senza tangenti"
                : "campionata per punti di controllo";
        RegistraLog(log, $"Ramo {nomeRamo}: {puntiTagliati.Count} punti -> {puntiControllo} punti di controllo grado {gradoRicostruzione}, candidata: {tipoCandidata}, scostamento {FormattaNumero(CalcolaDistanzaMassimaDaCurva(curvaScelta, curvaProfiloOriginale))}");

        return curvaScelta;
    }

    /// <summary>
    /// Crea il raccordo al bordo d'entrata usando il verso corretto richiesto da RhinoCommon.
    /// </summary>
    /// <remarks>
    /// Input: estradosso TE-LE, intradosso LE-TE e bulge richiesti dall'utente (0 = automatico). Output: raccordo G2 fra fine estradosso e inizio intradosso.
    /// </remarks>
    private static Curve CreaRaccordoBordoEntrata(
        Curve estradosso,
        Curve intradosso,
        Curve curvaProfiloOriginale,
        double bulgeRichiestoA,
        double bulgeRichiestoB,
        List<string> log)
    {
        return CreaBlendPiuVicinoAllaCurvaOriginale(
            estradosso,
            intradosso,
            BlendContinuity.Curvature,
            curvaProfiloOriginale,
            bulgeRichiestoA,
            bulgeRichiestoB,
            "Raccordo bordo entrata",
            log);
    }

    /// <summary>
    /// Toglie il numero richiesto di punti all'inizio e alla fine del ramo.
    /// </summary>
    /// <remarks>
    /// Input: punti del ramo e numero di punti da togliere a inizio/fine. Output: lista tagliata; se il ramo e troppo corto restituisce la lista originale.
    /// </remarks>
    private static List<Point3d> TagliaEstremiRamo(
        List<Point3d> puntiRamo,
        int puntiDaTogliereInizio,
        int puntiDaTogliereFine)
    {
        if (puntiRamo == null || puntiDaTogliereInizio + puntiDaTogliereFine <= 0)
            return puntiRamo;

        int puntiTotaliDaTogliere = puntiDaTogliereInizio + puntiDaTogliereFine;
        if (puntiRamo.Count <= puntiTotaliDaTogliere)
            return puntiRamo;

        return puntiRamo
            .Skip(puntiDaTogliereInizio)
            .Take(puntiRamo.Count - puntiTotaliDaTogliere)
            .ToList();
    }

    /// <summary>
    /// Campiona punti equidistanti lungo una curva.
    /// </summary>
    /// <remarks>
    /// Input: curva e numero di punti richiesti. Output: punti sulla curva distribuiti per lunghezza.
    /// </remarks>
    private static List<Point3d> CampionaPuntiEquidistanti(Curve curva, int numeroPunti)
    {
        double[] parametri = curva.DivideByCount(numeroPunti - 1, includeEnds: true);
        if (parametri != null && parametri.Length == numeroPunti)
            return parametri.Select(curva.PointAt).ToList();

        return EstraiPuntiPassantiSuCurva(curva, numeroPunti);
    }

    /// <summary>
    /// Crea la chiusura al bordo d'uscita secondo l'input dell'utente.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto TE-LE-TE, modalita di chiusura e bulge richiesti dall'utente (0 = automatico). Output: nessuna chiusura, segmento, blend di tangenza o blend di curvatura.
    /// </remarks>
    private static Curve CreaChiusuraBordoUscita(
        Curve profiloAperto,
        int modalitaChiusura,
        Curve curvaProfiloOriginale,
        double bulgeRichiestoA,
        double bulgeRichiestoB,
        List<string> log)
    {
        if (modalitaChiusura <= 0)
            return null;

        if (modalitaChiusura == 1)
        {
            RegistraLog(log, "Chiusura bordo uscita: segmento lineare");
            return new LineCurve(profiloAperto.PointAtEnd, profiloAperto.PointAtStart);
        }

        BlendContinuity continuita = modalitaChiusura == 2
            ? BlendContinuity.Tangency
            : BlendContinuity.Curvature;

        if (BordoUscitaStessaAscissa(profiloAperto))
        {
            double bulgeA = bulgeRichiestoA > 0.0 ? bulgeRichiestoA : 1.0;
            double bulgeB = bulgeRichiestoB > 0.0 ? bulgeRichiestoB : 1.0;
            RegistraLog(log, $"Chiusura bordo uscita: blend diretto (estremi allineati verticalmente), bulge A {FormattaNumero(bulgeA)}, bulge B {FormattaNumero(bulgeB)}");
            return Curve.CreateBlendCurve(
                profiloAperto,
                profiloAperto,
                continuita,
                bulgeA,
                bulgeB);
        }

        return CreaBlendBordoUscitaPiuStabile(
            profiloAperto,
            continuita,
            curvaProfiloOriginale,
            bulgeRichiestoA,
            bulgeRichiestoB,
            log);
    }

    /// <summary>
    /// Verifica se i due estremi del bordo d'uscita coincidono geometricamente.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto. Output: true se inizio e fine curva sono lo stesso punto entro tolleranza Rhino.
    /// </remarks>
    private static bool BordoUscitaCoincidente(Curve profiloAperto)
    {
        return profiloAperto.PointAtStart.DistanceTo(profiloAperto.PointAtEnd) <= RhinoMath.ZeroTolerance;
    }

    /// <summary>
    /// Chiude una curva i cui estremi coincidono senza aggiungere raccordi o segmenti.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto con estremi coincidenti. Output: copia chiusa geometricamente se Rhino riesce, altrimenti curva originale.
    /// </remarks>
    private static Curve ChiudiCurvaCoincidente(Curve profiloAperto)
    {
        Curve profiloChiuso = profiloAperto.DuplicateCurve();
        return profiloChiuso.MakeClosed(RhinoMath.ZeroTolerance)
            ? profiloChiuso
            : profiloAperto;
    }

    /// <summary>
    /// Verifica se i due estremi del bordo d'uscita hanno la stessa ascissa senza coincidere.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto. Output: true se start/end hanno stessa X ma punto diverso.
    /// </remarks>
    private static bool BordoUscitaStessaAscissa(Curve profiloAperto)
    {
        bool quasiAllineatiVerticalmente = BordiUscitaQuasiAllineatiVerticalmente(
            profiloAperto.PointAtStart,
            profiloAperto.PointAtEnd);

        return quasiAllineatiVerticalmente && !BordoUscitaCoincidente(profiloAperto);
    }

    /// <summary>
    /// Crea il raccordo al bordo d'uscita evitando rigonfiamenti fuori dal corridoio verticale dei due estremi TE.
    /// </summary>
    /// <remarks>
    /// Input: profilo aperto, continuita richiesta, curva originale e bulge richiesti dall'utente (0 = ricerca automatica su quel lato). Output: raccordo TE piu vicino all'originale senza pancette verticali.
    /// </remarks>
    private static Curve CreaBlendBordoUscitaPiuStabile(
        Curve profiloAperto,
        BlendContinuity continuita,
        Curve curvaProfiloOriginale,
        double bulgeRichiestoA,
        double bulgeRichiestoB,
        List<string> log)
    {
        double[] valoriBulgeA = ValoriBulgeCandidati(bulgeRichiestoA);
        double[] valoriBulgeB = ValoriBulgeCandidati(bulgeRichiestoB);
        Curve raccordoMigliore = null;
        double punteggioMigliore = double.MaxValue;
        double bulgeMiglioreA = 0.0;
        double bulgeMiglioreB = 0.0;
        double scalaProfilo = Math.Max(curvaProfiloOriginale?.GetLength() ?? 1.0, RhinoMath.ZeroTolerance);

        foreach (double bulgeA in valoriBulgeA)
        {
            foreach (double bulgeB in valoriBulgeB)
            {
                Curve raccordo = Curve.CreateBlendCurve(
                    profiloAperto,
                    profiloAperto,
                    continuita,
                    bulgeA,
                    bulgeB);

                if (raccordo == null || !raccordo.IsValid)
                    continue;

                double distanza = CalcolaDistanzaMassimaDaCurva(raccordo, curvaProfiloOriginale);
                double erroreContinuita = CalcolaErroreContinuitaRaccordo(profiloAperto, raccordo, profiloAperto, continuita, scalaProfilo);
                double uscitaVerticale = CalcolaUscitaVerticaleBordoUscita(raccordo, profiloAperto);
                double variazioneCurvatura = CalcolaVariazioneCurvatura(raccordo, scalaProfilo);
                int cambiConcavita = ContaCambiConcavita(raccordo);
                double punteggio = distanza
                    + erroreContinuita * scalaProfilo
                    + uscitaVerticale * 25.0
                    + variazioneCurvatura * 0.002 * scalaProfilo
                    + cambiConcavita * 0.02 * scalaProfilo;

                if (punteggio < punteggioMigliore)
                {
                    punteggioMigliore = punteggio;
                    raccordoMigliore = raccordo;
                    bulgeMiglioreA = bulgeA;
                    bulgeMiglioreB = bulgeB;
                }
            }
        }

        RegistraLog(log, raccordoMigliore != null
            ? $"Chiusura bordo uscita: bulge A {FormattaNumero(bulgeMiglioreA)}{(bulgeRichiestoA > 0.0 ? " (fisso)" : string.Empty)}, bulge B {FormattaNumero(bulgeMiglioreB)}{(bulgeRichiestoB > 0.0 ? " (fisso)" : string.Empty)}"
            : "Chiusura bordo uscita: nessun raccordo valido");

        return raccordoMigliore;
    }

    /// <summary>
    /// Restituisce i valori di bulge da provare per un lato del blend.
    /// </summary>
    /// <remarks>
    /// Input: bulge richiesto dall'utente. Output: solo quel valore se maggiore di zero, altrimenti la griglia della ricerca automatica.
    /// </remarks>
    private static double[] ValoriBulgeCandidati(double bulgeRichiesto)
    {
        return bulgeRichiesto > 0.0
            ? new[] { bulgeRichiesto }
            : new[] { 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 };
    }

    /// <summary>
    /// Misura la variazione complessiva della curvatura lungo una curva.
    /// </summary>
    /// <remarks>
    /// Input: curva da analizzare e scala del profilo. Output: somma normalizzata delle variazioni di curvatura fra campioni consecutivi.
    /// </remarks>
    private static double CalcolaVariazioneCurvatura(Curve curva, double scalaProfilo)
    {
        if (curva == null || !curva.IsValid)
            return double.MaxValue;

        Vector3d curvaturaPrecedente = Vector3d.Unset;
        double variazione = 0.0;
        const int campioni = 32;

        for (int i = 0; i <= campioni; i++)
        {
            double parametro = curva.Domain.ParameterAt(i / (double)campioni);
            Vector3d curvatura = curva.CurvatureAt(parametro);

            if (curvaturaPrecedente.IsValid)
                variazione += (curvatura - curvaturaPrecedente).Length * scalaProfilo;

            curvaturaPrecedente = curvatura;
        }

        return variazione;
    }

    /// <summary>
    /// Conta i cambi di concavita usando il segno della curvatura planare.
    /// </summary>
    /// <remarks>
    /// Input: curva da analizzare. Output: numero di cambi di segno della curvatura nel piano XY.
    /// </remarks>
    private static int ContaCambiConcavita(Curve curva)
    {
        if (curva == null || !curva.IsValid)
            return int.MaxValue;

        int cambi = 0;
        int segnoPrecedente = 0;
        const int campioni = 32;

        for (int i = 0; i <= campioni; i++)
        {
            double parametro = curva.Domain.ParameterAt(i / (double)campioni);
            Vector3d tangente = curva.TangentAt(parametro);
            Vector3d curvatura = curva.CurvatureAt(parametro);
            double curvaturaPlanare = tangente.X * curvatura.Y - tangente.Y * curvatura.X;
            int segno = SegnoConTolleranza(curvaturaPlanare, tangente.Length * curvatura.Length);

            if (segno == 0)
                continue;

            if (segnoPrecedente != 0 && segno != segnoPrecedente)
                cambi++;

            segnoPrecedente = segno;
        }

        return cambi;
    }

    /// <summary>
    /// Restituisce il segno di un valore ignorando il rumore numerico.
    /// </summary>
    /// <remarks>
    /// Input: valore scalare e grandezza di riferimento nella stessa unita. Output: -1, 0 o 1 con tolleranza relativa al riferimento, cosi il conteggio non dipende dalla corda.
    /// </remarks>
    private static int SegnoConTolleranza(double valore, double grandezzaRiferimento)
    {
        double tolleranza = Math.Max(1e-12, 1e-6 * Math.Abs(grandezzaRiferimento));
        if (valore > tolleranza)
            return 1;

        if (valore < -tolleranza)
            return -1;

        return 0;
    }

    /// <summary>
    /// Misura quanto una curva esce sopra o sotto il corridoio verticale definito dagli estremi del bordo d'uscita.
    /// </summary>
    /// <remarks>
    /// Input: curva da controllare e profilo aperto con estremi TE. Output: massima uscita verticale oltre i due estremi TE.
    /// </remarks>
    private static double CalcolaUscitaVerticaleBordoUscita(Curve curva, Curve profiloAperto)
    {
        if (curva == null || !curva.IsValid || profiloAperto == null || !profiloAperto.IsValid)
            return double.MaxValue;

        double yMinima = Math.Min(profiloAperto.PointAtStart.Y, profiloAperto.PointAtEnd.Y);
        double yMassima = Math.Max(profiloAperto.PointAtStart.Y, profiloAperto.PointAtEnd.Y);
        double margine = Math.Max(profiloAperto.PointAtStart.DistanceTo(profiloAperto.PointAtEnd) * 0.05, RhinoMath.ZeroTolerance);
        double uscitaMassima = 0.0;

        foreach (Point3d punto in EstraiPuntiPassantiSuCurva(curva, 40))
        {
            double uscitaSopra = punto.Y - yMassima - margine;
            double uscitaSotto = yMinima - punto.Y - margine;
            uscitaMassima = Math.Max(uscitaMassima, Math.Max(uscitaSopra, uscitaSotto));
        }

        return Math.Max(0.0, uscitaMassima);
    }

    /// <summary>
    /// Crea piu raccordi Rhino variando i bulge e sceglie quello piu vicino alla curva originale.
    /// </summary>
    /// <remarks>
    /// Input: curve da raccordare, continuita richiesta, curva originale di riferimento e bulge richiesti dall'utente (0 = ricerca automatica su quel lato). Output: blend con distanza massima minore dal profilo originale.
    /// </remarks>
    private static Curve CreaBlendPiuVicinoAllaCurvaOriginale(
        Curve curvaA,
        Curve curvaB,
        BlendContinuity continuita,
        Curve curvaProfiloOriginale,
        double bulgeRichiestoA,
        double bulgeRichiestoB,
        string etichetta,
        List<string> log)
    {
        double[] valoriBulgeA = ValoriBulgeCandidati(bulgeRichiestoA);
        double[] valoriBulgeB = ValoriBulgeCandidati(bulgeRichiestoB);
        Curve raccordoMigliore = null;
        double punteggioMigliore = double.MaxValue;
        double bulgeMiglioreA = 0.0;
        double bulgeMiglioreB = 0.0;
        double scalaProfilo = Math.Max(curvaProfiloOriginale?.GetLength() ?? 1.0, RhinoMath.ZeroTolerance);

        foreach (double bulgeA in valoriBulgeA)
        {
            foreach (double bulgeB in valoriBulgeB)
            {
                Curve raccordo = Curve.CreateBlendCurve(
                    curvaA,
                    curvaB,
                    continuita,
                    bulgeA,
                    bulgeB);

                if (raccordo != null && raccordo.IsValid)
                {
                    double distanza = CalcolaDistanzaMassimaDaCurva(raccordo, curvaProfiloOriginale);
                    double erroreContinuita = CalcolaErroreContinuitaRaccordo(curvaA, raccordo, curvaB, continuita, scalaProfilo);
                    double punteggio = distanza + erroreContinuita * scalaProfilo;

                    if (punteggio < punteggioMigliore)
                    {
                        punteggioMigliore = punteggio;
                        raccordoMigliore = raccordo;
                        bulgeMiglioreA = bulgeA;
                        bulgeMiglioreB = bulgeB;
                    }
                }
            }
        }

        RegistraLog(log, raccordoMigliore != null
            ? $"{etichetta}: bulge A {FormattaNumero(bulgeMiglioreA)}{(bulgeRichiestoA > 0.0 ? " (fisso)" : string.Empty)}, bulge B {FormattaNumero(bulgeMiglioreB)}{(bulgeRichiestoB > 0.0 ? " (fisso)" : string.Empty)}"
            : $"{etichetta}: nessun raccordo valido");

        return raccordoMigliore;
    }

    /// <summary>
    /// Misura se un raccordo rispetta tangente e curvatura rispetto ai due rami collegati.
    /// </summary>
    /// <remarks>
    /// Input: curva di ingresso, raccordo, curva di uscita, continuita richiesta e scala del profilo. Output: errore adimensionale; zero indica continuita ideale agli attacchi.
    /// L'errore di curvatura ha dimensione uno su lunghezza e viene moltiplicato per la scala, cosi il punteggio non dipende dalla corda.
    /// </remarks>
    private static double CalcolaErroreContinuitaRaccordo(
        Curve curvaIngresso,
        Curve raccordo,
        Curve curvaUscita,
        BlendContinuity continuita,
        double scalaProfilo)
    {
        double erroreTangente = CalcolaErroreTangente(curvaIngresso, curvaIngresso.Domain.T1, raccordo, raccordo.Domain.T0)
            + CalcolaErroreTangente(raccordo, raccordo.Domain.T1, curvaUscita, curvaUscita.Domain.T0);

        if (continuita == BlendContinuity.Tangency)
            return erroreTangente;

        double erroreCurvatura = CalcolaErroreCurvatura(curvaIngresso, curvaIngresso.Domain.T1, raccordo, raccordo.Domain.T0)
            + CalcolaErroreCurvatura(raccordo, raccordo.Domain.T1, curvaUscita, curvaUscita.Domain.T0);

        return erroreTangente + erroreCurvatura * scalaProfilo;
    }

    /// <summary>
    /// Calcola la differenza di direzione tangente fra due curve in due parametri.
    /// </summary>
    /// <remarks>
    /// Input: due curve e i rispettivi parametri. Output: errore angolare normalizzato fra 0 e 2.
    /// </remarks>
    private static double CalcolaErroreTangente(Curve primaCurva, double parametroPrima, Curve secondaCurva, double parametroSeconda)
    {
        Vector3d primaTangente = primaCurva.TangentAt(parametroPrima);
        Vector3d secondaTangente = secondaCurva.TangentAt(parametroSeconda);
        if (!primaTangente.Unitize() || !secondaTangente.Unitize())
            return double.MaxValue;

        return 1.0 - Math.Clamp(primaTangente * secondaTangente, -1.0, 1.0);
    }

    /// <summary>
    /// Calcola la differenza di curvatura fra due curve in due parametri.
    /// </summary>
    /// <remarks>
    /// Input: due curve e i rispettivi parametri. Output: norma della differenza fra i vettori curvatura.
    /// </remarks>
    private static double CalcolaErroreCurvatura(Curve primaCurva, double parametroPrima, Curve secondaCurva, double parametroSeconda)
    {
        Vector3d primaCurvatura = primaCurva.CurvatureAt(parametroPrima);
        Vector3d secondaCurvatura = secondaCurva.CurvatureAt(parametroSeconda);
        return (primaCurvatura - secondaCurvatura).Length;
    }

    /// <summary>
    /// Sceglie la curva candidata con distanza massima minore dalla curva originale.
    /// </summary>
    /// <remarks>
    /// Input: curve candidate e curva originale di riferimento. Output: curva con scostamento massimo minore, oppure null se nessuna candidata e valida.
    /// </remarks>
    private static Curve ScegliCurvaPiuVicina(IEnumerable<Curve> curveCandidate, Curve curvaOriginale)
    {
        Curve curvaMigliore = null;
        double distanzaMigliore = double.MaxValue;

        foreach (Curve curvaCandidata in curveCandidate)
        {
            if (curvaCandidata == null || !curvaCandidata.IsValid)
                continue;

            double distanza = CalcolaDistanzaMassimaDaCurva(curvaCandidata, curvaOriginale);
            if (distanza < distanzaMigliore)
            {
                distanzaMigliore = distanza;
                curvaMigliore = curvaCandidata;
            }
        }

        return curvaMigliore;
    }

    /// <summary>
    /// Calcola la distanza massima fra una curva candidata e la curva originale.
    /// </summary>
    /// <remarks>
    /// Input: curva candidata e curva originale. Output: massima distanza dei punti campionati dalla candidata alla curva originale.
    /// </remarks>
    private static double CalcolaDistanzaMassimaDaCurva(Curve curvaCandidata, Curve curvaOriginale)
    {
        if (curvaCandidata == null || !curvaCandidata.IsValid || curvaOriginale == null || !curvaOriginale.IsValid)
            return double.MaxValue;

        List<Point3d> puntiCampione = EstraiPuntiPassantiSuCurva(curvaCandidata, 80);
        double distanzaMassima = 0.0;

        foreach (Point3d punto in puntiCampione)
        {
            if (!curvaOriginale.ClosestPoint(punto, out double parametro))
                return double.MaxValue;

            distanzaMassima = Math.Max(distanzaMassima, punto.DistanceTo(curvaOriginale.PointAt(parametro)));
        }

        return distanzaMassima;
    }

    /// <summary>
    /// Estrae i parametri di campionamento distribuiti lungo la lunghezza della curva.
    /// </summary>
    /// <remarks>
    /// Input: curva e numero di punti richiesto. Output: parametri sulla curva per lunghezza, con ripiego uniforme sul dominio se la divisione fallisce.
    /// </remarks>
    private static double[] EstraiParametriCampionamento(Curve curva, int numeroPunti)
    {
        int numeroPuntiEffettivo = Math.Max(2, numeroPunti);
        double[] parametriDivisione = curva.DivideByCount(numeroPuntiEffettivo - 1, includeEnds: true);
        if (parametriDivisione != null && parametriDivisione.Length > 0)
            return parametriDivisione;

        double[] parametriUniformi = new double[numeroPuntiEffettivo];
        for (int i = 0; i < numeroPuntiEffettivo; i++)
            parametriUniformi[i] = curva.Domain.ParameterAt(i / (double)(numeroPuntiEffettivo - 1));

        return parametriUniformi;
    }

    /// <summary>
    /// Estrae punti passanti sulla curva finale del profilo.
    /// </summary>
    /// <remarks>
    /// Input: curva ricostruita finale e numero di punti richiesto. Output: punti appartenenti alla curva, distribuiti lungo la sua lunghezza.
    /// </remarks>
    private static List<Point3d> EstraiPuntiPassantiSuCurva(Curve curva, int numeroPunti)
    {
        return EstraiParametriCampionamento(curva, numeroPunti).Select(curva.PointAt).ToList();
    }

    /// <summary>
    /// Trova bordo d'entrata e bordo d'uscita direttamente sulla curva Rhino finale.
    /// </summary>
    /// <remarks>
    /// Input: curva del profilo. Output: punto di ascissa minima come bordo d'entrata e punto di ascissa massima come bordo d'uscita.
    /// </remarks>
    private static (Point3d BordoEntrata, Point3d BordoUscita) TrovaBordiSuCurva(Curve curva)
    {
        int campioni = 2000;
        double parametroMinimo = curva.Domain.T0;
        double parametroMassimo = curva.Domain.T0;
        double xMinima = double.MaxValue;
        double xMassima = double.MinValue;

        for (int i = 0; i <= campioni; i++)
        {
            double parametro = curva.Domain.ParameterAt(i / (double)campioni);
            double x = curva.PointAt(parametro).X;

            if (x < xMinima)
            {
                xMinima = x;
                parametroMinimo = parametro;
            }

            if (x > xMassima)
            {
                xMassima = x;
                parametroMassimo = parametro;
            }
        }

        parametroMinimo = RifinisciEstremoAscissa(curva, parametroMinimo, cercaMassimo: false);
        parametroMassimo = RifinisciEstremoAscissa(curva, parametroMassimo, cercaMassimo: true);

        return (curva.PointAt(parametroMinimo), curva.PointAt(parametroMassimo));
    }

    /// <summary>
    /// Raffina il parametro del punto con ascissa estrema usando una ricerca locale.
    /// </summary>
    /// <remarks>
    /// Input: curva, parametro iniziale e scelta minimo/massimo. Output: parametro piu vicino all'estremo di ascissa sulla curva.
    /// </remarks>
    private static double RifinisciEstremoAscissa(Curve curva, double parametroIniziale, bool cercaMassimo)
    {
        double ampiezza = curva.Domain.Length / 2000.0;
        double sinistra = Math.Max(curva.Domain.T0, parametroIniziale - ampiezza);
        double destra = Math.Min(curva.Domain.T1, parametroIniziale + ampiezza);

        for (int i = 0; i < 32; i++)
        {
            double internoSinistra = sinistra + (destra - sinistra) / 3.0;
            double internoDestra = destra - (destra - sinistra) / 3.0;
            double valoreSinistra = curva.PointAt(internoSinistra).X;
            double valoreDestra = curva.PointAt(internoDestra).X;

            bool tieniDestra = cercaMassimo
                ? valoreSinistra < valoreDestra
                : valoreSinistra > valoreDestra;

            if (tieniDestra)
                sinistra = internoSinistra;
            else
                destra = internoDestra;
        }

        return 0.5 * (sinistra + destra);
    }

    /// <summary>
    /// Calcola un punto parametrico sulla corda aggiornata.
    /// </summary>
    /// <remarks>
    /// Input: bordo d'entrata, bordo d'uscita e posizione normalizzata. Output: punto Rhino sulla corda corretta.
    /// </remarks>
    private static Point3d PuntoSuCorda(Point3d bordoEntrata, Point3d bordoUscita, double posizioneNormalizzata)
    {
        return bordoEntrata + posizioneNormalizzata * (bordoUscita - bordoEntrata);
    }

    private static void AggiungiPuntiSenzaDuplicati(List<Point3d> destinazione, IEnumerable<Point3d> sorgente, double? tolleranza = null)
    {
        foreach (Point3d punto in sorgente)
            AggiungiPuntoSeDistinto(destinazione, punto, tolleranza);
    }

    private static void AggiungiPuntoSeDistinto(List<Point3d> punti, Point3d punto, double? tolleranza = null)
    {
        double tolleranzaEffettiva = tolleranza ?? RhinoMath.ZeroTolerance;
        if (punti.Count == 0 || punti[ punti.Count - 1 ].DistanceTo(punto) > tolleranzaEffettiva)
            punti.Add(punto);
    }

    /// <summary>
    /// Trova l'indice del punto con ascissa minima in una lista di punti.
    /// </summary>
    /// <remarks>
    /// Input: lista di punti campionati sul profilo. Output: indice del punto piu vicino al bordo d'entrata.
    /// </remarks>
    private static int TrovaIndiceAscissaMinima(List<Point3d> punti)
    {
        int indiceMinimo = 0;
        for (int i = 1; i < punti.Count; i++)
        {
            if (punti[i].X < punti[indiceMinimo].X)
                indiceMinimo = i;
        }

        return indiceMinimo;
    }

    /// <summary>
    /// Contiene i due rami Rhino del profilo aerodinamico prima della chiusura al bordo d'uscita.
    /// </summary>
    /// <remarks>
    /// Input: lista punti dell'estradosso e lista punti dell'intradosso. Output: dati immutabili usati dal componente per creare curve, raccordo TE e profilo finale.
    /// </remarks>
    private sealed class RamiProfilo
    {
        public RamiProfilo(List<Point3d> puntiEstradosso, List<Point3d> puntiIntradosso)
        {
            PuntiEstradosso = puntiEstradosso;
            PuntiIntradosso = puntiIntradosso;
        }

        public List<Point3d> PuntiEstradosso { get; }

        public List<Point3d> PuntiIntradosso { get; }
    }

    /// <summary>
    /// Rappresenta la qualita della curva di curvatura in una zona del profilo.
    /// </summary>
    /// <remarks>
    /// Input: numero di cambi di concavita e rugosita della curvatura. Output: ordinamento lessicografico usato per scegliere la curva migliore.
    /// </remarks>
    private sealed class PunteggioCurvatura : IComparable<PunteggioCurvatura>
    {
        public PunteggioCurvatura(int cambiConcavita, double rugosita)
        {
            CambiConcavita = cambiConcavita;
            Rugosita = rugosita;
        }

        public int CambiConcavita { get; }

        public double Rugosita { get; }

        public int CompareTo(PunteggioCurvatura altro)
        {
            if (altro == null)
                return -1;

            int confrontoConcavita = CambiConcavita.CompareTo(altro.CambiConcavita);
            return confrontoConcavita != 0
                ? confrontoConcavita
                : Rugosita.CompareTo(altro.Rugosita);
        }
    }
}
