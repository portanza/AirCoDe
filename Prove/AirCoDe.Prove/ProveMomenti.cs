using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>Prove dei momenti attorno al baricentro in assi corpo, letti dal .polar di VSPAERO.</summary>
/// <remarks>
/// Valori veri: calcolo VSPAERO del 22 dic 2026 sull'MDM-01, flap 10, alettone 5, equilibratore -5 gradi, 24
/// strisce, S 15.7378 m2, b 14.06 m, cref 1.11933 m. Le forze delle strisce dello stesso calcolo danno
/// CMx 0.021989 (alettone destro in basso: piu portanza a destra).
/// </remarks>
internal static class ProveMomenti
{
    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Momenti attorno al baricentro in assi corpo");
        const double pressioneDinamica = 737.5, superficie = 15.7378, apertura = 14.06, corda = 1.1193314;
        string testo = "titolo\n Beta Mach AoA CLtot CDo CDi CDtot L/D E CMxtot CMytot CMztot\n"
            + " 0 0.102 4.1 0.763374525 0.018838891 0.019568955 0.038407846 19.875 0.7546 0.021964704699 -0.035969952922 0.000856815742\n";
        CoefficientiVspAero letti = LettorePolareVspAero.Leggi(testo)!;
        Vettore3D corpo = letti.Momenti(pressioneDinamica, superficie, apertura, corda, TerneVelivolo.Corpo())!.Value;

        esito.Verifica("rollio: piu portanza a destra alza l'ala destra, quindi negativo", Math.Abs(corpo.X + pressioneDinamica * superficie * apertura * 0.021964704699) < 1e-6, $"{corpo.X:0.0} N m");
        esito.Verifica("beccheggio: Cm negativo picchia, stesso segno, diviso per la corda", Math.Abs(corpo.Y + pressioneDinamica * superficie * corda * 0.035969952922) < 1e-6, $"{corpo.Y:0.0} N m");
        esito.Verifica("imbardata: in assi corpo la portanza maggiore a destra tira anche avanti, muso a sinistra", Math.Abs(corpo.Z + pressioneDinamica * superficie * apertura * 0.000856815742) < 1e-6, $"{corpo.Z:0.0} N m");

        /* Conto indipendente: una forza sola, r x F, con le direzioni della terna corpo. Forza di 100 N in alto,
           2 m a destra e 1 m dietro al baricentro. In assi corpo r = (-1, 2, 0), F = (0, 0, -100). */
        Vettore3D atteso = new Vettore3D(-1, 2, 0).Vettoriale(new Vettore3D(0, 0, -100));
        Vettore3D momentoVsp = new Vettore3D(1, 2, 0).Vettoriale(new Vettore3D(0, 0, 100));
        CoefficientiVspAero forzaSola = new(0, 0, 0, 0, 0, 0, 0, 0, momentoVsp.Y, momentoVsp.X, momentoVsp.Z);
        Vettore3D trovato = forzaSola.Momenti(1, 1, 1, 1, TerneVelivolo.Corpo())!.Value;
        esito.Verifica("una forza nota: stesso momento di r x F in assi corpo", (trovato - atteso).Modulo < 1e-12 && atteso == new Vettore3D(-200, -100, 0), $"{trovato.X:0}, {trovato.Y:0}, {trovato.Z:0} N m");

        /* Trasversale a sinistra di una forza verso coda a destra: imbardata positiva. */
        Vettore3D resistenza = new Vettore3D(0, 2, 0).Vettoriale(new Vettore3D(10, 0, 0));
        double imbardata = new CoefficientiVspAero(0, 0, 0, 0, 0, 0, 0, 0, resistenza.Y, resistenza.X, resistenza.Z).Momenti(1, 1, 1, 1, TerneVelivolo.Corpo())!.Value.Z;
        esito.Verifica("resistenza sull'ala destra: muso a destra, positivo", Math.Abs(imbardata - 20) < 1e-12, $"{imbardata:0} N m");

        Vettore3D inclinato = letti.Momenti(pressioneDinamica, superficie, apertura, corda, TerneVelivolo.Corpo(5.0 * Math.PI / 180.0))!.Value;
        esito.Verifica("datum inclinato: beccheggio e modulo uguali, rollio e imbardata si ridistribuiscono",
            Math.Abs(inclinato.Y - corpo.Y) < 1e-9 && Math.Abs(inclinato.Modulo - corpo.Modulo) < 1e-9 && Math.Abs(inclinato.X - corpo.X) > 0.1, $"{inclinato.X:0.0}, {inclinato.Y:0.0}, {inclinato.Z:0.0} N m");

        CoefficientiVspAero? senzaMomenti = LettorePolareVspAero.Leggi(testo.Replace("CMxtot", "Altro"));
        esito.Verifica("file senza CMxtot: il resto si legge, niente momenti", senzaMomenti is not null && senzaMomenti.Cm == letti.Cm && senzaMomenti.Momenti(pressioneDinamica, superficie, apertura, corda, TerneVelivolo.Corpo()) is null, "null");
    }
}
