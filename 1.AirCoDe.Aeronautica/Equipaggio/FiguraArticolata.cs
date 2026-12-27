using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Equipaggio;

/// <summary>Che cosa copre una parte della figura: serve a darle il colore.</summary>
public enum TipoParteFigura { Pelle, Maglia, Pantaloni, Scarpe, Occhi, Altro, Capelli }

/// <summary>Una parte della figura: vertici nella posa di partenza, facce, e per ogni vertice le ossa che lo muovono con il loro peso.</summary>
public sealed record ParteFigura(string Nome, TipoParteFigura Tipo, IReadOnlyList<Punto3D> Vertici, IReadOnlyList<int[]> Facce, IReadOnlyList<(int Osso, double Peso)[]> Pesi);

/// <summary>Un osso: nome, osso da cui dipende (-1 = nessuno), articolazione nella posa di partenza.</summary>
public sealed record OssoFigura(string Nome, int Padre, Punto3D Articolazione);

/// <summary>
/// Una persona con il suo scheletro, in piedi, nella posa in cui e stata disegnata.
/// </summary>
/// <remarks>
/// Metri, terna Rhino: la persona guarda verso Y negative, la sinistra e verso X positive, Z in alto. Le ossa hanno i nomi del file:
/// <see cref="Trova"/> riconosce quelli piu usati (Unreal, Mixamo, Unity).
/// </remarks>
public sealed record FiguraArticolata(IReadOnlyList<ParteFigura> Parti, IReadOnlyList<OssoFigura> Ossa)
{
    /// <summary>Statura nella posa di partenza, scarpe comprese, capelli esclusi [m].</summary>
    public double Statura { get; } = Parti.Where(parte => parte.Tipo != TipoParteFigura.Capelli).SelectMany(parte => parte.Vertici).Max(punto => punto.Z) - Parti.SelectMany(parte => parte.Vertici).Min(punto => punto.Z);

    #region Riconoscimento delle ossa

    /// <summary>Nomi con cui i programmi chiamano le stesse ossa, senza maiuscole e segni; il lato si scrive # e diventa l, left, r, right.</summary>
    private static readonly Dictionary<OssoCorpo, string[]> Nomi = new()
    {
        [OssoCorpo.Bacino] = ["pelvis", "hips", "hip"],
        [OssoCorpo.Colonna] = ["spine01", "spine", "spine1"],
        [OssoCorpo.Torace] = ["spine03", "spine2", "chest", "upperchest", "spine02"],
        [OssoCorpo.Collo] = ["neck01", "neck"],
        [OssoCorpo.Testa] = ["head"],
        [OssoCorpo.Clavicola] = ["clavicle#", "#shoulder", "shoulder#", "#clavicle"],
        [OssoCorpo.Braccio] = ["upperarm#", "#arm", "#upperarm", "arm#"],
        [OssoCorpo.Avambraccio] = ["lowerarm#", "#forearm", "#lowerarm", "forearm#"],
        [OssoCorpo.Mano] = ["hand#", "#hand"],
        [OssoCorpo.Coscia] = ["thigh#", "#upleg", "#upperleg", "#thigh", "upperleg#"],
        [OssoCorpo.Gamba] = ["calf#", "#leg", "#lowerleg", "#calf", "lowerleg#", "shin#"],
        [OssoCorpo.Piede] = ["foot#", "#foot"],
        [OssoCorpo.Punta] = ["ball#", "#toebase", "#toes", "toe#", "#toe", "toes#"],
        [OssoCorpo.Indice] = ["index01#", "#handindex1", "#indexproximal", "findex01#"],
        [OssoCorpo.Medio] = ["middle01#", "#handmiddle1", "#middleproximal", "fmiddle01#"],
        [OssoCorpo.Mignolo] = ["pinky01#", "#handpinky1", "#littleproximal", "fpinky01#"],
        [OssoCorpo.Pollice] = ["thumb01#", "#handthumb1", "#thumbproximal"],
    };

    /// <summary>Indice dell'osso cercato, -1 se la figura non ce l'ha. Lato: 1 = sinistra, -1 = destra, 0 = ossa al centro.</summary>
    public int Trova(OssoCorpo osso, int lato = 0)
    {
        string[] lati = lato switch { > 0 => ["l", "left"], < 0 => ["r", "right"], _ => [""] };
        foreach (string nome in Nomi[osso])
            foreach (string scritto in lati)
            {
                string cercato = nome.Replace("#", scritto);
                for (int i = 0; i < Ossa.Count; i++)
                    if (Semplice(Ossa[i].Nome) == cercato) return i;
            }
        return -1;
    }

    /// <summary>
    /// L'osso da cui dipendono sia le gambe sia la testa: muovendo lui si muove tutto il corpo. -1 se non c'e.
    /// </summary>
    /// <remarks>Di solito e il bacino; in qualche scheletro bacino e colonna sono fratelli, e l'osso comune sta sopra.</remarks>
    public int Radice()
    {
        List<int> Salita(int osso)
        {
            List<int> salita = [];
            for (; osso >= 0 && salita.Count <= Ossa.Count; osso = Ossa[osso].Padre) salita.Add(osso);
            return salita;
        }
        List<int> sinistra = Salita(Trova(OssoCorpo.Coscia, 1)), destra = Salita(Trova(OssoCorpo.Coscia, -1));
        int comune = Salita(Trova(OssoCorpo.Testa)).FirstOrDefault(osso => sinistra.Contains(osso) && destra.Contains(osso), -1);
        return comune;
    }

    /// <summary>Nome senza maiuscole, segni e prefisso del programma: "mixamorig:LeftArm" diventa "leftarm".</summary>
    private static string Semplice(string nome) => new([.. nome[(nome.LastIndexOf(':') + 1)..].ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    /// <summary>Le ossa che servono a sedersi e che mancano; vuoto se ci sono tutte.</summary>
    public IReadOnlyList<string> Mancanti()
    {
        OssoCorpo[] centrali = [OssoCorpo.Bacino, OssoCorpo.Testa], doppie = [OssoCorpo.Braccio, OssoCorpo.Avambraccio, OssoCorpo.Mano, OssoCorpo.Coscia, OssoCorpo.Gamba, OssoCorpo.Piede];
        string[] mancanti = [.. centrali.Where(osso => Trova(osso) < 0).Select(osso => osso.ToString()),
            .. doppie.SelectMany(osso => new[] { 1, -1 }.Where(lato => Trova(osso, lato) < 0).Select(lato => osso + (lato > 0 ? " sinistra" : " destra")))];
        return mancanti.Length == 0 && Radice() < 0 ? ["l'osso che unisce gambe e busto"] : mancanti;
    }

    #endregion
}

/// <summary>Le ossa che servono a mettere seduta una figura.</summary>
public enum OssoCorpo { Bacino, Colonna, Torace, Collo, Testa, Clavicola, Braccio, Avambraccio, Mano, Coscia, Gamba, Piede, Punta, Indice, Medio, Mignolo, Pollice }
