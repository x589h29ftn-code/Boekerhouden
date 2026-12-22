# Administratiepakket: ontwerp en roadmap

*Stand van zaken: 31 oktober 2026*

Naast de samenstel-app komt een **eigen administratiepakket**: een webapp waarin de administratie
van een ondernemer gevoerd wordt. Het doel is **zo veel mogelijk automatisch**: inkoopfacturen
inlezen en herkennen, voorstellen die leren van eerdere keuzes, slimme regels, verkoopfacturen die
vanzelf bij de debiteuren staan, en een bank die zelf aflettert. Wat overblijft, staat in een
korte werklijst. Aan het eind van het jaar gaat de saldibalans zonder export naar het
samenstelpakket.

## 1. Besluiten

| # | Onderwerp | Besluit |
|---|---|---|
| AD1 | Plaats | **Zelfde repository, eigen app**: `src/Boekerhouden.Boekhouding` (domein, geen I/O) en straks `src/Boekerhouden.Administratie` (webapp met een eigen database). RGS, bedragen en de saldibalans komen uit `Boekerhouden.Domain` |
| AD2 | Toegang | **Eerst op kantoor, later online.** Het kantoor boekt eerst zelf op de bestaande server-pc. Ondernemers krijgen toegang via internet zodra hosting, tweestapsverificatie en back-up rond zijn. Rechten zijn daarom vanaf het begin per administratie geregeld. Besluit A2 (alleen binnen kantoor) blijft gelden tot dat moment |
| AD3 | Herkenning (OCR) | **Stapsgewijs, met een uitwisselbare motor.** Eerst e-facturen (UBL/Peppol, exact en gratis) en PDF's met een tekstlaag, daarna Tesseract voor scans (open source, lokaal). Alles zit achter één interface (`IFactuurHerkenner`), zodat later eventueel een AI-model kan worden ingeplugd |
| AD4 | Rekeningschema | **RGS** ([§12 onderzoek](../onderzoek/12-rgs-als-rubriekenschema.md)): elke grootboekrekening heeft een RGS-code. Dan is de saldibalans meteen gerubriceerd voor de jaarrekening |
| AD5 | Bank | **Eerst bestanden**: MT940 en CAMT.053 (alle Nederlandse banken leveren beide). Een directe bankkoppeling (PSD2) kan alleen via een vergunninghouder en kost geld. Die komt later, achter dezelfde interface als de bestanden |
| AD6 | Leren | **Eerste keer kiest de gebruiker, daarna een voorstel, na drie gelijke keuzes op rij automatisch** (instelbaar van 1 tot 10; tot december 2026 was twee de standaard). Een vaste regel van de gebruiker gaat altijd voor |
| AD7 | Beveiliging | Uitgewerkt in [beveiliging.md](beveiliging.md): wat er op het spel staat, wat gebruikelijk is en maatregelen per fase (kantoor / online). Besloten: TOTP én passkeys, standaard geen bedraglimiet (wel instelbaar), virusscan met ClamAV al op kantoor, voorbereiden op een mogelijke certificering, hosting in Nederland (partij nog te kiezen) |

## 2. Werkstroom

```
 Inkoop                     Verkoop                    Bank
 ──────                     ───────                    ────
 upload / e-mail / UBL      factuur maken              MT940 / CAMT.053 (later PSD2)
        │                         │                          │
 herkennen (UBL > tekst > OCR)    nummeren, PDF              mutaties inlezen, saldo controleren
        │                         │                          │
 leverancier herkennen            boeken: debiteuren,        afletteren op openstaande posten
 (btw-nr > IBAN > KvK > naam)     omzet, af te dragen btw    (kenmerk, factuurnummer, IBAN, bedrag)
        │                         │                          │
 regels > geleerd > niets         openstaande post           bankregels (rente, kosten, belasting)
        │                                                    │
 automatisch of in "Te verwerken"                            rest: werklijst
        │                                                    ├─ betaling zonder factuur → factuur uploaden
 boeken: kosten, voorbelasting,                              └─ factuur zonder betaling → herinneren/controleren
 crediteuren, openstaande post
                         ╲            │            ╱
                          journaal (inkoop, verkoop, bank, kas, memoriaal)
                                      │
            grootboekkaarten · proefbalans · balans · W&V · btw-aangifte
                                      │
                       saldibalans → samenstelpakket (jaarrekening)
```

## 3. Onderdelen

### 3.1 Grootboek en journaal

- **Rekeningschema** per administratie: nummer, naam, RGS-code (te kiezen uit een keuzelijst met de hoofdposten en de
  codes van de meegeleverde schema's en het eigen schema, met de naam erbij; balans- en resultaatcodes apart,
  `Rekeningschemas.Rgskeuze`; een andere code uit het RGS-werkboek mag ook) en eventueel een **functie**
  (bank, kas, debiteuren, crediteuren, te vorderen btw, af te dragen btw, resultaat). Met de functie
  vinden de automatische boekingen de juiste rekening, zonder vaste nummers.
- **Rekeningschema kiezen** bij een nieuwe administratie (`Rekeningschemas`, `Schemakeuze`): *Sifer* (het
  standaardschema per rechtsvorm, elke rekening met een RGS-code) of *Standaard schema OVPA*: het uitgebreide schema
  van het kantoor (377 rekeningen), als CSV in `Grootboek/Schemas/ovpa.csv` (nummer;naam;soort;rgs;functie;btw).
  De btw-code per rekening is omgezet naar de codes van Sifer (21% inkoop → `I21`, verkoop → `V21`, 9% → `I9`/`V9`,
  0%, vrijgesteld en verlegd → `V0`/`VVR`/`VVL`/`I0`/`IVL`, binnen en buiten de EU → `VEU`/`IEU`/`VEX`/`IEX`). De
  RGS-code staat erbij waar die vaststaat (getoetst aan RGS 3.8); de rest vult het kantoor per rekening aan. De
  functies: bank 1010, kas 1000, debiteuren 1100, crediteuren 1500, af te dragen btw 1800, te vorderen btw 1805,
  resultaat 0590, vraagposten 2200. Bank- en kasdagboek krijgen de bank- en kasrekening van het gekozen schema.
- **Dagboeken**: inkoop, verkoop, bank (één per bankrekening, met de grootboekrekening van de
  bank), kas en memoriaal.
- **Journaalpost**: dagboek, boekstuknummer, datum, omschrijving en regels (rekening, bedrag
  debet + / credit −, omschrijving, btw-code, relatie, factuurnummer). Een journaalpost is altijd in
  evenwicht, met bedragen in centen en minstens twee regels.
- **Memoriaal**: vrije journaalposten, bijvoorbeeld voor afschrijvingen, overlopende posten,
  correcties en de beginbalans.
- **Overzichten**:
  - **grootboekkaart** per rekening: beginsaldo, mutaties met lopend saldo, eindsaldo;
  - **proefbalans** per datum;
  - **balans en W&V** gegroepeerd op RGS-hoofdpost (niveau 2), met het resultaat;
  - **saldibalans** voor het samenstelpakket (rekening, naam, saldo, RGS-code).
- **Periodes**: boekjaar en maand. Een afgesloten periode (bijvoorbeeld na de btw-aangifte) kan niet meer
  bebouwd worden.

### 3.2 Btw

- **Btw-codes** met soort (hoog 21%, laag 9%, nul, vrijgesteld, verlegd, EU, buiten de EU, geen),
  richting (inkoop of verkoop) en **rubriek van de aangifte** (1a, 1b, 1e, 2a, 3b, 4a, 4b …).
- **Bij boeken**: voorbelasting of af te dragen btw op de btw-rekening. Bij verlegging en bij inkopen uit
  de EU gaan zowel de af te dragen btw als de voorbelasting op dezelfde post.
- **Btw-aangifte** per periode: per rubriek de omzet en de btw, controle op het saldo van de
  btw-rekeningen, en de afdrachtboeking naar de rekening *te betalen omzetbelasting*.
- **Btw-tabel** (gebouwd, `/beheer/btw`, alleen de beheerder): de btw-codes van het kantoor met hun **soort** en **tarief**.
  De soort (`Btwsoorten`) is de koppeling met de aangifte: in welke rubriek de grondslag en de btw komen en of de
  btw aftrekbaar is (5b):

  | Soort | Grondslag | Btw | 5b |
  |---|---|---|---|
  | Omzet hoog / laag | 1a / 1b | 1a / 1b | |
  | Omzet 0%, verlegd door u | 1e | | |
  | Export buiten de EU / levering binnen de EU (ICP) / afstandsverkopen | 3a / 3b / 3c | | |
  | Voorbelasting (inkoop hoog of laag) | | | ja |
  | Verlegd naar u | 2a | 2a | ja |
  | Import buiten de EU / inkoop binnen de EU (ICV) | 4a / 4b | 4a / 4b | ja |
  | Inkoop 0% of vrijgesteld, vrijgesteld, geen btw | | | |

  Het **tarief** (hoog, laag, nul, geen) krijgt zijn percentage uit de **tarieven door de tijd** (`Btwtarieven`): per tarief
  percentages met een ingangsdatum (hoog 19% → 21% per 1-10-2012, laag 6% → 9% per 1-1-2019). Een nieuw percentage
  (bijv. hoog 21,15% per een datum) voegt de beheerder toe; boeken gebeurt met het percentage op de factuurdatum
  (`Btwtabel.Op`), wat al geboekt is verandert niet. Een code is (in)actief te zetten; soort en tarief van een bestaande
  code liggen vast. Codes en tarieven staan in de database (`Btwcodes`, `Btwtarieven`), gevuld met de standaard.
- **Btw-plichtig ja/nee** (per administratie, *Instellingen*, standaard ja; `Administratie.BtwPlichtig`): een onderneming
  die niet btw-plichtig is (vrijgesteld, kleineondernemersregeling) boekt zonder btw. Een inkoopfactuur gaat dan met
  het totaal inclusief btw op de kostenrekening, met de code *geen btw* (`Inkoopverwerker`, parameter `zonderBtw`), en de
  btw op de factuur wordt niet vergeleken met de boeking; het voorstel op de bank heeft geen btw-code, ook als een regel
  of de rekening er een heeft. Op de schermen inkoop, bank (ook Autoherkenning) en memoriaal staat dan geen kolom Btw
  (bij het aanpassen van een oude boeking met btw wel); een nieuwe verkoopregel krijgt *verkoop vrijgesteld*. De
  wijziging staat in het wijzigingslog (*btw-plichtig ja → nee*).
- **Btw-aangifte** (gebouwd, *Rapportages → Btw-aangifte*, `/a/{id}/btw`, `BtwaangifteDienst`): per jaar de perioden
  (per maand, kwartaal of jaar; in te stellen per administratie, `Administratie.Btwfrequentie`, standaard kwartaal,
  wijzigen alleen het kantoor, gelogd) met wat ze te betalen of terug geven en hun status (*open*, *aangegeven*, of
  *verschil* als er na het vastleggen nog in de periode is geboekt). Per periode het aangifteformulier met de rubrieken
  1a–4b (omzet/grondslag en btw), 5a verschuldigd, 5b voorbelasting en 5c te betalen of terug te vragen, als Excel en
  PDF. **Vastleggen als aangegeven** bewaart de bedragen van dat moment (tabel `IngediendeAangiften`, gelogd; weer in te
  trekken); bij een vastgelegde periode staat de kolom *Aangegeven* ernaast. **Rondrekening over het jaar**: het hele
  jaar volgens de boekingen, wat er is aangegeven (de vastgelegde aangiften) en wat nog niet is aangegeven; de suppletie
  is wat er later nog is geboekt in perioden die al zijn aangegeven. *Jaaropstelling* (of de kop *Rondrekening*) opent de rondrekening (`/btw/rondrekening`) in twee
  weergaven. **Jaaropstelling** (standaard): het jaar volgens de administratie onder elkaar met omzet en btw in twee
  kolommen; de omzet per rubriek aangesloten op de netto-omzet in de winst-en-verliesrekening (inkoop verlegd en
  privégebruik zijn geen omzet, de rest is *overige verschillen*), de inkoop uit het buitenland, 5a, de voorbelasting naar
  herkomst (gewoon, verlegd, invoer, binnen de EU) en 5c; onderin de afdrachten per maand of kwartaal zoals de
  administratie aangifte doet (een periode die nog niet is aangegeven staat erbij), de suppletie en de balanspost (saldo
  van de btw-rekeningen per 31-12). Elk ingevoerd bedrag (niet de totalen) is met de hand aan te passen: dubbelklikken (of
  klikken als er geen boekingen achter zitten), Enter bewaart, Escape annuleert en leeg laten zet het terug op het
  berekende bedrag. Een aangepast bedrag is gestippeld onderstreept, met het berekende bedrag in de tooltip; de totalen
  rekenen ermee, *overige verschillen* sluit de omzet weer aan op het grootboek. Er zijn twee vrije regels (*mutatie te
  factureren*, *diverse mutaties*) en een regel voor de suppletie van vorig jaar bij de voorbelasting; een afdracht die
  buiten Sifer is aangegeven telt na invullen als aangegeven. Is een periode niet vastgelegd maar wel betaald (een
  bankboeking op een btw-rekening zonder btw-code, `Btwbetalingen`), dan telt die automatisch als aangegeven met het
  betaalde bedrag (*3e kwartaal 2026 (betaald 28-10-2026)*, door te klikken naar de betaling); ook in het overzicht
  (*betaald* in plaats van *open*). De periode komt uit de omschrijving (*Omzetbelasting 3e kwartaal 2026*, *Q3 2026*,
  *september 2026*, zoals de herkenning van de Belastingdienst boekt), anders is het de laatste periode die bij de
  betaling voorbij was; een teruggaaf telt negatief. Opgeslagen per jaar (`Btwaanpassingen`), gelogd, alleen
  het kantoor. De PDF is staand (A4). **Per periode**: de rondrekening als matrix: de rubrieken van de aangifte (omzet, btw, 5a–5c) onder elkaar, de perioden naast elkaar (zoals
  aangegeven; een periode die nog niet is aangegeven grijs, volgens de boekingen), het totaal, het hele jaar volgens de
  administratie en de afwijking (wat nog in een suppletie hoort). Daaronder de aansluiting met het grootboek per periode:
  de omzet in de aangiften tegenover de omzetrekeningen (RGS-groep netto-omzet) en de btw tegenover wat er met een
  btw-code op de btw-rekeningen is geboekt. Elk getal klikt door naar de boekingsregels erachter; Excel en PDF zoals op
  het scherm.
  **Aansluiting** tot en met de gekozen periode (`Btwaansluiting`): saldo van de btw-rekeningen op 1 januari, plus te
  betalen volgens de aangiften van het jaar tot dan, plus wat er betaald of ontvangen is (boekingen op de
  btw-rekeningen zonder btw-code), is het verwachte saldo; daarnaast het saldo van de btw-rekeningen in de
  kolommenbalans (doorklikken), en het verschil. Btw-rekeningen zijn de rekeningen met de functie voorbelasting of af
  te dragen btw, en in een uitgebreid schema ook de rekeningen in de RGS-groepen `BVorVbk` en `BSchBepBtw` (OVPA:
  1800–1820). De bedragen zijn exact; afronden op hele euro's doet de aangifte zelf.
- **Aangifte berekenen** (gebouwd in het domein, `Btwaangifte.Bereken`): uit de boekingen van een periode per rubriek de
  grondslag en de btw, de voorbelasting (5b) en het te betalen of terug te vragen bedrag. Het scherm volgt in A10.

### 3.2b Btw privégebruik auto

- **Uit het grootboek**: wat er zonder btw-code op de btw-rekening voor privégebruik wordt geboekt (een btw-rekening met
  "priv" in de naam, OVPA 1804 *Te betalen BTW privegebr.*; bijv. 4481 aan 1804 aan het eind van het jaar) telt in
  rubriek 1d (`Btwaangifte.IsPrivegebruikregel`); niet een betaling (een post met bank of kas) of een overboeking tussen
  btw-rekeningen. De aansluiting telt het niet dubbel; in de rondrekening en jaaropstelling klikt 1d door naar die
  boekingen.
- **Per vervoermiddel** (vaste activa op een activarekening in RGS `BMvaTev`, of met vervoer/transport/auto in de naam):
  *Privégebruik* met één keuze voor ja/nee en de onderbouwing (`Privegebruik`): niet vastgelegd; ja, forfait met btw-aftrek bij
  aankoop (2,7% van de cataloguswaarde incl. btw en bpm, vanaf het vijfde jaar na het jaar van ingebruikname 1,5%, naar
  rato van de maanden in gebruik); ja, forfait gekocht zonder btw-aftrek (van een particulier of onder de margeregeling:
  vanaf het begin 1,5%, `JaForfaitZonderBtw`); ja, werkelijk privégebruik; nee met rittenregistratie, verklaring geen privégebruik, bestelauto alleen
  zakelijk of anders (notitie). Het percentage volgt dus uit de keuze en het jaar
  van ingebruikname (`Privegebruikcontrole.Forfaitpercentage`); de activakaart toont welk percentage geldt en waarom
  (`Forfaitreden`, bijv. *2,7%: btw afgetrokken bij aankoop; 1,5% vanaf 2031*). Op de activakaart (met de cataloguswaarde en de btw volgens het forfait) en als
  keuzelijst in de activastaat; gelogd.
- **Controles** (`Privegebruikcontrole.Signalen`, op de btw-pagina onder *Privégebruik auto* en in de jaaropstelling):
  nieuwe auto zonder vastgelegd privégebruik; niet vastgelegd en geen btw privégebruik geboekt ("is dat juist?"); ja maar
  niets geboekt (met het forfait); geboekt bedrag wijkt af van het forfait; forfait zonder cataloguswaarde; wel btw
  privégebruik geboekt maar geen auto met privégebruik. Elke opmerking linkt naar de auto.
- **Later (wens gebruiker, november 2026)**: bij een **eenmanszaak of vof** de **bijtelling** automatisch berekenen voor een
  auto met privégebruik: het bijtellingspercentage per auto voor 60 maanden vanaf de eerste toelating (jaarlijks
  bijhouden: elektrisch met korting tot de cap, youngtimer over de waarde in het economisch verkeer), en **maximaal de
  werkelijke autokosten** (bijtelling 6.000 op 22% maar werkelijke kosten 5.000 → 5.000); de journaalpost *privé
  (eigen vermogen) aan autokosten bijtelling*.

### 3.2a Vennootschapsbelasting: fiscale positie (BV)

Alleen bij een BV (menu *Rapportages → Fiscale positie*, `/a/{id}/vpb`, `VpbDienst`; domein `Boekhouding/Vpb/`).

- **Fiscale positie per jaar** (`Fiscalepositie`): resultaat voor belastingen (de winst-en-verliesrekening zonder de
  vennootschapsbelasting zelf) en een correctie; **bij**: niet aftrekbare kosten, het niet aftrekbare deel van de
  beperkt aftrekbare (gemengde) kosten, verschillen commercieel-fiscaal, desinvesteringsbijtelling, overige; **af**:
  deelnemingsvrijstelling, vrijgestelde winstbestanddelen, investeringsaftrek (KIA), aftrekbare giften, verschillen,
  overige; het fiscale resultaat, verrekening van verliezen uit voorgaande jaren, het belastbare bedrag (naar beneden
  op € 5), de belasting per schijf (per schijf naar beneden op hele euro's) en, na de **betaalde voorlopige
  aanslagen**, wat nog te betalen of terug te ontvangen is. **Bij verlies is de belasting nihil.**
- **Rustig scherm**: zonder het vinkje *Alle regels* staan alleen de regels met een bedrag op het scherm (resultaat,
  de bij- en aftrekposten die er zijn, fiscaal resultaat, belastbaar bedrag, de belasting en wat nog te betalen is), en
  rechts alleen de specificaties die er zijn; *Alle regels* toont ook de lege regels, om er een in te vullen. De export
  bevat altijd alles.
- **Automatisch**: niet aftrekbaar = de rekeningen met die fiscale indeling (standaard alles met "boete" in de naam);
  beperkt aftrekbaar = representatie, relatiegeschenken, congressen, reis- en verblijfkosten (op naam; niet de
  vergoedingen aan personeel, RGS `WPer`), niet aftrekbaar deel = het voordeligste van 26,5% van de kosten of de kosten
  tot de drempel (vast bedrag, of 0,4% van de fiscale loonsom als dat hoger is); de loonsom uit de rekeningen in RGS
  `WPerLes`; de investeringen uit de vaste activa die in het jaar zijn aangeschaft; betaald = wat er in het jaar is
  afgeboekt op de balansrekening van de vennootschapsbelasting (een balansrekening met die naam, en de rekening bij
  *Instellingen → Belastingdienst*).
- **Fiscale indeling per rekening** (`Rekening.Fiscaal`, *Instellingen → Vennootschapsbelasting*): rekeningen toevoegen
  aan *niet aftrekbaar* of *beperkt aftrekbaar*, of weghalen (dan gewoon aftrekbaar); zonder instelling geldt de
  automatische indeling (`Fiscaleindeling`, gemarkeerd *automatisch*). Gelogd.
- **Tarieven per jaar** (`Vpbtarieven`): schijfgrens en tarieven (2019–2026), het percentage en de drempel voor gemengde
  kosten en de KIA-tabel (2024–2026 volgens de Belastingdienst; eerdere jaren met de KIA en drempel van 2024, gemarkeerd
  *tarieven controleren*; een later jaar krijgt die van 2026). Per administratie en jaar is elk tarief aan te passen
  (*Uitgangspunten → Tarieven*).
- **Met de hand aanpassen**: elk ingevoerd bedrag en elk uitgangspunt (klikken, Enter, leeg = terug naar berekend;
  gestippeld onderstreept, het berekende in de tooltip); de totalen rekenen ermee. Opgeslagen per jaar met het
  voorvoegsel `vpb.` in dezelfde tabel als de btw-jaaropstelling (`Btwaanpassingen`), gelogd, alleen het kantoor.
- **Specificaties** naast de berekening (beperkt en niet aftrekbare kosten per rekening, doorklikken naar de
  grootboekkaart), Excel en PDF (staand).
- **Dashboard**: bij een BV standaard de widget *Vennootschapsbelasting* (verwacht over dit jaar op het resultaat tot
  vandaag, of *Nihil* bij verlies, en wat er na de voorlopige aanslagen nog te betalen is).

### 3.3 Relaties en openstaande posten

- **Relatie**: naam, één of meer IBAN's, btw-nummer, KvK-nummer, adres, betalingstermijn en de
  **standaard tegenrekening** (wordt geleerd).
- **Openstaande post**: één per factuur, met het oorspronkelijke bedrag, het openstaande bedrag, het factuurnummer, het
  betalingskenmerk en de vervaldatum. Bij debiteuren is het bedrag positief, bij crediteuren
  negatief (de tekenconventie van het grootboek). Een afgeletterde betaling maakt het saldo nihil.
- **Ouderdomsanalyse** van de debiteuren en crediteuren (0–30, 31–60, 61–90, >90 dagen).

### 3.4 Inkoopfacturen: inlezen, herkennen, voorstellen

**Dubbel inlezen**: hetzelfde bestand nog eens inlezen (inkoop, verkoop, of een factuur bij een bankmutatie) leest het
niet opnieuw in, en geeft linksonder de korte melding *Dubbele factuur: … is al ingelezen op … en niet opnieuw
ingelezen.* (bij meer tegelijk: het aantal). Het bestandsveld wordt na elk inlezen leeggemaakt, zodat hetzelfde bestand
nog eens kiezen ook echt iets doet.

1. **Inlezen**: uploaden (slepen, meerdere tegelijk), later per e-mail (eigen adres per administratie)
   en via de telefoon (foto).
2. **Herkennen** (`IFactuurHerkenner`, AD3), in volgorde van betrouwbaarheid:
   1. **UBL/e-factuur** (los of als bijlage in de PDF): exacte gegevens, geen OCR nodig;
   2. **PDF met tekstlaag**: tekst eruit, dan tekstanalyse. Is de leverancier daarna niet zeker en niet bekend, dan
      leest de OCR ook de afbeeldingen op de eerste pagina: het logo of het hele briefpapier (zie hieronder);
   3. **scan of foto**: PaddleOCR (`PaddleOcr`, zie §3.20), anders Tesseract (Nederlands en Engels), dan dezelfde
      tekstanalyse. Een foto (JPEG, PNG) wordt
      bewaard als PDF met de foto als pagina; van een gescande PDF gaat per pagina de grootste afbeelding door de OCR.
      De woorden met hun plek (`DocumentInhoud.Tekstlaag`) maken aanwijzen, oplichten en het zoektemplate mogelijk,
      net als bij een PDF met tekst. Zonder motor blijft een scan in Te verwerken met een melding.
   
   De **tekstanalyse** zoekt het factuurnummer, de factuur- en vervaldatum, IBAN, btw-nummer (met
   controle), KvK, het totaal, het btw-bedrag per tarief en het bedrag exclusief btw. Ze controleert ook of
   het geheel klopt: excl + btw = totaal, en btw = tarief × grondslag (met een afrondingsmarge). Staan er meer
   "totalen" op de factuur (bijv. een specificatie met een kolom *Totaal* op pagina 2), dan kiest ze de combinatie
   die sluit. Heeft maar één van de twee totalen een bekend label, dan zoekt ze het andere terug op de factuur:
   exclusief plus btw (of totaal min btw) moet er als bedrag op staan, en bij één tarief moet de btw dat percentage
   van het exclusieve bedrag zijn. Zonder bruikbaar label nemen ze twee bedragen die met de btw sluiten (het grootste
   totaal). Is er geen btw-regel herkend, dan geldt een drietal als exclusief, btw en totaal als het grootste bedrag
   min een ander bedrag een derde bedrag op de factuur is dat 21% of 9% daarvan is (200,00 + 42,00 = 242,00); niet
   bij vrijgesteld, KOR of verlegd. Drie bedragen die zo bij elkaar passen, zijn zelden toeval. De **naam** van de leverancier: de eerste naam met een rechtsvorm (niet de eigen naam, het klantblok,
   een regel boven *t.a.v.*, adressen, postbussen of contactgegevens); staat de naam alleen in het logo (een
   plaatje, zonder tekst), dan uit het domein van een e-mailadres of website op de factuur (`info@q4-adviseurs.nl`
   wordt *Q4 Adviseurs*; niet van maildiensten als gmail of van de eigen administratie). Na de eerste keer boeken
   herkent het pakket de leverancier aan IBAN of btw-nummer, dus de naam is maar één keer nodig.

   **Logo of briefpapier als afbeelding** (`Briefpapier`, `Briefhoofd`): bij veel facturen staan de naam, het adres, het
   IBAN en het KvK- en btw-nummer in een plaatje en is alleen de rest tekst. Dan leek de klant de leverancier (de enige
   naam in de tekst). Alle afbeeldingen van de eerste pagina worden op hun plek op één wit vel getekend (ook een logo in
   stroken, zonder achtergrond, of wit op een gekleurd vlak) en in één keer gelezen: een los logo kost minder dan een
   seconde, een heel vel ongeveer 3. Alleen bij inkoop, en alleen als het nodig is: er staat geen btw- of KvK-nummer in
   de tekst of de naam is een gok (een webadres, de eerste regel, of een naam met alleen een adres eronder: dat is de
   geadresseerde), en de leverancier is niet al bekend aan zijn IBAN of nummer.
   - Van het briefpapier komen alleen de gegevens van de leverancier; nummer, datums, bedragen en omschrijving komen
     uit de tekst. De **naam**: een naam met rechtsvorm op het briefpapier, anders het webadres in de woorden van het logo
     (*JANSEN* boven *BOUW* bij `jansenbouw.nl`; de titel van het PDF-bestand telt mee als die erbij past), anders de
     grootste letters bovenaan. Een naam die al in de tekst staat, wijkt niet voor losse letters in een plaatje (een
     merk, keurmerk of foto).
   - De gelezen woorden worden bewaard (`DocumentInhoud.Tekstlaag`), dus ook in het logo kun je aanwijzen. *Opnieuw
     herkennen* leest facturen in Te verwerken met een onbekende leverancier alsnog één keer zo.
   - Een rekening waar het bedrag **van wordt afgeschreven** ("wordt afgeschreven van rekeningnummer …", "uw IBAN") is
     van de klant en telt nooit als IBAN van de leverancier. Een btw-nummer zonder NL ervoor of met puntjes telt ook.
   - Niet te lezen: een logo dat als lijntekening (vectoren) in de PDF staat; dan blijft het webadres over.
3. **Leverancier herkennen**: eerst op btw-nummer, dan IBAN, dan KvK en ten slotte op naam (genormaliseerd,
   zonder "B.V." e.d.). Een onbekende leverancier wordt met de herkende gegevens als nieuwe relatie
   voorgesteld.
4. **Voorstel voor rekening en btw-code**, in deze volgorde:
   1. **Regels van de gebruiker** (§3.6), bijvoorbeeld: *KPN, totaal tussen € 10 en € 30 → telefoonkosten, 21%,
      automatisch*;
   2. **Geleerd** (AD6): de eerste keer kiest de gebruiker. Daarna volgt een voorstel. Is de
      keuze drie keer achter elkaar bevestigd (de drempel, per administratie in te stellen van 1 tot 10), dan
      verwerkt het pakket de vierde factuur zelf. Bij elke bevestiging onthoudt het pakket ook het bedrag, het IBAN
      en de postcodes op de factuur. Zelf verwerken gebeurt alleen als de nieuwe factuur in dat patroon past:
      - bij **wisselende bedragen**: tot **1,25 keer** het hoogste bevestigde bedrag (bevestigd 10, 12 en 500 →
        automatisch tot 625);
      - bij een **vast bedrag** (huur, lease): hoogstens **10%** hoger of lager dan een van de laatste zes bedragen, of
        een verschil tot € 5. Vast is: de laatste zes bedragen weken minstens twee keer hoogstens 10% af van het vorige
        en hoogstens één keer meer (een huurverhoging);
      - **hetzelfde IBAN**;
      - **geen nieuwe postcode** (een ander adres van de leverancier).

      Past de factuur niet, dan komt die ter controle in Te verwerken, met de reden. Een bevestigd hoger bedrag
      **verruimt de grens**; de telling loopt door. Na een ander IBAN of adres, of een andere rekening of btw-code,
      begint de telling opnieuw: pas na weer drie bevestigingen verwerkt het pakket zelf. Zolang de drempel nog niet
      is gehaald, telt elk bedrag mee. Staat er op de factuur een ander btw-tarief dan bij de geleerde keuze (9% in
      plaats van 21%), dan past het voorstel de btw-code aan en verwerkt het pakket de factuur niet zelf. Het
      pakket onthoudt ook de vorm van de omschrijving als die variabelen bevat (zie hieronder);
   3. **Niets**: de gebruiker kiest.
5. **Automatisch verwerken** gebeurt alleen als ook alles klopt: leverancier herkend,
   factuurnummer en datum gevonden, totalen sluitend, niet eerder geboekt (zelfde leverancier en
   factuurnummer, of zelfde bedrag en datum) en de periode open. Anders komt de factuur in **Te verwerken**, met
   de reden erbij.
6. **Boeken**: kosten (excl.) debet, voorbelasting debet en crediteuren credit, plus een openstaande post. Het
   document hoort bij de journaalpost en blijft altijd op te vragen.
7. **Omschrijving met variabelen** (`Omschrijvingssjabloon`): `#factuurnummer`, `#omschrijving`, `#leverancier`,
   `#datum`, `#vervaldatum`, `#maand`, `#kwartaal`, `#jaar` en `#kenmerk`. *Telefoon #maand #jaar
   (#factuurnummer)* wordt bij het boeken *Telefoon oktober 2026 (2026-0412)*. Volgorde (`Inkoopverwerker.Sjabloon`):
   die van een regel, die bij de leverancier, de laatst gebruikte bij deze leverancier (het leergeheugen), de standaard.
   Het geheugen onthoudt het sjabloon los van de telling: een andere rekening, een keer een vaste tekst, aanpassen
   (de ingevulde tekst ongewijzigd) of terugdraaien laat het niet vergeten, en het geldt ook naast een regel zonder
   omschrijving en bij een leverancier die de gebruiker zelf kiest (`InkoopDienst.Omschrijving`). Wat al bij een regel,
   de leverancier of als standaard is ingesteld, wordt niet geleerd (`TeOnthouden`): een latere wijziging daar werkt dan
   meteen. Variabelen in de omschrijving van de enige factuurregel tellen ook.
8. **Bedragen controleren** (`Bedragcontrole`, naast de controle van de factuur zelf): de btw per regel bij het
   tarief (100,00 en 21% is 21,00; een cent per factuurregel mag door afronden), en de boeking samen tegen het
   totaal en de btw van de factuur (100,00 + 21,00 = 121,00). Bij een verschil toont het scherm de reden en heet
   de knop *Toch boeken*; zelf verwerken doet het pakket dan nooit. Onder de regels staan de totalen zoals bij een
   verkoopfactuur: totaal excl. btw, de btw per tarief met de grondslag ("Btw 21% over 20,65") en totaal incl. btw.

### 3.5 Verkoopfacturen

- **Factuur maken**: klant, regels (omschrijving, aantal, prijs, btw-code, omzetrekening), korting,
  betalingstermijn, en een **doorlopende nummering** per jaar (bijv. `2026-0001`, zonder gaten).
- Bij **definitief maken**: een PDF in de huisstijl, de boeking (debiteuren debet, omzet en af te
  dragen btw credit) en een **openstaande post in de debiteurenlijst**. Daarna wijzigen kan
  alleen met een creditfactuur.
- **Betalingskenmerk** op de factuur. De klant betaalt met dat kenmerk, en het afletteren is dan 100% zeker.
- **Later**: verzenden per e-mail, UBL meesturen, herinneringen en terugkerende facturen
  (abonnementen).

### 3.6 Regels (automatisering)

Een **verwerkingsregel** heeft voorwaarden en een actie, en werkt voor inkoopfacturen én
bankmutaties:

| Voorwaarde | Voorbeeld |
|---|---|
| Relatie of naam bevat | `KPN` |
| Bedrag (totaal) van–tot | € 10 – € 30 |
| Omschrijving bevat | `rente`, `abonnement` |
| Tegenrekening (IBAN) | `NL..BELA..` (Belastingdienst) |
| Richting | betaling of ontvangst |

**Actie**: grootboekrekening, btw-code, omschrijving en **automatisch verwerken** ja/nee. Regels hebben
een volgorde: de eerste die past, wint. Kenmerkende bankregels worden standaard meegeleverd, zoals
*bankkosten → algemene kosten, geen btw*.

Hoofdletters maken bij *naam bevat* en *omschrijving bevat* niet uit (`otviacc` past op *OtviAcc B.V.*), en
leestekens en spaties in een naam evenmin. Op het scherm *Regels* is elke regel te **bewerken** (de waarden komen in
het formulier, *Wijziging opslaan*, gelogd als *Regel gewijzigd* met oud en nieuw), te verwijderen en eerder of later
toe te passen. Op het bankscherm staat onder de boekingsregels welke regel bij de mutatie hoort; past alleen het
bedrag niet (*Accountant tot en met € 2.000*, betaald € 2.500), dan staat er *past bijna* met de grens, en opent
*Regel aanpassen* het paneel Autoherkenning met de waarden van die regel en een grens die dit bedrag meeneemt.
*Opslaan en toepassen* wijzigt dan de regel en verwerkt de te verwerken mutaties opnieuw. Het paneel heeft een
eigen btw-code voor de regel (`InrichtingDienst.WijzigRegel`, `Verwerkingsregel.PastBijna`, `BankDienst.Regeltreffer`).

### 3.7 Bank

- **Inlezen**:
  - **MT940** (`:20:`, `:25:`, `:28C:`, `:60F:`, `:61:`, `:86:` en `:62F:`). De `:86:` verschilt per bank: gestructureerd met
    `/IBAN/`, `/NAME/`, `/REMI/` en `/EREF/` (ING, Rabobank, bunq e.a.), of vrije tekst met `IBAN:`, `NAAM:` en
    `OMSCHRIJVING:` (ABN AMRO), of vrije tekst zonder labels met IBAN en naam op de eerste regel en de omschrijving
    daaronder.
  - **CAMT.053** (XML, ISO 20022): per mutatie het bedrag, debet/credit, de datum, de tegenpartij met IBAN,
    de omschrijving (`Ustrd`), het gestructureerde betalingskenmerk en de end-to-end-id.
    Beide versies: de oude `camt.053.001.02` en die van 2019 (`camt.053.001.08`, waar de banken naar overgaan): de
    tegenpartij onder `Pty`, de status als code (`Sts/Cd`), datums met een tijdzone (de dag zoals de bank hem schrijft,
    zonder omrekenen). Een reservering (`PDNG`) of informatieve regel telt niet mee; een verzamelboeking wordt in zijn
    transacties gesplitst, ook met bij- en afschrijvingen door elkaar.
  - **Controle**: beginsaldo + mutaties = eindsaldo, en het beginsaldo sluit aan op het vorige afschrift. Een
    mutatie die al eerder is ingelezen, wordt niet nog eens geboekt.
- **Belastingdienst herkennen** (`Bank/Belastingherkenning`): een betaling aan of teruggaaf van de Belastingdienst
  (IBAN NL86 INGB 0002 4455 88 of de naam) zonder regel of geleerde keuze krijgt als voorstel de rekening van die
  belasting. De soort komt uit de letter van het aanslagnummer (`1234.56.789.B.01`: B omzetbelasting, L loonheffingen,
  V vennootschapsbelasting, H inkomstenbelasting), uit het betalingskenmerk van 16 cijfers of uit de omschrijving
  (btw, loonheffing, vpb, ib). Het kenmerk (`Belastingherkenning.Lees`): positie 1 controlecijfer, 2–9 de eerste 8
  cijfers van het BSN/RSIN (het 9e volgt uit de elfproef), 10 de soort (1 B aangifte omzetbelasting, 5 F naheffing
  omzetbelasting, 6 L aangifte loonheffingen, 0 A naheffing loonheffingen), 11 het laatste cijfer van het jaar (het
  meest recente jaar dat past), 12–13 subnummer, 14–15 tijdvak (01–12 maand, 21/24/27/30 kwartaal, 31/32 halfjaar,
  40 jaar, 71–83 vierwekenperiode) en 16 volgnummer; daaruit het aanslagnummer, bijv. `1234.56.782.L.01.6080` =
  loonheffingen augustus 2026. Bij de andere belastingen staat de soort in twee cijfers vanaf positie 10 (70 H, 73 N,
  71 P inkomstenbelasting, 75 W Zvw, 74/80–84/92–96 V vennootschapsbelasting; houderschapsbelasting, eurovignet en
  toeslagen worden herkend maar krijgen geen rekening). Het controlecijfer moet kloppen (`ControlecijferKlopt`): modulus 11 over de andere 15 cijfers, van rechts naar links gewogen met 2, 4, 8, 5, 10, 9, 7, 3, 6, 1, 2, 4, 8, 5, 10; het cijfer is 11 min de rest, waarbij 10 een 1 wordt en 11 een 0. Een kenmerk dat niet klopt (typefout) geeft geen aanslag; dan beslist de omschrijving. Nagerekend met echte kenmerken van aangiften omzetbelasting en loonheffingen (niet in git). De rekening: een rekening *afgedragen …* als
  die er is (OVPA: 1820, 1735), anders de rekening met de functie of RGS-groep (te betalen btw, loonheffing,
  vennootschapsbelasting); inkomstenbelasting is privé: privé-opnamen bij een eenmanszaak, de rekening-courant met de
  directeur bij een BV. Alleen een voorstel (`Adviesbron.Herkend`, reden bijv. *Belastingdienst: loonheffingen augustus 2026, aanslag …*); de omschrijving van de boeking staat al klaar, bijv. *Omzetbelasting 3e kwartaal 2026* of *Loonheffingen augustus 2026* (`Belastingbetaling.Omschrijving`), ook bij automatisch boeken: boeken
  doet de gebruiker. Onder *Instellingen → Belastingdienst* per administratie (`Belastinginstellingen`, gelogd):
  een **vaste rekening** per belasting (omzetbelasting, loonheffingen, vennootschapsbelasting, inkomstenbelasting;
  alleen balansrekeningen; leeg = het pakket kiest zoals hierboven, een rekening die niet meer bestaat ook) en
  **Automatisch boeken bij een geldig betalingskenmerk**: dan boekt het pakket de betaling zelf bij het inlezen en
  bij *Opnieuw herkennen*, maar alleen als het kenmerk een kloppend controlecijfer heeft (zonder kenmerk, of met een
  typefout, blijft het een voorstel). Een regel of geleerde keuze gaat altijd voor; maak dus geen regel op het IBAN
  van de Belastingdienst, want die zou alle belastingen op één rekening boeken. Automatisch boeken staat sinds
  13 november 2026 standaard aan (ook voor bestaande administraties). **Motorrijtuigenbelasting** (middelcode 78 of 87
  in het kenmerk, of "MRB"/"motorrijtuigenbelasting" in de omschrijving) gaat op een kostenrekening: de vaste rekening
  uit de instellingen (alleen een resultaatrekening) of een rekening met *motorrijtuigenbelasting*, *MRB* of
  *wegenbelasting* in de naam; omschrijving *Motorrijtuigenbelasting 2026* (het jaar van de betaling). MRB wordt
  nooit meteen zelf geboekt (de ene auto is zakelijk, een privéauto die via de zaak wordt betaald niet): het blijft een
  voorstel, en het leergeheugen onthoudt de keuze **per voertuig** (sleutel `B|mrb|…`: het kenmerk zonder
  controlecijfer en volgnummer, `Belastingherkenning.Voertuig`); na het ingestelde aantal bevestigingen boekt het pakket
  de betalingen voor dat voertuig zelf. In MT940 wordt
  een kenmerk van 16 cijfers met een kloppend controlecijfer ook uit de omschrijving gehaald (ook in groepjes van vier).
- **Verwerkpaneel**: *Nog een regel* zet het ontbrekende bedrag erop, met een min als er te veel is verdeeld; met
  een verschil wordt niet geboekt (alleen hele posten mogen een verschil op de post laten openstaan). Met een mutatie
  open is de lijst zo breed als de tabel (breder gesleepte kolommen) en krijgt het paneel de rest, minstens 34rem.
  De velden van autoherkenning en de bedragen hebben geen formulier-aanvulling van de browser.
- **Handmatig inboeken** van een mutatie: op een openstaande post, op een grootboekrekening (met btw-code) of
  gesplitst over meerdere regels.
- **Afletteren** (§3.8): wat zeker is, wordt automatisch geboekt. Wat waarschijnlijk is, staat klaar als
  voorstel, met één klik te bevestigen. De rest gaat naar de werklijst.
- **Werklijsten**:
  - **betalingen en ontvangsten zonder factuur**: per mutatie een knop *factuur uploaden*. Een factuur die later
    binnenkomt, wordt automatisch gekoppeld;
  - **openstaande posten zonder betaling**, op vervaldatum;
  - **niet-afgeletterde verschillen**, zoals deelbetalingen.

### 3.8 Afletteren

Per bankmutatie zoekt de afletteraar tussen de openstaande posten met **hetzelfde teken**: een ontvangst bij
debiteuren, een betaling bij crediteuren. Elke kandidaat krijgt een **zekerheid** en een **reden**:

| # | Kenmerk | Zekerheid |
|---|---|---|
| 1 | Gestructureerd **betalingskenmerk** gelijk | Zeker |
| 0 | IBAN bekend en de **som van enkele** open posten van die relatie (ook een factuur min een creditnota), en de omschrijving noemt elk nummer (of het laatste getal ervan: "Fact GB-2026-1041 1042 1043") | Zeker, in één keer over alle posten |
| 2 | **Factuurnummer** in de omschrijving, en het bedrag gelijk | Zeker |
| 3 | **IBAN** van de relatie bekend, het bedrag gelijk, en het is de enige open post van die relatie met dat bedrag (ook zonder factuurnummer) | Zeker |
| 4 | Factuurnummer of kenmerk en het IBAN van de relatie, en het bedrag is lager dan wat openstaat (**deelbetaling**) | Zeker; het restant blijft openstaan |
| 4b | Factuurnummer, iets lager (hoogstens 5%) en de omschrijving noemt een **korting** | Voorstel (*Afletteren…*: het verschil afboeken op een rekening met btw-code, bijv. 40,00 korting en 8,40 correctie voorbelasting) |
| 4c | Factuurnummer, maar het bedrag wijkt anders af | Voorstel |
| 4d | Het nummer of kenmerk van een factuur die **al betaald** is, met hetzelfde bedrag | Voorstel *dubbele betaling?*, nooit automatisch (ook niet op een andere factuur); afletteren zet het als te vorderen op die factuur |
| 5 | IBAN bekend, en het bedrag gelijk aan meerdere open posten | Voorstel (oudste eerst) |
| 6 | IBAN bekend, en het bedrag gelijk aan de **som van enkele** open posten (verzamelbetaling) | Voorstel |
| 7 | **Naam** van de tegenpartij lijkt op de relatienaam, en het bedrag gelijk | Voorstel |
| 8 | Het bedrag is gelijk en uniek over alle open posten | Voorstel |

- IBAN en bedrag zijn niet zeker als de omschrijving een ander nummer uit dezelfde reeks noemt (even lang, zelfde
  begin: "Betaling factuur 9100234603" bij open factuur 9100234601): dan een voorstel.
- **Zeker** wordt automatisch geboekt, maar alleen als er precies één zekere kandidaat is, en nooit als de mutatie
  naar een **ander IBAN** gaat dan de relatie bij ons heeft (gewijzigd rekeningnummer, mogelijk fraude): dat is
  hoogstens een voorstel.
- Te veel betaald blijft als te vorderen op de (laatste) factuur staan.
- **Zelf kiezen**: dubbelklik op de omschrijving van een mutatie (of *Zelf kiezen…*) opent een venster met alle
  openstaande posten (die van de tegenpartij bovenaan): zoeken op leverancier, factuurnummer of bedrag, een of meer
  posten aanvinken (ook een creditnota), het verschil met de mutatie zien en open laten of afboeken op een rekening
  met btw-code (`OpenpostenVenster`, `BankDienst.Afletteren` met `Verschilafboeking`, `Bankboeker.Afletteren` met
  `Afboeking`).
- Bij een **voorstel** bevestigt de gebruiker. Bevestigt hij, dan leert het pakket het IBAN bij de relatie, zodat
  het de volgende keer *zeker* is.
- Een factuurnummer wordt herkend zonder leestekens of hoofdlettergebruik (`2026-001` = `2026001`), en los
  geschreven met dezelfde groepen in dezelfde volgorde (`inv 2026 87` = `INV-2026-0087`, bij minstens drie groepen).
  Een kort nummer (minder dan vier tekens) moet als los woord in de omschrijving staan.
- Een bankmutatie zonder tegenpartij (bankkosten, pinbetaling) leert het pakket op de woorden van de omschrijving,
  zonder getallen en maanden ("Kosten betaling buitenland CT-884200" = "… DS-5510"); na drie keer dezelfde rekening
  gaat hij vanzelf (ook met *Opnieuw herkennen*).
- Bij een bekende tegenpartij houdt het pakket de **soorten betalingen** uit elkaar op die woorden (`Betalingssoort`,
  kolom `Leerkeuzes.Woorden`): het salaris en de declaraties van een medewerker, of aankopen bij verschillende
  winkels via één betaaldienst. De eerdere boeking met de meeste gedeelde woorden bepaalt het voorstel en een andere
  soort onderbreekt de telling niet. Staat een woord dat er steeds in stond er nu niet in, dan komt de mutatie ter
  controle. Woorden die in elke boeking van die partij staan (vaste tekst van de bank) onderscheiden niets; zegt de
  tekst niets (altijd een nummer, elke keer iets anders), dan telt alles mee.
- Gemeten met een set van 100 facturen en een afschrift van twee maanden (batch 3, verzonnen, niet in git): herkenning
  100% op leverancier, nummer, datum en bedragen; 21 facturen automatisch geboekt, geen fout; 95 van de 98
  factuurbetalingen automatisch afgeletterd, 3 voorstellen (te veel betaald); crediteuren per factuur 100/100 en de
  bank sluit.
- Getest met twee praktijksets (oktober 2026, verzonnen): `BankpraktijkTests` (deelbetaling in twee delen, dubbele
  betaling en terugbetaling; kenmerk, factuur min creditnota, sombetaling, betalingskorting en een ander IBAN).

**Pinbetaling van een bon** (`Afletteren/Pinbetaling`): een afschrijving zonder tegenrekening heeft geen factuurnummer
en geen IBAN. Dan tellen het bedrag (exact), de dag en de naam van de winkel:

- de **dag** van de betaling staat meestal in de omschrijving ("11.11.26/10.19", "11-11-2026 10:19"); dan moet de bon
  van die dag zijn (of de dag ervoor). Staat hij er niet in, dan mag de boekdatum hoogstens 4 dagen na de bon liggen;
- de **naam** van de winkel moet in de omschrijving of de naam van de tegenpartij staan. De bank schrijft hem anders dan
  de bon: hoofdletters, een betaaldienst ervoor ("CCV*", "SumUp *"), plaats of filiaalnummer erachter, afgekapt
  ("Banketb Roomha", "Lunchroom De Kad"), aan elkaar ("BRANDSTOFNOORD") of ingekort ("Gamar 0412" voor Bouwhal Gamar).
  Woorden als *bakkerij*, *supermarkt* en *B.V.* tellen niet mee; een kort woord als "Spar" alleen als los woord;
- klopt dat bij precies één openstaande bon, dan is het **zeker** en wordt hij vanzelf afgeletterd. Twee bonnen van
  dezelfde winkel met hetzelfde bedrag: alleen zeker als de omschrijving de dag noemt en één bon van die dag is;
- zonder herkende naam (de bank noemt de exploitant, niet de naam op de bon) een **voorstel** "Bedrag en datum", de
  dichtste dag bovenaan. Een andere dag, een ander bedrag of een IBAN dat niet van de winkel is: nooit vanzelf.

Test met 50 willekeurige bonnen (`PinbetalingTests.Vijftig_willekeurige_bonnen_tegen_het_bankafschrift`, vast zaadje):
16 winkels, met opzet dubbele bedragen, 46 pinregels in de vorm van vier banken en 30 afleiders (pinbetalingen zonder
bon). Uitkomst: alle 42 bonnen waarvan de winkelnaam op het afschrift staat vanzelf goed, de 4 zonder naam als voorstel
bovenaan, geen enkele verkeerd en geen afleider vanzelf.

### 3.9 Rechten en gebruikers

- Een gebruiker heeft per administratie de rol **inzien** (alleen overzichten), **ondernemer** (inlezen,
  factureren, eigen overzichten) of **kantoor** (alles, ook memoriaal, rekeningschema, periodes en regels).
- In het pakket zelf zijn er twee rollen: **kantoor** (mag administraties aanmaken en wordt daar lid met de rol
  kantoor) en **beheerder** (gebruikers en leden, wijzigingslog; ziet géén cijfers zonder lidmaatschap).
- Elke handeling die gegevens wijzigt, staat in het **wijzigingslog** (wie, wat, onderwerp), zoals in de
  samenstel-app. De regel gaat met de wijziging mee in dezelfde transactie (`AuditDienst.Voeg` vóór het opslaan):
  stopt het proces direct na een boeking, dan staat de boeking er nooit zonder regel. Alleen wat zelf niets in de
  database schrijft (inloggen, een reservekopie, een e-mail, een kopie in de documentmap) logt los (`AuditDienst.Log`).
- **Einde van de klantrelatie** (beveiliging §4.12): het kantoor **archiveert** een administratie (op
  *Administraties*, in het menu aan het eind van de regel). Een gearchiveerde administratie is alleen nog in te zien (`Toegang`
  weigert elk ander recht, ook `Toegang.MagIn`; de paginakop toont *gearchiveerd, alleen inzien*) en staat alleen
  in de lijst met *Ook gearchiveerd*. *Uit archief halen* maakt hem weer gewoon bruikbaar. **Verwijderen** kan alleen
  de beheerder: een administratie met boekingen moet eerst gearchiveerd zijn, de naam moet worden overgetypt, en loopt
  de fiscale bewaarplicht nog (7 jaar na het eind van het jaar van de laatste boeking), dan moet dat apart worden
  bevestigd. Alles van de administratie gaat weg (boekingen, documenten, bank, verkoop, relaties, instellingen); het
  wijzigingslog blijft, met *Administratie verwijderd* erin. In de database staat de verwijdering in
  `VerwijderdeAdministraties`; alleen voor zo'n administratie laten de triggers het verwijderen van boekingen toe
  (`AdministratieDienst.Archiveer`, `Herstel`, `Voorwaarden`, `Verwijder`).

### 3.10 Koppeling met het samenstelpakket

Aan het eind van het jaar staat de saldibalans **met RGS-codes** in de administratie. Het
samenstelpakket haalt die op als import, zonder sjabloon. De codes zijn hetzelfde, dus het rubriceren is al
gedaan.

### 3.11 Auditfile (XAF)

- **Maken**: op de *Kolommenbalans* (`/a/{id}/kolommenbalans`, naast Excel en PDF; ook nog op *Balans en W&V*, via Zoeken) geeft de knop *Auditfile* het boekjaar van het einde van de periode als XML Auditfile Financieel 3.2
  (`Auditfile {naam} {jaar}.xaf`). Erin: bedrijfsgegevens, relaties (klant, leverancier of beide, met IBAN),
  het rekeningschema met de RGS-code als `leadReference`, de btw-codes, de beginbalans (balanssaldi tot het
  boekjaar; de W&V van eerdere jaren op de rekening *onverdeeld resultaat*) en alle geldende boekingen van het jaar
  per dagboek, met relatie en factuurnummer per regel. Recht: inzien (`AuditfileDienst.Maak`, in het wijzigingslog).
- **Inlezen** als nieuwe administratie: *Nieuwe administratie* → *Auditfile inlezen* (XAF 3.1 en 3.2; 4.0 zo goed
  als het gaat). Eerst wordt alles gecontroleerd: XML zonder DTD, de totalen in de kop, elke boeking en de
  beginbalans in evenwicht, alle rekeningen bekend. Bij één fout wordt niets ingelezen. Daarna: rekeningen met RGS
  (uit `RGScode`, `leadReference` of `leadCode`) en een afgeleide functie (bank, kas, debiteuren, crediteuren, btw),
  dagboeken naar het soort (`jrnTp` B bank, C kas, P inkoop, S verkoop, anders memoriaal), relaties, de beginbalans als
  memoriaalboeking `BEG` en alle boekingen in de hash-keten. Openstaande posten worden afgeleid uit de
  debiteuren- en crediteurenregels met relatie en factuurnummer. Wie inleest wordt lid met de rol kantoor
  (`AuditfileDienst.LeesIn`, domein in `Boekhouding/Auditfiles`).
- Niet in de auditfile: de btw-code per boekingsregel (de btw-rekeningen zelf staan er wel in), documenten en
  bankafschriften.

### 3.12 Dashboard

De startpagina van een administratie (`/a/{id}`; *Balans en W&V* staat op `/a/{id}/balans`). Elke gebruiker kiest
zelf welke widgets er staan, in welke volgorde en hoe groot (*Aanpassen*: toevoegen, weghalen, verplaatsen, grootte,
*Standaard*). De widgets staan in een raster van vier kolommen; per widget kies je 1 tot 4 kolommen breed en 1 of 2
rijen hoog (`Widgetkeuze.Breedte`/`Hoogte`, bewaard als `soort:optie~BxH`; zonder grootte de standaard: de twee
grafieken breed en twee rijen hoog, de marge breed, de rest smal). De tegels in een rij zijn even hoog (elke rij minstens
8,5rem en zo hoog als de hoogste tegel erin); doordat de grafieken twee rijen beslaan, vullen de kerngetallen ernaast
twee rijen in plaats van uit te rekken tot de grafiek. De titel van een widget is de link naar de pagina erachter (een
klein pijltje bij aanwijzen, geen losse pijl). Op een smaller scherm past het raster zich aan. De
indeling wordt per gebruiker en administratie bewaard (`Dashboardindelingen`, in het wijzigingslog). Recht: inzien.

| Widget | Wat |
|---|---|
| Bank en kas | saldo per bank- en kasrekening volgens het grootboek; wijkt het laatste afschrift af, dan staat dat erbij |
| Bankmutaties te verwerken | aantal, de oudste datum en hoeveel mogelijk dubbel |
| Inkoopfacturen te verwerken | aantal en totaalbedrag |
| Btw | saldo van de btw-rekeningen (voorbelasting en af te dragen) tot en met de afgelopen maand of het afgelopen kwartaal (keuze per widget): te betalen of terug te vragen; daaronder wat er in de lopende periode al bij komt |
| Omzet en resultaat per maand | grafiek van het jaar: omzet (RGS `WOmz`) en inkoop (`WKpr`) of alle kosten als staafjes, het resultaat als lijn; met de schakelaar rechtsboven ook als tabel (zonder legenda) |
| Openstaande debiteuren / crediteuren | totaal, aantal en wat vervallen is |
| Kerncijfers | omzet, kosten en resultaat van 1 januari tot vandaag, naast dezelfde periode vorig jaar |
| Verkoop | conceptfacturen en terugkerende facturen die gemaakt moeten worden |
| Aansluitingen | welke saldo-aansluitingen niet sluiten |
| Brutomarge | per margegroep omzet, inkoop, brutomarge en marge in % van de omzet: van 1 januari tot vandaag tegen dezelfde periode vorig jaar met de afwijking, of per kwartaal van dit jaar (keuze per widget) |
| Liquiditeit | het saldo van alle bank- en kasrekeningen samen aan het eind van elke maand, de laatste twaalf maanden (de lopende maand tot vandaag), als lijn zonder vlak eronder en met een duidelijke nullijn (een negatief saldo valt op); per maand de saldi per rekening in de tooltip; ook als tabel |

**Margegroepen**: in het rekeningschema krijgt een resultaatrekening een margegroep (bijv. *Product X*; vrije naam,
eerder gebruikte namen worden voorgesteld). Een rekening met een RGS-code die met `WOmz` begint telt als omzet van de
groep, elke andere resultaatrekening als inkoop (kostprijs). Rekeningen zonder groep tellen niet mee in de widget
(`GrootboekDienst.ZetMargegroep`, recht Boekhouden, in het wijzigingslog; domein `Grootboek/Marges`).

Het dashboard rekent **altijd vanaf vandaag**: het lopende jaar, saldi per vandaag, de btw-periode die net voorbij is,
los van het jaar waarin de gebruiker elders (bijv. in de kolommenbalans) werkt. Alles is **door te klikken**, met de
periode in het adres zodat de pagina niet op een eerder gekozen jaar opent: te verwerken inkoop naar *Inkoop*,
bankmutaties naar *Bank*, een bankrekening naar zijn grootboekkaart van dit jaar, de btw naar de kolommenbalans van de
aangifteperiode, een maand in de grafieken naar de kolommenbalans van die maand, kerncijfers naar de kolommenbalans
met vorig jaar ernaast, conceptfacturen naar *Verkoop* van dit jaar.

`DashboardDienst` (cijfers en indeling), domein: `Grootboek/Maandcijfers` en `Btw/Aangifteperiode`. De grafieken zijn
SVG zonder script (`Maandgrafiek.razor`, `Liquiditeitsgrafiek.razor`, maatvoering in `Grafiek`), met dezelfde
schakelaar Grafiek/Tabel (`Weergavewissel`); de kleuren zijn gecontroleerd op kleurenblindheid en contrast, het raster
en de randen van de punten volgen het donkere thema. In de browser: `scripts/ui/dashboard.js`.

## 4. Techniek

- **Zelfde stack** als de samenstel-app ([§7 onderzoek](../onderzoek/07-technische-architectuur.md)): .NET 10, Blazor
  Server, PostgreSQL (een **eigen database** `boekerhouden_administratie`), Identity en het wijzigingslog.
- **Domein zonder I/O** in `Boekerhouden.Boekhouding`, met namespaces `Grootboek`, `Btw`, `Relaties`,
  `Facturen`, `Bank`, `Afletteren`, `Regels`, `Herkenning`, `Verkoop` en `Auditfiles`. Bankbestanden en UBL worden gelezen uit een `TextReader`/`Stream`.
- **Pakketten** (alle open source, licentie gecontroleerd vóór het toevoegen):

  | Doel | Pakket | Licentie |
  |---|---|---|
  | Tekst uit PDF | PdfPig | Apache-2.0 |
  | OCR | PaddleOCR-modellen (PP-OCRv5) via RapidOcrNet en ONNX Runtime; Tesseract als terugval | Apache-2.0, MIT (ONNX Runtime), BSL-1.0 (Clipper2) |
  | PDF van een verkoopfactuur | de bestaande `PdfDienst` (Chromium) | – |

- **Bedragen**: `decimal`, exact in centen, en ook zo getoond (een administratie is exact; de jaarrekening in
  de samenstel-app toont hele euro's). Btw wordt per regel berekend en per tarief opgeteld, met afronding
  *away from zero*.
- **Huisstijl**: Bootstrap, `app.css` en het logo staan in de bibliotheek `Boekerhouden.Huisstijl` en worden door
  beide apps gedeeld (`_content/Boekerhouden.Huisstijl/...`).

### 3.13 Perioden afsluiten

Gangbaar in boekhoudpakketten is een **blokkeerdatum**: tot en met die datum ligt de administratie vast, meestal na
de btw-aangifte of de jaarrekening. Zo ook hier, per maand (Inrichting, *Perioden*, `/a/{id}/perioden`):

- Per jaar de maanden met het aantal boekingen en *Afgesloten*. Bij aanwijzen *Afsluiten t/m deze maand* of
  *Heropenen vanaf deze maand*; onder de lijst *Alles heropenen*. Een maand in de toekomst sluit je niet af.
- Vóór het afsluiten staat er wat in die periode nog openligt: bankmutaties en inkoopdocumenten te verwerken,
  conceptfacturen, een saldo op vraagposten en afschrijvingen die nog niet geboekt zijn. Afsluiten mag toch.
- Heropenen kan alleen **met een reden**; afsluiten en heropenen staan in het wijzigingslog (`PeriodeDienst`,
  recht Boekhouden; `Administratie.AfgeslotenTot`).
- Op of vóór de blokkeerdatum weigert het pakket elke boeking en elke wijziging: memoriaal (ook *Elke maand*),
  aanpassen (de oude én de nieuwe datum), herboeken, inkoop boeken, aanpassen en terugdraaien, bank (afletteren,
  verdelen, op rekening, ook automatisch: de mutatie blijft dan in Te verwerken), verkoop definitief (ook de eerste
  maand van een periodeverdeling), afschrijvingen en desinvesteringen. Elke dienst controleert vooraf
  (`GrootboekDienst.Afgesloten`, met een gewone melding); als vangnet weigert de keten zelf (`VoegToeAanKeten` en
  `NieuweVersie` gooien `PeriodeAfgeslotenException`). Domein: `Grootboek/Afsluiting`. Getest in `PeriodeTests`.

### 3.14 Vaste activa

Opgezet zoals gebruikelijk in boekhoudpakketten: een activakaart per bedrijfsmiddel met een afschrijvingsplan, de
afschrijvingen als memoriaalboeking per periode, desinvesteren (ook voor een deel) met boekresultaat en een activastaat
(verloopoverzicht) voor de jaarrekening (Boekhouden, *Vaste activa*, `/a/{id}/activa`).

| Onderdeel | Hoe |
|---|---|
| Activakaart | Omschrijving, aanschafdatum, aanschafwaarde en restwaarde onder elkaar, afschrijven lineair of niet (grond), de eerste maand, de termijn in jaren, in procent per jaar (20%, 10%, 3,33%) of in maanden (`Afschrijvingstermijn`; vast ligt altijd het aantal maanden, 3,33% = 360 maanden), de activarekening (balans, aanschafwaarde), de afschrijvingsrekening (balans, cumulatieve afschrijving) en de kostenrekening (W&V), de boeking van de aanschaf en een notitie. Een actief uit een vorige administratie: *Al eerder afgeschreven* met het bedrag, en de resterende looptijd. Doorlopend nummer per administratie (`ActivaDienst.Bewaar`, `Activum`) |
| Staat vaste activa inlezen | *Nieuw → Staat inlezen…* (`/activa/staat`, recht Boekhouden): de mva-staat van vorig jaar uit **Excel** (.xlsx, `Documenten/ExcelActivastaat`: elk blad, bij formules de bewaarde waarde) of **PDF** met tekstlaag (`Documenten/PdfActivastaat`: woorden per regel, bedragkolommen uit de rechterkant van de bedragen, de kop over meerdere regels bij de dichtstbijzijnde kolom; kolommen zonder bedragen uit de kop). De lezer (`Activa/Activastaatlezer`) is niet aan één sjabloon gebonden: de kopregel wordt gezocht op woorden (omschrijving, datum, aanschaffingen tot/t/m, investeringen, desinvesteringen, afschrijvingen tot/jaar/desinvesteringen/t/m, boekwaarde, rest-/residuwaarde, percentage of jaren; ook "t/m vorig jaar"), een tekst zonder bedragen is een groep (inventaris, vervoermiddelen; lege sjabloonregels als "Gebouwen 3" niet), een regel zonder omschrijving of met *Totaal* een subtotaal of het eindtotaal. **Aansluiting**: per regel (aanschaf begin + investeringen − desinvesteringen = eind, afschrijving idem, aanschaf − afschrijving = boekwaarde), per groep tegen het subtotaal, alles tegen het eindtotaal (speling onder een euro), en tegen het **grootboek** per de dag na de staat (saldo plus de beginbalans) per activa- en afschrijvingsrekening. Per groep worden de rekeningen voorgesteld (een activarekening met de naam van de groep, dan de afschrijvings- en kostenrekening zoals bij eerdere activa of uit RGS) en zijn ze te wijzigen. **Overnemen** (`Staatovername`): aanschafwaarde en restwaarde van het eind van de staat, *al eerder afgeschreven* = de afschrijving t/m de staat, de resterende looptijd tegen het percentage, begin op 1 januari; zonder percentage en zonder afschrijving (kunst) niet afschrijven; zonder aanschafdatum een schatting (zo lang terug als er al is afgeschreven), in te vullen per regel. Alles wordt eerst gecontroleerd; wat al als actief bestaat (dezelfde omschrijving) wordt overgeslagen. Gelogd (`ActivastaatDienst`). **Vast sjabloon** (knop *Sjabloon*, `ExcelActivastaat.Sjabloon`): één regel per actief met omschrijving, groep, aanschafdatum, aanschafwaarde, restwaarde, afschrijving % per jaar, afgeschreven t/m 31-12, boekwaarde (controle), activa-, afschrijvings- en kostenrekening, privégebruik (keuzelijst: ja, ja werkelijk, nee, bestelauto, rittenregistratie, verklaring), cataloguswaarde en notitie; het jaar is het jaar vóór de eerste boeking van de administratie; met een blad *Uitleg* en een blad *Rekeningen* (de activa-, afschrijvings- en kostenrekeningen van de administratie, nummers als tekst). Rekeningen per actief gaan voor de keuze per groep; privégebruik, cataloguswaarde en notitie komen mee in het actief |
| Uit een aanschaf | Elke debetregel op een activarekening (RGS `BMva…Vvp` of `BIva…Vvp`, of een rekening die al bij een actief hoort) die nog geen actief is, staat onder *Aanschaffingen op activarekeningen* (bijv. de inkoopfactuur van een laptop op 0200). *Opnemen* opent de kaart met omschrijving, datum, bedrag en boeking ingevuld, en de rekeningen erbij: zoals bij het vorige actief op die rekening, anders uit RGS (`BMvaBeiVvp` → `BMvaBeiCae` en `WAfsAmvBei`), met 60 maanden (`Kandidaten`) |
| Afschrijvingsplan | Lineair per maand, tot op de cent verdeeld (de laatste maand sluit precies); per jaar in te klappen, met de boeking per maand. Na de eerste boeking liggen aanschaf, begin, methode en rekeningen vast; looptijd en restwaarde mogen nog: wat er nog af moet, gaat over de resterende maanden (schattingswijziging, alleen vooruit). Domein: `Activa/Afschrijvingsplan` |
| Afschrijving wijzigen per datum | Op de activakaart *Afschrijving wijzigen*: vanaf een maand een ander percentage per jaar van de aanschafwaarde min de restwaarde (bijv. van 20% naar 10% per 1 januari), met vooraf het nieuwe bedrag per maand en de laatste maand. Alleen na de laatst geboekte maand; dezelfde maand nog eens vervangt, en verwijderen kan zolang er vanaf die maand niets is geboekt. Meerdere wijzigingen na elkaar mogen. Naast de looptijd staat het percentage (60 maanden = 20% per jaar). Kantoor (recht Boekhouden), in het wijzigingslog. Domein: `Herziening`; dienst: `ActivaDienst.Herzie`/`VerwijderHerziening` |
| Afschrijven | *Afschrijven*: t/m een datum, per maand, kwartaal of jaar; eerst een voorstel (per periode de datum, het aantal activa en het bedrag), dan één memoriaalboeking per periode op de laatste dag, met per actief kosten tegen cumulatieve afschrijving. Alleen hele perioden; niet in een afgesloten periode. Een afschrijvingsboeking pas je niet aan en herboek je niet in het memoriaal (`Afschrijven`, tabel `Afschrijvingen`) |
| Aanschaf op de kaart | Onder *Aanschaf* de originele boeking (dagboek en boekstuk als link, datum, omschrijving en alle regels) en, als de boeking bij een factuur hoort, *Factuur openen* en *Origineel*; de knop *Factuur* bovenaan zet de factuur naast de kaart (dezelfde viewer als bij een boeking) |
| Direct activeren | Een regel op een activarekening (inventaris, gebouwen, vervoer- en transportmiddelen, immaterieel: RGS `BMva…Vvp`/`BIva…Vvp`, of een rekening die al bij een actief hoort; `Activarekeningen`) geeft bij het boeken van een inkoopfactuur het vinkje *Activeren* (standaard aan, alleen voor het kantoor): na het boeken een vast actief per regel met het voorstel (`Activeer`). In het memoriaal staat bij zo'n boeking (bij aanwijzen) *Activeren*, en op de boekingpagina de knop *Activeren* (bij één actief meteen naar de kaart) of *Actief 3* als hij al geactiveerd is (`UitBoeking`, `TeActiveren`) |
| Restwaarde | Een eigen veld op de kaart (leeg = 0); het plan schrijft af tot de restwaarde. In de lijst een kolom *Restwaarde*, op de kaart in de kop met de boekwaarde en de afschrijving per maand. Na een gedeeltelijke desinvestering staat erbij wat de restwaarde nu is |
| Afschrijven per maand | Op de kaart de knop *Afschrijven t/m* (de vorige maand): alleen dit actief, elke maand een eigen memoriaalboeking. Op de lijst *Afschrijven* voor alle activa, per maand (standaard), kwartaal of jaar |
| Desinvesteren | Op de kaart *Desinvesteren*: **verkoop**, **inruil** (de inruilwaarde als opbrengst) of **sloop/afstoten** zonder opbrengst; **het hele actief of een deel** (in procenten: aanschafwaarde, cumulatieve afschrijving en restwaarde gaan naar rato mee, het plan loopt door met de rest); datum, opbrengst zonder btw en de rekening waarop die nu staat (een tussenrekening van de verkoop- of inkoopfactuur), de rekening voor het boekresultaat (de vorige keuze wordt voorgesteld). Zijn de afschrijvingen tot en met die maand nog niet geboekt, dan boekt het pakket die eerst (vinkje, per maand). Vooraf staat **de boeking die erbij hoort**: boekwaarde (aanschaf − afschrijving), opbrengst, boekwinst of -verlies, en de regels met rekening, omschrijving, debet en credit. Op de kaart de lijst *Desinvesteringen* met de boeking; de laatste is terug te draaien met een tegenboeking (niet als er daarna al is afgeschreven). Tabel `Desinvesteringen` (`VoorstelDesinvestering`, `Desinvesteer`, `TerugdraaienDesinvestering`; domein `Activa/Desinvestering`) |
| Activastaat | Per jaar en per activarekening: boekwaarde 1-1, investeringen, desinvesteringen (boekwaarde), afschrijvingen, boekwaarde 31-12, aanschafwaarde en cumulatieve afschrijving, met subtotalen en een totaal. Wijkt het grootboek op 31-12 af van de staat (bijv. een aanschaf zonder actief, of een boeking buiten de activa om), dan staat dat bij de groep (`Activastaat`; domein `Activa/Activastaat`) |
| Activastaat naar Excel en PDF | Bij *Activastaat* de knoppen *Excel* (bedragen als getal, groepen met subtotaal, totaal; regel "volgens het grootboek" als het niet sluit) en *PDF* (A4 liggend, huisstijl van de overzichten) (`OverzichtDienst.ActivastaatExcel`/`ActivastaatPdf`, `OverzichtExport`) |
| Aansluiting | Op *Aansluitingen* per activarekening het saldo in het grootboek tegen de aanschafwaarde van de activa, en per afschrijvingsrekening tegen de cumulatieve afschrijving (na afschrijvingen en desinvesteringen). In de toelichting het aantal activa, aanschaffingen die nog niet geactiveerd zijn en activa met afschrijvingen die nog geboekt moeten worden; een regel aanklikken opent de vaste activa (`ActivaDienst.Aansluiting`, `AansluitingDienst`) |
| Kolommenbalans | De activa sluiten ook aan op de kolommenbalans, op het eind van de gekozen periode (ook per maand en met vorig jaar): wijkt het saldo van een activa- of afschrijvingsrekening af van wat de vaste activa op die datum zeggen (alleen aanschaffingen, afschrijvingen en desinvesteringen tot en met die datum), dan staat er *activa wijkt af* achter de rekening, met het bedrag volgens de activa en het verschil in de tooltip (`ActivaDienst.Stand`). Bij de activastaat staat in de kop *sluit op de kolommenbalans* (of *sluit niet*), met een link naar de kolommenbalans van dat jaar |
| Stresstest | `ActivaStressTests`, alleen met `BOEKERHOUDEN_STRESS` (1 = 500 activa, of een aantal): aanschaffingen over 2022–2026 op inventaris en vervoermiddelen, activeren met wisselende looptijd en restwaarde, elk jaar per maand afschrijven en verkopen, deels verkopen en slopen; daarna sluit elke activastaat op het grootboek, op de kolommenbalans per 31-12 en op het vorige jaar, en sluit de aansluiting. Gemeten (november 2026, cloudcontainer, PostgreSQL): 500 activa, 100 desinvesteringen: lijst 19 ms, kaart 26 ms, activastaat per jaar 40–80 ms, Excel 0,9 s, aansluitingen 0,1 s; 2.000 activa, 400 desinvesteringen: lijst 83 ms, activastaat 60–190 ms, Excel 1,3 s, aansluitingen 0,2 s, een jaar afschrijven per maand 2–8 s. SQLite (Windows-app, 500 activa) vergelijkbaar. Gevonden en opgelost: bij meer dan 250 activa werd een maandboeking groter dan het maximum van 500 regels; nu hoogstens 200 activa per boeking (*Afschrijvingen januari 2026 (1/3)*) |
| Rechten en log | Inzien: iedereen met toegang; kaart, afschrijven en desinvesteren: het kantoor (recht Boekhouden). Alles in het wijzigingslog. Getest in `ActivaTests` (domein en dienst, ook op SQLite) |

Nog niet: degressief afschrijven, fiscale afschrijving naast de commerciële (met de grenzen voor goodwill en
gebouwen) en een overzicht voor de investeringsaftrek.

### 3.14a Kostenplaatsen

Een kostenplaats is een extra indeling van kosten en opbrengsten naast het grootboek: de rekening zegt *wat* het is
(brandstof, onderhoud), de kostenplaats *waar* of *waarvoor* (auto AB-123-C, de winkel, afdeling montage). Zo zie je
per auto of afdeling wat hij kost of oplevert, zonder voor elke auto aparte rekeningen. Een kostendrager (product,
project) is een tweede, vergelijkbare as; die is er nog niet.

| Onderdeel | Hoe |
|---|---|
| Aan of uit | Per administratie (*Instellingen, Verwerken*, schakelaar *Kostenplaatsen gebruiken*; `Administratie.Kostenplaatsen`, via `InrichtingDienst.WijzigInstellingen` met `Instellingen.Kostenplaatsen`, in het log). Een nieuwe administratie begint zonder. Uit: geen menu, geen kolom, de dienst weigert nieuwe kostenplaatsen. Uitzetten laat wat geboekt is staan. Eerder was het een kantoorinstelling; de migratie `KostenplaatsenPerAdministratie` zet ze aan bij de administraties die al kostenplaatsen hadden als die stond aan |
| Kostenplaatsen | Per administratie (`Kostenplaats`: code, naam, afgesloten), op Overzichten › Kostenplaatsen (`KostenplaatsDienst`). Code hooguit 20 tekens zonder spaties, uniek; naam hooguit 100. Beheren: recht Boekhouden; zien: iedereen met toegang. Een kostenplaats sluit je af (slotje op de regel, of *Afgesloten* bij wijzigen; `Kostenplaats.Afgesloten`): er kan dan niet meer op geboekt worden, hij staat niet meer in de keuzelijsten en in het overzicht alleen met *Afgesloten tonen* (ook in de totalen en de export). Heropenen kan. Een kostenplaats waarop nooit geboekt is (ook niet in een eerdere versie van een boeking) kun je ook verwijderen. Alles in het wijzigingslog |
| Op de boekingsregel | `Journaalregel.Kostenplaats` / `Boekingsregel.Kostenplaats` (de code). Nooit verplicht. In het memoriaal en bij het aanpassen van een boeking een kolom *Kostenplaats* (`KostenplaatsKeuze`) zodra er kostenplaatsen zijn. Boeken controleert dat de code bestaat en (bij een nieuwe regel) niet afgesloten is (`KostenplaatsDienst.Fouten`); een aanpassing mag een afgesloten kostenplaats houden die er al op stond. Op de pagina van een kostenplaats maakt *Boeken* een memoriaalboeking met die kostenplaats op de eerste regel (`/memoriaal?kostenplaats=`) |
| Inkoop, verkoop en bank | Een kolom *Kostenplaats* per regel bij een inkoopfactuur (ook tussentijds bewaren en heropenen), een verkoopfactuur (ook ingelezen en terugkerend; `Verkoopregel.Kostenplaats`, `Verkoopdocumentregel.Kostenplaats`) en de regels van een bankmutatie (alleen de code, de naam in de tooltip). In de boeking staat hij op de kosten- of omzetregel (`Factuurregel.Kostenplaats`, `Factuurboeker`; `Afboeking.Kostenplaats`, `Bankboeker`), niet op crediteuren, debiteuren of btw. Bij een periodeverdeling gaat hij mee naar de maandboekingen (`Verdeelregel.Kostenplaats`). Boeken controleert de kostenplaatsen (inkoop, verkoop, bank) |
| Standaard per relatie | Op de relatiepagina *Kostenplaats* (`Handelsrelatie.Kostenplaats`, `Relatie.Kostenplaats`): komt op elke regel van een inkoopfactuur van die leverancier (ook automatisch geboekt, `Inkoopverwerker`), van een verkoopfactuur aan die klant (bij het kiezen van de klant, op regels zonder kostenplaats) en van een ingelezen verkoopfactuur. Per regel aan te passen |
| Hash-keten | De kostenplaats telt mee in de hash, maar alleen als hij gevuld is (een zevende veld per regel), zodat de hash van bestaande boekingen niet verandert (`Journaalketen`, `KostenplaatsketenTests`). Alleen een andere kostenplaats is ook een wijziging (een nieuwe versie) |
| Overzicht | Per kostenplaats over de periode (op boekingsdatum): het aantal regels, de kosten (resultaatrekeningen met een debetsaldo), de opbrengsten (creditsaldo) en het resultaat. Klikken: alle regels op die kostenplaats met boeking, rekening, omschrijving en relatie, te zoeken en per rekening met subtotalen; een regel opent de boeking. Op de boeking staat de kostenplaats als kolom met een link naar het overzicht |
| Export | Het overzicht (kosten, opbrengsten, resultaat per kostenplaats) en per kostenplaats de regels per rekening met subtotalen, als Excel of PDF (`Kostenplaatsexport`, via `OverzichtDienst.TabelExcel`/`TabelPdf`) |
| Periodeverdeling | Een verdeelde inkoop- of verkoopfactuur: de factuurboeking op de verdeelrekening krijgt geen kostenplaats, de maandboekingen naar de kosten- of omzetrekening wel; anders stond alles dubbel op de kostenplaats. Bij inkoop bewaart `Verdelingsgegevens.Kostenplaatsen` de kostenplaats per regel voor het heropenen. Facturen die eerder zo geboekt zijn (met de kostenplaats ook op de verdeelregel), tellen in het overzicht en de regels zonder die regel (`KostenplaatsDienst.DubbeleVerdeelregels`) |
| Randgevallen | `KostenplaatsRandgevallenTests`: een creditnota op de kosten verlaagt de kosten (opbrengsten zijn de W&V-posten met een creditsaldo volgens RGS, zoals de netto-omzet; zonder RGS-code beslist het saldo); terugdraaien van een inkoopfactuur, crediteren, kopiëren, per maand en terugkerende facturen nemen de kostenplaats mee; memoriaal herhalen en herboeken vanaf de grootboekkaart ook; een verdeling met regels op verschillende kostenplaatsen verdeelt elke regel naar zijn eigen kostenplaats; bij een verdeelde factuur worden de kostenplaatsen nog steeds gecontroleerd (bestaat, niet afgesloten); een betaalde verdeelde inkoopfactuur kan achteraf een kostenplaats krijgen als de verdeling gelijk blijft; in een afgesloten periode verandert er niets. Verwijderen weigert ook als de kostenplaats nog bij een relatie, een verkoopconcept, een terugkerende factuur of een tussentijds bewaarde factuur of bankmutatie staat |
| Achteraf | Bij een geboekte inkoopfactuur via *Aanpassen*; ook als hij al (deels) betaald of verrekend is, zolang alleen de kostenplaatsen veranderen (`InkoopDienst.AlleenKostenplaatsen`: dezelfde datum, omschrijving, regels en openstaande post). Wat er openstaat blijft dan gelijk. Niet bij een verdeelde factuur of in een afgesloten periode |
| Uit | Geen kolom of keuze in memoriaal, inkoop, verkoop (ook ingelezen), bank en op de relatie; de standaard kostenplaats van een relatie wordt dan niet ingevuld, ook niet bij automatisch boeken (en evenmin als die kostenplaats is afgesloten) |
| Auditfile | Schrijven: `costID` op de regel (XAF 3.2, na `invRef`). Inlezen: `costID` wordt de kostenplaats van de regel, en elke gebruikte code een kostenplaats (naam = code) |
| Stresstest | `KostenplaatsStressTests`, alleen met `BOEKERHOUDEN_STRESS` (1 = 3.000 boekingen en 200 kostenplaatsen, of een aantal boekingen): memoriaalboekingen over 2025–2026 met 2–6 regels en willekeurige kostenplaatsen (ook zonder, en op de bankregel), een op de tien aangepast (andere kostenplaatsen en bedragen), een op de vijf kostenplaatsen afgesloten en de helft weer heropend, en vier gebruikers die tegelijk boeken. Alles tegen een eigen rekenmodel: per kostenplaats en jaar het aantal regels, de kosten en de opbrengsten; kostenplaatsen plus wat zonder kostenplaats staat sluit op het resultaat van de proefbalans; de regels van de drukste kostenplaats; de Excel-export; de hash-keten. Gemeten (november 2026, cloudcontainer): 3.000 boekingen (12.000 regels): overzicht 14–55 ms op PostgreSQL en SQLite; 15.000 boekingen (60.000 regels), 1.000 kostenplaatsen: overzicht ruim 300 ms, regels per kostenplaats 6–24 ms, keten 0,5 s. Gevonden en verbeterd: het overzicht telt nu in de database op per kostenplaats en rekening, in plaats van alle regels op te halen (op PostgreSQL bij 3.000 boekingen van ruim 1 s naar 55 ms) |
| Migraties | PostgreSQL en SQLite (`Kostenplaatsen`). Op SQLite haalt de Down-migratie de kolom met `ALTER TABLE … DROP COLUMN` weg, zodat de triggers die boekingen onwijzigbaar maken blijven staan |

### 3.14b Uitleg per pagina

Het vraagteken rechtsonder opent op elke pagina een klein paneel met de uitleg van die pagina: één zin waar hij voor is en
twee tot vijf korte punten hoe je er werkt, met onderaan een link naar het hoofdstuk in de documentatie (`/hulp`). De
teksten staan in `Paginahulp` (per pagina een sleutel uit het pad); het paneel is een `popover` zonder script, dus het
werkt ook op statische pagina's en in de Windows-app. Een test controleert dat elke route een uitleg heeft en dat die kort
blijft (een zin van hoogstens 120 tekens, punten van hoogstens 130).

De documentatie zelf (`/hulp`, `Hulp.razor`) staat op het witte vlak: links een vaste inhoudsopgave (blijft staan bij het
scrollen en geeft het hoofdstuk aan waar je bent), met erboven een zoekveld dat alleen de hoofdstukken laat staan waarin
het woord voorkomt en het woord oplicht; Escape wist het. Elk hoofdstuk is een `<section id>` in de volgorde van
`Hulpsectie.Hoofdstukken`. Het zoeken en de markering doet `wwwroot/hulp.js`, dat alleen `hidden`, `aria-current` en een
CSS-markering (`::highlight(hulp-zoek)`) zet en de tekst van Blazor niet aanraakt. Smal staat de inhoudsopgave boven de
tekst; op papier staat hij er niet bij. Controleer met `node scripts/ui/hulp.js`.

## 5. Roadmap in plakjes

| # | Plakje | Resultaat |
|---|---|---|
| A1 ✅ | **Grootboek en journaal** (domein): rekeningschema met RGS en functies, dagboeken, journaalpost met controles, grootboekkaart, proefbalans, balans en W&V per RGS-hoofdpost, saldibalans; btw-codes en het boeken van inkoop- en verkoopfacturen met openstaande posten | Kern van de boekhouding, volledig getest |
| A2 ✅ | **Bankbestanden** (domein): MT940 (gestructureerd en vrije tekst) en CAMT.053, met saldocontrole | Afschriften van alle gangbare banken inlezen |
| A3 ✅ | **Afletteren** (domein): kandidaten met zekerheid en reden (§3.8), verzamelbetalingen | Slimme aflettering, ook zonder factuurnummer |
| A4 ✅ | **Regels en leren** (domein): verwerkingsregels, leergeheugen (kiezen, voorstel, automatisch), advies voor factuur en bankmutatie | *KPN € 10–30 → telefoonkosten*, en zelf leren |
| A5 ✅ | **Herkenning** (domein): tekstanalyse van een factuur, UBL lezen, leverancier herkennen | Gegevens uit e-facturen en PDF-tekst |
| A6 ✅ | **Webapp I**: project `Boekerhouden.Administratie`, database, inloggen met tweestapsverificatie (app en passkeys), administraties met rechten, standaardrekeningschema (RGS), memoriaal, journaal met hash-keten, grootboekkaart, proefbalans, balans en W&V, gebruikers en leden, wijzigingslog | Werkende boekhouding in de browser |
| A7 ✅ | **Inkoop in de app**: uploaden, herkennen (UBL, PdfPig), Te verwerken, voorstel en automatisch boeken, regels beheren | Inkoopfacturen verwerken |
| A8 ✅ | **Bank in de app**: inlezen, afletteren (automatisch en met voorstellen), handmatig boeken, werklijsten met *factuur uploaden* | Bank bijna vanzelf bij |
| A9 ✅ | **Verkoop**: factuur maken, nummeren (20260001), btw-controle, PDF in een eigen lay-out (ontwerper), e-factuur (UBL), e-mail, debiteurenlijst, creditfactuur, periodeverdeling, terugkerende facturen, inlezen uit een ander pakket | Factureren |
| A10 | **Btw-aangifte en periodes**: aangifte per rubriek, afdrachtboeking; perioden afsluiten is gebouwd (§3.13) | Aangifte klaarzetten |
| A13 ✅ | **Vaste activa** (§3.14): activakaart, afschrijvingsplan, afschrijven per maand/kwartaal/jaar, desinvesteren (verkoop, inruil, sloop, ook een deel) met de boeking vooraf, activastaat met aansluiting | Afschrijvingen zonder spreadsheet |
| A11 ✅ | **Scans**: Tesseract voor scans en foto's (`TesseractOcr`, `OcrLezer`); in de Windows-app als Tesseract op de pc staat | Ook papieren bonnen |
| A12 | **Saldibalans naar het samenstelpakket** | Jaarrekening zonder export |
| gepland | **Regels splitsen per leverancier** (wens gebruiker, oktober 2026): de factuurregels uitlezen en per leverancier een vaste verdeling over rekeningen leren (energie: levering en netbeheer; telefoon: abonnement en toestel; groothandel: 9% en 21%), en die de volgende keer voorstellen | Ook gesplitste facturen vanzelf |
| ✅ | **Stapel splitsen** (§3.19; wens gebruiker, oktober 2026): een PDF met meerdere facturen (één per pagina of meer) bij het inlezen opdelen in losse documenten, per factuurnummer of leverancier, met een controle-overzicht voor het splitsen | Een stapel facturen in één keer uploaden |
| gepland | **Bijtelling auto eenmanszaak/vof** (wens gebruiker, november 2026, §3.2b): bijtelling per auto met privégebruik (percentage voor 60 maanden, elektrisch, youngtimer), maximaal de werkelijke autokosten, journaalpost privé aan autokosten bijtelling | Bijtelling zonder spreadsheet |
| gepland | **Vreemde valuta** (batch 2, scenario 8): factuur in USD e.d. op de koers van de factuurdatum, betaling op de werkelijke koers, het verschil naar koersverschillen; bankkosten apart | Buitenlandse leveranciers zonder handwerk |
| gepland | **Ontbrekende factuur** (batch 2, scenario 16 en 18): een betaling zonder factuur (huur, pinbon) markeren als *factuur ontbreekt*, tijdelijk op een tussenrekening, en de vaste last later automatisch | Vaste lasten en bonnetjes netjes opvolgen |
| later | Online voor ondernemers (AD2), facturen per e-mail, directe bankkoppeling (PSD2), herinneringen, terugkerende facturen, kas, AI-herkenning als extra motor, e-facturen verzenden (Peppol) | |

### 3.16 Tussentijds bewaren, alle grootboekkaarten en export zoals op het scherm

- **Bewaren** (`ConceptDienst`, tabel `Concepten`): naast *Boeken* bij een inkoopfactuur in Te verwerken en bij een
  bankmutatie. Het formulier (leverancier, nummer, datums, omschrijving, regels, periodeverdeling; bij de bank de
  regels met posten, rekeningen, btw en omschrijving) wordt bewaard per document of mutatie; wie het later opent (ook
  op een andere computer of een collega) krijgt het formulier zoals het was, met *bewaard 09-11 15:02* en *Opnieuw
  beginnen*. In de lijsten staat *bewaard*. Na het boeken verdwijnt het concept. Bewaren mag wie mag invoeren
  (gelogd: *Concept bewaard*).
- **Alle grootboekkaarten**: op de grootboekkaart de keuze *Alle rekeningen*: alle rekeningen met een saldo of
  mutaties in de periode onder elkaar, door te scrollen, elk met beginsaldo, mutaties en eindsaldo; zoeken werkt over
  alle kaarten; het rekeningnummer opent die ene kaart. Excel en PDF dan ook met alle kaarten
  (`GrootboekDienst.Kaarten`, `OverzichtExport.KaartenExcel`/`KaartenHtml`).
- **Kolommenbalans per maand of uitgebreid**: Excel en PDF zijn de tabel zoals op het scherm, met koppen, subtotalen en
  de kolommen per maand (`Exporttabel`, `OverzichtExport.TabelExcel`/`TabelHtml`); de gewone weergave en *vorig jaar*
  houden hun eigen export.
- **Heropenen na btw-plichtig uit**: een oude factuur of bankboeking met btw houdt bij heropenen zijn btw-kolommen; de
  kolom verdwijnt alleen als geen enkele regel btw heeft. Aanpassen (ook via de boeking) toont altijd wat er geboekt is.

### 3.18 Verkoopfacturen per maand

Op een verkoopfactuur (concept of definitief) maakt **Per maand…** in één keer een reeks concepten, één per maand:
*Eerste maand* (voorgesteld: de maand na de factuur) en *Aantal facturen* (standaard 12, hoogstens 24). Elk concept
heeft dezelfde klant, regels, prijzen en btw, de factuurdatum op dezelfde dag in zijn maand (of de laatste dag van
een kortere maand) en dezelfde betalingstermijn; de maand in de omschrijving, de regels en de tekst gaat mee (*Fee
januari 2026* → *Fee februari 2026*) en `#maand`, `#periode`, `#kwartaal` en `#jaar` worden ingevuld. Daarna staan ze
als concept in de lijst, na te kijken en met de vinkjes definitief te maken (`VerkoopDienst.MaakPerMaand`). Voor een
factuur die elke maand vanzelf moet komen blijft *Herhalen…* (terugkerende facturen) de weg.
Onder de keuzes (eerste maand, aantal) staat welke facturen er gemaakt worden: datum, vervaldatum, omschrijving en
bedrag, met het totaal (`VerkoopDienst.PerMaand`, dezelfde functie die ze maakt).

### 3.17 Memoriaalposten kopiëren

In de lijst *Geboekt in …* van het memoriaal zijn boekingen aan te vinken (ook alles tegelijk). De actiebalk eronder
heeft *Kopiëren naar* een maand (voorgesteld: de maand na de laatste gekozen boeking) en **Kopiëren**: elke gekozen
boeking wordt een nieuwe boeking in die maand, op dezelfde dag (of de laatste dag van een kortere maand), met een nieuw
boekstuk en dezelfde regels; de maand in de omschrijvingen gaat mee (*Lonen oktober 2026* → *Lonen november 2026*,
ook *okt* en *10-2026*, en het jaar over de jaargrens). Handig voor de loonjournaalpost en andere vaste posten
(`GrootboekDienst.KopieerNaarMaand`, domein `Grootboek/Journaalkopie`; elke kopie gaat door de gewone controles en het
wijzigingslog, net als één voor één boeken). Per regel staat bij aanwijzen ook *Kopiëren*: dan opent de kopie eerst in
het formulier, een maand later, om aan te passen (bijv. andere bedragen) voor het boeken.

- **Nieuw** (knop met menu in de kop van het memoriaal): *Nieuwe boeking*, *Deze boeking kopiëren* (als er een gekozen is),
  *Boeking kopiëren…* (een eerdere boeking kiezen, bijv. de loonjournaalpost van vorige maand) en *Loonjournaal
  inlezen…*.
- **Loonjournaal inlezen** (`LoonjournaalDienst`, `PdfLoonjournaal`, domein `Loon/`): het (cumulatieve) journaal uit
  het salarispakket als PDF (eerst de virusscan). Elk salarispakket ziet er anders uit; de lezer kijkt naar de teksten
  en bedragen en probeert meerdere opbouwen, en de lezing die op **saldo nihil** uitkomt (en bij de totaalregel past)
  wint: *twee kolommen* (links debet, rechts credit, elk *nummer naam* met de bedragen per kostenplaats eronder, per
  rekening opgeteld) of een *lijst* (één rekening per regel, debet of credit volgens de kolomkop boven het bedrag, een
  D/C erachter of het teken). De periode uit *periode vanaf/tot en met* of een maand met jaartal in de tekst. De totaalregel is de controle:
  niet in balans, of een opgeteld totaal dat afwijkt van wat er staat, geeft een opmerking en *Naar boeking* kan dan
  niet. Per rekening van het salarispakket een rekening van de administratie: wat de vorige keer is gekozen (onthouden
  per administratie, tabel `Loonkoppelingen`, gelogd), anders hetzelfde nummer als de naam erop lijkt (1500 in het
  salarispakket kan in het schema iets heel anders zijn), anders dezelfde of een gelijkende naam (één rekening met een
  betekenisvol woord gemeen, bijv. *Af te dragen loonheffing* → *Te betalen loonheffing*); de rest kiest de gebruiker (bijv. *Netto loon* naar de eigen rekening te betalen netto lonen). **Nieuwe
  looncomponent**: is er al eerder geïmporteerd en staat er een rekening in het journaal die nog nooit is gekoppeld
  (bijv. *Reiskostenvergoeding via verloning*), dan krijgt die geen automatische keuze maar *nieuw*, een melding
  bovenaan en een voorstel om aan te klikken; *Naar boeking* kan pas als de gebruiker een rekening heeft gekozen.
- **Stresstests** (november 2026): het lezen met honderden rekeningen over meerdere pagina's in beide opbouwen, bedragen
  tot honderden miljoenen, correcties met een min in beide kolommen (het vermelde kolomtotaal is inclusief die min),
  nul-bedragen, niet sluitend en geen journaal (`PdfLoonjournaalStressTests`); de btw met 20.000 boekingen per kwartaal,
  maand en jaar, extreme aanpassingen in de jaaropstelling, 100 auto's door de jaren; de vpb met 5.000 willekeurige
  resultaten van min tot plus een miljard (nooit negatief, nooit minder bij meer winst), de grenzen van KIA en gemengde
  kosten voor 2015-2035, tarief nul en verlies groter dan winst (`BtwVpbStressTests`); en in de app met de database
  (`BtwVpbLoonStressTests`, alleen met `BOEKERHOUDEN_STRESS`): 2.000 boekingen met btw-jaar, vastleggen, aanpassingen en
  fiscale positie, en twaalf loonjournaals met 210-320 rekeningen en elke maand nieuwe looncomponenten. Gevonden en
  opgelost: een correctie met een min in een kolom gaf ten onrechte "mogelijk niet goed gelezen", en een log van
  honderden nieuwe koppelingen tegelijk liet het onthouden mislukken (het wijzigingslog kort te lange tekst nu in).
- **Loonkoppelingen beheren** (*Instellingen → Loonjournaal*): per administratie de rekeningen uit het salarispakket
  (nummer en naam) met de rekening in de administratie; vooraf instellen (dan hoeft het niet bij het inlezen), wijzigen
  (meteen bewaard) en weghalen (bij het volgende journaal geldt die rekening dan weer als nieuw). Gelogd, alleen het
  kantoor. Een **periode**
  (maand; standaard die van *periode tot en met*, bij vier-wekenperioden december) en een omschrijving; *Naar boeking*
  zet de boeking in het formulier op de laatste dag van die maand, met de namen uit het salarispakket als omschrijving
  per regel. Daar kan nog een regel bij of af, en *Boeken* kan alleen in balans.

### 3.20 Foto's van bonnetjes

Een foto (JPEG of PNG) van een bonnetje of factuur gaat gewoon via *Inkoop* → *Facturen inlezen*; er is geen aparte
module. Vóór de tekstherkenning wordt de foto een **scan** (`Documenten/Fotoverbetering`, SkiaSharp):

- rechtop gezet volgens de camera (EXIF) en verkleind tot hoogstens 2600 pixels;
- in grijstinten, met de belichting per plek vlakgetrokken (schaduw en vergeeld papier worden wit) en het contrast
  verhoogd (inkt wordt zwart);
- grote donkere vormen (de ringen van een ordner, een vinger, de rand van de tafel) worden wit, vóór het contrast;
- **rechtgezet onder elke hoek**, ook op zijn kant of ondersteboven (een bon die plat op tafel is gefotografeerd: de
  telefoon weet dan niet wat boven is). De tekstzoeker van PaddleOCR meet op een klein voorbeeld van de foto waar de
  regels staan en onder welke hoek (`Tekstligging`, een halve seconde, tot op een graad); leest de motor daarna de
  regels op hun kop, dan gaat de foto een halve slag om en wordt hij nog eens gelezen. Zonder PaddleOCR meet de
  verbetering de hoek zelf, tot tien graden;
- **bijgesneden op de tekst**, met een ruime marge, als de bon maar een deel van de foto is (van veraf genomen); een
  kleine foto (een schermafbeelding, een app die foto's verkleint) wordt eerst vergroot, en bij kleine letters zoekt de
  motor op een grotere maat;
- een **smalle bon tussen andere dingen** (in een ordner, op een factuur die erachter uitsteekt) wordt uitgesneden:
  de strook met de meeste tekst is de bon; een kolom ernaast hoort erbij als de regels op dezelfde hoogte staan
  (de bedragen, ook als die kolom door een restje scheefstand als geheel iets hoger of lager staat) of als er alleen een korte vouw tussen ligt; een lange rand (de rand van een ander vel, de rug van de
  ordner) of tekst die door de regels heen loopt hoort er niet bij. Zonder rand ertussen hoort een blok met niets ernaast
  (de totalen of het adres rechts op een factuur) er wel bij. Een foto die al helemaal bon of pagina is, blijft heel, en
  een nette scan (wit papier tot aan alle randen) wordt nooit uitgesneden;
- bij lichte of dunne inkt (thermisch papier, een matrixprinter) blijft er een glijdende overgang naar het papier,
  zodat dunne streepjes niet wegvallen.

Die scan gaat door de tekstherkenning en wordt als PDF van één pagina bewaard (kleiner en beter leesbaar dan de
foto); de controle op dubbel inlezen gaat op de foto zelf. Een bon heeft geen factuurnummer: dan wordt het
**bonnummer** ("Bon 0048213", "Bonnr", "Ticket") genomen, en anders het transactienummer van de pinbetaling. Het
totaal en het btw-blokje (per tarief: exclusief, btw, inclusief) worden gelezen als bij een factuur; *Totaal afgerond*
(op vijf cent) is niet het totaal, ook niet als dat woord verkeerd is gelezen. De **omschrijving** is het eerste artikel,
met "e.a." als er meer zijn (`Bonregels`): zonder het aantal en het artikelnummer ervoor, bij een tankstation de
brandstof van de regel boven de prijs, bij een kledingwinkel de naam onder het artikelnummer. De bon wordt als
inkoopfactuur geboekt; de pinbetaling op het bankafschrift lettert hem af.

Ook een **gescande bon in een PDF** (bijv. zwart-wit van een kopieerapparaat) gaat vóór het lezen door dezelfde
verbetering, maar zonder draaien, zodat de woorden op hun plek op de pagina blijven; de PDF zelf blijft zoals hij is.
Bij een bon met leesfouten helpt de analyse zichzelf: een btw-rij die met het tarief begint telt ook zonder kop
("9,0% € 23,80 € 2,15"); kloppen exclusief + btw = totaal bij één tarief, dan volgt het tarief daaruit (ook als het
grootste bedrag verkeerd is gelezen); staat de naam alleen in het logo, dan komt hij uit het webadres (ook "www. "
met een spatie), aangevuld met wat er van het logo wel gelezen is ("Zoet Banketb" + domein → "Zoet Banketbakkerij").

**Tekstherkenning (13 november 2026)**: de motor is **PaddleOCR** (de PP-OCRv5-modellen voor Latijns schrift,
Apache-2.0, via het pakket RapidOcrNet en ONNX Runtime, in het eigen proces; `PaddleOcr`). Een neuraal netwerk zoekt
eerst de regels en leest ze dan als geheel; het leest foto's van kassabonnen veel beter dan Tesseract, ook letters
van een matrixprinter (losse stipjes), kreukels en een ordner eromheen. Het leest een **zachte versie** van de foto
(rechtgezet en uitgesneden als de scan, alleen de belichting vlak, zonder hard contrast;
`Fotoverbetering.VerbeterMetZacht`): de woorden staan zo op dezelfde plek als in de bewaarde scan. Woorden onder 60%
zekerheid vallen weg (een streepjescode die als tekst is gelezen). Ongeveer 3–4 seconden per bon, en 6 als hij
ondersteboven stond. Zonder de modellen
(of als ONNX Runtime niet start) is Tesseract de terugval. Op vier echte foto's van bonnen (supermarkt met matrixprinter,
kledingwinkel met kreukels, bonnen in een ordner) haalde Tesseract alleen bij één naam en datum; PaddleOCR leest bij
alle vier naam, datum en totaal, en de btw waar die op de bon staat. De analyse kreeg er een paar leesfouten bij:
"BTW Totaal" en "Totaal afgerond" zijn niet het totaal, een euroteken als C ("C7,45"), "T otaal", het %-teken als ",
".n1" voor .nl, een logo in stukken ("KRU ID" bij het domein kruid.nl wordt één woord), de naam direct boven het adres
(daarboven staat vaak onzin uit een logo of streepjescode) en een btw-regel met btw en totaal ("21% 1,29 7,45").

**Stresstest**: `python3 scripts/bonnen/maak-bonnen.py <map>` maakt 28 verzonnen telefoonfoto's (bouwmarkt, supermarkt,
bakkerij, tankstation, horeca, drogist, parkeren, kleding, een bon zonder btw; scheef tot 6 graden, wazig, schaduw, vervaagde
inkt, ruis; 9%, 21% en gemengd) en `BOEKERHOUDEN_BONNENMAP=<map> dotnet test tests/Boekerhouden.Documenten.Tests
--filter Bonnenstress` haalt ze door de hele keten en schrijft `verslag.txt` (per bon en per veld). Stand 11 november
2026: 24 van de 25 helemaal goed (naam, datum, totaal, btw per tarief, bonnummer); de bon met heel dunne, vervaagde
letters leest de tekstherkenning niet. Stand 13 november 2026: 25 van 25. `python3 scripts/bonnen/maak-ordnerbonnen.py
<map>` maakt 10 bonnen zoals ze in een ordner worden gefotografeerd (lichte thermische inkt, een factuur erachter, de
ringen erover, de rug ernaast); daarvan 7 helemaal goed, de andere missen de datum onder een ring of het bonnummer.
Een afgekapt label ("Bonnumm") telt ook. Wat de test opleverde:

- de tekstherkenning leest in **twee standen** (automatische indeling en één kolom) en neemt die met de meeste
  bedragen: bij de automatische indeling viel op een bon vaak de hele rechterkolom weg (`TesseractOcr.Kwaliteit`);
- het contrast schuift mee met **vervaagde inkt**; "BIW" wordt BTW; een spatie in een bedrag ("24, 39") gaat weg;
- btw-rijen met leesfouten: het tarief weggevallen, de grondslag verkeerd, alleen het btw-bedrag leesbaar, "BTW 9"
  zonder procentteken; het totaal ook achter *Pinnen*, *Pin betaald*, *Bedrag*;
- het nummer ook achter *Rekening* (horeca) en *Ticket*; een naam die op een adres lijkt maar boven het adres staat;
  een flard ("nnen") is geen naam.

**Moeilijke foto's (21 december 2026)**: `python3 scripts/bonnen/maak-moeilijk.py <map> <doelmap>` maakt van die bonnen
27 foto's zoals ze in het echt ook binnenkomen: op zijn kant, ondersteboven, 20 en 35 graden scheef, van ver, heel klein
en op volle grootte. De versie ervoor had er 9 helemaal goed, nu alle 27. In `maak-bonnen.py` kwamen drie bonnen van
een kledingwinkel bij (28 in totaal: verfrommeld papier, het artikelnummer bij de prijs, een afgerond totaal), en de test
telt ook de omschrijving: die was op 9 van de 65 bonnen goed, nu op 61 (de andere vier zijn ordnerbonnen met een letter
verkeerd). De analyse kreeg erbij: een huisnummer aan de straat vast ("Rijksweg33"), straat en plaats op één regel, een
bedrag zonder komma ("€ 47 48"), de tijd aan de datum vast en de voorste nul van een datum als letter. "Ruilen kan
binnen 14 dagen" is geen betaaltermijn.

Nog niet: HEIC-foto's van een iPhone (eerst als JPEG delen), een gescande PDF die ondersteboven staat, meerdere foto's
van één lange bon samenvoegen, en een eigen soort *bon* die direct tegen de pinbetaling of kas boekt.

### 3.19 Stapel splitsen (bulk inlezen)

Eén PDF met alle inkoop- of verkoopfacturen (bijv. een gescande map van een jaar) aanleveren en in losse facturen
knippen. Knop *Stapel splitsen* bij *Inkoop* en bij *Verkoop*; hoogstens 500 pagina's en 300 MB per stapel.

- **Voorstel** (`Herkenning/Stapelsplitser`): per overgang tussen twee pagina's tellen aanwijzingen op: paginanummering
  ("pagina 2 van 3"), een ander of hetzelfde factuurnummer, een andere afzender (alleen inkoop), een factuurkop
  bovenaan, een totaal op de vorige pagina, "vervolg" of "transport", een pagina zonder bedragen (voorwaarden). Hoog =
  knip, laag = geen knip, ertussen een keuze met *twijfel* (warme kleur; *n twijfel* in de kop springt naar de
  volgende). Een (bijna) lege pagina wordt weggelaten. Zonder tekst: elke pagina een eigen factuur, met twijfel.
- **Scherm** (`/a/{id}/stapel/{stapel}`, `Stapelvlak`, `wwwroot/stapel.js`): alle pagina's als miniatuur, facturen om
  en om getint, vóór elke pagina een knipplek (klik = knip zetten of weghalen), per pagina *Weglaten*. Een klik op een
  pagina toont hem groot ernaast zonder weg te gaan: pijltjes bladeren, **K** knipt vóór de pagina, **W** laat hem
  weg, Esc sluit; draaien alleen om te kijken. Elke wijziging wordt meteen bewaard; een open stapel staat bij
  inkoop of verkoop als *Stapel verder splitsen*.
- **Scans**: pagina's zonder tekst gaan op de achtergrond een voor een door de tekstherkenning (voortgang in de kop);
  daarna komt het voorstel opnieuw, maar knippen die de gebruiker al zette blijven staan. De gelezen tekst gaat mee
  naar de losse facturen, dus er wordt niet twee keer gelezen.
- **Splitsen** (`StapelDienst.Verwerk`, `PdfStapel.Splits`): elke factuur wordt een eigen PDF (pagina's ongewijzigd
  overgenomen) met de naam `<stapel> p. 14-16.pdf` en gaat door de gewone weg: `InkoopDienst.Lees` of
  `VerkoopimportDienst.Lees` (virusscan, herkenning, dubbel, automatisch boeken). Lukt een deel niet (bijv. de
  virusscanner valt weg), dan blijft de stapel open en gaat *Splitsen* de volgende keer verder met de rest. Een
  factuur mag hoogstens 50 pagina's hebben. De stapel zelf blijft bewaard (tabellen `Stapels`, `StapelInhouden`);
  dezelfde stapel nog een keer aanleveren wordt geweigerd. In het wijzigingslog: ingelezen, gesplitst (aantallen),
  weggegooid. Recht: invoeren; inzien mag kijken.
- Nog niet: pagina's blijvend draaien, pagina's verplaatsen (voor- en achterkanten die apart zijn gescand) en een
  voortgangsbalk tijdens het uploaden van een grote stapel.

### 3.15 Beginbalans uit de jaarrekening

Onder *Inrichting → Beginbalans* (alleen het kantoor) leest *Jaarrekening inlezen* de jaarrekening van vorig jaar als
PDF (met tekst; eerst de virusscan, hoogstens 20 MB):

- **Balans zoeken**: de laatste kop *Balans per 31 december 2024* met kort daarna *Activa* (de inhoudsopgave noemt de
  balans ook). Een regel met een naam en bedragen is een post, met het eerste bedrag (het boekjaar; de kolom van vorig
  jaar staat rechts); een regel met alleen bedragen is een subtotaal, een regel zonder bedragen een kop (de rubriek,
  bijv. *Langlopende schulden*), *Totaal* het totaal van een zijde. Bedragen als `1.234`, `-1.234`, `(1.234)` of `-`
  (domein `Beginbalans/Jaarrekeninglezer`, PDF: `Documenten.PdfJaarrekening`).
- **Rekening voorstellen** (`Balansrekeningkeuze`): eerst een balansrekening met dezelfde naam, dan op trefwoorden in
  de naam en daarna de rubriek naar een RGS-groep die in het schema voorkomt (rekening-courant → `BVorOvrRcb`,
  liquide middelen → de bankrekening, overlopende passiva → `BSchOpa`, …). Onder *Langlopende schulden* nooit een
  kortlopende rekening, ook niet als die net zo heet. Past niets (bijv. een deelneming zonder rekening), dan blijft de
  rekening leeg en kiest of maakt de gebruiker hem.
- **Controle**: de posten tellen op tot het totaal per zijde en activa = passiva; anders staat het erbij. Bovendien
  een melding als op de boekdatum al een beginbalans staat, en bij debiteuren of crediteuren (één bedrag, geen
  openstaande posten per factuur).
- **Boeken**: de boekdatum is de dag na de balansdatum (1 januari), te wijzigen. Elke regel is aan te passen (rekening,
  debet, credit), weg te halen of aan te vullen (*Nog een regel*, bijv. een afrondingsverschil). *Beginbalans boeken*
  kan pas als elke post een rekening heeft en debet en credit gelijk zijn; dan één memoriaalboeking *Beginbalans
  01-01-2025*, per rekening één regel, alleen balansrekeningen (`BeginbalansDienst`, wijzigingslog *Beginbalans
  geboekt* met het bestand). Getest met een verzonnen jaarrekening (`FictieveJaarrekening`); een echte draait mee met
  `BOEKERHOUDEN_JAARREKENING` (staat niet in git).
- **Handmatig invoeren**: zonder jaarrekening (bijv. een nieuwe onderneming of een balans op papier) zet *Handmatig
  invoeren* elke balansrekening klaar met lege debet en credit, boekdatum 1 januari van het eerste boekjaar. Alleen
  wat is ingevuld wordt geboekt; daarna net als hierboven (in balans, alleen balansrekeningen, één memoriaalboeking).

### Stand na A1–A7

De boekhoudkern staat in `src/Boekerhouden.Boekhouding`, met tests in `tests/Boekerhouden.Boekhouding.Tests` en
verzonnen voorbeeldbestanden in `tests/Fictief/administratie`:

| Onderdeel | Klassen |
|---|---|
| Grootboek | `Rekeningschema`, `Journaal` (boeken met controles, `Kaart`, `Proefbalans`), `Jaaroverzicht`, `Proefbalans.NaarSaldibalans` |
| Btw | `BtwCodes` (definities en standaard), `Btwsoorten` (koppeling met de aangifte), `Btwtarieven` en `Btwtabel` (percentages per datum), `BtwBerekening`, `Btwaangifte` |
| Facturen | `Factuurboeker` (factuur → journaalpost + openstaande post) |
| Bank | `Bankbestand` (herkent MT940 of CAMT.053), `Mt940Lezer`, `Camt053Lezer`, `Bankboeker` (afletteren, op rekening), `Bankverwerker` (afletteren en regels/leergeheugen samen: wat automatisch mag) |
| Afletteren | `Afletteraar` (kandidaten met zekerheid en reden), `Factuurnummers` |
| Regels | `Verwerkingsregel`, `Leergeheugen`, `Verwerkingsadviseur` |
| Herkenning | `Factuurtekst` (tekstanalyse), `UblFactuurLezer`, `Leverancierherkenning`, `Inkoopverwerker` (herkende factuur → voorstel met belemmeringen), `IFactuurHerkenner` |
| Documenten (`src/Boekerhouden.Documenten`) | `PdfTekst` (tekst uit een PDF met PdfPig, regels op hun plek, begrensd), `PdfFactuurHerkenner` (UBL-bijlage of tekst), `UblHerkenner`, `Factuurherkenning` (eerst de virusscan, dan de motoren op volgorde), `ClamAvScanner` |

Proberen op een eigen factuur (die blijft buiten git, bijv. in `testdata/`):

```bash
dotnet run --project src/Boekerhouden.Cli -- herken testdata/factuur.pdf --eigen-naam "Mijn Bedrijf B.V." --leer 4500 I21
```

Dat toont wat het pakket herkent, het inkoopvoorstel in een lege administratie, en daarna drie facturen van dezelfde
leverancier: kiezen, voorstel, automatisch, met de journaalpost.

#### De webapp (plakje A6)

```bash
dotnet run --project src/Boekerhouden.Administratie     # http://localhost:5090, eigen database boekerhouden_administratie
```

De eerste bezoeker maakt het eerste account (beheerder én kantoor) en stelt daarna eerst tweestapsverificatie in.
Daarna: *Nieuwe administratie* (krijgt het standaardrekeningschema en de dagboeken), boeken in het memoriaal, en de
overzichten.

| Onderdeel | Hoe |
|---|---|
| Toegang | `Toegang.Open(wie, administratie, recht)` is de enige weg naar de gegevens: lidmaatschap en recht worden gecontroleerd, en de `AdministratieDbContext` laat daarna alleen die administratie zien (query filter) en slaat alleen daarin op. Zonder lidmaatschap: "bestaat niet of geen toegang" |
| Boeken | `GrootboekDienst.Boek`: controles uit het domein, één boeking tegelijk per administratie (rij-lock), volgnummer en SHA-256-keten (`Journaalketen`); triggers in de database weigeren wijzigen en verwijderen van boekingen en het wijzigingslog |
| Overzichten | balans en W&V per RGS-hoofdpost (`RgsHoofdposten`, zonder werkboek), proefbalans, grootboekkaart, journaal met ketencontrole |
| Inloggen | wachtwoord en daarna de code uit de authenticator-app (of een herstelcode), of een passkey; voor de beheerder is tweestapsverificatie verplicht (`TweestapVerplicht`) |
| Schermen | `/` administraties met bovenaan de werklijst (te verwerken inkoop en bank, verkoopconcepten, vervallen debiteuren over alle administraties; klik = alleen die administraties) en per administratie de aantallen, bank ingelezen t/m en afgesloten t/m, op een wit vlak zoals in een administratie (`.startinhoud`; ook Nieuwe administratie en Beheer); de naam op één regel in de kolom die meegeeft (`rekt`, niet smaller dan `data-min`, dan schuift de tabel binnen het vlak), archiveren en verwijderen in het menu aan het eind van de regel; in een administratie links een zijbalk met bovenaan de administratiewisselaar (zoeken, naar een andere administratie op dezelfde pagina), dan **Overzicht** (`/a/{id}`) en de groepen **Verwerken** (`/inkoop`, `/verkoop`, `/bank`, `/memoriaal`), **Facturen** (`/facturen`), **Overzichten** (`/kolommenbalans`, `/grootboek`, `/journaal`, `/debiteuren` als *Openstaande posten*, `/btw`, `/vpb`, `/activa`, `/aansluitingen`) en **Inrichting** (`/relaties`, `/regels`, `/rekeningschema`, `/perioden`, `/instellingen`); elke soort staat er één keer in. Wat erbij hoort is een tabblad onder de titel (`Administratiemenu.Tabgroepen`, getekend door `AdministratieKader`): Inkoop *Te verwerken* / *Geboekt* (`/inkoopboek`), Verkoop idem (`/verkoopboek`), Facturen maken *Facturen* / *Terugkerend* / *Lay-out* (`/verkoop/terugkerend`, `/factuurlayout`), Openstaande posten *Debiteuren* / *Crediteuren* en Instellingen / *Beginbalans*; op een tabblad licht de regel van de groep op en is de titel die van de groep. Elke regel heeft een icoon (Phosphor); achter Inkoop, Verkoop, Bank en Facturen maken staat in grijs hoeveel er te verwerken is (`KantooroverzichtDienst.Aantallen`); Inrichting is inklapbaar en blijft open zolang de verbinding open is (`Zijbalkstand`). Op detailschermen staat boven de titel een broodkruimel naar de lijst waar je vandaan kwam (bijv. Inkoop › Geboekt). Het dashboard begint met *Te doen*: wat er te verwerken is en wat over de vervaldatum is, met een link erheen. Bij inkoop en verkoop is er één hoofdknop *Facturen inlezen* met in het menu ernaast *Stapel splitsen* (`Inleesknop`). De uitstraling (wit inhoudsvlak, kleuren, overgangen) staat in `wwwroot/vormgeving.css`. Om de gebruiker bij de hand te nemen: *Aan de slag* op het dashboard van een nieuwe administratie (gegevens, bankrekening, beginbalans, eerste afschrift, eerste factuur; vinkt zichzelf af, weg als alles gedaan is of vanaf 25 boekingen; `DashboardDienst.Startstappen`); *Periode afsluiten* als stappenplan op Perioden (bank bij, inkoop en verkoop verwerkt, afschrijvingen, aansluitingen, btw vastgelegd, dan afsluiten; `AfsluitDienst`); een lege werklijst wijst naar het volgende werk (`VolgendeTaak`, bijv. "Verder met 3 bankmutaties"); *overal slepen*: op een pagina zonder eigen sleepvlak een document loslaten, Sifer herkent afschrift, loonjournaal, verkoop- of inkoopfactuur en zet het in de juiste werklijst (`InleesDienst`, `Overalinlezen`; een PDF pas na de virusscan); en Zoeken (Ctrl+K) vindt ook acties (*Doen*: afschrift inlezen, nieuwe verkoopfactuur, btw-aangifte, periode afsluiten, auditfile, …), alleen wat de gebruiker mag. Balans en W&V (`/balans`) en de proefbalans (`/proefbalans`) staan niet in het menu (de kolommenbalans toont hetzelfde; de auditfile staat daar nu ook) en zijn via Zoeken te vinden; de zijbalk kan smal. In de kopbalk Zoeken (Ctrl+K): pagina's, relaties, rekeningen, boekingen (boekstuk, omschrijving, factuurnummer, bedrag), verkoopfacturen, vaste activa en administraties, alleen waar de gebruiker lid is; `/account/beveiliging`; beheer: `/beheer/gebruikers`, `/beheer/instellingen`, `/beheer/btw`, `/beheer/wijzigingslog`, `/beheer/reservekopieen` (Windows-app) |
| Kolommenbalans | `/a/{id}/kolommenbalans`: per rekening het saldo in de W&V (debet, credit) of op de balans (debet, credit), onderaan *Totaal*, *Resultaat* en *Totaal generaal*. Bovenin de periode (van, tot en met; ‹ › schuift een periode van dezelfde lengte, `Periode.Schuif`): alleen boekingen in die periode tellen, balansrekeningen met hun beginstand (`Journaal.Kolommenbalans(van, tot)`). Een regel aanklikken opent de grootboekkaart over dezelfde periode (per mutatie ook de btw-code en de btw uit dezelfde boeking, naar verhouding als meer regels die code hebben: `Kaartregel.BtwCode` en `Btw`; met de pijltjes naast de rekening (dezelfde als bij de periode) naar de vorige of volgende rekening met mutaties in de periode; terug naar de kolommenbalans met de pijl en de kruimel in de kop, geen eigen terugknop; kolommen breder of smaller slepen aan de rand van de kolomkop, bewaard in deze browser, dubbelklik zet ze terug: `kolommen.js`); een mutatie daar opent de boeking (`/a/{id}/boeking/{dagboek}/{boekstuk}`) met de factuur ernaast (`Factuurbeeld`, alleen bekijken; *Factuur* opent het verwerkscherm) |
| Datums | Overal dd-mm-jjjj (`DatumVeld`), los van de taal van de browser of Windows: typen mag kort (30-10, 301026, 30/10/26; `Weergave.LeesDatum`), de kalenderknop opent de kalender van de browser; een ongeldige datum blijft staan en wordt rustig gemarkeerd |
| Openstaande crediteuren | Overzichten → *Openstaande posten*, tabblad *Crediteuren* (een post opent de factuur of de boeking met een pijl linksboven terug naar de lijst op dezelfde peildatum) (`/a/{id}/crediteuren?peildatum=…`, `OpenpostenDienst.Crediteuren`): per leverancier (code en naam) de posten die op de peildatum openstonden, met boekdatum, vervaldatum, omschrijving, factuurnummer, factuurbedrag, betaald, openstaand en ouderdom in dagen, een totaal per leverancier en het totaal generaal; te beperken tot één leverancier. Wat op de peildatum openstond, volgt uit het journaal: de facturen tot en met de peildatum min de betalingen tot en met die datum (regels op crediteuren met dezelfde leverancier en hetzelfde factuurnummer); een verrekening met een creditnota heeft geen eigen datum en telt altijd mee. Een betaling of correctie die niet via afletteren liep (bijv. in een memoriaal op crediteuren, met leverancier en factuurnummer) telt ook mee en werkt bij het boeken de openstaande post bij, net als de bank (`GrootboekDienst.Boek`); te veel betaald staat negatief open. Andere regels op crediteuren (zonder of met een onbekend factuurnummer, een vooruitbetaling, een beginbalans zonder leverancier onder *Zonder leverancier*) staan los in de lijst, zodat het totaal sluit op het saldo crediteuren in het grootboek. Getest in `CrediteurenTests` (deelbetalingen per peildatum, te veel betaald, creditnota open en verrekend, verrekend en het restant in het memoriaal betaald, correcties die de schuld verhogen of verlagen, een verzamelbetaling voor meer leveranciers in een eigen memoriaal, een aangepaste memoriaalboeking, losse regels, facturen met meer tarieven, verlegd, binnen de EU, korting, eigen btw en periodeverdeling, de jaarovergang, hetzelfde nummer bij twee leveranciers, aangepaste en teruggedraaide facturen, 60 facturen; steeds sluitend op het grootboek) en `BankTests` (te veel betaald via de bank: te vorderen op de factuur). De PDF heeft de huisstijl van het pakket (lettertype, kleuren, kolomkoppen). Een post aanklikken opent de bron: de factuur met de boeking, of de boeking. *PDF* maakt een A4 (liggend) in dezelfde opmaak (`OpenpostenHtml`, `PdfDienst` met Edge/Chromium zonder venster, instellingen in sectie `Pdf`) en slaat die op via de browser (`download.js`, ook in de Windows-app) |
| Journaal zoeken | `/a/{id}/journaal`: boven de lijst een keuze voor het dagboek en een zoekveld (`Journaalzoeker`): elk woord moet in de post voorkomen (omschrijving, boekstuk, dagboek, en van de regels het rekeningnummer of de naam van de rekening, de omschrijving, btw-code, relatie en het factuurnummer); een bedrag vindt de post met dat totaal of een regel van dat bedrag. In de kop staat hoeveel boekingen er gevonden zijn; een regel openklappen toont de rekeningen met hun naam |
| Dagboeken | `/a/{id}/dagboeken` (Overzichten › Dagboeken): een tabblad per dagboek in de volgorde inkoop, verkoop, bank, kas, memoriaal (`Dagboekoverzicht`), met per tabblad de boekingen in de periode en het totaal. Inkoop en verkoop als factuur (factuurnummer, relatie, exclusief, btw, totaal; creditnota negatief, uit de regels op debiteuren of crediteuren en de btw-rekeningen), bank en kas het bedrag op de eigen rekening (af negatief), memoriaal het totaal van de boeking. Zoeken als in het journaal; klikken opent de boeking, het pijltje toont de regels |
| Nieuwe administratie | Klantnummer (van het kantoor, vooraan in de lijst en te zoeken), naam, rechtsvorm en rekeningschema (standaard OVPA); daarna opent meteen Instellingen. Instellingen: btw-plichtig met uitleg in de tooltip; bij *Betalingen aan de Belastingdienst* grijs de rekening die Sifer zelf kiest (`Belastingherkenning.Standaardrekening`), een gekozen rekening overschrijft die; bij *Facturen en bank vanzelf verwerken* leeg = de standaard van het kantoor |
| Instellingen | Tabbladen *Gegevens* (klantnummer, naam, KvK, adres; bankrekeningen: de IBAN's van de bankdagboeken staan er al, het veld is voor andere eigen rekeningen), *Btw en belastingen* (btw-nummer, btw-plichtig, betalingen aan de Belastingdienst), *Verwerken* (Inkoop en Bank elk met *Zoals het kantoor*; documentmap; kostenplaatsen; *Weergave*: de bank compact of als afschrift) en *Beginbalans*; elk tabblad met eigen Opslaan (`/instellingen/{btw\|verwerken}`). De fiscale indeling (niet/beperkt aftrekbaar, `FiscaleIndeling`) staat op Fiscale positie, de loonjournaal-koppelingen (`Loonkoppelingen`) bij het memoriaal onder *Nieuw* |
| Kolommenbalans: presentatie | Bovenin twee schakelaars (in het adres, dus te bewaren als link: `indeling=rgs`, `weergave=maand`). **Grootboek / Uitgebreid**: de rekeningen onder elkaar, of ingedeeld naar RGS (`Rekeningindeling`, op de hoofdpost waarmee de RGS-code begint, `RgsHoofdposten`): activa (vaste activa: immateriële en materiële; vlottende activa: voorraden, vorderingen, liquide middelen), passiva (eigen vermogen, lang- en kortlopende schulden) en de W&V (omzet, kostprijs, personeel, afschrijvingen, overige bedrijfskosten, financiële baten en lasten, belastingen), met een subtotaal onder elke groep, tussenkop en sectie; een rekening zonder (bekende) RGS-code staat onder *Niet ingedeeld*. De koppeling is de RGS-code van de rekening: op het rekeningschema een rekening aanklikken (recht Boekhouden, `GrootboekDienst.WijzigRekening`) om naam, btw-code en RGS-code te wijzigen; de indeling verschijnt er meteen naast. **Totaal / Per maand**: het totaal over de periode, of per rekening de beginstand, de mutaties per maand naast elkaar en het eind (`Journaal.Maandoverzicht`, hoogstens 24 maanden; onderaan het resultaat per maand). Een maandbedrag aanklikken opent de grootboekkaart van die rekening over die maand (bijv. kantoorbenodigdheden april 2026); daar is de periode weer te wijzigen. De overige bedrijfskosten staan per soort (RGS niveau 3: huisvestings-, exploitatie-, verkoop-, auto-, kantoor-, assurantie-, accountants- en algemene kosten) onder de tussenkop *Overige bedrijfskosten*. Per maand heten de kolommen *Beginbalans* en *Eindbalans*. Onder Beheer, Kantoorinstellingen, *Overzichten*: lettergrootte en afronden op hele euro's (1.200 in plaats van 1.200,45, zonder euroteken; `KantoorDienst.WijzigWeergave`); afgerond wordt per kolom met `Afronding.OpHeleEuros`, zodat subtotalen en totalen sluiten. Alle overzichtstabellen zijn compact (weinig ruimte per regel) |
| Kolommenbalans: vorig jaar | Bij **Totaal** het vinkje *vorig jaar* (in het adres `vergelijk=jaar`): per rekening het saldo van de periode en van dezelfde periode een jaar eerder (debet positief, credit met −) en het verschil in procenten (`Jaarvergelijking`): de groei van het bedrag, dus omzet van 1.000 naar 1.200 credit is +20%, kosten van 500 naar 400 −20%; leeg als vorig jaar 0 was of het saldo van kant wisselde. Werkt met Grootboek en Uitgebreid (subtotalen per groep, ook met procent); onderaan het resultaat van beide jaren. Bij een heel kalenderjaar heten de kolommen naar het jaar (2026, 2025), anders naar de periode. Niet bij Per maand. Excel en PDF volgen het scherm: met het vinkje aan "Kolommenbalans met vorig jaar" (`OverzichtExport.VergelijkingExcel` en `VergelijkingHtml`; in Excel het verschil als percentage om mee te rekenen) |
| Memoriaal | `/a/{id}/memoriaal` (recht Boekhouden): een tab per memoriaal; *+ Dagboek* voegt er een toe met code en naam, bijv. MLON *Memoriaal lonen* of MACC *Memoriaal accountant* (`GrootboekDienst.VoegMemoriaalToe`; elk memoriaal nummert zelf, `2026-0001`). Bovenaan het formulier voor een nieuwe boeking, daaronder de boekingen van dat memoriaal (datum, boekstuk, omschrijving, bedrag). Een boeking aanklikken zet hem meteen in het formulier om aan te passen; *Opslaan* maakt een nieuwe versie (zie *Boeking aanpassen*). Hetzelfde formulier (`BoekingBewerken`) staat op de boekingpagina. Een periodeverdeling van een factuur komt in het standaardmemoriaal (MEM) |
| Boeking aanpassen | Op de boeking *Aanpassen*: datum, omschrijving en regels (rekening, omschrijving, btw-code, debet, credit) wijzigen, regels erbij of eraf, dan *Opslaan*. Het is dezelfde boeking (zelfde dagboek en boekstuk) met een nieuwe **versie** (`GrootboekDienst.PasAan` en `NieuweVersie`, `Boekingscorrectie`): de nieuwe versie komt achteraan in de keten en verwijst naar de vorige (`Boeking.Versie`, `Boeking.Vervangt`). Alleen de laatste versie telt in journaal, grootboekkaart, proef- en kolommenbalans, inkoopboek en bank (`AdministratieDbContext.Geldend`, `GeldendeRegels`); de vorige versies blijven bewaard en de database weigert nog steeds elke wijziging of verwijdering van een boeking, zodat de ketencontrole blijft werken. Op de boeking staat "versie 2, aangepast door …"; *Eerdere versies* (schakelaar) toont ze. Regels op bank, debiteuren en crediteuren horen bij het afschrift of de openstaande posten en blijven gelijk, en dan ook de datum. In het memoriaal hangt een bankregel nergens aan: daar staan alleen regels op debiteuren of crediteuren met een relatie en factuurnummer vast (`Boekingscorrectie.IsVastInMemoriaal`), ook als de memoriaalpost zelf de openstaande post maakte. Een boeking bij een factuur (of de periodeverdeling ervan) pas je aan via de factuur: *Aanpassen* gaat daar meteen naartoe. Rechten als bij boeken (memoriaal: Boekhouden); in het log |
| Grootboekkaart: zoeken en herboeken | Boven de kaart een zoekveld: omschrijving, relatie, factuurnummer, boekstuk of bedrag (debet, credit of btw, ook zonder minteken); onderaan het aantal gevonden regels met hun debet en credit. Met recht Boekhouden een vinkje per regel (en *alles*): de gekozen regels in één keer **herboeken** naar een andere rekening (`GrootboekDienst.Herboek`): per boeking een nieuwe versie waarin alleen die regels een andere rekening krijgen (bedrag, btw-code, relatie en omschrijving blijven), in het log. Niet vanaf of naar bank, debiteuren, crediteuren of de btw-rekeningen: die horen bij het afschrift, de openstaande posten of de aangifte. Ook niet bij een teruggedraaide boeking of een tegenboeking (die moeten elkaar blijven opheffen) en bij een periodeverdeling (via de factuur); een gewone inkoopfactuur wel: de factuur toont daarna de nieuwe rekening |
| Excel en PDF | Op de grootboekkaart en de kolommenbalans de knoppen *Excel* en *PDF* (A4 liggend; `OverzichtDienst`, `OverzichtExport`): de kaart met beginsaldo, mutaties (met btw), lopend saldo en eindsaldo; de kolommenbalans met *Totaal*, *Resultaat* en *Totaal generaal*. Excel met echte getallen (om mee te rekenen), PDF met dezelfde stijl als de openstaande posten (`Exportstijl`) |
| Kopiëren en herhalen | Op een memoriaalboeking *Kopiëren* (ook in het memoriaal bij een gekozen boeking): een nieuwe boeking met dezelfde regels, een maand later, met een nieuw boekstuknummer. Bij een nieuwe boeking de schakelaar *elke maand t/m* (maand kiezen): de boeking plus elke maand een kopie op dezelfde dag (of de laatste dag van een kortere maand), elk met een eigen boekstuk (`GrootboekDienst.BoekPerMaand`, hoogstens 24), bijv. huur of afschrijving |
| Aansluitingen | `/a/{id}/aansluitingen` onder Rapportages (`AansluitingDienst`): elke bank op het eindsaldo van het laatste ingelezen afschrift (het grootboek tot en met die datum; met het aantal mutaties dat nog te verwerken is), crediteuren en debiteuren op de openstaande posten, de vaste activa (activa- en afschrijvingsrekeningen, §3.14), de vraagposten (horen 0 te zijn) en het saldo van voorbelasting en af te dragen btw. Een regel die niet sluit krijgt "sluit niet"; aanklikken opent de bank, de openstaande crediteuren of de grootboekkaart. Een bank sluit pas als ook de beginbalans geboekt is |
| Bankmutaties tegen het dagboek | Bij elke bank vergelijkt de aansluiting ook elke geboekte bankmutatie (t/m het laatste afschrift) met zijn boeking: staat die nog met hetzelfde bedrag op de bankrekening? Is de boeking (per ongeluk) verwijderd of vervallen, dan staat de mutatie onder de bank als *geboekte mutatie staat niet op de bank*, met datum, tegenpartij, bedrag en een link naar het boekstuk; met *opnieuw verwerken* gaat de mutatie terug naar Te verwerken bij de bank om opnieuw te boeken (`BankDienst.TerugNaarTeVerwerken`, alleen als de boeking niets meer op de bank boekt; in het log). Staat de boeking met een ander bedrag op de bank: *op de bank met een ander bedrag* (pas de boeking aan). Ter informatie ook de boekingen op de bank na het begin van het eerste afschrift die bij geen mutatie horen (bijv. een memoriaalboeking of tegenboeking): *boeking op de bank zonder mutatie*; de beginbalans valt daarbuiten. De bank sluit pas als er geen mutatie ontbreekt (`AansluitingDienst.Bankcontrole`, `Bankverschil`) |
| Sorteren en kolommen | In de lijsten (journaal, memoriaal, grootboekkaart, inkoop, bank, openstaande posten, relaties) een kolomkop aanklikken sorteert, nog eens klikken keert om (`Sortering`, `SorteerKop`). In alle overzichtstabellen zijn de kolommen breder of smaller te slepen aan de rand van de kop; bewaard per tabel in deze browser, dubbelklik zet ze terug (`kolommen.js`, `data-sleepbaar`) Eigen breedtes gelden zolang ze passen: is het venster smaller geworden, dan vult de tabel de ruimte en geeft de omschrijving (class `rekt`, anders de breedste kolom) toe, zodat de laatste kolom niet buiten beeld valt; hoogstens tot 80 px, of tot `data-min` op de kop (de naam op de startpagina: 200 px), daaronder schuift de tabel. Een tabel krijgt alleen een schuifbalk als hij zelf breder is dan zijn kader (de sleepgreep telt niet mee); dan schuift het kader (`.te-breed`), nooit de hele pagina. Een kolom wordt nooit smaller dan zijn inhoud: bedragen, datums, kolomkoppen en knoppen blijven heel (een bedrag wordt nooit afgekapt, ook niet in een cel die afkapt); tekst die afkapt (`text-truncate`) mag smaller. Dat geldt bij het slepen, bij het opbouwen (een vaste breedte die op een smal scherm te krap is, neemt ruimte van de bredere kolommen) en voor eerder bewaarde breedtes. Sleep je een kolom breder dan er ruimte is, dan geeft eerst de omschrijving toe tot wat die nodig heeft; pas daarna wordt de tabel breder dan zijn kader. De greep zit helemaal binnen de eigen kolomkop. Controle in de browser: `scripts/ui/kolombreedte.js` sleept op alle pagina's met versleepbare tabellen elke kolom smaller en breder, met verzonnen gegevens met bedragen tot boven het miljard en lange namen (als auditfile ingelezen), en meldt elke cel waar tekst uitsteekt en elke tabel die buiten zijn kader valt. De totalen onderaan de kolommenbalans blijven in beeld en zijn niet doorzichtig. Op de grootboekkaart en in het journaal blijft de kop staan bij het scrollen (`AdministratieKader KopVast`): titel en acties, daaronder de balk met zoeken (class `onderkop`), en de kolomkoppen daar weer onder; het menu links schuift op een laag venster in plaats van te krimpen |
| Verwerkingswijze | Per bankmutatie, inkoopdocument en verkoopfactuur hoe hij geboekt is (`Verwerkingswijze`: handmatig, autocodering = regel of geleerd, afgeletterd = vanzelf op een openstaande post, automatisch = een ingelezen verkoopfactuur van een bekende klant of een terugkerende factuur). Bank: met *Ook geboekt* een kolom *Verwerking* (met filter) en naast de schakelaar het deel dat vanzelf ging, over de mutaties die zichtbaar zijn (`Automatisering.Percentage`); inkoop- en verkoopboek: dezelfde kolom (sorteerbaar) en het percentage in de kenmerken. Aanpassen door de gebruiker maakt een inkoopfactuur handmatig, behalve als alleen de kostenplaats verandert; terugdraaien en *Opnieuw verwerken* maken hem weer onbekend. De migratie `Verwerkingswijze` vult wat al geboekt was zo goed als het nog na te gaan is; onbekend telt niet mee in het percentage |
| Uitstraling | Gedeeld in de huisstijl (`uitstraling.css`, na Bootstrap en de css van de app): lettertype van het systeem (Segoe UI Variable op Windows, het Apple-lettertype op de Mac; IBM Plex Sans lokaal meegeleverd als terugval, OFL), een eigen palet (inktblauw als hoofdkleur, roest als enige warme accent voor het actieve menu en "let op", een donkere kopbalk met merkteken), één reeks voor de hoeken (knoppen en velden 6 px, tegels en menu's 8, het witte vlak en vensters 10) en voor de diepte (`--bh-schaduw-knop`, `--bh-schaduw`, `--bh-schaduw-hoog`), kolomkoppen wit met alleen een lijn, een keuze uit twee als wit vlakje in een lichte bak, en het dashboard als tegels los op de ondergrond (`op-kaarten`), kolomkoppen en kopjes in gewone letters, dunne lijnen. Iconen uit één set (Phosphor regular, MIT; `iconen.svg`, component `Icoon`; een test controleert dat elk gebruikt icoon erin staat). Bewegingen kort en functioneel (`beweging.css` en `beweging.js`): een andere pagina staat er meteen, met de zijbalk en de titel zonder tussenbeeld (`AdministratieKader` toont ze van de vorige pagina via `Zijbalkstand` en laadt één keer per bezoek), het vlak achter het actieve menu-item en de streep onder het actieve tabblad schuiven mee, menu's, vensters en de selectiebalk komen zacht binnen en gaan zacht weg, een andere weergave (thema, dichtheid, smalle zijbalk) vloeit over, een verwerkte bankmutatie licht op en schuift weg waarna de regels eronder aansluiten en de volgende klaarstaat, de grafieken bouwen zich één keer op bij het eerste dashboard, het sorteerpijltje draait, knoppen geven een kleine indruk en tonen een draaiend bolletje zolang ze bezig zijn, laadschetsen in plaats van "Laden…" en lege lijsten met een klein icoon. Met "minder beweging" in het besturingssysteem vallen de animaties weg. Boekhoudkundig: bedragen met een gewoon minteken (`Weergave.Bedrag`, -199,65; geen lang minteken), rekeningnummers als gewone grijze cijfers, een lijn boven de totalen en het eindtotaal dubbel onderstreept, een haarlijn tussen bedragkolommen; lijsten als strook zonder kaart, kleine hoeken. Elke pagina kan onder de titel kenmerken tonen (`Kenmerken`), als losse gegevens met een dunne scheidslijn: bij de bank per rekening het IBAN, het laatste afschrift, het saldo en wat te verwerken is (`BankDienst.Stand`; als afschrift staan IBAN en saldo op de rekeningkaart en alleen het aantal in de kop), bij de grootboekkaart periode, begin, aantal mutaties en eind, bij de inkoop het aantal te verwerken en het oudste. Inlezen bij bank en inkoop met een knop in de kop; slepen kan op de hele pagina (`Sleepvlak Pagina`, er verschijnt een rand "Loslaten om in te lezen"). Iconen alleen op knoppen zonder tekst; het menu alleen tekst. Kopbalk (donker) met merkteken en woordmerk "Boekerhouden administratie" en rechts de naam van de gebruiker; onderaan een statusbalk met administratie, rechtsvorm, gebruiker, rol en datum. Vinkjes in plaats van schuifschakelaars; invoer in regeltabellen (bank, memoriaal, factuur) als lichte velden met alleen een onderlijn. Tijdstippen als "vandaag 18:32" of "gisteren 09:05" (`Weergave.Moment`, de volledige datum in de tooltip); bevestigingen met wat er gebeurde, bijv. "MEM 2026-0002 geboekt · € 250,00 · 4300 Kantoorbenodigdheden, 1100 Bank" |
| Teksten en signalen | Knoppen, links en vinkjes beginnen met een hoofdletter; geen pijltjes of andere tekens in knoppen ("PDF omzetten", niet "PDF → MT940"). Meldingen kort (wat er is, niet waarom; de rest in de tooltip of de hulp). "Let op" in één vorm: de warme accentkleur, als label met een lichte achtergrond. Een bevestiging na een handeling (boeken of verwijderen van een selectie) verschijnt klein linksonder en verdwijnt vanzelf (`.melding-kort`). Cijfers even breed alleen bij bedragen; datums en nummers in gewone cijfers. Voorbeeldtekst in een veld past in het veld (*uur, stuk* bij Eenheid); een lange standaard, zoals de omschrijving van de factuur in een inkoopregel, eindigt op puntjes met de hele tekst in de tooltip |
| Grafieken | Als SVG zonder script, zo breed getekend als de tegel (`Grafiek(…, breed)`), zodat lijnen en staafjes overal even fijn zijn; de tekst op de as is altijd 11 pixels op het scherm. Bij het aanwijzen van een maand staan de bedragen in een kaartje ernaast (`.grafiektip`), een klik gaat naar de kolommenbalans van die maand. Kleuren `--grafiek-1` t/m `-3`, voor licht en donker apart gekozen en gecontroleerd op kleurenblindheid en contrast |
| Menu's | Een open menu (Nieuw, Downloaden, de gebruiker, Weergave) sluit bij een klik ernaast en met Escape (dan staat de focus weer op de knop), voor alle menu's samen in `toetsen.js`; een nieuw knopmenu heeft daarvoor alleen `aria-expanded` op zijn knop nodig |
| Maatvoering | Afstanden alleen uit de reeks 4, 8, 12, 16, 24, 32 px (`--r1` t/m `--r6`); onder de paginakop 24 px, onder tabbladen of de werkbalk 12 px. Eén linkerlijn: in een lijst zonder kaart begint de eerste kolom gelijk met de titel en eindigt de laatste kolom gelijk met de knoppen rechts. Knoppen en velden in werkbalken en in de paginakop even hoog (30 px), vinkjes op dezelfde lijn; de regels voor de kop vinden die in een administratie als de regel direct na de afdrukkop (`.afdrukkop + .d-flex` in `uitstraling.css`). Het inkoop- en verkoopboek hebben één werkbalk: zoeken en filters links, *Alle jaren* en de periode rechts. Een lege werklijst toont een rustig blok in het midden met de actie die erbij hoort (`.leeg-blok`). Kopjes in panelen in één stijl (klein, halfvet, grijs). Een label achter een regel (bijv. *dubbel?*) staat direct rechts van de tekst en blijft zichtbaar als de tekst wordt ingekort (`.regeltekst`) |
| Gewicht | Geen vetgedrukte tekst of getallen in het administratiepakket, ook niet bij totalen (die herken je aan de lijn erboven en de dubbele lijn onder het eindtotaal). Alleen de paginatitel en de naam bovenin een verwerkpaneel zijn licht vet (500). De factuur zelf (voorbeeld en ontwerper) houdt de opmaak van zijn lay-out; de jaarrekening-app is niet veranderd (`administratie.css`, regel onderaan) |
| Rust op elke pagina | Formulieren om iets toe te voegen staan achter een knop en gaan pas open als je erop klikt (`Uitklapformulier`: *Nieuwe rekening*, *Nieuwe relatie*, *Nieuwe regel*, *Nieuw tarief*, *Nieuwe btw-code*, *Nieuwe gebruiker*, *Nieuw lidmaatschap*; rechtsonder *Sluiten*). Bij Relaties, Rekeningschema en Regels staat de knop rechtsboven in de kop, zoals *Nieuwe factuur* (`ZonderKnop`, de pagina opent het formulier met `Openen()`); een lege lijst heeft dezelfde knop in de lege staat, zolang het formulier dicht is (`Gewijzigd`, `Opengeklapt`). Een hoofdknop met meer manieren staat als één knop met een pijltje ernaast (`.splitsknop`): *Facturen inlezen* (stapel splitsen) bij inkoop en verkoop, *Afschrift inlezen* (PDF omzetten) bij de bank; `scripts/ui/kopknoppen.js` controleert de kop in de browser. Links in lijsten (rekeningnummers, namen, boekstukken) staan in de kleur van de tekst en worden pas bij aanwijzen blauw en onderstreept. Het wijzigingslog toont één regel per wijziging met onderwerp en details in de tooltip. Lange formulieren (instellingen van een administratie) hebben kopjes (*Gegevens*, *Verwerken*). Geen losse tekens als + of een pijl in knoppen en labels. Met `ALLE=1` maakt `scripts/ui/schermafbeeldingen.js` van elke pagina een schermafbeelding (`alle-<pagina>.png`) |
| Terug en slepen | Doorklikken geeft de weg terug mee (`Terugweg.MetTerug`, `?terug=`): van de kolommenbalans naar de grootboekkaart naar de boeking (en de factuur), en vanaf het inkoop- en verkoopboek, de aansluitingen, de btw-rondrekening, een vast actief en een verkoopfactuur; de pijl linksboven gaat terug naar hetzelfde scherm met dezelfde rekening en periode. Bestanden inlezen kan op elke pagina die ze leest door ze op de pagina te slepen (`Sleepvlak Pagina`): inkoop, verkoop, bank, het loonjournaal (memoriaal), de beginbalans (jaarrekening), de staat vaste activa (ook op het overzicht vaste activa: dan opent de pagina om de staat over te nemen, `Bestandoverdracht`) en een auditfile bij een nieuwe administratie. De zijbalk loopt tot de statusbalk zonder dat de pagina daardoor langer wordt dan het venster. |
| Toetsenbord | In de bankmutaties en elke klikbare lijst (inkoop, verkoop, journaal, relaties): pijltje omhoog of omlaag naar de vorige of volgende regel, Enter opent de regel, spatie zet het vinkje aan of uit (`wwwroot/toetsen.js`, ook in de Windows-app). De toetsen staan hier in de documentatie, niet op het scherm |
| Bank: lijst en selectie | Zonder gekozen mutatie gebruikt de lijst de volle breedte; bij het openen komt het paneel rechts en krimpt alleen de kolom met tegenpartij en omschrijving (compact: `kolommen.js`, een kolom met class `rekt` vult de rest, kolommen met `data-breedte` / `SorteerKop Breedte` houden hun breedte; als afschrift: vaste kolommen voor vinkje, rondje en bedrag, naam en omschrijving worden afgekapt met de rest in de tooltip). De selectiebalk (aantal, totaal, rekening, btw, Boeken, Verwijderen, Selectie wissen) staat onder de lijst en blijft onderaan in beeld (`.actiebalk`) |
| Bank als afschrift | Standaard staan de mutaties zoals het afschrift bij internetbankieren (`BankPagina`, tak `Afschrift`): de rekening als kaart (naam, IBAN, aansluiting, saldo groot rechts; de kop toont dan alleen wat er te verwerken is), één zoekveld met filters voor datum, bedrag en verwerking, per dag een kop, per mutatie een rondje met initialen (vaste tint per naam), naam en omschrijving onder elkaar en het bedrag met + (groen) of − (`Afschriftweergave`); geboekt: onder het bedrag hoe, *Terugdraaien* bij aanwijzen. Geen kolommen om op te sorteren: nieuwste eerst. Pijltjes slaan de dagkoppen over (`data-toetsrij`). De oude tabel is de **compacte weergave**: Instellingen › Verwerken › Weergave, per administratie (`Administratie.CompacteBank`, `AdministratieKop.CompacteBank`, gelogd als "bank compact" of "bank als afschrift"). `scripts/ui/bankweergave.js` controleert beide in de browser |
| Werkjaar | Een pagina met een jaar- of periodekeuze (balans, perioden, proefbalans, kolommenbalans, grootboekkaart, journaal, dagboeken, btw, rondrekening, fiscale positie, activa, kostenplaatsen) opent zonder jaar in de link op het jaar met de laatste boekingen: dit jaar zodra daar iets in staat, anders het laatste eerdere jaar met boekingen; latere jaren tellen niet mee (`Periode.Werkjaar`, `GrootboekDienst.Jaren`). Een jaar of periode in de link gaat voor |
| Bank: rustig | Na het inlezen één regel per bestand (wat er nieuw is, al ingelezen en mogelijk dubbel); meldingen zoals een overlap of een afschrift dat niet aansluit staan als korte warme tekst met de volledige melding in de tooltip. Het aantal mogelijk dubbele mutaties staat in de werkbalk ("3 mogelijk dubbel"; klikken vinkt ze aan). Filters als lichte velden zonder kader (alleen een lijn bij aanwijzen of typen), vinkjes pas zichtbaar bij aanwijzen of zodra er iets gekozen is, de datum in grijs, labels als *dubbel?* alleen in de warme kleur zonder vlak. De aansluiting op het afschrift (onder de kop, of als afschrift op de rekeningkaart) is een status met bolletje: *sluit aan*, *wacht op verwerken*, het verschil (naar Aansluitingen) of *geen afschrift*, en zo nodig *beginbalans wijkt af*; de bedragen in de tooltip. In de balk voor gekozen mutaties heeft het rekeningveld een label |

#### Inkoop (plakje A7)

| Onderdeel | Hoe |
|---|---|
| Inlezen | `/a/{id}/inkoop`: PDF's en UBL-bestanden op het sleepvlak slepen of aanklikken (`Sleepvlak`, ook bij de bank; tot 250 tegelijk). De pagina is alleen voor uploaden en de werkvoorraad: *Te verwerken* links, het sleepvlak rechts; na het inlezen staan alleen problemen (quarantaine, niet gelukt) onder het sleepvlak; geboekte facturen staan op het tabblad **Inkoop → Geboekt** (`/a/{id}/inkoopboek`): zoeken op tekst (leverancier, factuurnummer, boekstuk, omschrijving; alle woorden), leverancier, bedrag inclusief btw van–tot (een creditnota zonder minteken) en *alleen open*, over een periode of *alle jaren* (`Inkoopboekfilter`); een regel opent de factuur met de boeking; een kolomkop aanklikken sorteert (tekst A–Z, bedragen hoog–laag, nog eens klikken keert om). Eerst de virusscan (ClamAV via `Virusscan:Adres`; zonder scanner buiten Development *fail closed*), dan herkennen; een besmet bestand gaat in quarantaine. Het bestand wordt op SHA-256 bewaard; hetzelfde bestand nog eens inlezen geeft een melding |
| Herkenning | `Factuurtekst` zoekt de leverancier per kolom (een regel met grote tussenruimte, of met "·" of "|" zoals in een voettekst). De eigen naam van de administratie (de klant op de factuur, ook met "Klant:", "Bill to:", "t.a.v." of in een andere schrijfwijze), het klantblok en adresregels tellen niet; eerst een naam met rechtsvorm bovenaan, anders in de rest van de factuur (een leverancier die alleen in de voettekst staat), anders de eerste naam bovenaan. Eigen IBAN's en btw-nummers worden overgeslagen. Btw-nummers uit de EU na "VAT", "BTW", "TVA", "USt-IdNr." e.d.; Engelse datums ("May 1, 2026"). Een btw-tabel ("Btw-percentage · Grondslag · Btw" met regels als "21% 1.035,00 217,35") wordt gelezen. Staat er "vrijgesteld van btw", "kleineondernemersregeling" of "VAT exempt" en geen btw, dan is het 0% (I0) over het hele bedrag, in plaats van 21% eruit te rekenen. Zonder kopregel "Omschrijving" is de omschrijving de eerste regel met een bedrag na nummer en datum. Labels naast elkaar met de waarden eronder (nummer, datums, totalen), een nummer in groepjes ("9014 2281 7755") en hele euro's ("€ 350,-") worden gelezen, net als Duitse, Franse en Engelse labels. Een creditfactuur zonder mintekens is toch negatief; het nummer van een G-rekening is nooit het IBAN van de leverancier (het IBAN is dan de gewone rekening); bij een automatische incasso is de vervaldatum de dag van afschrijven; op een jaarnota is het totaal wat er na de voorschotten overblijft, met de btw daarvan. De omschrijving komt uit de kolom met de omschrijving, ook als daar een artikelnummer of datum voor staat. "Btw verlegd", "reverse charge", artikel 196 e.d. (of in een e-factuur btw-categorie AE of K) maakt de factuur *verlegd*: de btw-code wordt IVL (Nederland), IEU (EU) of IEX (buiten de EU), naar het land van het btw-nummer of anders van het IBAN (`Inkoopverwerker.VerlegdeCode`); het formulier rekent dan geen btw-bedrag (dat berekent het pakket bij het boeken) |
| Stresstest | `InkoopStressTests`, alleen met `BOEKERHOUDEN_STRESS=1` (30 facturen per leverancier) of een aantal, bijv. `BOEKERHOUDEN_STRESS=100`: tien leveranciers in bulk inlezen, per leverancier twee zelf boeken, de rest met *Opnieuw herkennen*, de overzichten en de keten; en vier gebruikers die tegelijk inlezen en automatisch boeken. Gemeten (oktober 2026, cloudcontainer): 1000 facturen inlezen ca. 19 ms per stuk (p95 37 ms), opnieuw herkennen 980 facturen in 40 s, proefbalans, kolommenbalans, grootboekkaart en ketencontrole met 1000 boekingen elk onder 0,1 s; tegelijk inlezen zonder fouten en met een kloppende keten. In de browser: 150 PDF's in één keer uploaden in 5 s, het verwerkscherm met 150 in de werkvoorraad opent in 0,9 s, boeken met Ctrl+Enter en door naar de volgende 0,5–1 s; geheugen van de server 236 → 309 MB. *Te verwerken* toont altijd alle documenten (van de rest de laatste 100; alles staat in het inkoopboek); *Opnieuw herkennen* toont de stand ("Bezig: 120 van 980") |
| Stresstest administraties | `AdministratiesStressTests`, alleen met `BOEKERHOUDEN_STRESS_ADMINISTRATIES=<aantal>` (en `BOEKERHOUDEN_STRESS_JAREN`, standaard 5): per administratie per maand 25 inkoopfacturen met openstaande post, een bankafschrift met betalingen, 25 ontvangsten en memoriaal; daarna de schermen van de eerste, middelste en laatste administratie. Gemeten (oktober 2026, cloudcontainer, PostgreSQL): 300 administraties × 5 jaar = 1,38 miljoen boekingen, 1,7 GB; lijst en zoeken in de administraties 58 en 12 ms; per administratie proefbalans, balans en W&V, kolommenbalans, grootboekkaart en journaal van een jaar 30–100 ms, ketencontrole 160–250 ms, inkoopboek en bankmutaties onder 25 ms, nieuwe factuur inlezen 30 ms. Proefbalans, kolommenbalans en grootboekkaart laden alleen de boekingen van de periode; wat daarvoor ligt telt de database op tot een beginstand (vroeger alle jaren: 150 ms en groeiend). Het journaal toont standaard het laatste boekjaar. Op SQLite (de Windows-app, `BOEKERHOUDEN_TEST_SQLITE=1`, november 2026): 200 administraties × 5 jaar = 919.000 boekingen in één bestand van 1,3 GB, gevuld in 7 minuten; lijst en zoeken 31 en 16 ms; per administratie proefbalans, balans en W&V, kolommenbalans en grootboekkaart 90–130 ms, journaal 40 ms, ketencontrole 190–230 ms, inkoopboek, bank en openstaande posten onder 25 ms, nieuwe factuur inlezen 25 ms (de eerste keer na het starten ruim 1 s) |
| Reeks | Getest met vijf PDF's van één leverancier (`InkoopReeksTests`): met de standaarddrempel (3) gaan de vierde en vijfde vanzelf, met drempel 2 na twee keer zelf boeken de andere drie (ook met *Opnieuw herkennen* na een bulkupload); een veel hoger bedrag, een ander IBAN of een ander adres komt ter controle terug. Na een goedgekeurd hoger bedrag loopt de telling door, na een ander IBAN of adres begint hij opnieuw. Een opnieuw gescande factuur (zelfde nummer) is dubbel |
| Voorstel | `InkoopDienst` maakt het voorstel met `Inkoopverwerker`: regel > geleerd > relatie, met de signalen (afwijkend IBAN, afwijkend bedrag, dubbel, onbekende leverancier, boven de limiet). Dubbel is hetzelfde factuurnummer, of dezelfde datum en hetzelfde bedrag; de tweede controle meldt hetzelfde bedrag binnen zes dagen met een ander nummer (een herinnering of kopie?). Staat er HERINNERING of AANMANING op (of "nog niet voldaan"), dan heet het *Herinnering van factuur … die is al geboekt (en betaald). Niet nog eens boeken.* Een factuur in vreemde valuta (USD e.d. bij het totaal, of `DocumentCurrencyCode` in UBL) gaat nooit automatisch: *vul de bedragen in euro's in (koers van de factuurdatum)*. De herkenning leest ook "Nummer:" als factuurnummer en "Betaalkenmerk" als betalingskenmerk; een kolomkop als "BTW  Bedrag excl." is geen btw-nummer. Een maand- of weekfactuur valt daarbuiten. Zonder signaal en met een automatisch advies boekt het pakket zelf (`AutomatischGeboekt` in het log) |
| Openstaande posten extern | Knop *Openstaande posten ⧉* bij het bankboek: de openstaande posten (crediteuren en debiteuren) in een eigen venster, bijv. op een tweede beeldscherm, net als de factuurviewer: zoeken op leverancier, factuurnummer of bedrag, crediteuren of debiteuren, en *Verversen* om bij te werken na het afletteren (`OpenpostenExtern`; in de webapp een pop-up `/a/{id}/bank/openstaand` zonder kopbalk, in de Windows-app een tweede venster via `IDocumentvenster.OpenOpenposten`, één tegelijk) |
| Opnieuw herkennen | Knop bij *Te verwerken* (`InkoopDienst.VerwerkOpnieuw`): het pakket gaat opnieuw door alle facturen in Te verwerken, met wat het nu weet (nieuwe relaties, regels, wat er intussen geleerd is, het zoektemplate). Wat nu automatisch kan, wordt geboekt, de oudste eerst; bij de rest komt de actuele reden. Zo gaan na een bulkupload en een paar keer zelf boeken de andere facturen van die leverancier vanzelf |
| Werkvoorraad en periode | `/a/{id}/inkoop`: onder de titel, zoals bij Verkoop, het aantal te verwerken, de geboekte facturen in de periode en wanneer de oudste is ingelezen. In de kop *Alle jaren* (standaard aan, zodat geen factuur uit de werkvoorraad buiten beeld valt) en, als die uit staat, de periodekeuze zoals op *Geboekt*: standaard het jaar van de laatste inkoopfactuur, in de link (`?van=&tot=`); een document valt op zijn factuurdatum in de periode, of anders op de dag van inlezen (`DocumentRegel.InPeriode`) |
| Te verwerken | `/a/{id}/inkoop/{document}`: het formulier links en de factuur rechts in de viewer; de scheiding ertussen is te verslepen (breedte onthouden, dubbelklik = standaard), de hoogte met de hoek rechtsonder, en in- en uitzoomen met − en +. Verder de gegevens, rekening en btw-code per regel kiezen, nieuwe leverancier bevestigen, live bedragcontrole; elke keuze gaat in het leergeheugen |
| Werkvoorraad | Links van het formulier de facturen in *Te verwerken* (aan of uit bij Weergave); boven het scherm "2 van 12" met vorige en volgende, en *Opnieuw herkennen*: hetzelfde als *Opnieuw herkennen*, maar vanaf het verwerkscherm; daarna blijft de factuur open als hij nog te verwerken is, anders opent de eerste die over is. Na het boeken opent de factuur die nu op dezelfde plaats staat, met een korte melding wat er geboekt is. De pagina blijft staan, dus gegevens en viewer worden opnieuw geladen; staat de factuur in een eigen venster, dan toont dat venster het nieuwe document |
| Sneltoetsen | Ctrl+Enter = boeken, Alt+↑/↓ = vorige of volgende factuur, Alt+1…5 = naar factuurnummer, factuurdatum, omschrijving, rekening of bedrag (`wwwroot/sneltoetsen.js`). Staat alleen het totaal op de factuur, dan rekent het pakket het bedrag exclusief btw terug met het tarief |
| Rekening kiezen | Op nummer of naam (`Rekeningzoeker`, zonder hoofdletters of accenten): "tele" vindt *Telefoon en internet*. De rekeningen die bij deze leverancier het vaakst gebruikt zijn (uit de laatste facturen, `InkoopDienst.Historie`), staan bovenaan; pijltjes en Enter kiezen, Tab neemt de bovenste (of gemarkeerde) treffer over en gaat door naar het volgende veld ("pensio" + Tab = *Pensioenpremies*), en bij het verlaten van het veld wordt de enige passende rekening gekozen (`RekeningKeuze`, ook bij de bank en bij het aanpassen van een boeking). De naam van de gekozen rekening staat achter het nummer; een klik ergens in het vak (ook op de naam) zet het nummer geselecteerd klaar, zodat typen de rekening meteen vervangt (`rekeningkeuze.js`). F2, *Alle rekeningen…* onder de lijst of ⋯ (bij aanwijzen) opent een venster met alle rekeningen (`RekeningVenster`: zoeken, pijltjes en Enter); met het recht Boekhouden kan daar een rekening bij, met nummer, omschrijving, btw-code (of variabel), RGS-code en soort, die meteen gekozen is. Hoort er bij een rekening een btw-code, dan komt die bij het kiezen mee (ook op het rekeningschema in te stellen) |
| Oplichten | Klik een veld aan en de plek waar die waarde op de factuur staat, licht op in de viewer (ook in het eigen venster): `PdfTekst.Zoek` zoekt de waarde als één of enkele opeenvolgende woorden op een regel, in de vormen waarin hij kan staan (`Tekstvormen`: `1-4-2026`, `1 april 2026`, `1.234,56`, `1,234.56`, zonder spaties en hoofdletters). Na een wijziging volgt de markering de nieuwe waarde |
| Onzeker | Bij een factuur uit de tekst van een PDF (geen e-factuur) krijgt een veld dat de herkenning niet vond, of waarvan de waarde niet op de factuur terug te vinden is, een gestippelde rand met de reden in de tooltip (factuurnummer, datum, kenmerk; bij een nieuwe leverancier ook IBAN, btw- en KvK-nummer). Wijzigen of aanwijzen haalt de markering weg |
| Formulier | Labels links, velden rechts: factuurnummer, leverancier, factuurdatum, vervaldatum en kenmerk, omschrijving en het *bedrag* van de factuur (inclusief btw; ook aan te wijzen op de factuur). Daaronder de regels (omschrijving, grootboekrekening, btw, bedrag) met *+ Nog een regel*, het totaal en het verschil met het bedrag. De reden van het voorstel, de signalen en waar het document vandaan komt staan achter de knop *Info* (met het aantal signalen) |
| Creditnota | Schakelaar naast het bedrag. Een creditnota (herkend aan een negatief totaal, of zelf aangezet) staat in het formulier zonder minteken en wordt omgekeerd geboekt; *Verrekenen met* kiest een openstaande factuur van dezelfde leverancier en verlaagt beide posten (*Creditnota verrekend* in het log). Een creditnota leert niets. Eerder zonder boeking bewaarde documenten (privé of geen boeking) zijn terug te zetten naar Te verwerken |
| Aanpassen | Een geboekt document (aanklikken onder *Verwerkt*, in het inkoopboek of via de boeking) toont de boeking (factuur, regels, boekstuk) met de factuur ernaast. *Aanpassen* zet het formulier vol met wat er geboekt is (`InkoopDienst.Geboekt`); er verandert niets tot *Opslaan* (*Annuleren* laat alles zoals het was). Opslaan geeft dezelfde boeking een nieuwe versie met hetzelfde boekstuk (zie *Boeking aanpassen*), en dezelfde openstaande post krijgt het nieuwe bedrag, de nieuwe datum en relatie. Een periodeverdeling gaat mee: de maandboekingen krijgen een nieuwe versie, en vallen er maanden af, dan vervallen die (een versie zonder regels). In het leergeheugen vervangt de nieuwe keuze die van toen, zodat de factuur één keer meetelt. Is de factuur al (deels) betaald of verrekend, dan eerst die betaling terugdraaien |
| OCR | Scans en foto's: `PaddleOcr` (de modellen in `models/v5` naast de app, komen mee uit het pakket RapidOcrNet) en anders `TesseractOcr` als eigen proces, via `OcrLezer`; `Ocr:Motor` = `tesseract` kiest Tesseract. Tesseract wordt gezocht via `Ocr:Tesseract`, het zoekpad en (Windows) `C:\Program Files\Tesseract-OCR`; `Ocr:Aan` = false zet het uit. Op Windows: Tesseract installeren met Nederlands (de installer van UB Mannheim, Apache-2.0). Inkoop en *factuur uploaden* bij de bank nemen ook JPEG en PNG aan |
| Periode verdelen | Schakelaar onder de regels (niet automatisch). Aan: van en tot en met (herkend uit de factuur, bijv. "periode 01-09-2026 t/m 31-08-2027" of "1 september 2026 tot en met 31 augustus 2027", anders een jaar vanaf de maand van de factuurdatum) en de rekening ertussen (standaard vooruitbetaalde kosten, RGS `BVorOvaVan`). De factuur gaat met de kosten op die balansrekening; per maand die de periode raakt (op de eerste dag) boekt het pakket in het memoriaal een gelijk deel naar de kostenrekening, op de cent met het restje in de laatste maand (`Periodeverdeling`). De btw blijft bij de factuur. Bewaard bij het document (`Document.Verdeling`); de geboekte factuur toont de verdeling, heropenen zet hem terug in het formulier, en terugdraaien of verwijderen draait ook elke maandboeking terug. Leren en de historie gebruiken de kostenrekening |
| Inkoopboek | `/a/{id}/inkoopboek` (menu Boekhouden, en *Alles in het inkoopboek* bij Verwerkt): elke geboekte inkoopfactuur en creditnota over een periode (standaard het jaar van de laatste factuur), met boekstuk, leverancier, factuurnummer, omschrijving, exclusief, btw, totaal en wat nog openstaat, onderaan de totalen; zoeken op leverancier, nummer, omschrijving of boekstuk. Een regel opent de factuur (met de boeking), of de boeking als er geen document is (`InkoopDienst.Inkoopboek`). Onder *Verwerkt* op het inkoopscherm staan alleen de laatste 100 documenten |
| Verwijderen | *Verwijderen* op het verwerkscherm, met *Zeker weten? Ja, verwijderen* (`VerwijderKnop`, `InkoopDienst.Verwijder`): het document en zijn inhoud verdwijnen. Is het geboekt, dan wordt eerst de boeking teruggedraaid (zie hieronder): het journaal wijzigt nooit, dus de boeking en de tegenboeking blijven samen staan. Niet als de factuur al (deels) betaald of verrekend is. Een kopie in de documentmap blijft staan. In het log als *Document verwijderd* |
| Terugdraaien | Op een geboekt document: een tegenboeking in hetzelfde dagboek (`Journaalpost.Tegenboeking`; de boeking en de keten blijven staan), de openstaande post vervalt en het document staat weer in Te verwerken, om opnieuw te boeken. Niet als de factuur al (deels) betaald of verrekend is |
| Uitsplitsen | Per regel een eigen omschrijving (leeg = die van de factuur; ook aan te wijzen op de factuur). *Nog een regel* vult het bedrag dat nog niet verdeeld is. Onder de regels het totaal, het factuurtotaal en het verschil; zolang er een verschil is, heet de knop *Toch boeken* |
| Btw per regel | Berekend uit bedrag en tarief, maar met de hand aan te passen (bijv. een afronding van de leverancier); ↺ zet hem terug op het berekende bedrag. Een btw van de factuur die afwijkt van het tarief geldt als aangepast |
| Weergave | Onderdelen aan of uit (werkvoorraad, factuur naast het formulier, btw-bedrag per regel, omschrijving per regel, vervaldatum en kenmerk), onthouden in de browser (`Weergavekeuze`: een nieuw onderdeel volgt de standaard). Zonder btw-bedrag rekent het pakket de btw uit de btw-code |
| Zoektemplate | Wijst de gebruiker het factuurnummer, de factuurdatum, vervaldatum, het kenmerk, de omschrijving of een bedrag (het totaal; bij één regel ook het bedrag exclusief btw en de btw) aan op de factuur, dan onthoudt het pakket die plek per leverancier (`Zoekplek`, bij het boeken). Op een volgende PDF van die leverancier vult de tekst op die plek aan wat de herkenning mist; vond de herkenning toen iets anders dan de gebruiker aanwees, dan gaat de plek voortaan voor (`Zoektemplate`). Een aangewezen bedrag gaat alleen voor als de herkende bedragen niet kloppen (exclusief plus btw is niet het totaal, of de btw is niet het tarief over het exclusieve bedrag) en het aangewezen bedrag wel bij de btw past; het andere totaal volgt dan uit de btw. Ook voor facturen die al klaarstonden; in het log als *Zoektemplate van leverancier bijgewerkt* |
| Zelf leren | Na het boeken zoekt het pakket op de PDF waar de geboekte waarden staan (factuurnummer, datums, kenmerk, totaal; bij één regel ook exclusief en btw). Staat een waarde op precies één plek, dan wordt die plek (met wat ruimte voor een langer nummer of bedrag) het zoektemplate van de leverancier, zonder dat de gebruiker hem aanwijst. Een bestaande plek blijft, tenzij de herkenning toen iets anders gaf dan er geboekt is: dan verhuist hij en gaat hij voortaan voor. In het log als *zelf geleerd* |
| Viewer | pdf.js (lokaal in `wwwroot/lib/pdfjs`, Apache-2.0) tekent de PDF; `wwwroot/factuurviewer.js`. Klik een veld aan en sleep een gebied op de factuur (of klik op een woord): de server haalt de tekst uit dat gebied met PdfPig (`PdfTekst.InGebied`, `InkoopDienst.TekstInGebied`) en zet die in het veld; een bedrag of datum wordt eruit gelezen. *Extern* opent de viewer in een eigen venster (`/a/{id}/inkoop/{document}/document`) voor een tweede beeldscherm; dat venster stuurt het gebied via een `BroadcastChannel` naar het verwerkscherm. Blijft het venster open, dan toont het elke factuur die daarna wordt geopend (ook vanuit de lijst of een geboekte factuur). ⟳ draait de factuur een kwartslag (per document onthouden; aanwijzen blijft kloppen), de zoom wordt per browser onthouden. Ctrl+wiel (of knijpen op een touchpad) zoomt de factuur en niet de pagina; in het eigen venster ook Ctrl+plus, Ctrl+min en Ctrl+0 (passend). Waar een gebied heen gaat, bepaalt het veld dat in de browser het laatst de focus had (`data-doel`), ook bij de omschrijving, het bedrag en de btw van de tweede en volgende regel |
| Relaties | `/a/{id}/relaties`: boven de lijst een zoekveld op naam, IBAN, btw- en KvK-nummer (ook code, rekening, omschrijving, plaats en e-mail; bij nummers tellen spaties, punten en hoofdletters niet mee: `RelatieRegel.Past`); toevoegen en de standaardrekening; het IBAN wijzigen vraagt het wachtwoord en logt oud en nieuw (`InrichtingDienst.ZetIbans`) |
| Geleerd | Een relatie aanklikken (`/a/{id}/relaties/{code}`, `InrichtingDienst.Geleerd`): wat het pakket bij inkoopfacturen geleerd heeft (rekening, btw, omschrijving, hoe vaak op rij bevestigd en tot welk bedrag automatisch), de bevestigingen (bedrag, IBAN, postcodes), de plekken op de factuur (vult aan of gaat voor) en de regels die gelden. *Vergeten* (recht Boekhouden) wist de geleerde keuzes of één plek; in het log. Onder *Zelf controleren* (recht Boekhouden, `InrichtingDienst.ZetControle`) een eigen grens: facturen vanaf een bedrag (inclusief btw), of met meer dan een percentage verschil met de vorige factuur (hoger of lager), komen altijd ter controle, ook als ze herkend en geleerd zijn (`Inkoopverwerker.EigenControle`); bijv. een leverancier die altijd € 1.000 factureert met 50%: een factuur van € 2.000 boek je zelf |
| Regels | `/a/{id}/regels`: automatiseringsregels toevoegen, volgorde en verwijderen; alleen het kantoor (recht Boekhouden) |
| Instellingen | Twee niveaus. `/beheer/instellingen` (beheerder, `KantoorDienst`): de standaard van het kantoor. `/a/{id}/instellingen` (kantoor): naam, KvK, btw-nummer en eigen IBAN's, en per instelling afwijken van het kantoor; een leeg veld volgt het kantoor (de kantoorwaarde staat grijs in het veld). Instellingen: drempel (na hoeveel gelijke keuzes), bandbreedte (automatisch tot zoveel keer het hoogste bevestigde bedrag; bij een vast bedrag hoogstens 10% verschil), limiet (geen, kantoor of eigen; B2), betalingstermijn, adrescontrole aan/uit en de documentmap (`Verwerkingsinstellingen`, `AfwijkendeInstellingen`) |
| Standaardomschrijving | Op `/beheer/instellingen` voor het kantoor, en per administratie op Instellingen › Verwerken (leeg = die van het kantoor, grijs in het veld; `AfwijkendeInstellingen.Omschrijving`/`OmschrijvingVerkoop`). Een relatie kan een eigen omschrijving hebben (*Omschrijving boeking* op de relatiepagina, `Handelsrelatie.Omschrijving`), voor inkoop en voor ingelezen verkoop. Volgorde (`Inkoopverwerker.Sjabloon`): wat op de factuur zelf staat, een verwerkingsregel met omschrijving, de relatie, wat geleerd is, de administratie, het kantoor. De omschrijving van een inkoopfactuur met variabelen (`Omschrijvingssjabloon`), bijv. `#leverancier #factuurnummer #maand` → "Belnet B.V. BN-2026-0411 april"; een voorbeeld staat onder het veld, een onbekende variabele is een fout. Leeg = uit (dan de omschrijving van de factuur, of naam en nummer). Het verwerkscherm stelt hem voor (aan te passen per factuur), zelf boeken met een lege omschrijving en automatisch boeken gebruiken hem ook; de grootboekregels krijgen dezelfde omschrijving (de omschrijving van de factuurregels vervalt dan). Een verwerkingsregel met een eigen omschrijving gaat voor (`Verwerkingsinstellingen.Omschrijving`, `Inkoopverwerker`) |
| Documentmap | Na het boeken een kopie van het document in een map met variabelen (`Documentpad`): `#administratie`, `#jaar`, `#kwartaal`, `#maand`, `#soort`, `#leverancier`, bijv. `C:\Users\naam\OneDrive\Klanten\#administratie\#jaar\#soort`. Bestandsnaam: datum, relatie en factuurnummer. Nooit overschrijven (anders `(2)`); lukt het niet, dan blijft de boeking staan met de reden bij het document en in het log. Het origineel blijft in de database Bij een administratie staat de map in een eigen blok *Documenten* (*Map voor facturen*, `Documentmapveld`), met eronder waar een factuur van vandaag terechtkomt. Ook een definitieve **verkoopfactuur** gaat er als PDF in (soort `Verkoop`, `FactuuropmaakDienst.ZetInDocumentmap`: na definitief maken op het scherm, in bulk en bij een terugkerende factuur die meteen definitief wordt); lukt dat niet, dan blijft de factuur staan en staat de reden in het log |

#### Bank (plakje A8)

| Onderdeel | Hoe |
|---|---|
| Meerdere bankrekeningen | Boven de werklijsten een tab per bankrekening (bankdagboek) met het aantal te verwerken, en bij meer dan één rekening *Alle rekeningen* (alle mutaties samen, met een kolom *Rekening*; `?bank=CODE` in het adres). *+ Bankrekening* (alleen het kantoor, `BankDienst.VoegBankToe`): dagboekcode, naam, IBAN (mag leeg: dan krijgt het dagboek het IBAN van het eerste afschrift dat bij geen ander dagboek hoort) en de grootboekrekening (een balansrekening die nog bij geen dagboek hoort); gelogd. Een afschrift komt vanzelf in het dagboek van zijn IBAN. Per rekening onder de tabs de **aansluiting** (`BankDienst.Stand`): de grootboekrekening, de **beginstand** (het grootboek vóór het eerste afschrift van het jaar tegen het beginsaldo daarvan; wijkt het af, dan een link naar de beginbalans) en het grootboek tot en met het laatste afschrift tegen het eindsaldo (*sluit aan*, of het verschil met een link naar de aansluitingen). Het tandwiel voor de aansluiting past de bankrekening aan (`BankDienst.WijzigBank`): de naam altijd, het IBAN zolang er nog geen mutaties van zijn ingelezen en de grootboekrekening zolang er nog niets in het dagboek is geboekt; gelogd met wat er veranderde. De grootboekrekening van een bankdagboek krijgt de functie Bank (een rekening met een andere functie, zoals btw of debiteuren, kan niet); de bank zelf is nooit de tegenrekening van zijn eigen mutatie, een overboeking naar een andere eigen bankrekening wel. Zijn er meer bankdagboeken zonder IBAN, dan koppelt het pakket een nieuw IBAN niet zelf: dan het IBAN bij het juiste dagboek zetten. Een nieuw IBAN wordt pas gekoppeld als alle rekeningen in het bestand kloppen |
| Dubbel boeken voorkomen | Boeken, afletteren, op rekening boeken en verdelen kijken na het vergrendelen van de administratie opnieuw of de mutatie nog te verwerken is en of de gekozen posten intussen niet (deels) betaald zijn (twee keer snel klikken of twee schermen tegelijk geeft één boeking). Op het scherm doet een tweede klik niets zolang de eerste loopt, en een klik op een andere mutatie terwijl de vorige nog laadt, wint. Vinkjes werken alleen op de mutaties die in de lijst staan (tab en filters). Een betaling aan de Belastingdienst wordt altijd herkend (btw, loonheffingen, vpb, ib), ook als er bij een andere belasting iets geleerd is: één IBAN voor alle belastingen; alleen een eigen regel en bij motorrijtuigenbelasting het geleerde gaan voor. Is niet te zien welke belasting het is, dan is het geleerde alleen een voorstel. Opnieuw verwerken en verwijderen raken een mutatie die intussen op een ander scherm geboekt is niet meer aan. Na het boeken blijft een mutatie die je intussen hebt aangeklikt staan, en een andere administratie openen begint met een leeg paneel. Een storno in CAMT (RvslInd) telt zoals CdtDbtInd zegt. De beginstand telt alles vóór de eerste mutatie van het eerste afschrift mee, ook de beginbalans van 1 januari als het afschrift op 31 december begint; een overlappend afschrift geeft geen melding dat er een afschrift mist |
| Btw-bedrag per regel | In de regels van het verwerkpaneel naast het bedrag de kolom *Btw*: het btw-bedrag dat uit de btw-code volgt (grijs), of met de hand een ander bedrag (bijv. wat op de bon staat), gestippeld onderstreept. De grondslag is dan het bedrag min de btw (`Afboeking.Btwbedrag`, `Bankregelinvoer.Btw`); alleen bij een code met btw en niet hoger dan de regel. Gaat mee met tussentijds bewaren |
| Inlezen | `/a/{id}/bank`: MT940 en CAMT.053 slepen of kiezen (`BankDienst.Lees`). Een afschrift waarvan beginsaldo plus mutaties niet het eindsaldo is, weigert het pakket: dan wordt niets ingelezen. Sluit het beginsaldo niet aan op het eindsaldo van het vorige afschrift van die rekening, dan staat dat als melding bij het afschrift (mist er een afschrift?) Een CAMT.053 met een afschrift per dag (zo levert de bank een week of maand, ook voor dagen zonder mutaties) wordt één afschrift over de hele periode (`Bankafschrift.Samenvoegen`: wat op elkaar aansluit en van dezelfde rekening is), met het openingssaldo van de eerste dag (OPBD, anders PRCD) en het slotsaldo van de laatste; een periode zonder mutaties wordt één keer bewaard als stand van de rekening (*afschrift t/m …*) |
| PDF-afschrift | Een rekeningafschrift dat alleen als PDF bestaat (zoals het zakelijke afschrift van de Rabobank): *PDF omzetten* in het menu naast *Afschrift inlezen* zet het om en downloadt het MT940-bestand (om te bewaren of in een ander pakket in te lezen), met *Inlezen* om het meteen in te lezen; een PDF bij *Afschrift inlezen* (of slepen) wordt onderweg ook omgezet (`BankDienst.PdfNaarMt940`). Eerst de virusscan. `PdfBankafschrift` (in `Boekerhouden.Documenten`) leest op de plek van de woorden: de kop (IBAN, volgnummer, vorig en nieuw afschrift met saldo en CR/D) en per mutatie de datum en code links, de tegenrekening (IBAN in groepen van vier), naam (achter het IBAN of op de regel eronder) en omschrijving in het midden, en het bedrag in de kolom *Mutaties af (debet)* of *Mutaties bij (credit)*; een mutatie loopt door over meer regels en pagina's tot de volgende datum. *Transactiereferentie* wordt de end-to-end-referentie, een geldig betalingskenmerk van 16 cijfers het kenmerk. Het afschrift moet sluiten (vorig saldo plus mutaties is het nieuwe saldo), anders wordt niets omgezet. `Mt940Schrijver` schrijft het gestructureerd (`/EREF/…//CNTP/IBAN//naam////REMI/USTD//omschrijving/`); een `/` in een naam of referentie wordt `-`. Ook het afschrift van ING over een periode: kop met *Periode … t/m …*, *Beginsaldo* en *Eindsaldo*, per mutatie de boekdatum voluit, naam, type en één bedragkolom met + of -, en regels als *Omschrijving:*, *IBAN:*, *Kenmerk:* eronder; bij bankkosten is de naam de omschrijving van de kosten (*Kosten Zakelijk Betalingsverkeer*). Zonder naam toont het bankscherm het begin van de omschrijving in plaats van "Onbekende tegenpartij". Getest met verzonnen afschriften in dezelfde opmaak (`FictiefAfschrift`, `FictiefIngAfschrift`) en, als `BOEKERHOUDEN_BANKPDF` naar een echt afschrift wijst, met dat afschrift (buiten git) |
| Dubbel | Elke mutatie krijgt een sleutel (SHA-256 van datum, bedrag, tegenrekening, referenties en omschrijving, met een volgnummer voor gelijke mutaties op één afschrift). Hetzelfde of een overlappend bestand nog eens inlezen slaat bekende mutaties over |
| Bankdagboek | Het dagboek met het IBAN van het afschrift. Heeft geen dagboek dat IBAN, dan krijgt het eerste bankdagboek zonder IBAN het, en het IBAN komt bij de eigen rekeningen. Staat er al een eigen rekening en is dit IBAN er niet bij, dan weigert het pakket het bestand: zo komt een afschrift van een andere klant nooit in deze administratie |
| Automatisch | Per nieuwe mutatie `Bankverwerker`: eerst afletteren (§3.8); de enige zekere kandidaat wordt geboekt. Kan er geen openstaande post bij horen, dan boekt een automatische regel of een geleerde keuze (na de drempel, passend bedrag, zelfde IBAN, zelfde soort betaling) op de rekening. De rest staat in *Te verwerken*, met de reden |
| Verwerken | De mutaties staan links; een mutatie aanklikken opent rechts het verwerkpaneel (`BankPagina`): het voorstel om af te letteren (één klik), en de **regels**: per regel een factuurnummer (een openstaande post, ook een deel van het bedrag) of een grootboekrekening met btw-code, bedrag en omschrijving. In de kolom factuurnummer typen (een nummer, een bedrag of de naam van de leverancier) toont de vijf beste treffers (`Postzoeker`: gelijk bedrag of nummer, dan een nummer dat ermee begint, de naam, een deel van het nummer; de tegenpartij gaat voor), te kiezen met een klik of pijltjes en Enter; of F2 of ⋯ voor het venster met alle openstaande posten (`PostKeuze`, `OpenpostenVenster`: zoeken op leverancier, nummer of bedrag, filteren op relatie, crediteuren/debiteuren en de tegenpartij van de mutatie, pijltjes en Enter, Esc sluit); *Posten kiezen…* (of dubbelklik op de mutatie) vinkt er meer tegelijk aan. Posten en regels samen zijn precies het bedrag (`BankDienst.Verdeel`, `Bankboeker.Verdeeld`); alleen hele posten = afletteren, waarbij een verschil op de post blijft. **Autoherkenning** (recht Boekhouden): van de mutatie een regel maken (tekst in de naam of de omschrijving, eventueel de tegenrekening, bedrag van-tot zonder teken: `0` t/m `-30.000` wordt 0 t/m 30.000, de richting zegt of het een betaling of ontvangst is, naar de rekening en btw van de eerste regel, automatisch boeken, en eventueel een vaste **omschrijving van de boeking** met variabelen uit de mutatie: `#tegenpartij` (de relatie of de naam van de tegenrekening; ook `#leverancier`/`#klant`), `#omschrijving` (van de bank), `#datum`, `#maand`, `#maandnr`, `#kwartaal`, `#jaar`, `#kenmerk`, bijv. *Huur #maand #jaar* → "Huur april 2026" (`Bankverwerker.Omschrijving`; een voorbeeld staat onder het veld, ook bij voorstellen en automatisch boeken)) en die meteen toepassen op alles in Te verwerken, bijv. *KPN, € 1–50 → telefoonkosten, 21%*; de regel staat daarna bij Inrichting → Regels. De voorgestelde tekst is het begin van de naam tot en met het eerste woord dat iets zegt (*Gemeente Voorbeeld*, niet *Gemeente*), of zonder naam het vaste begin van de omschrijving (`Autoherkenning`). Een nieuwe regel moet passen op de mutatie zelf, anders zegt het paneel waarom niet (tekst komt niet voor, bedrag valt erbuiten); past er al een andere regel op, dan komt de nieuwe daarvoor, want de eerste regel die past, geldt. Een zoektekst van hoogstens drie letters telt alleen aan het begin van een woord (*ING* niet in *Betaling*). Kan de mutatie een factuur betalen, dan staat er geen rekening vooraf ingevuld. Een deelbetaling laat het restant op de factuur openstaan; te veel betaald blijft als te vorderen op de (laatste) factuur staan, zodat het in de openstaande posten en de crediteurenlijst zichtbaar is. Een betaling met het nummer of kenmerk van een factuur die al betaald is, krijgt het voorstel *Factuur is al betaald: dubbele betaling?* en wordt nooit automatisch geboekt (ook niet op een andere factuur met hetzelfde bedrag); afletteren zet het bedrag als te vorderen op die factuur, en de terugbetaling lettert daarna (automatisch) af. Een deelbetaling met het factuurnummer of kenmerk én het IBAN van de leverancier gaat automatisch (`Afletteraar`, `Bankboeker.Afletteren`; getest in `BankpraktijkTests`: vijftien facturen van drie leveranciers, een afschrift met deelbetaling in twee delen, kosten zonder factuur en een dubbele betaling, sluitend op bank en crediteuren); bevestigt de gebruiker een voorstel en hoort het IBAN nog bij geen relatie, dan leert het pakket het bij de relatie (*IBAN geleerd bij relatie* in het log). Op rekening boeken gaat in het leergeheugen, ook vanuit het paneel (`BankDienst.Leer`): de hele mutatie op één rekening, zonder eigen btw-bedrag of kostenplaats. Komt het geld ineens de andere kant op (een waarborgsom terug van de verhuurder), dan blijft het een voorstel. Na *Terugdraaien* telt die keuze niet meer mee en boekt het geheugen de mutatie niet nog eens vanzelf (`Verwerkingswijze.Teruggedraaid`); een regel doet dat wel. Variabelen in de omschrijving van een regel (*Huur #maand*) worden bij het boeken gevuld |
| Paneel | Bovenaan de tegenpartij en het bedrag, rechtsboven de stand van de bankrekening (`Banksaldo`: het saldo in het grootboek aan het eind van het jaar, en op het afschrift voor en na deze mutatie), daaronder *Transactiegegevens* (datum, naam, tegenrekening, omschrijving, kenmerk, referentie, bedrag). Onder de regels links *Nog een regel* en rechts de totalen (posten, regels, verschil); daaronder één balk zoals bij een inkoopfactuur: *Boeken*, *Bewaren*, *Factuur toevoegen* en rechts *Verwijderen*; een openstaande post kies je per regel in de kolom factuurnummer (of met F2), het venster met alle posten opent ook met een dubbelklik op de mutatie |
| Filter en selectie | Boven elke kolom van de mutaties een filter: datum (zoals getoond, bijv. `03-2026`), naam, tegenrekening of omschrijving (alle woorden), en bedrag (een deel, `199`, of van-tot, `10-50`; met minteken alleen afschrijvingen). Met de vinkjes (en *alle zichtbare* in de kop) kies je meer mutaties; onder de lijst verschijnt een balk met het aantal, het totaal, een rekening en btw-code en *Boeken*: elke mutatie wordt een eigen boeking met zijn eigen omschrijving (`BankDienst.OpRekening` met een lijst) |
| Factuur uploaden | In het paneel van een mutatie: de factuur inlezen zoals bij inkoop (`InkoopDienst.Lees` met de mutatie). Na het boeken van die factuur lettert het pakket de mutatie erop af als het bedrag gelijk is, en leert het IBAN (`BankDienst.NaFactuur`). Ook zonder upload: komt een factuur later binnen en is die nu de enige zekere kandidaat voor een mutatie in *Te verwerken*, dan wordt die mutatie afgeletterd |
| Overlap | Overlapt een nieuw afschrift met wat er van die rekening al is ingelezen (bijv. per ongeluk een paar dagen dubbel, of eerst de PDF en dan de MT940), dan komt er een melding bij het inlezen: met welk bestand en welke periode, hoeveel mutaties al bekend waren (zelfde sleutel: overgeslagen) en hoeveel er mogelijk dubbel zijn. Mogelijk dubbel = een nieuwe mutatie met dezelfde datum en hetzelfde bedrag (en dezelfde tegenrekening als beide die hebben) als een eerder ingelezen mutatie; elke eerdere telt maar voor één. Zo'n mutatie komt wel in Te verwerken, met *dubbel?* ervoor en de reden in het paneel, maar het pakket boekt hem nooit vanzelf (ook niet bij *Opnieuw herkennen* of na een factuur). Aansluitende afschriften (eind = begin) geven geen melding (`BankDienst.Overlap`) |
| Dubbel verwijderen | Boven de lijst "3 mutaties mogelijk dubbel · selecteren" kiest ze allemaal; *Verwijderen* in de selectiebalk (met *Ja, verwijderen*) haalt ze weg. In het paneel van één mutatie: *Niet dubbel* (dan verwerkt het pakket hem gewoon) of *Verwijderen*. Elke mutatie die nog te verwerken is, kan zo weg; een geboekte niet (dan gebeurt er niets). Een verwijderde mutatie verdwijnt uit de lijsten maar blijft bewaard (status Verwijderd): voor het saldo voor en na de boeking en om hem bij opnieuw inlezen te herkennen. In het log als *Bankmutaties verwijderd* (`BankDienst.Verwijder`, `GeenDubbel`) |
| Alsnog afletteren | Een betaling die op de kosten staat (of op de verkeerde factuur): op de boeking (`BoekingPagina`, ook via kolommenbalans en grootboekkaart) staat bij een bankboeking *Afletteren*. Hetzelfde venster met openstaande posten (`BankDienst.Geboekt`), zoals ze zonder deze boeking zijn; aangevinkt staat wat de boeking nu aflettert, of anders de factuur die past. `BankDienst.AlsnogAfletteren` maakt in één transactie een nieuwe versie van dezelfde boeking (`GrootboekDienst.NieuweVersie`: zelfde boekstuk, geen tegenboeking), zet eerder afgeletterde facturen weer open en vergeet de geleerde keuze (`Vergeet`). Niet in een afgesloten periode of als er een vast actief uit de boeking is gemaakt (`BankAlsnogAfletterenTests`, `scripts/ui/alsnogafletteren.js`). |
| Opnieuw herkennen | Knop bij *Te verwerken* (`BankDienst.VerwerkOpnieuw`): alle mutaties in Te verwerken opnieuw herkennen: afletteren, regels (ook een autoherkenning) en geleerde keuzes, en de reden bij wat overblijft bijwerken, bijv. als er na het inlezen nog facturen zijn geboekt of een regel is toegevoegd. *Opslaan en toepassen* bij de autoherkenning doet dit meteen |
| Werklijsten | Tabbladen op het bankscherm: *Te verwerken* (de betalingen en ontvangsten zonder factuur of regel), *Openstaande posten* (debiteuren en crediteuren op vervaldatum, met het aantal dagen vervallen en een link naar de factuur) en *Verschillen* (deels betaalde of verrekende posten, en het saldo van de vraagposten met een link naar de grootboekkaart) |
| Klein betaalverschil | Kantoorinstelling (per administratie af te wijken): *Klein betaalverschil afboeken tot* een bedrag en de *Rekening betaalverschillen*. Noemt een betaling het factuurnummer of kenmerk van precies één factuur en komt hij van het IBAN van de leverancier, en wijkt het bedrag hoogstens zoveel af (te veel of te weinig), dan lettert het pakket de factuur automatisch helemaal af en boekt het verschil op die rekening (`Afletteradvies.KleinVerschil`). Niet als de factuur al betaald was, bij betalingskorting, bij een betaling van meer facturen of als er een andere factuur precies past; standaard uit. Een administratie zet het uit met 0; de rekening moet in de administratie bestaan en mag geen bank, debiteuren, crediteuren of btw zijn |
| Opslag | `Afschrift` (saldi en melding) en `Banktransactie` (de mutatie, status, de boeking); bij een document de mutatie waarbij het geüpload is (`Document.BanktransactieId`); migraties `Bank` en `DocumentBijBank` voor PostgreSQL en SQLite |

#### Verkoop (plakje A9)

| Onderdeel | Hoe |
|---|---|
| Domein | `Boekhouding/Verkoop`: `Verkoopfactuur` met `Verkoopregel` (aantal × prijs, korting in procenten; een creditfactuur heeft een negatief aantal), `Partij` en `Adres` (afzender en klant zoals op de factuur). De btw wordt per btw-code over de som van de regels berekend, zoals op de factuur; `NaarFactuur` verdeelt die btw zo over de regels dat de boeking er tot op de cent mee klopt. `Factuurnummering`: jaar + volgnummer van vier cijfers (`20260001`, na 9999 verder met vijf), per jaar van de factuurdatum, zonder gaten (`Gaten` controleert). `Betalingskenmerk`: 16 cijfers met controlecijfer (gewichten 2, 4, 8, 5, 10, 9, 7, 3, 6, 1 van rechts), gemaakt uit het factuurnummer; betaalt de klant daarmee, dan lettert de bank met zekerheid af. `Verkoopcontrole`: naam en adres van beide partijen, het eigen IBAN, het eigen btw-nummer (niet bij alleen vrijgestelde prestaties), een omschrijving per regel, verkoopcodes, en bij verlegd of ICP een geldig btw-nummer van de klant (bij ICP uit een ander EU-land); `Vermeldingen` geeft de teksten die op de factuur moeten (*Btw verlegd*, *Intracommunautaire levering …*, *Vrijgesteld van btw*, *Uitvoer buiten de EU*) |
| Klanten | Een relatie is klant met het vinkje *Klant* (relatiepagina, of *Nieuwe klant…* op de factuur): adres, land, e-mail, contactpersoon, betalingstermijn, omzetrekening en btw-code verkoop (`Klantgegevens`). Het adres en contact van de eigen onderneming staan bij Instellingen (`Contactgegevens`) |
| Factuur maken | `/a/{id}/verkoop` (Boekhouden → Verkoop): concepten bovenaan, dan de facturen in de periode met vervaldatum en wat openstaat. *Nieuwe factuur* (`/a/{id}/verkoop/nieuw`): klant, datum en vervaldatum (volgt de termijn van de klant of de administratie tot je hem zelf wijzigt), uw referentie, omschrijving en de regels (omschrijving, aantal, eenheid, prijs, korting, omzetrekening, btw; laat je het aantal leeg, dan is het een vast bedrag, bijv. een maand huur: de prijs is het bedrag en op de factuur staan aantal, eenheid en prijs niet, alleen het bedrag; `Verkoopregel.Vast`) met de btw per tarief en het totaal; *Bewaren als concept* of *Definitief maken* (`VerkoopDienst`). Rechts staat de factuur in zijn lay-out en die loopt mee met wat je invult (klant, datums, omschrijving, regels, tekst; `FactuurHtml.Pagina` met CONCEPT erover, het logo als losse afbeelding zodat het niet bij elke toets opnieuw verstuurd wordt). De regels hebben de hele breedte nodig: breder dan 1760 pixels staat het voorbeeld naast het hele formulier, op een laptop of in het venster van de Windows-app (1281-1760) naast tekst en knoppen, direct onder de regels (`verkoop-kop`, `verkoop-onder`; `scripts/ui/verkoopvoorbeeld.js`), smaller onder het formulier |
| Definitief | `VerkoopDienst.MaakDefinitief`, in één transactie met de administratie vergrendeld: controle, het volgende nummer, het betalingskenmerk, de boeking in het verkoopboek (boekstuk = factuurnummer; debiteuren debet, omzet en af te dragen btw per code credit) en de openstaande post. De klant wordt dan vastgelegd (een latere wijziging van de relatie verandert de factuur niet). Mislukt de controle, dan blijft het een concept en is er geen nummer verbruikt. Stond de ontvangst al op de bank, dan lettert die nu af (`BankDienst.NaFactuur`). Een definitieve factuur is niet meer te wijzigen of te verwijderen. Op de geboekte factuur staat links de boeking (grootboek, omschrijving, btw, debet, credit) en rechts de factuur in zijn lay-out |
| Corrigeren | *Crediteren*: een concept-creditfactuur met dezelfde regels negatief (`Crediteer`); definitief krijgt hij een nummer uit dezelfde reeks en wordt hij verrekend met wat er van de factuur nog openstaat. *Kopiëren*: een nieuw concept met dezelfde klant en regels, vandaag |
| Periodeverdeling | Vinkje *omzet verdelen over een periode* (bijv. in januari een jaarabonnement): de omzet gaat eerst op een balansrekening (standaard 1710 *Vooruitontvangen omzet*, RGS `BSchOpa`), en per maand boekt het memoriaal een gelijk deel naar de omzetrekening (`GrootboekDienst.BoekVerdeling`, dezelfde verdeling als bij inkoop). De btw blijft bij de factuur |
| Verkoopboek en debiteuren | Verkoop → *Geboekt* (`/a/{id}/verkoopboek`) is hetzelfde scherm als het inkoopboek (`Factuurboekoverzicht`, `Factuurboek.Lees`); Overzichten → *Openstaande posten*, tabblad *Debiteuren* (`/a/{id}/debiteuren`) hetzelfde als de crediteuren (`OpenpostenOverzicht`, `OpenpostenDienst.Debiteuren`), met PDF; een post opent de factuur |
| Lay-out | Inrichting → *Factuurlay-out* (`/a/{id}/factuurlayout`, `FactuurlayoutPagina`): de ontwerper. Links het A4 met een voorbeeldfactuur (`Verkoopbeeld.Voorbeeld`), rechts de instellingen. Een blok aanklikken kiest het, slepen verplaatst het, het handvat rechts maakt het breder of smaller, de pijltjes schuiven 1 mm (Shift 5 mm) (`Ontwerpvlak`, `factuurontwerp.js`). Blokken (`Factuurontwerp`, `Ontwerpblok`, maten in mm vanaf linksboven): logo, afzender, klant (op de plek van het envelopvenster), factuurgegevens, titel, regels met totalen (lopen door naar een volgende pagina), betaalinstructie (direct onder de regels), voettekst (op elke pagina) en eigen tekstblokken. Per blok: tonen, plek, breedte, lettergrootte, kleur, vet, uitlijning en (bij titel, tekst, betaalinstructie en voettekst) de tekst met variabelen (`Factuurteksten`: `#totaal`, `#vervaldatum`, `#iban`, `#kenmerk`, `#kvk` …). Voor de pagina: lettertype (IBM Plex Sans meegeleverd, verder lettertypen die overal zijn), lettergrootte, accent- en tekstkleur, de stijl van de regels en welke kolommen (aantal, eenheid, prijs, korting, btw). Logo: PNG of JPEG tot 1 MB, op inhoud gecontroleerd en door de virusscan. Meer lay-outs per administratie (bijv. een Engelse), één is de standaard; per factuur te kiezen. Opgeslagen als JSON (`Factuurlayout`, migratie `Factuurlayout`); een ontwerp wordt altijd binnen de grenzen gebracht (`Compleet`: kleuren alleen `#rrggbb`, maten binnen het A4) |
| PDF en afdrukken | Eén opmaak voor alles (`FactuurHtml`): het voorbeeld op het scherm, de ontwerper, de afdruk en de PDF (`FactuuropmaakDienst.Pdf`, met `PdfDienst`). Op papier staat de voettekst in de paginamarge (CSS `@page { @bottom-center }`), zodat hij op elke pagina op dezelfde plek staat en de regels er nooit overheen lopen; de kolomkoppen herhalen op elke pagina. Een concept krijgt "CONCEPT" over de pagina. Afdrukken drukt dezelfde HTML af in een verborgen frame (`download.js`) |
| E-factuur | `UblFactuurSchrijver`: UBL 2.1 volgens Peppol BIS Billing 3.0 (voldoet aan NLCIUS), met btw-categorie per code (S, Z, E, AE verlegd, K ICP, G uitvoer) en de reden, korting per regel, het betalingskenmerk en het IBAN; een creditfactuur wordt een `CreditNote` met verwijzing naar de factuur. Alleen van een definitieve factuur. Getest door hem terug te lezen met de eigen `UblFactuurLezer` |
| Versturen | *E-mail*: een `.eml` met de PDF en de e-factuur als bijlage, aan het e-mailadres van de klant, met een korte tekst en de betaalinstructie; het opent als concept in Outlook of een ander e-mailprogramma om te versturen (`X-Unsent`). Zonder mailserver in het pakket; in het log als *Verkoopfactuur als e-mail klaargezet* |
| Terugkerende facturen | Facturen maken → *Terugkerend* (`/a/{id}/verkoop/terugkerend`, `AbonnementDienst`), of *Herhalen…* op een factuur: naam, klant, elke maand, kwartaal, halfjaar of jaar vanaf een eerste factuurdatum, eventueel tot en met een datum (`Abonnementsplan`; datums tellen vanaf het begin, dus de 31e blijft het eind van de maand). Omschrijving en regels met variabelen: `#periode` (oktober 2026, 4e kwartaal 2026, 2e halfjaar 2026, 2026, of van t/m als de periode niet samenvalt), `#maand`, `#kwartaal`, `#jaar`, `#van`, `#tot`. *Facturen maken* maakt alles tot en met vandaag: als concept, of meteen definitief (vinkje), eventueel met de omzet verdeeld over de periode van de factuur (bijv. een jaarabonnement in januari, per maand naar de omzet). Het volgnummer gaat in dezelfde transactie omhoog (administratie vergrendeld), dus twee keer klikken maakt geen dubbele facturen; kan een factuur niet definitief, dan blijft hij concept met de reden. Op de verkooppagina staat hoeveel er klaar staan. Verwijderen laat de gemaakte facturen staan; *actief* uit stopt hem |
| Verkoopboek en facturen maken | Twee plekken in het menu. **Verkoop** (`/a/{id}/verkoop`) is het verkoopboek van facturen die de klant zelf (elders) heeft gemaakt: *Facturen inlezen* (of slepen), de lijst met *te verwerken* en geboekte facturen, en per factuur het verwerkscherm *Verkoopfactuur verwerken*: links klant, datum, vervaldatum, omschrijving, factuurnummer en de regels (omschrijving, bedrag, omzetrekening, btw), rechts het **origineel** (PDF in de viewer, een scan als afbeelding; `Verkooporigineel`), niet de eigen lay-out. *Boeken* boekt met het nummer van de factuur en zet hem op de debiteuren. De afnemer wordt op de factuur gezocht zonder de eigen naam, het btw-nummer, de IBAN's en het KvK-nummer (`VerkoopimportDienst.ZonderEigenKvk`); een onbekende klant staat bij het veld (*op de factuur: …*) en gaat met *Nieuwe klant…* ingevuld naar de relaties. **Facturen maken** (`/a/{id}/facturen`) is de lijst van de facturen die hier gemaakt worden (concepten, eigen lay-out, per maand, terugkerend). Beide lijsten zijn dezelfde pagina (`VerkoopPagina`), gescheiden op *ingelezen* |
| Inlezen uit een ander pakket | *Inlezen* op de verkooppagina (of slepen op de pagina): PDF, e-factuur (UBL) of scan (`VerkoopimportDienst`). Eerst de virusscan, dan dezelfde herkenning als bij inkoop; bij een verkoopfactuur is de eigen onderneming de afzender, dus de andere partij is de klant (bij een e-factuur de afnemer: `Afnemer` in `HerkendeFactuur`). De klant wordt gezocht op btw-nummer, KvK en naam (`Verkoopimport.Klant`); de regels per tarief (bij een e-factuur de regels zelf) op de omzetrekening en btw-code van de klant (`Verkoopimport.Regels`; verlegd wordt VEU bij een klant uit een ander EU-land, anders VVL). Klant herkend, nummer en datum gevonden, bedragen sluitend en niet dubbel: dan boekt het pakket hem meteen, met het nummer van het andere pakket (boekstuk uit de reeks van het verkoopboek, `2026-0001`) en het betalingskenmerk van de factuur. Anders staat hij als *ingelezen* concept bij Verkoop met de reden; klant kiezen (of *Nieuwe klant…*, al ingevuld met de naam en het btw-nummer van de factuur) en *Boeken*. Het origineel blijft bewaard (`Verkoopbestand`, *Origineel*). Hetzelfde bestand nog eens of een nummer dat er al is, wordt niet dubbel geboekt. De nummers tellen mee in de eigen reeks: wie halverwege het jaar overstapt (laatste oude factuur 20260041), gaat verder met 20260042 |
| Verwerkscherm als bij inkoop | *Verkoopfactuur verwerken* heeft dezelfde opzet en velden als *Factuur verwerken* bij inkoop: links een kaart met onder elkaar factuurnummer, klant (met *Nieuwe klant…* in de lijst: dan naam en btw-nummer, de klant wordt bij *Boeken* of *Bewaren* aangemaakt; een onbekende klant op de factuur staat zo al klaar), factuurdatum, vervaldatum, betalingskenmerk, omschrijving met variabelen en de regels (omschrijving, grootboekrekening, btw, bedrag exclusief btw; geen aantal of prijs: `Verkoopregels` met `Verwerken`), daaronder het totaal exclusief, de btw per tarief en het totaal inclusief, *Periode verdelen*, en *Boeken*, *Bewaren*, *Verwijderen*. Rechts het origineel achter de versleepbare scheiding (`Verkooporigineel` met `Paneel`) |
| Aanwijzen en variabelen bij een ingelezen factuur | Op het verwerkscherm werkt het origineel zoals bij inkoop: zet de cursor in een veld (factuurnummer, klant of de naam en het btw-nummer van een nieuwe klant, factuurdatum, vervaldatum, betalingskenmerk, omschrijving, omschrijving of bedrag van een regel) en sleep een kader om de tekst op de factuur; de tekst komt in dat veld (`Verkooporigineel` met `wijsAan` in `factuurviewer.js`; de woorden met hun plek uit `VerkoopimportDienst.Beeld`: uit de PDF, bij een scan of foto van de tekstherkenning, een foto wordt daarbij een PDF van één pagina). Een datum of bedrag wordt uit de tekst gelezen; een aangewezen klantnaam wordt bij de klanten gezocht en anders ingevuld bij *Nieuwe klant…*. Boven het formulier staat wat er is overgenomen. De **omschrijving** kent dezelfde variabelen als inkoop (keuzelijst `#` naast het veld, het voorbeeld eronder): `#klant`, `#factuurnummer`, `#datum`, `#vervaldatum`, `#maand` (maart), `#maandnr` (3), `#kwartaal`, `#jaar`, `#kenmerk`; ze worden gevuld bij het boeken (`VerkoopDienst.MaakDefinitief`). Het kantoor kan een **standaardomschrijving voor ingelezen verkoopfacturen** vastleggen (Beheer, Instellingen; bijv. `Verkoop #klant #maandnr-#jaar` wordt *Verkoop Hotel De Klant B.V. 3-2026*); zonder standaard blijft de omschrijving van de factuur. Is de klant bij het inlezen nog niet bekend, dan blijven de variabelen staan tot de klant gekozen is. `#maandnr` werkt ook in de omschrijving van inkoopfacturen, terugkerende facturen en gekopieerde memoriaalposten |
| Rechten | Lezen: lijst, factuur, verkoopboek en debiteuren, PDF en e-factuur; Invoeren (ondernemer en kantoor): concepten, definitief, crediteren en kopiëren, de lay-out, terugkerende facturen en inlezen. In het log: concept gemaakt, gewijzigd, verwijderd, *Verkoopfactuur definitief* en de wijzigingen van een lay-out |

#### Windows-app voor de tests

Een echte Windows-applicatie voor één pc (`src/Boekerhouden.Administratie.Windows`): dezelfde schermen als de
webapp in een eigen venster, zonder webserver, zonder databaseserver en zonder inloggen.

| Onderdeel | Hoe |
|---|---|
| Venster | WinForms met een `BlazorWebView` (WebView2): de Razor-schermen draaien in het venster zelf, er is geen HTTP. Startscherm `Routes`, de titel volgt de pagina |
| Database | Eén SQLite-bestand (`administratie.db`) in `%LOCALAPPDATA%\Boekerhouden\Administratie`. `SqliteAdministratieDbContext` met eigen migraties (`Data/MigratiesSqlite`): bedragen exact als geheel getal (× 10.000), tijdstippen sorteerbaar, triggers die boekingen en het log onwijzigbaar maken. De hele testsuite draait ook op SQLite (`BOEKERHOUDEN_TEST_SQLITE=1`, in CI) |
| Gebruiker | `LokaleApp` en `LokaleGebruiker`: wie de app start, is de lokale gebruiker (beheerder en kantoor) met de naam van de Windows-gebruiker; geen wachtwoord, geen tweestapsverificatie. `Werkomgeving.Lokaal` laat uitloggen, beveiliging, wachtwoord en gebruikersbeheer weg; het IBAN van een relatie wijzigen vraagt geen wachtwoord (het log houdt oud en nieuw bij) |
| Documenten | `IDocumentvenster`: het origineel opent in het standaardprogramma (alleen PDF of XML, op inhoud bepaald: `Bestandssoort`); de factuurviewer krijgt de inhoud mee in plaats van een adres; *Extern* opent een tweede venster (`LosseViewer`) dat via hetzelfde kanaal met het verwerkscherm praat |
| Virusscan | Geen: wat de gebruiker op zijn eigen pc uploadt, is van hemzelf (Windows scant de bestanden op schijf al). De webapp op kantoor scant wel, met ClamAV |
| Bouwen | `scripts/maak-windows-app.ps1` of `.sh`: `dotnet publish -r win-x64 --self-contained`, gezipt met `LEESMIJ.txt`. De CI maakt de zip en start hem op een Windows-runner met `--proef` |
| Updates en reservekopieën | Bij elke start: een klaargezette reservekopie terugzetten, dan de database veilig bijwerken (reservekopie, migraties, controles; bij een fout alles terug; een nieuwere database niet openen), en eens per dag een reservekopie (`LokaleApp.Start`, `Databaseupdate`, `Reservekopieen`). Beheer, *Reservekopieën*: maken, controleren, terugzetten, tweede map. Procedure en bewaarschema: [beveiliging.md](beveiliging.md) §4.9 |
| Proef (`--proef <map>`) | Stresstest en knoppentest in de echte app (`Proef.cs`, CI-job `windows-app-proef`): eerst een administratie met twee jaar gegevens via de gewone diensten (`Proefgegevens`: beginbalans, 24 maanden × 20 memoriaalboekingen, een MT940-afschrift met 300 mutaties, 40 UBL-inkoopfacturen); dan het eerste scherm, het beginsaldo op de grootboekkaart 0500 en elke pagina van de administratie (ook kolommenbalans per maand, met vorig jaar en uitgebreid): laadtijd meten, schermafdruk, en met `proef.js` alle schakelaars heen en terug klikken (weergaveknoppen, tabbladen, vinkjes en keuzelijsten in de kop, periode- en rekeningknoppen, groepen open en dicht, *Opnieuw herkennen*), ook snel achter elkaar; tot slot 18 keer snel wisselen tussen zware pagina's. Na elke klik: een fout in beeld (*Er ging iets mis*, `#blazor-error-ui`) of in `fouten.log` (in de proef zonder melding in beeld) is een fout. Verslag met tijden in `proef.txt`, schermafdrukken `proef-*.png` (artefact `windows-app-proef`); afsluitcode 1 bij een fout. Knoppen die iets wijzigen of verwijderen blijven buiten schot. `proef.js` werkt ook in de webapp (via Playwright `page.evaluate`, CSP staat geen ingevoegd script toe). De gegevens zelf: `LokaleAppTests` (klein; vol met `BOEKERHOUDEN_STRESS`, gemeten op SQLite: 481 boekingen 2,7 s, afschrift met 300 mutaties 3,3 s, 40 facturen 0,4 s) |

Nog niet gebouwd: terugkerende facturen vanzelf (zonder klik) maken, versturen per e-mail vanuit het pakket (nu een .eml), Peppol, verkoopfacturen inlezen, facturen per e-mail of uit een map, Peppol, OCR, btw-aangifte en periodes, het RGS-werkboek in de
administratie (nu de RGS-code als tekst bij een nieuwe rekening), en de hulppagina.

### 3.21 Praktijktest: een kwartaal inkoop, verkoop en bank

Zie ook het voorbeeldjaar met de hand uitgerekend: [voorbeeldjaar-2025.md](voorbeeldjaar-2025.md) (`Praktijk/VoorbeeldjaarTests`).

Een verzonnen fietsenhandel (Fietsenhandel De Spaak B.V.) over het eerste kwartaal van 2026, met de bank tot en met
april: `tests/Boekerhouden.Administratie.Tests/Praktijk/`. `Praktijkset` maakt alles uit één bron: 100 inkoopfacturen van
15 leveranciers (UBL en PDF; 21%, 9% en 21% op één factuur, vrijgesteld, verlegd, een dienst uit de EU, creditnota's),
100 verkoopfacturen uit een kassapakket aan 20 klanten (ook binnen de EU, uitvoer naar Zwitserland, creditnota's), de
beginbalans en drie loonjournaalposten, een betaalrekening (CAMT.053 per maand; april twee keer, overlappend) en een
spaarrekening (MT940). De bank zit vol lastige gevallen: verzamelbetalingen, incasso's met een storno en een tweede
poging, sombetalingen met en zonder nummers, deelbetalingen, dubbel betaald en terugbetaald (bij een klant en bij een
leverancier), betaald min creditnota, twee cent te weinig, betalingskorting, een ander IBAN, de Belastingdienst (btw en
loonheffingen met kenmerk), nettolonen, pin, bankkosten, rente, overboekingen tussen de eigen rekeningen via
kruisposten en een onbekende ontvangst. Daarbij rekent de set uit wat er aan het eind moet gelden: de openstaande
posten, de saldi en de btw-aangifte van het kwartaal rubriek voor rubriek.

| Onderdeel | Hoe |
|---|---|
| Automatische test | `PraktijkTests.Een_kwartaal_inkoop_verkoop_en_bank` doet wat een gebruiker doet: inrichten, de inkoop per bestand inlezen (wat blijft staan met de hand boeken), de verkoop inlezen (een nieuwe klant aanmaken), de bank per afschrift inlezen en wat blijft staan meteen verwerken. Daarna: niets meer te verwerken, bank gelijk aan het afschrift (ook de beginstand), debiteuren, crediteuren, vraagposten, kruisposten, loonheffing en nettolonen, de btw-aangifte per rubriek, de aansluitingen, de keten, en de auditfile die als nieuwe administratie dezelfde saldi geeft. Verschillen worden verzameld en samen gemeld. Draait ook op SQLite. |
| Handmatige procedure | `BOEKERHOUDEN_TESTSET=<map> dotnet test tests/Boekerhouden.Administratie.Tests --filter Schrijf_de_testset` schrijft de bestanden (`inkoop`, `verkoop`, `bank`) en `Testprocedure.html`: de stappen met afvinkvakjes, per stap wat het pakket hoort te doen, de mutaties die met de hand moeten en de eindcontrole met de verwachte bedragen. |
| Uitkomst (november 2026) | Inkoop 67 van 100 vanzelf, verkoop 80 van 100 (de rest: de eerste en tweede factuur per leverancier, een hoger bedrag dan gewend, creditnota's en de eerste factuur van een nieuwe klant), bank 23 van de ruim 210 mutaties met de hand (in maart nog 3), elk met het juiste voorstel. Met drie in plaats van twee gelijke keuzes als standaard (december 2026): inkoop 58, verkoop 80, bank 29 met de hand en in april geen. |
| Gevonden en opgelost | Een storno van een incasso had de eigen rekening als tegenpartij en was niet af te letteren (nu: de incassant, en een voorstel om de factuur weer open te zetten); een ingelezen verkoopfactuur aan een klant buiten de EU werd 0% (rubriek 1e) in plaats van uitvoer (3a); de beginbalans op de dag van de eerste bankmutatie telde niet mee in de beginstand; het leergeheugen begon bij een factuur met twee btw-tarieven steeds opnieuw te tellen (nu de rekening van de grootste regel, de btw-code alleen bij één code). |

## 6. Open vragen

1. **Btw-tarieven en -rubrieken** zijn opgenomen zoals in 2026 (21%, 9%, 0%). Controleer de rubrieken van het
   aangifteformulier bij plakje A10.
2. **Drempel voor automatisch verwerken**: standaard drie bevestigingen (de vierde factuur gaat vanzelf), op
   kantoorniveau en per administratie in te stellen, net als de bandbreedte en de adrescontrole.
3. **Directe bankkoppeling**: welke aanbieder (kosten per rekening per maand), en wanneer?
4. **Hosting voor ondernemers** (AD2): VPS in Nederland, tweestapsverificatie verplicht, back-up buiten de
   server. Een besluit is nodig vóór "later".
