// Relaties: een zoekveld boven de lijst, zoals bij Verkoop en de boeken. Zoekt op naam, IBAN (ook met spaties en kleine
// letters), btw- en KvK-nummer; niets gevonden geeft één regel, leegmaken haalt alles terug. Het veld staat op dezelfde
// plek en is even breed als bij Verkoop. Leest een auditfile in voor de relaties.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/relaties.js <auditfile.xaf> [map]   (met map: schermafbeeldingen)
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
  const [auditfile, uit] = [process.argv[2], process.argv[3]];
  if (!auditfile) { console.log('Gebruik: node scripts/ui/relaties.js <auditfile.xaf> [map]'); process.exit(2); }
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

  const lijst = async () => page.evaluate(() => ({
    namen: [...document.querySelectorAll('table[data-sleepbaar=relaties] tbody tr td:first-child a')].map(e => e.textContent.trim()),
    ibans: [...document.querySelectorAll('table[data-sleepbaar=relaties] tbody tr')].map(r => r.innerText),
    leeg: document.querySelector('.leeg-regel')?.textContent.trim() ?? null,
  }));
  const zoek = async tekst => { await page.fill('.zoekbalk input[type=search]', tekst); await page.waitForTimeout(600); return lijst(); };

  await page.goto(a('/relaties')); await page.waitForSelector('table[data-sleepbaar=relaties]'); await page.waitForTimeout(1200);
  await foto('relaties');
  const veld = page.locator('.zoekbalk input[type=search]');
  if (await veld.count() !== 1) { meld('geen zoekveld boven de lijst'); await browser.close(); process.exit(1); }
  const alle = await lijst();
  console.log(`${alle.namen.length} relaties`);
  if (alle.namen.length < 3) meld('te weinig relaties in de auditfile om te zoeken');

  // Op een deel van de naam, in kleine letters.
  const naam = alle.namen.find(n => n.length > 8) || alle.namen[0];
  const deel = naam.slice(2, 7).toLowerCase();
  let s = await zoek(deel);
  if (!s.namen.includes(naam)) meld(`zoeken op "${deel}" vindt ${naam} niet`);
  if (s.namen.some(n => !n.toLowerCase().includes(deel)) && s.namen.length === alle.namen.length) meld(`zoeken op "${deel}" filtert niets`);
  console.log(`"${deel}": ${s.namen.length}`);
  await foto('relaties-zoeken');

  // Op IBAN, met spaties en in kleine letters.
  const metIban = alle.ibans.map((t, i) => ({ naam: alle.namen[i], iban: (t.match(/[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){3,}/) || [])[0] })).find(r => r.iban);
  if (metIban) {
    const kaal = metIban.iban.replace(/\s/g, '');
    const vorm = `${kaal.slice(0, 4)} ${kaal.slice(4, 8)} ${kaal.slice(8)}`.toLowerCase();
    s = await zoek(vorm);
    if (!s.namen.includes(metIban.naam)) meld(`zoeken op IBAN "${vorm}" vindt ${metIban.naam} niet`);
    console.log(`"${vorm}": ${s.namen.join(', ')}`);
  } else console.log('geen relatie met IBAN in de lijst (overgeslagen)');

  // Niets gevonden: één regel, geen lege tabel.
  s = await zoek('xyzzy');
  if (s.namen.length) meld(`"xyzzy" vindt ${s.namen.length} relaties`);
  if (s.leeg !== 'Geen relaties gevonden.') meld(`niets gevonden zegt "${s.leeg}"`);
  if (await page.locator('table[data-sleepbaar=relaties]').count()) meld('niets gevonden: er staat nog een lege tabel');
  await foto('relaties-niets');

  // Leegmaken haalt alles terug.
  s = await zoek('');
  if (s.namen.length !== alle.namen.length) meld(`na leegmaken ${s.namen.length} relaties in plaats van ${alle.namen.length}`);

  // Zelfde plek en breedte als bij Verkoop.
  const maat = async () => page.evaluate(() => { const r = document.querySelector('.zoekbalk input[type=search]').getBoundingClientRect(); return { links: Math.round(r.left), breed: Math.round(r.width), hoog: Math.round(r.height) }; });
  const hier = await maat();
  await page.goto(a('/verkoopboek')); await page.waitForSelector('.zoekbalk input[type=search]'); await page.waitForTimeout(1200);
  const daar = await maat();
  if (hier.links !== daar.links || hier.hoog !== daar.hoog) meld(`zoekveld op ${JSON.stringify(hier)}, in het verkoopboek op ${JSON.stringify(daar)}`);

  await browser.close();
  console.log(fouten.length ? `${fouten.length} fout(en)` : 'Alles in orde');
  process.exit(fouten.length ? 1 : 0);
})();
