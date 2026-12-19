// Het sleepvlak licht op zolang er bestanden boven hangen. Het bestandsveld zelf ligt over het vlak heen, dus het
// laten vallen en het kiezen doet de browser. Is het vlak al weg (snel naar een andere pagina), dan null: niets te koppelen.

// Hoeveel bestanden het veld per keer aan de pagina geeft (zoals openen.js en de pagina's); de rest volgt daarna.
const PerKeer = 250;

// Hoe vaak de gebruiker iets invulde of koos, behalve bestanden (typen, een keuzelijst, een vinkje). Na een inleesronde
// gaat de pagina alleen naar de werklijst als dit sinds het loslaten gelijk bleef: anders is wat er intussen is
// ingevuld weg (een ronde met scans kan minuten duren).
let invoer = 0;
for (const soort of ['input', 'change']) {
    document.addEventListener(soort, (e) => {
        if (!(e.target instanceof HTMLInputElement && e.target.type === 'file')) invoer++;
    }, true);
}

export function koppel(vlak) {
    if (!vlak) return null;
    let diepte = 0;
    const aan = (e) => {
        if (!e.dataTransfer?.types?.includes('Files') || !vrij(vlak)) return;
        diepte++;
        vlak.classList.add('sleept');
    };
    const uit = () => {
        diepte = Math.max(0, diepte - 1);
        if (diepte === 0) vlak.classList.remove('sleept');
    };
    const weg = () => {
        diepte = 0;
        vlak.classList.remove('sleept');
    };
    vlak.addEventListener('dragenter', aan);
    vlak.addEventListener('dragleave', uit);
    vlak.addEventListener('drop', weg);
    gekoppeld(vlak);
    return {
        leeg: () => leegVeld(vlak),
        geleverd: () => geleverd(vlak),
        invoer: () => invoer,
        neem: (gekozen) => neem(vlak, gekozen),
        los: () => {
            vlak.removeEventListener('dragenter', aan);
            vlak.removeEventListener('dragleave', uit);
            vlak.removeEventListener('drop', weg);
            ontkoppeld(vlak);
        },
    };
}

// Slepen op de hele pagina: zolang er bestanden boven het venster hangen, krijgt het onzichtbare bestandsveld (dat het
// hele venster bedekt) de muis en verschijnt de rand; loslaten valt dus op het bestandsveld en de browser leest in.
// Is het veld bezig (uitgeschakeld), of een ander bestandsveld op de pagina, dan geen rand: een uitgeschakeld veld neemt
// niets aan, en openen.js zet wat er dan wordt losgelaten in de rij voor na het inlezen.
export function koppelPagina(vlak) {
    if (!vlak) return null;
    let diepte = 0;
    const doel = document.documentElement;
    const aan = (e) => {
        if (!e.dataTransfer?.types?.includes('Files') || !vrij(vlak)) return;
        diepte++;
        vlak.classList.add('sleept');
    };
    const uit = () => {
        diepte = Math.max(0, diepte - 1);
        if (diepte === 0) vlak.classList.remove('sleept');
    };
    const weg = () => {
        diepte = 0;
        vlak.classList.remove('sleept');
    };
    doel.addEventListener('dragenter', aan);
    doel.addEventListener('dragleave', uit);
    doel.addEventListener('drop', weg);
    gekoppeld(vlak);
    return {
        leeg: () => leegVeld(vlak),
        geleverd: () => geleverd(vlak),
        invoer: () => invoer,
        neem: (gekozen) => neem(vlak, gekozen),
        los: () => {
            doel.removeEventListener('dragenter', aan);
            doel.removeEventListener('dragleave', uit);
            doel.removeEventListener('drop', weg);
            ontkoppeld(vlak);
        },
    };
}

// Alleen het veld (geen slepen): openen.js zet er bestanden in op een pagina met een eigen sleepvlak of een detailpagina.
export function koppelVeld(vlak) {
    if (!vlak) return null;
    gekoppeld(vlak);
    return {
        leeg: () => leegVeld(vlak),
        geleverd: () => geleverd(vlak),
        invoer: () => invoer,
        neem: (gekozen) => neem(vlak, gekozen),
        los: () => ontkoppeld(vlak),
    };
}

function veldVan(vlak) {
    return vlak.querySelector('input[type=file]');
}

// Vrij als geen bestandsveld op de pagina bezig is: ook niet een ander (bijv. overal inlezen met bestanden uit Windows
// op Inkoop). Anders begint loslaten hier een tweede ronde naast de lopende, en vervangt die de voortgang ervan;
// openen.js zet het dan in de rij voor dit vlak, na het lopende inlezen.
function vrij(vlak) {
    const veld = veldVan(vlak);
    return (!veld || !veld.disabled) && !document.querySelector('input[type=file]:disabled');
}

// Het veld is aan de pagina gekoppeld: openen.js zet er pas dan bestanden in (anders weet de pagina niet of ze van
// openen.js kwamen, en dus niet of ze mag wegnavigeren).
function gekoppeld(vlak) {
    veldVan(vlak)?.setAttribute('data-gekoppeld', '');
    vlak.addEventListener('change', gewijzigd, true);
}

function ontkoppeld(vlak) {
    vlak.removeEventListener('change', gewijzigd, true);
}

// Bij elke keer kiezen of slepen, vóór Blazor (capture): eerst inkorten, dan vasthouden wat de pagina krijgt.
function gewijzigd(e) {
    inkorten(e);
    vasthouden(e);
}

// Meer bestanden tegelijk dan het veld per keer aan de pagina geeft (bijv. een map van 600 facturen): de eerste nu, de
// rest in de rij van openen.js, die ze na dit inlezen in hetzelfde veld zet. Vóór Blazor (capture), zodat de pagina en
// het bericht met de namen naar de server (Opstart.MaximumBericht) nooit meer dan PerKeer bestanden krijgen.
function inkorten(e) {
    const veld = e.target;
    if (!(veld instanceof HTMLInputElement) || veld.type !== 'file' || !veld.files || veld.files.length <= PerKeer
        || typeof window.siferWacht !== 'function') return;
    const alle = Array.from(veld.files);
    const nu = new DataTransfer();
    alle.slice(0, PerKeer).forEach((b) => nu.items.add(b));
    veld.files = nu.files;
    window.siferWacht(alle.slice(PerKeer), veld);
}

// De bestanden van de laatste paar keer kiezen of slepen, per veld. De pagina leest ze hieruit (neem), niet uit het
// veld: gaat de gebruiker tijdens het inlezen naar een andere pagina, dan is het veld weg maar lezen deze door. Alleen
// voor een veld met data-vasthouden (de pagina neemt ze dan ook): anders bleven ze voor niets in het geheugen.
const vastgehouden = new WeakMap();

function vasthouden(e) {
    const veld = e.target;
    if (!(veld instanceof HTMLInputElement) || veld.type !== 'file' || !veld.hasAttribute('data-vasthouden')) return;
    const keren = vastgehouden.get(veld) || [];
    keren.push(Array.from(veld.files || []));
    if (keren.length > 4) keren.shift();
    vastgehouden.set(veld, keren);
}

// Voor de pagina: de bestanden met deze namen en grootten (de oudste keer die past; die en wat ervoor kwam, laat het
// veld los), om één voor één te lezen tot de ronde klaar is. Een fout als ze er niet zijn: dan leest de pagina uit het
// veld.
function neem(vlak, gekozen) {
    const veld = veldVan(vlak);
    const keren = (veld && vastgehouden.get(veld)) || [];
    const i = keren.findIndex((b) => b.length === gekozen.length
        && b.every((bestand, j) => bestand.name === gekozen[j].naam && bestand.size === gekozen[j].grootte));
    if (i < 0) throw new Error('De gekozen bestanden zijn niet vastgehouden.');
    const bestanden = keren[i];
    keren.splice(0, i + 1);
    return {
        lees: (j) => bestanden[j],
        los: () => { bestanden.length = 0; },
    };
}

// Of openen.js de bestanden in het veld zette (Openen met in Windows, of losgelaten terwijl het veld bezig was); het
// merkteken gaat er meteen af, zodat een volgende keer kiezen of slepen weer van de gebruiker is.
function geleverd(vlak) {
    const veld = veldVan(vlak);
    const ja = veld?.hasAttribute('data-geleverd') ?? false;
    veld?.removeAttribute('data-geleverd');
    return ja;
}

// Na het inlezen het bestandsveld leegmaken: anders geeft hetzelfde bestand nog eens kiezen geen "change" en gebeurt er
// niets (ook geen melding dat het een dubbele factuur is).
function leegVeld(vlak) {
    const veld = veldVan(vlak);
    if (veld) veld.value = '';
}
