using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Geometria.Profili;

namespace AirCoDe.Geometria.Ali;

/// <summary>
/// Un'ala con il profilo di ogni sezione: e il dato che esce da Wing Definition.
/// </summary>
/// <remarks>
/// Input: la definizione (dominio, solo numeri e nomi di file) e un profilo per sezione.
/// Output: valore immutabile. La definizione resta nel dominio, che non conosce Rhino;
/// le curve dei profili stanno qui, nel progetto della geometria.
/// Come in OpenVSP le sezioni sono i tratti piu uno (radice + un'estremita per tratto):
/// il loro numero non si imposta, lo danno i tratti e la catena Inboard Segment.
/// Un profilo puo mancare (null): Wing allora chiede le curve a parte, OpenVSP usa il suo
/// profilo predefinito.
/// </remarks>
public sealed record AlaConProfili(DefinizioneAla Definizione, IReadOnlyList<ProfiloAla?> Profili)
{
    #region Riconoscimento dei dati d'ala

    /// <summary>
    /// Riconosce i dati d'ala che arrivano su un ingresso generico.
    /// </summary>
    /// <remarks>
    /// Input: oggetto letto da un ingresso (AlaConProfili da Wing Definition, oppure
    /// DefinizioneAla da OpenVSP Import). Output: l'ala con i profili (tutti null se non ce
    /// n'erano), false se l'oggetto non e un'ala.
    /// </remarks>
    public static bool Prova(object? dato, out AlaConProfili ala)
    {
        switch (dato)
        {
            case AlaConProfili conProfili:
                ala = conProfili;
                return true;
            case DefinizioneAla definizione:
                ala = new AlaConProfili(definizione, new ProfiloAla?[definizione.NumeroSezioni]);
                return true;
            default:
                ala = null!;
                return false;
        }
    }

    #endregion

    #region Scelta del profilo di ogni sezione

    /// <summary>
    /// Sceglie il profilo di ogni sezione: quelli della definizione, oppure quelli sostitutivi.
    /// </summary>
    /// <remarks>
    /// Input: profili sostitutivi (0, 1 o uno per sezione; per esempio l'ingresso Airfoils di
    /// Wing), canale di diagnostica. Le sezioni sono quelle del progettista: dentro una punta raccordata vale il
    /// profilo da cui parte, come in Wing Definition. Output: un profilo per sezione; false con errore se una
    /// sezione resta senza profilo o i sostitutivi non sono profili.
    /// Sta qui, e non in un componente, perche serve a tutti i componenti che costruiscono
    /// l'ala (Wing, la struttura): una sola regola, scritta una volta.
    /// </remarks>
    public bool ProvaProfiliSezioni(object[] sostituti, IDiagnostica diagnostica, out ProfiloAla[] profili)
    {
        int numeroSezioni = Definizione.NumeroSezioni;
        profili = new ProfiloAla[numeroSezioni];

        if (sostituti.Length > 0)
        {
            if (sostituti.Any(elemento => elemento is not ProfiloAla))
            {
                diagnostica.Errore("Airfoils", "Servono le uscite Airfoil di Airfoil From File.");
                return false;
            }

            IReadOnlyList<(int Primo, int Numero)> gruppi = RaccordoEstremita.Gruppi(Definizione.Tratti);
            if (sostituti.Length != 1 && sostituti.Length != gruppi.Count + 1)
            {
                diagnostica.Errore("Airfoils", $"Servono 1 profilo oppure {gruppi.Count + 1} (uno per sezione); ne sono arrivati {sostituti.Length}.");
                return false;
            }
            if (sostituti.Length > 1)
                sostituti = [sostituti[0], .. gruppi.SelectMany((gruppo, i) => Enumerable.Repeat(sostituti[i], gruppo.Numero - 1).Append(sostituti[i + 1]))];
        }

        for (int i = 0; i < numeroSezioni; i++)
        {
            ProfiloAla? profilo = sostituti.Length switch
            {
                0 => Profili[i],
                1 => (ProfiloAla)sostituti[0],
                _ => (ProfiloAla)sostituti[i],
            };

            if (profilo is null)
            {
                diagnostica.Errore("Profilo mancante",
                    $"La sezione {i} non ha un profilo: collega l'uscita Airfoil di Airfoil From File a Root Airfoil della definizione (ala, piano orizzontale o deriva); basta quello, le estremita lo ereditano. Un'ala di OpenVSP Import non porta i profili: l'ingresso Airfoils di Wing serve solo a disegnarla, per la struttura rifalla con Wing Definition.");
                return false;
            }

            profili[i] = profilo;
        }

        return true;
    }

    #endregion

    /// <inheritdoc />
    public override string ToString() => Definizione.ToString();
}
