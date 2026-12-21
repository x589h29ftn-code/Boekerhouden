// Kleine bewegingen die CSS alleen niet kan: een bedrag dat bij het openen van een scherm optelt (data-telop = het
// bedrag in hele euro's), vegen tussen rekeningen, vegen over een betaling en het kader bij het bijsnijden. Het eindbedrag op het scherm komt altijd van de server; dit script laat het alleen oplopen en
// zet daarna precies die tekst terug. Niets bij "minder beweging", en geen inline script (CSP): als module geladen.
const minder = window.matchMedia('(prefers-reduced-motion: reduce)');
const getal = new Intl.NumberFormat('nl-NL', { maximumFractionDigits: 0 });
const bezig = new WeakSet();

function telOp(element) {
    if (bezig.has(element) || minder.matches) return;
    const doel = Number(element.dataset.telop);
    const tekst = element.firstChild;
    if (!Number.isFinite(doel) || !tekst || tekst.nodeType !== Node.TEXT_NODE) return;
    const eind = tekst.nodeValue;
    const duur = 900;
    const start = performance.now();
    bezig.add(element);
    const stap = nu => {
        // Het element is weg (een ander scherm) of Blazor heeft de tekst intussen zelf veranderd: stoppen.
        if (!element.isConnected || element.firstChild !== tekst) return;
        const t = Math.min(1, (nu - start) / duur);
        const zacht = 1 - Math.pow(2, -10 * t);
        const waarde = Math.round(doel * (t === 1 ? 1 : zacht));
        tekst.nodeValue = t === 1 ? eind : (waarde < 0 ? '-' : '') + '€ ' + getal.format(Math.abs(waarde));
        if (t < 1) requestAnimationFrame(stap);
    };
    requestAnimationFrame(stap);
}

// Rekeningen in de kop van de bank: vegen tussen de rekeningen (scroll-snap). Komt de rij tot stilstand op een andere
// rekening, dan drukt dit de verborgen knop van die rekening in (Blazor haalt de betalingen op). Bij het openen staat de
// rij op de gekozen rekening (data-huidig).
const rijen = new WeakSet();

function rekeningrij(rij) {
    if (rijen.has(rij)) return;
    rijen.add(rij);
    const naar = Number(rij.dataset.huidig || 0);
    if (naar > 0) rij.scrollLeft = naar * rij.clientWidth;
    let wacht;
    const stil = () => {
        const i = Math.round(rij.scrollLeft / Math.max(1, rij.clientWidth));
        if (String(i) !== rij.dataset.huidig) rij.closest('.bankkop')?.querySelector(`[data-kies-rekening="${i}"]`)?.click();
    };
    if ('onscrollend' in window) rij.addEventListener('scrollend', stil);
    else rij.addEventListener('scroll', () => { clearTimeout(wacht); wacht = setTimeout(stil, 140); });
    // Een rekening gekozen met de tabs: de rij schuift mee.
    new MutationObserver(() => {
        const i = Number(rij.dataset.huidig || 0);
        if (Math.round(rij.scrollLeft / Math.max(1, rij.clientWidth)) !== i) rij.scrollTo({ left: i * rij.clientWidth, behavior: minder.matches ? 'instant' : 'smooth' });
    }).observe(rij, { attributes: true, attributeFilter: ['data-huidig'] });
}

// Bijsnijden: de vier hoeken en de vier randen van het kader verslepen, met een loep boven de vinger. De hoeken staan
// als deel van de foto (0 tot 1) in data-punten; na het loslaten gaan ze naar het verborgen veld (data-punten-uit), zodat
// Blazor ze heeft. Werkt ook als de foto een kwartslag gedraaid is (draai-1 t/m draai-3).
const vlakken = new WeakSet();

function bijsnijden(vlak) {
    if (vlakken.has(vlak)) return;
    vlakken.add(vlak);
    const uit = vlak.closest('.bijsnijden')?.querySelector('[data-punten-uit]');
    const buiten = vlak.querySelector('.bijsnij-buiten');
    const rand = vlak.querySelector('.bijsnij-rand');
    const loep = vlak.querySelector('.loep');
    const foto = vlak.querySelector('.bijsnij-foto');
    const kopie = foto.cloneNode();
    loep.appendChild(kopie);
    const klem = v => Math.min(1, Math.max(0, v));
    const lees = t => {
        const r = (t || '').split(';').map(d => d.split(',').map(Number));
        return r.length === 4 && r.every(x => x.length === 2 && x.every(Number.isFinite)) ? r : [[0, 0], [1, 0], [1, 1], [0, 1]];
    };
    let p = lees(vlak.dataset.punten);
    let laatst = vlak.dataset.punten;

    const teken = () => {
        const pts = p.map(([x, y]) => `${(x * 100).toFixed(2)},${(y * 100).toFixed(2)}`);
        rand.setAttribute('points', pts.join(' '));
        buiten.setAttribute('d', `M0 0H100V100H0Z M${pts.join(' L')} Z`);
        vlak.querySelectorAll('[data-hoek]').forEach(g => {
            const [x, y] = p[Number(g.dataset.hoek)];
            g.style.left = `${x * 100}%`;
            g.style.top = `${y * 100}%`;
        });
        vlak.querySelectorAll('[data-rand]').forEach(g => {
            const i = Number(g.dataset.rand);
            const a = p[i], b = p[(i + 1) % 4];
            g.style.left = `${(a[0] + b[0]) * 50}%`;
            g.style.top = `${(a[1] + b[1]) * 50}%`;
        });
    };

    const bewaar = () => {
        const t = p.map(([x, y]) => `${x.toFixed(4)},${y.toFixed(4)}`).join(';');
        laatst = t;
        vlak.dataset.punten = t;
        if (uit) {
            uit.value = t;
            uit.dispatchEvent(new Event('change', { bubbles: true }));
        }
    };

    // Van de vinger naar de foto: terug draaien en schalen om het midden van het vlak.
    const lokaal = e => {
        const r = vlak.getBoundingClientRect();
        const w = vlak.offsetWidth, h = vlak.offsetHeight;
        const n = Number((vlak.className.match(/draai-(\d)/) || [])[1] || 0);
        const schaal = n % 2 ? w / h : 1;
        const dx = e.clientX - (r.left + r.width / 2), dy = e.clientY - (r.top + r.height / 2);
        const a = -n * Math.PI / 2;
        const rx = (dx * Math.cos(a) - dy * Math.sin(a)) / schaal;
        const ry = (dx * Math.sin(a) + dy * Math.cos(a)) / schaal;
        return [klem((rx + w / 2) / w), klem((ry + h / 2) / h)];
    };

    const toonLoep = ([x, y]) => {
        const w = vlak.offsetWidth, h = vlak.offsetHeight, straal = 48, zoom = 2.4;
        loep.classList.add('aan');
        // Boven de vinger zoals je naar het scherm kijkt, ook als de foto gedraaid is; alleen eronder als er boven op
        // het scherm geen plaats is (onder de vinger zie je hem niet).
        const r = vlak.getBoundingClientRect();
        const n = Number((vlak.className.match(/draai-(\d)/) || [])[1] || 0), a = n * Math.PI / 2, schaal = n % 2 ? w / h : 1;
        const vingerY = r.top + r.height / 2 + ((x - .5) * w * Math.sin(a) + (y - .5) * h * Math.cos(a)) * schaal;
        const afstand = vingerY - 88 - straal > 4 ? -88 : 88;
        loep.style.left = `${x * w + afstand * Math.sin(a) / schaal}px`;
        loep.style.top = `${y * h + afstand * Math.cos(a) / schaal}px`;
        loep.style.setProperty('--loep-schaal', 1 / schaal);
        kopie.className = foto.className.replace('bijsnij-foto', 'loep-foto');
        kopie.style.width = `${w * zoom}px`;
        kopie.style.height = `${h * zoom}px`;
        kopie.style.transform = `translate(${straal - x * w * zoom}px, ${straal - y * h * zoom}px)`;
    };

    vlak.addEventListener('pointerdown', e => {
        const greep = e.target.closest('.greep');
        if (!greep) return;
        e.preventDefault();
        greep.setPointerCapture?.(e.pointerId);
        vlak.classList.add('sleept');
        greep.classList.add('actief');
        const hoek = greep.dataset.hoek !== undefined ? Number(greep.dataset.hoek) : null;
        const zijde = greep.dataset.rand !== undefined ? Number(greep.dataset.rand) : null;
        const start = lokaal(e);
        const begin = p.map(q => q.slice());
        const beweeg = ev => {
            const [x, y] = lokaal(ev);
            if (hoek !== null) {
                p[hoek] = [x, y];
            } else {
                // Een rand schuift recht op zichzelf: boven en onder omhoog of omlaag, links en rechts opzij.
                const a = zijde, b = (zijde + 1) % 4;
                if (zijde % 2 === 0) {
                    p[a] = [begin[a][0], klem(begin[a][1] + y - start[1])];
                    p[b] = [begin[b][0], klem(begin[b][1] + y - start[1])];
                } else {
                    p[a] = [klem(begin[a][0] + x - start[0]), begin[a][1]];
                    p[b] = [klem(begin[b][0] + x - start[0]), begin[b][1]];
                }
            }
            teken();
            toonLoep(hoek !== null ? p[hoek] : [x, y]);
        };
        const los = () => {
            greep.removeEventListener('pointermove', beweeg);
            greep.removeEventListener('pointerup', los);
            greep.removeEventListener('pointercancel', los);
            vlak.classList.remove('sleept');
            greep.classList.remove('actief');
            loep.classList.remove('aan');
            bewaar();
        };
        greep.addEventListener('pointermove', beweeg);
        greep.addEventListener('pointerup', los);
        greep.addEventListener('pointercancel', los);
    });

    // Blazor zet andere hoeken (Randen of Hele foto): opnieuw tekenen.
    new MutationObserver(() => {
        if (vlak.dataset.punten !== laatst) {
            laatst = vlak.dataset.punten;
            p = lees(laatst);
            teken();
        }
    }).observe(vlak, { attributes: true, attributeFilter: ['data-punten'] });
    teken();
}

function zoek(knoop) {
    if (knoop.nodeType !== Node.ELEMENT_NODE) return;
    if (knoop.matches('[data-telop]')) telOp(knoop);
    knoop.querySelectorAll('[data-telop]').forEach(telOp);
    if (knoop.matches('.rekeningrij')) rekeningrij(knoop);
    knoop.querySelectorAll('.rekeningrij').forEach(rekeningrij);
    if (knoop.matches('[data-bijsnijden]')) bijsnijden(knoop);
    knoop.querySelectorAll('[data-bijsnijden]').forEach(bijsnijden);
}

new MutationObserver(lijst => {
    for (const m of lijst) m.addedNodes.forEach(zoek);
}).observe(document.body, { childList: true, subtree: true });

// Vegen over een regel (bank): naar rechts = de knop data-veeg-rechts (privé), naar links = data-veeg-links (bon). De
// regel volgt de vinger; achter de regel verschijnt de actie, voorbij de drempel wordt hij voller (en trilt de telefoon
// kort). Loslaten voorbij de drempel schuift de regel weg en drukt de verborgen knop in (Blazor doet de rest); anders
// veert hij terug. Verticaal scrollen blijft gewoon werken (touch-action: pan-y). Een tik zonder vegen opent de regel.
const drempel = 0.32;
let geveegd = false;

window.addEventListener('click', e => {
    // Na een veeg geen klik op de regel (die zou het blad openen); deze luisteraar zit vóór die van Blazor.
    if (geveegd && e.target.closest?.('.veeg-voor')) {
        e.stopImmediatePropagation();
        e.preventDefault();
    }
    geveegd = false;
}, true);

document.addEventListener('pointerdown', start => {
    const voor = start.target.closest?.('.veeg[data-veeg="aan"] .veeg-voor');
    if (!voor || start.button !== 0) return;
    const veeg = voor.parentElement;
    const breedte = veeg.clientWidth;
    // Alleen een richting met een actie (de klant kiest ze bij Meer, Vegen); de andere kant geeft maar een beetje mee.
    const magRechts = !!veeg.querySelector('[data-veeg-rechts]');
    const magLinks = !!veeg.querySelector('[data-veeg-links]');
    let dx = 0;
    let bezig = false;
    let voorbij = false;

    const beweeg = e => {
        const x = e.clientX - start.clientX;
        const y = e.clientY - start.clientY;
        if (!bezig) {
            if (Math.abs(x) < 8 || Math.abs(x) < Math.abs(y) * 1.2) return;
            bezig = true;
            voor.setPointerCapture?.(start.pointerId);
            veeg.classList.add('bezig');
        }
        // Voorbij de rand een beetje weerstand; een richting zonder actie geeft nauwelijks mee.
        const mag = x > 0 ? magRechts : magLinks;
        dx = !mag ? x * 0.12 : Math.abs(x) > breedte * 0.8 ? Math.sign(x) * (breedte * 0.8 + (Math.abs(x) - breedte * 0.8) * 0.3) : x;
        voor.style.transform = `translateX(${dx}px)`;
        veeg.classList.toggle('naar-rechts', dx > 0);
        veeg.classList.toggle('naar-links', dx < 0);
        const nu = mag && Math.abs(dx) > breedte * drempel;
        if (nu !== voorbij) {
            voorbij = nu;
            veeg.classList.toggle('voorbij', voorbij);
            if (voorbij) navigator.vibrate?.(8);
        }
    };

    const los = () => {
        document.removeEventListener('pointermove', beweeg);
        document.removeEventListener('pointerup', los);
        document.removeEventListener('pointercancel', los);
        if (!bezig) return;
        geveegd = true;
        setTimeout(() => { geveegd = false; }, 400);
        veeg.classList.remove('bezig');
        voor.style.transition = 'transform 320ms cubic-bezier(.16, 1, .3, 1)';
        if (voorbij) {
            const knop = veeg.querySelector(dx > 0 ? '[data-veeg-rechts]' : '[data-veeg-links]');
            voor.style.transform = `translateX(${Math.sign(dx) * breedte}px)`;
            setTimeout(() => {
                knop?.click();
                // Blijft de regel staan (filter Alles), dan komt hij terug met de nieuwe stand.
                setTimeout(() => terug(veeg, voor), 260);
            }, 200);
        } else {
            terug(veeg, voor);
        }
    };

    document.addEventListener('pointermove', beweeg);
    document.addEventListener('pointerup', los);
    document.addEventListener('pointercancel', los);
});

function terug(veeg, voor) {
    if (!voor.isConnected) return;
    voor.style.transition = 'transform 420ms cubic-bezier(.34, 1.56, .64, 1)';
    voor.style.transform = '';
    veeg.classList.remove('voorbij');
    setTimeout(() => {
        voor.style.transition = '';
        veeg.classList.remove('naar-rechts', 'naar-links');
    }, 420);
}
