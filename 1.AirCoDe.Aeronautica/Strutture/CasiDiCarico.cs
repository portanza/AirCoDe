using AirCoDe.Aeronautica.Diagrammi;

namespace AirCoDe.Aeronautica.Strutture;

/// <summary>Una condizione di volo che la struttura deve reggere: velocita vera [m/s] e fattore di carico limite.</summary>
public sealed record CasoDiCarico(string Inglese, string Italiano, double Velocita, double FattoreCarico);

/// <summary>
/// Casi di carico simmetrici: i vertici dell'inviluppo di manovra e di quello di raffica.
/// </summary>
/// <remarks>
/// CS-22 Amendment 3: 22.333(b) manovra, a VA e VD con n positivo, a VG e VD con n negativo; 22.333(c) raffiche a VB e VD.
/// I limiti di carico sono quelli di Diagrams, uguali a VD: per la categoria U la norma a VD chiede meno, quindi si sta dal lato sicuro.
/// VG viene dal CL di stallo negativo; se non e dato si usa -0.8, come permette 22.331(d)(1).
/// Massa [kg] e densita [kg/m3]: quelle della planata equilibrata.
/// </remarks>
public sealed record CasiDiCarico(IReadOnlyList<CasoDiCarico> Casi, double Massa, double Densita, double FattorePositivo, double FattoreNegativo)
{
    /// <summary>CL di stallo negativo che la norma accetta senza dati migliori.</summary>
    public const double CLMinimoNorma = -0.8;

    /// <summary>Fattore di carico negativo minimo della categoria acrobatica (CS 22.337).</summary>
    public const double NegativoAcrobatico = -5.0;

    /// <summary>true se il limite positivo e da categoria acrobatica e quello negativo non ci arriva.</summary>
    public bool NegativoScarso => VelocitaMassime.Acrobatico(FattorePositivo) && FattoreNegativo > NegativoAcrobatico;

    /// <summary>Casi dai limiti e dalla polare dei diagrammi; null senza planata equilibrata, che porta massa e densita.</summary>
    public static CasiDiCarico? Da(DatiPrestazioni dati)
    {
        if (dati.Planata is not { } planata) return null;
        double manovra = dati.VelocitaManovra, progetto = dati.VelocitaProgetto, positivo = dati.FattoreCaricoPositivo, negativo = dati.FattoreCaricoNegativo;
        double clNegativo = dati.CLmin ?? CLMinimoNorma, manovraNegativa = Math.Min(dati.VelocitaStallo(negativo, clNegativo), progetto);
        /* Se VD viene prima dell'incrocio con lo stallo, il fattore di carico e quello dello stallo. */
        double Raggiunto(double limite, double velocita, double cl) => limite * Math.Min(1.0, Math.Pow(velocita / dati.VelocitaStallo(limite, cl), 2));

        List<CasoDiCarico> casi =
        [
            new("pull-up at VA", "richiamata a VA", manovra, Raggiunto(positivo, manovra, dati.Polare.CLmax)),
            new("pull-up at VD", "richiamata a VD", progetto, Raggiunto(positivo, progetto, dati.Polare.CLmax)),
            new("push-over at VG", "affondata a VG", manovraNegativa, Raggiunto(negativo, manovraNegativa, clNegativo)),
            new("push-over at VD", "affondata a VD", progetto, Raggiunto(negativo, progetto, clNegativo)),
        ];
        if (dati.Raffiche is { } raffiche)
            casi.AddRange(raffiche.Vertici.Select(vertice => new CasoDiCarico(
                $"gust {(vertice.Raffica > 0.0 ? "up" : "down")} at {(Math.Abs(vertice.Raffica) > InviluppoRaffica.RafficaVD ? "VB" : "VD")}",
                $"raffica in {(vertice.Raffica > 0.0 ? "su" : "giu")} a {(Math.Abs(vertice.Raffica) > InviluppoRaffica.RafficaVD ? "VB" : "VD")}", vertice.Velocita, vertice.FattoreCarico)));
        return new CasiDiCarico(casi, planata.Massa, planata.Densita, positivo, negativo);
    }

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant($"Load Cases: {Casi.Count}, n from {Casi.Min(caso => caso.FattoreCarico):0.00} to {Casi.Max(caso => caso.FattoreCarico):0.00}");
}
