// De factuurviewer (factuurviewer.js) bij snel wisselen van document: komt elke aanroep terug, ook als de volgende
// factuur komt terwijl pdf.js de vorige nog opent? En blijft er geen worker, kanaal of luisteraar achter, ook niet als
// het scherm de koppeling van de vorige viewer nooit kreeg? Zonder de app: het script en pdf.js komen rechtstreeks uit
// de repository, de PDF's maakt Chromium. Gebruik:
//   node scripts/ui/viewerwissel.js [wissels]
// Stopt met exitcode 1 als er iets niet klopt.
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

const wwwroot = path.join(__dirname, '..', '..', 'src', 'Boekerhouden.Administratie', 'wwwroot');
const wissels = Number(process.argv[2] ?? 80);
const fouten = [];
const fout = (tekst) => {
    fouten.push(tekst);
    console.log(`FOUT: ${tekst}`);
};

// Workers, kanalen en focusluisteraars tellen: wat gemaakt is, moet ook weer weg.
const tellers = `
window.teller = { workers: 0, workersWeg: 0, kanalen: 0, kanalenDicht: 0, focus: 0 };
const W = window.Worker;
window.Worker = class extends W {
    constructor(...a) { super(...a); window.teller.workers++; }
    terminate() { window.teller.workersWeg++; return super.terminate(); }
};
const K = window.BroadcastChannel;
window.BroadcastChannel = class extends K {
    constructor(...a) { super(...a); window.teller.kanalen++; }
    close() { if (!this.dicht) { this.dicht = true; window.teller.kanalenDicht++; } return super.close(); }
};
const aan = document.addEventListener.bind(document);
const uit = document.removeEventListener.bind(document);
const focus = new Set();
document.addEventListener = (soort, f, ...r) => { if (soort === 'focusin') { focus.add(f); window.teller.focus = focus.size; } return aan(soort, f, ...r); };
document.removeEventListener = (soort, f, ...r) => { if (soort === 'focusin') { focus.delete(f); window.teller.focus = focus.size; } return uit(soort, f, ...r); };
`;

(async () => {
    const browser = await chromium.launch();
    const maker = await browser.newPage();
    const pdfs = [];
    for (const n of [1, 3, 12]) {
        await maker.setContent(`<html><body>${Array.from({ length: n }, (_, i) => `<div style="page-break-after:always;font:40px sans-serif">Factuur pagina ${i + 1} ${'tekst '.repeat(400)}</div>`).join('')}</body></html>`);
        pdfs.push(await maker.pdf({ format: 'A4' }));
    }
    await maker.close();

    const page = await browser.newPage({ viewport: { width: 900, height: 1000 } });
    page.on('pageerror', (e) => fout(`fout in de pagina: ${e.message}`));
    await page.route('http://viewer.test/**', (route) => {
        const p = new URL(route.request().url()).pathname;
        if (p === '/') {
            return route.fulfill({ contentType: 'text/html', body: `<!doctype html><html><head><script>${tellers}</script></head><body><div id="c" style="width:800px;height:900px"></div><input id="veld" data-doel="nummer" data-doelnaam="Factuurnummer"></body></html>` });
        }
        const f = path.join(wwwroot, p);
        if (!f.startsWith(wwwroot) || !fs.existsSync(f)) return route.fulfill({ status: 404, body: '' });
        return route.fulfill({ contentType: /\.m?js$/.test(p) ? 'text/javascript' : 'application/octet-stream', body: fs.readFileSync(f) });
    });
    await page.goto('http://viewer.test/');
    await page.evaluate(async (b64s) => {
        window.mod = await import('/factuurviewer.js');
        window.pdfs = b64s.map((s) => Uint8Array.from(atob(s), (c) => c.charCodeAt(0)));
        // Zoals een DotNetStreamReference in JS: een object met arrayBuffer().
        window.stroom = (i, vertraging = 0) => ({ arrayBuffer: () => new Promise((k) => setTimeout(() => k(window.pdfs[i].slice().buffer), vertraging)) });
        window.dotnet = { invokeMethodAsync: async () => {} };
        window.binnen = (belofte, ms) => Promise.race([belofte.then(() => 'klaar', (e) => `fout: ${e}`), new Promise((k) => setTimeout(() => k('hangt'), ms))]);
    }, pdfs.map((b) => b.toString('base64')));
    const teller = () => page.evaluate(() => ({ ...window.teller }));
    const rust = () => new Promise((k) => setTimeout(k, 400));

    // 1. Het losse venster: een volgende factuur op elk moment tijdens het openen van de vorige.
    let hangt = 0;
    for (let i = 0; i < wissels; i++) {
        const r = await page.evaluate(async (wacht) => {
            const c = document.getElementById('c');
            const eerste = window.mod.extern(c, window.stroom(2), 'a');
            await new Promise((k) => setTimeout(k, wacht));
            const tweede = window.mod.extern(c, window.stroom(0), 'b');
            return [await window.binnen(eerste, 3000), await window.binnen(tweede, 5000)];
        }, 30 + i);
        if (r[0] !== 'klaar' || r[1] !== 'klaar') hangt++;
    }
    if (hangt) fout(`extern: ${hangt} van ${wissels} wissels kwamen niet terug`);
    await page.evaluate(() => window.mod.externLeeg(document.getElementById('c')));
    await rust();
    let t = await teller();
    if (t.workers !== t.workersWeg) fout(`extern: ${t.workers - t.workersWeg} worker(s) bleven na externLeeg`);
    if (t.kanalen !== t.kanalenDicht) fout(`extern: ${t.kanalen - t.kanalenDicht} kanaal/kanalen bleven open`);
    console.log(`extern: ${wissels} wissels, ${t.workers} workers gemaakt en ${t.workersWeg} weer weg`);

    // 2. Het verwerkscherm, de boeking en de verkoopfactuur: het scherm kreeg de koppeling van de vorige viewer pas
    //    na de volgende (of nooit). Alleen de laatste wordt gesloten; er mag niets achterblijven.
    for (const soort of ['bekijk', 'wijsAan', 'toon']) {
        hangt = 0;
        for (let i = 0; i < Math.min(wissels, 40); i++) {
            let r;
            try {
                r = await page.evaluate(async ({ soort, wacht }) => {
                    const c = document.getElementById('c');
                    const start = (bron, id) => soort === 'bekijk' ? window.mod.bekijk(c, bron, id) : window.mod[soort](c, bron, id, window.dotnet);
                    const eerste = start(window.stroom(2, 20), 'x');
                    await new Promise((k) => setTimeout(k, wacht));
                    const tweede = start(window.stroom(1), 'y');
                    const uitkomst = [await window.binnen(eerste, 3000), await window.binnen(tweede, 5000)];
                    // De oude koppeling (later binnen) mag de nieuwe viewer niet raken.
                    // (Niet wachten op een belofte die hangt of misging.)
                    const oud = uitkomst[0] === 'klaar' ? await eerste : null;
                    const nieuw = uitkomst[1] === 'klaar' ? await tweede : null;
                    if (!nieuw) return { uitkomst };
                    if (soort === 'toon') {
                        nieuw.markeer([{ pagina: 1, x0: 50, y0: 50, x1: 150, y1: 80 }]);
                        oud?.doel('Oud');
                        oud?.markeer([]);
                        nieuw.doel('Factuurnummer');
                    }
                    const markering = c.querySelectorAll('.vindplaats').length;
                    const doel = c.querySelector('.viewerdoel')?.textContent ?? '';
                    nieuw.sluit();
                    oud?.sluit();
                    return { uitkomst, markering, doel };
                }, { soort, wacht: i * 3 });
            } catch (e) {
                fout(`${soort}: ${e.message.split('\n')[0]}`);
                break;
            }
            if (r.uitkomst[0] !== 'klaar' || r.uitkomst[1] !== 'klaar') hangt++;
            if (soort === 'toon' && r.markering !== undefined && (r.markering !== 1 || r.doel !== 'Invullen: Factuurnummer')) {
                fout(`toon: de oude koppeling raakte de nieuwe viewer (markeringen ${r.markering}, doel "${r.doel}")`);
                break;
            }
        }
        if (hangt) fout(`${soort}: ${hangt} wissels kwamen niet terug`);
        await rust();
        t = await teller();
        if (t.workers !== t.workersWeg) fout(`${soort}: ${t.workers - t.workersWeg} worker(s) bleven achter`);
        if (t.kanalen !== t.kanalenDicht) fout(`${soort}: ${t.kanalen - t.kanalenDicht} kanaal/kanalen bleven open`);
        if (t.focus !== 0) fout(`${soort}: ${t.focus} focusluisteraar(s) bleven achter`);
        console.log(`${soort}: ${t.workers} workers gemaakt en ${t.workersWeg} weer weg`);
    }

    // 3. Een gewone factuur toont nog gewoon zijn pagina's.
    const [paginas, verwacht] = await page.evaluate(async () => {
        const pdfjs = await import('/lib/pdfjs/pdf.min.mjs');
        const pdf = await pdfjs.getDocument({ data: window.pdfs[1].slice(), isEvalSupported: false }).promise;
        const verwacht = pdf.numPages;
        await pdf.destroy();
        const c = document.getElementById('c');
        const h = await window.mod.bekijk(c, window.stroom(1), 'z');
        const n = c.querySelectorAll('.pdfpagina canvas').length;
        h.sluit();
        return [n, verwacht];
    });
    if (paginas !== verwacht) fout(`bekijk: ${paginas} pagina's in beeld in plaats van ${verwacht}`);

    await browser.close();
    console.log(fouten.length ? `${fouten.length} fout(en).` : 'Alles in orde.');
    process.exit(fouten.length ? 1 : 0);
})();
