// Browsercontrole van de voortgang bij het inlezen (rechtsonder), met verzonnen facturen (scripts/ui/maak-facturen.py,
// vereist reportlab) en bestanden uit tests/Fictief. Gebruik: scripts/ui/herstart.sh && node scripts/ui/inslepen.js <map>
// (THEMA=donker ervoor voor de donkere weergave). Sleept elf bestanden op Inkoop (waaronder een dubbele en een lege),
// een verkoopfactuur op Verkoop en twee bestanden op het overzicht, controleert telkens de kaart en bewaart
// schermafbeeldingen: <map>/inslepen-*.png. Overal inlezen op Instellingen en intussen een veld invullen (de pagina
// blijft staan), en zonder invullen op het overzicht (de pagina gaat naar Inkoop). Daarna doorwerken tijdens het inlezen (een factuur op de kaart openen, naar
// Verkoop en daar nog een bestand slepen: de ronde leest door, op dezelfde kaart) en 300 bestanden met lange namen
// tegelijk op het overzicht (de eerste 250 meteen, de rest daarna vanzelf).
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');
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
  // Zonder map in de tijdelijke map: anders kwamen de schermafbeeldingen en facturen in de repository terecht.
  const uit = path.resolve(process.argv[2] || fs.mkdtempSync(path.join(require('os').tmpdir(), 'inslepen-')));
  const fictief = path.resolve(__dirname, '../../tests/Fictief/administratie');
  const facturen = path.join(uit, 'inslepen-facturen'); fs.mkdirSync(facturen, { recursive: true });
  require('child_process').execFileSync('python3', [path.join(__dirname, 'maak-facturen.py'), facturen]);
  fs.writeFileSync(path.join(facturen, 'leeg.pdf'), '');
  fs.copyFileSync(path.join(fictief, 'belnet-2026-0411.xml'), path.join(facturen, 'belnet-kopie.xml'));

  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  if (process.env.THEMA) await page.addInitScript(t => localStorage.setItem('thema', t), process.env.THEMA);
  const fouten = []; page.on('pageerror', e => fouten.push(e.message)); page.on('console', m => { if (m.type() === 'error') fouten.push(m.text()); });
  const verwacht = (ok, wat) => { if (!ok) fouten.push(wat); };
  const basis = 'http://localhost:5090';

  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Voorbeeld Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); const id = page.url().split('/a/')[1].split('/')[0];
  const kaart = page.locator('section.inleesvoortgang');
  const titel = () => kaart.locator('.iv-titel strong').textContent();

  // Inkoop: zeven facturen, een e-factuur en dezelfde nog eens, een scan en een leeg bestand.
  const inkoop = [...fs.readdirSync(facturen).filter(f => f.startsWith('factuur-')).map(f => path.join(facturen, f)),
    path.join(fictief, 'belnet-2026-0411.xml'), path.join(facturen, 'belnet-kopie.xml'), path.join(fictief, 'scan-kantoorvakhandel.png'), path.join(facturen, 'leeg.pdf')];
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1500);
  await page.setInputFiles('#bestanden', inkoop);
  await kaart.waitFor({ timeout: 10000 });
  verwacht(/^Inlezen: \d+ van 11$/.test(await titel()), `titel tijdens het inlezen: ${await titel()}`);
  await page.screenshot({ path: `${uit}/inslepen-inkoop-tijdens.png` });
  await page.waitForFunction(() => document.querySelector('section.inleesvoortgang.afgerond'), null, { timeout: 120000 });
  await page.waitForTimeout(500);
  verwacht(await titel() === '11 inkoopfacturen binnen', `titel na het inlezen: ${await titel()}`);
  const legenda = (await kaart.locator('.iv-legenda').textContent()).replace(/\s+/g, ' ').trim();
  verwacht(/1 al ingelezen/.test(legenda) && /1 niet ingelezen/.test(legenda), `legenda: ${legenda}`);
  verwacht(await kaart.locator('.iv-bestanden li').count() === 11, 'niet elf bestanden in de kaart');
  const leeg = (await kaart.locator('li', { hasText: 'leeg.pdf' }).textContent()).replace(/\s+/g, ' ');
  verwacht(leeg.includes('is leeg'), `leeg.pdf niet als leeg gemeld: ${leeg}`);
  verwacht((await kaart.locator('li', { hasText: 'belnet-kopie.xml' }).textContent()).includes('al ingelezen'), 'de kopie niet als al ingelezen');
  verwacht(await kaart.locator('.iv-segment').count() >= 2, 'de ring heeft geen segmenten');
  await page.screenshot({ path: `${uit}/inslepen-inkoop-na.png` });

  // Een bestand aanklikken opent het; de kaart blijft staan (er is iets om naar te kijken), sluiten met het kruisje.
  await kaart.locator('li', { hasText: 'factuur-KS-4410.pdf' }).locator('a').click();
  await page.waitForURL(/\/inkoop\/[0-9a-f-]+$/); await page.waitForTimeout(800);
  verwacht(await kaart.count() === 1, 'de kaart verdween bij het openen van een bestand');
  await kaart.locator('button[aria-label=Sluiten]').click(); await page.waitForTimeout(400);
  verwacht(await kaart.count() === 0, 'de kaart sluit niet');

  // Verkoop: alles goed, dus de kaart sluit vanzelf. Binnen de app verder (dezelfde kaart), met de muis ergens anders:
  // de kaart verdween onder de muis bij het kruisje, en dat mag het vanzelf sluiten niet tegenhouden.
  await page.mouse.move(300, 200);
  await page.evaluate(u => Blazor.navigateTo(u), `/a/${id}/verkoop`);
  await page.waitForURL(/\/verkoop$/); await page.waitForTimeout(1500);
  await page.setInputFiles('#verkoopbestanden', [path.join(fictief, 'verkoop-ander-pakket.xml')]);
  await page.waitForFunction(() => document.querySelector('section.inleesvoortgang.afgerond'), null, { timeout: 60000 });
  verwacht(await titel() === '1 verkoopfactuur binnen', `titel verkoop: ${await titel()}`);
  await page.screenshot({ path: `${uit}/inslepen-verkoop.png` });
  await page.waitForTimeout(9500);
  verwacht(await kaart.count() === 0, 'de kaart sluit niet vanzelf als alles goed ging');

  // Overal inlezen (overzicht): per bestand ook waar het heen ging.
  await page.goto(`${basis}/a/${id}`); await page.waitForTimeout(1500);
  await page.setInputFiles('#overal-inlezen', [path.join(fictief, 'ing-2026-03.mt940'), path.join(fictief, 'jansen-2026-114.txt')]);
  await page.waitForFunction(() => document.querySelector('section.inleesvoortgang.afgerond'), null, { timeout: 60000 });
  await page.waitForTimeout(500);
  const regels = (await kaart.locator('.iv-bestanden').textContent()).replace(/\s+/g, ' ');
  verwacht(/bank ·/.test(regels), `afschrift niet naar de bank: ${regels}`);
  await page.screenshot({ path: `${uit}/inslepen-overal.png` });

  // Overal inlezen en intussen iets invullen (Instellingen): de pagina blijft staan, met wat er is ingetypt (een ronde
  // met scans kan minuten duren). Zonder invullen gaat hij na het inlezen naar de werklijst (overzicht, naar Inkoop).
  const uniek = (naam, i) => ({ name: `${naam}-${String(i + 1).padStart(2, '0')}.pdf`, mimeType: 'application/pdf',
    buffer: Buffer.concat([fs.readFileSync(path.join(facturen, 'factuur-KS-4410.pdf')), Buffer.from(`\n% ${naam} ${i + 1}\n`)]) });
  await page.goto(`${basis}/a/${id}/instellingen`); await page.waitForSelector('#plaats'); await page.waitForTimeout(1500);
  await page.setInputFiles('#overal-inlezen', Array.from({ length: 40 }, (_, i) => uniek('invullen', i)));
  await kaart.waitFor({ timeout: 10000 });
  await page.fill('#plaats', 'Tijdens het inlezen');
  verwacht(!(await kaart.evaluate(k => k.classList.contains('afgerond'))), 'de ronde was al klaar voor het invullen (niets gecontroleerd)');
  await page.waitForFunction(() => document.querySelector('section.inleesvoortgang.afgerond'), null, { timeout: 120000 });
  await page.waitForTimeout(1500);
  verwacht(/\/instellingen$/.test(page.url()), `na invullen tijdens het inlezen naar een andere pagina: ${page.url()}`);
  verwacht(await page.inputValue('#plaats').catch(() => '') === 'Tijdens het inlezen', 'wat er tijdens het inlezen is ingetypt, is weg');
  await page.screenshot({ path: `${uit}/inslepen-invullen.png` });
  await page.goto(`${basis}/a/${id}`); await page.waitForTimeout(1500);
  await page.setInputFiles('#overal-inlezen', Array.from({ length: 2 }, (_, i) => uniek('zonder-invullen', i)));
  await page.waitForURL(/\/inkoop$/, { timeout: 60000 }).catch(() => fouten.push(`zonder invullen niet naar Inkoop: ${page.url()}`));

  // Bank: meer afschriften dan er tegelijk in mogen. De rest wordt gemeld, de pagina blijft bruikbaar (gooide eerst).
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  const afschrift = fs.readFileSync(path.join(fictief, 'ing-2026-03.mt940'));
  await page.setInputFiles('#afschriften', Array.from({ length: 21 }, (_, i) => ({ name: `afschrift-${i + 1}.mt940`, mimeType: 'text/plain', buffer: afschrift })));
  await page.waitForSelector('text=hoogstens 20 bestanden tegelijk', { timeout: 60000 });
  verwacht(await page.locator('#afschriften').isEnabled(), 'de bankpagina blijft op bezig staan');
  await page.screenshot({ path: `${uit}/inslepen-bank-te-veel.png` });

  // Doorwerken tijdens het inlezen: een factuur op de kaart openen, naar Verkoop en daar nog een bestand slepen. De
  // ronde leest door (niet uit het veld van de pagina, dat is weg) en wat erbij kwam, komt op dezelfde kaart, daarna.
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1500);
  const pdfs = fs.readdirSync(facturen).filter(f => f.startsWith('factuur-'));
  // Genoeg facturen dat de ronde nog loopt na het openen van een factuur en het wisselen naar Verkoop (60 waren soms al
  // klaar, dan begint het tweede keer slepen een eigen kaart).
  const doorlees = 200;
  await page.setInputFiles('#bestanden', Array.from({ length: doorlees }, (_, i) => ({
    name: `doorlezen-${String(i + 1).padStart(3, '0')}-${pdfs[i % pdfs.length]}`, mimeType: 'application/pdf',
    buffer: Buffer.concat([fs.readFileSync(path.join(facturen, pdfs[i % pdfs.length])), Buffer.from(`\n% kopie ${i + 1}\n`)]),
  })));
  const afgerond = () => kaart.evaluate(k => k.classList.contains('afgerond'));
  const eerste = kaart.locator('.iv-bestanden li a').first();
  await eerste.waitFor({ timeout: 60000 });
  verwacht(!(await afgerond()), 'de ronde was al klaar voor het openen van een factuur (niets gecontroleerd)');
  await eerste.click();
  await page.waitForURL(/\/inkoop\/[0-9a-f-]+$/); await page.waitForTimeout(500);
  await page.evaluate(u => Blazor.navigateTo(u), `/a/${id}/verkoop`);
  await page.waitForURL(/\/verkoop$/); await page.waitForTimeout(1000);
  verwacht(!(await afgerond()), 'de ronde was al klaar voor het tweede keer slepen (niets gecontroleerd)');
  await page.setInputFiles('#verkoopbestanden', [{ name: 'verkoop-erbij.xml', mimeType: 'application/xml',
    buffer: Buffer.concat([fs.readFileSync(path.join(fictief, 'verkoop-ander-pakket.xml')), Buffer.from('\n<!-- erbij -->\n')]) }]);
  await page.waitForFunction((n) => new RegExp(`van ${n}$`).test(document.querySelector('section.inleesvoortgang .iv-titel strong')?.textContent || ''), doorlees + 1, { timeout: 10000 })
    .catch(() => fouten.push('het tweede keer slepen kwam niet op dezelfde kaart'));
  await page.screenshot({ path: `${uit}/inslepen-doorlezen-tijdens.png` });
  await page.waitForFunction(() => document.querySelector('section.inleesvoortgang.afgerond'), null, { timeout: 240000 });
  await page.waitForTimeout(500);
  verwacht(await titel() === `${doorlees + 1} documenten binnen`, `titel na doorwerken: ${await titel()}`);
  const doorgelezen = (await kaart.locator('.iv-bestanden').textContent()).replace(/\s+/g, ' ');
  verwacht(!/afgebroken|kon niet worden gelezen/.test(doorgelezen), `de ronde brak af bij het navigeren: ${doorgelezen.slice(0, 300)}`);
  verwacht((await kaart.locator('.iv-bestanden li').last().textContent()).includes('verkoop-erbij.xml'), 'het tweede keer slepen staat niet achteraan');
  verwacht(/\/verkoop$/.test(page.url()), `de pagina ging na het inlezen ergens anders heen: ${page.url()}`);
  await page.screenshot({ path: `${uit}/inslepen-doorlezen-na.png` });

  // 300 bestanden met lange namen tegelijk (zoveel namen gingen op een werkplek niet in één bericht naar de server): de
  // eerste 250 meteen, de rest wacht (melding linksonder) en volgt vanzelf.
  await page.goto(`${basis}/a/${id}`); await page.waitForTimeout(1500);
  await page.setInputFiles('#overal-inlezen', Array.from({ length: 300 }, (_, i) => ({
    name: `${'lange-naam-'.repeat(18)}${String(i + 1).padStart(3, '0')}.pdf`, mimeType: 'application/pdf', buffer: Buffer.alloc(0),
  })));
  await page.waitForFunction(() => /van 250$/.test(document.querySelector('section.inleesvoortgang .iv-titel strong')?.textContent || ''), null, { timeout: 30000 })
    .catch(() => fouten.push('geen ronde van 250 na 300 bestanden'));
  await page.locator('.melding-kort', { hasText: '50 bestanden wachten' }).waitFor({ timeout: 5000 })
    .catch(async () => fouten.push(`geen melding dat er 50 wachten: ${(await page.locator('.melding-kort').allInnerTexts()).join(' ')}`));
  await page.screenshot({ path: `${uit}/inslepen-300-tijdens.png` });
  await page.waitForFunction(() => document.querySelector('section.inleesvoortgang.afgerond .iv-titel strong')?.textContent === '50 documenten binnen', null, { timeout: 240000 })
    .catch(async () => fouten.push(`de laatste 50 van de 300 kwamen niet: ${await titel().catch(() => 'geen kaart')}`));
  verwacht(await page.locator('.melding-kort').count() === 0, 'de melding over wachtende bestanden bleef staan');
  const laatste = (await kaart.locator('.iv-bestanden').textContent().catch(() => '')).replace(/\s+/g, ' ');
  verwacht(/is leeg/.test(laatste) && !/kon niet worden gelezen/.test(laatste), `lege bestanden niet als leeg gemeld: ${laatste.slice(0, 300)}`);
  await page.screenshot({ path: `${uit}/inslepen-300-na.png` });

  for (const f of fouten) console.log('FOUT', f);
  console.log(fouten.length === 0 ? 'Alles in orde.' : `${fouten.length} fout(en).`);
  await browser.close();
  process.exit(fouten.length === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });
