# AirCoDe2

**Ai**rcraft **Co**nceptual **De**sign, versione per Grasshopper 2 su Rhino 9.

Riscrittura del plugin [AirCoDe](../AirCoDe) per Grasshopper 1, con la logica estratta
dai componenti e portata in librerie proprie.

## Struttura

| Progetto | Dipende da | Contenuto |
|---|---|---|
| `AirCoDe2.Aeronautica` | niente | Dominio puro: profili, leggi alari, master dati Excel, diagnostica. Nessun Rhino, nessun Grasshopper: collaudabile da riga di comando. |
| `AirCoDe2.Geometria` | Aeronautica, RhinoCommon | Algoritmi geometrici: conversioni dominio/Rhino, geometria delle leggi alari, calcolo di baricentri. Nessun Grasshopper. |
| `AirCoDe2.Grasshopper` | Aeronautica, Geometria, Grasshopper2 | Solo cablaggio dei parametri. Ogni componente legge gli ingressi, chiama una libreria e scrive le uscite. |

La regola e che un componente non contenga algoritmi. Se serve calcolare qualcosa, il
calcolo va in `AirCoDe2.Geometria` quando tocca Rhino, altrimenti in `AirCoDe2.Aeronautica`.

## Componenti

| Componente | Sezione | Logica in |
|---|---|---|
| Airfoil From File | Draw | `AirCoDe2.Geometria.Profili.RicostruttoreProfilo` |
| Wing Law | Draw | `AirCoDe2.Aeronautica.Ali.GeneratoreLeggeAla` + `Geometria.Ali.GeometriaLeggeAla` |
| Wing | Draw | `AirCoDe2.Geometria.Ali.CostruttoreAla` |
| Leggi Parametro | Data | `AirCoDe2.Aeronautica.MasterDati.LettoreMasterDatiExcel` |
| Scrivi Parametro | Data | `AirCoDe2.Aeronautica.MasterDati.ServizioScritturaParametro` |
| Baricentro da masse | Calculate | `AirCoDe2.Geometria.Masse.CalcolatoreBaricentro` |
| Baricentro da densita | Calculate | `AirCoDe2.Geometria.Masse.CalcolatoreBaricentro` |

I file con suffisso `.Algoritmi.cs` contengono codice portato **senza modifiche** dal plugin
Grasshopper 1, perche la forma delle curve, e quindi il curvature graph, resti identica a
quella di AirCoDe. In quei soli file il contesto nullable e disattivato di proposito:
correggere le annotazioni vorrebbe dire toccare gli algoritmi. Validazione e orchestrazione
stanno nei file gemelli senza suffisso e girano con il nullable attivo.

## Cosa si usa di Grasshopper 2

| Novita | Dove e perche |
|---|---|
| `Access.Item/Twig/Tree` e `Requirement` | distingue "puo mancare" da "puo essere null"; in GH1 c'era solo `Optional` |
| Tipo `Angle` | beccheggio, freccia, diedro e svergolamento portano la loro unita; in GH1 erano `double` nudi |
| `ThreadingState.MultiThreaded` | i componenti di calcolo puro risolvono le iterazioni in parallelo. `Scrivi Parametro` resta `SingleThreaded` perche tocca un file condiviso |
| `AddEnum` | `Chiudi Curva` e un menu con nomi invece di un intero 0..3 |
| `UiInteger` / `UiNumber` | valore predefinito e intervallo dentro al parametro: i componenti si regolano dal loro pannello senza cablare slider. Non sostituiscono la validazione, perche un filo da monte puo sempre portare valori fuori scala |
| `SetProgress` e `CancellationToken` | `Airfoil` impiega circa un secondo a profilo: mostra l'avanzamento e si ferma se annulli il ricalcolo. Lo stesso vale per `Wing`, che riporta l'avanzamento sezione per sezione |
| `MetaData` | le stazioni portano indice, eta, corda e svergolamento; le sezioni dell'ala il loro indice; le curve di profilo il nome del profilo e la corda. I dati viaggiano con la geometria e si leggono a valle |
| Parametro Surface unificato | in GH2 non esiste piu un parametro Brep: superfici, Brep e SubD condividono `SurfaceParameter`, e `SurfaceBroker` converte |
| `access.GetTolerance()` | le tolleranze arrivano dal documento tramite Grasshopper, non da `RhinoDoc.ActiveDoc` |

Gli algoritmi ricevono avanzamento e annullamento come `IProgress<int>` e
`CancellationToken`, che sono tipi della libreria standard: anche questa parte resta
indipendente da Grasshopper.

## Target framework

Tutti i progetti sono `net10.0`, impostato una sola volta in `Directory.Build.props`.

Rhino 9 ospita il runtime .NET 10 (verificato: `.NET 10.0.15`), mentre gli assembly di
riferimento di RhinoCommon 9 e Grasshopper2 9 sono compilati `net8.0`. Un assembly
`net10.0` si carica e si lega a quelli senza problemi: verificato caricando il `.rhp`
dentro Rhino 9. `net48` non e supportato, perche il dominio usa API solo .NET Core.

## Diagnostica

Il dominio e gli algoritmi non conoscono Grasshopper: segnalano avvisi ed errori tramite
`IDiagnostica`, e l'adattatore `DiagnosticaGrasshopper` nel plugin li inoltra a
`IDataAccess`. Senza questa interfaccia i due progetti di sotto dovrebbero referenziare
Grasshopper2 solo per poter segnalare un avviso. Per collaudarli basta implementare
l'interfaccia con una classe che accumuli i messaggi in memoria.

## Icone

La sorgente di verita sono gli SVG in `AirCoDe2.Grasshopper/Icons/svg`. Vengono
rasterizzati a 24, 48 e 96 px nella cartella `Icons/png` e incorporati nell'assembly;
`Icone.Carica` consegna a Grasshopper 2 tutte le risoluzioni disponibili perche scelga
quella adatta allo zoom.

## Sviluppo

Il profilo di avvio `Rhino 9 - netcore` in `Properties/launchSettings.json` imposta
`RHINO_PACKAGE_DIRS` sulla cartella di build e lancia Rhino con `_GH2`: e il modo
supportato per provare il plugin. Per la distribuzione serve un pacchetto Yak.

## Licenza

AirCoDe e distribuito con licenza **Apache 2.0**: il testo completo e nel file
[LICENSE](LICENSE), le note di attribuzione nel file [NOTICE](NOTICE).

In breve: puoi usare, modificare e ridistribuire il plugin, anche per lavoro e
anche dentro prodotti commerciali. Se lo ridistribuisci, o se ne pubblichi una
versione modificata, devi conservare il copyright, riportare il contenuto di
`NOTICE` e dichiarare quali file hai modificato.

Il diritto d'autore resta di Luca Filippone.

## Citazione

La licenza non obbliga chi usa il plugin a citarlo: regola la distribuzione del
software, non i lavori prodotti con esso. Pero se AirCoDe ti e servito, essere
citato conta, e te lo chiedo.

> Filippone, L. (2026). *AirCoDe — Aircraft Conceptual Design*.
> https://github.com/portanza/AirCoDe2

Su GitHub trovi il pulsante **Cite this repository** in cima alla pagina del
progetto: genera la citazione gia pronta, nel formato che ti serve. I dati
arrivano dal file [CITATION.cff](CITATION.cff).
