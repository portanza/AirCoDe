namespace AirCoDe.Aeronautica.Geometria;

/// <summary>Sistemi di equazioni lineari quadrati.</summary>
public static class SistemaLineare
{
    #region Eliminazione di Gauss

    /// <summary>Risolve A x = b.</summary>
    /// <remarks>Input: matrice quadrata e termini noti, che non vengono modificati. Output: x, oppure null se la matrice e singolare.</remarks>
    public static double[]? Risolvi(double[,] matrice, double[] termini)
    {
        double[,] colonna = new double[termini.Length, 1];
        for (int i = 0; i < termini.Length; i++)
            colonna[i, 0] = termini[i];
        return Risolvi(matrice, colonna) is { } soluzione ? [.. Enumerable.Range(0, termini.Length).Select(i => soluzione[i, 0])] : null;
    }

    /// <summary>Risolve A X = B, con un sistema per ogni colonna di termini noti.</summary>
    /// <remarks>
    /// Input: matrice quadrata e termini noti, che non vengono modificati. Output: una colonna di incognite per ogni colonna di B, oppure null se la
    /// matrice e singolare. Metodo: eliminazione di Gauss; a ogni passo si porta in cima la riga con il valore piu grande (il perno).
    /// </remarks>
    public static double[,]? Risolvi(double[,] matrice, double[,] termini)
    {
        double[,] a = (double[,])matrice.Clone(), b = (double[,])termini.Clone();
        int ordine = b.GetLength(0), colonne = b.GetLength(1);

        /* Il perno si confronta con l'elemento piu grande: cosi la soglia non dipende dalle unita di misura. */
        double scala = 0.0;
        foreach (double valore in a)
            scala = Math.Max(scala, Math.Abs(valore));
        if (!(scala > 0.0) || !double.IsFinite(scala))
            return null;

        for (int k = 0; k < ordine; k++)
        {
            int perno = k;
            for (int i = k + 1; i < ordine; i++)
                if (Math.Abs(a[i, k]) > Math.Abs(a[perno, k]))
                    perno = i;
            if (!(Math.Abs(a[perno, k]) > 1e-14 * scala))
                return null;
            if (perno != k)
            {
                for (int j = 0; j < ordine; j++)
                    (a[k, j], a[perno, j]) = (a[perno, j], a[k, j]);
                for (int j = 0; j < colonne; j++)
                    (b[k, j], b[perno, j]) = (b[perno, j], b[k, j]);
            }
            for (int i = k + 1; i < ordine; i++)
            {
                double fattore = a[i, k] / a[k, k];
                if (fattore == 0.0)
                    continue;
                for (int j = k; j < ordine; j++)
                    a[i, j] -= fattore * a[k, j];
                for (int j = 0; j < colonne; j++)
                    b[i, j] -= fattore * b[k, j];
            }
        }

        /* Sostituzione all'indietro, dall'ultima incognita alla prima. */
        for (int k = ordine - 1; k >= 0; k--)
            for (int j = 0; j < colonne; j++)
            {
                for (int i = k + 1; i < ordine; i++)
                    b[k, j] -= a[k, i] * b[i, j];
                b[k, j] /= a[k, k];
            }
        return b;
    }

    #endregion
}
