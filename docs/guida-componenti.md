# Guida ai componenti di AirCoDe

Versione 2.0.69, per Grasshopper 2 su Rhino 9. Per ogni componente: a cosa serve, come calcola, quali ingressi e quali uscite ha.

I nomi di componenti, ingressi e uscite sono in inglese, come li vedi sul canvas; solo `Leggi Parametro` e `Scrivi Parametro` hanno il nome in italiano. In fondo c'è [l'elenco dei limiti](#limiti-da-ricordare) da tenere presenti quando leggi i risultati.

## Come si usano insieme

Il percorso tipico, dal profilo alla struttura:

1. **Profili.** `Airfoil From File` legge i profili e li ricostruisce come curve lisce.
2. **Superfici.** `Wing Definition`, `Horizontal Tail` e `Vertical Tail` raccolgono le misure; `Control Surface` aggiunge alettoni, flap, equilibratore e timone; `Wing` disegna.
3. **Fusoliera.** `Fuselage Shape` la disegna da tre linee, `Fuselage` la prepara per l'analisi, `Canopy` ricava il vetro, `Karman Fairing` raccorda le superfici.
4. **Condizione di volo.** `Wind Frame` fissa baricentro, incidenza, derapata e velocità. `Body Frame` ed `Earth Frame` danno gli assi corpo e l'assetto rispetto al suolo.
5. **Aerodinamica.** `VSPAERO Span Load` analizza **un** assetto, `VSPAERO Polar` tante incidenze e deflessioni. `Airfoil Polar` aggiunge la resistenza di profilo di XFOIL.
6. **Meccanica del volo.** `Glide Trim` trova le planate in equilibrio, `Diagrams` disegna polare, odografa e V-n, `Flight Attitudes` trova i comandi per planata, virata e scivolata.
7. **Struttura.** `Material`, `Spar` e `Skin` descrivono i pezzi, `Wood Wing Structure` e `Wood Fuselage Structure` li costruiscono, `Wing Loads` calcola i carichi e `Shear Flow` le tensioni.
8. **Consegna.** `Bake Aircraft` porta tutto in Rhino, ogni parte sul suo livello.

## Convenzioni

| Cosa | Regola |
|---|---|
| Numeri | Gli ingressi numerici di lunghezza sono in **metri**, qualunque sia l'unità del documento Rhino. Fanno eccezione `Centre Slot Width` di `Control Surface`, in mm, e `Value` di `Scrivi Parametro`, nell'unità scritta in `Model Unit` |
| Punti, curve, superfici | Sono nelle unità del documento, baricentro compreso. Fa eccezione `Root LE Position`, sempre in metri |
| Assi di Rhino | Lunghezza del velivolo lungo **Y**, con il naso a Y minima; Z in alto; semiala destra verso X negativa |
| Assi di OpenVSP | X verso coda, Y verso l'ala destra, Z in alto. I punti disegnati sono negli assi di Rhino; le coordinate date come **numeri**, compreso il baricentro dei pezzi della struttura, sono in metri negli assi OpenVSP |
| Deflessioni | Positive con il bordo d'uscita **in basso** (alettone: quello destro) |
| Momenti | Rollio positivo con l'ala destra in basso, beccheggio positivo cabrante, imbardata positiva con il muso a destra |
| Angolo di discesa γ | Positivo in **discesa** in `Glide Trim` e `Diagrams`, come negli appunti. Nei `Summary` di `VSPAERO Span Load` e `Flight Attitudes` la rampa è invece positiva in salita |
| Run | I componenti che lanciano OpenVSP, VSPAERO o XFOIL partono solo con `Run` acceso. Se nulla è cambiato riusano il risultato già calcolato, tranne `OpenVSP Wing Export`, che riscrive il modello a ogni ricalcolo: lì usa un pulsante |
| Label Size | Dove c'è, è l'altezza delle etichette a schermo |

OpenVSP e XFOIL si installano a parte: ai componenti serve la loro cartella.

## Elenco dei componenti

| Sezione | Componenti |
|---|---|
| [Assi e assetto](#assi-e-assetto) | [Wind Frame](#wind-frame), [Body Frame](#body-frame), [Earth Frame](#earth-frame) |
| [Geometria](#geometria) | [Airfoil From File](#airfoil-from-file), [Wing Definition](#wing-definition), [Horizontal Tail](#horizontal-tail), [Vertical Tail](#vertical-tail), [Control Surface](#control-surface), [Wing](#wing), [Fuselage Shape](#fuselage-shape), [Fuselage](#fuselage), [Canopy](#canopy), [Karman Fairing](#karman-fairing) |
| [Disposizione e consegna](#disposizione-e-consegna) | [Moment Arms](#moment-arms), [Move Group](#move-group), [Bake Aircraft](#bake-aircraft) |
| [OpenVSP e VSPAERO](#openvsp-e-vspaero) | [OpenVSP Wing Export](#openvsp-wing-export), [OpenVSP Wing Import](#openvsp-wing-import), [VSPAERO Span Load](#vspaero-span-load), [VSPAERO Polar](#vspaero-polar) |
| [Meccanica del volo](#meccanica-del-volo) | [Airfoil Polar](#airfoil-polar), [Glide Trim](#glide-trim), [Diagrams](#diagrams), [Flight Attitudes](#flight-attitudes) |
| [Struttura](#struttura) | [Material](#material), [Spar](#spar), [Skin](#skin), [Wood Wing Structure](#wood-wing-structure), [Wood Fuselage Structure](#wood-fuselage-structure), [Wing Loads](#wing-loads), [Shear Flow](#shear-flow) |
| [Master dati Excel](#master-dati-excel) | [Leggi Parametro](#leggi-parametro), [Scrivi Parametro](#scrivi-parametro) |

Nelle tabelle, la colonna *Predefinito* dice il valore già presente nell'ingresso. **Da collegare** vuol dire che senza quel dato il componente non parte; *facoltativo* che ne fa a meno.

---

## Assi e assetto

Le tre terne di riferimento della meccanica del volo. Hanno tutte l'origine nel baricentro.

### Wind Frame

**A cosa serve.** È il punto di partenza delle analisi: raccoglie baricentro, incidenza α, derapata β, velocità e densità dell'aria nella *Flight Condition*, che usano `Body Frame`, `Earth Frame`, i due componenti VSPAERO e `Flight Attitudes`. `Glide Trim` e `Diagrams` non la leggono: lì quota o densità vanno date di nuovo.

**Come calcola.** La terna vento ha l'asse X lungo la velocità. In assi corpo la velocità è u = V cos α cos β, v = V sin β, w = V sin α cos β. La pressione dinamica è q = ½ ρ V². Se dai la quota, densità, viscosità e velocità del suono vengono dall'atmosfera ISA.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Origin` | Origine della terna, di solito il baricentro; senza, l'origine di Rhino. | origine |
| `Scale` | Scala in metri, disegnata nelle unità del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, così le terne nella stessa origine non si sovrappongono. Collega la Chord del profilo per usare la corda; se vuoto, 1 m. | *facoltativo* |
| `Arrow Size` | Lunghezza delle punte delle frecce, i coni, in metri, per esempio metà della corda di radice; il raggio del cono è un terzo. Se vuoto, il 15% della lunghezza dell'asse. | *facoltativo* |
| `AoA` | Incidenza, come AoA in VSPAERO; positiva con il vento relativo da sotto il muso. | 0° |
| `Beta` | Derapata, come Beta in VSPAERO; positiva con il vento relativo da destra. | 0° |
| `Vinf` | Velocità della corrente in m/s, come Vinf in VSPAERO. Facoltativo: senza, niente velocità, q e Mach. | *facoltativo* |
| `Rho` | Densità dell'aria in kg/m3, come Rho in VSPAERO; se vuoto, dalla quota Altitude, ISA, oppure 1.225, ISA al livello del mare. Se data, prevale sulla quota. | *facoltativo* |
| `Altitude` | Quota ISA facoltativa in metri, 0 - 11000: densità, velocità del suono e viscosità dall'ISA, così Mach e Reynolds passati a VSPAERO sono quelli della quota. Vuoto = livello del mare. | *facoltativo* |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |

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
| `Angle Diagram` | V e le sue componenti negli assi corpo u, w, v, con gli archi di incidenza, nel piano di simmetria, e di derapata. |
| `Angle Planes` | Triangoli semitrasparenti: piano dell'incidenza, X corpo e proiezione di V, e piano della derapata, proiezione e V. |
| `Angle Labels` | Etichette V, u, v, w, incidenza e derapata. |
| `Flight Condition` | Incidenza, derapata, Vinf, Rho, velocità del suono e viscosità, cioè Mach e Reynolds, in un solo dato, per le analisi; l'origine della terna, il baricentro, è il polo dei momenti. Serve Vinf. |

### Body Frame

**A cosa serve.** Disegna gli assi corpo (X verso il muso, Y a destra, Z in basso) e il simbolo del baricentro. I momenti di rollio, beccheggio e imbardata si leggono attorno a questi assi.

**Come calcola.** Orienta la terna con il datum del velivolo, più `Datum Angle` se il datum non è orizzontale. Con `Flight Condition` collegata prende il baricentro da lì, così le terne non si separano.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Origin` | Origine della terna, di solito il baricentro; senza, l'origine di Rhino. | origine |
| `Scale` | Scala in metri, disegnata nelle unità del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, così le terne nella stessa origine non si sovrappongono. Collega la Chord del profilo per usare la corda; se vuoto, 1 m. | *facoltativo* |
| `Arrow Size` | Lunghezza delle punte delle frecce, i coni, in metri, per esempio metà della corda di radice; il raggio del cono è un terzo. Se vuoto, il 15% della lunghezza dell'asse. | *facoltativo* |
| `Datum Angle` | Inclinazione del datum della fusoliera, X corpo, rispetto all'asse Y di Rhino nel piano di simmetria, positiva a muso in su; 0 = datum parallelo a Y di Rhino. | 0° |
| `Flight Condition` | Facoltativa: Flight Condition del Wind Frame. La terna ne prende l'origine, il baricentro, che così si inserisce una volta sola; Origin allora non si usa. | *facoltativo* |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Frame` | La terna come piano nell'origine. |
| `Axes` | Assi X, Y, Z. |
| `Arrow Heads` | Punte delle frecce, coni, di X, Y, Z. |
| `Axis Labels` | Nome dell'asse e della terna sulla punta, per esempio "X Body". |
| `CG Symbol` | Simbolo del baricentro, il cerchio in quattro quarti bianchi e neri, nell'origine della terna; di lato, di fronte o dall'alto è sempre lo stesso. Il diametro è Arrow Size. |

### Earth Frame

**A cosa serve.** Dà l'assetto rispetto al suolo: rollio φ, beccheggio θ, prua ψ. La sua verticale è la direzione del peso, e con il rollio decide se il volo è una virata. Disegna anche la traiettoria.

**Come calcola.** Usa gli angoli di Eulero nell'ordine 3-2-1. Con derapata nulla e rollio diverso da zero la virata è coordinata: da r u − p w = g sin φ cos θ si ricava la velocità angolare Ω, e da questa p, q, r e il raggio. La traiettoria è una retta in volo rettilineo e un'elica ad asse verticale in virata.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Origin` | Origine della terna, di solito il baricentro; senza, l'origine di Rhino. | origine |
| `Scale` | Scala in metri, disegnata nelle unità del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, così le terne nella stessa origine non si sovrappongono. Collega la Chord del profilo per usare la corda; se vuoto, 1 m. | *facoltativo* |
| `Arrow Size` | Lunghezza delle punte delle frecce, i coni, in metri, per esempio metà della corda di radice; il raggio del cono è un terzo. Se vuoto, il 15% della lunghezza dell'asse. | *facoltativo* |
| `Roll` | Rollio, positivo ala destra in basso. | 0° |
| `Pitch` | Beccheggio, positivo muso in alto. | 0° |
| `Yaw` | Imbardata, positiva muso a destra. | 0° |
| `Flight Condition` | Facoltativa: Flight Condition del Wind Frame. La terna ne prende l'origine, il baricentro, che così si inserisce una volta sola; Origin allora non si usa. | *facoltativo* |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |
| `Trajectory Time` | Secondi di volo disegnati davanti e dietro al velivolo, in scala vera; serve Flight Condition. 0 = nessuna traiettoria. | 2 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Frame` | La terna come piano nell'origine. |
| `Axes` | Assi X, Y, Z. |
| `Arrow Heads` | Punte delle frecce, coni, di X, Y, Z. |
| `Axis Labels` | Nome dell'asse e della terna sulla punta, per esempio "X Body". |
| `Euler Lines` | Assi intermedi e assi corpo tratteggiati e archi degli angoli: psi arancio, theta blu, phi verde. |
| `Euler Sectors` | Settori angolari semitrasparenti di psi, theta e phi. |
| `Euler Labels` | Etichette degli assi intermedi e degli angoli. |
| `Trajectory` | Traiettoria tratteggiata del baricentro con assetto e velocità costanti, in aria ferma: una retta, o un'elica in virata, cioè con rollio e senza derapata. Stesso colore di Body Frame. |

---

## Geometria

### Airfoil From File

**A cosa serve.** Trasforma i punti di un file `.dat` in una curva liscia, adatta a costruire superfici, e dice quanto si scosta dall'originale.

**Come calcola.** Divide il profilo in dorso e ventre, toglie i punti vicini al bordo d'entrata (al bordo d'uscita solo con `TE Points Removed`), approssima ogni ramo con una cubica ai minimi quadrati e ricostruisce il naso con una sola curva di Bézier, a curvatura continua con i due rami. Misura poi lo scostamento in percento di corda.

Il bordo d'uscita si chiude solo se scegli `TE Close`: con None resta com'è nel file. `Karman Fairing` ha bisogno di un bordo chiuso.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Folder Path` | Cartella che contiene i file dei profili. | **da collegare** |
| `Airfoil` | Profilo da costruire, come indice nella cartella: doppio clic sul componente, oppure tasto destro > Airfoil Settings, per sceglierlo per nome e regolare tutti i parametri; oppure collega un indice. | 0 |
| `Chord` | Lunghezza della corda in metri, dal bordo d'entrata al bordo d'uscita; disegnata nelle unità del documento Rhino. | 1 |
| `Incidence` | Angolo di incidenza della sezione; positivo cabra, il bordo d'entrata sale. | 0° |
| `Incidence Loc` | Centro di rotazione dell'incidenza, in frazione di corda. | 0.25 |
| `LE Points Removed` | Punti del file tolti vicino al bordo d'entrata su ogni lato, sostituiti dal raccordo G3. 0 = automatico. | 0 |
| `LE Blend Bulge Upper` | Bulge della metà estradosso del naso, lato ramo: lunghezza della maniglia in multipli della distanza dal LE. 0 = automatico, il più vicino ai punti del file; un valore che darebbe un naso con flesso o spigolo viene sostituito dall'automatico. | 0 |
| `LE Blend Bulge Lower` | Bulge della metà intradosso del naso, lato ramo: lunghezza della maniglia in multipli della distanza dal LE. 0 = automatico, il più vicino ai punti del file; un valore che darebbe un naso con flesso o spigolo viene sostituito dall'automatico. | 0 |
| `TE Points Removed` | Punti del file tolti subito prima del bordo d'uscita su ogni lato; il punto del bordo d'uscita resta sempre, così ogni profilo finisce a x = corda. | 0 |
| `TE Close` | Come si chiude il bordo d'uscita. | None |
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
| `Airfoil` | Il profilo per una sezione d'ala: file, curva ricostruita e corda su un solo filo. Collegalo a Root Airfoil o Tip Airfoil di Wing Definition. |

### Wing Definition

**A cosa serve.** Raccoglie le misure dell'ala, tratto per tratto, con le stesse grandezze di OpenVSP. Non disegna: la sua uscita va a `Wing`, VSPAERO, struttura e carichi.

**Come calcola.** Ogni tratto va da una sezione alla successiva con apertura, corda, freccia, diedro e svergolamento. Per aggiungere tratti puoi dare più valori negli ingressi a lista, oppure collegare un'altra definizione a `Inboard Segment`.

La **punta morbida** (`Tip Blend`) curva l'ultimo tratto. Ogni bordo segue la parabola f(s) = f₀ + t s + (f₁ − f₀ − t) s². Con `LE Softness` o `TE Softness` a 1 il bordo parte tangente al tratto prima; a 0 resta dritto fino all'estremità.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della superficie, come il componente OpenVSP. | Wing |
| `Root Chord` | Corda della sezione di radice, in metri. | 1 |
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
| `Inboard Segment` | Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremità (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremità, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export usa l'uscita del tratto più esterno. | *facoltativo* |
| `Control Surfaces` | Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto più esterno; quelle dell'Inboard Segment restano. | *facoltativo* |
| `Tip Blend` | Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto, senza spigolo, e curva fino alla sezione d'estremità data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta è più tonda. | 0 |
| `LE Softness` | Con Tip Blend: quanto è morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremità, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega più decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi. | 1 |
| `TE Softness` | Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremità, 1 = parte tangente al tratto prima. | 1 |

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
| `Root Chord` | Corda della sezione di radice, in metri. | 1 |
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
| `Inboard Segment` | Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremità (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremità, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export usa l'uscita del tratto più esterno. | *facoltativo* |
| `Control Surfaces` | Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto più esterno; quelle dell'Inboard Segment restano. | *facoltativo* |
| `Tip Blend` | Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto, senza spigolo, e curva fino alla sezione d'estremità data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta è più tonda. | 0 |
| `LE Softness` | Con Tip Blend: quanto è morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremità, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega più decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi. | 1 |
| `TE Softness` | Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremità, 1 = parte tangente al tratto prima. | 1 |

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

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della superficie, come il componente OpenVSP. | Vertical Tail |
| `Root Chord` | Corda della sezione di radice, in metri. | 1 |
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
| `Inboard Segment` | Facoltativo: la Wing Definition del tratto accanto, verso la radice. Questo tratto parte dalla sua sezione d'estremità (stessa corda, twist e profilo) e aggiunge la propria sezione d'estremità, libera; anche posizione, calettamento, simmetria e Twist Location vengono da lei. Vuoto per il tratto di radice. Per Wing e OpenVSP Export usa l'uscita del tratto più esterno. | *facoltativo* |
| `Control Surfaces` | Facoltativo: superfici mobili (uscita di Control Surface) su quest'ala. Le posizioni sono frazioni dell'intera semiapertura: collegale al tratto più esterno; quelle dell'Inboard Segment restano. | *facoltativo* |
| `Tip Blend` | Raccorda in modo morbido l'ultimo tratto, la punta, con quello prima: la superficie parte tangente a quel tratto, senza spigolo, e curva fino alla sezione d'estremità data. Il numero dice in quanti pezzi corti la vedono VSPAERO e la struttura: 0 = punta dritta con lo spigolo, 6 di solito basta. Servono almeno due tratti; con una Tip Chord piccola la punta è più tonda. | 0 |
| `LE Softness` | Con Tip Blend: quanto è morbida la curva del bordo d'entrata in punta. 0 = retta fino alla sezione d'estremità, con lo spigolo dove comincia la punta; 1 = parte tangente al tratto prima, senza spigolo; valori intermedi per una piega più decisa. In pianta: un cambio di diedro piega comunque tutti e due i bordi. | 1 |
| `TE Softness` | Lo stesso per il bordo d'uscita, da solo: 0 = retta fino alla sezione d'estremità, 1 = parte tangente al tratto prima. | 1 |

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

**Come calcola.** Posizione e larghezza sono in percento della semiapertura, la cerniera in percento della corda. `Wing` taglia il solido dell'ala lungo la cerniera, dà alla parte mobile un naso a tronco di cono e la ruota. VSPAERO invece non cambia forma: ruota la zona dietro la linea di cerniera.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome unico sull'ala: diventa il sub-surface di OpenVSP e il gruppo di comando di VSPAERO. | Aileron |
| `Type` | Aileron: le due semiali in opposizione. Flap ed Elevator: insieme. Rudder: superficie singola sulla deriva. | Aileron |
| `Start` | Bordo interno in % della semiapertura, misurato lungo la superficie dal piano di simmetria (0) all'estremità (100). | 60 |
| `Width` | Larghezza in apertura in % della semiapertura. Start + Width non oltre 100. | 35 |
| `Hinge Start` | Cerniera al bordo interno, in % della corda locale dal bordo d'entrata: 75 vuol dire che si muove l'ultimo 25%. | 75 |
| `Hinge End` | Facoltativo: cerniera al bordo esterno, in % della corda locale dal bordo d'entrata. Se vuoto, uguale a Hinge Start. | *facoltativo* |
| `Hinge Radius` | Raggio minimo del naso attorno alla cerniera, in % della corda locale. Il naso è sempre spesso almeno quanto il profilo in quel punto: un valore più piccolo si allarga fino a metà dello spessore locale. Naso convesso sulla parte mobile, incavo sulla fissa. 0 = taglio netto. Solo geometria: OpenVSP non cambia la forma. | 1.5 |
| `Deflection` | Deflessione, positiva con il bordo d'uscita in basso. Per l'alettone vale il destro; il sinistro si muove al contrario. Per il timone su Vertical Tail, positiva porta il muso a destra. | 0° |
| `Centre Slot Depth` | Solo per Elevator o Flap che partono dal piano di simmetria: le due metà si muovono insieme e sono un pezzo solo, unite vicino alla cerniera. Profondità della fessura fra le due, dal bordo d'uscita verso la cerniera, in % della corda mobile: 0 = nessuna fessura, 100 = fino alla cerniera. Solo geometria. | 50 |
| `Centre Slot Width` | Larghezza totale della fessura al centro, in mm. 0 = nessuna fessura. | 5 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Control Surface` | La superficie mobile, per l'ingresso Control Surfaces della definizione. |

### Wing

**A cosa serve.** Disegna la superficie: profili al loro posto, superfici fisse e mobili, bordi, corda media, e dà le grandezze di pianta.

**Come calcola.** Colloca e scala ogni profilo sulla sua sezione, poi unisce le sezioni con superfici rigate, curve solo sulla punta raccordata. Corda e incidenza date in `Airfoil From File` qui non contano: valgono quelle di `Wing Definition`. La corda media aerodinamica è MAC = (1/S) ∫ c² dy e il fuoco è stimato al 25% della MAC (Raymer 4.3).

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

### Fuselage Shape

**A cosa serve.** Disegna la fusoliera da tre curve: linea superiore, linea inferiore e fianco.

**Come calcola.** Ogni sezione è fatta di due mezze superellissi, |x/a|ⁿ + |z/h|ⁿ = 1, sopra e sotto la linea di larghezza massima. Con `Fullness` n = 2 sono ellissi; valori più grandi danno una sezione più squadrata.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Top` | Linea superiore della fusoliera in vista laterale, capottina compresa, dal naso alla coda; la lunghezza va lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Bottom` | Linea inferiore in vista laterale. Dove incontra Top la fusoliera finisce a punta, altrimenti con una faccia piana. | **da collegare** |
| `Side` | Un fianco in pianta: la sua distanza dal piano di simmetria, X = 0, e la metà larghezza. | **da collegare** |
| `Widest Line` | Facoltativa, in vista laterale: altezza del punto più largo di ogni sezione. Vuota = a metà fra Top e Bottom. | *facoltativo* |
| `Section Count` | Numero di sezioni per cui passa la superficie, più fitte a naso e coda. Poche = più liscia, tante = più aderente alle curve. Almeno 5. | 15 |
| `Fullness` | Forma delle sezioni: 2 = ellisse, di più = più squadrata, fino a 5. | 2 |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Body` | Superficie della fusoliera, un solido chiuso, per Fuselage, Canopy, Wood Fuselage Structure e Karman Fairing. |

### Fuselage

**A cosa serve.** Trasforma una superficie, o delle curve di sezione, nella fusoliera che OpenVSP può leggere.

**Come calcola.** Taglia la superficie con piani normali alla lunghezza, più fitti a naso e coda, e campiona ogni sezione. Dà anche lunghezza, larghezza, altezza e snellezza.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome della fusoliera, come il nome del Geom OpenVSP; diverso da quelli delle superfici. | Fuselage |
| `Body` | Superficie della fusoliera come Brep, chiusa o aperta: una SubD va prima convertita con Grasshopper. La lunghezza va lungo l'asse Y di Rhino, naso a Y minima. Body oppure Sections, non entrambi. | *facoltativo* |
| `Sections` | Curve di sezione: piane, chiuse, normali all'asse Y di Rhino, almeno tre; naso alla prima e coda all'ultima, estremità piatte. Body oppure Sections, non entrambi. | *facoltativo* |
| `Stations` | Numero di stazioni tagliate da Body, naso e coda compresi, più fitte agli estremi, spaziatura a coseno. Almeno 3. | 25 |
| `Points per Section` | Punti campionati su ogni sezione, a passo costante lungo la curva. Almeno 8. | 40 |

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

**Come calcola.** Proietta la curva sul piano di simmetria e taglia la fusoliera da parte a parte. Se la curva è aperta è vetro ciò che sta sopra, se è chiusa ciò che sta dentro. La stessa curva, collegata a `Canopy Cut` di `Wood Fuselage Structure`, apre le ordinate.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Body` | Superficie della fusoliera intera come Brep, la stessa di Fuselage: lunghezza lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Cut Curve` | Il taglio della capottina disegnato in vista laterale, sulla fusoliera dove si trova. Curva aperta: è vetro tutto ciò che le sta sopra, fra i suoi estremi. Curva chiusa: è vetro ciò che sta dentro. Taglia da parte a parte, uguale sui due fianchi. | **da collegare** |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Glass` | Vetro della capottina, trasparente nell'anteprima. |
| `Fuselage` | Fusoliera senza il vetro, aperta all'abitacolo. Solo per il disegno: a Fuselage e Wood Fuselage Structure va Body intera. |
| `Edge` | Bordo fra vetro e fusoliera, per il telaio della capottina. |
| `Glass Area` | Area del vetro in m2. |

### Karman Fairing

**A cosa serve.** Costruisce il raccordo morbido fra un'ala, o un piano di coda, e la fusoliera.

**Come calcola.**
1. Trova la linea in cui l'ala entra nel corpo.
2. Sull'ala si sposta in fuori di `Radius` e prende lì il profilo.
3. Sul corpo cammina di `Radius` tutto attorno, e di `Tail Length` dietro il bordo d'uscita.
4. Unisce i due contorni con curve di Bézier cubiche, tangenti all'ala e al corpo.
5. Taglia le parti coperte e unisce i pezzi.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing` | Superfici dell'ala, del piano orizzontale o della deriva: uscita Surface di Wing. La radice deve stare dentro il corpo. Una superficie mobile non deve arrivare alla radice: in quel caso usa una Wing senza Control Surfaces. | **da collegare** |
| `Body` | Superficie del corpo in cui entra l'ala: la fusoliera, o la deriva per uno stabilizzatore montato su di lei. Un Brep: una SubD va prima convertita con Grasshopper. Lunghezza lungo l'asse Y di Rhino, naso a Y minima. | **da collegare** |
| `Radius` | Facoltativo: ampiezza del raccordo attorno all'ala, in metri. Se vuoto, il 10% della corda alla giunzione. | *facoltativo* |
| `Tail Length` | Facoltativo: lunghezza del raccordo dietro il bordo d'uscita, in metri. Se vuoto, 2,5 volte Radius, meno dove il corpo finisce. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Fairings` | I raccordi, uno per giunzione. |
| `Joined` | Ala, raccordi e corpo tagliati e uniti in un solo Brep. |
| `Junctions` | Linee in cui l'ala incontra il corpo, prima del raccordo. |
| `Edges` | Bordi di ogni raccordo: sull'ala, poi sul corpo. |
| `Log` | Raggio, coda e scarto massimo di ogni raccordo. |

---

## Disposizione e consegna

### Moment Arms

**A cosa serve.** Quota le distanze di ala e piani di coda dal baricentro e calcola i volumi di coda.

**Come calcola.** Ogni braccio arriva al quarto della MAC della superficie. I volumi di coda sono c_HT = L_HT S_HT / (c_W S_W) e c_VT = L_VT S_VT / (b_W S_W) (Raymer 6.28 e 6.29), con L misurato sempre dal fuoco dell'ala. Senza baricentro il riferimento è il fuoco dell'ala.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing` | Uscita di Wing Definition dell'ala. | **da collegare** |
| `Horizontal Tail` | Facoltativo: uscita di Horizontal Tail. | *facoltativo* |
| `Vertical Tail` | Facoltativo: uscita di Vertical Tail. | *facoltativo* |
| `Centre of Gravity` | Facoltativo: baricentro, punto del documento Rhino, lo stesso dell'Origin del Wind Frame. Se vuoto, il riferimento è il centro aerodinamico dell'ala, quarto della MAC. | *facoltativo* |
| `Dimension Offset [m]` | Distanza in metri fra i punti misurati e le linee di quota; le frecce sono circa un terzo. | 0.3 |
| `Arrow Size` | Facoltativo: lunghezza delle punte delle frecce, i coni, in metri, come Arrow Size delle terne; il raggio è un terzo. Se vuoto, un decimo della corda di radice dell'ala. Su una quota corta le frecce si accorciano per non sovrapporsi. | *facoltativo* |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |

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

**Come calcola.** È una traslazione con le stesse quote X e Z di OpenVSP, in metri. Se colleghi la terna corpo, il gruppo ne segue anche l'orientamento.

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

**A cosa serve.** Porta tutto il velivolo in Rhino, ogni parte sul suo livello: fusoliera, ali, stabilizzatore, deriva, ruote, con superfici e struttura fisse e mobili separate.

**Come calcola.** Non calcola niente: crea i livelli e vi mette i pezzi. I pezzi della struttura che ruotano con una superficie mobile vanno da soli sul livello delle mobili. `Log` dice quanti oggetti ci sono per livello e quanti non sono solidi chiusi.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Fuselage` | Facoltativo. Corpo della fusoliera. | *facoltativo* |
| `Fuselage Structure` | Facoltativo. Ordinate da Wood Fuselage Structure. | *facoltativo* |
| `Wing Surfaces` | Facoltativo. Superfici fisse, ala: uscita Surfaces di Wing; anche i raccordi. | *facoltativo* |
| `Wing Control Surfaces` | Facoltativo. Superfici mobili, ala: uscita Control Surfaces di Wing. | *facoltativo* |
| `Wing Structure` | Facoltativo. Ribs, Spars e Skins di Wood Wing Structure, ala, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili. | *facoltativo* |
| `Tail Surfaces` | Facoltativo. Superfici fisse, stabilizzatore: uscita Surfaces di Wing; anche i raccordi. | *facoltativo* |
| `Tail Control Surfaces` | Facoltativo. Superfici mobili, stabilizzatore: uscita Control Surfaces di Wing. | *facoltativo* |
| `Tail Structure` | Facoltativo. Ribs, Spars e Skins di Wood Wing Structure, stabilizzatore, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili. | *facoltativo* |
| `Fin Surfaces` | Facoltativo. Superfici fisse, deriva: uscita Surfaces di Wing; anche i raccordi. | *facoltativo* |
| `Fin Control Surfaces` | Facoltativo. Superfici mobili, deriva: uscita Control Surfaces di Wing. | *facoltativo* |
| `Fin Structure` | Facoltativo. Ribs, Spars e Skins di Wood Wing Structure, deriva, tutti insieme: i pezzi che ruotano con una superficie mobile vanno da soli sul livello delle mobili. | *facoltativo* |
| `Wheels` | Facoltativo. Ruote, qualsiasi geometria. | *facoltativo* |
| `Root Layer` | Nome del livello principale. | Velivolo |
| `Bake` | Fa il bake una volta, ogni volta che passa da falso a vero: usa un pulsante. Sostituisce ciò che questo componente ha portato prima sotto Root Layer; quello che hai disegnato tu, o spostato su un altro livello, resta. Un Ctrl+Z in Rhino lo annulla. | spento |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Log` | Oggetti per ogni livello, e quanti non sono solidi chiusi. |

---

## OpenVSP e VSPAERO

VSPAERO è un solutore potenziale (reticolo di vortici): calcola bene portanza e resistenza indotta, ma non vede lo stallo.

### OpenVSP Wing Export

**A cosa serve.** Passa l'ala a OpenVSP e, se vuoi, salva il modello `.vsp3`.

**Come calcola.** Scrive sempre uno script di testo con le stesse grandezze della definizione. OpenVSP parte solo con `Run` acceso.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing Definition` | Dati dell'ala da Wing Definition. | **da collegare** |
| `Script File` | Percorso del file .vspscript da scrivere. | **da collegare** |
| `VSP3 File` | Percorso del modello .vsp3 che lo script salva; vuoto = stesso nome dello script. | *facoltativo* |
| `OpenVSP Folder` | Cartella di installazione di OpenVSP, con vspscript.exe. Serve solo con Run. | *facoltativo* |
| `Run` | Esegue vspscript.exe ora. Usa un pulsante: con un interruttore riparte a ogni ricalcolo. | spento |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Script` | Testo dello script generato. |
| `Log` | Cosa è stato scritto e cosa ha stampato OpenVSP. |
| `VSP3 File` | Percorso del modello OpenVSP, quando esiste: collegalo a OpenVSP Wing Import, che lo rilegge dopo ogni Run. |

### OpenVSP Wing Import

**A cosa serve.** Legge un'ala da un modello `.vsp3` e la restituisce come definizione, da collegare a `Wing`.

**Come calcola.** Legge il file senza avviare OpenVSP e senza modificarlo. Non porta i profili, di cui dà solo i nomi (collegali a `Airfoils` di `Wing`), né le superfici mobili. Le altre differenze, come svergolamento e simmetrie, sono scritte nel diario.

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

**A cosa serve.** Analizza il velivolo in **un** assetto: distribuzione di portanza, forze e momenti di ogni superficie, confronto con il peso. È quello da guardare quando muovi gli slider di assetto e comandi.

**Come calcola.**
- VSPAERO dà forza e momento di ogni striscia. La portanza per metro è q · cl · c, disegnata come cl·c / c_ref, dove qui c_ref è la MAC della superficie. L'ellisse, con l'etichetta «Elliptic (same CL)», ha lo stesso CL ed è la distribuzione di minima resistenza indotta.
- Con `Airfoil Polars` collegato, la resistenza di profilo di ogni striscia diventa quella di XFOIL, al suo Reynolds e al suo cl. La portanza non cambia.
- In virata aggiunge l'effetto di p, q, r ai momenti e al bilancio con il peso, con le derivate di stabilità di VSPAERO. Il carico disegnato e le forze di ogni superficie restano senza rotazione.
- Con massa ed `Earth Frame` controlla l'equilibrio delle forze: R + W − m ω × V = 0. Per il volo stazionario devono essere nulli anche i momenti (`Body Moments`).

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing Definition` | Dati dell'ala da Wing Definition. | **da collegare** |
| `Flight Condition` | Condizione di volo dal Wind Frame: incidenza, derapata, Vinf, Rho, Mach. | **da collegare** |
| `OpenVSP Folder` | Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe. | **da collegare** |
| `Work Folder` | Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\AirCoDe\VSPAERO. | *facoltativo* |
| `Scale` | Lunghezza disegnata, in metri, di un carico cl*c/cref = 1 sull'ala; su Other Surfaces si moltiplica per Tail Scale. | 1 |
| `Span Strips` | Numero di strisce VSPAERO lungo ogni semiala, ripartite fra i tratti secondo l'apertura. Più strisce: carico più liscio, calcolo più lungo. | 24 |
| `Run` | Esegue VSPAERO. Con un interruttore acceso riparte a ogni modifica dell'ala o delle condizioni, qualche secondo ciascuna; con un pulsante, a richiesta. | spento |
| `Stability` | Calcola anche le derivate di stabilità di VSPAERO, -stab: derivate in alfa, beta, p, q, r, punto neutro, margine statico, mostrate in Summary. Sempre attivo in virata, cioè con Earth Frame inclinato in rollio e Beta 0. Più lento: VSPAERO risolve un caso in più per derivata, alfa, beta, p, q, r, Mach, U. | spento |
| `Other Surfaces` | Facoltativo: le altre superfici portanti, calcolate nello stesso VSPAERO dell'ala, così la coda sente la scia dell'ala. Ognuna ha il suo carico in apertura, la deriva di lato, e la sua risultante. | *facoltativo* |
| `Body Frame` | Facoltativo: l'uscita Frame del Body Frame. I momenti attorno al baricentro sono dati lungo i suoi assi; vuoto = assi corpo con il datum orizzontale. | *facoltativo* |
| `Earth Frame` | Facoltativo: l'uscita Frame di Earth Frame. Il suo asse Z, verso il basso, e la direzione del peso; con Mass si confronta la risultante aerodinamica con il peso. Con un angolo di rollio e Beta 0 il volo è una virata coordinata: le velocità angolari p, q, r vengono dal rollio, e momenti e bilancio ne tengono conto; il calcolo è più lungo, servono le derivate di stabilità. Con Beta diverso da zero e una scivolata rettilinea. | *facoltativo* |
| `Mass` | Facoltativa: massa del velivolo in kg, per il confronto con il peso. Serve Earth Frame. | *facoltativo* |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |
| `Tail Scale` | Quante volte più grandi di quelli dell'ala si disegnano il carico in apertura e le frecce delle forze di Other Surfaces: coda e deriva portano molto meno dell'ala. Cambia solo il disegno; il fattore è scritto nelle etichette. | 10 |
| `Velocity Difference Scale` | In virata, come si disegnano le frecce di Local Velocity. 0 = scala fatta apposta per la virata: la freccia più lenta è un quarto della più veloce. 1 = lunghezze vere, quasi uguali: le due estremità differiscono di pochi centesimi. Altri valori = differenze ingrandite tante volte, fino a mezza freccia. Cambia solo il disegno; le etichette danno la velocità vera. | 0 |
| `Moment Scale` | Lunghezza disegnata, in metri, del più grande dei Moment Vectors; gli altri sono in proporzione. Cambia solo il disegno; le etichette danno i valori in N m. | 2 |
| `Airfoil Polars` | Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremità più piccola a quello della corda alla radice. | *facoltativo* |
| `Half Wings` | Disegna anche il centro di pressione di ogni semiala. Spento = solo quello di tutte le superfici insieme; Summary li dà sempre tutti. | spento |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Load Vectors` | Una linea per striscia, dal quarto di corda. Prima l'ala: verso l'alto, lunga Scale * cl*c/cref. Poi Other Surfaces: lunga Scale * Tail Scale * cl*c/cref, di lato sulla deriva. |
| `Lift Distribution` | Polilinea per le punte dei vettori del carico. |
| `Load Ribbon` | Nastro fra la linea dei fuochi e la distribuzione, colorato dal blu, carico minimo, al rosso, massimo, superficie per superficie, trasparente al 50%: una mesh per colore. Quello di Other Surfaces e Tail Scale volte più grande. |
| `Elliptic Distribution` | Carico ellittico di pari CL, minima resistenza indotta, per confronto; vuoto se l'ala non e simmetrica. |
| `CL` | Coefficiente di portanza dell'ala calcolato da VSPAERO, riferito alla superficie alare. |
| `CL Integrated` | CL dalla somma di cl*c sulle strisce: controllo di coerenza, deve coincidere con CL. |
| `Station Y` | Posizione in apertura di ogni striscia in metri, assi OpenVSP, positiva ala destra. |
| `Section cl` | Coefficiente di portanza di ogni striscia, sulla corda locale. |
| `Section cdi` | Coefficiente di resistenza indotta di ogni striscia, sulla corda locale. |
| `Span Load` | Cl*c/cref di ogni striscia: la forma della distribuzione di portanza. |
| `Summary` | Sintesi del calcolo: condizione di volo, CL, CD, L/D, e, Cm. Sola ala, o ala con Other Surfaces; momenti in assi corpo; mai la fusoliera. |
| `Centre of Pressure` | Centro di pressione di tutte le superfici insieme; con Half Wings acceso, poi della semiala destra e della sinistra, ognuna dalle sue strisce, forze e momenti di VSPAERO: con gli alettoni deflessi non sono simmetrici. Una semiala che in parte porta in su e in parte in giù può averlo fuori di se: quel punto non si da, la sintesi dice dove cade. Senza p, q, r. |
| `Aerodynamic Centre` | Fuoco dell'ala stimato al 25% della MAC, per confronto con il centro di pressione. |
| `Labels` | Etichette nel viewport: CP, dx e sx per le semiali, AC, CL, le due distribuzioni di portanza, le forze, i momenti; in virata anche la velocità alle due estremità dell'ala. |
| `Log` | File scritti e cosa hanno stampato OpenVSP e VSPAERO. |
| `Turn Coefficients` | CL, CD, CS, Cl, Cm, Cn in virata: caso base più derivate di stabilità di VSPAERO per le velocità angolari adimensionali, modello lineare. Vuoto in volo rettilineo. |
| `Local Velocity` | Velocità del quarto di corda di ogni striscia, V_CG + omega x r, disegnata dal quarto di corda, dal blu, la più lenta, al rosso, la più veloce, lunga fino a 2 * Scale metri; per le lunghezze vedi Velocity Difference Scale. Solo in virata: in volo rettilineo sono tutte uguali e non si disegnano. |
| `Local Airspeed` | Velocità rispetto all'aria del quarto di corda di ogni striscia in m/s, cinematica del corpo rigido. |
| `Local AoA` | Incidenza cinematica di ogni striscia in gradi, atan(w/u) della velocità locale: senza svergolamento e senza incidenza indotta. |
| `Other Distributions` | Curve del carico in apertura delle altre superfici, ingrandite di Tail Scale; il carico della deriva e la sua forza laterale, disegnata di lato. |
| `Force Vectors` | Risultanti L e D di ogni superficie, dal suo fuoco lungo gli assi vento: lunghe Scale * 4 * F / (q Sref) metri; la D dell'ala è disegnata 10 volte più lunga, L e D delle altre superfici Tail Scale volte. La portanza della deriva e la sua forza laterale, positiva a destra. |
| `Surface Forces` | Portanza, resistenza indotta e resistenza di ogni superficie in N, e i totali, dalle strisce. |
| `Body Moments` | Momenti aerodinamici di tutte le superfici calcolate attorno al baricentro, origine del Wind Frame, lungo gli assi del Body Frame, in N m: rollio positivo con l'ala destra in basso, beccheggio positivo a cabrare, imbardata positiva con il muso a destra. In virata comprendono p, q, r. |
| `Resultant Forces` | Risultante aerodinamica di ogni superficie, forza laterale compresa, come la da VSPAERO, somma di cx, cy, cz sulle strisce, disegnata dal fuoco della superficie. Stessa scala di Force Vectors: le altre superfici Tail Scale volte più lunghe. |
| `Resultant Tips` | Punte delle frecce di Resultant Forces e di Force Vectors. |
| `Weight Balance` | Risultante aerodinamica totale R e peso W, disegnati dal baricentro alla scala di Force Vectors: in equilibrio senza motore sono uguali e opposti. In virata anche la forza centripeta Fc: a regime R + W = Fc. Servono Earth Frame e Mass. |
| `Weight Balance Tips` | Punte delle frecce di Weight Balance. |
| `Residual Force` | R + W lungo gli assi vento, in N: X lungo la velocità, Y a destra, Z in basso; in virata meno la forza centripeta. Zero = volo uniforme, rettilineo o in virata. |
| `Local Velocity Tips` | Punte delle frecce di Local Velocity. Solo in virata. |
| `Moment Vectors` | Momento aerodinamico attorno al baricentro di ogni superficie, ala e poi Other Surfaces, in virata anche quello di p, q, r, e per ultima la loro somma, disegnati dal baricentro con la doppia freccia: il momento gira attorno alla freccia con la regola della mano destra. Il più grande è lungo Moment Scale. Somma nulla = equilibrio dei momenti: con R + W = 0 il volo è uniforme. Senza fusoliera. |
| `Moment Tips` | Doppie punte delle frecce di Moment Vectors. |
| `Strip Loads` | Forza e momento di ogni striscia di VSPAERO, di tutte le superfici, per Wing Loads. |

### VSPAERO Polar

**A cosa serve.** È la carta d'identità aerodinamica del velivolo: CL, CD e Cm per tante incidenze e tante deflessioni dell'equilibratore. Serve a `Glide Trim`.

**Come calcola.** Per ogni deflessione fa uno sweep di incidenze con VSPAERO; gli sweep girano insieme, in processi separati. Con `Fuselage` collegata aggiunge al CD della `Aero Table`, ma non all'uscita `CD`, la resistenza parassita della fusoliera stimata da OpenVSP, tolto l'attrito delle superfici che le stanno dentro. Il risultato resta salvato: riaprendo il file non si ricalcola se nulla è cambiato.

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
| `Stability` | Calcola anche le derivate di stabilità, -stab, in ogni punto: punto neutro X_np e margine statico SM. Molto più lento: in ogni punto VSPAERO risolve un caso in più per derivata, alfa, beta, p, q, r, Mach, U. | spento |
| `OpenVSP Folder` | Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe. | **da collegare** |
| `Work Folder` | Cartella per lo script, il .vsp3 e i file di VSPAERO; vuoto = %TEMP%\AirCoDe\VSPAERO. | *facoltativo* |
| `Run` | Esegue VSPAERO. Una polare richiede da decine di secondi a minuti, con Stability: usa un pulsante, o un interruttore da spegnere dopo il calcolo. | spento |
| `Fuselage` | Fusoliera facoltativa dal componente Fuselage. Entra nel modello OpenVSP solo per l'analisi della resistenza parassita, ParasiteDrag in unità SI: il suo CD0, che a VSPAERO manca, si aggiunge alla Aero Table. Portanza e momento restano quelli delle superfici portanti; la fusoliera come corpo spesso in VSPAERO non e supportata. | *facoltativo* |
| `Airfoil Polars` | Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremità più piccola a quello della corda alla radice. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Aero Table` | Tabella aerodinamica CL, CD, Cm in funzione di alfa_B e delta_e, al baricentro, con Sref e cref = S/b, per il solutore della planata; il CD comprende Parasite CD0 come DeltaCD0. Vuota con meno di due deflessioni. |
| `Polar` | La polare di VSPAERO: ogni punto, deflessione, alfa, CL, CDo, CDi, CD, CMy, i riferimenti e, con Stability, le derivate. |
| `Alpha` | Incidenza in gradi: un ramo per deflessione, in ordine crescente di deflessione. |
| `CL` | Coefficiente di portanza CLtot su Sref, stesso albero di Alpha. |
| `CD` | Coefficiente di resistenza di VSPAERO CDtot = CDo + CDi su Sref, stesso albero di Alpha; con Airfoil Polars il CDo è quello di XFOIL. Il CD0 della fusoliera, Parasite CD0, qui non c'è; la Aero Table lo comprende. |
| `Cm` | Coefficiente di momento di beccheggio CMytot attorno al baricentro, su Sref e cref, positivo cabrante; stesso albero di Alpha. |
| `Sref` | Superficie di riferimento in m2: quella della prima superficie. |
| `bref` | Apertura di riferimento in m: quella della prima superficie. |
| `cref` | Corda di riferimento in m: S/b della prima superficie, non la MAC. |
| `Neutral Point X` | Punto neutro X_np in metri, terna OpenVSP, X verso coda dall'origine del modello, dal .stab di VSPAERO; un ramo per deflessione, un valore per alfa. Solo con Stability. |
| `Static Margin` | Margine statico SM = (X_np - X_cg) / cref, in frazione di cref, dal .stab di VSPAERO; stesso albero di Neutral Point X. Solo con Stability. |
| `Log` | File scritti e cosa hanno stampato OpenVSP e VSPAERO. |
| `Summary` | Sintesi: riferimenti, condizione di volo, per deflessione CL_alfa, efficienza massima, di VSPAERO e con il CD0 della fusoliera, e -dCm/dCL, margine statico dalla polare, e quale resistenza e compresa. |
| `Parasite CD0` | Coefficiente di resistenza su Sref aggiunto alla Aero Table: resistenza parassita della fusoliera dall'analisi ParasiteDrag di OpenVSP, meno l'attrito che VSPAERO conta sulla parte delle superfici dentro la fusoliera; vedi Summary. 0 senza fusoliera. |
| `Parasite Components` | ParasiteDrag di ogni componente: CD0 su Sref, Swet, lunghezza di riferimento, snellezza, fattore di forma, Reynolds, Cf; e se si aggiunge, la fusoliera, o se è già nel CDo di VSPAERO, le superfici portanti. |

---

## Meccanica del volo

### Airfoil Polar

**A cosa serve.** Dà la polare di un profilo (cl, cd, cm e transizione) per uno o più numeri di Reynolds. Collegata ai componenti VSPAERO, ne corregge la resistenza di profilo.

**Come calcola.** Lancia XFOIL sui punti del file `.dat`, con il metodo eⁿ per la transizione (`Ncrit`). Parte da incidenza zero e procede nei due versi, perché così XFOIL converge meglio. Sono valori di sezione: la resistenza indotta non c'è.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Airfoil` | Profilo da Airfoil From File. Si usano i punti del suo file .dat, gli stessi che legge OpenVSP. | **da collegare** |
| `Reynolds` | Numeri di Reynolds sulla corda, V c / nu: una curva per ciascuno. Vuoto = 1, 2 e 3 milioni. Al livello del mare Re = 68 500 V[m/s] c[m]. | *facoltativo* |
| `Ncrit` | Quanto e calma l'aria, metodo e^n per la transizione: 9 = galleria del vento media, da 11 a 13 = aliante in aria calma, da 4 a 8 = aria turbolenta o superficie sporca. | 9 |
| `Alpha From` | Prima incidenza. | -6° |
| `Alpha To` | Ultima incidenza: vai oltre lo stallo per trovare il cl massimo. | 18° |
| `Alpha Step` | Passo fra le incidenze; passi piccoli aiutano XFOIL a convergere. | 0.5° |
| `XFOIL Folder` | Cartella che contiene xfoil.exe. | **da collegare** |
| `Work Folder` | Cartella per i file di XFOIL; vuoto = %TEMP%\AirCoDe\XFOIL. | *facoltativo* |
| `Run` | Esegue XFOIL. Non si apre nessuna finestra; se nulla è cambiato si usa il risultato salvato. | spento |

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

**Come calcola.** Risolve con il metodo di Newton le tre equazioni degli appunti (R19, 6.3), sui dati di `VSPAERO Polar`, calcolati alla sola Vinf del `Wind Frame`: l'attrito non cambia con la velocità, quindi scegli una Vinf vicina a quelle che studi.

- q S CL = W cos γ
- q S CD = W sin γ
- Cm = 0 attorno al baricentro

Il margine statico è SM = −(dCm/dα) / (dCL/dα) e il punto neutro è x_PN = x_G + SM · c_ref.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Aero Table` | Tabella aerodinamica del velivolo intero: CL, CD in assi vento e Cm attorno al baricentro su una griglia incidenza x equilibratore, per esempio da VSPAERO Polar. | **da collegare** |
| `Mass` | Massa del velivolo in kg. | **da collegare** |
| `Speeds` | Velocità vere in m/s, km/h diviso 3.6: una planata equilibrata per ciascuna. | **da collegare** |
| `Altitude` | Quota in m per la densità ISA. Facoltativa: senza quota e senza Rho, livello del mare. | *facoltativo* |
| `Rho` | Densità dell'aria in kg/m3. Facoltativa: se c'è, vale lei e non la quota. | *facoltativo* |
| `Delta CD0` | Resistenza aggiuntiva dichiarata che la tabella non vede, per esempio la fusoliera per VSPAERO, sommata al Delta CD0 della tabella. Non da momento. | 0 |
| `CL max` | CL massimo del velivolo, dato assegnato: il VLM non vede lo stallo. Le planate sopra non sono ammissibili. | 1.5 |
| `Centre of Gravity X` | Ascissa del baricentro in m, terna OpenVSP, X verso la coda: il polo dei momenti della tabella. Facoltativa: la tabella di VSPAERO Polar la contiene già, e l'origine del Wind Frame. Serve solo a collocare Neutral Point X: per spostare il baricentro si sposta il Wind Frame. | *facoltativo* |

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
| `Neutral Point X` | Punto neutro a comandi bloccati in m, terna OpenVSP, al delta_e di trim di ogni velocità. Serve il baricentro, dalla tabella o da Centre of Gravity X. |
| `Static Margin` | Margine statico in frazione di cref al delta_e di trim di ogni velocità; positivo = stabile. |

### Diagrams

**A cosa serve.** Disegna i diagrammi delle prestazioni: polare, odografa, CL in funzione di velocità e incidenza, resistenze, inviluppo V-n e deflessione dell'equilibratore. Ogni diagramma si accende con il suo ingresso; quello dell'equilibratore e l'asse dell'incidenza compaiono solo con `Glide Trim` collegato.

**Come calcola.** Usa la polare parabolica CD = CD_min + k (CL − CL_md)², con k = 1 / (π AR e). Con `Glide Trim` collegato la polare è la parabola che passa meglio per le planate in trim, e ne servono almeno 3 ammissibili: in quel caso CD min, CL at CD min, Oswald, CL max, massa, superficie e densità scritti negli ingressi non contano. Doppio clic per la finestra con zoom e valori.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `CD min` | Coefficiente di resistenza minimo del velivolo, uguale a CD0 se la polare è simmetrica. | 0.012 |
| `CL at CD min` | CL di resistenza minima: 0 = polare simmetrica. | 0 |
| `Aspect Ratio` | Allungamento alare b^2/S. | 15.88 |
| `Oswald Factor` | Fattore di Oswald, fra 0 e 1. | 0.85 |
| `CL max` | CL massimo, stallo: fine della polare. | 1.3 |
| `CL min` | CL di stallo negativo, numero negativo. Facoltativo: senza, niente ramo negativo. | *facoltativo* |
| `Mass` | Massa del velivolo in kg. | 435 |
| `Wing Area` | Superficie alare di riferimento in m2. | 12.34 |
| `Rho` | Densità dell'aria in kg/m3; se vuoto, 1.225, ISA al livello del mare. | *facoltativo* |
| `Operating CL` | CL del punto di lavoro: il punto rosso in ogni diagramma. Il testo lampeggia quando arriva su un punto notevole. | 0.6 |
| `Speed` | Velocità del punto di lavoro in m/s. Facoltativa: senza, volo librato al CL dato; con, fattore di carico n = q CL / (W/S). | *facoltativo* |
| `Load Limit +` | Fattore di carico limite positivo, CS-22 Utility 5.3. | 5.3 |
| `Load Limit -` | Fattore di carico limite negativo, CS-22 Utility -2.65. | -2.65 |
| `VNE` | Velocità da non superare in m/s. Facoltativa: senza, la velocità teorica di picchiata verticale della polare. | *facoltativo* |
| `Polar` | Mostra la polare parabolica, CL in funzione di CD. | acceso |
| `Hodograph` | Mostra l'odografa del volo librato, Vz in funzione di Vx. | acceso |
| `Drag` | Mostra le resistenze in volo orizzontale: totale, di profilo, indotta. | acceso |
| `V-n` | Mostra l'inviluppo di manovra V-n con il fattore di carico del punto di lavoro. | acceso |
| `Show` | Apre la finestra dei diagrammi quando si accende; il doppio clic sul componente fa lo stesso. | spento |
| `Glide Trim` | Planata equilibrata da Glide Trim. Facoltativa: se collegata, la polare è interpolata sui punti in trim con massa, superficie, densità e CL max della planata, i punti in trim si disegnano sulle curve e si aggiunge il diagramma dell'equilibratore. | *facoltativo* |
| `On Canvas` | Disegna i diagrammi sul canvas, dentro questo componente; spento = solo nella finestra. | acceso |
| `CL - V - AoA` | Mostra il coefficiente di portanza che serve a ogni velocità, ad ali livellate e in virata a 30 e 60 gradi; con Glide Trim l'asse di destra da l'incidenza. | acceso |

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

### Flight Attitudes

**A cosa serve.** Trova assetto e comandi per volare in equilibrio in planata diritta, virata o scivolata, e li scrive negli slider quando premi `Apply`.

**Come calcola.** Cerca incidenza, beccheggio, alettone, equilibratore e timone che annullano i momenti (Mx = My = Mz = 0) e il residuo R + W − m ω × V. In planata e virata resta una piccola forza laterale; in scivolata la annulla il rollio, che diventa un'incognita. Risolve con le derivate di VSPAERO, ricalcola nel punto trovato e ripete finché non si sposta più: di solito bastano due o tre calcoli. `Apply` cerca gli slider **per nome**, senza fili.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Surfaces` | Superfici portanti da Wing Definition, Horizontal Tail, Vertical Tail; la PRIMA è l'ala. Servono un Aileron, un Elevator e un Rudder. Le loro deflessioni attuali non contano. | **da collegare** |
| `Flight Condition` | Condizione di volo dal Wind Frame: densità dell'aria, velocità e baricentro. I suoi angoli non contano. | **da collegare** |
| `Mass` | Massa del velivolo in kg. | **da collegare** |
| `Attitude` | Planata diritta, virata coordinata con rollio Bank, o scivolata rettilinea con derapata Sideslip; il rollio lo trova l'equilibrio. | StraightGlide |
| `Bank` | Rollio delle virate. | 30° |
| `Sideslip` | Derapata delle scivolate. | 5° |
| `Speed` | Velocità in m/s. Se vuota, quella di Flight Condition, e lo slider Vinf non si tocca. | *facoltativo* |
| `Span Strips` | Strisce di VSPAERO lungo ogni semiala: usa lo stesso numero di VSPAERO Span Load, per ritrovare la lo stesso equilibrio. | 24 |
| `OpenVSP Folder` | Cartella di installazione di OpenVSP, con vspscript.exe e vspaero.exe. | **da collegare** |
| `Work Folder` | Cartella per i file di VSPAERO; vuoto = %TEMP%\AirCoDe\VSPAERO. | *facoltativo* |
| `Run` | Cerca l'assetto. VSPAERO lavora due o tre volte in sottofondo; gli assetti già trovati restano in memoria finché Rhino e aperto. | spento |
| `Apply` | Scrive i valori negli slider una volta, ogni volta che passa da falso a vero: usa un pulsante. Poi le piccole modifiche si fanno a mano sugli slider. | spento |
| `Slider Names` | Facoltativo: i nomi degli otto slider, nell'ordine di Names. Quello che segue una parentesi non conta: Alpha = Alpha [deg]. | *facoltativo* |
| `Airfoil Polars` | Facoltativo: l'uscita Polars di Airfoil Polar, per tutti i profili del velivolo. La resistenza di profilo di ogni striscia di VSPAERO diventa quella di XFOIL, alla portanza e al Reynolds della striscia; la portanza non cambia. VSPAERO da solo usa una formula turbolenta uguale per tutti i profili. I Reynolds in Airfoil Polar devono andare da quello della corda di estremità più piccola a quello della corda alla radice. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Names` | Nomi degli slider. |
| `Values` | Valori trovati, nell'ordine di Names: gradi, e m/s per la velocità. |
| `Summary` | L'assetto e il suo equilibrio. |
| `Log` | Ogni calcolo di VSPAERO della ricerca. |

---

## Struttura

### Material

**A cosa serve.** Descrive un materiale: densità, moduli elastici, resistenze, colore.

**Come calcola.** Prende i valori pubblicati dalla libreria interna, ognuno con la sua fonte, oppure quelli che scrivi tu, che prevalgono. Dove la fonte non dà un valore il campo resta vuoto.

Cosa serve a `Shear Flow`:
- solette di I, C e T: `Young Modulus`;
- anime e D-box: `Shear Modulus` (l'anima della T vuole anche `Young Modulus`);
- listelli, tubi e solette del cassone: tutti e due.

I legni massicci della libreria non hanno `Shear Modulus`: in quei casi scrivilo tu.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome del materiale; con Library non serve. | *facoltativo* |
| `Density` | Densità in kg/m3; con Library non serve. Il legno cambia molto da pezzo a pezzo: pesa un campione o usa una scheda tecnica. | *facoltativo* |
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
| `Properties` | Tutti i valori con le unità, e la fonte. Valori medi per il progetto preliminare, non ammissibili di calcolo. |

### Spar

**A cosa serve.** Descrive un longherone: dove sta, che forma ha (listello, tubo, I, C, T, cassone), quanto sono spesse anima e solette, di che materiali è.

**Come calcola.** Non costruisce niente da solo. Con `Height` a 0 l'altezza segue lo spessore del profilo. Se verso l'estremità il profilo è troppo sottile, le solette si assottigliano.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome del longherone. | Main Spar |
| `Chord Position` | Posizione dell'asse in frazione di corda, a metà spessore: 1 valore per tutte le sezioni, o uno per sezione dalla radice. | 0.3 |
| `Section` | Forma della sezione: listello pieno; tubo tondo; I, due solette e un'anima al centro; C, due solette e un'anima sul lato del bordo d'entrata; CAft, lo stesso con l'anima sul lato del bordo d'uscita, per il longherone secondario davanti a una cerniera; T, soletta sul dorso e anima al centro; cassone, due solette e due anime. | Rectangle |
| `Width` | Larghezza lungo la corda, delle solette se ci sono. Tubo: diametro esterno. In metri. | 0.005 |
| `Height` | Altezza nello spessore, in metri; 0 = tutto lo spessore del profilo, così il longherone si rastrema con l'ala. Non usata per i tubi. | 0.005 |
| `Wall` | Spessore di parete del tubo in metri; 0 = tondino pieno. | 0 |
| `Material` | Materiale dal componente Material: di tutto il longherone, o delle solette se c'è Web Material. | **da collegare** |
| `Web Thickness` | I, C, T, cassone: spessore di ogni anima, lungo la corda, in metri. | 0.004 |
| `Cap Thickness` | I, C, T, cassone: spessore di ogni soletta, nello spessore del profilo, in metri. Dove il profilo è troppo sottile le solette si assottigliano. | 0.01 |
| `Web Material` | Facoltativo: materiale delle anime, per esempio compensato; vuoto = Material. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Spar` | Il longherone, per l'ingresso Spars di Wood Wing Structure. |

### Skin

**A cosa serve.** Descrive un rivestimento: tela, film, o il compensato del D-box.

**Come calcola.** La massa per metro quadro è densità × spessore, oppure quella che dai tu. `Chord Extent` dice fin dove arriva a partire dal bordo d'entrata: 1 = tutto il profilo, 0,3 = fino al 30% della corda.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Name` | Nome del rivestimento. | Covering |
| `Chord Extent` | Fin dove arriva il rivestimento dal bordo d'entrata, sopra e sotto, in frazione di corda; 1 = tutto il profilo. | 1 |
| `Material` | Materiale; si usa con Thickness se Areal Mass non e data. | *facoltativo* |
| `Thickness` | Spessore del rivestimento in metri. | *facoltativo* |
| `Areal Mass` | Facoltativo: massa per unità di superficie in kg/m2, come la danno i fornitori. Prevale su Material e Thickness. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Skin` | Il rivestimento, per l'ingresso Skins di Wood Wing Structure. |

### Wood Wing Structure

**A cosa serve.** Costruisce la struttura in legno di un'ala, dello stabilizzatore o della deriva: centine, longheroni e rivestimenti, con massa e baricentro di ogni pezzo.

**Come calcola.** Taglia le centine dalla superficie vera, toglie le asole dei longheroni, divide i pezzi lungo le cerniere e controlla il gioco fra longherone e profilo. Un rivestimento con materiale e `Chord Extent` minore di 1, come il compensato del D-box, diventa un solido con il suo spessore; quelli su tutta la corda o senza materiale restano superfici. L'idea della disposizione viene da [AutoWing](https://github.com/AKhmad-124/wingcad).

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Wing Definition` | Dati della superficie da Wing Definition, Horizontal Tail o Vertical Tail, con il profilo di ogni sezione: gli stessi che vanno a Wing. | **da collegare** |
| `Bays per Segment` | Campate fra le centine in ogni tratto: 1 valore per tutti, o uno per tratto. | 4 |
| `Rib Thickness` | Spessore delle centine in metri. | 0.003 |
| `Rib Material` | Materiale delle centine. | **da collegare** |
| `Spars` | Longheroni dal componente Spar. | *facoltativo* |
| `Skins` | Rivestimenti dal componente Skin. | *facoltativo* |
| `Min Clearance` | Materiale minimo fra longherone e profilo, in metri; sotto si ha un Warning. | 0 |
| `Rib Count` | Facoltativo: centine di ogni semiala, o di tutta l'ala se non è simmetrica, radice ed estremità comprese. Si ripartiscono fra i tratti con campate il più possibile uguali, una centina su ogni sezione dell'ala, e Bays per Segment non si usa. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Ribs` | Centine con le asole dei longheroni; massa e baricentro nei metadati. Dietro una cerniera le centine sono tagliate e ruotano con la superficie mobile. |
| `Spars` | Longheroni, un solido per tratto; per I, C, T e cassone uno per soletta e per anima. |
| `Skins` | Superfici dei rivestimenti. |
| `Elements` | Massa e baricentro di ogni pezzo, per il baricentro del velivolo. |
| `Clearances` | Gioco fra longherone e profilo su ogni centina. |

### Wood Fuselage Structure

**A cosa serve.** Costruisce le ordinate della fusoliera, con massa e baricentro.

**Come calcola.** Taglia la fusoliera a passo costante e fa di ogni taglio un anello con la larghezza data. Con `Canopy Cut` le ordinate sotto il vetro restano aperte.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Body` | Superficie della fusoliera come Brep, la stessa di Fuselage: lunghezza lungo l'asse Y di Rhino, naso a Y minima. Le ordinate la toccano da dentro. | **da collegare** |
| `Frame Count` | Numero di ordinate, a passo costante. Un estremo aperto o piano della superficie ha la sua ordinata, uno a punta no. | 10 |
| `Frame Thickness` | Spessore delle ordinate in metri. | 0.005 |
| `Ring Width` | Larghezza dell'anello, dalla superficie verso l'interno, in metri; 0 = ordinata piena, senza foro. | 0.03 |
| `Frame Material` | Materiale delle ordinate, dal componente Material. | **da collegare** |
| `Canopy Cut` | Facoltativo: la curva in vista laterale data a Canopy. Sotto la capottina le ordinate sono aperte in alto, fino alla curva. Body resta la fusoliera intera. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Frames` | Ordinate, solidi chiusi dal naso alla coda; massa e baricentro nei metadati. |
| `Elements` | Massa e baricentro di ogni ordinata, per il baricentro del velivolo. |
| `Log` | Una riga per ordinata: distanza del baricentro dal naso, massa; poi la massa totale. |

### Wing Loads

**A cosa serve.** Dai carichi aerodinamici e dal peso della struttura ricava taglio T2, momento flettente M1 e momento torcente Mt lungo l'ala.

**Come calcola.**
- L'ala è una mensola incastrata nella sezione di radice. In ogni sezione somma tutto ciò che sta più all'esterno.
- Ogni chilogrammo di struttura pesa −R / m, con R la risultante aerodinamica e m la massa del velivolo: scarica l'ala.
- `Load Factor` moltiplica i carichi calcolati fino al fattore voluto, senza cambiarne la forma; `Safety Factor` li moltiplica ancora.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Strip Loads` | Uscita Strip Loads di VSPAERO Span Load. | **da collegare** |
| `Wing Definition` | Facoltativa: la superficie da studiare, una di quelle date a VSPAERO Span Load: ala, stabilizzatore o deriva. Vuoto = l'ala. | *facoltativo* |
| `Elements` | Facoltativa: uscita Elements di Wood Wing Structure di questa superficie. La sua massa, spinta in basso dall'accelerazione del velivolo, scarica l'ala. Serve Mass in VSPAERO Span Load. | *facoltativo* |
| `Load Factor` | Facoltativo: fattore di carico da studiare, per esempio 5,3 per un aliante di categoria utility, 7 per uno acrobatico, CS 22.337. I carichi del calcolo VSPAERO si moltiplicano fino a raggiungerlo, con la stessa forma lungo l'apertura. Vuoto = l'assetto calcolato. Serve Mass in VSPAERO Span Load. | *facoltativo* |
| `Safety Factor` | Moltiplica tutti i carichi: 1 = quelli che ci sono davvero, carichi limite; 1,5 = carichi di rottura, il coefficiente usuale fra i due per gli alianti. | 1.5 |
| `Stations` | Numero di sezioni lungo ogni semiala, radice ed estremità comprese. | 41 |
| `Scale` | Lunghezza disegnata, in metri, del vettore di carico più grande; gli altri sono in proporzione. | 1 |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Internal Loads` | Taglio, flessione e torsione in ogni sezione, per Shear Flow. |
| `Aerodynamic Loads` | Carico aerodinamico per metro di apertura, al quarto di corda, blu. |
| `Inertia Loads` | Carico della massa della struttura per metro di apertura, arancio: in volo libero ogni chilogrammo tira contro la risultante aerodinamica. |
| `Arrow Heads` | Punte dei vettori di carico. |
| `Stations` | Distanza di ogni sezione dalla radice, in metri: un ramo per semiala, destra e poi sinistra. |
| `Shear` | Taglio T2 in N, positivo verso il dorso; stesso albero di Stations. |
| `Bending Moment` | Momento flettente M1 in N m, positivo se alza l'estremità. |
| `Torsion` | Momento torcente Mt attorno al quarto di corda in N m, positivo cabrante. |
| `Labels` | T2, M1 e Mt alla radice di ogni semiala. |
| `Summary` | Fattore di carico, carichi alla radice, cosa non e compreso. |

### Shear Flow

**A cosa serve.** Dice come longheroni e D-box si dividono il carico: flussi di taglio, tensioni, centro di taglio e margine di ogni pezzo.

**Come calcola.** Tratta la sezione come pareti sottili. Le solette di I, C e T sono concentrate in un punto; il cassone ha quattro pareti, il listello una, il tubo un anello.

- tensioni assiali con la formula di Navier, Ixy compreso;
- lungo le pareti dq/ds = −E t ε′ (Jourawski);
- nelle celle chiuse la congruenza ∮ q / (G t) ds = 2 A θ′ (con una cella sola è Bredt, q = Mt / 2A);
- senza una cella chiusa (D-box, cassone o tubo) il momento torcente non si conta, e un avviso lo dice;
- due longheroni uniti solo dalle centine hanno la stessa curvatura e la stessa rotazione, e si dividono il taglio come E I.

`Reserve Factor` è il più piccolo rapporto resistenza / tensione, con `Safety Factor` già compreso nei carichi: **sotto 1 il pezzo cede**. Se al materiale manca una resistenza quella verifica si salta, e in `Summary` compare «?». Il calcolo è verificato con le esercitazioni di Costruzioni Aerospaziali.

**Ingressi**

| Ingresso | Cosa vuole | Predefinito |
|---|---|---|
| `Internal Loads` | Uscita Internal Loads di Wing Loads. | **da collegare** |
| `Wing Definition` | La stessa superficie data a Wing Loads, con i suoi profili. | **da collegare** |
| `Spars` | Gli stessi longheroni di Wood Wing Structure. Il materiale delle solette deve avere Young Modulus, quello delle anime Shear Modulus. | **da collegare** |
| `Skins` | Facoltativi: gli stessi rivestimenti di Wood Wing Structure. Portano carico solo quelli rigidi, con materiale e spessore: il compensato del D-box chiude la cella che prende la torsione. Tela e film non contano. | *facoltativo* |
| `Sections` | Numero di sezioni di ogni semiala su cui si disegnano i flussi; il calcolo usa tutte le stazioni di Wing Loads. | 6 |
| `Scale` | Altezza disegnata, in metri, del flusso di taglio più grande; gli altri sono in proporzione. | 0.15 |
| `Label Size` | Facoltativa: altezza del testo delle etichette, in punti sullo schermo. Se vuota, 12. | *facoltativo* |

**Uscite**

| Uscita | Cosa dà |
|---|---|
| `Shear Flow` | Nastri sulle pareti della sezione, alti quanto il flusso di taglio, dal blu, minimo, al rosso, massimo. |
| `Flow Direction` | Frecce nel verso del flusso. |
| `Arrow Heads` | Punte di Flow Direction. |
| `Elastic Axis` | Linea dei centri di taglio: un carico su di lei flette l'ala senza torcerla. Una per semiala. |
| `Tip Deflection` | Quanto si alza l'estremità, in metri, con questi carichi: un valore per semiala. Solo flessione. |
| `Tip Twist` | Quanto ruota l'estremità, in gradi, positivo cabrante: un valore per semiala. |
| `Reserve Factor` | Il più piccolo rapporto resistenza / tensione fra tutti i pezzi: sotto 1 qualcosa cede. L'instabilità non si verifica. |
| `Labels` | Flusso di taglio massimo di ogni sezione disegnata. |
| `Summary` | Tensioni e riserve di ogni pezzo, dove sono peggiori. |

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

AirCoDe serve al **progetto preliminare**. Quando leggi un risultato, tieni presente che:

- **Stallo.** VSPAERO non lo vede: ad alta incidenza la portanza è troppo alta e la resistenza troppo bassa. Con le polari XFOIL collegate, `Summary` dice quante strisce sono oltre lo stallo del profilo: non compare un avviso, va letto.
- **Profilo liscio.** Le polari di XFOIL valgono per una superficie pulita con transizione naturale. Insetti, fessure e pelle ruvida aggiungono resistenza. Anche dove una superficie mobile è deflessa si usa la polare del profilo pulito, allo stesso cl.
- **Fusoliera.** In `VSPAERO Span Load` e `Flight Attitudes` non c'è. In `VSPAERO Polar` c'è solo la sua resistenza, non la portanza né il momento. Di solito la fusoliera destabilizza: il margine statico vero è un po' più piccolo di quello calcolato.
- **Virata.** In `Wing Loads` le strisce non comprendono l'effetto di p, q, r.
- **Attacchi.** `Wing Loads` incastra l'ala nella sezione di radice: gli attacchi in fusoliera non sono modellati.
- **Instabilità.** `Shear Flow` non verifica l'imbozzamento di anime e rivestimenti, né incollaggi, centine e attacchi.
- **Materiali.** I valori della libreria sono medi o caratteristici, non ammissibili di progetto.
- **Volo con motore.** Non è trattato: l'equilibrio è quello del volo librato.
