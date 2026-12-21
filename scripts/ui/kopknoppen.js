// De knoppen in de kop van de pagina's: overal even hoog, één knop met een menu bij Bank (Afschrift inlezen, met
// PDF omzetten in het menu, zoals Facturen inlezen bij inkoop), Nieuw… rechtsboven bij Relaties, Rekeningschema en
// Regels, en de tabbladen bij Bank grijs zoals bij Inkoop.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/kopknoppen.js [map]   (met map: een PNG per pagina; met
// BANKPDF=pad/naar/afschrift.pdf ook PDF omzetten via het menu)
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
  const uit = process.argv[2]; const basis = 'http://localhost:5090'; const fouten = [];
  const meld = t => { fouten.push(t); console.log('FOUT:', t); };
  const browser = await chromium.launch(); const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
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

  // De knoppen rechts in de kop (naast de titel), zonder de knoppen in een menu dat openstaat. Van een paar (Activa,
  // Activastaat) telt de bak eromheen: die is zo hoog als een knop.
  const kopknoppen = () => page.evaluate(() => {
    const kop = document.querySelector('.paginakop')?.parentElement; if (!kop) return null;
    return [...kop.querySelectorAll('.btn')].filter(b => !b.closest('.menu') && b.offsetParent)
      .map(b => ({ tekst: (b.textContent || b.getAttribute('aria-label') || '').trim().replace(/\s+/g, ' ').slice(0, 30), hoogte: Math.round((b.closest('.btn-group') || b).getBoundingClientRect().height) }));
  });
  // Even hoog als Facturen inlezen bij inkoop en Nieuw bij de vaste activa.
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1300);
  const maat = (await kopknoppen()).find(k => k.tekst === 'Facturen inlezen')?.hoogte;
  for (const p of ['activa', 'bank', 'relaties', 'rekeningschema', 'regels']) {
    await page.goto(`${basis}/a/${id}/${p}`); await page.waitForTimeout(1300);
    const knoppen = await kopknoppen();
    if (!knoppen?.length) { meld(`${p}: geen knoppen in de kop`); continue; }
    for (const k of knoppen) if (k.hoogte !== maat) meld(`${p}: ${k.tekst} is ${k.hoogte} hoog, Facturen inlezen ${maat}`);
    if (uit) await page.screenshot({ path: `${uit}/kop-${p}.png` });
  }

  // Bank: één knop met een menu; de tweede keuze zet een PDF om, het bestandsveld staat buiten het menu.
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1300);
  if (await page.locator('.paginakop ~ .splitsknop label[for=afschriften]').count() !== 1) meld('bank: geen splitsknop met Afschrift inlezen in de kop');
  if (await page.locator('.paginakop ~ label[for=bankpdf], .paginakop ~ .btn').count() > 0) meld('bank: nog een losse knop naast Afschrift inlezen');
  await page.click('.splitsknop button[aria-label="Meer manieren om in te lezen"]'); await page.waitForTimeout(300);
  const keuzes = await page.locator('.splitsknop .menu .menuregel').evaluateAll(l => l.map(e => `${e.getAttribute('for')}:${e.childNodes[0].textContent.trim()}`));
  if (keuzes.join('|') !== 'afschriften:Afschrift inlezen|bankpdf:PDF omzetten') meld(`bank: menu ${keuzes.join('|')}`);
  if (uit) await page.screenshot({ path: `${uit}/kop-bank-menu.png` });
  const kiezer = page.waitForEvent('filechooser', { timeout: 3000 }).catch(() => null);
  await page.click('.splitsknop .menu label[for=bankpdf]');
  const keuze = await kiezer;
  if (!keuze) meld('bank: PDF omzetten opent geen bestandskeuze');
  else if (process.env.BANKPDF) {
    // Met een PDF-afschrift (BANKPDF=pad): het omzetten loopt door nu het menu dicht is.
    await keuze.setFiles(process.env.BANKPDF);
    await page.waitForSelector('text=MT940 downloaden', { timeout: 15000 }).catch(() => meld('bank: PDF niet omgezet'));
    if (uit) await page.screenshot({ path: `${uit}/kop-bank-pdf-omgezet.png` });
  }
  await page.waitForTimeout(300);
  if (await page.locator('.splitsknop .menu').count() !== 0) meld('bank: menu blijft open na kiezen');
  if (await page.locator('#bankpdf').count() !== 1) meld('bank: bestandsveld bankpdf weg');

  // Tabbladen bij Bank zoals bij Inkoop: niet gekozen grijs, gekozen donker.
  const kleuren = sel => page.evaluate(s => [...document.querySelectorAll(s)].map(e => ({ actief: e.classList.contains('active'), kleur: getComputedStyle(e).color, maat: getComputedStyle(e).fontSize })), sel);
  const bank = await kleuren('.werklijsten .nav-link');
  await page.goto(`${basis}/a/${id}/inkoop`); await page.waitForTimeout(1300);
  const inkoop = await kleuren('.paginatabs .nav-link');
  for (const soort of [false, true]) {
    const b = bank.find(t => t.actief === soort), i = inkoop.find(t => t.actief === soort);
    if (!b || !i) { meld(`tabbladen: ${soort ? 'gekozen' : 'niet gekozen'} ontbreekt`); continue; }
    if (b.kleur !== i.kleur || b.maat !== i.maat) meld(`tabbladen ${soort ? 'gekozen' : 'niet gekozen'}: bank ${b.kleur} ${b.maat}, inkoop ${i.kleur} ${i.maat}`);
  }

  // Nieuw… rechtsboven; de knop opent het formulier, en bij Regels een leeg formulier ook als er net een regel openstond.
  for (const [p, tekst, veld] of [['relaties', 'Nieuwe relatie', '#naam'], ['rekeningschema', 'Nieuwe rekening', '#nummer'], ['regels', 'Nieuwe regel', '#naam']]) {
    await page.goto(`${basis}/a/${id}/${p}`); await page.waitForTimeout(1300);
    const knop = page.locator(`.paginakop ~ button:has-text("${tekst}")`);
    if (await knop.count() !== 1) { meld(`${p}: ${tekst} niet in de kop`); continue; }
    if (await page.locator(`.uitklapknop`).count() !== 0) meld(`${p}: nog een knop boven de lijst`);
    if (await page.locator(veld).count() !== 0) meld(`${p}: formulier al open`);
    await knop.click(); await page.waitForTimeout(400);
    if (await page.locator(`.uitklapformulier ${veld}`).count() !== 1) meld(`${p}: ${tekst} opent het formulier niet`);
    if (uit) await page.screenshot({ path: `${uit}/kop-${p}-open.png` });
    await page.click('.uitklapformulier button:has-text("Sluiten")'); await page.waitForTimeout(300);
    if (await page.locator(veld).count() !== 0) meld(`${p}: Sluiten sluit het formulier niet`);
  }
  // Lege staat van Relaties en Regels: een knop om te beginnen, weg zolang het formulier openstaat.
  for (const [p, tekst] of [['relaties', 'Nieuwe relatie'], ['regels', 'Nieuwe regel']]) {
    await page.goto(`${basis}/a/${id}/${p}`); await page.waitForTimeout(1300);
    if (await page.locator('.leeg-blok').count() !== 1) { meld(`${p}: geen lege staat`); continue; }
    const leeg = page.locator(`.leeg-blok button:has-text("${tekst}")`);
    if (await leeg.count() !== 1) { meld(`${p}: geen knop in de lege staat`); continue; }
    await leeg.click(); await page.waitForTimeout(400);
    if (await page.locator('.uitklapformulier #naam').count() !== 1) meld(`${p}: knop in de lege staat opent niets`);
    if (await leeg.count() !== 0) meld(`${p}: knop in de lege staat blijft staan bij een open formulier`);
    await page.click('.uitklapformulier button:has-text("Sluiten")'); await page.waitForTimeout(400);
    if (await leeg.count() !== 1) meld(`${p}: knop in de lege staat komt niet terug na Sluiten`);
  }

  console.log(fouten.length === 0 ? 'Alles in orde.' : `${fouten.length} fouten.`);
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
