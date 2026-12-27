using AirCoDe.Aeronautica.Equipaggio;
using AirCoDe.Aeronautica.Geometria;
using AirCoDe.Aeronautica.Strutture;

namespace AirCoDe.Prove;

/// <summary>
/// Figura seduta ai comandi e contorno della struttura sotto la pelle.
/// </summary>
/// <remarks>
/// La figura e uno scheletro semplice scritto qui, con un vertice su ogni articolazione: dopo la posa le ossa devono avere la stessa
/// lunghezza, mani e piedi devono stare dove chiesto, le due meta del corpo devono essere una lo specchio dell'altra dove la posa lo e.
/// </remarks>
internal static partial class ProveEquipaggio
{
    internal static void Esegui(Esito esito)
    {
        ProvaPosa(esito);
        ProvaCapelli(esito);
        ProvaLettore(esito);
#if PRO
        ProvaPelle(esito);
#endif
    }

    #region Posa seduta

    private static FiguraArticolata Scheletro()
    {
        List<OssoFigura> ossa = [new("pelvis", -1, new(0.0, 0.0, 0.0)), new("spine_01", 0, new(0.0, 0.0, 0.10)), new("spine_02", 1, new(0.0, 0.0, 0.25)), new("neck_01", 2, new(0.0, 0.0, 0.50)), new("head", 3, new(0.0, 0.0, 0.60))];
        foreach ((string lato, double s) in new[] { ("_l", 1.0), ("_r", -1.0) })
        {
            int inizio = ossa.Count;
            ossa.AddRange([
                new("upperarm" + lato, 2, new(0.18 * s, 0.0, 0.46)), new("lowerarm" + lato, inizio, new(0.35 * s, 0.02, 0.24)), new("hand" + lato, inizio + 1, new(0.50 * s, 0.0, 0.04)),
                new("index_01" + lato, inizio + 2, new(0.55 * s, -0.03, -0.04)), new("middle_01" + lato, inizio + 2, new(0.55 * s, 0.0, -0.04)), new("pinky_01" + lato, inizio + 2, new(0.55 * s, 0.04, -0.03)),
                new("thigh" + lato, 0, new(0.09 * s, 0.0, -0.02)), new("calf" + lato, inizio + 6, new(0.10 * s, -0.01, -0.45)), new("foot" + lato, inizio + 7, new(0.10 * s, 0.02, -0.87)), new("ball" + lato, inizio + 8, new(0.12 * s, -0.12, -0.94))]);
        }
        List<Punto3D> vertici = [.. ossa.Select(osso => osso.Articolazione), new(0.0, 0.0, 0.80)];
        List<(int, double)[]> pesi = [.. ossa.Select((_, i) => new[] { (i, 1.0) }), [(4, 1.0)]];
        return new FiguraArticolata([new ParteFigura("Body", TipoParteFigura.Pelle, vertici, [[0, 1, 2]], pesi)], ossa);
    }

    private static void ProvaPosa(Esito esito)
    {
        Esito.Titolo("Figura seduta ai comandi");
        FiguraArticolata figura = Scheletro();
        esito.Verifica("lo scheletro e completo", figura.Mancanti().Count == 0, string.Join(", ", figura.Mancanti()));
        FiguraArticolata monca = figura with { Ossa = [.. figura.Ossa.Select(osso => osso.Nome == "hand_r" ? osso with { Nome = "x" } : osso)] };
        esito.Verifica("un osso che manca viene detto", monca.Mancanti() is ["Mano destra"], string.Join(", ", monca.Mancanti()));

        double statura = 1.70, scala = statura / figura.Statura;
        Punto3D anche = new(0.0, 1.5, -0.25), pedali = new(0.0, 0.85, -0.18);
        FiguraSeduta seduta = PosaSeduta.Applica(figura, new DatiPosa(anche, statura, 0.75, 0.10, pedali, new(0.0, 1.28, -0.02), new(0.22, 1.29, -0.12)));

        double errore = 0.0;
        for (int i = 0; i < figura.Ossa.Count; i++)
            if (figura.Ossa[i].Padre is >= 0 and var padre)
                errore = Math.Max(errore, Math.Abs(seduta.Articolazioni[i].DistanzaDa(seduta.Articolazioni[padre]) - scala * figura.Ossa[i].Articolazione.DistanzaDa(figura.Ossa[padre].Articolazione)));
        esito.Verifica("nessun osso si allunga", errore < 1e-9, $"scarto {errore * 1000.0:0.000000} mm");

        Punto3D Dove(OssoCorpo osso, int lato) => seduta.Articolazioni[figura.Trova(osso, lato)];
        Punto3D a = Dove(OssoCorpo.Coscia, 1), b = Dove(OssoCorpo.Coscia, -1);
        esito.Verifica("le anche stanno sul posto", Math.Abs(a.X + b.X) < 1e-9 && new Punto3D(0.0, 0.5 * (a.Y + b.Y), 0.5 * (a.Z + b.Z)).DistanzaDa(anche) < 1e-9, $"{a} {b}");
        double piedi = new[] { 1, -1 }.Max(lato => Dove(OssoCorpo.Piede, lato).DistanzaDa(new Punto3D(0.10 * lato, pedali.Y, pedali.Z)));
        esito.Verifica("le caviglie arrivano ai pedali", piedi < 1e-9, $"scarto {piedi * 1000.0:0.000000} mm");
        esito.Verifica("le ginocchia si piegano in alto", new[] { 1, -1 }.All(lato => Dove(OssoCorpo.Gamba, lato).Z > anche.Z), $"z {Dove(OssoCorpo.Gamba, 1).Z:0.000}");
        esito.Verifica("le gambe sono una lo specchio dell'altra", Math.Abs(Dove(OssoCorpo.Gamba, 1).X + Dove(OssoCorpo.Gamba, -1).X) < 1e-9 && Math.Abs(Dove(OssoCorpo.Gamba, 1).Z - Dove(OssoCorpo.Gamba, -1).Z) < 1e-9, "");
        esito.Verifica("la testa sta dietro e sopra le anche", seduta.Articolazioni[4].Y > anche.Y + 0.15 && seduta.Articolazioni[4].Z > anche.Z + 0.3, $"{seduta.Articolazioni[4]}");
        double destra = Dove(OssoCorpo.Mano, -1).DistanzaDa(new(0.0, 1.28, -0.02)), sinistra = Dove(OssoCorpo.Mano, 1).DistanzaDa(new(0.22, 1.29, -0.12)), attesa = Math.Sqrt(0.050 * 0.050 + 0.020 * 0.020) * statura;
        esito.Verifica("i polsi stanno a una mano dall'impugnatura", Math.Abs(destra - attesa) < 1e-9 && Math.Abs(sinistra - attesa) < 1e-9, $"{destra * 1000.0:0.0} e {sinistra * 1000.0:0.0} mm, attesi {attesa * 1000.0:0.0}");
        esito.Verifica("i pugni stanno sulle prese", seduta.PresaBarra.DistanzaDa(new(0.0, 1.28, -0.02)) < 1e-6 && seduta.PresaLeva.DistanzaDa(new(0.22, 1.29, -0.12)) < 1e-6, $"{seduta.PresaBarra}");
        double pelle = figura.Ossa.Select((_, i) => seduta.Vertici[0][i].DistanzaDa(seduta.Articolazioni[i])).Max();
        esito.Verifica("la pelle segue le ossa", pelle < 1e-9, $"scarto {pelle * 1000.0:0.000000} mm");

        FiguraSeduta lontana = PosaSeduta.Applica(figura, new DatiPosa(anche, statura, 0.75, 0.10, new(0.0, -5.0, 0.0), new(0.0, -5.0, 0.0), new(0.22, 1.29, -0.12)));
        esito.Verifica("comandi irraggiungibili: gli arti si tendono, senza numeri rotti", lontana.Vertici[0].All(p => double.IsFinite(p.X + p.Y + p.Z)) && lontana.Articolazioni[figura.Trova(OssoCorpo.Piede, 1)].Y > 0.4 && lontana.PresaBarra.Y > 0.5, $"{lontana.Articolazioni[figura.Trova(OssoCorpo.Piede, 1)]}, pugno {lontana.PresaBarra}");
    }

    /// <summary>Una testa a sfera sopra lo scheletro: i capelli devono coprire la cima e la nuca, non la faccia, e seguire la testa.</summary>
    private static void ProvaCapelli(Esito esito)
    {
        Esito.Titolo("Capelli");
        FiguraArticolata nuda = Scheletro();
        esito.Verifica("testa che non si riconosce: figura com'era", ReferenceEquals(Capigliatura.Aggiungi(nuda), nuda), "");

        const int Paralleli = 24, Meridiani = 32;
        const double Raggio = 0.10;
        Punto3D centro = new(0.0, 0.0, 0.72);
        List<Punto3D> vertici = [];
        List<int[]> facce = [];
        for (int i = 0; i <= Paralleli; i++)
            for (int j = 0; j < Meridiani; j++)
            {
                double alto = Math.PI * i / Paralleli, giro = 2.0 * Math.PI * j / Meridiani;
                vertici.Add(new(centro.X + Raggio * Math.Sin(alto) * Math.Cos(giro), centro.Y + Raggio * Math.Sin(alto) * Math.Sin(giro), centro.Z + Raggio * Math.Cos(alto)));
                if (i < Paralleli) facce.Add([i * Meridiani + j, (i + 1) * Meridiani + j, (i + 1) * Meridiani + (j + 1) % Meridiani, i * Meridiani + (j + 1) % Meridiani]);
            }
        FiguraArticolata conTesta = new([.. nuda.Parti, new ParteFigura("Head", TipoParteFigura.Pelle, vertici, facce, [.. vertici.Select(_ => new[] { (4, 1.0) })])], nuda.Ossa);
        FiguraArticolata figura = Capigliatura.Aggiungi(conTesta);
        ParteFigura? capelli = figura.Parti.FirstOrDefault(parte => parte.Tipo == TipoParteFigura.Capelli);
        esito.Verifica("i capelli ci sono, una volta sola", capelli is not null && ReferenceEquals(Capigliatura.Aggiungi(figura), figura), $"{capelli?.Vertici.Count} vertici");
        if (capelli is null) return;
        double[] distanze = [.. capelli.Vertici.Select(punto => punto.DistanzaDa(centro) - Raggio)];
        esito.Verifica("stanno sulla pelle, spessi al massimo due centimetri", distanze.Min() > -0.004 && distanze.Max() is > 0.008 and < 0.022, $"da {distanze.Min() * 1000.0:0.0} a {distanze.Max() * 1000.0:0.0} mm");
        esito.Verifica("coprono la cima e la nuca, non la faccia", capelli.Vertici.Any(punto => punto.Z > centro.Z + Raggio) && capelli.Vertici.Any(punto => punto.Y > 0.08 && punto.Z < centro.Z) && !capelli.Vertici.Any(punto => punto.Y < -0.08 && punto.Z < centro.Z + 0.02), "");
        double fronte = capelli.Vertici.Where(punto => punto.Y < centro.Y && Math.Abs(punto.X) < 0.02 && punto.DistanzaDa(centro) > Raggio + 0.0005).Min(punto => Math.Atan2(punto.Z - centro.Z, centro.Y - punto.Y) * 180.0 / Math.PI);
        esito.Verifica("la fronte non e troppo alta: i capelli escono fra 35 e 46 gradi sopra gli occhi", fronte is > 35.0 and < 46.0, $"{fronte:0} gradi");
        esito.Verifica("la statura non cambia con i capelli", Math.Abs(figura.Statura - conTesta.Statura) < 1e-12, $"{figura.Statura:0.000} m");
        FiguraSeduta seduta = PosaSeduta.Applica(figura, new DatiPosa(new(0.0, 1.60, -0.23), 1.75, 0.75, 0.10, new(0.0, 0.80, -0.15), new(0.0, 1.28, -0.02), new(0.22, 1.29, -0.12)));
        double scala = 1.75 / conTesta.Statura;
        Punto3D[] pelle = [.. seduta.Vertici[1]], posati = [.. seduta.Vertici[2]];
        esito.Verifica("seduti seguono la testa", posati.All(punto => pelle.Min(altro => altro.DistanzaDa(punto)) < 0.022 * scala), "");
    }

    private static void ProvaLettore(Esito esito)
    {
        string Motivo(byte[] contenuto)
        {
            try { LettoreFigura.DaFbx(contenuto); return ""; }
            catch (InvalidDataException errore) { return errore.Message; }
        }
        esito.Verifica("un file che non e FBX viene rifiutato", Motivo([1, 2, 3, 4]).Length > 0 && Motivo(new byte[4096]).Length > 0, Motivo([1, 2, 3, 4]));
        byte[] tronco = [.. "Kaydara FBX Binary  \0"u8, 0x1A, 0x00, 0x4C, 0x1D, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x7F, 1, 0, 0, 0, 0, 0, 0, 0, 4, 65];
        esito.Verifica("un FBX interrotto viene rifiutato", Motivo(tronco).Length > 0, Motivo(tronco));
        /* Un nodo che dice di finire dove comincia: senza controllo si rilegge per sempre. */
        byte[] fermo = [.. "Kaydara FBX Binary  \0"u8, 0x1A, 0x00, 0xE8, 0x1C, 0x00, 0x00, 27, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 65, .. new byte[64]];
        esito.Verifica("un FBX che gira a vuoto viene rifiutato", Motivo(fermo).Length > 0, Motivo(fermo));
    }

    #endregion
}
