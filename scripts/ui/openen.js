// Bestanden openen vanuit Windows (dubbelklik, Openen met): de Windows-app geeft ze met window.siferOpen aan de pagina
// (openen.js in de app). Sifer navigeert nooit zelf weg: een auditfile wordt een nieuwe administratie via de knop in de
// melding; een document gaat via "overal inlezen" op elke pagina, ook op een pagina met een eigen sleepvlak en op een
// half ingevulde factuur (die blijft staan); zonder administratie of in een gearchiveerde administratie wacht het met een
// melding die blijft staan (met Verwerpen); twee leveringen kort na elkaar gaan na elkaar; bestanden in stukken en te
// grote bestanden; losgelaten waar geen sleepvlak is, of terwijl een ander bestandsveld bezig is (geen tweede ronde);
// binnengekomen in de ene administratie en daarna naar een andere: eerst de vraag. F5 en Ctrl+R laden niet opnieuw (het
// script van de Windows-app).
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/openen.js <auditfile.xaf> [map voor schermafbeeldingen]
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
  const auditfile = process.argv[2];
  const schermen = process.argv[3];
  if (schermen) fs.mkdirSync(schermen, { recursive: true });
  const browser = await chromium.launch();
  const context = await browser.newContext({ viewport: { width: 1400, height: 900 } });
  const page = await context.newPage();
  const fouten = []; const meld = t => { fouten.push(t); console.log('FOUT: ' + t); };
  page.on('pageerror', e => meld('console: ' + e.message));
  const basis = 'http://localhost:5090';
  const cs = fs.readFileSync(path.resolve(__dirname, '../../src/Boekerhouden.Administratie.Windows/Vensterstijl.cs'), 'utf8');
  await context.addInitScript(cs.split('private const string Script = """')[1].split('""";')[0]);
  const fictief = path.resolve(__dirname, '../../tests/Fictief/administratie');
  const open = (naam, pad) => page.evaluate(([n, i]) => window.siferOpen([{ naam: n, inhoud: i }]), [naam, fs.readFileSync(pad).toString('base64')]);
  const foto = async naam => { if (schermen) await page.screenshot({ path: path.join(schermen, `openen-${naam}.png`) }); };
  const kaart = page.locator('section.inleesvoortgang');
  const pad = () => page.url().replace(basis, '');
  async function melding() {
    // De melding linksonder (wachten, niet ingelezen) of de voortgang van het inlezen rechtsonder.
    for (let t = 0; t < 20; t++) {
      await page.waitForTimeout(500);
      const m = (await page.locator('.melding-kort, section.inleesvoortgang.afgerond').allInnerTexts()).join(' | ').replace(/\s+/g, ' ');
      if (m) return m;
    }
    return '';
  }
  async function klaar() {
    await page.waitForSelector('section.inleesvoortgang.afgerond', { timeout: 60000 }).catch(() => meld('de voortgang werd niet afgerond'));
    await page.waitForTimeout(500);
    return (await kaart.allInnerTexts()).join(' ').replace(/\s+/g, ' ');
  }
  async function sluitKaart() {
    if (await kaart.count()) { await kaart.locator('button[aria-label=Sluiten]').click().catch(() => {}); await page.waitForTimeout(400); }
  }
  // Loslaten zoals de browser het doet: dragover en drop met bestanden, op een plek waar geen sleepvlak ligt.
  async function loslaten(naam, bestandspad) {
    const inhoud = fs.readFileSync(bestandspad).toString('base64');
    return page.evaluate(([n, i]) => {
      const tekst = atob(i); const bytes = new Uint8Array(tekst.length);
      for (let k = 0; k < tekst.length; k++) bytes[k] = tekst.charCodeAt(k);
      const dt = new DataTransfer(); dt.items.add(new File([bytes], n));
      const doel = document.querySelector('h1') || document.body;
      const over = new DragEvent('dragover', { dataTransfer: dt, bubbles: true, cancelable: true });
      doel.dispatchEvent(over);
      doel.dispatchEvent(new DragEvent('drop', { dataTransfer: dt, bubbles: true, cancelable: true }));
      return { tegengehouden: over.defaultPrevented };
    }, [naam, inhoud]);
  }

  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');

  // 1. Een auditfile op de startpagina: geen sprong, maar een melding met een knop; pas na de klik een nieuwe administratie.
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await open('voorbeeld.xaf', auditfile);
  const m1 = await melding();
  console.log('1. auditfile: ' + m1);
  if (!m1.includes('Van auditfile voorbeeld.xaf een nieuwe administratie maken?')) meld('geen vraag bij de auditfile');
  await page.waitForTimeout(1500);
  if (pad() !== '/') meld('de startpagina navigeerde zelf weg: ' + pad());
  await foto('1-auditfile');
  await page.click('.melding-kort button:has-text("Nieuwe administratie")');
  await page.waitForURL(/\/a\/[0-9a-f-]{36}/, { timeout: 120000 }).catch(() => meld('de auditfile werd geen administratie'));
  const id = page.url().split('/a/')[1]?.split(/[/?#]/)[0];
  console.log('   na de klik: ' + pad());
  await page.waitForTimeout(1500);
  if (await page.locator('.melding-kort.blijvend').count()) meld('de melding bleef staan na het inlezen');

  // Een tweede administratie (voor 10b: een bestand dat in een andere administratie binnenkwam).
  await page.goto(basis + '/administraties/nieuw'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Tweede Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/);
  const tweede = page.url().split('/a/')[1]?.split(/[/?#]/)[0];

  // 2. Een afschrift op de kolommenbalans: overal inlezen (deze administratie heeft die rekening niet: dezelfde melding als bij slepen).
  await page.goto(`${basis}/a/${id}/kolommenbalans`); await page.waitForTimeout(1500);
  await open('ing-2026-03.mt940', path.join(fictief, 'ing-2026-03.mt940'));
  const m2 = await melding();
  console.log('2. afschrift: ' + m2);
  if (!m2.includes('ing-2026-03.mt940')) meld('het afschrift kwam niet bij overal inlezen');
  await sluitKaart();

  // 3. Een e-factuur op Inkoop (eigen sleepvlak): de pagina blijft staan en de lijst toont hem.
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1500);
  await open('belnet-2026-0411.xml', path.join(fictief, 'belnet-2026-0411.xml'));
  const m3 = await klaar();
  console.log('3. e-factuur op inkoop: ' + pad() + ' ' + m3);
  if (!/belnet-2026-0411\.xml inkoop ·/.test(m3)) meld('de e-factuur kwam niet in inkoop');
  if (!pad().endsWith('/inkoop')) meld('inkoop navigeerde weg: ' + pad());
  await page.waitForSelector('text=BN-2026-0411', { timeout: 10000 }).catch(() => meld('de lijst van inkoop toont de nieuwe factuur niet'));
  await sluitKaart();

  // 4. Een half ingevulde verkoopfactuur (detailpagina): blijft staan met wat er is ingevuld; het bestand komt toch binnen.
  await page.goto(`${basis}/a/${id}/verkoop/nieuw`); await page.waitForTimeout(2500);
  const tekstveld = page.locator('.administratie-inhoud textarea').first();
  await tekstveld.fill('Halverwege ingevuld, nog niet bewaard');
  await open('jansen-2026-114.txt', path.join(fictief, 'jansen-2026-114.txt'));
  const m4 = await klaar();
  console.log('4. op een nieuwe verkoopfactuur: ' + pad() + ' ' + m4);
  if (!pad().endsWith('/verkoop/nieuw')) meld('de half ingevulde factuur werd verlaten: ' + pad());
  if ((await tekstveld.inputValue()) !== 'Halverwege ingevuld, nog niet bewaard') meld('wat er was ingevuld, is weg');
  if (!m4.includes('jansen-2026-114.txt')) meld('het bestand kwam niet binnen op de verkoopfactuur');
  await foto('4-verkoopfactuur');
  await sluitKaart();

  // 5. Twee leveringen kort na elkaar (twee keer Openen met): na elkaar ingelezen, geen fout, niets kwijt.
  await page.goto(`${basis}/a/${id}/journaal`); await page.waitForTimeout(1500);
  await page.evaluate(([a, b]) => { window.siferOpen([{ naam: 'abn-2026-03.sta', inhoud: a }]); window.siferOpen([{ naam: 'rabo-2026-03.swi', inhoud: b }]); },
    [fs.readFileSync(path.join(fictief, 'abn-2026-03.sta')).toString('base64'), fs.readFileSync(path.join(fictief, 'rabo-2026-03.swi')).toString('base64')]);
  await page.waitForFunction(() => {
    const k = document.querySelector('section.inleesvoortgang.afgerond');
    return k && k.textContent.includes('abn-2026-03.sta') && k.textContent.includes('rabo-2026-03.swi') && !document.querySelector('.melding-kort.blijvend');
  }, null, { timeout: 60000 }).catch(async () => meld('twee leveringen kort na elkaar: ' + (await page.locator('.melding-kort, section.inleesvoortgang').allInnerTexts()).join(' | ')));
  if (await page.locator('text=Er ging iets mis').count()) meld('twee leveringen kort na elkaar gaven een fout');
  console.log('5. twee kort na elkaar: ' + pad() + ' ' + (await kaart.allInnerTexts()).join(' ').replace(/\s+/g, ' '));
  if (!pad().endsWith('/journaal')) meld('de pagina navigeerde weg na twee leveringen: ' + pad());
  await sluitKaart();

  // 6. In stukken (zoals de Windows-app grote bestanden geeft), en een te groot bestand: in de melding, met Sluiten.
  const stuk = fs.readFileSync(path.join(fictief, 'belnet-2026-0411.xml'));
  await page.evaluate(([a, b]) => {
    window.siferDeel('k1', a); window.siferDeel('k1', b);
    window.siferOpen([{ naam: 'belnet-in-stukken.xml', sleutel: 'k1', grootte: 1 }, { naam: 'groot.pdf', reden: 'groot.pdf is groter dan 20 MB en is niet ingelezen.' }]);
  }, [stuk.subarray(0, 600).toString('base64'), stuk.subarray(600).toString('base64')]);
  const m6 = await klaar();
  const m6b = (await page.locator('.melding-kort.blijvend').allInnerTexts()).join(' ');
  console.log('6. in stukken: ' + m6 + ' | ' + m6b.replace(/\s+/g, ' '));
  if (!/belnet-in-stukken\.xml.*al ingelezen/.test(m6)) meld('het bestand in stukken kwam niet goed binnen');
  if (!m6b.includes('groot.pdf is groter dan 20 MB')) meld('het te grote bestand wordt niet gemeld');
  await page.click('.melding-kort button:has-text("Sluiten")').catch(() => meld('geen Sluiten bij het te grote bestand'));
  await page.waitForTimeout(300);
  if (await page.locator('.melding-kort.blijvend').count()) meld('de melding sluit niet');
  await sluitKaart();

  // 7. Loslaten op een detailpagina zonder sleepvlak: niet de browser het bestand laten openen, maar inlezen.
  await page.goto(`${basis}/a/${id}/verkoop/nieuw`); await page.waitForTimeout(2500);
  const los = await loslaten('camt053-2026-04.xml', path.join(fictief, 'camt053-2026-04.xml'));
  const m7 = await klaar();
  console.log('7. losgelaten op een detailpagina: ' + JSON.stringify(los) + ' ' + pad() + ' ' + m7);
  if (!los.tegengehouden) meld('de browser zou het losgelaten bestand openen');
  if (!m7.includes('camt053-2026-04.xml') || !pad().endsWith('/verkoop/nieuw')) meld('het losgelaten bestand kwam niet binnen');
  await sluitKaart();

  // 7b. Loslaten terwijl het sleepvlak van Inkoop nog bezig is: niet kwijt, maar daarna in hetzelfde sleepvlak.
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1500);
  await page.setInputFiles('#bestanden', [path.join(fictief, 'foto-bon-bouwmarkt.jpg'), path.join(fictief, 'scan-kantoorvakhandel.png')]);
  await page.waitForFunction(() => document.getElementById('bestanden')?.disabled, null, { timeout: 10000 }).catch(() => meld('inkoop werd niet bezig'));
  const los7b = await loslaten('jansen-2026-114.txt', path.join(fictief, 'jansen-2026-114.txt'));
  await page.waitForTimeout(400);
  const m7b = (await page.locator('.melding-kort.blijvend').allInnerTexts().catch(() => [])).join(' ');
  await page.waitForFunction(() => {
    const k = document.querySelector('section.inleesvoortgang.afgerond');
    return k && k.textContent.includes('jansen-2026-114.txt') && !document.querySelector('.melding-kort.blijvend');
  }, null, { timeout: 90000 }).catch(() => meld('het bestand dat tijdens het inlezen werd losgelaten, kwam niet binnen'));
  console.log('7b. losgelaten tijdens het inlezen: ' + JSON.stringify(los7b) + ' ' + m7b.replace(/\s+/g, ' ') + ' -> ' + pad() + ' ' + (await kaart.allInnerTexts()).join(' ').replace(/\s+/g, ' '));
  if (!los7b.tegengehouden) meld('de browser zou het tijdens het inlezen losgelaten bestand openen');
  if (!pad().endsWith('/inkoop')) meld('inkoop navigeerde weg na loslaten tijdens het inlezen: ' + pad());
  await sluitKaart();

  // 7c. Terwijl een ander bestandsveld op de pagina bezig is (overal inlezen met bestanden uit Windows): geen rand op het
  // sleepvlak van Inkoop, en wat er wordt losgelaten begint geen tweede ronde, maar wacht en gaat daarna naar Inkoop.
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1500);
  await page.evaluate(() => { document.getElementById('overal-inlezen').disabled = true; });
  const rand7c = await page.evaluate(() => {
    const dt = new DataTransfer(); dt.items.add(new File(['x'], 'x.pdf'));
    document.documentElement.dispatchEvent(new DragEvent('dragenter', { dataTransfer: dt, bubbles: true, cancelable: true }));
    const rand = !!document.querySelector('.paginasleep.sleept');
    document.documentElement.dispatchEvent(new DragEvent('drop', { dataTransfer: new DataTransfer(), bubbles: true, cancelable: true }));
    return rand;
  });
  const los7c = await loslaten('foto-bon-bouwmarkt.jpg', path.join(fictief, 'foto-bon-bouwmarkt.jpg'));
  await page.waitForTimeout(800);
  const m7c = (await page.locator('.melding-kort.blijvend').allInnerTexts()).join(' ');
  const tweedeRonde = await kaart.count();
  await page.evaluate(() => { document.getElementById('overal-inlezen').disabled = false; });
  const m7c2 = await klaar();
  console.log('7c. losgelaten terwijl overal inlezen bezig is: rand ' + rand7c + ', ' + JSON.stringify(los7c) + ' ' + m7c.replace(/\s+/g, ' ') + ' -> ' + pad() + ' ' + m7c2);
  if (rand7c) meld('de rand van het sleepvlak verscheen terwijl een ander bestandsveld bezig was');
  if (tweedeRonde) meld('loslaten begon een tweede ronde naast de lopende');
  if (!los7c.tegengehouden || !m7c.includes('foto-bon-bouwmarkt.jpg wacht tot het inlezen klaar is')) meld('het losgelaten bestand wachtte niet');
  if (!m7c2.includes('foto-bon-bouwmarkt.jpg') || !pad().endsWith('/inkoop')) meld('het losgelaten bestand kwam daarna niet in inkoop');
  await sluitKaart();

  // 8. Zonder administratie: wachten met een melding die blijft staan, en inlezen zodra er een administratie open is.
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await open('abn-2026-03.sta', path.join(fictief, 'abn-2026-03.sta'));
  await page.waitForTimeout(6000);
  const m8 = (await page.locator('.melding-kort.blijvend').allInnerTexts()).join(' ');
  console.log('8. startpagina: ' + m8.replace(/\s+/g, ' '));
  if (!m8.includes('klaar om in te lezen: open een administratie') || !(await page.locator('.melding-kort.blijvend').isVisible())) meld('geen (blijvende) melding op de startpagina');
  await foto('8-startpagina');
  await page.click(`a[href="/a/${id}"]`);
  const m8b = await klaar();
  console.log('   na openen: ' + m8b);
  if (!m8b.includes('abn-2026-03.sta') || await page.locator('.melding-kort.blijvend').count()) meld('het wachtende bestand werd niet ingelezen');
  await sluitKaart();

  // 9. Verwerpen: het bestand komt daarna nergens meer binnen.
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await open('rabo-2026-03.swi', path.join(fictief, 'rabo-2026-03.swi'));
  await page.click('.melding-kort button:has-text("Verwerpen")');
  await page.click(`a[href="/a/${id}"]`); await page.waitForTimeout(3000);
  if (await kaart.count()) meld('een verworpen bestand werd toch ingelezen');
  console.log('9. verworpen: ' + ((await kaart.count()) ? 'ingelezen' : 'niet ingelezen'));

  // 10. Een gearchiveerde administratie (alleen inzien): geen sprong terug naar het overzicht, maar de reden.
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.locator('tr', { hasText: 'Afdruk Handel' }).locator('.regelmenu > button').click({ force: true });
  await page.locator('tr', { hasText: 'Afdruk Handel' }).locator('.regelmenu .menu button', { hasText: 'Archiveren' }).click();
  await page.waitForTimeout(1000);
  await page.goto(`${basis}/a/${id}/journaal`); await page.waitForTimeout(1500);
  await open('ing-2026-03.mt940', path.join(fictief, 'ing-2026-03.mt940'));
  await page.waitForTimeout(1500);
  await page.click(`a.zijmenu-link[href="/a/${id}/grootboek"]`).catch(() => {});
  await page.waitForTimeout(1500);
  const m10 = (await page.locator('.melding-kort.blijvend').allInnerTexts()).join(' ');
  console.log('10. gearchiveerd: ' + pad() + ' ' + m10.replace(/\s+/g, ' '));
  if (!pad().endsWith('/grootboek')) meld('de gearchiveerde administratie sprong terug: ' + pad());
  if (!m10.includes('kan hier niet worden ingelezen: deze administratie is gearchiveerd')) meld('geen reden bij een gearchiveerde administratie');
  await foto('10-gearchiveerd');
  await page.click('.melding-kort button:has-text("Verwerpen")');
  await page.waitForTimeout(300);
  if (await page.locator('.melding-kort.blijvend').count()) meld('Verwerpen haalt de melding niet weg');
  // Loslaten mag hier niet: de browser opent het bestand niet, en het komt ook niet in de rij.
  const los10 = await loslaten('ing-2026-03.mt940', path.join(fictief, 'ing-2026-03.mt940'));
  await page.waitForTimeout(800);
  if (!los10.tegengehouden || await page.locator('.melding-kort.blijvend').count()) meld('loslaten in een gearchiveerde administratie: ' + JSON.stringify(los10));

  // 10b. Binnengekomen in deze (gearchiveerde) administratie, daarna met de wisselaar naar een andere: daar niet vanzelf
  // ingelezen (bijv. automatisch geboekt in de verkeerde administratie), maar eerst de vraag; pas na de klik ingelezen.
  await open('abn-2026-03.sta', path.join(fictief, 'abn-2026-03.sta'));
  await page.waitForTimeout(1000);
  await page.click('.wisselaar-knop');
  await page.click('.wisselaar-item:has-text("Tweede Handel")');
  await page.waitForURL(new RegExp(`/a/${tweede}/grootboek`)).catch(() => meld('de wisselaar ging niet naar de tweede administratie'));
  await page.waitForTimeout(3000);
  const m10b = (await page.locator('.melding-kort.blijvend').allInnerTexts()).join(' ');
  const vanzelf = await kaart.count();
  console.log('10b. naar een andere administratie: ' + pad() + ' ' + m10b.replace(/\s+/g, ' '));
  if (vanzelf) meld('het bestand werd zonder vragen in de andere administratie ingelezen');
  if (!/abn-2026-03\.sta is geopend in .*Afdruk Handel/.test(m10b)) meld('geen vraag bij een bestand uit een andere administratie');
  await foto('10b-andere-administratie');
  await page.click('.melding-kort button:has-text("Inlezen in deze administratie")').catch(() => meld('geen knop Inlezen in deze administratie'));
  const m10c = await klaar();
  console.log('    na de klik: ' + pad() + ' ' + m10c);
  if (!m10c.includes('abn-2026-03.sta') || !pad().startsWith(`/a/${tweede}/`)) meld('na de klik niet in de andere administratie ingelezen');
  if (await page.locator('.melding-kort.blijvend').count()) meld('de vraag bleef staan na het inlezen');
  await sluitKaart();
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.check('text=Ook gearchiveerd').catch(() => {});
  await page.waitForTimeout(800);
  await page.locator('tr', { hasText: 'Afdruk Handel' }).locator('.regelmenu > button').click({ force: true }).catch(() => {});
  await page.locator('tr', { hasText: 'Afdruk Handel' }).locator('.regelmenu .menu button', { hasText: 'Uit archief halen' }).click().catch(() => {});

  // 11. F5 en Ctrl+R laden de app niet opnieuw.
  await page.evaluate(() => { window.__merk = 1; });
  await page.keyboard.press('F5'); await page.keyboard.press('Control+r'); await page.waitForTimeout(1500);
  if ((await page.evaluate(() => window.__merk)) !== 1) meld('F5 of Ctrl+R laadt de pagina opnieuw');

  console.log(fouten.length === 0 ? 'Alles goed.' : `${fouten.length} fouten.`);
  await browser.close();
  process.exit(fouten.length === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });
