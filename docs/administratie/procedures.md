# Procedures: herstel, patches, incidenten en back-up

*20 december 2026. Hoort bij [beveiliging.md](beveiliging.md) §4.12 en §4.14. Deze procedures staan op papier omdat de
grootste inbraken van 2025–2026 niet via de software liepen, maar via de helpdesk, een vergeten update of een incident
dat te laat werd opgemerkt. Elke procedure is kort genoeg om aan de telefoon te volgen.*

## 1. Herstel van een account (de beheerder als helpdesk)

De beheerder van het kantoor is voor zijn medewerkers en klanten de helpdesk. Aanvallers bellen precies daar: "ik ben
mijn telefoon kwijt, kun je mijn tweestap resetten?" Daarom geldt bij elk verzoek om een wachtwoord, tweestap of
passkey te herstellen:

1. **Nooit op het telefoontje zelf handelen.** Hang op en **bel terug** naar het nummer dat al in het dossier of het
   personeelsbestand staat, niet naar een nummer dat de beller noemt.
2. **Geen controlevragen** (geboortedatum, adres, BSN): die gegevens hebben aanvallers vaak al.
3. Bij twijfel: laat de persoon **langskomen** met een identiteitsbewijs, of laat een collega die hem kent bevestigen.
4. **Vier ogen** bij het herstellen van een beheerder: een tweede beheerder (of de eigenaar van het kantoor) keurt
   goed, en die doet het niet zelf.
5. **Afkoelperiode**: na het herstellen van tweestap of een passkey van een beheerder wacht je een werkdag voordat
   hij weer gebruikers of instellingen mag wijzigen; meld het herstel aan de andere beheerders.
6. Herstellen gaat in Sifer via *Beheer, Gebruikers en toegang*: wijs de gebruiker aan, kies *Herstellen* en bevestig
   met je eigen wachtwoord. Zijn passkeys en tweestap gaan weg, zijn sessies eindigen en je krijgt een tijdelijk
   wachtwoord om door te geven (aan de telefoon die je zelf belde, niet per e-mail). Daarmee logt hij in, kiest een nieuw
   wachtwoord en stelt hij zijn tweestap of passkey opnieuw in.
7. Na elk herstel: kijk in het **wijzigingslog** (*Beheer, Wijzigingslog*) wat er met het account is gebeurd sinds de
   melding (inlogpogingen, nieuwe passkeys, downloads).

**De enige beheerder is zijn passkey kwijt** en *alleen passkeys* staat aan: zet op de server
`Inloggen__PasskeysNietVerplicht=true` in de omgeving en start Sifer opnieuw. Dan werkt wachtwoord en code weer. Voeg een
nieuwe passkey toe en haal de instelling weer weg. Voorkomen is beter: twee beheerders, en elk een passkey op twee
apparaten.

**Een inlog uit een ongewoon land** staat bovenaan het wijzigingslog (beveiliging §4.1). Bel de gebruiker op het bekende
nummer. Was hij het, dan kiest hij *Ja, dat was ik*. Was hij het niet: *Beheer, Gebruikers en toegang*, *Uitloggen* en
daarna *Herstellen* (stap 6), en ga verder met §3.

**Vier ogen en de afkoelperiode** dwingt Sifer nog niet af; dat is een afspraak. Het herstel staat wel in het log, en de
gebruiker ziet het zelf bij *Beveiliging*.

**Wat Sifer en het kantoor nooit vragen**: een code uit de authenticator-app, een herstelcode, of een
"verbindingscode" om in te tikken. Zet dat in de welkomstmail aan klanten en herhaal het eens per jaar.

## 2. Patchbeleid

Lekken worden steeds vaker misbruikt vóórdat er een patch is, en daarna binnen dagen op grote schaal. Daarom:

| Soort lek | Patch binnen |
|---|---|
| Actief misbruikt (bijv. op de lijst van CISA of in een melding van het NCSC) | 24 uur |
| Kritiek (CVSS 9 of hoger) | 72 uur |
| Hoog (CVSS 7 tot 9) | 7 dagen |
| De rest | bij de maandelijkse update |

- **.NET**: elke maand de servicing-update (tweede dinsdag van de maand), app opnieuw bouwen en uitrollen (een
  zelfstandige app, zoals de Windows-app, krijgt een lek in .NET pas na opnieuw bouwen).
- **Volgen** (abonneren op de beveiligingsmeldingen): .NET en ASP.NET Core, PostgreSQL, ClamAV, Caddy, pdf.js (staat
  als losse bestanden in `wwwroot/lib`, dus niet in NuGetAudit), PdfPig, SkiaSharp, ONNX Runtime, en het
  besturingssysteem van de server.
- **NuGetAudit** breekt de build bij een pakket met een bekend lek (*warnings as errors*): dan meteen bijwerken, niet
  onderdrukken.
- Na een lek waarbij geheimen kunnen zijn uitgelekt (sleutels, certificaten, wachtwoorden van de server): ook die
  **vervangen**, niet alleen patchen. Gestolen sleutels werken na de patch gewoon door.
- Elke patch komt met de datum in het **register van maatregelen** (§4.13).
- **Is een pakket geraakt?** Bij elke bouw van de Windows-app staat in de CI de lijst `Sifer-onderdelen` (alle pakketten
  met hun versie, ook pdf.js en de OCR-modellen): zoek daar de naam uit de melding in op.
- **De landenlijst** (welk IP-adres bij welk land hoort) twee keer per jaar bijwerken: `python3 scripts/landenlijst.py`,
  daarna de tests. Een oude lijst geeft vaker een verkeerd land, geen gat: het is een signaal, geen slot.

**Instellingen van de server** die met beveiliging te maken hebben (omgevingsvariabelen met `__` in plaats van `:`):

| Instelling | Waarvoor |
|---|---|
| `Sleutels:Certificaat`, `Sleutels:Wachtwoord` | Verplicht: zonder start de server niet |
| `AllowedHosts` | De naam van de site (bijv. `sifer.kantoor.nl`) in plaats van `*`: verzoeken met een andere naam worden dan geweigerd |
| `Sessie:InactiefMinuten` | Uitloggen na zoveel minuten niets doen: standaard 60 (besluit 22-12-2026: een uur past bij het kantoor), van 5 tot 720 |
| `Sessie:MaximaalUren` | Uitloggen na zoveel uur, ook wie doorwerkt: standaard 12, van 1 tot 24 |
| `Beveiliging:Meldadres` | Adres voor meldingen van lekken (`security.txt`) |
| `Virusscan:Adres` | ClamAV; zonder leest de server geen documenten |

## 3. Incidentdraaiboek

**Aanleiding**: een signaal in Sifer (*Ongewoon veel inzage*, een geweigerde inzage, een onverwachte nieuwe
passkey), een melding van een klant of medewerker, een bericht van een aanvaller, of een melding via `security.txt`.

1. **Vastleggen** (direct): wie meldt wat, wanneer, met welk bewijs. Niets wissen, ook geen logboeken.
2. **Inperken** (binnen een uur):
   - verdachte gebruikers uitzetten (*Beheer, Gebruikers*); hun sessies vervallen binnen een minuut;
   - bij twijfel over de server: **alle sessies in één keer beëindigen**: zet `Sleutels__IngetrokkenVoor` op het tijdstip
     van nu (bijv. `2026-12-21T10:00:00Z`) en start Sifer opnieuw. Iedereen logt daarna opnieuw in. Alleen het certificaat
     vervangen doet dat níet: de sleutel zelf blijft dan geldig. Is het certificaat misschien gestolen, vervang het dan
     ook, zonder het oude in `Sleutels:OudeCertificaten`;
   - de wachtwoorden van de server en de database wijzigen;
   - werkplekken ontkoppelen die niet te vertrouwen zijn.
3. **Beoordelen** (binnen 24 uur): welke administraties en welke gegevens, hoeveel betrokkenen. Het wijzigingslog
   laat met *Ook inzage* zien wie wat bekeek en downloadde, met de administratie erbij; zoek op de naam en blader terug
   met *Meer tonen*. Wat iemand alleen op een scherm las, staat er niet in.
4. **Melden**:
   - Sifer is verwerker: het **kantoor** hoort het zonder onnodige vertraging, uiterlijk **binnen 24 uur** (zo staat
     het in de verwerkersovereenkomst), zodat het kantoor de 72 uur van de AVG haalt;
   - het kantoor meldt bij de **Autoriteit Persoonsgegevens** binnen 72 uur na ontdekking, en de betrokkenen als het
     risico hoog is;
   - een actief misbruikt lek in de software zelf: melden volgens de Cyber Resilience Act (vroegtijdige waarschuwing
     binnen 24 uur via het meldplatform van ENISA), als de wet op de app van toepassing is (juridisch na te gaan);
   - de verzekeraar, als er een cyberverzekering is.
5. **Herstellen**: terugzetten uit de back-up op een schone server (de back-up bij de andere aanbieder, §4.9),
   patchen, sleutels en wachtwoorden vervangen, en pas dan weer open.
6. **Leren** (binnen twee weken): wat ging er mis, wat verandert er; bijwerken in dit document en in §4.14.

**Klaarliggen**: het telefoonnummer van een forensisch bureau, de verzekeraar en de hoster; een sjabloon voor de
melding aan het kantoor en de AP; wie beslist (de eigenaar van Sifer) en wie vervangt.

**Oefenen**: eens per jaar dit draaiboek doorlopen met een verzonnen incident (bijv. "een medewerker downloadt 's
nachts alle facturen"), en elk kwartaal een volledige hersteltest van de back-up.

## 4. Back-up van de database (PostgreSQL)

De rijbeveiliging geldt ook voor de rol van de app. `pg_dump` met die rol stopt met *query would be affected by
row-level security policy*. **Gebruik dan niet `--enable-row-security`**: dat lijkt te lukken, maar de kopie bevat geen
gegevens. Maak een eigen rol, eenmalig als beheerder van de databaseserver:

```sql
CREATE ROLE sifer_kopie LOGIN BYPASSRLS PASSWORD '...';   -- een lang, eigen wachtwoord; nergens anders gebruiken
GRANT pg_read_all_data TO sifer_kopie;                      -- lezen, niets wijzigen
```

```bash
pg_dump -h localhost -U sifer_kopie -Fc boekerhouden_administratie -f sifer.dump
pg_restore --no-owner -h localhost -U <rol van de app> -d <lege database> sifer.dump
```

Deze rol ziet álles: geef hem alleen aan de server die de kopie maakt, en alleen via `localhost`. Een kopie telt pas als
hij is teruggezet: vergelijk bij elke hersteltest het aantal rijen van `Boekingen` en `Documenten` met het origineel
(tellen als `sifer_kopie`; de rol van de app ziet er nul). Een kopie op bestandsniveau (WAL-archivering) heeft hier geen
last van.

## 5. Controleren of het leesproces afgeschermd is

Sifer leest PDF's, foto's en Excel in een apart programma, `Sifer.Lezer`, dat naast de app staat ([beveiliging.md](beveiliging.md)
§4.15). Hoe goed het zich kan afsluiten, hangt af van het besturingssysteem. Controleer het bij het inrichten van een
server, na een update van het besturingssysteem en na een verhuizing. In de map van Sifer, als de gebruiker waaronder
Sifer draait:

```bash
./Sifer.Lezer --proef --poort=5432 --bestand=/pad/naar/appsettings.Production.json
```

Achter `--bestand` komt een bestand dat die gebruiker wél mag lezen, achter `--poort` een poort waar iets luistert (hier
de database); anders zegt "dicht" niets. Goed is: overal *dicht*, twee keer *werkt* en als laatste regel *Alles is dicht en
het lezen werkt* (afsluitcode 0). Een regel over *GPU device discovery* is niet erg: ook daar mag het niet kijken. Staat er
*OPEN*:

- **wijzigen of lezen**: Landlock ontbreekt. Nodig is Linux 5.13 of nieuwer met `landlock` in
  `/sys/kernel/security/lsm`; in een container moet het seccomp-profiel de aanroepen `landlock_*` toestaan.
  Zet Sifer ook niet onder `/usr/lib` of `/lib`: die mappen mag het leesproces lezen, dus ook de instellingen daar;
- **netwerk of programma's**: seccomp ontbreekt of de processor is geen x86-64 of arm64;
- **op Windows** staan lezen en verbinding maken altijd open; dat is bekend.

Ga niet online met een server waarop iets openstaat. In het log van Sifer staat dan ook *Het leesproces is op dit systeem
niet helemaal afgeschermd*. De regel *Het leesproces viel om bij …* betekent dat een bestand het liet stoppen: bij een
enkele keer een kapot bestand, bij herhaling van dezelfde afzender een reden voor §3.

## 6. Een klant gaat weg

1. **Klopt het verzoek?** Komt het per e-mail of telefoon, bel dan terug op het nummer dat al bekend is. Wie zich als de
   klant voordoet, wil precies dit bestand hebben.
2. **Afronden**: wat nog te verwerken is boeken of weglaten, de laatste btw-aangifte vastleggen.
3. **Laten downloaden**: het liefst doet de klant het zelf (*Inrichting › Downloaden*), dan hoeft het bestand nergens
   doorheen. Doet het kantoor het, stuur de zip dan niet per gewone e-mail maar via het beveiligde klantportaal of een
   versleutelde usb-stick.
4. **Controleren**: gaat de zip open en staat *Lees mij* erin? Kijk of daar iets onder *Let op* staat.
5. **Archiveren** (*Downloaden* of *Beheer › Gebruikers en toegang*). De klant kan dan nog inzien en downloaden.
6. **Toegang weghalen** als de klant klaar is, op *Gebruikers en toegang*. Dat staat los van het archief.
7. **Verwijderen** pas als de bewaartermijn voorbij is, of als de klant het vraagt en zelf alles heeft (Sifer vraagt dan
   om een aparte bevestiging). Oude kopieën in de back-up verlopen vanzelf.
