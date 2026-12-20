// Browsercontrole en schermafbeeldingen van het administratiepakket, met alleen verzonnen testdata uit tests/Fictief.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/schermafbeeldingen.js <map> [voorvoegsel]   (THEMA=donker en/of DICHTHEID=ruim ervoor)
// Maakt de eerste gebruiker (met tweestapsverificatie), een administratie, boekt een inkoopfactuur (UBL) en een
// memoriaalboeking, leest een bankafschrift in en bewaart per scherm een PNG: <map>/<voorvoegsel>-<scherm>.png.
const { chromium } = require('playwright');
const crypto = require('crypto');
const path = require('path');

function totp(sleutel) {
  const a = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = '';
  for (const c of sleutel.replace(/\s/g, '').toUpperCase()) bits += a.indexOf(c).toString(2).padStart(5, '0');
  const b = []; for (let i = 0; i + 8 <= bits.length; i += 8) b.push(parseInt(bits.slice(i, i + 8), 2));
  const t = Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const h = crypto.createHmac('sha1', Buffer.from(b)).update(t).digest(); const o = h[h.length - 1] & 0xf;
  return (((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000).toString().padStart(6, '0');
}

(async () => {
  const uit = process.argv[2] || '.'; const pre = process.argv[3] || 'scherm';
  const fictief = path.resolve(__dirname, '../../tests/Fictief/administratie');
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
  // THEMA=donker of DICHTHEID=ruim: dezelfde schermen in die weergave (zoals gekozen in het gebruikersmenu).
  if (process.env.THEMA || process.env.DICHTHEID) await page.addInitScript(([t, d]) => { if (t) localStorage.setItem('thema', t); if (d) localStorage.setItem('dichtheid', d); }, [process.env.THEMA, process.env.DICHTHEID]);
  const log = []; page.on('pageerror', e => log.push(e.message)); page.on('console', m => { if (m.type() === 'error') log.push(m.text()); else if (process.env.DEBUG) console.log('console:', m.text()); });
  const basis = 'http://localhost:5090';

  // Eerste gebruiker met tweestapsverificatie, dan een administratie.
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Voorbeeld Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); const id = page.url().split('/a/')[1].split('/')[0];

  // Standaardomschrijving van het kantoor (Beheer, Instellingen).
  await page.goto(basis + '/beheer/instellingen'); await page.waitForSelector('#standaardomschrijving'); await page.waitForTimeout(800);
  await page.fill('#standaardomschrijving', '#leverancier #factuurnummer #maand'); await page.waitForTimeout(400);
  await page.screenshot({ path: `${uit}/${pre}-kantoorinstellingen.png`, fullPage: true });
  await page.click('button.btn-primary:has-text("Opslaan")'); await page.waitForTimeout(1000);

  // Inkoopfactuur (UBL) inlezen en boeken; de omschrijving is de standaard van het kantoor.
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1200);
  await page.setInputFiles('#bestanden', path.join(fictief, 'belnet-2026-0411.xml')); await page.waitForTimeout(3000);
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1200);
  if (await page.locator('table tbody a').count() > 0) {
    await page.locator('table tbody a').first().click(); await page.waitForSelector('#nummer'); await page.waitForTimeout(1500);
    await page.screenshot({ path: `${uit}/${pre}-inkoop-verwerken.png` });
    if (await page.locator('button:has-text("Opnieuw herkennen")').count() === 0) log.push('knop Opnieuw herkennen ontbreekt');
    if ((await page.inputValue('#omschrijving')) !== '#leverancier #factuurnummer #maand') log.push('standaardomschrijving niet voorgesteld: ' + await page.inputValue('#omschrijving'));
    const rek = page.locator('input[aria-label=Rekening]').first();
    if (!(await rek.inputValue())) { await rek.click(); await rek.fill('4310'); await page.keyboard.press('Tab'); }
    await page.click('button.btn-primary:has-text("oeken")'); await page.waitForTimeout(2000);
  }

  // Memoriaalboeking.
  await page.goto(`${basis}/a/${id}/memoriaal`); await page.waitForTimeout(1500);
  await page.fill('input[aria-label=Datum]', '15-03-2026');
  await page.fill('input[placeholder=Omschrijving]', 'Afschrijving inventaris maart');
  const reks = page.locator('input[aria-label=Rekening]');
  await reks.nth(0).click(); await reks.nth(0).fill('4300'); await page.keyboard.press('Tab');
  await page.locator('input[aria-label=Debet]').nth(0).fill('250');
  await reks.nth(1).click(); await reks.nth(1).fill('1100'); await page.keyboard.press('Tab');
  await page.locator('input[aria-label=Credit]').nth(1).fill('250');
  await page.click('button.btn-primary:has-text("Boeken")'); await page.waitForTimeout(1500);
  await page.screenshot({ path: `${uit}/${pre}-memoriaal.png` });

  // Verkoop: eigen adres en btw-nummer, een nieuwe klant en een factuur die definitief wordt.
  await page.goto(`${basis}/a/${id}/instellingen`); await page.waitForSelector('#straat'); await page.waitForTimeout(800);
  await page.fill('#ibans', 'NL20INGB0001234567'); await page.fill('#straat', 'Dorpsstraat 1'); await page.fill('#postcode', '1234 AB');
  await page.fill('#plaats', 'Ergens'); await page.click('button:has-text("Opslaan")'); await page.waitForTimeout(1000);
  await page.goto(`${basis}/a/${id}/instellingen/btw`); await page.waitForSelector('#btw'); await page.waitForTimeout(800);
  await page.fill('#btw', 'NL123456782B01'); await page.click('button:has-text("Opslaan")'); await page.waitForTimeout(1000);
  await page.goto(`${basis}/a/${id}/verkoop/nieuw`); await page.waitForSelector('#klant'); await page.waitForTimeout(1200);
  await page.click('button:has-text("Nieuwe klant")'); await page.fill('#kn', 'J. de Vries Installatie'); await page.fill('#ks', 'Laan 2');
  await page.fill('#kp', '5678 CD'); await page.fill('#kpl', 'Elders'); await page.click('.nieuwe-klant button:has-text("Toevoegen")'); await page.waitForTimeout(1000);
  await page.fill('#omschrijving', 'Werkzaamheden maart 2026');
  await page.locator('input[aria-label=Omschrijving]').first().fill('Advies en ontwerp');
  await page.locator('input[aria-label=Aantal]').first().fill('12');
  await page.locator('input[aria-label=Eenheid]').first().fill('uur');
  await page.locator('input[aria-label="Prijs per eenheid exclusief btw"]').first().fill('85');
  await page.click('button:has-text("Nog een regel")');
  // Een vast bedrag: aantal leeg, de prijs is het bedrag; op de factuur alleen het bedrag.
  await page.locator('input[aria-label=Omschrijving]').nth(1).fill('Onderhoud maart 2026');
  await page.locator('input[aria-label=Aantal]').nth(1).fill('');
  await page.locator('input[aria-label="Bedrag exclusief btw"]').first().fill('240');
  await page.waitForTimeout(800);
  if (!(await page.locator('.verkoopregels tbody tr').nth(1).locator('td.bedrag').textContent()).includes('240')) log.push('vast bedrag niet berekend');
  await page.screenshot({ path: `${uit}/${pre}-verkoopfactuur-concept.png` });
  await page.click('button:has-text("Definitief maken")'); await page.waitForTimeout(2500);
  await page.screenshot({ path: `${uit}/${pre}-verkoopfactuur-definitief.png` });

  // Afdrukken opent het afdrukvenster in een verborgen frame; hier alleen kijken of het frame de factuur bevat.
  await page.evaluate(() => { window.print = () => {}; });
  await page.click('button[title=Afdrukken]'); await page.waitForTimeout(1200);
  const afdruk = await page.evaluate(() => [...document.querySelectorAll('iframe')].map(f => f.contentDocument?.body?.innerText || '').join(' '));
  if (!afdruk.includes('Factuurnummer')) log.push('afdrukken: de factuur staat niet in het frame');

  // Terugkerend: van de factuur een maandelijkse maken.
  await page.click('button:has-text("Nieuw van deze")'); await page.click('a:has-text("Herhalen")'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Onderhoud installatie'); await page.fill('#omschrijving', 'Onderhoud #periode');
  await page.click('fieldset button:has-text("Opslaan")'); await page.waitForTimeout(1200);
  await page.screenshot({ path: `${uit}/${pre}-terugkerend.png` });

  // De factuurontwerper: een blok kiezen en verslepen.
  await page.goto(`${basis}/a/${id}/factuurlayout`); await page.waitForSelector('.ontwerpvlak .fp'); await page.waitForTimeout(1200);
  await page.screenshot({ path: `${uit}/${pre}-factuurlayout.png` });
  const klant = page.locator('.ontwerpvlak [data-blok=titel]'); const vak = await klant.boundingBox();
  await page.mouse.move(vak.x + 10, vak.y + 5); await page.mouse.down(); await page.mouse.move(vak.x + 90, vak.y + 25, { steps: 8 }); await page.mouse.up();
  await page.waitForTimeout(800);
  const titel = await page.evaluate(() => document.querySelector('.ontwerpvlak [data-blok=titel]').getAttribute('style'));
  if (titel.includes('top:92mm;left:20mm')) log.push('ontwerper: titel niet versleept (' + titel + ')');
  await page.screenshot({ path: `${uit}/${pre}-factuurlayout-gesleept.png` });

  // Een verkoopfactuur uit een ander pakket inlezen (klant onbekend: concept met de reden).
  await page.goto(`${basis}/a/${id}/verkoop`); await page.waitForTimeout(1500);
  await page.setInputFiles('#verkoopbestanden', path.join(fictief, 'verkoop-ander-pakket.xml')); await page.waitForTimeout(2500);
  await page.screenshot({ path: `${uit}/${pre}-verkoop-ingelezen.png` });
  await page.locator('tr:has-text("te verwerken")').first().click(); await page.waitForSelector('#nummer'); await page.waitForTimeout(1200);
  await page.screenshot({ path: `${uit}/${pre}-verkoopfactuur-ingelezen.png` });

  // Optioneel: een echt PDF-afschrift (buiten git) omzetten naar MT940 en inlezen: BANKPDF=pad/naar/afschrift.pdf.
  // Dan wordt het verzonnen afschrift hierna geweigerd (een tweede rekening), zoals bedoeld.
  if (process.env.BANKPDF) {
    await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
    await page.setInputFiles('#bankpdf', process.env.BANKPDF); await page.waitForSelector('text=MT940 downloaden', { timeout: 15000 });
    await page.screenshot({ path: `${uit}/${pre}-bank-pdf-omgezet.png` });
    await page.click('button:has-text("Inlezen")'); await page.waitForTimeout(4000);
    await page.screenshot({ path: `${uit}/${pre}-bank-pdf-ingelezen.png` });
  }

  // Bankafschrift inlezen (slepen kan ook; het bestandsveld bedekt dan de pagina).
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.setInputFiles('#afschriften', path.join(fictief, 'ing-2026-03.mt940')); await page.waitForTimeout(3000);

  // De mutaties bij de bank: als afschrift (standaard) of als compacte tabel (Instellingen › Verwerken › Weergave).
  const MUTATIES = 'table.bankmutaties tbody tr, table.afschriftlijst tr.afschriftregel';
  const schermen = [['bank', 'bank'], ['grootboek', 'grootboek?rekening=1600&van=2026-01-01&tot=2026-12-31'], ['kolommenbalans', 'kolommenbalans'],
    ['inkoop', 'inkoop'], ['journaal', 'journaal'], ['dagboeken-inkoop', 'dagboeken?dagboek=INK&van=2026-01-01&tot=2026-12-31'], ['dagboeken-bank', 'dagboeken?dagboek=BNK&van=2026-01-01&tot=2026-12-31'], ['aansluitingen', 'aansluitingen'], ['verkoop', 'verkoop'], ['verkoopboek', 'verkoopboek'],
    ['debiteuren', 'debiteuren']];
  for (const [naam, pad] of schermen) {
    await page.goto(`${basis}/a/${id}/${pad}`); await page.waitForTimeout(1800);
    if (naam === 'bank' && await page.locator(MUTATIES).count() > 0) {
      await page.locator(MUTATIES).first().click(); await page.waitForTimeout(1200);
    }
    await page.screenshot({ path: `${uit}/${pre}-${naam}.png` });
  }

  // Bank met het toetsenbord: naar de tweede regel, spatie zet het vinkje, Enter opent het paneel.
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.locator(MUTATIES).first().focus();
  await page.keyboard.press('ArrowDown'); await page.keyboard.press(' '); await page.waitForTimeout(300);
  if (!(await page.locator(MUTATIES).nth(1).locator('input[type=checkbox]').isChecked())) log.push('spatie zet geen vinkje');
  await page.keyboard.press('Enter'); await page.waitForTimeout(1200);
  if (await page.locator('.verwerkpaneel').count() === 0) log.push('Enter opent het paneel niet');

  // Bank: filter op bedrag en twee mutaties kiezen om ze tegelijk te boeken.
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.fill('input[aria-label="Filter op bedrag"]', '-'); await page.waitForTimeout(400);
  const vakjes = page.locator(MUTATIES).locator('input[type=checkbox]');
  for (let i = 0; i < Math.min(2, await vakjes.count()); i++) await vakjes.nth(i).check();
  await page.waitForTimeout(500);
  await page.screenshot({ path: `${uit}/${pre}-bank-selectie.png` });

  // Bank: hetzelfde afschrift nog eens, maar in een andere opmaak (andere omschrijvingen): melding van de overlap,
  // de mutaties staan als mogelijk dubbel, kiezen en verwijderen.
  const fs = require('fs');
  const overlap = path.join(uit, 'ing-2026-03-andere-opmaak.mt940');
  fs.writeFileSync(overlap, fs.readFileSync(path.join(fictief, 'ing-2026-03.mt940'), 'latin1')
    .replace('maand maart/', 'MAART/').replace('Betaling inkoop/', 'BETALING INKOOP/').replace('/REMI/STRD/CUR/1234567890123456/', '/REMI/USTD//Factuur 20260001/'), 'latin1');
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.setInputFiles('#afschriften', overlap); await page.waitForTimeout(3000);
  if (await page.locator('text=mogelijk dubbel').count() === 0) log.push('geen melding mogelijk dubbel');
  await page.screenshot({ path: `${uit}/${pre}-bank-overlap.png` });
  await page.locator(MUTATIES, { hasText: 'dubbel?' }).first().click(); await page.waitForTimeout(1200);
  await page.screenshot({ path: `${uit}/${pre}-bank-dubbel-paneel.png` });
  await page.click('button.dubbelbericht'); await page.waitForTimeout(400);
  await page.click('.actiebalk button:has-text("Verwijderen")'); await page.click('.actiebalk button:has-text("Ja, verwijderen")'); await page.waitForTimeout(1500);
  if (await page.locator(MUTATIES, { hasText: 'dubbel?' }).count() > 0) log.push('mogelijk dubbele mutaties niet verwijderd');
  await page.screenshot({ path: `${uit}/${pre}-bank-dubbel-verwijderd.png` });

  // Bank: kolommen breed gesleept (bewaard in deze browser) en een mutatie open: de lijst wordt breder, het paneel
  // smaller, ze overlappen niet. Kolommen heeft alleen de compacte tabel, dus daarvoor even compact.
  const compact = async aan => {
    await page.goto(`${basis}/a/${id}/instellingen/verwerken`); await page.waitForSelector('#compactebank'); await page.waitForTimeout(800);
    if (await page.isChecked('#compactebank') !== aan) { await page.click('#compactebank'); await page.click('button.btn-primary:has-text("Opslaan")'); await page.waitForTimeout(1000); }
  };
  await compact(true);
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  const kolommen = await page.locator('table.bankmutaties thead th').count();
  await page.evaluate(n => localStorage.setItem('kolommen:bankmutaties', JSON.stringify(Array(n).fill(170))), kolommen);
  await page.reload(); await page.waitForTimeout(1500);
  await page.locator(MUTATIES).first().click(); await page.waitForTimeout(1200);
  const lijst = await page.locator('.banklijst').boundingBox(); const paneelvak = await page.locator('.bankpaneel .verwerkpaneel').boundingBox();
  if (!lijst || !paneelvak || lijst.x + lijst.width > paneelvak.x + 1) log.push('lijst en paneel overlappen');
  // Het paneel op zijn smalst: elke kolomkop en de gekozen btw passen in hun kolom (niet "Geen bt" of koppen door elkaar),
  // en alle knoppen van de mutatie staan in één balk (boeken, bewaren, factuur, verwijderen).
  const paneelPast = async soort => {
    const krap = await page.evaluate(() => {
      const uit = []; const c = document.createElement('canvas').getContext('2d');
      const past = (el, tekst) => { const st = getComputedStyle(el); c.font = `${st.fontWeight} ${st.fontSize} ${st.fontFamily}`;
        return c.measureText(tekst).width <= el.clientWidth - parseFloat(st.paddingLeft) - parseFloat(st.paddingRight) + 1; };
      for (const th of document.querySelectorAll('.bankregels thead th')) if (!past(th, th.textContent.trim())) uit.push(`kop ${th.textContent.trim()}`);
      for (const s of document.querySelectorAll('.bankregels select')) if (!past(s, s.selectedOptions[0]?.text ?? '')) uit.push(`btw "${s.selectedOptions[0]?.text}"`);
      return uit;
    });
    for (const k of krap) log.push(`bankpaneel${soort}: ${k} past niet`);
    const balk = await page.locator('.verwerkpaneel .paneelknoppen').boundingBox();
    for (const knop of ['button:has-text("Boeken")', 'button:has-text("Bewaren")', 'label:has-text("Factuur toevoegen")', '.verwijderknop']) {
      const vak = await page.locator(`.verwerkpaneel ${knop}`).first().boundingBox();
      if (!balk || !vak || vak.y < balk.y - 1 || vak.y + vak.height > balk.y + balk.height + 1) log.push(`bankpaneel${soort}: ${knop} niet in de knoppenbalk`);
    }
  };
  await paneelPast('');
  await page.screenshot({ path: `${uit}/${pre}-bank-breed-paneel.png` });
  const kostenplaatsen = async aan => {
    await page.goto(`${basis}/a/${id}/instellingen/verwerken`); await page.waitForSelector('#kostenplaatsen'); await page.waitForTimeout(800);
    if (await page.isChecked('#kostenplaatsen') !== aan) { await page.click('#kostenplaatsen'); await page.click('button.btn-primary:has-text("Opslaan")'); await page.waitForTimeout(1000); }
  };
  await kostenplaatsen(true);
  await page.goto(`${basis}/a/${id}/kostenplaatsen`); await page.waitForSelector('#kp-code'); await page.waitForTimeout(800);
  await page.fill('#kp-code', 'AUTO1'); await page.fill('#kp-naam', 'Auto AB-123-C'); await page.click('button:has-text("Toevoegen")'); await page.waitForTimeout(1000);
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.locator(MUTATIES).first().click(); await page.waitForTimeout(1200);
  if (await page.locator('.bankregels.met-kostenplaats').count() === 0) log.push('bankpaneel zonder kolom kostenplaats');
  await paneelPast(' met kostenplaats');
  await page.screenshot({ path: `${uit}/${pre}-bank-breed-kostenplaats.png` });
  await kostenplaatsen(false);
  await page.evaluate(() => localStorage.removeItem('kolommen:bankmutaties'));
  await compact(false);

  // Journaal: een boeking aanklikken opent de boeking (bekijken of aanpassen); de pijl brengt je terug.
  await page.goto(`${basis}/a/${id}/journaal`); await page.waitForTimeout(1500);
  await page.locator('table tbody tr.klikbaar').first().click(); await page.waitForURL(/\/boeking\//); await page.waitForTimeout(1500);
  await page.screenshot({ path: `${uit}/${pre}-journaal-boeking.png` });
  await page.click('a.terug'); await page.waitForURL(/\/journaal/);

  // Dashboard: de standaardwidgets, dan aanpassen (btw per maand, verkoop erbij, grafiek met alle kosten) en de tabel.
  await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  if (await page.locator('.maandgrafiek svg').count() === 0) log.push('dashboard zonder maandgrafiek');
  await page.screenshot({ path: `${uit}/${pre}-dashboard.png` });
  // Doorklikken: een maand in de grafiek naar de kolommenbalans van die maand, ook als daar eerder 2025 open stond.
  await page.goto(`${basis}/a/${id}/kolommenbalans?van=2025-01-01&tot=2025-12-31`); await page.waitForTimeout(1000);
  await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  const maand = new Date().getMonth();
  await page.locator('[data-widget="maandgrafiek"] .raakvlak').nth(maand).click(); await page.waitForURL(/kolommenbalans\?van=/); await page.waitForTimeout(1200);
  const mm = String(maand + 1).padStart(2, '0');
  if (!page.url().includes(`van=${new Date().getFullYear()}-${mm}-01`)) log.push('maand in de grafiek gaat niet naar de juiste periode: ' + page.url());
  await page.screenshot({ path: `${uit}/${pre}-dashboard-doorklik-maand.png` });
  await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  await page.click('nav.zijmenu a[href$="/inkoop"]'); await page.waitForURL(/\/inkoop$/);
  await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  await page.click('.tedoen a[href$="/bank"]'); await page.waitForURL(/\/bank$/);
  await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  await page.locator('[data-widget="liquiditeit"] .raakvlak').last().hover(); await page.waitForTimeout(300);
  await page.screenshot({ path: `${uit}/${pre}-dashboard-liquiditeit.png`, fullPage: true });
  await page.click('button:has-text("Aanpassen")'); await page.waitForTimeout(500);
  await page.locator('[data-widget="btw"] select[aria-label="Keuze"]').selectOption('maand'); await page.waitForTimeout(600);
  await page.locator('[data-widget="maandgrafiek"] select[aria-label="Keuze"]').selectOption('kosten'); await page.waitForTimeout(600);
  // Grootte in het raster: de liquiditeit groot (2 breed, 2 hoog), de btw over de hele breedte.
  await page.locator('[data-widget="liquiditeit"] select.widgetgrootte').selectOption('2x2'); await page.waitForTimeout(400);
  await page.locator('[data-widget="btw"] select.widgetgrootte').selectOption('4x1'); await page.waitForTimeout(400);
  await page.click('.widget.toevoegen button:has-text("Verkoop")'); await page.waitForTimeout(600);
  await page.locator('[data-widget="kerncijfers"] button[title="Weghalen"]').click(); await page.waitForTimeout(300);
  await page.screenshot({ path: `${uit}/${pre}-dashboard-aanpassen.png` });
  await page.click('button:has-text("Klaar")'); await page.waitForTimeout(800);
  await page.reload(); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  if (await page.locator('[data-widget="verkoop"]').count() === 0) log.push('dashboardindeling niet bewaard');
  if (await page.locator('.widget.b2.h2[data-widget="liquiditeit"]').count() === 0 || await page.locator('.widget.b4[data-widget="btw"]').count() === 0) log.push('grootte van de widgets niet bewaard');
  await page.locator('[data-widget="maandgrafiek"] .weergavewissel button[aria-label="Tabel"]').click(); await page.waitForTimeout(400);
  await page.screenshot({ path: `${uit}/${pre}-dashboard-aangepast.png`, fullPage: true });

  // Margegroepen: omzet 8000 en telefoon 4310 in de groep Advies, dan de widget Brutomarge op het dashboard.
  for (const rekening of ['8000', '4310']) {
    await page.goto(`${basis}/a/${id}/rekeningschema`); await page.waitForSelector('table.rekeningschema'); await page.waitForTimeout(800);
    await page.locator('table.rekeningschema tbody tr', { has: page.locator(`td:first-child a:text-is("${rekening}")`) }).locator('td').nth(1).click(); await page.waitForTimeout(400);
    await page.click('tr.bewerken .zoekkeuze-knop[aria-label="Margegroep"]'); await page.waitForTimeout(300);
    await page.keyboard.type('Advies'); await page.keyboard.press('Enter'); await page.waitForTimeout(300);
    await page.click('tr.bewerken button:has-text("Opslaan")'); await page.waitForTimeout(800);
  }
  await page.screenshot({ path: `${uit}/${pre}-rekeningschema-margegroep.png` });
  await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard'); await page.waitForTimeout(1200);
  await page.click('button:has-text("Aanpassen")'); await page.waitForTimeout(500);
  await page.click('.widget.toevoegen button:has-text("Brutomarge")'); await page.waitForTimeout(800);
  await page.click('button:has-text("Klaar")'); await page.waitForTimeout(800);
  if (await page.locator('[data-widget="marge"] td', { hasText: 'Advies' }).count() === 0) log.push('margewidget zonder groep Advies');
  await page.locator('[data-widget="marge"]').scrollIntoViewIfNeeded();
  await page.screenshot({ path: `${uit}/${pre}-dashboard-marge.png`, fullPage: true });
  await page.click('button:has-text("Aanpassen")'); await page.waitForTimeout(500);
  await page.locator('[data-widget="marge"] select[aria-label="Keuze"]').selectOption('kwartaal'); await page.waitForTimeout(800);
  await page.click('button:has-text("Klaar")'); await page.waitForTimeout(800);
  await page.locator('[data-widget="marge"]').screenshot({ path: `${uit}/${pre}-dashboard-marge-kwartaal.png` });

  // Auditfile: het boekjaar 2026 downloaden en als nieuwe administratie weer inlezen.
  await page.goto(`${basis}/a/${id}/balans`); await page.waitForTimeout(1500);
  const jaarkeuze = page.locator('select').first(); if (await jaarkeuze.count()) { try { await jaarkeuze.selectOption('2026'); await page.waitForTimeout(800); } catch { } }
  const [download] = await Promise.all([page.waitForEvent('download'), page.click('button:has-text("Auditfile")')]);
  const xaf = path.join(uit, await download.suggestedFilename()); await download.saveAs(xaf);
  if (!require('fs').readFileSync(xaf, 'utf8').includes('XAF/3.2')) log.push('auditfile zonder XAF 3.2');
  await page.goto(basis + '/administraties/nieuw'); await page.waitForSelector('#auditfile', { state: 'attached' }); await page.waitForTimeout(800);
  await page.screenshot({ path: `${uit}/${pre}-administratie-nieuw.png` });
  await page.setInputFiles('#auditfile', xaf); await page.waitForURL(/\/a\/[0-9a-f-]+$/, { timeout: 30000 }); await page.waitForTimeout(1500);
  await page.screenshot({ path: `${uit}/${pre}-auditfile-ingelezen.png` });

  // Administraties: een tweede administratie archiveren (alleen inzien), tonen met "Ook gearchiveerd" en verwijderen.
  await page.goto(basis + '/administraties/nieuw'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Oude Klant B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken'); await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/);
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  const oud = page.locator('table.administratielijst tbody tr', { hasText: 'Oude Klant B.V.' });
  await oud.hover(); await oud.locator('.regelmenu > button').click(); await oud.locator('.regelmenu .menu button:has-text("Archiveren")').click(); await page.waitForTimeout(1200);
  if (await page.locator('table.administratielijst tbody tr', { hasText: 'Oude Klant B.V.' }).count() > 0) log.push('gearchiveerde administratie staat nog in de lijst');
  await page.check('#ook-gearchiveerd'); await page.waitForTimeout(1000);
  const gearchiveerd = page.locator('table.administratielijst tbody tr', { hasText: 'Oude Klant B.V.' });
  await gearchiveerd.hover(); await gearchiveerd.locator('.regelmenu > button').click(); await page.waitForTimeout(300);
  await page.screenshot({ path: `${uit}/${pre}-administraties-archief.png` });
  await gearchiveerd.locator('.regelmenu .menu button:has-text("Verwijderen")').click(); await page.waitForTimeout(800);
  await page.fill('input[aria-label="Naam ter bevestiging"]', 'Oude Klant B.V.'); await page.waitForTimeout(300);
  await page.screenshot({ path: `${uit}/${pre}-administratie-verwijderen.png` });
  await page.click('button:has-text("Definitief verwijderen")'); await page.waitForTimeout(1500);
  if (await page.locator('table.administratielijst tbody tr', { hasText: 'Oude Klant B.V.' }).count() > 0) log.push('administratie niet verwijderd');

  // Met ALLE=1: van elke pagina een schermafbeelding (alle-<naam>.png), ook de pagina's achter een regel.
  if (process.env.ALLE) {
    const paginas = [['start', '/'], ['administratie', `/a/${id}`], ['balans', `/a/${id}/balans`], ['nieuwe-administratie', '/administraties/nieuw'],
      ['bank', `/a/${id}/bank`], ['bank-openstaand', `/a/${id}/bank/openstaand`], ['inkoop', `/a/${id}/inkoop`], ['inkoopboek', `/a/${id}/inkoopboek`],
      ['verkoop', `/a/${id}/verkoop`], ['verkoopboek', `/a/${id}/verkoopboek`], ['verkoop-nieuw', `/a/${id}/verkoop/nieuw`], ['terugkerend', `/a/${id}/verkoop/terugkerend`],
      ['memoriaal', `/a/${id}/memoriaal`], ['journaal', `/a/${id}/journaal`], ['grootboek', `/a/${id}/grootboek?rekening=1100&van=2026-01-01&tot=2026-12-31`],
      ['proefbalans', `/a/${id}/proefbalans`], ['kolommenbalans', `/a/${id}/kolommenbalans`], ['aansluitingen', `/a/${id}/aansluitingen`],
      ['crediteuren', `/a/${id}/crediteuren`], ['debiteuren', `/a/${id}/debiteuren`], ['relaties', `/a/${id}/relaties`], ['regels', `/a/${id}/regels`],
      ['rekeningschema', `/a/${id}/rekeningschema`], ['instellingen', `/a/${id}/instellingen`], ['instellingen-verwerken', `/a/${id}/instellingen/verwerken`], ['factuurlayout', `/a/${id}/factuurlayout`],
      ['beheer-gebruikers', '/beheer/gebruikers'], ['beheer-instellingen', '/beheer/instellingen'], ['beheer-btw', '/beheer/btw'], ['beheer-wijzigingslog', '/beheer/wijzigingslog'],
      ['account-beveiliging', '/account/beveiliging'], ['facturen', `/a/${id}/facturen`], ['btw', `/a/${id}/btw`], ['vpb', `/a/${id}/vpb`],
      ['activa', `/a/${id}/activa`], ['perioden', `/a/${id}/perioden`], ['beginbalans', `/a/${id}/beginbalans`]];
    for (const [naam, pad] of paginas) {
      await page.goto(basis + pad); await page.waitForTimeout(1800);
      await page.screenshot({ path: `${uit}/alle-${naam}.png` });
    }
    // De pagina's achter een regel: een relatie, een boeking, een verkoopfactuur, een inkoopfactuur.
    for (const [naam, lijst, regel] of [['relatie', 'relaties', 'table tbody tr'], ['boeking', 'journaal', 'table tbody tr'],
      ['verkoopfactuur', 'verkoop', 'table tbody tr'], ['inkoopfactuur', 'inkoopboek', 'table tbody tr']]) {
      await page.goto(`${basis}/a/${id}/${lijst}`); await page.waitForTimeout(1500);
      if (await page.locator(regel).count() > 0) {
        await page.locator(regel).first().click(); await page.waitForTimeout(2000);
        await page.screenshot({ path: `${uit}/alle-${naam}.png` });
      }
    }
  }

  console.log('administratie', id, log.length ? 'fouten in de browser: ' + log.join(' | ') : 'geen fouten in de browser');
  await browser.close();
})();
