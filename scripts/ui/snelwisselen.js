// Snel heen en weer tussen pagina's zonder te wachten tot ze klaar zijn, zoals de proef van de Windows-app (150 ms; met
// WACHT=60 sneller). Een component die na een await nog een element aan JavaScript geeft dat al weg is, gaf hier een fout
// in beeld (bijv. het sleepvlak). Gebruik: scripts/ui/herstart.sh && node scripts/ui/snelwisselen.js [rondes]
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
  const basis = process.env.BASIS || 'http://localhost:5090';
  const rondes = +(process.argv[2] || 10);
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const fouten = []; page.on('pageerror', e => fouten.push('pageerror ' + e.message)); page.on('console', m => { if (m.type() === 'error') fouten.push('console ' + m.text()); });
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Snel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); const id = page.url().split('/a/')[1].split('/')[0];
  await page.waitForTimeout(1000);
  const paginas = ['kolommenbalans', 'grootboek?rekening=1100', 'bank', 'journaal', 'inkoop', 'kolommenbalans?vergelijk=jaar', 'verkoop', 'factuurlayout', 'memoriaal', 'verkoop/nieuw', 'activa', 'relaties', 'stapel'];
  let fout = false;
  for (let r = 0; r < rondes && !fout; r++) {
    for (const p of paginas) {
      await page.evaluate(u => Blazor.navigateTo(u), `/a/${id}/${p}`);
      await page.waitForTimeout(+(process.env.WACHT || 150) - (r % 3) * 50);
    }
    await page.waitForTimeout(1500);
    fout = await page.evaluate(() => { const ui = document.getElementById('blazor-error-ui'); return document.body.innerText.includes('Er ging iets mis') || (!!ui && getComputedStyle(ui).display !== 'none'); });
    console.log(`ronde ${r + 1}: ${fout ? 'FOUT IN BEELD' : 'goed'}`);
  }
  if (fouten.length) console.log(fouten.slice(0, 10).join('\n'));
  console.log(fout ? 'Fout in beeld na snel wisselen.' : 'Alles in orde.');
  await browser.close();
  process.exit(fout ? 1 : 0);
})();
