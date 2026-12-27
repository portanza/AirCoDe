namespace AirCoDe.Aeronautica.Diagrammi;

/// <summary>Etichetta sullo schermo: punto a cui si riferisce, che e anche il centro del testo quando c'e posto, larghezza e altezza del riquadro. In pixel, Y in basso.</summary>
/// <remarks>Accanto = true: dice dove sta il punto, come il baricentro. Si scrive subito sopra il punto e non esce dal disegno con le altre.</remarks>
public readonly record struct EtichettaSchermo(double X, double Y, double Larghezza, double Altezza, bool Accanto = false);

/// <summary>
/// Trova dove scrivere le etichette sullo schermo perche si leggano tutte e lascino vedere il disegno.
/// </summary>
/// <remarks>
/// Input: le etichette con il loro punto e la dimensione del riquadro, e la dimensione dello schermo, in pixel. Output: il centro di ogni riquadro, nello stesso ordine.
/// Metodo:
///   1. affollamento = area di tutti i riquadri divisa per l'area del rettangolo che contiene i punti. Guardando da vicino e piccolo e
///      ogni etichetta resta al suo posto; allontanandosi cresce;
///   2. sopra <see cref="AffollamentoInizio"/> le etichette escono dal disegno: ognuna va, sul raggio che parte dalla media dei punti, verso
///      un'ellisse larga il doppio della loro dispersione: qualche punto lontano, come la punta di una freccia, non la allarga. A
///      <see cref="AffollamentoFine"/> sono tutte fuori. In mezzo la strada e in proporzione, cosi non saltano;
///   3. una alla volta, se il riquadro ne tocca uno gia messo o esce dallo schermo si cerca il posto libero piu vicino su cerchi sempre piu
///      grandi, verso l'esterno;
///   4. le etichette <see cref="EtichettaSchermo.Accanto"/> passano per prime e partono da subito sopra il loro punto: lontane farebbero
///      credere che il punto sia dov'e la scritta.
/// Il risultato dipende solo dall'ingresso: la stessa vista da sempre le stesse posizioni.
/// </remarks>
public static class DisposizioneEtichette
{
    #region Costanti della disposizione

    /// <summary>Affollamento da cui le etichette cominciano a uscire dal disegno, e affollamento a cui sono tutte fuori.</summary>
    public const double AffollamentoInizio = 0.15, AffollamentoFine = 0.45;

    /// <summary>Spazio minimo fra due riquadri [pixel].</summary>
    public const double Spazio = 3.0;

    /// <summary>Quanto sopra il suo punto sta un'etichetta <see cref="EtichettaSchermo.Accanto"/>, in altezze del riquadro: il simbolo resta scoperto.</summary>
    private const double DistanzaAccanto = 1.2;

    /// <summary>Direzioni provate su ogni cerchio, da quella verso l'esterno a quella opposta, e numero massimo di cerchi.</summary>
    private const int NumeroDirezioni = 16, NumeroCerchi = 80;

    #endregion

    #region Posizioni delle etichette

    /// <summary>Centri dei riquadri, nello stesso ordine delle etichette.</summary>
    public static (double X, double Y)[] Calcola(IReadOnlyList<EtichettaSchermo> etichette, double larghezzaSchermo, double altezzaSchermo)
    {
        (double X, double Y)[] centri = [.. etichette.Select(etichetta => (etichetta.X, etichetta.Y))];
        if (etichette.Count < 2)
            return centri;

        double sinistra = etichette.Min(etichetta => etichetta.X), destra = etichette.Max(etichetta => etichetta.X);
        double alto = etichette.Min(etichetta => etichetta.Y), basso = etichette.Max(etichetta => etichetta.Y);
        double centroX = etichette.Average(etichetta => etichetta.X), centroY = etichette.Average(etichetta => etichetta.Y);
        double semiasseX = Semiasse(etichette.Select(etichetta => etichetta.X - centroX)), semiasseY = Semiasse(etichette.Select(etichetta => etichetta.Y - centroY));
        double uscita = Uscita(etichette, (destra - sinistra) * (basso - alto));

        List<(double X, double Y, double Larghezza, double Altezza)> occupati = new(etichette.Count);
        foreach (int i in Enumerable.Range(0, etichette.Count).OrderBy(indice => !etichette[indice].Accanto))
        {
            EtichettaSchermo etichetta = etichette[i];
            if (etichetta.Accanto)
            {
                (double X, double Y) sopra = (Dentro(etichetta.X, etichetta.Larghezza, larghezzaSchermo), Dentro(etichetta.Y - DistanzaAccanto * etichetta.Altezza, etichetta.Altezza, altezzaSchermo));
                centri[i] = PostoLibero(sopra, etichetta, 0.0, -1.0, NumeroDirezioni, larghezzaSchermo, altezzaSchermo, occupati) ?? sopra;
                occupati.Add((centri[i].X, centri[i].Y, etichetta.Larghezza, etichetta.Altezza));
                continue;
            }
            (double direzioneX, double direzioneY) = VersoEsterno(etichetta.X - centroX, etichetta.Y - centroY, i);
            (double x, double y) = Fuori(etichetta, centroX, centroY, semiasseX, semiasseY, direzioneX, direzioneY);
            (double X, double Y) voluto = (etichetta.X + uscita * (x - etichetta.X), etichetta.Y + uscita * (y - etichetta.Y));
            voluto = (Dentro(voluto.X, etichetta.Larghezza, larghezzaSchermo), Dentro(voluto.Y, etichetta.Altezza, altezzaSchermo));
            // Con le etichette che escono dal disegno prima non si cerca posto all'indietro, dove c'e il disegno.
            centri[i] = (uscita > 0.0 ? PostoLibero(voluto, etichetta, direzioneX, direzioneY, NumeroDirezioni / 2, larghezzaSchermo, altezzaSchermo, occupati) : null)
                ?? PostoLibero(voluto, etichetta, direzioneX, direzioneY, NumeroDirezioni, larghezzaSchermo, altezzaSchermo, occupati) ?? voluto;
            occupati.Add((centri[i].X, centri[i].Y, etichetta.Larghezza, etichetta.Altezza));
        }
        return centri;
    }

    /// <summary>Semiasse dell'ellisse che contiene quasi tutti i punti: due volte lo scarto quadratico medio, ma non oltre il punto piu lontano.</summary>
    private static double Semiasse(IEnumerable<double> distanze)
    {
        double[] valori = [.. distanze];
        return Math.Min(2.0 * Math.Sqrt(valori.Average(valore => valore * valore)), Math.Sqrt(2.0) * valori.Max(Math.Abs));
    }

    /// <summary>Coordinata del centro riportata dove il riquadro sta tutto nello schermo.</summary>
    private static double Dentro(double centro, double lato, double schermo)
        => lato + 2.0 * Spazio >= schermo ? schermo / 2.0 : Math.Clamp(centro, lato / 2.0 + Spazio, schermo - lato / 2.0 - Spazio);

    /// <summary>Quanta strada verso l'esterno fanno le etichette: 0 = al loro posto, 1 = tutte fuori dal disegno.</summary>
    private static double Uscita(IReadOnlyList<EtichettaSchermo> etichette, double areaPunti)
    {
        double areaRiquadri = etichette.Sum(etichetta => etichetta.Larghezza * etichetta.Altezza);
        double affollamento = areaRiquadri / Math.Max(areaPunti, 1.0);
        return Math.Clamp((affollamento - AffollamentoInizio) / (AffollamentoFine - AffollamentoInizio), 0.0, 1.0);
    }

    /// <summary>Versore dal centro del disegno verso il punto; se il punto e nel centro, una direzione diversa per ogni etichetta.</summary>
    private static (double X, double Y) VersoEsterno(double x, double y, int indice)
    {
        double lunghezza = Math.Sqrt(x * x + y * y);
        if (lunghezza > 1.0)
            return (x / lunghezza, y / lunghezza);
        // Angolo aureo: direzioni successive ben sparse senza contare le etichette.
        double angolo = indice * Math.PI * (3.0 - Math.Sqrt(5.0));
        return (Math.Cos(angolo), Math.Sin(angolo));
    }

    /// <summary>Punto fuori dal disegno: sull'ellisse dei punti allargata del riquadro. Se il punto e gia oltre, resta dov'e.</summary>
    private static (double X, double Y) Fuori(EtichettaSchermo etichetta, double centroX, double centroY, double semiasseX, double semiasseY, double direzioneX, double direzioneY)
    {
        semiasseX += etichetta.Larghezza / 2.0 + etichetta.Altezza;
        semiasseY += 1.5 * etichetta.Altezza;
        double raggio = 1.0 / Math.Sqrt(direzioneX * direzioneX / (semiasseX * semiasseX) + direzioneY * direzioneY / (semiasseY * semiasseY));
        double attuale = (etichetta.X - centroX) * direzioneX + (etichetta.Y - centroY) * direzioneY;
        return attuale >= raggio ? (etichetta.X, etichetta.Y) : (centroX + raggio * direzioneX, centroY + raggio * direzioneY);
    }

    #endregion

    #region Ricerca del posto libero

    /// <summary>Il posto libero piu vicino a quello voluto, null se non c'e; a parita di distanza vince la direzione verso l'esterno.</summary>
    private static (double X, double Y)? PostoLibero((double X, double Y) voluto, EtichettaSchermo etichetta, double direzioneX, double direzioneY, int direzioniProvate,
        double larghezzaSchermo, double altezzaSchermo, List<(double, double, double, double)> occupati)
    {
        if (Libero(voluto.X, voluto.Y, etichetta, occupati))
            return voluto;

        double angoloEsterno = Math.Atan2(direzioneY, direzioneX), passo = Math.Max(4.0, etichetta.Altezza / 2.0);
        for (int cerchio = 1; cerchio <= NumeroCerchi; cerchio++)
            for (int k = 0; k < direzioniProvate; k++)
            {
                // 0, +1, -1, +2, -2...: ci si allontana a poco a poco dalla direzione verso l'esterno.
                double angolo = angoloEsterno + (k % 2 == 1 ? (k + 1) / 2 : -k / 2) * 2.0 * Math.PI / NumeroDirezioni;
                double x = voluto.X + cerchio * passo * Math.Cos(angolo), y = voluto.Y + cerchio * passo * Math.Sin(angolo);
                if (x == Dentro(x, etichetta.Larghezza, larghezzaSchermo) && y == Dentro(y, etichetta.Altezza, altezzaSchermo) && Libero(x, y, etichetta, occupati))
                    return (x, y);
            }
        return null;
    }

    /// <summary>true se il riquadro, centrato nel punto, non tocca quelli gia messi.</summary>
    private static bool Libero(double x, double y, EtichettaSchermo etichetta, List<(double X, double Y, double Larghezza, double Altezza)> occupati)
    {
        foreach ((double altroX, double altroY, double larghezza, double altezza) in occupati)
            if (Math.Abs(x - altroX) < (etichetta.Larghezza + larghezza) / 2.0 + Spazio && Math.Abs(y - altroY) < (etichetta.Altezza + altezza) / 2.0 + Spazio)
                return false;
        return true;
    }

    #endregion
}
