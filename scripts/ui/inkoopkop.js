// Inkoop › Te verwerken heeft dezelfde kop als Verkoop: de regel "n te verwerken · m facturen in <periode>" en een
// periodekeuze. Standaard staat Alle jaren aan (een factuur in de werkvoorraad mag niet buiten beeld vallen); uit geeft
// de periode, die in de link blijft (ook na opnieuw laden), en weer aan haalt alles terug. De tabbladen staan op Te
// verwerken en Geboekt op dezelfde plek. Leest drie e-facturen in (december 2025, april en november 2026).
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/inkoopkop.js [map]   (met map: schermafbeeldingen)
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');
const os = require('os');
const path = require('path');

function totp(sleutel) {
  const a = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = '';
  for (const c of sleutel.replace(/\s/g, '').toUpperCase()) bits += a.indexOf(c).toString(2).padStart(5, '0');
  const b = []; for (let i = 0; i + 8 <= bits.length; i += 8) b.push(parseInt(bits.slice(i, i + 8), 2));
  const t = Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const h = crypto.createHmac('sha1', Buffer.from(b)).update(t).digest(); const o = h[h.length - 1] & 0xf;
  return (((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000).toString().padStart(6, '0');
}

// Drie kopieën van de verzonnen e-factuur met een ander nummer en een andere datum.
function facturen() {
  const map = fs.mkdtempSync(path.join(os.tmpdir(), 'inkoopkop-'));
  const bron = fs.readFileSync(path.join(__dirname, '../../tests/Fictief/administratie/belnet-2026-0411.xml'), 'utf8');
  return [['BN-2025-1215', '2025-12-15'], ['BN-2026-0411', '2026-04-01'], ['BN-2026-1102', '2026-11-02']].map(([nummer, datum]) => {
    const bestand = path.join(map, `${nummer}.xml`);
    fs.writeFileSync(bestand, bron.replace('<cbc:ID>BN-2026-0411</cbc:ID>', `<cbc:ID>${nummer}</cbc:ID>`)
      .replace('<cbc:IssueDate>2026-04-01</cbc:IssueDate>', `<cbc:IssueDate>${datum}</cbc:IssueDate>`)
      .replace('<cbc:DueDate>2026-04-15</cbc:DueDate>', `<cbc:DueDate>${datum}</cbc:DueDate>`));
    return bestand;
  });
}

(async () => {
  const uit = process.argv[2]; const basis = 'http://localhost:5090'; const fouten = [];
  const meld = t => { fouten.push(t); console.log('FOUT:', t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 900 }, deviceScaleFactor: uit ? 2 : 1 });
  const foto = async naam => { if (uit) await page.screenshot({ path: `${uit}/${naam}.png` }); };
  page.on('pageerror', e => meld(e.message));
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")'); await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Voorbeeld Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); const id = page.url().split('/a/')[1].split('/')[0];
  const a = p => `${basis}/a/${id}${p}`;

  // De lege werkvoorraad, dan drie facturen inlezen.
  const stand = async () => page.evaluate(() => {
    const kop = document.querySelector('.kopkenmerken');
    const alle = document.querySelector('#alle-jaren');
    const van = document.querySelector('.periodekeuze input[aria-label=Van]');
    const tabs = document.querySelector('.paginatabs');
    return {
      regel: kop ? kop.innerText.replace(/\s+/g, ' ').trim() : null, alle: alle ? alle.checked : null, van: van ? van.value : null,
      rijen: document.querySelectorAll('table[data-sleepbaar=inkoop-werkvoorraad] tbody tr').length,
      tabs: tabs ? Math.round(tabs.getBoundingClientRect().top) : null, adres: location.search,
    };
  });
  await page.goto(a('/inkoop')); await page.waitForSelector('#bestanden', { state: 'attached' }); await page.waitForTimeout(1200);
  let s = await stand();
  console.log('leeg:', s.regel);
  if (!/^0 te verwerken · 0 facturen in alle jaren$/.test(s.regel || '')) meld(`leeg: de regel onder de titel is "${s.regel}"`);
  await foto('inkoop-leeg');
  await page.setInputFiles('#bestanden', facturen());
  await page.waitForFunction(() => document.querySelectorAll('table[data-sleepbaar=inkoop-werkvoorraad] tbody tr').length === 3, null, { timeout: 60000 });
  await page.goto(a('/inkoop')); await page.waitForSelector('table[data-sleepbaar=inkoop-werkvoorraad]'); await page.waitForTimeout(1200);

  // Standaard alle jaren: alle drie zichtbaar, geen periode.
  s = await stand();
  console.log('alle jaren:', s.regel);
  if (s.alle !== true) meld('Alle jaren staat niet standaard aan');
  if (s.van !== null) meld('met Alle jaren staat er toch een periode');
  if (s.rijen !== 3) meld(`alle jaren: ${s.rijen} facturen in plaats van 3`);
  if (!/^3 te verwerken · 0 facturen in alle jaren · oudste ingelezen /.test(s.regel || '')) meld(`alle jaren: de regel is "${s.regel}"`);
  await foto('inkoop-alle-jaren');
  const tabsTeVerwerken = s.tabs;

  // Alle jaren uit: de periode (het jaar van de laatste geboekte factuur, of dit jaar), de facturen daarin.
  const ditJaar = new Date().getFullYear();
  await page.click('label[for=alle-jaren]'); await page.waitForSelector('.periodekeuze'); await page.waitForTimeout(800);
  s = await stand();
  console.log('periode:', s.regel, s.adres);
  if (s.van !== `01-01-${ditJaar}`) meld(`periode: begint op ${s.van} in plaats van 01-01-${ditJaar}`);
  if (s.rijen !== 2) meld(`periode ${ditJaar}: ${s.rijen} facturen in plaats van 2`);
  if (!new RegExp(`^2 te verwerken · 0 facturen in ${ditJaar} · `).test(s.regel || '')) meld(`periode: de regel is "${s.regel}"`);
  if (!/van=/.test(s.adres)) meld('periode: de periode staat niet in de link');
  await foto('inkoop-periode');

  // Vorige periode, en opnieuw laden houdt de periode vast.
  await page.click('button[aria-label="Vorige periode"]'); await page.waitForTimeout(1000);
  s = await stand();
  if (s.rijen !== 1 || !/ in 2025 /.test(` ${s.regel} `)) meld(`vorige periode: ${s.rijen} facturen, regel "${s.regel}"`);
  await page.reload(); await page.waitForSelector('.periodekeuze'); await page.waitForTimeout(1200);
  s = await stand();
  if (s.alle !== false || s.rijen !== 1 || s.van !== '01-01-2025') meld(`na opnieuw laden: alle jaren ${s.alle}, ${s.rijen} facturen, van ${s.van}`);

  // Een periode zonder facturen: een lege staat die het zegt.
  await page.click('button[aria-label="Vorige periode"]'); await page.waitForTimeout(1000);
  if (!(await page.locator('text=Geen documenten te verwerken in deze periode').count())) meld('lege periode: geen lege staat voor deze periode');

  // Alle jaren weer aan: alles terug, de link zonder periode.
  await page.click('label[for=alle-jaren]'); await page.waitForTimeout(1000);
  s = await stand();
  if (s.rijen !== 3 || s.van !== null || /van=/.test(s.adres)) meld(`alle jaren weer aan: ${s.rijen} facturen, van ${s.van}, link ${s.adres}`);

  // De tabbladen op dezelfde plek als op Geboekt, en de regel net als bij Verkoop.
  await page.goto(a('/inkoopboek')); await page.waitForSelector('.paginatabs'); await page.waitForTimeout(1200);
  const tabsGeboekt = (await stand()).tabs;
  if (tabsTeVerwerken !== tabsGeboekt) meld(`de tabbladen staan op Te verwerken op ${tabsTeVerwerken}, op Geboekt op ${tabsGeboekt}`);
  await page.goto(a('/verkoop')); await page.waitForSelector('.periodekeuze'); await page.waitForTimeout(1200);
  const verkoop = (await stand()).regel;
  console.log('verkoop:', verkoop);
  if (!/^\d+ te verwerken · \d+ facturen? in /.test(verkoop || '')) meld(`verkoop heeft een andere regel: "${verkoop}"`);
  await foto('verkoop');

  await browser.close();
  console.log(fouten.length ? `${fouten.length} fout(en)` : 'Alles in orde');
  process.exit(fouten.length ? 1 : 0);
})();
