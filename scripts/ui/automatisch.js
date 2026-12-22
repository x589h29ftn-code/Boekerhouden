// Het automatisch boeken met de hand doorlopen: wisselende bedragen (de vierde factuur gaat vanzelf, een uitschieter niet, en na
// goedkeuren wel), en bij de bank een declaratie naast het salaris. Met schermafbeeldingen van de reden en de relatiepagina.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/automatisch.js <map> [inkoop|bank]   (een deel; elk een kleine minuut)
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
function totp(s) { const a = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = ''; for (const c of s.replace(/\s/g, '').toUpperCase()) bits += a.indexOf(c).toString(2).padStart(5, '0');
  const b = []; for (let i = 0; i + 8 <= bits.length; i += 8) b.push(parseInt(bits.slice(i, i + 8), 2)); const t = Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const h = crypto.createHmac('sha1', Buffer.from(b)).update(t).digest(); const o = h[h.length - 1] & 0xf; return (((h[o] & 0x7f) << 24 | h[o + 1] << 16 | h[o + 2] << 8 | h[o + 3]) % 1000000).toString().padStart(6, '0'); }
(async () => {
  const uit = process.argv[2] || '.', fouten = [], meld = t => fouten.push(t);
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
  const kies = async (veld, nr) => { await veld.click(); await veld.fill(nr); await page.keyboard.press('Tab'); await page.waitForTimeout(400); };

  const id = page.url().split('/a/')[1].split('/')[0], pagina = p => `${basis}/a/${id}${p}`;
  const model = fs.readFileSync(path.join(fictief, 'belnet-2026-0411.xml'), 'utf8');
  const factuur = (nr, maand, ex) => { const btw = Math.round(ex * 21) / 100, f = path.join(uit, `${nr}.xml`);
    fs.writeFileSync(f, model.replaceAll('BN-2026-0411', nr).replaceAll('2026-04-01', `2026-0${maand}-01`)
      .replaceAll('>20.65<', `>${ex.toFixed(2)}<`).replaceAll('>4.34<', `>${btw.toFixed(2)}<`).replaceAll('>24.99<', `>${(ex + btw).toFixed(2)}<`)); return f; };
  // Een factuur inlezen; terug: staat hij nog bij Te verwerken?
  const lees = async (nr, maand, ex) => {
    await page.goto(pagina('/inkoop')); await page.waitForTimeout(900); await page.setInputFiles('#bestanden', factuur(nr, maand, ex)); await page.waitForTimeout(2300);
    await page.goto(pagina('/inkoopboek?van=2026-01-01&tot=2026-12-31')); await page.waitForTimeout(900); const geboekt = (await page.locator('main').innerText()).includes(nr);
    await page.goto(pagina('/inkoop')); await page.waitForTimeout(900); const open = await page.locator('table tbody a').count() > 0;
    if (open === geboekt) meld(`${nr}: te verwerken ${open}, geboekt ${geboekt}`); return open; };
  const open = async () => { await page.locator('table tbody a').first().click(); await page.waitForSelector('#nummer'); await page.waitForTimeout(1200); };
  const boek = async rekening => { const veld = page.locator('input[aria-label=Rekening]').first(); if (!(await veld.inputValue())) await kies(veld, rekening);
    await page.click('button.btn-primary:has-text("oeken")'); await page.waitForTimeout(1600); };

  const deel = process.argv[3];
  let maand = 0;
  if (deel !== 'bank') {
  for (const ex of [1, 212.40, 410]) { maand++; if (!await lees('WB-' + maand, maand, ex)) meld(`factuur ${maand} ging al vanzelf`); else { await open(); await boek('4320'); } }
  if (await lees('WB-4', 4, 389)) meld('de vierde factuur (binnen de band) bleef liggen');
  if (!await lees('WB-5', 5, 1500)) meld('een veel hoger bedrag ging vanzelf');
  await foto('1-inkoop-uitschieter'); await open(); await foto('2-inkoop-reden'); await boek('4320');
  if (await lees('WB-6', 6, 1450)) meld('na goedkeuren van het hoge bedrag bleef de volgende liggen');
  await page.goto(pagina('/relaties')); await page.waitForTimeout(1000); await page.click('table tbody a:has-text("Belnet")'); await page.waitForURL(/\/relaties\/BELNET/); await page.waitForTimeout(1200); await foto('3-relatie');
  if (!/automatisch tot/.test(await page.locator('main').innerText())) meld('de relatiepagina toont de grens niet');

  }

  // Bank: salaris drie keer, dan een declaratie van dezelfde medewerker.
  let saldo = 50000;
  const afschrift = async (m, bedrag, tekst) => { const f = path.join(uit, `bank-${m}.940`), g = b => b.toFixed(2).replace('.', ','), na = saldo - bedrag;
    fs.writeFileSync(f, `:20:SIFER\n:25:NL20INGB0001234567EUR\n:28C:${m}/1\n:60F:C260${m}01EUR${g(saldo)}\n:61:260${m}240${m}24D${g(bedrag)}NTRFNONREF\n`
      + `:86:/CNTP/NL63TRIO0212345678/TRIONL2U/A. de Wit////REMI/USTD//${tekst}/\n:62F:C260${m}28EUR${g(na)}\n`); saldo = na;
    await page.goto(pagina('/bank')); await page.waitForTimeout(1100); await page.setInputFiles('#afschriften', f); await page.waitForSelector(`text=bank-${m}.940:`); await page.waitForTimeout(900);
    if (!/1 nieuwe mutatie/.test(await page.locator('main').innerText())) meld(`afschrift ${m} is niet ingelezen`);
    return await page.locator('tr:has-text("A. de Wit")').count() > 0; };
  const bankboek = async (rekening, naam) => { await page.locator('text=A. de Wit').first().click(); await page.waitForSelector('.paneelknoppen'); await page.waitForTimeout(700); if (naam) await foto(naam);
    const veld = page.locator('input[aria-label=Rekening]').first(); if (rekening) await kies(veld, rekening); await page.click('.paneelknoppen button.btn-primary'); await page.waitForTimeout(1500); };
  if (deel !== 'inkoop') {
  for (let m = 1; m <= 3; m++) { if (!await afschrift(m, 1900 + m, `Salaris 0${m}-2026`)) meld(`salaris ${m} ging al vanzelf`); else await bankboek('4000'); }
  if (!await afschrift(4, 1850, 'Declaratie onkosten')) meld('de declaratie ging vanzelf als salaris'); else await bankboek('4410', '4-bank-declaratie');
  if (await afschrift(5, 1905, 'Salaris 05-2026')) meld('het salaris na de declaratie bleef liggen');
  if (!await afschrift(6, 61.20, 'Declaratie reiskosten')) meld('de tweede declaratie ging vanzelf');
  else { await page.locator('text=A. de Wit').first().click(); await page.waitForSelector('.paneelknoppen'); await page.waitForTimeout(700); await foto('5-bank-tweede-declaratie');
    const r = await page.locator('input[aria-label=Rekening]').first().inputValue(); if (!r.includes('4410')) meld('de tweede declaratie krijgt niet de rekening van de eerste: ' + r); }
  }
  console.log(fouten.length ? 'FOUTEN:\n' + fouten.join('\n') : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
