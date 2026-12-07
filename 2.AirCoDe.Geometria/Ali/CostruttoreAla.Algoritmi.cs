// Codice portato senza modifiche dal plugin Grasshopper 1, dove il contesto nullable
// non era attivo. Il nullable resta disattivato in questo file apposta: correggere le
// annotazioni significherebbe toccare gli algoritmi, e la forma delle curve prodotte
// deve restare identica a quella di AirCoDe. La validazione e l'orchestrazione, nel
// file gemello senza suffisso Algoritmi, girano invece con il nullable attivo.
#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Algoritmi di costruzione della superficie alare in geometria Rhino.
/// </summary>
/// <remarks>
/// Input: profili di radice ed estremita con le rispettive linee di corda, e le sezioni
/// generate lungo l'apertura.
/// Output: curve di sezione, guide longitudinali e punti notevoli.
/// Questi metodi sono stati portati senza modifiche dal componente Grasshopper 1
/// WingV2_Component, cosi la geometria prodotta resta identica. L'orchestrazione sta
/// nell'altra meta della classe, in CostruttoreAla.cs.
/// </remarks>
public static partial class CostruttoreAla
{

    /// <summary>
    /// Estrae una linea valida da una curva che rappresenta la corda.
    /// </summary>
    private static bool ProvaOttieniLineaDaCurva(Curve curvaLinea, out Line linea)
    {
        linea = Line.Unset;

        if (curvaLinea == null || !curvaLinea.IsValid)
            return false;

        if (curvaLinea is LineCurve curvaRetta)
        {
            linea = curvaRetta.Line;
            return linea.IsValid;
        }

        if (!curvaLinea.IsLinear(RhinoMath.ZeroTolerance))
            return false;

        Point3d puntoIniziale = curvaLinea.PointAtStart;
        Point3d puntoFinale = curvaLinea.PointAtEnd;

        if (!puntoIniziale.IsValid || !puntoFinale.IsValid)
            return false;

        if (puntoIniziale.DistanceTo(puntoFinale) <= RhinoMath.ZeroTolerance)
            return false;

        linea = new Line(puntoIniziale, puntoFinale);
        return linea.IsValid;
    }

    /// <summary>
    /// Prepara il profilo per la generazione delle sezioni:
    /// sposta il seam al trailing edge e restituisce una curva aperta coerente.
    /// </summary>
    private static Curve PreparaProfiloPerSezioni(Curve profilo, Line lineaCorda, int numeroCampioni, bool chiudi)
    {
        if (profilo == null || !profilo.IsValid)
            return null;

        Curve profiloDuplicato = profilo.DuplicateCurve();
        if (profiloDuplicato == null || !profiloDuplicato.IsValid)
            return null;

        if (!profiloDuplicato.IsClosed)
            profiloDuplicato.MakeClosed(10.0 * RhinoMath.ZeroTolerance);

        if (!ProvaTrovaTrailingEdgeSuCurva(profiloDuplicato, lineaCorda, out double parametroTE))
            return null;

        profiloDuplicato.ChangeClosedCurveSeam(parametroTE);

        List<Point3d> puntiCampionati = CampionaCurvaPerLunghezza(profiloDuplicato, numeroCampioni, false);
        return CostruisciCurvaInterpolata(puntiCampionati, chiudi);
    }

    /// <summary>
    /// Trova il trailing edge come massimo lungo la direzione di corda.
    /// </summary>
    private static bool ProvaTrovaTrailingEdgeSuCurva(Curve curvaProfilo, Line lineaCorda, out double parametroTrailingEdge)
    {
        parametroTrailingEdge = 0.0;

        if (curvaProfilo == null || !curvaProfilo.IsValid)
            return false;

        Vector3d direzioneCorda = lineaCorda.Direction;
        if (!direzioneCorda.Unitize())
            return false;

        int numeroCampioni = 800;
        double valoreMassimo = double.MinValue;
        double parametroMassimo = curvaProfilo.Domain.Min;

        for (int i = 0; i <= numeroCampioni; i++)
        {
            double parametro = curvaProfilo.Domain.ParameterAt((double)i / numeroCampioni);
            Point3d punto = curvaProfilo.PointAt(parametro);

            double coordinata = punto.X * direzioneCorda.X +
                                punto.Y * direzioneCorda.Y +
                                punto.Z * direzioneCorda.Z;

            if (coordinata > valoreMassimo)
            {
                valoreMassimo = coordinata;
                parametroMassimo = parametro;
            }
        }

        parametroTrailingEdge = parametroMassimo;
        return true;
    }

    /// <summary>
    /// Allinea il verso della seconda curva a quello della prima.
    /// </summary>
    private static void AllineaVersoCurve(Curve curvaRiferimento, Curve curvaDaAllineare)
    {
        if (curvaRiferimento == null || curvaDaAllineare == null)
            return;

        if (!curvaRiferimento.IsValid || !curvaDaAllineare.IsValid)
            return;

        Point3d p0r = curvaRiferimento.PointAtStart;
        Point3d p1r = curvaRiferimento.PointAt(curvaRiferimento.Domain.ParameterAt(0.05));

        Point3d p0a = curvaDaAllineare.PointAtStart;
        Point3d p1a = curvaDaAllineare.PointAt(curvaDaAllineare.Domain.ParameterAt(0.05));

        double distanzaDiretta = p0r.DistanceTo(p0a) + p1r.DistanceTo(p1a);

        curvaDaAllineare.Reverse();

        Point3d p0i = curvaDaAllineare.PointAtStart;
        Point3d p1i = curvaDaAllineare.PointAt(curvaDaAllineare.Domain.ParameterAt(0.05));

        double distanzaInvertita = p0r.DistanceTo(p0i) + p1r.DistanceTo(p1i);

        if (distanzaDiretta <= distanzaInvertita)
            curvaDaAllineare.Reverse();
    }

    /// <summary>
    /// Ricava una direzione di spessore ortogonale alla direzione di corda sul piano del profilo.
    /// </summary>
    private static bool ProvaOttieniDirezioneSpessore(Curve curvaProfilo, Vector3d direzioneCorda, out Vector3d direzioneSpessore)
    {
        direzioneSpessore = Vector3d.Unset;

        if (curvaProfilo == null || !curvaProfilo.IsValid)
            return false;

        if (!curvaProfilo.TryGetPlane(out Plane pianoProfilo))
            pianoProfilo = Plane.WorldXY;

        Vector3d normale = pianoProfilo.ZAxis;
        if (!normale.Unitize())
            return false;

        direzioneSpessore = Vector3d.CrossProduct(normale, direzioneCorda);
        if (!direzioneSpessore.Unitize())
            return false;

        // Il verso della normale data da TryGetPlane non e garantito: lo spessore potrebbe
        // uscire capovolto. Si impone che punti verso l'alto del disegno del profilo:
        // +Z per un profilo in un piano verticale (terna di Rhino di AirCoDe: Z in alto),
        // +Y per un profilo ancora disegnato nel piano XY.
        Vector3d alto = Math.Abs(normale * Vector3d.ZAxis) < 0.5 ? Vector3d.ZAxis : Vector3d.YAxis;
        if (direzioneSpessore * alto < 0.0)
            direzioneSpessore = -direzioneSpessore;

        return true;
    }

    /// <summary>
    /// Campiona una curva aperta o chiusa a intervalli uniformi di lunghezza.
    /// </summary>
    private static List<Point3d> CampionaCurvaPerLunghezza(Curve curva, int numeroCampioni, bool chiudi)
    {
        List<Point3d> punti = new List<Point3d>();

        if (curva == null || !curva.IsValid || numeroCampioni < 2)
            return punti;

        double lunghezzaTotale = curva.GetLength();
        if (lunghezzaTotale <= RhinoMath.ZeroTolerance)
            return punti;

        int conteggio = chiudi ? numeroCampioni : numeroCampioni;
        if (conteggio < 2)
            conteggio = 2;

        for (int i = 0; i < conteggio; i++)
        {
            double frazione;

            if (chiudi)
                frazione = (double)i / conteggio;
            else
                frazione = (double)i / (conteggio - 1);

            double lunghezzaTarget = lunghezzaTotale * frazione;

            if (curva.LengthParameter(lunghezzaTarget, out double parametro))
                punti.Add(curva.PointAt(parametro));
        }

        return punti;
    }

    /// <summary>
    /// Costruisce una curva interpolata aperta o chiusa da una lista di punti.
    /// </summary>
    private static Curve CostruisciCurvaInterpolata(List<Point3d> punti, bool chiudi)
    {
        if (punti == null || punti.Count < 3)
            return null;

        List<Point3d> puntiLocali = new List<Point3d>(punti);

        if (chiudi)
        {
            if (puntiLocali[0].DistanceTo(puntiLocali[puntiLocali.Count - 1]) > RhinoMath.ZeroTolerance)
                puntiLocali.Add(puntiLocali[0]);
        }

        Curve curva = Curve.CreateInterpolatedCurve(puntiLocali, 3);
        if (curva == null || !curva.IsValid)
            return null;

        if (chiudi && !curva.IsClosed)
            curva.MakeClosed(10.0 * RhinoMath.ZeroTolerance);

        return curva;
    }

    /// <summary>
    /// Estrae LE e TE dalla sezione usando la coordinata locale X del piano di sezione.
    /// </summary>
    private static bool ProvaOttieniBordoEntrataUscitaSezione(Curve curvaSezione, Plane pianoSezione, out Point3d bordoEntrata, out Point3d bordoUscita)
    {
        bordoEntrata = Point3d.Unset;
        bordoUscita = Point3d.Unset;

        if (curvaSezione == null || !curvaSezione.IsValid)
            return false;

        int numeroCampioni = 500;
        List<Point3d> puntiCampionati = new List<Point3d>();

        for (int i = 0; i < numeroCampioni; i++)
        {
            double parametro = curvaSezione.Domain.ParameterAt((double)i / numeroCampioni);
            puntiCampionati.Add(curvaSezione.PointAt(parametro));
        }

        if (puntiCampionati.Count < 3)
            return false;

        List<double> coordinateLocaliX = puntiCampionati
            .Select(p => (p - pianoSezione.Origin) * pianoSezione.XAxis)
            .ToList();

        double xMin = coordinateLocaliX.Min();
        double xMax = coordinateLocaliX.Max();
        double tolleranzaX = Math.Max(1e-8, (xMax - xMin) * 1e-4);

        int indiceLE = coordinateLocaliX.IndexOf(xMin);
        bordoEntrata = puntiCampionati[indiceLE];

        List<Point3d> candidatiTE = new List<Point3d>();
        for (int i = 0; i < puntiCampionati.Count; i++)
        {
            if (Math.Abs(coordinateLocaliX[i] - xMax) <= tolleranzaX)
                candidatiTE.Add(puntiCampionati[i]);
        }

        if (candidatiTE.Count == 0)
            return false;

        bordoUscita = new Point3d(
            candidatiTE.Average(p => p.X),
            candidatiTE.Average(p => p.Y),
            candidatiTE.Average(p => p.Z));

        return bordoEntrata.IsValid && bordoUscita.IsValid;
    }

    /// <summary>
    /// Rimuove curve duplicate o quasi duplicate.
    /// </summary>
    private static List<Curve> RimuoviCurveDuplicate(List<Curve> curve)
    {
        List<Curve> risultato = new List<Curve>();
        double tolleranza = 1e-6;

        foreach (Curve curva in curve)
        {
            if (curva == null || !curva.IsValid)
                continue;

            bool duplicata = false;

            foreach (Curve esistente in risultato)
            {
                if (esistente == null || !esistente.IsValid)
                    continue;

                bool stessaDirezione =
                    curva.PointAtStart.DistanceTo(esistente.PointAtStart) < tolleranza &&
                    curva.PointAtEnd.DistanceTo(esistente.PointAtEnd) < tolleranza;

                bool direzioneOpposta =
                    curva.PointAtStart.DistanceTo(esistente.PointAtEnd) < tolleranza &&
                    curva.PointAtEnd.DistanceTo(esistente.PointAtStart) < tolleranza;

                if (stessaDirezione || direzioneOpposta)
                {
                    duplicata = true;
                    break;
                }
            }

            if (!duplicata)
                risultato.Add(curva);
        }

        return risultato;
    }

    /// <summary>
    /// Interpolazione lineare scalare.
    /// </summary>
    private static double InterpolaLineare(double valoreA, double valoreB, double parametro)
    {
        return valoreA + (valoreB - valoreA) * parametro;
    }
}
