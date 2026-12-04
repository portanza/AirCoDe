"""Genera l'icona di un profilo alare dalle coordinate reali di un file .dat.

Uso:
    python icona-profilo.py <file.dat> <uscita.svg> [esagerazione]

Input: un file di profilo in formato Selig, cioe il nome sulla prima riga e poi le
coppie x y dal bordo d'uscita lungo l'estradosso fino al bordo d'entrata e ritorno
lungo l'intradosso.
Output: un SVG 24x24 con la sezione piena in ambra e la corda in azzurro.

L'esagerazione moltiplica lo spessore, 1.8 come valore predefinito: in scala vera un
profilo del 15 per cento, disegnato a 24 pixel, sarebbe una scheggia di due pixel.
La forma resta quella vera, cambia solo il rapporto fra spessore e corda.
"""

import sys


def leggi_profilo(percorso):
    """Legge le coppie di coordinate normalizzate da un file .dat."""
    punti = []
    with open(percorso, encoding="utf-8", errors="ignore") as file:
        for riga in file.read().splitlines()[1:]:
            parti = riga.split()
            if len(parti) != 2:
                continue
            try:
                x, y = float(parti[0]), float(parti[1])
            except ValueError:
                continue
            if 0.0 <= x <= 1.0001:
                punti.append((x, y))
    return punti


def costruisci_svg(etichetta, punti, esagerazione, corda=19.4, x0=2.3, centro=12.0):
    """Trasforma le coordinate del profilo in un SVG quadrato di 24 unita."""
    tratti = []
    for indice, (x, y) in enumerate(punti):
        comando = "M" if indice == 0 else "L"
        tratti.append(f"{comando}{x0 + x * corda:.2f} {centro - y * corda * esagerazione:.2f}")
    forma = "".join(tratti) + "Z"

    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24">\n'
        f"  <!-- Sezione di profilo alare {etichetta}, dalle coordinate reali del file .dat.\n"
        f"       Spessore moltiplicato per {esagerazione}. In azzurro la corda. -->\n"
        f'  <path d="{forma}" fill="#F2A33C"/>\n'
        '  <path d="M1.5 12.0 22.5 12.0" fill="none" stroke="#4FB3D9" stroke-width="1.1" stroke-linecap="round"/>\n'
        "</svg>\n"
    )


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        return 1

    sorgente, destinazione = sys.argv[1], sys.argv[2]
    esagerazione = float(sys.argv[3]) if len(sys.argv) > 3 else 1.8

    punti = leggi_profilo(sorgente)
    if len(punti) < 10:
        print(f"Coordinate insufficienti in {sorgente}")
        return 1

    etichetta = open(sorgente, encoding="utf-8", errors="ignore").readline().strip()
    spessore = max(y for _, y in punti) - min(y for _, y in punti)
    print(f"{etichetta}: {len(punti)} punti, spessore {spessore * 100:.1f}% della corda")

    with open(destinazione, "w", encoding="utf-8") as file:
        file.write(costruisci_svg(etichetta, punti, esagerazione))
    print(f"scritto {destinazione}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
