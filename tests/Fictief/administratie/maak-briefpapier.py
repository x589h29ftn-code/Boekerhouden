"""Maakt drie verzonnen inkoopfacturen waarvan de leverancier (deels) in een afbeelding staat, voor de tests:

- briefpapier-noordzicht.pdf: het hele briefpapier (logo in twee regels, adres, IBAN, KvK- en btw-nummer) is één JPEG
  onder de getypte tekst; in de tekst staan alleen de klant en de rekening waar het bedrag van wordt afgeschreven.
- logo-poolster.pdf: een logo zonder achtergrond; de nummers staan als tekst onderaan, de naam nergens.
- logo-wit.pdf: witte letters zonder achtergrond op een gekleurd vlak, in twee stroken.

Alle namen en nummers zijn verzonnen. Gebruik: python3 maak-briefpapier.py (reportlab, Pillow, lettertype Inter)."""

import io
from PIL import Image, ImageDraw, ImageFont
from reportlab.lib.utils import ImageReader
from reportlab.pdfgen import canvas

LETTERS = "/usr/share/fonts/opentype/inter/Inter-{}.otf"
BLAUW = (20, 60, 120)


def letter(soort, grootte):
    return ImageFont.truetype(LETTERS.format(soort), grootte)


def logo(regels, breed, kleur=BLAUW):
    beeld = Image.new("RGBA", (breed, int(breed * 0.34)), (0, 0, 0, 0))
    teken, y = ImageDraw.Draw(beeld), int(breed * 0.03)
    for i, regel in enumerate(regels):
        grootte = int(breed * (0.12 if i == 0 else 0.08))
        teken.text((int(breed * 0.04), y), regel, font=letter("Black" if i == 0 else "Medium", grootte), fill=kleur + (255,))
        y += int(grootte * 1.35)
    return beeld


def lezer(beeld, soort="PNG", **opties):
    stroom = io.BytesIO()
    beeld.save(stroom, soort, **opties)
    stroom.seek(0)
    return ImageReader(stroom)


def factuur(naam, nummer, slot, voet=None):
    vel = canvas.Canvas(naam, pagesize=(595, 842), invariant=1)
    vel.setTitle("Factuur")

    def inhoud():
        vel.setFillColorRGB(0, 0, 0)
        vel.setFont("Helvetica", 10)
        for i, regel in enumerate(["Bakkerij Voorbeeld B.V.", "Dorpsstraat 12", "1234 AB  Voorbeelddorp"]):
            vel.drawString(60, 640 - 13 * i, regel)
        for i, (label, waarde) in enumerate([("Factuurnummer", nummer), ("Factuurdatum", "15-04-2026")]):
            vel.drawString(60, 560 - 13 * i, label)
            vel.drawString(160, 560 - 13 * i, waarde)
        for y, links, rechts in [(500, "Omschrijving", "Bedrag"), (484, "Gevelwerk volgens offerte", "200,00"), (440, "Subtotaal", "200,00"),
                                 (426, "BTW 21%", "42,00"), (412, "Totaal", "242,00")]:
            vel.drawString(60, y, links)
            vel.drawRightString(530, y, rechts)
        vel.drawString(60, 360, slot)
        if voet:
            vel.setFont("Helvetica", 8)
            vel.drawString(60, 40, voet)
        vel.save()

    return vel, inhoud


# Het hele briefpapier als één afbeelding.
papier = Image.new("RGB", (1000, 1415), (255, 255, 255))
beeldmerk = logo(["NOORDZICHT", "B  O  U  W"], 420)
papier.paste(beeldmerk, (70, 60), beeldmerk)
teken = ImageDraw.Draw(papier)
for i, (links, rechts) in enumerate([
        ("Havenkade 3, 9203 AB Drachten", "IBAN nr.  NL20INGB0001234567"),
        ("info@noordzichtbouw.nl", "KvK nr.  87654321"),
        ("www.noordzichtbouw.nl", "BTW nr.  8000.00.006.B.01")]):
    teken.text((90, 1290 + 26 * i), links, font=letter("Regular", 17), fill=(60, 60, 60))
    teken.text((560, 1290 + 26 * i), rechts, font=letter("Regular", 17), fill=(60, 60, 60))
vel, inhoud = factuur("briefpapier-noordzicht.pdf", "2026-0415",
                      "Het factuurbedrag wordt omstreeks 29-04-2026 afgeschreven van rekeningnummer NL91ABNA0417164300.")
vel.drawImage(lezer(papier, "JPEG", quality=75), 0, 0, 595, 842)
inhoud()

# Alleen een logo, zonder achtergrond.
vel, inhoud = factuur("logo-poolster.pdf", "PS-88", "Gelieve over te maken op NL69INGB0123456789.", "KvK 87654321   BTW NL800000006B01")
vel.drawImage(lezer(logo(["POOLSTER", "ZEILMAKERIJ"], 700)), 40, 720, 230, 78, mask="auto")
inhoud()

# Witte letters zonder achtergrond, in twee stroken op een gekleurd vlak.
vel, inhoud = factuur("logo-wit.pdf", "26-1007", "Gelieve over te maken op NL69INGB0123456789.", "KvK 87654321   www.dijkgraafautos.nl")
vel.setFillColorRGB(0.1, 0.2, 0.4)
vel.rect(0, 700, 595, 142, stroke=0, fill=1)
wit = logo(["DIJKGRAAF", "AUTOS"], 700, (255, 255, 255))
snede = wit.height // 3
for boven, onder in [(0, snede), (snede, wit.height)]:
    vel.drawImage(lezer(wit.crop((0, boven, wit.width, onder))), 40, 810 - 78 * onder / wit.height, 230, 78 * (onder - boven) / wit.height, mask="auto")
inhoud()
