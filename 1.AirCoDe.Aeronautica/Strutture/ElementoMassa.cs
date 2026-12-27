using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Strutture;

/// <summary>
/// Massa e baricentro di un pezzo del velivolo (una centina, un longherone, un pannello di
/// rivestimento, una massa concentrata).
/// </summary>
/// <remarks>
/// Input: nome e tipo del pezzo, nome del materiale, massa in kg, baricentro in metri nella
/// terna OpenVSP (X verso coda, Y verso l'ala destra, Z in alto), la stessa di Xcg in VSPAERO.
/// Output: valore immutabile. Non contiene geometria Rhino: cosi la somma delle masse sta nel
/// dominio e vale per qualunque parte del velivolo, non solo per l'ala.
/// </remarks>
public sealed record ElementoMassa(
    /* Nome del pezzo, es. "Rib 03 R" o "Front Spar R". */
    string Nome,
    /* Tipo del pezzo, es. "Rib", "Spar", "Skin": serve a raggruppare il riepilogo. */
    string Tipo,
    /* Nome del materiale, o testo vuoto. */
    string Materiale,
    /* Massa in kg. */
    double Massa,
    /* Baricentro in metri, terna OpenVSP. */
    Punto3D Baricentro,
    /* Vero se il pezzo non e lungo quanto l'ala: quello di una superficie mobile. */
    bool Corto = false)
{
    /// <summary>A quale parte del velivolo appartiene, es. "Wing", "Fuselage", "Pilot": Centre of Gravity da il baricentro di ognuna.</summary>
    public string Gruppo { get; init; } = "";

    #region Massa totale e baricentro di un insieme di pezzi

    /// <summary>
    /// Somma un insieme di pezzi: massa totale e baricentro complessivo.
    /// </summary>
    /// <remarks>
    /// Input: i pezzi. Output: massa totale e baricentro come media dei baricentri pesata
    /// sulle masse, r_CG = somma(m_i r_i) / somma(m_i); false se la massa totale e nulla
    /// (baricentro non definito).
    /// E la definizione di baricentro di un sistema di masse: vale qualunque sia la forma
    /// dei pezzi, purche il baricentro di ciascuno sia quello vero del pezzo.
    /// </remarks>
    public static bool ProvaSomma(IEnumerable<ElementoMassa> elementi, out double massaTotale, out Punto3D baricentro)
    {
        massaTotale = 0.0;
        double momentoX = 0.0;
        double momentoY = 0.0;
        double momentoZ = 0.0;

        foreach (ElementoMassa elemento in elementi)
        {
            massaTotale += elemento.Massa;
            /* Momento statico (primo momento) della massa rispetto all'origine. */
            momentoX += elemento.Massa * elemento.Baricentro.X;
            momentoY += elemento.Massa * elemento.Baricentro.Y;
            momentoZ += elemento.Massa * elemento.Baricentro.Z;
        }

        if (massaTotale == 0.0)
        {
            baricentro = default;
            return false;
        }

        baricentro = new Punto3D(momentoX / massaTotale, momentoY / massaTotale, momentoZ / massaTotale);
        return true;
    }

    #endregion

    #region Pezzo specchiato sull'altra semiala

    /// <summary>
    /// Lo stesso pezzo sull'altra semiala: stessa massa, baricentro specchiato sul piano XZ.
    /// </summary>
    /// <remarks>Input: nuovo nome. Output: nuovo elemento con Y del baricentro cambiata di segno.</remarks>
    public ElementoMassa Specchiato(string nuovoNome)
        => this with { Nome = nuovoNome, Baricentro = new Punto3D(Baricentro.X, -Baricentro.Y, Baricentro.Z) };

    #endregion

    /// <inheritdoc />
    public override string ToString()
        => $"{Nome}: {Massa * 1000.0:0.##} g, CG ({Baricentro.X:0.####}; {Baricentro.Y:0.####}; {Baricentro.Z:0.####}) m";
}
