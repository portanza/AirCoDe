using Rhino.Geometry;

namespace AirCoDe.Geometria.Profili;

/// <summary>
/// Approssimazione ai minimi quadrati di una serie di punti con una B-spline cubica.
/// </summary>
/// <remarks>
/// Input: punti ordinati (un ramo del profilo), numero di punti di controllo voluto.
/// Output: NURBS non razionale di grado 3 che passa per il primo e l'ultimo punto e
/// approssima gli altri (non li interpola). Riferimento: Piegl e Tiller, "The NURBS Book",
/// par. 9.4.1. Passi:
///   1. parametri dei punti con il metodo centripeto (radice della distanza fra punti
///      vicini), che segue bene le zone a curvatura alta;
///   2. nodi interni per media dei parametri (eq. 9.68): ogni intervallo di nodi contiene
///      circa lo stesso numero di punti, cosi il sistema resta ben condizionato;
///   3. punti di controllo interni dal sistema normale (N^T N) P = N^T R, con gli estremi
///      fissati sui punti estremi del ramo.
/// Con pochi punti di controllo la curva non puo seguire il rumore delle coordinate del
/// file (5 decimali): e questo che la rende liscia, a differenza dell'interpolazione.
/// </remarks>
internal static class ApprossimazioneMinimiQuadrati
{
    #region Grado della curva

    /// <summary>Grado della curva: cubica, quindi C2 e curvatura continua.</summary>
    private const int Grado = 3;

    #endregion

    #region Approssimazione di un ramo del profilo

    /// <summary>
    /// Restituisce la cubica ai minimi quadrati, oppure null se i punti non bastano.
    /// </summary>
    /// <remarks>
    /// Input: punti (almeno numeroPuntiControllo + 1), numero di punti di controllo (almeno 4).
    /// Output: curva con estremi esatti, oppure null per dati degeneri.
    /// </remarks>
    public static NurbsCurve? Approssima(IReadOnlyList<Point3d> punti, int numeroPuntiControllo)
    {
        int numeroPunti = punti.Count;
        if (numeroPuntiControllo < Grado + 1 || numeroPunti <= numeroPuntiControllo)
            return null;

        double[]? parametri = ParametriCentripeti(punti);
        if (parametri is null)
            return null;

        double[] nodi = NodiPerMedia(parametri, numeroPuntiControllo);
        Point3d[]? puntiControllo = RisolviPuntiControllo(punti, parametri, nodi, numeroPuntiControllo);
        return puntiControllo is null ? null : CreaCurva(puntiControllo, nodi);
    }

    #endregion

    #region Parametri dei punti e vettore dei nodi

    /// <summary>Parametri in [0, 1] con il metodo centripeto; null se i punti coincidono tutti.</summary>
    private static double[]? ParametriCentripeti(IReadOnlyList<Point3d> punti)
    {
        double[] parametri = new double[punti.Count];
        double totale = 0.0;
        for (int indice = 1; indice < punti.Count; indice++)
            totale += Math.Sqrt(punti[indice].DistanceTo(punti[indice - 1]));

        if (totale <= 0.0)
            return null;

        for (int indice = 1; indice < punti.Count; indice++)
            parametri[indice] = parametri[indice - 1] + Math.Sqrt(punti[indice].DistanceTo(punti[indice - 1])) / totale;

        parametri[^1] = 1.0;
        return parametri;
    }

    /// <summary>
    /// Vettore dei nodi completo (grado+1 nodi ripetuti agli estremi) con i nodi interni per media.
    /// </summary>
    private static double[] NodiPerMedia(double[] parametri, int numeroPuntiControllo)
    {
        int numeroPunti = parametri.Length;
        double[] nodi = new double[numeroPuntiControllo + Grado + 1];
        for (int indice = 0; indice <= Grado; indice++)
            nodi[numeroPuntiControllo + indice] = 1.0;

        double passo = (double)numeroPunti / (numeroPuntiControllo - Grado);
        for (int j = 1; j < numeroPuntiControllo - Grado; j++)
        {
            int i = (int)(j * passo);
            double alfa = j * passo - i;
            nodi[Grado + j] = (1.0 - alfa) * parametri[i - 1] + alfa * parametri[i];
        }

        return nodi;
    }

    #endregion

    #region Sistema ai minimi quadrati

    /// <summary>
    /// Punti di controllo: estremi fissati, interni dal sistema normale; null se il sistema e singolare.
    /// </summary>
    private static Point3d[]? RisolviPuntiControllo(IReadOnlyList<Point3d> punti, double[] parametri, double[] nodi, int numeroPuntiControllo)
    {
        int incognite = numeroPuntiControllo - 2;
        double[,] matrice = new double[incognite, incognite];
        double[,] terminiNoti = new double[incognite, 3];
        Point3d primo = punti[0];
        Point3d ultimo = punti[^1];

        for (int riga = 1; riga < punti.Count - 1; riga++)
        {
            double[] basi = FunzioniBase(parametri[riga], nodi, numeroPuntiControllo);

            // Residuo: il punto meno il contributo dei due estremi gia noti.
            Vector3d residuo = punti[riga] - basi[0] * primo - basi[^1] * (Vector3d)ultimo;

            for (int incognita = 0; incognita < incognite; incognita++)
            {
                double baseIncognita = basi[incognita + 1];
                if (baseIncognita == 0.0)
                    continue;

                terminiNoti[incognita, 0] += baseIncognita * residuo.X;
                terminiNoti[incognita, 1] += baseIncognita * residuo.Y;
                terminiNoti[incognita, 2] += baseIncognita * residuo.Z;
                for (int altraIncognita = 0; altraIncognita < incognite; altraIncognita++)
                    matrice[incognita, altraIncognita] += baseIncognita * basi[altraIncognita + 1];
            }
        }

        if (!RisolviGauss(matrice, terminiNoti))
            return null;

        Point3d[] puntiControllo = new Point3d[numeroPuntiControllo];
        puntiControllo[0] = primo;
        puntiControllo[^1] = ultimo;
        for (int incognita = 0; incognita < incognite; incognita++)
            puntiControllo[incognita + 1] = new Point3d(terminiNoti[incognita, 0], terminiNoti[incognita, 1], terminiNoti[incognita, 2]);

        return puntiControllo;
    }

    /// <summary>
    /// Valori delle funzioni base B-spline di grado 3 nel parametro dato (Cox-de Boor), una per punto di controllo.
    /// </summary>
    private static double[] FunzioniBase(double parametro, double[] nodi, int numeroPuntiControllo)
    {
        double[] basi = new double[numeroPuntiControllo];
        int campata = TrovaCampata(parametro, nodi, numeroPuntiControllo);

        // Algoritmo A2.2 di Piegl e Tiller: le Grado+1 basi non nulle nella campata.
        double[] nonNulle = new double[Grado + 1];
        double[] sinistra = new double[Grado + 1];
        double[] destra = new double[Grado + 1];
        nonNulle[0] = 1.0;
        for (int j = 1; j <= Grado; j++)
        {
            sinistra[j] = parametro - nodi[campata + 1 - j];
            destra[j] = nodi[campata + j] - parametro;
            double salvato = 0.0;
            for (int k = 0; k < j; k++)
            {
                double termine = nonNulle[k] / (destra[k + 1] + sinistra[j - k]);
                nonNulle[k] = salvato + destra[k + 1] * termine;
                salvato = sinistra[j - k] * termine;
            }
            nonNulle[j] = salvato;
        }

        for (int j = 0; j <= Grado; j++)
            basi[campata - Grado + j] = nonNulle[j];

        return basi;
    }

    /// <summary>Indice della campata di nodi che contiene il parametro (algoritmo A2.1).</summary>
    private static int TrovaCampata(double parametro, double[] nodi, int numeroPuntiControllo)
    {
        int ultima = numeroPuntiControllo - 1;
        if (parametro >= nodi[ultima + 1])
            return ultima;

        int campata = Grado;
        while (campata < ultima && parametro >= nodi[campata + 1])
            campata++;

        return campata;
    }

    /// <summary>Eliminazione di Gauss con pivot parziale; la soluzione resta in terminiNoti.</summary>
    private static bool RisolviGauss(double[,] matrice, double[,] terminiNoti)
    {
        int dimensione = matrice.GetLength(0);
        for (int colonna = 0; colonna < dimensione; colonna++)
        {
            int pivot = colonna;
            for (int riga = colonna + 1; riga < dimensione; riga++)
                if (Math.Abs(matrice[riga, colonna]) > Math.Abs(matrice[pivot, colonna]))
                    pivot = riga;

            if (Math.Abs(matrice[pivot, colonna]) < 1e-14)
                return false;

            ScambiaRighe(matrice, colonna, pivot);
            ScambiaRighe(terminiNoti, colonna, pivot);

            for (int riga = 0; riga < dimensione; riga++)
            {
                if (riga == colonna)
                    continue;

                double fattore = matrice[riga, colonna] / matrice[colonna, colonna];
                for (int j = 0; j < dimensione; j++)
                    matrice[riga, j] -= fattore * matrice[colonna, j];
                for (int j = 0; j < 3; j++)
                    terminiNoti[riga, j] -= fattore * terminiNoti[colonna, j];
            }
        }

        for (int riga = 0; riga < dimensione; riga++)
            for (int j = 0; j < 3; j++)
                terminiNoti[riga, j] /= matrice[riga, riga];

        return true;
    }

    /// <summary>Scambia due righe di una matrice.</summary>
    private static void ScambiaRighe(double[,] matrice, int primaRiga, int secondaRiga)
    {
        if (primaRiga == secondaRiga)
            return;

        for (int j = 0; j < matrice.GetLength(1); j++)
            (matrice[primaRiga, j], matrice[secondaRiga, j]) = (matrice[secondaRiga, j], matrice[primaRiga, j]);
    }

    #endregion

    #region Costruzione della curva

    /// <summary>
    /// NURBS di RhinoCommon dai punti di controllo e dai nodi.
    /// </summary>
    /// <remarks>
    /// RhinoCommon non vuole il primo e l'ultimo nodo del vettore "classico" (n+p+1 nodi):
    /// ne tiene n+p-1, quindi si copia da nodi[1] a nodi[^2].
    /// </remarks>
    private static NurbsCurve CreaCurva(Point3d[] puntiControllo, double[] nodi)
    {
        NurbsCurve curva = new(3, false, Grado + 1, puntiControllo.Length);
        for (int indice = 0; indice < puntiControllo.Length; indice++)
            curva.Points.SetPoint(indice, puntiControllo[indice]);

        for (int indice = 0; indice < curva.Knots.Count; indice++)
            curva.Knots[indice] = nodi[indice + 1];

        return curva;
    }

    #endregion
}
