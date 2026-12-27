using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Ali;
using AirCoDe.Aeronautica.Equilibrio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.OpenVsp;
using AirCoDe.Aeronautica.Riferimenti;

namespace AirCoDe.Prove;

/// <summary>Prove della virata ricavata dal rollio di Earth Frame, e della fessura al centro delle superfici mobili.</summary>
/// <remarks>
/// Derivate vere: VSPAERO -stab del 22 dic 2026 nel file dell'utente (MDM-01, AoA 4.1, beta 0, 36.3 m/s,
/// equilibratore -3.5 gradi), S 15.7378 m2, b 14.06 m, cref 1.11933 m.
/// </remarks>
internal static class ProveVirata
{
    #region Dati di VSPAERO e grandezze di riferimento

    private const double RadiantiPerGrado = Math.PI / 180.0, Gravita = 9.80665, SuperficieAlare = 15.7378, AperturaAlare = 14.06, CordaRiferimento = 1.1193314;

    private const string RigheStabilita = """
        AIRCODE;STAB;CL_Total;0.472184
        AIRCODE;STAB;CL_p;-0.0010231
        AIRCODE;STAB;CL_q;10.0065
        AIRCODE;STAB;CL_r;-0.0030029
        AIRCODE;STAB;CD_Total;0.0209133
        AIRCODE;STAB;CD_p;-0.0016418
        AIRCODE;STAB;CD_q;-0.562689
        AIRCODE;STAB;CD_r;-0.000113
        AIRCODE;STAB;CS_Total;0
        AIRCODE;STAB;CS_p;-0.0404109
        AIRCODE;STAB;CS_q;-0.0001922
        AIRCODE;STAB;CS_r;0.0885362
        AIRCODE;STAB;CMl_Total;-0
        AIRCODE;STAB;CMl_p;-0.570353
        AIRCODE;STAB;CMl_q;-0.0001671
        AIRCODE;STAB;CMl_r;0.0714522
        AIRCODE;STAB;CMm_Total;0.0012735
        AIRCODE;STAB;CMm_p;0.008888
        AIRCODE;STAB;CMm_q;-16.8647
        AIRCODE;STAB;CMm_r;0.012899
        AIRCODE;STAB;CMn_Total;-0
        AIRCODE;STAB;CMn_p;-0.0760388
        AIRCODE;STAB;CMn_q;5.64e-05
        AIRCODE;STAB;CMn_r;-0.0248483
        AIRCODE;STAB;CFx_Total;-0.0129002
        AIRCODE;STAB;CFx_p;-0.0015645
        AIRCODE;STAB;CFx_q;-1.27669
        AIRCODE;STAB;CFx_r;0.000102
        AIRCODE;STAB;CFy_Total;0
        AIRCODE;STAB;CFy_p;-0.0404109
        AIRCODE;STAB;CFy_q;-0.0001922
        AIRCODE;STAB;CFy_r;0.0885362
        AIRCODE;STAB;CFz_Total;0.472471
        AIRCODE;STAB;CFz_p;-0.0011378
        AIRCODE;STAB;CFz_q;9.94071
        AIRCODE;STAB;CFz_r;-0.0030033
        AIRCODE;STAB;CMx_Total;0
        AIRCODE;STAB;CMx_p;0.570353
        AIRCODE;STAB;CMx_q;0.0001671
        AIRCODE;STAB;CMx_r;-0.0714522
        AIRCODE;STAB;CMy_Total;0.0012735
        AIRCODE;STAB;CMy_p;0.008888
        AIRCODE;STAB;CMy_q;-16.8647
        AIRCODE;STAB;CMy_r;0.012899
        AIRCODE;STAB;CMz_Total;0
        AIRCODE;STAB;CMz_p;0.0760388
        AIRCODE;STAB;CMz_q;-5.64e-05
        AIRCODE;STAB;CMz_r;0.0248483
        """;

    /// <summary>Verso della gravita in assi corpo, con rollio phi e beccheggio theta in gradi (prua a 37 gradi, ininfluente).</summary>
    private static Vettore3D Giu(double phi, double theta) => TerneVelivolo.DaRhinoACorpo(TerneVelivolo.Terra(phi * RadiantiPerGrado, theta * RadiantiPerGrado, 37 * RadiantiPerGrado).AsseZ);

    /// <summary>Prodotto scalare.</summary>
    private static double Scalare(Vettore3D primo, Vettore3D secondo) => primo.X * secondo.X + primo.Y * secondo.Y + primo.Z * secondo.Z;

    #endregion

    #region Prove della virata e della fessura al centro

    public static void Esegui(Esito esito)
    {
        Esito.Titolo("Virata dal rollio di Earth Frame");

        #region Dal rollio alla velocita angolare

        CondizioneVolo volo = new(4.1, 0, new CorrenteAsintotica(36.3, 1.225));
        Vettore3D velocita = volo.VelocitaCorpo;
        VirataStazionaria sinistra = VirataStazionaria.DaAssetto(Giu(-30, 0.46), velocita)!, destra = VirataStazionaria.DaAssetto(Giu(30, 0.46), velocita)!;
        esito.Verifica("30 gradi a sinistra a 36.3 m/s: vicino a g tan(phi) / V", sinistra.VelocitaAngolare < 0
            && Math.Abs(sinistra.VelocitaAngolare / (-Gravita * Math.Tan(30 * RadiantiPerGrado) / 36.3) - 1) < 0.005, $"{sinistra.VelocitaAngolare:0.0000} rad/s, raggio {sinistra.Raggio(sinistra.VelocitaOrizzontale(velocita)):0} m, giro {sinistra.Periodo:0.0} s");
        esito.Verifica("destra e sinistra sono specchiate", Math.Abs(sinistra.VelocitaAngolare + destra.VelocitaAngolare) < 1e-12
            && Math.Abs(sinistra.VelocitaAngolareCorpo.Y - destra.VelocitaAngolareCorpo.Y) < 1e-12 && sinistra.VelocitaAngolareCorpo.Y > 0, "q uguale e positiva, p e r opposte");

        double massimo = 0, verticale = 0, lungo = 0, carico = 0;
        foreach (double phi in new[] { -70.0, -30, -1, 5, 45, 75 })
            foreach (double theta in new[] { -20.0, 0, 0.46, 15 })
            {
                Vettore3D giu = Giu(phi, theta);
                VirataStazionaria virata = VirataStazionaria.DaAssetto(giu, velocita)!;
                Vettore3D accelerazione = virata.AccelerazioneBaricentro(velocita);
                /* Pallina al centro: accelerazione laterale uguale alla gravita laterale. */
                massimo = Math.Max(massimo, Math.Abs(accelerazione.Y - Gravita * giu.Y));
                verticale = Math.Max(verticale, Math.Abs(Scalare(accelerazione, giu)));
                lungo = Math.Max(lungo, Math.Abs(Scalare(accelerazione, velocita)));
                double centrifuga = virata.VelocitaAngolare * virata.VelocitaOrizzontale(velocita) / Gravita;
                carico = Math.Max(carico, Math.Abs(virata.FattoreCarico(velocita) - Math.Sqrt(1 + centrifuga * centrifuga)));
            }
        esito.Verifica("coordinata: nessuna forza laterale in assi corpo", massimo < 1e-9, $"{massimo:0.0e+0} m/s2");
        esito.Verifica("accelerazione orizzontale e normale alla velocita", verticale < 1e-9 && lungo < 1e-9, $"{verticale:0.0e+0}, {lungo:0.0e+0}");
        esito.Verifica("n = radice(1 + (Omega V / g)^2)", carico < 1e-12, $"n a 30 gradi {sinistra.FattoreCarico(velocita):0.0000}, 1/cos {1 / Math.Cos(30 * RadiantiPerGrado):0.0000}");
        esito.Verifica("rollio nullo, oltre 80 gradi, rovescio o fermo: nessuna virata", VirataStazionaria.DaAssetto(Giu(0, 4), velocita) is null
            && VirataStazionaria.DaAssetto(Giu(85, 4), velocita) is null && VirataStazionaria.DaAssetto(Giu(180, 0), velocita) is null
            && VirataStazionaria.DaAssetto(Giu(30, 0), default) is null && VirataStazionaria.DaAssetto(Giu(30, 90), velocita) is null, "null");

        #endregion

        #region Momenti e forze per p, q, r

        DerivateStabilitaVspAero derivate = DerivateStabilitaVspAero.Leggi(RigheStabilita)!;
        double pressionePerSuperficie = 0.5 * 1.225 * 36.3 * 36.3 * SuperficieAlare;
        Vettore3D adimensionali = sinistra.VelocitaAngolariAdimensionali(36.3, AperturaAlare, CordaRiferimento);
        (Vettore3D forza, Vettore3D momento) = derivate.IncrementiVirata(adimensionali)!.Value;
        CoefficientiVspAero fermo = new(4.1, 0.1, 0.4722, 0, 0, 0.0209, 0, 0, 0.0012735, 0, 0);
        Vettore3D corpo = (fermo with { CmX = momento.X, Cm = momento.Y, CmZ = momento.Z }).Momenti(0.5 * 1.225 * 36.3 * 36.3, SuperficieAlare, AperturaAlare, CordaRiferimento, TerneVelivolo.Corpo())!.Value;

        /* Stessi momenti dalle righe CMl, CMm, CMn, che VSPAERO scrive gia in assi corpo. */
        Vettore3D diretto = new(pressionePerSuperficie * AperturaAlare * (derivate.InVirata("CMl", adimensionali)!.Value), pressionePerSuperficie * CordaRiferimento * (derivate.InVirata("CMm", adimensionali)!.Value - 0.0012735), pressionePerSuperficie * AperturaAlare * derivate.InVirata("CMn", adimensionali)!.Value);
        esito.Verifica("momenti in assi corpo: CMx, CMy, CMz e CMl, CMm, CMn danno lo stesso", (corpo - diretto).Modulo < 1e-6, $"rollio {corpo.X:0.0}, beccheggio {corpo.Y:0.0}, imbardata {corpo.Z:0.0} N m");
        esito.Verifica("virata a sinistra: l'ala esterna alza (rollio a sinistra), il muso scende, l'imbardata frena la virata", corpo.X is < -300 and > -420 && corpo.Y is < -240 and > -340 && corpo.Z is > 80 and < 140, "segni e ordine di grandezza");
        esito.Verifica("la rotazione q aggiunge portanza", forza.Z > 0 && Math.Abs(forza.Z - (-0.0011378 * adimensionali.X + 9.94071 * adimensionali.Y - 0.0030033 * adimensionali.Z)) < 1e-12, $"{pressionePerSuperficie * forza.Z:0} N");
        /* Forze delle superfici di un calcolo vero dell'MDM (25 dic 2026, alfa 3.9 gradi): CFxtot, CFytot, CFztot e, accanto, CLtot, CDtot, CStot del .polar. */
        RisultatoCaricoApertura intera = new(0.44984, [new StazioneCarico(1.0, 0.5, 0.01, 1, 3.0, 0.0, 1.0, 1.0, 0.02, new Vettore3D(-0.009382908684, -0.003072746989, 0.450244490813), default) { Area = SuperficieAlare }], null);
        DerivateStabilitaVspAero dalleStrisce = derivate.ConStrisce(intera, SuperficieAlare, 3.9, 0.0);
        esito.Verifica("forze del caso base dalle strisce: CL, CD, CS del .polar", Math.Abs(dalleStrisce.Valore("CL", "Total")!.Value - 0.449840031) < 1e-8 && Math.Abs(dalleStrisce.Valore("CD", "Total")!.Value - 0.021262329) < 1e-8
            && Math.Abs(dalleStrisce.Valore("CS", "Total")!.Value + 0.003072747) < 1e-8 && dalleStrisce.Valore("CMy", "Total") == derivate.Valore("CMy", "Total") && dalleStrisce.Valore("CFz", "q") == derivate.Valore("CFz", "q"), $"CD {dalleStrisce.Valore("CD", "Total"):0.00000}");
        esito.Verifica("con la derapata CL, CD, CS restano le proiezioni della stessa forza", derivate.ConStrisce(intera, SuperficieAlare, 3.9, 8.0) is var derapata
            && Math.Abs(Math.Pow(derapata.Valore("CL", "Total")!.Value, 2) + Math.Pow(derapata.Valore("CD", "Total")!.Value, 2) + Math.Pow(derapata.Valore("CS", "Total")!.Value, 2) - intera.Stazioni[0].Forza!.Value.Modulo * intera.Stazioni[0].Forza!.Value.Modulo) < 1e-12, "modulo uguale");
        esito.Verifica("senza forze per striscia: tutto come prima", ReferenceEquals(derivate.ConStrisce(null, SuperficieAlare, 3.9, 0.0), derivate), "invariate");
        esito.Verifica("manca una derivata: niente incrementi", DerivateStabilitaVspAero.Leggi(RigheStabilita.Replace("CMz_r", "Altro"))!.IncrementiVirata(adimensionali) is null, "null");

        #endregion

        #region Bilancio in virata

        const double massa = 530;
        CondizioneVolo inVirata = volo with { Virata = sinistra };
        Vettore3D giuRhino = TerneVelivolo.Terra(-30 * RadiantiPerGrado, 0.46 * RadiantiPerGrado, 0).AsseZ;
        Vettore3D serve = TerneVelivolo.DaCorpoARhino(sinistra.AccelerazioneBaricentro(velocita)) * massa - giuRhino * (massa * Gravita);
        BilancioForze esatto = BilancioForze.Calcola(serve, giuRhino, massa, inVirata)!;
        esito.Verifica("forza m a - W: residuo nullo", esatto.Residuo.Modulo < 1e-6, $"R {serve.Modulo:0} N, Fc {esatto.Centripeta.Modulo:0} N");
        /* A sinistra del pilota: X di Rhino positiva. */
        esito.Verifica("Fc orizzontale, verso l'interno della virata (sinistra)", esatto.Centripeta.X > 0 && Math.Abs(Scalare(esatto.Centripeta, giuRhino)) < 1e-6, $"X Rhino {esatto.Centripeta.X:0} N");

        /* Le forze lette in Rhino il 22 dic 2026 senza rotazione: L 5999, D 277 N; R + W aveva Y -2598.7, Z -1506.5 N. */
        TernaRiferimento vento = TerneVelivolo.Vento(4.1 * RadiantiPerGrado, 0);
        Vettore3D letta = vento.AsseX * -277 + vento.AsseZ * -5999;
        BilancioForze rettilineo = BilancioForze.Calcola(letta, giuRhino, massa, volo)!, curvo = BilancioForze.Calcola(letta, giuRhino, massa, inVirata)!;
        esito.Verifica("senza virata il residuo e quello letto in Rhino", Math.Abs(rettilineo.Residuo.X - 2.8) < 2 && Math.Abs(rettilineo.Residuo.Y + 2598.7) < 1 && Math.Abs(rettilineo.Residuo.Z + 1506.5) < 2,
            $"X {rettilineo.Residuo.X:0.0}, Y {rettilineo.Residuo.Y:0.0}, Z {rettilineo.Residuo.Z:0.0} N");
        esito.Verifica("con la virata resta solo lo squilibrio vero", Math.Abs(curvo.Residuo.Y) < 1 && Math.Abs(curvo.Residuo.Z) < 20 && Math.Abs(curvo.Residuo.X - rettilineo.Residuo.X) < 1e-9,
            $"X {curvo.Residuo.X:0.0}, Y {curvo.Residuo.Y:0.0}, Z {curvo.Residuo.Z:0.0} N");

        #endregion

        #region Fessura al centro

        SuperficieMobile equilibratore = new("Elevator", TipoSuperficieMobile.Elevator, 0, 1, 0.6, 0.6, 0.015, 0);
        DefinizioneAla stabilizzatore = new("Stab", 0.6, 0.0, null, 0.25, [new TrattoAla(1.4, 0.4, 0.0, 0.25, 0.0, 0.0, null)], new Punto3D(6.3, 0.0, 0.05), 0.0, true);
        esito.Verifica("equilibratore dal piano di simmetria: meta unite; alettone, timone, inizio piu in la, non simmetrica: no", equilibratore.MetaUnite(stabilizzatore)
            && !equilibratore.MetaUnite(stabilizzatore with { Simmetrica = false }) && !(equilibratore with { Tipo = TipoSuperficieMobile.Aileron }).MetaUnite(stabilizzatore)
            && !(equilibratore with { Tipo = TipoSuperficieMobile.Rudder }).MetaUnite(stabilizzatore)
            && !(equilibratore with { InizioApertura = 0.1, LarghezzaApertura = 0.9 }).MetaUnite(stabilizzatore), "si, no, no, no, no");
        esito.Verifica("radice fuori dal piano di simmetria: due meta staccate", !equilibratore.MetaUnite(stabilizzatore with { PosizioneRadice = new Punto3D(6.3, 0.32, 0.05) })
            && !equilibratore.MetaUnite(stabilizzatore with { RotazioneXGradi = 45.0 }), "staccate");
        esito.Verifica("fessura fra 0 e 100%", equilibratore.Valida().Count == 0 && (equilibratore with { ProfonditaFessura = 0 }).Valida().Count == 0 && (equilibratore with { ProfonditaFessura = 1 }).Valida().Count == 0
            && (equilibratore with { ProfonditaFessura = 1.2 }).Valida().Count == 1 && (equilibratore with { ProfonditaFessura = double.NaN }).Valida().Count == 1 && (equilibratore with { LarghezzaFessura = -0.001 }).Valida().Count == 1, "0 e 100 si; 120, NaN e larghezza negativa no");

        #endregion
    }

    #endregion
}
