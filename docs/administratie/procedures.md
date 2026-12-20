# Procedures: herstel, patches en incidenten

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
6. Herstellen gaat in Sifer via *Beheer, Gebruikers*: een tijdelijk wachtwoord (dat de gebruiker bij het inloggen
   meteen wijzigt). Daarna logt hij in met wachtwoord en code en voegt hij een nieuwe passkey toe. Staat *alleen
   passkeys* aan, dan moet dat eerst.
7. Na elk herstel: kijk in het **wijzigingslog** (*Beheer, Wijzigingslog*) wat er met het account is gebeurd sinds de
   melding (inlogpogingen, nieuwe passkeys, downloads).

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

## 3. Incidentdraaiboek

**Aanleiding**: een signaal in Sifer (*Ongewoon veel inzage*, een geweigerde inzage, een onverwachte nieuwe
passkey), een melding van een klant of medewerker, een bericht van een aanvaller, of een melding via `security.txt`.

1. **Vastleggen** (direct): wie meldt wat, wanneer, met welk bewijs. Niets wissen, ook geen logboeken.
2. **Inperken** (binnen een uur):
   - verdachte gebruikers uitzetten (*Beheer, Gebruikers*); hun sessies vervallen binnen een minuut;
   - bij twijfel over de server: alle sessies intrekken door het certificaat van de sleutels te vervangen
     (`Sleutels:Certificaat`; het oude kort als `Sleutels:OudeCertificaten` laten staan, of niet, als het gestolen kan
     zijn) en de wachtwoorden van de server en de database wijzigen;
   - werkplekken ontkoppelen die niet te vertrouwen zijn.
3. **Beoordelen** (binnen 24 uur): welke administraties en welke gegevens, hoeveel betrokkenen. Het wijzigingslog
   laat zien wie wat bekeek en downloadde (`Document bekeken`, `Export gemaakt`).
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
