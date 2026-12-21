// Beweging die CSS alleen niet kan (de rest staat in beweging.css): een menu, venster of balk dat Blazor weghaalt,
// vervaagt nog even; het vlak achter het actieve menu-item en de streep onder het actieve tabblad schuiven van de oude
// naar de nieuwe plek; na een verwerkte bankmutatie schuiven de regels eronder aan; de grafieken bouwen zich één keer
// op. De pagina zelf beweegt niet: die staat er meteen. Met "minder beweging" in het besturingssysteem gebeurt er niets.
// Losse module (geen inline scripts, CSP); alles hangt aan één MutationObserver, die vóór het tekenen loopt.
if (!window.bewegingGekoppeld) {
  window.bewegingGekoppeld = true;

  const rustig = matchMedia('(prefers-reduced-motion: reduce)');
  const curve = 'cubic-bezier(.16, 1, .3, 1)';
  // Zonder ouder in de selector: als de observer loopt, zit het element al niet meer in de pagina.
  const verdwijnt = '.menu, .wisselaar-paneel, .venster-achtergrond, .zoekvenster-achter, .zoekvenster, .actiebalk';

  // ---------- Verdwijnen ----------
  const vertrokken = new WeakSet();

  function laatVerdwijnen(el, ouder, erna) {
    if (vertrokken.has(el) || el.isConnected || !ouder.isConnected) return;
    vertrokken.add(el);
    el.classList.add('gaat-weg');
    el.setAttribute('aria-hidden', 'true');
    el.inert = true;
    ouder.insertBefore(el, erna && erna.parentNode === ouder ? erna : null);
    const venster = el.matches('.zoekvenster') ? el : el.querySelector(':scope > .venster');
    venster?.animate([{ transform: 'none' }, { transform: 'translateY(-4px) scale(.99)' }], { duration: 120, easing: 'ease-in', fill: 'forwards' });
    const menu = el.matches('.menu, .wisselaar-paneel');
    const weg = el.animate(menu ? [{ opacity: 1, transform: 'none' }, { opacity: 0, transform: 'translateY(-3px)' }] : [{ opacity: 1 }, { opacity: 0 }],
      { duration: menu ? 100 : 120, easing: 'ease-in', fill: 'forwards' });
    weg.finished.then(() => el.remove(), () => el.remove());
  }

  // ---------- Schuiven: het actieve menu-item en het actieve tabblad ----------
  const reeksen = [
    { actief: '.zijmenu-link.actief', lijst: '.zijmenu, .beheermenu', deel: '::before' },
    { actief: '.paginatabs .nav-link.active', lijst: '.paginatabs', deel: '::after' },
  ];
  let vertrek = null;

  const plek = el => { const r = el.getBoundingClientRect(); return { links: r.left, rechts: r.right, boven: r.top, hoogte: r.height }; };
  // Dezelfde tabbladen (Inkoop: Te verwerken en Geboekt), ook als de pagina ze opnieuw tekende.
  const kenmerk = (el, lijst) => [...el.closest(lijst).querySelectorAll('.nav-link, .zijmenu-link')].map(a => a.getAttribute('href') ?? a.textContent.replace(/\d+/g, '')).join('|');

  document.addEventListener('click', () => {
    vertrek = { tijd: performance.now(), van: reeksen.map(r => {
      const el = document.querySelector(r.actief);
      return el && { el, plek: plek(el), kenmerk: kenmerk(el, r.lijst) };
    }) };
  }, true);

  function schuif() {
    if (!vertrek) return;
    if (performance.now() - vertrek.tijd > 3000) { vertrek = null; return; }
    reeksen.forEach((r, i) => {
      const van = vertrek.van[i];
      if (!van) return;
      const naar = document.querySelector(r.actief);
      if (!naar || naar === van.el) return;
      const nu = plek(naar);
      if (r.deel === '::after' && kenmerk(naar, r.lijst) !== van.kenmerk) { vertrek.van[i] = null; return; }
      vertrek.van[i] = null;
      if (Math.abs(nu.boven - van.plek.boven) < 1 && Math.abs(nu.links - van.plek.links) < 1) return;
      if (r.deel === '::before') {
        // Een inklapbare groep knipt af wat eruit steekt: tijdens het schuiven even niet.
        naar.closest('.zijmenu-binnen')?.animate([{ overflow: 'visible' }, { overflow: 'visible' }], { duration: 260 });
        naar.animate([{ transform: `translate(${van.plek.links - nu.links}px, ${van.plek.boven - nu.boven}px)` }, { transform: 'none' }], { duration: 260, easing: curve, pseudoElement: r.deel });
      } else {
        naar.animate([{ left: `${van.plek.links - nu.links}px`, right: `${nu.rechts - van.plek.rechts}px` }, { left: '0', right: '0' }],
          { duration: 240, easing: curve, pseudoElement: r.deel });
      }
    });
    if (vertrek.van.every(v => !v)) vertrek = null;
  }

  // ---------- De zijbalk houdt zijn plek bij een andere pagina, met het actieve item in beeld ----------
  let menu = null;
  let gescrold = 0;
  document.addEventListener('scroll', e => { if (e.target === menu) gescrold = menu.scrollTop; }, { capture: true, passive: true });

  function houdMenuOpPlek() {
    const nu = document.querySelector('.zijmenu');
    if (nu === menu) return;
    menu = nu;
    if (!nu || nu.scrollHeight <= nu.clientHeight) return;
    nu.scrollTop = gescrold;
    const actief = nu.querySelector('.zijmenu-link.actief');
    if (!actief) return;
    const a = actief.getBoundingClientRect(), m = nu.getBoundingClientRect();
    if (a.top < m.top) nu.scrollTop -= m.top - a.top + 8;
    else if (a.bottom > m.bottom) nu.scrollTop += a.bottom - m.bottom + 8;
    gescrold = nu.scrollTop;
  }

  // ---------- Een verwerkte mutatie: de regels eronder schuiven aan ----------
  let rijen = null;

  function onthoudRijen(rij) {
    const tabel = rij.closest('table');
    const boven = tabel.getBoundingClientRect().top;
    rijen = { rij, tabel, plekken: [] };
    for (let r = rij.nextElementSibling ?? rij.parentElement.nextElementSibling?.firstElementChild, n = 0; r && n < 40; n++) {
      rijen.plekken.push([r, r.getBoundingClientRect().top - boven]);
      r = r.nextElementSibling ?? r.parentElement.nextElementSibling?.firstElementChild;
    }
  }

  function sluitAan() {
    const { tabel, plekken } = rijen;
    rijen = null;
    if (!tabel.isConnected) return;
    const boven = tabel.getBoundingClientRect().top;
    const verschil = plekken.filter(([r]) => r.isConnected).map(([r, was]) => [r, was - (r.getBoundingClientRect().top - boven)]);
    for (const [r, dy] of verschil) {
      if (dy > 1 && dy < 200) r.animate([{ transform: `translateY(${dy}px)` }, { transform: 'none' }], { duration: 220, easing: curve });
    }
  }

  // ---------- Grafieken bouwen zich één keer op, bij het eerste dashboard na het openen ----------
  let getekend = 0;
  const grafieken = new WeakSet();

  function tekenGrafieken() {
    const nu = performance.now();
    if (getekend && nu - getekend > 900) return;
    for (const svg of document.querySelectorAll('.grafiekvlak > svg')) {
      if (grafieken.has(svg)) continue;
      grafieken.add(svg);
      getekend ||= nu;
      const speel = (el, beelden, opties) => { el.animate(beelden, { easing: curve, fill: 'backwards', ...opties }).currentTime = nu - getekend; };
      const nul = svg.querySelector('.raster.nul')?.getAttribute('y1') ?? '0';
      svg.querySelectorAll('.staaf').forEach((s, i) => speel(s, [{ transform: 'scaleY(0)', transformOrigin: `0 ${nul}px` }, { transform: 'none', transformOrigin: `0 ${nul}px` }],
        { duration: 420, delay: i * 9 }));
      const lijn = svg.querySelector('.lijn');
      if (lijn) {
        const l = Math.ceil(lijn.getTotalLength());
        speel(lijn, [{ strokeDasharray: `${l} ${l}`, strokeDashoffset: l }, { strokeDasharray: `${l} ${l}`, strokeDashoffset: 0 }], { duration: 560, delay: 120, easing: 'ease-out' });
      }
      const punten = svg.querySelectorAll('.punt');
      punten.forEach((p, i) => speel(p, [{ opacity: 0 }, { opacity: 1 }], { duration: 120, delay: 140 + 520 * i / punten.length }));
    }
  }

  // ---------- Kijken naar wat Blazor tekent ----------
  function verwerk(wijzigingen) {
    houdMenuOpPlek();
    if (rustig.matches) { vertrek = null; return; }
    let aansluiten = false;
    for (const w of wijzigingen) {
      if (w.type === 'attributes') {
        if (w.target.matches('tr.verwerkt') && rijen?.rij !== w.target) onthoudRijen(w.target);
        continue;
      }
      for (const n of w.removedNodes) {
        if (n.nodeType !== 1) continue;
        if (n === rijen?.rij) aansluiten = true;
        else if (n.matches(verdwijnt)) laatVerdwijnen(n, w.target, w.nextSibling);
      }
    }
    if (aansluiten) sluitAan();
    schuif();
    tekenGrafieken();
  }

  new MutationObserver(verwerk).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] });
  verwerk([]);
}
