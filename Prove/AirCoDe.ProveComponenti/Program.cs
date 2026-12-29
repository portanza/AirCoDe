using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

/*
 * Prove dei componenti GH2: che si carichino tutti e che un file .ghz salvato con la versione precedente continui a funzionare.
 *
 * Si prova l'edizione con cui e compilato questo programma: Debug e Release provano AirCoDe Pro, Free prova AirCoDe, che non deve contenere niente della Pro.
 *
 * componenti.txt e la fotografia di ingressi e uscite di ogni componente all'ultimo commit, Pro/componenti.txt quella dei componenti che sono solo della Pro.
 * Per ogni componente la prova:
 *   1. lo rimonta com'era nella fotografia, come quando GH2 rilegge un vecchio file;
 *   2. lo fa aggiornare da ComponenteAirCoDe;
 *   3. controlla che sia uguale a quello attuale e che gli ingressi rimasti siano gli stessi oggetti, cioe con i loro fili.
 * Se un ingresso o una uscita sparisce senza stare in IngressiTolti o UsciteTolte, o cambia nome, posto o accesso, la prova fallisce. Fallisce anche se sparisce un
 * componente che non sta in componentiTolti, o se cambia il suo IoId, con cui GH2 lo ritrova nei file.
 *
 * Uso: AirCoDe.ProveComponenti [--aggiorna]     --aggiorna riscrive componenti.txt, dopo aver provato quella vecchia.
 *      AirCoDe.ProveComponenti --grafici-approvati "motivo"     riscrive grafici.txt: solo dopo che il cambiamento di un grafico e stato chiesto.
 */

/* Componenti tolti di proposito dopo l'ultimo commit: solo questi possono sparire. */
string[] componentiTolti = [];

#region Caricamento del plugin con le DLL di Rhino

const string Rhino = @"C:\Program Files\Rhino 9";
string qui = Cartella(), radice = Path.GetFullPath(Path.Combine(qui, "..", ".."));
/* bin/Debug/net10.0 di questo programma: il plugin da provare e quello della stessa configurazione. */
string configurazione = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
string plugin = Path.Combine(radice, "3.AirCoDe.ComponentiGH2", "bin", configurazione, "net10.0"), fotografia = Path.Combine(qui, "componenti.txt"), fotografiaPro = Path.Combine(qui, "Pro", "componenti.txt");
bool SoloPro(string componente) => File.Exists(Path.Combine(radice, "3.AirCoDe.ComponentiGH2", "Pro", "Componenti", componente + ".cs"));
#if PRO
const string Edizione = "AirCoDe Pro";
#else
const string Edizione = "AirCoDe";
#endif
if (!Directory.Exists(Rhino))
{
    Console.WriteLine("COMPONENTI: Rhino 9 non e installato, prova saltata.");
    return 0;
}

string[] cartelle = [plugin, Path.Combine(Rhino, @"Plug-ins\Grasshopper2\net8.0"), Path.Combine(Rhino, @"System\netcore"), Path.Combine(Rhino, "System")];
AssemblyLoadContext contesto = new("plugin");
contesto.Resolving += (caricatore, nome) => cartelle.SelectMany(cartella => new[] { ".dll", ".rhp" }.Select(estensione => Path.Combine(cartella, nome.Name + estensione)))
    .FirstOrDefault(File.Exists) is string file ? caricatore.LoadFromAssemblyPath(file) : null;

int fallite = 0;
void Fallita(string testo)
{
    fallite++;
    Console.WriteLine("  [FALLITA] " + testo);
}

Type[] tipi;
try
{
    tipi = contesto.LoadFromAssemblyPath(Path.Combine(plugin, "AirCoDe.rhp")).GetTypes();
}
catch (ReflectionTypeLoadException eccezione)
{
    foreach (string testo in eccezione.LoaderExceptions.OfType<Exception>().Select(errore => errore.Message).Distinct())
        Fallita("tipo che non si carica: " + testo);
    return 1;
}
Type[] componenti = [.. tipi.Where(tipo => !tipo.IsAbstract && tipo.GetConstructor(Type.EmptyTypes) is not null && Antenati(tipo).Any(antenato => antenato.Name == "ComponenteAirCoDe")).OrderBy(tipo => tipo.Name, StringComparer.Ordinal)];

#endregion

#region Fotografia attuale di ingressi e uscite

Dictionary<string, string[]> attuali = [];
foreach (Type tipo in componenti)
    try
    {
        dynamic componente = Activator.CreateInstance(tipo)!;
        attuali[tipo.Name] = [.. (string[])Firma(componente), "ID\t" + Identita(tipo)];
    }
    catch (Exception eccezione)
    {
        Fallita($"{tipo.Name} non si crea: {(eccezione.InnerException ?? eccezione).Message}");
    }

#endregion

#region Componenti salvati con la versione precedente

int provati = 0;
string[] righeSalvate = [.. new[] { fotografia, fotografiaPro }.Where(File.Exists).SelectMany(File.ReadAllLines)];
#if !PRO
righeSalvate = [.. righeSalvate.Where(riga => !SoloPro(riga[..riga.IndexOf('\t')]))];
foreach (string nome in attuali.Keys.Where(SoloPro))
    Fallita($"{nome}: e della Pro e in AirCoDe non deve esserci.");
#endif
if (righeSalvate.Length > 0)
    foreach (IGrouping<string, string> salvato in righeSalvate.Where(riga => riga.Length > 0).GroupBy(riga => riga[..riga.IndexOf('\t')], riga => riga[(riga.IndexOf('\t') + 1)..]))
    {
        if (!attuali.ContainsKey(salvato.Key))
        {
            if (componentiTolti.Contains(salvato.Key)) Console.WriteLine($"  {salvato.Key}: tolto di proposito.");
            else Fallita($"{salvato.Key}: il componente non c'e piu e i file che lo usano si aprirebbero senza. Se e voluto va scritto in componentiTolti.");
            continue;
        }
        provati++;
        string[] firma = [.. salvato.Where(riga => !riga.StartsWith("ID\t"))], attuale = [.. attuali[salvato.Key].Where(riga => !riga.StartsWith("ID\t"))];
        if (salvato.FirstOrDefault(riga => riga.StartsWith("ID\t")) is string identita && !attuali[salvato.Key].Contains(identita))
            Fallita($"{salvato.Key}: e cambiato IoId, i file salvati non lo ritrovano.");
        if (firma.SequenceEqual(attuale)) continue;

        Type tipo = componenti.First(voce => voce.Name == salvato.Key), antenato = Antenati(tipo).First(voce => voce.Name == "ComponenteAirCoDe");
        dynamic componente = Activator.CreateInstance(tipo)!;
        Rimonta(componente, [.. firma.Where(riga => riga.StartsWith("I\t")).Select(riga => riga[2..])], true);
        Rimonta(componente, [.. firma.Where(riga => riga.StartsWith("U\t")).Select(riga => riga[2..])], false);
        Dictionary<string, object> prima = Ingressi(componente);
        antenato.GetMethod("AggiungiParametriMancanti", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke((object)componente, null);
        Dictionary<string, object> dopo = Ingressi(componente);
        string[] ora = Firma(componente);
        if (!ora.SequenceEqual(attuale))
            Fallita($"{salvato.Key}: un file salvato con la versione precedente non si aggiorna. Differenze: {string.Join(", ", firma.Except(attuale).Select(riga => "-" + riga.Replace('\t', ' ')).Concat(attuale.Except(firma).Select(riga => "+" + riga.Replace('\t', ' '))))}. Un ingresso tolto va dichiarato in IngressiTolti.");
        else if (prima.Any(voce => dopo.TryGetValue(voce.Key, out object? rimasto) && !ReferenceEquals(rimasto, voce.Value)))
            Fallita($"{salvato.Key}: un ingresso rimasto perderebbe i suoi fili.");
        else
            Console.WriteLine($"  [OK] {salvato.Key}: il vecchio si aggiorna. {string.Join(", ", firma.Except(ora).Select(riga => "-" + riga.Replace('\t', ' ')).Concat(ora.Except(firma).Select(riga => "+" + riga.Replace('\t', ' '))))}");
    }
else
    Console.WriteLine("  Manca componenti.txt: scrivila con --aggiorna.");

#endregion

#region Spiegazioni dei componenti gia salvati

/* GH2 salva nel file nome e spiegazione del componente: aprendolo devono diventare quelli della versione installata; il nome dato a mano resta. */
{
    int aggiornate = 0;
    foreach (Type tipo in componenti)
    {
        dynamic componente = Activator.CreateInstance(tipo)!;
        string nome = componente.Nomen.Name, spiegazione = componente.Nomen.Info;
        componente.ModifyNameAndInfo(nome, "spiegazione di una versione precedente");
        componente.UserName = "nome dato a mano";
        Antenati(tipo).First(voce => voce.Name == "ComponenteAirCoDe").GetMethod("AggiungiParametriMancanti", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke((object)componente, null);
        if (componente.Nomen.Info != spiegazione || componente.Nomen.Name != nome) Fallita($"{tipo.Name}: da un vecchio file si legge ancora la vecchia spiegazione.");
        else if (componente.UserName != "nome dato a mano") Fallita($"{tipo.Name}: si perde il nome dato a mano.");
        else aggiornate++;
    }
    Console.WriteLine($"  [OK] spiegazioni aggiornate aprendo un vecchio file: {aggiornate} componenti.");
}

#endregion

#region Cosa si disegna e con che colori

/* Le centine restano parallele alla corrente solo nella deriva: e il componente a dirlo, la struttura la riceve gia distesa. */
{
    const string scelta = "CentineSullaCorrente";
    string[] sullaCorrente = [.. componenti.Where(tipo => tipo.GetProperty(scelta, BindingFlags.NonPublic | BindingFlags.Instance) is { } voce && (bool)voce.GetValue(Activator.CreateInstance(tipo))!).Select(tipo => tipo.Name)];
    if (!sullaCorrente.SequenceEqual(["VerticalTail_Component"])) Fallita($"centine parallele alla corrente: {string.Join(", ", sullaCorrente)} invece della sola deriva.");
    else Console.WriteLine("  [OK] centine: parallele alla corrente nella deriva, perpendicolari alla linea dei fuochi nelle altre superfici.");
}

/* Della portanza si vedono le bande colorate e, per confronto, la curva ellittica: le altre linee restano nelle uscite, nascoste. */
{
    dynamic portanza = Activator.CreateInstance(componenti.First(tipo => tipo.Name == "VspAeroSpanLoad_Component"))!;
    string[] nascoste = ["Load Vectors", "Lift Distribution", "Other Distributions"];
    int viste = 0;
    for (int i = 0; i < portanza.Parameters.OutputCount; i++)
    {
        dynamic uscita = portanza.Parameters.Output(i);
        string nome = uscita.Nomen.Name;
        bool nascosta = uscita.Display.ToString() == "Hidden";
        if (nascosta) viste++;
        if (nascosta != nascoste.Contains(nome)) Fallita($"VSPAERO Span Load, {nome}: {(nascosta ? "nascosta, ma si deve vedere" : "si vede, ma deve essere nascosta")}.");
    }
    if (viste == nascoste.Length) Console.WriteLine("  [OK] portanza: si disegnano le bande, non le linee e le curve.");

    /* Una tinta sola, dal chiaro al pieno: mai il rosso, che vuol dire velivolo non in equilibrio. */
    Type carico = contesto.Assemblies.Append(contesto.LoadFromAssemblyPath(Path.Combine(plugin, "AirCoDe.Geometria.dll"))).First(voce => voce.GetName().Name == "AirCoDe.Geometria")
        .GetType("AirCoDe.Geometria.Aerodinamica.GeometriaCaricoApertura")!;
    Dictionary<string, System.Drawing.Color> tavolozza = tipi.First(tipo => tipo.Name == "Tavolozza")
        .GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(campo => campo.FieldType == typeof(System.Drawing.Color))
        .ToDictionary(campo => campo.Name, campo => (System.Drawing.Color)campo.GetValue(null)!);
    foreach (string nome in new[] { "Aria", "Struttura" })
        for (int i = 0; i <= 20; i++)
        {
            var colore = (System.Drawing.Color)carico.GetMethod("ColoreScala")!.Invoke(null, [i / 20.0, tavolozza[nome]])!;
            double frazione = (double)carico.GetMethod("FrazioneScala")!.Invoke(null, [colore, tavolozza[nome]])!;
            if (Math.Abs(frazione - i / 20.0) > 0.01 || colore.B < colore.R) Fallita($"scala {nome}, {i / 20.0}: {colore}, che torna {frazione:0.000}.");
        }

    /* Bande di carico e di flusso: senza bordi, altrimenti si vedono solo righe nere e abbastanza piene da leggere il colore. */
    {
        dynamic banda = tipi.First(tipo => tipo.Name == "Colori").GetMethod("Banda", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [tavolozza["Aria"], 0.5])!;
        string scritti = banda.ToString() + string.Join(" ", ((System.Collections.IEnumerable)banda.Names()).Cast<object>());
        foreach (string spessore in new[] { "NakedThickness", "WeldedThickness", "UnweldedThickness" })
            if (!scritti.Contains(spessore)) Fallita($"bande colorate: manca {spessore}, i bordi neri coprirebbero il colore.");
        foreach (string nome in new[] { "VspAeroSpanLoad_Component.OpacitaNastro", "ShearFlow_Component.OpacitaNastri" })
        {
            string[] parti = nome.Split('.');
            if (componenti.FirstOrDefault(tipo => tipo.Name == parti[0]) is not { } tipoComponente) continue;
            double opacita = (double)tipoComponente.GetField(parti[1], BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
            if (opacita is < 0.4 or > 0.8) Fallita($"{nome} = {opacita}: il colore non si legge, oppure nasconde quello che c'e dietro.");
        }
        Console.WriteLine("  [OK] bande colorate: senza bordi e con il colore leggibile.");
    }

    /* Colori smorzati, tutti diversi e un rosso solo. */
    static double Vivezza(System.Drawing.Color colore) => (Math.Max(colore.R, Math.Max(colore.G, colore.B)) - Math.Min(colore.R, Math.Min(colore.G, colore.B))) / 255.0;
    if (tavolozza.Count < 10 || tavolozza.Values.Distinct().Count() != tavolozza.Count) Fallita("tavolozza: due grandezze hanno lo stesso colore.");
    foreach ((string nome, System.Drawing.Color colore) in tavolozza)
    {
        if (Vivezza(colore) > 0.6) Fallita($"tavolozza, {nome}: {colore} e troppo acceso.");
        if (nome != "Attenzione" && colore.R > 2 * colore.G) Fallita($"tavolozza, {nome}: {colore} e rosso, ma il rosso indica solo cio che non va.");
    }
    /* Nessun componente scrive piu un colore di grandezza per conto suo: resta solo quello delle cose vere, erba, vetro, gomma, figura. */
    string cartellaComponenti = Path.Combine(Cartella(), "..", "..", "3.AirCoDe.ComponentiGH2", "Componenti");
    string[] coseVere = ["EarthFrame_Component.cs", "Canopy_Component.cs", "Wheels_Component.cs", "Pilot_Component.cs", "BakeAircraft_Component.cs", "WindFrame_Component.cs"];
    foreach (string sorgente in new[] { cartellaComponenti, Path.Combine(cartellaComponenti, "..", "Pro", "Componenti") }.Where(Directory.Exists).SelectMany(cartella => Directory.GetFiles(cartella, "*.cs")))
        if (!coseVere.Contains(Path.GetFileName(sorgente)) && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(sorgente), @"Color\.FromArgb\(\d+,"))
            Fallita($"{Path.GetFileName(sorgente)}: un colore scritto a mano, va preso da Tavolozza.");
    Console.WriteLine($"  [OK] colori: {tavolozza.Count} grandezze, un colore smorzato ciascuna; bande e frecce dal chiaro al pieno della stessa tinta.");
}

/* L'asse delle ruote e retto da due fiancate che escono dal foro accanto al mozzo: devono passarci con mezza ruota fuori, come sul velivolo vero. */
{
    Assembly geometria = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(componenti[0].Assembly)!.LoadFromAssemblyName(new AssemblyName("AirCoDe.Geometria"));
    Type tipoRuota = geometria.GetType("AirCoDe.Geometria.Fusoliera.RuotaFissa", true)!;
    MethodInfo passa = geometria.GetType("AirCoDe.Geometria.Fusoliera.CostruttoreSupportiRuota", true)!.GetMethod("PassaDalForo")!;
    object centro = Activator.CreateInstance(tipoRuota.GetProperty("Asse")!.PropertyType, 0.0, 2.0, -0.5)!;
    int senza = 0;
    /* Semiassi del foro presi dal velivolo vero, con Exposed 0,5; l'ultimo e troppo stretto. Il foro lo calcola Rhino, qui non c'e. */
    foreach ((double diametro, double larghezza, double lungo, double largo, bool atteso) in new[] { (0.30, 0.10, 0.1770, 0.0767, true), (0.20, 0.05, 0.1180, 0.0425, true), (0.30, 0.10, 0.1770, 0.0600, false) })
    {
        object ruota = Activator.CreateInstance(tipoRuota, "Main Axle", centro, diametro, larghezza, 0.5)!;
        if ((bool)passa.Invoke(null, [ruota, (lungo, largo)])! == atteso) continue;
        senza++;
        Fallita($"ruota da {diametro} m, foro largo {2.0 * largo} m: le fiancate che reggono l'asse {(atteso ? "non passano piu" : "non ci passano e nessuno avvisa")}.");
    }
    if (senza == 0) Console.WriteLine("  [OK] ruote: le fiancate che reggono l'asse passano dal foro, anche con l'asse al bordo della carenatura.");
}

/* I componenti che l'edizione non conosce: RicercaVoci.NonLetti li riconosce da una proprieta di un tipo non pubblico di Grasshopper. */
{
    Type? segnaposto = Antenati(componenti[0]).First(antenato => antenato.Name == "Component").Assembly.GetType("Grasshopper2.SpecialObjects.PlaceholderComponent");
    if (segnaposto?.GetProperty("OriginalPluginName")?.PropertyType != typeof(string)) Fallita("Grasshopper non dice piu di quale plugin e un segnaposto: Centre of Gravity non avviserebbe delle masse mancanti.");
    else Console.WriteLine("  [OK] componenti mancanti: si riconoscono e Centre of Gravity avvisa.");
}

/* Difetti trovati sul velivolo vero, che senza Rhino non si possono rifare: si controlla che la correzione resti nel sorgente. */
{
    string progetti = Path.Combine(Cartella(), "..", "..");
    (string Sorgente, string Riga, string Perche)[] righe =
    [
        ("3.AirCoDe.ComponentiGH2/Componenti/BakeAircraft_Component.cs", "_pulsante.DaEseguire(bake)", "il bake parte con il mouse premuto, il pulsante resta acceso e il secondo bake non parte"),
        ("3.AirCoDe.ComponentiGH2/Componenti/BakeAircraft_Component.cs", "Label = string.Format(CultureInfo.InvariantCulture, \"Baked", "niente dice quando il bake e finito"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Wing_Component.cs", "MetadatiRadice.Da(ala, risultatoMetri, solido)", "Karman Fairing non sa su che piano comincia la semiala vera e con il diedro si apre una luce"),
        ("3.AirCoDe.ComponentiGH2/Componenti/KarmanFairing_Component.cs", "MetadatiRadice.Leggi(", "il raccordo finisce su un piano suo e si apre una luce con il rivestimento"),
        ("3.AirCoDe.ComponentiGH2/Componenti/ComponenteDefinizioneSuperficie.cs", "{ CentineSullaCorrente = CentineSullaCorrente }", "la definizione della deriva non dice alla struttura di tenere le centine parallele alla corrente"),
        ("2.AirCoDe.Geometria/Ali/CostruttoreAla.cs", "ala.Definizione.CentineSullaCorrente", "la geometria della deriva ignora la scelta delle centine parallele alla corrente"),
        ("3.AirCoDe.ComponentiGH2/Componenti/CentreOfGravity_Component.cs", "RicercaVoci.NonLetti(documento)", "un file fatto con AirCoDe Pro, aperto senza, perde le masse della struttura e il baricentro e sbagliato senza avvisi"),
        ("3.AirCoDe.ComponentiGH2/Componenti/BakeAircraft_Component.cs", "pronti, conservati, passati", "un file fatto con AirCoDe Pro, aperto senza, al primo bake cancella dal modello la struttura gia portata"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Cockpit_Component.cs", ".Contains(\"Wing Joint\")", "senza AirCoDe Pro la vasca attraversa l'attacco dell'ala senza avvisi"),
        ("2.AirCoDe.Geometria/Ali/CostruttoreSuperficiMobili.cs", "DuplicateBrep().Chiuso(tolleranza)", "un'estremita sottile quanto la tolleranza del documento non si chiude e la superficie mobile sparisce"),
        ("2.AirCoDe.Geometria/OrientamentoSolidi.cs", "0.01 * tolleranza, 0.1 * tolleranza, tolleranza", "una punta sottile non si chiude con la tolleranza di un documento in metri"),
        ("2.AirCoDe.Geometria/Fusoliera/CostruttoreRuote.cs", "CostruttoreSupportiRuota.Costruisci(", "l'asse delle ruote non ha a cosa appoggiarsi"),
        ("2.AirCoDe.Geometria/Fusoliera/CostruttoreSupportiRuota.cs", "Contorno(corpo, esterno, ruota", "il contorno delle fiancate torna a dipendere dalle unioni di curve, che con certe misure della ruota non riescono"),
        ("2.AirCoDe.Geometria/Ali/DivisoreSuperficieMobile.cs", "faccia.OuterLoop.To2dCurve()", "un pezzetto di rivestimento sulla cerniera non si riconosce e il rivestimento resta intero"),
        ("2.AirCoDe.Geometria/Ali/DivisoreSuperficieMobile.cs", "Mobile.CernieraInFondo", "i correnti della parte mobile non seguono la cerniera prolungata nella punta"),
        ("2.AirCoDe.Geometria/Ali/CostruttoreSuperficiMobili.cs", "mobile.CernieraInFondo * (fine", "la cerniera disegnata non va dritta nella punta"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Wheels_Component.cs", "Costruisci(corpo, ruote, grandezza, diagnostica, davanti)", "Front Length non arriva al bozzo"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Wheels_Component.cs", "(Voci.AppoggiRuote, 5)", "la struttura della fusoliera non sa dove appoggiano le ruote"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Cockpit_Component.cs", "new(7, Voci.AppoggiRuote)", "il vano della ruota passa attraverso il fondo della vasca"),
        ("3.AirCoDe.ComponentiGH2/Componenti/TailplaneSeat_Component.cs", "(Voci.Sella, 3)", "la struttura non sa dove si infila lo stabilizzatore"),
        ("3.AirCoDe.ComponentiGH2/Componenti/EarthFrame_Component.cs", "distanza * (fusoliera is null ?", "il triangolo delle velocita torna nel baricentro, nascosto dalla fusoliera"),
        ("3.AirCoDe.ComponentiGH2/Componenti/EarthFrame_Component.Legame.cs", "|| !aggiornati())", "trascinando in fretta uno slider si salva uno stato gia superato e V0 cambia da sola"),
        ("3.AirCoDe.ComponentiGH2/Componenti/EarthFrame_Component.Legame.cs", "if (!Aggiornati())", "una soluzione partita a meta scrittura sposta gli slider appena mossi dall'utente"),
        ("3.AirCoDe.ComponentiGH2/Componenti/FlightAttitudes_Component.cs", "?.SenzaRaffica(condizione)", "con Gust acceso cerca l'assetto della raffica invece di quello di volo"),
        ("3.AirCoDe.ComponentiGH2/Componenti/VspAeroPolar_Component.cs", "?.SenzaRaffica(condizione)", "ogni raffica fa ricalcolare tutta la polare"),
        ("2.AirCoDe.Geometria/Raccordi/CostruttoreKarman.cs", "BaseSporgente", "una deriva piu larga della fusoliera fa un raccordo ondulato senza dire perche"),
        ("2.AirCoDe.Geometria/Raccordi/CostruttoreKarman.cs", "Prolungata(corpo, ala, alaEsterna, apertura) is", "il raccordo di una deriva piu larga della fusoliera torna ondulato"),
        ("2.AirCoDe.Geometria/Raccordi/CostruttoreKarman.cs", "rami[1].PointA), sale) is", "con una deriva piu larga della fusoliera Canopy tiene la toppa sotto il raccordo e butta la fusoliera"),
        ("2.AirCoDe.Geometria/Fusoliera/CostruttoreFusoliera.cs", "Math.Min(tolleranza, PrecisioneTaglio)", "in un documento in metri una sezione vicino al foro della ruota resta aperta e la fusoliera sparisce"),
        ("2.AirCoDe.Geometria/Fusoliera/CostruttoreFusoliera.cs", "2.0 * CostruttoreRuote.TolleranzaUnione", "in un documento in millimetri i tagli dei bozzi delle ruote non si chiudono e la fusoliera sparisce"),
        ("3.AirCoDe.ComponentiGH2/Componenti/VspAeroSpanLoad_Component.cs", "\"Elliptic (same CL)\"", "la curva ellittica si vede senza dire che cosa e"),
        ("3.AirCoDe.ComponentiGH2/Componenti/VspAeroSpanLoad_Component.cs", "Parameters.Output(3).Display != ObjectDisplay.Hidden", "l'etichetta della curva ellittica resta anche con la curva nascosta"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Wheels_Component.cs", "(Voci.RuoteEsposte, 6)", "OpenVSP non riceve ne i bozzi ne le ruote"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Fuselage_Component.cs", "new(IngressoRuote, Voci.RuoteEsposte)", "la resistenza delle ruote non entra nel CD0"),
        ("3.AirCoDe.ComponentiGH2/Componenti/Fuselage_Component.cs", "SoloSueRuote(riquadro,", "una fusoliera fatta di sezioni prende la resistenza delle ruote di un'altra"),
        ("3.AirCoDe.ComponentiGH2/Componenti/OpenVspExport_Component.cs", "ScrittoreScriptVelivolo.Scrivi(superfici, fusoliera,", "a OpenVSP arriva la sola ala"),
        /* Il piano delle centine viene da un posto solo: chi se lo rifacesse da se aprirebbe di nuovo un cuneo. */
        ("2.AirCoDe.Geometria/Ali/SemialaVera.cs", ".Centine.A(", "Half Wings e il raccordo cominciano su un piano diverso da quello della prima centina"),
        ("2.AirCoDe.Geometria/Ali/CostruttoreSuperficiMobili.cs", ".Centine.A(", "i fianchi delle superfici mobili non sono paralleli alle centine che li chiudono"),
#if PRO
        .. SorgentiPro.Righe,
        ("3.AirCoDe.ComponentiGH2/Componenti/BakeAircraft_Component.cs", "mobili is not null && quale == PezziInUscita.CentinaInComune", "una centina in comune collegata alla struttura della fusoliera ferma tutto il bake"),
#endif
    ];
    foreach ((string sorgente, string riga, string perche) in righe)
        if (!File.ReadAllText(Path.Combine(progetti, sorgente)).Contains(riga)) Fallita($"{Path.GetFileName(sorgente)}: manca \"{riga}\", {perche}.");
}

/* La struttura senza tagli sta accanto a quella tagliata, su un livello che il bake conosce: uno sconosciuto fermerebbe tutto il bake. */
{
    int prima = fallite;
    Type livelli = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(tipi.First().Assembly)!.LoadFromAssemblyName(new AssemblyName("AirCoDe.Geometria")).GetType("AirCoDe.Geometria.Documento.LivelliVelivolo", true)!;
    string[] tutti = [.. (IEnumerable<string>)livelli.GetProperty("Tutti")!.GetValue(null)!];
    string Intera(string percorso, bool inComune) => (string)livelli.GetMethod("DellaStrutturaIntera")!.Invoke(null, [percorso, inComune])!;
    if (Intera("Ali::Superfici fisse::Struttura", true) != "Ali::Struttura intera::Centine in comune") Fallita("le centine in comune dell'ala non vanno sul loro livello.");
    foreach (string percorso in tutti.Where(voce => voce.EndsWith("::Struttura")))
        foreach (bool inComune in percorso.StartsWith("Fusoliera") ? new[] { false } : [false, true])
            if (!tutti.Contains(Intera(percorso, inComune))) Fallita($"{Intera(percorso, inComune)}: il livello della struttura intera manca fra quelli del bake.");
    if (fallite == prima) Console.WriteLine("  [OK] struttura intera: ogni struttura ha il suo livello.");
}

/* Ogni etichetta ha un tipo e per ogni tipo c'e un interruttore: una nuova senza tipo non si potrebbe spegnere insieme alle sue simili. */
{
    const BindingFlags Interno = BindingFlags.NonPublic | BindingFlags.Instance;
    int prima = fallite, uscite = 0;
    foreach (Type tipo in tipi.Where(voce => !voce.IsAbstract && Antenati(voce).Any(antenato => antenato.Name == "ComponenteAirCoDe")))
    {
        object componente = tipo.GetConstructor(Type.EmptyTypes)!.Invoke(null);
        /* I nomi sui pezzi di un foglio stanno fermi e si nascondono solo tutti insieme. */
        if ((bool)tipo.GetProperty("EtichetteFerme", Interno)!.GetValue(componente)!) continue;
        foreach (int uscita in (IReadOnlyList<int>)tipo.GetProperty("UsciteEtichette", Interno)!.GetValue(componente)!)
        {
            uscite++;
            if (tipo.GetMethod("TipoEtichette", Interno)!.Invoke(componente, [uscita])!.ToString() == "Altro") Fallita($"{tipo.Name}: le etichette dell'uscita {uscita} non hanno un tipo.");
        }
    }
    Type elenco = tipi.First(voce => voce.Name == "TipoEtichetta");
    dynamic nomi = tipi.First(voce => voce.Name == "InterruttoriCanvas").GetField("EtichettePerTipo", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
    if (((System.Collections.IEnumerable)nomi).Cast<object>().Count() != Enum.GetNames(elenco).Length - 1) Fallita("InterruttoriCanvas: un tipo di etichetta non ha il suo interruttore.");
    /* L'interruttore dei flussi spegne anche nastri e frecce, non solo le scritte: il componente li disegna in due passaggi, facce e linee. */
    Type disegnatore = tipi.First(voce => voce.Name == "ComponenteAirCoDe");
    foreach (string passaggio in new[] { "DisplayFaces", "DisplayWires" })
        if (disegnatore.GetMethod(passaggio, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) is null) Fallita($"ComponenteAirCoDe non governa {passaggio}: l'interruttore lascerebbe meta del disegno.");
    foreach (Type flussi in tipi.Where(voce => voce.Name == "ShearFlow_Component"))
        if (flussi.GetProperty("DisegnoDelTipo", Interno)!.GetValue(flussi.GetConstructor(Type.EmptyTypes)!.Invoke(null))?.ToString() != "Flussi") Fallita("Shear Flow: con l'interruttore dei flussi spento restano nastri e frecce.");
    /* L'interruttore della portanza spegne nastro e curve del carico in apertura e lascia le forze. */
    Type carico = tipi.First(voce => voce.Name == "VspAeroSpanLoad_Component");
    object daSpegnere = carico.GetProperty("DisegnoDelleUscite", Interno)!.GetValue(carico.GetConstructor(Type.EmptyTypes)!.Invoke(null))!;
    if (string.Join(" ", ((System.Collections.IEnumerable)daSpegnere).Cast<object>()) != "[0, Portanza] [1, Portanza] [2, Portanza] [3, Portanza] [19, Portanza]") Fallita("VSPAERO Span Load: con Show Lift Distribution spento resta una parte del carico in apertura, o sparisce altro.");
    /* Earth View cambia le forze disegnate e la vista di Rhino: chi disegna le forze si ricalcola; la terna terra gira solo la vista, per non far ripartire chi la usa. */
    string DiCalcolo(string nome)
    {
        Type tipo = tipi.First(voce => voce.Name == nome);
        return string.Join(", ", (IReadOnlyList<string>)tipo.GetProperty("InterruttoriDiCalcolo", Interno)!.GetValue(tipo.GetConstructor(Type.EmptyTypes)!.Invoke(null))!);
    }
    if (DiCalcolo("VspAeroSpanLoad_Component") != "Run Analyses, Earth View") Fallita("VSPAERO Span Load non si ricalcola con Run Analyses o con Earth View: resterebbero le forze dell'altro riferimento.");
    if (DiCalcolo("VspAeroPolar_Component") != "Run Analyses") Fallita("VSPAERO Polar deve ricalcolarsi solo con Run Analyses.");
    Type terra = tipi.First(voce => voce.Name == "EarthFrame_Component");
    if (DiCalcolo("EarthFrame_Component") != "") Fallita("Earth Frame si ricalcola con un interruttore: farebbe ripartire tutto cio che usa la terna.");
    if (terra.GetMethod("InterruttoreToccato", Interno | BindingFlags.DeclaredOnly) is null) Fallita("Earth Frame non risponde a Earth View: la vista di Rhino non girerebbe.");
    if (fallite == prima) Console.WriteLine($"  [OK] etichette divise per tipo: {uscite} uscite.");
}

/* OpenVSP cancella i file .tag dei modelli il cui nome comincia come il suo: due calcoli insieme si toglierebbero i dati (27 dic 2026). */
{
    var nomi = tipi.Select(tipo => (tipo.Name, File: tipo.GetField("NomeFile", BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue() as string)).Where(voce => voce.File is not null).ToArray();
    var scontri = nomi.SelectMany(uno => nomi.Where(altro => altro.Name != uno.Name && altro.File!.StartsWith(uno.File!, StringComparison.OrdinalIgnoreCase)).Select(altro => $"{uno.Name} ({uno.File}) e {altro.Name} ({altro.File})")).ToArray();
    if (nomi.Length < 2) Fallita("nomi dei file di VSPAERO: non trovati nei componenti, la prova non controlla niente.");
    else if (scontri.Length > 0) Fallita($"nomi dei file di VSPAERO: uno comincia come l'altro, {string.Join("; ", scontri)}.");
    else Console.WriteLine($"  [OK] nomi dei file di VSPAERO: {nomi.Length}, nessuno comincia come un altro.");
}

/* I grafici approvati non si toccano: l'aspetto di quelli sul canvas e nella vista deve restare quello di grafici.txt. */
{
    int posto = Array.IndexOf(args, "--grafici-approvati");
    string? motivo = posto >= 0 && posto + 1 < args.Length && !string.IsNullOrWhiteSpace(args[posto + 1]) ? args[posto + 1] : null;
    if (posto >= 0 && motivo is null) Fallita("--grafici-approvati vuole il motivo, per esempio \"opacita del nastro chiesta il 27 dicembre\".");
    int prima = fallite, guardate = 0;
#if PRO
    bool[] parti = [false, true];
#else
    bool[] parti = [false];
#endif
    foreach (bool pro in parti)
    {
        string approvati = pro ? Path.Combine(qui, "Pro", "grafici.txt") : Path.Combine(qui, "grafici.txt");
        string[] attuale = AspettoGrafici.Fotografa(radice, pro);
        guardate += attuale.Length;
        if (motivo is not null) File.WriteAllLines(approvati, [$"# Approvato: {motivo}", .. attuale]);
        else if (!File.Exists(approvati)) Fallita($"manca {Path.GetFileName(approvati)}, l'aspetto approvato dei grafici.");
        else foreach (string differenza in AspettoGrafici.Differenze(File.ReadAllLines(approvati), attuale)) Fallita($"grafico cambiato senza approvazione, {differenza}");
    }
    /* La prova stessa: un'opacita diversa si deve vedere, un commento no. */
    if (AspettoGrafici.Differenze(["a.cs\tOpacita = 0.5"], ["a.cs\tOpacita = 0.2"]).Length != 2 || AspettoGrafici.Differenze(["# nota", "a.cs\tx"], ["a.cs\tx"]).Length != 0)
        Fallita("il confronto dei grafici non riconosce un cambiamento.");
    if (fallite == prima) Console.WriteLine($"  [OK] grafici uguali a quelli approvati: {guardate} voci.");
}

/* Un pulsante si esegue una volta al rilascio, resta in attesa se il calcolo si annulla e funziona anche se era rimasto acceso. */
{
    Type tipo = tipi.First(voce => voce.Name == "ComandoPulsante");
    MethodInfo daEseguire = tipo.GetMethod("DaEseguire", BindingFlags.NonPublic | BindingFlags.Instance)!, fatto = tipo.GetMethod("Fatto", BindingFlags.NonPublic | BindingFlags.Instance)!;
    object comando = Activator.CreateInstance(tipo)!;
    bool Passo(bool premuto) => (bool)daEseguire.Invoke(comando, [premuto])!;
    bool[] letti = [Passo(false), Passo(true), Passo(true), Passo(false), Passo(false)];
    fatto.Invoke(comando, null);
    bool[] dopo = [Passo(false), Passo(true), Passo(false)];
    if (!letti.SequenceEqual([false, false, false, true, true]) || !dopo.SequenceEqual([false, false, true])) Fallita("ComandoPulsante: il pulsante non si esegue una volta sola al rilascio.");
    else Console.WriteLine("  [OK] pulsanti: un comando per clic, al rilascio.");
}

/* Le etichette nel viewport sono in inglese e con il punto decimale: si leggono dal sorgente, riga per riga. */
{
    string cartellaProgetto = Path.Combine(Cartella(), "..", "..");
    string[] italiane = ["ala", "deriva", "fusoliera", "peso", "inerzia", "residua", "residuo", "totale", "gradi", "rollio", "beccheggio", "imbardata", "radiale", "tangenziale", "suolo", "aria", "foglio", "dx", "sx"];
    int lette = 0, prima = fallite;
    foreach (string sorgente in new[] { "2.AirCoDe.Geometria", "3.AirCoDe.ComponentiGH2" }.SelectMany(progetto => Directory.GetFiles(Path.Combine(cartellaProgetto, progetto), "*.cs", SearchOption.AllDirectories))
        .Where(percorso => !percorso.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        foreach (string riga in File.ReadLines(sorgente).Where(riga => System.Text.RegularExpressions.Regex.IsMatch(riga, @"etichette(Forze)?\.Add\(|new EtichettaColorata\(|new TextDot\(|\bEtichetta\(|string NomeDi\(|const string Nome(Forza)?Inerzia|contributi\.Add\(|\(""[^""]+"", \w+Rhino\.AlVettore3d")))
        {
            lette++;
            string scritte = string.Join(" ", System.Text.RegularExpressions.Regex.Matches(riga, @"""([^""]*)""").Select(trovata => System.Text.RegularExpressions.Regex.Replace(trovata.Groups[1].Value, @"\{[^}]*\}", " ")));
            string? parola = italiane.FirstOrDefault(voce => System.Text.RegularExpressions.Regex.IsMatch(scritte, $@"\b{voce}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            if (parola is not null) Fallita($"{Path.GetFileName(sorgente)}, etichetta in italiano, \"{parola}\": {riga.Trim()}");
            if (System.Text.RegularExpressions.Regex.IsMatch(riga, @"\$""[^""]*\{[^}""]*:[F0][^}""]*\}") && !riga.Contains("Invariant")) Fallita($"{Path.GetFileName(sorgente)}, etichetta con la virgola: {riga.Trim()}");
        }
    if (fallite == prima) Console.WriteLine($"  [OK] etichette in inglese e con il punto: {lette} righe lette.");
}

#endregion

if (args.Contains("--aggiorna") && fallite == 0)
{
    void Riscrivi(string file, bool soloPro) => File.WriteAllLines(file, attuali.Where(voce => SoloPro(voce.Key) == soloPro).SelectMany(voce => voce.Value.Select(riga => $"{voce.Key}\t{riga}")));
    Riscrivi(fotografia, false);
#if PRO
    /* Solo la Pro conosce i suoi componenti: la libera scriverebbe un file vuoto. */
    Riscrivi(fotografiaPro, true);
#endif
    Console.WriteLine("  Riscritta la fotografia dei componenti.");
}
Console.WriteLine($"COMPONENTI {Edizione}: {attuali.Count} caricati, {provati} confrontati con la versione precedente, {fallite} falliti.");
return fallite == 0 ? 0 : 1;

#region Funzioni

static string Cartella([CallerFilePath] string sorgente = "") => Path.GetDirectoryName(sorgente)!;

static IEnumerable<Type> Antenati(Type tipo)
{
    for (Type? antenato = tipo.BaseType; antenato is not null; antenato = antenato.BaseType)
        yield return antenato;
}

/* Il codice con cui GH2 scrive il componente nei file: l'argomento di [IoId("...")]. */
static string Identita(Type tipo) => tipo.GetCustomAttributesData().FirstOrDefault(attributo => attributo.AttributeType.Name == "IoIdAttribute")?.ConstructorArguments[0].Value?.ToString() ?? "manca";

/* Una riga per parametro: I o U, nome, accesso. */
static string[] Firma(dynamic componente)
{
    List<string> righe = [];
    for (int i = 0; i < componente.Parameters.InputCount; i++) righe.Add($"I\t{componente.Parameters.Input(i).Nomen.Name}\t{componente.Parameters.Input(i).Access}");
    for (int i = 0; i < componente.Parameters.OutputCount; i++) righe.Add($"U\t{componente.Parameters.Output(i).Nomen.Name}\t{componente.Parameters.Output(i).Access}");
    return [.. righe];
}

static Dictionary<string, object> Ingressi(dynamic componente)
{
    Dictionary<string, object> ingressi = [];
    for (int i = 0; i < componente.Parameters.InputCount; i++) ingressi[(string)componente.Parameters.Input(i).Nomen.Name] = componente.Parameters.Input(i);
    return ingressi;
}

/* Riporta ingressi o uscite a una firma vecchia: leva quelli che non c'erano e rimette quelli tolti, presi da un componente uguale. */
static void Rimonta(dynamic componente, string[] firma, bool ingressi)
{
    dynamic parametri = componente.Parameters;
    Dictionary<string, dynamic> presenti = [];
    for (int i = (int)(ingressi ? parametri.InputCount : parametri.OutputCount) - 1; i >= 0; i--)
    {
        dynamic parametro = ingressi ? parametri.Input(i) : parametri.Output(i);
        presenti[(string)parametro.Nomen.Name] = parametro;
        if (ingressi) parametri.RemoveInput(parametro, null);
        else parametri.RemoveOutput(parametro, null);
    }
    foreach (string riga in firma)
    {
        string[] campi = riga.Split('\t');
        if (!presenti.Remove(campi[0], out dynamic? parametro))
        {
            dynamic donatore = ((object)componente).GetType().GetConstructor(Type.EmptyTypes)!.Invoke(null);
            parametro = ingressi ? donatore.Parameters.Input(0) : donatore.Parameters.Output(0);
            if (ingressi) donatore.Parameters.RemoveInput(parametro, null);
            else donatore.Parameters.RemoveOutput(parametro, null);
            parametro.ModifyNameAndInfo(campi[0], "tolto");
        }
        if (parametro.Access.ToString() != campi[1]) parametro.OverrideAccess((dynamic)Enum.Parse(parametro.Access.GetType(), campi[1]));
        if (ingressi) parametri.AddInput(parametro, null);
        else parametri.AddOutput(parametro, null);
    }
}

#endregion
