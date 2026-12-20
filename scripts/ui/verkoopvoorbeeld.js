// Het voorbeeld bij een nieuwe verkoopfactuur: op een breed scherm naast het hele formulier, op een laptop of het venster
// van de Windows-app (1281-1760) naast tekst en knoppen direct onder de regels (in het eerste scherm), smaller eronder.
// De regels houden altijd hun breedte en er valt niets buiten het venster.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/verkoopvoorbeeld.js [map]   (met map: een PNG per breedte)
const { chromium } = require('playwright');
const crypto = require('crypto');

function totp(sleutel) {
  const a = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = '';
  for (const c of sleutel.replace(/\s/g, '').toUpperCase()) bits += a.indexOf(c).toString(2).padStart(5, '0');
  const b = []; for (let i = 0; i + 8 <= bits.length; i += 8) b.push(parseInt(bits.slice(i, i + 8), 2));
  const t = Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const h = crypto.createHmac('sha1', Buffer.from(b)).update(t).digest(); const o = h[h.length - 1] & 0xf;
  return (((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000).toString().padStart(6, '0');
}

(async () => {
  const uit = process.argv[2]; const basis = 'http://localhost:5090'; const fouten = [];
  const meld = t => { fouten.push(t); console.log('FOUT:', t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 900 } });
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
  await page.goto(`${basis}/a/${id}/verkoop/nieuw`); await page.waitForSelector('#klant'); await page.waitForTimeout(1200);
  await page.click('button:has-text("Nieuwe klant")'); await page.fill('#kn', 'J. de Vries Installatie'); await page.fill('#ks', 'Laan 2');
  await page.fill('#kp', '5678 CD'); await page.fill('#kpl', 'Elders'); await page.click('.nieuwe-klant button:has-text("Toevoegen")'); await page.waitForTimeout(1000);
  await page.locator('input[aria-label=Omschrijving]').first().fill('Advies en ontwerp'); await page.locator('input[aria-label=Aantal]').first().fill('12');
  await page.locator('input[aria-label=Eenheid]').first().fill('uur'); await page.locator('input[aria-label="Prijs per eenheid exclusief btw"]').first().fill('85');
  await page.waitForTimeout(800);

  for (const [breedte, hoogte] of [[1920, 1000], [1600, 900], [1440, 900], [1366, 768], [1281, 800], [1200, 800]]) {
    await page.setViewportSize({ width: breedte, height: hoogte }); await page.waitForTimeout(600);
    const m = await page.evaluate(() => {
      const vak = s => { const e = document.querySelector(s); if (!e) return null; const r = e.getBoundingClientRect(); return { l: r.left, r: r.right, t: r.top + scrollY, b: r.bottom + scrollY, w: r.width }; };
      return { kop: vak('.verkoop-kop'), regels: vak('.verkoopregels'), onder: vak('.verkoop-onder'), tekst: vak('#tekst'), knop: vak('.verkoop-onder .btn-primary'),
        voorbeeld: vak('.verkoop-voorbeeld'), oms: vak('.verkoopregels input[aria-label=Omschrijving]'),
        breed: document.documentElement.scrollWidth > document.documentElement.clientWidth };
    });
    const tag = `${breedte}x${hoogte}`;
    if (!m.voorbeeld) { meld(`${tag}: geen voorbeeld`); continue; }
    if (m.breed) meld(`${tag}: de pagina scrolt opzij`);
    if (m.voorbeeld.r > breedte) meld(`${tag}: voorbeeld valt rechts buiten het venster`);
    if (breedte > 1760) {
      if (m.voorbeeld.l < m.kop.r) meld(`${tag}: voorbeeld niet naast het formulier`);
      if (m.voorbeeld.t > m.kop.t + 20) meld(`${tag}: voorbeeld niet bovenaan (${Math.round(m.voorbeeld.t)} tegen ${Math.round(m.kop.t)})`);
      if (m.tekst.t - m.regels.b > 140) meld(`${tag}: gat tussen de regels en de tekst (${Math.round(m.tekst.t - m.regels.b)})`);
    } else if (breedte > 1280) {
      if (m.voorbeeld.t < m.regels.b) meld(`${tag}: voorbeeld over de regels heen`);
      if (m.voorbeeld.l < m.onder.r) meld(`${tag}: voorbeeld niet naast tekst en knoppen`);
      if (m.voorbeeld.t > hoogte - 200) meld(`${tag}: voorbeeld niet in het eerste scherm (begint op ${Math.round(m.voorbeeld.t)})`);
      if (m.kop.w < m.onder.w + m.voorbeeld.w) meld(`${tag}: de regels niet over de hele breedte`);
    } else {
      if (m.voorbeeld.t < m.knop.b) meld(`${tag}: voorbeeld niet onder de knoppen`);
    }
    // Op een laptop en groter; nog smaller heeft de regel al de hele breedte en wordt de omschrijving vanzelf krap.
    if (breedte >= 1366 && m.oms.w < 180) meld(`${tag}: omschrijving te smal (${Math.round(m.oms.w)})`);
    console.log(tag, `voorbeeld ${Math.round(m.voorbeeld.l)},${Math.round(m.voorbeeld.t)}`, `omschrijving ${Math.round(m.oms.w)}`);
    if (uit) await page.screenshot({ path: `${uit}/verkoopvoorbeeld-${breedte}.png` });
  }
  await browser.close();
  console.log(fouten.length ? `${fouten.length} fout(en).` : 'Alles in orde.');
  process.exit(fouten.length ? 1 : 0);
})();
