# Sifer (codenaam Boekerhouden) – werkafspraken

De productnaam is **Sifer** (Fries voor cijfer): in alles wat de gebruiker ziet. Projecten, namespaces, databases,
cookies en de gegevensmap van de Windows-app (`%LOCALAPPDATA%\Boekerhouden\Administratie`) heten bewust nog
*Boekerhouden*: hernoemen levert de gebruiker niets op en zou bestaande gegevens en sessies kwijtraken.

Eigen applicatie voor het samenstellen van jaarrekeningen en het opstellen van winstaangiften
(BV klein en eenmanszaak; later BV micro en VOF). Ontwerp en besluiten: `docs/onderzoek/`
(start bij `docs/onderzoek/README.md`; roadmap in plakjes: §8.4).

**Verder gaan in een nieuwe sessie?** Lees `docs/overdracht.md`: stand van zaken, wat nog openstaat, de werkwijze met
de gebruiker (plakjes, CI-controle na elke push, schermafbeeldingen voor en na) en valkuilen. Het administratiepakket
staat in `docs/administratie/README.md`.

## Bouwen en testen

```bash
dotnet build Boekerhouden.slnx
dotnet test Boekerhouden.slnx
dotnet format Boekerhouden.slnx --verify-no-changes   # opmaak/stijl
dotnet run --project src/Boekerhouden.Server           # webapp op http://localhost:5080
dotnet run --project src/Boekerhouden.Server -- --demo   # idem, gevuld met demo-account, RGS en klanten (README)
dotnet run --project src/Boekerhouden.Administratie    # administratiepakket op http://localhost:5090
dotnet run --project src/Boekerhouden.Cli -- controleer tests/Fictief/bv-voorbeeld-bakkerij/saldibalans-2025.csv
dotnet run --project src/Boekerhouden.Cli -- herken testdata/factuur.pdf --leer 4500 I21   # inkoopfactuur herkennen
dotnet run --project src/Boekerhouden.Lezer -- --proef   # kan het aparte leesproces hier echt nergens bij? (procedures §5)
dotnet ef migrations add <Naam> --project src/Boekerhouden.Data --output-dir Migraties   # na een modelwijziging
dotnet ef migrations add <Naam> --project src/Boekerhouden.Administratie --context AdministratieDbContext --output-dir Data/Migraties   # idem, administratiepakket
dotnet ef migrations add <Naam> --project src/Boekerhouden.Administratie --context SqliteAdministratieDbContext --output-dir Data/MigratiesSqlite   # en voor SQLite (Windows-app)
BOEKERHOUDEN_TEST_SQLITE=1 dotnet test tests/Boekerhouden.Administratie.Tests   # administratiepakket op SQLite
BOEKERHOUDEN_TESTSET=/tmp/testset dotnet test tests/Boekerhouden.Administratie.Tests --filter Schrijf_de_testset   # praktijkset + stappenlijst voor handmatig testen
scripts/ui/herstart.sh && node scripts/ui/schermafbeeldingen.js /tmp/schermen voor   # browsercontrole en schermafbeeldingen
scripts/ui/herstart.sh && node scripts/ui/kolombreedte.js /tmp/kolommen [1280]   # kolommen slepen: valt er iets buiten de tabel?
node scripts/ui/kolommeten.js [rijen]   # kolommen.js zonder de app: past alles, wordt er minder gemeten
node scripts/ui/viewerwissel.js [wissels]   # factuurviewer.js zonder de app: snel wisselen, blijft er iets hangen of achter
dotnet build src/Boekerhouden.App.Voorbeeld && scripts/ui/app-voorbeeld.sh   # app voor ondernemers: ontwerpbord op http://localhost:5100/ontwerp.html
node scripts/ui/app-schermen.js /tmp/app [licht|donker|beide] [schaal]   # schermafbeeldingen van de app (elk scherm, vegen, rollen, het bord)
```

Warnings zijn errors (`TreatWarningsAsErrors`). In cloudsessies installeert `.claude/hooks/session-start.sh`
de .NET 10 SDK, Tesseract (OCR-terugval; zonder Tesseract slaan die OCR-tests over; de PaddleOCR-modellen komen uit het NuGet-pakket) en PostgreSQL, met rol en database `boekerhouden` (wachtwoord `boekerhouden-dev`).
`Boekerhouden.Server.Tests` en `Boekerhouden.Administratie.Tests` maken per testklasse een eigen database aan en ruimen die op; een andere
server kies je met `BOEKERHOUDEN_TEST_DB` (bijv. `Host=...;Username=...;Password=...`). De server past
migraties bij het starten zelf toe. Tests tegen het echte RGS-werkboek draaien alleen als
`BOEKERHOUDEN_RGS_WERKBOEK` naar het bestand wijst (het werkboek staat niet in git).

## Structuur

- `src/Boekerhouden.Domain` – domein (saldibalans, bedragen en `BedragParser`; `Rgs/`: RGS-codes, boom en selectie per
  rechtsvorm; `Rubricering/`: proefbalans per post met omslag en saldering per eigen post, voorstellen; `Correcties/`: boekingscontrole (C08),
  effect op resultaat en eigen vermogen, gecorrigeerde saldi; `Doorlezen/`: signalen bij het doorlezen; `Rapport/`: rapportmodel en `RapportOpbouw` voor balans, W&V
  en specificaties, `RapportVariabelen` voor `{boekjaar}` e.d. in teksten, `Samenstellingsverklaring` voor de BV); geen I/O.
- `src/Boekerhouden.Boekhouding` – domein van het **administratiepakket** (ontwerp: `docs/administratie/README.md`), geen I/O:
  `Grootboek/` (rekeningschema met RGS-code en functie, dagboeken, journaal, grootboekkaart, proefbalans, balans en W&V; `Afsluiting` = afgesloten perioden; `Journaalzoeker` = zoeken in het journaal; `Dagboekoverzicht` = per dagboek wat er geboekt is, voor Overzichten › Dagboeken),
  `Activa/` (vast actief, afschrijvingsplan, desinvestering, activastaat; `Privegebruik` = privégebruik per vervoermiddel en de controle op de btw privégebruik), `Vpb/` (fiscale positie van een BV: fiscale indeling per rekening, tarieven per jaar, `Fiscalepositie`),
  `Btw/` (btw-codes met soort en tarief, koppeling met de aangifterubrieken, tarieven per datum, aangifte berekenen), `Relaties/` (IBAN, btw-nummer, namen vergelijken), `Facturen/` (facturen boeken,
  openstaande posten), `Bank/` (MT940, CAMT.053, bankboekingen), `Afletteren/`, `Regels/` (verwerkingsregels, leergeheugen,
  advies), `Herkenning/` (factuurtekst, UBL, leverancier herkennen, inkoopvoorstel) en `Beginbalans/` (de balans uit de tekst van een jaarrekening, rekening voorstellen), `Loon/` (loonjournaal en de koppeling met het rekeningschema), `Verkoop/` (verkoopfactuur, nummering per jaar,
  betalingskenmerk, btw-controle en vermeldingen, factuurontwerp, UBL schrijven, terugkerende planning, inlezen) en
  `Auditfiles/` (XAF 3.2 schrijven, XAF 3.x/4.0 lezen en controleren).
- `src/Boekerhouden.Documenten` – documenten van buiten lezen voor de herkenning: tekst uit PDF (PdfPig, als `Tekstwoord`en
  met hun plek), UBL als los bestand of als bijlage, OCR van scans en foto's (`PaddleOcr` = PaddleOCR-modellen via RapidOcrNet/ONNX Runtime, de modellen in `models/v5` naast de app; anders `TesseractOcr` als eigen proces; `UitgesteldeOcr` = de modellen pas laden bij de eerste scan; `OcrLezer`), een foto eerst tot scan maken (`Fotoverbetering`, SkiaSharp: rechtop, grijs, contrast, rechtzetten), een stapel in losse PDF's splitsen (`PdfStapel`), een PDF-rekeningafschrift lezen (`PdfBankafschrift`, naar MT940 met `Mt940Schrijver`); de balans uit een jaarrekening (`PdfJaarrekening`); het loonjournaal uit een salarispakket (`PdfLoonjournaal`); begrensd (grootte, pagina's), XML altijd zonder DTD; vooraf een virusscan met ClamAV (clamd),
  *fail closed*. Beveiliging en besluiten B1–B5: `docs/administratie/beveiliging.md`.
- `src/Boekerhouden.Lezer` – het aparte leesproces (`Sifer.Lezer`, naast de app): leest één document van buiten en stopt; sluit zich af (`Linuxafscherming` = Landlock en seccomp, `Windowsafscherming` = lage betrouwbaarheid; de job zet de app). De kant van de app zit in
  `Boekerhouden.Documenten/Lezen` (`IDocumentlezer`; `Leesproces` = met voorraad, grenzen en fail closed, `Lezerproces` = één proces, `Leesbericht` = het protocol, `DirecteLezer` = zonder apart proces, alleen voor tests, de Cli en het leesproces zelf). Een dienst opent nooit zelf een PDF, foto of Excel. Beveiliging §4.15.
- `src/Boekerhouden.Administratie` – Blazor Server-app van het **administratiepakket** (eigen database
  `boekerhouden_administratie`): `Data/` (entiteiten, `AdministratieDbContext` met query filter per administratie en in PostgreSQL Row Level Security als tweede slot (`Rijbeveiliging` = interceptor die de geopende administratie, het overzicht of een systeemtaak per verbinding doorgeeft; `Rijbeveiligingsregels` = de SQL, een nieuwe tabel met `AdministratieId` krijgt de regel in zijn migratie; migraties en testhulp buiten de app om zetten `Systeemtaak`), `GeldendeRegelsVan` (saldo per rekening tot een datum, EXISTS) en `GeldendeRegelsInPeriode` (korte periode of alle rekeningen, IN), nooit een join van regels en boekingen met één rekening en een datum (kwadratisch in SQLite); `SqliteAdministratieDbContext` met een eigen lower() zoals .NET (`Tekstfuncties`),
  migraties met triggers die boekingen en het log onwijzigbaar maken), `Diensten/` (`Toegang` = de enige weg naar de
  gegevens van een administratie, met rechten per lidmaatschap; administraties, grootboek en boeken met hash-keten,
  gebruikers, tweestapsverificatie en passkeys, wijzigingslog; `AansluitingDienst` = saldo-aansluitingen; `OverzichtDienst` = grootboekkaart en kolommenbalans naar Excel en PDF; `InkoopDienst` = inlezen met virusscan, voorstel en
  (automatisch) boeken en de kopie in de documentmap; `VerkoopDienst` = verkoopfacturen: concept, definitief (nummer, boeking, debiteuren), crediteren; `FactuuropmaakDienst` = lay-out van de verkoopfactuur, PDF, e-factuur (UBL) en e-mail (.eml); `AbonnementDienst` = terugkerende verkoopfacturen; `VerkoopimportDienst` = verkoopfacturen uit een ander pakket inlezen; `StapelDienst` = één PDF met veel facturen in losse facturen knippen (stapel splitsen) en doorzetten naar inkoop of verkoop; `BankDienst` = afschriften inlezen (saldo, aansluiting, dubbel), afletteren en op rekening boeken; `AuditfileDienst` = boekjaar als auditfile (XAF) en een auditfile inlezen als nieuwe administratie; `MeeneemDienst` = alles van een administratie downloaden als zip (vertrek van een klant): facturen, overzichten, auditfiles en elke tabel als JSON, met `Zipschrijver`/`Zipuitvoer` in `Meeneembestand.cs` (asynchroon naar de browser), een nieuwe tabel gaat vanzelf mee; `AdministratieDienst` = administraties, archiveren (kantoor en beheerder) en verwijderen (beheerder); `BeginbalansDienst` = beginbalans uit de jaarrekening-PDF van vorig jaar; `LoonjournaalDienst` = loonjournaal uit het salarispakket (PDF) inlezen en de rekeningen koppelen; `ConceptDienst` = inkoopfactuur of bankmutatie tussentijds bewaren; `DashboardDienst` = dashboard met widgets per gebruiker; `SessieDienst` = waar iemand is ingelogd, hoe lang dat mag en het beëindigen ervan (tabel `Sessies`); `InrichtingDienst` = relaties, regels en instellingen van een
  administratie; `KantoorDienst` = kantoorinstellingen, alleen beheerder; `BtwDienst` = btw-tabel (codes met soort en tarief, tarieven per datum), wijzigen alleen beheerder; `BtwaangifteDienst` = btw-aangifte per periode, vastleggen, rondrekening en aansluiting; `VpbDienst` = fiscale positie (vennootschapsbelasting) van een BV, aanpassingen en fiscale indeling van rekeningen; `PeriodeDienst` = perioden afsluiten en heropenen; `ActivaDienst` = vaste activa en afschrijvingen; `KostenplaatsDienst` = kostenplaatsen (per administratie aan te zetten bij Instellingen › Verwerken): beheren, de controle bij boeken en het overzicht per kostenplaats; `ZoekDienst` = het zoekvenster (Ctrl+K), ook met acties; `AfsluitDienst` = periode afsluiten als stappenplan; `InleesDienst` = overal slepen: herkent afschrift, loonjournaal, verkoop- of inkoopfactuur en leest in de juiste werklijst in; `KantooroverzichtDienst` = de werklijst op de startpagina, over alle administraties tegelijk; `Administratiemenu` = de zijbalk per groep (icoon per regel, Inrichting inklapbaar via `Zijbalkstand`) en de tabbladen (`Tabgroepen`: wat onder één regel valt, bijv. Inkoop te verwerken/geboekt); `Meldingen` = de bevestiging linksonder met "Ongedaan maken" of een link (scoped, `Meldingenhouder` in de layout; een pagina die na een lange stap al bij een andere administratie is (`Hier(administratie)`), meldt de uitkomst zo); `Inleesvoortgang` = de inleesronde en de kaart rechtsonder (scoped): `Lees` draait de ronde los van de pagina, één tegelijk, wat erbij komt sluit aan, het zware werk in `Task.Run`; `Bestandskeuze` = de bestanden die sleepvlak.js bij het kiezen vasthield; `Bestandoverdracht` = bestanden naar een andere pagina, met een rij per doel (loonjournaals naar het memoriaal); `Werkomgeving` = webapp of lokaal),
  `Lokaal/` (`LokaleApp` = samenstelling voor de Windows-app: SQLite, lokale gebruiker zonder inloggen; `Werkwijze` = alleen, kantoorserver of werkplek; `Kantoorserver` = de webapp op het SQLite-bestand voor de andere pc's op kantoor, met eigen certificaat en inloggen met de sleutel van een gekoppelde werkplek (`ApparaatDienst`); `Werkplekverbinding` = de kant van de werkplek; `Eenmalig` = één Sifer tegelijk: het slot, bestanden doorgeven aan de eerste, wachten bij opnieuw starten; `Bestandsrij` = de rij van bestanden uit Windows in het venster (bundelen, opnieuw proberen, opgeven met een melding); `Bestandslevering` = die bestanden in stukken aan de pagina geven (`openen.js`); `Bestandskoppeling` = Openen met in het register, alleen bij een verschil; `Viewerhouder` = één losse factuurviewer, het volgende document in hetzelfde venster (`IViewervenster`); `Origineelkopieen` = kopieën van geopende originelen in een eigen map, na een dag weg), `Identiteit/` (inloggen, beveiligingsheaders,
  tweestap verplicht voor de beheerder; `Stempelcontrole` = de cookiecontrole: stempel, sessie en, op de kantoorserver, de werkplek; `Sessieplek` = land en soort apparaat van een inlog, `Landen` = de landenlijst in de app (`landen.gz`, bijwerken met `scripts/landenlijst.py`): een signaal, geen slot; `Sessieactiviteit` = werken in een open scherm houdt de sessie in leven; `EenmaligeCode` = een code uit de app werkt één keer; `VeelgebruiktWachtwoordValidator` = sterkte in plaats van verplichte tekens; `TweestapVerplicht` = een tweede stap voor iedereen; `Sleutelbescherming` = de Data Protection-sleutels versleuteld: certificaat (`Sleutels:Certificaat`), anders DPAPI op Windows, anders start een server niet; trekt bij het starten oude leesbare sleutels in; `Passkeybeleid` = alleen passkeys voor kantoor en beheerder, met een nooduitgang op de server; `Inlogmoment` = inlogmethoden wijzigen kort na het inloggen), `Components/` (schermen; accountpagina's statisch, de rest interactief; `Gedeeld/Typpauze` = wachten tot het typen stopt en de vorige zoekopdracht afbreken).
  Negatieve toegangstests horen bij elke dienst. Geen inline scripts (CSP): JavaScript als los bestand in `wwwroot/`
  (`thema.js` = licht/donker en dichtheid, `vormgeving.css` = de huidige uitstraling (wit inhoudsvlak, zijbalk met iconen en aantallen, Te doen, broodkruimel, animaties; zonder dit bestand is het de vorige), `donker.css` = de donkere kleuren; `factuurviewer.js` = de PDF-viewer met gebied aanwijzen, ruimt bij stoppen alles op, één viewer per element, stoppen breekt het openen af (`externLeeg` = melding in de losse viewer; `Gedeeld/Viewerbron` = welk document de LosseViewer toont; `Gedeeld/Viewerkoppeling` = een koppeling die te laat terugkomt meteen sluiten); `factuurontwerp.js` = blokken slepen in de factuurontwerper; `kolommen.js` = kolombreedtes slepen (nooit smaller dan de inhoud; breder neemt eerst van de omschrijving), tabellen passend houden en de vaste kop (`AdministratieKader KopVast`); onthoudt de metingen per kolom, breedte en paginastand; `rekeningkeuze.js` = het rekeningveld selecteren; `sleepvlak.js` = sleepvlak oplichten, de gekozen bestanden vasthouden voor de ronde, hoogstens 250 per keer (de rest via openen.js); `openen.js` = bestanden uit Windows of losgelaten buiten een vrij sleepvlak: een rij per administratie, één levering tegelijk naar overal inlezen, het sleepvlak of het auditfileveld, nooit zelf wegnavigeren (melding met knop of Verwerpen); pdf.js staat in `wwwroot/lib/pdfjs`, Apache-2.0).
- `src/Boekerhouden.Administratie.Windows` – de Windows-app voor de tests: WinForms met BlazorWebView (dezelfde
  schermen, geen webserver), SQLite in `%LOCALAPPDATA%`, geen inloggen; als kantoorserver start hij de webapp in zijn
  eigen proces en is het venster (`Kantoorvenster`, WebView2) een werkplek van die server, net als op de andere pc's
  (`Werkplekopslag` = de sleutel van de werkplek, DPAPI; `Startkeuze` = de keuze bij de eerste start; `Vensterstijl` = titelbalk in de kleur van de app, geen browsermenu, F5 en statusbalk, het script voor het thema; `Vensterplek` (in `Lokaal/`) = plek en maat van het venster onthouden; `Openen` = bestanden openen vanuit Windows (Openen met, dubbelklik) via `Bestandsrij` en `Bestandslevering`; `ViewerVenster` = de losse viewer, toont zonder de focus te nemen en haalt hem terug als hij geminimaliseerd is). Bouwt op Linux (`EnableWindowsTargeting`),
  draait alleen op Windows. `scripts/maak-windows-app.ps1` / `.sh` maken de zip; de CI ook, en start hem op Windows.
- `src/Boekerhouden.App.Schermen` – de schermen van de **app voor ondernemers** (ontwerp: `docs/administratie/mobiele-app.md`):
  Razor-componenten zonder ASP.NET Core, zodat de app (MAUI Blazor Hybrid, nog niet gebouwd) ze ook kan tonen. `Gegevens/`
  (`Modellen` = de antwoordmodellen voor de klant, `IAppGegevens` = straks de API, `Voorbeeldgegevens` = verzonnen gegevens
  met vier administraties: bank en bonnen, alleen uploaden, alleen inzien, alleen aanleveren; `Rechten` en `Tabbladen` per
  rol en werkwijze; `AppStand` = gekozen administratie, stipjes, melding met ongedaan maken, voorkeuren (vegen); `Apparaat` =
  camera-toestemming en de kiezers van het systeem (`IApparaat`, `VoorbeeldApparaat`); `Scansessie` = de pagina's van een
  zending met hoeken, draaiing en filter), `Onderdelen/` (kaders,
  tabbalk, lijsten, blad, keuzes, grafieken, `Scherm` = basis van een pagina, `Uploadkeuze` = foto maken, uit foto's of uit bestanden, `Veegweergave`), `Paginas/` (welkom t/m apparaten; `BankPagina` in het eigen gezicht
  van Sifer (niet lijken op een bestaande bank-app), met vegen; `Scannen` met toestemming, `Bijsnijden`, `VegenPagina`), `wwwroot/app.css` (eigen stylesheet in de huisstijl, licht en donker, alle bewegingen) en `beweging.js`
  (bedragen optellen, vegen, rekeningen, bijsnijden met loep). `src/Boekerhouden.App.Voorbeeld` toont ze in de browser (poort 5100, vaste klok 19-12-2026,
  zonder vooraf renderen zoals de app) met het ontwerpbord `wwwroot/ontwerp.html`; tests in `tests/Boekerhouden.App.Tests`.
- De database bestaat in twee smaken: PostgreSQL (`Data/Migraties`) en SQLite (`SqliteAdministratieDbContext`,
  `Data/MigratiesSqlite`). Na een modelwijziging in het administratiepakket beide migraties maken.
- `src/Boekerhouden.Huisstijl` – gedeelde huisstijl van beide apps (Bootstrap, `app.css`, logo) onder
  `_content/Boekerhouden.Huisstijl/`; `uitstraling.css` (als laatste geladen) = lettertype van het systeem (Segoe UI op Windows, Apple op de Mac), IBM Plex Sans (`fonts/`, OFL) als terugval,
  accentkleur (inktblauw, met roest als enige warme accent), donkere kopbalk, tabelkoppen, overgangen en kleine animaties (met `prefers-reduced-motion`); `iconen.svg` = de iconenset
  (Phosphor regular, MIT), te gebruiken via `<Icoon Naam="..." />`; geen losse tekens als ‹ › × ↻ → als icoon of in een knop.
- `src/Boekerhouden.Import` – importsjabloon (.xlsx/.csv) inlezen en controleren (I1–I6, I11), sjabloon genereren,
  het officiële RGS-werkboek lezen (`RgsWerkboekLezer`).
- `src/Boekerhouden.Cli` – opdrachtregel om sjablonen te maken en bestanden te controleren.
- `src/Boekerhouden.Data` – EF Core + PostgreSQL: entiteiten, Identity (gebruikers, rollen), migraties (`Migraties/`).
- `src/Boekerhouden.Server` – Blazor Server-app: `Diensten/` (klanten, dossiers, import met I7/I9/I10, gebruikers,
  wijzigingslog, rubriceren, correcties, werkprogramma en review, doorlezen en bespreekpunten, bijlagen, signalen, kantoor en huisstijl, rapport en
  presentatie per klant, grondslagen; `DossierSaldi` = saldi van een dossier na correcties, met vorig jaar;
  `Jaarversies` = instellingen die gelden vanaf een boekjaar, nooit met terugwerkende kracht), `Werkprogramma/` (het meegeleverde standaardwerkprogramma), `Grondslagen/` (de
  meegeleverde bibliotheek: algemene toelichting en grondslagen, commercieel en fiscaal, met `{naam}` e.d.), `Identiteit/` (inloggen, wachtwoordbeleid), `Components/` (schermen; `Layout/HoofdLayout` = kopbalk met Klanten, Beheer en het gebruikersmenu, `BeheerLayout` = menu links bij beheer; accountpagina's statisch,
  de rest interactief; `Rapportweergave/` = het rapport als bewerkbare viewer, dezelfde component rendert de PDF),
  `wwwroot/navigatie.js` (werkprogramma en rapport openen op dezelfde post),
  `Demo/` (`--demo`: vult account, RGS-werkboek en klanten uit `tests/Fictief/` en `testdata/demo/`),
  `Export/` (correcties naar Excel en PDF; `BespreekverslagHtml` = bespreekverslag als PDF; `RapportHtml` = stijl en A4-document van het rapport; `PdfDienst` maakt
  PDF's met Edge/Chromium zonder venster, instellingen in sectie `Pdf`).
- `tests/` – xUnit-tests; `tests/Fictief/` – verzonnen testklanten (met `genereer.py`); `tests/Gedeeld/` – gedeelde
  testhulp, o.a. een klein uittreksel uit RGS 3.8 (`RgsTestWerkboek`).
- Pakketversies centraal in `Directory.Packages.props`; build-instellingen in `Directory.Build.props`.

## Regels

- **RGS is het rubriekenschema** (docs §12): koppel aan RGS-codes, wijzig of verzin geen codes; eigen indeling via
  eigen posten en namen. Het officiële werkboek en de taxonomie komen niet in de repository.
- **Nooit klantgegevens in de repository**: geen echte saldibalansen, rapporten, namen, adressen of
  bedragen van klanten. Echte referentiebestanden blijven buiten git (`/testdata/` staat in `.gitignore`).
  Testdata is verzonnen (`tests/Fictief/`).
- **Geen verwijzingen naar bestaande samenstelpakketten of leveranciers** in code, documentatie of commitberichten.
- **Bedragen**: altijd `decimal` (nooit `double`/`float`). Tekenconventie: debet positief, credit negatief.
  Opslaan en loggen exact; tonen in hele euro's (`Bedragen.Heel`), en sommen afronden met `Afronding.OpHeleEuros`
  zodat totalen blijven sluiten.
- **Rustige uitstraling** (docs §5.2): één regel per item, details (codes, bron, pad) in de tooltip, geen gekleurde
  badges of rode bedragen; status als `.status` (grijs; `.fout`/`.let-op` alleen als het nodig is), bij een lijst met een levensloop als `<Statusstip>` (bolletje), een lege lijst als `<LegeStaat>` met de knop om te beginnen, een formulier in `<Formulierblok>`ken met een `<Opslaanbalk>`, meerdere regels tegelijk met vinkjes en een `.actiebalk` (`Bulk.Voer`), bevestigingen
  klein of in `.bericht`; actieknoppen op regels pas bij aanwijzen; zelden gebruikte opties achter een schakelaar; hoogstens een paar knoppen naast elkaar in de kop van een scherm, en acties die bij elkaar horen achter één knop met menu (`.knopmenu`, bijv. *Nieuw van deze* op een verkoopfactuur). Controleer bij elke nieuwe knop of het scherm rustig blijft. Geen uitlegteksten op de schermen: uitleg hoort in de documentatie
  (`Components/Pages/Hulp.razor`, `/hulp`), bereikbaar via het vraagteken rechtsonder: dat toont eerst de korte uitleg van de pagina (`Paginahulp`, een paar punten per pagina; nieuwe pagina's krijgen er een) met een link naar het hoofdstuk (`Hulpsectie`).
- **Taal**: domeinnamen, meldingen en documentatie in het Nederlands (bijv. `Saldibalans`, `Grootboeknummer`).
- **Wijzigingslog**: elke handeling die gegevens wijzigt, logt via `AuditDienst` (wie, wat, onderwerp).
- **Elke wijziging met tests**; bestaande tests blijven groen. Werk in kleine plakjes (zie `docs/onderzoek` §8.4).
- **Licenties**: alleen open-source pakketten (MIT/Apache e.d.). `SixLabors.Fonts` niet ophogen naar 2.x of
  hoger (andere licentie); controleer de licentie van nieuwe pakketten vóór toevoegen.
- **Pakketten en bouwstraat** (beveiliging §4.10): na een nieuw of ander pakket `scripts/lockbestanden.sh` draaien en de
  lockbestanden meecommitten (de CI maakt er met `scripts/onderdelenlijst.py` de onderdelenlijst van), ook `packages.win-x64.lock.json` (CI en Windows-app herstellen in locked mode); pakketten alleen van nuget.org (`nuget.config`); actions in de CI op een
  commit-SHA, nooit op een label; de CI houdt `permissions: contents: read` (`BouwstraatTests`).
