// Paginawissel en beweging nalopen, met alleen verzonnen gegevens. Duurt een halve minuut.
// - Een andere pagina: de zijbalk en de titel zijn geen enkel beeld weg, de titel is meteen de nieuwe, en er is geen
//   overvloeier; het vlak achter het actieve menu-item schuift van de oude naar de nieuwe plek.
// - Menu's: vervagen bij het sluiten, en sluiten bij een klik ernaast en met Escape (focus terug op de knop).
// - Het zoekvenster staat in het midden en vervaagt bij Escape.
// - De zijbalk houdt zijn plek op een laag venster, met het actieve item in beeld.
// - Met "minder beweging" beweegt er niets en werkt alles hetzelfde.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/beweging.js
//      of: node scripts/ui/beweging.js <sessie.json> <administratie>   (op een app die al draait)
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

const basis = 'http://localhost:5090';
const fouten = []; let gecontroleerd = 0;
const klopt = (goed, wat) => { gecontroleerd++; if (!goed) { fouten.push(wat); console.log('  FOUT:', wat); } };

async function begin(browser) {
  const context = await browser.newContext(); const page = await context.newPage();
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Beweging Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); const id = page.url().split('/a/')[1].split('/')[0];
  const sessie = await context.storageState(); await context.close();
  return [sessie, id];
}

// Per beeld: staan de zijbalk en de titel er, en welke animaties lopen er op het actieve menu-item.
const volg = () => {
  window.__beelden = []; window.__klaar = false; const t0 = performance.now();
  const kijk = () => {
    const kader = document.querySelector('.administratie'); const actief = document.querySelector('.zijmenu-link.actief');
    window.__beelden.push({ kader: !!kader && !!document.querySelector('.paginakop h1'), pad: location.pathname.split('/').pop(), titel: document.querySelector('.paginakop h1')?.textContent ?? '',
      schuift: !!actief && document.getAnimations().some(a => a.effect.target === actief && a.effect.pseudoElement === '::before'),
      inhoud: document.getAnimations().some(a => a.effect.target?.matches?.('.administratie-inhoud, .administratie, .paginakop')) });
    if (performance.now() - t0 < 700) requestAnimationFrame(kijk); else window.__klaar = true;
  };
  requestAnimationFrame(kijk);
};

async function paginas(context, id) {
  const page = await context.newPage(); page.on('pageerror', e => fouten.push('scriptfout: ' + e.message));
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForSelector('.zijmenu-link.actief'); await page.waitForTimeout(1200);
  await page.evaluate(() => { window.__vloei = 0; const o = document.startViewTransition?.bind(document); if (o) document.startViewTransition = f => { window.__vloei++; return o(f); }; });
  for (const [pad, titel] of [['verkoop', 'Verkoop'], ['bank', 'Bank'], ['kolommenbalans', 'Kolommenbalans'], ['journaal', 'Journaal'], ['btw', 'Btw-aangifte'], ['inkoop', 'Inkoop']]) {
    await page.evaluate(volg); await page.locator(`.zijmenu a[href$="/${pad}"]`).first().click(); await page.waitForFunction(() => window.__klaar);
    const b = await page.evaluate(() => window.__beelden);
    const weg = b.filter(x => !x.kader).length; klopt(weg === 0, `naar ${pad}: ${weg} beelden zonder zijbalk of titel`);
    klopt(b.at(-1).titel.trim() === titel, `naar ${pad}: de titel is "${b.at(-1).titel.trim()}"`);
    klopt(b.some(x => x.schuift), `naar ${pad}: het vlak achter het actieve item schuift niet`);
    klopt(!b.some(x => x.inhoud), `naar ${pad}: de pagina zelf beweegt`);
  }
  klopt(await page.evaluate(() => window.__vloei) === 0, 'een paginawissel vloeit over');
  // De tabbladen van een pagina: de streep schuift mee.
  await page.locator('.paginatabs .nav-link:has-text("Geboekt")').click();
  const streep = await page.waitForFunction(() => { const a = document.querySelector('.paginatabs .nav-link.active'); return a?.textContent.includes('Geboekt') && document.getAnimations().some(x => x.effect.target === a && x.effect.pseudoElement === '::after'); }, null, { timeout: 3000, polling: 'raf' }).catch(() => null);
  klopt(streep, 'de streep onder het tabblad schuift niet');
  // Beheer heeft een eigen menu met dezelfde regels: ook daar schuift het vlak, zonder scriptfout.
  await page.goto(`${basis}/beheer/gebruikers`); await page.waitForSelector('.beheermenu .zijmenu-link.actief'); await page.waitForTimeout(900);
  await page.evaluate(volg); await page.click('.beheermenu a[href="/beheer/btw"]'); await page.waitForFunction(() => window.__klaar);
  klopt(await page.evaluate(() => window.__beelden.some(x => x.schuift)), 'Beheer: het vlak achter het actieve item schuift niet');
  await page.close();
}

async function menus(context, id, rustig) {
  const soort = rustig ? ' (minder beweging)' : '';
  const page = await context.newPage(); page.on('pageerror', e => fouten.push('scriptfout: ' + e.message));
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForSelector('.splitsknop'); await page.waitForTimeout(1200);
  const knop = page.locator('.splitsknop > button'); const open = () => page.locator('.splitsknop > .menu:not(.gaat-weg)').count();
  const volgWeg = () => page.evaluate(() => { window.__weg = 0; const t0 = performance.now(); const k = () => { if (document.querySelector('.gaat-weg')) window.__weg++; if (performance.now() - t0 < 900) requestAnimationFrame(k); }; k(); });

  await knop.click(); await page.waitForSelector('.splitsknop > .menu'); await page.waitForTimeout(250); await volgWeg();
  await page.locator('.paginakop h1').click(); await page.waitForTimeout(950);
  klopt(await open() === 0, 'klik ernaast: het menu blijft open' + soort);
  const beelden = await page.evaluate(() => window.__weg);
  klopt(rustig ? beelden === 0 : beelden >= 2, `het menu vervaagt ${beelden} beelden` + soort);
  klopt(await page.locator('.gaat-weg').count() === 0, 'een vervaagd menu blijft staan' + soort);
  await knop.click(); await page.waitForSelector('.splitsknop > .menu:not(.gaat-weg)'); await page.keyboard.press('Escape'); await page.waitForTimeout(500);
  klopt(await open() === 0, 'Escape: het menu blijft open' + soort);
  klopt(await knop.evaluate(k => k === document.activeElement), 'Escape: de focus staat niet op de knop' + soort);

  await page.locator('.gebruikersmenu summary').click(); await page.waitForTimeout(250);
  klopt(await page.locator('.gebruikersmenu .menu').isVisible(), 'het gebruikersmenu gaat niet open' + soort);
  await page.locator('.paginakop h1').click(); await page.waitForTimeout(400);
  klopt(!(await page.locator('.gebruikersmenu').evaluate(d => d.open)), 'klik ernaast: het gebruikersmenu blijft open' + soort);

  await page.keyboard.press('Control+k'); await page.waitForSelector('.zoekvenster'); await page.waitForTimeout(400);
  const scheef = await page.locator('.zoekvenster').evaluate(v => { const r = v.getBoundingClientRect(); return Math.abs((r.left + r.right) / 2 - document.documentElement.clientWidth / 2); });
  klopt(scheef < 2, `het zoekvenster staat ${Math.round(scheef)} pixels uit het midden` + soort);
  await page.keyboard.press('Escape'); await page.waitForTimeout(600);
  klopt(await page.locator('.zoekvenster, .zoekvenster-achter').count() === 0, 'het zoekvenster is niet weg na Escape' + soort);

  // Smal en weer breed; ook dan staat het er na het overvloeien.
  await page.locator('[data-zijbalk]').click(); await page.waitForTimeout(400);
  klopt(await page.evaluate(() => document.documentElement.classList.contains('zijbalk-smal')), 'de zijbalk wordt niet smal' + soort);
  await page.locator('[data-zijbalk]').click(); await page.waitForTimeout(400);
  klopt(!(await page.evaluate(() => document.documentElement.classList.contains('zijbalk-smal'))), 'de zijbalk wordt niet weer breed' + soort);
  await page.close();
}

async function laagVenster(context, id) {
  const page = await context.newPage(); await page.setViewportSize({ width: 1280, height: 520 });
  await page.goto(`${basis}/a/${id}/aansluitingen`); await page.waitForSelector('.zijmenu-link.actief'); await page.waitForTimeout(1200);
  const stand = () => page.evaluate(() => { const m = document.querySelector('.zijmenu'), a = m.querySelector('.actief').getBoundingClientRect(), r = m.getBoundingClientRect(); return { inBeeld: a.top >= r.top - 1 && a.bottom <= r.bottom + 1, scroll: Math.round(m.scrollTop) }; });
  const eerst = await stand(); klopt(eerst.inBeeld, 'laag venster: het actieve item is niet in beeld na het openen');
  await page.locator('.zijmenu a[href$="/activa"]').click(); await page.waitForTimeout(700);
  const daarna = await stand(); klopt(daarna.inBeeld && Math.abs(daarna.scroll - eerst.scroll) < 40, `laag venster: de zijbalk springt van ${eerst.scroll} naar ${daarna.scroll}`);
  await page.close();
}

(async () => {
  const browser = await chromium.launch();
  const [sessie, id] = process.argv[3] ? [process.argv[2], process.argv[3]] : await begin(browser);
  const gewoon = await browser.newContext({ viewport: { width: 1440, height: 900 }, storageState: sessie });
  const rustig = await browser.newContext({ viewport: { width: 1440, height: 900 }, storageState: sessie, reducedMotion: 'reduce' });
  await paginas(gewoon, id); // alleen: de beelden tellen vraagt rust
  await Promise.all([menus(gewoon, id, false), menus(rustig, id, true), laagVenster(gewoon, id)]);
  console.log(fouten.length ? `${fouten.length} fouten:\n- ${fouten.join('\n- ')}` : `Alles goed (${gecontroleerd} controles)`);
  await browser.close(); process.exit(fouten.length ? 1 : 0);
})();
