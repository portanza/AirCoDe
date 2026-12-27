# AirCoDe e OpenVSP: chi fa che cosa

Aggiornato al 24 dicembre 2026.

## In breve

- **Il progettista** disegna il velivolo e sceglie la condizione di volo in Grasshopper.
- **AirCoDe** passa geometria e condizione di volo a VSPAERO, il solutore aerodinamico di OpenVSP.
- **VSPAERO** calcola portanza, resistenza e momenti.
- **AirCoDe** aggiunge peso e forze d'inerzia, cerca l'equilibrio e disegna i risultati in Rhino.

VSPAERO non conosce la massa del velivolo e non cerca l'equilibrio. Risponde a una sola domanda: *con questa forma e questa corrente, quali forze aerodinamiche nascono?*

## Che cosa AirCoDe dà a VSPAERO

| Dato | Dove si imposta |
|---|---|
| Forma di ala, piano orizzontale e deriva | `Wing Definition`, `Horizontal Tail`, `Vertical Tail` |
| Profili alari | `Airfoil From File` |
| Alettoni, equilibratore, timone e loro angoli | `Control Surface` |
| Velocità, quota, incidenza, derapata | `Wind Frame` |
| Baricentro, attorno a cui si calcolano i momenti | `Wind Frame`, ingresso `Origin` |
| Rollio e beccheggio, da cui nasce la virata | `Earth Frame` |

Tre cose le ricava AirCoDe da solo:

- densità dell'aria, numero di Mach e numero di Reynolds, dalla quota e dalla velocità;
- superficie, apertura e corda media (S/b), dalla forma dell'ala;
- velocità di rotazione in virata, dall'angolo di rollio.

## Che cosa VSPAERO restituisce

- Portanza, resistenza e momenti di ogni superficie.
- Distribuzione della portanza lungo l'apertura.
- Effetto di incidenza, derapata, rotazioni e comandi su forze e momenti (le *derivate di stabilità*).
- Punto neutro e margine statico.

## Che cosa aggiunge AirCoDe

| Calcolo | Componente |
|---|---|
| Equilibrio in planata: incidenza, equilibratore, pendenza di discesa | `Glide Trim` |
| Assetti di equilibrio, virata compresa | `Flight Attitudes` |
| Efficienza massima, discesa minima, stallo e altri diagrammi | `Diagrams` |
| Resistenza dei profili, calcolata con XFOIL | `Airfoil Polar` |
| Taglio, momento flettente e torcente lungo l'ala | `Wing Loads`, in AirCoDe Pro |
| Flussi di taglio nella struttura | `Shear Flow`, in AirCoDe Pro |
| Resistenza dell'attacco fra ala e fusoliera | `Wing Loads`, con l'attacco di `Wing Joint`, in AirCoDe Pro |
| Massa e baricentro del velivolo, dalla somma dei pezzi | `Centre of Gravity` |

## Che cosa manca

1. **Portanza della fusoliera.** È piccola e non si conta. Il suo momento, che toglie un po' di stabilità, invece c'è: VSPAERO non lo calcola, lo aggiunge AirCoDe con una formula (teoria di Munk) quando nella definizione c'è il componente `Fuselage`. La resistenza è solo in `VSPAERO Polar`.
2. **Massa completa.** `Centre of Gravity` somma i pezzi presenti nella definizione. Ciò che non è disegnato (rivestimenti, strumenti, comandi, carrello) va aggiunto con `Part Mass`, altrimenti il totale è più basso del vero.
3. **Momenti d'inerzia.** Servono per studiare come il velivolo si muove nel tempo.
4. **Elica e motore.** Il volo propulso è rimandato a una fase successiva.
5. **Stallo.** VSPAERO non lo vede: ad alta incidenza la sua portanza è troppo alta. Vanno guardate le polari di XFOIL.

## Dati dell'MDM-01 da mettere d'accordo

Le fonti non coincidono. Finché resta così, il confronto fra VSPAERO e gli appunti non può tornare.

| Dato | Manuale di volo | Appunti | File Grasshopper |
|---|---|---|---|
| Superficie alare | 12,34 m² | 12,34 m² | 15,77 m² |
| Profilo | NACA 64₁-412 | NACA 64₂-415 | NACA 64-012 e altri |
| Massa massima | 530 kg | 530 kg | 530 kg |

I codici e i nomi interni di OpenVSP non sono in questa pagina: stanno nel codice, in `ScrittoreScriptVspAero.cs`.
