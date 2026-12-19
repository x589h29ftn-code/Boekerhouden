# App voor ondernemers (iOS en Android)

*Ontwerp, 19 december 2026. Nog niet gebouwd. De besluiten MA1–MA12 staan open (§14), elk met een advies.*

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
7. **Er blijft weinig op de telefoon staan.** Alleen zendingen die nog verstuurd moeten worden, versleuteld en niet in
   de fotobibliotheek. Ze worden gewist zodra de server de ontvangst bevestigt (§8).
8. **Vragen aan de boekhouder gaan in Sifer zelf, niet via WhatsApp of e-mail.** Het kantoor kan ook vragen stellen,
   zoals "Waar hoort deze pinbetaling bij?", en de klant antwoordt met een foto van de bon (§10).

## 1. Wat de app doet, en wat niet

Voor de **ondernemer** (en eventueel zijn compagnon of een medewerker), niet voor het kantoor: het kantoor werkt in
de webapp.

| Onderdeel | Wat de klant doet |
|---|---|
| **Overzicht** | Zijn cijfers van vandaag: bank en kas, btw van deze periode, omzet en resultaat per maand, wie hem nog moet betalen, wat hij nog moet betalen, liquiditeit |
| **Scannen** | Een bon of papieren factuur fotograferen, of een PDF delen vanuit mail of een andere app. Sifer zet hem in inkoop of verkoop |
| **Te doen** | Vragen van het kantoor beantwoorden, bijv. een pinbetaling zonder bon (*foto van de bon*, *privé*, *iets anders*), en zendingen met een probleem (onleesbaar, dubbel) |
| **Berichten** | Een vraag stellen aan de boekhouder, met een foto of document erbij, en de antwoorden lezen |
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
   │ randen zoeken en rechtzetten (toestel)
   │ soort: Sifer kiest · inkoop · verkoop
   │ betaald met: zakelijke pin · contant · privé
   │ notitie (mag leeg)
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
| **Soort** | Standaard *Sifer kiest*: `InleesDienst` herkent een verkoopfactuur aan het eigen IBAN of KvK-nummer, en de rest is inkoop. De klant kan inkoop of verkoop kiezen. Spreekt de factuur dat tegen (bijv. de eigen naam staat als klant op een "verkoop"), dan komt hij in de werklijst met dat signaal |
| **Betaald met** | Zakelijke pin of bank, contant (kas) of privé betaald (rekening-courant of privéstorting). Dit is een aanwijzing bij het document, geen boeking. Het afletteren gebruikt het: een pinbon zoekt een pinbetaling (`Pinbetaling`), een contante bon niet. Het scheelt het kantoor de vraag "hoe is dit betaald?" |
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

**Alle kanalen komen samen in dezelfde keten.** De app is één manier van aanleveren:

| Kanaal | Voor | Wanneer |
|---|---|---|
| App: scannen | Bonnen en papieren facturen | M4 |
| App: delen | PDF's en e-facturen uit mail, WhatsApp of de bestanden-app | M4 |
| Eigen e-mailadres per administratie | Leveranciers sturen facturen rechtstreeks, met controle op SPF, DKIM en DMARC en een lijst bekende afzenders (beveiliging §4.5) | later |
| Klantportaal op het web | Bestanden slepen vanaf de pc | MA10 |
| Peppol | E-facturen | later (README §5) |
| Bankkoppeling (PSD2) | Bankmutaties | later (AD5) |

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

Dezelfde rustige uitstraling als de webapp (CLAUDE.md, *Rustige uitstraling*):

- de huisstijl (inktblauw, roest als enige warme accent) en de iconen uit `iconen.svg`;
- het lettertype van het systeem;
- licht of donker zoals de telefoon staat;
- bedragen zoals in Sifer (`Weergave.Bedrag`, gewoon minteken);
- geen gekleurde badges of rode bedragen, één regel per item.

Onderaan vijf tabbladen:

```
 ┌────────────┬────────────┬────────────┬────────────┬────────────┐
 │  Overzicht │  Te doen   │  Scannen   │  Berichten │    Meer    │
 └────────────┴────────────┴────────────┴────────────┴────────────┘
```

| Tabblad | Inhoud |
|---|---|
| **Overzicht** | Bovenaan de administratie (wisselen als de klant er meer heeft). Daaronder: bank en kas, btw (te betalen of terug, deze periode), omzet en resultaat per maand, nog te ontvangen (met wat vervallen is), nog te betalen, liquiditeit. Dezelfde cijfers als het dashboard (`DashboardDienst`; de test `Samenhang` controleert dat ze gelijk zijn). Erboven staat hoe actueel het is: "bank bijgewerkt t/m 15-12". De cijfers zijn zo actueel als de boekhouding, en dat moet de klant kunnen zien |
| **Te doen** | Vragen van het kantoor, elk met de knoppen om meteen te antwoorden. Daaronder zendingen met een probleem. Leeg: "Niets te doen" (`LegeStaat`) |
| **Scannen** | De camera gaat meteen open en neemt de foto vanzelf zodra de randen stilstaan; *Pagina erbij* of *Klaar*. Daarna op één regel soort, betaald met en notitie (standaard ingevuld), en *Versturen*. Stand van het versturen onderaan |
| **Berichten** | De gesprekken met het kantoor, het nieuwste bovenaan; *Nieuwe vraag* met een foto of document erbij |
| **Meer** | Verkoopfacturen (stand: open, vervallen, betaald), openstaand (te ontvangen en te betalen), ingestuurd (eigen zendingen met hun stand), mijn apparaten, hulp, uitloggen |

Per rol zijn de tabbladen anders. Bij *alleen aanleveren* zijn er geen cijfers, en blijven Scannen, Te doen (eigen
zendingen) en Berichten over.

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
- **vraag aan de klant vanuit de bank**: in *Te verwerken* één of meer mutaties kiezen (bijv. alle pinbetalingen
  zonder bon) en *Vraag aan klant*. De klant ziet in *Te doen* per mutatie datum, bedrag en tegenpartij, met de
  knoppen *Foto van de bon*, *Privé* en *Iets anders*. Een foto komt als bon in inkoop, en het afletteren van de
  pinbetaling (`Pinbetaling`) koppelt hem vanzelf. *Privé* zet een aanwijzing bij de mutatie voor het kantoor. Dit
  is het stuk dat in de praktijk de meeste tijd scheelt (README §2: *betaling zonder factuur → factuur uploaden*);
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
  - camera: op iOS de documentscanner van iOS zelf (VisionKit); op Android CameraX (Apache-2.0), met het rechtzetten
    op de server (`Fotoverbetering`) (MA6);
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

| # | Onderwerp | Keuzes | Advies |
|---|---|---|---|
| MA1 | Waar staan de gegevens | A: alles op de gehoste server / B: brievenbus, gegevens op kantoor | **A**; B alleen als korte tussenstap, alleen voor scannen (§2) |
| MA2 | Techniek van de app | .NET MAUI met Blazor Hybrid / twee aparte apps / Flutter of React Native / PWA | **MAUI Blazor Hybrid** (§11) |
| MA3 | Inloggen | Koppelen met wachtwoord plus passkey of authenticator; dagelijks biometrie of toestelcode; om de hoeveel dagen opnieuw volledig | **Zo**, met elke **90 dagen** opnieuw volledig inloggen (§5) |
| MA4 | Wie geeft klanten toegang | Alleen de beheerder / ook een medewerker die kantoor-lid is van die administratie | Eerst **alleen de beheerder**; later eventueel de medewerker, alleen voor zijn eigen administraties |
| MA5 | Activeren | Alleen de link per e-mail / link plus activatiecode via een ander kanaal | **Link plus code** (§4) |
| MA6 | Camera op Android | Eigen camera (CameraX, open source) met het rechtzetten op de server / de documentscanner van Google (ML Kit; niet open source, via Google Play-services) | **Eigen camera**. Op iOS de documentscanner van iOS zelf: die hoort bij het systeem en is geen pakket |
| MA7 | App Attest en Play Integrity | Wel / niet (diensten van Apple en Google, niet open source) | **Eerst niet**: er staat niets geheims in de app en de server controleert alles. Na de pentest opnieuw bekijken |
| MA8 | Meldingen | Push zonder inhoud / alleen e-mail | **Push zonder inhoud**, e-mail als extra |
| MA9 | Rol *alleen aanleveren* | Wel / niet | **Wel** (§3) |
| MA10 | Klantportaal op het web | Nu / later / niet | **Later**, op dezelfde API en met dezelfde regels |
| MA11 | Verkoopfacturen maken in de app | Nu / later | **Later** |
| MA12 | Certificaat vastleggen in de app (pinning) | Wel, met een reservesleutel / niet | **Wel**: op de eigen sleutel plus een reservesleutel. Bij vernieuwen van het certificaat blijft de sleutel dezelfde |

## 15. Plakjes

Elk plakje met tests, ook de negatieve toegangstests, en de documentatie bijgewerkt (werkafspraak).

| # | Plakje | Resultaat |
|---|---|---|
| M0 | **Online, de basis** (fase 2, beveiliging §6): hosting in Nederland, Row Level Security, aparte databaserollen, rem op inloggen en verzoeken, tweestap voor iedereen, herkennen in een apart proces, versturen van e-mail, en het overzetten van de Windows-kantoorserver naar de gehoste server (met documenten) | Sifer staat veilig online |
| M1 | **Klanten in Sifer**: `Gebruiker.Soort`, de rol *alleen aanleveren* en het recht `Aanleveren` (met alle diensten opnieuw langs `ToegangOveralTests`), uitnodigen met link en activatiecode, het tabblad Toegang per administratie, kantoorschermen dicht voor klanten, *Mijn apparaten* op de accountpagina | Het kantoor geeft klanten toegang |
| M2 | **API en koppelen**: `/api/app/v1`, inloggen in de systeembrowser (PKCE), toestelsleutel, tokens gebonden aan het toestel (DPoP), apparaten bij de klant en bij Toegang, de inventaris- en veldentests, en bewaking op uitproberen | Een veilige weg naar binnen, bewezen met tests |
| M3 | **De app, eerste versie**: koppelen, biometrie, administratie kiezen, Overzicht, uitloggen en ontkoppelen; via TestFlight en de interne test van Google Play bij twee of drie proefklanten | De klant ziet zijn cijfers |
| M4 | **Scannen en versturen**: camera, pagina's, soort, betaald met en notitie, de versleutelde rij, hervatten, ontvangstbevestiging en stand, delen vanuit andere apps. Op de server zendingen, pagina's naar één PDF en de aanwijzingen in `InleesDienst` | Bonnen en facturen vanaf de telefoon in inkoop of verkoop |
| M5 | **Berichten en Te doen**: gesprekken, interne notities, *Vraag aan klant* vanuit bank en inkoop, push zonder inhoud, de werklijst bij het kantoor | Vragen en antwoorden in Sifer in plaats van in de mail |
| M6 | **Inzien**: verkoopfacturen, openstaande posten, ingestuurde zendingen, documenten bekijken | De klant ziet waar zijn stukken staan |
| M7 | **Naar buiten**: pentest van app en API, bevindingen oplossen, privacyteksten, publicatie in de App Store en Google Play, uitrol naar alle klanten | De app in de winkels |

M1 en M2 kunnen al op de webapp van kantoor gebouwd en getest worden. Live gaan voor klanten kan pas na M0.

## 16. Wat dit vraagt van wat er al is

| Waar | Wat |
|---|---|
| `Data/Entiteiten.cs` | `Gebruiker.Soort` (medewerker, klant); `Lidmaatschapsrol.Aanleveren`; `Apparaat` uitbreiden met soort (werkplek, mobiel), platform en naam; nieuw: `Zending` (met stukken en de sleutel per zending), `Gesprek`, `Bericht`, `Notitie`, alle met een query filter per administratie. Migraties voor PostgreSQL én SQLite |
| `Diensten/Toegang.cs` | Recht `Aanleveren`; `Mag` geeft `Lezen` niet meer aan *alleen aanleveren* |
| `Diensten/GebruikerDienst.cs` | Klant uitnodigen, activeren, terugzetten; een klant nooit een pakketrol of de rol kantoor |
| `Diensten/ApparaatDienst.cs` | Ook mobiele toestellen: registreren bij het eerste token, handtekening per verzoek controleren, ontkoppelen door klant of kantoor, automatisch blokkeren bij uitproberen |
| `Diensten/InleesDienst.cs` | Een zending van meer pagina's als één document; de aanwijzingen (soort, betaald met, notitie) |
| `Diensten/KantooroverzichtDienst.cs` | Het aantal open gesprekken in de werklijst |
| Schermen (kantoor) | Tabblad Toegang, werklijst Berichten, *Vraag aan klant* in bank en inkoop; `Paginahulp` en een hoofdstuk in `Hulp.razor` |
| Nieuw project | `src/Boekerhouden.App` (MAUI Blazor Hybrid), met `tests/` voor de API in `Boekerhouden.Administratie.Tests` |
| Niet geraakt | De Windows-app en de kantoorserver: de app werkt alleen met de gehoste server |
