# Browsercontrole

Een snelle controle van het administratiepakket in de browser (Playwright met Chromium), met alleen verzonnen
testdata uit `tests/Fictief/administratie`. Handig om na een wijziging aan de schermen te zien of alles werkt en om
schermafbeeldingen van voor en na te maken.

```bash
dotnet build src/Boekerhouden.Administratie
scripts/ui/herstart.sh                                  # lege database, app op http://localhost:5090
node scripts/ui/schermafbeeldingen.js /tmp/schermen voor   # PNG's per scherm; meldt ook een bankpaneel waar de btw of een kop niet past
scripts/ui/herstart.sh && node scripts/ui/schakelaars.js /tmp/schermen   # alle schakelaars heen en terug, meldt fouten
scripts/ui/herstart.sh && node scripts/ui/druk.js        # dubbelklikken, twee tabbladen, terugknop, trage verbinding
scripts/ui/herstart.sh && node scripts/ui/snelwisselen.js 15   # snel heen en weer tussen pagina's (150 ms, WACHT=60 sneller): geen fout in beeld
scripts/ui/herstart.sh && node scripts/ui/overgangen.js /tmp/schermen voor   # vensters, menu's, panelen zacht; paginawissel zonder beweging; laadschets en melding licht en donker
scripts/ui/herstart.sh && node scripts/ui/beweging.js    # paginawissel zonder leeg beeld, schuivend menu-item en tabblad, menu's sluiten (klik ernaast, Escape), zoekvenster in het midden, "minder beweging"
scripts/ui/herstart.sh && BREEDTE=1400 node scripts/ui/verwerkbreedte.js /tmp/schermen   # verwerkscherm op 1600/1920/2560 breed: nooit breder dan het venster
scripts/ui/herstart.sh && node scripts/ui/verkoopvoorbeeld.js [/tmp/schermen]   # nieuwe verkoopfactuur van 1200 tot 1920 breed: het voorbeeld in beeld, de regels houden hun breedte
scripts/ui/herstart.sh && node scripts/ui/relaties.js <auditfile.xaf> [/tmp/schermen]   # Relaties: zoeken op naam en IBAN, niets gevonden, leegmaken, zelfde plek als het verkoopboek
scripts/ui/herstart.sh && node scripts/ui/inkoopkop.js [/tmp/schermen]   # Inkoop › Te verwerken: regel als Verkoop, standaard Alle jaren, periode in de link, tabbladen op dezelfde plek
scripts/ui/herstart.sh && node scripts/ui/werkjaar.js <auditfile.xaf> [/tmp/schermen]   # elke jaar- of periodekeuze opent op het jaar met de laatste boekingen; een jaar in de link gaat voor
scripts/ui/herstart.sh && node scripts/ui/hulp.js [/tmp/schermen]   # documentatie: vaste inhoudsopgave, huidig hoofdstuk, zoeken (filter, markering, niets, Escape), smal, donker
scripts/ui/herstart.sh && node scripts/ui/bankweergave.js [/tmp/schermen]   # bank als afschrift en compact (Instellingen › Verwerken › Weergave): kaart, dagen, rondjes, zoeken, toetsenbord, paneel, donker, aansluiting als status, label in de balk; met BANKPDF=afschrift.pdf meer mutaties
scripts/ui/herstart.sh && node scripts/ui/dashboard.js [/tmp/schermen]   # dashboard: tegels in een rij even hoog (4, 2 en 1 kolom), titel als link, schakelaar Grafiek/Tabel, liquiditeit met nullijn, donker
scripts/ui/herstart.sh && node scripts/ui/startpagina.js [/tmp/schermen]   # startpagina, Nieuwe administratie en Beheer op een wit vlak; voorbeeldtekst niet afgekapt; naam op één regel; menu per regel binnen de tabel; 1600/1366/900/520, donker
scripts/ui/herstart.sh && node scripts/ui/grootboekkaart.js /tmp/afdruk.xaf [/tmp/schermen]   # grootboekkaart: dezelfde pijltjes voor rekening en periode, geen losse terugknop, terug met dezelfde periode, acties als één groep; 1366, donker
scripts/ui/herstart.sh && node scripts/ui/alsnogafletteren.js /tmp/schermen   # een betaling op de kosten vanaf de boeking (via kolommenbalans en grootboekkaart) op de factuur afletteren
scripts/ui/herstart.sh && node scripts/ui/automatisch.js /tmp/schermen [inkoop|bank]   # automatisch boeken: wisselende bedragen, een uitschieter goedkeuren, een declaratie naast het salaris
scripts/ui/herstart.sh && node scripts/ui/kopknoppen.js [/tmp/schermen]   # knoppen in de kop: Afschrift inlezen met PDF omzetten in het menu, Nieuw… rechtsboven, tabbladen bij Bank; met BANKPDF=afschrift.pdf ook het omzetten
scripts/ui/herstart.sh && node scripts/ui/openen.js /tmp/afdruk.xaf [/tmp/schermen]   # bestanden openen vanuit Windows (openen.js): de pagina blijft staan, wachtrij, melding, loslaten, binnengekomen in een andere administratie
scripts/ui/herstart.sh && node scripts/ui/afdrukken.js /tmp/afdruk.xaf /tmp/afdruk   # elk overzicht afdrukken (licht en donker), meldt fouten
scripts/ui/herstart.sh && node scripts/ui/consistentie.js /tmp/afdruk.xaf /tmp/consistentie   # lay-out over 46 schermen op twee maten (ook Factuur verwerken): scrollen, knoppen (ook even hoog in de kop), tekens, Engels, labels, afgekapte voorbeeldtekst
scripts/ui/herstart.sh && node scripts/ui/rgskeuze.js /tmp/rgs werkboek.xlsx   # RGS-werkboek inlezen, RGS-code en margegroep zoeken en kiezen op het rekeningschema
scripts/ui/herstart.sh && node scripts/ui/zoekkeuze.js /tmp/relaties   # 100 leveranciers en 200 klanten: zoeken in de keuzelijst van leverancier of klant
scripts/ui/herstart.sh && node scripts/ui/openposten-volume.js /tmp/volume   # 1500 openstaande posten: venster bij het afletteren en de lijst, met tijdsgrenzen (AANTAL=...)
scripts/ui/herstart.sh && node scripts/ui/inslepen.js /tmp/inslepen   # voortgang bij het inlezen (rechtsonder): inkoop, verkoop en overal (en intussen invullen: de pagina blijft staan), doorwerken tijdens het inlezen, 300 bestanden tegelijk; vereist reportlab
scripts/ui/herstart.sh && node scripts/ui/verschuivingen.js /tmp/afdruk.xaf /tmp/verschuivingen   # verspringen bij laden, 1024 tot 2560 breed, zoom, smalle zijbalk, ruim, live kleiner/groter: niets buiten beeld of over elkaar
node scripts/ui/kolommeten.js [rijen]   # kolommen.js zonder de app: nooit smaller dan de inhoud, slepen neemt van de omschrijving, venster groter/kleiner meet niet opnieuw
node scripts/ui/viewerwissel.js [wissels]   # factuurviewer.js zonder de app: een volgende factuur tijdens het openen komt altijd terug, geen worker, kanaal of luisteraar blijft achter
```

`herstart.sh` moet vóór elke run: het script maakt de eerste gebruiker aan, en dat kan alleen op een lege database.
In de cloudsessie is Playwright met Chromium al geïnstalleerd (`require('playwright')` werkt overal). Zie
`docs/overdracht.md` voor het PDF-probleem met Chromium en voor schermafbeeldingen met een Windows-lettertype.

De auditfile voor `afdrukken.js` en `consistentie.js` (een volle, verzonnen administratie) maak je met
`BOEKERHOUDEN_AFDRUKGEGEVENS=/tmp/afdruk.xaf dotnet test tests/Boekerhouden.Administratie.Tests --filter Afdrukgegevens`
(met `BOEKERHOUDEN_AFDRUKSCHAAL=15` erbij alle bedragen vijftien keer zo groot: ruim een ton per maand per kostenrekening).
Het script controleert per pagina de afdrukkop, paginanummers, geen menu of knoppen, niets buiten het papier, geen te
smalle kolommen, geen lege eerste pagina en zwart op wit; de PDF's komen in de map, om ook zelf naar te kijken.
