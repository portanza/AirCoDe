using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;

namespace AirCoDe.Prove;

/// <summary>Prove del momento d'inerzia (<see cref="InerziaVelivolo"/>) e della verifica dei comandi (<see cref="VerificaComandi"/>).</summary>
internal static class ProveEquilibrio
{
    #region Momento d'inerzia

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Inerzia e comandi");

        InerziaVelivolo stima = InerziaVelivolo.Stima(530, 14.06, 7.0);
        esito.Verifica("stima di Raymer: rollio, beccheggio, imbardata", stima.Valida && Math.Abs(stima.Ixx - 1636.99) < 0.1 && Math.Abs(stima.Iyy - 937.52) < 0.1 && Math.Abs(stima.Izz - 2234.65) < 0.1,
            $"{stima.Ixx:0.00}, {stima.Iyy:0.00}, {stima.Izz:0.00} kg m2");

        /* Controllo indipendente: le masse puntiformi. Ognuna, ferma nel velivolo che ruota, sente la forza - m omega x (omega x r). */
        (double Massa, Vettore3D Posizione)[] masse = [.. new[] { (100.0, new Vettore3D(1.5, 0, 0)), (40.0, new Vettore3D(0, 2.5, 0)), (60.0, new Vettore3D(0, 0, 0.8)) }
            .SelectMany(m => new[] { (m.Item1, m.Item2), (m.Item1, m.Item2 * -1.0) })];
        static double Q(double valore) => valore * valore;
        InerziaVelivolo daMasse = new(masse.Sum(m => m.Massa * (Q(m.Posizione.Y) + Q(m.Posizione.Z))), masse.Sum(m => m.Massa * (Q(m.Posizione.X) + Q(m.Posizione.Z))), masse.Sum(m => m.Massa * (Q(m.Posizione.X) + Q(m.Posizione.Y))));
        Vettore3D omega = new(-0.03, 0.15, 0.25), atteso = masse.Aggregate(default(Vettore3D), (somma, m) => somma + m.Posizione.Vettoriale(omega.Vettoriale(omega.Vettoriale(m.Posizione)) * -m.Massa));
        esito.Verifica("momento d'inerzia = somma di r x (forza centrifuga) delle masse", (daMasse.Momento(omega) - atteso).Modulo < 1e-9 && atteso.Modulo > 1.0, $"{atteso.X:0.00}, {atteso.Y:0.00}, {atteso.Z:0.00} N m");
        esito.Verifica("rotazione attorno a un asse principale: nessun momento", daMasse.Momento(new Vettore3D(0, 0, 2)).Modulo < 1e-12, "0");
        esito.Verifica("inerzie impossibili rifiutate", !new InerziaVelivolo(100, 100, 300).Valida && !new InerziaVelivolo(0, 100, 100).Valida, "ok");

        Comandi(esito);
    }

    #endregion

    #region Verifica dei comandi

    private static void Comandi(Esito esito)
    {
        const double qS = 12000, b = 14.06, c = 1.12, gradi = Math.PI / 180.0;
        /* Derivate vere del calcolo sull'MDM-01, assi OpenVSP: alettone destro in basso alza l'ala destra (CMx positivo). */
        DerivateStabilitaVspAero derivate = new(new Dictionary<string, double>
        {
            ["CMx_Aileron"] = 0.2487, ["CMy_Aileron"] = 0.0, ["CMz_Aileron"] = 0.0087,
            ["CMx_Elevator"] = 0.0, ["CMy_Elevator"] = -1.0494, ["CMz_Elevator"] = 0.0,
            ["CMx_Rudder"] = 0.0013, ["CMy_Rudder"] = 0.0, ["CMz_Rudder"] = -0.0266,
        });
        static SuperficieMobile Mobile(string nome, TipoSuperficieMobile tipo, double deflessione, double massima)
            => new(nome, tipo, 0.5, 0.4, 0.75, 0.75, 0.02, deflessione, DeflessioneMassimaGradi: massima);
        SuperficieMobile[] mobili = [Mobile("Aileron", TipoSuperficieMobile.Aileron, 2, 20), Mobile("Elevator", TipoSuperficieMobile.Elevator, -3, 25), Mobile("Rudder", TipoSuperficieMobile.Rudder, 0, 30)];

        IReadOnlyList<ComandoVerificato> fermi = VerificaComandi.Calcola(default, derivate, mobili, qS, b, c);
        esito.Verifica("momento residuo nullo: i comandi restano dove sono", fermi.Count == 3 && fermi.All(comando => Math.Abs(comando.NecessariaGradi - comando.AttualeGradi) < 1e-12), string.Join(", ", fermi.Select(comando => $"{comando.NecessariaGradi:0.0}")));

        /* Andata e ritorno: il residuo prodotto da deflessioni note chiede le deflessioni opposte. */
        double da = 4 * gradi, de = 2 * gradi, dr = -5 * gradi;
        Vettore3D residuo = new(-qS * b * (0.2487 * da + 0.0013 * dr), qS * c * -1.0494 * de, -qS * b * (0.0087 * da - 0.0266 * dr));
        IReadOnlyList<ComandoVerificato> trovati = VerificaComandi.Calcola(residuo, derivate, mobili, qS, b, c);
        esito.Verifica("residuo di deflessioni note: si annulla togliendole", Math.Abs(trovati[0].NecessariaGradi - (2 - 4)) < 1e-9 && Math.Abs(trovati[1].NecessariaGradi - (-3 - 2)) < 1e-9 && Math.Abs(trovati[2].NecessariaGradi - 5) < 1e-9,
            string.Join(", ", trovati.Select(comando => $"{comando.Nome} {comando.NecessariaGradi:0.00}")));

        /* Residuo che fa cadere l'ala sinistra: serve l'alettone destro in alto, cioe negativo. */
        ComandoVerificato rollio = VerificaComandi.Calcola(new Vettore3D(-2621.7, 0, 0), derivate, mobili, qS, b, c)[0];
        esito.Verifica("rollio a sinistra: alettone destro in alto", rollio.NecessariaGradi < rollio.AttualeGradi && rollio.Basta, $"{rollio.NecessariaGradi:0.00} gradi, {rollio.Impegno:P0}");

        ComandoVerificato timone = VerificaComandi.Calcola(new Vettore3D(0, 0, 4700), derivate, mobili, qS, b, c)[2];
        esito.Verifica("timone oltre la corsa: non basta, e dice di quanto ingrandirlo", !timone.Basta && Math.Abs(timone.Ingrandimento - Math.Abs(timone.NecessariaGradi) / 30) < 1e-12, $"{timone.NecessariaGradi:0.0} gradi su 30: {timone.Ingrandimento:0.00} volte");
        esito.Verifica("senza timone si verificano gli altri due; senza derivate nessuno", VerificaComandi.Calcola(residuo, derivate, mobili[..2], qS, b, c).Count == 2
            && VerificaComandi.Calcola(residuo, new DerivateStabilitaVspAero(new Dictionary<string, double>()), mobili, qS, b, c).Count == 0, "ok");
    }

    #endregion
}
