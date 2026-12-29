# Guida ai componenti di AirCoDe

Versione 2.1.0, per Grasshopper 2 su Rhino 9. Per ogni componente: a cosa serve, come calcola, quali ingressi e quali uscite ha.

I nomi di componenti, ingressi e uscite sono in inglese, come sul canvas; solo `Leggi Parametro` e `Scrivi Parametro` hanno il nome in italiano. In fondo c'è [l'elenco dei limiti](#limiti-da-ricordare) da tenere presenti leggendo i risultati.

## Come si usano insieme

Il percorso tipico, dal profilo alla struttura:

1. **Profili.** `Airfoil From File` legge i profili e li ricostruisce come curve lisce.
2. **Superfici.** `Wing Definition`, `Horizontal Tail` e `Vertical Tail` raccolgono le misure; `Control Surface` aggiunge alettoni, flap, equilibratore e timone; `Wing` disegna.
3. **Fusoliera.** `Fuselage Sections` la disegna sul canvas, sezione per sezione, oppure `Fuselage Shape` da tre linee; `Fuselage` la prepara per l'analisi, `Canopy` ricava il vetro, `Karman Fairing` raccorda le superfici.
4. **Condizione di volo.** `Wind Frame` fissa baricentro, incidenza, derapata e velocità. `Body Frame` ed `Earth Frame` danno gli assi corpo e l'assetto rispetto al suolo.
5. **Aerodinamica.** `VSPAERO Span Load` analizza **un** assetto, `VSPAERO Polar` tante incidenze e deflessioni. `Airfoil Polar` aggiunge la resistenza di profilo di XFOIL.
6. **Meccanica del volo.** `Glide Trim` trova le planate in equilibrio, `Diagrams` disegna polare, odografa e V-n, `Flight Attitudes` trova i comandi per planata, virata e scivolata.
7. **Interno.** `Cockpit` fa il guscio interno, `Material` descrive i materiali. La struttura vera e propria, con carichi e verifiche, è in [AirCoDe Pro](#le-due-edizioni).
8. **Baricentro.** `Pilot` e `Part Mass` aggiungono ciò che sta a bordo, `Centre of Gravity` somma tutto.
9. **Consegna.** `Bake Aircraft` porta tutto in Rhino, ogni parte sul suo livello.

Si può cominciare dalla sola ala: tutto il resto è facoltativo e si aggiunge dopo, senza rifare i collegamenti già fatti.

## Le due edizioni

| | AirCoDe | AirCoDe Pro |
|---|---|---|
| Geometria, abitacolo, piloti, pesi e baricentro | sì | sì |
| OpenVSP, VSPAERO, XFOIL, meccanica del volo, diagrammi | sì | sì |
| Struttura in legno, attacco dell'ala, cerniere, comandi | no | sì |
| Carichi, flussi di taglio, verifiche di resistenza | no | sì |
| Solidi per la stampa 3D e nesting | no | sì |
| Licenza | Apache 2.0, codice aperto | commerciale |

AirCoDe Pro contiene tutto AirCoDe: si installa **al posto** di AirCoDe, non insieme. Questa guida descrive i componenti che stanno in tutte e due; quelli che sono solo della Pro hanno una guida a parte, consegnata con lei. Dove qui se ne trova il nome, è per dire a cosa si collegano: `Spar`, `Skin`, `Wood Rib`, `Wood Wing Structure`, `Wood Fuselage Structure`, `Wing Joint`, `Hinges`, `Control Linkage`, `Wing Loads`, `Shear Flow`, `Aircraft Solids`, `Nesting`.

I file `.ghz` sono gli stessi. Un file fatto con la Pro si apre anche con AirCoDe: i componenti che mancano restano come segnaposto con i loro fili e si conservano salvando, ma non calcolano. `Centre of Gravity` avvisa, perché senza le masse della struttura il baricentro sarebbe sbagliato.

## Dati senza fili

Alcuni componenti si trovano da soli, senza filo: uno pubblica un dato, gli altri lo prendono. Basta che stiano nella stessa definizione.

| Dato | Lo pubblica | Lo prendono |
|---|---|---|
| Condizione di volo | `Wind Frame` | `VSPAERO Span Load`, `VSPAERO Polar`, `Flight Attitudes`, `Glide Trim`, `Diagrams`, `OpenVSP Export` |
| Rollio e verticale | `Earth Frame` | `Flight Attitudes` |
| Vento e raffica | `Earth Frame` | `VSPAERO Span Load`, `Diagrams`, `VSPAERO Polar`, `Flight Attitudes` |
| Fusoliera | `Fuselage` | `Earth Frame`, `Wing Joint`, `Control Linkage`, i due componenti VSPAERO, `Flight Attitudes`, `Moment Arms`, `OpenVSP Export` |
| Bozzi delle ruote e ruote esposte | `Wheels` | `Fuselage` |
| Carichi e sollecitazioni | `VSPAERO Span Load`, `Wing Loads` | `Wing Loads`, `Shear Flow` |
| Tabella aerodinamica e planata | `VSPAERO Polar`, `Glide Trim` | `Glide Trim`, `Diagrams` |
| Casi di carico: velocità, fattori di carico e strisce | `Diagrams`, `VSPAERO Polar` | `Wing Loads` |
| Attacco dell'ala | `Wing Joint` | le due strutture, `Wing Loads`, `Cockpit` |
| Raccordi | ogni `Karman Fairing` | `Wood Fuselage Structure` |
| Appoggi delle ruote | `Wheels` | `Wood Fuselage Structure`, `Cockpit` |
| Sella dello stabilizzatore | `Tailplane Seat` | `Wood Fuselage Structure`; alla struttura della deriva va con il filo |
| Piloti | ogni `Pilot` | `Cockpit`, `Control Linkage` |
| Masse e baricentri | strutture, `Wing Joint`, `Hinges`, `Control Linkage`, `Canopy`, `Cockpit`, `Pilot`, `Wheels`, `Part Mass` | `Centre of Gravity` |

- **Un parametro, un comando.** Ogni grandezza si scrive in un posto solo: velocità, densità e derapata in `Wind Frame`, rollio, vento e raffica in `Earth Frame`, la radice della semiala nella definizione d'ala. Gli altri componenti la leggono da lì.
- **Il filo ha la precedenza.** Se l'ingresso è collegato vale il filo. Fa eccezione `Centre of Gravity`, dove ciò che arriva dal filo si aggiunge.
- **Più componenti dello stesso tipo.** Con due `Wind Frame` non si può sapere quale vale: compare un avviso e serve il filo.
- **Componenti spenti.** Un componente disabilitato non pubblica niente.

## Convenzioni

| Cosa | Regola |
|---|---|
| Numeri | Gli ingressi numerici di lunghezza sono in **metri**, qualunque sia l'unità del documento Rhino. Fanno eccezione `Centre Slot Width` e `Gap` di `Control Surface` (in mm) e `Value` di `Scrivi Parametro`, nell'unità scritta in `Model Unit` |
| Punti, curve, superfici | Sono nelle unità del documento, baricentro compreso. Fa eccezione `Root LE Position`, sempre in metri |
| Assi di Rhino | Lunghezza del velivolo lungo **Y**, con il naso a Y minima; Z in alto; semiala destra verso X negativa |
| Assi di OpenVSP | X verso coda, Y verso l'ala destra, Z in alto. I punti disegnati sono negli assi di Rhino; le coordinate date come **numeri**, compreso il baricentro dei pezzi della struttura, sono in metri negli assi OpenVSP |
| Deflessioni | Positive con il bordo d'uscita **in basso** (alettone: quello destro) |
| Momenti | Rollio positivo con l'ala destra in basso, beccheggio positivo cabrante, imbardata positiva con il muso a destra |
| Angolo di discesa γ | Positivo in **discesa** in `Glide Trim` e `Diagrams`, come negli appunti. Nei `Summary` di `VSPAERO Span Load` e `Flight Attitudes` la rampa è invece positiva in salita |
| Analisi | Le analisi di meccanica del volo e di struttura all'inizio sono **spente**, così disegnare resta veloce. Le accende e le spegne tutte insieme un solo interruttore: un Boolean Toggle di nome `Run Analyses`, in qualunque punto del canvas e senza fili. Comanda `VSPAERO Span Load`, `VSPAERO Polar`, `Flight Attitudes`, `Airfoil Polar`, `Glide Trim`, `Diagrams`, `Wing Loads` e `Shear Flow`. Spegnerlo ferma anche un calcolo in corso. Se nulla è cambiato si riusa il risultato già calcolato. `OpenVSP Export` ha invece il suo pulsante `Run` |
| Etichette | In inglese, con il punto decimale. Il fondo ha il colore dell'elemento a cui l'etichetta si riferisce: quella della portanza è blu come la sua freccia. Il significato dei colori è [qui sotto](#i-colori). Il testo è bianco o nero, quello che si legge meglio. Uno slider di nome `Label Size`, in qualunque punto del canvas e senza fili, decide l'altezza di tutte le etichette; senza, 12. Un interruttore di nome `Show Labels`, anche lui senza fili, le mostra o le nasconde tutte. Altri otto, con lo stesso meccanismo, ne spengono un tipo alla volta: `Show Force Labels` (forze, momenti, coefficienti), `Show Velocity Labels` (velocità e vento), `Show Acceleration Labels` (accelerazioni e velocità angolare), `Show Flow Labels` (flussi di taglio e sollecitazioni; spegne anche tutto il disegno di `Shear Flow`: nastri, frecce e asse elastico), `Show Axis Labels` (assi e angoli), `Show Mass Labels` (masse e baricentri), `Show Dimension Labels` (quote), `Show Lift Distribution` (distribuzione di portanza: spegne il nastro, le curve e i loro nomi, mentre le frecce delle forze restano). Un interruttore che manca vale come acceso. Allontanando la vista le etichette si distanziano: una linea dello stesso colore porta al loro punto, segnato da un quadratino. Quelle di `Centre of Gravity` restano accanto al loro simbolo |
| Vista dal velivolo o da terra | Un Boolean Toggle di nome `Earth View`, in qualunque punto del canvas e senza fili, sceglie il riferimento. **Spento**, o senza l'interruttore, il riferimento è il velivolo: resta dritto, la terra gli si inclina attorno e fra le forze c'è quella d'inerzia (in virata la centrifuga), con cui la somma in equilibrio è zero. **Acceso**, il riferimento è la terra: il terreno resta orizzontale, il velivolo si vede inclinato e la forza d'inerzia non c'è. Al suo posto compare R + W, la somma delle forze vere: l'etichetta la confronta con la forza m a che serve per quella strada. In equilibrio le due sono uguali. Cambia solo il punto di vista: geometria, calcoli e bake restano gli stessi. `Earth Frame` gira la vista prospettica di Rhino attorno al baricentro e ne porta il piano di costruzione, con la griglia, sul piano X Y della terra; il mouse ruota la vista attorno alla verticale della terra. Le viste parallele e quelle bloccate non si toccano. Spegnendo l'interruttore tornano il piano di costruzione e l'impostazione di prima. Con la vista da terra il piano di costruzione non si cambia a mano: da lì AirCoDe capisce quanto la vista è girata |

### OpenVSP e XFOIL

AirCoDe non contiene questi due programmi: sono gratuiti e si installano a parte. La cartella si scrive una volta in un pannello, collegato a tutti i componenti che la chiedono.

| Programma | Dove si trova | Ingresso | Cosa deve contenere la cartella |
|---|---|---|---|
| OpenVSP | openvsp.org | `OpenVSP Folder` | `vspscript.exe` e `vspaero.exe` |
| XFOIL | web.mit.edu/drela/Public/web/xfoil | `XFOIL Folder` | `xfoil.exe` |

Va bene anche la cartella appena fuori, come quella che si crea estraendo lo zip. Se un programma non si trova, il componente lo dice e spiega cosa installare e dove scriverlo.

| Senza OpenVSP | Componenti |
|---|---|
| Funziona | La geometria di ali, code, fusoliera, capottina, raccordi e ruote; pesi e baricentro; `Moment Arms`; piloti e comandi; la struttura con le sue masse; il `Bake`; i pezzi per la produzione; `Airfoil Polar`, che usa XFOIL. `OpenVSP Export` scrive lo script ma non salva il modello; `OpenVSP Wing Import` legge un `.vsp3` già pronto |
| Non funziona | `VSPAERO Span Load`, `VSPAERO Polar` e `Flight Attitudes` e ciò che parte dai loro risultati: `Glide Trim`, `Diagrams`, `Wing Loads` (controlla anche la resistenza di `Wing Joint`) e `Shear Flow` |

### I colori

Nel viewport ogni colore indica un tipo di grandezza, lo stesso in tutti i componenti.

| Colore | Cosa indica |
|---|---|
| Blu | Ciò che fa l'aria: portanza, risultanti e momenti aerodinamici, terna vento, angolo theta |
| Azzurro | Velocità dell'aria vista dal velivolo |
| Nero | Masse e pesi |
| Ocra | Inerzia, con la velocità V0_wind; angolo psi |
| Verde | Moto: accelerazioni, velocità angolari, aria rispetto al suolo, angolo phi |
| Viola | Ciò che sente la struttura: flussi di taglio e sollecitazioni |
| Rosso | Il velivolo non è in equilibrio: forza o momento residuo oltre la soglia. Rosso è anche il pallino del punto neutro, il fuoco del velivolo intero |
| Grigio chiaro | Confronti e residui trascurabili |
| Grigio | Terna corpo con la traiettoria |
| Marrone | Terna terra |

Quanto è grande un valore lo dice il chiaro e lo scuro della stessa tinta: chiaro = poco, pieno = tanto. I pezzi hanno il colore del loro materiale.

## Elenco dei componenti

| Sezione | Componenti |
|---|---|
| [Assi e assetto](#assi-e-assetto) | [Wind Frame](#wind-frame), [Body Frame](#body-frame), [Earth Frame](#earth-frame) |
| [Geometria](#geometria) | [Airfoil From File](#airfoil-from-file), [Wing Definition](#wing-definition), [Horizontal Tail](#horizontal-tail), [Vertical Tail](#vertical-tail), [Control Surface](#control-surface), [Wing](#wing), [Layer Curves](#layer-curves), [Fuselage Shape](#fuselage-shape), [Fuselage Sections](#fuselage-sections), [Fuselage](#fuselage), [Canopy](#canopy), [Pilot](#pilot), [Wheels](#wheels), [Karman Fairing](#karman-fairing), [Tailplane Seat](#tailplane-seat) |
| [Disposizione e consegna](#disposizione-e-consegna) | [Moment Arms](#moment-arms), [Move Group](#move-group), [Bake Aircraft](#bake-aircraft), [Title](#title) |
| [OpenVSP e VSPAERO](#openvsp-e-vspaero) | [OpenVSP Export](#openvsp-export), [OpenVSP Wing Import](#openvsp-wing-import), [VSPAERO Span Load](#vspaero-span-load), [VSPAERO Polar](#vspaero-polar) |
| [Meccanica del volo](#meccanica-del-volo) | [Airfoil Polar](#airfoil-polar), [Glide Trim](#glide-trim), [Diagrams](#diagrams), [Flight Attitudes](#flight-attitudes) |
| [Struttura](#struttura) | [Material](#material), [Cockpit](#cockpit), [Part Mass](#part-mass), [Centre of Gravity](#centre-of-gravity) |
| [Master dati Excel](#master-dati-excel) | [Leggi Parametro](#leggi-parametro), [Scrivi Parametro](#scrivi-parametro) |

Nelle tabelle, la colonna *Predefinito* dice il valore già presente nell'ingresso. **Da collegare** vuol dire che senza quel dato il componente non parte; *facoltativo* che ne fa a meno.

---

## Assi e assetto

Le tre terne di riferimento della meccanica del volo. Hanno tutte l'origine nel baricentro.

### Wind Frame

**A cosa serve.** È il punto di partenza delle analisi: raccoglie baricentro, incidenza α, derapata β, velocità e densità dell'aria nella *Flight Condition*, che usano `Body Frame`, `Earth Frame`, i due componenti VSPAERO, `Flight Attitudes`, `Glide Trim` e `Diagrams`. `Glide Trim` ne prende la densità dell'aria e `Diagrams` la velocità: quota e densità si scrivono solo qui.

**Come calcola.** La terna vento ha l'asse X lungo la velocità. In assi corpo la velocità è u = V cos α cos β, v = V sin β, w = V sin α cos β. La pressione dinamica è q = ½ ρ V². Con la quota, densità, viscosità e velocità del suono vengono dall'atmosfera ISA.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Origin` | Origine della terna, di solito il baricentro; senza, l'origine di Rhino. | origine |
| `Scale` | Scala in metri, disegnata nelle unità del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, così le terne nella stessa origine non si sovrappongono. Con la Chord del profilo collegata vale la corda; se vuoto, 1 m. | *facoltativo* |
| `Arrow Size` | Lunghezza delle punte delle frecce, i coni, in metri, per esempio metà della corda di radice; il raggio del cono è un terzo. Se vuoto, il 15% della lunghezza dell'asse. | *facoltativo* |
| `AoA` | Incidenza, come AoA in VSPAERO; positiva con il vento relativo da sotto il muso. | 0° |
| `Beta` | Derapata, come Beta in VSPAERO; positiva con il vento relativo da destra. | 0° |
| `Vinf` | Velocità della corrente in m/s, come Vinf in VSPAERO. Facoltativo: senza, niente velocità, q e Mach. | *facoltativo* |
| `Rho` | Densità dell'aria in kg/m3, come Rho in VSPAERO; se vuoto, dalla quota Altitude, ISA, oppure 1.225, ISA al livello del mare. Se data, prevale sulla quota. | *facoltativo* |
| `Altitude` | Quota ISA facoltativa in metri, 0 - 11000: densità, velocità del suono e viscosità dall'ISA, così Mach e Reynolds passati a VSPAERO sono quelli della quota. Vuoto = livello del mare. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Frame` | La terna come piano nell'origine. |
| `Axes` | Assi X, Y, Z. |
| `Arrow Heads` | Punte delle frecce, coni, di X, Y, Z. |
| `Axis Labels` | Nome dell'asse e della terna sulla punta, per esempio "X Body". |
| `Relative Wind` | Fusto della freccia del vento relativo, che arriva da davanti lungo -X vento. |
| `Relative Wind Head` | Punta della freccia del vento relativo, cono rivolto verso il velivolo. |
| `Relative Wind Label` | Etichetta del vento relativo con Vinf. |
| `Velocity` | Vettore velocità del velivolo in m/s lungo X vento, negli assi di Rhino. |
| `Dynamic Pressure` | Pressione dinamica q = 1/2 Rho Vinf^2 in Pa. |
| `Mach` | Numero di Mach con la velocità del suono ISA alla quota Altitude, al livello del mare se vuota, come Mach in VSPAERO. |
| `Angle Diagram` | V e le sue componenti negli assi corpo u, w, v, con gli archi di incidenza (nel piano di simmetria) e di derapata. |
| `Angle Planes` | Triangoli semitrasparenti: piano dell'incidenza (X corpo e proiezione di V) e piano della derapata (proiezione e V). |
| `Angle Labels` | Etichette V, u, v, w, incidenza e derapata. |
| `Flight Condition` | Incidenza, derapata, Vinf, Rho, velocità del suono e viscosità, cioè Mach e Reynolds, in un solo dato, per le analisi; l'origine della terna, il baricentro, è il polo dei momenti. Serve Vinf. |

### Body Frame

**A cosa serve.** Disegna gli assi corpo (X verso il muso, Y a destra, Z in basso). Il simbolo del baricentro lo disegna `Centre of Gravity`. I momenti di rollio, beccheggio e imbardata si leggono attorno a questi assi.

**Come calcola.** Orienta la terna con il datum del velivolo, più `Datum Angle` se il datum non è orizzontale. Con `Flight Condition` collegata prende il baricentro da lì, così le terne non si separano.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Origin` | Origine della terna, di solito il baricentro; senza, l'origine di Rhino. | origine |
| `Scale` | Scala in metri, disegnata nelle unità del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, così le terne nella stessa origine non si sovrappongono. Con la Chord del profilo collegata vale la corda; se vuoto, 1 m. | *facoltativo* |
| `Arrow Size` | Lunghezza delle punte delle frecce, i coni, in metri, per esempio metà della corda di radice; il raggio del cono è un terzo. Se vuoto, il 15% della lunghezza dell'asse. | *facoltativo* |
| `Datum Angle` | Inclinazione del datum della fusoliera, X corpo, rispetto all'asse Y di Rhino nel piano di simmetria, positiva a muso in su; 0 = datum parallelo a Y di Rhino. | 0° |
| `Flight Condition` | Facoltativa: Flight Condition del Wind Frame. La terna ne prende l'origine, il baricentro, che così si inserisce una volta sola; Origin allora non si usa. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Frame` | La terna come piano nell'origine. |
| `Axes` | Assi X, Y, Z. |
| `Arrow Heads` | Punte delle frecce, coni, di X, Y, Z. |
| `Axis Labels` | Nome dell'asse e della terna sulla punta, per esempio "X Body". |

### Earth Frame

**A cosa serve.** Dà l'assetto rispetto al suolo: rollio φ, beccheggio θ, prua ψ. La sua verticale è la direzione del peso: con il rollio decide se il volo è una virata. Disegna anche la traiettoria.

**Come calcola.** Usa gli angoli di Eulero nell'ordine 3-2-1. Con derapata nulla (con una raffica quella di prima) e rollio diverso da zero la virata è coordinata: da r u − p w = g sin φ cos θ si ricava la velocità angolare ω; da questa p, q, r e il raggio. La traiettoria è una retta in volo rettilineo e un'elica ad asse verticale in virata.

**Che cosa sono p, q, r.** Sono le tre componenti di ω, la velocità angolare del velivolo, lungo gli assi corpo:

| Componente | Asse corpo | Rotazione | Comando principale | Positiva |
|---|---|---|---|---|
| p | X, in avanti | rollio | alettoni | ala destra in basso |
| q | Y, verso l'ala destra | beccheggio | equilibratore | muso in su |
| r | Z, in basso | imbardata | timone | muso a destra |

In una virata coordinata ω è verticale, perché il velivolo gira attorno a un asse verticale. Con il velivolo inclinato di φ e il muso circa orizzontale, p è quasi nulla, q vale ω sin φ e r vale ω cos φ. A 30° e 36,3 m/s: ω = 9°/s, q = 4,5°/s, r = 7,7°/s.

Disegna anche un quadrato di terreno, 10 × 10 m, dieci metri sotto il baricentro: erba e una pista d'asfalto che corre verso nord. Sta sul piano orizzontale della terra, quindi guardando il velivolo si vede subito quanto è inclinato. Distanza e lato si scelgono con `Ground Distance` e `Ground Size`; con distanza 0 il terreno sparisce.

**Il triangolo delle velocità.** Tre velocità, con i nomi della cinematica dei moti relativi:

- **Vwind_ass**, assoluta: l'aria vista dal suolo, cioè vento, termica o raffica;
- **V0_wind**, di trascinamento: il baricentro visto dal suolo;
- **Vwind_rel**, relativa: l'aria vista dal velivolo, Vwind_rel = Vwind_ass − V0_wind. Con il segno cambiato è la V di `Wind Frame`.

Si inserisce solo Vwind_ass, in coordinate polari: quanto è forte, con `Wind Speed`; da dove arriva, con i due angoli `Wind Direction` e `Wind Elevation`. Può arrivare da qualsiasi parte. Per esempio `Wind Direction` 0° ed `Wind Elevation` 0° è un vento orizzontale da X Earth; `Wind Elevation` −90° è una termica. Gli altri due lati si ricavano dal volo in quell'istante: velocità, incidenza e derapata di `Wind Frame` e gli angoli di questa terna. Non serve che il velivolo sia in equilibrio. In aria ferma Vwind_ass è zero e Vwind_rel = −V0_wind.

`Gust` dice quale velocità resta fissa quando l'aria si muove:

- **Spento, vento costante** o volo già dentro la termica. Il velivolo si è adattato: Vwind_rel è quella di `Wind Frame` e V0_wind si ricava dalle altre due. Forze ed equilibrio sono gli stessi dell'aria ferma. Cambiano velocità al suolo, rotta, salita e traiettoria. In virata il cerchio viene trascinato dal vento.
- **Acceso, raffica** o ingresso in una termica. L'aria arriva di colpo sul volo di quel momento e per inerzia, nel primo istante, la sua V0_wind e l'assetto restano quelli. Cambia Vwind_rel, cioè velocità, incidenza e derapata. A 36,3 m/s una raffica verticale di 3 m/s aggiunge 4,7° di incidenza. `VSPAERO Span Load` e `Diagrams` usano la nuova corrente. In `Wing Loads` e `Shear Flow` questa raffica è il caso 1, l'assetto calcolato: per vederla da sola serve `Load Case` = 1, con 0 conta solo se è la condizione più gravosa.

**Gli slider si seguono.** Con `Gust` acceso le tre velocità sono legate da Vwind_rel = Vwind_ass − V0_wind, con V0_wind ferma. Ogni grandezza ha uno slider solo: lo slider dice sempre il valore di adesso:

| Si muove | Seguono da soli |
|---|---|
| `Wind Speed`, `Wind Direction`, `Wind Elevation` | `Alpha`, `Beta`, `Vinf` |
| `Roll`, `Pitch`, `Yaw` | `Alpha`, `Beta`, `Vinf` |
| `Alpha`, `Beta` o `Vinf` | `Wind Speed`, `Wind Direction`, `Wind Elevation` |
| `Gust`, da acceso a spento | `Alpha`, `Beta` e `Vinf` tornano quelli del volo prima della raffica |

Gli slider si riconoscono dal nome, unità esclusa: devono chiamarsi come nella tabella e arrivare qui e a `Wind Frame` senza conversioni sul filo, a parte quella da numero ad angolo in gradi. Se uno manca, se due hanno lo stesso nome o se ci sono più assetti insieme compare un avviso: gli slider allora restano fermi e le analisi calcolano lo stesso la raffica. Se la raffica era già arrivata, V0_wind resta quella e `Alpha`, `Beta` e `Vinf` non contano finché l'avviso non sparisce; altrimenti valgono per il volo prima della raffica. Se un valore non sta nello slider, i suoi limiti si allargano. `VSPAERO Polar` e `Flight Attitudes` usano sempre il volo prima della raffica.

Un aliante in planata che entra in una termica continua a scendere rispetto all'aria, ma sale rispetto al suolo se l'aria sale più in fretta. `Wind Summary` dà la salita vera.

L'angolo fra la direzione di V nell'aria e la rotta non è la derapata: il vento costante, da qualunque parte soffi, non crea derapata.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Origin` | Origine della terna, di solito il baricentro; senza, l'origine di Rhino. | origine |
| `Scale` | Scala in metri, disegnata nelle unità del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, così le terne nella stessa origine non si sovrappongono. Con la Chord del profilo collegata vale la corda; se vuoto, 1 m. | *facoltativo* |
| `Arrow Size` | Lunghezza delle punte delle frecce, i coni, in metri, per esempio metà della corda di radice; il raggio del cono è un terzo. Se vuoto, il 15% della lunghezza dell'asse. | *facoltativo* |
| `Roll` | Rollio, positivo ala destra in basso. | 0° |
| `Pitch` | Beccheggio, positivo muso in alto. | 0° |
| `Yaw` | Imbardata, positiva muso a destra. | 0° |
| `Flight Condition` | Facoltativa: Flight Condition del Wind Frame. La terna ne prende l'origine, il baricentro, che così si inserisce una volta sola; Origin allora non si usa. | *facoltativo* |
| `Trajectory Time` | Secondi di volo disegnati davanti e dietro al velivolo, in scala vera; serve Flight Condition. 0 = nessuna traiettoria e nessun cerchio osculatore. | 2 |
| `Ground Distance` | Distanza del terreno disegnato sotto il baricentro, in metri. Il terreno sta sul piano X Y della terra: fa vedere quanto il velivolo è inclinato. 0 = niente terreno. | 10 |
| `Ground Size` | Lato del quadrato di terreno, in metri. | 10 |
| `Wind Speed` | Modulo di Vwind_ass, in m/s: vento, termica o raffica. Da dove arriva lo dicono `Wind Direction` e `Wind Elevation`. Mai negativo. 0 = aria ferma. | 0 |
| `Wind Direction` | Direzione da cui soffia il vento, in senso orario dal nord, come nei bollettini. Con Yaw 0: 0° = vento contrario, 90° = da destra, 180° = in coda, 270° = da sinistra. | 0° |
| `Wind Elevation` | Altezza sull'orizzonte del punto da cui arriva il vento: 0° = orizzontale, 90° = dall'alto, aria che scende, −90° = dal basso, una termica. | 0° |
| `Gust` | Spento = vento costante, le forze non cambiano. Acceso = l'aria arriva di colpo sul volo di quel momento: gli slider del vento e quelli di `Wind Frame` si seguono, le forze sono quelle del primo istante e VSPAERO ricalcola. | spento |
| `Fuselage` | Facoltativa: uscita `Fuselage` di `Fuselage`, trovata senza filo. La sua lunghezza misura `Triangle Distance`; senza, vale la lunghezza degli assi. | *facoltativo* |
| `Triangle Distance` | Distanza del triangolo delle velocità davanti al baricentro, lungo X Body, in lunghezze di fusoliera. 0 = nel baricentro. | 2.5 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Frame` | La terna come piano nell'origine. |
| `Axes` | Assi X, Y, Z. |
| `Arrow Heads` | Punte delle frecce, coni, di X, Y, Z. |
| `Axis Labels` | Nome dell'asse e della terna sulla punta, per esempio "X Body". |
| `Euler Lines` | Archi degli angoli e assi intermedi, tratteggiati: psi ocra, theta blu, phi verde. Un asse uguale a uno terra o corpo non si ridisegna. |
| `Euler Sectors` | Settori angolari semitrasparenti di psi, theta e phi. |
| `Euler Labels` | Etichette degli assi intermedi e degli angoli. |
| `Trajectory` | Traiettoria tratteggiata del baricentro rispetto al suolo, con assetto e velocità costanti: una retta, o un'elica in virata, cioè con rollio e senza derapata. Il vento costante la trascina; con `Gust` acceso è quella di prima della raffica. Stesso colore di Body Frame. |
| `Ground` | Un quadrato d'erba con una pista d'asfalto lungo l'asse X della terra, il nord, sotto il velivolo: mesh leggere, una per colore. |
| `Velocity Triangle` | V0_wind in ocra e Vwind_ass in verde partono dallo stesso punto; Vwind_rel, azzurra, va dalla punta di V0_wind a quella di Vwind_ass. Sta davanti al velivolo, a `Triangle Distance`, dove la fusoliera e gli assi non lo coprono. Il lato più lungo è lungo come gli assi. In aria ferma non si disegna. Serve Flight Condition. |
| `Velocity Triangle Tips` | Punte delle frecce del triangolo. |
| `Velocity Triangle Labels` | Nomi e valori delle tre velocità. |
| `Air Motion` | Velocità dell'aria rispetto al suolo e se è una raffica: la prendono da soli `VSPAERO Span Load` e `Diagrams`. |
| `Wind Summary` | Le tre velocità, velocità al suolo, rotta, salita vera, strada per quota persa; con una raffica, incidenza, derapata e velocità prima e dopo. |
| `Osculating Circle` | Il cerchio che segue meglio la strada nel baricentro, in scala vera: lì tocca la traiettoria e curva quanto lei. Raggio R = V² / a, con V la velocità rispetto al suolo e a la parte dell'accelerazione perpendicolare a V. In aria ferma, a 50 m/s con 30° di rollio, è circa 440 m. Vuoto in volo rettilineo, perché il raggio è infinito. È il cerchio della virata stazionaria data dal rollio: quello vero quando il velivolo è in equilibrio. |
| `Osculating Circle Label` | Il raggio del cerchio, in metri. |

---

## Geometria

### Airfoil From File

**A cosa serve.** Trasforma i punti di un file `.dat` in una curva liscia adatta a costruire superfici e dice quanto si scosta dall'originale.

**Come calcola.** Divide il profilo in dorso e ventre, toglie i punti vicini al bordo d'entrata (al bordo d'uscita solo con `TE Points Removed`), approssima ogni ramo con una cubica ai minimi quadrati e ricostruisce il naso con una sola curva di Bézier, a curvatura continua con i due rami. Misura poi lo scostamento in percento di corda.

Il bordo d'uscita si chiude con `TE Close`, che di norma è Line; con None resta com'è nel file. Solidi e `Karman Fairing` hanno bisogno di un bordo chiuso.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Folder Path` | Cartella che contiene i file dei profili. | **da collegare** |
| `Airfoil` | Profilo da costruire, come indice nella cartella: doppio clic sul componente, oppure tasto destro > Airfoil Settings, per sceglierlo per nome e regolare tutti i parametri; oppure si collega un indice. | 0 |
| `Chord` | Lunghezza della corda in metri, dal bordo d'entrata al bordo d'uscita; disegnata nelle unità del documento Rhino. | 1 |
| `Incidence` | Angolo di incidenza della sezione; positivo cabra, il bordo d'entrata sale. | 0° |
| `Incidence Loc` | Centro di rotazione dell'incidenza, in frazione di corda. | 0.25 |
| `LE Points Removed` | Punti del file tolti vicino al bordo d'entrata su ogni lato, sostituiti dal raccordo G3. 0 = automatico. | 0 |
| `LE Blend Bulge Upper` | Bulge della metà estradosso del naso, lato ramo: lunghezza della maniglia in multipli della distanza dal LE. 0 = automatico, il più vicino ai punti del file; un valore che darebbe un naso con flesso o spigolo viene sostituito dall'automatico. | 0 |
| `LE Blend Bulge Lower` | Bulge della metà intradosso del naso, lato ramo: lunghezza della maniglia in multipli della distanza dal LE. 0 = automatico, il più vicino ai punti del file; un valore che darebbe un naso con flesso o spigolo viene sostituito dall'automatico. | 0 |
| `TE Points Removed` | Punti del file tolti subito prima del bordo d'uscita su ogni lato; il punto del bordo d'uscita resta sempre, così ogni profilo finisce a x = corda. | 0 |
| `TE Close` | Come si chiude il bordo d'uscita. | Line |
| `TE Blend Bulge Upper` | Bulge della chiusura al bordo d'uscita, lato estradosso. | 1 |
| `TE Blend Bulge Lower` | Bulge della chiusura al bordo d'uscita, lato intradosso. | 1 |
| `Fit Tolerance` | Scostamento ammesso nel fit di ogni lato, in frazione di corda. | 0.001 |
| `DAT Export Points` | Punti campionati sulla curva ricostruita per scrivere un nuovo .dat. Non cambiano la curva. | 121 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Airfoil List` | Profili presenti nella cartella. |
| `Selected Airfoil` | Nome del profilo selezionato. |
| `Original Coordinates` | Righe di coordinate lette dal file. |
| `Original Points` | Punti del file dopo corda e incidenza. |
| `Original Curve` | Cubica per tutti i punti del file, come riferimento. |
| `Rebuilt Curve` | Curva di profilo liscia, G2. |
| `DAT Export Points` | Punti sulla curva ricostruita in ordine Selig. |
| `Chord Line` | Linea di corda dal bordo d'entrata al bordo d'uscita. |
| `Incidence Loc` | Centro di rotazione dell'incidenza sulla corda. |
| `Quarter-Chord Point` | Punto al quarto di corda. |
| `Chord` | Lunghezza della corda in metri. |
| `Leading Edge` | Bordo d'entrata del file. |
| `Trailing Edge` | Bordo d'uscita: punto medio dello spessore. |
| `Log` | Diario passo per passo della ricostruzione. |
| `Max Deviation` | Scostamento massimo, in % di corda. |
| `LE Deviation` | Scostamento al bordo d'entrata, in % di corda. |
| `Curvature Wiggles` | Cambi di segno di dk/ds: meno sono, più la curva e liscia. |
| `Airfoil` | Il profilo per una sezione d'ala: file, curva ricostruita e corda su un solo filo. Va collegato a Root Airfoil o Tip Airfoil di Wing Definition. |

### Wing Definition

**A cosa serve.** Raccoglie le misure dell'ala, tratto per tratto, con le stesse grandezze di OpenVSP. Non disegna: la sua uscita va a `Wing`, VSPAERO, struttura e carichi.

**Come calcola.** Ogni tratto va da una sezione alla successiva con apertura, corda, freccia, diedro e svergolamento. Per aggiungere tratti si danno più valori negli ingressi a lista, oppure si collega un'altra definizione a `Inboard Segment`.

La **punta morbida** (`Tip Blend`) curva l'ultimo tratto. Ogni bordo segue la parabola f(s) = f₀ + t s + (f₁ − f₀ − t) s². Con `LE Softness` o `TE Softness` a 1 il bordo parte tangente al tratto prima; a 0 resta dritto fino all'estremità.

`Root Station` dice dove comincia davvero la semiala: al raccordo o al fianco della fusoliera. Il tratto più interno serve al calcolo aerodinamico e al raccordo, ma nel velivolo non c'è: dentro la fusoliera passa solo l'attacco. La prima centina, con il rivestimento e il bordo del raccordo, sta su un piano perpendicolare alla linea dei fuochi: `Root Station` si misura su quella linea, al 25% della corda. Nella deriva la prima centina è parallela alla corrente, come le altre.

`Skin Thickness` è lo spessore della resina, un millimetro se non si cambia. Struttura, attacco dell'ala e flussi di taglio leggono da qui lo stesso valore: centine, longheroni e D-box stanno sotto la pelle: nel disegno finito il legno non affiora. La forma aerodinamica non cambia. Con più tratti uniti vale il valore del tratto più interno.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della superficie, come il componente OpenVSP. | Wing |
| `Root Chord` | Corda della sezione di radice, in metri. Non serve con Inboard Segment: la radice è l'estremità di quel tratto. | 1 |
| `Root Twist` | Svergolamento assoluto della radice, positivo cabra. | 0° |
| `Root Airfoil` | Profilo della sezione di radice. Ignorato con Inboard Segment: la radice e l'estremità di quel tratto. | *facoltativo* |
| `Segment Span` | Apertura di ogni tratto lungo il diedro, semiala (deriva: altezza), in metri. Un elemento per tratto: sezioni = tratti + 1. | **da collegare** |
| `Tip Chord` | Corda all'estremità esterna di ogni tratto, in metri. | **da collegare** |
| `Sweep` | Freccia di ogni tratto, misurata a Sweep Location. | 0° |
| `Sweep Location` | Frazione di corda dove si misura la freccia. | 0.25 |
| `Dihedral` | Diedro assoluto di ogni tratto, positivo estremità in alto. | 0° |
| `Tip Twist` | Svergolamento assoluto all'estremità di ogni tratto, positivo cabra; attorno a un asse parallelo a quello di beccheggio, quindi è lo svergolamento nella direzione del volo. | 0° |
| `Tip Airfoil` | Profilo all'estremità di ogni tratto: 1 per tutti o uno per tratto. Se vuoto, ogni estremità tiene il profilo della sezione precedente. | *facoltativo* |
| `Twist Location` | Frazione di corda dell'asse del twist, uguale per tutte le sezioni. | 0.25 |
| `Root LE Position` | Bordo d'entrata della radice, prima del twist, coordinate in METRI negli assi Rhino, qualunque sia l'unità del documento: (0, X verso coda, Z su), come X/Z Location di OpenVSP. | origine |
| `Incidence` | Calettamento dell'ala attorno al LE di radice, positivo cabra. | 0° |
| `Symmetric` | Specchia la superficie rispetto al piano di simmetria del velivolo; spento per una deriva singola sul piano di simmetria. | acceso |
| `Inboard Segment` | Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremità (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremità, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export serve l'uscita del tratto più esterno. | *facoltativo* |
| `Control Surfaces` | Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto più esterno; quelle dell'Inboard Segment restano. | *facoltativo* |
| `Tip Blend` | Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto senza spigolo e curva fino alla sezione d'estremità data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta è più tonda. | 0 |
| `LE Softness` | Con Tip Blend: quanto è morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremità, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega più decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi. | 1 |
| `TE Softness` | Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremità, 1 = parte tangente al tratto prima. | 1 |
| `Root Station` | Dove comincia davvero la semiala, in metri dalla sezione di radice: al raccordo o al fianco della fusoliera. Più all'interno l'ala non c'è, passa solo l'attacco di Wing Joint. Karman Fairing finisce qui, sulla prima centina. Si misura sulla linea al 25% della corda: la centina è perpendicolare a quella linea, quindi inclinata con il diedro e la freccia. Il calcolo aerodinamico usa sempre la superficie intera. 0 = dalla sezione di radice. | 0 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Wing Definition` | Dati dell'ala intera, tratti interni compresi, per Wing, OpenVSP Export o l'Inboard Segment del tratto successivo. |
| `Area` | Superficie in pianta di questo tratto in m2, entrambi i lati se simmetrica. |
| `Projected Span` | Apertura proiettata di questo tratto in metri, entrambi i lati se simmetrica. |
| `Aspect Ratio` | Allungamento di questo tratto. |
| `Mean Aerodynamic Chord` | Corda media aerodinamica di questo tratto, in metri. |
| `Taper Ratio` | Rastremazione di questo tratto. |

### Horizontal Tail

**A cosa serve.** La definizione dello stabilizzatore.

**Come calcola.** È identico a `Wing Definition`: cambia solo il nome predefinito. Misure e posizione vanno date tutte, con `Root LE Position` dietro l'ala.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della superficie, come il componente OpenVSP. | Horizontal Tail |
| `Root Chord` | Corda della sezione di radice, in metri. Non serve con Inboard Segment: la radice è l'estremità di quel tratto. | 1 |
| `Root Twist` | Svergolamento assoluto della radice, positivo cabra. | 0° |
| `Root Airfoil` | Profilo della sezione di radice. Ignorato con Inboard Segment: la radice e l'estremità di quel tratto. | *facoltativo* |
| `Segment Span` | Apertura di ogni tratto lungo il diedro, semiala (deriva: altezza), in metri. Un elemento per tratto: sezioni = tratti + 1. | **da collegare** |
| `Tip Chord` | Corda all'estremità esterna di ogni tratto, in metri. | **da collegare** |
| `Sweep` | Freccia di ogni tratto, misurata a Sweep Location. | 0° |
| `Sweep Location` | Frazione di corda dove si misura la freccia. | 0.25 |
| `Dihedral` | Diedro assoluto di ogni tratto, positivo estremità in alto. | 0° |
| `Tip Twist` | Svergolamento assoluto all'estremità di ogni tratto, positivo cabra; attorno a un asse parallelo a quello di beccheggio, quindi è lo svergolamento nella direzione del volo. | 0° |
| `Tip Airfoil` | Profilo all'estremità di ogni tratto: 1 per tutti o uno per tratto. Se vuoto, ogni estremità tiene il profilo della sezione precedente. | *facoltativo* |
| `Twist Location` | Frazione di corda dell'asse del twist, uguale per tutte le sezioni. | 0.25 |
| `Root LE Position` | Bordo d'entrata della radice, prima del twist, coordinate in METRI negli assi Rhino, qualunque sia l'unità del documento: (0, X verso coda, Z su), come X/Z Location di OpenVSP. | origine |
| `Incidence` | Calettamento dell'ala attorno al LE di radice, positivo cabra. | 0° |
| `Symmetric` | Specchia la superficie rispetto al piano di simmetria del velivolo; spento per una deriva singola sul piano di simmetria. | acceso |
| `Inboard Segment` | Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremità (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremità, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export serve l'uscita del tratto più esterno. | *facoltativo* |
| `Control Surfaces` | Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto più esterno; quelle dell'Inboard Segment restano. | *facoltativo* |
| `Tip Blend` | Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto senza spigolo e curva fino alla sezione d'estremità data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta è più tonda. | 0 |
| `LE Softness` | Con Tip Blend: quanto è morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremità, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega più decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi. | 1 |
| `TE Softness` | Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremità, 1 = parte tangente al tratto prima. | 1 |
| `Root Station` | Dove comincia davvero la semiala, in metri dalla sezione di radice: al raccordo o al fianco della fusoliera. Più all'interno l'ala non c'è, passa solo l'attacco di Wing Joint. Karman Fairing finisce qui, sulla prima centina. Si misura sulla linea al 25% della corda: la centina è perpendicolare a quella linea, quindi inclinata con il diedro e la freccia. Il calcolo aerodinamico usa sempre la superficie intera. 0 = dalla sezione di radice. | 0 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Wing Definition` | Dati dell'ala intera, tratti interni compresi, per Wing, OpenVSP Export o l'Inboard Segment del tratto successivo. |
| `Area` | Superficie in pianta di questo tratto in m2, entrambi i lati se simmetrica. |
| `Projected Span` | Apertura proiettata di questo tratto in metri, entrambi i lati se simmetrica. |
| `Aspect Ratio` | Allungamento di questo tratto. |
| `Mean Aerodynamic Chord` | Corda media aerodinamica di questo tratto, in metri. |
| `Taper Ratio` | Rastremazione di questo tratto. |

### Vertical Tail

**A cosa serve.** La definizione della deriva.

**Come calcola.** È una superficie come l'ala, ruotata di 90° attorno all'asse longitudinale e non specchiata, come in OpenVSP. `Segment Span` è quindi l'altezza. `Dihedral` la inclina di lato, positivo a sinistra; `Incidence` e gli svergolamenti la girano attorno alla verticale, positivi con il bordo d'entrata a sinistra.

**Doppia deriva.** Con `Symmetric` acceso e `Root LE Position` spostato di lato le derive sono due, una lo specchio dell'altra: per esempio una a ogni estremità dello stabilizzatore. Si descrive la destra; un `Dihedral` negativo le apre a V verso l'alto. Superficie e volume di coda contano tutte e due. I due timoni sono un comando solo e girano dallo stesso lato. Se le due derive dritte restano sul piano di simmetria coincidono: un errore lo dice.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della superficie, come il componente OpenVSP. | Vertical Tail |
| `Root Chord` | Corda della sezione di radice, in metri. Non serve con Inboard Segment: la radice è l'estremità di quel tratto. | 1 |
| `Root Twist` | Svergolamento assoluto della radice, positivo cabra. | 0° |
| `Root Airfoil` | Profilo della sezione di radice. Ignorato con Inboard Segment: la radice e l'estremità di quel tratto. | *facoltativo* |
| `Segment Span` | Apertura di ogni tratto lungo il diedro, semiala (deriva: altezza), in metri. Un elemento per tratto: sezioni = tratti + 1. | **da collegare** |
| `Tip Chord` | Corda all'estremità esterna di ogni tratto, in metri. | **da collegare** |
| `Sweep` | Freccia di ogni tratto, misurata a Sweep Location. | 0° |
| `Sweep Location` | Frazione di corda dove si misura la freccia. | 0.25 |
| `Dihedral` | Diedro assoluto di ogni tratto, positivo estremità in alto. | 0° |
| `Tip Twist` | Svergolamento assoluto all'estremità di ogni tratto, positivo cabra; attorno a un asse parallelo a quello di beccheggio, quindi è lo svergolamento nella direzione del volo. | 0° |
| `Tip Airfoil` | Profilo all'estremità di ogni tratto: 1 per tutti o uno per tratto. Se vuoto, ogni estremità tiene il profilo della sezione precedente. | *facoltativo* |
| `Twist Location` | Frazione di corda dell'asse del twist, uguale per tutte le sezioni. | 0.25 |
| `Root LE Position` | Bordo d'entrata della radice, prima del twist, coordinate in METRI negli assi Rhino, qualunque sia l'unità del documento: (0, X verso coda, Z su), come X/Z Location di OpenVSP. | origine |
| `Incidence` | Calettamento dell'ala attorno al LE di radice, positivo cabra. | 0° |
| `Symmetric` | Specchia la superficie rispetto al piano di simmetria del velivolo; spento per una deriva singola sul piano di simmetria. | spento |
| `Inboard Segment` | Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremità (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremità, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export serve l'uscita del tratto più esterno. | *facoltativo* |
| `Control Surfaces` | Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto più esterno; quelle dell'Inboard Segment restano. | *facoltativo* |
| `Tip Blend` | Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto senza spigolo e curva fino alla sezione d'estremità data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta è più tonda. | 0 |
| `LE Softness` | Con Tip Blend: quanto è morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremità, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega più decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi. | 1 |
| `TE Softness` | Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremità, 1 = parte tangente al tratto prima. | 1 |
| `Root Station` | Dove comincia davvero la semiala, in metri dalla sezione di radice: al raccordo o al fianco della fusoliera. Più all'interno l'ala non c'è, passa solo l'attacco di Wing Joint. Karman Fairing finisce qui, sulla prima centina. Si misura sulla linea al 25% della corda: la centina è perpendicolare a quella linea, quindi inclinata con il diedro e la freccia. Il calcolo aerodinamico usa sempre la superficie intera. 0 = dalla sezione di radice. | 0 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Wing Definition` | Dati dell'ala intera, tratti interni compresi, per Wing, OpenVSP Export o l'Inboard Segment del tratto successivo. |
| `Area` | Superficie in pianta di questo tratto in m2, entrambi i lati se simmetrica. |
| `Projected Span` | Apertura proiettata di questo tratto in metri, entrambi i lati se simmetrica. |
| `Aspect Ratio` | Allungamento di questo tratto. |
| `Mean Aerodynamic Chord` | Corda media aerodinamica di questo tratto, in metri. |
| `Taper Ratio` | Rastremazione di questo tratto. |

### Control Surface

**A cosa serve.** Definisce una superficie mobile (alettone, flap, equilibratore, timone) da collegare a `Control Surfaces` dell'ala o dei piani di coda.

**Come calcola.** Posizione e larghezza sono in percento della semiapertura, la cerniera in percento della corda. `Wing` taglia il solido dell'ala lungo la cerniera, dà alla parte mobile un naso a tronco di cono e la ruota. Attorno al naso e ai fianchi resta la luce scritta in `Gap`, di norma 2 mm. `Max Deflection` è la corsa del comando: `VSPAERO Span Load` la usa per dire se il comando basta. VSPAERO invece non cambia forma: ruota la zona dietro la linea di cerniera.

**Cerniera e punta.** La punta di una deriva o di uno stabilizzatore ha corde corte e molto indietro: puntare alla sua ultima corda inclinerebbe tutta la cerniera. La direzione la danno quindi le centine dell'elemento principale, a `Hinge Start` e a `Hinge End`; nella punta la cerniera prosegue dritta. Vale per un ultimo elemento più corto della corda da cui parte; un pannello esterno vero conta come il resto dell'ala. Se la punta ha tanta freccia che il suo bordo d'entrata raggiunge la cerniera prima della fine, oltre quel punto non resta niente davanti: lì la punta si muove tutta con la superficie mobile, come sull'equilibratore di molti alianti. Se invece la superficie si ferma prima dell'estremità e la cerniera cade troppo vicino al bordo, un errore dice cosa cambiare.

**Timone con la punta che gira.** Con `Moving Tip` il timone prende la forma di una L rovesciata: sopra la centina di punta ruota tutta la corda. L'aria che colpisce la punta davanti alla cerniera aiuta il pilota (compensazione a corno); la parte fissa si chiude con una centina sua. In VSPAERO la punta ruota attorno al proprio bordo d'entrata, perché un comando non può avere lì la cerniera vera: l'effetto calcolato è un po' più piccolo di quello reale; lo sforzo sul comando non si calcola.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome unico sull'ala: diventa il sub-surface di OpenVSP e il gruppo di comando di VSPAERO. | Aileron |
| `Type` | Aileron: le due semiali in opposizione. Flap ed Elevator: insieme. Rudder: superficie singola sulla deriva. | Aileron |
| `Start` | Bordo interno in % della semiapertura, misurato lungo la superficie dal piano di simmetria (0) all'estremità (100). | 60 |
| `Width` | Larghezza in apertura in % della semiapertura. Start + Width non oltre 100. | 35 |
| `Hinge Start` | Cerniera al bordo interno, in % della corda locale dal bordo d'entrata: 75 vuol dire che si muove l'ultimo 25%. | 75 |
| `Hinge End` | Facoltativo: cerniera al bordo esterno, in % della corda locale dal bordo d'entrata. Se la superficie entra in un elemento di punta corto, si misura alla centina dove la punta comincia. Se vuoto, uguale a Hinge Start. | *facoltativo* |
| `Hinge Radius` | Raggio minimo del naso attorno alla cerniera, in % della corda locale. Il naso è sempre spesso almeno quanto il profilo in quel punto: un valore più piccolo si allarga fino a metà dello spessore locale. Naso convesso sulla parte mobile, incavo sulla fissa. 0 = taglio netto. Solo geometria: OpenVSP non cambia la forma. | 1.5 |
| `Deflection` | Deflessione, positiva con il bordo d'uscita in basso. Per l'alettone vale il destro; il sinistro si muove al contrario. Per il timone su Vertical Tail, positiva porta il muso a destra. | 0° |
| `Centre Slot Depth` | Solo per Elevator o Flap che partono dal piano di simmetria: le due metà si muovono insieme e sono un pezzo solo, unite vicino alla cerniera. Profondità della fessura fra le due, dal bordo d'uscita verso la cerniera, in % della corda mobile: 0 = nessuna fessura, 100 = fino alla cerniera. Solo geometria. | 50 |
| `Centre Slot Width` | Larghezza totale della fessura al centro, in mm. 0 = nessuna fessura. | 5 |
| `Gap` | Luce fra parte mobile e parte fissa, attorno al naso e ai due fianchi, in mm. I fianchi sono superfici di rotazione attorno alla cerniera: la luce resta uguale a ogni deflessione. Solo geometria: VSPAERO non la vede. | 2 |
| `Max Deflection` | Corsa del comando, uguale nei due versi, in gradi. VSPAERO Span Load la confronta con la deflessione che serve per l'equilibrio e dice se la superficie basta. | 25 |
| `Moving Tip` | Spento: la cerniera arriva fino in fondo e si muove solo la parte dietro. Acceso: la cerniera si ferma alla centina dove comincia l'elemento di punta: tutta la punta ruota con il comando come un pezzo solo. La superficie deve arrivare in fondo (Start + Width = 100) e l'ala deve avere almeno due elementi. | spento |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Control Surface` | La superficie mobile, per l'ingresso Control Surfaces della definizione. |

### Wing

**A cosa serve.** Disegna la superficie: profili al loro posto, superfici fisse e mobili, bordi, corda media. Dà le grandezze di pianta.

**Come calcola.** Colloca e scala ogni profilo sulla sua sezione, poi unisce le sezioni con superfici rigate, curve solo sulla punta raccordata. Corda e incidenza date in `Airfoil From File` qui non contano: valgono quelle di `Wing Definition`. La corda media aerodinamica è MAC = (1/S) ∫ c² dy e il fuoco è stimato al 25% della MAC (Raymer 4.3).

`Surfaces` arriva fino alla sezione di radice e serve al calcolo, al raccordo e ad `Aircraft Solids`. `Half Wings` dà le semiali come sono nel velivolo, da `Root Station` in fuori, tagliate dal piano della prima centina: è l'uscita da disegnare e da portare in Rhino.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing Definition` | Dati dell'ala da Wing Definition, con il profilo di ogni sezione, o da OpenVSP Import. | **da collegare** |
| `Airfoils` | Facoltativo: profili che sostituiscono quelli della definizione, 1 per tutte le sezioni o uno per sezione. Servono dopo OpenVSP Import, che non porta curve. | *facoltativo* |
| `Build Surface` | Costruisce un loft rigato fra le sezioni, come OpenVSP fra le sue sezioni. | acceso |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Sections` | Profili collocati sulle sezioni della semiala destra, dalla radice. |
| `Mirrored Sections` | Le stesse sezioni sulla semiala sinistra; vuoto se non simmetrica. |
| `Section Planes` | Piani di sezione: origine nel LE, X lungo la corda, Y verso l'estradosso. |
| `Chords` | Corda di ogni sezione, dal LE al TE. |
| `Root Airfoil` | Profilo collocato sulla sezione di radice. |
| `Tip Airfoil` | Profilo collocato sulla sezione di estremità della semiala destra. |
| `Root Chord` | Corda di radice, dal LE al TE. |
| `Tip Chord` | Corda di estremità della semiala destra, dal LE al TE. |
| `Leading Edge` | Bordo d'entrata della semiala destra. |
| `Trailing Edge` | Bordo d'uscita della semiala destra. |
| `Quarter Chord Line` | Linea dei fuochi dei profili, al 25% di ogni corda: teoria dei profili sottili, subsonico. |
| `Surfaces` | Loft rigato fra le sezioni, chiuso alle estremità: un solido per semiala, con Build Surface attivo. |
| `MAC Line` | Corda media aerodinamica collocata sulla semiala destra, dal LE al TE. |
| `Aerodynamic Centre` | Fuoco dell'ala stimato: 25% della MAC, sul piano di simmetria se simmetrica. Stima subsonica senza fusoliera; non è il centro di pressione, che richiede CL e Cm. |
| `Area` | Superficie in pianta in m2, ala intera se simmetrica. |
| `Projected Span` | Apertura proiettata in metri, ala intera se simmetrica. |
| `Aspect Ratio` | Allungamento. |
| `Taper Ratio` | Rastremazione. |
| `MAC` | Lunghezza della corda media aerodinamica, in metri. |
| `MAC Station` | Distanza in pianta della MAC dalla radice, in metri. |
| `AC Location` | X del fuoco in metri, assi OpenVSP: dal datum, positivo verso coda. |
| `Wetted Area` | Area della pelle esterna in m2, dorso e ventre; senza le facce di radice ed estremità e i tagli di cerniera, senza togliere la fusoliera; vuota senza superfici. |
| `Control Surfaces` | Parti mobili delle superfici mobili, tagliate da Surfaces e ruotate della loro deflessione; una per semiala. |
| `Hinge Lines` | Cerniera di ogni superficie mobile, dall'interno all'esterno, una per semiala. |
| `Half Wings` | Le semiali come sono nel velivolo: da Root Station della definizione all'estremità, tagliate sul piano della prima centina, solidi chiusi. Per il disegno, il Bake e la struttura. Surfaces continua fino alla sezione di radice, come serve al calcolo aerodinamico, a Karman Fairing e ad Aircraft Solids. |

### Layer Curves

**A cosa serve.** Permette di modificare a mano in Rhino curve nate in Grasshopper, per esempio le sezioni della fusoliera. Se nel livello indicato da `Layer` ci sono curve usa quelle, altrimenti passa quelle che arrivano a `Curves`.

**Come calcola.** Legge tutte le curve del livello (non quelle dei sottolivelli) e conta anche quelle nascoste. Le mette in ordine lungo la direzione in cui sono distanziate, le gira tutte nello stesso verso e le fa cominciare dalla stessa parte, così il loft non si attorciglia. Se ne possono aggiungere e togliere quante servono. Quando una curva del livello cambia, si ricalcola da solo.

**Attenzione.** Con anche una sola curva nel livello, quelle di `Curves` non si usano più: il livello deve contenere tutte le sezioni. Per una fusoliera ogni sezione deve restare su un piano verticale; se una curva non è piana compare un avviso.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Layer` | Nome completo del livello di Rhino, con :: fra un livello e il suo sottolivello. | Velivolo::Fusoliera::Curve |
| `Curves` | Facoltative: curve usate finché il livello manca o non contiene curve. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Curves` | Curve da usare. Quelle del livello sono in ordine di posizione e girate nello stesso verso, pronte per un loft. |
| `Log` | Da dove vengono le curve e quante sono. |

### Fuselage Shape

**A cosa serve.** Disegna la fusoliera da tre curve: linea superiore, linea inferiore e fianco.

**Come calcola.** Ogni sezione è fatta di due mezze superellissi, |x/a|ⁿ + |z/h|ⁿ = 1, sopra e sotto la linea di larghezza massima. Con `Fullness` n = 2 sono ellissi; valori più grandi danno una sezione più squadrata.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Top` | Linea superiore della fusoliera in vista laterale, capottina compresa, dal naso alla coda; la lunghezza va lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Bottom` | Linea inferiore in vista laterale. Dove incontra Top la fusoliera finisce a punta, altrimenti con una faccia piana. | **da collegare** |
| `Side` | Un fianco in pianta: la sua distanza dal piano di simmetria (X = 0) e la metà larghezza. | **da collegare** |
| `Widest Line` | Facoltativa, in vista laterale: altezza del punto più largo di ogni sezione. Vuota = a metà fra Top e Bottom. | *facoltativo* |
| `Section Count` | Numero di sezioni per cui passa la superficie, più fitte a naso e coda. Poche = più liscia, tante = più aderente alle curve. Almeno 5. | 15 |
| `Fullness` | Forma delle sezioni: 2 = ellisse, di più = più squadrata, fino a 5. | 2 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Body` | Superficie della fusoliera, un solido chiuso, per Fuselage, Canopy, Wood Fuselage Structure e Karman Fairing. |

### Fuselage Sections

**A cosa serve.** Disegna la fusoliera direttamente sul canvas, con le sezioni su piani verticali. Un componente nuovo nasce con dieci sezioni già disposte, quelle di un aliante biposto: per un altro velivolo si modificano.

**Come si usa.** Il componente mostra tre viste con la griglia in metri: laterale, pianta e sezione scelta. Un clic sulla linea di una sezione la sceglie. Nella vista laterale e in pianta si trascina la linea per spostare la sezione lungo la fusoliera; nella vista della sezione si trascinano i suoi punti per alzarla, allargarla o renderla più squadrata. La forma è sempre simmetrica. I due pulsanti sopra la sezione ne aggiungono una dopo quella scelta, o la tolgono. Un doppio clic apre la tabella con le misure da scrivere a mano. La superficie si ricalcola al rilascio del mouse; Ctrl+Z torna al disegno di prima.

**Come calcola.** Ogni sezione è una curva chiusa liscia per i suoi punti; la superficie passa per tutte le sezioni e si chiude con due facce piane a naso e coda. Il disegno si salva nel file di Grasshopper.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Spacing` | Facoltativo, in metri: distanza fra una sezione e la successiva, a partire dalla prima. Un valore = uguale dappertutto; più valori = uno per intervallo. Vuoto = le posizioni disegnate sul canvas. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Body` | Superficie della fusoliera, un solido chiuso, per Fuselage, Canopy, Wood Fuselage Structure e Karman Fairing. |
| `Sections` | Le curve delle sezioni, dal naso alla coda: anche per Design Curves di Bake Aircraft. |
| `Planes` | Il piano verticale di ogni sezione, con l'origine sul piano di simmetria alla quota del fianco. |

### Fuselage

**A cosa serve.** Trasforma una superficie, o delle curve di sezione, nella fusoliera che OpenVSP può leggere.

**Come calcola.** Taglia la superficie con piani normali alla lunghezza (più fitti a naso e coda) e campiona ogni sezione. Dà anche lunghezza, larghezza, altezza e snellezza.

Con un componente `Wheels` sulla stessa fusoliera, trovato senza filo, le sezioni comprendono i bozzi delle ruote e la definizione porta con sé le ruote esposte: OpenVSP ne conta la resistenza. Attorno a ogni bozzo le stazioni si infittiscono da sole. Se `Wheels` lavora su un'altra fusoliera un avviso lo dice: non si contano né i bozzi né la resistenza delle ruote.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della fusoliera, come il nome del Geom OpenVSP; diverso da quelli delle superfici. | Fuselage |
| `Body` | Superficie della fusoliera come Brep, chiusa o aperta: una SubD va prima convertita con Grasshopper. La lunghezza va lungo l'asse Y di Rhino, naso a Y minima. Body oppure Sections, non entrambi. | *facoltativo* |
| `Sections` | Curve di sezione: piane, chiuse, normali all'asse Y di Rhino, almeno tre; naso alla prima e coda all'ultima, estremità piatte. Body oppure Sections, non entrambi. | *facoltativo* |
| `Stations` | Numero di stazioni tagliate da Body, naso e coda compresi, più fitte agli estremi, spaziatura a coseno. Almeno 3. | 25 |
| `Points per Section` | Punti campionati su ogni sezione, a passo costante lungo la curva. Almeno 8. | 40 |
| `Exposed Wheels` | Uscita di Wheels, trovata senza filo: bozzi e ruote fuori dalla carenatura. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Fuselage` | Definizione della fusoliera, terna OpenVSP, metri, per VSPAERO Polar: la sua resistenza parassita si aggiunge alla Aero Table. |
| `Sections` | Polilinee delle sezioni come le riceve OpenVSP, punti campionati, dal naso alla coda; le punte non si disegnano. |
| `Length` | Lunghezza lungo l'asse, in metri. |
| `Max Width` | Larghezza massima delle sezioni, in metri. |
| `Max Height` | Altezza massima delle sezioni, in metri. |
| `Fineness Ratio` | Snellezza L / d, con d = sqrt(4 A_max / pi) diametro equivalente della sezione più grande. |
| `Log` | Origine, area frontale, superficie bagnata stimata, una riga per sezione. |

### Canopy

**A cosa serve.** Ricava il vetro della capottina da una curva disegnata in vista laterale.

**Come calcola.** Proietta la curva sul piano di simmetria e taglia la fusoliera da parte a parte. Se la curva è aperta è vetro ciò che sta sopra, se è chiusa ciò che sta dentro. Al vetro dà lo spessore `Glass Thickness`, verso l'interno, così è un solido chiuso. La stessa curva, collegata a `Canopy Cut` di `Wood Fuselage Structure`, apre le ordinate.

Con i raccordi di Karman collegati a `Fairings`, quelli dell'ala e quello della deriva, l'uscita `Fuselage` è una superficie sola: il corpo senza la parte coperta dai raccordi, i raccordi uniti a lui e l'apertura della capottina. Se l'unione non riesce un avviso lo dice; i raccordi restano separati nell'uscita `Fairings`. `Element` dà massa e baricentro del vetro.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Body` | Superficie della fusoliera intera come Brep, la stessa di Fuselage: lunghezza lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Cut Curve` | Il taglio della capottina disegnato in vista laterale, sulla fusoliera dove si trova. Curva aperta: è vetro tutto ciò che le sta sopra, fra i suoi estremi. Curva chiusa: è vetro ciò che sta dentro. Taglia da parte a parte, uguale sui due fianchi. | **da collegare** |
| `Glass Thickness` | Spessore del plexiglass, verso l'interno, in metri. 0 = superficie senza spessore: la rifrazione allora e sbagliata. | 0.003 |
| `Fairings` | Facoltativa: uscita Fairings di Karman Fairing. Qui vanno quelli dell'ala e della deriva: l'uscita Fuselage li unisce al corpo in una superficie sola. Con l'uscita Trimmed Wing della deriva si fonde anche la deriva. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Glass` | Capottina in plexiglass con il suo spessore, un solido chiuso, trasparente nell'anteprima. Con Bake Aircraft prende in Rhino il materiale vero del plexiglass, indice di rifrazione 1.49. |
| `Fuselage` | Fusoliera senza il vetro, aperta all'abitacolo e unita ai raccordi. Solo per il disegno: a Fuselage e Wood Fuselage Structure va Body intera. |
| `Edge` | Bordo fra vetro e fusoliera, per il telaio della capottina. |
| `Glass Area` | Area del vetro in m2. |
| `Fairings` | I raccordi non uniti all'uscita Fuselage, senza i pezzi dentro l'apertura della capottina: quelli che non toccano la fusoliera, come il raccordo di uno stabilizzatore sulla deriva, o tutti se l'unione non riesce. Vuota quando sono tutti uniti. |
| `Element` | Massa e baricentro del vetro, per Centre of Gravity; serve Glass Thickness. |

### Pilot

**A cosa serve.** Mette una persona seduta ai comandi, con il suo peso e il suo baricentro. Mostra se l'abitacolo basta, dove stanno gli occhi e quanto il pilota sposta il baricentro. In un biposto servono due punti, o due componenti.

**Come calcola.** Ricava la lunghezza di ogni segmento del corpo dalla statura (Drillis e Contini) e la sua massa da quella totale (Dempster), come le riporta Winter. Il baricentro è la media dei baricentri dei segmenti, pesata con le masse. 
La figura può essere un personaggio disegnato con il suo scheletro, letto da un file `.fbx` o da un pacchetto di Unity in `Figure File`. Il componente ne muove le ossa: curva la schiena sullo schienale, piega le ginocchia fino ai pedali, porta la mano destra sulla barra e la sinistra sulla leva dei diruttori; pelle e vestiti seguono le ossa. Senza un file cerca *Adventure Character* di Maksim Bugrimov fra gli oggetti già scaricati da Unity; se non c'è disegna una figura semplice. Il personaggio non fa parte di ACD e la sua licenza resta quella del negozio di Unity. Massa e baricentro non dipendono dalla figura.

`Pedal Distance` e `Pedal Height` dicono dove stanno le caviglie rispetto alle anche. In un biposto stretto chi sta dietro tiene le ginocchia piegate, con i piedi dietro il sedile davanti, oppure ai suoi due lati con `Feet Spacing` largo.

Con `On Board` spento la persona scende: spariscono figura e massa, quindi cambiano baricentro e volo, ma il posto resta e l'abitacolo non cambia. `Shirt Colour` e `Hair Colour` servono a distinguere i due piloti.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Seat Point` | Punto a metà fra le due anche, in metri, assi Rhino: (0, distanza verso coda, altezza). Il sedile sta circa dieci centimetri sotto e dietro. | Point3d.Origin |
| `Height` | Statura della persona in piedi, in metri. | 1.75 |
| `Mass` | Massa in kg, con abiti e paracadute. | 80 |
| `Back Angle` | Inclinazione dello schienale dalla verticale: 0 = dritto, più grande = più sdraiato. | 35° |
| `Feet Spacing` | Distanza fra i piedi, in metri. 0 = quella naturale, circa 0.22. In un biposto con un sedile dietro l'altro, chi sta dietro tiene i piedi ai due lati del sedile davanti: circa 0.42. | 0 |
| `Figure File` | Facoltativo: file del personaggio da disegnare, .fbx o pacchetto di Unity (.unitypackage), con il suo scheletro. Si mette seduto muovendo le ossa. Vuoto = Adventure Character, se Unity lo ha scaricato su questo computer, altrimenti una figura semplice. | *facoltativo* |
| `Pedal Distance` | Distanza in avanti dalle anche alle caviglie, in metri. 0 = gambe quasi distese, circa 0.80. Più piccola = ginocchia più piegate. | 0 |
| `Pedal Height` | Altezza delle caviglie sopra le anche, in metri; negativa = più in basso. | PostoPilota.AltezzaPedaliNormale |
| `On Board` | Spento = la persona scende: niente figura e niente massa, quindi cambiano Centre of Gravity e il volo. Il posto resta, quindi l'abitacolo non cambia. | acceso |
| `Shirt Colour` | Facoltativo: colore della maglietta, per distinguere i due piloti. | *facoltativo* |
| `Hair Colour` | Facoltativo: dà al personaggio i capelli corti di questo colore. Vuoto = il personaggio com'è nel suo file. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Pilot` | La figura seduta: pelle, vestiti, scarpe e occhi, ognuno una mesh del suo colore. La figura semplice è una mesh sola, chiusa. |
| `Eye Point` | Dove stanno gli occhi: da qui si controlla che cosa vede il pilota e lo spazio sotto la capottina. |
| `CG` | Baricentro della persona, dalla massa di ogni parte del corpo. |
| `Element` | Massa e baricentro in un solo dato. |
| `Summary` | Massa, baricentro, altezza degli occhi. |
| `Seat` | Posizione della persona, per Cockpit, che la trova da solo senza filo. |

### Wheels

**A cosa serve.** Mette le due ruote fisse di un aliante, la principale e il ruotino di coda, ognuna in un bozzo carenato sotto la fusoliera, con un foro ellittico da cui esce parte della ruota.

**Come calcola.** Attorno a ogni ruota disegna sul ventre una goccia, più lunga verso coda. Dalla goccia al foro la superficie parte tangente alla fusoliera e finisce in piano, all'altezza decisa da `Exposed`: con 0,5 finisce all'altezza dell'asse e resta fuori mezza ruota, come nel vero MDM-1 Fox. Poi scava il vano della ruota. Il foro è un'ellisse grande quanto basta per contenere tutta la gomma, con almeno 6 mm d'aria; dove la fusoliera è stretta si allunga. Fusoliera, bozzi e vani escono in un solido chiuso.

**A cosa si appoggia l'asse.** L'asse passa da parte a parte e poggia su due fiancate d'acciaio, una per lato, dentro il vano, accanto al mozzo. Ogni fiancata è una V: esce dal foro della carenatura quanto basta a circondare l'asse; da lì sale fino a due ordinate rinforzate della fusoliera, una davanti e una dietro al vano, a cui si fissa con due squadrette. È un appoggio rigido, senza ammortizzatore, come nel vero MDM-1 Fox (manuale di volo); come siano fatti dentro i suoi attacchi il manuale non lo mostra, quindi questa è una soluzione di progetto e non una copia. Le due ordinate le mette `Wood Fuselage Structure`, che trova i dati da solo; toglie anche le ordinate normali che cadrebbero nel vano. Se `Exposed` è così grande che il foro si stringe e le fiancate non ci passano, l'appoggio non si costruisce e compare un avviso. Le pareti del vano non hanno ancora la fessura per le fiancate. Le misure crescono con il diametro della ruota (asse 1/15, fiancate 1/100) e sono di primo tentativo: manca la verifica con i carichi di atterraggio.

**Quanta resistenza danno.** `Exposed Wheels` porta a `Fuselage`, senza filo, i bozzi e la parte di ruota che resta fuori. I bozzi entrano nelle sezioni della fusoliera, quindi nella sua superficie bagnata. Ogni ruota diventa un'area di resistenza D/q = 0,25 · larghezza · altezza esposta: 0,25 è il valore di Raymer per ruota e gomma normali. Non esiste, fra le fonti trovate, una misura su una ruota mezza fuori dalla carenatura: un intervallo ragionevole va da 0,15 a 0,35. L'aria che entra ed esce dal vano non è compresa.

`Body` serve al disegno, a `Canopy`, ad `Aircraft Solids` e a `Bake Aircraft`. `Wood Fuselage Structure` e `Fuselage` vogliono invece la fusoliera liscia, la stessa collegata a `Wheels`. Negli alianti la ruota principale sta circa sotto il bordo d'entrata della radice.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Body` | Fusoliera intera, un solido chiuso: lunghezza lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Main Axle` | Centro della ruota principale, in metri, assi Rhino: (0, distanza verso coda, altezza). In un aliante sta circa sotto il bordo d'entrata alla radice dell'ala. | **da collegare** |
| `Main Diameter` | Diametro della ruota principale, in metri. | 0.35 |
| `Main Width` | Larghezza della gomma della ruota principale, in metri. | 0.13 |
| `Tail Axle` | Facoltativo: centro del ruotino di coda, in metri. Vuoto = niente ruotino. | *facoltativo* |
| `Tail Diameter` | Diametro del ruotino di coda, in metri. | 0.2 |
| `Tail Width` | Larghezza della gomma del ruotino di coda, in metri. | 0.05 |
| `Exposed` | Parte del diametro che resta fuori dalla carenatura, da 0.1 a 0.9: 0.5 = la carenatura finisce all'altezza dell'asse. Due fiancate escono dal foro accanto al mozzo e reggono l'asse. | 0.5 |
| `Fairing Size` | Quanto il bozzo si allarga sulla fusoliera: 1 = proporzioni solite, più grande = più lungo e morbido. | 1 |
| `Main Mass` | Massa della ruota principale con il freno, in kg, per Centre of Gravity. Asse e fiancate si aggiungono da soli. 0 = non si conta. | 0 |
| `Tail Mass` | Massa del ruotino di coda, in kg. Asse e fiancate si aggiungono da soli. 0 = non si conta. | 0 |
| `Front Length` | Quanto il bozzo comincia davanti al foro della ruota, in altezze del bozzo: un valore più grande rende il davanti più lungo e dolce. 1.8 = come sul disegno del MDM-1 Fox; dietro la ruota è sempre 2.4. Fairing Size allunga insieme davanti, dietro e fianchi. | 1.8 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Body` | Fusoliera con bozzi, fori ellittici e vani delle ruote, un solo solido chiuso: per Canopy, Aircraft Solids e Bake Aircraft. Wood Fuselage Structure e Fuselage vogliono quella liscia. |
| `Fairings` | I soli bozzi. |
| `Wheels` | Gomme, cerchi, assi e fiancate d'acciaio che reggono gli assi, solidi chiusi, per Wheels di Bake Aircraft. |
| `Elements` | Masse delle ruote, dei loro assi e fiancate. |
| `Summary` | Dove sta ogni ruota, il suo foro e l'assetto a terra. |
| `Supports` | Dove le fiancate di ogni ruota incontrano la fusoliera. Wood Fuselage Structure e Cockpit lo trovano senza filo: la prima vi mette le ordinate rinforzate, il secondo apre il fondo della vasca. |
| `Exposed Wheels` | La fusoliera con i bozzi e senza vani e la parte di ogni ruota che sta nell'aria. Fuselage la trova senza filo e la passa a OpenVSP. |

### Karman Fairing

**A cosa serve.** Costruisce il raccordo morbido fra un'ala (o un piano di coda) e la fusoliera.

**Come calcola.**
1. Trova la linea in cui l'ala entra nel corpo.
2. Sull'ala prende il profilo della prima centina, a `Root Station` di `Wing Definition`: sullo stesso piano, perpendicolare alla linea dei fuochi, cominciano anche il rivestimento e la semiala vera, quindi fra raccordo e ala non resta luce, qualunque sia il diedro. Con `Root Station` a 0 si sposta in fuori di `Radius`.
3. Sul corpo cammina di `Radius` tutto attorno e di `Tail Length` dietro il bordo d'uscita.
4. Unisce i due contorni con curve di Bézier cubiche, tangenti all'ala e al corpo.
5. Taglia le parti coperte e unisce i pezzi.

Se la base dell'ala o della deriva è più larga della fusoliera, o resta sospesa sopra il dorso, sporge dal corpo. Il raccordo allora la prolunga verso il corpo lungo le sue generatrici e scende sul fianco con una superficie sola, senza onde; un avviso dice dove succede. Con un profilo di radice più sottile, o la radice più dentro il corpo, il raccordo viene più snello.

Se la prima centina sta troppo vicina al corpo, o dentro, un avviso dice di quanto aumentare `Root Station`. Con il diedro la centina è inclinata e in basso, o al bordo d'entrata con la freccia, arriva più vicina al corpo.

`Fairing Data` va a `Wood Fuselage Structure`, che lo trova senza filo: le ordinate vicine all'ala seguono il raccordo e non la sola fusoliera.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing` | Superfici dell'ala, del piano orizzontale o della deriva: uscita Surfaces di Wing. La radice deve stare dentro il corpo. Una superficie mobile non deve arrivare alla radice: in quel caso serve una Wing senza Control Surfaces. | **da collegare** |
| `Body` | Superficie del corpo in cui entra l'ala: la fusoliera, o la deriva per uno stabilizzatore montato su di lei. Un Brep: una SubD va prima convertita con Grasshopper. Lunghezza lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Radius` | Facoltativo: ampiezza del raccordo sul corpo, attorno all'ala, in metri. Se vuoto, il 10% della corda alla giunzione. Sull'ala il raccordo finisce alla prima centina, a `Root Station` di `Wing Definition`; con `Root Station` 0 finisce anche lì a questa distanza. | *facoltativo* |
| `Tail Length` | Facoltativo: lunghezza del raccordo dietro il bordo d'uscita, in metri. Se vuoto, 2,5 volte Radius, meno dove il corpo finisce. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Fairings` | I raccordi, uno per giunzione. |
| `Joined` | Ala, raccordi e corpo tagliati e uniti in un solo Brep. |
| `Junctions` | Linee in cui l'ala incontra il corpo, prima del raccordo. |
| `Edges` | Bordi di ogni raccordo: sull'ala, poi sul corpo. |
| `Log` | Raggio, coda e scarto massimo di ogni raccordo. |
| `Fairing Data` | Per Fairing Data di Wood Fuselage Structure: le ordinate seguono il raccordo. |
| `Trimmed Wing` | L'ala, o la deriva, senza la parte sotto il raccordo: finisce dove il raccordo comincia, tangente a lui. Una superficie senza raccordo esce intera, con un avviso. Per un'ala: a Wing Surfaces di Bake Aircraft. Per la deriva: a Fairings di Canopy, che fonde fusoliera, raccordo e deriva in una superficie sola. |

---

### Tailplane Seat

**A cosa serve.** Scava in fondo alla fusoliera la sella di uno stabilizzatore fatto in un pezzo solo, che si infila da dietro come nell'MDM-1 Fox.

**Come calcola.** Guarda lo stabilizzatore di lato, in sette sezioni attraverso la fusoliera, con l'equilibratore in tutta la corsa di `Max Deflection`. Attorno lascia `Clearance`. Verso coda il vano si allarga soltanto, mai il contrario: così lo stabilizzatore entra ed esce senza toccare. Il vano attraversa la fusoliera da parte a parte ed è aperto dietro; nella fusoliera si chiude con le sue pareti.

**Dove va.** Dopo `Canopy`, prima di `Bake Aircraft`: i raccordi di Karman si uniscono solo a una fusoliera ancora intera. La stessa sella apre la struttura di fusoliera e deriva, in AirCoDe Pro.

**Limiti.** Vale per uno stabilizzatore con la radice sul piano di simmetria, in fondo alla fusoliera. Non toglie spazio per la squadretta dell'equilibratore, per il comando del timone, per il perno e per il bullone: se attraversano la sella vanno spostati. La deriva resta unita alla fusoliera solo davanti al vano, quindi il carico passa quasi tutto dal suo longherone anteriore.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Fuselage` | La fusoliera finita: uscita Fuselage di Canopy, già unita ai suoi raccordi. Senza capottina, il Body. | **da collegare** |
| `Tailplane` | Uscita Definition di Horizontal Tail, con il suo equilibratore. La sella segue la sua forma e la Max Deflection dell'equilibratore. | **da collegare** |
| `Fin Parts` | Facoltativi: deriva fissa e timone, quando non sono già uniti alla fusoliera. La sella taglia anche loro, dove sono di mezzo. | *facoltativo* |
| `Clearance` | Spazio libero tutto attorno allo stabilizzatore, in metri. Da 0,001 a 0,05. | 0.003 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Fuselage` | La fusoliera con la sella, per Bake Aircraft. |
| `Fin Parts` | I Fin Parts con la sella. |
| `Seat` | Lo spazio tolto, un solido chiuso. |
| `Seat Data` | Per Seat Data delle strutture (in AirCoDe Pro). Wood Fuselage Structure lo trova da solo, senza filo. |
| `Summary` | Misure della sella e quanta fusoliera resta sotto. |

## Disposizione e consegna

### Moment Arms

**A cosa serve.** Quota le distanze di ala e piani di coda dal baricentro e calcola i volumi di coda.

**Come calcola.** Ogni braccio arriva al quarto della MAC della superficie. I volumi di coda sono c_HT = L_HT S_HT / (c_W S_W) e c_VT = L_VT S_VT / (b_W S_W) (Raymer 6.28 e 6.29), con L misurato sempre dal fuoco dell'ala. Senza baricentro il riferimento è il fuoco dell'ala. Le linee di quota stanno fuori dalla sagoma del velivolo, alla distanza scelta con `Dimension Offset`; se c'è un componente `Fuselage`, anche fuori dalla fusoliera.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing` | Uscita di Wing Definition dell'ala. | **da collegare** |
| `Horizontal Tail` | Facoltativo: uscita di Horizontal Tail. | *facoltativo* |
| `Vertical Tail` | Facoltativo: uscita di Vertical Tail. | *facoltativo* |
| `Centre of Gravity` | Facoltativo: baricentro, punto del documento Rhino, lo stesso dell'Origin del Wind Frame. Se vuoto, il riferimento è il centro aerodinamico dell'ala, quarto della MAC. | *facoltativo* |
| `Dimension Offset [m]` | Distanza in metri fra la sagoma del velivolo (sotto, sopra e dietro la coda) e le linee di quota, come pure fra una linea e la successiva. | 0.5 |
| `Arrow Size` | Facoltativo: lunghezza delle punte delle frecce, i coni, in metri, come Arrow Size delle terne; il raggio è un terzo. Se vuoto, un decimo della corda di radice dell'ala. Su una quota corta le frecce stanno fuori e puntano verso l'interno. | *facoltativo* |
| `Fuselage` | Facoltativo: uscita Fuselage, così le quote restano fuori anche dalla fusoliera. I bracci non cambiano. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Reference Point` | Punto di riferimento dei momenti, nel documento. |
| `Aerodynamic Centres` | Centri aerodinamici, quarto della MAC, di ala, piano orizzontale, deriva. |
| `Dimension Lines` | Linee di quota, colorate per superficie. |
| `Extension Lines` | Linee di richiamo dai punti misurati. |
| `Arrow Heads` | Frecce delle linee di quota. |
| `Labels` | Valori delle quote e nome del riferimento. |
| `Wing Arm [m]` | X_ac ala - x_rif, positivo verso coda: braccio della portanza dell'ala. |
| `Wing Height [m]` | Z_ac ala - z_rif, positivo in alto: braccio della resistenza dell'ala. |
| `Horizontal Tail Arm [m]` | X_ac coda - x_rif, positivo verso coda. |
| `Horizontal Tail Height [m]` | Z_ac coda - z_rif, positivo in alto. |
| `Vertical Tail Arm [m]` | X_ac deriva - x_rif, positivo verso coda: braccio d'imbardata della deriva. |
| `Vertical Tail Height [m]` | Z_ac deriva - z_rif, positivo in alto: braccio di rollio della forza laterale della deriva. |
| `Horizontal Tail Volume` | Coefficiente di volume del piano orizzontale, Raymer eq. 6.28; L fra i quarti di MAC di ala e coda. |
| `Vertical Tail Volume` | Coefficiente di volume della deriva, Raymer eq. 6.29; L fra i quarti di MAC di ala e deriva. |

### Move Group

**A cosa serve.** Sposta un gruppo di oggetti avanti, indietro, in alto o in basso, restando nel piano di simmetria.

**Come calcola.** È una traslazione con le stesse quote X e Z di OpenVSP, in metri. Con la terna corpo collegata, il gruppo ne segue anche l'orientamento.

**Attenzione.** Sposta solo il **disegno**. VSPAERO, l'export e `Moment Arms` leggono la definizione: per loro bisogna cambiare `Root LE Position`.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Group` | Geometria del gruppo da spostare: curve, superfici, mesh, piani, punti, blocchi; ogni ramo si sposta così com'è. | **da collegare** |
| `X Location [m]` | Spostamento longitudinale in metri, positivo verso coda, come X di OpenVSP. | 0 |
| `Z Location [m]` | Spostamento verticale in metri, positivo verso l'alto, come Z di OpenVSP. | 0 |
| `Body Frame` | Facoltativo: l'uscita Frame del Body Frame. Il gruppo la segue, ruotato del datum attorno all'origine della terna. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Group` | Il gruppo spostato, stessa struttura e stessi metadati. |
| `Transform` | La trasformazione applicata, traslazione e poi terna corpo se collegata, per spostare allo stesso modo altri oggetti. |

### Bake Aircraft

**A cosa serve.** Porta tutto il velivolo in Rhino, ogni parte sul suo livello: fusoliera, ali, stabilizzatore, deriva, ruote, abitacolo ed equipaggio, con superfici e struttura fisse e mobili separate.

**Come calcola.** Non calcola niente: crea i livelli e vi mette i pezzi. I pezzi della struttura che ruotano con una superficie mobile vanno da soli sul livello delle mobili. `Log` dice quanti oggetti ci sono per livello e quanti non sono solidi chiusi. La fusoliera che si vede è quella tagliata e unita ai raccordi; il corpo intero (collegato a `Whole Fuselage`) e le strutture intere, cioè le uscite `Whole Structure` collegate insieme alle altre agli ingressi delle strutture, vanno su livelli che nascono spenti. Se poi si accende o si spegne a mano, il bake non lo cambia. I pezzi portati in Rhino non si aggiornano da soli: dopo una modifica si preme di nuovo `Bake`, una volta sola.

**Quando ha finito.** Durante il bake avanza la barra in basso nella finestra di Rhino. Alla fine, sotto il componente compare `Baked`, con il numero di oggetti e l'ora. La scritta resta finché le parti non cambiano: se è tornata al solo numero di oggetti, il velivolo in Rhino può essere vecchio.

Il vetro di `Canopy` prende il materiale del plexiglass, con indice di rifrazione 1,49: si vede nelle viste Rendered e Raytraced.

**I materiali.** Ogni pezzo della struttura prende il materiale di Rhino che ha lo stesso nome del suo materiale di costruzione, per esempio `Birch Plywood`; se nel documento manca, viene creato. Le superfici prendono il materiale del loro livello: basta assegnarlo una volta e salvare il documento. I materiali ritoccati in Rhino restano come sono anche dopo un nuovo bake. Ruote, arredo dell'abitacolo (`Cockpit`) e piloti (`Crew`) prendono un materiale con il colore che hanno sul canvas.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Fuselage` | Facoltativo. Uscita Fuselage di Canopy: aperta all'abitacolo e unita ai raccordi e alla deriva se è collegata. | *facoltativo* |
| `Fuselage Structure` | Facoltativo. Frames, Stringers e Whole Structure di Wood Fuselage Structure, tutti insieme: quella intera va da sola su Fusoliera > Struttura intera. | *facoltativo* |
| `Wing Surfaces` | Facoltativo. Superfici fisse, ala: uscita Trimmed Wing di Karman Fairing, oppure Surfaces di Wing se non ci sono raccordi. I raccordi sono già uniti alla fusoliera. | *facoltativo* |
| `Wing Control Surfaces` | Facoltativo. Superfici mobili, ala: uscita Control Surfaces di Wing. | *facoltativo* |
| `Wing Structure` | Facoltativo. Ribs, Spars, Skins e Whole Structure di Wood Wing Structure, ala, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili, quella intera su Struttura intera, con dentro Centine in comune. | *facoltativo* |
| `Tail Surfaces` | Facoltativo. Superfici fisse, stabilizzatore: uscita Trimmed Wing di Karman Fairing, oppure Surfaces di Wing se non ci sono raccordi. | *facoltativo* |
| `Tail Control Surfaces` | Facoltativo. Superfici mobili, stabilizzatore: uscita Control Surfaces di Wing. | *facoltativo* |
| `Tail Structure` | Facoltativo. Ribs, Spars, Skins e Whole Structure di Wood Wing Structure, stabilizzatore, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili, quella intera su Struttura intera, con dentro Centine in comune. | *facoltativo* |
| `Fin Surfaces` | Facoltativo. Superfici fisse, deriva: uscita Trimmed Wing di Karman Fairing, oppure Surfaces di Wing se non ci sono raccordi. Non serve se Canopy ha già unito la deriva alla fusoliera. | *facoltativo* |
| `Fin Control Surfaces` | Facoltativo. Superfici mobili, deriva: uscita Control Surfaces di Wing. | *facoltativo* |
| `Fin Structure` | Facoltativo. Ribs, Spars, Skins e Whole Structure di Wood Wing Structure, deriva, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili, quella intera su Struttura intera, con dentro Centine in comune. | *facoltativo* |
| `Wheels` | Facoltativo. Ruote, qualsiasi geometria. | *facoltativo* |
| `Root Layer` | Nome del livello principale. | Velivolo |
| `Bake` | Fa il bake una volta, quando il pulsante si rilascia. Sostituisce ciò che questo componente ha portato prima sotto Root Layer; quello che e stato disegnato a mano, o spostato su un altro livello, resta. Un Ctrl+Z in Rhino lo annulla. | spento |
| `Canopy` | Facoltativo: uscita Glass di Canopy. Va su Fusoliera > Capottina con il materiale vero del plexiglass, indice di rifrazione 1.49, che si vede nelle viste Rendered e Raytraced. In questo caso a Fuselage, qui sopra, va collegata l'uscita Fuselage di Canopy, già tagliata. | *facoltativo* |
| `Cockpit` | Facoltativo. Shell, Seats e Fittings di Cockpit, tutti insieme: vasca, sedili, barre, cruscotti, poggiatesta. | *facoltativo* |
| `Crew` | Facoltativo. Uscita Pilot di ogni componente Pilot. | *facoltativo* |
| `Whole Fuselage` | Facoltativo. Il corpo intero, prima di capottina e raccordi. Va sul livello Fusoliera > Intera, che nasce spento. | *facoltativo* |
| `Design Curves` | Facoltativo. Le curve da cui nasce la fusoliera: sezioni e taglio della capottina. Vanno sul livello Fusoliera > Curve e si sostituiscono a ogni bake. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Log` | Oggetti per ogni livello e quanti non sono solidi chiusi. |

### Title

**A cosa serve.** Scrive un titolo grande sul canvas, per riconoscere da lontano le zone di una definizione. Non è un componente: non ha ingressi né uscite e non calcola niente.

**Come si usa.** Si trova nella sezione Layout. È testo vero, a differenza dei titoli disegnati a mano: con un doppio clic si aprono testo, altezza e colore, anche su più righe. Gli stessi tre valori stanno nel pannello di Grasshopper. Si salva nella definizione. Senza un colore scelto usa quello del testo del canvas, che si legge sia sul tema chiaro sia su quello scuro.

---

## OpenVSP e VSPAERO


VSPAERO è un solutore potenziale (reticolo di vortici): calcola bene portanza e resistenza indotta, ma non vede lo stallo.

### OpenVSP Export

**A cosa serve.** Passa a OpenVSP il velivolo intero, cioè ala, piani di coda, fusoliera e ruote, e, a richiesta, salva il modello `.vsp3`.

**Come calcola.** Scrive sempre uno script di testo con le stesse forme e la stessa maglia di `VSPAERO Polar`. OpenVSP parte solo con `Run` acceso. La fusoliera e la condizione di volo si trovano senza filo; i piani di coda vanno collegati a `Other Surfaces`.

**Il CD0 dentro OpenVSP.** Il modello salvato ha già pronte le impostazioni di *Analysis > Parasite Drag*: unità SI, velocità, aria, superficie di riferimento, le ruote come aree di resistenza. Aperto il file, basta *Calculate* per leggere il CD0 di ogni componente e del velivolo. Senza `Flight Condition` mancano velocità e aria, da scrivere a mano; il resto c'è. Le ruote disegnate stanno fuori dall'insieme `Parasite Drag`, così non si contano due volte.

Il totale è lo stesso che `VSPAERO Polar` scrive nel `Summary` alla voce *all OpenVSP*, a pari velocità: con `Gust` acceso il modello porta la velocità della raffica, la polare quella di prima. Lo strato limite è tutto turbolento: rispetto ai profili calcolati con XFOIL è un valore alto. Restano fuori i raccordi di Karman, l'aria che passa nel vano delle ruote e nelle fessure e l'interferenza fra i componenti, che OpenVSP mette a 1.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing Definition` | Dati dell'ala da Wing Definition: la superficie di riferimento dei coefficienti. | **da collegare** |
| `Other Surfaces` | Horizontal Tail e Vertical Tail. I nomi devono essere diversi. | *facoltativo* |
| `Fuselage` | Fusoliera del componente Fuselage, con le sue ruote; trovata senza filo. | *facoltativo* |
| `Flight Condition` | Da Wind Frame, trovata senza filo. Velocità, aria e superficie di riferimento vanno nelle impostazioni Parasite Drag del modello, in unità SI. | *facoltativo* |
| `Script File` | Percorso del file .vspscript da scrivere; vuoto = un file col nome dell'ala nella cartella temporanea, scritto in Log. | *facoltativo* |
| `VSP3 File` | Percorso del modello .vsp3 che lo script salva; vuoto = stesso nome dello script. | *facoltativo* |
| `OpenVSP Folder` | Cartella di OpenVSP, con vspscript.exe e vspaero.exe ([come installarlo](#openvsp-e-xfoil)). Serve solo con Run. | *facoltativo* |
| `Run` | Esegue vspscript.exe ora. Serve un pulsante: con un interruttore riparte a ogni ricalcolo. | spento |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Script` | Testo dello script generato. |
| `Log` | Cosa è stato scritto e cosa ha stampato OpenVSP. |
| `VSP3 File` | Percorso del modello OpenVSP, quando esiste: va collegato a OpenVSP Wing Import, che lo rilegge dopo ogni Run. |

### OpenVSP Wing Import

**A cosa serve.** Legge un'ala da un modello `.vsp3` e la restituisce come definizione, da collegare a `Wing`.

**Come calcola.** Legge il file senza avviare OpenVSP e senza modificarlo. Non porta i profili, di cui dà solo i nomi (vanno collegati a `Airfoils` di `Wing`), né le superfici mobili. Le altre differenze, come svergolamento e simmetrie, sono scritte nel diario.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `VSP3 File` | Percorso del modello .vsp3. | **da collegare** |
| `Wing Name` | Nome dell'ala nel modello; vuoto = la prima ala. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Wing Definition` | Dati dell'ala, come da Wing Definition. |
| `Airfoil Names` | Nome del profilo di ogni sezione, come lo salva OpenVSP. |
| `Log` | Ciò che non è stato possibile riportare esattamente. |

### VSPAERO Span Load

**A cosa serve.** Analizza il velivolo in **un** assetto: distribuzione di portanza, forze e momenti di ogni superficie, confronto con il peso. È quello da guardare muovendo gli slider di assetto e comandi.

**Come calcola.**
- VSPAERO dà forza e momento di ogni striscia. La portanza per metro è q · cl · c, disegnata come cl·c / c_ref, dove qui c_ref è la MAC della superficie. L'ellisse di confronto ha lo stesso CL ed è la distribuzione di minima resistenza indotta.
- Con `Airfoil Polars` collegato, la resistenza di profilo di ogni striscia diventa quella di XFOIL, al suo Reynolds e al suo cl. La portanza non cambia.
- In virata aggiunge l'effetto di p, q, r ai momenti e al bilancio con il peso, con le derivate di stabilità di VSPAERO. Il carico disegnato e le forze di ogni superficie restano senza rotazione.
- Le derivate di VSPAERO vengono da passi piccolissimi e portano con sé un rumore grande quanto l'effetto misurato. Quelle rispetto all'incidenza si ricavano da due calcoli distanti un grado; per le altre si usa la simmetria del velivolo, che dice quali devono essere nulle. Margine statico e punto neutro valgono così anche in virata.
- Con massa ed `Earth Frame` controlla l'equilibrio nel riferimento del pilota. Alle forze aerodinamiche R e al peso W aggiunge la forza d'inerzia, opposta all'accelerazione. L'accelerazione è la somma vettoriale di due parti: quella radiale, ω × V, curva la traiettoria ed è perpendicolare alla velocità; quella tangenziale, dV/dt, è lungo la velocità e la cambia. In equilibrio la tangenziale è nulla, perché la velocità è costante; nulla è anche la forza residua, somma di tutte.
- `Show Acceleration` disegna ω, con la doppia punta, ω × V e dV/dt. Le due accelerazioni sono nella scala delle forze, moltiplicate per la massa, così si confrontano con la forza d'inerzia.
- Fa lo stesso con i momenti: ai momenti aerodinamici aggiunge quello d'inerzia −ω × (I ω). La somma è il momento residuo, disegnato sopra il velivolo. I momenti d'inerzia si danno in `Moments of Inertia`, altrimenti sono stimati con i raggi d'inerzia di Raymer.

  Tre grandezze dal nome simile sono cose diverse:

  | Grandezza | Unità | Che cos'è | Quando è nulla |
  |---|---|---|---|
  | Momenti d'inerzia Ixx, Iyy, Izz | kg m² | Dicono quanto la massa è lontana da ogni asse. Sono una proprietà del velivolo, come la massa. | Mai |
  | Momento d'inerzia −ω × (I ω), in ocra | N m | Viene dalla massa che sta già ruotando. C'è anche in una virata stazionaria perfetta, dove i comandi lo bilanciano. | In volo rettilineo |
  | Momento residuo, rosso se conta, grigio se è trascurabile | N m | Momento aerodinamico più momento d'inerzia: ciò che avanza. Diviso per Ixx, Iyy, Izz dà le accelerazioni angolari, cioè quanto in fretta cambiano p, q, r. | In equilibrio |
- Quando un assetto chiede più calcoli (derivate, virata, derapata) girano insieme, in processi e cartelle separati. Il risultato resta salvato: riaprendo il file non si ricalcola se nulla è cambiato.
- Con `Fuselage` collegata aggiunge il momento della fusoliera, che VSPAERO non calcola: M = q k V sin 2α in beccheggio e l'analogo in imbardata con la derapata (Munk). V è un volume ricavato dalle larghezze delle sezioni (dalle altezze per l'imbardata) e k dipende dalla snellezza. È un momento che toglie stabilità e sposta in avanti il punto neutro.
- La deriva deve **attraversare** il piano di coda, non appoggiarsi: conviene la radice circa 10 cm sotto. OpenVSP unisce le superfici che si attraversano; se si toccano appena, VSPAERO dà un picco locale su poche strisce e, con un piano di coda calettato, tutto il risultato può essere disturbato. AirCoDe riconosce il contatto, dà a quelle strisce il carico delle vicine e aggiorna forze e momenti totali: `Summary` dice quante sono e di quanto cambia la forza. Oltre il 2% della forza totale compare l'avviso `Surfaces in contact`. Vale anche per una doppia deriva in punta al piano di coda e in `VSPAERO Polar` e `Flight Attitudes`. Le derivate di stabilità restano quelle di VSPAERO. Se le superfici si attraversano o sono staccate, i risultati non cambiano.
- Con `Gust` acceso in `Earth Frame` carichi, forze e momenti sono quelli del primo istante della raffica. L'accelerazione centripeta e la rotazione della virata restano quelle di prima, per inerzia. La forza residua è quella che comincia a spostare il velivolo, il momento residuo quello che comincia a ruotarlo. Con `Stability` acceso `Equilibrium` dice se il momento aggiunto dalla raffica si oppone al cambio di incidenza o lo aumenta.
- `Equilibrium` riassume tutto in parole. Dice di quanti gradi vanno mossi alettone, equilibratore e timone per annullare il momento residuo e se la corsa basta. Se non basta, dice di quante volte ingrandire la superficie mobile o il suo braccio. Dice anche se il baricentro è davanti al punto neutro. Serve `Stability` acceso, tranne in virata.
- Di norma si vedono solo la risultante dell'ala, quella di tutto il velivolo con peso e inerzia e il momento residuo. `Force Detail` mostra tutto il resto.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing Definition` | Dati dell'ala da Wing Definition. | **da collegare** |
| `Flight Condition` | Condizione di volo dal Wind Frame: incidenza, derapata, Vinf, Rho, Mach. | **da collegare** |
| `OpenVSP Folder` | Cartella di OpenVSP, con vspscript.exe e vspaero.exe ([come installarlo](#openvsp-e-xfoil)). | **da collegare** |
| `Work Folder` | Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO. | *facoltativo* |
| `Scale` | Lunghezza disegnata, in metri, di un carico cl*c/cref = 1 sull'ala; su Other Surfaces si moltiplica per il fattore scritto nelle etichette, al massimo Tail Scale. | 1 |
| `Span Strips` | Numero di strisce VSPAERO lungo ogni semiala, ripartite fra i tratti secondo l'apertura. Più strisce: carico più liscio, calcolo più lungo. | 24 |
| `Stability` | Calcola anche le derivate di stabilità di VSPAERO, -stab: derivate in alfa, beta, p, q, r, punto neutro, margine statico, mostrate in Summary. Sempre attivo in virata, cioè con Earth Frame inclinato in rollio e Beta 0. Più lento: VSPAERO risolve un caso in più per derivata, alfa, beta, p, q, r, Mach, U. | spento |
| `Other Surfaces` | Facoltativo: le altre superfici portanti, calcolate nello stesso VSPAERO dell'ala, così la coda sente la scia dell'ala. Ognuna ha il suo carico in apertura (la deriva di lato) e la sua risultante. | *facoltativo* |
| `Body Frame` | Facoltativo: l'uscita Frame del Body Frame. I momenti attorno al baricentro sono dati lungo i suoi assi; vuoto = assi corpo con il datum orizzontale. | *facoltativo* |
| `Earth Frame` | Facoltativo: l'uscita Frame di Earth Frame. Il suo asse Z, verso il basso, è la direzione del peso; con Mass si confronta la risultante aerodinamica con il peso. Con un angolo di rollio e Beta 0 il volo è una virata coordinata: le velocità angolari p, q, r, componenti di ω lungo gli assi corpo, vengono dal rollio; momenti e bilancio ne tengono conto; il calcolo è più lungo, servono le derivate di stabilità. Con Beta diverso da zero e una scivolata rettilinea. | *facoltativo* |
| `Mass` | Facoltativa: massa del velivolo in kg, per il confronto con il peso. Serve Earth Frame. | *facoltativo* |
| `Tail Scale` | Quante volte più grandi di quelli dell'ala si disegnano il carico in apertura e le frecce delle forze di Other Surfaces: in crociera coda e deriva portano molto meno dell'ala. Per il carico in apertura è un massimo: quando il disegno supererebbe mezza apertura della superficie, per esempio con molta derapata, si riduce fino alla scala dell'ala, uguale per tutte. Cambia solo il disegno; il fattore usato è scritto nelle etichette. | 10 |
| `Velocity Difference Scale` | In virata, come si disegnano le frecce di Local Velocity. 0 = scala fatta apposta per la virata: la freccia più lenta è un quarto della più veloce. 1 = lunghezze vere, quasi uguali: le due estremità differiscono di pochi centesimi. Altri valori = differenze ingrandite tante volte, fino a mezza freccia. Cambia solo il disegno; le etichette danno la velocità vera. | 0 |
| `Moment Scale` | Lunghezza disegnata, in metri, del più grande dei Moment Vectors; gli altri sono in proporzione, ma mai più corti di 0,4 m, così si vedono le due punte. Cambia solo il disegno; le etichette danno i valori in N m. | 2 |
| `Airfoil Polars` | Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremità più piccola a quello della corda alla radice. | *facoltativo* |
| `Half Wings` | Disegna anche il centro di pressione di ogni semiala. Spento = solo quello di tutte le superfici insieme; Summary li dà sempre tutti. | spento |
| `Moments of Inertia` | Facoltativi: Ixx, Iyy, Izz del velivolo attorno al baricentro, in kg m2, assi corpo, rollio, beccheggio, imbardata, come le tre componenti di un vettore. Danno il momento d'inerzia in virata, di solito piccolo. Se vuoti si stimano da Mass, apertura e lunghezza, Raymer 16.4. | *facoltativo* |
| `Force Detail` | Disegna anche portanza e resistenza di ogni superficie, la risultante di stabilizzatore e deriva e il momento di ogni superficie. Spento = solo la risultante dell'ala, quella di tutto il velivolo con peso e inerzia e il momento residuo. I testi danno sempre tutti i valori. | spento |
| `Fuselage` | Facoltativa: uscita Fuselage di Fuselage. VSPAERO non la calcola: il suo momento, che toglie un po' di stabilità in beccheggio e in imbardata, si ricava dalla sua forma (con la teoria di Munk) e si aggiunge a momenti, punto neutro, margine statico ed Equilibrium. La sua resistenza e in VSPAERO Polar. | *facoltativo* |
| `Show Acceleration` | Disegna l'accelerazione del baricentro: velocità angolare ω, parte radiale ω × V, parte tangenziale dV/dt. Spento, i valori restano in Equilibrium. Servono Earth Frame e Mass. | acceso |
| `Air Motion` | Vento o raffica di Earth Frame, trovati senza filo. Il vento costante qui non cambia niente; la raffica cambia incidenza, derapata e velocità. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Load Vectors` | Una linea per striscia, dal quarto di corda. Prima l'ala: verso l'alto, lunga Scale * cl*c/cref. Poi Other Surfaces: lunga Scale * cl*c/cref per il fattore scritto nelle etichette, di lato sulla deriva. Non si disegna: si riaccende dal menu dell'uscita. |
| `Lift Distribution` | Polilinea per le punte dei vettori del carico. Non si disegna. |
| `Load Ribbon` | Nastro fra la linea dei fuochi e la distribuzione, dal blu chiaro dove il carico è piccolo al blu pieno dove è grande, in su o in giù, superficie per superficie, mezzo trasparente perché dietro si veda l'ala: una mesh per colore. Quello di Other Surfaces è ingrandito del fattore scritto nelle etichette. Una striscia fuori scala rispetto alle altre, come può darne VSPAERO dove la deriva tocca il piano di coda, si taglia e un avviso dice quale: nelle forze resta. |
| `Elliptic Distribution` | Carico ellittico di pari CL, minima resistenza indotta, per confronto; vuoto se l'ala non è simmetrica. Si disegna accanto alla banda della portanza. |
| `CL` | Coefficiente di portanza dell'ala da VSPAERO, sulla superficie alare. Con altre superfici collegate, il CL di tutto il velivolo (CLtot) sta in Summary. |
| `CL Integrated` | CL dalla somma di cl*c sulle strisce: controllo di coerenza, deve coincidere con CL. |
| `Station Y` | Posizione in apertura di ogni striscia in metri, assi OpenVSP, positiva ala destra. |
| `Section cl` | Coefficiente di portanza di ogni striscia, sulla corda locale. |
| `Section cdi` | Coefficiente di resistenza indotta di ogni striscia, sulla corda locale. |
| `Span Load` | Cl*c/cref di ogni striscia: la forma della distribuzione di portanza. |
| `Summary` | Sintesi del calcolo: condizione di volo, CL, CD, L/D, e, Cm. Sola ala, o ala con Other Surfaces; momenti in assi corpo, con la fusoliera se collegata. |
| `Centre of Pressure` | Centro di pressione di tutte le superfici insieme; con Half Wings acceso, poi della semiala destra e della sinistra, ognuna dalle sue strisce, forze e momenti di VSPAERO: con gli alettoni deflessi non sono simmetrici. Una semiala che in parte porta in su e in parte in giù può averlo fuori di se: quel punto non si da, la sintesi dice dove cade. Senza p, q, r. |
| `Aerodynamic Centre` | Fuoco dell'ala stimato al 25% della MAC, per confronto con il centro di pressione. |
| `Labels` | Etichette nel viewport: CP, dx e sx per le semiali, AC, CL, le due distribuzioni di portanza, le forze, i momenti; in virata anche la velocità alle due estremità dell'ala. |
| `Log` | File scritti e cosa hanno stampato OpenVSP e VSPAERO. |
| `Turn Coefficients` | CL, CD, CS, Cl, Cm, Cn in virata: caso base più derivate di stabilità di VSPAERO per le velocità angolari adimensionali, modello lineare. Vuoto in volo rettilineo. |
| `Local Velocity` | Velocità del quarto di corda di ogni striscia, V_CG + omega x r, disegnata dal quarto di corda, dal blu chiaro, la più lenta, a quello pieno, la più veloce, lunga fino a 2 * Scale metri; per le lunghezze vedi Velocity Difference Scale. Solo in virata: in volo rettilineo sono tutte uguali e non si disegnano. |
| `Local Airspeed` | Velocità rispetto all'aria del quarto di corda di ogni striscia in m/s, cinematica del corpo rigido. |
| `Local AoA` | Incidenza cinematica di ogni striscia in gradi, atan(w/u) della velocità locale: senza svergolamento e senza incidenza indotta. |
| `Other Distributions` | Curve del carico in apertura delle altre superfici, ingrandite del fattore scritto nelle etichette; il carico della deriva e la sua forza laterale, disegnata di lato. Non si disegna. |
| `Force Vectors` | Solo con Force Detail. Risultanti L e D di ogni superficie, dal suo fuoco lungo gli assi vento: lunghe Scale * 4 * F / (q Sref) metri; la D dell'ala è disegnata 10 volte più lunga, L e D delle altre superfici Tail Scale volte. La portanza della deriva e la sua forza laterale, positiva a destra. |
| `Surface Forces` | Portanza, resistenza indotta e resistenza di ogni superficie in N e i totali, dalle strisce. |
| `Body Moments` | Momenti aerodinamici di tutte le superfici calcolate (e della fusoliera se collegata) attorno al baricentro, origine del Wind Frame, lungo gli assi del Body Frame, in N m: rollio positivo con l'ala destra in basso, beccheggio positivo a cabrare, imbardata positiva con il muso a destra. In virata comprendono l'effetto della rotazione: p, q, r sono le componenti di ω lungo gli assi corpo. |
| `Resultant Forces` | Risultante aerodinamica dell'ala e, con Force Detail, di ognuna delle Other Surfaces, forza laterale compresa, come la dà VSPAERO, somma di cx, cy, cz sulle strisce, disegnata dal fuoco della superficie. Stessa scala di Force Vectors: le altre superfici Tail Scale volte più lunghe. |
| `Resultant Tips` | Punte delle frecce di Resultant Forces e di Force Vectors. |
| `Weight Balance` | Risultante aerodinamica totale R e peso W, disegnati dal baricentro alla scala di Force Vectors: in equilibrio senza motore sono uguali e opposti. In virata anche la forza d'inerzia, centrifuga, che sente il pilota; con `Earth View` acceso, al suo posto R + W, la forza vera che curva la strada. L'etichetta di R dà anche il fattore di carico n = R/W. La forza residua è la somma di tutte: rossa oltre il 2% del peso, grigia sotto, dove il velivolo è in pratica in equilibrio. Servono Earth Frame e Mass. |
| `Weight Balance Tips` | Punte delle frecce di Weight Balance. |
| `Residual Force` | R + W lungo gli assi vento, in N: X lungo la velocità, Y a destra, Z in basso; in virata meno la forza centripeta. Zero = volo uniforme, rettilineo o in virata. |
| `Local Velocity Tips` | Punte delle frecce di Local Velocity. Solo in virata. |
| `Moment Vectors` | Momenti attorno al baricentro, disegnati sopra il velivolo con la doppia freccia: il momento gira attorno alla freccia con la regola della mano destra. In ocra il momento d'inerzia −ω × (I ω): viene dalla massa che già ruota e c'è anche in virata stazionaria. Con `Earth View` acceso, al suo posto la somma dei momenti dell'aria. Il momento residuo è aerodinamico più inerzia, rosso se il suo coefficiente supera 0.01 e grigio sotto: zero = equilibrio, altrimenti è ciò che comincia a ruotare il velivolo. Con Force Detail anche il momento di ogni superficie e quello di p, q, r. Il più grande di tutti e lungo Moment Scale. Con la fusoliera, se collegata. |
| `Moment Tips` | Doppie punte delle frecce di Moment Vectors. |
| `Strip Loads` | Forza e momento di ogni striscia di VSPAERO, di tutte le superfici, per Wing Loads. |
| `Equilibrium` | Il velivolo è in equilibrio e che cosa cambiare se non lo è: forze che sente il pilota con la forza d'inerzia, momenti con quello d'inerzia, quanto alettone, equilibratore e timone servono rispetto alla corsa, stabilità in beccheggio. Per comandi e stabilità serve Stability acceso, o una virata. |
| `Residual Moment` | Body Moments più il momento d'inerzia, in N m: rollio, beccheggio, imbardata. Zero = equilibrio dei momenti. Diviso per Ixx, Iyy, Izz dà le accelerazioni angolari. |
| `Aircraft CL` | Coefficiente di portanza del velivolo intero, coda compresa, sulla superficie dell'ala; in virata con l'effetto della rotazione. Per Operating CL di Diagrams. |
| `Acceleration Vectors` | Velocità angolare ω, di componenti p, q, r lungo gli assi corpo, accelerazione radiale ω × V e tangenziale dV/dt del baricentro. |
| `Acceleration Tips` | Punte delle frecce di Acceleration Vectors. |

### VSPAERO Polar

**A cosa serve.** È la carta d'identità aerodinamica del velivolo: CL, CD e Cm per tante incidenze e tante deflessioni dell'equilibratore. Serve a `Glide Trim`.

**Come calcola.** Per ogni deflessione fa uno sweep di incidenze con VSPAERO; gli sweep girano insieme, in processi e cartelle separati. Uno sweep che non parte, o che finisce senza risultati, viene ripetuto una volta. Con `Fuselage` collegata aggiunge al CD della `Aero Table`, ma non all'uscita `CD`, la resistenza parassita di fusoliera e ruote stimata da OpenVSP, tolto l'attrito delle superfici che stanno dentro la fusoliera. In fondo al `Summary` c'è il CD0 del velivolo intero, in due modi: quello usato nella `Aero Table` e quello di OpenVSP con lo strato limite tutto turbolento. Con `Airfoil Polars` collegata il secondo è di solito il più alto; senza, anche VSPAERO considera tutto turbolento: il primo può superarlo. Aggiunge anche il suo momento di beccheggio, con la stessa formula di `VSPAERO Span Load`: `Cm`, punto neutro e margine statico lo comprendono e quindi anche `Glide Trim` e `Diagrams`. Il risultato resta salvato: riaprendo il file non si ricalcola se nulla è cambiato.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Surfaces` | Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail. La PRIMA è l'ala di riferimento: Sref = S, bref = b, cref = S/b. I nomi devono essere diversi. | **da collegare** |
| `Flight Condition` | Condizione di volo dal Wind Frame: Vinf, Rho, Mach e Reynolds, dalla quota se data; l'origine della terna, il baricentro, è il polo dei momenti. La sua incidenza non si usa: l'alfa la dà lo sweep. | **da collegare** |
| `Alpha From` | Prima incidenza dello sweep, AlphaStart. | -2° |
| `Alpha To` | Ultima incidenza dello sweep, AlphaEnd, compresa. | 12° |
| `Alpha Count` | Numero di incidenze, a passo costante, estremi compresi, AlphaNpts. | 8 |
| `Elevator Deflections` | Deflessioni del gruppo di comando, positive con il bordo d'uscita in basso: uno sweep in alfa per ciascuna. Vuoto = un solo sweep con le deflessioni scritte nelle superfici mobili; niente Aero Table, che ne vuole almeno due. | *facoltativo* |
| `Control Group` | Nome della superficie mobile, gruppo di comando VSPAERO, da deflettere. Vuoto = il primo Elevator. | *facoltativo* |
| `Stability` | Calcola anche le derivate di stabilità, -stab, in ogni punto, per l'uscita Polar. Non serve per punto neutro e margine statico, che vengono dalla pendenza della polare. Molto più lento: in ogni punto un caso in più per derivata. | spento |
| `OpenVSP Folder` | Cartella di OpenVSP, con vspscript.exe e vspaero.exe ([come installarlo](#openvsp-e-xfoil)). | **da collegare** |
| `Work Folder` | Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO. | *facoltativo* |
| `Fuselage` | Fusoliera facoltativa dal componente Fuselage. Entra nel modello OpenVSP solo per l'analisi della resistenza parassita, ParasiteDrag in unità SI: il suo CD0, che a VSPAERO manca, si aggiunge alla Aero Table. Il suo momento di beccheggio, che toglie un po' di stabilità, si calcola dalla sua forma (con la teoria di Munk) e si aggiunge a Cm, punto neutro, margine statico e Aero Table. La portanza resta quella delle superfici portanti. | *facoltativo* |
| `Airfoil Polars` | Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremità più piccola a quello della corda alla radice. | *facoltativo* |
| `Air Motion` | Moto dell'aria di Earth Frame, trovato senza filo. Con `Gust` acceso la polare tiene la velocità del volo prima della raffica e non si ricalcola. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Aero Table` | Tabella aerodinamica CL, CD, Cm in funzione di alfa_B e delta_e, al baricentro, con Sref e cref = S/b, per il solutore della planata; il CD comprende Parasite CD0 come DeltaCD0. Vuota con meno di due deflessioni. |
| `Polar` | La polare di VSPAERO: ogni punto, deflessione, alfa, CL, CDo, CDi, CD, CMy, i riferimenti, le forze di ogni striscia e, con Stability, le derivate. `Wing Loads` la trova senza filo e ne ricava i carichi di ogni caso di carico. |
| `Alpha` | Incidenza in gradi: un ramo per deflessione, in ordine crescente di deflessione. |
| `CL` | Coefficiente di portanza CLtot su Sref, stesso albero di Alpha. |
| `CD` | Coefficiente di resistenza di VSPAERO CDtot = CDo + CDi su Sref, stesso albero di Alpha; con Airfoil Polars il CDo è quello di XFOIL. Il CD0 di fusoliera e ruote, Parasite CD0, qui non c'è; la Aero Table lo comprende. |
| `Cm` | Coefficiente di momento di beccheggio CMytot attorno al baricentro, su Sref e cref, positivo cabrante; stesso albero di Alpha. Con Fuselage comprende il momento della fusoliera. |
| `Sref` | Superficie di riferimento in m2: quella della prima superficie. |
| `bref` | Apertura di riferimento in m: quella della prima superficie. |
| `cref` | Corda di riferimento in m: S/b della prima superficie, non la MAC. |
| `Neutral Point X` | Punto neutro X_np in metri, terna OpenVSP, X verso coda dall'origine del modello, dalla pendenza della polare, con la fusoliera se è collegata; un ramo per deflessione, un valore per alfa. Servono almeno due incidenze. |
| `Static Margin` | Margine statico SM = (X_np - X_cg) / cref, in frazione di cref, dalla pendenza della polare: −dCm/dCL; stesso albero di Neutral Point X. |
| `Log` | File scritti e cosa hanno stampato OpenVSP e VSPAERO. |
| `Summary` | Sintesi: riferimenti, condizione di volo, per deflessione CL_alfa, efficienza massima, di VSPAERO e con il CD0 di fusoliera e ruote, il CD0 del velivolo intero e -dCm/dCL (margine statico dalla polare). Dice anche quale resistenza è compresa. |
| `Parasite CD0` | Coefficiente di resistenza su Sref aggiunto alla Aero Table: resistenza parassita di fusoliera e ruote dall'analisi ParasiteDrag di OpenVSP, meno l'attrito che VSPAERO conta sulla parte delle superfici dentro la fusoliera; vedi Summary. 0 senza fusoliera. |
| `Parasite Components` | ParasiteDrag di ogni componente: CD0 su Sref, Swet, lunghezza di riferimento, snellezza, fattore di forma, Reynolds, Cf; e se si aggiunge, fusoliera e ruote, o se è già nel CDo di VSPAERO, le superfici portanti. |
| `Neutral Point Symbol` | Una piccola sfera rossa nel punto neutro, che è il fuoco del velivolo intero: ala, coda e, se è collegata, fusoliera. Il velivolo è stabile in beccheggio quando la sfera sta dietro il baricentro; la distanza fra i due è il margine statico. Sta all'incidenza di Flight Condition e all'altezza del baricentro, perché si calcola solo la sua posizione lungo il velivolo. |
| `Labels` | Il nome del punto neutro, NP, nel viewport. |

---

## Meccanica del volo

### Airfoil Polar

**A cosa serve.** Dà la polare di un profilo (cl, cd, cm e transizione) per uno o più numeri di Reynolds. Collegata ai componenti VSPAERO, ne corregge la resistenza di profilo.

**Come calcola.** Lancia XFOIL sui punti del file `.dat`, con il metodo eⁿ per la transizione (`Ncrit`). Parte da incidenza zero e procede nei due versi, perché così XFOIL converge meglio. Sono valori di sezione: la resistenza indotta non c'è.

Con più profili collegati i diagrammi ne mostrano **uno alla volta**, scelto con `Shown Airfoil`; con 0 li confrontano tutti, una curva ciascuno. L'uscita `Polars` li dà sempre tutti.

VSPAERO non legge queste polari, perché non ha un ingresso per riceverle: è AirCoDe che, a calcolo finito, sostituisce la resistenza di ogni striscia con quella del suo profilo, al suo Reynolds.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Airfoil` | Profilo da Airfoil From File. Si usano i punti del suo file .dat, gli stessi che legge OpenVSP. | **da collegare** |
| `Reynolds` | Numeri di Reynolds sulla corda, V c / nu: una curva per ciascuno. Vuoto = 1, 2 e 3 milioni. Al livello del mare Re = 68 500 V[m/s] c[m]. | *facoltativo* |
| `Ncrit` | Quanto e calma l'aria, metodo e^n per la transizione: 9 = galleria del vento media, da 11 a 13 = aliante in aria calma, da 4 a 8 = aria turbolenta o superficie sporca. | 9 |
| `Alpha From` | Prima incidenza. | -6° |
| `Alpha To` | Ultima incidenza: va scelta oltre lo stallo, per trovare il cl massimo. | 18° |
| `Alpha Step` | Passo fra le incidenze; passi piccoli aiutano XFOIL a convergere. | 0.5° |
| `XFOIL Folder` | Cartella che contiene xfoil.exe. | **da collegare** |
| `Work Folder` | Cartella per i file di XFOIL; vuoto = %TEMP%\\AirCoDe\\XFOIL. | *facoltativo* |
| `Shown Airfoil` | Con più profili, quello disegnato nei diagrammi: 1 = il primo, 2 = il secondo e così via; 0 = il confronto fra tutti, una curva ciascuno al Reynolds di mezzo. Cambia solo il disegno: Polars li dà sempre tutti. | 1 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Polars` | Le polari di sezione, una per numero di Reynolds. |
| `Alpha` | Incidenze convergenti in gradi: un ramo per numero di Reynolds. |
| `cl` | Coefficiente di portanza di sezione, stesso albero di Alpha. |
| `cd` | Coefficiente di resistenza di sezione, attrito più pressione, stesso albero di Alpha. |
| `cm` | Coefficiente di momento di sezione al quarto di corda, positivo cabrante, stesso albero di Alpha. |
| `Transition Upper` | Punto di transizione sul dorso, x/c; 1 = laminare fino al bordo d'uscita. Stesso albero di Alpha. |
| `Transition Lower` | Punto di transizione sul ventre, x/c. Stesso albero di Alpha. |
| `cl max` | Coefficiente di portanza massimo di sezione, uno per numero di Reynolds; vedi Summary se lo stallo non è stato raggiunto. |
| `Summary` | Valori notevoli di ogni polare. |
| `Log` | File usati e cosa ha detto XFOIL. |

### Glide Trim

**A cosa serve.** Per ogni velocità trova la planata in equilibrio: incidenza, equilibratore, angolo di discesa, efficienza e velocità di discesa. Dà anche punto neutro e margine statico.

**Come calcola.** Risolve con il metodo di Newton le tre equazioni degli appunti (R19, 6.3), sui dati di `VSPAERO Polar`, calcolati alla sola Vinf del `Wind Frame`: l'attrito non cambia con la velocità, quindi conviene una Vinf vicina a quelle da studiare.

- q S CL = W cos γ
- q S CD = W sin γ
- Cm = 0 attorno al baricentro

**Nota.** La densità dell'aria è quella di `Wind Frame`, che si trova da sola; senza `Wind Frame` vale il livello del mare. Il baricentro è quello della tabella.

Il margine statico è SM = −(dCm/dα) / (dCL/dα) e il punto neutro è x_PN = x_G + SM · c_ref.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Aero Table` | Tabella aerodinamica del velivolo intero: CL, CD in assi vento e Cm attorno al baricentro su una griglia incidenza x equilibratore, per esempio da VSPAERO Polar. | **da collegare** |
| `Mass` | Massa del velivolo in kg. | **da collegare** |
| `Speeds` | Velocità vere in m/s, km/h diviso 3.6: una planata equilibrata per ciascuna. | **da collegare** |
| `Delta CD0` | Resistenza aggiuntiva dichiarata che la tabella non vede, per esempio la fusoliera per VSPAERO, sommata al Delta CD0 della tabella. Non da momento. | 0 |
| `CL max` | CL massimo del velivolo, dato assegnato: il VLM non vede lo stallo. Le planate sopra non sono ammissibili. | 1.5 |
| `Flight Condition` | Condizione di volo dal Wind Frame: qui serve solo la densità dell'aria. Senza filo si trova da sola. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Glide Trim` | La planata equilibrata, per l'ingresso Glide Trim di Diagrams. |
| `Alpha` | Incidenza del corpo in gradi, una per velocità. |
| `Elevator` | Deflessione dell'equilibratore di trim in gradi, positiva bordo d'uscita in basso. |
| `Gamma` | Angolo di planata in gradi, POSITIVO IN DISCESA. |
| `Theta` | Assetto longitudinale theta = alfa_B - gamma in gradi. |
| `Sink Rate` | Velocità di discesa in m/s, positiva verso il basso. |
| `L/D` | Efficienza E = CL / CD. |
| `CL` | Coefficiente di portanza in equilibrio. |
| `CD` | Coefficiente di resistenza in equilibrio, Delta CD0 compreso. |
| `Admissible` | Vero se il solutore converge dentro i limiti: CL max, campo della tabella, gamma. I motivi sono in Summary. |
| `Residuals` | Residui fisici di portanza in N, resistenza in N e momento al baricentro in Nm. |
| `Best L/D` | Efficienza massima fra le planate ammissibili, affinata fra la velocità minima e la massima. |
| `Best Glide Speed` | Velocità di efficienza massima in m/s. |
| `Min Sink` | Velocità di discesa minima in m/s, affinata come Best L/D. |
| `Min Sink Speed` | Velocità di volo della discesa minima in m/s. |
| `Summary` | Dati usati, una riga per velocità con i motivi delle planate non ammissibili, punti notevoli. |
| `Neutral Point X` | Punto neutro a comandi bloccati in m, terna OpenVSP, al delta_e di trim di ogni velocità. Il baricentro è il polo dei momenti della tabella. |
| `Static Margin` | Margine statico in frazione di cref al delta_e di trim di ogni velocità; positivo = stabile. |

### Diagrams

**A cosa serve.** Disegna i diagrammi delle prestazioni: polare, odografa, CL in funzione di velocità e incidenza, resistenze, inviluppo V-n e deflessione dell'equilibratore. Ogni diagramma si accende con il suo ingresso; tutti partono dalle planate di `Glide Trim`.

**Come calcola.** Usa la polare parabolica CD = CD_min + k (CL − CL_md)², con k = 1 / (π AR e). La polare è la parabola che passa meglio per le planate in trim di `Glide Trim`; ne servono almeno 3 ammissibili. Massa, superficie, densità e CL max sono quelli di `Glide Trim`, la velocità è quella di `Wind Frame` (in una raffica quella di volo, prima della raffica): qui non si riscrivono. Doppio clic per la finestra con zoom e valori.

**La VNE.** Se l'ingresso è vuoto viene dalla CS-22, la norma degli alianti: VNE = 0,9 VD. La velocità massima di progetto VD, in km/h, dipende dalla categoria, con W/S in daN/m²:

- acrobatica, se `Load Limit +` è 7 o più: VD = 3,5 (W/S) + 200;
- Utility, negli altri casi: VD = 18 ∛((W/S) / CD_min).

È il minimo che la norma chiede a un progetto nuovo. Per un velivolo che esiste vale il manuale di volo: il suo valore si scrive nell'ingresso. È una velocità indicata: in quota la velocità vera, quella dei diagrammi, è più grande a pari pressione dinamica; la conversione è automatica. La picchiata verticale segnata nell'odografa è un'altra velocità: quella a cui la resistenza equilibra il peso, senza riguardo per la struttura.

**Le raffiche nel V-n.** La linea che si aggiunge all'inviluppo di manovra è quella delle raffiche di progetto della CS-22, Amendment 3: 15 m/s verso l'alto e verso il basso alla velocità VB, 7,5 m/s alla VD. VB è presa uguale alla velocità di manovra (il minimo ammesso) e VD a VNE / 0,9.

n = 1 ± k ρ0 U V a / (2 W/S)

U è la raffica, V la velocità equivalente, a la pendenza della portanza per radiante, presa dalle planate di `Glide Trim`. k è minore di 1: la raffica vera cresce in qualche corda e intanto il velivolo comincia a salire. n non supera 1,25 (V / VS1)², perché oltre l'ala stalla. `Summary` dice se il fattore di carico più grande, in ognuno dei due versi, viene dalla manovra o dalla raffica.

Queste sono le raffiche della norma, sempre uguali. La raffica scelta in `Earth Frame` cambia invece il punto di lavoro, senza il fattore k: per questo a parità di velocità dà un carico più grande. Il punto si disegna alla velocità di volo, come le raffiche della norma; CL, resistenza e n sono quelli del primo istante, calcolati con la velocità dell'aria, che si legge passando il mouse sul punto. Quell'istante non è una planata stabile: odografa ed equilibratore mostrano la planata ad ali livellate alla velocità di volo, se esiste. Se prima della raffica si virava, la discesa vera era più grande.

**I casi di carico.** I vertici degli inviluppi di progetto sono le condizioni che la struttura deve reggere. Quelli di manovra arrivano a VD = VNE / 0,9, oltre il lato VNE disegnato nel diagramma. `Load Cases` li dà a `Wing Loads`, senza filo: quattro manovre (richiamata a VA e a VD, affondata a VG e a VD) e quattro raffiche (in su e in giù, a VB e a VD). VG è la velocità a cui il volo rovescio arriva a `Load Limit -` senza stallare; se `CL min` è vuoto si usa −0,8, come ammette la CS 22.331. `Load Limit +` e `Load Limit -` si scrivono solo qui e valgono per tutta la definizione. Per la categoria acrobatica la norma chiede almeno +7 e −5: se il primo c'è e il secondo no, compare un avviso.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `CL min` | CL di stallo negativo, numero negativo. Facoltativo: senza, niente ramo negativo. | *facoltativo* |
| `Operating CL` | CL del punto di lavoro, del velivolo intero e non della sola ala: uscita Aircraft CL di VSPAERO Span Load. È il punto rosso in ogni diagramma. Il testo lampeggia quando arriva su un punto notevole. | 0.6 |
| `Load Limit +` | Fattore di carico limite positivo: almeno 5.3 per un aliante CS-22 Utility, 7 per uno acrobatico. Da 7 in su la VNE si calcola per la categoria acrobatica. | 5.3 |
| `Load Limit -` | Fattore di carico limite negativo: almeno -2.65 per un aliante CS-22 Utility, -5 per uno acrobatico. | -2.65 |
| `VNE` | Velocità da non superare in m/s. Facoltativa: senza, viene dalla CS-22, la norma degli alianti: 0.9 VD, con VD = 3.5 W/S + 200 km/h se Load Limit + è 7 o più, categoria acrobatica, altrimenti 18 per la radice cubica di (W/S) / CD min; W/S in daN/m2. Per un velivolo che esiste si scrive il valore del manuale di volo. | *facoltativo* |
| `Polar` | Mostra la polare parabolica, CL in funzione di CD. | acceso |
| `Hodograph` | Mostra l'odografa del volo librato, Vz in funzione di Vx. | acceso |
| `Drag` | Mostra le resistenze in volo orizzontale: totale, di profilo, indotta. | acceso |
| `V-n` | Mostra l'inviluppo di manovra V-n con il fattore di carico del punto di lavoro. | acceso |
| `Show` | Apre la finestra dei diagrammi quando si accende; il doppio clic sul componente fa lo stesso. | spento |
| `Glide Trim` | Planata equilibrata da Glide Trim: la polare è interpolata sui punti in trim con massa, superficie, densità e CL max della planata. Senza filo si trova da sola. | **serve** |
| `On Canvas` | Disegna i diagrammi sul canvas, dentro questo componente; spento = solo nella finestra. | acceso |
| `CL - V - AoA` | Mostra il coefficiente di portanza che serve a ogni velocità, ad ali livellate e in virata a 30 e 60 gradi; con Glide Trim l'asse di destra da l'incidenza. | acceso |
| `Flight Condition` | Condizione di volo dal Wind Frame: la velocità del punto di lavoro; in una raffica è quella di volo, prima della raffica. Il fattore di carico è n = q CL / (W/S). Senza filo si trova da sola. | *facoltativo* |
| `Air Motion` | Raffica di Earth Frame, trovata senza filo: il punto di lavoro diventa il primo istante della raffica. Aircraft CL di VSPAERO Span Load va collegato a Operating CL. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `E max` | Efficienza massima. |
| `V E max` | Velocità di efficienza massima in volo librato, m/s. |
| `Min Sink` | Velocità di discesa minima in m/s. |
| `V Min Sink` | Velocità di discesa minima: velocità di volo in m/s. |
| `Stall Speed` | Velocità di stallo a n = 1 in m/s. |
| `Load Factor` | Fattore di carico del punto di lavoro. |
| `Summary` | Punti notevoli con i loro valori. |
| `Load Cases` | Velocità e fattore di carico dei casi di volo della CS 22.333: richiamata a VA e VD, affondata a VG e VD, raffiche a VB e VD. `Wing Loads` li trova senza filo e cerca il più gravoso. |

### Flight Attitudes

**A cosa serve.** Trova assetto e comandi per volare in equilibrio in planata diritta, virata o scivolata e li scrive negli slider alla pressione di `Apply`.

**Quale assetto.** Lo dicono i comandi delle terne, gli stessi che orientano il velivolo: `Beta` di `Wind Frame` e `Roll` di `Earth Frame`.

| Beta | Roll | Assetto cercato |
|---|---|---|
| 0 | 0 | planata diritta |
| 0 | diverso da 0 | virata coordinata con quel rollio |
| diversa da 0 | qualunque | scivolata rettilinea con quella derapata; il rollio lo trova l'equilibrio |

La ricerca non muove niente: l'assetto trovato si legge nelle uscite; il velivolo cambia solo quando `Apply` scrive i valori negli slider.

**Come calcola.** Cerca incidenza, beccheggio, alettone, equilibratore e timone che annullano i momenti, compreso quello d'inerzia in virata e il residuo R + W − m ω × V. In planata e virata resta una piccola forza laterale; in scivolata la annulla il rollio, che diventa un'incognita. Risolve con le derivate di VSPAERO, ricalcola nel punto trovato e ripete finché non si sposta più: di solito bastano da due a quattro calcoli. Le parti di ogni calcolo girano insieme e i risultati restano salvati: riaprendo il file la ricerca li rilegge, se nulla è cambiato. In scivolata le pendenze con l'incidenza e con i comandi si misurano con passi veri, 1 grado di incidenza e 2 di ogni comando: quelle di VSPAERO, fatte con un decimo di grado, con derapata possono avere perfino il segno sbagliato. Se l'equilibrio non c'è, il messaggio dice quale angolo o comando servirebbe. I risultati di VSPAERO oscillano di qualche decimo di grado: se dopo cinque calcoli le stime restano entro 0,3° dalla loro media, vale la media: `Summary` lo dice. La resistenza è quella delle strisce, la stessa di `VSPAERO Span Load` e `VSPAERO Polar`; quella della fusoliera non c'è. `Apply` cerca gli slider **per nome**, senza fili. La fusoliera deve essere la stessa di `VSPAERO Span Load`: altrimenti i due equilibri non coincidono.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Surfaces` | Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail; la PRIMA è l'ala. Servono un Aileron, un Elevator e un Rudder. Le loro deflessioni attuali non contano. | **da collegare** |
| `Flight Condition` | Condizione di volo dal Wind Frame: densità dell'aria, velocità, baricentro e Beta. Beta diversa da zero chiede una scivolata; l'incidenza non conta. | **da collegare** |
| `Mass` | Massa del velivolo in kg. | **da collegare** |
| `Span Strips` | Strisce di VSPAERO lungo ogni semiala: serve lo stesso numero di VSPAERO Span Load, per ritrovare lo stesso equilibrio. | 24 |
| `OpenVSP Folder` | Cartella di OpenVSP, con vspscript.exe e vspaero.exe ([come installarlo](#openvsp-e-xfoil)). | **da collegare** |
| `Work Folder` | Cartella per i file di VSPAERO; vuoto = %TEMP%\\AirCoDe\\VSPAERO. | *facoltativo* |
| `Apply` | Scrive i valori negli slider una volta, quando il pulsante si rilascia: serve un pulsante. Poi le piccole modifiche si fanno a mano sugli slider. | spento |
| `Slider Names` | Facoltativo: i nomi dei sette slider, nell'ordine di Names. Quello che segue una parentesi non conta: Alpha = Alpha [deg]. | *facoltativo* |
| `Airfoil Polars` | Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremità più piccola a quello della corda alla radice. | *facoltativo* |
| `Fuselage` | Facoltativa: uscita Fuselage di Fuselage, la stessa data a VSPAERO Span Load. Il suo momento cambia l'equilibratore e il timone che tengono il velivolo in equilibrio. | *facoltativo* |
| `Earth Frame` | Uscita Frame di Earth Frame: il suo Roll è il rollio della virata da trovare. Senza filo si trova da sola. | **serve** |
| `Air Motion` | Moto dell'aria di Earth Frame, trovato senza filo. Con `Gust` acceso l'assetto è quello del volo prima della raffica: `Apply` aspetta che `Gust` sia spento. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Names` | Nomi degli slider. |
| `Values` | Valori trovati, nell'ordine di Names: in gradi. |
| `Summary` | L'assetto e il suo equilibrio. |
| `Log` | Ogni calcolo di VSPAERO della ricerca. |

---

## Struttura

### Material

**A cosa serve.** Descrive un materiale: densità, moduli elastici, resistenze, colore.

**Come calcola.** Prende i valori pubblicati dalla libreria interna, ognuno con la sua fonte, oppure quelli scritti negli ingressi, che prevalgono. Dove la fonte non dà un valore il campo resta vuoto. Nella libreria ci sono legni, compensato, compositi, acciaio e una schiuma di PVC (`PvcFoamH80`, 80 kg/m³).

Cosa serve a `Shear Flow`:
- solette di I, C e T: `Young Modulus`;
- anime e D-box: `Shear Modulus` (l'anima della T vuole anche `Young Modulus`);
- listelli, tubi e solette del cassone: tutti e due.

I legni massicci della libreria non hanno `Shear Modulus`: in quei casi va scritto a mano.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome del materiale; con Library non serve. | *facoltativo* |
| `Density` | Densità in kg/m3; con Library non serve. Il legno cambia molto da pezzo a pezzo: meglio pesare un campione o leggere una scheda tecnica. | *facoltativo* |
| `Source` | Facoltativo: da dove viene la densità. | *facoltativo* |
| `Library` | Materiale della libreria, con valori medi pubblicati e la loro fonte, vedi Properties; un valore dato in un altro ingresso, collegato o scritto dentro, prevale su quello della libreria: per usare i suoi svuota Name e Density. Custom = dati propri. | Custom |
| `Young Modulus` | Modulo di Young lungo la fibra, in GPa. | *facoltativo* |
| `Shear Modulus` | Modulo di taglio in GPa. | *facoltativo* |
| `Bending Strength` | Resistenza a flessione, modulo di rottura, in MPa. | *facoltativo* |
| `Tensile Strength` | Resistenza a trazione in MPa. | *facoltativo* |
| `Compressive Strength` | Resistenza a compressione in MPa. | *facoltativo* |
| `Shear Strength` | Resistenza a taglio in MPa. | *facoltativo* |
| `Colour` | Facoltativo: colore dei pezzi nel viewport. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Material` | Il materiale, per Spar, Skin e Wood Wing Structure. |
| `Density` | Densità in kg/m3. |
| `Young Modulus` | Modulo di Young in GPa; vuoto se non si conosce. |
| `Shear Modulus` | Modulo di taglio in GPa; vuoto se non si conosce. |
| `Properties` | Tutti i valori con le unità e la fonte. Valori medi per il progetto preliminare, non ammissibili di calcolo. |

### Cockpit

**A cosa serve.** Costruisce il guscio interno dell'abitacolo: la vasca che accoglie i piloti, con sedili, barra, leva dei diruttori e cruscotti. Nel velivolo si incolla alle ordinate e, lungo il bordo della capottina, al guscio esterno.

**Come calcola.** La vasca va dai pedali del primo pilota allo schienale dell'ultimo. In ogni sezione segue la fusoliera, più in dentro di `Clearance`, lo spazio delle ordinate; negli ultimi dieci centimetri in alto si avvicina al guscio esterno. Ogni sedile segue la schiena e le cosce del suo pilota. Se sta più di 4 cm sopra il fondo della vasca, sotto c'è un gradino che lo regge e da cui esce la barra: fa parte di `Seats`, con la sua massa. Se l'attacco dell'ala sta dietro la schiena dell'ultimo pilota, vasca e sedile si fermano davanti alla sua ordinata e continuano solo sopra i longheroni. `Fittings` disegna ciò che il pilota ha intorno: la barra nella mano destra, la leva dei diruttori nella sinistra, il cruscotto del primo pilota su una colonna fra le gambe, quello di chi sta dietro sopra il poggiatesta davanti. Sono solo forme, senza massa: gli strumenti si pesano con `Part Mass`. `Summary` dà lo spazio attorno a testa, spalle e piedi e la distanza dall'attacco dell'ala; un avviso dice chi non ci sta e come spostarlo.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Body` | Fusoliera intera, chiusa, la stessa data a Canopy. | **da collegare** |
| `Canopy Cut` | Curva laterale della capottina, la stessa data a Canopy. | **da collegare** |
| `Pilots` | Uscita Seat di Pilot. Senza fili trova da solo ogni Pilot. | *facoltativo* |
| `Clearance` | Distanza fra la superficie esterna e la vasca, in metri: almeno la larghezza dell'anello delle ordinate. | 0.035 |
| `Thickness` | Spessore di vasca e sedili, in metri. | 0.002 |
| `Material` | Facoltativo: materiale, dal componente Material. Vuoto = tessuto di vetro ed epossidica. | *facoltativo* |
| `Wing Joint` | Facoltativa: uscita Joint di Wing Joint, per fermare la vasca davanti a monconi e ordinate e controllare che non attraversino un pilota. Senza filo si trova da sola. | *facoltativo* |
| `Wheel Supports` | Facoltativa: uscita Supports di Wheels, per aprire il fondo della vasca attorno al vano di una ruota che lo supera e controllare che non attraversi un sedile. Senza filo si trova da sola. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Shell` | La vasca, un solido chiuso. |
| `Seats` | Un sedile per ogni pilota, con il gradino che lo regge quando sta alto sul fondo; solidi chiusi. |
| `Elements` | Massa e baricentro di vasca e sedili. |
| `Summary` | Masse e spazio attorno alla testa e alle spalle di ogni pilota. |
| `Fittings` | Barra e leva dei diruttori nelle mani di ogni pilota, cruscotti, poggiatesta con il tubo di traverso. Seguono i sedili. Solo forme: la loro massa non e contata, si aggiunge con Part Mass. |

### Part Mass

**A cosa serve.** Dà massa e baricentro a ciò che sta a bordo e non ha un componente suo: guscio esterno, strumenti, ruota, batteria, zavorra.

**Come calcola.** Con `Mass` la massa è quella scritta e il baricentro è quello della forma. Senza, la massa è volume × densità del materiale, oppure area × spessore × densità per i gusci. Per un oggetto piccolo bastano un punto e la sua massa.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome del pezzo. | Part |
| `Geometry` | Il pezzo: solidi o mesh chiuse, superfici aperte con Thickness, oppure un punto con Mass. | **da collegare** |
| `Mass` | Massa totale in kg, se si conosce: pesata o da scheda tecnica. Vuota = calcolata da Material. | *facoltativo* |
| `Material` | Serve senza Mass: il materiale, dal componente Material. | *facoltativo* |
| `Thickness` | Spessore in metri, per lastre e gusci disegnati come superfici; 0 = geometria piena. | 0 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Mass` | Massa in kg. |
| `CG` | Baricentro del pezzo. |
| `Element` | Massa e baricentro in un solo dato. |

### Centre of Gravity

**A cosa serve.** Dà massa e baricentro del velivolo intero. Basta metterlo sul canvas: raccoglie senza fili ogni parte che ha una massa.

**Come calcola.** È la media dei baricentri pesata con le masse, r = Σ m r / Σ m. Prima dà il baricentro di ogni parte (ala, struttura della fusoliera, capottina, ogni pilota, ogni `Part Mass`), poi quello complessivo. Una parte che per calcolarsi usa questo stesso baricentro resta fuori: un avviso lo dice.

Se la massa e il baricentro del velivolo vuoto si conoscono, da una pesata o dal manuale, si scrivono in `Empty Mass` ed `Empty CG`: prendono il posto di tutte le parti disegnate; i piloti si sommano a parte.

`Weights` disegna i pesi come frecce, tutte alla stessa scala: quello totale dal baricentro complessivo, quello del velivolo vuoto e quello di ogni pilota. Con gli stessi angoli `Roll` e `Pitch` di `Earth Frame` puntano verso terra anche in virata.

Per vedere come cambia il volo con un pilota solo, `CG` e `Mass` vanno collegati alle terne e ai componenti che li chiedono (`Body Frame`, `Earth Frame`, `Wind Frame`, `Moment Arms`, `Glide Trim`, `VSPAERO Span Load`, `Diagrams`, `Flight Attitudes`). Poi basta spegnere `On Board` di un `Pilot`.

**Attenzione.** Senza la massa a vuoto il risultato vale quanto l'elenco delle masse: finché mancano parti importanti conviene darla.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Elements` | Non serve: le parti si trovano senza fili. Ciò che si collega qui si aggiunge e non si conta mai due volte. | *facoltativo* |
| `Symbol Size` | Diametro della sfera del velivolo intero, in metri. Il volume di ogni sfera è proporzionale alla sua massa: le parti che incidono di più si vedono subito. | 0.12 |
| `Empty Mass` | Facoltativa: massa del velivolo vuoto, pesata o dal manuale, in kg. Con Empty CG prende il posto di tutte le parti disegnate tranne i piloti. Vuoto = somma delle parti. | *facoltativo* |
| `Empty CG` | Facoltativo: baricentro del velivolo vuoto, in metri, assi Rhino: (0, distanza verso coda, altezza). | *facoltativo* |
| `Roll` | Lo stesso angolo di Roll di Earth Frame: con Pitch volge i pesi verso terra quando il velivolo è inclinato. 0 = in verticale nel disegno. | 0 |
| `Pitch` | Lo stesso angolo di Pitch di Earth Frame. | 0 |
| `Weight Length` | Lunghezza disegnata del peso totale, in metri; gli altri sono in proporzione. 0 = niente frecce. | 2 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `CG` | Baricentro del velivolo; per Origin delle terne quando ci sono tutte le parti. |
| `Mass` | Massa totale in kg. |
| `Parts` | Nome di ogni parte. |
| `Part Masses` | Massa di ogni parte in kg. |
| `Part CGs` | Baricentro di ogni parte. |
| `Symbols` | Simboli del baricentro: prima il velivolo, poi le parti, ognuna grande secondo la sua massa. |
| `Labels` | Nome e massa su ogni baricentro. |
| `Summary` | Tabella delle parti e totale. |
| `Weights` | Vettori dei pesi, tutti alla stessa scala: prima quello totale dal baricentro, poi il velivolo vuoto e ogni pilota. |
| `Weight Tips` | Punte delle frecce di Weights; quella del peso totale è una freccia piena intera, per vederla anche dove passa l'asse della terna terra. |
| `CG Aft` | Distanza verso coda del baricentro, in metri: la X di OpenVSP. |

---

## Master dati Excel

### Leggi Parametro

**A cosa serve.** Legge un parametro dal file Excel che raccoglie i dati del progetto, cercandolo per codice.

**Come calcola.** Apre il foglio `02_PARAMETRI`, trova la riga con quel codice e ne restituisce valore, unità, revisione e note.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Workbook Path` | Percorso del file master .xlsx di AirCoDe. | **da collegare** |
| `Parameter Code` | Codice del parametro da leggere, ad esempio PRJ.SCALA. | **da collegare** |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Code` | Codice stabile del parametro. |
| `Description` | Descrizione leggibile del parametro. |
| `Value Text` | Valore come testo letto dal workbook. |
| `Value Number` | Valore numerico, se il valore letto e convertibile. |
| `Formula` | Formula Excel presente nella cella Valore, se disponibile. |
| `Unit` | Unità di misura del parametro. |
| `Type` | Tipo del parametro, ad esempio Input o Derivato. |
| `Revision` | Revisione del master dati associata al parametro. |
| `Used By` | Fogli o moduli che usano il parametro. |
| `Notes` | Note del parametro. |

### Scrivi Parametro

**A cosa serve.** Scrive un valore nel file Excel, con fonte, affidabilità e revisione.

**Come calcola.** Converte il valore dall'unità scritta in `Model Unit` a quella del parametro. L'unità predefinita è mm e **non** viene letta dal documento Rhino.

Con `Write` spento mostra soltanto cosa scriverebbe. Acceso, scrive a ogni ricalcolo e sostituisce anche un'eventuale formula. Il codice deve già esistere nel foglio e il file va chiuso in Excel.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Workbook Path` | Percorso del file master .xlsx di AirCoDe. | **da collegare** |
| `Parameter Code` | Codice del parametro da scrivere, ad esempio WNG.GEO.DIHEDRAL. | **da collegare** |
| `Value` | Valore da scrivere, espresso nelle unità del modello Rhino. | **da collegare** |
| `Model Unit` | Unità del modello Rhino per questo valore: mm, cm, m, deg o rad. | mm |
| `Source Code` | Codice della fonte del valore, come indicato nel foglio 12_FONTI. | SRC.RILIEVO.RHINO |
| `Reliability` | Affidabilità: A documento ufficiale, B disegno di terzi, C ricavato dal modello. | C |
| `Revision` | Revisione da annotare accanto al valore. Vuoto per non toccare la cella. | *facoltativo* |
| `Note` | Nota che spiega come è stato ricavato il valore. Vuoto per non toccare la cella. | *facoltativo* |
| `Write` | Falso mostra solo l'anteprima. Vero scrive davvero nel master. | spento |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Log` | Descrizione dell'operazione, riga per riga. |
| `Previous Value` | Valore presente nel master prima della scrittura. |
| `Written` | Vero se il master è stato effettivamente modificato. |

---

## Limiti da ricordare

AirCoDe serve al **progetto preliminare**. Leggendo un risultato va tenuto presente che:

- **Stallo.** VSPAERO non lo vede: ad alta incidenza la portanza è troppo alta e la resistenza troppo bassa. Con le polari XFOIL collegate, `Summary` dice quante strisce sono oltre lo stallo del profilo: non compare un avviso, va letto.
- **Superfici a contatto.** Due superfici che si toccano appena danno a VSPAERO un modello non pulito. Il picco locale viene tolto, ma forze e momenti affidabili si hanno solo se le superfici si attraversano o sono staccate.
- **Raffica.** Tutto il velivolo la incontra nello stesso istante e la portanza la segue subito. Nella realtà la raffica cresce in qualche metro, l'ala la sente prima della coda e il carico è più piccolo.
- **Manovre non stazionarie.** Looping, tonneau, vite: le velocità di rotazione p, q, r si ricavano solo per la virata coordinata, le altre non sono ancora trattate.
- **Profilo liscio.** Le polari di XFOIL valgono per una superficie pulita con transizione naturale. Insetti, fessure e pelle ruvida aggiungono resistenza. Anche dove una superficie mobile è deflessa si usa la polare del profilo pulito, allo stesso cl.
- **Fusoliera.** VSPAERO non la calcola. Se la fusoliera c'è, AirCoDe ne aggiunge il momento con una formula, come se fosse isolata nella corrente: non conta la corrente deviata dall'ala, né la sua piccola portanza. La sua resistenza è solo in `VSPAERO Polar`. Senza fusoliera, il margine statico risulta più grande del vero.
- **Materiali.** I valori della libreria sono medi o caratteristici, non ammissibili di progetto.
- **Baricentro.** `Centre of Gravity` conta solo ciò che nella definizione ha una massa. Il guscio esterno, gli strumenti e la ruota vanno aggiunti con `Part Mass`.
- **Volo con motore.** Non è trattato: l'equilibrio è quello del volo librato.
