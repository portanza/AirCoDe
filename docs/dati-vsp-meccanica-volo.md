# Dati che VSP deve ricevere per la meccanica del volo e come AirCoDe può darglieli

Legenda: **[V]** vuol dire verificato eseguendo vspscript.exe o VSPAERO 3.57.1 nella cartella di prova. **[L]** vuol dire solo letto: guida, vsp.py, esempi ufficiali, XML dei modelli, codice di AirCoDe. Le colonne "fonte in AirCoDe" e "arriva oggi" le ho ricavate leggendo il codice: ScrittoreScriptVsp, ScrittoreScriptVspAero e i componenti.

## 1. Tabella dei dati per VSP

### Geometria
| Dato VSP (nome esatto) | Significato, unità | Serve per | Fonte in AirCoDe oggi | Arriva oggi |
|---|---|---|---|---|
| Geom WING: `Span`, `Root_Chord`, `Tip_Chord`, `Sweep`, `Sweep_Location`, `Dihedral`, `Twist`, `Twist_Location` (XSec_i) [V] | apertura e corde del tratto in m; freccia, diedro e svergolamento in gradi; posizione in frazione di corda | tutto | Wing Definition: Segment Span, Root Chord, Tip Chord, Swp/SwpLoc, Dih, TwR/TwT/TwLoc. Master 04 previsto ma non letto | sì (una superficie per volta) |
| `ChangeXSecShape(XS_FILE_AIRFOIL)` e `ReadFileAirfoil` [L] | profilo .dat per sezione | polare | Airfoil From File. Master 05 colonna File_DAT, mai letta | sì, se il profilo è collegato |
| XForm `X/Y/Z_Rel_Location`, `Y_Rel_Rotation` (calettamento), `X_Rel_Rotation` (90 per la deriva) [V] | m, deg | equilibrio | Root LE Position (sempre in m, assi Rhino convertiti in VSP), Incidence. Master 03 vuoto | sì |
| `Sym_Planar_Flag` = 2 (SYM_XZ) [V] | simmetria | geometria | Symmetric | sì |
| **Ala, orizzontale e deriva nello stesso modello** (più `AddGeom("WING")` e `ThinGeomSet`) [V i nomi] | velivolo intero | equilibrio, stabilità, derivate laterali | Horizontal Tail e Vertical Tail producono una DefinizioneAla, ma gli scrittori ne accettano una sola | **NO** |
| Geom `FUSELAGE`: `XLocPercent`, `ZLocPercent`, `Width`, `Height`, `XS_FILE_FUSE` con `SetXSecPnts`, `Length` [V, vedi §4] | sezioni della fusoliera, m | resistenza parassita, masse | MANCA | **NO** |
| Geom `PROP` [V] | elica | volo propulso | Elica.cs esiste nel dominio ma nessun componente la usa | **NO** |
| `LenUnit` (Measure) = 2 `LEN_M` [V l'enum] | il modello dichiara di essere in metri | resistenza parassita, coerenza | MANCA (resta 6, cioè adimensionale) | NO |
| `SectTess_U`, `Tess_W` [V] | infittimento del reticolo VLM | polare | Span Strips di VSPAERO Span Load | sì, solo nell'analisi |

### Riferimenti
| Dato | Significato, unità | Serve per | Fonte oggi | Arriva |
|---|---|---|---|---|
| `RefFlag` (0 MANUAL_REF, 1 COMPONENT_REF), `WingID` [V] | come si fissano Sref, bref e cref | tutti i coefficienti | costanti 1 e l'ala per nome | sì |
| `Sref`, `bref`, `cref` [V] | m², m, m | tutti i coefficienti | li ricava VSP dall'ala (con RefFlag=1) | in modo indiretto |
| `MACFlag` [V] | 1 = cref uguale alla MAC; con 0 cref = S/b, verificato | stabilità statica (margine in % di MAC) | MANCA | **NO**, quindi oggi cref = S/b |
| `Xcg`, `Ycg`, `Zcg` (nel .vspaero `X_cg`…) [V] | polo dei momenti, in m nella terna VSP. Ne dipendono Cm, le derivate in q/p/r, `SM` e `X_np` | equilibrio, stabilità, derivate | ingresso Origin del Wind Frame, un punto messo a mano. Master 02 MASS.CG.* vuoti; 08 VSP010 dice "Da verificare" | sì, ma solo come punto digitato |

### Condizione di volo
| Dato | Significato, unità | Serve per | Fonte oggi | Arriva |
|---|---|---|---|---|
| `AlphaStart`/`AlphaEnd`/`AlphaNpts` [V] | scansione dell'incidenza in gradi (predefiniti 0/10/3) | polare, equilibrio | ingresso AoA del Wind Frame; Npts è forzato a 1 | **solo AlphaStart** |
| `BetaStart`/`BetaEnd`/`BetaNpts` [V] | derapata in gradi | derivate laterali | Wind Frame Beta, con Npts=1 | sì, un punto |
| `MachStart`/`MachEnd`/`MachNpts` [V] | Mach | polare | V/340.294, cioè al livello del mare | sì, come stima |
| `ReCref`/`ReCrefEnd`/`ReCrefNpts` [V] | Reynolds su cref; conta solo per il CDo (predefinito 1e7) | polare | Reynolds(S/b) con μ fissa al livello del mare | sì, come stima |
| `Vinf` [V] | m/s (predefinito 100, pensato in ft/s) | derivate, volo propulso | Wind Frame Vinf | sì |
| `Rho` [V] | kg/m³ (predefinito **0.002377 slug/ft³**) | volo propulso, grandezze dimensionali | Wind Frame Rho (1.225 se vuoto) | sì |
| Quota e ΔT ISA [V]: VSPAERO non ha nessun ingresso per l'atmosfera | AirCoDe deve ricavarne Rho, Mach e ReCref | tutto | MANCA | NO |
| `Symmetry` [V] | deve restare 0 per le derivate laterali | derivate | non impostato (resta 0) | va bene col predefinito |
| `GroundEffectToggle`/`GroundEffect` [V] | in realtà è l'opzione `-groundheight`, che spegne il -stab | decollo e atterraggio | MANCA | NO (non prioritario) |

### Masse e inerzie
| Dato | Significato, unità | Serve per | Fonte oggi | Arriva |
|---|---|---|---|---|
| VSPAERO non ha massa né inerzie del velivolo [V]. Mass e Ixx… dell'UnsteadyGroup riguardano solo i rotori | W, Ixx… restano calcoli di AirCoDe | equilibrio, dinamica | — | — |
| Per Geom, gruppo Mass_Props: `Density` (predefinito **1**: va messo a 0), `Shell_Flag`, `Mass_Area`, `PointMass`, `CGx/CGy/CGz`, `Ixx`,`Iyy`,`Izz`,`Ixy`,`Ixz`,`Iyz`, `Mass_Prior` (questo [L]) [V] | kg/m³, kg/m², kg, m, kg·m² | baricentro, inerzie | ElementoMassa ha massa e baricentro ma **non le inerzie proprie** (esce da Wood Wing Structure). Master: solo MASS.MTOW e MASS.EMPTY | **NO** |
| Analisi `MassProp` (`Set`, `DegenSet`, `NumMassSlices`, `MassSliceDir`), che restituisce `Total_Mass`, `Total_CG`, `Total_Ixx`…`Total_Iyz` [V]; inerzie verificate con Steiner | verifica incrociata del baricentro e delle inerzie | dinamica | MANCA | NO |
| `CGGeomSet`, `CGDegenSet`, `CGUseModeFlag`, `NumMassSlice` [V i nomi, il calcolo no]. MassProp **non** aggiorna Xcg di VSPAERO [V] | baricentro calcolato da VSP | equilibrio | non usato | NO |

### Superfici mobili
| Dato | Significato, unità | Serve per | Fonte oggi | Arriva |
|---|---|---|---|---|
| `AddSubSurf(SS_CONTROL)`: `EtaFlag`, `EtaStart`, `EtaEnd`, `Length_C_Start/End`, `Surf_Type`, `LE_Flag`, `Abs_Rel_Flag`, `SE_Const_Flag` [V] | estensione e corda in frazioni | derivate di controllo | Control Surface (Start%, Width%, Depth%). Master 07: la cerniera è misurata dal LE e va convertita | sì |
| Gruppo di comando: `CreateVSPAEROControlSurfaceGroup`, `AddSelectedToCSGroup`, `DeflectionAngle`, `Surf_<id>_0_Gain`/`_1_Gain`, `ActiveFlag` [V]. Guadagni 1,−1 simmetrici [V]; 1,1 per l'alettone [L] | deflessione in gradi. **Va impostata prima di VSPAEROComputeGeometry**, altrimenti `NumberOfControlGroups = 0` [V] | equilibrio con δe; derivate `ConGrp_n` nel .stab | SuperficieMobile.DeflessioneGradi e Tipo | sì, una deflessione per gruppo |

### Profilo, stallo, stabilità
| Dato | Significato | Serve per | Fonte oggi | Arriva |
|---|---|---|---|---|
| `StallModel` (0/1), `CLMax2D`, `Clo2D` [V] | modello di stallo; centro del "bucket" del CDo | polare oltre il tratto lineare, velocità di stallo, CDo laminare | MANCA | NO |
| `UnsteadyType`: 1 `-stab`, 3 `-qstab`, 5 `-acstab`, 6 `-adjoint` [V]; 2 `-pstab` e 4 `-rstab` [L] | il .stab contiene derivate in α, β, p, q, r, Mach, U, ConGrp_n, più `SM` e `X_np` | stabilità statica, derivate | solo nel caso Steady Turn | **solo in virata** |

### Resistenza parassita (analisi ParasiteDrag) — oggi MANCA del tutto, non arriva nulla
| Dato | Note |
|---|---|
| `LengthUnit` (2 = LEN_M; **predefinito 4 = ft**), `VelocityUnit` (1 = m/s), `Vinf`, `AltLengthUnit` (1 = metrico), `Altitude`, `DeltaTemp`, `TempUnit` (0 = K), `PresUnit` (3 = Pa), `FreestreamPropChoice` (0 = US 1976), `RefFlag`/`Sref`/`WingID`, `LamCfEqnChoice`, `TurbCfEqnChoice`, `GeomSet` [V] | l'ISA di VSP è verificata a 1000 m (ρ = 1.11162) |
| Per Geom, gruppo ParasiteDragProps: `PercLam`, `FFWingEqnType`, `FFBodyEqnType`, `FFUser`, `Q`, `Roughness` [V] | per un aliante pesa soprattutto PercLam (60% laminare dimezza il Cf, verificato) |
| `AddExcrescence(nome, tipo, valore)` [V] | pattino, ruota, aerofreni |
| Contenitore `ParasiteDragSettings` (`Alt`, `VinfUnitType`, `FreestreamType`, `Set`…) [V] | gli ingressi passati a ExecAnalysis non finiscono nel .vsp3: se il file va aperto nella GUI bisogna impostare anche questi |
| Risultati `Total_CD_Total`, `Comp_CD`, `Comp_Swet`, `Comp_FineRat`, `FC_Rho`… [V] | danno il CD0 del velivolo, da sommare al CDo che VSPAERO calcola sulle superfici portanti |

### Propulsione — oggi MANCA, non arriva nulla
| Dato | Note |
|---|---|
| Geom PROP: `PropMode` (2 = PROP_DISK), `Diameter`, `NumBlade`, `ReverseFlag`, XForm [V]; che le rotazioni orientino la normale del disco l'ho solo letto [L] | dominio: Elica.cs (diametro); mancano posizione, asse e verso di rotazione |
| `FindActuatorDisk(i)`, gruppo Rotor: `RotorRPM`, `RotorCT`, `RotorCP`, `RotorHubDiameter`/`AutoHubDiaFlag` [V] | corrispondono direttamente a PuntoElica.GiriAlMinuto, CT e CP. CT e CP restano fissi, VSP non li ricalcola con J [V]. CT = 0 dà NaN [V] |
| Modo pale: `PropBladesMode`, `AutoTimeStepFlag`, `NumTimeSteps`… [V] | per il futuro (tabelle CT(J) e CP(J)) |

### Opzioni del solutore
`VSPAEROComputeGeometry` va eseguita prima di `VSPAEROSweep` [V]. `GeomSet`/`ThinGeomSet` sono fissati a SET_NONE/SET_ALL. `NCPU` diventa l'opzione `-omp`. `WakeNumIter` (nel .vspaero `WakeIters`), `NumWakeNodes`, `FarDistToggle`/`FarDist` (conviene darlo, perché la scia dell'ala deve passare sulla coda), `RedirectFile`, `StopBeforeRun` (utile nei test per controllare il .vspaero senza calcolare). Tutti [V]; oggi restano ai predefiniti.

## 2. Cosa manca, in ordine di importanza

**(a) Polare ed equilibrio della planata**
1. Il **velivolo intero** in un solo modello (ala, orizzontale, deriva): senza il piano orizzontale M_G = 0 non si può calcolare.
2. La **scansione in α** (AlphaEnd, AlphaNpts > 1). Va controllato che LettorePolareVspAero legga tutte le righe.
3. **Massa e baricentro calcolati**, per avere W e Xcg. Oggi Xcg è un punto digitato.
4. **δe come incognita dell'equilibrio**: più casi in δe, oppure la derivata ConGrp, risolvendo L = W cos γ, D = W sin γ e Cm = 0 in AirCoDe.
5. **Quota e ISA**, da cui Rho, Mach e ReCref (oggi tutto al livello del mare).
6. **CD0 completo**: il CDo di VSPAERO copre solo le superfici; fusoliera, escrescenze e laminarità vengono da ParasiteDrag.
7. `Clo2D`, `CLMax2D` e `StallModel` presi dalla polare del profilo.
8. `MACFlag = 1`.

**(b) Stabilità statica**
- Piano orizzontale nel modello.
- `UnsteadyType = 1` anche in volo rettilineo, per avere `SM` e `X_np` dal .stab.
- Xcg vero, con i due limiti avanzato e arretrato come due casi.
- `MACFlag = 1` e `FarDist`.
- Il contributo della fusoliera al Cm_α: con le sole superfici sottili non c'è. Il calcolo misto spessa/sottile l'ho solo letto, non provato.

**(c) Derivate e dinamica**
- Deriva nel modello, `Symmetry = 0`, scansione in β.
- `UnsteadyType` 1 più 3 (`-qstab`, che dà q + α̇).
- Guadagni dell'alettone verificati.
- **Inerzie Ixx, Iyy, Izz, Ixz**: mancano ovunque (dominio e master).
- Conversione dalla terna VSP agli assi corpo: Ixz non cambia segno, Ixy e Iyz sì.
- Calcolo dei modi propri in AirCoDe.

**(d) Volo propulso**
- Oggetto elica completo: posizione, asse, verso, mozzo.
- Per ogni V, CT e CP presi da `Elica.SpintaA(V, rho)`.
- Il **momento della spinta va aggiunto da AirCoDe**: non entra in CMytot [V].
- In modo disco CDtot non contiene la spinta [V].
- Motore (MotoreAlternativo).
- Righe del master sulla propulsione.

## 3. Dove deve nascere ogni dato mancante

| Dato | Dove nasce |
|---|---|
| Posizione e calettamento di ala, orizzontale e deriva | **Master 03_POSIZIONAMENTO**: le colonne E/F/G/I ci sono già ma sono vuote. LettoreMasterDatiExcel legge solo fogli con "Codice" e "Valore": serve un lettore per i fogli tabellari 03, 04, 07 e 09 |
| Velivolo intero | **Componente nuovo "Aircraft"**: il velivolo è un oggetto reale. Assembla ala, orizzontale, deriva, fusoliera, elica e masse, e alimenta uno scrittore con più Geom |
| Fusoliera | **Componente "Fuselage"**, che parte dalla SubD (vedi §4) |
| Elica (e motore) | **Componente "Propeller"** sul dominio Elica, eventualmente con "Engine" (MotoreAlternativo): entrambi sono oggetti reali. Master: righe PROP.* nuove in 02 (diametro, posizione, asse, verso, numero di pale, Pmax, giri) e VSP011 in 08 |
| Masse concentrate (pilota, zavorra, strumenti, carrello) | **Componente "Point Mass"**, perché sono oggetti reali: restituisce ElementoMassa con massa, posizione e inerzie proprie. Master: un foglio nuovo con l'elenco delle masse (nome, m, x, y, z, Ixx…Ixz) |
| Massa totale, baricentro, inerzie | **Calcolati da AirCoDe** con un'operazione reale, "Mass Properties": somma degli ElementoMassa con Steiner. Va aggiunta a ElementoMassa l'inerzia propria (rivestimenti come gusci, longheroni come travi). Il controllo incrociato si fa con MassProp di VSP. Nota: i componenti del baricentro sono stati tolti nel commit f3929bc. Va deciso se l'operazione unica soddisfa il criterio |
| Quota e ΔT ISA | **Master 09** (colonne nuove Quota, ΔT_ISA). In AirCoDe come ingresso del Wind Frame (proprietà della CorrenteAsintotica), che calcola ρ, μ e a. Non è un componente nuovo |
| Scansioni α e β, UnsteadyType, deflessioni per gruppo, StallModel | **Master 09**: colonne nuove α iniziale, α finale e numero di punti, β, δ per gruppo, stabilità sì/no. La deflessione del caso va spostata dal 07 (che contiene l'escursione massima) al 09. In GH: **generalizzare VSPAERO Span Load** in un'unica analisi VSPAERO che restituisca polare, carico e .stab. Il punto singolo è un caso particolare della scansione, quindi non serve un componente in più |
| `Clo2D`, `CLMax2D` | Calcolati dalla polare del profilo (XFoil) al Re di volo; **master 05_PROFILI**, colonne nuove |
| PercLam, Q, formula FF | **Master 04** (per superficie) e **06** (fusoliera), colonne nuove. Escrescenze in un elenco nel master. "Parasite Drag" come operazione reale |
| Equilibrio della planata, modi propri | **Calcolati da AirCoDe** sui coefficienti di VSP (operazioni "Glide Trim" e, più avanti, "Dynamic Modes") |
| MACFlag=1, LenUnit=2, LengthUnit=2, unità SI, Density=0 | Costanti negli scrittori; una riga in 08 |
| 08_OPENVSP | Aggiornare gli stati di VSP002–VSP009 (sono già nel codice) e aggiungere righe per multi-Geom, riferimenti/MAC, scansione, .stab, MassProp, ParasiteDrag e PROP |

## 4. La fusoliera

- **Nei modelli dell'utente non c'è.** MDM-01.vsp3 non ha Geom; MDM-01_ala.vsp3 contiene solo l'ala. Nel master MDM R00, il foglio 06 ha 10 stazioni XS_FILE_FUSE vuote e L = 7.38. Le STL di terzi in semifox-model_files (fuselage1–7) si possono usare solo come riferimento.
- **VSP non legge né SubD né NURBS di Rhino: serve la Geom FUSELAGE.** Strada consigliata: SubD in Rhino → componente **Fuselage** in GH2, che taglia la SubD con N piani normali all'asse X e campiona ogni sezione → script VSP: `AddGeom("FUSELAGE")`, `InsertXSec`/`CutXSec` fino a N sezioni, `ChangeXSecShape(xsecsurf, i, XS_FILE_FUSE)`, `SetXSecPnts(xsec, punti)`, `Length`, `XLocPercent` e `ZLocPercent` per sezione.
- **Verificato con vspscript** ((cartella di prova)/dati-vsp/fus/fus.vspscript):
  - una FUSELAGE nuova ha 5 sezioni; XS_FILE_FUSE vale 6;
  - i punti devono stare **nel piano XY, chiusi, dal punto destro verso il basso, poi il fianco e sopra**; altrimenti si ha l'errore 22;
  - con un'ellisse 0.6 × 1.0 VSP ha impostato da solo Width = 0.6, Height = 1, Area = 0.470;
  - la posizione delle sezioni è `XLocPercent`, in frazione di `Length`.
  - `ReadFileXSec` (file .fxs) l'ho solo letto.
- Le stazioni vanno **derivate** dalla SubD, non fissate: la SubD nasce dai parametri del master (lunghezza, larghezza e altezza massime, posizione), coerente con la cascata parametrica.
- **Uso in VSP.** Subito: ParasiteDrag (FFBodyEqnType, PercLam, Q; Swet e L/D li calcola VSP [V]) e massa di guscio (`Shell_Flag`, `Mass_Area`, `Density = 0` [V]). In VSPAERO come corpo spesso (`GeomSet`) insieme alle superfici sottili: possibile secondo la documentazione [L], da provare prima di affidarci il Cm della fusoliera.

## 5. Divergenze da sanare prima del confronto

1. **Due master diversi.** Quello del repo (R07) è del **K 8 B**: S 14.15, b 15, MTOW 310, fusoliera 7, baricentro 247–420 mm. MDM-01_Master_R00 è dell'MDM (S 12.34, b 14, c_r 1.308, m 530, L 7.38, baricentro 213–379 mm dietro il DP). Nelle note dell'R00 restano però dati del K 8 B: b 15, HT 2.78 con corda 0.88, "7000 mm Stahlrohrgerüst" (traliccio in tubi d'acciaio), goe533/532.
2. **Profilo.** Il .vsp3 usa Coanda 3 al 7%; il master NACA 64(1)-412; gli appunti NACA 64(2)-415. Lo script di AirCoDe (MDM-01_ala.vspscript) carica naca64012, che è simmetrico.
3. **Pianta.** Il .vsp3 è un trapezio unico con c_t 0.455, ricavato da S e b, e MAC 0.950. Il master parla di una pianta a due tratti con MAC 0.971 e c_t vuota. Lo script di AirCoDe del 21 dicembre ha due tratti (1.72 → 0.58 → 0.18), S ≈ 15.7, X_Rel 2.54 e incidenza 1°: non è coerente con S = 12.34. È l'unica traccia del canvas che ho visto; il canvas non l'ho ispezionato.
4. **Corda di riferimento.** Gli appunti (R18/R19) e VSP con RefFlag=1 usano S/b = 0.8815; il master usa la MAC 0.971. Per Cm e margine statico va scelta una sola.
5. **Polo dei momenti.** Il .polar salvato ha i momenti attorno a X = 0 (bordo d'attacco di radice). Gli appunti ragionano dall'AC al baricentro. Vanno allineati: origine VSP = DP?
6. **Unità.** MDM-01_ala.vspaero ha ancora i predefiniti imperiali: Rho 0.002377, Vinf 100, ReCref 1e7 (al volo circa 1.5–2e6). ParasiteDrag è in ft con quota 20000. LenUnit vale 6.
7. **Terne.** 13_RIFERIMENTI (Rhino +X a poppa, +Y a destra) non coincide con il codice (Rhino X a sinistra del pilota, Y verso coda; TerneVelivolo verificata su VSPAERO). Inoltre Root LE Position è in m, mentre l'Origin del Wind Frame è in unità del documento.
8. **Errori nel master.** In 06 la formula x/L divide per '02_PARAMETRI'!F16..F24 invece che per F15. In 07 la cerniera è misurata dal LE mentre AirCoDe vuole la profondità dal TE, e la colonna "Deflessione" contiene l'escursione massima.
9. **Contenuto dei modelli.** Coda (S_H 1.873, b_H 3.16, l_h 4), deriva (S_V 1.123), fusoliera e massa 530 kg ci sono negli appunti e nel master R00, ma in nessun .vsp3. Per confrontare gli appunti con VSP bisogna prima rigenerare il modello completo.

## File
- Uscite di prova (vspscript): (cartella di prova)/dati-vsp/ (out_ingressi.txt, out_cont.txt, fus/fus.vspscript)
- Modelli dell'utente, solo letti: MDM-01/MDM-01_ala.vsp3, MDM-01/MDM-01_ala.vspaero, MDM-01/MDM-01_ala.vspscript

Non ho modificato nulla nel repo né nei file dell'utente.