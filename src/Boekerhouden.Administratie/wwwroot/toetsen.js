// Werken met het toetsenbord in lijsten met regels die data-toetsrij hebben (bijv. de bankmutaties):
// pijltje omhoog of omlaag gaat naar de vorige of volgende regel, Enter opent de regel (zoals klikken) en de spatie
// zet het vinkje van de regel aan of uit. Geen inline scripts (CSP): dit bestand wordt los geladen.
document.addEventListener('keydown', e => {
  const rij = e.target instanceof Element ? e.target.closest('tr[data-toetsrij]') : null;
  if (!rij || e.target !== rij || e.altKey || e.ctrlKey || e.metaKey) return;
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    let naar = e.key === 'ArrowDown' ? rij.nextElementSibling : rij.previousElementSibling;
    while (naar && !naar.matches('tr[data-toetsrij]')) naar = e.key === 'ArrowDown' ? naar.nextElementSibling : naar.previousElementSibling;
    if (naar) { e.preventDefault(); naar.focus(); naar.scrollIntoView({ block: 'nearest' }); }
  } else if (e.key === 'Enter') {
    e.preventDefault(); rij.click();
  } else if (e.key === ' ') {
    const vak = rij.querySelector('input[type=checkbox]');
    if (vak) { e.preventDefault(); vak.click(); }
  }
});

// Klikbare regels in de overzichten (inkoop, verkoop, journaal, relaties) doen ook mee: ze krijgen vanzelf een
// tabindex en data-toetsrij, ook als Blazor ze later tekent.
function koppel() {
  document.querySelectorAll('table tbody tr.klikbaar:not([data-toetsrij])').forEach(r => {
    r.tabIndex = 0;
    r.dataset.toetsrij = '';
  });
}

if (!window.toetsenGekoppeld) {
  window.toetsenGekoppeld = true;
  let gepland = false;
  new MutationObserver(() => {
    if (!gepland) { gepland = true; requestAnimationFrame(() => { gepland = false; koppel(); }); }
  }).observe(document.documentElement, { childList: true, subtree: true });
  koppel();
}

// Ctrl+K (of Cmd+K op de Mac) opent het zoekvenster: een klik op de zoekknop in de kopbalk.
document.addEventListener('keydown', e => {
  if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 'k') {
    const knop = document.getElementById('zoekknop');
    if (knop) { e.preventDefault(); knop.click(); }
  }
});

// De zijbalk van een administratie smal of breed; onthouden per browser.
const smal = 'zijbalk-smal';
try { if (localStorage.getItem(smal) === '1') document.documentElement.classList.add(smal); } catch { /* geen opslag */ }
document.addEventListener('click', e => {
  if (!(e.target instanceof Element) || !e.target.closest('[data-zijbalk]')) return;
  const aan = !document.documentElement.classList.contains(smal);
  window.vloeiend(() => document.documentElement.classList.toggle(smal, aan));
  try { localStorage.setItem(smal, aan ? '1' : '0'); } catch { /* geen opslag */ }
});

// Een open menu (Nieuw, Downloaden, de gebruiker) sluit bij een klik ernaast en met Escape; dan staat de focus weer op
// de knop. Een menu dat Blazor tekent, gaat dicht via zijn eigen knop, zodat de pagina het ook weet.
function sluitMenus(behalve, metFocus) {
  let gesloten = false;
  document.querySelectorAll('details.uitklapmenu[open], .knopmenu > button[aria-expanded="true"]').forEach(m => {
    const kader = m.matches('details') ? m : m.parentElement;
    if (behalve && kader.contains(behalve)) return;
    if (m === kader) m.open = false; else m.click();
    if (metFocus) (m === kader ? m.querySelector('summary') : m).focus();
    gesloten = true;
  });
  return gesloten;
}

document.addEventListener('pointerdown', e => { if (e.target instanceof Element) sluitMenus(e.target, false); }, true);
document.addEventListener('keydown', e => { if (e.key === 'Escape' && sluitMenus(null, true)) { e.preventDefault(); e.stopPropagation(); } }, true);

// In een keuzelijst met zoekveld (relatie, rekening): de gemarkeerde regel in beeld houden bij pijltje omhoog of omlaag.
document.addEventListener('keydown', e => {
  if (!(e.target instanceof Element) || (e.key !== 'ArrowDown' && e.key !== 'ArrowUp')) return;
  const kader = e.target.closest('.zoekkeuze, .rekeningkeuze');
  if (!kader) return;
  setTimeout(() => kader.querySelector('li.gemarkeerd')?.scrollIntoView({ block: 'nearest' }), 30);
}, true);
