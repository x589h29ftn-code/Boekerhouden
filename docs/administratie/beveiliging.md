# Beveiliging van het administratiepakket

*Stand van zaken: 26 oktober 2026; besluiten B1–B5 in §7. Bijgewerkt 20 december 2026 met de lessen uit aanvallen van
2025–2026 (§4.14), en op 22 december 2026 met het aparte leesproces (§4.15).*

Een administratiepakket bevat de hele financiële huishouding van een onderneming:

- bankmutaties, facturen en IBAN's;
- namen en adressen, en daarmee persoonsgegevens (AVG);
- straks ook toegang van ondernemers via internet.

Dit hoofdstuk beschrijft wat er kan misgaan, wat gebruikelijk is bij online boekhoudpakketten, en welke maatregelen
we nemen, per fase:

- **fase 1**: alleen op kantoor (besluit AD2), zoals de samenstel-app;
- **fase 2**: online voor ondernemers.

De maatregelen bouwen voort op de samenstel-app ([§7.8 onderzoek](../onderzoek/07-technische-architectuur.md#78-inloggen-rechten-en-beveiliging)).

## 1. Wat beschermen we, en tegen wie?

| Wat | Waarom gevoelig |
|---|---|
| Boekhouding (journaal, facturen, bank) | Bedrijfsgeheim. Moet **juist en volledig** blijven: de Belastingdienst en de jaarrekening steunen erop |
| Persoonsgegevens | Namen, adressen, IBAN's, soms gegevens van particulieren (zoals een factuur op naam van een persoon). Vallen onder de AVG |
| Documenten (facturen, bonnen) | Bevatten alles hierboven, en zijn een **aanvalsroute**: een upload kan kwaadaardig zijn |
| Inloggegevens en bankkoppeling | Daarmee kan iemand alles inzien |

| Bedreiging | Voorbeeld | Kans (fase 1 / fase 2) |
|---|---|---|
| **Factuurfraude** | Een "leverancier" stuurt een factuur met een ander IBAN, of een valse factuur van een bestaande leverancier | middel / **hoog** |
| **Inloggen met gestolen wachtwoord** | Phishing, of een wachtwoord dat ergens anders is gelekt (*credential stuffing*) | laag / **hoog** |
| **Bij een andere administratie kijken** | Een ondernemer verandert een ID in de adresbalk en ziet de cijfers van een andere klant | – / **hoog**, met de grootste impact |
| **Kwaadaardige upload** | Een PDF of XML die de lezer laat vastlopen, geheugen opvreet of bestanden van de server probeert te lezen (XXE) | laag / middel |
| **Ransomware of diefstal** | De server-pc wordt versleuteld of gestolen | middel / middel |
| **Fout of manipulatie in de boekhouding** | Achteraf een geboekte factuur wijzigen, boekingen verwijderen | middel / middel |
| **Onbedoeld lekken** | Klantgegevens in logbestanden, in git of in een AI-dienst | middel / middel |
| **Kwetsbaar onderdeel** | Een lek in een gebruikt pakket (NuGet) of in de server | laag / middel |

## 2. Wat is gebruikelijk voor zo'n pakket?

Gangbare online boekhoudpakketten in Nederland doen in het algemeen het volgende:

1. **Tweestapsverificatie**, voor iedereen verplicht of sterk aangeraden (authenticator-app; steeds vaker
   *passkeys*).
2. **Hosting in Nederland of de EU**, in een gecertificeerd datacenter, met versleutelde opslag en back-ups op
   een tweede locatie.
3. **Een ISO 27001-certificaat en/of een ISAE 3402 type II- of SOC 2-rapport** van een onafhankelijke
   auditor, zodat accountants en klanten kunnen steunen op de beheersing.
4. **Een verwerkersovereenkomst** met elke klant, een privacyverklaring en een procedure voor datalekken.
5. **Jaarlijkse pentest** en een *responsible disclosure*-regeling (`/.well-known/security.txt`).
6. **Onwijzigbare boekingen** met een doorlopende audit trail (fiscale bewaarplicht en controleerbaarheid), en
   een export als **XAF-auditfile**.
7. **Een bankkoppeling via een PSD2-vergunninghouder**: alleen meelezen, met toestemming die na een vaste
   termijn opnieuw gegeven moet worden.
8. **Rechten per gebruiker en per administratie**, en signalen bij afwijkende IBAN's en dubbele facturen.

Voor een klein kantoor is een certificaat (punt 3) in het begin niet nodig. Omdat het er op termijn mogelijk wel
komt (B4), volgen we nu al dezelfde maatregelen en leggen we ze vast met bewijs (§4.13). Dan is een certificaat of
rapport later vooral een kwestie van laten toetsen.

## 3. Wettelijk kader

| Regel | Wat het voor ons betekent |
|---|---|
| **AVG** | Bij het voeren van de administratie van een klant is het kantoor meestal **verwerker** en de ondernemer **verwerkingsverantwoordelijke**, dus een verwerkersovereenkomst per klant. Verder: verwerkingsregister, dataminimalisatie (geen BSN, geen kopie-ID), beveiliging "passend bij het risico" (art. 32), en een **datalek binnen 72 uur melden** bij de Autoriteit Persoonsgegevens (art. 33) |
| **Fiscale bewaarplicht** (art. 52 AWR) | **7 jaar** bewaren, in een vorm die binnen redelijke tijd te controleren is. Boekingen mogen daarom niet ongemerkt veranderen, en de administratie moet te exporteren zijn (XAF-auditfile) |
| **Btw-aftrek** | Alleen met een factuur **op naam van de onderneming**, met de verplichte gegevens. Het pakket gaat na of de naam van de onderneming op de factuur staat (`OpEigenNaam`), maar houdt automatisch verwerken daarom niet tegen: de naam op de factuur wijkt in de praktijk vaak af (handelsnaam, afkorting) zonder dat er iets mis is (besluit gebruiker, oktober 2026) |
| **Wwft en de NVKS** (kantoor) | De beroepsregels van het kantoor: toegangsbeheer, vertrouwelijkheid en dossiervorming. Dezelfde maatregelen dekken dit |
| **NIS2 / Cyberbeveiligingswet** | Niet van toepassing op een kantoor van deze omvang. Gebruik het wel als checklist |

## 4. Maatregelen per onderdeel

Legenda:

- ✅ gebouwd;
- **F1** nodig vóór gebruik op kantoor (vanaf plakje A6);
- **F2** nodig vóór de ondernemers online gaan.

### 4.1 Inloggen en sessies

| Maatregel | Fase |
|---|---|
| Wachtwoorden van 12 tot 128 tekens, gehasht met PBKDF2 (Identity), en lockout na 5 pogingen. Geen verplichte hoofdletters, cijfers of leestekens (die maken "Welkom2026!"), wel een schatting van hoeveel pogingen het raden kost (`zxcvbn`, zonder internet, met 30.000 veelgebruikte wachtwoorden uit lekken, namen en jaartallen, aangevuld met Nederlandse woorden en de naam en het e-mailadres van de gebruiker). Een tijdelijk wachtwoord van de beheerder geldt 3 dagen | ✅ (`VeelgebruiktWachtwoordValidator`, `WachtwoordsterkteTests`) |
| **Tweestapsverificatie** (B1) met een authenticator-app (TOTP) **én passkeys** (WebAuthn: vingerafdruk, gezichtsherkenning of een beveiligingssleutel; bestand tegen phishing). De gebruiker kiest. Herstelcodes worden eenmalig getoond. Verplicht voor iedereen in de webapp: voor de beheerder de app (daarnaast mag een passkey), voor ieder ander een passkey of de app. Elke code uit de app werkt één keer (`EenmaligeCode`) | ✅ (A6b; december 2026 voor iedereen: `TweestapVerplicht`, `TweestapTests`) |
| **Rate limiting** op inloggen, per IP en per account (ASP.NET Core `RateLimiter`), tegen credential stuffing. Wachtwoord vergeten bestaat niet: herstellen doet de beheerder | ✅ (`Inlogrem`) |
| Controle tegen **gelekte wachtwoorden**: de offline lijst zit in de schatting hierboven. Een dienst met alle bekende lekken (*k-anonymity*: alleen de eerste 5 tekens van de hash gaan naar buiten) is een keuze bij online gaan | ✅ offline; dienst open |
| **Uitnodigen met een eenmalige link** die na 48 uur verloopt, in plaats van een tijdelijk wachtwoord (online) | F2 |
| Sessies verlopen na een uur zonder iets te doen en altijd na 12 uur (`Sessie:InactiefMinuten` 5–720, `Sessie:MaximaalUren` 1–24). Ook een openstaand scherm logt dan uit; klikken en typen telt als werken, een scherm dat alleen openstaat niet. Niet op de kantoorserver en in de Windows-app: daar vergrendelt Windows de pc | ✅ (`SessieDienst`, `Sessieactiviteit`, `SessieTests`) |
| **Sessies op de server**: achter elk cookie staat een sessie in de database. Uitloggen, *Overal elders uitloggen* of *Uitloggen* door de beheerder maakt het cookie direct waardeloos, ook een kopie ervan. Bij *Beveiliging* ziet de gebruiker waar hij is ingelogd (browser, systeem en land) | ✅ (`SessieDienst`) |
| **Waar komt iemand vandaan**: zie hieronder | ✅ (`Landen`, `Sessieplek`) |
| **Opnieuw bevestigen** voor gevoelige handelingen: IBAN van een relatie en toegang herstellen (met het wachtwoord) en inlogmethoden wijzigen en alles van een administratie downloaden (kort na het inloggen, `Inlogmoment`). Nog niet: één auditfile, regels voor automatisch verwerken en rechten | Deels ✅, rest F2 |
| Een e-mail bij inloggen vanaf een nieuw apparaat | F2, met het versturen van e-mail; de melding in Sifer is er |
| Inloggen geslaagd en mislukt, en geweigerde toegang (iemand opent een administratie waar hij niet bij hoort), in het wijzigingslog | ✅ |

**Ineens in India?** Sifer kijkt uit welk land een inlog komt, met een lijst die in de app zit (publiek domein; er gaat
geen adres naar een ander). Wat ermee gebeurt, hangt af van wat er aan de hand is:

| Wat Sifer ziet | Wat er gebeurt | Waarom |
|---|---|---|
| Een lopende sessie komt ineens uit een land dat voor deze gebruiker niet gewoon is, of van een ander soort apparaat | De sessie stopt direct; opnieuw inloggen | Dat past bij een gestolen cookie, en het kost een echte gebruiker (die bijvoorbeeld een VPN aanzet) hooguit één keer opnieuw inloggen |
| Iemand logt in uit een land waar hij de laatste 90 dagen niet was | Hij komt binnen. De beheerder ziet het bovenaan het wijzigingslog, en de gebruiker krijgt op de startpagina de vraag *Was jij dat?* | Op vakantie moet je er ook in kunnen, en een aanvaller kiest met een VPN zelf een land. Blokkeren houdt dus vooral de eigen mensen tegen; het werkelijke slot is de tweede stap |
| Een nieuw soort apparaat | Alleen een regel in het log | Komt te vaak voor om iemand mee te storen |

*Ja, dat was ik* maakt dat land gewoon, maar niet vanuit de ongewone sessie zelf: anders keurt de aanvaller zichzelf
goed. Een ander adres in hetzelfde land (van wifi naar 4G) is gewoon. Een onbekend adres en het eigen netwerk tellen niet
mee. De lijst zegt waar een adres geregistreerd staat, en dat is niet altijd waar iemand zit: heeft een verbinding twee
adressen in verschillende landen, dan is na *Ja, dat was ik* het springen tussen die twee ook gewoon. Grens: wie een
Nederlandse VPN gebruikt, valt hiermee niet op.

### 4.2 Scheiding van administraties (multi-tenancy)

Dit is het belangrijkste punt zodra ondernemers online gaan. Eén fout betekent dat klant A de cijfers van klant B
ziet. Daarom nemen we drie lagen maatregelen, plus tests die bewijzen dat ze werken:

1. **In de code**: elke tabel met administratiegegevens heeft een `AdministratieId`, en EF Core filtert daar
   altijd op (een *global query filter*). Diensten krijgen de administratie uit de sessie, nooit uit de URL of uit
   wat de browser stuurt. Bij elke aanroep wordt gecontroleerd of de gebruiker lid is van die administratie.
2. **In de database**: PostgreSQL **Row Level Security** als tweede slot. De app zet per verbinding en zo nodig per
   opdracht `app.administratie`, en een policy laat alleen die rijen zien. Een vergeten filter in de code geeft dan nog
   steeds geen gegevens van een ander (✅ december 2026, §4.14). Het vangt fouten in onze eigen code op; het is geen
   muur tegen iemand die zelf SQL kan uitvoeren, want die kan de opgave ook veranderen.
3. **Rechten per administratie**:

   | Rol | Mag |
   |---|---|
   | Ondernemer | Documenten inlezen, factureren, bank bijwerken, eigen overzichten |
   | Ondernemer, alleen inzien | Overzichten en documenten bekijken (bijv. een compagnon of financier) |
   | Kantoor | Alles in de administraties die aan hem zijn toegewezen, ook memoriaal, periodes en regels |
   | Beheerder | Gebruikers, administraties aanmaken en toewijzen, systeeminstellingen. Ziet niet automatisch alle cijfers |

4. **Negatieve tests** horen bij elke dienst: probeer met een gebruiker van administratie A gegevens van B te lezen
   of te wijzigen, en verwacht een weigering. Zonder zo'n test wordt een dienst niet opgeleverd.
5. **ID's zijn GUID's**, dus niet te raden. Een weigering zegt "niet gevonden", zodat niet te zien is dat iets
   bestaat.

*Fase: F1 (ook op kantoor een goede gewoonte); tests en RLS verplicht vóór F2.*

*Voor de app voor ondernemers* komen er lagen bij: een smalle API met alleen eindpunten voor klanten, een soort
gebruiker *klant* die nooit in de kantoorschermen komt, tokens gebonden aan het toestel, eigen antwoordmodellen zonder
interne velden, en een inventaristest die elk eindpunt een negatieve test laat hebben. Zie
[mobiele-app.md](mobiele-app.md) §6.

*Gebouwd in A6a:* punt 1 (`Toegang` en de query filters in `AdministratieDbContext`, dat bovendien weigert op te
slaan in een andere dan de geopende administratie), punt 3 (rollen inzien, ondernemer en kantoor; de beheerder ziet
geen cijfers zonder lidmaatschap), punt 4 (`ToegangTests`) en punt 5. Row Level Security (punt 2) is gebouwd in december 2026 (§4.14).

*Eén uitzondering op de query filter:* het kantooroverzicht op de startpagina telt over alle administraties van de
gebruiker tegelijk. Dat gaat via `Toegang.OpenOverzicht`, dat de administraties geeft waarvan de gebruiker actief lid
is; `KantooroverzichtDienst` filtert elke query (met `IgnoreQueryFilters()`) op precies die administraties en geeft
alleen aantallen en totalen (`KantooroverzichtTests`: een buitenstaander krijgt niets).

### 4.3 Integriteit van de boekhouding

| Maatregel | Fase |
|---|---|
| Een journaalpost is altijd in evenwicht en heeft een uniek boekstuknummer per dagboek (`Journaalcontrole`) | ✅ |
| **Geboekt is geboekt**: een journaalpost wordt nooit gewijzigd of verwijderd (✅ A6a: de app kan het niet en de database weigert het). Aanpassen is een nieuwe versie van dezelfde boeking achteraan in de keten; alleen de laatste versie telt en de vorige blijven bewaard (✅ oktober 2026, op verzoek van de gebruiker: hetzelfde boekstuk blijft staan). Terugdraaien is een tegenboeking. Verkoopfacturen hebben een doorlopende nummering zonder gaten | F1 |
| **Afgesloten periodes** (na de btw-aangifte) zijn niet meer te bebouwen. Heropenen kan alleen door het kantoor, met een reden in het log | F1 |
| **Hash-keten** over het journaal: elke post krijgt een SHA-256 over de inhoud plus de hash van de vorige post. Een controle in Beheer laat zien of er buiten de app iets in de database is veranderd | ✅ (A6a; ketencontrole op de pagina Journaal) |
| **Wijzigingslog alleen toevoegen**: de databaserol van de app mag in de logtabel alleen `INSERT` (geen `UPDATE` of `DELETE`) | ✅ (A6a, met een trigger die `UPDATE` en `DELETE` weigert; aparte databaserollen F2) |
| **Documenten onveranderlijk**: opgeslagen onder hun SHA-256, gekoppeld aan de journaalpost, en nooit overschreven | F1 |
| Export als **XAF-auditfile** en als archief (PDF's, bijlagen en JSON) voor de bewaarplicht | F1 ✅ (`MeeneemDienst`, §4.12) |

### 4.4 Financiële fraude en fouten

Bij gangbare pakketten zijn dit de signalen die het meeste schade voorkomen:

| Maatregel | Fase |
|---|---|
| **Verstopt of tweede IBAN** (december 2026, §4.14): een IBAN dat alleen in verborgen tekst van de PDF staat, of meer rekeningnummers dan de leverancier kent, wordt niet automatisch verwerkt. Wat dit niet ziet: witte tekst, tekst onder een afbeelding, en een scan waarvan de meegeleverde OCR-laag iets anders zegt dan het beeld | ✅, met deze grenzen |
| **Afwijkend IBAN**: een bekende leverancier (herkend op btw-nummer, KvK of naam) met een ander IBAN op de factuur wordt nooit automatisch verwerkt. De melding vraagt om navraag via een bekend telefoonnummer (`Inkoopverwerker`) | ✅ |
| **Dubbele factuur**: zelfde leverancier en factuurnummer (ongeacht leestekens), of zelfde datum en bedrag | ✅ |
| **Onbekende leverancier**: wordt nooit automatisch verwerkt. De gebruiker bevestigt eerst de nieuwe relatie | ✅ |
| **Niet op naam van de onderneming**: geen belemmering voor automatisch verwerken (zie hierboven) | ✅ |
| **Bedraglimiet voor automatisch verwerken** (B2): standaard **geen** limiet. Per administratie is er een limiet in te stellen; daarboven bevestigt altijd een mens | ✅ |
| **IBAN van een relatie wijzigen**: alleen met opnieuw bevestigen (wachtwoord), met oud en nieuw IBAN in het log. Een melding aan de andere gebruikers van de administratie, en online vier ogen | ✅ bevestigen en log, F2 melding en vier ogen |
| **Afwijkend bedrag**: na minstens drie facturen van een leverancier is een bedrag van meer dan twee keer het hoogste eerdere bedrag een signaal in Te verwerken | ✅ |
| **Het pakket betaalt niet zelf.** Betaalbestanden (SEPA) worden in de bank ondertekend, met de bankpas of app van de ondernemer | uitgangspunt |

### 4.5 Uploads en documenten

Documenten van buiten zijn de grootste technische aanvalsroute.

| Maatregel | Fase |
|---|---|
| **XML zonder DTD** (`DtdProcessing.Prohibit`, geen resolver) bij UBL, CAMT.053 en elke andere XML: geen XXE of *billion laughs* | ✅ |
| **Grenzen**: een PDF hoogstens 20 MB en 50 pagina's, en bijlagen in een PDF hoogstens 5 MB. Een bestand wordt begrensd ingelezen, dus nooit eerst helemaal in het geheugen | ✅ |
| Een onleesbare of beveiligde PDF geeft een nette melding (`DocumentException`) en laat de app nooit vallen | ✅ |
| **Type op inhoud, niet op extensie**: PDF aan `%PDF-`, XML aan de root, en afbeeldingen (JPEG, PNG) aan hun *magic bytes*. Al het andere wordt geweigerd | ✅ |
| **Tekstherkenning** met PaddleOCR (ONNX Runtime, alleen de meegeleverde modellen, geen download, de gebruiksmeting van de bibliotheek uit) of Tesseract (de afbeelding via stdin, zonder shell en zonder bestandsnamen van de gebruiker, hoogstens 90 seconden), alleen na de virusscan en in het aparte leesproces (§4.15). Een foto wordt bewaard als PDF met de foto als pagina (de foto zelf ongewijzigd erin), zodat de viewer alleen PDF toont | ✅ |
| **Lezen in een apart proces** (`Sifer.Lezer`, §4.15): PDF, foto en Excel gaan nooit in de app zelf open. Per document een nieuw proces zonder databasewachtwoord, met een grens aan tijd en geheugen; op Linux ook zonder bestanden, netwerk en andere programma's | ✅ (`LeesprocesTests`); op Windows deels, zie §4.15 |
| Uploads buiten de webmap (in de database, met de SHA-256 als sleutel). Downloaden met `X-Content-Type-Options: nosniff` en een CSP-sandbox; alleen een PDF wordt getoond, al het andere is `Content-Disposition: attachment`. Nooit HTML of SVG van een gebruiker in de app tonen | ✅ |
| **Virusscan** (B3) met ClamAV (open source) op de server, **vóórdat** het pakket een bestand opent. Een besmet bestand gaat in quarantaine en wordt niet verwerkt. Is de scanner niet bereikbaar, dan wacht het bestand tot een geslaagde scan (*fail closed*). Elke upload in de app gaat eerst langs de scanner; zonder ingestelde scanner weigert de app buiten Development elke upload | ✅ koppeling en upload, F1 installatie op de server-pc |
| **Facturen per e-mail**: alleen bijlagen van toegestane typen, controle op SPF, DKIM en DMARC, en een lijst met bekende afzenders per administratie. De rest gaat naar quarantaine | F2 |

### 4.6 Herkenning, AI en bankkoppeling

- **Herkenning gebeurt lokaal** (UBL, PdfPig, PaddleOCR via ONNX Runtime, Tesseract), in een apart leesproces
  (§4.15): er gaat geen factuur naar buiten.
- **Een AI-model als extra motor** (besluit AD3) kan alleen met:
  - een verwerkersovereenkomst;
  - verwerking in de EU;
  - de toezegging dat er niet op de gegevens getraind wordt;
  - een instelling per administratie (standaard uit);
  - een vermelding in de privacyverklaring.
- **Bankkoppeling (PSD2)** alleen via een vergunninghouder met **alleen leesrechten**:
  - de tokens staan versleuteld (ASP.NET Core Data Protection);
  - de toestemming verloopt na de wettelijke termijn, en de ondernemer geeft opnieuw toestemming;
  - het pakket krijgt nooit inloggegevens van de bank.

### 4.7 De webapplicatie

| Maatregel | Fase |
|---|---|
| Alleen **HTTPS** (TLS 1.2 of hoger), met HSTS (een jaar) | ✅ HSTS (`ProductiecookieTests`); het certificaat en TLS bij online gaan |
| **Beveiligingsheaders**: een strikte `Content-Security-Policy` (`default-src 'self'`, `frame-ancestors 'none'`), `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin` en `Permissions-Policy` (camera alleen voor het fotograferen van een bon) | ✅ (A6a; zonder inline scripts) |
| **Cookies** met `Secure`, `HttpOnly` en `SameSite=Lax`/`Strict`, plus antiforgery voor formulieren. Buiten het ontwikkelen heten ze `__Host-...`: de browser neemt ze alleen aan over https, van deze server zelf en voor geen ander (sub)domein. Schermen komen niet in de cache van de browser (`no-store`) | ✅ (`ProductiecookieTests`) |
| **Blazor Server**: elke actie controleert op de server opnieuw het recht (nooit vertrouwen op wat de browser laat zien), met grenzen aan de berichtgrootte en het aantal circuits per gebruiker, en geen `MarkupString` met invoer van gebruikers | F1 |
| **Database alleen via EF Core** met parameters, nooit SQL aan elkaar plakken | ✅ |
| Foutpagina's zonder technische details; details alleen in het serverlog | ✅ (samenstel-app) |
| **Data Protection-sleutels** bewaard en versleuteld (DPAPI of een certificaat), zodat cookies een herstart overleven en de sleutels niet leesbaar zijn. Wie ze kan lezen, kan zich als elke gebruiker voordoen, ook na een patch | ✅ (A6a: in de database; op Windows met DPAPI. December 2026: elders met een certificaat buiten de database (`Sleutels:Certificaat`, `Sleutels:Wachtwoord` uit de omgeving, `Sleutels:OudeCertificaten` na een wissel); zonder certificaat start een server niet (`Sleutelbescherming`). Sleutels die al onversleuteld in de database stonden, worden bij het starten ingetrokken) |

### 4.8 Opslag, sleutels en logboeken

- **Versleutelde schijf** op de server (BitLocker; op Linux LUKS), en een **versleutelde back-up**, zoals in de
  samenstel-app (§7.5 onderzoek).
- **De database luistert alleen lokaal.** Er zijn aparte databaserollen voor de app (geen superuser, geen DDL),
  voor migraties en voor de back-up.
- **Geheimen nooit in git**: verbindingsgegevens en sleutels staan in de omgeving of in een versleuteld bestand
  op de server. Secret scanning in GitHub staat aan.
- **Logboeken zonder klantgegevens**: geen bedragen, IBAN's, namen of documentinhoud in het technische log.
  Die staan alleen in het wijzigingslog in de database, en dat is beveiligd.
- **Geen echte documenten in de repository**: echte facturen voor tests staan in `testdata/` (buiten git), zoals
  de afspraak al is.

### 4.9 Beschikbaarheid en herstel

| Maatregel | Fase 1 | Fase 2 |
|---|---|---|
| Back-up | Elke nacht, versleuteld, op 3 plekken waarvan één offline (USB-wissel) | Ook doorlopend: PostgreSQL WAL-archivering (herstel tot op het kwartier), naar een tweede locatie met *object lock* (niet te wissen, tegen ransomware) |
| Hersteltest | Twee keer per jaar | Elk kwartaal, automatisch op een testserver |
| Bewaking | Status van de back-up in Beheer | Uptime, schijfruimte, certificaat, mislukte inlogpogingen en back-up, met een melding per e-mail of telefoon |
| Herstel na een ramp | Terugzetten op een vervangende pc (doel: binnen 1 werkdag) | Nieuwe server en de laatste back-up (doel: 4 uur) |

#### Updates en reservekopieën van de Windows-app (gebouwd, november 2026)

De Windows-app staat op één pc, zonder beheerder: een update moet vanzelf veilig gaan.

| Stap | Hoe |
|---|---|
| Nieuwere database | Staat er in de database een migratie die deze versie niet kent (de gegevens zijn al bijgewerkt door een nieuwere versie), dan opent de app niet en verandert niets (`NieuwereDatabaseException`) |
| Reservekopie vóór de update | Zijn er migraties te doen, dan eerst een reservekopie met de backup van SQLite zelf (een consistent beeld), als één zelfstandig bestand (journal_mode DELETE, dus geen los -wal-bestand), gecontroleerd met `PRAGMA integrity_check`, met aantallen en een SHA-256-controlegetal in een `.json` ernaast. Een beschadigde database wordt niet bijgewerkt |
| Bijwerken en controleren | Daarna de migraties, en dan: integriteit, even veel administraties en boekingen als ervoor, en de hash-keten van elke administratie |
| Mislukt | Gaat er iets mis (een migratie of een controle), dan gaat de reservekopie terug over de database en opent de app niet, met een duidelijke melding (`DatabaseupdateMisluktException`): de gegevens zijn precies zoals vóór de update |
| Wijzigingslog | *Database bijgewerkt* (van welke naar welke versie, aantallen, de reservekopie), *Reservekopie gemaakt*, *klaargezet*, *teruggezet*, *verwijderd* en de tweede map |
| Dagelijks | Bij het starten één reservekopie per dag (niet als er de afgelopen 20 uur al een is) |
| Bewaren | Vóór een update de laatste 5, dagelijks de laatste 14 plus de eerste van elke maand een jaar lang, vóór terugzetten de laatste 3, handmatige tot de gebruiker ze weggooit |
| Tweede map | Elke kopie ook naar een tweede map (netwerkschijf, externe schijf, cloudmap); lukt dat niet, dan staat het bij de kopie en gaat het werk gewoon door |
| Terugzetten | Onder Beheer, Reservekopieën: de kopie wordt eerst gecontroleerd (controlegetal en integriteit) en klaargezet; bij de volgende start (dan is de database niet open) eerst een kopie van de huidige gegevens (*vóór terugzetten*, dus ook terugzetten is ongedaan te maken), dan de kopie terug. Een kopie die niet meer klopt, wordt niet teruggezet |
| Vertrouwelijk | Een kopie bevat alle administraties en documenten; hij staat in de gegevensmap van de gebruiker en hoort net zo beschermd te zijn als de pc (BitLocker). Versleutelen van de kopieën zelf is een vervolgstap |

**Schijfruimte** (november 2026, na de stresstest `KopieEnUpdateStressTests`): elke kopie is het volledige bestand,
met de documenten; comprimeren helpt daar weinig (PDF's en scans zijn al gecomprimeerd). Vóór elke kopie controleert
`Reservekopieen.MaakRuimte` de vrije ruimte (de database plus een marge; vóór een update het dubbele, voor het
bijwerken zelf). Is het krap, dan gaan de oudste vanzelf gemaakte kopieën weg; wat altijd blijft: elke handmatige
kopie, de nieuwste van vóór een update, de nieuwste van vóór een terugzetting en de twee nieuwste dagelijkse. Past
het dan nog niet (`OnvoldoendeSchijfruimteException`): geen kopie, een update begint niet (de gegevens blijven op
de oude versie) en een terugzetting gaat niet door. Loopt de schijf vol tijdens het kopiëren, dan blijft er geen
halve kopie staan.

Getest in `UpdateEnReservekopieTests` op echte SQLite-bestanden: bijwerken vanaf elk van de laatste zeven
databaseversies met gegevens (boekingen, bank, inkoop met documenten, een actief met afschrijvingen), een database van
een nieuwere versie (niet geopend, bestand ongewijzigd), een mislukte migratie (alles terug, ook een eigen tabel van
de gebruiker), terugzetten en dat weer ongedaan maken, een beschadigde kopie (niet teruggezet), het bewaarschema met
een nagebootste klok, de tweede map (ook onbereikbaar), en een kopie terwijl de app open is (één zelfstandig
bestand). In de CI maakt de Windows-proef op Windows een kopie via de pagina en controleert hem. Gevonden en
opgelost: de kopie erfde de WAL-modus van de database, waardoor een deel in een los -wal-bestand kon staan en een
kopie in de tweede map onvolledig was.

Voor de webapp op kantoor (PostgreSQL) volgt dezelfde aanpak met onderhoudsmodus, `pg_dump` en een expliciete
`--migreer`; zie het plan in het gesprek van 8 november 2026 en de tabel hierboven. **Let op**: door de rijbeveiliging
(§4.14) faalt `pg_dump` met de rol van de app, en met `--enable-row-security` maakt hij zonder fout een kopie zonder
gegevens. Een kopie gaat met een eigen rol; het recept staat in [procedures.md](procedures.md) §4.

### 4.10 Ontwikkeling en onderdelen van derden

- **Alleen open-source pakketten**, met een licentiecontrole vóór het toevoegen (werkafspraak) en vaste versies in
  `Directory.Packages.props`.
- **Pakketten precies zoals vastgelegd** (✅ december 2026): elk project heeft een `packages.lock.json` (versie en
  controlegetal), de CI herstelt in *locked mode*, en `nuget.config` laat alleen nuget.org toe, met *package source
  mapping*. Na een nieuw of ander pakket `scripts/lockbestanden.sh` draaien en de lockbestanden meecommitten. De
  Windows-app heeft per project een eigen `packages.win-x64.lock.json` en wordt ook in *locked mode* gemaakt: juist wat
  naar de gebruiker gaat, moet kloppen. `BouwstraatTests` bewaakt dit.
- **De bouwstraat mag alleen lezen** (✅ december 2026): `permissions: contents: read`, en elke action staat vast op
  een commit (de SHA uit het log van een run), niet op een label dat verplaatst kan worden. Nog te doen: wijzigingen aan
  `.github/`, `.claude/`, `CLAUDE.md` en `scripts/` altijd zelf nakijken (daar sturen ze de bouwstraat en de
  AI-assistent), en secret scanning met blokkeren bij het pushen aanzetten in GitHub.
- In CI: NuGetAudit (bij .NET 10 ook voor indirecte pakketten; met *warnings as errors* breekt een pakket met een
  bekend lek de build), code scanning en secret scanning. pdf.js staat als losse bestanden in `wwwroot/lib`: dat ziet
  NuGetAudit niet, dus de beveiligingsmeldingen van pdf.js zelf volgen.
- **Elke wijziging via een pull request met tests.** Voor rechten zijn negatieve tests verplicht (§4.2).
- Een **onderdelenlijst** (SBOM, CycloneDX 1.6) bij elke bouw van de Windows-app, zodat bij een nieuw lek direct te zien
  is of het pakket geraakt is (✅ december 2026: `scripts/onderdelenlijst.py`, in de CI als `Sifer-onderdelen`; ook met
  pdf.js, de OCR-modellen en de landenlijst, die NuGetAudit niet ziet).
- **Releases** (vóór de Windows-app en de app voor ondernemers naar klanten gaan): een aparte releasestraat met
  goedkeuring, de Windows-app ondertekend via een beheerde ondertekendienst, en een updatekanaal dat handtekening,
  controlegetal en versie controleert tegen een sleutel in de app. Een geldige herkomstverklaring (*provenance*) alleen
  bewijst niet dat een release veilig is: aanvallers hebben de echte releasestraat gekaapt.

### 4.11 Online gaan (fase 2): de server

- **Hosting in Nederland** (B5). De partij is nog niet gekozen. Keuzecriteria om de partijen in kaart te brengen:

  | Criterium | Eis |
  |---|---|
  | Locatie | Datacenter én back-up in Nederland (twee locaties) |
  | Zeggenschap | Bij voorkeur een Nederlands of Europees bedrijf zonder moederbedrijf buiten de EU (geen toegang van buitenlandse overheden via hun wetgeving) |
  | Zekerheid | ISO 27001 (en liefst ISAE 3402 of SOC 2), verwerkersovereenkomst onder Nederlands recht |
  | Techniek | VPS of beheerde server met snapshots, privénetwerk, basisbescherming tegen DDoS en IPv6. Bij voorkeur beheerde PostgreSQL met herstel tot op het moment (PITR) |
  | Beheer | Nederlandstalige support, een duidelijke exit (data mee kunnen nemen), een voorspelbare prijs |
- **Netwerk**:
  - alleen poort 443 open, voor een reverse proxy (bijv. Caddy, met automatische certificaten);
  - de app en de database zijn alleen intern bereikbaar;
  - beheer alleen via een VPN (WireGuard), met inloggen op sleutel (geen wachtwoorden, geen root).
- **Onderhoud**: automatische beveiligingsupdates voor het besturingssysteem, en updates van de app via een vaste
  releaseprocedure.
- **Testen en melden**:
  - een **pentest** door een externe partij vóór de livegang, en daarna jaarlijks;
  - `security.txt` en een *responsible disclosure*-pagina.
- **Bescherming tegen overbelasting**: basisbescherming tegen DDoS van de hoster, en rate limiting in de app.

### 4.12 Organisatie

- **Verwerkersovereenkomst** met elke ondernemer, plus een privacyverklaring en het verwerkingsregister.
- **Incidentprocedure**:
  - wie beslist, wie meldt bij de Autoriteit Persoonsgegevens (binnen 72 uur), wie informeert de klant;
  - een draaiboek en een oefening per jaar.
- **Toegangsreview** elk kwartaal: wie heeft toegang tot welke administratie? Vertrokken medewerkers en
  beëindigde klanten gaan er direct uit.
- **Einde van de klantrelatie**:
  - export (XAF, PDF's en bijlagen) aan de ondernemer;
  - daarna alleen-lezen tot het einde van de bewaartermijn;
  - dan verwijderen, met een vermelding in het log.
  - In het pakket: *Alles downloaden* (december 2026, README §3.9) maakt één zip met alle facturen, overzichten,
    auditfiles en gegevens. Dat is ook precies wat een dief wil hebben, dus: alleen de ondernemer en het kantoor; in de
    webapp alleen binnen tien minuten na het inloggen (een gestolen sessie is niet genoeg) en met een formulier dat van
    Sifer zelf moet komen (geen link in een e-mail); één tegelijk en hoogstens tien per uur per gebruiker; in het
    wijzigingslog bij het begin en bij het eind of het afbreken; en elke download staat als signaal bovenaan het
    wijzigingslog van de beheerder. De ontvanger moet de zip zelf goed bewaren: hij is niet versleuteld (*Lees mij*
    waarschuwt daarvoor).
  - Daarna *Archiveren* (alleen inzien; het kantoor, en de beheerder ook zonder lid te zijn) en *Verwijderen* door de beheerder, met bevestiging van de naam en van
    de nog lopende bewaarplicht; zie README §3.9.
- **Bewustwording**: phishing en factuurfraude kort uitleggen aan medewerkers en ondernemers. Het pakket helpt
  met de signalen uit §4.4.

### 4.13 Voorbereiden op certificering (B4)

ISO 27001 of een ISAE 3402-rapport toetst of maatregelen **bestaan, werken en worden bijgehouden**. Daarom
houden we vanaf nu bij:

- een **register van maatregelen**: per maatregel uit dit hoofdstuk het thema uit ISO 27001:2022 bijlage A
  (organisatorisch, mensen, fysiek, technologisch), de eigenaar, de status en waar het bewijs staat;
- een **risicoanalyse** (§1), die elk jaar en bij grote wijzigingen (zoals online gaan) wordt herzien;
- **bewijs uit het werk zelf**:
  - pull requests met review en tests (wijzigingsbeheer);
  - het wijzigingslog (toegang en handelingen);
  - de verslagen van de hersteltests (back-up);
  - de toegangsreviews (elk kwartaal);
  - het pentestrapport en de opvolging ervan;
- **leveranciersbeheer**: de hoster, de bankkoppeling en eventuele AI-diensten, elk met een verwerkersovereenkomst
  en hun eigen certificaten;
- een **jaarlijkse managementreview** van één pagina: incidenten, risico's, wat er verbeterd is.

Een ISAE 3402 type II toetst over een periode (meestal een jaar) of de maatregelen werkten. Begin daarom ruim vóór
het moment waarop een klant of accountant erom vraagt.

### 4.14 Lessen uit aanvallen van 2025–2026 (december 2026)

Een onderzoek naar de aanvallen en datalekken van 2025–2026 en de bekende grote gevallen van daarvoor (het rapport
staat buiten de repository, omdat er namen van bedrijven in staan) laat steeds dezelfde patronen zien. Bijna geen
grote inbraak was technisch knap:

- **de helpdesk gebeld**: een "medewerker" laat een wachtwoord of tweestap resetten, of laat een medewerker een code
  intikken die een programma van de aanvaller koppelt;
- **gestolen sessies en tokens**: een cookie of koppelingstoken van een besmette pc werkt zonder wachtwoord of
  tweestap; een wachtwoordreset alleen beëindigt die toegang niet;
- **een vergeten controle**: een API die de gegevens van een ander teruggeeft als je een nummer verandert, een
  testomgeving zonder tweestap, een standaardwachtwoord;
- **documenten en bestandslezers**: elke lezer in een uploadketen (PDF, afbeeldingen, XML, ook virusscanners) heeft
  lekken gehad;
- **de bouwstraat en pakketten**: gekaapte actions en pakketten die geheimen uit de bouwstraat stelen, ook via
  AI-assistenten op de pc van de ontwikkelaar;
- **stelen in plaats van versleutelen**: afpersers nemen gegevens mee; veel slachtoffers merkten het pas door het
  bericht van de daders;
- **één veranderd IBAN**: factuurfraude met een ander rekeningnummer, ook verstopt als onzichtbare tekst in een PDF;
- **de server achter een app**: open opslag met foto's, of een API die andermans gegevens gaf.

Lekken worden steeds vaker misbruikt vóórdat er een patch is, en toezichthouders beboeten het ontbreken van
basismaatregelen (een softwareleverancier kreeg een boete omdat één klantaccount geen MFA had), niet de hack zelf.

| Maatregel | Patroon | Fase | Stand |
|---|---|---|---|
| Bouwstraat alleen-lezen, actions op een commit, pakketten volgens de lockbestanden, alleen nuget.org (§4.10) | Bouwstraat | F1 | ✅ |
| Data Protection-sleutels versleuteld met een certificaat buiten de database; een server zonder certificaat start niet (§4.7). Oude leesbare sleutels worden bij het starten ingetrokken, en met `Sleutels:IngetrokkenVoor` (een tijdstip) eindigen na een incident alle sessies in één keer; het certificaat vervangen doet dat niet. Per omgeving een eigen certificaat | Sessies | F1 | ✅ (`Sleutelbescherming`, `SleutelbeschermingTests`; draaiboek in [procedures.md](procedures.md) §3) |
| **Inlogmethoden beschermen**: een authenticator, herstelcodes of passkey toevoegen of verwijderen mag alleen binnen 10 minuten na echt inloggen (`Inlogmoment`, het moment staat in het cookie en blijft bij verversen gelijk), anders eerst opnieuw inloggen; elke wijziging vernieuwt het stempel, zodat de andere sessies van de gebruiker binnen een minuut vervallen; de pagina Beveiliging toont de laatste wijzigingen. Grens: een cookie dat binnen die 10 minuten gestolen én gebruikt wordt (een phishingsite die live meekijkt) mag het nog wel; daartegen helpt alleen inloggen met een passkey | Helpdesk, sessies | F1 | ✅ (`InlogmomentTests`); een melding buiten Sifer (e-mail) volgt met het versturen van e-mail (F2) |
| **Alleen passkeys** voor kantoor en beheerder (geen terugval op een code uit een app, die een phishingsite live doorgeeft): kantoorinstelling *Inloggen*, alleen aan te zetten door een beheerder met een eigen passkey. Wie een passkey heeft, komt er met wachtwoord en code niet meer in (het wachtwoord telt wel mee voor de blokkade); wie er nog geen heeft, moet er eerst een toevoegen en komt daarvoor alleen binnen met een tweede bewijs (de code uit zijn authenticator, of een tijdelijk wachtwoord van de beheerder), niet met alleen zijn eigen wachtwoord; de laatste passkey is niet weg te halen; de instelling toont wie er nog geen heeft. Kwijt? *Toegang herstellen* door een beheerder; is de enige beheerder hem kwijt, dan `Inloggen:PasskeysNietVerplicht` op de server. Een ondernemer merkt er niets van; niet in de Windows-app en op de kantoorserver | Helpdesk, sessies | F1 | ✅ (`Passkeybeleid`, `PasskeybeleidTests`, `NooduitgangTests`); bij online gaan aanzetten |
| **Herstelprocedure op papier** voor de beheerder, die voor de klanten de helpdesk is: terugbellen naar het nummer dat al bekend is, geen controlevragen, vier ogen bij het resetten van een beheerder, een afkoelperiode; klanten weten dat Sifer en het kantoor nooit om codes vragen | Helpdesk | F2 | ✅ op papier ([procedures.md](procedures.md) §1) en in Sifer (*Beheer, Gebruikers, Herstellen*: `GebruikerDienst.HerstelToegang`, met het eigen wachtwoord van de beheerder en een regel in het log); vier ogen en de afkoelperiode dwingt Sifer nog niet af |
| Korte sessies; alle sessies en tokens intrekken bij een nieuw wachtwoord of een nieuwe inlogmethode; opnieuw inloggen voor export, auditfile, IBAN wijzigen, gebruikersbeheer en aangifte | Sessies | F2 | ✅ korte sessies en intrekken (`SessieDienst`, §4.1); opnieuw bevestigen voor IBAN en inlogmethoden, en opnieuw inloggen om alles te downloaden (§4.12); voor één auditfile, gebruikersbeheer en aangifte open |
| Toegang per route automatisch getest, ook in de API: een test die elke route langsloopt en een buitenstaander verwacht te weigeren; invoer alleen via vaste invoermodellen | Vergeten controle | F2 | ✅ voor de webapp (`ToegangsinventarisTests`: een pagina of adres dat zonder inloggen open is, of dat een administratie toont aan wie er geen lid van is, laat de test falen; en negatieve tests per dienst); de API volgt met de app |
| **Row Level Security zonder valkuilen** (§4.2): op alle 30 tabellen met een `AdministratieId` (niet het lidmaatschap, het log en de verwijderde administraties) `ENABLE` en `FORCE ROW LEVEL SECURITY` met de regel `per_administratie`: alleen de rijen van `app.administratie`, van de lijst `app.administraties` (kantooroverzicht) of bij een uitdrukkelijke systeemtaak (`app.systeem`). `Rijbeveiliging` (interceptor) zet die bij elke verbinding uit de pool opnieuw (nooit een waarde van een vorig verzoek) en vóór elke opdracht als de context intussen een andere administratie opende; zonder opgave ziet een verbinding niets, en na een teruggedraaide transactie wordt de opgave opnieuw gegeven. Migraties draaien als systeemtaak (anders werkt een migratie ongemerkt geen enkele rij bij). Helpt tegen fouten in onze code, niet tegen SQL-injectie: wie SQL kan uitvoeren, kan ook de opgave veranderen. De back-up heeft een eigen rol nodig ([procedures.md](procedures.md) §4). De tests draaien als gewone rol (geen superuser, die omzeilt RLS; ook in de CI). Nog te doen: aparte databaserollen (de app geen eigenaar van de tabellen), views (er zijn er nu geen) met `security_invoker` | Vergeten controle | F2 | ✅ RLS (`Rijbeveiliging`, `Rijbeveiligingsregels`, `RijbeveiligingTests`); aparte rollen open |
| Documenten lezen in een **apart proces zonder databasewachtwoord en zonder netwerk**, met tijd- en geheugenlimiet; een lezer die vastloopt neemt de webapp niet mee. Verder: ClamAV in een eigen container; foto's opnieuw coderen (weg met metadata zoals de locatie) | Bestandslezers | F2 | ✅ apart proces (§4.15, `LeesprocesTests`); ClamAV in een container en de metadata van foto's open |
| **Inzage en exports vastleggen**: elk geopend document, elke stapel en elk origineel van een verkoopfactuur (één regel per keer bekijken, ook als de viewer de PDF in delen haalt), en elke download (overzichten, openstaande posten, verkoopfacturen als PDF, e-factuur of e-mail; de auditfile stond er al in) komt in het wijzigingslog met de administratie (`Inzagelog`). Het scherm laat inzage standaard weg (*Ook inzage*) en is verder terug te bladeren. Meer dan 300 in een uur geeft één signaal, dat de beheerder bovenaan het wijzigingslog ziet; boven 1.500 in een uur weigert Sifer verdere documenten | Stelen | F1 | ✅ (`InzagelogTests`); een ongewoon land geeft ook een signaal (§4.1); nog open: een melding buiten Sifer en het openen van schermen |
| **Patchbeleid**: actief misbruikt binnen 24 uur, kritiek binnen 72 uur, hoog binnen 7 dagen, .NET elke maand; de meldingen volgen van .NET, PostgreSQL, ClamAV, Caddy, pdf.js, PdfPig en SkiaSharp | Alle | F1 | ✅ op papier ([procedures.md](procedures.md) §2) |
| **Productie dicht**: geen demo-gegevens of standaardwachtwoorden, geen ontwikkelaarsfoutpagina of diagnose-adressen (de foutpagina zonder details staat al buiten Development); achtergebleven bestanden (`.git`, `.env`, `*.bak`, `*.sql`, `*.pfx` e.d.) geven altijd "niet gevonden", nog vóór het inloggen; geen `Server`-header; adressen van een administratie (`/a/...`) vallen erbuiten, want een relatie kan "KLANT.OLD" heten; regelmatig een poortscan van buitenaf | Vergeten controle | F2 | ✅ in de app (`Verborgenpaden`, `ProductieTests`); poortscan en de proxy bij online gaan |
| Tweede back-up bij een **andere aanbieder**, met een sleutel die alleen mag schrijven en een object lock die niet op te heffen is; elk kwartaal een volledige hersteltest, met documenten (§4.9) | Stelen, versleutelen | F2 | Grotendeels gepland |
| **Incidentdraaiboek** (§4.12) met een termijn voor de melding aan het kantoor in de verwerkersovereenkomst (bijv. binnen 24 uur, zodat het kantoor de 72 uur van de AVG haalt), een sjabloon voor de melding aan de AP, een forensisch bureau en de verzekeraar paraat | Stelen | F2 | ✅ op papier ([procedures.md](procedures.md) §3); sjablonen, contracten en de oefening nog te doen |
| **Factuurstroom**: een nieuw of afwijkend IBAN nooit automatisch (✅ voor een bekende leverancier, §4.4; een IBAN bij een relatie zetten kan alleen met het wachtwoord). Verborgen tekst in een PDF (onzichtbaar, piepklein of buiten de pagina) telt niet mee voor de herkenning zodra de pagina gewone tekst heeft, en een IBAN dat alleen daarin staat, houdt automatisch boeken tegen; een scan met een OCR-laag leest gewoon, ook met een zichtbaar stempel erbij. Meer rekeningnummers op de factuur houden automatisch boeken tegen, tenzij de leverancier ze allemaal heeft | IBAN | F1 | ✅ (`PdfTekst.Splits`, `Inkoopverwerker`, `VerborgenTekstTests`); nog open: de QR-code en de UBL in een PDF naast de tekst leggen; witte tekst, tekst onder een afbeelding en een OCR-laag die iets anders zegt dan de scan (vraagt het tekenen van de pagina en eigen OCR) |
| **Melden van lekken**: `/.well-known/security.txt` (RFC 9116) met het meldadres uit `Beveiliging:Meldadres` (een `mailto:`- of `https:`-adres; zonder instelling geen bestand); de Cyber Resilience Act vraagt van makers van software met digitale elementen sinds 11 september 2026 dat zij actief misbruikte lekken binnen 24 uur melden (volledig vanaf december 2027). Juridisch nagaan voor de Windows-app en de app voor ondernemers | Alle | Vóór verspreiding | ✅ security.txt (`SecurityTxtTests`); de juridische toets open |
| **AI**: de inhoud van documenten en berichten is onbetrouwbare invoer. Een taalmodel (AD3) leest alleen uit, zonder gereedschap, netwerk of toegang tot andere administraties, met vaste velden als uitkomst en een mens die goedkeurt. Ook voor de AI-assistenten waarmee Sifer gebouwd wordt: geen blanco toestemming voor opdrachten, en hun instellingen (`.claude/`, `CLAUDE.md`) horen bij de toeleveringsketen | AI | Doorlopend | Deels |

Voor de app voor ondernemers: [mobiele-app.md](mobiele-app.md) §12 (schermbeveiliging, tekst nooit als HTML in de
webweergave, attestatie van de toestelsleutel, de server achter de app).

### 4.15 Documenten lezen in een apart proces (december 2026)

Een PDF, foto of Excel-bestand komt van buiten, en de bibliotheken die het lezen zijn groot. Zit er een fout in zo'n
bibliotheek, dan mag een kwaadaardig bestand daarmee niet bij de database of de andere administraties komen. Daarom opent
de app zo'n bestand niet meer zelf: dat doet `Sifer.Lezer` (`src/Boekerhouden.Lezer`), een apart programma naast de app.

**Hoe het werkt.** De app (`Leesproces`) start het programma, geeft het document via stdin, krijgt woorden en bedragen
terug en stopt het. Elk document krijgt een nieuw proces: het ene document kan het andere niet zien of veranderen. Er
staan er steeds een paar warm klaar (ongeveer 80 MB per stuk), zodat het openen vlot blijft. Gemeten op 4 kernen: een PDF
met tekst ongeveer 0,1 seconde extra (de allereerste na het starten 0,9), veel PDF's achter elkaar 0,25 seconde per stuk,
een foto 0,7 seconde extra, 8 bonnen tegelijk 13% langer; een scan van 20 pagina's gebruikt 0,7 GB, zonder te groeien
per pagina.

| Grens | Linux (server) | Windows (app en kantoorserver) |
|---|---|---|
| Databasewachtwoord, certificaat en andere instellingen uit de omgeving | niet meegegeven | niet meegegeven |
| Tijd: 60 seconden; tekstherkenning 10 minuten; stapel 5 minuten (met tekstherkenning per pagina) | ✅ | ✅ |
| Geheugen: 1 GB; tekstherkenning 2 GB; stapel 4 GB | ✅ (`RLIMIT_DATA`) | ✅ (job) |
| Andere programma's starten | dicht (seccomp); met Tesseract alleen dat ene programma | dicht (job); met Tesseract hoogstens 8 processen |
| Bestanden schrijven of wijzigen | dicht (Landlock) | dicht voor de bestanden van de gebruiker (lage betrouwbaarheid) |
| In het geheugen van de app kijken | dicht | dicht (lage betrouwbaarheid) |
| **Bestanden lezen** | dicht, behalve de eigen programmabestanden, .NET, de systeembibliotheken en `/etc/passwd` (gebruikersnamen) | **open** |
| **Verbinding maken** | dicht (seccomp; vanaf kernel 6.7 ook Landlock) | **open** |

Op Windows blijft dus over dat een overgenomen leesproces bestanden kan lezen en versturen. Dat sluit alleen een
AppContainer; die staat open (§6). Een server voor klanten hoort daarom op Linux.

**De app vertrouwt het leesproces niet.** Elke lengte in een antwoord heeft een grens, geheugen groeit pas met wat er
echt komt, een ontbrekend veld of een verkeerd antwoord telt als een onleesbaar bestand, en losse delen van een stapel
moeten een PDF zijn. Wat het proces op stderr zet, gaat weg; in het log staat alleen dát het omviel.

**Fail closed.** Start het leesproces niet, dan wordt het bestand niet geopend, met een melding en een regel in het log;
er is geen instelling om het lezen terug in de app te zetten. Kan een kernel een deel van de afscherming niet, dan gaat
het lezen wel door en staat in het log wat er ontbreekt. Controleer dat bij het inrichten van een server
([procedures.md](procedures.md) §5).

**Wat nog in de app zelf gebeurt:** XML (UBL, CAMT.053, auditfile; zonder DTD en begrensd), MT940 en de tekstanalyse.
Dat is eigen of ingebouwde .NET-code zonder losse bibliotheek. In het samenstelpakket leest de app Excel nog zelf (alleen
kantoor, eigen bestanden).

**Wat het bouwen opleverde:**

- een PDF van 3 MB nam bij het lezen 2,3 GB geheugen van de app in beslag; dat kost nu hoogstens het leesproces;
- de stapel werd geopend **vóór** de virusscan, in strijd met B3; nu erna. `EerstScannenTests` controleert dit voor elke
  weg naar binnen, en dat de app zelf geen document opent;
- ONNX Runtime (de rekenbibliotheek onder PaddleOCR) maakte bij de eerste scan een kenmerk voor de computer aan en zocht
  een adres van de maker op, voor gebruiksmeting. Staat nu uit, ook buiten het leesproces (`PaddleOcr.ZonderMeting`).
  Er is hier geen verzending gezien (het netwerk was dicht) en niet onderzocht wat er verstuurd zou zijn.

### 4.16 Langs de norm: OWASP ASVS 5.0 (december 2026)

De *Application Security Verification Standard* is de gangbare lijst met beveiligingseisen voor webapplicaties. Niveau 2
is het niveau voor een pakket met financiële gegevens. Sifer is er onderdeel voor onderdeel langs gelegd; de letterlijke
tekst was hierbij niet op te halen, dus dit is een eigen controle en **geen keurmerk**: loop de lijst bij de pentest
nog eens met de tekst ernaast na.

| Onderdeel | Stand |
|---|---|
| Invoer en uitvoer (V1, V2) | ✅ Alleen parameters naar de database, schermen coderen zelf, XML zonder DTD, vaste invoermodellen |
| Webbrowser (V3) | ✅ Strikte inhoudsregels zonder inline scripts, `__Host-`-cookies, HSTS, antiforgery, niet in een ander venster te tonen. `base-uri` staat op `'self'`, want Blazor heeft een `<base>` nodig |
| Bestanden (V5) | ✅ Virusscan vóór openen, type op inhoud, grenzen, lezen in een apart afgeschermd proces (§4.15) |
| Inloggen (V6) | ✅ Wachtwoordsterkte zonder verplichte tekens, tweede stap voor iedereen, passkeys, codes eenmalig, tijdelijke wachtwoorden verlopen, rem op pogingen. Open: een dienst met alle gelekte wachtwoorden |
| Sessies (V7) | ✅ Uur zonder activiteit, 12 uur in totaal, sessies zichtbaar en te beëindigen door gebruiker en beheerder, uitloggen maakt het cookie waardeloos |
| Toegang (V8) | ✅ Eén ingang (`Toegang`), Row Level Security als tweede slot, een test die elke pagina en elk adres langsloopt. Open: aparte databaserollen |
| Versleuteling en verbinding (V11, V12) | ✅ Sleutels met een certificaat; TLS, schijf en back-up horen bij de server |
| Instellingen en onderdelen (V13, V15) | ✅ Productie dicht, vaste pakketten, onderdelenlijst. Open: code scanning en secret scanning in GitHub |
| Gegevens (V14) | ✅ Niets in de cache, geen klantgegevens in het technische log, inzage vastgelegd |
| Log en fouten (V16) | ✅ Inloggen, geweigerde toegang, inzage en wijzigingen; het log is alleen aan te vullen. Open: het log ook buiten de server bewaren en een melding per e-mail |

**Wat software alleen niet oplost** en vóór online gaan nodig is: een pentest door een ander, een hoster met de criteria
uit §4.11 en de verwerkersovereenkomsten, de Windows-app ondertekenen, een geoefend herstel van de back-up en iemand die
de signalen ook leest.

## 5. Wat er nu al gebouwd is

1. **XML veilig lezen** (UBL, CAMT.053): geen DTD, geen externe verwijzingen.
2. **Begrensd inlezen** van PDF's (grootte, pagina's, bijlagen), met een nette fout bij een beschadigd of
   beveiligd bestand.
3. **Type op inhoud** voor PDF en XML.
4. **Virusscan vóór het openen** met ClamAV (clamd), fail closed; te proberen met
   `boekerhouden herken factuur.pdf --clamav 127.0.0.1:3310`.
5. **Signalen in het inkoopvoorstel**:
   - afwijkend IBAN bij een bekende leverancier;
   - dubbele factuur;
   - onbekende leverancier;
   - bedrag boven de limiet (als die is ingesteld);
   - gesloten periode.

   Elk signaal houdt automatisch verwerken tegen.
6. **Scheiding van administraties** (A6a): alleen via `Toegang`, query filter per administratie, negatieve tests.
7. **Onwijzigbaar journaal** (A6a): hash-keten met volgnummers, triggers tegen wijzigen en verwijderen van boekingen
   en het wijzigingslog, en een ketencontrole die ook vindt wat er met uitgeschakelde triggers is veranderd.
8. **Beveiligingsheaders** (A6a): strikte CSP zonder inline scripts, `frame-ancestors 'none'`, `X-Frame-Options:
   DENY`, `nosniff`, `Referrer-Policy` en `Permissions-Policy`; Data Protection-sleutels in de database.
9. **Tweestapsverificatie** (A6b): authenticator-app met herstelcodes en passkeys; verplicht voor de beheerder.
10. **Inkoop** (A7): virusscan vóór elke upload met quarantaine, opslag op hash, documenten alleen via de
    toegangscontrole en met een CSP-sandbox, het signaal *afwijkend bedrag*, de bedraglimiet per administratie, en
    het IBAN van een relatie alleen wijzigen na het wachtwoord, met oud en nieuw in het log. Regels en instellingen
    alleen door het kantoor.
11. **Factuurviewer** (A7): pdf.js staat lokaal in de app (geen CDN), zodat de CSP alleen eigen scripts blijft
    toestaan; `isEvalSupported` staat uit. De tekst uit een aangewezen gebied haalt de server zelf uit de PDF,
    via `Toegang` (een buitenstaander krijgt niets). Het externe venster praat alleen met vensters van dezelfde
    site (`BroadcastChannel`) en haalt de PDF via hetzelfde beveiligde adres.
12. **Leren met herbevestiging**: een geleerde leverancier met een hoger bedrag (boven 1,25 keer het hoogste
    bevestigde), een ander IBAN of een nieuwe postcode komt ter controle naar boven, en daarna moet het patroon
    opnieuw worden bevestigd voordat het pakket weer zelf boekt.
13. **Kantoorinstellingen**: alleen de beheerder; dat controleert de dienst zelf (rol uit de gebruikersopslag),
    niet alleen de pagina. Elke wijziging komt met oud en nieuw in het log, ook bij een administratie.
14. **Documentmap**: de map moet een volledig pad zijn zonder `..`; de variabelen (naam van de administratie,
    leverancier) worden ontdaan van padtekens en verboden namen, zodat een naam nooit buiten de gekozen map kan
    schrijven. Bestaande bestanden worden nooit overschreven. Online (F2) mag alleen de beheerder een map kiezen,
    of verdwijnt de keuze: dan schrijft een server niet naar een map die een gebruiker opgeeft.
15. **Windows-app voor de tests**: geen netwerk: geen webserver en geen databaseserver, alleen een SQLite-bestand
    in de map van de Windows-gebruiker. Er is geen inloggen; wie de pc-sessie heeft, is de gebruiker (de pc zelf
    beschermt met Windows-aanmelding en BitLocker). Boekingen en het log blijven onwijzigbaar (triggers, hash-keten),
    uploads worden niet door het pakket gescand (eigen bestanden op de eigen pc; de virusscanner van Windows doet
    dat al), en een document opent alleen als PDF of XML. Bedoeld
    voor tests op één pc, niet voor een kantoor met meerdere gebruikers (daarvoor de server, §4.11).
16. **Windows-app als kantoorserver** (november 2026, besluit van de gebruiker: gegevens op één pc op kantoor,
    aanmelden met het Windows-account zonder wachtwoord). Eén pc deelt zijn gegevens (*Beheer, Delen*): de Windows-app
    start dan dezelfde webapp in zijn eigen proces (`Kantoorserver.Start`) op het SQLite-bestand, en luistert op het
    kantoornetwerk (poort 5095). De andere pc's draaien de Windows-app als *werkplek*: alleen een venster op die server.
    - **Geen wachtwoorden, wel een sleutel per werkplek.** Een werkplek is één Windows-gebruiker op één pc. De app
      maakt daar een sleutelpaar (ECDSA P-256); de geheime sleutel staat in de gegevensmap van die gebruiker,
      versleuteld met zijn Windows-account (DPAPI). De werkplek meldt zich met de publieke sleutel
      (`/werkplek/meld`); de beheerder koppelt hem aan een gebruiker (`ApparaatDienst.Koppel`). Inloggen is een
      eenmalige uitdaging (één minuut geldig) ondertekenen (`/werkplek/binnen`); daarna geldt het gewone sessiecookie.
      Een andere pc of een ander Windows-account kan zich dus niet als deze gebruiker voordoen; de naam van het
      Windows-account die de werkplek opgeeft is alleen ter herkenning. **Wie achter een ontgrendelde, gekoppelde pc
      zit, werkt onder die naam**: dat is de bewuste keuze; vergrendelen bij weglopen is de maatregel.
    - **Versleuteld, met een vastgelegd certificaat.** De server maakt één keer een eigen certificaat (in de
      gegevensmap, naast de gegevens). Het is door niemand ondertekend: de werkplek legt de vingerafdruk vast bij de
      eerste verbinding en neemt daarna alleen dat certificaat aan (ook het venster zelf). De **controlecode** die bij
      het koppelen op beide schermen staat, hangt af van de sleutel van de werkplek én het certificaat dat de werkplek
      zag: zit er bij die eerste verbinding iemand tussen, dan verschillen de codes. De beheerder vergelijkt ze.
    - **Geen inlogpagina.** Op de kantoorserver bestaan de pagina's voor wachtwoord, tweestap en passkeys niet; een
      gewone browser ziet alleen "deze pc is niet gekoppeld". Melden en inloggen zijn begrensd per adres (60 per
      minuut) en er kunnen hoogstens 25 werkplekken tegelijk wachten; een aanmelding waar niets mee gebeurt, verdwijnt
      na 14 dagen. Een afgewezen of ontkoppelde werkplek blijft geweigerd (`ApparaatDienst.Weiger`): hij staat niet
      opnieuw te wachten en telt niet mee voor die 25, tot de beheerder hem weer toelaat (`Toelaten`) of uit de lijst
      haalt (`Verwijder`; meldt hij zich daarna, dan wacht hij opnieuw). Tweestap voor de beheerder (B1) geldt hier niet: de beheerder is de gebruiker van de kantoor-pc en
      komt alleen daar binnen, met de sleutel van die pc.
    - **Toegang.** Ongewijzigd: per administratie een lidmaatschap met een rol (`Toegang`); de beheerder zet dat per
      gebruiker (*Gebruikers en toegang*). Een gebruiker uitzetten werkt direct voor nieuwe aanmeldingen; zijn lopende
      sessies vervallen bij de eerstvolgende controle van het beveiligingsstempel (binnen een minuut). Een sessie op de
      kantoorserver hoort bij de werkplek waarmee hij inlogde: het cookie draagt de vingerafdruk van die werkplek (claim
      `werkplek`, ook als het cookie ververst wordt), en bij dezelfde controle (het cookie in `Stempelcontrole`, een
      open scherm in `HervaliderendeAuthenticatieStatus`) moet die werkplek nog aan dezelfde gebruiker gekoppeld zijn
      (`ApparaatDienst.HoortBijWerkplek`); een sessie zonder werkplek komt er niet binnen. Een werkplek ontkoppelen of
      aan een ander koppelen beëindigt zo binnen een minuut de sessie op die werkplek, ook een open venster: dat meldt
      zich opnieuw en wacht dan op de beheerder, of logt in als de nieuwe gebruiker. De andere werkplekken van de vorige
      gebruiker werken gewoon door, zonder dat er invoer verloren gaat. De werkplek van de kantoor-pc zelf (het venster
      van de server; de app geeft zijn vingerafdruk mee als `Kantoorserver:EigenWerkplek`) is niet te ontkoppelen of aan
      een ander te koppelen: de app koppelt hem bij elke start aan de gebruiker van die pc, en anders sloot de beheerder
      zichzelf buiten tot een herstart, die ook de andere pc's stopt. In de lijst staat hij als *kantoor-pc*.
    - **Wat blijft zoals in de Windows-app alleen**: geen virusscan door het pakket (bestanden van de eigen
      medewerkers; de virusscanner van Windows), updates en reservekopieën op de kantoor-pc (vóór de server start),
      documentmap, tekstherkenning en PDF op de kantoor-pc. De kantoor-pc moet aan staan met de app open.
    - **Niet hiervoor bedoeld**: toegang van buiten kantoor (thuis, klanten). Zet de poort niet open naar internet;
      daarvoor is de gehoste server met wachtwoord en tweestap (§4.11).
    Getest: `WerkplekTests` (melden, koppelen, inloggen, ontkoppelen met een lopende sessie terwijl een andere werkplek
    doorwerkt, de werkplek van de kantoor-pc, en wat niet mag) en `KantoorserverProcesTests` (de echte server als
    proces, met het vastgelegde certificaat); de CI start de Windows-app ook als kantoorserver.
17. **Sleutels en bouwstraat** (december 2026, na het onderzoek in §4.14):
    - de Data Protection-sleutels in de database zijn buiten Windows versleuteld met een certificaat uit een bestand
      (`Sleutels:Certificaat`, het wachtwoord in `Sleutels:Wachtwoord` uit de omgeving, oudere certificaten in
      `Sleutels:OudeCertificaten`); zonder certificaat start een server niet, alleen bij het ontwikkelen mag het
      (`Sleutelbescherming`, getest in `SleutelbeschermingTests`: versleuteld opgeslagen, terug te lezen na een herstart
      en na een wissel van certificaat, weigeren zonder certificaat, oude leesbare sleutels ingetrokken);
    - de CI mag alleen lezen, de actions staan op een commit, pakketten worden in *locked mode* hersteld volgens
      `packages.lock.json`, en `nuget.config` laat alleen nuget.org toe (`BouwstraatTests`).
18. **Documenten lezen in een apart proces** (december 2026, §4.15): `Leesproces` en `Lezerproces`
    (`src/Boekerhouden.Documenten/Lezen`) in de app, `Boekerhouden.Lezer` als programma ernaast. Getest met bestanden die
    geheugen of tijd opmaken, een nagebootst vijandig leesproces, en een proef die vanuit het leesproces bestanden,
    netwerk, programma's en andere processen probeert (`LeesprocesTests`); op Windows doet de CI die proef in de echte app
    (`Leesproef`).

19. **Sessies en inloggen volgens ASVS 5.0** (december 2026, §4.1, §4.16): `SessieDienst` met de tabel `Sessies`,
    `Sessieplek` en `Landen` (ongewoon land, gestolen cookie), `EenmaligeCode`, de tweede stap voor iedereen,
    `VeelgebruiktWachtwoordValidator` op sterkte, `__Host-`-cookies en de onderdelenlijst. Getest in `SessieTests`,
    `ToegangsinventarisTests` en `ProductiecookieTests`. Na deze update logt iedereen één keer opnieuw in.

Bekende beperking: de databaserol van de app is eigenaar van de tabellen en kan de triggers dus uitschakelen. De
hash-keten maakt zo'n wijziging zichtbaar; aparte databaserollen (app zonder eigenaarschap) volgen vóór F2.

## 6. Volgorde

| Plakje | Beveiliging die erbij hoort |
|---|---|
| A6 webapp ✅ | Administraties met rechten, global query filters, negatieve tests, beveiligingsheaders, Data Protection-sleutels, tweestapsverificatie met TOTP en passkeys (verplicht voor de beheerder), geboekt = onwijzigbaar, hash-keten, log alleen toevoegen. Nog open: het register van maatregelen (§4.13) |
| A7 inkoop ✅ | Scan vóór elke upload, quarantaine, uploads op type en grootte, opslag op hash, bedraglimiet als optie per administratie, afwijkend bedrag, IBAN wijzigen met bevestiging. Nog open: ClamAV installeren op de server-pc, melding aan andere gebruikers bij een IBAN-wijziging |
| A8 bank | Dubbele mutaties weigeren (sleutel per mutatie ✅ in het domein), bankregels alleen door het kantoor |
| A10 periodes | Afgesloten periodes, heropenen met een reden |
| december 2026 ✅ | Documenten lezen in een apart proces zonder databasewachtwoord en, op Linux, zonder bestanden en netwerk (§4.15) |
| later, Windows | Het leesproces in een AppContainer: ook lezen van bestanden en netwerk dicht (§4.15) |
| december 2026 ✅ | Bouwstraat alleen-lezen met actions op een commit, NuGet-lockbestanden en alleen nuget.org, Data Protection-sleutels versleuteld met een certificaat buiten Windows (§4.14) |
| december 2026 ✅ | Tweede stap voor iedereen, sessies op de server met een tijdslot, ongewoon land als signaal, wachtwoordsterkte, onderdelenlijst (§4.1, §4.16) |
| december 2026 ✅ | Alles van een administratie downloaden bij vertrek, met grenzen en een signaal; archiveren door de beheerder (§4.12) |
| vóór online (F2) | *Alleen passkeys* aanzetten voor kantoor en beheerder, aparte databaserollen, melding per e-mail, hoster kiezen met de criteria uit §4.11, pentest, verwerkersovereenkomsten (§4.14) |
| App voor ondernemers (M1–M7) | Klant als eigen soort gebruiker, uitnodigen met link en activatiecode, sleutel per toestel in de chip met biometrie, tokens gebonden aan het toestel, versturen in stukken met controlegetal, push zonder inhoud, pentest van app en API; zie [mobiele-app.md](mobiele-app.md) |

## 7. Besluiten (26 oktober 2026)

| # | Onderwerp | Besluit |
|---|---|---|
| B1 | Tweede factor | **TOTP én passkeys**. De gebruiker kiest; verplicht voor de beheerder en voor iedereen online. December 2026: het kantoor kan voor beheerders en medewerkers *alleen passkeys* aanzetten (§4.14) |
| B2 | Bedraglimiet automatisch verwerken | **Standaard geen limiet**, maar per administratie in te stellen als optie |
| B3 | Virusscan | **Al op kantoor**: ClamAV op de server-pc. Elk bestand wordt gescand voordat het pakket het opent |
| B4 | Certificering | **Mogelijk op termijn** (ISO 27001 of ISAE 3402). Daarom nu al het register van maatregelen en bewijs bijhouden (§4.13) |
| B5 | Hosting | **In Nederland**. De partijen zijn nog niet in kaart gebracht; de criteria staan in §4.11 |
