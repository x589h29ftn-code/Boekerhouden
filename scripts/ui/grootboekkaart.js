// De grootboekkaart: één soort pijltjes in de kop (vorige/volgende rekening zoals vorige/volgende periode) en geen losse
// terugknop naast het zoekveld. Terug gaat met de pijl en de kruimel in de kop als je vanuit de kolommenbalans komt
// (met dezelfde periode); vanuit het menu is er geen terugknop. Bladeren houdt de weg terug vast. Op 1600 en 1366
// breed, één rekening en alle rekeningen, licht en donker.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/grootboekkaart.js <auditfile.xaf> [map]   (met map: schermafbeeldingen)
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
  if (!auditfile) { console.log('Gebruik: node scripts/ui/grootboekkaart.js <auditfile.xaf> [map]'); process.exit(2); }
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
  const periode = 'van=2025-01-01&tot=2025-12-31';

  // De pijltjes in de kop: allemaal dezelfde soort knop (zelfde rand, achtergrond, maat en kleur), geen knoppengroep.
  const pijltjes = async wat => {
    const stand = await page.evaluate(() => {
      const kop = document.querySelector('.paginakop').parentElement;
      return [...kop.querySelectorAll('button')].filter(k => k.querySelector('use[href$="#chevron-left"], use[href$="#chevron-right"]')).map(k => {
        const s = getComputedStyle(k); const r = k.getBoundingClientRect();
        return { naam: k.getAttribute('aria-label'), uit: k.disabled, groep: !!k.closest('.btn-group'), rand: `${s.borderTopWidth} ${s.borderTopStyle}`, achter: s.backgroundColor, kleur: s.color, breed: Math.round(r.width), hoog: Math.round(r.height), boven: Math.round(r.top + r.height / 2) };
      });
    });
    if (stand.length < 2) { meld(`${wat}: geen pijltjes in de kop`); return; }
    const eerste = stand[0];
    for (const p of stand) {
      if (p.groep) meld(`${wat}: "${p.naam}" staat in een knoppengroep`);
      for (const k of ['rand', 'achter', 'kleur', 'breed', 'hoog']) if (p[k] !== eerste[k] && !(k === 'kleur' && (p.uit || eerste.uit))) meld(`${wat}: "${p.naam}" heeft een andere ${k} (${p[k]}) dan "${eerste.naam}" (${eerste[k]})`);
      if (Math.abs(p.boven - eerste.boven) > 2) meld(`${wat}: "${p.naam}" staat niet op dezelfde hoogte als "${eerste.naam}"`);
    }
    return stand.map(p => p.naam);
  };
  // Geen losse pijl naar links buiten de terugpijl van de kop.
  const losseTerug = async wat => {
    const los = await page.evaluate(() => [...document.querySelectorAll('.administratie-inhoud use[href$="#arrow-left"]')]
      .map(u => u.closest('a, button')).filter(e => e && !e.matches('a.terug')).map(e => e.getAttribute('aria-label') || e.textContent.trim()));
    for (const l of los) meld(`${wat}: losse terugknop "${l}"`);
  };

  // Vanuit het menu: geen terugknop.
  await page.goto(a(`/grootboek?rekening=1100&${periode}`)); await page.waitForSelector('table.grootboekkaart'); await page.waitForTimeout(1200);
  const namen = await pijltjes('menu');
  if (namen && namen.join('|') !== 'Vorige rekening|Volgende rekening|Vorige periode|Volgende periode') meld(`menu: pijltjes ${namen.join(', ')}`);
  await losseTerug('menu');
  if (await page.locator('a.terug').count()) meld('menu: een terugpijl zonder dat je ergens vandaan kwam');
  await foto('kaart-1600');

  // Bladeren naar de volgende rekening: een andere kaart.
  const voor = await page.inputValue('select.rekeningkiezer');
  await page.click('button[aria-label="Volgende rekening"]'); await page.waitForTimeout(1200);
  if (await page.inputValue('select.rekeningkiezer') === voor) meld('bladeren: de rekening verandert niet');

  // Vanuit de kolommenbalans: de terugpijl en de kruimel in de kop, ook na bladeren, terug met dezelfde periode.
  await page.goto(a(`/kolommenbalans?${periode}`)); await page.waitForSelector('tr.klikbaar'); await page.waitForTimeout(1200);
  await page.locator('tr.klikbaar').first().click(); await page.waitForURL(/\/grootboek\?/); await page.waitForSelector('table.grootboekkaart'); await page.waitForTimeout(1200);
  await pijltjes('vanuit de kolommenbalans'); await losseTerug('vanuit de kolommenbalans');
  if (await page.locator('a.terug').count() !== 1) meld('vanuit de kolommenbalans: geen terugpijl in de kop');
  if (!/Kolommenbalans/.test(await page.locator('nav.kruimel').textContent().catch(() => ''))) meld('vanuit de kolommenbalans: geen kruimel naar de kolommenbalans');
  await foto('kaart-terug');
  await page.click('button[aria-label="Volgende rekening"]'); await page.waitForTimeout(1200);
  if (await page.locator('a.terug').count() !== 1) meld('na bladeren: de terugpijl is weg');
  await page.click('a.terug'); await page.waitForURL(/\/kolommenbalans/); await page.waitForTimeout(800);
  if (!page.url().includes('van=2025-01-01') || !page.url().includes('tot=2025-12-31')) meld(`terug: niet dezelfde periode (${page.url()})`);

  // Alle rekeningen: ook daar geen losse terugknop; de pijltjes van de periode blijven.
  await page.goto(a(`/grootboek?rekening=alle&${periode}`)); await page.waitForSelector('.alle-kaart'); await page.waitForTimeout(1200);
  await losseTerug('alle rekeningen'); await pijltjes('alle rekeningen');
  await foto('kaart-alle');

  // Op 1366 breed: de kop op één regel (titel, rekening, pijltjes, periode, downloaden).
  await page.setViewportSize({ width: 1366, height: 768 });
  await page.goto(a(`/grootboek?rekening=1100&${periode}`)); await page.waitForSelector('table.grootboekkaart'); await page.waitForTimeout(1200);
  await pijltjes('1366'); await losseTerug('1366');
  await foto('kaart-1366');

  // Donker: dezelfde pijltjes.
  await page.setViewportSize({ width: 1600, height: 1000 });
  await page.evaluate(() => localStorage.setItem('thema', 'donker'));
  await page.goto(a(`/grootboek?rekening=1100&${periode}`)); await page.waitForSelector('table.grootboekkaart'); await page.waitForTimeout(1200);
  await pijltjes('donker');
  await foto('kaart-donker');
  await page.evaluate(() => localStorage.setItem('thema', 'licht'));

  console.log(fouten.length ? `${fouten.length} fouten` : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
