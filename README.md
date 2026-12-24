# AirCoDe

**Ai**rcraft **Co**nceptual **De**sign, versione per Grasshopper 2 su Rhino 9.

Dopo un lungo periodo di pausa ho deciso di riprendere in mano [AirCoDe](https://github.com/portanza/AirCoDe-GH1)
e di riscriverlo da capo per Grasshopper 2, approfittando di quello che offrono il nuovo
Grasshopper e .NET 10.

Il lavoro è ancora in corso: qualcosa può non funzionare e qualche componente è
incompleto. Sto anche lavorando al dialogo con OpenVSP e con il suo solutore VSPAERO, per
arrivare a geometrie d'ala più ricche e ad analisi aerodinamiche senza dover uscire da
Grasshopper.

Se trovi un errore, hai un'idea o vuoi darmi una mano, apri pure una issue su GitHub: mi
fa piacere sapere come lo usi e cosa ti servirebbe.

## Componenti

La [guida ai componenti](docs/guida-componenti.md) spiega a cosa serve ognuno, come calcola e quali ingressi e uscite ha.

| Componente | Sezione | Logica in |
|---|---|---|
| Airfoil From File | Draw | `AirCoDe.Geometria.Profili.RicostruttoreProfilo` |
| Wing Definition | Draw | `AirCoDe.Aeronautica.Ali.DefinizioneAla` + `Geometria.Ali.AlaConProfili` |
| Horizontal Tail / Vertical Tail | Draw | come Wing Definition (`Componenti.ComponenteDefinizioneSuperficie`); la deriva e un Wing ruotato di 90 gradi attorno a X, come in OpenVSP |
| Wing | Draw | `AirCoDe.Geometria.Ali.CostruttoreAla` + `Aeronautica.Ali.CordaMediaAerodinamica`; con Tip Blend nella definizione la punta e una superficie curva; LE Softness e TE Softness dicono quanto, un bordo alla volta (`Aeronautica.Ali.RaccordoEstremita`) |
| Fuselage Shape | Draw | `AirCoDe.Geometria.Fusoliera.CostruttoreCorpo` (corpo da linea superiore, linea inferiore e fianco) |
| Canopy | Draw | `AirCoDe.Geometria.Fusoliera.CostruttoreCapottina` (vetro da una curva in vista laterale; la stessa curva apre le ordinate di Wood Fuselage Structure) |
| Fuselage | Draw | `AirCoDe.Geometria.Fusoliera.CostruttoreFusoliera` (tagli normali all'asse Y di Rhino, o curve di sezione) + `Aeronautica.Fusoliera.DefinizioneFusoliera`, `CaratteristicheFusoliera` |
| Karman Fairing | Draw | `AirCoDe.Geometria.Raccordi.CostruttoreKarman` + `SuperficieInterpolata` |
| OpenVSP Wing Export | VSP | `AirCoDe.Aeronautica.OpenVsp.ScrittoreScriptVsp` + `EsecutoreVspScript` |
| OpenVSP Wing Import | VSP | `AirCoDe.Aeronautica.OpenVsp.LettoreVsp3` |
| VSPAERO Span Load | VSP | `AirCoDe.Aeronautica.OpenVsp.ScrittoreScriptVspAero.ScriviCaricoApertura` + `LettoreUscitaVspAero` + `Geometria.Aerodinamica.GeometriaCaricoApertura` |
| VSPAERO Polar | VSP | `AirCoDe.Aeronautica.OpenVsp.ScrittoreScriptVspAero.ScriviPolare` + `PolareVspAero` (tabella per `Aeronautica.Equilibrio.SolutorePlanata`); con la fusoliera, ParasiteDrag di OpenVSP in SI (`ResistenzaParassitaVsp`): il CD0 della fusoliera, meno l'attrito delle superfici dentro di lei, si aggiunge alla tabella |
| Move Group | Layout | `AirCoDe.Geometria.Posizionamento.PosizionamentoVelivolo` |
| Bake Aircraft | Layout | `AirCoDe.Geometria.Documento.LivelliVelivolo` |
| Flight Attitudes | Analysis | `AirCoDe.Aeronautica.Equilibrio.SolutoreAssetto` |
| Airfoil Polar | Analysis | `AirCoDe.Aeronautica.Xfoil.EsecutoreXfoil` (XFOIL va installato a parte) + `Diagrammi.DiagrammiProfilo`; collegata ad Airfoil Polars di Span Load, Polar e Flight Attitudes mette la resistenza di profilo di XFOIL sulle strisce di VSPAERO (`Xfoil.ResistenzaProfilo`) |
| Moment Arms | Layout | `AirCoDe.Aeronautica.Equilibrio.BracciMomento` + `Geometria.Equilibrio.GeometriaQuote` |
| Leggi Parametro | Data | `AirCoDe.Aeronautica.MasterDati.LettoreMasterDatiExcel` |
| Scrivi Parametro | Data | `AirCoDe.Aeronautica.MasterDati.ServizioScritturaParametro` |
| Material | Structure | `AirCoDe.Aeronautica.Strutture.Materiale` |
| Spar | Structure | `AirCoDe.Aeronautica.Strutture.Longherone` |
| Skin | Structure | `AirCoDe.Aeronautica.Strutture.Rivestimento` |
| Wing Loads | Structure | `AirCoDe.Aeronautica.Strutture.CalcolatoreSollecitazioni` (vettori di carico, T2, M1, Mt) + `Diagrammi.DiagrammiStruttura` + `Geometria.Strutture.GeometriaFlussi` |
| Shear Flow | Structure | `AirCoDe.Aeronautica.Strutture.SezioneAlare` + `SezioneSottile` (Navier, Jourawski, Bredt, congruenza delle celle) + `Geometria.Strutture.GeometriaFlussi` |
| Wood Wing Structure | Structure | `AirCoDe.Geometria.Strutture.CostruttoreStrutturaLegno` + `Geometria.Masse.MassaPezzo` |
| Earth Frame / Body Frame / Wind Frame | Frames | `AirCoDe.Aeronautica.Riferimenti.TerneVelivolo` + `Geometria.Riferimenti.GeometriaTerne`; quota del Wind Frame con `Aeronautica.Aerodinamica.AtmosferaIsa`; Earth e Body prendono il baricentro dalla Flight Condition del Wind Frame; Earth Frame disegna anche la traiettoria (`Aeronautica.Aerodinamica.Traiettoria`) |

### Struttura dell'ala

La disposizione dei longheroni in frazione di corda (alla radice e all'estremità), l'asse a
metà spessore del profilo e i controlli di gioco fra longherone e profilo prendono spunto da
[AutoWing (wingcad)](https://github.com/AKhmad-124/wingcad) di A. Khmad, licenza Apache 2.0.
Il codice non è copiato: le idee sono riscritte in C# con RhinoCommon ed estese a profili
qualsiasi, ali a più tratti, centine tagliate dalla superficie vera dell'ala, massa e
baricentro di ogni pezzo.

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
software, non i lavori prodotti con esso. Però se AirCoDe ti è servito, essere
citato è importante ed è un modo per ringraziarmi del lavoro fatto e del tempo
dedicato.

> Filippone, L. (2026). *AirCoDe — Aircraft Conceptual Design*.
> https://github.com/portanza/AirCoDe

Su GitHub, nel riquadro **About** in alto a destra, trovi la voce **Cite this
repository**: genera la citazione gia pronta, nel formato che ti serve. I dati
arrivano dal file [CITATION.cff](CITATION.cff).
