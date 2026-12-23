using System.Globalization;
using System.Text;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Profili;

namespace AirCoDe.Aeronautica.Xfoil;

/// <summary>
/// Cosa si chiede a XFOIL: un profilo, i Reynolds, l'aria e le incidenze; ne scrive i file di ingresso.
/// </summary>
/// <remarks>
/// Input: profilo normalizzato, Reynolds sulla corda, Ncrit (9 = galleria del vento media, 11-13 = aliante in aria calma),
/// incidenze da/a e passo in gradi. Output: testo del profilo per LOAD e comandi per la tastiera.
/// Mach = 0: sotto Mach 0.3 la comprimibilita cambia il cl di meno del 5%.
/// I comandi sono verificati sui sorgenti di XFOIL (xfoil.f, xoper.f, plutil.f) e sul manuale (xfoil_doc.txt).
/// </remarks>
public sealed record RichiestaPolareProfilo(
    ProfiloAerodinamico Profilo, IReadOnlyList<double> Reynolds, double Ncrit, double AlfaDaGradi, double AlfaAGradi, double PassoGradi)
{
    #region Limiti

    /// <summary>Pannelli sul profilo; il massimo di XFOIL e 354.</summary>
    private const int NumeroPannelli = 200;

    /// <summary>Iterazioni dello strato limite per ogni incidenza.</summary>
    private const int NumeroIterazioni = 200;

    /// <summary>Incidenze al massimo in una polare.</summary>
    private const int IncidenzeMassime = 400;

    private static readonly CultureInfo Formato = CultureInfo.InvariantCulture;

    #endregion

    #region Controllo dei dati

    /// <summary>Controlla che il calcolo abbia senso. Output: problemi in italiano, vuoti se va bene.</summary>
    public IReadOnlyList<string> Valida()
    {
        List<string> problemi = [];
        if (Reynolds.Count == 0)
            problemi.Add("Serve almeno un numero di Reynolds.");
        if (Reynolds.Any(valore => !(valore is >= 1e4 and <= 1e8)))
            problemi.Add("I numeri di Reynolds devono stare fra 10 000 e 100 milioni.");
        if (!(Ncrit is >= 1.0 and <= 16.0))
            problemi.Add("Ncrit deve stare fra 1 e 16 (9 = valore usuale).");
        if (!(AlfaDaGradi >= -30.0 && AlfaAGradi <= 30.0 && AlfaAGradi > AlfaDaGradi))
            problemi.Add("Le incidenze devono stare fra -30 e 30 gradi, con la finale maggiore dell'iniziale.");
        else if (!(PassoGradi >= 0.05) || (AlfaAGradi - AlfaDaGradi) / PassoGradi > IncidenzeMassime)
            problemi.Add($"Il passo di incidenza deve essere almeno 0.05 gradi, con al massimo {IncidenzeMassime} incidenze.");
        if (Profilo.EstradossoNormalizzato.Count < 5 || Profilo.IntradossoNormalizzato.Count < 5)
            problemi.Add("Il profilo ha troppo pochi punti: ne servono almeno 5 per lato.");
        return problemi;
    }

    #endregion

    #region File del profilo

    /// <summary>
    /// Il profilo come file "labeled" di XFOIL: nome, poi i punti da bordo d'uscita a bordo d'uscita passando dal dorso.
    /// </summary>
    /// <remarks>
    /// Il nome comincia con "ACD": XFOIL prende per coordinate un nome fatto di due numeri, e alcune versioni inciampano
    /// su T e F iniziali. I punti doppi (bordo d'entrata comune ai due lati) farebbero un pannello di lunghezza zero.
    /// </remarks>
    public string FileProfilo()
    {
        string nome = new([.. Profilo.Codice.Where(carattere => char.IsAscii(carattere) && !char.IsControl(carattere)).Take(40)]);
        StringBuilder testo = new($"ACD {nome}\r\n");
        IEnumerable<Punto2D> giro = Profilo.EstradossoNormalizzato.Reverse().Concat(Profilo.IntradossoNormalizzato);
        foreach (Punto2D punto in ImportatoreProfiloAerodinamico.RimuoviDuplicatiConsecutivi([.. giro], 1e-6))
            testo.Append(Formato, $"{punto.X,12:0.0000000} {punto.Y,12:0.0000000}\r\n");
        return testo.ToString();
    }

    #endregion

    #region Comandi

    /// <summary>
    /// Serie di incidenze in cui si divide la polare: dalla piu vicina a zero in su, e poi in giu. Ognuna e un lancio di
    /// XFOIL a parte: se una si blocca oltre lo stallo l'altra non si perde.
    /// </summary>
    public int NumeroSerie => Partenza > 0 ? 2 : 1;

    /// <summary>Indice dell'ultima incidenza.</summary>
    private int Ultimo => (int)Math.Floor((AlfaAGradi - AlfaDaGradi) / PassoGradi + 1e-6);

    /// <summary>Indice dell'incidenza piu vicina a zero.</summary>
    private int Partenza => Math.Clamp((int)Math.Round(-AlfaDaGradi / PassoGradi), 0, Ultimo);

    /// <summary>
    /// I comandi per una serie di una polare, come si scriverebbero a mano.
    /// </summary>
    /// <remarks>
    /// Input: Reynolds, nomi del file del profilo e della polare, corti e nella cartella di lavoro (XFOIL si ferma agli
    /// spazi), serie: 0 in su, 1 in giu.
    /// PLOP, G: spegne la finestra dei grafici. PACC: ogni punto convergente va subito nel file, quindi si salva
    /// anche se XFOIL si ferma prima della fine.
    /// Le incidenze partono da quella piu vicina a zero e vanno verso i due estremi: ogni punto comincia dallo strato
    /// limite del precedente, e partendo da uno stallo XFOIL non converge. Dopo 4 punti non convergenti di fila XFOIL
    /// smette da solo.
    /// </remarks>
    public string Comandi(double reynolds, string fileProfilo, string filePolare, int serie)
    {
        List<string> righe =
        [
            "PLOP", "G", "",
            $"LOAD {fileProfilo}",
            "PPAR", $"N {NumeroPannelli}", "", "",
            "OPER",
            $"ITER {NumeroIterazioni}",
            string.Format(Formato, "VISC {0:0}", reynolds),
            "VPAR", string.Format(Formato, "N {0:0.###}", Ncrit), "",
            "PACC", filePolare, "",
        ];

        string Alfa(int indice) => (AlfaDaGradi + indice * PassoGradi).ToString("0.####", Formato);
        string passo = PassoGradi.ToString("0.####", Formato);

        righe.Add(serie == 0 ? $"ASEQ {Alfa(Partenza)} {Alfa(Ultimo)} {passo}" : $"ASEQ {Alfa(Partenza - 1)} {Alfa(0)} {passo}");
        righe.AddRange(["PACC", "", "QUIT", ""]);
        return string.Join("\r\n", righe);
    }

    /// <summary>Quante incidenze si chiedono per ogni Reynolds.</summary>
    public int NumeroIncidenze => Ultimo + 1;

    #endregion
}
