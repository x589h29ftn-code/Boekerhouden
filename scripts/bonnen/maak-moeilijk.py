#!/usr/bin/env python3
"""Maakt van de verzonnen bonnen (maak-bonnen.py) foto's zoals ze in het echt ook binnenkomen: op zijn kant of
ondersteboven (plat op tafel gefotografeerd weet de telefoon niet wat boven is), erg scheef, van ver met veel tafel
eromheen, heel klein (een schermafbeelding, een app die foto's verkleint) en op volle grootte.

    python3 scripts/bonnen/maak-bonnen.py <map>
    python3 scripts/bonnen/maak-moeilijk.py <map> <doelmap>
    BOEKERHOUDEN_BONNENMAP=<doelmap> dotnet test tests/Boekerhouden.Documenten.Tests --filter Bonnenstress

Schrijft 27 foto's (acht vervormingen, elk op minstens drie bonnen) en verwacht.json. Vast zaadje. Vereist Pillow."""
import json
import random
import sys
from pathlib import Path

from PIL import Image, ImageFilter

TAFEL = (112, 90, 70)


def draai(beeld, graden):
    return beeld.rotate(graden, expand=True, fillcolor=TAFEL, resample=Image.BICUBIC)


def van_ver(beeld, deel):
    """De bon klein in een grote foto: de bon neemt `deel` van de hoogte in, niet precies in het midden."""
    b, h = beeld.size
    hoogte = 3000
    schaal = hoogte * deel / h
    klein = beeld.resize((round(b * schaal), round(h * schaal)), Image.LANCZOS)
    vlak = Image.new("RGB", (2250, hoogte), TAFEL)
    vlak.paste(klein, ((2250 - klein.width) * 2 // 3, (hoogte - klein.height) // 3))
    return vlak


def op_hoogte(beeld, hoogte):
    return beeld.resize((round(beeld.width * hoogte / beeld.height), hoogte), Image.LANCZOS)


VERVORMINGEN = {
    "op zijn kant (linksom)": lambda b: b.rotate(90, expand=True),
    "op zijn kant (rechtsom)": lambda b: b.rotate(-90, expand=True),
    "ondersteboven": lambda b: b.rotate(180, expand=True),
    "scheef 20 graden": lambda b: draai(b, 20),
    "scheef -35 graden": lambda b: draai(b, -35),
    "van ver": lambda b: van_ver(b, 0.45),
    "klein": lambda b: op_hoogte(b, 800),
    "volle grootte": lambda b: op_hoogte(b, 4000).filter(ImageFilter.GaussianBlur(1.2)),
}


def main():
    bron, doel = Path(sys.argv[1]), Path(sys.argv[2])
    doel.mkdir(parents=True, exist_ok=True)
    verwacht = json.loads((bron / "verwacht.json").read_text(encoding="utf-8"))
    kies = random.Random(5)
    bonnen = kies.sample(verwacht[:25], 24) + verwacht[25:]
    uit = []
    for i, bon in enumerate(bonnen):
        naam, vervorm = list(VERVORMINGEN.items())[i % len(VERVORMINGEN)]
        beeld = Image.open(bron / bon["bestand"]).convert("RGB")
        bestand = f"moeilijk-{i + 1:02}.jpg"
        vervorm(beeld).save(doel / bestand, quality=88)
        uit.append({**bon, "bestand": bestand, "gebrek": f"{naam}; {bon['gebrek']}".rstrip("; ")})
    (doel / "verwacht.json").write_text(json.dumps(uit, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"{len(uit)} foto's in {doel}")


if __name__ == "__main__":
    main()
