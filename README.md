# AirCoDe

**Ai**rcraft **Co**nceptual **De**sign, versione per Grasshopper 2 su Rhino 9.

Dopo un lungo periodo di inattività ho deciso di riscrivere il plugin [AirCoDe](https://github.com/portanza/AirCoDe-GH1) per Grasshopper 2 e di migliorarlo sfruttando le nuove potenzialità offerte
da quest'ultimo e dal mondo .NET 10. 
Al momento il plugin è in fase di sviluppo, quindi può presentare bug e funzionalità incomplete. Se vuoi contribuire, segnalare problemi o suggerire miglioramenti, apri una issue su GitHub.

Sto valutando di implementare alcune funzionalità aggiuntive, come la possibilità di generare
superfici di ala più complesse e la possibilità di interagire con OpenVSP e il suo solutore
VSPAERO, per la generazione di geometrie più articolate e per le analisi aerodinamiche. Se sei interessato a queste funzionalità, fammelo sapere aprendo una issue su GitHub.

## Componenti

| Componente | Sezione | Logica in |
|---|---|---|
| Airfoil From File | Draw | `AirCoDe.Geometria.Profili.RicostruttoreProfilo` |
| Wing Law | Draw | `AirCoDe.Aeronautica.Ali.GeneratoreLeggeAla` + `Geometria.Ali.GeometriaLeggeAla` |
| Wing | Draw | `AirCoDe.Geometria.Ali.CostruttoreAla` |
| Leggi Parametro | Data | `AirCoDe.Aeronautica.MasterDati.LettoreMasterDatiExcel` |
| Scrivi Parametro | Data | `AirCoDe.Aeronautica.MasterDati.ServizioScritturaParametro` |
| Baricentro da masse | Calculate | `AirCoDe.Geometria.Masse.CalcolatoreBaricentro` |
| Baricentro da densita | Calculate | `AirCoDe.Geometria.Masse.CalcolatoreBaricentro` |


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


## Sviluppo

Ci sono due modi per provare il plugin, e nessuno dei due passa da Yak.

**Avviando Rhino da Visual Studio.** Il profilo `Rhino 9 - netcore` in
`Properties/launchSettings.json` imposta `RHINO_PACKAGE_DIRS` sulla cartella di build e
lancia Rhino con `_GH2`. Premi F5 e trovi tutto pronto, senza installare niente.

**Avviando Rhino normalmente.** A ogni build il target `CopiaNellaCartellaPlugin` copia
il plugin in `%APPDATA%\AirCoDe\GH2`. Perche Rhino la trovi, quella cartella va
dichiarata una volta sola nella variabile d'ambiente utente `RHINO_PACKAGE_DIRS`:

```powershell
[Environment]::SetEnvironmentVariable('RHINO_PACKAGE_DIRS', "$env:APPDATA\AirCoDe\GH2", 'User')
```

Fatto quello, qualunque avvio di Rhino carica l'ultima build. La variabile si legge
all'avvio del processo, quindi va impostata prima di aprire Rhino.

In Grasshopper 2 **non esiste piu la cartella `Libraries`** di Grasshopper 1, dove bastava
depositare il `.gha`: i plugin sono `.rhp` e arrivano da tre canali, i componenti di serie,
i pacchetti Yak e i plugin personalizzati. `RHINO_PACKAGE_DIRS` e la via pensata per lo
sviluppo.

Se Rhino e aperto tiene i file bloccati e la copia fallisce: la build non si interrompe,
ma compare un avviso. La copia si salta con `-p:CopiaPlugin=false` e la cartella si cambia
con `-p:CartellaPlugin=...`.

Per la distribuzione ad altri serve un pacchetto Yak.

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
software, non i lavori prodotti con esso. Pero se AirCoDe ti è servito, essere
citato conta, e te lo chiedo.

> Filippone, L. (2026). *AirCoDe — Aircraft Conceptual Design*.
> https://github.com/portanza/AirCoDe

Su GitHub, nel riquadro **About** in alto a destra, trovi la voce **Cite this
repository**: genera la citazione gia pronta, nel formato che ti serve. I dati
arrivano dal file [CITATION.cff](CITATION.cff).
