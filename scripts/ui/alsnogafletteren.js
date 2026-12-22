// Een betaling die per ongeluk op de kosten staat, vanaf de boeking op de factuur afletteren: kolommenbalans ›
// grootboekkaart › boeking › Afletteren. Controleert dat de factuur al aangevinkt is, dat de boeking dezelfde blijft
// (nieuwe versie, zelfde boekstuk), de weg terug, het paneel op 1280 breed en dat een memoriaalboeking de knop niet heeft.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/alsnogafletteren.js <map> [voor]   (voor = alleen de schermafbeelding van Aanpassen)
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
function totp(s) { const a = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = ''; for (const c of s.replace(/\s/g, '').toUpperCase()) bits += a.indexOf(c).toString(2).padStart(5, '0');
  const b = []; for (let i = 0; i + 8 <= bits.length; i += 8) b.push(parseInt(bits.slice(i, i + 8), 2)); const t = Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const h = crypto.createHmac('sha1', Buffer.from(b)).update(t).digest(); const o = h[h.length - 1] & 0xf; return (((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000).toString().padStart(6, '0'); }
(async () => {
  const uit = process.argv[2] || '.', voor = process.argv[3] === 'voor', fouten = [], meld = t => fouten.push(t);
  fs.mkdirSync(uit, { recursive: true });
  const basis = 'http://localhost:5090', fictief = path.resolve(__dirname, '../../tests/Fictief/administratie');
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 2 });
  page.on('pageerror', e => meld('console: ' + e.message));
  page.setDefaultTimeout(10000);
  const foto = naam => page.screenshot({ path: `${uit}/${naam}.png` });
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")'); await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Voorbeeld Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/);
  const a = p => `${basis}/a/${page.url().split('/a/')[1].split('/')[0]}${p}`;
  const kies = async (veld, nr) => { await veld.click(); await veld.fill(nr); await page.keyboard.press('Tab'); await page.waitForTimeout(400); };

  // Eerst het afschrift: de betaling op de kosten. Dan pas de factuur (zo gaat het meestal mis).
  const mt = path.join(uit, 'april.940');
  fs.writeFileSync(mt, ':20:SIFER\n:25:NL20INGB0001234567EUR\n:28C:4/1\n:60F:C260401EUR5000,00\n:61:2604150415D24,99NTRFNONREF\n'
    + ':86:/CNTP/NL63TRIO0212345678/TRIONL2U/Belnet B.V.////REMI/USTD//Abonnement april/\n:62F:C260430EUR4975,01\n');
  await page.goto(a('/bank')); await page.waitForTimeout(1200); await page.setInputFiles('#afschriften', mt); await page.waitForSelector('text=april.940:'); await page.waitForTimeout(500);
  await page.locator('text=Belnet').first().click(); await page.waitForSelector('.paneelknoppen'); await page.waitForTimeout(600);
  await kies(page.locator('input[aria-label=Rekening]').first(), '4310'); await page.click('.paneelknoppen button.btn-primary'); await page.waitForTimeout(1500);
  await page.goto(a('/inkoop')); await page.waitForTimeout(1000); await page.setInputFiles('#bestanden', path.join(fictief, 'belnet-2026-0411.xml')); await page.waitForTimeout(2500);
  await page.goto(a('/inkoop')); await page.waitForTimeout(1000); await page.locator('table tbody a').first().click(); await page.waitForSelector('#nummer'); await page.waitForTimeout(1200);
  if (!(await page.locator('input[aria-label=Rekening]').first().inputValue())) await kies(page.locator('input[aria-label=Rekening]').first(), '4310');
  await page.click('button.btn-primary:has-text("oeken")'); await page.waitForTimeout(1800);

  // De weg van de gebruiker: kolommenbalans, de kosten, de boeking.
  await page.goto(a('/kolommenbalans?van=2026-01-01&tot=2026-12-31')); await page.waitForTimeout(1200);
  await page.locator('tr.klikbaar:has-text("4310")').first().click(); await page.waitForSelector('table.grootboekkaart'); await page.waitForTimeout(900);
  await page.locator('table.grootboekkaart tbody tr:has-text("BNK")').first().click(); await page.waitForURL(/\/boeking\/BNK\//); await page.waitForTimeout(1000);
  const boeking = page.url();
  await foto('1-boeking');
  await page.click('button:has-text("Aanpassen")'); await page.waitForTimeout(900); await foto('2-aanpassen');
  if (voor) { await browser.close(); return; }

  // Ook vanuit Aanpassen: de knop staat er nog, op dezelfde plek.
  await page.click('button:has-text("Afletteren")'); await page.waitForSelector('.openpostenvenster'); await page.waitForTimeout(700); await foto('3-openstaande-posten');
  if (await page.locator('.openpostenvenster tbody input:checked').count() !== 1) meld('de factuur met hetzelfde bedrag is niet aangevinkt');
  await page.setViewportSize({ width: 1280, height: 800 }); await page.waitForTimeout(500); await foto('3b-1280'); await page.setViewportSize({ width: 1440, height: 900 });
  await page.keyboard.press('Escape'); await page.waitForTimeout(400);
  if (await page.locator('.openpostenvenster').count()) meld('Escape sluit het venster niet');
  if (!await page.locator('button:has-text("Opslaan")').count()) meld('na Escape is het formulier van Aanpassen weg');
  await page.click('button:has-text("Afletteren")'); await page.waitForSelector('.openpostenvenster'); await page.waitForTimeout(500);
  await page.click('.openpostenvenster .card-footer button.btn-primary'); await page.waitForSelector('.bericht'); await page.waitForTimeout(800); await foto('4-afgeletterd');
  console.log('melding: ' + (await page.textContent('.bericht')).trim());
  const tekst = await page.locator('main').innerText();
  if (page.url() !== boeking) meld('na het afletteren staat er een andere boeking');
  if (!/BN-2026-0411/.test(tekst) || !/versie 2/.test(tekst) || /4310/.test(await page.locator('.overzichtskaart').innerText())) meld('de boeking staat niet op de factuur');
  // Opnieuw openen en hetzelfde kiezen: een melding in het venster, niets verandert.
  await page.click('button:has-text("Afletteren")'); await page.waitForSelector('.openpostenvenster'); await page.waitForTimeout(500);
  await page.click('.openpostenvenster .card-footer button.btn-primary'); await page.waitForTimeout(900);
  if (!/al zo afgeletterd/.test(await page.locator('.openpostenvenster').innerText())) meld('geen melding bij dezelfde keuze');
  await foto('5-zelfde-keuze'); await page.keyboard.press('Escape'); await page.waitForTimeout(400);
  await page.click('a.terug'); await page.waitForURL(/\/grootboek\?/); await page.waitForTimeout(900);
  if (await page.locator('table.grootboekkaart tbody tr:has-text("BNK")').count()) meld('de betaling staat nog op de kosten');
  await page.goto(a('/crediteuren')); await page.waitForTimeout(1200); await foto('6-crediteuren');
  if (/BN-2026-0411/.test(await page.locator('main').innerText())) meld('de factuur staat nog open');

  // De boeking van de factuur zelf (en het memoriaal) heeft geen Afletteren.
  await page.goto(a('/journaal?van=2026-01-01&tot=2026-12-31')); await page.waitForTimeout(1200);
  await page.locator('table tbody tr:has-text("INK")').first().click(); await page.waitForTimeout(1200);
  if (/\/boeking\//.test(page.url()) && await page.locator('button:has-text("Afletteren")').count()) meld('Afletteren staat ook bij de inkoopboeking');
  console.log(fouten.length ? 'FOUTEN:\n' + fouten.join('\n') : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
