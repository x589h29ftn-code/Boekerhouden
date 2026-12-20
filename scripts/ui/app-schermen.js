// Schermafbeeldingen van de app voor ondernemers (mobiele-app.md §9), voor de beoordeling op beeld en om fouten te zien.
// Eerst: dotnet build src/Boekerhouden.App.Voorbeeld && scripts/ui/app-voorbeeld.sh
//
//   node scripts/ui/app-schermen.js <map> [licht|donker|beide] [schaal]
//
// Maakt per scherm <naam>-<thema>.png op 390 × 844 (een gangbare telefoon), een paar tussenstanden (administratie
// wisselen, camera toestaan, bijsnijden met de loep, twee pagina's, versturen in uitvoering, vegen in de bank, de bladen
// uploaden en filter) en per rij van
// het ontwerpbord bord-<rij>-<thema>.png. Meldt fouten in de console van de browser en tekst die buiten zijn vak valt.
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

const basis = process.env.ADRES || 'http://localhost:5100';
const map = process.argv[2] || 'app-schermen';
const keuze = process.argv[3] || 'beide';
const schaal = Number(process.argv[4] || 1);
const themas = keuze === 'beide' ? ['licht', 'donker'] : [keuze];

const bakkerijRekening = '00000001-0006-0000-0000-000000000000';
const deHamer = '00000007-0007-0000-0000-000000000000';
const schilder = '00000004-0001-0000-0000-000000000000';
const vastgoed = '00000002-0001-0000-0000-000000000000';
const lunchroom = '00000003-0001-0000-0000-000000000000';

const schermen = [
    ['welkom', 'welkom'],
    ['activeren', 'activeren'],
    ['beveiligen', 'activeren/beveiligen'],
    ['koppelen', 'koppelen'],
    ['vergrendeld', 'vergrendeld'],
    ['overzicht', 'overzicht'],
    ['bank', 'bank'],
    ['bank-zonder-bon', 'bank?filter=zonder-bon'],
    ['betaling', `bank/betaling/${deHamer}?rekening=${bakkerijRekening}`],
    ['bon-bij-betaling', `scannen/versturen?paginas=1&mutatie=${deHamer}&rekening=${bakkerijRekening}`],
    ['vraag', 'vraag/00000006-0002-0000-0000-000000000000'],
    ['vraag-onleesbaar', 'vraag/00000004-0002-0000-0000-000000000000'],
    ['camera-toestaan', 'scannen?camera=vragen'],
    ['camera-geweigerd', 'scannen?camera=geweigerd'],
    ['scannen', 'scannen?camera=aan'],
    ['bijsnijden', 'scannen/bijsnijden?pagina=0'],
    ['versturen', 'scannen/versturen?paginas=2'],
    ['ingestuurd', 'ingestuurd'],
    ['zending', 'ingestuurd/00000001-0003-0000-0000-000000000000'],
    ['zending-vraag', 'ingestuurd/00000004-0003-0000-0000-000000000000'],
    ['berichten', 'berichten'],
    ['gesprek', 'berichten/00000001-0004-0000-0000-000000000000'],
    ['nieuwe-vraag', 'berichten/nieuw?zending=00000002-0003-0000-0000-000000000000'],
    ['meer', 'meer'],
    ['verkoopfacturen', 'verkoopfacturen'],
    ['verkoopfactuur', 'verkoopfacturen/20260143'],
    ['openstaand', 'openstaand'],
    ['openstaand-betalen', 'openstaand?soort=betalen'],
    ['apparaten', 'apparaten'],
    ['vegen', 'instellingen/vegen'],
    ['uploaden-overzicht', `overzicht?a=${schilder}`],
    ['uploaden-ingestuurd', `ingestuurd?a=${schilder}`],
    ['uploaden-versturen', `scannen/versturen?paginas=1&a=${schilder}`],
    ['uploaden-berichten', `berichten?a=${schilder}`],
    ['inzien-overzicht', `overzicht?a=${vastgoed}`],
    ['inzien-bank', `bank?a=${vastgoed}`],
    ['aanleveren', `ingestuurd?a=${lunchroom}`],
];

async function klaar(pagina) {
    await pagina.waitForLoadState('networkidle');
    // Er wordt niets vooraf gerenderd (zoals in de app): wachten tot het scherm er is, en dan tot de bewegingen
    // bij het openen klaar zijn (inhoud trapsgewijs, grafiek, optellen; samen ruim anderhalve seconde).
    await pagina.waitForSelector('main > :not(.schets), .start > *', { timeout: 15000 });
    await pagina.waitForTimeout(Number(process.env.WACHT || 1900));
}

async function controleer(pagina, naam, meldingen) {
    const fouten = await pagina.evaluate(() => {
        const uit = [];
        for (const el of document.querySelectorAll('.regel-titel, .regel-onder, .knop, .tegel-bedrag, .held-bedrag, .navbalk-titel, .segment button, .stip')) {
            const stijl = getComputedStyle(el);
            if (stijl.textOverflow === 'ellipsis') continue;
            if (el.scrollWidth > el.clientWidth + 1) uit.push(`${el.className}: "${el.textContent.trim().slice(0, 40)}" past niet`);
        }
        if (document.documentElement.scrollWidth > window.innerWidth + 1) uit.push(`pagina is ${document.documentElement.scrollWidth}px breed`);
        return uit;
    });
    for (const f of fouten) meldingen.push(`${naam}: ${f}`);
}

(async () => {
    fs.mkdirSync(map, { recursive: true });
    const browser = await chromium.launch();
    const meldingen = [];
    for (const thema of themas) {
        const context = await browser.newContext({
            viewport: { width: 390, height: 844 },
            deviceScaleFactor: schaal,
            colorScheme: thema === 'donker' ? 'dark' : 'light',
            hasTouch: true,
            isMobile: true,
        });
        const pagina = await context.newPage();
        pagina.on('console', m => { if (m.type() === 'error') meldingen.push(`${thema} console: ${m.text()}`); });
        pagina.on('pageerror', e => meldingen.push(`${thema} fout: ${e.message}`));

        for (const [naam, adres] of schermen) {
            await pagina.goto(`${basis}/${adres}`);
            await klaar(pagina);
            await controleer(pagina, naam, meldingen);
            await pagina.screenshot({ path: path.join(map, `${naam}-${thema}.png`) });
        }

        // Tussenstanden.
        await pagina.goto(`${basis}/activeren`);
        await klaar(pagina);
        await pagina.locator('.code-invoer').fill('482');
        await pagina.waitForTimeout(300);
        await pagina.screenshot({ path: path.join(map, `activeren-code-${thema}.png`) });

        await pagina.goto(`${basis}/overzicht`);
        await klaar(pagina);
        await pagina.locator('.adm-knop').click();
        await pagina.waitForTimeout(700);
        await pagina.screenshot({ path: path.join(map, `administratie-kiezen-${thema}.png`) });

        // Camera toestaan, een foto, bijsnijden met de loep, een tweede pagina en dan versturen.
        await pagina.goto(`${basis}/scannen`);
        await klaar(pagina);
        await pagina.getByText('Camera toestaan').click();
        await pagina.waitForSelector('.sluiter');
        await pagina.waitForTimeout(400);
        await pagina.locator('.sluiter').click();
        await pagina.waitForTimeout(250);
        await pagina.screenshot({ path: path.join(map, `scannen-flits-${thema}.png`) });
        await pagina.waitForURL('**/scannen/bijsnijden**');
        await pagina.waitForSelector('.hoekgreep');
        await pagina.waitForTimeout(500);
        const greep = await pagina.locator('.hoekgreep').nth(1).boundingBox();
        await pagina.mouse.move(greep.x + greep.width / 2, greep.y + greep.height / 2);
        await pagina.mouse.down();
        for (let i = 1; i <= 8; i++) await pagina.mouse.move(greep.x + greep.width / 2 + i, greep.y + greep.height / 2 - i);
        await pagina.waitForTimeout(200);
        await pagina.screenshot({ path: path.join(map, `bijsnijden-loep-${thema}.png`) });
        await pagina.mouse.up();
        await pagina.waitForTimeout(300);
        await pagina.getByText('Pagina erbij').click();
        await pagina.waitForSelector('.sluiter');
        await pagina.waitForTimeout(400);
        await pagina.locator('.sluiter').click();
        await pagina.waitForURL('**/scannen/bijsnijden?pagina=1');
        await pagina.waitForTimeout(500);
        await pagina.getByText('Klaar', { exact: true }).click();
        await pagina.waitForURL('**/scannen/versturen**');
        await pagina.waitForTimeout(900);
        await pagina.screenshot({ path: path.join(map, `scannen-twee-${thema}.png`) });

        await pagina.goto(`${basis}/scannen/versturen?paginas=1`);
        await klaar(pagina);
        await pagina.locator('.onderbalk .knop').click();
        await pagina.waitForURL('**/ingestuurd');
        await pagina.waitForTimeout(900);
        await pagina.screenshot({ path: path.join(map, `ingestuurd-bezig-${thema}.png`) });
        await pagina.waitForTimeout(5000);
        await pagina.screenshot({ path: path.join(map, `ingestuurd-geboekt-${thema}.png`) });

        await pagina.goto(`${basis}/meer`);
        await klaar(pagina);
        await pagina.locator('.knop-warm').click();
        await pagina.waitForTimeout(700);
        await pagina.screenshot({ path: path.join(map, `uitloggen-${thema}.png`) });

        // Bank: de bladen uploaden en filter, een veeg halverwege naar rechts (privé) en naar links (foto), dan helemaal:
        // privé met "Ongedaan maken".
        await pagina.goto(`${basis}/bank`);
        await klaar(pagina);
        for (const [naam, tegel] of [['bank-uploaden', 'Uploaden'], ['bank-filter', 'Filter']]) {
            await pagina.locator('.snelknop', { hasText: tegel }).click();
            await pagina.waitForTimeout(700);
            await pagina.screenshot({ path: path.join(map, `${naam}-${thema}.png`) });
            await pagina.keyboard.press('Escape');
            await pagina.locator('.blad-achter').click({ position: { x: 20, y: 20 } }).catch(() => {});
            await pagina.waitForTimeout(600);
        }
        const regel = pagina.locator('.veeg[data-veeg="aan"] .veeg-voor').first();
        const vak = await regel.boundingBox();
        const midden = vak.y + vak.height / 2;
        for (const [naam, tot] of [['bank-veeg-prive', 150], ['bank-veeg-foto', -150]]) {
            await pagina.mouse.move(vak.x + vak.width / 2, midden);
            await pagina.mouse.down();
            for (let i = 1; i <= 8; i++) await pagina.mouse.move(vak.x + vak.width / 2 + tot * i / 8, midden + 1);
            await pagina.waitForTimeout(250);
            await pagina.screenshot({ path: path.join(map, `${naam}-${thema}.png`) });
            await pagina.mouse.move(vak.x + vak.width / 2, midden);
            await pagina.mouse.up();
            await pagina.waitForTimeout(600);
        }
        await pagina.mouse.move(vak.x + 40, midden);
        await pagina.mouse.down();
        for (let i = 1; i <= 10; i++) await pagina.mouse.move(vak.x + 40 + 220 * i / 10, midden + 1);
        await pagina.mouse.up();
        await pagina.waitForTimeout(1300);
        await pagina.screenshot({ path: path.join(map, `bank-prive-melding-${thema}.png`) });
        await pagina.locator('.melding-actie').click();
        await pagina.waitForTimeout(900);
        // Scrollen: de kop krimpt tot de smalle balk, de dag blijft bovenaan.
        await pagina.mouse.wheel(0, 520);
        await pagina.waitForTimeout(700);
        await pagina.screenshot({ path: path.join(map, `bank-gescrold-${thema}.png`) });
        await pagina.mouse.wheel(0, -2000);
        await pagina.waitForTimeout(500);
        // Vegen naar de spaarrekening.
        await pagina.locator('.rekeningrij').evaluate(r => r.scrollTo({ left: r.clientWidth, behavior: 'instant' }));
        await pagina.waitForTimeout(1200);
        await pagina.screenshot({ path: path.join(map, `bank-spaarrekening-${thema}.png`) });

        await context.close();

        // Het ontwerpbord, per rij.
        const bord = await browser.newContext({ viewport: { width: 2300, height: 1200 }, deviceScaleFactor: schaal, colorScheme: thema === 'donker' ? 'dark' : 'light' });
        const b = await bord.newPage();
        // Elk scherm op het bord houdt een eigen verbinding open: niet wachten op een stil netwerk, wel op het laden.
        await b.goto(`${basis}/ontwerp.html`, { waitUntil: 'load' });
        await b.waitForTimeout(4000);
        for (const rij of await b.locator('section.rij').all()) {
            const id = await rij.getAttribute('id');
            await rij.screenshot({ path: path.join(map, `bord-${id}-${thema}.png`) });
        }
        await bord.close();
    }
    await browser.close();
    if (meldingen.length) {
        console.log(meldingen.join('\n'));
        process.exitCode = 1;
    } else {
        console.log(`klaar: ${map}`);
    }
})();
