using Rhino.Geometry;

namespace AirCoDe.Geometria.Raccordi;

/// <summary>
/// Superficie bicubica che passa per una serie di Bezier cubiche.
/// </summary>
/// <remarks>
/// Input: quattro file di punti (i punti di controllo delle Bezier, una fila per ordine), con lo stesso numero
/// di stazioni. Output: NURBS 3x3; per ogni stazione la curva in V e esattamente la sua Bezier.
/// Ogni fila si interpola con una B-spline cubica: parametri centripeti comuni alle quattro file (media delle
/// distanze), un nodo per stazione, derivata seconda nulla agli estremi (spline naturale).
/// Il loft di Rhino non si usa: con la prima e l'ultima curva coincidenti (bordo d'uscita vivo) non riesce.
/// </remarks>
internal static class SuperficieInterpolata
{
    /// <summary>Costruisce la superficie; null se i punti sono meno di tre o coincidono.</summary>
    public static NurbsSurface? DaFileDiControllo(Point3d[][] file)
    {
        int stazioni = file[0].Length, controllo = stazioni + 2;
        if (file.Length != 4 || stazioni < 3) return null;

        #region Parametri e nodi

        double[] parametri = new double[stazioni];
        for (int i = 1; i < stazioni; i++)
            parametri[i] = parametri[i - 1] + Math.Sqrt(file.Average(fila => fila[i].DistanceTo(fila[i - 1])));
        double totale = parametri[^1];
        for (int i = 1; i < stazioni; i++)
        {
            parametri[i] = i == stazioni - 1 ? 1.0 : parametri[i] / totale;
            if (!(parametri[i] > parametri[i - 1])) return null;
        }

        double[] nodi = new double[controllo + 4];
        for (int i = 0; i < 4; i++) nodi[controllo + i] = 1.0;
        for (int i = 1; i < stazioni - 1; i++) nodi[3 + i] = parametri[i];

        #endregion

        #region Sistema lineare

        double[,] matrice = new double[controllo, controllo], noti = new double[controllo, 12];
        for (int i = 0; i < stazioni; i++)
        {
            int campata = i == stazioni - 1 ? controllo - 1 : 3 + i;
            double[] basi = Basi(parametri[i], campata, nodi);
            for (int j = 0; j < 4; j++) matrice[i, campata - 3 + j] = basi[j];
            for (int fila = 0; fila < 4; fila++)
                for (int asse = 0; asse < 3; asse++) noti[i, 3 * fila + asse] = file[fila][i][asse];
        }

        /* Derivata seconda nulla: le differenze prime dei primi (ultimi) tre punti stanno come i nodi. */
        double a = 1.0 / (nodi[4] - nodi[1]), b = 1.0 / (nodi[5] - nodi[2]);
        (matrice[stazioni, 0], matrice[stazioni, 1], matrice[stazioni, 2]) = (a, -a - b, b);
        double c = 1.0 / (nodi[controllo + 2] - nodi[controllo - 1]), d = 1.0 / (nodi[controllo + 1] - nodi[controllo - 2]);
        (matrice[stazioni + 1, controllo - 1], matrice[stazioni + 1, controllo - 2], matrice[stazioni + 1, controllo - 3]) = (c, -c - d, d);

        if (!Risolvi(matrice, noti)) return null;

        #endregion

        NurbsSurface superficie = NurbsSurface.Create(3, false, 4, 4, controllo, 4);
        for (int i = 0; i < controllo; i++)
            for (int fila = 0; fila < 4; fila++)
                superficie.Points.SetPoint(i, fila, new Point3d(noti[i, 3 * fila], noti[i, 3 * fila + 1], noti[i, 3 * fila + 2]));
        /* Rhino non tiene il primo e l'ultimo nodo. */
        for (int i = 0; i < controllo + 2; i++) superficie.KnotsU[i] = nodi[i + 1];
        for (int i = 0; i < 6; i++) superficie.KnotsV[i] = i < 3 ? 0.0 : 1.0;
        return superficie.IsValid ? superficie : null;
    }

    /// <summary>Le quattro funzioni base cubiche non nulle nella campata (Piegl e Tiller, A2.2).</summary>
    private static double[] Basi(double u, int campata, double[] nodi)
    {
        double[] basi = [1.0, 0.0, 0.0, 0.0], sinistra = new double[4], destra = new double[4];
        for (int j = 1; j <= 3; j++)
        {
            sinistra[j] = u - nodi[campata + 1 - j];
            destra[j] = nodi[campata + j] - u;
            double salvato = 0.0;
            for (int r = 0; r < j; r++)
            {
                double termine = basi[r] / (destra[r + 1] + sinistra[j - r]);
                basi[r] = salvato + destra[r + 1] * termine;
                salvato = sinistra[j - r] * termine;
            }
            basi[j] = salvato;
        }
        return basi;
    }

    /// <summary>Gauss con pivot parziale; la soluzione resta in noti. Falso se singolare.</summary>
    private static bool Risolvi(double[,] matrice, double[,] noti)
    {
        int n = matrice.GetLength(0), colonne = noti.GetLength(1);
        for (int k = 0; k < n; k++)
        {
            int perno = k;
            for (int i = k + 1; i < n; i++)
                if (Math.Abs(matrice[i, k]) > Math.Abs(matrice[perno, k])) perno = i;
            if (Math.Abs(matrice[perno, k]) < 1e-14) return false;
            if (perno != k)
            {
                for (int j = 0; j < n; j++) (matrice[k, j], matrice[perno, j]) = (matrice[perno, j], matrice[k, j]);
                for (int j = 0; j < colonne; j++) (noti[k, j], noti[perno, j]) = (noti[perno, j], noti[k, j]);
            }
            for (int i = k + 1; i < n; i++)
            {
                double fattore = matrice[i, k] / matrice[k, k];
                if (fattore == 0.0) continue;
                for (int j = k; j < n; j++) matrice[i, j] -= fattore * matrice[k, j];
                for (int j = 0; j < colonne; j++) noti[i, j] -= fattore * noti[k, j];
            }
        }
        for (int k = n - 1; k >= 0; k--)
            for (int j = 0; j < colonne; j++)
            {
                double somma = noti[k, j];
                for (int i = k + 1; i < n; i++) somma -= matrice[k, i] * noti[i, j];
                noti[k, j] = somma / matrice[k, k];
            }
        return true;
    }
}
