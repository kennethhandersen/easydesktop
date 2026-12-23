// EasyDesktop på nettet - store genveje, låst til daglig. Følger Windows-udgaven (EasyDesktop.cs) og læser de samme backup-filer.
// Teksterne er på dansk og er samtidig nøglen til oversættelserne i sprog.js.
'use strict';
const VERSION = '1.1.0', MAX = 16;
const $ = q => document.querySelector(q);
const el = (tag, o = {}, ...børn) => { const e = Object.assign(document.createElement(tag), o); e.append(...børn); return e; };
const knap = (tekst, klik, klasse = '') => el('button', { type: 'button', textContent: tekst, onclick: klik, className: klasse });

let ind = { sprog: '', størrelse: 1, mørk: false, baggrund: 'billeder' };
let felter = [], retter = false, vinduer = new Map(), nyheder = {}, billedStart = Date.now(), billedNøgle = '', ikoner = {};

// ---------- sprog ----------
let kode = 'da';
const T = (s, v) => ((kode !== 'da' && SPROG[kode][s]) || s).replace('{0}', v ?? '');
function brugSprog() {
  const w = navigator.language.slice(0, 2);
  kode = ind.sprog || (w === 'da' || SPROG[w] ? w : 'en');
  document.documentElement.lang = kode;
}

// ---------- lager: genveje i localStorage, billeder og ikoner i IndexedDB ----------
const gem = (k, v) => { try { localStorage.setItem(k, v); return true; } catch { return false; } };
const hent = k => { try { return localStorage.getItem(k); } catch { return null; } };
const db = new Promise((ok, fejl) => {
  const r = indexedDB.open('easydesktop', 1);
  r.onupgradeneeded = () => { r.result.createObjectStore('billeder'); r.result.createObjectStore('ikoner'); };
  r.onsuccess = () => ok(r.result); r.onerror = () => fejl(r.error);
});
async function lager(navn, måde, gør) {
  const t = (await db).transaction(navn, måde), s = t.objectStore(navn), r = gør(s);
  return new Promise((ok, fejl) => { t.oncomplete = () => ok(r && r.result); t.onerror = t.onabort = () => fejl(t.error); });
}
async function alle(navn) {
  try { const n = await lager(navn, 'readonly', s => s.getAllKeys()), v = await lager(navn, 'readonly', s => s.getAll()); return n.map((k, i) => [k, v[i]]); }
  catch { return []; }
}
async function erstat(navn, par) { await lager(navn, 'readwrite', s => { s.clear(); par.forEach(([k, v]) => s.put(v, k)); }); }

// Samme format som genveje.txt i Windows-udgaven
const ren = s => String(s).replace(/\s+/g, ' ').trim();
const skriv = l => ['# EasyDesktop', ...l.flatMap(f => [[f.type, ren(f.navn), ren(f.mål)].join('\t'), ...(f.børn || []).map(b => [b.type, ren(b.navn), ren(b.mål), 'i gruppen'].join('\t'))]), '# slut'].join('\r\n') + '\r\n';
function læs(tekst) {
  const l = String(tekst || '').replace(/^\ufeff/, '').trim().split(/\r?\n/);
  if (l[0] !== '# EasyDesktop' || l[l.length - 1] !== '# slut') return null;
  const ud = [];
  for (const linje of l) {
    const p = linje.split('\t');
    if (p.length < 3 || p.length > 4) continue;
    const f = { type: p[0], navn: p[1], mål: p[2] }, sidst = ud[ud.length - 1];
    if (f.type === 'gruppe') f.børn = [];
    if (p.length === 4 && !f.børn && sidst && sidst.børn) sidst.børn.push(f); else ud.push(f);
  }
  return ud;
}
const kopier = () => { try { return JSON.parse(hent('kopier')) || []; } catch { return []; } };
function hentAlt() {
  try { Object.assign(ind, { sprog: '', størrelse: 1, mørk: false, baggrund: 'billeder' }, JSON.parse(hent('indstillinger') || '{}')); } catch { }
  brugSprog();
  felter = læs(hent('genveje')) || kopier().map(k => læs(k.liste)).find(Boolean) || [
    { type: 'web', navn: 'Internet', mål: kode === 'da' ? 'https://www.google.dk' : 'https://www.google.com' },
    { type: 'mail', navn: T('Mail'), mål: 'outlook' }];
}
const flade = l => l.flatMap(f => f.børn || [f]);
async function gemAlt() {
  const nye = flade(felter).filter(f => f.nytIkon !== undefined);
  if (nye.length) await lager('ikoner', 'readwrite', s => nye.forEach(f => f.nytIkon ? s.put(f.nytIkon, f.navn.toLowerCase()) : s.delete(f.navn.toLowerCase())));
  nye.forEach(f => delete f.nytIkon);
  await hentIkoner();
  const liste = skriv(felter), k = kopier();
  if (!k[0] || k[0].liste !== liste) gem('kopier', JSON.stringify([{ tid: Date.now(), liste }, ...k].slice(0, 30)));
  if (!gem('genveje', liste) || !gem('indstillinger', JSON.stringify(ind))) throw new Error();
}
async function hentIkoner() {
  Object.values(ikoner).forEach(URL.revokeObjectURL); ikoner = {};
  for (const [k, b] of await alle('ikoner')) ikoner[k] = URL.createObjectURL(b);
}

// ---------- åbne sider ----------
const kanÅbne = f => f.type === 'web' || f.type === 'mail' || f.type === 'gruppe' || f.type === 'nyheder';
const mobil = matchMedia('(pointer:coarse)').matches;
function sikker(u) { try { const a = new URL(u); return a.protocol === 'https:' || a.protocol === 'http:' ? a.href : null; } catch { return null; } }
let sidst = 0;
function åbn(f) {
  if (Date.now() - sidst < 1200) return;      // et dobbeltklik må ikke åbne to gange
  sidst = Date.now();
  const url = sikker(f.type === 'mail' ? 'https://mail.google.com' : f.mål);
  if (!url) return;
  if (mobil) { window.open(url, '_blank', 'noopener'); return; }
  const før = vinduer.get(url);
  if (før && !før.closed) { før.focus(); return; }
  // Eget vindue uden faner. Siden får ikke adgang til EasyDesktop (opener); til gengæld kan vi heller ikke lukke den.
  const w = window.open('about:blank', '_blank', `popup,left=0,top=0,width=${screen.availWidth},height=${screen.availHeight}`);
  if (!w) { besked(T('Browseren blokerede vinduet. Tillad pop op-vinduer for denne side.')); return; }
  w.opener = null; w.location.replace(url); vinduer.set(url, w);
}

// ---------- tegn ----------
const farver = ['#005cb8', '#be3a26', '#167a4c', '#7c42a8', '#b05800', '#007684'];
const tegn = {
  net: '<circle cx="50" cy="50" r="38"/><ellipse cx="50" cy="50" rx="17" ry="38"/><path d="M12 50h76M18 31h64M18 69h64"/>',
  mail: '<rect x="12" y="24" width="76" height="52" rx="7"/><path d="M14 29l36 28 36-28"/>'
};
function ikon(f) {
  const eget = f.nytIkon ? URL.createObjectURL(f.nytIkon) : f.nytIkon === null ? null : ikoner[f.navn.toLowerCase()];
  if (eget) return el('img', { className: 'ikon', src: eget, alt: '' });
  const t = f.type === 'mail' ? 'mail' : f.navn === 'Internet' ? 'net' : null;
  if (t) { const d = el('div', { className: 'ikon' }); d.innerHTML = `<svg viewBox="0 0 100 100" fill="none" stroke="var(--accent)" stroke-width="6" stroke-linejoin="round" width="100%" height="100%">${tegn[t]}</svg>`; return d; }
  const b = el('div', { className: 'ikon bogstav', textContent: (f.navn[0] || '?').toUpperCase() });
  b.style.background = farver[[...f.mål].reduce((a, c) => (a * 31 + c.charCodeAt(0)) % 9973, 0) % 6];
  const u = sikker(f.mål);
  if (u && location.protocol.startsWith('http')) {
    const i = new Image(); i.className = 'ikon'; i.alt = ''; i.referrerPolicy = 'no-referrer';
    i.onload = () => { if (i.naturalWidth >= 32) b.replaceWith(i); };
    i.src = 'api/ikon?side=' + encodeURIComponent(new URL(u).origin);
  }
  return b;
}
function felt(f, klik) {
  const d = el('div', { className: 'felt', tabIndex: 0, onclick: klik, onkeydown: e => { if (e.key === 'Enter' && e.target === d) klik(e); } });
  d.setAttribute('role', 'button'); d.setAttribute('aria-label', f.navn);
  if (f.type === 'nyheder') {
    d.classList.add('bred', 'nyt'); d.append(el('h2', { textContent: f.navn }));
    const n = nyheder[f.mål];
    if (Array.isArray(n) && n.length) n.slice(0, 3).forEach(x => d.append(el('p', {}, el('span', { textContent: x.titel }))));
    else d.append(el('p', { textContent: T(n === null ? 'Nyhederne kunne ikke hentes' : 'Henter…') }));
  } else if (f.børn) {
    const b = f.børn.filter(kanÅbne), m = el('div', { className: 'mini' }, ...b.map(ikon));
    m.style.gridTemplateColumns = `repeat(${b.length <= 4 ? 2 : Math.ceil(b.length / 2)},auto)`;
    m.style.setProperty('--ikon2', b.length <= 4 ? 'calc((var(--ikon) + 22px)/2)' : 'min(calc((var(--ikon) + 22px)/2), 44px)');
    if (b.length > 8) d.classList.add('bred');
    d.append(m, f.navn);
  } else d.append(ikon(f), f.navn);
  return d;
}
function vis() {
  const r = document.documentElement;
  r.className = [['lille', '', 'stor'][ind.størrelse], ind.mørk ? 'moerk' : ''].join(' ').trim();
  const videre = ind.baggrund === 'billeder' ? '' : knap(T(ind.baggrund === 'steder' ? 'Næste billede' : 'Næste billeder'), næste);
  $('#knapper').replaceChildren(...(retter
    ? [videre, knap('?', hjælp), knap(T('Fortryd alt'), async () => { if (await spørg(T('Gå tilbage til det, der sidst blev gemt?'))) forfra(); }), knap(T('Gem og lås'), lås, 'vigtig')]
    : [videre, document.fullscreenEnabled && !mobil ? knap(T('Fuld skærm'), () => document.fullscreenElement ? document.exitFullscreen() : r.requestFullscreen()) : '', knap(T('Start forfra'), forfra)]).filter(Boolean));
  const t = $('#tilpas'); t.hidden = !retter;
  if (retter) t.replaceChildren(
    knap(T(['Størrelse: Lille', 'Størrelse: Mellem', 'Størrelse: Stor'][ind.størrelse]), () => { ind.størrelse = (ind.størrelse + 1) % 3; vis(); }),
    knap(T(ind.mørk ? 'Udseende: Mørkt' : 'Udseende: Lyst'), () => { ind.mørk = !ind.mørk; vis(); }),
    knap(T('Baggrund'), vælgBaggrund), knap(T('Sprog: {0}', kode === 'da' ? 'Dansk' : SPROG[kode].Dansk), vælgSprog), knap(T('Backup'), backup),
    el('p', { textContent: T('Hold uret nede i tre sekunder for at åbne Tilpas igen.') + '  Version ' + VERSION }));
  const liste = $('#felter'); liste.replaceChildren();
  felter.forEach((f, i) => {
    if (!retter) { if (kanÅbne(f)) liste.append(felt(f, () => f.børn ? visGruppe(f) : f.type === 'nyheder' ? visNyheder(f) : åbn(f))); return; }
    const d = felt(f, () => { }), stop = g => e => { e.stopPropagation(); g(); };
    const flyt = n => { if (n < 0 || n >= felter.length) return; felter.splice(n, 0, felter.splice(i, 1)[0]); vis(); };
    if (!kanÅbne(f)) d.append(el('small', { textContent: T('Kun i Windows-udgaven') }));
    const v = knap('←', stop(() => flyt(i - 1))), h = knap('→', stop(() => flyt(i + 1)));
    v.ariaLabel = T('Flyt til venstre'); h.ariaLabel = T('Flyt til højre');
    d.append(el('div', { className: 'ret' }, v, h, knap(T('Ret'), stop(() => ret(f))), knap(T('Fjern'), stop(() => fjern(f)))));
    liste.append(d);
  });
  if (retter) { const p = el('div', { className: 'felt plus', tabIndex: 0, onclick: tilføj }, el('i', { textContent: '+' }), T('Tilføj')); liste.append(p); }
  visSted(); uret();
}
function uret() {
  const n = new Date(), l = { da: 'da-DK', en: 'en-GB', de: 'de-DE' }[kode] || kode;
  $('#kl').textContent = n.toLocaleTimeString('da-DK', { hour: '2-digit', minute: '2-digit' }).replace('.', ':');
  const d = n.toLocaleDateString(l, { weekday: 'long', day: 'numeric', month: 'long' });
  $('#dato').textContent = d[0].toUpperCase() + d.slice(1);
}

// ---------- vinduer ----------
const dlg = $('#dlg');
function dialog(klasse, ...ind) { dlg.className = klasse; dlg.replaceChildren(...ind); if (!dlg.open) dlg.showModal(); dlg.scrollTop = 0; }
dlg.addEventListener('click', e => { if (e.target === dlg && (dlg.className === 'gruppe' || dlg.className === 'nyheder')) dlg.close(); });
function spørg(tekst, ja = T('Ja'), nej = T('Nej')) {
  return new Promise(ok => {
    let svar = false;
    dialog('', el('p', { textContent: tekst }), el('div', { className: 'bund' }, nej ? knap(nej, () => dlg.close()) : '', knap(ja, () => { svar = true; dlg.close(); }, 'vigtig')));
    dlg.addEventListener('close', () => ok(svar), { once: true });
  });
}
const besked = t => spørg(t, 'OK', '');
function vælg(titel, valg) {
  return new Promise(ok => {
    let svar = null;
    dialog('', el('h1', { textContent: titel }), el('div', { className: 'liste midt' }, ...valg.map(([t, v]) => knap(t, () => { svar = v; dlg.close(); })), knap(T('Fortryd'), () => dlg.close())));
    dlg.addEventListener('close', () => ok(svar), { once: true });
  });
}
function visGruppe(f) {
  dialog('gruppe', el('h1', { textContent: f.navn }), el('div', { className: 'net' }, ...f.børn.filter(kanÅbne).map(b => felt(b, () => { åbn(b); dlg.close(); }))),
    el('div', { className: 'bund' }, knap(T('Tilbage'), () => dlg.close())));
}
function visNyheder(f) {
  const n = nyheder[f.mål];
  if (!Array.isArray(n) || !n.length) { hentNyheder(); return; }
  dialog('nyheder', el('h1', { textContent: f.navn }), el('div', { className: 'liste' }, ...n.map(x => knap(x.titel, () => { åbn({ type: 'web', mål: x.link }); dlg.close(); }))),
    el('div', { className: 'bund' }, knap(T('Tilbage'), () => dlg.close())));
}
const hjælp = () => besked('EasyDesktop ' + VERSION + '\n\n' + T('Tryk på et felt for at åbne det.\n\nHold uret nede i tre sekunder for at åbne Tilpas. Her kan du tilføje, rette, flytte og fjerne felter og vælge baggrund og sprog. Slut med Gem og lås.\n\nStart forfra henter det sidst gemte igen.'));

// ---------- tilpas ----------
async function tilføj() {
  const v = await vælg(T('Hvad vil du tilføje?'), [[T('Hjemmeside'), 'web'], [T('Favoritter samlet i ét felt'), 'gruppe'], [T('Nyheder eller sport'), 'nyheder']]);
  if (v === 'web') { const f = { type: 'web', navn: '', mål: '' }; if (await retFelt(f)) felter.push(f); }
  if (v === 'gruppe') await retGruppe(null);
  if (v === 'nyheder') {
    const forslag = kode === 'da' ? [['DR Nyheder', 'https://www.dr.dk/nyheder/service/feeds/allenyheder'], ['DR Sporten', 'https://www.dr.dk/nyheder/service/feeds/sporten'], ['TV 2 Sport', 'http://feeds.services.tv2.dk/api/feeds/sport/rss']]
      : kode === 'de' ? [['Tagesschau', 'https://www.tagesschau.de/index~rss2.xml']] : [['BBC News', 'https://feeds.bbci.co.uk/news/rss.xml'], ['BBC Sport', 'https://feeds.bbci.co.uk/sport/rss.xml']];
    const n = await vælg(T('Hvor skal overskrifterne komme fra?'), [...forslag.map(x => [x[0], x]), [T('En anden side (RSS)'), []]]);
    if (n) { const f = { type: 'nyheder', navn: n[0] || '', mål: n[1] || '' }; if (n.length || await retFelt(f)) felter.push(f); hentNyheder(); }
  }
  vis();
}
async function ret(f) { if (f.børn) await retGruppe(f); else if (await retFelt(f)) { if (f.type === 'nyheder') hentNyheder(); } vis(); }
async function fjern(f) {
  const i = felter.indexOf(f);
  if (f.børn) { if (await spørg(T('Del "{0}" op igen?\n\nGenvejene i den bliver til almindelige felter.', f.navn))) felter.splice(i, 1, ...f.børn); }
  else if (await spørg(T('Fjern "{0}"?', f.navn))) felter.splice(i, 1);
  vis();
}
const filvalg = (type, flere) => new Promise(ok => { const i = el('input', { type: 'file', accept: type, multiple: !!flere }); i.onchange = () => ok([...i.files]); i.oncancel = () => ok([]); i.click(); });
function retFelt(f) {
  return new Promise(ok => {
    let svar = false, nytIkon;
    const navn = el('input', { type: 'text', value: f.navn }), url = el('input', { type: 'text', value: f.mål, inputMode: 'url', autocapitalize: 'off', spellcheck: false });
    const adr = f.type === 'web' || f.type === 'nyheder', fejl = el('p', { textContent: '' });
    const gemFelt = () => {
      let n = navn.value.trim(), u = f.mål;
      if (adr) {
        u = url.value.trim(); if (u.indexOf('://') < 0) u = 'https://' + u;
        const a = sikker(u);
        if (!a || !new URL(a).hostname.includes('.')) { fejl.textContent = T('Adressen ser ikke rigtig ud. Skriv for eksempel dr.dk'); url.focus(); return; }
        u = a; n = n || new URL(a).hostname.replace(/^www\./, '');
      }
      if (!n) { navn.focus(); return; }
      // Ikonet hører til navnet, så det følger med, når feltet omdøbes
      if (nytIkon === undefined && f.navn && n !== f.navn && ikoner[f.navn.toLowerCase()]) { fetch(ikoner[f.navn.toLowerCase()]).then(r => r.blob()).then(b => { f.nytIkon = b; }); }
      if (nytIkon !== undefined) f.nytIkon = nytIkon;
      f.navn = n; f.mål = u; svar = true; dlg.close();
    };
    const ikonKnap = knap(T('Vælg ikon'), async () => { const [b] = await filvalg('image/*'); if (b) try { nytIkon = await mindre(b, 256, 'image/png'); ikonKnap.textContent = T('Ikon valgt'); } catch { fejl.textContent = T('Filen kan ikke bruges som ikon.'); } }, 'v');
    const alm = knap(T('Almindeligt ikon'), () => { nytIkon = null; alm.textContent = T('Almindeligt valgt'); });
    dialog('', el('h1', { textContent: T(f.navn ? 'Ret genvej' : f.type === 'nyheder' ? 'Nyheder eller sport' : 'Tilføj hjemmeside') }),
      el('label', { textContent: T('Navn') }, navn), adr ? el('label', { textContent: T(f.type === 'nyheder' ? 'Adresse på RSS-feed' : 'Adresse, for eksempel dr.dk') }, url) : '', fejl,
      el('div', { className: 'bund' }, f.type === 'nyheder' ? '' : ikonKnap, ikoner[f.navn.toLowerCase()] ? alm : '', knap(T('Fortryd'), () => dlg.close()), knap(T('Gem'), gemFelt, 'vigtig')));
    dlg.onkeydown = e => { if (e.key === 'Enter' && e.target.tagName === 'INPUT') { e.preventDefault(); gemFelt(); } };
    dlg.addEventListener('close', () => { dlg.onkeydown = null; ok(svar); }, { once: true });
    navn.focus();
  });
}
async function retGruppe(g, udkast) {
  const kan = udkast ? udkast.kan : [...(g ? g.børn : []), ...felter.filter(f => !f.børn && f.type !== 'nyheder')];
  const valgte = new Set(udkast ? udkast.valgte : g ? g.børn : []);
  const navn = el('input', { type: 'text', value: udkast ? udkast.navn : g ? g.navn : T('Favoritter') }), fejl = el('p', {});
  const svar = await new Promise(ok => {
    let s = null;
    const liste = kan.map(f => { const c = el('input', { type: 'checkbox', checked: valgte.has(f) }); c.onchange = () => { if (c.checked && valgte.size >= MAX) c.checked = false; else c.checked ? valgte.add(f) : valgte.delete(f); }; return el('label', {}, c, f.navn); });
    dialog('', el('h1', { textContent: T(g ? 'Ret samlet felt' : 'Saml favoritter i ét felt') }), el('label', { textContent: T('Navn') }, navn), T('Sæt flueben ved op til {0}', MAX), el('div', { className: 'valg' }, ...liste), fejl,
      el('div', { className: 'bund' }, knap(T('Ny hjemmeside'), () => { if (valgte.size >= MAX) { fejl.textContent = T('Der er ikke plads til flere.'); return; } s = 'ny'; dlg.close(); }, 'v'), knap(T('Fortryd'), () => dlg.close()),
        knap(T('Gem'), () => { if (!navn.value.trim()) navn.focus(); else if (valgte.size < 2) fejl.textContent = T('Vælg mindst to.'); else { s = 'gem'; dlg.close(); } }, 'vigtig')));
    dlg.addEventListener('close', () => ok(s), { once: true });
  });
  if (svar === 'ny') { const f = { type: 'web', navn: '', mål: '' }; if (await retFelt(f)) { kan.push(f); valgte.add(f); } return retGruppe(g, { kan, valgte, navn: navn.value }); }
  if (svar !== 'gem') return;
  const børn = kan.filter(f => valgte.has(f));
  if (!g) { g = { type: 'gruppe', mål: '-', børn: [] }; const i = felter.findIndex(f => valgte.has(f)); felter.splice(i < 0 ? felter.length : i, 0, g); }
  felter.splice(felter.indexOf(g) + 1, 0, ...g.børn.filter(b => !valgte.has(b)));
  felter = felter.filter(f => !valgte.has(f)); g.navn = navn.value.trim(); g.børn = børn;
}
async function vælgSprog() { const v = await vælg(T('Vælg sprog'), [['Dansk', 'da'], ...Object.keys(SPROG).map(k => [SPROG[k].Dansk, k])]); if (v) { ind.sprog = v; brugSprog(); billedNøgle = ''; baggrund(); } vis(); }

async function lås() { try { await gemAlt(); } catch { await besked(T('Ændringen kunne ikke gemmes.')); return; } retter = false; vis(); baggrund(); }
function åbnTilpas() { if (retter || dlg.open) return; retter = true; vis(); }
async function forfra() {
  hentAlt(); retter = false; billedStart = Date.now(); billedNøgle = ''; scrollTo(0, 0); await hentIkoner(); vis(); baggrund(); hentNyheder();
}

// ---------- nyheder ----------
async function hentNyheder() {
  try { nyheder = { ...JSON.parse(hent('nyheder') || '{}'), ...nyheder }; } catch { }
  await Promise.all(felter.filter(f => f.type === 'nyheder').map(async f => {
    try { const r = await fetch('api/nyheder?feed=' + encodeURIComponent(f.mål)); if (!r.ok) throw 0; const n = (await r.json()).filter(x => sikker(x.link)); if (!n.length) throw 0; nyheder[f.mål] = n; }
    catch { if (!nyheder[f.mål]) nyheder[f.mål] = null; }
  }));
  gem('nyheder', JSON.stringify(Object.fromEntries(Object.entries(nyheder).filter(x => x[1] && felter.some(f => f.mål === x[0])))));
  if (!dlg.open) vis();
}

// ---------- baggrund ----------
let sted = null;
let ryk = 0;     // rykkes, når der trykkes på Næste billeder; de nye bliver stående et helt kvarter
const kvarter = () => Math.floor((Date.now() + ryk) / 900000), time = t => Math.floor(t / 3600000);
async function mindre(blob, max, type = 'image/jpeg') {
  const b = await createImageBitmap(blob, { imageOrientation: 'from-image' }), k = Math.min(1, max / Math.max(b.width, b.height));
  const c = el('canvas', { width: Math.max(1, b.width * k), height: Math.max(1, b.height * k) }); c.getContext('2d').drawImage(b, 0, 0, c.width, c.height);
  return new Promise((ok, fejl) => c.toBlob(x => x ? ok(x) : fejl(), type, .88));
}
function næste() { ryk += 900000 - (Date.now() + ryk) % 900000; baggrund(); }
async function vælgBaggrund() {
  const v = await vælg(T('Hvad skal være i baggrunden?'), [[T('Vælg et eller flere billeder'), 'billeder'], [T('Mange billeder, 10 ad gangen'), 'collage'], [T('Steder fra hele verden'), 'steder'], [T('Fjern mine billeder'), 'fjern']]);
  if (!v) return;
  if (v === 'steder') ind.baggrund = v;
  else {
    let par = [];
    if (v !== 'fjern') {
      const f = (await filvalg('image/*', true)).sort((a, b) => a.name.localeCompare(b.name)).slice(0, 400);
      if (!f.length) return;
      if (v === 'collage') for (let i = f.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [f[i], f[j]] = [f[j], f[i]]; }     // blandes, som i Windows-udgaven
      for (const x of f) try { par.push([String(par.length).padStart(3, '0'), await mindre(x, v === 'collage' ? 900 : 2560)]); } catch { }
      if (!par.length) { await besked(T('Billederne kunne ikke bruges.')); return; }
    }
    try { await erstat('billeder', par); } catch { await besked(T('Der er ikke plads til så mange billeder i browseren.')); return; }
    ind.baggrund = v === 'collage' ? v : 'billeder'; navigator.storage?.persist?.();
  }
  gem('indstillinger', JSON.stringify({ ...JSON.parse(hent('indstillinger') || '{}'), baggrund: ind.baggrund }));
  billedStart = Date.now(); billedNøgle = ''; vis(); baggrund();
}
let billedUrl = null;
function sætBillede(url, ejer) { const g = billedUrl; $('#bag').replaceChildren(); $('#bag').style.backgroundImage = url ? `url("${url}")` : ''; billedUrl = ejer ? url : null; if (g) URL.revokeObjectURL(g); }
async function baggrund() {
  const n = ind.baggrund === 'billeder' ? time(Date.now()) - time(billedStart) : kvarter(), nøgle = [ind.baggrund, n, innerWidth > innerHeight].join();
  if (nøgle === billedNøgle) return;
  billedNøgle = nøgle;
  if (ind.baggrund === 'steder') {
    let l = []; try { l = JSON.parse(hent('steder') || '[]'); } catch { }
    if (!l.length || Date.now() - (+hent('stederTid') || 0) > 6 * 3600000) try {
      const r = await fetch('api/steder?sprog=' + kode), nye = r.ok ? await r.json() : [];
      if (nye.length) { l = [...nye, ...l.filter(o => !nye.some(x => x.bred === o.bred))].slice(0, 24); gem('steder', JSON.stringify(l)); gem('stederTid', Date.now()); }
    } catch { }
    if (billedNøgle !== nøgle) return;
    const s = l.length ? l[n % l.length] : null, url = s && sikker(innerWidth > innerHeight ? s.bred : s.høj || s.bred);
    sted = s; visSted();
    if (!url) { sætBillede(null); billedNøgle = ''; return; }
    const i = new Image(); i.onload = () => { if (billedNøgle === nøgle) sætBillede(url); }; i.src = url;
    return;
  }
  sted = null; visSted();
  const b = await alle('billeder');
  if (billedNøgle !== nøgle) return;
  if (!b.length) { sætBillede(null); return; }
  if (ind.baggrund === 'billeder') { sætBillede(URL.createObjectURL(b[n % b.length][1]), true); return; }
  await collage(b.map(x => x[1]), n, nøgle);
}
// Samme opstilling som i Windows-udgaven: to rækker med fem, med plads til ur og felter
async function collage(b, side, nøgle) {
  const bred = innerWidth > innerHeight, antal = Math.min(10, b.length), W = bred ? 1920 : 1080, H = bred ? 1080 : 1920, top = H * .108, bund = bred ? H * .21 : H * .3, g = 12;
  const rk = antal < 4 ? 1 : bred ? 2 : 5, kol = Math.ceil(antal / rk), w = (W - g * (kol + 1)) / kol, h = (H - top - bund - g * (rk + 1)) / rk;
  const c = el('canvas', { width: W, height: H }), x = c.getContext('2d');
  for (let i = 0; i < antal; i++) {
    let m; try { m = await createImageBitmap(b[(side * 10 + i) % b.length]); } catch { continue; }
    if (!i) { x.filter = 'blur(60px) brightness(.5)'; x.drawImage(m, -100, -100, W + 200, H + 200); x.filter = 'none'; }
    const r = Math.floor(i / kol), iR = Math.min(kol, antal - r * kol), px = (W - iR * w - (iR - 1) * g) / 2 + i % kol * (w + g), py = top + g + r * (h + g), k = Math.max(w / m.width, h / m.height);
    x.save(); x.beginPath(); x.roundRect(px, py, w, h, 14); x.clip(); x.drawImage(m, px - (m.width * k - w) / 2, py - (m.height * k - h) * .3, m.width * k, m.height * k); x.restore(); m.close();
  }
  if (billedNøgle === nøgle) { sætBillede(null); $('#bag').append(c); }
}
function visSted() {
  const s = $('#sted'); s.hidden = !sted || retter; if (!sted) return;
  s.children[0].textContent = sted.titel; s.children[1].textContent = T('Tryk her for at læse mere'); s.children[2].textContent = sted.foto;
  s.onclick = () => åbn({ type: 'web', mål: sted.link });
}

// ---------- backup ----------
async function backup() {
  const v = await vælg(T('Backup'), [[T('Gem en backup'), 'gem'], [T('Hent en backup'), 'hent'], [T('Gå tilbage til en tidligere udgave'), 'kopi']]);
  try {
    if (v === 'gem') {
      await gemAlt();
      const u = async b => new Uint8Array(await b.arrayBuffer()), t = s => new TextEncoder().encode(s), f = {
        'genveje.txt': t(skriv(felter)),
        'indstillinger.txt': t(`stoerrelse=${ind.størrelse}\r\nmoerk=${+ind.mørk}\r\nfuldskaerm=1\r\nsprog=${ind.sprog}\r\nmappe=${ind.baggrund === 'steder' ? 'spotlight:' : ''}\r\nweb=${ind.baggrund}\r\n`)
      };
      for (const [k, b] of await alle('billeder')) f[`Baggrunde/${k}.jpg`] = await u(b);
      for (const [k, b] of await alle('ikoner')) f[`Ikoner/${k.replace(/[\\/:*?"<>|]/g, '_')}.png`] = await u(b);
      const a = el('a', { href: URL.createObjectURL(Zip.write(f)), download: `EasyDesktop backup ${new Date().toISOString().slice(0, 10)}.zip` }); a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 60000);
    }
    if (v === 'hent') {
      const [fil] = await filvalg('.zip,.txt,application/zip,text/plain'); if (!fil) return;
      const buf = await fil.arrayBuffer(), zip = new Uint8Array(buf)[0] === 80, f = zip ? await Zip.read(buf) : { 'genveje.txt': new Uint8Array(buf) }, tekst = n => f[n] ? new TextDecoder().decode(f[n]) : '';
      const l = læs(tekst('genveje.txt')); if (!l) { await besked(T('Filen er ikke en backup fra EasyDesktop.')); return; }
      if (!await spørg(T('Erstat det, der er her nu, med backuppen?'))) return;
      if (zip) {
        const m = (mappe, type) => Object.keys(f).filter(k => k.startsWith(mappe + '/') && k.length > mappe.length + 1).sort().map(k => [k.slice(mappe.length + 1).replace(/\.\w+$/, '').toLowerCase(), new Blob([f[k]], { type })]);
        await erstat('billeder', m('Baggrunde', 'image/jpeg')); await erstat('ikoner', m('Ikoner', 'image/png')); navigator.storage?.persist?.();
        const i = Object.fromEntries(tekst('indstillinger.txt').split(/\r?\n/).map(x => x.split(/=(.*)/s).slice(0, 2)));
        ind = { sprog: i.sprog === 'da' || SPROG[i.sprog] ? i.sprog : '', størrelse: Math.min(2, Math.max(0, +(i.stoerrelse ?? 1) || 0)), mørk: i.moerk === '1', baggrund: i.mappe === 'spotlight:' ? 'steder' : i.web === 'collage' ? 'collage' : 'billeder' };
        brugSprog();
      }
      felter = l; await gemAlt(); billedStart = Date.now(); billedNøgle = ''; vis(); baggrund(); hentNyheder();
    }
    if (v === 'kopi') {
      const k = kopier(), i = await vælg(T('Vælg en tidligere udgave'), k.map((x, n) => [new Date(x.tid).toLocaleString(kode === 'en' ? 'en-GB' : kode, { dateStyle: 'long', timeStyle: 'short' }) + T(' ({0} genveje)', flade(læs(x.liste) || []).length), n + 1]));
      if (i) { felter = læs(k[i - 1].liste) || felter; vis(); hentNyheder(); }
    }
  } catch { await besked(T('Det lykkedes ikke.')); }
}

// ---------- start ----------
let holder = 0;
const ur = $('#ur');
ur.addEventListener('pointerdown', () => { holder = setTimeout(åbnTilpas, 3000); });
for (const h of ['pointerup', 'pointerleave', 'pointercancel']) ur.addEventListener(h, () => clearTimeout(holder));
addEventListener('contextmenu', e => { if (e.target.tagName !== 'INPUT') e.preventDefault(); });
addEventListener('dragstart', e => e.preventDefault());
addEventListener('keydown', e => { if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 't') { e.preventDefault(); åbnTilpas(); } });
addEventListener('resize', () => baggrund());
addEventListener('visibilitychange', () => { if (!document.hidden) { uret(); baggrund(); } });
setInterval(() => { uret(); baggrund(); }, 5000);
setInterval(hentNyheder, 600000);
(async () => {
  retter = hent('genveje') === null && !kopier().length;     // første gang er der noget at sætte op
  hentAlt(); await hentIkoner(); vis(); baggrund(); hentNyheder();
  if ('serviceWorker' in navigator && location.protocol.startsWith('http')) navigator.serviceWorker.register('sw.js').catch(() => { });
})();
