#!/usr/bin/env python3
"""Maakt de onderdelenlijst van Sifer (SBOM, CycloneDX 1.6): alles van derden dat in de app zit, met versie en licentie
waar die hier bekend is (beveiliging §4.10). Is er ergens een lek gevonden, dan zie je meteen of Sifer het heeft.

Gebruik: python3 scripts/onderdelenlijst.py [bestand]        (zonder bestand: naar het scherm)

De NuGet-pakketten komen uit de lockbestanden, dus precies wat er gebouwd is. Wat los in de repository staat (pdf.js,
Bootstrap, lettertypen, iconen, OCR-modellen, landenlijst) staat hieronder; een nieuwe map in wwwroot/lib die hier niet
bij staat, is een fout.
"""
import datetime
import gzip
import json
import pathlib
import re
import sys

BASIS = pathlib.Path(__file__).resolve().parent.parent
BRON = BASIS / "src"
APPS = ["Administratie", "Administratie.Windows", "Lezer"]


def versie(pad, patroon):
    gevonden = re.search(patroon, (BRON / pad).read_text(encoding="utf-8-sig"))
    if not gevonden:
        sys.exit(f"Geen versie gevonden in {pad}.")
    return gevonden.group(1)


def los():
    """(naam, versie, licentie, herkomst, purl of None)"""
    pdfjs = versie("Boekerhouden.Administratie/wwwroot/lib/pdfjs/VERSIE.txt", r"(\d+\.\d+\.\d+)")
    bootstrap = versie("Boekerhouden.Huisstijl/wwwroot/lib/bootstrap/dist/css/bootstrap.min.css", r"Bootstrap\s+v([\d.]+)")
    iconen = versie("Boekerhouden.Huisstijl/wwwroot/iconen-LICENTIE.txt", r"versie ([\d.]+\d)")
    landen = gzip.open(BRON / "Boekerhouden.Administratie/Identiteit/landen.gz").readline().decode().strip()
    return [
        ("pdfjs-dist", pdfjs, "Apache-2.0", "wwwroot/lib/pdfjs", f"pkg:npm/pdfjs-dist@{pdfjs}"),
        ("bootstrap", bootstrap, "MIT", "wwwroot/lib/bootstrap", f"pkg:npm/bootstrap@{bootstrap}"),
        ("@phosphor-icons/core", iconen, "MIT", "iconen.svg", f"pkg:npm/%40phosphor-icons/core@{iconen}"),
        ("IBM Plex Sans", None, "OFL-1.1", "wwwroot/fonts", None),
        ("PaddleOCR-modellen (v5)", None, "Apache-2.0", "models/v5, uit het pakket RapidOcrNet", None),
        ("@ip-location-db/iptoasn-country", landen, "PDDL-1.0", "Identiteit/landen.gz", f"pkg:npm/%40ip-location-db/iptoasn-country@{landen}"),
    ]


def pakketten():
    gevonden = {}
    for app in APPS:
        for lock in sorted((BRON / f"Boekerhouden.{app}").glob("packages*.lock.json")):
            for doel in json.loads(lock.read_text(encoding="utf-8-sig"))["dependencies"].values():
                for naam, gegevens in doel.items():
                    if gegevens["type"] != "Project":
                        gevonden[(naam, gegevens["resolved"])] = gegevens.get("contentHash")
    return gevonden


def main():
    onderdelen = los()
    bekend = {pathlib.PurePosixPath(o[3]).name for o in onderdelen}
    for map_ in BRON.glob("*/wwwroot/lib/*"):
        if map_.is_dir() and "/bin/" not in str(map_) and map_.name not in bekend:
            sys.exit(f"{map_.relative_to(BASIS)} staat niet in de onderdelenlijst.")
    componenten = []
    for (naam, nummer), controle in sorted(pakketten().items(), key=lambda p: (p[0][0].lower(), p[0][1])):
        purl = f"pkg:nuget/{naam}@{nummer}"
        regel = {"type": "library", "bom-ref": purl, "name": naam, "version": nummer, "purl": purl}
        if controle:
            regel["properties"] = [{"name": "nuget:contentHash", "value": controle}]
        componenten.append(regel)
    for naam, nummer, licentie, herkomst, purl in onderdelen:
        regel = {"type": "library", "bom-ref": purl or naam, "name": naam, "licenses": [{"license": {"id": licentie}}],
                 "properties": [{"name": "sifer:plek", "value": herkomst}]}
        if nummer:
            regel["version"] = nummer
        if purl:
            regel["purl"] = purl
        componenten.append(regel)
    lijst = {
        "bomFormat": "CycloneDX",
        "specVersion": "1.6",
        "version": 1,
        "metadata": {
            "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "component": {"type": "application", "bom-ref": "sifer", "name": "Sifer"},
        },
        "components": componenten,
    }
    tekst = json.dumps(lijst, ensure_ascii=False, indent=2) + "\n"
    if len(sys.argv) > 1:
        pathlib.Path(sys.argv[1]).write_text(tekst, encoding="utf-8")
        print(f"{sys.argv[1]}: {len(componenten)} onderdelen")
    else:
        sys.stdout.write(tekst)


if __name__ == "__main__":
    main()
