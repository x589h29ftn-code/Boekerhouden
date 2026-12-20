// Het dashboard rustig: de tegels in een rij even hoog (op vier, twee en één kolom), de titel als link in plaats van een
// losse pijl, bij elke grafiek dezelfde schakelaar Grafiek/Tabel (de legenda weg bij de tabel) en de liquiditeit als lijn
// met een duidelijke nullijn, licht en donker.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/dashboard.js [map]   (met map: schermafbeeldingen)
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
  const uit = process.argv[2]; const basis = 'http://localhost:5090'; const fouten = [];
  const meld = t => { fouten.push(t); console.log('FOUT:', t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: uit ? 2 : 1 });
  const foto = async (naam, opties = {}) => { if (uit) await page.screenshot({ path: `${uit}/${naam}.png`, ...opties }); };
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
  await page.waitForSelector('#ibans'); await page.waitForTimeout(800);
  await page.fill('#ibans', 'NL20INGB0001234567'); await page.click('button:has-text("Opslaan")'); await page.waitForTimeout(1000);
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.setInputFiles('#afschriften', path.join(__dirname, '../../tests/Fictief/administratie/ing-2026-03.mt940'));
  await page.waitForSelector('tr[data-toetsrij]', { timeout: 20000 }); await page.waitForTimeout(1500);

  const dashboard = async () => { await page.goto(`${basis}/a/${id}`); await page.waitForSelector('.dashboard .widget'); await page.waitForTimeout(1200); };

  // Tegels die in dezelfde rij beginnen en even veel rijen hoog zijn, zijn even hoog; geen tegel loopt over de volgende.
  const rijen = async wat => {
    const stand = await page.evaluate(() => [...document.querySelectorAll('.dashboard > .widget')].map(w => {
      const r = w.getBoundingClientRect();
      return { naam: w.dataset.widget, boven: Math.round(r.top), onder: Math.round(r.bottom), hoog: w.classList.contains('h2'), breder: w.scrollWidth > w.clientWidth + 1 };
    }));
    for (const a of stand) {
      for (const b of stand) {
        if (a.naam < b.naam && a.boven === b.boven && a.hoog === b.hoog && Math.abs(a.onder - b.onder) > 1) meld(`${wat}: ${a.naam} en ${b.naam} in één rij, maar niet even hoog (${a.onder - a.boven} en ${b.onder - b.boven})`);
      }
      if (a.breder) meld(`${wat}: ${a.naam} is breder dan de tegel`);
    }
    return stand;
  };
  for (const [breedte, hoogte] of [[1600, 1000], [1366, 768], [1100, 900], [520, 900]]) {
    await page.setViewportSize({ width: breedte, height: hoogte }); await dashboard();
    const stand = await rijen(`${breedte} breed`);
    if (stand.length < 6) meld(`${breedte} breed: maar ${stand.length} widgets`);
    if (breedte >= 1200) {
      // De grafieken twee rijen hoog: een kerngetal in dezelfde rij rekt niet uit tot de hoogte van de grafiek.
      const grafiek = stand.find(w => w.naam === 'maandgrafiek');
      if (!grafiek?.hoog) meld(`${breedte} breed: de omzetgrafiek is niet twee rijen hoog`);
      for (const w of stand.filter(w => !w.hoog && w.boven === grafiek?.boven)) {
        if (w.onder - w.boven > (grafiek.onder - grafiek.boven) * .7) meld(`${breedte} breed: ${w.naam} rekt uit tot de omzetgrafiek (${w.onder - w.boven} van ${grafiek.onder - grafiek.boven})`);
      }
      if (!stand.some(w => !w.hoog && w.boven === grafiek?.boven)) meld(`${breedte} breed: geen kerngetal naast de omzetgrafiek`);
    }
    await foto(`dashboard-${breedte}`, { fullPage: true });
  }
  await page.setViewportSize({ width: 1600, height: 1000 }); await dashboard();

  // De titel is de link; geen losse pijl. Het pijltje achter de titel pas bij aanwijzen.
  if (await page.locator('.widgetlink').count()) meld('er staat nog een losse pijl (widgetlink)');
  const titel = page.locator('[data-widget="maandgrafiek"] a.widgettitel');
  if (await titel.count() !== 1) meld('de titel van de omzetgrafiek is geen link');
  else {
    const zicht = () => titel.locator('.icoon').evaluate(e => getComputedStyle(e).opacity);
    await page.mouse.move(5, 5); await page.waitForTimeout(400);
    if (await zicht() !== '0') meld('het pijltje achter de titel staat er al zonder aanwijzen');
    await page.locator('[data-widget="maandgrafiek"]').hover({ position: { x: 20, y: 120 } }); await page.waitForTimeout(400);
    if (await zicht() !== '1') meld('het pijltje achter de titel komt niet bij aanwijzen');
    const maat = await titel.locator('.icoon').evaluate(e => e.getBoundingClientRect().height);
    if (maat > 14) meld(`het pijltje achter de titel is ${maat}px hoog`);
    await foto('dashboard-titel');
    await titel.click(); await page.waitForURL(/\/kolommenbalans/); await dashboard();
  }

  // Bij elke grafiek dezelfde schakelaar; bij de tabel geen legenda.
  for (const widget of ['maandgrafiek', 'liquiditeit']) {
    const w = page.locator(`[data-widget="${widget}"]`);
    const wissel = w.locator('.weergavewissel');
    if (await wissel.count() !== 1) { meld(`${widget}: geen schakelaar Grafiek/Tabel`); continue; }
    const gedrukt = async () => wissel.locator('button[aria-pressed="true"]').getAttribute('aria-label');
    if (await gedrukt() !== 'Grafiek' || await w.locator('svg[role=img]').count() !== 1) meld(`${widget}: begint niet als grafiek`);
    await wissel.locator('button[aria-label="Tabel"]').click(); await page.waitForTimeout(400);
    if (await gedrukt() !== 'Tabel' || await w.locator('table.grafiektabel').count() !== 1 || await w.locator('svg[role=img]').count()) meld(`${widget}: Tabel toont geen tabel`);
    if (await w.locator('.legenda').count()) meld(`${widget}: de legenda staat er ook bij de tabel`);
    await foto(`dashboard-${widget}-tabel`);
    await wissel.locator('button[aria-label="Grafiek"]').click(); await page.waitForTimeout(400);
    if (await gedrukt() !== 'Grafiek' || await w.locator('svg[role=img]').count() !== 1) meld(`${widget}: Grafiek toont de grafiek niet terug`);
  }
  const knoppen = await page.$$eval('.weergavewissel', ws => ws.map(w => `${w.getBoundingClientRect().width}x${w.getBoundingClientRect().height}`));
  if (new Set(knoppen).size !== 1) meld(`de schakelaars zijn niet even groot: ${knoppen.join(', ')}`);

  // De liquiditeit: een lijn zonder vlak eronder, de nullijn duidelijker dan de rest van het raster; licht en donker.
  const lijnen = async wat => {
    const stand = await page.evaluate(() => {
      const g = document.querySelector('[data-widget="liquiditeit"]');
      const kleur = e => e && `${getComputedStyle(e).stroke}/${getComputedStyle(e).strokeOpacity}`;
      return {
        vlak: g.querySelectorAll('path.vlak').length, lijn: g.querySelectorAll('polyline.lijn').length,
        nul: kleur(g.querySelector('line.raster.nul')), raster: kleur(g.querySelector('line.raster:not(.nul)')),
        punt: getComputedStyle(g.querySelector('circle.punt')).stroke, achter: getComputedStyle(g).backgroundColor,
      };
    });
    if (stand.vlak) meld(`${wat}: de liquiditeit heeft nog een vlak onder de lijn`);
    if (stand.lijn !== 1) meld(`${wat}: de liquiditeit heeft geen lijn`);
    if (!stand.nul || stand.nul === stand.raster) meld(`${wat}: de nullijn is niet anders dan het raster (${stand.nul}, ${stand.raster})`);
    if (stand.punt !== stand.achter) meld(`${wat}: de rand van de punten (${stand.punt}) is niet de kleur van de widget (${stand.achter})`);
    return stand;
  };
  const licht = await lijnen('licht');
  await page.evaluate(() => localStorage.setItem('thema', 'donker')); await dashboard();
  const donker = await lijnen('donker');
  if (donker.raster === licht.raster) meld(`donker: het raster heeft de lichte kleur (${donker.raster})`);
  await foto('dashboard-donker');
  await page.evaluate(() => localStorage.setItem('thema', 'licht'));

  // Aanpassen: de grafiek kan één rij hoog, en dat blijft bewaard.
  await dashboard();
  await page.click('button:has-text("Aanpassen")'); await page.waitForTimeout(500);
  if (await page.locator('[data-widget="maandgrafiek"] select.widgetgrootte').inputValue() !== '2x2') meld('aanpassen: de omzetgrafiek staat niet op Groot');
  await page.locator('[data-widget="maandgrafiek"] select.widgetgrootte').selectOption('2x1'); await page.waitForTimeout(400);
  await page.click('button:has-text("Klaar")'); await page.waitForTimeout(800);
  await dashboard();
  if (await page.locator('[data-widget="maandgrafiek"].h1').count() !== 1) meld('aanpassen: één rij hoog is niet bewaard');
  await rijen('grafiek één rij');
  await foto('dashboard-grafiek-een-rij', { fullPage: true });

  console.log(fouten.length ? `${fouten.length} fouten` : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
