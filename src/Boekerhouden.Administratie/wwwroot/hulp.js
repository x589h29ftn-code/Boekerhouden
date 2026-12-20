// De documentatie (/hulp): zoeken in de hoofdstukken en in de inhoudsopgave het hoofdstuk aangeven waar je bent.
// Zoeken laat alleen de hoofdstukken (section[id]) staan waarin het woord voorkomt, ook in de inhoudsopgave, en licht
// het woord op met de CSS Custom Highlight API (::highlight(hulp-zoek)), zonder de tekst van Blazor aan te raken.
// Escape wist het zoeken. Blazor tekent de pagina; dit script zet alleen hidden, aria-current en de markering.

const staat = new WeakMap();
const MARKERING = 'hulp-zoek';

/** Gewone tekst om te vergelijken: kleine letters, witruimte als één spatie. */
const gewoon = tekst => tekst.toLowerCase().replace(/\s+/g, ' ');

export function start(hulp) {
    if (!hulp || staat.has(hulp)) return;
    const inhoud = hulp.querySelector('.hulp-inhoud');
    const zoek = hulp.querySelector('.hulp-zoek input');
    const niets = hulp.querySelector('.hulp-niets');
    const secties = [...hulp.querySelectorAll('.hulp-tekst section[id]')];
    const regels = new Map([...inhoud.querySelectorAll('li[data-hoofdstuk]')].map(li => [li.dataset.hoofdstuk, li]));
    let wacht = 0;

    // Het hoofdstuk waar je bent: het laatste dat bovenin voorbij is; onderaan (verder scrollen kan niet) het
    // hoofdstuk uit de link als dat in beeld staat, anders het laatste.
    const markeer = () => {
        wacht = 0;
        const zichtbaar = secties.filter(s => !s.hidden);
        let huidig = zichtbaar[0] ?? null;
        for (const s of zichtbaar) if (s.getBoundingClientRect().top <= 120) huidig = s;
        const pagina = document.scrollingElement;
        if (zichtbaar.length && pagina.scrollTop + pagina.clientHeight >= pagina.scrollHeight - 2) {
            const doel = document.getElementById(decodeURIComponent(location.hash.slice(1)));
            huidig = zichtbaar.includes(doel) && doel.getBoundingClientRect().top < innerHeight ? doel : huidig;
        }
        for (const [id, li] of regels) {
            const a = li.querySelector('a');
            if (huidig?.id === id) {
                if (a.getAttribute('aria-current') !== 'true') {
                    a.setAttribute('aria-current', 'true');
                    // Houd het huidige hoofdstuk in beeld in een lange inhoudsopgave (alleen de inhoudsopgave scrolt).
                    const r = li.getBoundingClientRect(), n = inhoud.getBoundingClientRect();
                    if (r.top < n.top || r.bottom > n.bottom) inhoud.scrollTop += r.top - n.top - n.height / 2;
                }
            } else a.removeAttribute('aria-current');
        }
    };
    const plan = () => { if (!wacht) wacht = requestAnimationFrame(markeer); };

    // Alleen de hoofdstukken met het woord; het woord zelf licht op.
    const filter = () => {
        const woord = gewoon(zoek.value.trim());
        const bereiken = [];
        let gevonden = 0;
        for (const s of secties) {
            const past = !woord || gewoon(s.textContent).includes(woord);
            s.hidden = !past;
            regels.get(s.id)?.toggleAttribute('hidden', !past);
            if (!past) continue;
            gevonden++;
            if (!woord) continue;
            const loper = document.createTreeWalker(s, NodeFilter.SHOW_TEXT);
            for (let knoop = loper.nextNode(); knoop; knoop = loper.nextNode()) {
                const tekst = knoop.data.toLowerCase();
                for (let i = tekst.indexOf(woord); i >= 0; i = tekst.indexOf(woord, i + woord.length)) {
                    const bereik = new Range(); bereik.setStart(knoop, i); bereik.setEnd(knoop, i + woord.length); bereiken.push(bereik);
                }
            }
        }
        niets.hidden = gevonden > 0;
        if (globalThis.CSS?.highlights) {
            if (bereiken.length) CSS.highlights.set(MARKERING, new Highlight(...bereiken)); else CSS.highlights.delete(MARKERING);
        }
        if (woord) document.scrollingElement.scrollTo({ top: 0 });
        plan();
    };
    const toets = e => { if (e.key === 'Escape' && zoek.value) { e.preventDefault(); zoek.value = ''; filter(); } };

    zoek.addEventListener('input', filter);
    zoek.addEventListener('keydown', toets);
    document.addEventListener('scroll', plan, { passive: true });
    window.addEventListener('resize', plan);
    window.addEventListener('hashchange', plan);
    staat.set(hulp, { zoek, filter, toets, plan });
    // De browser springt bij /hulp#bank pas na het tekenen naar het hoofdstuk; markeer daarna nog eens.
    markeer(); setTimeout(plan, 300);
}

export function stop(hulp) {
    const s = staat.get(hulp);
    if (!s) return;
    staat.delete(hulp);
    s.zoek.removeEventListener('input', s.filter);
    s.zoek.removeEventListener('keydown', s.toets);
    document.removeEventListener('scroll', s.plan);
    window.removeEventListener('resize', s.plan);
    window.removeEventListener('hashchange', s.plan);
    if (globalThis.CSS?.highlights) CSS.highlights.delete(MARKERING);
}
