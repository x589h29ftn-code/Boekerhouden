// Relatiekeuze met veel relaties: een verzonnen administratie met 100 leveranciers en 200 klanten (auditfile), en dan
// zoeken, pijltjes, Enter en Esc in het inkoop- en verkoopboek, openstaande posten en een nieuwe verkoopfactuur.
// Gebruik: scripts/ui/herstart.sh && node scripts/ui/relatiekeuze.js <map>   (schermafbeeldingen in <map>)
const { chromium } = require('playwright');
const crypto = require('crypto');
const fs = require('fs');
function totp(s) { const a='ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits=''; for (const c of s.replace(/\s/g,'').toUpperCase()) bits+=a.indexOf(c).toString(2).padStart(5,'0'); const b=[]; for (let i=0;i+8<=bits.length;i+=8) b.push(parseInt(bits.slice(i,i+8),2)); const t=Buffer.alloc(8); t.writeBigUInt64BE(BigInt(Math.floor(Date.now()/30000))); const h=crypto.createHmac('sha1',Buffer.from(b)).update(t).digest(); const o=h[h.length-1]&0xf; return (((h[o]&0x7f)<<24|h[o+1]<<16|h[o+2]<<8|h[o+3])%1000000).toString().padStart(6,'0'); }
const voor = ['Groothandel', 'Bakkerij', 'Installatiebedrijf', 'Transport', 'Hoveniersbedrijf', 'Drukkerij', 'Adviesbureau', 'Garage', 'Schildersbedrijf', 'Kantoorvakhandel'];
const na = ['Noord', 'De Korenbloem', 'Van der Veen', 'Jansen en Zonen', 'Het Zuiden', 'Müller', 'De Vries', 'Bergsma', 'Oosterhof', 'Willems', 'Smit', 'Groen', 'Van Dijk', 'Bakker', 'Visser', 'Meijer', 'De Boer', 'Mulder', 'Bos', 'Vos'];
const vormen = ['B.V.', 'V.O.F.', ''];
function auditfile() {
  const e = (t, v) => `<${t}>${v}</${t}>`, bedrag = c => (c / 100).toFixed(2);
  const rel = [];
  for (let i = 0; i < 300; i++) rel.push([`${i < 100 ? 'L' : 'K'}${String(i).padStart(3, '0')}`, `${voor[i % 10]} ${na[Math.floor(i / 10) % 20]}${i >= 200 ? ' ' + (i - 199) : ''} ${vormen[i % 3]}`.trim()]);
  const rek = [['0500', 'Overige reserves', 'B', 'BEivOvrOvr'], ['1100', 'Bank', 'B', 'BLimBanRba'], ['1300', 'Debiteuren', 'B', 'BVorDebHad'], ['1500', 'Te vorderen omzetbelasting', 'B', 'BVorVbkTvo'],
    ['1600', 'Crediteuren', 'B', 'BSchCreHac'], ['1700', 'Af te dragen omzetbelasting', 'B', 'BSchBepBtw'], ['4300', 'Kantoorkosten', 'P'], ['8000', 'Omzet', 'P']];
  const dag = { VRK: [], INK: [] };
  rel.forEach(([code, naam], i) => {
    const b = 10000 + i * 137, btw = Math.round(b * 0.21), dt = `2026-${String(1 + (i % 10)).padStart(2, '0')}-${String(1 + (i % 27)).padStart(2, '0')}`, fn = `F${String(i).padStart(4, '0')}`;
    if (code[0] === 'L') dag.INK.push([`2026-${String(i + 1).padStart(4, '0')}`, dt, `Factuur ${naam}`, [['4300', b], ['1500', btw], ['1600', -(b + btw), code, fn]]]);
    else dag.VRK.push([`2026${String(i + 1).padStart(4, '0')}`, dt, `Factuur ${naam}`, [['1300', b + btw, code, fn], ['8000', -b], ['1700', -btw]]]);
  });
  const regels = Object.values(dag).flat().flatMap(t => t[3]);
  const som = teken => bedrag(regels.filter(r => teken * r[1] > 0).reduce((a, r) => a + Math.abs(r[1]), 0));
  const soort = { VRK: ['S', 'Verkoop'], INK: ['P', 'Inkoop'] };
  return `<?xml version="1.0" encoding="utf-8"?><auditfile xmlns="http://www.auditfiles.nl/XAF/3.2"><header>${e('fiscalYear', 2026)}${e('startDate', '2026-01-01')}${e('endDate', '2026-12-31')}${e('curCode', 'EUR')}${e('dateCreated', '2026-11-30')}${e('softwareDesc', 'Testgegevens')}${e('softwareVersion', '1')}</header>`
    + `<company>${e('companyIdent', '12345678')}${e('companyName', 'Veel Relaties B.V.')}${e('taxRegistrationCountry', 'NL')}${e('taxRegIdent', 'NL001234567B01')}`
    + `<customersSuppliers>${rel.map(([c, nm]) => `<customerSupplier>${e('custSupID', c)}${e('custSupName', nm)}${e('custSupTp', c[0] === 'L' ? 'S' : 'C')}</customerSupplier>`).join('')}</customersSuppliers>`
    + `<generalLedger>${rek.map(([nr, nm, tp, rgs]) => `<ledgerAccount>${e('accID', nr)}${e('accDesc', nm)}${e('accTp', tp)}${rgs ? e('leadReference', rgs) : ''}</ledgerAccount>`).join('')}</generalLedger>`
    + `<vatCodes><vatCode>${e('vatID', 'V21')}${e('vatDesc', 'Verkoop 21%')}${e('vatToPayAccID', '1700')}</vatCode><vatCode>${e('vatID', 'I21')}${e('vatDesc', 'Inkoop 21%')}${e('vatToClaimAccID', '1500')}</vatCode></vatCodes>`
    + `<periods>${[...Array(12)].map((_, i) => `<period>${e('periodNumber', i + 1)}${e('periodDesc', `maand ${i + 1}`)}${e('startDatePeriod', `2026-${String(i + 1).padStart(2, '0')}-01`)}${e('endDatePeriod', `2026-${String(i + 1).padStart(2, '0')}-28`)}</period>`).join('')}</periods>`
    + `<transactions>${e('linesCount', regels.length)}${e('totalDebit', som(1))}${e('totalCredit', som(-1))}`
    + Object.entries(dag).map(([d, lijst]) => `<journal>${e('jrnID', d)}${e('desc', soort[d][1])}${e('jrnTp', soort[d][0])}`
      + lijst.map(([nr, dt, oms, rr]) => `<transaction>${e('nr', nr)}${e('desc', oms)}${e('periodNumber', Number(dt.slice(5, 7)))}${e('trDt', dt)}${e('amnt', bedrag(rr.filter(r => r[1] > 0).reduce((a, r) => a + r[1], 0)))}${e('amntTp', 'D')}`
        + rr.map(([acc, b, cs, inv], i) => `<trLine>${e('nr', i + 1)}${e('accID', acc)}${e('docRef', inv || nr)}${e('effDate', dt)}${e('desc', oms)}${e('amnt', bedrag(Math.abs(b)))}${e('amntTp', b < 0 ? 'C' : 'D')}${cs ? e('custSupID', cs) : ''}${inv ? e('invRef', inv) : ''}</trLine>`).join('')
        + '</transaction>').join('') + '</journal>').join('')
    + '</transactions></company></auditfile>';
}
(async () => {
  const uit = process.argv[2];
  fs.writeFileSync(`${uit}/relaties.xaf`, auditfile());
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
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
  await page.setInputFiles('#auditfile', `${uit}/relaties.xaf`);
  await page.waitForURL(/\/a\/[0-9a-f-]{36}/, { timeout: 120000 });
  const id = page.url().split('/a/')[1].split(/[/?#]/)[0];
  const j = 'van=2026-01-01&tot=2026-12-31';

  async function controleer(naam, pad, label, aantal, zoek, verwacht, regelsNa) {
    await page.goto(`${basis}${pad}`); await page.waitForTimeout(2000);
    const knop = page.locator(`.relatiekeuze-knop[aria-label="${label}"]`).first();
    if (!(await knop.count())) { meld(`${naam}: geen relatiekeuze (${label})`); return; }
    await knop.click(); await page.waitForTimeout(400);
    const zoekveld = page.locator('.relatiekeuze-paneel input');
    if (!(await zoekveld.evaluate(e => e === document.activeElement))) meld(`${naam}: het zoekveld heeft geen focus`);
    const opties = await page.locator('.relatiekeuze-lijst li[role=option]').count();
    if (opties !== aantal) meld(`${naam}: ${opties} keuzes in plaats van ${aantal}`);
    for (let i = 0; i < 25; i++) await page.keyboard.press('ArrowDown');
    await page.waitForTimeout(200);
    const zichtbaar = await page.locator('.relatiekeuze-lijst li.gemarkeerd').evaluate(li => { const l = li.parentElement.getBoundingClientRect(), r = li.getBoundingClientRect(); return r.top >= l.top - 1 && r.bottom <= l.bottom + 1; });
    if (!zichtbaar) meld(`${naam}: de gemarkeerde regel schuift niet mee in beeld`);
    await zoekveld.fill(''); await zoekveld.type(zoek, { delay: 20 }); await page.waitForTimeout(400);
    const treffers = await page.locator('.relatiekeuze-lijst li[role=option]').allTextContents();
    await page.screenshot({ path: `${uit}/${naam}-zoeken.png` });
    if (!treffers[0]?.startsWith(verwacht)) meld(`${naam}: na "${zoek}" bovenaan "${treffers[0]}" in plaats van "${verwacht}" (${treffers.length} treffers)`);
    await page.keyboard.press('Enter'); await page.waitForTimeout(800);
    const tekst = (await knop.textContent()).trim();
    if (!tekst.startsWith(verwacht)) meld(`${naam}: gekozen "${tekst}" in plaats van "${verwacht}"`);
    if (await page.locator('.relatiekeuze-paneel').count()) meld(`${naam}: het paneel blijft open na Enter`);
    if (regelsNa !== null) {
      const regels = await page.locator('main tbody tr, .administratie-inhoud tbody tr').filter({ hasText: verwacht }).count();
      const alle = await page.locator('main tbody tr:visible, .administratie-inhoud tbody tr:visible').count();
      if (regels < 1 || alle > regelsNa) meld(`${naam}: na kiezen ${alle} regels zichtbaar (${regels} van ${verwacht})`);
    }
    await page.screenshot({ path: `${uit}/${naam}-gekozen.png` });
    // Esc sluit zonder te kiezen.
    await knop.click(); await page.waitForTimeout(300); await page.keyboard.type('xyz'); await page.keyboard.press('Escape'); await page.waitForTimeout(300);
    if (await page.locator('.relatiekeuze-paneel').count()) meld(`${naam}: Esc sluit het paneel niet`);
    if (!(await knop.textContent()).trim().startsWith(verwacht)) meld(`${naam}: Esc veranderde de keuze`);
    console.log(`${naam}: ${opties} keuzes, "${zoek}" geeft ${treffers.length} treffers, gekozen ${tekst}`);
  }

  await controleer('inkoopboek', `/a/${id}/inkoopboek?${j}`, 'leverancier', 101, 'kantoor willems', 'Kantoorvakhandel Willems', 3);
  await controleer('verkoopboek', `/a/${id}/verkoopboek?${j}`, 'klant', 201, 'muller 51', 'Groothandel Müller 51', 3);
  await controleer('debiteuren', `/a/${id}/debiteuren?peildatum=2026-12-31`, 'klant', 201, 'bakkerij korenbloem', 'Bakkerij De Korenbloem', null);
  await controleer('verkoopfactuur', `/a/${id}/verkoop/nieuw`, 'Klant', 201, 'garage willems 98', 'Garage Willems 98', null);
  console.log(fouten.length === 0 ? 'Alles in orde.' : `${fouten.length} fouten.`);
  await browser.close();
  process.exit(fouten.length ? 1 : 0);
})();
