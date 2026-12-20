// Veel openstaande posten (standaard 1500, AANTAL=...): een verzonnen administratie uit een auditfile met 120
// relaties, een bankafschrift, en dan het venster Openstaande posten bij het afletteren (openen, zoeken, sorteren,
// aanvinken) en de lijst openstaande posten (alles open- en dichtklappen). Meet hoe lang het duurt en faalt boven de
// grens; het venster toont hoogstens 200 posten tegelijk.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/openposten-volume.js <map>   (schermafbeeldingen in <map>)
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');
const N = Number(process.env.AANTAL || 1500);
function totp(s) { const a='ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits=''; for (const c of s.replace(/\s/g,'').toUpperCase()) bits+=a.indexOf(c).toString(2).padStart(5,'0'); const b=[]; for (let i=0;i+8<=bits.length;i+=8) b.push(parseInt(bits.slice(i,i+8),2)); const t=Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now()/30000))); const h=crypto.createHmac('sha1',Buffer.from(b)).update(t).digest(); const o=h[h.length-1]&0xf; return (((h[o]&0x7f)<<24|h[o+1]<<16|h[o+2]<<8|h[o+3])%1000000).toString().padStart(6,'0'); }
function auditfile() {
  const e = (t, v) => `<${t}>${v}</${t}>`, bedrag = c => (c / 100).toFixed(2);
  const rel = []; for (let i = 0; i < 120; i++) rel.push([`${i % 2 ? 'L' : 'K'}${String(i).padStart(3, '0')}`, `${['Grootmedia', 'Drukkerij', 'Transport', 'Bakkerij', 'Hovenier', 'Garage'][i % 6]} ${i} B.V.`]);
  const rek = [['0500', 'Overige reserves', 'B', 'BEivOvrOvr'], ['1100', 'Bank', 'B', 'BLimBanRba'], ['1500', 'Te vorderen omzetbelasting', 'B', 'BVorVbkTvo'],
    ['1300', 'Debiteuren', 'B', 'BVorDebHad'], ['1600', 'Crediteuren', 'B', 'BSchCreHac'], ['1700', 'Af te dragen omzetbelasting', 'B', 'BSchBepBtw'], ['4300', 'Kantoorkosten', 'P'], ['8000', 'Omzet', 'P']];
  const dag = { INK: [], VRK: [] };

  for (let i = 0; i < N; i++) {
    const r = rel[i % rel.length], b = 1000 + (i * 7919) % 250000, btw = Math.round(b * 0.21), dt = `2026-${String(1 + (i % 12)).padStart(2, '0')}-${String(1 + (i % 27)).padStart(2, '0')}`;
    if (r[0][0] === 'L') dag.INK.push([`2026-${String(i + 1).padStart(5, '0')}`, dt, `Levering ${i} ${['papier', 'inkt', 'vracht', 'advertentie'][i % 4]}`, [['4300', b], ['1500', btw], ['1600', -(b + btw), r[0], `F-${i}`]]]);
    else dag.VRK.push([`2026${String(i + 1).padStart(5, '0')}`, dt, `Verkoop ${i} ${['brood', 'tuin', 'kratten'][i % 3]}`, [['1300', b + btw, r[0], `V-${i}`], ['8000', -b], ['1700', -btw]]]);
  }
  const regels = Object.values(dag).flat().flatMap(t => t[3]);
  const som = teken => bedrag(regels.filter(r => teken * r[1] > 0).reduce((a, r) => a + Math.abs(r[1]), 0));
  const soort = { INK: ['P', 'Inkoop'], VRK: ['S', 'Verkoop'] };
  return `<?xml version="1.0" encoding="utf-8"?><auditfile xmlns="http://www.auditfiles.nl/XAF/3.2"><header>${e('fiscalYear', 2026)}${e('startDate', '2026-01-01')}${e('endDate', '2026-12-31')}${e('curCode', 'EUR')}${e('dateCreated', '2026-11-30')}${e('softwareDesc', 'Testgegevens')}${e('softwareVersion', '1')}</header>`
    + `<company>${e('companyIdent', '12345678')}${e('companyName', 'Afdruk Handel B.V.')}${e('taxRegistrationCountry', 'NL')}${e('taxRegIdent', 'NL001234567B01')}`
    + `<customersSuppliers>${rel.map(([c, nm]) => `<customerSupplier>${e('custSupID', c)}${e('custSupName', nm)}${e('custSupTp', c[0] === 'L' ? 'S' : 'C')}</customerSupplier>`).join('')}</customersSuppliers>`
    + `<generalLedger>${rek.map(([nr, nm, tp, rgs]) => `<ledgerAccount>${e('accID', nr)}${e('accDesc', nm)}${e('accTp', tp)}${rgs ? e('leadReference', rgs) : ''}</ledgerAccount>`).join('')}</generalLedger>`
    + `<vatCodes><vatCode>${e('vatID', 'V21')}${e('vatDesc', 'Verkoop 21%')}${e('vatToPayAccID', '1700')}</vatCode><vatCode>${e('vatID', 'I21')}${e('vatDesc', 'Inkoop 21%')}${e('vatToClaimAccID', '1500')}</vatCode></vatCodes>`
    + `<periods>${[...Array(12)].map((_, i) => `<period>${e('periodNumber', i + 1)}${e('periodDesc', `maand ${i + 1}`)}${e('startDatePeriod', `2026-${String(i + 1).padStart(2, '0')}-01`)}${e('endDatePeriod', `2026-${String(i + 1).padStart(2, '0')}-28`)}</period>`).join('')}</periods>`
    + `<transactions>${e('linesCount', regels.length)}${e('totalDebit', som(1))}${e('totalCredit', som(-1))}`
    + Object.entries(dag).map(([d, lijst]) => `<journal>${e('jrnID', d)}${e('desc', soort[d][1])}${e('jrnTp', soort[d][0])}${d === 'BNK' ? e('offsetAccID', '1100') : ''}`
      + lijst.map(([nr, dt, oms, rr]) => `<transaction>${e('nr', nr)}${e('desc', oms)}${e('periodNumber', Number(dt.slice(5, 7)))}${e('trDt', dt)}${e('amnt', bedrag(rr.filter(r => r[1] > 0).reduce((a, r) => a + r[1], 0)))}${e('amntTp', 'D')}`
        + rr.map(([acc, b, cs, inv], i) => `<trLine>${e('nr', i + 1)}${e('accID', acc)}${e('docRef', inv || nr)}${e('effDate', dt)}${e('desc', oms)}${e('amnt', bedrag(Math.abs(b)))}${e('amntTp', b < 0 ? 'C' : 'D')}${cs ? e('custSupID', cs) : ''}${inv ? e('invRef', inv) : ''}</trLine>`).join('')
        + '</transaction>').join('') + '</journal>').join('')
    + '</transactions></company></auditfile>';
}
(async () => {
  const uit = process.argv[2];
  fs.writeFileSync(`${uit}/openposten-volume.xaf`, auditfile());
  const fouten = [];
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  page.on('pageerror', e => fouten.push('console: ' + e.message));
  const basis = 'http://localhost:5090';
  await page.goto(basis + '/'); await page.waitForURL(/eerste-gebruiker/);
  await page.fill('#naam', 'Bea Beheer'); await page.fill('#initialen', 'BB'); await page.fill('#email', 'beheer@kantoor.test');
  await page.fill('#wachtwoord', 'Groene-Appel-Boom-42'); await page.fill('#herhaal', 'Groene-Appel-Boom-42');
  await page.click('button[type=submit]'); await page.waitForURL(/account\/beveiliging/);
  await page.fill('#code', totp(await page.textContent('code.fs-6'))); await page.click('button:has-text("Aanzetten")');
  await page.waitForSelector('text=Je herstelcodes');
  await page.goto(basis + '/'); await page.waitForTimeout(1500);
  await page.click('text=Nieuwe administratie'); await page.waitForSelector('#naam'); await page.waitForTimeout(800);
  await page.setInputFiles('#auditfile', `${uit}/openposten-volume.xaf`);
  await page.waitForURL(/\/a\/[0-9a-f-]{36}/, { timeout: 120000 });
  const id = page.url().split('/a/')[1].split(/[/?#]/)[0];
  const fictief = require('path').resolve(__dirname, '../../tests/Fictief/administratie');
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1500);
  await page.click('button:has-text("Bankrekening")'); await page.waitForSelector('#bankcode');
  await page.fill('#bankcode', 'BNK'); await page.fill('#banknaam', 'ING'); await page.fill('#bankiban', 'NL20INGB0001234567');
  await page.click('#bankrekening'); await page.fill('#bankrekening', '1100'); await page.keyboard.press('Tab'); await page.waitForTimeout(400);
  await page.click('button:has-text("Toevoegen")'); await page.waitForTimeout(1500);
  await page.setInputFiles('#afschriften', `${fictief}/ing-2026-03.mt940`); await page.waitForTimeout(3500);
  await page.goto(`${basis}/a/${id}/bank`); await page.waitForTimeout(1800);
  await page.locator('table.bankmutaties tbody tr, table.afschriftlijst tr.afschriftregel').first().click(); await page.waitForTimeout(1500);
  const meet = async (naam, actie, klaar, grens = 1500) => {
    const t0 = Date.now(); await actie(); await klaar(); const ms = Date.now() - t0;
    console.log(`${naam}: ${ms} ms`); if (ms > grens) fouten.push(`${naam} duurt ${ms} ms (grens ${grens})`);
  };
  const rijen = () => page.locator('.openpostenvenster tbody tr').count();
  await meet('venster openen', () => page.click('button.openposten-openen'), () => page.waitForSelector('.openpostenvenster tbody tr'));
  if (await rijen() !== Math.min(200, N)) fouten.push(`venster toont ${await rijen()} posten, verwacht ${Math.min(200, N)}`);
  if (N > 200 && !(await page.textContent('.openpostenvenster .venster-inhoud')).includes(`En nog ${(N - 200).toLocaleString('nl-NL')}`)) fouten.push('regel "En nog …" ontbreekt');
  await page.screenshot({ path: `${uit}/openposten-volume-venster.png` });
  const zoek = page.locator('.openpostenvenster input[aria-label="Posten zoeken"]');
  await meet('typen "inkt" (4 toetsen)', () => zoek.pressSequentially('inkt', { delay: 30 }), () => page.waitForFunction(() => [...document.querySelectorAll('.openpostenvenster tbody tr')].every(r => r.textContent.includes('inkt'))), 1000);
  await meet('wissen', () => zoek.fill(''), () => page.waitForFunction(n => document.querySelectorAll('.openpostenvenster tbody tr').length === n, Math.min(200, N)), 1000);
  await meet('sorteren op omschrijving', () => page.click('.openpostenvenster th:has-text("Omschrijving")'), () => page.waitForTimeout(50));
  await meet('aanvinken 3', async () => { for (const n of [0, 1, 2]) await page.locator('.openpostenvenster tbody tr input[type=checkbox]').nth(n).click(); }, () => page.waitForFunction(() => document.querySelectorAll('.openpostenvenster tbody tr.table-active').length === 3), 1000);
  // Een gekozen post die na zoeken buiten de lijst zou vallen, blijft staan.
  await zoek.fill('geen-treffer-xyz'); await page.waitForTimeout(400);
  if (await rijen() !== 3) fouten.push(`na zoeken zonder treffer staan er ${await rijen()} posten, verwacht de 3 gekozen`);
  await zoek.fill('');
  await page.keyboard.press('Escape'); await page.waitForTimeout(500);
  await meet('openstaande posten crediteuren', () => page.goto(`${basis}/a/${id}/crediteuren?peildatum=2026-12-31`), () => page.waitForSelector('table.openposten tbody tr'));
  await meet('alles open (per relatie, eerste)', () => page.click('button.uitklapalles >> nth=0'), () => page.waitForSelector('tr.openpost-bewegingen'));
  await page.selectOption('select[aria-label=Weergave]', 'Posten'); await page.waitForSelector('table.openposten tbody tr');
  await meet('alles open (alle posten)', () => page.click('button.uitklapalles'), () => page.waitForFunction(() => document.querySelectorAll('tr.openpost-bewegingen').length > 500));
  await page.waitForTimeout(500); // zoals een gebruiker: eerst kijken, dan dichtklappen
  await meet('alles dicht', () => page.click('button.uitklapalles'), () => page.waitForFunction(() => document.querySelectorAll('tr.openpost-bewegingen').length === 0));
  await page.screenshot({ path: `${uit}/openposten-volume-lijst.png` });
  await browser.close();
  for (const f of fouten) console.log('FOUT', f);
  console.log(fouten.length === 0 ? 'Alles in orde.' : `${fouten.length} fout(en).`);
  process.exit(fouten.length === 0 ? 0 : 1);
})();
