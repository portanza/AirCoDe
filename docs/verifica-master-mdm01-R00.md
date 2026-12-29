MASTER R00: CORREZIONI CERTE, VOCI DA DECIDERE E DATI MANCANTI

Ho ricontrollato ogni cella. Il master è MDM-01/Documentazione/MDM-01_Master_R00.xlsx, letto con openpyxl in python -I; il dump completo è in (cartella di prova)/r00_dump.txt. Non ho modificato nessun file.

Sulle fonti ho riletto queste pagine:
- **Manuale di volo (FM):** testo, PDF p.1 e p.6-13, p.46; trittico a PDF p.9.
- **Wartungshandbuch (manuale di manutenzione, WH):** immagini di Seite 1, 5, 6, 7 e 18 (PDF p.1, 5, 6, 7, 22).

Una precisazione sulle pagine del FM. Il paragrafo § 1.4 comincia a pag. 1.2 (PDF p.6). La tabella "Main technical data" (dati tecnici principali) è a pag. 1.4 (PDF p.8).

---

## A) CORREZIONI CERTE

| Foglio | Cella | Valore attuale | Valore nuovo (sintesi) | Motivo | Fonte |
|---|---|---|---|---|---|
| 06_FUSOLIERA | E5:E13 | x/L divisa per '02_PARAMETRI'!F16…F24 | stessa formula divisa per '02_PARAMETRI'!$F$15 | Il riferimento è scorso di una riga per stazione: E5 divide per la MTOW, E10 per la MSC; lo stesso accade nelle altre. Il significato di F15 resta una voce B (B4). | formula errata |
| 06_FUSOLIERA | P4 | nota del K 8 B: 7000 mm, 600 mm, 1460 mm, Stahlrohrgerüst (traliccio in tubi d'acciaio), Kufe (pattino) | "nessuna sezione di fusoliera quotata" + struttura MDM | È un residuo del K 8 B. Il Fox è una monoscocca a sandwich con deriva integrata e carrello fisso carenato. | FM § 1.4 pag. 1.3 (PDF p.7); FM § 1.5 (PDF p.9); WH Seite 7 |
| 04_SUPERFICI_PORTANTI | Q4 | "corda 1300 mm alla mezzeria" | corda 1308 mm | 1300 mm è la corda del K 8 B. Il FM non dice dove si trova la corda di radice (vedi B2). | FM pag. 1.4 (PDF p.8); WH Seite 6 |
| 04 | Q6 | "corda 900 mm a 4500 mm… pannello esterno 3000 mm" | testo standard di stazione libera, uguale a Q5 e Q7 | K 8 B: 4500 + 3000 = 7500 mm di semiapertura | FM pag. 1.4: Span 14.00 m |
| 04 | Q8 | "corda 500 mm a semiapertura 7500 mm" | semiapertura 7000 mm = b/2; corda d'estremità non in fonte | K 8 B; la nota contraddice F8 = 7 | FM pag. 1.4 (PDF p.8); WH Seite 6 |
| 04 | Q9 | "corda 880 mm, parte fissa 500…" | corda non in fonte | K 8 B | FM pag. 1.4; WH Seite 6 |
| 04 | Q10 | "450 mm, 1390, 2780 mm, 1,85 m2" | semiapertura 1580 = 3160/2; S_h 1,873 | K 8 B; la nota contraddice F10 = 1.58 | FM pag. 1.4 (PDF p.8); WH Seite 6 |
| 05_PROFILI | H4 | URL goe533 | vuota | collegamento al Gö 533 del K 8 B | FM pag. 1.4: profilo NACA 64₁-412 |
| 05_PROFILI | H5 | URL goe532 | vuota | collegamento al Gö 532 del K 8 B | idem |
| 07_SUPERFICI_MOBILI | O4 | nota dell'alettone | stessa nota + escursioni +22/-17 | Escursioni ufficiali; scritte nella colonna Note perché la convenzione di J è una voce B (B6). | FM pag. 1.2 (PDF p.6); WH Seite 18 § 2.2.2 (PDF p.22); WH Seite 7 Abb. 1 sez. C-C |
| 07 | O5 | vuota | escursione equilibratore ±25 e metodo di misura | dato ufficiale | WH Seite 18 § 2.2.2; WH Seite 7 vista W e nota |
| 07 | O6 | vuota | escursione timone 30 +1/-2 | dato ufficiale | WH Seite 7 Abb. 1 sez. A-A |
| 07 | O7 | nota dell'aerofreno | aggiunto il tipo Schempp-Hirth a piastra | precisazione di fonte | FM pag. 1.2 (PDF p.6); FM § 7.7 (PDF p.46) |
| 07 | O8 | "Opzionale per nuovi velivoli." | "le fonti non citano flap" | Residuo del modello generico. L'eliminazione della riga resta una voce B. | FM pag. 1.2 (PDF p.6); WH Seite 7 e Seite 18 |
| 07 | N4, N5, N6, N7 | vuote | codici di fonte | Le note citano FM e WH ma la colonna Fonte è vuota. | 12_FONTI |
| 02_PARAMETRI | M10 | "Pianta a due tratti a forte rastremazione…" | citazione testuale di FM e WH, senza l'interpretazione "due tratti" | "Two-panel" (FM) e "Zweiteilig" (WH, it.: in due parti) indicano due semiali. Il WH dice anche "trapezförmig" (it.: trapezoidale). | FM pag. 1.2 (PDF p.6); WH Seite 5 |
| 02 | D21 | "Corda media standard (ala rettangolare equivalente)" | aggiunto "aerodinamicamente" | traduzione fedele della nota (1) del FM | FM pag. 1.4 nota (1) (PDF p.8) |
| 02 | M21 | "Flight Manual 1.4." | definizione + WH + legame con i limiti di baricentro in % MSC | tracciabilità | FM pag. 1.4 (PDF p.8); FM § 2.7 (PDF p.13); WH Seite 6 |
| 12_FONTI | F11, F12 | MDM-01\\… | MDM-01\\Documentazione\\… | percorso sbagliato: i file sono in Documentazione | verifica sul disco |
| 12 | D11 | vuota | Zakład Remontów i Produkcji Sprzętu Lotniczego Edward Margański, Bielsko-Biała | autore mancante | FM PDF p.1 |
| 12 | D12 | vuota | Segelflugzeug- Reparatur- und Herstellungsbetrieb Edward Margański (it.: officina di riparazione e costruzione di alianti) | autore mancante | WH Seite 1 |
| 12 | J12, K12, I12 | "Da leggere" / nota / "07" | "Disponibile" / contenuto reale del PDF / "07;13" | Il WH è stato letto: il PDF ha 22 pagine, fino a Seite 18. | WH PDF |
| 13_RIFERIMENTI | C7, I7 | DP "per il bordo d'entrata dell'ala"; "Flight Manual 1.4, nota (2)." | aggiunta "alla centina di radice" e i codici di fonte | Il WH precisa la posizione del DP. | FM pag. 1.4 nota (2) (PDF p.8); WH Seite 6 |
| 01_STEP | I4 | "Fatto" | "Completato" | La convalida di I4:I23 non ammette "Fatto". | convalida dati del foglio |

Ci sono due correzioni strutturali certe che non sono valori di cella, quindi non sono nel JSON:
- **07 convalida dati:** l'elenco "No,Sì" copre L4:M8 per errore e va ristretto a M4:M8. La colonna L (Gruppo controllo) contiene Aileron, Elevator, Rudder…
- **06 convalida dati:** su O4:O13 (colonna Fonte) c'è l'elenco "No,Sì,Da verificare", che rifiuta i codici SRC.*. Va tolta o sostituita con l'elenco dei codici di 12_FONTI.

```json
[
{"foglio":"06_FUSOLIERA","cella":"E5","attuale":"=IF(OR(D5=\"\",'02_PARAMETRI'!F16=\"\"),\"\",D5/'02_PARAMETRI'!F16)","nuovo":"=IF(OR(D5=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D5/'02_PARAMETRI'!$F$15)","motivo":"riferimento relativo scorso: divide per MASS.MTOW invece che per FUS.GEO.LENGTH","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E6","attuale":"=IF(OR(D6=\"\",'02_PARAMETRI'!F17=\"\"),\"\",D6/'02_PARAMETRI'!F17)","nuovo":"=IF(OR(D6=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D6/'02_PARAMETRI'!$F$15)","motivo":"divide per MASS.EMPTY","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E7","attuale":"=IF(OR(D7=\"\",'02_PARAMETRI'!F18=\"\"),\"\",D7/'02_PARAMETRI'!F18)","nuovo":"=IF(OR(D7=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D7/'02_PARAMETRI'!$F$15)","motivo":"divide per MASS.CG.X","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E8","attuale":"=IF(OR(D8=\"\",'02_PARAMETRI'!F19=\"\"),\"\",D8/'02_PARAMETRI'!F19)","nuovo":"=IF(OR(D8=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D8/'02_PARAMETRI'!$F$15)","motivo":"divide per MASS.CG.Y","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E9","attuale":"=IF(OR(D9=\"\",'02_PARAMETRI'!F20=\"\"),\"\",D9/'02_PARAMETRI'!F20)","nuovo":"=IF(OR(D9=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D9/'02_PARAMETRI'!$F$15)","motivo":"divide per MASS.CG.Z","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E10","attuale":"=IF(OR(D10=\"\",'02_PARAMETRI'!F21=\"\"),\"\",D10/'02_PARAMETRI'!F21)","nuovo":"=IF(OR(D10=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D10/'02_PARAMETRI'!$F$15)","motivo":"divide per WNG.GEO.MSC","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E11","attuale":"=IF(OR(D11=\"\",'02_PARAMETRI'!F22=\"\"),\"\",D11/'02_PARAMETRI'!F22)","nuovo":"=IF(OR(D11=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D11/'02_PARAMETRI'!$F$15)","motivo":"divide per HT.GEO.SPAN","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E12","attuale":"=IF(OR(D12=\"\",'02_PARAMETRI'!F23=\"\"),\"\",D12/'02_PARAMETRI'!F23)","nuovo":"=IF(OR(D12=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D12/'02_PARAMETRI'!$F$15)","motivo":"divide per HT.GEO.AREA","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"E13","attuale":"=IF(OR(D13=\"\",'02_PARAMETRI'!F24=\"\"),\"\",D13/'02_PARAMETRI'!F24)","nuovo":"=IF(OR(D13=\"\",'02_PARAMETRI'!$F$15=\"\"),\"\",D13/'02_PARAMETRI'!$F$15)","motivo":"divide per VT.GEO.AREA","fonte":"formula errata"},
{"foglio":"06_FUSOLIERA","cella":"P4","attuale":"Il disegno tre viste riporta sei sezioni di fusoliera siglate A-F ... Lunghezza fuori tutto 7000 mm, larghezza massima 600 mm alla sezione C, altezza totale del velivolo 1460 mm. Struttura: Stahlrohrgerust ... Kufe (pattino).","nuovo":"Nessuna sezione di fusoliera quotata nelle fonti ufficiali (FM 1.5 trittico, PDF p.9; WH Seite 7 Abb. 1): stazioni da rilievo, affidabilita C. Fusoliera monoscocca a sandwich con deriva integrata; carrello fisso carenato con ruota principale e ruotino di coda (FM 1.4, pag. 1.3, PDF p.7).","motivo":"nota del K 8 B (traliccio in tubi d'acciaio, pattino, 7000 mm) senza rapporto con l'MDM-1","fonte":"FM pag. 1.3 (PDF p.7) e 1.5 (PDF p.9); WH Seite 7"},
{"foglio":"04_SUPERFICI_PORTANTI","cella":"Q4","attuale":"Radice: corda 1300 mm alla mezzeria.","nuovo":"Radice: corda 1308 mm (FM 1.4, pag. 1.4, PDF p.8; WH Seite 6). La posizione lungo l apertura della corda di radice non e indicata nelle fonti.","motivo":"1300 mm e la corda del K 8 B","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"04_SUPERFICI_PORTANTI","cella":"Q6","attuale":"Cambio di rastremazione: corda 900 mm a 4500 mm dalla mezzeria. Il pannello esterno misura 3000 mm.","nuovo":"Stazione intermedia libera: posizione e corda calcolate dal modello parametrico fra le stazioni con dato di fonte.","motivo":"quote della pianta del K 8 B (4500+3000 = 7500 mm)","fonte":"FM pag. 1.4 (PDF p.8): Span 14.00 m"},
{"foglio":"04_SUPERFICI_PORTANTI","cella":"Q8","attuale":"Estremita: corda 500 mm a semiapertura 7500 mm.","nuovo":"Estremita: semiapertura 7000 mm = b/2 (b = 14,00 m, FM 1.4, PDF p.8; WH Seite 6). Corda di estremita non riportata nelle fonti ufficiali.","motivo":"dati del K 8 B, in contrasto con F8 = 7","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"04_SUPERFICI_PORTANTI","cella":"Q9","attuale":"Radice del piano orizzontale: corda 880 mm. La parte fissa misura 500 mm, quindi la corda dell equilibratore e 380 mm.","nuovo":"Radice del piano orizzontale: corda non riportata nelle fonti ufficiali (FM 1.4, PDF p.8; WH Seite 6).","motivo":"coda orizzontale del K 8 B","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"04_SUPERFICI_PORTANTI","cella":"Q10","attuale":"Estremita: corda 450 mm, semiapertura 1390 mm. Apertura totale del piano orizzontale 2780 mm, superficie circa 1,85 m2.","nuovo":"Estremita: semiapertura 1580 mm = b_h/2 (b_h = 3,160 m, superficie 1,873 m2: FM 1.4, PDF p.8; WH Seite 6). Corda di estremita non riportata nelle fonti ufficiali.","motivo":"dati del K 8 B, in contrasto con F10 = 1.58 e con 02 F22/F23","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"05_PROFILI","cella":"H4","attuale":"http://airfoiltools.com/airfoil/details?airfoil=goe533-il","nuovo":"","motivo":"collegamento al Goettingen 533 del K 8 B su una riga NACA 64(1)-412","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"05_PROFILI","cella":"H5","attuale":"http://airfoiltools.com/airfoil/details?airfoil=goe532-il","nuovo":"","motivo":"collegamento al Goettingen 532 del K 8 B su una riga NACA 64(1)-412","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"O4","attuale":"Flight Manual 1.4: alettone Frise a corda costante, in due pannelli, bilanciato, 7 cerniere.","nuovo":"Flight Manual 1.4, pag. 1.2 (PDF p.6): alettone Frise a corda costante, di grande apertura, in due pannelli, bilanciato in massa, 7 cerniere. Escursione massima (WH Seite 18 par. 2.2.2 e Seite 7 Abb. 1 sez. C-C): verso l alto 22 deg +/- 1 (66 +/- 3 mm), verso il basso 17 deg +/- 1 (52 +/- 3 mm).","motivo":"escursioni ufficiali mancanti; scritte in nota finche la convenzione della colonna J non e decisa","fonte":"FM pag. 1.2 (PDF p.6); WH Seite 18 (PDF p.22) e Seite 7 (PDF p.7)"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"O5","attuale":"","nuovo":"Escursione massima (WH Seite 18 par. 2.2.2 e Seite 7 Abb. 1 vista W): 25 deg +/- 1 verso l alto e 25 deg +/- 1 verso il basso (100 +/- 4 mm). Misura fra un punto sul bordo d attacco del piano orizzontale e la parte anteriore sporgente dell equilibratore, a equilibratore neutro (WH Seite 7). Trim a molla (FM 1.4, pag. 1.3, PDF p.7).","motivo":"escursioni ufficiali mancanti","fonte":"WH Seite 18 (PDF p.22) e Seite 7 (PDF p.7); FM pag. 1.3 (PDF p.7)"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"O6","attuale":"","nuovo":"Escursione massima (WH Seite 7 Abb. 1 sez. A-A): 30 deg +1/-2 a destra e a sinistra (315 +10/-20 mm). Comando a cavi (FM 1.4, pag. 1.3, PDF p.7).","motivo":"escursioni ufficiali mancanti","fonte":"WH Seite 7 (PDF p.7); FM pag. 1.3 (PDF p.7)"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"O7","attuale":"Flight Manual 1.4: aerofreno a lama singola, solo sul dorso.","nuovo":"Flight Manual 1.4, pag. 1.2 (PDF p.6): aerofreno a lama singola (monoplate), solo sul dorso dell ala; par. 7.7 (PDF p.46): tipo Schempp-Hirth a piastra. Dimensioni ed escursione non riportate nelle fonti.","motivo":"precisazione di fonte","fonte":"FM pag. 1.2 (PDF p.6); FM par. 7.7 (PDF p.46)"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"O8","attuale":"Opzionale per nuovi velivoli.","nuovo":"Le fonti ufficiali non citano flap: FM 1.4, pag. 1.2 (PDF p.6) descrive solo alettone Frise e aerofreno; WH Seite 7 Abb. 1 e Seite 18 danno escursioni solo per alettone, equilibratore e timone. Riga da eliminare o da tenere disattivata (decisione utente).","motivo":"nota del modello generico senza riscontro sull'MDM-1","fonte":"FM pag. 1.2 (PDF p.6); WH Seite 7 e Seite 18"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"N4","attuale":"","nuovo":"SRC.MDM.001;SRC.MDM.002","motivo":"fonte mancante (la nota cita FM e WH)","fonte":"12_FONTI"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"N5","attuale":"","nuovo":"SRC.MDM.002","motivo":"fonte mancante (escursioni dal WH)","fonte":"12_FONTI"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"N6","attuale":"","nuovo":"SRC.MDM.002","motivo":"fonte mancante (escursioni dal WH)","fonte":"12_FONTI"},
{"foglio":"07_SUPERFICI_MOBILI","cella":"N7","attuale":"","nuovo":"SRC.MDM.001","motivo":"fonte mancante (la nota cita il FM)","fonte":"12_FONTI"},
{"foglio":"02_PARAMETRI","cella":"M10","attuale":"Non riportata nel Flight Manual. Pianta a due tratti a forte rastremazione: servono quote dai disegni o dal rilievo.","nuovo":"Non riportata nelle fonti ufficiali (FM 1.4, PDF p.8; WH Seite 6). Pianta: FM pag. 1.2 (PDF p.6) 'Two-panel planform of considerable taper'; WH Seite 5 'Zweiteilig, trapezfoermig, stark verjuengt' (in due parti, trapezoidale, fortemente rastremata). Servono quote dal rilievo.","motivo":"'due tratti' e un'interpretazione: 'two-panel' e 'zweiteilig' indicano due semiali","fonte":"FM pag. 1.2 (PDF p.6); WH Seite 5 (PDF p.5)"},
{"foglio":"02_PARAMETRI","cella":"D21","attuale":"Corda media standard (ala rettangolare equivalente)","nuovo":"Corda media standard MSC (corda dell ala rettangolare aerodinamicamente equivalente)","motivo":"traduzione fedele della definizione del FM","fonte":"FM pag. 1.4 nota (1) (PDF p.8)"},
{"foglio":"02_PARAMETRI","cella":"M21","attuale":"Flight Manual 1.4.","nuovo":"Flight Manual 1.4, PDF p.8, nota (1): 'chord of aerodynamically equivalent rectangular wing'. WH Seite 6: 'Mittlere Fluegeltiefe' (corda media dell ala) 0,971 m. I limiti di baricentro in volo 22-39 % MSC (FM 2.7, PDF p.13) sono riferiti a questa corda.","motivo":"tracciabilita della definizione","fonte":"FM pag. 1.4 (PDF p.8) e 2.7 (PDF p.13); WH Seite 6"},
{"foglio":"12_FONTI","cella":"F11","attuale":"MDM-01\\FlughandbuchFox_BO-28-2023-MDM-1-FOX_ENrev8-komprimiert.pdf","nuovo":"MDM-01\\Documentazione\\FlughandbuchFox_BO-28-2023-MDM-1-FOX_ENrev8-komprimiert.pdf","motivo":"percorso errato: il file e in Documentazione","fonte":"verifica su disco"},
{"foglio":"12_FONTI","cella":"F12","attuale":"MDM-01\\19961200_Wartungshandbuch_Teil1.pdf","nuovo":"MDM-01\\Documentazione\\19961200_Wartungshandbuch_Teil1.pdf","motivo":"percorso errato: il file e in Documentazione","fonte":"verifica su disco"},
{"foglio":"12_FONTI","cella":"D11","attuale":"","nuovo":"Zaklad Remontow i Produkcji Sprzetu Lotniczego Edward Marganski, Bielsko-Biala (Polonia); traduzione T. Zbos","motivo":"autore mancante","fonte":"FM PDF p.1"},
{"foglio":"12_FONTI","cella":"D12","attuale":"","nuovo":"Segelflugzeug- Reparatur- und Herstellungsbetrieb Edward Marganski, Bielsko-Biala; redatto da J. Biskup, traduzione C. Ortner e A. Zientek","motivo":"autore mancante","fonte":"WH Seite 1 (PDF p.1)"},
{"foglio":"12_FONTI","cella":"J12","attuale":"Da leggere","nuovo":"Disponibile","motivo":"il WH e stato letto","fonte":"WH PDF"},
{"foglio":"12_FONTI","cella":"K12","attuale":"PDF scansionato: testo non estraibile, serve lettura visiva.","nuovo":"PDF scansionato di 22 pagine (Seite 1-18 del Teil 1, Ausgabe III dicembre 1996, Werknummer 231): testo non estraibile, lettura visiva. Mancano i capitoli successivi a Seite 18.","motivo":"contenuto reale del PDF","fonte":"WH PDF"},
{"foglio":"12_FONTI","cella":"I12","attuale":"07","nuovo":"07;13","motivo":"il WH e ora citato anche da 13_RIFERIMENTI I7","fonte":"13_RIFERIMENTI"},
{"foglio":"13_RIFERIMENTI","cella":"C7","attuale":"Datum Plane (DP): piano verticale per il bordo d entrata dell ala","nuovo":"Datum Plane (DP): piano verticale per il bordo d entrata dell ala alla centina di radice","motivo":"il WH precisa la posizione","fonte":"WH Seite 6 (PDF p.6)"},
{"foglio":"13_RIFERIMENTI","cella":"I7","attuale":"Flight Manual 1.4, nota (2).","nuovo":"SRC.MDM.001, FM 1.4 nota (2), PDF p.8; SRC.MDM.002, WH Seite 6: 'Bezugsebene = Fluegelvorderkante an der Wurzelrippe' (piano di riferimento = bordo d entrata dell ala alla centina di radice).","motivo":"codice di fonte e pagina mancanti","fonte":"FM pag. 1.4 (PDF p.8); WH Seite 6"},
{"foglio":"01_STEP","cella":"I4","attuale":"Fatto","nuovo":"Completato","motivo":"valore non ammesso dalla convalida di I4:I23","fonte":"convalida dati del foglio"}
]
```

Note per chi applica:
- **Testo senza accenti:** nel JSON ho tolto accenti e segni diacritici, come fanno già le note esistenti (per esempio "Estremita", "Margański" scritto Marganski). Si possono ripristinare.
- **Ricalcolo:** il file ha fullCalcOnLoad=1 e nessun valore in cache. Dopo la scrittura va aperto e salvato in Excel.
- **Revisione:** conviene registrare queste modifiche in 14_REVISIONI come R01 e includere 06 fra i fogli interessati.

---

## B) VOCI DA DECIDERE

**B1. Profilo alare.**
- FM pag. 1.4 e WH Seite 6 dicono NACA 64₁-412, un solo profilo.
- Gli appunti usano NACA 64(2)-415, il .vsp3 Coanda 3, lo script naca64012 (simmetrico).
- Raccomandazione: nel master solo 64₁-412, che è il dato di fonte. Generare il DAT o usare XS_SIX_SERIES; l'eventuale 64(2)-415 negli appunti va dichiarato come variante. Oggi 05 D4:E9 sono vuote.

**B2. Pianta: uno o due tratti; posizione della corda di radice.**
- "Two-panel" (FM) e "zweiteilig, trapezförmig" (WH, it.: in due parti, trapezoidale) fanno pensare a un trapezio per semiala.
- Con S = 12,34, b = 14 e c_r = 1,308 un trapezio semplice con radice in mezzeria darebbe c_t 0,455 e MAC 0,950. La MSC dichiarata è 0,971, quindi i conti non tornano.
- Le spiegazioni possibili sono tre: la c_r è alla centina di radice e non in mezzeria; la parte in fusoliera è contata in modo diverso; la pianta ha un ginocchio.
- Raccomandazione: rilevare c_t ed eventuale ginocchio sul trittico FM 1.5 (PDF p.9) e sul modello semifox, con affidabilità C. Lasciare 02 F10 e 04 G8 vuote fino ad allora. Decidere anche se 04 F4 = 0 (radice in mezzeria) va mantenuto.

**B3. Corda di riferimento.**
- FM: MSC 0,971, definita come "aerodynamically equivalent rectangular wing" (ala rettangolare aerodinamicamente equivalente).
- S/b = 0,881. I limiti di baricentro sono dati in % MSC: 213/971 = 21,9 % e 379/971 = 39,0 %. Il bordo d'attacco della MSC risulterebbe quindi sul DP.
- Raccomandazione: usare 0,971 come cref, cioè la MAC. In OpenVSP serve cref esplicita o MACFlag; S/b va scritta solo come grandezza derivata. È coerente con i limiti di baricentro del costruttore.

**B4. Lunghezza della fusoliera.**
- 02 F15 = 7,38 è la lunghezza totale. FM: "up to rudder top edge" (fino al bordo superiore del timone); WH: "bis zur Seitenflossenspitze" (fino alla punta della deriva).
- Il trittico FM 1.5 quota anche 7055 mm (23,15 ft) senza didascalia. Dal disegno va dal muso alla fine del cono di coda.
- Opzioni:
  - (a) Ridenominare D15 "Lunghezza totale" e aggiungere FUS.GEO.LENGTH_BODY = 7,055 con affidabilità B; 06 E e 08 M7 puntano a questa.
  - (b) Lasciare tutto com'è.
- Raccomandazione: (a). Finché non si decide, la correzione A di 06 E5:E13 divide per 7,38.

**B5. Convenzione della cerniera (07 I).** AirCoDe e OpenVSP vogliono la profondità dal bordo d'uscita (TE) in frazione della corda; l'intestazione attuale è "%c" senza origine. Raccomandazione: "Profondità dal TE [0-1]". Nessuna fonte dà corde o cerniere dei comandi. La quota 150 mm della sez. C-C (WH Seite 7) ha significato incerto.

**B6. Colonna Deflessione (07 J).** Raccomandazione: due colonne "Escursione su / giù [deg]" in 07, dove spostare i valori oggi messi in nota (A), più una deflessione del caso per gruppo in 09. Togliere 07 M ("Attiva nel caso?"), che contraddice 09 L8.

**B7. Righe aerofreno e flap.**
- CTRL.FLAP: raccomando di eliminare la riga.
- CTRL.SB: J7 = 0 non ha significato. SS_CONTROL e l'enum di AirCoDe non lo rappresentano: proposta di trattarlo come escrescenza o resistenza parassita.

**B8. Baricentro (02 F18).**
- La fonte dà intervalli in mm dal DP: in volo 213-379, a vuoto 620-645.
- Opzioni: due righe MASS.CG.FWD e MASS.CG.AFT (0,213 e 0,379 m), oppure un caso di carico scelto.
- Raccomandazione: due righe e origine GEO = DP sul piano di simmetria. Così la traslazione in X è nulla. 13 G7 va portato da mm a m.
- Resta da fissare la quota Z dell'origine: le fonti non la danno.

**B9. Terne (13_RIFERIMENTI).** GEO (+X poppa, +Y destra) non coincide con le terne usate nel codice (docs §5.7). VSP è "Da verificare" e BODY ha +Z in basso. Va scelta una convenzione unica e scritta la trasformazione.

**B10. Profili degli impennaggi.** Il FM dà intervalli ("63₁012 ÷ 63006 mod.", "63₂015 ÷ 63₁012") ma non dice quale profilo sta alla radice. Il master assume il più spesso alla radice: è plausibile ma non scritto. Per "63-006 mod." la modifica non è documentata, quindi XS_SIX_SERIES (05 F7) è un'approssimazione con affidabilità C.

**B11. Residui del K 8 B non correggibili con certezza.**
- **14_REVISIONI R08-R10** (righe 6-8): raccomando di toglierle e di correggere C9 in "dal master generico R07".
- **12_FONTI A10 SRC.RILIEVO.RHINO:** F10 "AirCoDe/3dm" contiene velivolo.3dm del 24 agosto, cioè il modello del K 8 B. Va aggiornato al futuro modello Rhino dell'MDM; I10 va svuotata finché nessuna cella lo cita.
- **01_STEP S18 "Tubi":** serviva per il traliccio del K 8 B. Va deciso se tenerlo.

**B12. Convenzioni.**
- 02 F8 (AR) e F11 (rastremazione) come formule (=F6^2/F7, =F10/F9).
- 04 G4, F8, F10 come richiami a 02 ($F$9, $F$6/2, $F$22/2).
- 04 M5:M8: diedro 0 su tutte le stazioni dell'ala. Il FM dice "Wing dihedral 0", senza distinguere per tratto.
- 06 F/G/J tutti a 0: segnaposto senza fonte.
- 06 K4/K13: muso e coda come XS_POINT.
- 02 L21:L28 vuote.
- 02 M4: "Marganski-Dudek-Makula" non è nelle fonti. Il FM PDF p.1 indica solo la ditta di E. Margański.

**B13. 08 e 09.**
- 08: i nomi reali dell'API OpenVSP e le righe di contratto mancanti (LenUnit, cref, Sym, ecc.), come da docs §3.
- 09: velocità, Mach, Re e viscosità sono vuoti, quindi VSPAERO userebbe i predefiniti imperiali. AERO.005 ha simmetria "Sì" con comandi laterali attivi.
- Per confrontare con la polare del FM servono casi a 515 e 435 kg.

**B14. 10_CALCOLI G12/G13.** SRC.TEST.MASSA e SRC.TEST.GRAFICO non esistono in 12_FONTI: vanno create le righe o corretti i codici.

**B15. Apertura.** Tabella 14,00 m, trittico 13980 mm. Raccomando di tenere 14,00 e annotare lo scarto.

---

## C) DATI UFFICIALI NON ANCORA NEL MASTER

| Dato | Valore | Fonte | Dove |
|---|---|---|---|
| Profili coda e deriva come parametri | NACA 63₁-012 ÷ 63-006 mod.; 63₂-015 ÷ 63₁-012 | FM pag. 1.4; WH Seite 6 | sono già in 05; 02 può solo rimandare |
| Lunghezza fusoliera (trittico) | 7055 mm | FM 1.5 (PDF p.9) | 02 nuova riga, affidabilità B (vedi B4) |
| Limiti del baricentro in volo | 213 / 379 mm dietro il DP; 22-39 % MSC | FM 1.4 (PDF p.8); FM 2.7 (PDF p.13); WH Seite 6 | 02 MASS.CG.FWD / AFT (B8) |
| Baricentro a vuoto | 620-645 mm dietro il DP | FM 1.4; WH Seite 6 | 02 MASS.CG.EMPTY |
| Bracci dei carichi | cruscotto anteriore 1580 davanti; zavorre 1520 davanti; pilota anteriore 950 davanti; cruscotto posteriore 440 davanti; pilota posteriore 60 dietro [mm dal DP] | FM 1.4; WH Seite 6 | 02 (gruppo Masse) o un foglio di centraggio |
| Masse varie | massa massima per +9/-6 in solista 450 kg; parti non portanti 165 kg (350 kg a pieno carico, solo WH); zavorre 2 x 5,5 kg; bagaglio non ammesso | FM 1.4 e 2.6 (PDF p.13); WH Seite 6 | 02 Masse |
| Carico alare massimo | 42,54 kg/m² | FM 1.4; WH Seite 6 | 02 |
| Fattori di carico in solista e con aerofreni | +9/-6 (equipaggio ≤ 100 kg, massa ≤ 450 kg); +3,5/0 con aerofreni estratti | FM 1.4; FM 2.9; WH Seite 6 | 02 LOAD.N_POS_SOLO / N_NEG_SOLO / N_AB |
| Velocità limite | VNE 282 (in quota: 4000 m 267, 5000 m 253, 5500 m 246); VRA 225; VA 214; VW = VT 150 km/h | FM 2.2 (PDF p.11) | 02 (nuovo gruppo Velocità) e 09 per scegliere V |
| Velocità di stallo | 78/87 km/h a 455 kg; 84/94 km/h a 530 kg (pulito / con aerofreni); avvicinamento 115 | FM 5.2.2 (PDF p.33); FM 2.3 (PDF p.12) | 02 o 09 |
| Polare calcolata | 515 e 435 kg, solo grafico, nessun numero dichiarato | FM 5.3.2 (PDF p.35) | 11_RISULTATI come riferimento, affidabilità C; 09 casi a 515 e 435 kg |
| Escursioni dei comandi | alettone +22/-17; equilibratore ±25; timone 30 +1/-2 | WH Seite 7 e 18 | 07, nelle nuove colonne di B6 (per ora in nota, A) |
| Piano di carico del pilota | anteriore minimo 55 kg; zavorre obbligatorie sotto 70 kg; combinazioni biposto | FM 2.6 (PDF p.15) | 02 o 09 (casi di massa) |
| Certificazione | categoria Acrobatica "A"; JAR-22 Change 4; TC BG-197 del 27.07.1994 | FM 1.2 (PDF p.6) | 02 M4 o 12 K11 |
| Struttura e sistemi | longherone a doppia C con longherone ausiliario; comandi ad aste (alettoni, equilibratore) e a cavi (timone, 12 daN); carrello fisso carenato | FM pag. 1.2-1.3; WH Seite 5 e 12 | 06 P e 10 (ingressi strutturali), per le escrescenze in 08 |
| Bollettino BO-16-2007 | riguarda solo la cerniera del tettuccio, nessun dato aerodinamico o di massa | BO-16 PDF p.1-7 | 12_FONTI nuova riga SRC.MDM.004, oppure da non citare |
| Viste (VistaAlto, VistaLaterale, VistaFronte) | ritagli del trittico FM 1.5 | FM PDF p.9 | 12: citarle come SRC.MDM.001, pag. 1.5, senza un nuovo codice |
| Valori imperiali | il FM li riporta accanto a quelli SI (ft, lb, kt, in) | FM pag. 1.4, 2.2 e seguenti | utili se si vuole visualizzare SI o imperiale; nel master resta SI |

Pagine e immagini usate per la verifica:
- (cartella di prova)/img/wh_05.png, wh_06.png, wh_07.png, wh_22.png, wh_01.png
- (cartella di prova)/wh_img/z_AA.png
- (cartella di prova)/fm_p9_dim.png
- (cartella di prova)/fh.txt