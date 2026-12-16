#!/usr/bin/env python3
"""Maakt verzonnen losse inkoopfacturen (één pagina, tekst-PDF) voor de browsercontrole van het inslepen
(scripts/ui/inslepen.js). Gebruik:
    python3 scripts/ui/maak-facturen.py /tmp/map
Vereist reportlab (alleen voor de browsercontrole, niet voor het pakket zelf)."""
import os
import sys
from reportlab.lib.pagesizes import A4
from reportlab.pdfgen import canvas
F = [
 ("Belnet B.V.","NL91ABNA0417164300","NL001234567B01","BN-2026-0511","01-05-2026",20.65),
 ("Groothandel De Linde B.V.","NL18RABO0123459876","NL002345678B01","GL-88112","03-05-2026",1250.00),
 ("Energie Noord N.V.","NL69INGB0123456789","NL003456789B01","EN-2026-56120","07-05-2026",310.40),
 ("Drukkerij Inkt V.O.F.","NL44RABO0123456789","NL004567890B01","2026-0213","15-05-2026",2480.00),
 ("Kantoorhal B.V.","NL86INGB0002445588","NL005678901B01","KH-7801","20-05-2026",54.90),
 ("Schoonmaak Helder B.V.","NL27ABNA0612345678","NL006789012B01","SH-2026-077","22-05-2026",385.00),
 ("Koeriers Snel V.O.F.","NL55RABO0345678912","NL007890123B01","KS-4410","25-05-2026",62.50),
]
def b(w): return f"{w:,.2f}".replace(",","X").replace(".",",").replace("X",".")
uit=sys.argv[1]
for (naam,iban,btw,nr,datum,ex) in F:
    p=os.path.join(uit,f"factuur-{nr}.pdf"); c=canvas.Canvas(p,pagesize=A4)
    y=800
    for t in [naam,"Industrieweg 12, 8448 AB Heerenveen",f"IBAN {iban}",f"Btw-nummer {btw}","KvK 12345678","",
              "Factuur","Aan: Voorbeeld Handel B.V.",f"Factuurnummer: {nr}",f"Factuurdatum: {datum}","",
              f"Omschrijving: diensten mei 2026",f"Totaal exclusief btw: {b(ex)}",f"Btw 21%: {b(round(ex*0.21,2))}",
              f"Totaal te betalen: {b(round(ex*1.21,2))}"]:
        c.drawString(60,y,t); y-=18
    c.showPage(); c.save()
