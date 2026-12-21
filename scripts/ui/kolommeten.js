// Kolommen (kolommen.js) bij grote tabellen: een kolom is nooit smaller dan zijn inhoud, ook niet na een groter bedrag
// of een grotere letter; breder slepen neemt eerst van de omschrijving (zolang die ruimte over heeft); de kop blijft
// vast; en het venster groter of kleiner maken meet de cellen niet opnieuw als er in de pagina niets veranderde (wel na
// een vinkje of focus, die met :checked of :focus de inhoud kunnen veranderen). Vaste maten in een colgroup (openstaande
// posten) houden het slepen niet tegen, en tabellen met dezelfde kolommen gaan samen mee. Zonder de app: de pagina en de
// stijlbladen komen rechtstreeks uit de repository. Gebruik:
//   node scripts/ui/kolommeten.js [rijen]
// Stopt met exitcode 1 als er iets niet klopt.
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

const repo = path.join(__dirname, '..', '..');
const wwwroot = path.join(repo, 'src', 'Boekerhouden.Administratie', 'wwwroot');
const huisstijl = path.join(repo, 'src', 'Boekerhouden.Huisstijl', 'wwwroot');
const rijen = Number(process.argv[2] ?? 2000);

function pagina() {
    const rij = (i) => `<tr><td>${String((i % 28) + 1).padStart(2, '0')}-03-2026</td>`
        + `<td>${i % 3 === 0 ? 'Huur bedrijfspand Hoofdstraat en servicekosten over het eerste kwartaal' : 'Kantoorartikelen'}</td>`
        + `<td class="text-truncate" style="max-width:0">Groothandel Van der Veen en Zonen Holding B.V. ${i}</td>`
        + `<td class="text-end text-nowrap">${((i * 1234.56) % 99999).toFixed(2)}</td><td><button class="btn btn-sm btn-outline-secondary">Openen</button></td></tr>`;
    const tabel = (sleutel) => `<div class="card overzichtskaart" style="width:70%"><table class="table table-sm align-middle mb-0" data-sleepbaar="${sleutel}">`
        + '<thead><tr><th>Datum</th><th class="rekt">Omschrijving</th><th>Relatie</th><th class="text-end">Bedrag</th><th data-breedte="90"></th></tr></thead>'
        + `<tbody>${Array.from({ length: rijen }, (_, i) => rij(i)).join('')}</tbody></table></div>`;
    // Zoals openstaande posten per klant: twee tabellen met dezelfde kolommen en vaste maten in een colgroup.
    const post = (bedrag) => '<div class="card overzichtskaart" style="width:70%"><table class="table table-sm mb-0" style="table-layout:fixed;width:100%" data-sleepbaar="posten">'
        + '<colgroup><col style="width:100px"><col><col style="width:105px"><col style="width:105px"></colgroup>'
        + '<thead><tr><th>Boekdatum</th><th>Omschrijving</th><th class="text-end">Bedrag</th><th class="text-end">Open</th></tr></thead>'
        + `<tbody><tr><td>01-03-2026</td><td>Verkoop</td><td class="text-end text-nowrap">${bedrag}</td><td class="text-end text-nowrap">${bedrag}</td></tr></tbody></table></div>`;
    return `<!doctype html><html><head>
<link rel="stylesheet" href="/_content/Boekerhouden.Huisstijl/lib/bootstrap/dist/css/bootstrap.min.css">
<link rel="stylesheet" href="/_content/Boekerhouden.Huisstijl/app.css">
<link rel="stylesheet" href="/administratie.css">
<link rel="stylesheet" href="/_content/Boekerhouden.Huisstijl/uitstraling.css">
<link rel="stylesheet" href="/vormgeving.css">
<style>.groot td { font-size: 22px; }</style>
<script>
// Bewaarde breedtes die te smal zijn voor de bedragen: die kolom moet breder worden.
localStorage.setItem('kolommen:smal', JSON.stringify([90, 420, 160, 40, 90]));
window.metingen = 0;
const echt = Range.prototype.getClientRects;
Range.prototype.getClientRects = function () { window.metingen++; return echt.call(this); };
</script></head><body><div class="administratie-inhoud kop-vast" id="inhoud"><div class="kop"><h1>Journaal</h1></div>
${tabel('smal')}${tabel('ruim')}</div>
<div class="administratie-inhoud">${post('17.741.133,47')}${post('1.250,00')}</div><script type="module" src="/kolommen.js"></script></body></html>`;
}

(async () => {
    const browser = await chromium.launch();
    const page = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
    const fouten = [];
    page.on('pageerror', (e) => fouten.push(`fout in de pagina: ${e}`));
    await page.route('http://sifer.test/**', (route) => {
        const p = new URL(route.request().url()).pathname;
        if (p === '/') return route.fulfill({ contentType: 'text/html', body: pagina() });
        const bestand = p.startsWith('/_content/Boekerhouden.Huisstijl/') ? path.join(huisstijl, p.slice('/_content/Boekerhouden.Huisstijl/'.length)) : path.join(wwwroot, p);
        if (!fs.existsSync(bestand)) return route.fulfill({ status: 404, body: '' });
        return route.fulfill({ contentType: p.endsWith('.css') ? 'text/css' : 'text/javascript', body: fs.readFileSync(bestand) });
    });
    const beeld = () => page.evaluate(() => new Promise((klaar) => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(klaar, 30)))));
    const metingen = () => page.evaluate(() => window.metingen);
    // Geen cel waarvan de inhoud uitsteekt, links of rechts (behalve wat mag afkappen).
    const past = async (wanneer) => {
        await beeld();
        const uit = await page.evaluate(() => {
            const bereik = document.createRange();
            return [...document.querySelectorAll('table[data-kolommen] :is(td, th):not(.text-truncate)')].filter((c) => {
                if (c.offsetParent === null) return false;
                bereik.selectNodeContents(c);
                const [cel, inhoud] = [c.getBoundingClientRect(), bereik.getBoundingClientRect()];
                return inhoud.width > 0 && (inhoud.left < cel.left - 1 || inhoud.right > cel.right + 1);
            }).slice(0, 3).map((c) => `${c.closest('table').dataset.kolommen}: "${c.textContent.trim().slice(0, 30)}"`);
        });
        uit.forEach((u) => fouten.push(`${wanneer}: steekt uit: ${u}`));
    };

    await page.goto('http://sifer.test/');
    await page.waitForFunction(() => document.querySelectorAll('table[data-kolommen]').length === 4);
    await past('na het laden');
    if (!(await page.evaluate(() => document.getElementById('inhoud').style.getPropertyValue('--kop-vast')))) {
        fouten.push('de hoogte van de vaste kop is niet gezet');
    }

    // Venster groter en kleiner, zonder dat de pagina verandert: niet opnieuw alle cellen meten.
    await page.setViewportSize({ width: 1550, height: 1000 });
    await past('venster 1550');
    const voor = await metingen();
    for (const breedte of [1500, 1450, 1700, 1650, 1600]) {
        await page.setViewportSize({ width: breedte, height: 1000 });
        await past(`venster ${breedte}`);
    }
    const gemeten = (await metingen()) - voor;
    console.log(`venster vijf keer groter of kleiner: ${gemeten} teksten gemeten (${rijen} rijen per tabel)`);
    if (gemeten > rijen / 2) fouten.push(`venster groter of kleiner: ${gemeten} teksten opnieuw gemeten, terwijl de pagina niet veranderde`);

    // Een kolom breder slepen: eerst geeft de omschrijving toe, de tabel blijft binnen zijn kader.
    const greep = page.locator('table[data-kolommen="ruim"] thead th:nth-child(3) .kolomgreep');
    await greep.scrollIntoViewIfNeeded();
    const plek = await greep.boundingBox();
    const omschrijving = () => page.evaluate(() => document.querySelector('table[data-kolommen="ruim"] thead th:nth-child(2)').getBoundingClientRect().width);
    const eerst = await omschrijving();
    await page.mouse.move(plek.x + 3, plek.y + 5);
    await page.mouse.down();
    for (let i = 1; i <= 5; i++) await page.mouse.move(plek.x + 3 + i * 30, plek.y + 5);
    await page.mouse.up();
    await past('na slepen');
    const binnen = await page.evaluate(() => {
        const t = document.querySelector('table[data-kolommen="ruim"]');
        return t.offsetWidth <= t.parentElement.clientWidth + 1;
    });
    if (!binnen || (await omschrijving()) >= eerst) fouten.push('breder slepen nam niet van de omschrijving (of de tabel kwam buiten zijn kader)');

    // Een groter bedrag, dan een grotere letter hoger in de pagina: daarna wel weer meten, en alles past.
    await page.evaluate(() => { document.querySelector('table[data-kolommen="smal"] tbody td.text-end').textContent = '98.765.432.109,87'; });
    await page.setViewportSize({ width: 1500, height: 1000 });
    await past('groter bedrag');
    await page.evaluate(() => document.getElementById('inhoud').classList.add('groot'));
    await page.setViewportSize({ width: 1550, height: 1000 });
    await past('grotere letter');

    // Een vinkje maakt met :checked de inhoud van een cel breder, zonder wijziging in de pagina: ook dan opnieuw meten.
    await page.evaluate(() => {
        const stijl = document.createElement('style');
        stijl.textContent = '.extra { display: none; } #vink:checked + .extra { display: inline; }';
        document.head.append(stijl);
        document.querySelector('table[data-kolommen="smal"] tbody tr:nth-child(2) td.text-end')
            .insertAdjacentHTML('afterbegin', '<input type="checkbox" id="vink"><span class="extra">nog 1.234.567.890,12 </span>');
    });
    await page.setViewportSize({ width: 1500, height: 1000 });
    await past('vinkje erbij');
    await page.locator('#vink').scrollIntoViewIfNeeded();
    await page.locator('#vink').check();
    await page.setViewportSize({ width: 1550, height: 1000 });
    await past('vinkje aan');

    // Slepen in de ene tabel van openstaande posten: de kolom wordt breder, en de andere tabel gaat mee.
    const posten = () => page.evaluate(() => [...document.querySelectorAll('table[data-kolommen="posten"]')].map((x) => Math.round(x.tHead.rows[0].cells[0].getBoundingClientRect().width)));
    const eerder = await posten();
    const rand = page.locator('table[data-kolommen="posten"] th:first-child .kolomgreep').first();
    await rand.scrollIntoViewIfNeeded();
    const g = await rand.boundingBox();
    await page.mouse.move(g.x + 3, g.y + 5);
    await page.mouse.down();
    await page.mouse.move(g.x + 63, g.y + 5, { steps: 4 });
    await page.mouse.up();
    await past('slepen bij openstaande posten');
    const later = await posten();
    if (Math.abs(later[0] - eerder[0] - 60) > 2 || Math.abs(later[1] - later[0]) > 1) fouten.push(`openstaande posten: kolom 1 ging van ${eerder} naar ${later}`);

    await browser.close();
    fouten.forEach((f) => console.log(f));
    console.log(fouten.length === 0 ? 'Alles in orde.' : `${fouten.length} fouten.`);
    process.exit(fouten.length === 0 ? 0 : 1);
})();
