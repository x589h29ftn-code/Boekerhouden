// De startpagina (Administraties), Nieuwe administratie en Beheer op een wit vlak, zoals de pagina's in een
// administratie; geen afgekapte voorbeeldtekst in de velden; de naam op één regel; de acties op een regel achter één
// knop met menu (Archiveren, Uit archief halen, Verwijderen) die binnen de tabel blijft. Op 1600, 1366, 900 en 520
// breed, licht en donker.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/startpagina.js [map]   (met map: schermafbeeldingen)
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

// Elk zichtbaar veld met voorbeeldtekst: past die tekst in het veld (gemeten in het lettertype van het veld)?
async function voorbeeldteksten(page) {
  return page.evaluate(() => {
    const doek = document.createElement('canvas').getContext('2d');
    return [...document.querySelectorAll('input[placeholder], textarea[placeholder]')].filter(e => e.offsetParent && !e.value).flatMap(e => {
      const s = getComputedStyle(e, '::placeholder'); const v = getComputedStyle(e);
      doek.font = `${s.fontStyle} ${s.fontWeight} ${s.fontSize} ${s.fontFamily}`;
      const nodig = doek.measureText(e.placeholder).width;
      const ruimte = e.clientWidth - parseFloat(v.paddingLeft) - parseFloat(v.paddingRight);
      return nodig > ruimte + .5 ? [`"${e.placeholder}" (${Math.round(nodig)} px in ${Math.round(ruimte)} px)`] : [];
    });
  });
}

(async () => {
  const uit = process.argv[2]; const basis = 'http://localhost:5090'; const fouten = [];
  const meld = t => { fouten.push(t); console.log('FOUT:', t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: uit ? 2 : 1 });
  const foto = async naam => { if (uit) await page.screenshot({ path: `${uit}/${naam}.png` }); };
  page.on('pageerror', e => meld(e.message));
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")'); await page.waitForSelector('text=Je herstelcodes');
  for (const [nummer, naam] of [['2920', 'Voorbeeld Handel B.V.'], ['3101', 'Oude Klant B.V.'], ['3150', 'Bakkerij De Korenschoof V.O.F.']]) {
    await page.goto(basis + '/administraties/nieuw'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
    await page.fill('#klantnummer', nummer); await page.fill('#naam', naam); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
    await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); await page.waitForTimeout(500);
  }
  // De startpagina, met de gearchiveerde administraties erbij.
  const start = async () => {
    await page.goto(basis + '/'); await page.waitForSelector('table.administratielijst'); await page.waitForTimeout(1000);
    if (!await page.isChecked('#ook-gearchiveerd')) { await page.click('label[for=ook-gearchiveerd]'); await page.waitForTimeout(800); }
  };
  await start();
  // Het menu van een regel: pas bij aanwijzen, met de keuzes helemaal in beeld; Escape sluit het.
  const menu = async (naam, keuze) => {
    const rij = page.locator('table.administratielijst tbody tr', { hasText: naam });
    await rij.hover(); await rij.locator('.regelmenu > button').click(); await page.waitForTimeout(300);
    const knoppen = await rij.locator('.regelmenu .menu button').allTextContents();
    for (const k of knoppen) {
      const knop = rij.locator('.regelmenu .menu button', { hasText: k });
      const zichtbaar = await knop.evaluate(e => { const r = e.getBoundingClientRect(); const x = r.left + r.width / 2, y = r.top + r.height / 2; return document.elementFromPoint(x, y) === e && y < innerHeight; });
      if (!zichtbaar) meld(`menu van ${naam}: "${k}" is niet helemaal te zien`);
    }
    if (keuze) await rij.locator('.regelmenu .menu button', { hasText: keuze }).click();
    return knoppen;
  };
  if (await page.locator('table.administratielijst .regelmenu').first().evaluate(e => getComputedStyle(e).opacity) !== '0') meld('de knop met het menu staat er al zonder aanwijzen');
  const keuzes = await menu('Voorbeeld Handel');
  if (keuzes.join('|') !== 'Archiveren|Verwijderen') meld(`menu: ${keuzes.join(', ')}`);
  await page.keyboard.press('Escape'); await page.waitForTimeout(300);
  if (await page.locator('.regelmenu .menu').count()) meld('Escape sluit het menu niet');
  await menu('Oude Klant', 'Archiveren'); await page.waitForTimeout(800);
  if (await page.locator('.regelmenu .menu').count()) meld('het menu blijft open na Archiveren');

  // Het witte vlak: de inhoud op een vlak met de kleur van het oppervlak, anders dan de achtergrond van de pagina.
  const vlak = async (wat, kiezer) => {
    const stand = await page.evaluate(k => {
      const e = document.querySelector(k); if (!e) return null;
      const s = getComputedStyle(e); const r = e.getBoundingClientRect();
      return { achter: s.backgroundColor, pagina: getComputedStyle(document.body).backgroundColor, rand: s.borderTopWidth, rechts: Math.round(r.right), breed: document.documentElement.clientWidth, over: document.documentElement.scrollWidth > document.documentElement.clientWidth };
    }, kiezer);
    if (!stand) { meld(`${wat}: geen wit vlak (${kiezer})`); return; }
    if (stand.achter === stand.pagina || stand.achter === 'rgba(0, 0, 0, 0)') meld(`${wat}: het vlak heeft de kleur van de pagina (${stand.achter})`);
    if (stand.over) meld(`${wat}: de pagina is breder dan het venster`);
    return stand;
  };
  const teksten = async wat => { for (const t of await voorbeeldteksten(page)) meld(`${wat}: voorbeeldtekst afgekapt: ${t}`); };
  const binnen = async wat => {
    // De status en de knop met het menu (bij aanwijzen) van de gearchiveerde administratie blijven binnen de kaart en
    // lopen niet in elkaar; elke naam op één regel, de hele naam in de tooltip.
    const rij = page.locator('table.administratielijst tbody tr', { hasText: 'Oude Klant' });
    await rij.hover(); await page.waitForTimeout(300);
    const stand = await rij.evaluate(r => {
      // Is de tabel breder dan de kaart, dan schuift hij binnen de kaart (te-breed): dan geldt de rand van de tabel.
      const kaartvlak = r.closest('.card'); const tabel = r.closest('table');
      const schuift = kaartvlak.classList.contains('te-breed') || kaartvlak.querySelector('.te-breed') !== null;
      const grens = (schuift ? tabel : kaartvlak).getBoundingClientRect();
      const delen = [...r.querySelectorAll('.status, .regelmenu > button')].map(e => ({ tekst: e.textContent.trim() || e.getAttribute('aria-label'), ...JSON.parse(JSON.stringify(e.getBoundingClientRect())) }));
      const namen = [...r.closest('tbody').querySelectorAll('td.naam')].map(td => {
        const a = td.querySelector('a'); const regel = parseFloat(getComputedStyle(a).lineHeight) || 20;
        return { naam: td.textContent.trim(), regels: Math.round(a.getBoundingClientRect().height / regel), breed: Math.round(td.getBoundingClientRect().width), titel: a.title };
      });
      return { grens: { left: grens.left, right: grens.right }, delen, namen, schuift, breder: tabel.getBoundingClientRect().right > kaartvlak.getBoundingClientRect().right + .5 };
    });
    for (const d of stand.delen) if (d.right > stand.grens.right + .5 || d.left < stand.grens.left - .5) meld(`${wat}: "${d.tekst}" valt buiten de tabel`);
    for (let i = 1; i < stand.delen.length; i++) if (stand.delen[i].left < stand.delen[i - 1].right + 6) meld(`${wat}: "${stand.delen[i - 1].tekst}" en "${stand.delen[i].tekst}" staan tegen elkaar`);
    for (const n of stand.namen) {
      if (n.regels !== 1) meld(`${wat}: ${n.naam} staat op ${n.regels} regels`);
      if (n.breed < 160) meld(`${wat}: de kolom Naam is maar ${n.breed} px breed`);
      if (!n.titel.startsWith(n.naam)) meld(`${wat}: de tooltip van ${n.naam} is "${n.titel}"`);
    }
    if (stand.breder && !stand.schuift) meld(`${wat}: de tabel is breder dan de kaart en schuift niet`);
    if (stand.breder && breedteNu >= 1280) meld(`${wat}: de tabel past niet op ${breedteNu} breed`);
  };

  let breedteNu = 1600;
  for (const [breedte, hoogte] of [[1600, 1000], [1366, 768], [900, 900], [520, 900]]) {
    breedteNu = breedte;
    await page.setViewportSize({ width: breedte, height: hoogte }); await start();
    await vlak(`start ${breedte}`, '.startinhoud'); await teksten(`start ${breedte}`);
    if (breedte >= 900) await binnen(`start ${breedte}`);
    await foto(`start-${breedte}`);
  }
  await page.setViewportSize({ width: 1600, height: 1000 });

  // Een gearchiveerde administratie: uit het archief halen in plaats van archiveren.
  await start();
  const archief = await menu('Oude Klant');
  if (archief.join('|') !== 'Uit archief halen|Verwijderen') meld(`menu gearchiveerd: ${archief.join(', ')}`);
  await foto('start-menu');
  await page.keyboard.press('Escape'); await page.waitForTimeout(300);

  // Zoeken: de lijst wordt korter, de voorbeeldtekst komt terug na wissen.
  await start();
  await page.fill('.zoek-administraties', 'korenschoof'); await page.waitForTimeout(800);
  if (await page.locator('table.administratielijst tbody tr').count() !== 1) meld('zoeken: niet één administratie bij "korenschoof"');
  await page.fill('.zoek-administraties', ''); await page.waitForTimeout(800);

  await page.goto(basis + '/administraties/nieuw'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await vlak('nieuw', '.startinhoud'); await teksten('nieuw'); await foto('nieuw');
  for (const pad of ['instellingen', 'btw', 'wijzigingslog', 'gebruikers']) {
    await page.goto(`${basis}/beheer/${pad}`); await page.waitForSelector('.beheer-inhoud h1, .beheer-inhoud table, .beheer-inhoud form'); await page.waitForTimeout(800);
    await vlak(`beheer ${pad}`, '.beheer-inhoud'); await teksten(`beheer ${pad}`);
    if (pad === 'instellingen') await foto('beheer-instellingen');
  }

  // Donker: het vlak in de donkere kleur van het oppervlak.
  await page.evaluate(() => localStorage.setItem('thema', 'donker')); await start();
  const donker = await vlak('donker', '.startinhoud');
  if (donker && donker.achter === 'rgb(255, 255, 255)') meld('donker: het vlak is wit');
  await foto('start-donker');
  await page.evaluate(() => localStorage.setItem('thema', 'licht'));

  console.log(fouten.length ? `${fouten.length} fouten` : 'Alles in orde');
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
