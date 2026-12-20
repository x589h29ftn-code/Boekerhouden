// Kleine bewegingen die CSS alleen niet kan: een bedrag dat bij het openen van een scherm optelt (data-telop = het
// bedrag in hele euro's), vegen tussen rekeningen en vegen over een betaling. Het eindbedrag op het scherm komt altijd van de server; dit script laat het alleen oplopen en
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
}

function zoek(knoop) {
    if (knoop.nodeType !== Node.ELEMENT_NODE) return;
    if (knoop.matches('[data-telop]')) telOp(knoop);
    knoop.querySelectorAll('[data-telop]').forEach(telOp);
    if (knoop.matches('.rekeningrij')) rekeningrij(knoop);
    knoop.querySelectorAll('.rekeningrij').forEach(rekeningrij);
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
        // Voorbij de rand een beetje weerstand.
        dx = Math.abs(x) > breedte * 0.8 ? Math.sign(x) * (breedte * 0.8 + (Math.abs(x) - breedte * 0.8) * 0.3) : x;
        voor.style.transform = `translateX(${dx}px)`;
        veeg.classList.toggle('naar-rechts', dx > 0);
        veeg.classList.toggle('naar-links', dx < 0);
        const nu = Math.abs(dx) > breedte * drempel;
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
