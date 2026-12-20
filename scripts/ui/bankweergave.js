// De bank als afschrift (standaard) en als compacte tabel (Instellingen › Verwerken › Compacte weergave): de
// rekeningkaart met het saldo, per dag een kop, rondjes, bedragen met + of −, zoeken, het toetsenbord en het paneel;
// de aansluiting als status met tooltip, het label in de balk voor gekozen mutaties; dan de schakelaar aan en de oude
// tabel terug, en weer uit.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/bankweergave.js [map]   (met map: schermafbeeldingen; met
// BANKPDF=pad/naar/afschrift.pdf ook dat afschrift, voor meer mutaties op één dag)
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
  const foto = async naam => { if (uit) await page.screenshot({ path: `${uit}/${naam}.png` }); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: uit ? 2 : 1 });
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
  if (process.env.BANKPDF) {
    await page.setInputFiles('#bankpdf', process.env.BANKPDF); await page.waitForSelector('text=MT940 downloaden', { timeout: 15000 });
    await page.click('button:has-text("Inlezen")'); await page.waitForTimeout(4000);
  }

  const bank = async () => { await page.goto(`${basis}/a/${id}/bank`); await page.waitForSelector('tr[data-toetsrij]'); await page.waitForTimeout(800); };
  const zetCompact = async aan => {
    await page.goto(`${basis}/a/${id}/instellingen/verwerken`); await page.waitForSelector('#compactebank'); await page.waitForTimeout(800);
    if (await page.isChecked('#compactebank') === aan) { meld(`de schakelaar stond al ${aan ? 'aan' : 'uit'}`); return; }
    await page.click('label[for=compactebank]'); await page.click('button:has-text("Opslaan")');
    await page.waitForSelector('text=De instellingen zijn opgeslagen'); await page.waitForTimeout(500);
  };

  // De aansluiting onder de kop of op de kaart: de rekening en een korte status met bolletje, de uitleg in de tooltip.
  const controleerAansluiting = async soort => {
    const regel = await page.evaluate(() => {
      const r = document.querySelector('.bankaansluiting');
      return r && { tekst: r.innerText.trim(), stippen: [...r.querySelectorAll('.status.stip')].map(s => ({ tekst: s.innerText.trim(), titel: s.title })) };
    });
    if (!regel) { meld(`${soort}: geen aansluitingsregel`); return; }
    if (!regel.stippen.length) meld(`${soort}: de aansluiting is geen status: ${regel.tekst}`);
    for (const s of regel.stippen) {
      if (!s.titel) meld(`${soort}: status zonder tooltip: ${s.tekst}`);
      if (s.tekst.split(/\s+/).length > 4) meld(`${soort}: status is een zin: ${s.tekst}`);
    }
    return regel;
  };

  // Als afschrift (standaard).
  const controleerAfschrift = async () => {
    if (await page.locator('table.bankmutaties').count() > 0) meld('afschrift: de compacte tabel staat er ook');
    const kaart = page.locator('.card.afschrift-rekening');
    if (await kaart.count() !== 1) meld('afschrift: geen rekeningkaart');
    else if (!/saldo op \d{2}-\d{2}-\d{4}/.test(await kaart.innerText())) meld(`afschrift: geen saldo op de kaart: ${await kaart.innerText()}`);
    if (/saldo/.test(await page.locator('.kopkenmerken').innerText())) meld('afschrift: het saldo staat ook in de kop');
    const stand = await page.evaluate(() => {
      const rijen = [...document.querySelectorAll('table.afschriftlijst tbody tr')];
      const dagen = rijen.filter(r => r.classList.contains('afschriftdag')).map(r => r.textContent.trim());
      const regels = rijen.filter(r => r.classList.contains('afschriftregel'));
      return {
        eerste: rijen[0]?.classList.contains('afschriftdag'), dagen, regels: regels.length,
        zonderRondje: regels.filter(r => !r.querySelector('.naamrondje')).length,
        bedragen: regels.map(r => ({ tekst: r.querySelector('.afschrift-bedrag .bedrag').textContent.trim(), bij: r.querySelector('.afschrift-bedrag .bedrag').classList.contains('bij') })),
        breder: [...document.querySelectorAll('.afschrift, .afschrift-balk')].some(e => e.scrollWidth > e.clientWidth + 1),
      };
    });
    if (!stand.eerste) meld('afschrift: de lijst begint niet met een dag');
    if (new Set(stand.dagen).size !== stand.dagen.length) meld(`afschrift: een dag staat er twee keer: ${stand.dagen.join(', ')}`);
    if (stand.regels < 3) meld(`afschrift: maar ${stand.regels} mutaties`);
    if (stand.zonderRondje) meld(`afschrift: ${stand.zonderRondje} mutaties zonder rondje`);
    for (const b of stand.bedragen) if (!/^[+\u2212]\u202F\d/.test(b.tekst) || b.bij !== b.tekst.startsWith('+')) meld(`afschrift: bedrag ${b.tekst} (bij: ${b.bij})`);
    if (stand.breder) meld('afschrift: de lijst is breder dan de kaart');
    return stand;
  };
  await bank();
  const afschrift = await controleerAfschrift();
  const aansluiting = await controleerAansluiting('afschrift');
  await foto('bank-afschrift');

  // Zoeken: alleen wat de naam van de eerste mutatie heeft.
  const naam = (await page.locator('tr.afschriftregel .afschrift-naam .text-truncate').first().innerText()).trim();
  await page.fill('.afschrift-zoek input', naam); await page.waitForTimeout(600);
  const gevonden = await page.locator('tr.afschriftregel').allInnerTexts();
  if (!gevonden.length || gevonden.length >= afschrift.regels || gevonden.some(t => !t.toLowerCase().includes(naam.toLowerCase()))) meld(`zoeken op ${naam}: ${gevonden.length} van ${afschrift.regels}`);
  await page.fill('.afschrift-zoek input', ''); await page.waitForTimeout(600);

  // Toetsenbord: pijl omlaag slaat de kop van een dag over, spatie zet een vinkje.
  await page.locator('tr.afschriftregel').first().focus(); await page.keyboard.press('ArrowDown'); await page.waitForTimeout(200);
  if (!await page.evaluate(() => document.activeElement?.classList.contains('afschriftregel'))) meld('pijl omlaag komt niet op de volgende mutatie');
  await page.keyboard.press(' '); await page.waitForTimeout(500);
  if (!await page.locator('tr.afschriftregel').nth(1).locator('input[type=checkbox]').isChecked()) meld('spatie zet geen vinkje');
  if (await page.locator('table.afschriftlijst.met-keuze').count() !== 1) meld('met een vinkje staan de andere vinkjes niet zichtbaar');
  // De balk voor de gekozen mutaties: het rekeningveld heeft een zichtbaar label.
  if (!await page.locator('.actiebalk label[for=selectie-rekening]').isVisible()) meld('balk: het rekeningveld heeft geen zichtbaar label');
  await foto('bank-selectie');
  await page.click('.actiebalk button:has-text("Selectie wissen")'); await page.waitForTimeout(400);

  // Het paneel: rondje, bedrag met teken en de dag; op een laptop past alles.
  await page.locator('tr.afschriftregel').first().click(); await page.waitForSelector('.verwerkpaneel'); await page.waitForTimeout(800);
  if (await page.locator('.verwerkpaneel .naamrondje.groot').count() !== 1) meld('paneel: geen rondje');
  if (!/^[+\u2212]/.test((await page.locator('.verwerkpaneel .paneelbedrag').innerText()).trim())) meld('paneel: bedrag zonder teken');
  if (await page.locator('tr.afschriftregel.gekozen').count() !== 1) meld('paneel: de gekozen mutatie is niet gemarkeerd');
  await foto('bank-afschrift-paneel');
  await page.setViewportSize({ width: 1366, height: 768 }); await page.waitForTimeout(800);
  if (await page.evaluate(() => [...document.querySelectorAll('.afschrift, .afschrift-balk, .afschrift-rekening')].some(e => e.scrollWidth > e.clientWidth + 1))) meld('1366: het afschrift past niet naast het paneel');
  await foto('bank-afschrift-paneel-1366');
  await page.setViewportSize({ width: 1600, height: 1000 });

  // Donker: de rondjes en de groene bedragen blijven leesbaar.
  await page.evaluate(() => localStorage.setItem('thema', 'donker')); await bank();
  const donker = await page.evaluate(() => {
    const bij = document.querySelector('.afschrift-bedrag .bij'); const rondje = document.querySelector('.naamrondje:not(.zonder-naam)');
    return { bij: bij && getComputedStyle(bij).color, rondje: rondje && getComputedStyle(rondje).backgroundColor };
  });
  if (donker.bij && donker.bij !== 'rgb(108, 199, 156)') meld(`donker: bedrag bij is ${donker.bij}`);
  await foto('bank-afschrift-donker');
  await page.evaluate(() => localStorage.setItem('thema', 'licht'));

  // Compacte weergave aan: de tabel met kolommen, het saldo in de kop, het paneel zonder rondje.
  await zetCompact(true);
  await foto('instellingen-weergave');
  await bank();
  if (await page.locator('table.bankmutaties').count() !== 1) meld('compact: geen tabel');
  if (await page.locator('tr.afschriftregel, .afschrift-rekening, .naamrondje').count() > 0) meld('compact: nog iets van het afschrift');
  if (!/saldo/.test(await page.locator('.kopkenmerken').innerText())) meld('compact: geen saldo in de kop');
  if (await page.locator('table.bankmutaties tbody tr').count() !== afschrift.regels) meld('compact: een ander aantal mutaties');
  const compact = await controleerAansluiting('compact');
  if (aansluiting && compact && JSON.stringify(compact.stippen) !== JSON.stringify(aansluiting.stippen)) meld(`compact: een andere status dan als afschrift: ${compact.tekst}`);
  await foto('bank-compact');
  await page.locator('table.bankmutaties tbody tr').first().click(); await page.waitForSelector('.verwerkpaneel'); await page.waitForTimeout(800);
  if (await page.locator('.verwerkpaneel .naamrondje, .verwerkpaneel .paneelbedrag').count() > 0) meld('compact: het paneel heeft het rondje of het bedrag met teken');

  // En weer uit.
  await zetCompact(false); await bank(); await controleerAfschrift();

  console.log(fouten.length ? `${fouten.length} fouten` : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
