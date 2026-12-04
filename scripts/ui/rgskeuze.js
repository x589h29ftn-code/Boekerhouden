// Rekeningschema: het RGS-werkboek inlezen (Beheer), dan een RGS-code zoeken en kiezen, een andere code typen, en een
// margegroep kiezen en nieuw toevoegen; ook snel typen zonder dat er letters wegvallen.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/rgskeuze.js <map> <RGS-werkboek.xlsx>   (bijv. het uittreksel uit
// de tests: BOEKERHOUDEN_RGS_UITTREKSEL, of het echte werkboek)
const { chromium } = require('playwright');
const crypto = require('crypto');
function totp(s) { const a='ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits=''; for (const c of s.replace(/\s/g,'').toUpperCase()) bits+=a.indexOf(c).toString(2).padStart(5,'0'); const b=[]; for (let i=0;i+8<=bits.length;i+=8) b.push(parseInt(bits.slice(i,i+8),2)); const t=Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now()/30000))); const h=crypto.createHmac('sha1',Buffer.from(b)).update(t).digest(); const o=h[h.length-1]&0xf; return (((h[o]&0x7f)<<24|h[o+1]<<16|h[o+2]<<8|h[o+3])%1000000).toString().padStart(6,'0'); }
(async () => {
  const uit = process.argv[2];
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: Number(process.env.W || 1366), height: 768 } });
  const fouten = []; const meld = t => { fouten.push(t); console.log('FOUT', t); };
  page.on('pageerror', e => meld('console: ' + e.message));
  const basis = 'http://localhost:5090';
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.fill('#naam', 'Schema Handel B.V.'); await page.selectOption('#schema', 'Sifer'); await page.click('text=Aanmaken');
  await page.waitForURL(/\/a\/[0-9a-f-]+\/instellingen$/); const id = page.url().split('/a/')[1].split('/')[0];
  // Het RGS-werkboek inlezen bij de kantoorinstellingen.
  await page.goto(`${basis}/beheer/instellingen`); await page.waitForTimeout(1500);
  console.log('RGS voor:', (await page.locator('text=Niet ingelezen').count()) ? 'niet ingelezen' : '?');
  await page.setInputFiles('#rgswerkboek', process.argv[3]); await page.waitForTimeout(2500);
  const rgsStand = await page.locator('.formulierblok', { hasText: 'RGS-werkboek' }).textContent();
  console.log('RGS na:', rgsStand.replace(/\s+/g, ' ').trim());
  if (!/RGS 3\.8 · \d+ codes/.test(rgsStand)) meld('werkboek niet ingelezen: ' + rgsStand);
  await page.screenshot({ path: `${uit}/rgs-ingelezen.png` });
  await page.goto(`${basis}/a/${id}/rekeningschema`); await page.waitForTimeout(2000);
  // Rekening 4300 bewerken: RGS-code zoeken.
  await page.locator('tbody tr', { hasText: 'Kantoorbenodigdheden' }).first().click(); await page.waitForTimeout(600);
  const rij = page.locator('tr.bewerken');
  const rgsKnop = rij.locator('.zoekkeuze-knop[aria-label="RGS-code"]');
  console.log('RGS nu:', (await rgsKnop.textContent()).trim());
  await rgsKnop.click(); await page.waitForTimeout(400);
  const alle = await page.locator('.zoekkeuze-lijst li[role=option]').count();
  console.log('RGS-keuzes (resultaat):', alle);
  if (alle < 60) meld(`maar ${alle} RGS-codes in de lijst`);
  if (await page.locator('.zoekkeuze-lijst li[role=option]').filter({ hasText: /^B/ }).count()) meld('balanscodes bij een resultaatrekening');
  await page.screenshot({ path: `${uit}/rgs-open.png` });
  const paneel = await page.locator('.zoekkeuze-paneel').boundingBox();
  const vp = page.viewportSize();
  if (paneel.x + paneel.width > vp.width + 1) meld(`RGS-paneel valt rechts buiten beeld (${Math.round(paneel.x + paneel.width)} > ${vp.width})`);
  await page.keyboard.type('telefoon'); await page.waitForTimeout(400);
  const treffers = await page.locator('.zoekkeuze-lijst li[role=option]').allTextContents();
  console.log('"telefoon":', treffers.slice(0, 4));
  await page.screenshot({ path: `${uit}/rgs-zoeken.png` });
  await page.keyboard.press('Enter'); await page.waitForTimeout(400);
  const gekozen = (await rgsKnop.textContent()).trim();
  if (!gekozen.startsWith('WBedKanTef') && !gekozen.startsWith('WBedKanTef')) meld(`na "telefoon" gekozen: ${gekozen}`);
  // Een code die niet in de lijst staat.
  await rgsKnop.click(); await page.waitForTimeout(300); await page.keyboard.type('WBedKanPor'); await page.waitForTimeout(300);
  const laatste = (await page.locator('.zoekkeuze-lijst li[role=option]').last().textContent()).trim();
  if (laatste !== 'Andere code: WBedKanPor') meld(`laatste regel bij een onbekende code: ${laatste}`);
  await page.locator('.zoekkeuze-lijst li', { hasText: 'Andere code' }).click(); await page.waitForTimeout(300);
  if ((await rgsKnop.textContent()).trim() !== 'WBedKanPor') meld('andere code niet overgenomen');
  // Terug naar WBedKanTef via zoeken op de code.
  await rgsKnop.click(); await page.waitForTimeout(300); await page.keyboard.type('wbedkantef'); await page.keyboard.press('Enter'); await page.waitForTimeout(300);
  // Margegroep: nieuw toevoegen.
  const mg = rij.locator('.zoekkeuze-knop[aria-label="Margegroep"]');
  await mg.click(); await page.waitForTimeout(300); await page.keyboard.type('Fietsen'); await page.waitForTimeout(300);
  await page.screenshot({ path: `${uit}/margegroep-nieuw.png` });
  const mgPaneel = await page.locator('.zoekkeuze-paneel').boundingBox();
  if (mgPaneel.x + mgPaneel.width > vp.width + 1) meld(`margegroep-paneel valt rechts buiten beeld (${Math.round(mgPaneel.x + mgPaneel.width)} > ${vp.width})`);
  await page.keyboard.press('Enter'); await page.waitForTimeout(300);
  if ((await mg.textContent()).trim() !== 'Fietsen') meld(`margegroep: ${(await mg.textContent()).trim()}`);
  await rij.locator('button:has-text("Opslaan")').click(); await page.waitForTimeout(1200);
  await page.screenshot({ path: `${uit}/na-opslaan.png` }); console.log("fouten op het scherm:", await page.locator(".foutmeldingen, .alert, .fout").allTextContents());
  const opgeslagen = page.locator('tbody tr', { hasText: 'Kantoorbenodigdheden' }).first();
  const tekst = await opgeslagen.textContent();
  if (!tekst.includes('WBedKanTef') || !tekst.includes('Fietsen')) meld(`na opslaan: ${tekst.replace(/\s+/g, ' ')}`);
  // Een andere rekening: Fietsen staat nu in de lijst om te kiezen.
  await page.locator('tbody tr', { hasText: 'Omzet leveringen' }).first().click(); await page.waitForTimeout(600);
  await page.locator('tr.bewerken .zoekkeuze-knop[aria-label="Margegroep"]').click(); await page.waitForTimeout(300);
  const groepen = await page.locator('.zoekkeuze-lijst li[role=option]').allTextContents();
  if (!groepen.includes('Fietsen')) meld(`margegroepen bij de volgende rekening: ${groepen.join(', ')}`);
  await page.screenshot({ path: `${uit}/margegroep-kiezen.png` });
  // Nieuwe rekening: RGS-code bij het toevoegen.
  console.log(fouten.length === 0 ? 'Alles in orde.' : `${fouten.length} fouten.`);
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
