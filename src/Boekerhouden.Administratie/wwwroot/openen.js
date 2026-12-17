// Bestanden die niet in een sleepvlak vallen: geopend vanuit Windows (dubbelklikken, Openen met, op het pictogram
// slepen; de Windows-app geeft ze met window.siferOpen, zie Openen.cs), losgelaten op een pagina zonder sleepvlak of
// terwijl het sleepvlak nog bezig is, of meer dan een sleepvlak per keer aanneemt (window.siferWacht). Ze wachten in
// een rij tot er een veld vrij is en gaan dan in één keer naar dat veld, alsof ze erin gesleept zijn: overal inlezen van
// de administratie (dat herkent wat het is), het sleepvlak waar ze op losgelaten werden, of het auditfileveld bij Nieuwe
// administratie. Eén levering tegelijk: de volgende wacht tot de pagina klaar is met inlezen. Sifer navigeert nooit
// zelf weg (niet-opgeslagen werk): voor een auditfile staat er een knop in de melding linksonder, en kan er hier niets
// worden ingelezen, dan zegt de melding waarom (met Verwerpen).
// Wat binnenkwam in een administratie, gaat alleen vanzelf naar die administratie: staat er intussen een andere open
// (met de wisselaar), dan vraagt de melding het eerst. Wat buiten een administratie binnenkwam (de startpagina), gaat
// naar de administratie die de gebruiker daarna opent.
// Geen inline scripts (CSP): dit bestand wordt los geladen, in de webapp en in de Windows-app.

// Hoeveel bestanden per keer naar een veld (overal inlezen leest er niet meer tegelijk); de rest volgt daarna.
const PerKeer = 250;

// Zo lang wachten op een veld dat na een levering niet bezig wordt (bijv. omdat de pagina niets met de bestanden deed).
const HoogstensBezig = 15000;

// { bestand: File, doel: id van het veld waar het op losgelaten werd, of null, administratie: id van de administratie die
// open stond toen het binnenkwam, of null, naam: de naam daarvan }
const wachtend = [];
let nietIngelezen = [];     // wat de Windows-app niet kon doorgeven (te groot, onleesbaar), als regel in de melding
const delen = new Map();    // de stukken van een bestand uit Windows, per sleutel
let lopend = null;          // { veld, sinds, uit }: het veld van de laatste levering, tot het klaar is met inlezen
let melding = null;
let getoond = '';
let gepland = false;

const soorten = { '.pdf': 'application/pdf', '.xml': 'application/xml', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.png': 'image/png' };

const isAuditfile = (w) => /\.xaf$/i.test(w.bestand.name);

// De administratie van de pagina (uit het adres), of null buiten een administratie.
function administratie() {
    const id = /^\/a\/([0-9a-f-]{36})(\/|$)/i.exec(location.pathname);
    return id ? id[1].toLowerCase() : null;
}

// Een binnengekomen bestand, met de administratie die toen open stond.
function erbij(bestand, doel) {
    const id = administratie();
    const naam = id ? document.querySelector('.wisselaar-naam')?.textContent.trim() || null : null;
    wachtend.push({ bestand, doel, administratie: id, naam });
}

// Mag vanzelf naar de administratie die nu open is: binnengekomen in deze administratie, of buiten een administratie.
const hier = (w) => !w.administratie || w.administratie === administratie();

// Het type zoals bij slepen, zodat de herkenning (bijv. een e-factuur) hetzelfde werkt.
function soort(naam) {
    const extensie = /\.[^.]+$/.exec(naam);
    return (extensie && soorten[extensie[0].toLowerCase()]) || '';
}

function bytes(base64) {
    const tekst = atob(base64);
    const uit = new Uint8Array(tekst.length);
    for (let i = 0; i < tekst.length; i++) uit[i] = tekst.charCodeAt(i);
    return uit;
}

// Een stuk van een bestand uit Windows (in stukken, zodat een groot bestand geen script van honderden MB wordt).
window.siferDeel = (sleutel, inhoud) => {
    if (!delen.has(sleutel)) delen.set(sleutel, []);
    delen.get(sleutel).push(bytes(inhoud));
    return true;
};

// De bestanden uit Windows: { naam, sleutel, grootte, gewijzigd } (de stukken kwamen met siferDeel), { naam, inhoud }
// (base64 in één keer, van een oudere Windows-app) of { naam, reden } (niet doorgegeven, bijv. te groot).
window.siferOpen = (lijst) => {
    for (const b of lijst || []) {
        if (b.reden) {
            // Halverwege onleesbaar of te groot geworden: de stukken die al kwamen, weg.
            delen.delete(b.sleutel);
            nietIngelezen.push(b.reden);
            continue;
        }

        const stukken = 'inhoud' in b ? [bytes(b.inhoud)] : delen.get(b.sleutel) || (b.grootte === 0 ? [] : null);
        delen.delete(b.sleutel);
        if (!stukken) {
            nietIngelezen.push(`${b.naam} is niet goed doorgegeven en is niet ingelezen; open hem nog eens.`);
            continue;
        }

        erbij(new File(stukken, b.naam, { type: soort(b.naam), lastModified: b.gewijzigd || Date.now() }), null);
    }

    // Even wachten: wat kort na elkaar komt (bijv. meer bestanden in Windows tegelijk geopend), wordt één keer inlezen.
    straks();
    return true;
};

// Een veld is vrij als Blazor en het sleepvlak het hebben gekoppeld en het niet bezig is; eerder gaan de bestanden verloren.
function vrij(veld) {
    return !!veld && !veld.disabled && veld.hasAttribute('data-gekoppeld') && veld._blazorInputFileNextFileId !== undefined;
}

// Of de pagina nog met inlezen bezig is: het veld van de vorige levering (tot het bezig is geweest en weer vrij is), of
// een ander bestandsveld (bijv. het sleepvlak van Inkoop dat 60 facturen inleest). Twee keer kort na elkaar in hetzelfde
// veld zou de bestanden van de eerste keer wissen.
function bezig() {
    if (lopend) {
        const { veld, sinds, uit } = lopend;
        if (!veld.isConnected || (uit && !veld.disabled) || (!uit && Date.now() - sinds > HoogstensBezig)) lopend = null;
    }

    return !!lopend || !!document.querySelector('input[type=file]:disabled');
}

function zet(veld, lijst) {
    const dt = new DataTransfer();
    lijst.forEach((w) => dt.items.add(w.bestand));
    for (const w of lijst) wachtend.splice(wachtend.indexOf(w), 1);
    volg(veld);

    // Het merkteken zegt de pagina dat de bestanden niet door de gebruiker op deze pagina zijn losgelaten: ze blijft staan.
    veld.setAttribute('data-geleverd', '');
    veld.files = dt.files;
    veld.dispatchEvent(new Event('change', { bubbles: true }));
}

// Het veld dat net bestanden kreeg, is bezig tot het uitgeschakeld is geweest en weer vrij is: dan de volgende. Ook als
// beide in één keer gebeurden.
function volg(veld) {
    const levering = { veld, sinds: Date.now(), uit: false };
    lopend = levering;
    const kijker = new MutationObserver((wijzigingen) => {
        if (wijzigingen.some((w) => w.oldValue === null) || veld.disabled) levering.uit = true;
        if (levering.uit && !veld.disabled) {
            kijker.disconnect();
            straks();
        }
    });
    kijker.observe(veld, { attributes: true, attributeFilter: ['disabled'], attributeOldValue: true });
    setTimeout(() => {
        if (!levering.uit) kijker.disconnect();
        straks();
    }, HoogstensBezig + 500);
}

// Meer bestanden in één keer in een sleepvlak dan het per keer aanneemt (sleepvlak.js): de rest wacht hier en gaat na
// dit inlezen naar hetzelfde veld (of, is de pagina intussen weg, naar overal inlezen).
window.siferWacht = (bestanden, veld) => {
    for (const bestand of bestanden || []) erbij(bestand, veld?.id || null);
    if (veld) volg(veld);
    straks();
    return true;
};

function lever() {
    gepland = false;
    if (!document.body) return;
    if (wachtend.length && !bezig()) {
        const auditfile = wachtend.find(isAuditfile);
        const auditveld = document.getElementById('auditfile');
        const rest = wachtend.filter((w) => !isAuditfile(w) && hier(w));
        const metDoel = rest.filter((w) => w.doel && document.getElementById(w.doel));
        const overal = document.getElementById('overal-inlezen');
        if (auditfile && vrij(auditveld)) {
            zet(auditveld, [auditfile]);
        } else if (metDoel.length) {
            // Losgelaten terwijl het sleepvlak bezig was: nu alsnog in dat vlak.
            const veld = document.getElementById(metDoel[0].doel);
            const groep = metDoel.filter((w) => w.doel === metDoel[0].doel);
            if (vrij(veld)) zet(veld, groep.slice(0, veld.multiple ? PerKeer : 1));
        } else if (rest.length && vrij(overal)) {
            zet(overal, rest.slice(0, PerKeer));
        }
    }

    toon();
}

function straks() {
    if (!gepland) {
        gepland = true;
        setTimeout(lever, 200);
    }
}

function naar(adres) {
    if (window.Blazor && typeof window.Blazor.navigateTo === 'function') window.Blazor.navigateTo(adres);
    else location.assign(adres);
}

function wat(lijst) {
    return lijst.length === 1 ? lijst[0].bestand.name : `${lijst.length} bestanden`;
}

// De gebruiker kiest het zelf: wat in een andere administratie binnenkwam, toch in deze inlezen.
function inDeze() {
    const id = administratie();
    if (!id) return;
    for (const w of wachtend) {
        if (!isAuditfile(w) && !hier(w)) Object.assign(w, { administratie: id, naam: null, doel: null });
    }

    toon();
    straks();
}

// De melding linksonder: wat er wacht en waarom, met de knoppen. Blijft staan tot alles is ingelezen of verworpen.
function toon() {
    const regels = [];
    const knoppen = [];
    const reden = document.querySelector('[data-inlezen-niet]')?.getAttribute('data-inlezen-niet');
    const auditfiles = wachtend.filter(isAuditfile);
    const opNieuw = location.pathname.replace(/\/+$/, '') === '/administraties/nieuw';
    const inAdministratie = administratie() !== null;
    // Binnengekomen in een andere administratie dan die nu open is (en hier kan worden ingelezen): eerst vragen.
    const elders = inAdministratie && !reden ? wachtend.filter((w) => !isAuditfile(w) && !hier(w)) : [];
    const rest = wachtend.filter((w) => !isAuditfile(w) && !elders.includes(w));

    if (auditfiles.length) {
        const naam = auditfiles[0].bestand.name;
        if (!opNieuw) {
            regels.push(`Van auditfile ${naam} een nieuwe administratie maken?`);
            knoppen.push(['Nieuwe administratie', () => naar('/administraties/nieuw')]);
        } else if (reden) {
            regels.push(`${naam} kan hier niet worden ingelezen: ${reden}.`);
        } else {
            regels.push(`${naam} ${bezig() ? 'wacht tot het inlezen klaar is' : 'klaar om in te lezen'}.`);
        }
    }

    if (rest.length) {
        const meer = rest.length > 1;
        if (reden && inAdministratie && !bezig()) {
            regels.push(`${wat(rest)} ${meer ? 'kunnen' : 'kan'} hier niet worden ingelezen: ${reden}.`);
        } else if (bezig()) {
            regels.push(`${wat(rest)} ${meer ? 'wachten' : 'wacht'} tot het inlezen klaar is.`);
        } else {
            regels.push(`${wat(rest)} klaar om in te lezen${inAdministratie ? '' : ': open een administratie'}.`);
        }
    }

    if (elders.length) {
        const namen = [...new Set(elders.map((w) => w.naam))];
        const waar = namen.length === 1 && namen[0] ? namen[0] : 'een andere administratie';
        regels.push(`${wat(elders)} ${elders.length > 1 ? 'zijn' : 'is'} geopend in ${waar}${waar.endsWith('.') ? '' : '.'}`);
        knoppen.push(['Inlezen in deze administratie', inDeze]);
    }

    regels.push(...nietIngelezen.slice(0, 3));
    if (nietIngelezen.length > 3) regels.push(`En nog ${nietIngelezen.length - 3} niet ingelezen.`);

    if (wachtend.length) knoppen.push(['Verwerpen', () => { wachtend.length = 0; nietIngelezen = []; toon(); }]);
    else if (nietIngelezen.length) knoppen.push(['Sluiten', () => { nietIngelezen = []; toon(); }]);

    const sleutel = JSON.stringify([regels, knoppen.map((k) => k[0])]);
    if (!regels.length) {
        melding?.remove();
        melding = null;
        getoond = '';
        return;
    }

    if (melding?.isConnected && sleutel === getoond) return;
    melding?.remove();
    melding = document.createElement('div');
    melding.className = 'melding-kort blijvend';
    melding.setAttribute('role', 'status');
    const tekst = document.createElement('span');
    tekst.className = 'melding-regels';
    tekst.textContent = regels.join('\n');
    melding.appendChild(tekst);
    for (const [naam, actie] of knoppen) {
        const knop = document.createElement('button');
        knop.type = 'button';
        knop.className = 'melding-actie';
        knop.textContent = naam;
        knop.addEventListener('click', actie);
        melding.appendChild(knop);
    }

    document.body.appendChild(melding);
    getoond = sleutel;
}

// Loslaten waar geen (vrij) sleepvlak ligt: niet de browser het bestand laten openen (de app zou weg zijn, of de PDF
// opent in een ander programma), maar in de rij. Op een pagina waar niets kan worden ingelezen (alleen inzien), of
// buiten de app (een los venster), mag loslaten niet.
function metBestanden(e) {
    return !!e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files');
}

// Een vrij bestandsveld neemt het zelf aan (het sleepvlak ligt er tijdens het slepen over).

function opVrijVeld(e) {
    return e.target instanceof HTMLInputElement && e.target.type === 'file' && !e.target.disabled;
}

function magLoslaten() {
    return !!document.querySelector('.kopbalk') && !document.querySelector('[data-inlezen-niet]');
}

addEventListener('dragover', (e) => {
    if (!metBestanden(e) || opVrijVeld(e)) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = magLoslaten() ? 'copy' : 'none';
});

addEventListener('drop', (e) => {
    if (!metBestanden(e) || opVrijVeld(e)) return;
    e.preventDefault();
    if (!magLoslaten()) return;
    // Het sleepvlak waar ze op vielen, of dat van de hele pagina; anders overal inlezen (dat herkent wat het is).
    const doel = e.target.closest?.('.sleepvlak')?.querySelector('input[type=file][data-sleepdoel]')
        ?? document.querySelector('input.paginasleep-veld[data-sleepdoel]');
    for (const bestand of Array.from(e.dataTransfer.files)) erbij(bestand, doel ? doel.id : null);
    straks();
});

// Zodra de pagina verandert (een veld verschijnt, komt vrij of is gekoppeld): opnieuw proberen. Niet bij wijzigingen
// van de eigen melding, anders roept die zichzelf steeds op.
new MutationObserver((wijzigingen) => {
    if (wachtend.length && wijzigingen.some((w) => !melding || !melding.contains(w.target))) straks();
}).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['disabled', 'data-gekoppeld'] });
