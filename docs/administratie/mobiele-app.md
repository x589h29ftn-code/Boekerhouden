# App voor ondernemers (iOS en Android)

*Ontwerp, 19 december 2026. De besluiten MA1–MA13 zijn genomen (§14). De schermen zijn ontworpen als Razor-componenten
met verzonnen gegevens (§9, ontwerpbord op `http://localhost:5100/ontwerp.html`); de rest is nog niet gebouwd.*

Een app waarmee een klant van het kantoor zijn administratie inziet, bonnen en facturen fotografeert of doorstuurt,
zijn cijfers volgt en vragen stelt aan de boekhouder. Dit document beschrijft:

- wat de app doet;
- hoe de beheerder klanten toegang geeft;
- hoe we zorgen dat een klant alleen zijn eigen administratie ziet;
- hoe gegevens veilig van de telefoon naar Sifer gaan.

Het bouwt voort op [beveiliging.md](beveiliging.md) (fase 2: online voor ondernemers) en op wat er al is:

- `Toegang`, met de rollen per administratie;
- de werkplekkoppeling met sleutels (`ApparaatDienst`);
- de inleesketen (`InleesDienst`);
- het dashboard (`DashboardDienst`).

## In het kort

1. **De app werkt alleen met een Sifer die online staat** (gehost in Nederland, fase 2). De kantoorserver op een
   Windows-pc mag niet van buiten bereikbaar zijn. Online gaan komt dus eerst (§2).
2. **Een klant is een ander soort gebruiker dan een medewerker.** Hij komt nooit in de schermen van het kantoor en
   krijgt nooit de rol kantoor. Hij ziet alleen de administraties waarvan hij lid is, met een rol per administratie
   (§3).
3. **Alleen de beheerder geeft toegang.** Hij maakt de klant aan, koppelt hem aan zijn administratie(s) en stuurt een
   uitnodiging. De klant activeert met de link uit de e-mail plus een code die hij via een ander kanaal krijgt (§4).
4. **Tweestap is verplicht.** Koppelen gaat met wachtwoord plus passkey of authenticator-app. Daarna opent de klant
   de app met Face ID, vingerafdruk of toestelcode. Die ontgrendelen een sleutel die de chip van de telefoon nooit
   verlaat (§5).
5. **Een klant ziet niets van een ander, door zeven lagen achter elkaar.** De API heeft alleen eindpunten voor
   klanten. Daarachter komen de bestaande `Toegang` en de query filter, dan Row Level Security in de database en eigen
   antwoordmodellen zonder interne velden. Bij elk eindpunt hoort een test die het tegendeel probeert (§6).
6. **Versturen gaat versleuteld, in stukken en met hervatten.** Elk verzoek is ondertekend met de sleutel van het
   toestel en elk stuk heeft een controlegetal. De server scant op virussen voordat hij iets opent. Daarna gaat het
   document door dezelfde keten als nu: herkennen, inkoop of verkoop, vanzelf geboekt of naar de werklijst (§7).
7. **Per administratie kiest de beheerder de werkwijze**: *bank en bonnen* (een tabblad Bank zoals een bank-app; veeg
   naar rechts = privé, meteen geboekt met ongedaan maken; veeg naar links = bon toevoegen; ontbrekende bonnen zet Sifer
   zelf klaar) of *alleen uploaden* (inkoop of verkoop met een opmerking, meer niet) (§7a).
8. **Er blijft weinig op de telefoon staan.** Alleen zendingen die nog verstuurd moeten worden, versleuteld en niet in
   de fotobibliotheek. Ze worden gewist zodra de server de ontvangst bevestigt (§8).
9. **Vragen aan de boekhouder gaan in Sifer zelf, niet via WhatsApp of e-mail.** Het kantoor kan ook vragen stellen,
   zoals "Waar hoort deze pinbetaling bij?", en de klant antwoordt met een foto van de bon (§10).

## 1. Wat de app doet, en wat niet

Voor de **ondernemer** (en eventueel zijn compagnon of een medewerker), niet voor het kantoor: het kantoor werkt in
de webapp.

| Onderdeel | Wat de klant doet |
|---|---|
| **Overzicht** | Zijn cijfers van vandaag: bank en kas, btw van deze periode, omzet en resultaat per maand, wie hem nog moet betalen, wat hij nog moet betalen, liquiditeit |
| **Scannen** | Een bon of papieren factuur fotograferen, of een PDF delen vanuit mail of een andere app. Sifer zet hem in inkoop of verkoop |
| **Bank** (werkwijze *bank en bonnen*, §7a) | De afschriften zoals in een bank-app: per betaling zonder bon een bon toevoegen (veeg naar links) of privé aangeven (veeg naar rechts, meteen geboekt) |
| **Berichten** | Vragen van het kantoor beantwoorden (zakelijk of privé, een foto), een vraag stellen aan de boekhouder met een foto of document erbij, en de antwoorden lezen |
| **Inzien** | Verkoopfacturen en hun stand, openstaande posten, ingestuurde documenten met hun stand (ontvangen, herkend, geboekt) |

Wat de app **bewust niet** doet:

- **boeken**, regels of het rekeningschema wijzigen, de btw-aangifte vastleggen, IBAN's van relaties wijzigen,
  perioden afsluiten. Het kantoor boekt, of Sifer zelf met de regels en het leergeheugen. Dat geeft minder fouten,
  een kleinere aanvalsroute en een eenvoudige app;
- **betalen**: Sifer betaalt nooit zelf (beveiliging §4.4);
- in de eerste versie **geen verkoopfacturen maken** (besluit MA11);
- **geen hele administratie offline** op de telefoon (§8).

## 2. Voorwaarde: Sifer online

De app moet via internet bij de gegevens kunnen. Nu staat Sifer:

- als webapp op de server-pc van het kantoor (PostgreSQL, alleen intern);
- of als Windows-app met de kantoorserver op het kantoornetwerk (SQLite, poort 5095).

Geen van beide mag open naar internet (beveiliging §4.11 en punt 16 in §5). Er zijn twee varianten:

| | **A. Alles op de gehoste server** | **B. Brievenbus** |
|---|---|---|
| Hoe | Sifer draait bij een hoster in Nederland (criteria in beveiliging §4.11). Het kantoor werkt in de webapp, de klant in de app; één database | De gegevens blijven op kantoor. Een kleine dienst in de cloud neemt alleen zendingen aan, versleuteld met de publieke sleutel van het kantoor, zodat de brievenbus ze zelf niet kan lezen. De kantoor-pc haalt ze op |
| Scannen | Ja | Ja |
| Overzicht, inzien, berichten | Ja, altijd actueel | Alleen als het kantoor cijfers en antwoorden naar buiten zet; dan staan ze toch online, en dubbel |
| Werk | De maatregelen van fase 2 (§16), en de administraties overzetten van de Windows-kantoorserver | Eigen protocol, eigen sleutelbeheer, en later alsnog A |

**Advies: A** (besluit MA1). B kan alleen als korte tussenstap als het kantoor de gegevens per se op kantoor wil
houden, en dan alleen voor scannen.

Voor A moeten de administraties van de Windows-kantoorserver (SQLite) over naar de gehoste server (PostgreSQL),
met documenten, gebruikers en het wijzigingslog. Per administratie kan dat met de auditfile, maar die neemt geen
documenten of bankafschriften mee (README §3.11). Een volledige overzetting is dus nieuw werk (§15, M0).

## 3. Wie is wie

Nu kent Sifer rollen op twee niveaus:

| Niveau | Rollen |
|---|---|
| In het pakket (`Rollen`) | **Beheerder** (gebruikers en toegang, geen cijfers zonder lidmaatschap), **Kantoor** (mag administraties aanmaken) |
| Per administratie (`Lidmaatschapsrol`) | **Inzien**, **Ondernemer**, **Kantoor** |

Daar komt bij: **het soort gebruiker** (`Gebruiker.Soort`): *medewerker* van het kantoor of *klant*. Een klant:

- heeft nooit een rol in het pakket: geen beheerder, geen kantoor;
- heeft per administratie hoogstens de rol ondernemer, alleen inzien of alleen aanleveren, nooit kantoor;
- komt **nooit in de schermen van het kantoor**. De webapp laat alleen medewerkers toe. Een klant die op de website
  inlogt, ziet alleen zijn accountpagina (wachtwoord, tweestap, apparaten) en later eventueel het klantportaal
  (MA10).

Dit wordt drie keer afgedwongen: in de dienst (`GebruikerDienst` weigert het), in de database (een check constraint)
en in een test.

**Rollen van een klant per administratie:**

| Rol | Overzicht en cijfers | Scannen en versturen | Berichten | Facturen en documenten |
|---|---|---|---|---|
| **Ondernemer** | ja | ja | ja | ja |
| **Alleen inzien** (compagnon, financier) | ja | nee | lezen en sturen | ja |
| **Alleen aanleveren** (nieuw; bijv. een medewerker met bonnen) | nee | ja | alleen eigen vragen | alleen eigen zendingen |

De rol *alleen aanleveren* (besluit MA9) is het principe van minste rechten: wie alleen bonnetjes inlevert, ziet de
omzet niet. In `Toegang` komt er een recht `Aanleveren` bij. **Let op:** nu geeft `Toegang.Mag` het recht `Lezen`
aan elke rol. Voor *alleen aanleveren* moet dat nee worden. Daarom moeten alle diensten opnieuw langs de negatieve
tests (`ToegangOveralTests`).

Eén klant kan bij meer administraties horen (bijv. een holding en een werkmaatschappij, of een eenmanszaak en een
vof). Dan is het één account met een lidmaatschap per administratie, en wisselt hij in de app tussen administraties.

## 4. Een klant toegang geven, stap voor stap

In de webapp komt per administratie een tabblad **Toegang** (onder Instellingen). Daarin staat wie er bij kan:
medewerkers en klanten, elk met rol, apparaten en laatst gezien. Dat is meteen het overzicht voor de toegangsreview
van elk kwartaal (beveiliging §4.12).

| Stap | Wie | Wat |
|---|---|---|
| 1. Uitnodigen | Beheerder | *Klant uitnodigen*: naam, e-mailadres en rol. Bestaat het e-mailadres al als klant (een tweede administratie), dan komt er alleen een lidmaatschap bij. In het wijzigingslog |
| 2. E-mail | Sifer | Een e-mail met een link om te activeren: eenmalig, 48 uur geldig, en in de database alleen als hash bewaard (beveiliging §4.1). Geen cijfers of namen van relaties in de mail, alleen "je boekhouder nodigt je uit voor Sifer" |
| 3. Activatiecode | Beheerder | Sifer toont één keer een code van 6 cijfers. De beheerder geeft die via een **ander kanaal** door: telefonisch, persoonlijk of per sms. Wie alleen de mailbox van de klant in handen heeft, komt er zo niet in (MA5) |
| 4. Activeren | Klant | De link opent de app (of de winkel om hem te installeren). De klant typt de code, kiest een wachtwoord (minstens 12 tekens, gecontroleerd op gelekte wachtwoorden) en stelt de tweede factor in: een **passkey** (aangeraden) of een **authenticator-app** met herstelcodes. Overslaan kan niet |
| 5. Toestel koppelen | App | De app maakt een sleutel in de chip van de telefoon en meldt de publieke sleutel bij Sifer (§5). De klant ziet zijn administratie |
| 6. Controleren | Beheerder | Bij Toegang staat de klant als actief, met zijn toestel ("iPhone van J. Jansen, gekoppeld 19-12-2026") |

Daarna, alles in het wijzigingslog:

- **wijzigen**: andere rol, een administratie erbij of eraf, een toestel ontkoppelen;
- **wachtwoord of tweestap kwijt**: alleen de beheerder zet het terug, nadat hij de klant telefonisch op een bekend
  nummer heeft gesproken. Terugzetten ontkoppelt alle toestellen, en de klant doorloopt stap 2 tot en met 5 opnieuw;
- **einde van de klantrelatie**: het lidmaatschap eraf, of het account uit. Binnen een minuut kan de klant er niet
  meer in (het beveiligingsstempel zoals nu, en tokens van hoogstens 5 minuten, §5).

Een klant kan zelf geen anderen uitnodigen. Een eigen medewerker (*alleen aanleveren*) vraagt hij aan bij het kantoor.

## 5. Inloggen en tweestap in de app

Er zijn drie momenten:

**a. Koppelen** (de eerste keer, of een nieuw toestel)

- Inloggen gebeurt in de **systeembrowser** (iOS: `ASWebAuthenticationSession`, Android: Custom Tabs), op de eigen
  inlogpagina van Sifer, met wachtwoord plus passkey of authenticator-code. Dat is de gangbare manier voor apps
  (RFC 8252, met PKCE). De app ziet het wachtwoord nooit. Lockout, de inlogrem (`Inlogrem`) en de controle op
  gelekte wachtwoorden werken daar al.
- Daarna maakt de app een **sleutelpaar in de chip** van de telefoon: de Secure Enclave van de iPhone, of de
  Keystore van Android (StrongBox waar die er is). Het is ECDSA P-256, dezelfde soort sleutel als de werkplekken van
  de kantoorserver. De geheime sleutel kan de chip niet uit; gebruiken kan alleen na Face ID, vingerafdruk of
  toestelcode.
- De publieke sleutel komt bij Sifer als **apparaat** van de klant, zoals nu een werkplek (`Apparaat`, met de soort
  *mobiel*).
- De klant krijgt een e-mail "Er is een nieuw toestel gekoppeld aan je Sifer-account", en het kantoor ziet het
  toestel bij Toegang.
- **Geen schermvergrendeling op de telefoon, geen Sifer**: de app koppelt niet als er geen toestelcode of biometrie
  is ingesteld.

**b. Dagelijks**

- De klant opent de app. De telefoon vraagt Face ID, vingerafdruk of toestelcode, en ontgrendelt daarmee de sleutel.
- De app ondertekent een uitdaging van de server en krijgt een **toegangstoken van 5 minuten**. Dat token is
  gebonden aan de sleutel: elk verzoek draagt een handtekening van het toestel (DPoP, RFC 9449). Een onderschept
  token is zonder die sleutel waardeloos.
- Dit zijn de **twee factoren**: bezit (de sleutel in de chip van deze telefoon) en biometrie of toestelcode. Het
  werkt zoals de app van een bank.
- Na 5 minuten op de achtergrond vergrendelt de app. In het overzicht van open apps is het scherm vervaagd.

**c. Opnieuw volledig inloggen** (wachtwoord plus tweede factor)

- elke **90 dagen** (MA3);
- na het toevoegen van een **nieuwe vingerafdruk of gezicht** op de telefoon: de sleutel is gebonden aan de huidige
  biometrie en vervalt dan vanzelf (iOS `biometryCurrentSet`, Android invalidated by enrollment). Zo kan een
  huisgenoot die zijn eigen vingerafdruk toevoegt niet in Sifer;
- na opnieuw installeren van de app, of nadat het wachtwoord is teruggezet.

**Geen sms als tweede factor**: sms is te onderscheppen en een simkaart is over te zetten (*SIM swapping*).

**Telefoon kwijt of gestolen:**

- zonder biometrie of toestelcode is de sleutel niet te gebruiken;
- de klant ontkoppelt het toestel op de website (*Mijn apparaten*, inloggen met tweestap op een ander apparaat), of
  belt het kantoor, dat het bij Toegang ontkoppelt;
- binnen een minuut werkt het toestel niet meer, en bij het volgende contact wist de app zijn gegevens.

## 6. Hoe we zorgen dat een klant niets anders ziet

Dit is het belangrijkste risico van online gaan (beveiliging §4.2): klant A ziet de cijfers van klant B. Daarom
zeven lagen achter elkaar. Elke laag alleen zou al genoeg moeten zijn.

```
 app ──── TLS 1.3, vastgelegd certificaat ────▶ /api/app/v1                   1. smalle API: alleen eindpunten voor klanten
                                                  │ token van deze klant,
                                                  │ ondertekend door dit toestel  2. wie en met welk toestel
                                                  │ soort = klant                  3. klant ≠ medewerker
                                                  ▼
                                    Toegang.Open(wie, administratie, recht)      4. lidmaatschap en recht, elk verzoek opnieuw
                                                  ▼
                                    AdministratieDbContext (query filter)        5. de code ziet alleen deze administratie
                                                  ▼
                                    PostgreSQL Row Level Security                6. de database ziet alleen deze administratie
                                                  ▼
                                    antwoord in een eigen model voor de app      7. geen interne velden
```

| Laag | Hoe |
|---|---|
| 1. Smalle API | De app praat alleen met `/api/app/v1`: een vaste lijst eindpunten voor klanten (§11). De schermen van het kantoor (Blazor Server) zijn met een app-token niet bereikbaar, en de API niet met een cookie. Elk heeft een eigen manier van inloggen |
| 2. Wie en welk toestel | Het token hoort bij één gebruiker en één toestel, en elk verzoek is ondertekend met de sleutel van dat toestel. Rechten staan niet in het token: Sifer kijkt bij elk verzoek opnieuw, dus intrekken werkt meteen |
| 3. Klant ≠ medewerker | `Gebruiker.Soort` in de database; de kantoorschermen eisen *medewerker*. Een klant kan niet de rol kantoor of beheerder krijgen (§3) |
| 4. `Toegang` | Ongewijzigd de enige weg naar de gegevens. De administratie in het adres wordt gecontroleerd tegen het lidmaatschap. ID's zijn GUID's, en een weigering zegt "bestaat niet of geen toegang", zodat niet te zien is dat iets bestaat |
| 5. Query filter | Ongewijzigd: elke tabel met administratiegegevens is gefilterd op de geopende administratie, en opslaan in een andere administratie weigert de context |
| 6. Row Level Security | Al gepland vóór fase 2: per transactie zet Sifer `app.administratie`, en een policy op elke tabel met een `AdministratieId` laat alleen die rijen zien. Een vergeten filter in de code geeft dan nog steeds niets van een ander. Met aparte databaserollen: de app is geen eigenaar van de tabellen en kan de triggers niet uitzetten |
| 7. Eigen antwoordmodellen | De API geeft nooit een entiteit uit de database terug, maar een eigen model met alleen wat de klant mag zien. Er zit dus nooit iets in uit het leergeheugen, de regels, interne notities, het wijzigingslog of wie bij het kantoor wat deed |

**Bewijs met tests** (een eindpunt zonder deze tests wordt niet opgeleverd, zoals nu bij de diensten):

- per eindpunt: klant A op administratie B geeft *niet gevonden*. Ook geweigerd: *alleen aanleveren* op cijfers,
  *alleen inzien* bij versturen, een uitgezette klant, een ontkoppeld toestel, een token met de handtekening van een
  ander toestel, een verlopen token en een medewerker met een app-token;
- een **inventaristest**: elk eindpunt in de routetabel moet in de lijst met negatieve tests staan. Een nieuw
  eindpunt zonder test laat de build falen (zoals de test op `Paginahulp`);
- een **velden-test**: van elk antwoordmodel staan de velden vast in de test. Een nieuw veld moet bewust worden
  toegevoegd, zodat er nooit per ongeluk iets intern meekomt;
- `ToegangOveralTests` blijft voor elke dienstmethode controleren wat een buitenstaander krijgt;
- vóór de livegang een **pentest** van app en API door een externe partij (§12).

**Bewaking**: per verzoek een regel in het technische log: gebruiker, toestel, administratie, eindpunt en uitkomst,
zonder inhoud. Krijgt een toestel veel *niet gevonden* of foute handtekeningen achter elkaar (iemand probeert ID's
uit), dan blokkeert Sifer het toestel en krijgt de beheerder een melding.

## 7. Gegevens versturen: van foto tot boeking

```
 Telefoon                                   Server (Nederland)                          Kantoor
 ────────                                   ──────────────────                          ───────
 foto's (pagina's) of een gedeelde PDF
   │ randen zoeken (toestel), bijsnijden (§7b)
   │ inkoop of verkoop
   │ opmerking (mag leeg)
   │ (vanuit Bank: de betaling waar hij bij hoort)
   ▼
 zending versleuteld in de app
   │ (ook zonder bereik; niet in de fotobibliotheek)
   ▼
 in stukken versturen: TLS 1.3, ondertekend
 met de toestelsleutel, SHA-256 per stuk en
 van het geheel, hervatten na onderbreking
   ────────────────────────────────────────▶ ontvangen, apart van de rest (quarantaine)
                                              │ grootte, soort op inhoud, SHA-256 klopt
 ◀─────────────── ontvangstbevestiging ───────┤
 zending van het toestel gewist               │ virusscan (ClamAV, fail closed)
                                              │ foto → scan (Fotoverbetering), pagina's → één PDF
                                              │ herkennen in een apart proces zonder netwerk
                                              │ InleesDienst: verkoop (eigen IBAN of KvK) of inkoop
                                              ▼
                                            regels en leergeheugen
                                              ├─ vanzelf geboekt ───────────────────────▶ inkoop- of verkoopboek
                                              └─ te verwerken ──────────────────────────▶ werklijst van het kantoor
 ◀───── stand in de app: ontvangen · herkend · geboekt · vraag ─────┘
```

| Onderdeel | Hoe |
|---|---|
| **Inkoop of verkoop** | De klant kiest (standaard inkoop), en zet er eventueel een opmerking bij. Meer niet (wens gebruiker, december 2026). Sifer controleert het: `InleesDienst` herkent een verkoopfactuur aan het eigen IBAN of KvK-nummer. Spreekt de factuur de keuze tegen (bijv. de eigen naam staat als klant op een "verkoop"), dan komt hij in de werklijst met dat signaal |
| **Opmerking** | Vrije tekst voor het kantoor, bijv. "lunch met een klant" of "privé betaald". Staat bij het document in de werklijst |
| **Bij een betaling** | Vanuit Bank (§7a) hoort de bon bij één betaling: dan is het inkoop, en koppelt Sifer hem meteen aan die mutatie (het afletteren hoeft niet te zoeken) |
| **Meer pagina's** | Een zending is één document. Meerdere foto's (een lange bon, een factuur van drie pagina's) maakt de server tot één PDF, met de foto's ongewijzigd als pagina's. Dat is nieuw: nu kan één foto per document (README §3.20, "nog niet") |
| **Meer bonnen achter elkaar** | Een stapel bonnen fotograferen in één keer: elke bon wordt een eigen zending |
| **Fotoformaat** | iPhones maken HEIC-foto's, en die leest Sifer nog niet. De app maakt er op het toestel JPEG van, op volle grootte (de herkenning heeft de volle resolutie nodig; README §3.20) |
| **Delen vanuit andere apps** | Via het deelmenu van iOS of Android: PDF, JPEG, PNG of een e-factuur (UBL), uit mail, WhatsApp, de bestanden-app of de site van een leverancier. Hetzelfde pad als een foto |
| **Versturen** | De app zet de zending klaar (begin, met een eigen sleutel per zending), stuurt stukken van ongeveer 1 MB en sluit af met de SHA-256 van het geheel. Valt de verbinding weg (trein, kelder), dan gaat het verder waar het was. Doet de app iets opnieuw, dan maakt de sleutel per zending dat er toch maar één aankomt |
| **Ontvangstbevestiging** | Pas als de server het hele bestand heeft, het controlegetal klopt en het is opgeslagen. Daarna wist de app zijn kopie. Het origineel blijft ongewijzigd op de server (bewaarplicht) |
| **Dubbel** | Hetzelfde bestand nog eens (dezelfde SHA-256) geeft "al ontvangen", zoals nu bij inkoop |
| **Grenzen** | Een bestand hoogstens 20 MB, een zending hoogstens 20 pagina's, en per toestel een maximum per uur (bijv. 200 zendingen), tegen vollopen |
| **Op de server** | Dezelfde maatregelen als nu (beveiliging §4.5): virusscan vóór het openen (fail closed), soort op inhoud, XML zonder DTD, begrensd lezen. Nieuw is dat herkennen in een apart proces gebeurt, met een tijd- en geheugenlimiet en zonder netwerk (al gepland vóór fase 2). De app levert de meeste bestanden van buiten aan; daarom is dit hier een harde voorwaarde |
| **Stand terug** | In de app per zending: *ontvangen*, *herkend* (met leverancier, datum en bedrag), *geboekt* of *vraag* (onleesbaar, dubbel, vraag van het kantoor). Een melding (zonder inhoud, §11) als er een vraag is |

## 7a. Werkwijze per administratie: bank en bonnen, of alleen uploaden

Werkt de klant vanuit zijn bankboek en de ontbrekende bonnen, of levert hij alleen aan zodat de stukken in de
subadministraties (inkoop en verkoop) komen? Allebei kan. **De beheerder kiest het per administratie** (besluit MA13),
want per klant past iets anders:

| | **Bank en bonnen** | **Alleen uploaden** |
|---|---|---|
| Voor wie | Een klant die zijn bank wil zien en bonnen bij betalingen zet: winkel, horeca, bouw, veel pinbetalingen | Een klant die alleen stukken aanlevert; het kantoor doet de bank |
| Tabbladen | Overzicht · Bank · Scannen · Berichten · Meer (Ingestuurd onder Meer) | Overzicht · Ingestuurd · Scannen · Berichten · Meer |
| Aanleveren | Scannen of delen (inkoop of verkoop, opmerking), en per betaling een bon toevoegen | Scannen of delen: inkoop of verkoop, en een opmerking. Meer niet |
| Ontbrekende bonnen | Sifer zet ze zelf in Bank (filter *Zonder bon*), met de volledigheid van de maand | Het kantoor vraagt erom via Berichten, als het dat wil |

**Bank en bonnen**, het tabblad Bank (`BankPagina`), opgezet zoals gangbare bank-apps het doen, maar met het gezicht
van Sifer. Het logo, de kleuren of de vormgeving van een bestaande bank nemen we bewust niet over: een app die eruitziet
als je bank, is precies wat phishing doet, en het mag merkrechtelijk ook niet.

- **De kop** loopt over de volle breedte tot onder de statusbalk, in inkt met dunne lijnen zoals op een kasblad:
  - de rekeningen als tabs met hun naam (de gekozen onderstreept); vegen of een tab aantikken wisselt (`beweging.js`
    kiest de rekening waar de rij stopt);
  - per rekening de IBAN en het saldo van het laatste afschrift, groot met de centen klein, en daaronder een dubbele
    streep in roest, zoals onder een totaal in een kasboek;
  - daaronder vier tegels: *Zonder bon* (met het aantal), *Uploaden* (foto maken of een foto of bestand kiezen, §7b),
    *Zoeken* en *Filter* (alles, zonder bon, privé, bij, af, en een snelkoppeling naar het instellen van vegen).
- **Eigen gezicht.** De opzet (saldo, betalingen per dag, vegen) is wat iedereen van een bank-app kent, maar de vorm is
  van Sifer: geen rekeningkaart met stipjes eronder, geen rij ronde knoppen, geen kleur of vorm van een bank. De
  kasboeklijnen, tabs, dubbele streep en tegels komen uit de boekhouding zelf.
- **Bij scrollen** vervaagt de kop en verschijnt een smalle balk met rekening en saldo. Dat gaat met scroll-driven CSS,
  zonder script; zonder ondersteuning blijft de kop gewoon staan.
- **De betalingen** liggen als wit paneel met ronde hoeken over de kop:
  - bovenaan de volledigheid: "Bonnen december: 38 van 41". Aantikken toont de betalingen zonder bon (niet bij een
    rekening zonder bonnen, zoals een spaarrekening);
  - een gekozen filter staat als pil met een kruisje; zoeken op naam, omschrijving of bedrag;
  - per maand een kop met wat erbij en eraf ging, per dag een kop die blijft staan zolang je door die dag scrolt;
  - per betaling een rond icoon van de soort (pin, iDEAL, incasso, ontvangst, loon, belasting, eigen rekening; ontvangsten
    in de accentkleur), de tegenpartij en daaronder waar hij geboekt is (de categorie, bijv. "Inkoop grondstoffen", met een
    paperclip als er een bon of factuur bij hoort). In de warme kleur staat "Bon ontbreekt", en zolang hij nog niet
    verwerkt is de soort en de tijd ("Pinbetaling · 07:41");
  - het bedrag staat zoals een bank het toont: zonder euroteken, "-86,45" en "+2.000,00".
- **vegen**, en wat elke kant doet, kiest de klant zelf (*Meer › Vegen in de bank*, met een regel om het uit te
  proberen). Per kant *Privé*, *Foto maken*, *Uploaden* of *Niets*; standaard rechts privé en links foto maken. Het is
  een voorkeur van de gebruiker, niet van de administratie: hij staat op de server (`Voorkeuren`), dus op elk toestel
  hetzelfde.
  - *Foto maken*: de camera opent (§7b), en de bon gaat als inkoop met die betaling erbij;
  - *Uploaden*: het blad met *Foto maken*, *Uit fotobibliotheek* en *Uit bestanden*, ook met die betaling erbij;
  - *Privé*: staat *privé meteen boeken* aan, dan boekt Sifer de betaling meteen op de privérekening die het
    kantoor koos: privéopnamen bij een eenmanszaak, rekening-courant bij een BV. Dat gaat via de gewone boekingsweg
    (keten, wijzigingslog "door de klant in de app"). In de melding staat *Ongedaan maken*, en het kantoor kan het daarna
    altijd nog aanpassen. Staat het uit, dan is het een aanwijzing voor het kantoor.

  Voorbij de drempel wordt de actie voller en trilt de telefoon kort. Loslaten schuift de regel weg, en in *Zonder bon*
  klapt hij dicht;
- **aantikken** opent de betaling op een eigen scherm (`BankbetalingPagina`):
  - het icoon, de tegenpartij, een groot bedrag, datum en tijd, en de stand;
  - zonder bon drie tegels: *Foto maken*, *Uploaden* en *Privé*;
  - de details (soort, tegenrekening, omschrijving, boekdatum, rekening) en *In de boekhouding* (geboekt op, hoort bij);
  - een opmerking voor het kantoor en *Vraag stellen over deze betaling*.

  Zo werkt alles ook zonder vegen (schermlezer, toetsenbord);
- vegen kan alleen bij een afschrijving die nog geen bon heeft. Een ontvangst, een betaling met factuur of iets zonder bon
  (bankkosten, belastingen, lonen, een eigen rekening) heeft geen veegacties;
- *alleen inzien* ziet de bank, maar veegt en verandert niets. *Alleen aanleveren* ziet geen bank (dat zijn cijfers).

**Wanneer vraagt Sifer om een bon?** Een afschrijving komt in *Zonder bon* als hij na de wachttijd (instelling, standaard
5 dagen na de boekdatum) nog bij geen factuur of bon hoort, en geen regel heeft die zegt dat er geen bon nodig is
(bankkosten, belastingen, lonen, rente, aflossing, een eigen rekening; de bestaande bankregels en `Belastingherkenning`).
Binnen de wachttijd staat hij er gewoon tussen, zonder signaal: de klant kan er al een bon bij zetten. Een bon die los
wordt ingestuurd, koppelt het afletteren vanzelf aan zijn pinbetaling (`Pinbetaling`), en dan verdwijnt hij uit *Zonder
bon*.

**Instellingen voor de beheerder**, per administratie, in de webapp bij *Instellingen*, tabblad *App* (bij plakje M1):

| Instelling | Keuzes | Standaard |
|---|---|---|
| Werkwijze in de app | *Bank en bonnen* / *Alleen uploaden* | Bank en bonnen |
| Privé meteen boeken | Aan / uit (dan is privé een aanwijzing voor het kantoor) | Aan |
| Privérekening | De rekening voor privé (privéopnamen, rekening-courant directeur-grootaandeelhouder) | Voorgesteld uit het rekeningschema (functie) |
| Wachttijd voor een ontbrekende bon | Aantal dagen na de boekdatum | 5 |
| Rekeningen in de app | Welke bankrekeningen de klant ziet (bijv. niet de spaarrekening) | Alle bankrekeningen |

De rol per gebruiker (ondernemer, alleen inzien, alleen aanleveren; §3) blijft daarnaast gelden. In de app staat de
werkwijze bij de administratie (`AppAdministratie.Werkwijze`, `PriveMeteenBoeken`), en de tabbladen volgen eruit
(`Tabbladen.Voor`).

**Alle kanalen komen samen in dezelfde keten.** De app is één manier van aanleveren:

| Kanaal | Voor | Wanneer |
|---|---|---|
| App: scannen | Bonnen en papieren facturen | M4 |
| App: delen | PDF's en e-facturen uit mail, WhatsApp of de bestanden-app | M4 |
| Eigen e-mailadres per administratie | Leveranciers sturen facturen rechtstreeks, met controle op SPF, DKIM en DMARC en een lijst bekende afzenders (beveiliging §4.5) | later |
| Klantportaal op het web | Bestanden slepen vanaf de pc | MA10 |
| Peppol | E-facturen | later (README §5) |
| Bankkoppeling (PSD2) | Bankmutaties | later (AD5) |

## 7b. Camera, kiezen en bijsnijden

**Toestemmingen.** Sifer vraagt alleen om de camera, en pas op het moment dat de klant een foto wil maken:

| Wat | Toestemming | Hoe |
|---|---|---|
| Foto maken | Camera | Eerst een eigen scherm ("Foto's van je bonnen": waarvoor, en dat de foto's niet in de fotobibliotheek komen) met *Camera toestaan* en *Foto of bestand kiezen*. Pas na *Camera toestaan* de vraag van het systeem. Die komt maar één keer: een koude weigering is blijvend, daarom eerst de uitleg |
| Uit fotobibliotheek | Geen | De fotokiezer van het systeem (iOS: PHPicker; Android: Photo Picker) geeft Sifer alleen de foto's die de klant kiest, zonder toegang tot de rest |
| Uit bestanden | Geen | De bestandskiezer van het systeem (iOS: document picker; Android: `ACTION_OPEN_DOCUMENT`): PDF, JPEG, PNG of een e-factuur |
| Delen vanuit een andere app | Geen | Het deelmenu (§7) |

- **Geweigerd**: het scherm "Camera staat uit voor Sifer" met *Naar instellingen* (de instellingen van Sifer in de
  telefoon) en *Foto of bestand kiezen*, dat altijd werkt. Terug in de app kijkt Sifer opnieuw hoe het staat.
- **Elke keer opnieuw kijken**: vóór de camera opent, vraagt de app de stand op. Zo werkt ook *alleen deze keer*
  (Android) of een toestemming die de klant later intrekt.
- **Niet meer dan nodig**: in de app staat alleen de camera (iOS: `NSCameraUsageDescription` met een duidelijke zin;
  Android: alleen `CAMERA`). Geen toegang tot alle foto's of de opslag (geen `READ_MEDIA_IMAGES`), geen microfoon (de
  camera zonder geluid), geen locatie, en geen toestemming om in de fotobibliotheek te schrijven: foto's blijven in de
  versleutelde map van de app (§8).
- *Alleen inzien* kan niet scannen, en krijgt de vraag dus nooit.

In de schermen staat dit achter `IApparaat` (`Camera`, `VraagCamera`, `OpenInstellingen`, `Kies`); in de app de echte
functies van iOS en Android, in de voorbeeldhost nagebootst (`VoorbeeldApparaat`, met `?camera=vragen|geweigerd|aan`).

**Uploaden** (de tegel in de bank, de tegel bij een betaling, de knop linksonder in de camera, *Pagina erbij*) opent een
blad met *Foto maken*, *Uit fotobibliotheek* en *Uit bestanden*. Een gekozen foto gaat naar bijsnijden, een PDF of
e-factuur meteen naar Versturen.

**Bijsnijden** (`Bijsnijden`), na elke foto, ook een gekozen foto:

- de foto met de randen die Sifer vond als kader, en daarbuiten gedimd;
- vier hoeken en vier randen om te verslepen. Onder de vinger verschijnt een **loep** boven de vinger met dat stuk
  vergroot, zodat een hoek precies op de hoek van de bon komt;
- *Draaien* (een kwartslag), *Randen* of *Hele foto*, een filter (*Document*: grijs met meer contrast, zoals de scan;
  *Foto*: de kleuren zoals ze zijn; *Zwart-wit*) en *Pagina erbij*;
- bovenaan *Opnieuw* (camera) of *Annuleren* (gekozen foto), en *Klaar*. In Versturen tik je een pagina aan om opnieuw
  bij te snijden, of haal je hem weg.

Het bijsnijden is een **aanwijzing**, geen bewerking van het origineel: de app stuurt de foto zoals hij is, met de vier
hoeken (tussen 0 en 1, los van de grootte), de draaiing en het filter. De server maakt er de scan van (`Fotoverbetering`:
perspectief rechtzetten, draaien, grijs en contrast) en bewaart het origineel ernaast (bewaarplicht). Zo kan het kantoor
altijd de foto zelf zien, en kan een betere bewerking later opnieuw. Op het toestel zelf alleen een voorbeeld voor de
klant.

## 8. Wat er op de telefoon staat, en wat niet

| Wat | Waar | Bescherming | Hoe lang |
|---|---|---|---|
| Toestelsleutel | Secure Enclave of Keystore (StrongBox) | Verlaat de chip nooit; alleen te gebruiken na biometrie of toestelcode | Tot uitloggen of ontkoppelen |
| Verversingstoken | Keychain of Keystore | Werkt alleen samen met de toestelsleutel | Hoogstens 90 dagen |
| Zendingen die nog weg moeten | Eigen map van de app | Versleuteld (iOS Data Protection *Complete*, Android AES-GCM met een sleutel in de Keystore); niet in de fotobibliotheek, niet in de back-up van iCloud of Google | Tot de ontvangstbevestiging |
| Cijfers van het overzicht | In het geheugen | – | Weg bij vergrendelen of uitloggen |
| Een document bekijken | In het geheugen of een tijdelijk bestand | – | Weg na sluiten |

**Niet op de telefoon**: wachtwoorden, geheimen van de authenticator, de administratie zelf, en gegevens van andere
administraties dan die de klant net bekijkt. In de app zelf zitten geen geheimen (geen API-sleutels): wie de app
uit elkaar haalt, vindt niets bruikbaars.

**Uitloggen** in de app wist de sleutel, de tokens en alles wat er lokaal staat. Na **ontkoppelen** door het kantoor
doet de app hetzelfde bij het volgende contact met de server.

## 9. De schermen

Ontworpen als Razor-componenten in `src/Boekerhouden.App.Schermen`, met verzonnen gegevens (`Voorbeeldgegevens`).
Bekijken in de browser: `dotnet run --project src/Boekerhouden.App.Voorbeeld` (of `scripts/ui/app-voorbeeld.sh`) en dan
`http://localhost:5100/ontwerp.html`. Dat ontwerpbord toont alle schermen in telefoonkaders, en elk scherm is aan te
klikken. De app (MAUI) gebruikt straks dezelfde componenten, met de API in plaats van de verzonnen gegevens.
Schermafbeeldingen maakt `node scripts/ui/app-schermen.js <map> [licht|donker|beide] [schaal]`.

Dezelfde rustige uitstraling als de webapp (CLAUDE.md, *Rustige uitstraling*):

- de huisstijl (inktblauw, roest als enige warme accent) en de iconen uit `iconen.svg`;
- het lettertype van het systeem;
- licht of donker zoals de telefoon staat;
- bedragen zoals in Sifer (gewoon minteken, hele euro's op het overzicht);
- geen gekleurde badges of rode bedragen, één regel per item.

Onderaan de tabbladen, per rol en werkwijze (§7a). Scannen is de ronde knop in het midden. Een stipje in de warme
kleur bij Bank (betalingen zonder bon), Berichten (vragen van het kantoor) en Ingestuurd (even nakijken):

```
 Bank en bonnen:  ┌───────────┬───────────┬───────────┬───────────┬───────────┐
                  │ Overzicht │   Bank    │  Scannen  │ Berichten │   Meer    │
                  └───────────┴───────────┴───────────┴───────────┴───────────┘
 Alleen uploaden: ┌───────────┬───────────┬───────────┬───────────┬───────────┐
                  │ Overzicht │ Ingestuurd│  Scannen  │ Berichten │   Meer    │
                  └───────────┴───────────┴───────────┴───────────┴───────────┘
```

| Scherm | Inhoud |
|---|---|
| **Welkom, activeren, koppelen** | Merkteken op inkt; *Inloggen* of *Ik heb een uitnodiging*. Dan in drie stappen: activatiecode (zes vakjes), wachtwoord en tweestap (in de browser), Face ID of toestelcode. Daarna "Je toestel is gekoppeld" |
| **Vergrendeld** | Geen gegevens; *Ontgrendelen* met Face ID, vingerafdruk of toestelcode |
| **Overzicht** | Bovenaan de administratie (wisselen in een blad) en wat er gevraagd wordt, als één kaart ("3 betalingen zonder bon", "1 vraag van je boekhouder", "1 bon even nakijken"). Dan bank en kas met de liquiditeit van twaalf maanden en de rekeningen, te ontvangen en te betalen (met wat vervallen is), de btw van de lopende periode, en het resultaat tegen vorig jaar met de omzet per maand. Dezelfde cijfers als het dashboard (`DashboardDienst`; de test `Samenhang` controleert dat ze gelijk zijn). Erboven "bank bijgewerkt t/m 18 dec": de cijfers zijn zo actueel als de boekhouding |
| **Bank** | Zie §7a: de kop met de rekeningen als tabs en het saldo, de tegels (zonder bon, uploaden, zoeken, filter), het paneel met de betalingen per maand en dag, vegen, en per betaling een eigen scherm met *Foto maken*, *Uploaden* en *Privé* |
| **Camera toestaan** | Zie §7b: eerst de eigen uitleg met *Camera toestaan*, daarna de vraag van het systeem; geweigerd: *Naar instellingen*. Altijd ook *Foto of bestand kiezen* |
| **Scannen** | De camera neemt de foto vanzelf zodra de randen stilstaan, of met de knop; linksonder kiezen uit foto's of bestanden. De foto vliegt naar het stapeltje en dan naar bijsnijden; *Klaar* gaat naar Versturen |
| **Bijsnijden** | Zie §7b: de gevonden randen, hoeken en randen slepen met een loep, draaien, randen of hele foto, filter, pagina erbij |
| **Uploaden** | Een blad: *Foto maken*, *Uit fotobibliotheek*, *Uit bestanden* |
| **Versturen** | De pagina's (aantikken = opnieuw bijsnijden, weghalen, *Pagina erbij*), inkoop of verkoop, een opmerking en *Versturen*. Vanuit Bank staat de betaling erboven |
| **Ingestuurd** | Per dag wat er binnenkwam, met de stand (versturen met een balkje, ontvangen, herkend, geboekt, vraag); bovenaan *Even nakijken* (onleesbaar, dubbel). Een zending toont het document, het verloop en wat er herkend is |
| **Berichten** | Bovenaan *Te beantwoorden*: de vragen van het kantoor, met knoppen om meteen te antwoorden (zakelijk, privé, foto). Dan de gesprekken, lopend boven afgerond. Een gesprek met de berichten per dag en onderaan typen; *Nieuwe vraag* met een foto of bestand, ook vanaf een bon, factuur of betaling |
| **Meer** | Wie er ingelogd is, verkoopfacturen (open, vervallen, betaald), openstaand (te ontvangen en te betalen), ingestuurd (met bank), vegen in de bank (wat links en rechts doet), mijn apparaten, wachtwoord en tweestap, hulp, uitloggen |

Een klant met meer administraties ziet per administratie de werkwijze en rol die daar gelden; wisselen gaat bovenaan
elk hoofdscherm. Een link of melding kan naar een administratie wijzen (`?a=`).

**Bewegingen** (`app.css`, `beweging.js`), vloeiend en functioneel, allemaal weg bij "minder beweging":

| Waar | Beweging |
|---|---|
| Een scherm opent | De blokken komen trapsgewijs binnen (12 px omhoog en vervagend, elk 45 ms later), regels in een lijst snel na elkaar. Nooit op de pagina zelf, die zou de vaste lagen verschuiven (valkuil in de overdracht) |
| Grafieken | De staven groeien één voor één uit de as; de lijn van de liquiditeit tekent zich van links naar rechts; het punt van vandaag wipt op en heeft een zachte ring |
| Bedragen | Het saldo van bank en kas en het resultaat tellen op tot het bedrag (het eindbedrag komt altijd van de server) |
| Keuzes | Het witte vlak van een keuze (inkoop/verkoop, te ontvangen/te betalen) schuift mee; een chip en een knop geven een kleine veer |
| Vegen | De regel volgt de vinger; de actie erachter (in de kleur van de gekozen actie) wordt voller voorbij de drempel; loslaten schuift weg of veert terug |
| Bank bij scrollen | De kop vervaagt en schuift weg, de smalle balk met rekening en saldo komt erin (scroll-driven CSS, zonder script) |
| Bijsnijden | De hoeken volgen de vinger, de loep schuift mee boven de vinger, het kader en het gedimde deel tekenen mee; draaien draait de foto in een vloeiende kwartslag |
| Beantwoord | Een kaart of regel klapt dicht en de rest schuift vloeiend omhoog |
| Blad en melding | Komen omhoog met de curve van iOS, en zakken ook weer weg; de melding wipt licht |
| Kleine dingen | Een nieuw bolletje (geboekt, vraag) en het tabblad dat je kiest wippen even; een getypt cijfer van de activatiecode ook; de camera flitst en de foto vliegt naar het stapeltje; een nieuw bericht schuift in vanaf de kant van de afzender |

## 10. Vragen aan de boekhouder

**Waarom in Sifer zelf**: vragen over de administratie lopen nu vaak via e-mail of WhatsApp. Daar staan dan
bedragen, namen en foto's van bonnen bij partijen buiten het kantoor, los van het dossier. In Sifer staat alles
versleuteld in Nederland, bij de administratie en bij de boeking of het document waar het over gaat.

**Model** (nieuwe tabellen, gefilterd per administratie zoals de rest):

| Wat | Velden |
|---|---|
| **Gesprek** | onderwerp, begonnen door (klant of kantoor), stand (*wacht op kantoor*, *wacht op klant*, *afgerond*), behandelaar bij het kantoor, en eventueel waar het over gaat: een bankmutatie, een document, een verkoopfactuur of een boeking |
| **Bericht** | tekst, bijlagen, wie, wanneer. Na versturen niet meer te wijzigen, en het versturen staat in het wijzigingslog |
| **Bijlage** | Een document dat door dezelfde keten gaat (virusscan, soort op inhoud). Het kantoor kan hem met één klik *naar inkoop* of *naar verkoop* zetten |
| **Interne notitie** | Een aparte soort, alleen voor het kantoor. Die komt nooit in een antwoordmodel van de app (laag 7 in §6, met een test). In de webapp herkenbaar anders dan een bericht aan de klant |

**Aan de kant van het kantoor** (webapp):

- een werklijst **Berichten** per administratie in de zijbalk onder *Verwerken*, met het aantal open gesprekken, en
  op de startpagina in de werklijst over alle administraties ("4 vragen van klanten"; `KantooroverzichtDienst`);
- **ontbrekende bonnen**: bij de werkwijze *bank en bonnen* hoeft het kantoor er niet om te vragen. Sifer zet een
  betaling zonder bon na de wachttijd zelf in Bank (*Zonder bon*), en de klant veegt hem naar privé of zet er een bon
  bij (§7a). Een foto komt als bon in inkoop, gekoppeld aan die betaling. Dit is het stuk dat in de praktijk de meeste
  tijd scheelt (README §2: *betaling zonder factuur → factuur uploaden*);
- **vraag aan de klant vanuit de bank**: bij *alleen uploaden*, of voor iets bijzonders, in *Te verwerken* één of meer
  mutaties kiezen en *Vraag aan klant*. De klant ziet de vraag in Berichten bij *Te beantwoorden*, met de betaling
  erbij en de knoppen *Foto* en *Antwoorden*;
- **vraag aan de klant vanuit inkoop**: bij een document in *Te verwerken*, bijv. "Is dit zakelijk?".

**Meldingen**:

- naar de telefoon een pushbericht **zonder inhoud**: "Je hebt een nieuw bericht in Sifer". Pushberichten lopen via
  Apple en Google; die zien dus nooit een bedrag of een naam;
- e-mail kan als extra, ook zonder inhoud;
- het kantoor ziet nieuwe berichten in de werklijst.

**Bewaren**: gesprekken horen bij het dossier van de administratie. Ze blijven zo lang als de administratie bewaard
wordt, en gaan weg als de beheerder die verwijdert (README §3.9).

**Niet in de eerste versie**: zien dat de ander typt, gelezen-vinkjes en vaste antwoorden.

## 11. Techniek

**Opbouw:**

```
 Telefoon (app)                 Internet           Server in Nederland
 ──────────────                 ────────           ───────────────────
 Sifer-app ───── TLS 1.3 ─────────────────────▶   reverse proxy (alleen poort 443)
                                                    │
 Kantoor (browser) ── TLS 1.3 ────────────────▶     ├─▶ Sifer: schermen kantoor (Blazor Server, cookie)
                                                    │         API voor de app (/api/app/v1, token + handtekening)
                                                    │            │
                                                    │            ├─▶ PostgreSQL (Row Level Security, alleen intern)
                                                    │            ├─▶ ClamAV (virusscan)
                                                    │            └─▶ herkennen: apart proces, zonder netwerk
                                                    │
                                                    └─ naar buiten: APNs (Apple) en FCM (Google) voor push zonder
                                                       inhoud; SMTP voor uitnodigingen
```

**De app: .NET MAUI met Blazor Hybrid** (MIT, besluit MA2):

- één codebase voor iOS en Android, in C#, net als de rest van Sifer;
- de huisstijl (`uitstraling.css`, iconen), `Weergave` en `Bedragen` zijn te hergebruiken;
- de Windows-app werkt al met een BlazorWebView, dus de werkwijze is bekend;
- **anders dan de webapp** praat de app niet via een Blazor Server-verbinding, maar met een gewone JSON-API. Dat werkt
  beter met een wisselende verbinding en offline, en de aanvalsroute is kleiner (laag 1 in §6);
- stukken die per platform eigen code vragen:
  - camera: een eigen camerascherm op beide platforms (iOS: AVFoundation; Android: CameraX, Apache-2.0), randen zoeken
    op het toestel (iOS: Vision; Android: OpenCV, Apache-2.0), het eigen bijsnijdscherm en het rechtzetten op de server
    (`Fotoverbetering`) (MA6, §7b);
  - sleutels: Secure Enclave en Keychain op iOS; Android Keystore met BiometricPrompt (AndroidX Biometric,
    Apache-2.0);
  - het deelmenu (iOS: een share extension) en push.

| Alternatief | Waarom niet als eerste keus |
|---|---|
| Twee aparte apps (Swift en Kotlin) | De beste aansluiting op elk platform, maar twee codebases en twee talen naast C# |
| Flutter of React Native | Weer een andere taal en andere pakketten, zonder hergebruik van wat er is |
| Alleen een website als app (PWA) | Op iOS geen eigen sleutel in de Secure Enclave buiten passkeys, geen deelmenu en beperkte push. Te zwak voor "zeer veilig" |

**Op de server:**

- **API**: een routegroep `/api/app/v1` in `Boekerhouden.Administratie`, met dezelfde diensten en dezelfde `Toegang`,
  maar met een eigen manier van inloggen, een eigen rem op het aantal verzoeken en geen CORS. Later kan hij een apart
  proces worden, voor nog meer scheiding;
- **eindpunten in v1**, elk met een negatieve test (§6):

  | Eindpunt | Recht |
  |---|---|
  | `GET /administraties` | alleen eigen lidmaatschappen |
  | `GET /a/{id}/overzicht` | Lezen |
  | `GET /a/{id}/te-doen` | Lezen of Aanleveren (eigen zendingen) |
  | `POST /a/{id}/zendingen`, `PUT …/stukken/{n}`, `POST …/afronden` | Aanleveren |
  | `GET /a/{id}/zendingen` | Aanleveren (eigen) of Lezen (alle) |
  | `GET /a/{id}/verkoopfacturen`, `/openstaand`, `/documenten/{doc}` | Lezen |
  | `GET`/`POST /a/{id}/gesprekken`, `…/berichten` | volgens de rol (§3) |
  | `GET`/`DELETE /apparaten` | eigen toestellen |
  | `POST /push` | eigen toestel |

- **inloggen**: autorisatiecode met PKCE in de systeembrowser, op de bestaande inlogpagina's (tweestap, passkeys,
  lockout en inlogrem werken daar al). Tokens met **OpenIddict** (Apache-2.0), of een eigen kleine uitgifte naar het
  voorbeeld van de werkplekken (`/werkplek/binnen`). De sleutel van het toestel wordt geregistreerd bij het eerste
  token, en elk verzoek draagt een handtekening met die sleutel (DPoP);
- **zendingen**: een eigen eindpunt voor stukken (begin, stukken, afronden met SHA-256), of het tus-protocol
  (tusdotnet, MIT). Verwerken in een wachtrij op de achtergrond, met de herkenning in een apart proces;
- **push**: rechtstreeks vanaf de server naar APNs (Apple) en FCM (Google), zonder pakket van derden. Alleen "er is
  iets nieuw" en de soort, nooit inhoud;
- **minimumversie**: de app stuurt zijn versie mee, en een te oude versie krijgt "werk de app bij". Zo is een lek in
  de app snel dicht te zetten;
- **e-mail**: een SMTP-dienst in de EU met SPF, DKIM en DMARC, voor uitnodigingen en meldingen. Versturen vanuit
  Sifer staat nog open (overdracht §2).

**Bouwen en uitbrengen:**

- de CI bouwt Android (Linux) en iOS (macOS-runner met Xcode);
- de ondertekensleutels (Apple-distributiecertificaat, Android-uploadsleutel) staan als geheim in een beschermde
  omgeving van GitHub, nooit in de repository;
- proefklanten testen via TestFlight (Apple) en de interne test van Google Play.

## 12. Risico's en maatregelen

Volgens de OWASP Mobile Top 10 (2024). Voor de API geldt OWASP ASVS niveau 2, en voor de app OWASP MASVS.

| Risico | Maatregel |
|---|---|
| M1 Onjuist gebruik van inloggegevens | Geen wachtwoord in de app (de systeembrowser), geen geheimen of API-sleutels in de code van de app |
| M2 Toeleveringsketen | Alleen open-source pakketten met licentiecontrole en vaste versies (`Directory.Packages.props`), geen SDK's voor reclame, statistiek of crashrapporten van derden, SBOM, ondertekende builds |
| M3 Onveilige authenticatie en autorisatie | Tweestap bij koppelen; toestelsleutel plus biometrie; tokens van 5 minuten gebonden aan het toestel; elk recht bij elk verzoek op de server gecontroleerd (§6) |
| M4 Invoer en uitvoer | De server controleert alles (soort op inhoud, grootte, virusscan, XML zonder DTD); de app toont nooit HTML of scripts van buiten |
| M5 Onveilige communicatie | TLS 1.3 (hoogstens terug naar 1.2), geen onversleuteld verkeer (App Transport Security; op Android geen cleartext), en het certificaat vastgelegd op de eigen sleutel plus een reservesleutel (MA12) |
| M6 Privacy | Alleen wat nodig is; geen tracking; push zonder inhoud; foto's niet in de fotobibliotheek; uitloggen wist alles |
| M7 Bescherming van de app zelf | Er is niets geheims in de app te vinden. Eventueel App Attest (Apple) en Play Integrity (Google), zodat alleen de echte app de API gebruikt (MA7) |
| M8 Verkeerde instellingen | Release-builds zonder debug, back-up van de app uit, op Android alleen het deelmenu van buiten bereikbaar |
| M9 Onveilige opslag | Alleen zendingen die nog weg moeten, versleuteld, en weg na ontvangst (§8) |
| M10 Zwakke cryptografie | Alleen de cryptografie van het platform (Secure Enclave, Keystore, TLS) en gangbare algoritmen (ECDSA P-256, AES-GCM, SHA-256), niets zelfgemaakts |

Daarnaast, specifiek voor Sifer:

| Bedreiging | Maatregel |
|---|---|
| Klant A ziet klant B | De zeven lagen en de tests uit §6 |
| Gestolen of verloren telefoon | De sleutel werkt alleen met biometrie of toestelcode; ontkoppelen werkt binnen een minuut (§5) |
| Phishing van de klant | Passkeys zijn ongevoelig voor phishing; inloggen alleen in de systeembrowser op het eigen domein; de app opent alleen links van dat domein (universal links en app links, gekoppeld aan het domein) |
| Valse app in de winkel | De klant krijgt de link naar de app van het kantoor zelf (in de uitnodiging), en de echte app staat op naam van het kantoor |
| Een medewerker van de klant | De rol *alleen aanleveren* (§3) |
| Mailbox van de klant overgenomen | De uitnodiging werkt alleen samen met de activatiecode via een ander kanaal (§4); voor een nieuw toestel is ook de tweede factor nodig |
| Kwaadaardige upload via de app | Virusscan vóór het openen, herkennen in een apart proces zonder netwerk, grenzen per bestand en per toestel (§7) |
| Malware die het scherm of de galerij uitleest (lessen 2025–2026, beveiliging §4.14) | Op Android `FLAG_SECURE` op de bank, documenten en cijfers (geen schermafbeelding of opname), op iOS een afdekking in de appwisselaar; foto's komen niet in de galerij; de server haalt metadata zoals de locatie uit elke foto |
| Tekst van buiten als code in de webweergave (Blazor Hybrid) | Bankomschrijvingen, OCR-tekst, namen en berichten altijd als tekst, nooit als HTML (`MarkupString`); een strikte CSP in de webweergave; links naar buiten in de systeembrowser |
| Een nagemaakte of gepatchte kopie van de app | Bij het koppelen controleert de server de attestatie van de toestelsleutel (Android key attestation; op iOS later App Attest, MA7), zodat een sleutel buiten de echte hardware of in een gewijzigde app niet koppelt |
| Een lek in de server achter de app | De grote lekken van apps zaten in de server (open opslag, een API die andermans gegevens gaf): documenten nooit via openbare adressen, alleen na de toegangscontrole; geen diagnose- of API-beschrijvingen in productie |

## 13. Organisatie, wet en de winkels

- **AVG**:
  - de verwerkersovereenkomst met elke klant (beveiliging §4.12) dekt ook de app en de berichten;
  - een privacyverklaring voor de app, en het verwerkingsregister bijwerken. Apple en Google krijgen voor push alleen
    een toestelcode, geen inhoud;
  - ga na of een DPIA (gegevensbeschermingseffectbeoordeling) verplicht is. Ook als dat niet zo is, is het een goede
    vastlegging, en bewijs voor een latere certificering (B4).
- **Bewaarplicht**: het origineel (de foto of PDF) blijft ongewijzigd op de server bewaard, zoals nu (een foto wordt
  een PDF met de foto ongewijzigd als pagina). De Belastingdienst staat in het algemeen toe dat papieren stukken na
  omzetten naar digitaal worden weggegooid, onder voorwaarden. Ga die na voordat we klanten zeggen dat de papieren bon
  weg mag.
- **Apple**:
  - het Apple Developer Program op naam van het kantoor, als organisatie (daarvoor is een D-U-N-S-nummer nodig),
    ongeveer € 100 per jaar;
  - de privacygegevens in de App Store (welke gegevens, niet voor tracking);
  - de controle door Apple vraagt een demo-account. Dat krijgt een **verzonnen** administratie (zoals in
    `tests/Fictief/`), nooit een echte klant.
- **Google**: een ontwikkelaarsaccount als organisatie (eenmalig ongeveer € 25; een persoonlijk account moet eerst een
  gesloten test met een groep testers doorlopen), en het formulier over gegevensveiligheid.
- **Ondersteunde versies**: per release vastgesteld, alleen versies van iOS en Android die nog beveiligingsupdates
  krijgen.
- **Toegankelijkheid**: de tekstgrootte van het systeem, VoiceOver en TalkBack, en hetzelfde contrast als de webapp.
- **Voorwaarden voor klanten**: een telefoon met schermvergrendeling (de app controleert dat), het toestel melden als
  het kwijt is, en de activatiecode niet doorgeven.

## 14. Besluiten

*Genomen op 19 december 2026: de gebruiker volgt het advies in de laatste kolom.*

| # | Onderwerp | Keuzes | Besluit |
|---|---|---|---|
| MA1 | Waar staan de gegevens | A: alles op de gehoste server / B: brievenbus, gegevens op kantoor | **A**; B alleen als korte tussenstap, alleen voor scannen (§2) |
| MA2 | Techniek van de app | .NET MAUI met Blazor Hybrid / twee aparte apps / Flutter of React Native / PWA | **MAUI Blazor Hybrid** (§11) |
| MA3 | Inloggen | Koppelen met wachtwoord plus passkey of authenticator; dagelijks biometrie of toestelcode; om de hoeveel dagen opnieuw volledig | **Zo**, met elke **90 dagen** opnieuw volledig inloggen (§5) |
| MA4 | Wie geeft klanten toegang | Alleen de beheerder / ook een medewerker die kantoor-lid is van die administratie | Eerst **alleen de beheerder**; later eventueel de medewerker, alleen voor zijn eigen administraties |
| MA5 | Activeren | Alleen de link per e-mail / link plus activatiecode via een ander kanaal | **Link plus code** (§4) |
| MA6 | Camera en bijsnijden | Eigen camera (CameraX, open source) met het rechtzetten op de server / de documentscanner van Google (ML Kit; niet open source, via Google Play-services); op iOS de documentscanner van iOS of een eigen camera | **Eigen camera op beide platforms**, met een eigen bijsnijdscherm (hoeken en randen slepen met een loep, draaien, filter) en de toestemming met eigen uitleg vooraf (§7b). Eerst was het op iOS de documentscanner van iOS; die heeft een eigen vorm, en de klant moet op beide telefoons hetzelfde zien (wens gebruiker, december 2026) |
| MA7 | App Attest en Play Integrity | Wel / niet (diensten van Apple en Google, niet open source) | **Eerst niet**: er staat niets geheims in de app en de server controleert alles. Na de pentest opnieuw bekijken |
| MA8 | Meldingen | Push zonder inhoud / alleen e-mail | **Push zonder inhoud**, e-mail als extra |
| MA9 | Rol *alleen aanleveren* | Wel / niet | **Wel** (§3) |
| MA10 | Klantportaal op het web | Nu / later / niet | **Later**, op dezelfde API en met dezelfde regels |
| MA11 | Verkoopfacturen maken in de app | Nu / later | **Later** |
| MA13 | Werkwijze in de app | Per administratie door de beheerder: *bank en bonnen* (tabblad Bank, vegen naar privé of bon, ontbrekende bonnen vanzelf uit de bank) of *alleen uploaden* (inkoop of verkoop met een opmerking) | **Per administratie**, standaard bank en bonnen, met privé meteen boeken aan (§7a; wens gebruiker, december 2026) |
| MA12 | Certificaat vastleggen in de app (pinning) | Wel, met een reservesleutel / niet | **Wel**: op de eigen sleutel plus een reservesleutel. Bij vernieuwen van het certificaat blijft de sleutel dezelfde |

## 15. Plakjes

Elk plakje met tests, ook de negatieve toegangstests, en de documentatie bijgewerkt (werkafspraak).

| # | Plakje | Resultaat |
|---|---|---|
| M0 | **Online, de basis** (fase 2, beveiliging §6): hosting in Nederland, Row Level Security, aparte databaserollen, rem op inloggen en verzoeken, tweestap voor iedereen, herkennen in een apart proces, versturen van e-mail, en het overzetten van de Windows-kantoorserver naar de gehoste server (met documenten) | Sifer staat veilig online |
| M1 | **Klanten in Sifer**: `Gebruiker.Soort`, de rol *alleen aanleveren* en het recht `Aanleveren` (met alle diensten opnieuw langs `ToegangOveralTests`), uitnodigen met link en activatiecode, het tabblad Toegang per administratie, kantoorschermen dicht voor klanten, *Mijn apparaten* op de accountpagina | Het kantoor geeft klanten toegang |
| M2 | **API en koppelen**: `/api/app/v1`, inloggen in de systeembrowser (PKCE), toestelsleutel, tokens gebonden aan het toestel (DPoP), apparaten bij de klant en bij Toegang, de inventaris- en veldentests, en bewaking op uitproberen | Een veilige weg naar binnen, bewezen met tests |
| M3 | **De app, eerste versie**: koppelen, biometrie, administratie kiezen, Overzicht, uitloggen en ontkoppelen; via TestFlight en de interne test van Google Play bij twee of drie proefklanten | De klant ziet zijn cijfers |
| M4 | **Scannen en versturen**: camera met toestemming en eigen uitleg, kiezen uit foto's en bestanden, bijsnijden (§7b), pagina's, inkoop of verkoop en een opmerking, de versleutelde rij, hervatten, ontvangstbevestiging en stand, delen vanuit andere apps. Op de server zendingen, pagina's naar één PDF en de opmerking in `InleesDienst` | Bonnen en facturen vanaf de telefoon in inkoop of verkoop |
| M4b | **Bank in de app** (§7a): de instellingen van de werkwijze per administratie, de afschriften in de API, *Zonder bon* uit de bank (wachttijd, regels die geen bon nodig hebben), privé meteen boeken op de gekozen rekening met ongedaan maken, een bon bij een betaling koppelen, vegen instellen per gebruiker | De klant zet zelf bonnen bij zijn betalingen |
| M5 | **Berichten en vragen**: gesprekken, interne notities, *Vraag aan klant* vanuit bank en inkoop, push zonder inhoud, de werklijst bij het kantoor | Vragen en antwoorden in Sifer in plaats van in de mail |
| M6 | **Inzien**: verkoopfacturen, openstaande posten, ingestuurde zendingen, documenten bekijken | De klant ziet waar zijn stukken staan |
| M7 | **Naar buiten**: pentest van app en API, bevindingen oplossen, privacyteksten, publicatie in de App Store en Google Play, uitrol naar alle klanten | De app in de winkels |

M1 en M2 kunnen al op de webapp van kantoor gebouwd en getest worden. Live gaan voor klanten kan pas na M0.

## 16. Wat dit vraagt van wat er al is

| Waar | Wat |
|---|---|
| `Data/Entiteiten.cs` | Bij `Administratie` de instellingen voor de app (§7a: werkwijze, privé meteen boeken, privérekening, wachttijd, rekeningen in de app); bij een bankmutatie privé door de klant en een opmerking; `Gebruiker.Soort` (medewerker, klant); `Lidmaatschapsrol.Aanleveren`; `Apparaat` uitbreiden met soort (werkplek, mobiel), platform en naam; nieuw: `Zending` (met stukken en de sleutel per zending), `Gesprek`, `Bericht`, `Notitie`, alle met een query filter per administratie. Migraties voor PostgreSQL én SQLite |
| `Diensten/Toegang.cs` | Recht `Aanleveren`; `Mag` geeft `Lezen` niet meer aan *alleen aanleveren* |
| `Diensten/GebruikerDienst.cs` | Klant uitnodigen, activeren, terugzetten; een klant nooit een pakketrol of de rol kantoor |
| `Diensten/ApparaatDienst.cs` | Ook mobiele toestellen: registreren bij het eerste token, handtekening per verzoek controleren, ontkoppelen door klant of kantoor, automatisch blokkeren bij uitproberen |
| `Diensten/InleesDienst.cs` | Een zending van meer pagina's als één document; inkoop of verkoop en de opmerking; een bon bij een betaling meteen aan die mutatie koppelen |
| `Boekerhouden.Documenten/Fotoverbetering.cs` | Bijsnijden met de hoeken van de klant (perspectief rechtzetten naar een rechthoek), een draaiing in kwartslagen en de filters *Foto* (kleur, geen grijs) en *Zwart-wit*. Nu zoekt hij de bon zelf en zet hij scheef rechter; met hoeken van de klant gaan die voor |
| Gebruikersvoorkeuren | Per gebruiker (niet per administratie) bewaren wat vegen doet (`Voorkeuren`), via de API op elk toestel hetzelfde |
| `Diensten/BankDienst.cs` | De afschriften voor de app, *zonder bon* (wachttijd, regels), privé door de klant (boeken op de privérekening, terugdraaien) |
| `Diensten/KantooroverzichtDienst.cs` | Het aantal open gesprekken in de werklijst |
| Schermen (kantoor) | Tabblad Toegang, werklijst Berichten, *Vraag aan klant* in bank en inkoop; `Paginahulp` en een hoofdstuk in `Hulp.razor` |
| Nieuw project | `src/Boekerhouden.App` (MAUI Blazor Hybrid), met de schermen uit `src/Boekerhouden.App.Schermen` (er al, met `Boekerhouden.App.Voorbeeld` en `tests/Boekerhouden.App.Tests`) en `tests/` voor de API in `Boekerhouden.Administratie.Tests` |
| Niet geraakt | De Windows-app en de kantoorserver: de app werkt alleen met de gehoste server |
