// Factuurviewer: toont een PDF met pdf.js en laat de gebruiker een gebied aanwijzen (slepen, of klikken op een woord).
// Het gebied gaat in PDF-punten naar de server; die haalt zelf de tekst eruit. Het verwerkscherm en het externe
// venster (voor een tweede beeldscherm) praten met elkaar via een BroadcastChannel per document.
import * as pdfjs from './lib/pdfjs/pdf.min.mjs';

pdfjs.GlobalWorkerOptions.workerSrc = new URL('./lib/pdfjs/pdf.worker.min.mjs', import.meta.url).href;

const standaardLettertypen = new URL('./lib/pdfjs/standard_fonts/', import.meta.url).href;

function maak(tag, klasse, tekst) {
    const element = document.createElement(tag);
    if (klasse) element.className = klasse;
    if (tekst !== undefined) element.textContent = tekst;
    return element;
}

/** Een icoon uit de lijnset van de huisstijl (iconen.svg), zoals <Icoon> in de schermen; alleen als versiering. */
function icoon(naam) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('class', 'icoon');
    svg.setAttribute('aria-hidden', 'true');
    svg.setAttribute('focusable', 'false');
    const gebruik = document.createElementNS('http://www.w3.org/2000/svg', 'use');
    gebruik.setAttribute('href', `_content/Boekerhouden.Huisstijl/iconen.svg#${naam}`);
    svg.append(gebruik);
    return svg;
}

class Viewer {
    /** @param bron het adres van de PDF, of (Windows-app) een stroom uit .NET met de inhoud. */
    constructor(container, bron, opties) {
        // Eén viewer per element: een vorige (ook een waarvan het scherm de koppeling nooit kreeg, bijv. bij snel
        // wisselen) gaat eerst helemaal weg, met zijn document, worker en luisteraars.
        container.viewer?.stop();
        container.viewer = this;
        this.opruimen = [];
        // pdf.js laat de belofte van een document dat tijdens het openen wordt opgeruimd soms nooit afgaan. Stoppen
        // breekt daarom elk wachten in laad() af, zodat laad() (en het scherm dat erop wacht) altijd terugkomt.
        this.gestoptBelofte = new Promise((_, afbreken) => {
            this.afbreken = afbreken;
        });
        this.gestoptBelofte.catch(() => {});
        this.container = container;
        this.bron = bron;
        this.opties = opties;
        // De zoom geldt voor alle facturen (per browser onthouden); het draaien per document.
        this.zoom = lees(zoomSleutel, 1);
        this.draai = opties.id ? lees(draaiSleutel + opties.id, 0) : 0;
        this.paginas = [];
        this.container.replaceChildren();
        this.container.classList.add('factuurviewer');

        const balk = maak('div', 'viewerbalk');
        // Een knop met tekst, of met een icoon (dan is de titel ook de naam voor een schermlezer).
        const knop = (inhoud, titel, actie) => {
            const b = maak('button', 'btn btn-sm btn-light');
            b.type = 'button';
            b.title = titel;
            if (typeof inhoud === 'string') b.textContent = inhoud;
            else {
                b.append(inhoud);
                b.setAttribute('aria-label', titel);
            }
            b.addEventListener('click', actie);
            balk.append(b);
            return b;
        };
        knop(icoon('magnifying-glass-minus'), 'Kleiner', () => this.zoomNaar(this.zoom / 1.2));
        knop(icoon('magnifying-glass-plus'), 'Groter', () => this.zoomNaar(this.zoom * 1.2));
        knop(icoon('arrows-out-line-horizontal'), 'Passend', () => this.zoomNaar(1));
        knop(icoon('arrow-clockwise'), 'Draaien (een kwartslag met de klok mee)', () => this.draaiKwart());
        this.doel = maak('span', 'viewerdoel small text-secondary ms-2');
        balk.append(this.doel);
        if (opties.extern) {
            const b = knop('Extern', 'In een apart venster openen (bijv. op een tweede beeldscherm)', opties.extern);
            b.classList.add('ms-auto');
        }
        this.vlak = maak('div', 'viewervlak');
        this.container.append(balk, this.vlak);
        this.waarneming = new ResizeObserver(() => this.tekenOpnieuw());
        // Ctrl+wiel (of knijpen op een touchpad) zoomt de factuur, niet de pagina.
        this.wiel = (e) => {
            if (!e.ctrlKey && !e.metaKey) return;
            e.preventDefault();
            this.zoomNaar(this.zoom * Math.exp(-e.deltaY / 500), true);
        };
        this.container.addEventListener('wheel', this.wiel, { passive: false });
    }

    /** Ctrl+plus, Ctrl+min en Ctrl+0 zoomen de factuur (in het externe venster, waar alleen de viewer staat). */
    toetsen(doel) {
        this.toetsdoel = doel;
        this.toets = (e) => {
            if (!e.ctrlKey && !e.metaKey) return;
            const zoom = { '+': this.zoom * 1.2, '=': this.zoom * 1.2, '-': this.zoom / 1.2, '0': 1 }[e.key];
            if (zoom === undefined) return;
            e.preventDefault();
            this.zoomNaar(zoom);
        };
        doel.addEventListener('keydown', this.toets);
    }

    async laad() {
        try {
            const bron = typeof this.bron === 'string'
                ? { url: this.bron, withCredentials: true }
                : { data: new Uint8Array(await this.tenzijGestopt(this.bron.arrayBuffer())) };
            if (this.gestopt) return;
            this.laden = pdfjs.getDocument({ ...bron, isEvalSupported: false, standardFontDataUrl: standaardLettertypen });
            this.pdf = await this.tenzijGestopt(this.laden.promise);
        } catch {
            if (!this.gestopt) this.vlak.replaceChildren(maak('p', 'text-secondary p-3', 'Dit document is niet als PDF te tonen.'));
            return;
        }
        try {
            for (let n = 1; n <= this.pdf.numPages; n++) {
                const pagina = await this.tenzijGestopt(this.pdf.getPage(n));
                if (this.gestopt) return;
                const vak = maak('div', 'pdfpagina');
                const canvas = maak('canvas');
                vak.append(canvas);
                this.vlak.append(vak);
                const item = { nummer: n, pagina, vak, canvas, viewport: null };
                this.paginas.push(item);
                if (this.opties.opGebied) this.selecteerbaar(item);
            }
        } catch (fout) {
            if (this.gestopt) return; // tijdens het laden gestopt: het document is al opgeruimd
            throw fout;
        }
        await this.teken();
        if (!this.gestopt) this.waarneming.observe(this.vlak);
    }

    /** Wacht op de belofte, maar niet langer dan tot de viewer stopt (dan volgt een fout). */
    tenzijGestopt(belofte) {
        return Promise.race([belofte, this.gestoptBelofte]);
    }

    /** Wat er bij stoppen nog meer weg moet (luisteraars, het kanaal), naast de viewer zelf. */
    bijStop(actie) {
        this.opruimen.push(actie);
    }

    /**
     * Klaar met deze viewer (een volgend document, of het scherm gaat dicht): een tekening die nog loopt stopt, de
     * luisteraars gaan eraf en het document (met de worker van pdf.js) wordt opgeruimd. Zonder dit bleef per factuur
     * een worker met de hele PDF in het geheugen staan.
     */
    stop() {
        if (this.gestopt) return;
        this.gestopt = true;
        if (this.container.viewer === this) this.container.viewer = null;
        this.afbreken(new Error('gestopt'));
        for (const actie of this.opruimen) actie();
        this.ronde = (this.ronde ?? 0) + 1;
        clearTimeout(this.wachten);
        clearTimeout(this.zoomWacht);
        this.waarneming.disconnect();
        this.container.removeEventListener('wheel', this.wiel);
        this.toetsdoel?.removeEventListener('keydown', this.toets);
        for (const item of this.paginas) item.taak?.cancel();
        this.laden?.destroy().catch(() => {});
    }

    breedte() {
        return Math.max(200, this.vlak.clientWidth - 24);
    }

    async teken() {
        if (this.gestopt) return;
        // Een nieuwe ronde (bijv. bij snel zoomen) breekt de vorige af: één tekening per canvas tegelijk.
        const ronde = (this.ronde = (this.ronde ?? 0) + 1);
        const breedte = this.breedte();
        this.getekendBij = breedte;
        const dpr = window.devicePixelRatio || 1;
        for (const item of this.paginas) {
            if (ronde !== this.ronde) return;
            item.taak?.cancel();
            const basis = item.pagina.getViewport({ scale: 1, rotation: this.draai });
            const viewport = item.pagina.getViewport({ scale: (breedte / basis.width) * this.zoom, rotation: this.draai });
            item.viewport = viewport;
            const { canvas } = item;
            canvas.width = Math.floor(viewport.width * dpr);
            canvas.height = Math.floor(viewport.height * dpr);
            canvas.style.width = `${Math.floor(viewport.width)}px`;
            canvas.style.height = `${Math.floor(viewport.height)}px`;
            item.vak.style.width = canvas.style.width;
            item.vak.querySelector('.selectie')?.remove();
            item.taak = item.pagina.render({ canvasContext: canvas.getContext('2d'), canvas, viewport, transform: dpr === 1 ? null : [dpr, 0, 0, dpr, 0, 0] });
            try {
                await item.taak.promise;
            } catch {
                return; // afgebroken door een nieuwere ronde
            }
        }
        if (ronde === this.ronde) this.tekenMarkering(false);
    }

    /** Laat de plekken (PDF-punten) oplichten waar het gekozen veld op de factuur staat, en scrolt naar de eerste. */
    markeer(plekken) {
        if (this.gestopt) return;
        this.markering = plekken ?? [];
        this.tekenMarkering(true);
    }

    tekenMarkering(scrollen) {
        this.container.querySelectorAll('.vindplaats').forEach((m) => m.remove());
        let eerste = null;
        for (const p of this.markering ?? []) {
            const item = this.paginas[p.pagina - 1];
            if (!item?.viewport) continue;
            const [xa, ya, xb, yb] = item.viewport.convertToViewportRectangle([p.x0, p.y0, p.x1, p.y1]);
            const vak = maak('div', 'vindplaats');
            vak.style.left = `${Math.min(xa, xb) - 2}px`;
            vak.style.top = `${Math.min(ya, yb) - 2}px`;
            vak.style.width = `${Math.abs(xb - xa) + 4}px`;
            vak.style.height = `${Math.abs(yb - ya) + 4}px`;
            item.vak.append(vak);
            eerste ??= vak;
        }
        if (scrollen && eerste) eerste.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    }

    tekenOpnieuw() {
        if (!this.pdf || Math.abs(this.breedte() - this.getekendBij) < 8) return;
        clearTimeout(this.wachten);
        this.wachten = setTimeout(() => this.teken(), 150);
    }

    /** @param geleidelijk bij het wiel: pas tekenen als het even stil is (anders tekent elke wielstap alle pagina's). */
    zoomNaar(zoom, geleidelijk = false) {
        this.zoom = Math.min(4, Math.max(0.4, zoom));
        bewaar(zoomSleutel, this.zoom);
        clearTimeout(this.zoomWacht);
        if (geleidelijk) this.zoomWacht = setTimeout(() => this.teken(), 120);
        else this.teken();
    }

    draaiKwart() {
        this.draai = (this.draai + 90) % 360;
        if (this.opties.id) bewaar(draaiSleutel + this.opties.id, this.draai || null);
        this.teken();
    }

    zetDoel(naam) {
        if (this.gestopt) return;
        this.doel.textContent = naam ? `Invullen: ${naam}` : '';
    }

    selecteerbaar(item) {
        let start = null;
        let kader = null;
        const punt = (e) => {
            const r = item.vak.getBoundingClientRect();
            return { x: Math.min(Math.max(e.clientX - r.left, 0), r.width), y: Math.min(Math.max(e.clientY - r.top, 0), r.height) };
        };
        const zet = (a, b) => {
            kader.style.left = `${Math.min(a.x, b.x)}px`;
            kader.style.top = `${Math.min(a.y, b.y)}px`;
            kader.style.width = `${Math.abs(a.x - b.x)}px`;
            kader.style.height = `${Math.abs(a.y - b.y)}px`;
        };
        item.vak.addEventListener('pointerdown', (e) => {
            if (e.button !== 0) return;
            e.preventDefault();
            item.vak.setPointerCapture(e.pointerId);
            this.container.querySelectorAll('.selectie').forEach((s) => s.remove());
            start = punt(e);
            kader = maak('div', 'selectie');
            item.vak.append(kader);
            zet(start, start);
        });
        item.vak.addEventListener('pointermove', (e) => {
            if (start) zet(start, punt(e));
        });
        item.vak.addEventListener('pointerup', (e) => {
            if (!start) return;
            const eind = punt(e);
            const klik = Math.abs(eind.x - start.x) < 4 && Math.abs(eind.y - start.y) < 4;
            if (klik) kader.remove();
            const [x0, y0] = item.viewport.convertToPdfPoint(start.x, start.y);
            const [x1, y1] = klik ? [x0 + 0.5, y0 + 0.5] : item.viewport.convertToPdfPoint(eind.x, eind.y);
            start = null;
            this.opties.opGebied(item.nummer, x0, y0, x1, y1);
        });
    }
}

const kanaal = (id) => new BroadcastChannel(`factuur-${id}`);

const zoomSleutel = 'boekerhouden.viewer.zoom';
const draaiSleutel = 'boekerhouden.viewer.draai.';

function lees(sleutel, standaard) {
    try {
        const waarde = Number(localStorage.getItem(sleutel));
        return Number.isFinite(waarde) && waarde > 0 ? waarde : standaard;
    } catch {
        return standaard;
    }
}

function bewaar(sleutel, waarde) {
    try {
        if (waarde === null) localStorage.removeItem(sleutel);
        else localStorage.setItem(sleutel, String(waarde));
    } catch {
        // Geen opslag: dan geldt het alleen nu.
    }
}

// Het externe venster van het verwerkscherm. De module blijft bestaan zolang de app open is, dus ook een volgende
// factuur (een nieuw scherm) weet dat het venster er nog is en toont daar zijn eigen document.
let externVenster = null;

/** Staat de factuurviewer in een apart venster (en is dat venster nog open)? */
export function externOpen() {
    return externVenster !== null && !externVenster.closed;
}

/** Alleen bekijken (bijv. bij een boeking): geen gebied aanwijzen, geen apart venster. */
export async function bekijk(container, bron, id) {
    // Het element is al weg (snel naar een andere pagina): niets te tonen.
    if (!container) return null;
    const viewer = new Viewer(container, bron, { id });
    await viewer.laad();
    return { sluit: () => viewer.stop() };
}

/**
 * Bekijken en een gebied aanwijzen, zonder apart venster (een ingelezen verkoopfactuur): het veld met de focus
 * (data-doel) bepaalt waar het gebied heen gaat; de viewer toont de naam van dat veld.
 */
export async function wijsAan(container, bron, id, dotnet) {
    if (!container) return null;
    let veld = null;
    const viewer = new Viewer(container, bron, {
        id,
        opGebied: (pagina, x0, y0, x1, y1) => dotnet.invokeMethodAsync('Gebied', veld?.doel ?? null, veld?.naam ?? null, pagina, x0, y0, x1, y1),
    });
    const focus = (e) => {
        const d = e.target?.dataset;
        if (!d?.doel) return;
        veld = { doel: d.doel, naam: d.doelnaam ?? d.doel };
        viewer.zetDoel(veld.naam);
    };
    document.addEventListener('focusin', focus);
    viewer.bijStop(() => document.removeEventListener('focusin', focus));
    await viewer.laad();
    return { sluit: () => viewer.stop() };
}

/** De viewer op het verwerkscherm; een gebied gaat naar .NET (Gebied), ook als het in het externe venster is aangewezen. */
export async function toon(container, bron, id, dotnet) {
    if (!container) return null;
    const verbinding = kanaal(id);
    // Het veld met de focus (data-doel) bepaalt hier, in de browser, waar een aangewezen gebied heen gaat.
    let veld = null;
    const focus = (e) => {
        const d = e.target?.dataset;
        if (d?.doel) veld = { doel: d.doel, naam: d.doelnaam ?? d.doel };
    };
    document.addEventListener('focusin', focus);
    const gebied = (pagina, x0, y0, x1, y1) => dotnet.invokeMethodAsync('Gebied', veld?.doel ?? null, veld?.naam ?? null, pagina, x0, y0, x1, y1);
    const viewer = new Viewer(container, bron, {
        id,
        opGebied: gebied,
        extern: () => dotnet.invokeMethodAsync('NaarExtern'),
    });
    verbinding.onmessage = (e) => {
        const m = e.data;
        if (m?.soort === 'gebied') gebied(m.pagina, m.x0, m.y0, m.x1, m.y1);
        else if (m?.soort === 'gesloten') dotnet.invokeMethodAsync('ExternGesloten');
        else if (m?.soort === 'geopend') verbinding.postMessage({ soort: 'doel', naam: viewer.laatsteDoel ?? '' });
    };
    viewer.bijStop(() => {
        verbinding.close();
        document.removeEventListener('focusin', focus);
    });
    await viewer.laad();
    // Na stoppen (een volgende viewer in hetzelfde element) doen doel en markeer niets meer: het kanaal is dicht.
    return {
        doel: (naam) => {
            if (viewer.gestopt) return;
            viewer.laatsteDoel = naam;
            viewer.zetDoel(naam);
            verbinding.postMessage({ soort: 'doel', naam });
        },
        markeer: (plekken) => {
            if (viewer.gestopt) return;
            viewer.markeer(plekken);
            verbinding.postMessage({ soort: 'markeer', plekken });
        },
        // Eén vast venster: bij de volgende factuur toont hetzelfde venster het nieuwe document.
        extern: (adres) => {
            if (externOpen()) externVenster.location.replace(adres);
            else externVenster = window.open(adres, 'factuurviewer', 'popup,width=900,height=1100');
        },
        sluit: () => viewer.stop(),
    };
}

// De viewer in het externe venster. In de Windows-app blijft dat venster bij een volgende factuur staan en roept het
// extern opnieuw aan: dan gaat eerst de vorige weg (kanaal, luisteraars, document), anders zoomt Ctrl+plus twee
// facturen tegelijk en blijft elke worker van pdf.js bestaan.
let externNu = null;

function externStop() {
    externNu?.();
    externNu = null;
}

/** Het externe venster: alleen de viewer; een gebied gaat via het kanaal naar het verwerkscherm. */
export async function extern(container, bron, id) {
    if (!container) return;
    const verbinding = kanaal(id ?? container.dataset.document);
    // Een volgende factuur in hetzelfde venster: eerst de vorige weg.
    externStop();
    const viewer = new Viewer(container, bron ?? container.dataset.url, {
        id: id ?? container.dataset.document,
        opGebied: (pagina, x0, y0, x1, y1) => verbinding.postMessage({ soort: 'gebied', pagina, x0, y0, x1, y1 }),
    });
    verbinding.onmessage = (e) => {
        if (e.data?.soort === 'doel') viewer.zetDoel(e.data.naam);
        else if (e.data?.soort === 'markeer') viewer.markeer(e.data.plekken);
    };
    // Alleen als het venster echt dichtgaat, niet bij een volgende factuur.
    const dicht = () => verbinding.postMessage({ soort: 'gesloten' });
    window.addEventListener('pagehide', dicht);
    viewer.toetsen(window);
    viewer.bijStop(() => {
        window.removeEventListener('pagehide', dicht);
        verbinding.close();
    });
    externNu = () => viewer.stop();
    await viewer.laad();
    if (!viewer.gestopt) verbinding.postMessage({ soort: 'geopend' });
}

/** Het externe venster zonder document (de volgende factuur is niet te tonen): de vorige blijft dan niet staan. */
export function externLeeg(container) {
    if (!container) return;
    externStop();
    container.replaceChildren(maak('p', 'text-secondary p-3', 'Dit document is niet als PDF te tonen.'));
}

const weergaveSleutel = 'boekerhouden.inkoop.weergave';

/** De weergave van het verwerkscherm (welke onderdelen zichtbaar zijn), per browser onthouden. */
export function leesWeergave() {
    try {
        return localStorage.getItem(weergaveSleutel);
    } catch {
        return null;
    }
}

export function bewaarWeergave(waarde) {
    try {
        localStorage.setItem(weergaveSleutel, waarde);
    } catch {
        // Geen opslag (bijv. privévenster): dan geldt de standaardweergave.
    }
}

const breedteSleutel = 'boekerhouden.inkoop.viewerbreedte';

/**
 * De scheiding tussen formulier en factuur: slepen maakt de factuur (rechts) breder of smaller, dubbelklikken zet de
 * standaardbreedte terug. De breedte wordt per browser onthouden.
 */
export function scheiding(handvat, paneel) {
    // Eén keer per element: het scherm kan dit vaker vragen (bijv. na heropenen). Niet meer als het al weg is.
    if (!handvat || !paneel || handvat.dataset.gekoppeld) return;
    handvat.dataset.gekoppeld = '1';
    const zet = (breedte) => {
        if (breedte) paneel.style.width = `${breedte}px`;
        else paneel.style.removeProperty('width');
    };
    try {
        const opgeslagen = Number(localStorage.getItem(breedteSleutel));
        if (opgeslagen > 0) zet(Math.min(opgeslagen, window.innerWidth * 0.8));
    } catch {
        // Geen opslag: de standaardbreedte.
    }

    let slepen = false;
    handvat.addEventListener('pointerdown', (e) => {
        slepen = true;
        handvat.setPointerCapture(e.pointerId);
        document.body.classList.add('scheiding-slepen');
        e.preventDefault();
    });
    handvat.addEventListener('pointermove', (e) => {
        if (!slepen) return;
        const rechts = paneel.getBoundingClientRect().right;
        // Het formulier links houdt minstens 520 pixels; de werkvoorraad links ervan telt mee.
        const formulier = paneel.parentElement.querySelector('.verwerken-formulier');
        const links = formulier ? formulier.getBoundingClientRect().left : paneel.parentElement.getBoundingClientRect().left;
        const max = Math.min(window.innerWidth * 0.8, rechts - links - 520 - handvat.offsetWidth);
        zet(Math.round(Math.min(max, Math.max(320, rechts - e.clientX - handvat.offsetWidth / 2))));
    });
    handvat.addEventListener('pointerup', () => {
        slepen = false;
        document.body.classList.remove('scheiding-slepen');
        try {
            localStorage.setItem(breedteSleutel, String(Math.round(paneel.getBoundingClientRect().width)));
        } catch {
            // Niet onthouden; de breedte geldt dan alleen nu.
        }
    });
    handvat.addEventListener('dblclick', () => {
        zet(null);
        try {
            localStorage.removeItem(breedteSleutel);
        } catch {
            // Niets te vergeten.
        }
    });
}

