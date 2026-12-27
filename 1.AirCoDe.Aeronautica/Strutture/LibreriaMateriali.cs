namespace AirCoDe.Aeronautica.Strutture;

/// <summary>Materiali della libreria; i nomi compaiono nel menu dell'ingresso Library di Material.</summary>
public enum MaterialeLibreria
{
    /* Nessuno: i dati li da l'utente. */
    Custom = 0,
    SitkaSpruce = 1,
    DouglasFir = 2,
    YellowBirch = 3,
    WhiteAsh = 4,
    Balsa = 5,
    Okoume = 6,
    BirchPlywood = 7,
    CarbonEpoxyUD = 8,
    CarbonEpoxyFabric = 9,
    GlassEpoxyUD = 10,
    GlassEpoxyFabric = 11,
    Steel4130 = 12,
    PvcFoamH80 = 13,
}

/// <summary>
/// Dati pubblicati dei materiali piu usati su alianti e piccoli velivoli.
/// </summary>
/// <remarks>
/// Letti dalle fonti il 22 dic 2026, il compensato il 24 dic 2026. Sono valori medi per il progetto preliminare, NON ammissibili di
/// calcolo: per quelli servono le schede del fornitore o prove. Cio che la fonte non da resta null.
/// Legni: massa a secco all'aria (12% di umidita), modulo a flessione, resistenza a flessione e a
/// compressione lungo la fibra. Compositi: lungo la fibra, 60% di fibra in volume per gli
/// unidirezionali e 50% per i tessuti, prova a secco a temperatura ambiente; la fonte li da come indicativi.
/// Acciaio: 4130 normalizzato; la scheda non da la resistenza a taglio.
/// Schiuma: PVC da 80 kg/m3, valori nominali della scheda del produttore a 23 gradi; modulo e resistenze perpendicolari alla lastra.
/// I colori servono solo a distinguere i pezzi nel viewport.
/// </remarks>
public static class LibreriaMateriali
{
    private const string Compositi = "performance-composites.com, Mechanical Properties of Carbon Fibre Composite Materials (indicative)";

    #region Dati pubblicati di legni, compensato e compositi

    /// <summary>Il materiale della libreria, o null per Custom.</summary>
    public static Materiale? Leggi(MaterialeLibreria quale) => quale switch
    {
        MaterialeLibreria.SitkaSpruce => Legno("Sitka Spruce", 425, 11.03, 70.0, 38.2, new(222, 184, 135), "sitka-spruce"),
        MaterialeLibreria.DouglasFir => Legno("Douglas Fir", 510, 12.17, 86.2, 47.9, new(205, 150, 100), "douglas-fir"),
        MaterialeLibreria.YellowBirch => Legno("Yellow Birch", 690, 13.86, 114.5, 56.3, new(214, 180, 130), "yellow-birch"),
        MaterialeLibreria.WhiteAsh => Legno("White Ash", 675, 12.00, 103.5, 51.1, new(224, 200, 160), "white-ash"),
        MaterialeLibreria.Balsa => Legno("Balsa", 150, 3.71, 19.6, 11.6, new(240, 220, 185), "balsa"),
        MaterialeLibreria.Okoume => Legno("Okoume", 430, 8.47, 75.0, 36.2, new(200, 140, 110), "okoume"),
        /* Compensato da 4 mm, 3 strati, lungo la fibra esterna; resistenze caratteristiche (5%), piu basse della media. */
        MaterialeLibreria.BirchPlywood => new("Birch Plywood", 680, "Handbook of Finnish Plywood, tables 3-1, 3-2, 3-7 (4 mm, along the face grain, characteristic strengths)",
            10.694, 0.62, 65.9, 45.8, 31.8, 9.5, new(205, 170, 110)),
        MaterialeLibreria.CarbonEpoxyUD => new("Carbon/Epoxy UD", 1600, Compositi, 135, 5, null, 1500, 1200, 70, new(45, 45, 50)),
        MaterialeLibreria.CarbonEpoxyFabric => new("Carbon/Epoxy Fabric", 1600, Compositi, 70, 5, null, 600, 570, 90, new(60, 60, 65)),
        MaterialeLibreria.GlassEpoxyUD => new("E-Glass/Epoxy UD", 1900, Compositi, 40, 4, null, 1000, 600, 40, new(190, 215, 200)),
        MaterialeLibreria.GlassEpoxyFabric => new("E-Glass/Epoxy Fabric", 1900, Compositi, 25, 4, null, 440, 425, 40, new(205, 225, 210)),
        MaterialeLibreria.Steel4130 => new("Steel 4130 normalized", 7850, "matweb.com, AISI 4130 Steel, normalized at 870 C (yield 435 MPa)",
            205, 80, null, 670, null, null, new(130, 135, 145)),
        MaterialeLibreria.PvcFoamH80 => new("PVC Foam H80", 80, "Diab, Divinycell H datasheet rev 26 SI, May 2026 (nominal values)",
            0.095, 0.027, null, 2.5, 1.4, 1.15, new(240, 230, 175)),
        _ => null,
    };

    /// <summary>Un legno di wood-database.com: densita in kg/m3, modulo di Young in GPa, resistenze in MPa.</summary>
    private static Materiale Legno(string nome, double densita, double moduloYoung, double flessione, double compressione, ColoreMateriale colore, string pagina)
        => new(nome, densita, $"wood-database.com/{pagina} (average)", moduloYoung, null, flessione, null, compressione, null, colore);

    #endregion
}
