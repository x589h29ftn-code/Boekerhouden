// Het sleepvlak licht op zolang er bestanden boven hangen. Het bestandsveld zelf ligt over het vlak heen, dus het
// laten vallen en het kiezen doet de browser. Is het vlak al weg (snel naar een andere pagina), dan null: niets te koppelen.

// Hoeveel bestanden het veld per keer aan de pagina geeft (zoals openen.js en de pagina's); de rest volgt daarna.
const PerKeer = 250;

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
    vlak.addEventListener('change', inkorten, true);
}

function ontkoppeld(vlak) {
    vlak.removeEventListener('change', inkorten, true);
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
