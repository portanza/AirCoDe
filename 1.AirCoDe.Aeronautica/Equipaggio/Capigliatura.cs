using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equipaggio;

/// <summary>
/// Mette i capelli corti a una figura che non li ha.
/// </summary>
/// <remarks>
/// Input: figura in piedi, con la testa coperta da una parte di tipo pelle. Output: la stessa figura con una parte in piu, i capelli, o la
/// figura com'era se la testa non si riconosce.
/// I capelli sono la pelle della calotta spostata in fuori: zero all'attaccatura, il massimo in cima. L'attaccatura e un'altezza angolare
/// vista dal centro del cranio, diversa a ogni direzione: alta sulla fronte, sopra le orecchie, bassa sulla nuca. Ogni vertice tiene le
/// ossa di quello da cui nasce, quindi i capelli seguono la testa in ogni posa.
/// </remarks>
public static class Capigliatura
{
    #region Misure dei capelli

    /// <summary>Attaccatura: direzione dalla fronte alla nuca e altezza angolare, in gradi.</summary>
    /// <remarks>I capelli escono dalla pelle circa sei gradi piu su: sulla fronte a 39 gradi, cioe a poco piu di meta fra occhi e cima.</remarks>
    private static readonly (double Giro, double Altezza)[] Attaccatura = [(0, 33), (30, 31), (50, 21), (60, 8), (67, -12), (75, -14), (82, 6), (106, 6), (116, -14), (128, -27), (146, -35), (180, -39)];

    /// <summary>Spessore ai lati e quanto cresce in cima, in frazione della statura.</summary>
    private const double SpessoreLati = 0.0050, SpessoreCima = 0.0060;

    /// <summary>Gradi in cui lo spessore va da zero al massimo, e quanto i capelli affondano nella pelle all'attaccatura, in frazione della statura.</summary>
    private const double Sfumatura = 24.0, Affondo = 0.0016;

    /// <summary>Centro del cranio sotto la cima della testa, in frazione della statura: all'altezza degli occhi.</summary>
    private const double AltezzaCranio = 0.062;

    #endregion

    #region Capelli dalla pelle della calotta

    /// <summary>La figura con i capelli.</summary>
    public static FiguraArticolata Aggiungi(FiguraArticolata figura)
    {
        int testa = figura.Trova(OssoCorpo.Testa);
        if (testa < 0 || figura.Parti.Any(parte => parte.Tipo == TipoParteFigura.Capelli)) return figura;
        bool DellaTesta(int osso)
        {
            for (int salti = 0; osso >= 0 && salti <= figura.Ossa.Count; osso = figura.Ossa[osso].Padre, salti++)
                if (osso == testa) return true;
            return false;
        }

        ParteFigura? pelle = figura.Parti.Where(parte => parte.Tipo == TipoParteFigura.Pelle)
            .MaxBy(parte => parte.Pesi.Count(pesi => pesi.Where(voce => DellaTesta(voce.Osso)).Sum(voce => voce.Peso) > 0.5));
        if (pelle is null) return figura;
        bool[] diTesta = [.. pelle.Pesi.Select(pesi => pesi.Where(voce => DellaTesta(voce.Osso)).Sum(voce => voce.Peso) > 0.5)];
        if (diTesta.Count(si => si) < 50) return figura;

        #region Centro del cranio

        double statura = figura.Statura;
        Punto3D[] cranio = [.. pelle.Vertici.Where((_, i) => diTesta[i])];
        double quota = cranio.Max(punto => punto.Z) - AltezzaCranio * statura;
        cranio = [.. cranio.Where(punto => punto.Z > quota)];
        double mezzoX = 0.5 * (cranio.Min(punto => punto.X) + cranio.Max(punto => punto.X)), mezzoY = 0.5 * (cranio.Min(punto => punto.Y) + cranio.Max(punto => punto.Y));

        #endregion

        #region Quanto ogni vertice sta sopra l'attaccatura

        double[] sopra = new double[pelle.Vertici.Count];
        for (int i = 0; i < sopra.Length; i++)
        {
            Punto3D punto = pelle.Vertici[i];
            double x = punto.X - mezzoX, y = punto.Y - mezzoY, z = punto.Z - quota;
            double giro = Math.Atan2(Math.Abs(x), -y) * 180.0 / Math.PI, altezza = Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180.0 / Math.PI;
            sopra[i] = diTesta[i] ? altezza - Limite(giro) : double.NegativeInfinity;
        }
        /* La prima fila di facce sotto l'attaccatura resta nella pelle: cosi il bordo e dove i capelli escono, non lungo i lati delle facce. */
        int[][] calotta = [.. pelle.Facce.Where(faccia => faccia.All(vertice => double.IsFinite(sopra[vertice])) && faccia.Any(vertice => sopra[vertice] > 0.0))];
        if (calotta.Length == 0) return figura;

        #endregion

        (double X, double Y, double Z)[] normali = Normali(pelle);
        int[] usati = [.. calotta.SelectMany(faccia => faccia).Distinct()];
        Dictionary<int, int> posto = usati.Select((vertice, i) => (vertice, i)).ToDictionary(voce => voce.vertice, voce => voce.i);
        Punto3D[] vertici = [.. usati.Select(i =>
        {
            double cresce = Math.Clamp(sopra[i] / Sfumatura, 0.0, 1.0), alto = Math.Clamp((pelle.Vertici[i].Z - quota) / (AltezzaCranio * statura), 0.0, 1.0);
            double spessore = statura * ((SpessoreLati + SpessoreCima * alto) * cresce * cresce * (3.0 - 2.0 * cresce) - Affondo * (1.0 - cresce));
            return new Punto3D(pelle.Vertici[i].X + normali[i].X * spessore, pelle.Vertici[i].Y + normali[i].Y * spessore, pelle.Vertici[i].Z + normali[i].Z * spessore);
        })];
        ParteFigura capelli = new("Hair", TipoParteFigura.Capelli, vertici, [.. calotta.Select(faccia => faccia.Select(vertice => posto[vertice]).ToArray())], [.. usati.Select(i => pelle.Pesi[i])]);
        return new FiguraArticolata([.. figura.Parti, capelli], figura.Ossa);
    }

    /// <summary>Altezza dell'attaccatura in una direzione, in gradi.</summary>
    private static double Limite(double giro)
    {
        for (int i = 1; i < Attaccatura.Length; i++)
            if (giro <= Attaccatura[i].Giro)
            {
                double parte = (giro - Attaccatura[i - 1].Giro) / (Attaccatura[i].Giro - Attaccatura[i - 1].Giro);
                return Attaccatura[i - 1].Altezza + parte * (Attaccatura[i].Altezza - Attaccatura[i - 1].Altezza);
            }
        return Attaccatura[^1].Altezza;
    }

    /// <summary>Normale di ogni vertice, dalla somma di quelle delle sue facce, verso l'esterno.</summary>
    private static (double X, double Y, double Z)[] Normali(ParteFigura parte)
    {
        (double X, double Y, double Z)[] somme = new (double, double, double)[parte.Vertici.Count];
        double volume = 0.0;
        foreach (int[] faccia in parte.Facce)
            for (int k = 1; k + 1 < faccia.Length; k++)
            {
                Punto3D a = parte.Vertici[faccia[0]], b = parte.Vertici[faccia[k]], c = parte.Vertici[faccia[k + 1]];
                double x = (b.Y - a.Y) * (c.Z - a.Z) - (b.Z - a.Z) * (c.Y - a.Y), y = (b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z), z = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                volume += a.X * x + a.Y * y + a.Z * z;
                foreach (int vertice in new[] { faccia[0], faccia[k], faccia[k + 1] })
                    somme[vertice] = (somme[vertice].X + x, somme[vertice].Y + y, somme[vertice].Z + z);
            }
        double verso = volume < 0.0 ? -1.0 : 1.0;
        return [.. somme.Select(somma =>
        {
            double lunga = Math.Sqrt(somma.X * somma.X + somma.Y * somma.Y + somma.Z * somma.Z);
            return lunga > 0.0 ? (verso * somma.X / lunga, verso * somma.Y / lunga, verso * somma.Z / lunga) : (0.0, 0.0, 0.0);
        })];
    }

    #endregion
}
