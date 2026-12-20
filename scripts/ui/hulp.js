// De documentatie (/hulp): links een vaste inhoudsopgave die meeloopt en het hoofdstuk aangeeft waar je bent, en een
// zoekveld dat alleen de hoofdstukken met het woord laat staan (en het woord oplicht). Controleert ook een link naar
// een hoofdstuk (/hulp#bank), Escape, niets gevonden, smal en donker.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/hulp.js [map]   (met map: schermafbeeldingen)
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
  const uit = process.argv[2]; const basis = 'http://localhost:5090';
  const fouten = []; const meld = t => { fouten.push(t); console.log('FOUT: ' + t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: uit ? 2 : 1 });
  const foto = async naam => { if (uit) await page.screenshot({ path: `${uit}/${naam}.png` }); };
  page.on('pageerror', e => meld(e.message));
  page.on('console', m => { if (m.type() === 'error' && !/favicon/.test(m.text())) meld('console: ' + m.text()); });
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")'); await page.waitForSelector('text=Je herstelcodes');

  const hulp = async (pad = '/hulp') => { await page.goto(basis + pad); await page.waitForSelector('.hulp h1'); await page.waitForTimeout(1200); };
  const stand = () => page.evaluate(() => {
    const inhoud = document.querySelector('.hulp-inhoud');
    const r = inhoud?.getBoundingClientRect();
    const secties = [...document.querySelectorAll('.hulp section[id]')];
    return {
      inhoud: !!inhoud, binnen: r ? r.top >= 0 && r.top < innerHeight && r.width > 0 : false,
      links: inhoud ? [...inhoud.querySelectorAll('a[href^="#"], a[href*="/hulp#"]')].filter(a => a.checkVisibility()).map(a => a.getAttribute('href').split('#')[1]) : [],
      huidig: inhoud?.querySelector('[aria-current="true"]')?.getAttribute('href')?.split('#')[1] ?? null,
      secties: secties.length, zichtbaar: secties.filter(s => s.checkVisibility()).map(s => s.id),
      niets: [...document.querySelectorAll('.hulp-niets')].some(e => e.checkVisibility()),
      licht: typeof CSS !== 'undefined' && CSS.highlights ? (CSS.highlights.get('hulp-zoek')?.size ?? 0) : -1,
      schuif: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    };
  });

  // Breed: de inhoudsopgave links naast de tekst, met elk hoofdstuk.
  await hulp();
  let s = await stand();
  if (!s.inhoud) meld('geen inhoudsopgave (.hulp-inhoud)');
  if (s.secties < 20) meld(`maar ${s.secties} hoofdstukken als sectie`);
  if (s.links.length !== s.secties) meld(`inhoudsopgave heeft ${s.links.length} links voor ${s.secties} hoofdstukken`);
  if (s.huidig !== 'administraties') meld(`bovenaan is het huidige hoofdstuk ${s.huidig}`);
  await foto('hulp');

  // Scrollen: de inhoudsopgave blijft staan en loopt mee.
  await page.evaluate(() => document.getElementById('kolommenbalans')?.scrollIntoView({ behavior: 'instant' })); await page.waitForTimeout(600);
  s = await stand();
  if (!s.binnen) meld('na scrollen staat de inhoudsopgave niet meer in beeld');
  if (s.huidig !== 'kolommenbalans') meld(`na scrollen naar de kolommenbalans is het huidige hoofdstuk ${s.huidig}`);
  await foto('hulp-gescrold');

  // Een link naar een hoofdstuk (het vraagteken op een pagina).
  await hulp('/hulp#bank');
  s = await stand();
  if (s.huidig !== 'bank') meld(`via /hulp#bank is het huidige hoofdstuk ${s.huidig}`);

  // Zoeken: alleen de hoofdstukken met het woord, in de tekst en in de inhoudsopgave, het woord licht op.
  await hulp();
  const zoek = page.locator('.hulp-zoek input');
  if (await zoek.count() !== 1) meld('geen zoekveld (.hulp-zoek input)');
  else {
    await zoek.fill('afschrift'); await page.waitForTimeout(400);
    s = await stand();
    if (!s.zichtbaar.includes('bank') || s.zichtbaar.length >= s.secties || s.zichtbaar.length < 2) meld(`zoeken op afschrift: ${s.zichtbaar.join(', ')}`);
    if (JSON.stringify(s.links) !== JSON.stringify(s.zichtbaar)) meld(`inhoudsopgave bij zoeken: ${s.links.join(', ')} tegen ${s.zichtbaar.join(', ')}`);
    if (s.licht === 0) meld('het gezochte woord licht niet op');
    const tekst = await page.evaluate(() => [...document.querySelectorAll('.hulp section[id]')].filter(x => x.checkVisibility()).every(x => x.textContent.toLowerCase().includes('afschrift')));
    if (!tekst) meld('een getoond hoofdstuk heeft het woord niet');
    await foto('hulp-zoeken');
    // Klikken in de inhoudsopgave gaat naar dat hoofdstuk, het zoeken blijft.
    await page.click('.hulp-inhoud a[href$="#bank"]'); await page.waitForTimeout(1500);
    if (await zoek.inputValue() !== 'afschrift') meld('klikken in de inhoudsopgave wist het zoeken');
    if (!await page.evaluate(() => { const r = document.getElementById('bank').getBoundingClientRect(); return r.top >= -2 && r.top < 200; })) meld('klikken op Bank gaat niet naar het hoofdstuk');
    // Hoofdletters en een woord dat nergens staat.
    await zoek.fill('MT940'); await page.waitForTimeout(400);
    if (!(await stand()).zichtbaar.includes('bank')) meld('zoeken op MT940 vindt de bank niet');
    await zoek.fill('xyzzy'); await page.waitForTimeout(400);
    s = await stand();
    if (s.zichtbaar.length || !s.niets) meld(`niets gevonden: ${s.zichtbaar.length} hoofdstukken, melding ${s.niets}`);
    await foto('hulp-niets');
    // Escape wist het zoeken en alles staat er weer.
    await zoek.press('Escape'); await page.waitForTimeout(400);
    s = await stand();
    if (await zoek.inputValue() !== '' || s.zichtbaar.length !== s.secties || s.niets || s.licht > 0) meld(`na Escape: "${await zoek.inputValue()}", ${s.zichtbaar.length} van ${s.secties}`);
  }

  // Laptop en smal: niets schuift opzij; smal staat de inhoudsopgave boven de tekst en loopt niet mee.
  for (const [b, h] of [[1366, 768], [520, 900]]) {
    await page.setViewportSize({ width: b, height: h }); await hulp();
    s = await stand();
    if (s.schuif > 1) meld(`${b}: horizontale schuifbalk (${s.schuif}px)`);
    if (b === 520 && await page.evaluate(() => { const e = document.querySelector('.hulp-inhoud'); return !!e && getComputedStyle(e).position === 'sticky'; })) meld('smal: de inhoudsopgave loopt mee en bedekt de tekst');
    await foto(`hulp-${b}`);
  }

  // Donker.
  await page.setViewportSize({ width: 1600, height: 1000 });
  await page.evaluate(() => localStorage.setItem('thema', 'donker')); await hulp();
  if (await zoek.count() === 1) { await zoek.fill('btw'); await page.waitForTimeout(400); }
  await foto('hulp-donker');
  await page.evaluate(() => localStorage.setItem('thema', 'licht'));

  console.log(fouten.length ? `${fouten.length} fouten` : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
