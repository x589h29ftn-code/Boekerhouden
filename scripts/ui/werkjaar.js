// Het werkjaar: elke pagina met een jaar- of periodekeuze opent zonder jaar in de link op het jaar met de laatste
// boekingen (dit jaar als daar al iets in staat, anders het laatste eerdere jaar met boekingen). Leest een auditfile in
// (bijv. alleen 2025), bezoekt de pagina's zonder ?jaar= of ?van= en kijkt welk jaar de keuze toont; een gekozen jaar
// in de link (?jaar=) blijft staan. Met een map: Balans en Perioden als schermafbeelding (voor: dit jaar gekozen, zoals
// ze eerst openden; na: zoals ze nu openen).
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/werkjaar.js <auditfile.xaf> [map]
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');

function totp(sleutel) {
  const a = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = '';
  for (const c of sleutel.replace(/\s/g, '').toUpperCase()) bits += a.indexOf(c).toString(2).padStart(5, '0');
  const b = []; for (let i = 0; i + 8 <= bits.length; i += 8) b.push(parseInt(bits.slice(i, i + 8), 2));
  const t = Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const h = crypto.createHmac('sha1', Buffer.from(b)).update(t).digest(); const o = h[h.length - 1] & 0xf;
  return (((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000).toString().padStart(6, '0');
}

(async () => {
  const [auditfile, uit] = [process.argv[2], process.argv[3]];
  if (!auditfile) { console.log('Gebruik: node scripts/ui/werkjaar.js <auditfile.xaf> [map]'); process.exit(2); }
  const basis = 'http://localhost:5090'; const fouten = [];
  const meld = t => { fouten.push(t); console.log('FOUT:', t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: uit ? 2 : 1 });
  const foto = async naam => { if (uit) await page.screenshot({ path: `${uit}/${naam}.png` }); };
  page.on('pageerror', e => meld(e.message));
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")'); await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/administraties/nieuw'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.setInputFiles('#auditfile', auditfile);
  await page.waitForURL(/\/a\/[0-9a-f-]{36}/, { timeout: 120000 });
  const id = page.url().split('/a/')[1].split(/[/?#]/)[0];
  const a = p => `${basis}/a/${id}${p}`;

  // Het werkjaar volgens de auditfile: het laatste jaar met boekingen, niet later dan dit jaar (anders dit jaar).
  const ditJaar = new Date().getFullYear();
  const geboekt = [...new Set([...fs.readFileSync(auditfile, 'utf8').matchAll(/<trDt>(\d{4})/g)].map(m => +m[1]))].sort();
  const verwacht = Math.max(...geboekt.filter(j => j <= ditJaar), 0) || ditJaar;
  console.log(`dit jaar ${ditJaar}; geboekt in ${geboekt.join(', ')}; verwacht ${verwacht}`);
  if (verwacht === ditJaar) console.log(`let op: de auditfile heeft boekingen in ${ditJaar}; met alleen eerdere jaren zegt deze controle meer`);

  // Welk jaar de pagina toont: de jaarkeuze, anders het jaar van de periode (van).
  const getoond = async () => page.evaluate(() => {
    const keuze = document.querySelector('.administratie-inhoud select[aria-label=Boekjaar]');
    if (keuze) return { soort: 'jaar', jaar: +keuze.value };
    const van = document.querySelector('.periodekeuze input[aria-label=Van]');
    if (van) return { soort: 'periode', jaar: +van.value.slice(-4) };
    return null;
  });

  const paginas = ['/balans', '/perioden', '/proefbalans', '/kolommenbalans', '/grootboek', '/journaal', '/dagboeken', '/btw', '/btw/rondrekening', '/vpb', '/activa', '/kostenplaatsen'];
  for (const p of paginas) {
    await page.goto(a(p)); await page.waitForTimeout(1500);
    const stand = await getoond();
    if (!stand) { console.log(`${p}: geen jaar- of periodekeuze (overgeslagen)`); continue; }
    console.log(`${p}: ${stand.soort} ${stand.jaar}`);
    if (stand.jaar !== verwacht) meld(`${p}: opent op ${stand.jaar} in plaats van ${verwacht}, het jaar met de laatste boekingen`);
  }

  // Een gekozen jaar in de link blijft staan.
  for (const p of ['/btw', '/vpb', '/grootboek']) {
    await page.goto(a(`${p}?jaar=${ditJaar}`)); await page.waitForTimeout(1500);
    const stand = await getoond();
    if (!stand || stand.jaar !== ditJaar) meld(`${p}?jaar=${ditJaar}: toont ${stand && stand.jaar} in plaats van het gekozen jaar`);
  }

  if (uit) {
    for (const p of ['balans', 'perioden']) {
      await page.goto(a(`/${p}`)); await page.waitForTimeout(1500); await foto(`${p}-na`);
      await page.selectOption('.administratie-inhoud select[aria-label=Boekjaar]', String(ditJaar)); await page.waitForTimeout(1500); await foto(`${p}-voor`);
    }
  }

  await browser.close();
  console.log(fouten.length ? `${fouten.length} fout(en)` : 'Alles in orde');
  process.exit(fouten.length ? 1 : 0);
})();
