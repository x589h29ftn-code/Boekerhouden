#!/usr/bin/env python3
"""Werkt de landenlijst van Sifer bij: welk IP-adres bij welk land hoort (beveiliging §4.1, Landen.cs).

Gebruik: python3 scripts/landenlijst.py            (haalt de nieuwste lijst op en schrijft Identiteit/landen.gz)

De lijst is IPtoASN in de verpakking van ip-location-db (publiek domein, PDDL-1.0), van registry.npmjs.org; het
controlegetal van het register wordt nagerekend. Sifer vraagt tijdens het gebruik niets op bij een ander: de lijst zit
in de app. Een paar keer per jaar bijwerken is genoeg.

De Nederlandse landnamen komen uit Node (Unicode CLDR): .NET geeft ze niet op elke computer in het Nederlands.

Vorm van landen.gz (gzip): regel 1 de versie, regel 2 de landcodes (index 1..n, 0 = onbekend), regel 3 hun namen
(gescheiden met een tab), daarna twee tabellen
(IPv4 en de eerste 64 bits van IPv6): aantal (uint32), begin van elk blok (uint32 of uint64) en het land (1 byte),
oplopend en in little endian. Een blok loopt tot het volgende begint.
"""
import base64
import csv
import gzip
import hashlib
import io
import ipaddress
import json
import pathlib
import struct
import subprocess
import sys
import tarfile
import urllib.request

PAKKET = "https://registry.npmjs.org/@ip-location-db%2fiptoasn-country"
DOEL = pathlib.Path(__file__).resolve().parent.parent / "src/Boekerhouden.Administratie/Identiteit/landen.gz"


def haal(adres):
    with urllib.request.urlopen(adres, timeout=120) as antwoord:
        return antwoord.read()


def blokken(tekst, verschuif):
    """Aaneengesloten blokken (begin, landcode); een gat krijgt landcode ''."""
    uit, einde = [], 0
    rijen = sorted((int(ipaddress.ip_address(a)), int(ipaddress.ip_address(b)), land) for a, b, land in csv.reader(io.StringIO(tekst)))
    for begin, eind, land in rijen:
        begin, eind = begin >> verschuif, eind >> verschuif
        if begin < einde:
            continue  # kleiner dan de eenheid (IPv6 smaller dan een /64): het eerste blok telt
        if begin > einde and (not uit or uit[-1][1] != ""):
            uit.append((einde, ""))
        if not uit or uit[-1][1] != land:
            uit.append((begin, land))
        einde = eind + 1
    uit.append((einde, ""))
    return [b for b in uit if b[0] < 1 << (32 if verschuif == 0 else 64)]


def main():
    gegevens = json.loads(haal(PAKKET))
    versie = gegevens["dist-tags"]["latest"]
    uitgave = gegevens["versions"][versie]
    if uitgave["license"] != "PDDL-1.0":
        sys.exit(f"De licentie is veranderd: {uitgave['license']}. Eerst nakijken.")
    archief = haal(uitgave["dist"]["tarball"])
    soort, controle = uitgave["dist"]["integrity"].split("-", 1)
    if base64.b64encode(hashlib.new(soort, archief).digest()).decode() != controle:
        sys.exit("Het controlegetal klopt niet.")
    with tarfile.open(fileobj=io.BytesIO(archief)) as tar:
        lees = lambda naam: tar.extractfile(f"package/iptoasn-country-{naam}.csv").read().decode()
        v4, v6 = blokken(lees("ipv4"), 0), blokken(lees("ipv6"), 64)
    landen = sorted({land for _, land in v4 + v6 if len(land) == 2 and land.isalpha()})
    script = "const d = new Intl.DisplayNames(['nl'], {type: 'region'}); console.log(process.argv.slice(1).map(c => d.of(c)).join('\\t'))"
    namen = subprocess.run(["node", "-e", script, *landen], capture_output=True, check=True, text=True).stdout.strip("\n")
    if len(namen.split("\t")) != len(landen) or "Duitsland" not in namen:
        sys.exit("De landnamen kloppen niet.")
    index = {land: i + 1 for i, land in enumerate(landen)}
    inhoud = io.BytesIO()
    inhoud.write(f"{versie}\n{' '.join(landen)}\n{namen}\n".encode())
    for tabel, vorm in ((v4, "I"), (v6, "Q")):
        inhoud.write(struct.pack("<I", len(tabel)))
        inhoud.write(struct.pack(f"<{len(tabel)}{vorm}", *(begin for begin, _ in tabel)))
        inhoud.write(bytes(index.get(land, 0) for _, land in tabel))
    DOEL.write_bytes(gzip.compress(inhoud.getvalue(), 9, mtime=0))
    print(f"{DOEL.name}: versie {versie}, {len(landen)} landen, {len(v4)} + {len(v6)} blokken, {DOEL.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
