# Overdracht: stand van zaken en werkwijze

Voor wie (mens of Claude-sessie) verder gaat aan Boekerhouden. Lees eerst `CLAUDE.md` (werkafspraken en structuur),
dan dit document, en voor de inhoud `docs/administratie/README.md` (administratiepakket) en `docs/onderzoek/README.md`
(samenstelpakket). Stand: 7 november 2026 (na het dashboard met brutomarge).

## 1. Waar we staan

Er zijn twee apps die één huisstijl delen:

- **Samenstelpakket** (`src/Boekerhouden.Server`, poort 5080): jaarrekening samenstellen en winstaangifte. Roadmap in
  `docs/onderzoek` §8.4. In de laatste periode niet aangepast, behalve de gedeelde uitstraling.
- **Administratiepakket** (`src/Boekerhouden.Administratie`, poort 5090, en de Windows-app
  `src/Boekerhouden.Administratie.Windows`): de boekhouding zelf. Hier is de laatste weken aan gewerkt. Wat er is, staat
  per onderdeel in `docs/administratie/README.md` §5 ("Stand na A1–A7", "Inkoop", "Bank" en de tabellen met
  *Onderdeel | Hoe*).

Laatst gebouwd (oktober en begin november 2026), in deze volgorde:

1. **Inkoop en bank in de praktijk** (batch 1–3 met fictieve facturen en MT940 van de gebruiker): herkenning,
   afletteren met verzamelbetalingen, deelbetalingen, dubbele betalingen als te vorderen, betalingskorting,
   autoherkenning op de bankomschrijving, openstaande posten in een eigen venster (tweede scherm).
2. **Handigheden bij overzichten en boekingen**:
   - grootboekkaart doorzoeken en regels herboeken;
   - grootboekkaart en kolommenbalans naar Excel en PDF;
   - saldo-aansluitingen;
   - memoriaal kopiëren en elke maand herhalen;
   - kleine betaalverschillen automatisch afboeken (kantoorinstelling);
   - sorteren en kolommen slepen in alle tabellen.

   Met `ScenarioTests`.
3. **Uitstraling** (minder "gegenereerd", zakelijker):
   - iconenset (Phosphor) en een eigen palet (inktblauw met roest als accent, donkere kopbalk);
   - het systeemlettertype (Segoe UI op Windows) met IBM Plex Sans als terugval;
   - boekhoudconventies: gewoon minteken (-), dubbele lijn onder het totaal;
   - koppen met kenmerken (saldo, laatste afschrift);
   - slepen op de hele pagina, statusbalk, vinkjes in plaats van schakelaars, lichte invoervelden;
   - "vandaag 18:32" en bevestigingen met inhoud.

   Alles in `src/Boekerhouden.Huisstijl/wwwroot/uitstraling.css`.
4. **Verkoop (A9)**, in zes plakjes (README §5 *Verkoop*):
   - verkoopfactuur maken: concept → definitief met doorlopend nummer per jaar (20260001), betalingskenmerk,
     btw-controle (verlegd, ICP), boeking op debiteuren, creditfactuur, periodeverdeling;
   - verkoopboek en openstaande debiteuren (gedeelde schermen met inkoop en crediteuren);
   - factuurlay-out met een ontwerper (blokken slepen, logo, lettertype, kleuren, kolommen, teksten met variabelen),
     PDF, afdrukken, e-factuur (UBL Peppol BIS 3) en e-mail als .eml;
   - terugkerende facturen (maand, kwartaal, halfjaar, jaar; `#periode`), ook meteen definitief en verdeeld;
   - verkoopfacturen uit een ander pakket inlezen (UBL, PDF, scan), vanzelf boeken als alles klopt.
5. **Bank, vervolg**: overlappende afschriften herkennen (melding, *mogelijk dubbel* rechts van de omschrijving,
   mutaties selecteren en verwijderen); aansluiting ingelezen bankmutaties tegen het bankdagboek (een verwijderde
   boeking valt op); verkoopregel met vast bedrag (zonder aantal); standaardomschrijving (kantoorinstelling).
6. **Rustiger schermen**: formulieren achter een knop (`Uitklapformulier`), links in lijsten in tekstkleur, één regel
   per wijziging in het log, nauwelijks vet (alleen paginatitel en paneelnaam, gewicht 500).
7. **Einde klantrelatie en overstappen** (README §3.9 en §3.11): administraties archiveren (alleen inzien) en door
   de beheerder verwijderen (tombstone `VerwijderdeAdministraties` voor de triggers); een boekjaar als auditfile
   (XAF 3.2, knop op *Balans en W&V*) en een auditfile inlezen als nieuwe administratie (*Nieuwe administratie*).
8. **Dashboard** (README §3.12, `DashboardDienst`, `DashboardPagina`): de startpagina `/a/{id}` van een
   administratie; *Balans en W&V* is verhuisd naar `/a/{id}/balans`.
   - Widgets per gebruiker te kiezen en te ordenen (*Aanpassen*, tabel `Dashboardindelingen`): bank en kas, bankmutaties
     en inkoop te verwerken, btw (afgelopen maand of kwartaal plus lopende periode), omzet/inkoop/resultaat per maand,
     liquiditeit (bank en kas cumulatief per maand, 12 maanden), openstaande debiteuren en crediteuren, kerncijfers
     tegen vorig jaar, verkoop, aansluitingen, brutomarge.
   - Bedragen in hele euro's (`Weergave.HeleEuros`: kolommen sluiten op het totaal).
   - Rekent altijd vanaf vandaag (lopend jaar, saldi per vandaag), los van het jaar dat elders open staat.
   - Alles door te klikken, met de periode in het adres (kolommenbalans `?van=&tot=`, grootboekkaart, bank, inkoop).
   - Grafieken als SVG zonder script (`Components/Gedeeld/Grafiek.cs`, `Maandgrafiek`, `Liquiditeitsgrafiek`);
     kleuren `--grafiek-1..3` in `administratie.css`, gecontroleerd op kleurenblindheid.
   - **Margegroepen**: in het rekeningschema per resultaatrekening een groep (bijv. *Product X*); RGS `WOmz` telt als
     omzet, de rest als inkoop (`GrootboekDienst.ZetMargegroep`, domein `Grootboek/Marges`). Widget *Brutomarge*:
     tegen vorig jaar met afwijking, of per kwartaal.

9. **Perioden afsluiten en vaste activa** (README §3.13 en §3.14): een blokkeerdatum per maand (heropenen met
   reden; elke dienst die boekt controleert, de keten is het vangnet) en een module vaste activa (activakaart vanuit
   een aanschaf op een activarekening, afschrijvingsplan, afschrijven per maand/kwartaal/jaar (ook vanaf de kaart), desinvesteren:
   verkoop, inruil, sloop, ook een deel, met de boeking vooraf en terugdraaien, direct activeren bij het boeken,
   aanschaf en factuur op de kaart, activastaat naar Excel en PDF, activastaat met aansluiting op het grootboek). `PeriodeTests`, `ActivaTests`.

10. **Updates en reservekopieën van de Windows-app** (beveiliging.md §4.9): reservekopie vóór elke update met
    controles en terugzetten bij een fout, nieuwere database niet openen, dagelijkse kopie, bewaarschema, tweede
    map, terugzetten bij de volgende start (Beheer, Reservekopieën). `UpdateEnReservekopieTests`.

11. **Zijbalk en zoeken** (stap 1 van het plan voor de uitstraling): het menu van een administratie staat links in
    een zijbalk (`Administratiemenu` = de groepen en pagina's), bovenaan de administratiewisselaar (naar een andere
    administratie op dezelfde pagina), smal te maken (onthouden per browser, `toetsen.js`). Ctrl+K of de knop
    Zoeken in de kopbalk opent het zoekvenster (`ZoekDienst`): pagina's, relaties, rekeningen, boekingen op boekstuk,
    omschrijving, factuurnummer of bedrag, verkoopfacturen, vaste activa en administraties. `ZoekTests`.

12. **Werklijst en kantooroverzicht** (stap 2): de startpagina toont bovenaan wat er over alle administraties te doen
    is (inkoopfacturen en bankmutaties te verwerken, verkoopconcepten, vervallen debiteuren; een klik toont alleen die
    administraties, de meeste bovenaan) en per administratie in de tabel dezelfde aantallen, tot wanneer de bank is
    ingelezen (let op na 45 dagen) en tot wanneer de perioden zijn afgesloten (`KantooroverzichtDienst`, via
    `Toegang.OpenOverzicht`: een paar gegroepeerde queries over alle administraties van de gebruiker). Bij 200
    administraties × 5 jaar (919.000 boekingen): PostgreSQL 130 ms koud en 25 ms warm, SQLite 214 en 108 ms; zoeken
    (Ctrl+K) 150 en 123 ms. `KantooroverzichtTests`.

13. **Statusbolletjes, lege staten en ongedaan maken** (stap 3): `Statusstip` (ring = open, gevuld = klaar, warm =
    let op, lichtgrijs = uit) bij verkoopfacturen (nieuwe kolom Status: concept, ingelezen, open, vervallen, betaald;
    `Verkooplijstregel.Stand`), vaste activa, terugkerende facturen, perioden, bank (dubbel?), reservekopieën, btw-tabel,
    gebruikers en gearchiveerde administraties. `LegeStaat` = icoon, één regel en de knop om te beginnen (verkoop,
    activa, terugkerend, bank, inkoop, dashboard, startpagina). `Meldingen` (scoped) met `Meldingenhouder` in de layout:
    de bevestiging linksonder overleeft een navigatie, met "Ongedaan maken" na het boeken van een inkoopfactuur
    (tegenboeking, terug naar het document; niet als er direct is geactiveerd) en na het archiveren van een administratie.
    `MeldingenTests`.

14. **Formulieren, vaste koppen en meerdere regels tegelijk** (stap 4): `Formulierblok` (naam links, velden rechts) en
    `Opslaanbalk` (vast onderaan, "niet opgeslagen" zolang er iets gewijzigd is, Herstellen, en een vraag bij weggaan
    via `NavigationLock`) bij de instellingen van een administratie en de kantoorinstellingen (één Opslaan voor
    verwerken en overzichten). Kolomkoppen blijven bovenaan bij scrollen; een kader scrolt alleen horizontaal als de
    tabel echt te breed is (`.te-breed`, `kolommen.js`). Vinkjes en een actiebalk: verkoopconcepten definitief maken of
    verwijderen, documenten in Te verwerken verwijderen (`Bulk.Voer`: regel voor regel via de gewone dienst). `BulkTests`.

15. **Donkere weergave en dichtheid** (stap 5): in het gebruikersmenu Weergave (licht, donker, zoals het systeem) en
    Dichtheid (compact, ruim), per browser bewaard. `wwwroot/thema.js` (gewoon script in de kop, zodat er geen lichte
    flits is) zet `data-bs-theme="dark"` en de klasse `ruim` op `<html>`; `wwwroot/donker.css` (als laatste geladen)
    zet de kleuren om. Wat op papier hoort (factuur, factuurontwerp, PDF-voorbeeld) blijft wit.
    `THEMA=donker node scripts/ui/schermafbeeldingen.js …` maakt alle schermen in donker (ook `DICHTHEID=ruim`).
    Nieuwe vaste kleuren in de CSS: ook een donkere waarde in `donker.css` geven.

16. **Merkteken** (gekozen uit vier concepten): eerst de B, nu de S (Sifer) met de dubbele streep (zoals onder een totaal dat sluit), wit op
    roest. `favicon.svg` (met vlak) en `favicon-merk.svg` (alleen het teken, de kopbalk zet het roestvlak eronder) in
    de huisstijl; de Windows-app heeft `sifer.ico` (16 t/m 256 pixels) als programmapictogram en in de
    titelbalk van elk venster (`Merk.cs`; de proef controleert dat hij er is). Nog niet: een eigen kantoorlogo
    uploaden voor op de rapporten (de verkoopfactuur heeft al een logo per administratie in de factuurlay-out).

17. **Naam: Sifer** (Fries voor cijfer) met als merkteken de S met de dubbele streep, wit op oranje (roest). In alle
    zichtbare teksten van beide apps, de Windows-app (`Sifer.exe`, venster, zip `Sifer-win-x64`, pictogram
    `sifer.ico`), de naam in de authenticator-app en de auditfile. Intern blijft het Boekerhouden (zie CLAUDE.md).

18. **Afschrijving wijzigen per datum** (README §3.14): `Herziening` (ingangsmaand, percentage per jaar) op het actief
    (kolom `Herzieningen`, JSON; migratie AfschrijvingHerzien in beide databases); het plan rekent er vanaf die maand mee,
    dus ook afschrijven, activastaat en achterstand. Let op: `Activum` (domein) is een record met een lijst erin; vergelijk
    niet met `==` zonder die lijst gelijk te zetten (zie `ActivaDienst.Bewaar`). Foutmeldingen van Opslaan op de
    activakaart staan nu bij de knop (ze stonden bovenaan, buiten beeld). `HerzieningTests`, `ActivaTests`.

19. **Stapel splitsen** (README §3.19): één PDF met veel inkoop- of verkoopfacturen aanleveren, voorstel waar te
    knippen (`Stapelsplitser`), miniaturen met knipplekken en een pagina groot ernaast (`Stapelvlak`, `stapel.js`),
    scans op de achtergrond door de tekstherkenning, na Splitsen elke factuur via de gewone weg van inlezen
    (`StapelDienst`). `PdfStapelTests`, `StapelTests`; browsercontrole met `node scripts/ui/stapel.js <map>` (maakt de
    stapel met `scripts/ui/maak-stapel.py`, vereist reportlab). Let op: `scripts/ui/schermafbeeldingen.js` loopt op
    10 november vast op een oudere stap (memoriaal, link *Herhalen*) en moet nog worden bijgewerkt. De overdracht mist
    nog de btw-module, vennootschapsbelasting, loonjournaal, privégebruik auto en het verkoopboek voor ingelezen
    facturen (wel in README §3.2–§3.18).

20. **Bonnetjes, CAMT.053 van 2019, instellingen** (11 november): een foto wordt vóór de tekstherkenning een scan
    (`Fotoverbetering`: rechtop, grijs, belichting vlak, contrast, vlakken weg, rechtzetten; SkiaSharp, MIT) en een bon
    krijgt zijn bonnummer als factuurnummer (README §3.20); CAMT.053 `001.08` naast `001.02` (README §3.7); na Opslaan
    van de instellingen van een administratie terug naar het hoofdscherm met de melding linksonder.
    `FotoverbeteringTests`, `tests/Fictief/administratie/maak-bon.py` maakt de verzonnen telefoonfoto.

21. **Bonnen-stresstest** (README §3.20): 25 verzonnen bonnen (`scripts/bonnen/maak-bonnen.py`) door de hele keten
    (`BonnenstressTests`, draait alleen met `BOEKERHOUDEN_BONNENMAP`); 24 van 25 goed. Tesseract leest sindsdien in twee
    standen (psm 3 en 4) en kiest de beste. Een echte bon van de gebruiker staat in `testdata/bonnen/` (niet in git).
    13 november: bonnen in een ordner (`maak-ordnerbonnen.py`, 7 van 10): ringen weg (`WisDik`), de bon uitsnijden
    (`Uitsnede`), zachter contrast bij lichte inkt. Vier echte foto's van de gebruiker (alleen als kleine afbeelding,
    640×480) in `testdata/bonnen/echt/`: de uitsnede klopt; voor de tekstherkenning zijn ze te klein, de originelen
    (volle grootte) zijn nog nodig om de herkenning echt te toetsen. Daarna in 1500×2000 (`testdata/bonnen/groot/`): de scans
    zijn goed leesbaar, maar Tesseract leest matrixletters slecht; een extra leesronde met dikkere
    inkt (3×3-minimum) won niet op de bonnen zelf en is niet opgenomen. Een onleesbaar logo geeft geen straat of
    kolomkop meer als naam. Daarna een andere motor: **PaddleOCR** (PP-OCRv5 via RapidOcrNet en ONNX Runtime,
    `PaddleOcr`, README §3.20), met Tesseract als terugval; leest de vier echte bonnen goed (naam, datum, totaal,
    btw). De bonnenstresstest gebruikt dezelfde motor als de app (`BOEKERHOUDEN_OCR=tesseract` voor Tesseract):
    25 van 25 en 8 van 10 in een ordner. Let op: RapidOcrNet is gebouwd tegen SkiaSharp 3.x, wij draaien 4.155; dat
    werkt (getest), maar controleer het bij een update van een van beide.

22. **Pinbetaling bij een bon** (README §3.8): het afletteren herkent een afschrijving zonder tegenrekening als de
    betaling van een bon op bedrag, dag (uit de omschrijving of de boekdatum) en winkelnaam (`Afletteren/Pinbetaling`,
    stap 3b in `Afletteraar`); zeker bij precies één bon. `PinbetalingTests` met 50 willekeurige bonnen.

23. **Verkoopfactuur verwerken als inkoop** (12 november): gebied aanwijzen op het origineel, variabelen in de
    omschrijving (`#klant`, `#maandnr`), een standaardomschrijving voor ingelezen verkoopfacturen (kantoor), en het
    scherm in de opzet van het verwerkscherm van inkoop (`Verkoopregels` met `Verwerken`, `Verkooporigineel`).

24. **Omvangtest** (`OmvangStressTests`, `BOEKERHOUDEN_OMVANG=300`): 300 administraties × 5 jaar × 500 facturen en
    500 bankmutaties (1,5 miljoen boekingen, 4,2 GB in PostgreSQL): alle schermen onder 150 ms. Niet gemeten:
    SQLite, meerdere gebruikers tegelijk, echte PDF-groottes (documenten staan in de database).

25. **Samenwerken vanuit de Windows-app** (beveiliging.md, punt 16 in §5; LEESMIJ van de app): de app kent drie
    werkwijzen (`Lokaal/Werkwijze`): alleen, kantoorserver (de app start de webapp in zijn eigen proces op het
    SQLite-bestand, `Kantoorserver.Start`) en werkplek (`Kantoorvenster`: een WebView2-venster op de server).
    Inloggen zonder wachtwoord met een sleutel per Windows-gebruiker per pc (`ApparaatDienst`, `Werkpleksleutel`,
    `Werkplekopslag` met DPAPI); de beheerder koppelt werkplekken en zet de toegang per administratie onder
    *Beheer, Gebruikers en toegang*; wisselen van werkwijze onder *Beheer, Delen* (`Werkwijzebeheer`).
    Het Windows-deel is alleen in de CI te draaien (`--proef map --kantoorserver`); een tweede pc koppelen is
    niet automatisch getest: dat moet de gebruiker op twee pc's proberen.

26. **Stresstests samenwerken, reservekopie en update** (12-13 november): `GelijktijdigStressTests`
    (`BOEKERHOUDEN_GELIJKTIJDIG=5`; vijf gebruikers tegelijk, op PostgreSQL en SQLite: geen fouten; twee gebruikers
    met hetzelfde boekstuk of dezelfde nieuwe leverancier krijgen een gewone melding, `Databasefout.IsDubbel`) en
    `KopieEnUpdateStressTests` (`BOEKERHOUDEN_KOPIESTRESS=600`; kopieën terwijl er gewerkt wordt, update, mislukte
    update, onderbroken situaties). Daaruit: de ruimtecontrole vóór een kopie of update (`Reservekopieen.MaakRuimte`).
    Open: inkoop inlezen wordt traag (1 s per factuur) als vijf gebruikers dat tegelijk in dezelfde administratie
    doen; en één CI-run was rood op een niet-gevonden wankele test (run 197).
27. **Stresstests foutzoeken** (21 november), alle met vaste controles (`Praktijk/Invarianten`: proefbalans,
    debiteuren/crediteuren tegen de openstaande posten, bank, btw-aansluiting, activastaat, keten):
    `Praktijk/JaarTests` (een heel jaar en de jaarovergang), `WijzigenNaVastleggenTests` (na de aangifte en na
    afsluiten), `TegelijkTests` (vier gebruikers aan hetzelfde), `ReeksTests` (willekeurige reeksen met seed;
    `BOEKERHOUDEN_STRESS_REEKS=600:1,2,3`), `MisleidenTests` (het leergeheugen misleiden), `HerstelTests`
    (afgebroken bankimport), `PraktijkTests.Vijf_keer_zo_groot` (`BOEKERHOUDEN_STRESS_PRAKTIJK=5`: 500 + 500),
    `ToegangOveralTests` (elke dienstmethode door een buitenstaander), `BankformatenTests`, `FiscaleRandgevallenTests`,
    `Documenten.Tests/FactuuropmakenTests` en `scripts/ui/druk.js` (dubbelklikken, twee tabbladen, trage verbinding).
28. **Voorbeeldjaar** (21 november): een vast jaar (2025) met de hand uitgerekend, `docs/administratie/voorbeeldjaar-2025.md`
    (om door een accountant na te rekenen), en `Praktijk/VoorbeeldjaarTests` die elk bedrag tot op de cent controleert
    (saldi, vier btw-aangiften per rubriek, openstaande posten, activastaat, vpb). Vond: verlegde btw viel weg bij 0 in
    het btw-veld. **Open: de uitkomst laten narekenen door de accountant.** Daarna (voorgesteld): btw-randgevallen,
    jaarafsluiting en doorschuiven, auditfile heen en terug met XSD, beveiligingsscan.
29. **Samenhang** (21 november): `Praktijk/Samenhang` controleert dat hetzelfde getal langs elke weg gelijk is
    (proefbalans, kolommenbalans per jaar, per periode en per halfjaar, per maand, grootboekkaarten, journaal, balans
    en W&V, verkoop- en inkoopboek tegen hun dagboeken, auditfile, btw-jaar tegen de perioden, fiscale positie,
    aansluitingen, en het dashboard tegen grootboek en openstaande posten). Draait aan het eind van het voorbeeldjaar,
    de jaar-, praktijk-, reeks-, tegelijk- en wijzigtests. Vond: het dashboard toonde een tegoed van een klant als
    nog te ontvangen (`DashboardDienst.Open` nam de absolute waarde).
    Gevonden en opgelost: dubbele boekingen en gaten in de nummering bij tegelijk werken (vergrendelen en daarna
    opnieuw kijken; SQLite neemt de schrijfvergrendeling meteen), aangifte intrekken na afsluiten, een latere creditnota
    op een eerdere peildatum, verzamelbetaling bij veel open posten, IBAN van een bekende leverancier op een factuur
    van een ander bedrijf, factuurnummer onder het label in twee kolommen, MT940-label na een afgebroken regel, CAMT
    over meerdere dagen. Bewust zo gelaten: een factuur op een andere naam op het eigen adres boekt wel vanzelf.
    Niet in het pakket (dus niet getest): KOR, margeregeling, ICP-opgave en oninbare vorderingen.
30. **Twee jaar** (25 november): `Praktijk/TweejaarTests` doorloopt 2024 en 2025 tegen een eigen rekenmodel:
    verkoop- en inkoopfacturen per maand (met `BOEKERHOUDEN_STRESS` ruim 500 van elk), creditfacturen en
    inkoopcreditnota's die met de factuur in één betaling worden verrekend, deelbetalingen over de jaargrens, te veel
    betaald, verzamelbetalingen, nooit betaald, een pand van 350.000 dat de bank rood zet tot de hypotheek komt
    (aflossing en rente per maand), inventaris, een bestelbus die in 2025 met boekverlies wordt verkocht, afschrijven per
    maand, btw per kwartaal vastleggen en betalen, perioden afsluiten, en aan het eind beginbalans 2025, open posten per
    factuur, btw per kwartaal, activastaat, nummering, inkoop- en verkoopboek, automatiseringspercentage, auditfile
    heen en terug en `Samenhang`. Uitkomst: geen verschillen (ook op SQLite; 500 + 500 in ruim een minuut).
    `VerzamelbetalingTests`: een factuur die al los betaald is en daarna nog eens in een verzamelbetaling staat, wordt
    niet vanzelf geboekt. Daarna (26 november) opgelost: het standaardschema heeft rekeningen voor bedrijfsgebouwen
    (0100 `BMvaBegVvp`, 0110 `BMvaBegCae`, 4820 op `WAfsAmv`: de precieze code op niveau 4 kon niet worden nagegaan;
    een actief op 0100 krijgt 30 jaar voorgesteld), en *Vastleggen* van een btw-aangifte boekt het afrondingsverschil in
    het memoriaal van de btw-rekening naar 4910 *Afrondingsverschillen btw* (functie `Afrondingsverschillen`; een
    administratie zonder die rekening krijgt hem dan, op het eerste vrije nummer vanaf 4910); intrekken laat die boeking
    vervallen. Het voorbeeldjaar gaf daardoor 1,60 meer resultaat en 1 euro meer vpb. Bewust zo gelaten: de
    verkoopopbrengst bij een desinvestering is zonder btw (de btw gaat via een verkoopfactuur).
31. **Lay-out, techniek en de keten** (26 november):
    - `scripts/ui/verschuivingen.js` meet verspringen bij laden en elke pagina op 1024 tot 2560 breed (ook zoom, smalle
      zijbalk, ruim, live kleiner en groter): van 248 naar 0 meldingen. Opgelost: openstaande posten en de btw-aangifte
      vielen op een laptop met zoom van het scherm (kolommen compacter, de aangifte onder de perioden onder 1180 breed),
      het paneel van de factuurlayout gaat eronder als het er niet naast past, het vraagteken viel over *Opslaan*, het
      memoriaal toonde even 01-01-0001 en sprong daarna, de btw-tabel (Beheer) sprong bij het laden.
    - Technische review: een uitgezette gebruiker kon nog inloggen (`Identiteit/Aanmelder`, ook `IsBeheerder` kijkt
      naar actief); gebruikers, werkplekken, administratie aanmaken en een auditfile inlezen controleren de rol in de
      dienst zelf; dubbel terugdraaien en verwijderen tegelijk (slot eerst); verwijderen van een verkoopconcept onder
      het slot; afsluiten en heropenen in een transactie; een creditfactuur en automatisch afletteren lezen de
      openstaande post onder het slot opnieuw; afbeeldingen boven 64 megapixel worden niet uitgepakt
      (`Afbeeldingsgrens`); een PDF zonder .pdf-naam wordt ook gescand; Chromium stopt als een PDF wordt afgebroken;
      de eerste beheerder één tegelijk; indexen op `Boekingen(AdministratieId, Datum)` en `BoekingId`; CSP zonder
      `ws: wss:`; `UseForwardedHeaders` (proxy op loopback) en een rem op inloggen per IP (`Inlogrem`, 30 per 5 minuten).
      **Open (besluit):** de documentmap kan in de webapp door elk kantoorlid op elk pad van de server worden gezet;
      automatisch verwerken laadt na elke boeking alles opnieuw (traag bij honderden mutaties in één afschrift).
    - `Praktijk/KetenTests`: inkoop, verkoop en bank met de lastige gevallen samen (korting als regel, betaling op
      alleen het kenmerk, ICP met betalingskorting, uitvoer, deelbetaling en crediteren met terugbetaling, twee
      facturen met hetzelfde bedrag, aanbetaling vóór de factuur, storno en opnieuw, EU-dienst en verlegd, hetzelfde
      nummer bij twee leveranciers, creditnota na deelbetaling en terugbetaling, factuur en kosten verdeeld, een dag
      overlap tussen afschriften). Vond: een geboekte bankmutatie kon niet worden teruggedraaid (nu
      `BankDienst.Terugdraaien`, op het scherm bij *Ook geboekt*), en een dag overlap gaf een valse melding over het
      beginsaldo.

32. **Zoekkeuze** (2 december): overal waar je een leverancier of klant kiest (filter in het inkoop- en
    verkoopboek en de openstaande posten, het venster met open posten bij de bank, inkoopfactuur verwerken, nieuwe en
    ingelezen verkoopfactuur, terugkerende facturen) een knop met een paneel met zoekveld bovenaan
    (`Components/Gedeeld/Zoekkeuze` en `Keuzezoeker`: naam of code, zonder hoofdletters of accenten; eerst wat
    ermee begint, dan het begin van een woord, dan ergens in de naam, als laatste via de code). Pijltjes, Enter en Esc;
    `scripts/ui/zoekkeuze.js` controleert het met 100 leveranciers en 200 klanten.
33. **RGS-code en margegroep zoeken** (4 december): op het rekeningschema dezelfde Zoekkeuze voor de RGS-code (code met
    omschrijving; *Andere code* voor een code die er niet in staat) en de margegroep (*Nieuwe margegroep* typen). De lijst:
    de codes van de meegeleverde schema's en het eigen schema, aangevuld met het RGS-werkboek dat de beheerder inleest bij
    de kantoorinstellingen (`RgsDienst`, tabel `Rgscodes`, vanaf niveau 3, zonder vervallen codes; het werkboek zelf komt
    niet in het pakket). Hoogstens 200 treffers tegelijk in de lijst. Vond onderweg: snel typen in het zoekveld liet
    letters wegvallen (de waarde werd bij elke toets vanaf de server teruggezet); opgelost voor alle keuzelijsten.
    `scripts/ui/rgskeuze.js` controleert het in de browser.
34. **Betalingen bij een openstaande post** (7 december): een post in de openstaande posten aanklikken klapt eronder de
    factuur en elke boeking uit die hem betaald of gecorrigeerd heeft (datum, dagboek en boekstuk als link, omschrijving,
    bedrag), en een verrekende creditnota als verrekening zonder boeking (`Openpost.Bewegingen`). Aanleiding: een
    factuur die dubbel betaald leek terwijl de bank maar één betaling had; de tweede regel stond met hetzelfde
    factuurnummer in een ander dagboek. Voorheen opende de klik de factuur; die link staat nu op de eerste regel. Een
    pijltje voor elke post, en in de kop van de tabel één voor alle posten tegelijk (open of dicht).
35. **Openstaande posten bij het afletteren** (13 december): in het verwerkpaneel van de bank rechts boven de regels de
    knop *Openstaande posten*: het bestaande venster (`OpenpostenVenster`, ook via dubbelklik of F2) met alle posten van
    debiteuren en crediteuren, nu met soort, omschrijving (van de factuurboeking: `Bankverwerking.Omschrijvingen`) en het
    factuurbedrag, en zoeken ook op omschrijving en factuurbedrag. *Posten in venster* (`OpenpostenExtern`) en
    `BankDienst.OpenPosten` hebben de omschrijving ook.
36. **Stresstest uitgebreid** (14 december): `ReeksTests` doet nu ook verzamelbetalingen (met korting), betalingen in
    het memoriaal, bank terugdraaien en afletteren vanuit *te verwerken*; `Invarianten` controleert dat de betalingen
    onder een post optellen tot *Betaald* en dat de openstaande posten en de bank per post hetzelfde zeggen. Het venster
    Openstaande posten toont hoogstens 200 regels (zoeken vindt de rest); `scripts/ui/openposten-volume.js` meet het met
    1500 posten. Een CSS-regel met `:has(+ ...)` (stapel splitsen) maakte het weghalen van rijen overal traag (750 posten
    dichtklappen 0,75 s); nu een klasse `eind`, en een test verbiedt `:has(+`/`:has(~` in de stylesheets.
37. **Voortgang bij het inlezen** (16 december): slepen of kiezen bij Inkoop, Verkoop of overal (ook *Openen met* in
    Windows) toont rechtsonder een kaart (`Inleesvoortganghouder` in de layout, `Inleesvoortgang` scoped): een ring met
    per uitkomst een segment (automatisch geboekt, te verwerken, niet herkend, al ingelezen, niet ingelezen), de
    aantallen en per bestand de uitkomst met een link. Ging alles goed, dan sluit hij na 8 s (een balkje telt af, wacht
    bij aanwijzen); anders blijft hij staan. Animaties (CSS, `iv-*`, uit bij `prefers-reduced-motion`): glans op het
    bestand dat bezig is, pulserend stukje in de ring, bolletje ploept, uitkomst schuift in, getallen tellen op (via
    `@key`), golf en vinkje bij klaar, wegschuiven bij sluiten.
    Vervangt de losse meldingen (dubbel linksonder, quarantaine en te groot boven de lijst). Meer dan 250 bestanden
    tegelijk gaf een fout (`GetMultipleFiles`); nu worden de eerste 250 ingelezen en de rest gemeld.
    `Overalingelezen` heeft `Geboekt`, `Dubbel` en `Document`. Browsercontrole: `scripts/ui/inslepen.js`.
38. **Windows-app doorgelicht** (17 december): vijf zoekers (venster, lokaal, SQLite, inlezen, prestaties) met per groep
    een tegenlezer. Opgelost: *opnieuw starten* (reservekopie terugzetten, delen, ander adres) liet Sifer verdwijnen,
    want `Application.Restart` start de nieuwe terwijl de oude het slot nog heeft; nu start `Herstarter.Nu` hem met
    `--herstart` en wacht die op het slot (`Lokaal/Eenmalig`, getest op Linux: slot en pijp werken daar ook). De eerste
    Sifer luistert meteen na het slot (niet pas als het venster er is): bestanden van *Openen met* tijdens het
    opstarten wachten in een rij. Sluit de vorige net af, dan wordt een volgende start zelf de eerste; reageert hij
    niet, dan een melding in plaats van stil stoppen. Nog eens op Sifer klikken haalt het venster naar voren
    (`AllowSetForegroundWindow`). De bank las bij meer dan 20 afschriften niets in (`GetMultipleFiles` gooide).
    Reservekopieën: de klaargezette kopie wordt bij het terugzetten nooit opgeruimd (`beschermd`); zijn de huidige
    gegevens beschadigd, dan gaan ze als ruwe kopie opzij en wordt toch teruggezet (lukt dat niet, dan terug zoals
    het was); een kopie heet `.bezig` tot hij gecontroleerd is, en resten van een afgebroken kopie ruimt de volgende
    op; weggooien en het bewaarschema gelden ook in de tweede map (alleen bij hetzelfde controlegetal; de
    noodopruiming bij een volle schijf niet); één kopie tegelijk (slot). De dagelijkse kopie hoort niet meer bij het
    starten maar bij `Dagelijksekopie`: na het openen op de achtergrond en daarna elk uur kijken (ook de
    kantoorserver). Een achtergebleven slot van een afgebroken update (`__EFMigrationsLock`) haalt het starten weg
    (`Databaseupdate.HaalSlotWeg`); anders wachtte elke start eindeloos.
    *Openen vanuit Windows en loslaten* (18 december): Openen met, dubbelklikken en op het pictogram slepen navigeren
    niet meer weg (niet-opgeslagen werk). `wwwroot/openen.js` (in `App.razor` en in `index.html` van de Windows-app)
    houdt een rij bij en levert één keer tegelijk aan een vrij veld: een auditfile aan `#auditfile` (anders een
    melding met de knop Nieuwe administratie), de rest aan `#overal-inlezen`, dat nu op elke pagina met invoerrecht
    staat (op pagina's met een eigen sleepvlak zonder slepen op de hele pagina). De pagina blijft staan; Inkoop,
    Verkoop, Bank en het memoriaal laden zelf opnieuw (`AdministratieKader.NaInlezen`). Kan er niets worden ingelezen
    (alleen inzien, gearchiveerd), dan een blijvende melding met de reden en Verwerpen. Wachtende bestanden horen bij
    de administratie waarin ze binnenkwamen: staat er intussen een andere open, dan vraagt de melding *Inlezen in
    deze administratie*. Merktekens: `data-sleepdoel`, `data-gekoppeld` (sleepvlak.js klaar), `data-geleverd` (door
    openen.js gezet: niet navigeren) en `data-inlezen-niet="reden"`. Loslaten buiten een vrij sleepvlak komt ook in
    de rij (de WebView opent het bestand nooit zelf); `sleepvlak.js` licht niet op zolang een ander bestandsveld bezig
    is. Het venster levert in stukken van 1,5 MB (`Lokaal/Bestandslevering`, `siferDeel` en `siferOpen`); te groot
    (auditfile 200 MB, de rest 20 MB) of onleesbaar staat in de melding. De rij van het venster (`Lokaal/Bestandsrij`:
    350 ms bundelen, opnieuw proberen, na 20 s opgeven met een melding en een regel in `fouten.log`) is op Linux
    getest. Een auditfile komt nooit als document in Inkoop of Verkoop (`InleesDienst.IsAuditfile`, ook in het eigen
    sleepvlak). Een loonjournaal uit Windows wacht op het memoriaal tot het lopende koppelen klaar is. Het register
    voor Openen met wordt alleen geschreven als er iets anders staat (`Lokaal/Bestandskoppeling`). Controle:
    `scripts/ui/openen.js <afdruk.xaf>`. Let op: een werkplek met deze versie levert niets af bij een kantoorserver
    met een oudere versie (geen openen.js; na 20 s een melding). Nog open: de rij van openen.js leeft in de pagina,
    dus een volledige herlaadbeurt (verlopen sessie op een werkplek, na het inloggen) raakt wachtende bestanden kwijt.
    *Snel wisselen*: de proef van de Windows-app in de CI zag een fout in beeld na snel heen en weer tussen pagina's.
    Een component geeft na de eerste weergave (na een `await`) zijn element aan een script, maar dat element kan dan
    al weg zijn; `sleepvlak.js` kreeg `null` en gooide (sinds overal inlezen op elke pagina staat, veel vaker). Elk
    script dat een element van een component krijgt (sleepvlak, factuurviewer, factuurontwerp, stapel) kijkt nu eerst
    of het er nog is, en `Sleepvlak` laat een koppeling los die pas na het opruimen klaar is. Controle:
    `scripts/ui/snelwisselen.js` (`SnelwisselenTests` bewaakt de scripts).
    *Werkplekken van de kantoorserver*: een sessie draagt de werkplek mee (claim `werkplek` = de vingerafdruk). Elke
    minuut kijken het cookie (`Identiteit/Stempelcontrole`, als `ISecurityStampValidator`) en een open scherm
    (`HervaliderendeAuthenticatieStatus`) of die werkplek nog aan dezelfde gebruiker gekoppeld is
    (`ApparaatDienst.HoortBijWerkplek`); ontkoppelen of aan een ander koppelen raakt zo alleen die werkplek. Op de
    kantoorserver komt een sessie zonder werkplek niet binnen (een oud cookie na een update: één keer opnieuw
    aanmelden, dat doet het venster zelf). De werkplek van de kantoor-pc zelf is niet te ontkoppelen
    (`--Kantoorserver:EigenWerkplek`, `Werkomgeving.EigenWerkplek`; in de lijst 'kantoor-pc' zonder knop). Afwijzen en
    Ontkoppelen maken een werkplek 'geweigerd' (`Apparaat.GeweigerdOp`, `ApparaatDienst.Weiger`): Meld antwoordt
    Geweigerd en hij staat niet meteen weer te wachten; bij aanwijzen Toelaten (wacht dan op koppelen) of Verwijderen.
    Nog met de hand op Windows te bekijken (alleen zichtbaar op de kantoorserver): de geweigerde regel in Gebruikers en
    toegang.
    *SQLite en sommen*: dashboard, bankstand, aansluitingen, kantooroverzicht en auditfile tellen op in de database (zie
    de valkuil over SQLite in §5; een mutatie openen bij 10.000 bankboekingen ging van 29 s naar 0,05 s). Na een
    geboekte factuur alleen afletteren, en alleen bij mutaties die erbij kunnen horen (1 s naar 30 ms per factuur).
    Automatisch verwerken laadt de bankcontext één keer en werkt daarna alleen bij wat een boeking veranderde (1000
    mutaties: 54 s naar 17 à 22 s). Te verwerken bankmutaties staan er allemaal in, ook boven de duizend. Namen staan op
    alfabet na het ophalen (`Weergave.Namen`, nl-NL). Het zoekvenster wacht 250 ms (`Typpauze`) en breekt een lopende
    zoekopdracht af, ook halverwege (`ZoekafbreekTests` breekt af bij elke opdracht naar de database: daarna hoogstens
    nog één). Relaties met dezelfde naam staan altijd in dezelfde volgorde (`Weergave.OpNaam`): bij een IBAN
    dat bij twee relaties staat, wint de eerste, en daarmee de sleutel in het leergeheugen. De bankaansluiting haalt
    van boekingen zonder mutatie alleen die in het venster op. `QueryplanTests` kijkt naar elke index op de regels
    (rekening en kostenplaats) en dekt ook kostenplaatsen, grootboekkaart, maandoverzicht, kolommenbalans, openstaande
    posten en de activastaat; `KostenplaatsDienst.Boekingen` gebruikt daarom de EXISTS-vorm. Voor later: SQLite heeft
    geen statistieken (`PRAGMA optimize` bij de dagelijkse kopie?).
    *Inlezen los van de pagina*: `sleepvlak.js` houdt de gekozen bestanden vast, `Bestandskeuze` leest ze daaruit
    (`IJSStreamReference`) en `Inleesvoortgang.Lees` draait de ronde: één tegelijk, en wat erbij komt (ook op een
    andere pagina) sluit aan op dezelfde kaart. Navigeren, de zijbalk of Ctrl+K breken de ronde niet meer af; een
    pagina die tijdens de ronde openging, werkt daarna bij. Herkennen, boeken, opnieuw herkennen, een auditfile, een
    loonjournaal en een afschrift lezen lopen buiten de draad van het venster (`Task.Run`), dus de Windows-app hapert
    niet meer. Een bericht van de browser mag 512 KB zijn (`Opstart.MaximumBericht`; de namen van ±200 bestanden
    braken bij 32 KB de verbinding van de kantoorserver), en het sleepvlak geeft hoogstens 250 bestanden per keer
    (de rest wacht in de rij van openen.js, `window.siferWacht`). `Bestandoverdracht` heeft een rij per doel: het
    memoriaal neemt loonjournaals één voor één ('daarna nog N'); hetzelfde bestand twee keer wacht maar één keer. Een
    leeg bestand heet 'leeg'. *Na het wachten*: Blazor houdt het component van een pagina vast als alleen de
    administratie verandert (zelfde pagina, ander Id). Elke pagina met een lange stap legt de administratie vast en
    kijkt daarna of hij er nog is (`Hier(administratie)`, `NaHetWachtenTests`); anders geen uitkomst op dit scherm maar
    een melding met een link (`Meldinglink`). Een omgezet PDF-afschrift wordt alleen bij zijn eigen administratie
    ingelezen; een loonjournaal gaat terug in de rij van zijn eigen memoriaal; een auditfile navigeert niet meer weg
    als de gebruiker al verder is. Het sleepvlak houdt alleen bestanden vast als de pagina ze neemt (`data-vasthouden`)
    en herkent ze aan naam en grootte. Venster sluiten tijdens een ronde: de regel in het wijzigingslog zit in dezelfde
    transactie als de boeking (`AuditDienst.Voeg`; `WijzigingslogSamenTests` laat het losse `Log` falen alsof het proces
    direct na de commit stopt, en controleert dat er in de diensten geen `audit.Log(` meer volgt op opslaan of commit),
    en een kopie in de documentmap komt er in één keer (`InkoopDienst.SchrijfNieuw`: eerst `~….sifer-deel`, dan
    verplaatsen; een achtergebleven deel ouder dan een uur gaat weg). Overal inlezen gaat na afloop alleen naar de
    werklijst als de gebruiker intussen niets invulde of koos: sleepvlak.js telt `input` en `change` (geen
    bestandsvelden), het sleepvlak leest de stand bij het kiezen (`Invoerstand`) en vraagt na de ronde
    `IngevuldSinds`; bij twijfel blijft de pagina staan. Controle: `scripts/ui/inslepen.js` (Instellingen invullen
    tijdens 40 facturen).
    *Opstarten en viewer*: de OCR-modellen laden pas bij de eerste scan of foto (`UitgesteldeOcr`); bij het starten
    wordt alleen gemigreerd als er een migratie openstaat; overal inlezen leest en scant een PDF één keer; de
    Windows-app wordt met ReadyToRun gepubliceerd; kopieën van geopende originelen staan in een eigen map en zijn na
    een dag weg (`Origineelkopieen`). De losse factuurviewer is één venster: een volgend document komt in hetzelfde
    venster en dezelfde WebView2 (`Viewerhouder`, `Viewerbron`); is hij geminimaliseerd, dan komt hij terug en vooraan
    zonder de focus te nemen (een viewer die gemaximaliseerd was, komt terug in normale grootte: gemaximaliseerd
    terugzetten kan Windows alleen door het venster te activeren, en dan pakt het de focus). factuurviewer.js ruimt
    bij stoppen het pdf.js-document en de luisteraars op; geen PDF toont `externLeeg`. Snel wisselen: stoppen breekt
    elk wachten in `laad()` af (`tenzijGestopt`; pdf.js liet de belofte van een tijdens het openen opgeruimd document
    soms nooit afgaan, dan bleef `extern` en het scherm erop wachten), een nieuwe viewer stopt de vorige in hetzelfde
    element (`container.viewer`), en een koppeling die terugkomt als het scherm al verder is, gaat meteen weg
    (`Viewerkoppeling.Sluit`, met `viewerRonde` op het verwerkscherm); controleer met `node scripts/ui/viewerwissel.js`
    (telt workers, kanalen en focusluisteraars). kolommen.js onthoudt de metingen per kolom, breedte en paginastand
    (bij een andere vensterbreedte 21 in plaats van 18.136 metingen bij 3000 rijen), en meet opnieuw na focus, invoer
    of een vinkje (:focus, :checked); :hover mag de breedte van een cel niet veranderen. Controleer met
    `node scripts/ui/kolommeten.js`. Nog met de hand op Windows: een tweede factuur openen terwijl de viewer
    geminimaliseerd is of achter het verwerkscherm staat.
39. **Schermen doorgelopen op wat beter of mooier kan** (20 december; bevindingen in §2, *Uitstraling: vervolg*). Gebouwd: bij een
    nieuwe verkoopfactuur staat het voorbeeld op een laptop en in het venster van de Windows-app (1281-1760 breed)
    naast tekst en knoppen, direct onder de regels, in plaats van onderaan buiten beeld (`verkoop-kop`/`verkoop-onder`
    in `VerkoopfactuurPagina`; de regels houden de hele breedte, breder dan 1760 staat het voorbeeld naast het hele
    formulier); controleer met `node scripts/ui/verkoopvoorbeeld.js`. Het bankpaneel heeft één knoppenbalk zoals
    inkoop (*Boeken*, *Bewaren*, *Factuur toevoegen*, rechts *Verwijderen*), *Nog een regel* onder de regels, en de
    btw-keuze en de kop *Btw-bedrag* passen ook op het smalste paneel, met en zonder kostenplaats
    (`schermafbeeldingen.js` meet dat bij bank-breed-paneel). De knoppen in de kop zijn gelijk: bij Bank één knop
    *Afschrift inlezen* met *PDF omzetten* in het menu ernaast (zoals *Facturen inlezen*), *Nieuwe relatie*,
    *Nieuwe rekening* en *Nieuwe regel* rechtsboven (`Uitklapformulier ZonderKnop`, met dezelfde knop in de lege
    staat), en de tabbladen bij Bank grijs zoals bij Inkoop (`paginatabs`); controleer met `node scripts/ui/kopknoppen.js`.
40. **Bank als afschrift** (20 december, op verzoek na een proef): de bank staat standaard zoals het afschrift bij
    internetbankieren: bovenaan de rekening als kaart met naam, IBAN, de aansluiting en het saldo groot rechts (de kop
    toont dan alleen wat er te verwerken is), één zoekveld met kleine filters voor datum, bedrag en verwerking, per dag
    een kop ("Vandaag", "Gisteren", "vrijdag 30 oktober"), per mutatie een rondje met de initialen in een vaste tint
    per naam, naam met de omschrijving eronder en het bedrag met + (bij, groen) of − (af); het paneel begint met
    hetzelfde rondje en bedrag. De oude tabel blijft als **Compacte weergave van de bank** (Instellingen › Verwerken ›
    Weergave, per administratie, `Administratie.CompacteBank`, migratie `CompacteBank`, in de kop als
    `AdministratieKop.CompacteBank`, gelogd). Bewust afwijkend van de rustige regels (twee regels per mutatie, groene
    bedragen, gekleurde rondjes): de gebruiker koos ervoor; compact past er twee keer zoveel op een scherm. Hulp bij
    de rondjes en datums in `Components/Gedeeld/Afschriftweergave`; controleer met `node scripts/ui/bankweergave.js`
    (beide weergaven, zoeken, toetsenbord, paneel, donker, de schakelaar). Meteen hersteld: de puntjes in de
    aansluitingsregel (de spatie naast een `@if` viel weg).
41. **Dashboard rustiger** (20 december, uit de doorloop in §2): de tegels in een rij zijn even hoog (`.dashboard`
    rekt weer uit, met `grid-auto-rows: minmax(8.5rem, auto)`); zodat een kerngetal niet uitrekt tot de grafiek ernaast
    zijn de twee grafieken standaard twee rijen hoog (`Widgetkeuze.StandaardHoogte`; een opgeslagen grafiek zonder
    grootte wordt ook 2×2, één rij hoog kan bij *Aanpassen*). De titel van een widget is de link (`a.widgettitel`, een
    klein pijltje bij aanwijzen) in plaats van de losse, grote pijl rechts. Bij beide grafieken dezelfde schakelaar
    Grafiek/Tabel rechtsboven (`Weergavewissel`, twee icoonknoppen met `aria-pressed`), bij de tabel zonder legenda.
    De liquiditeit is een lijn zonder vlak eronder (dat las als een staaf) en de nullijn is duidelijker dan het raster.
    Meteen hersteld: in donker thema waren de rasterlijnen fel wit, de nullijn donkerder dan de rest en de punten wit
    omrand. Controleer met `node scripts/ui/dashboard.js` (vier, twee en één kolom, titel, schakelaar, donker).
42. **Startpagina op een wit vlak** (20 december, uit de doorloop in §2): de startpagina, Nieuwe administratie en
    Beheer staan op hetzelfde witte vlak als de pagina's in een administratie (`.startinhoud` in `vormgeving.css`, bij
    Beheer naast `.beheer-inhoud`; de regels voor de paginakop in `uitstraling.css` gelden ook op `.startinhoud`, niet
    op `.beheer-inhoud`, want die class heeft de samenstel-app ook). De zoekvelden zijn breed
    genoeg voor hun voorbeeldtekst (`.zoek-administraties`, `.zoek-wijzigingslog`, in `ch`). De tabel heeft vaste
    kolommen en de naam geeft mee (`rekt`), op één regel met de hele naam in de tooltip; `kolommen.js` laat de
    meegevende kolom niet smaller worden dan `data-min` (hier 200 px; daaronder schuift de tabel binnen het vlak).
    Archiveren, Uit archief halen en Verwijderen staan achter één knop met menu aan het eind van de regel (zichtbaar bij
    aanwijzen, Escape sluit); eerder liepen die knoppen en *gearchiveerd* buiten de tabel. Controleer met
    `node scripts/ui/startpagina.js` (1600, 1366, 900 en 520 breed, menu, zoeken, Beheer, donker).
43. **Grootboekkaart rustiger** (20 december, uit de doorloop in §2): vorige/volgende rekening heeft dezelfde pijltjes
    als vorige/volgende periode (`btn-link`, geen omrande knoppengroep meer; de eigen maat `.bladeren .btn` is weg, dus
    ook bij het bladeren door facturen zijn ze even hoog). De losse pijl naar de kolommenbalans naast het zoekveld is
    weg: vanuit de kolommenbalans gaat terug met de pijl en de kruimel in de kop (met dezelfde periode), anders via het
    menu. De acties in de kop zijn één groep (`.kaartacties`): is er naast de titel geen plek (1366 breed), dan staan
    rekening, periode en Downloaden samen op de regel eronder. Controleer met `node scripts/ui/grootboekkaart.js
    /tmp/afdruk.xaf` (pijltjes even groot en op één lijn, terug, bladeren, alle rekeningen, 1366, donker).
44. **Knoppen in de kop even hoog** (20 december, uit de doorloop in §2): de regels voor de paginakop in
    `uitstraling.css` (ruimte eronder, alle knoppen en keuzelijsten klein en 30 px, vinkjes op één lijn) zochten
    `.administratie-inhoud > .d-flex:first-child`, maar sinds de afdrukkop (21 november) staat die vóór de kop, dus
    golden ze in een administratie nergens: *Facturen inlezen*, *Nieuwe factuur*, *Opslaan* en de jaarkeuze waren
    36 px, knoppengroepen 29 px, de rest 30 px. De selector is nu `.administratie-inhoud > .afdrukkop + .d-flex` (en
    `.startinhoud > .d-flex:first-child`); onder de kop staat weer de bedoelde ruimte (24 px). `consistentie.js` meldt
    nu ook knoppen en velden in de kop die niet even hoog zijn (op de oude stand 18 pagina's op twee maten, nu geen).
    Valkuil: zet niets vóór de kop in `AdministratieKader` zonder deze selector mee te nemen (`PaginakopTests`).
45. **Voorbeeldtekst niet afgekapt** (20 december, uit de doorloop in §2): de kolom Eenheid van een verkoopregel is
    6,25rem (was 5,5rem: *uur, stuk* viel weg achter *uur, stu*). In een inkoopregel staat de omschrijving van de
    factuur als voorbeeldtekst; die is meestal langer dan de kolom en eindigt nu op puntjes, met de hele tekst in de
    tooltip (`Regelomschrijving`; regelvelden in `.regeltabel` en `.bankregels` hebben `text-overflow: ellipsis`).
    `consistentie.js` meet de voorbeeldtekst in elk veld (lettertype van het veld, ruimte uit de echte breedte:
    `clientWidth` van een invoerveld laat de padding al weg) en bezoekt nu ook Factuur verwerken; puntjes mét
    tooltip mogen. Op de oude stand 2 pagina's op twee maten, nu geen.
46. **Bank: aansluiting als status** (20 december, uit de doorloop in §2): de regel met de aansluiting op het
    afschrift (in de compacte weergave onder de tabbladen, als afschrift op de rekeningkaart) was een zin als *te
    vergelijken met het afschrift als alles verwerkt is*. Nu is het een `Statusstip`: *sluit aan*, *wacht op
    verwerken*, *verschil € …* (naar Aansluitingen) of *geen afschrift*, met de bedragen en wat er nog te verwerken
    is in de tooltip van de status (niet meer op de hele regel); *beginbalans wijkt af* krijgt het bedrag in de
    tooltip. In de balk voor gekozen mutaties staat *Rekening* voor het rekeningveld. `bankweergave.js` controleert
    beide (status met tooltip, geen zin, als afschrift en compact gelijk; het label zichtbaar).
47. **Documentatie met inhoudsopgave en zoeken** (20 december, uit de doorloop in §2): `/hulp` was één lange kolom met
    een blok links bovenaan. Nu staat hij op het witte vlak met links een vaste inhoudsopgave (sticky, het huidige
    hoofdstuk gemarkeerd, ook na een link als `/hulp#bank`) en een zoekveld: alleen de hoofdstukken met het woord
    blijven staan, in de tekst en in de inhoudsopgave, het woord licht op, *Niets gevonden.* als er niets is, Escape
    wist. Elk hoofdstuk is een `<section id>`; `wwwroot/hulp.js` zet alleen `hidden`, `aria-current` en een
    `::highlight` (CSS Custom Highlight API), zodat Blazor zijn tekst houdt. Valkuil: Bootstrap scrolt vloeiend; meet in
    een proef na `scrollIntoView({ behavior: 'instant' })`. Controleer met `node scripts/ui/hulp.js` (breed, scrollen,
    link, zoeken, niets, Escape, 1366, 520, donker).
48. **Het werkjaar** (20 december, uit de doorloop in §2): Balans, Perioden en de andere pagina's met een jaar- of
    periodekeuze openden op dit jaar, ook als daar nog niets in stond (na het inlezen van vorig jaar een leeg scherm).
    Nu openen ze zonder jaar in de link op het jaar met de laatste boekingen: dit jaar zodra daar iets in staat, anders
    het laatste eerdere jaar met boekingen; latere jaren tellen niet mee (`Periode.Werkjaar`). `GrootboekDienst.Jaren`
    geeft de jaren voor de keuze en het werkjaar in één keer; alle dertien pagina's gebruiken hem (`WerkjaarTests`
    controleert dat er geen oude standaard terugkomt). Een jaar of periode in de link blijft voorgaan. Controleer met
    `node scripts/ui/werkjaar.js <auditfile.xaf>` (een auditfile met alleen eerdere jaren).
49. **Inkoop met de kop van Verkoop** (20 december, uit de doorloop in §2): Inkoop › Te verwerken had alleen "alles
    verwerkt" of "3 te verwerken · oudste ingelezen" en geen periode. Nu staat er zoals bij Verkoop "3 te verwerken ·
    12 facturen in alle jaren · oudste ingelezen …" (de geboekte documenten in de periode) en in de kop *Alle jaren* en
    de periodekeuze zoals op *Geboekt*. Bewust standaard alle jaren: een werkvoorraad met een factuur van december en een
    van januari verliest anders altijd een van de twee uit beeld. Uit = het jaar van de laatste inkoopfactuur, in de
    link (`?van=&tot=`, blijft na opnieuw laden), op de factuurdatum of anders de dag van inlezen
    (`DocumentRegel.InPeriode`). *Opnieuw herkennen* gaat over de hele werkvoorraad. Controleer met
    `node scripts/ui/inkoopkop.js`.
50. **Zoeken bij Relaties** (20 december, het laatste punt uit de doorloop van de schermen): boven de lijst een
    zoekveld zoals bij Verkoop en de boeken (`zoekbalk`, zelfde plek en breedte), op naam, IBAN, btw- en KvK-nummer
    (spaties, punten en hoofdletters tellen bij de nummers niet mee), en ook code, standaardrekening, omschrijving,
    plaats en e-mail (`RelatieRegel.Past`). Niets gevonden = één regel *Geen relaties gevonden.* zonder lege tabel.
    Controleer met `node scripts/ui/relaties.js <auditfile.xaf>`. Daarmee is de rij *Uitstraling: vervolg* in §2 af.

51. **Uiterlijk en beweging met een frisse blik** (21 december): de hele app doorlopen alsof je hem voor het eerst
    ziet, en getoetst aan hoe moderne pakketten eruitzien en bewegen. Bijna elke paginawissel toonde 1 tot 8 beelden
    een leeg venster (tot 133 ms) en laadde zijn gegevens 3 tot 8 keer; nu blijven zijbalk en titel staan
    (`Zijbalkstand.Vorige`) en laadt een pagina één keer (`AdministratieKader`, bewaakt in `PaginakaderTests`). Het
    zoekvenster stond rechts van het midden; open menu's sloten niet bij een klik ernaast of met Escape. Vormgeving:
    één reeks voor hoeken en schaduwen, zijbalk op de ondergrond, dashboard als losse tegels, witte kolomkoppen,
    grafieken op maat met een kaartje bij aanwijzen, donker thema nagelopen (README: *Uitstraling*, *Grafieken*,
    *Menu's*). Beweging: `beweging.css` en `beweging.js`, met `scripts/ui/beweging.js` als controle (ook met "minder
    beweging"). Een pagina zelf beweegt nog steeds niet, en er is nog steeds niets vet. Bij het nalopen gevonden: bij
    openstaande posten deed kolommen slepen niets en liepen bedragen vanaf tien miljoen over elkaar (vaste maten in
    een `colgroup` gingen vóór `kolommen.js`); opgelost, en de tabellen per klant gaan samen mee.
52. **Bonnetjes in elke stand** (21 december, na een foto van de gebruiker waarop "de herkenning niet goed liep"): een
    bon op zijn kant, ondersteboven, flink scheef of van ver werd niet gelezen. De tekstzoeker van PaddleOCR meet nu
    eerst waar de tekst staat en onder welke hoek (`Tekstligging`, `IOcrMotor.LiggingAsync`), daarmee wordt de foto
    rechtgezet en bijgesneden (`Fotoverbetering.Scan`); op zijn kop gelezen = nog eens, omgekeerd. De omschrijving is
    het eerste artikel (`Bonregels`), een afgerond totaal telt niet, en een uitsnede houdt de kolom met bedragen.
    Moeilijke foto's: van 9 naar 27 van de 27 helemaal goed (`scripts/bonnen/maak-moeilijk.py`, README §3.20). De foto van
    de gebruiker staat niet in git; meten op een eigen foto: `herken <foto> --tekst` toont ook de gelezen regels.
53. **Leverancier in een logo of briefpapier** (22 december, na een inkoopfactuur van de gebruiker): de naam, het IBAN en
    de nummers van de leverancier stonden in één afbeelding onder de tekst; Sifer nam de klant als leverancier, met de
    rekening waar van werd afgeschreven. Is de leverancier niet zeker en niet bekend, dan leest Sifer nu de afbeeldingen
    op de eerste pagina (`Briefpapier`, `OcrLezer.LeesBriefpapierAsync`) en haalt de tekstanalyse daar de leverancier uit
    (`Briefhoofd`; README, *Logo of briefpapier als afbeelding*). Alleen bij inkoop (`leveranciers` in
    `Factuurherkenning`), en bij *Opnieuw herkennen* voor wat er al lag. Ook een JPEG die nog eens is ingepakt
    (ASCII85 of Flate, `PdfAfbeelding`) is nu te lezen, ook bij scans. Verzonnen voorbeelden:
    `tests/Fictief/administratie/maak-briefpapier.py`. Een logo als lijntekening (vectoren) kan niet: daar is een
    programma voor nodig dat de PDF tekent.

54. **Omschrijving onthouden** (22 december): een omschrijving met variabelen (*Schoonmaak #maand #jaar*) op een factuur
    staat bij de volgende factuur van die leverancier weer klaar, ook als het geheugen intussen opnieuw telt, de gebruiker
    de leverancier zelf kiest of een regel zonder omschrijving de rekening geeft (README, *Omschrijving*;
    `InkoopOmschrijvingTests`).

55. **Proeffacturen** (22 december): 54 verzonnen facturen van uiteenlopende soort (energie, telecom, webwinkel, notaris,
    bouw met G-rekening, jaarnota, creditfactuur, aanslag, tankpas, Duits, Frans, Belgisch, Engels), een deel ook als
    scan, foto en kopie. Van de eerste 34 soorten was vooraf 14 van 48 bestanden in elk veld goed, daarna 48; van 20
    nieuwe soorten 11 van 28 en daarna 27. Grootste vondst: van een scan of foto van een factuur werd soms de rechterkant
    met de totalen afgesneden (`Fotoverbetering.Uitsnede`). De gevallen staan in `FactuursoortenTests`. Blijft mis: een
    foto van een factuur met een gedrukte zijbalk over de volle hoogte (die lijkt op de rand van een ander vel; als scan
    of PDF gaat het goed).

56. **Autoherkenning in de bank doorgelopen** (22 december), met een verzonnen jaar van 322 mutaties. Grootste vondst: wat de
    gebruiker in het bankpaneel boekte, kwam nooit in het leergeheugen (alleen boeken met vinkjes en automatische
    boekingen); nu wel, dus na het ingestelde aantal keren gaat zo'n mutatie vanzelf. Verder: een nieuwe regel gaat voor de
    regel die al paste, een regel die niet op de eigen mutatie past geeft een melding, betere voorgestelde tekst, ook onder
    € 1, korte zoektekst alleen aan het begin van een woord, variabelen in de omschrijving van een bankregel, geld de andere
    kant op eerst laten zien (met de reden in het paneel), een bedrag vanaf € 1.000 dat in een smal paneel afgekapt werd, en
    een teruggedraaide mutatie niet nog eens uit het geheugen boeken (`BankLerenTests`,
    `AutoherkenningTests`).

57. **Een betaling op de kosten alsnog afletteren** (22 december), op verzoek: via kolommenbalans, grootboekkaart en boeking
    kwam de gebruiker bij *Aanpassen* uit, en daar was geen factuur te kiezen. Op een bankboeking staat nu *Afletteren*, met
    het venster van de openstaande posten; de boeking krijgt een nieuwe versie op de factuur (`BankDienst.AlsnogAfletteren`,
    `BankAlsnogAfletterenTests`). Werkt ook van de verkeerde factuur naar de goede.

58. **Automatisch boeken slimmer** (22 december), op verzoek en na akkoord op het voorstel. (1) Een goedgekeurd hoger bedrag
    verruimt de grens in plaats van de telling opnieuw te beginnen (na 10, 12 en 500 gaat 480 vanzelf); alleen een ander
    IBAN of adres of een andere keuze begint opnieuw. (2) Is het steeds (vrijwel) hetzelfde bedrag, dan komt meer dan 10%
    verschil naar boven, ook omlaag (`Leergeheugen.Vast`). (3) Bij de bank telt het geheugen per soort betaling, op de
    woorden van de omschrijving (`Betalingssoort`, kolom `Leerkeuzes.Woorden`; keuzes van ervoor hebben geen woorden en
    tellen gewoon mee). De standaard is **drie** gelijke keuzes; de migratie `LerenPerSoort` zet een kantoor dat op twee
    stond (de oude standaard) op drie, een administratie met een eigen aantal houdt dat. Op verzonnen jaren (tien reeksen,
    korte en lange bankteksten): bank 82–83% vanzelf en 0 fout, inkoop 71–75% vanzelf en 8 van de 8 bijzonderheden gezien
    (`LeergeheugenTests`, `BankLerenTests`, `InkoopReeksTests`).

**Branch**: al het werk staat op `claude/amazing-albattani-pmv7g5`, de enige branch op GitHub
(`x589h29ftn-code/boekerhouden`). Ga daarop verder (clone of checkout van die branch).

Alle tests zijn groen op PostgreSQL en SQLite. De CI (GitHub Actions) bouwt bij elke push ook de Windows-app als
artefact `Sifer-win-x64`.

## 2. Wat nog openstaat

Afgesproken of voorgesteld maar nog niet gebouwd, ongeveer in volgorde van wens:

| Wat | Toelichting |
|---|---|
| Autoherkenning: vervolg | Voorgesteld, nog niet gevraagd: in het bankpaneel vooraf laten zien op hoeveel mutaties een regel past; kiest de gebruiker zelf een leverancier, dan ook de onthouden rekening en btw-code invullen (nu alleen de omschrijving) |
| Logo / woordmerk | Een eigen woordmerk of het logo van het kantoor (kantoorinstelling), ook in favicon en PDF's |
| Lettertype beoordelen | Segoe UI (systeem) staat aan sinds commit `aea7fd9`; de gebruiker test het in de Windows-app. Terug naar IBM Plex is één regel (`--bs-body-font-family` in `uitstraling.css`) |
| Verkoop: vervolg | Versturen vanuit het pakket (SMTP of Peppol) in plaats van een .eml; terugkerende facturen vanzelf maken (zonder klik); herinneringen; ouderdomsanalyse debiteuren |
| Btw-aangifte (A10) | Aangifte per rubriek en afdracht (perioden afsluiten is er: na de aangifte de periode afsluiten) |
| Saldibalans naar het samenstelpakket (A12) | Jaarrekening zonder export |
| Gepland (README §5) | Regels splitsen per leverancier, vreemde valuta, ontbrekende factuur |
| Stapel splitsen: vervolg | Pagina's blijvend draaien en verplaatsen (om en om gescande voor- en achterkanten), voortgang bij het uploaden; afstellen op een echte gescande stapel van de gebruiker |
| Bonnetjes: vervolg | HEIC, een gescande PDF die ondersteboven of op zijn kant staat, meerdere foto's van één bon, eigen soort bon die direct tegen de pinbetaling of kas boekt; afstellen op echte foto's van de gebruiker |
| Dashboard: vervolg | Voorgesteld, nog niet gevraagd: afwijking marge in procentpunten; in de kwartaalweergave ook vorig jaar per kwartaal; btw-frequentie (maand/kwartaal) als instelling van de administratie in plaats van per widget |
| Auditfile: vervolg | De btw-code per boekingsregel zit niet in de XAF-export; XAF 4.0 is alleen met een zelfgemaakt voorbeeld getest |
| Vaste activa: vervolg | Degressief en fiscaal naast commercieel, overzicht investeringsaftrek (KIA) |
| Updates webapp | Dezelfde aanpak voor de webapp op kantoor: onderhoudsmodus, `pg_dump` met controle, `--migreer` in plaats van automatisch bij het starten, versleutelde kopie buiten de server, CI-test vanaf de vorige release |

## 3. Werkwijze met de gebruiker

- **Taal**: alles in het Nederlands (gesprek, code, meldingen, documentatie, commitberichten).
- **Kleine plakjes**: per verzoek bouwen, met tests (ook negatieve toegangstests), documentatie bijwerken
  (`docs/administratie/README.md`, waar nodig `CLAUDE.md`), dan `dotnet format --verify-no-changes`, commit en push.
- **Na elke push**: na ongeveer 15 minuten de CI controleren. Is hij groen, dan kort melden met de link naar de run;
  de gebruiker test de Windows-app uit het artefact. Is hij rood, dan de oorzaak uitzoeken en herstellen.
- **Schermen**: bij wijzigingen aan de uitstraling schermafbeeldingen van voor en na laten zien (§4); de gebruiker
  beoordeelt op beeld.
- **Testbestanden van de gebruiker** (fictieve facturen en MT940-bestanden) komen in `testdata/` (in `.gitignore`)
  en nooit in git. Een nieuwe sessie heeft ze niet: vraag de gebruiker ze opnieuw te uploaden als een test ze nodig
  heeft. Voor tests in de repository alleen zelf verzonnen data in `tests/Fictief/`.
- **Geen pull request** maken tenzij de gebruiker erom vraagt; er wordt op één branch doorgewerkt en gepusht.
- Geen verwijzingen naar bestaande samenstelpakketten of leveranciers (CLAUDE.md).

## 4. Testen en controleren in een cloudsessie

```bash
dotnet build Boekerhouden.slnx
dotnet test Boekerhouden.slnx
BOEKERHOUDEN_TEST_SQLITE=1 dotnet test tests/Boekerhouden.Administratie.Tests
dotnet format Boekerhouden.slnx --verify-no-changes   # duurt in de cloud enkele minuten
scripts/ui/herstart.sh && node scripts/ui/schermafbeeldingen.js /tmp/schermen voor   # browsercontrole, zie scripts/ui
```

- **PDF en Chromium**: in de cloudcontainer blijft de gewone Chromium hangen, ook op een lege pagina. Daardoor falen
  daar de PDF-tests van het samenstelpakket (`CorrectieExportTests`, `RapportDienstTests`) met een time-out van een
  minuut. Dat ligt aan de omgeving, niet aan de code: met de lichte Chromium slagen ze. Zet daarvoor
  `Pdf__Browser=/opt/pw-browsers/chromium_headless_shell-*/chrome-headless-shell-linux64/chrome-headless-shell`.
  `scripts/ui/herstart.sh` doet dat zelf. Op de CI slagen ze gewoon.
- **Schermafbeeldingen met Segoe UI**: Segoe UI staat niet in de Linux-container. Microsoft heeft het open lettertype
  Selawik uitgebracht als vervanger met dezelfde maten (github.com/microsoft/Selawik, OFL; alleen bronbestanden, te
  bouwen met `pip install fontmake` en `fontmake -u Selawik-Regular.ufo -o ttf`). Lokaal installeren onder de naam
  "Segoe UI" (naamtabel aanpassen met fontTools, in `~/.fonts`, dan `fc-cache -f`) geeft een goede benadering. Niet
  in de repository zetten.
- **Playwright** met Chromium is in de cloudsessie al geïnstalleerd; niet opnieuw installeren.

## 5. Valkuilen die we tegenkwamen

- **Sorteren**: een `SorteerKop` heeft `Gewijzigd="StateHasChanged"` van de pagina nodig (verplicht). Zonder tekent
  alleen de kop opnieuw en blijven de regels in de oude volgorde.
- **Animaties en vaste lagen**: een animatie met `transform` en `animation-fill-mode: both/forwards` maakt van het
  element een *containing block*; een `position: fixed`-laag erin (venster, sleeprand) beslaat dan niet het hele
  venster. In `uitstraling.css` daarom `backwards`.
- **Iconen**: alleen uit `iconen.svg` via `<Icoon Naam="..." />`; `UitstralingTests` controleert dat elk gebruikt icoon
  erin staat en dat het bestand geldige XML is (een kapot bestand maakt alle iconen onzichtbaar).
- **Bedragen tonen versus invoeren**: op het scherm `Weergave.Bedrag` (gewoon minteken -, geen lang minteken); in invoervelden en exports
  `Bedragen.Getal` (koppelteken). `BedragParser` leest beide.
- **SQLite** slaat decimals op als geheel getal ×10.000 en telt ze gewoon op (`SUM`): tel op in de database. Voor een
  saldo per rekening tot een datum `GeldendeRegelsVan` (EXISTS), voor een korte periode of alle rekeningen tegelijk
  `GeldendeRegelsInPeriode` (IN); nooit een join van regels en boekingen met één rekening en een datum, want SQLite
  kiest daar zonder statistieken (de Windows-app draait geen ANALYZE) een kwadratisch plan (`QueryplanTests` legt de
  plannen vast). `lower()` is in SQLite een eigen functie zoals .NET (`Tekstfuncties`), anders vindt zoeken 'Öztürk'
  niet. Na een modelwijziging altijd beide migraties maken (PostgreSQL en SQLite).
- **Bedragkolommen**: `td.bedrag` in lijsten krijgt `width: 1%` met een minimumbreedte; in invoertabellen
  (`.regeltabel`, `.bankregels`) niet, anders worden Debet en Credit te smal.
- **Prerender**: `WebTests` controleert teksten in de HTML zoals de server die eerst stuurt; bij het hernoemen van
  knoppen of koppen die tests bijwerken.
- **Een blok in de ontwerper krijgt geen klik**: de doorlopende tekst (`fp-stroom`) begint bovenaan de pagina; zijn
  witruimte lag over de blokken. Daarom `pointer-events: none` op `.fp-stroom` (en `auto` op zijn kinderen).
- **Voettekst op elke pagina**: `position: fixed` gedraagt zich in Chromium-print onbetrouwbaar (op een pagina weg, op
  een andere bovenaan). De voettekst staat daarom in de paginamarge (`@page { @bottom-center { content: ... } }`).
- **JavaScript koppelen binnen `AdministratieKader`**: de pagina krijgt geen `OnAfterRender` als de kader zijn inhoud
  pas later toont; maak er een eigen component van die zichzelf koppelt (zoals `Ontwerpvlak`).
- **Weergave wisselen**: haal bij een schakelaar (Totaal/Per maand, Grootboek/Uitgebreid) eerst de cijfers voor de
  nieuwe weergave op en zet dan weergave en cijfers samen om. Wie eerst de schakelaar omzet en daarna laadt, laat de
  pagina één keer tekenen met de cijfers van de vorige weergave (kolommenbalans: index buiten de array, tabel weg, alleen
  de tweede keer). `scripts/ui/schakelaars.js` klikt alle schakelaars op alle pagina's heen en terug en meldt fouten.
- **Afdrukken** (`wwwroot/afdrukken.css`, de afdrukkop in `AdministratieKader`): een nieuw bedieningselement (knop,
  schakelaar, zoekveld) hoort niet op papier; de meeste vallen al weg (`.btn`, `button`, lege velden, schakelaars die uit
  staan), een ander krijgt `.no-print`. Geen `break-inside: avoid` op kaarten of tabellen (dan blijft de eerste pagina
  leeg). `scripts/ui/afdrukken.js` drukt elk overzicht af en meldt fouten; kijk ook zelf naar de PDF's.
- **Na een grote import** (auditfile): PostgreSQL rekent met oude statistieken tot de autoanalyze en het overzicht liep
  daardoor tegen de time-out van 30 s; `AuditfileDienst` doet daarom zelf `ANALYZE` na het inlezen.
- **Windows-app nalopen**: de CI-job `windows-app-proef` vult de app met twee jaar gegevens en klikt elke pagina na
  (`Proef.cs`, `proef.js`); bij een rode job staan in het artefact `windows-app-proef` het verslag `proef.txt` (met de
  pagina en knop van de fout) en schermafdrukken. Een nieuwe pagina hoort in `Proef.Paginas`.
- **Migraties en de Windows-app**: elke migratie moet ook terug kunnen (Down) en met gegevens werken;
  `UpdateEnReservekopieTests.Bijwerken_vanaf_een_eerdere_versie` werkt vanaf de laatste versies bij. Voeg daar een
  regel toe na een nieuwe migratie. SQLite staat in WAL-modus: kopieer een database nooit als los bestand terwijl
  hij open is, gebruik `Reservekopieen.Maak` (SQLite-backup).
- **Een nieuwe manier van boeken**: laat hem via `GrootboekDienst.VoegToeAanKeten` of `NieuweVersie` lopen en
  controleer vooraf `GrootboekDienst.Afgesloten` (anders krijgt de gebruiker bij een afgesloten periode een
  uitzondering in plaats van een melding).
- **Processen stoppen**: `pkill -f` met een patroon dat ook in de eigen opdrachtregel staat, stopt de eigen shell;
  gebruik `pgrep` met een specifiek pad (zoals in `scripts/ui/herstart.sh`).
- **Razor en SVG**: een `<text>`-element met attributen kan niet in Razor (`<text>` is daar een sleutelwoord); maak het
  als `MarkupString` (`Grafiek.Label`). `<a href>` rond een `rect` in een SVG werkt wel.
- **Tests met een vaste datum**: `VasteDagFixture` (in `DashboardDienstTests`) zet een vaste `TimeProvider`
  (15 oktober 2026); diensten die "vandaag" gebruiken horen `TimeProvider` te injecteren.
- **Selectors in `schermafbeeldingen.js`**: de liquiditeitsgrafiek gebruikt ook de class `maandgrafiek`; kies in het
  script een widget via `[data-widget="..."]`.

27. **Wensen van 13 november** (bank, belastingen, navigatie, journaal, btw privégebruik): regel toevoegen met het
    juiste teken en niet boeken met een verschil; motorrijtuigenbelasting en het kenmerk uit de MT940-omschrijving,
    automatisch boeken van belastingen standaard aan (migratie `BelastingMrbEnAutomatisch`); bankpaneel overlapt niet
    meer met een breder gesleepte lijst (`data-groeit` in `kolommen.js`); geen browser-aanvulling in bedragvelden;
    terugpijl bij inkoop verwerken; een regel aanklikken bij Inrichting → Regels; na een nieuw actief terug naar de
    activastaat; journaal: een boeking aanklikken opent de boeking (pijltje voor de regels, rekening naar de
    grootboekkaart), niets gevonden → *Zoeken in alle boekjaren*; forfait btw privégebruik op hele euro's; een
    zelf aangemaakte rekening "btw privé" (zonder functie of RGS) telt in rubriek 1d en de aansluiting.

28. **MRB per voertuig en staat vaste activa inlezen** (14 november): motorrijtuigenbelasting wordt niet meer meteen
    zelf geboekt maar per voertuig geleerd (`Belastingherkenning.Voertuig`, sleutel `B|mrb|…`). Staat vaste activa
    inlezen uit Excel of PDF met aansluiting op totalen en grootboek en overnemen als activa (README §3, tabel Activa:
    *Staat vaste activa inlezen*). Getest op een echte staat van de gebruiker (`testdata/mva/`, niet in git): 15 activa,
    sluit. De gebruiker levert meer varianten aan; nieuwe kopwoorden horen in `Activastaatlezer.Soort`.

