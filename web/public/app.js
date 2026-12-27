// EasyDesktop on the web - big shortcuts, locked in daily use. Follows the Windows version (EasyDesktop.cs) and reads the same backup files.
// The texts are in English and are also the keys to the translations in languages.js.
'use strict';
const VERSION = '1.4.0', MAX = 16;
const $ = q => document.querySelector(q);
const el = (tag, o = {}, ...children) => { const e = Object.assign(document.createElement(tag), o); e.append(...children); return e; };
const button = (text, click, cls = '') => el('button', { type: 'button', textContent: text, onclick: click, className: cls });

let settings = { language: '', size: 1, dark: false, background: 'pictures' };
let tiles = [], editing = false, windows = new Map(), news = {}, pictureStart = Date.now(), pictureKey = '', icons = {};

// ---------- language ----------
let lang = 'en';
const T = (s, v) => ((lang !== 'en' && LANGUAGES[lang][s]) || s).replace('{0}', v ?? '');
function useLanguage() {
  const w = navigator.language.slice(0, 2);
  lang = settings.language || (LANGUAGES[w] ? w : 'en');
  document.documentElement.lang = lang;
}

// ---------- storage: shortcuts in localStorage, pictures and icons in IndexedDB ----------
const save = (k, v) => { try { localStorage.setItem(k, v); return true; } catch { return false; } };
const load = k => { try { return localStorage.getItem(k); } catch { return null; } };
const db = new Promise((ok, fail) => {
  const r = indexedDB.open('easydesktop', 1);
  r.onupgradeneeded = () => { r.result.createObjectStore('pictures'); r.result.createObjectStore('icons'); };
  r.onsuccess = () => ok(r.result); r.onerror = () => fail(r.error);
});
async function store(name, mode, action) {
  const t = (await db).transaction(name, mode), s = t.objectStore(name), r = action(s);
  return new Promise((ok, fail) => { t.oncomplete = () => ok(r && r.result); t.onerror = t.onabort = () => fail(t.error); });
}
async function all(name) {
  try { const n = await store(name, 'readonly', s => s.getAllKeys()), v = await store(name, 'readonly', s => s.getAll()); return n.map((k, i) => [k, v[i]]); }
  catch { return []; }
}
async function replaceStore(name, pairs) { await store(name, 'readwrite', s => { s.clear(); pairs.forEach(([k, v]) => s.put(v, k)); }); }

// Same format as shortcuts.txt in the Windows version
const KINDS = { gruppe: 'group', nyheder: 'news', fil: 'file', mappe: 'folder' };     // Danish names from before 1.20
const clean = s => String(s).replace(/\s+/g, ' ').trim();
const write = l => ['# EasyDesktop', ...l.flatMap(f => [[f.type, clean(f.name), clean(f.target)].join('\t'), ...(f.children || []).map(b => [b.type, clean(b.name), clean(b.target), 'in group'].join('\t'))]), '# end'].join('\r\n') + '\r\n';
function read(text) {
  const l = String(text || '').replace(/^\ufeff/, '').trim().split(/\r?\n/);
  if (l[0] !== '# EasyDesktop' || !['# end', '# slut'].includes(l[l.length - 1])) return null;
  const out = [];
  for (const line of l) {
    const p = line.split('\t');
    if (p.length < 3 || p.length > 4) continue;
    const f = { type: KINDS[p[0]] || p[0], name: p[1], target: p[2] }, last = out[out.length - 1];
    if (f.type === 'group') f.children = [];
    if (p.length === 4 && !f.children && last && last.children) last.children.push(f); else out.push(f);
  }
  return out;
}
const copies = () => { try { return JSON.parse(load('copies')) || []; } catch { return []; } };
function loadAll() {
  try { Object.assign(settings, { language: '', size: 1, dark: false, background: 'pictures' }, JSON.parse(load('settings') || '{}')); } catch { }
  useLanguage();
  tiles = read(load('shortcuts')) || copies().map(k => read(k.list)).find(Boolean) || [
    { type: 'web', name: 'Internet', target: lang === 'da' ? 'https://www.google.dk' : 'https://www.google.com' },
    { type: 'mail', name: T('Mail'), target: 'outlook' }];
}
const flat = l => l.flatMap(f => f.children || [f]);
async function saveAll() {
  const fresh = flat(tiles).filter(f => f.newIcon !== undefined);
  if (fresh.length) await store('icons', 'readwrite', s => fresh.forEach(f => f.newIcon ? s.put(f.newIcon, f.name.toLowerCase()) : s.delete(f.name.toLowerCase())));
  fresh.forEach(f => delete f.newIcon);
  await loadIcons();
  const list = write(tiles), k = copies();
  if (!k[0] || k[0].list !== list) save('copies', JSON.stringify([{ time: Date.now(), list }, ...k].slice(0, 30)));
  if (!save('shortcuts', list) || !save('settings', JSON.stringify(settings))) throw new Error();
}
async function loadIcons() {
  Object.values(icons).forEach(URL.revokeObjectURL); icons = {};
  for (const [k, b] of await all('icons')) icons[k] = URL.createObjectURL(b);
}

// ---------- opening pages ----------
const canOpen = f => f.type === 'web' || f.type === 'mail' || f.type === 'group' || f.type === 'news';
const mobile = matchMedia('(pointer:coarse)').matches;
function safe(u) { try { const a = new URL(u); return a.protocol === 'https:' || a.protocol === 'http:' ? a.href : null; } catch { return null; } }
let last = 0;
function openTile(f) {
  if (Date.now() - last < 1200) return;      // a double-click must not open two
  last = Date.now();
  const url = safe(f.type === 'mail' ? 'https://mail.google.com' : f.target);
  if (!url) return;
  if (mobile) { window.open(url, '_blank', 'noopener'); return; }
  const before = windows.get(url);
  if (before && !before.closed) { before.focus(); return; }
  // Its own window without tabs. The page gets no access to EasyDesktop (opener); in return we cannot close it either.
  const w = window.open('about:blank', '_blank', `popup,left=0,top=0,width=${screen.availWidth},height=${screen.availHeight}`);
  if (!w) { tell(T('The browser blocked the window. Allow pop-ups for this page.')); return; }
  w.opener = null; w.location.replace(url); windows.set(url, w);
}

// ---------- drawing ----------
const colours = ['#005cb8', '#be3a26', '#167a4c', '#7c42a8', '#b05800', '#007684'];
const glyphs = {
  globe: '<circle cx="50" cy="50" r="38"/><ellipse cx="50" cy="50" rx="17" ry="38"/><path d="M12 50h76M18 31h64M18 69h64"/>',
  mail: '<rect x="12" y="24" width="76" height="52" rx="7"/><path d="M14 29l36 28 36-28"/>'
};
function icon(f) {
  const own = f.newIcon ? URL.createObjectURL(f.newIcon) : f.newIcon === null ? null : icons[f.name.toLowerCase()];
  if (own) return el('img', { className: 'icon', src: own, alt: '' });
  const t = f.type === 'mail' ? 'mail' : f.name === 'Internet' ? 'globe' : null;
  if (t) { const d = el('div', { className: 'icon' }); d.innerHTML = `<svg viewBox="0 0 100 100" fill="none" stroke="var(--accent)" stroke-width="6" stroke-linejoin="round" width="100%" height="100%">${glyphs[t]}</svg>`; return d; }
  const b = el('div', { className: 'icon letter', textContent: (f.name[0] || '?').toUpperCase() });
  b.style.background = colours[[...f.target].reduce((a, c) => (a * 31 + c.charCodeAt(0)) % 9973, 0) % 6];
  const u = safe(f.target);
  if (u && location.protocol.startsWith('http')) {
    const i = new Image(); i.className = 'icon'; i.alt = ''; i.referrerPolicy = 'no-referrer';
    i.onload = () => { if (i.naturalWidth >= 32) b.replaceWith(i); };
    i.src = 'api/icon?site=' + encodeURIComponent(new URL(u).origin);
  }
  return b;
}
function tile(f, click) {
  const d = el('div', { className: 'tile', tabIndex: 0, onclick: click, onkeydown: e => { if (e.key === 'Enter' && e.target === d) click(e); } });
  d.setAttribute('role', 'button'); d.setAttribute('aria-label', f.name);
  if (f.type === 'news') {
    d.classList.add('wide', 'headlines'); d.append(el('h2', { textContent: f.name }));
    const n = news[f.target];
    if (Array.isArray(n) && n.length) n.slice(0, 3).forEach(x => d.append(el('p', {}, el('span', { textContent: x.title }))));
    else d.append(el('p', { textContent: T(n === null ? 'The news could not be loaded' : 'Loading…') }));
  } else if (f.children) {
    const b = f.children.filter(canOpen), m = el('div', { className: 'mini' }, ...b.map(icon));
    m.style.gridTemplateColumns = `repeat(${b.length <= 4 ? 2 : Math.ceil(b.length / 2)},auto)`;
    m.style.setProperty('--icon2', b.length <= 4 ? 'calc((var(--icon) + 22px)/2)' : 'min(calc((var(--icon) + 22px)/2), 44px)');
    if (b.length > 8) d.classList.add('wide');
    d.append(m, f.name);
  } else d.append(icon(f), f.name);
  return d;
}
function render() {
  const r = document.documentElement;
  r.className = [['small', '', 'large'][settings.size], settings.dark ? 'dark' : ''].join(' ').trim();
  const next = settings.background === 'pictures' ? '' : button(T(settings.background === 'places' ? 'Next picture' : 'Next pictures'), nextPicture);
  $('#buttons').replaceChildren(...(editing
    ? [next, button('?', help), button(T('Undo all'), async () => { if (await ask(T('Go back to what was last saved?'))) startOver(); }), button(T('Save and lock'), lock, 'primary')]
    : [next, document.fullscreenEnabled && !mobile ? button(T('Full screen'), () => document.fullscreenElement ? document.exitFullscreen() : r.requestFullscreen()) : '', button(T('Start over'), startOver)]).filter(Boolean));
  const t = $('#toolbar'); t.hidden = !editing;
  if (editing) t.replaceChildren(
    button(T(['Size: Small', 'Size: Medium', 'Size: Large'][settings.size]), () => { settings.size = (settings.size + 1) % 3; render(); }),
    button(T(settings.dark ? 'Look: Dark' : 'Look: Light'), () => { settings.dark = !settings.dark; render(); }),
    button(T('Background'), chooseBackground), button(T('Language: {0}', lang === 'en' ? 'English' : LANGUAGES[lang].English), chooseLanguage), button(T('Backup'), backup),
    el('p', { textContent: T('Press and hold the clock for three seconds to open this view again.') + '  Version ' + VERSION }));
  const list = $('#tiles'); list.replaceChildren();
  tiles.forEach((f, i) => {
    if (!editing) { if (canOpen(f)) list.append(tile(f, () => f.children ? showGroup(f) : f.type === 'news' ? showNews(f) : openTile(f))); return; }
    const d = tile(f, () => { }), stop = g => e => { e.stopPropagation(); g(); };
    const move = n => { if (n < 0 || n >= tiles.length) return; tiles.splice(n, 0, tiles.splice(i, 1)[0]); render(); };
    if (!canOpen(f)) d.append(el('small', { textContent: T('Only in the Windows version') }));
    const v = button('←', stop(() => move(i - 1))), h = button('→', stop(() => move(i + 1)));
    v.ariaLabel = T('Move left'); h.ariaLabel = T('Move right');
    d.append(el('div', { className: 'edit' }, v, h, button(T('Edit'), stop(() => edit(f))), button(T('Remove'), stop(() => remove(f)))));
    list.append(d);
  });
  if (editing) { const p = el('div', { className: 'tile plus', tabIndex: 0, onclick: add }, el('i', { textContent: '+' }), T('Add')); list.append(p); }
  showPlace(); updateClock();
}
function updateClock() {
  const n = new Date(), l = { da: 'da-DK', en: 'en-GB', de: 'de-DE' }[lang] || lang;
  $('#time').textContent = n.toLocaleTimeString('da-DK', { hour: '2-digit', minute: '2-digit' }).replace('.', ':');
  const d = n.toLocaleDateString(l, { weekday: 'long', day: 'numeric', month: 'long' });
  $('#date').textContent = d[0].toUpperCase() + d.slice(1);
}

// ---------- dialogs ----------
const dlg = $('#dlg');
function dialog(cls, ...content) { dlg.className = cls; dlg.replaceChildren(...content); if (!dlg.open) dlg.showModal(); dlg.scrollTop = 0; }
dlg.addEventListener('click', e => { if (e.target === dlg && (dlg.className === 'group' || dlg.className === 'news')) dlg.close(); });
function ask(text, yes = T('Yes'), no = T('No')) {
  return new Promise(ok => {
    let answer = false;
    dialog('', el('p', { textContent: text }), el('div', { className: 'footer' }, no ? button(no, () => dlg.close()) : '', button(yes, () => { answer = true; dlg.close(); }, 'primary')));
    dlg.addEventListener('close', () => ok(answer), { once: true });
  });
}
const tell = t => ask(t, 'OK', '');
function choose(title, options) {
  return new Promise(ok => {
    let answer = null;
    dialog('', el('h1', { textContent: title }), el('div', { className: 'list centred' }, ...options.map(([t, v]) => button(t, () => { answer = v; dlg.close(); })), button(T('Cancel'), () => dlg.close())));
    dlg.addEventListener('close', () => ok(answer), { once: true });
  });
}
function showGroup(f) {
  dialog('group', el('h1', { textContent: f.name }), el('div', { className: 'grid' }, ...f.children.filter(canOpen).map(b => tile(b, () => { openTile(b); dlg.close(); }))),
    el('div', { className: 'footer' }, button(T('Back'), () => dlg.close())));
}
function showNews(f) {
  const n = news[f.target];
  if (!Array.isArray(n) || !n.length) { loadNews(); return; }
  dialog('news', el('h1', { textContent: f.name }), el('div', { className: 'list' }, ...n.map(x => button(x.title, () => { openTile({ type: 'web', target: x.link }); dlg.close(); }))),
    el('div', { className: 'footer' }, button(T('Back'), () => dlg.close())));
}
const help = () => tell('EasyDesktop ' + VERSION + '\n\n' + T('Tap a tile to open it.\n\nPress and hold the clock for three seconds to open the editing view. There you can add, edit, move and remove tiles and choose background and language. Finish with Save and lock.\n\nStart over brings back what was last saved.'));

// ---------- editing view ----------
async function add() {
  const v = await choose(T('What would you like to add?'), [[T('Website'), 'web'], [T('Favourites together in one tile'), 'group'], [T('News or sport'), 'news']]);
  if (v === 'web') { const f = { type: 'web', name: '', target: '' }; if (await editTile(f)) tiles.push(f); }
  if (v === 'group') await editGroup(null);
  if (v === 'news') {
    const suggestions = lang === 'da' ? [['DR Nyheder', 'https://www.dr.dk/nyheder/service/feeds/allenyheder'], ['DR Sporten', 'https://www.dr.dk/nyheder/service/feeds/sporten'], ['TV 2 Sport', 'http://feeds.services.tv2.dk/api/feeds/sport/rss']]
      : lang === 'de' ? [['Tagesschau', 'https://www.tagesschau.de/index~rss2.xml']] : [['BBC News', 'https://feeds.bbci.co.uk/news/rss.xml'], ['BBC Sport', 'https://feeds.bbci.co.uk/sport/rss.xml']];
    const n = await choose(T('Where should the headlines come from?'), [...suggestions.map(x => [x[0], x]), [T('Another site (RSS)'), []]]);
    if (n) { const f = { type: 'news', name: n[0] || '', target: n[1] || '' }; if (n.length || await editTile(f)) tiles.push(f); loadNews(); }
  }
  render();
}
async function edit(f) { if (f.children) await editGroup(f); else if (await editTile(f)) { if (f.type === 'news') loadNews(); } render(); }
async function remove(f) {
  const i = tiles.indexOf(f);
  if (f.children) { if (await ask(T('Split up "{0}"?\n\nIts shortcuts become ordinary tiles.', f.name))) tiles.splice(i, 1, ...f.children); }
  else if (await ask(T('Remove "{0}"?', f.name))) tiles.splice(i, 1);
  render();
}
const pickFiles = (type, many) => new Promise(ok => { const i = el('input', { type: 'file', accept: type, multiple: !!many }); i.onchange = () => ok([...i.files]); i.oncancel = () => ok([]); i.click(); });
function editTile(f) {
  return new Promise(ok => {
    let answer = false, newIcon;
    const name = el('input', { type: 'text', value: f.name }), url = el('input', { type: 'text', value: f.target, inputMode: 'url', autocapitalize: 'off', spellcheck: false });
    const hasAddress = f.type === 'web' || f.type === 'news', fail = el('p', { textContent: '' });
    const submit = () => {
      let n = name.value.trim(), u = f.target;
      if (hasAddress) {
        u = url.value.trim(); if (u.indexOf('://') < 0) u = 'https://' + u;
        const a = safe(u);
        if (!a || !new URL(a).hostname.includes('.')) { fail.textContent = T('The address does not look right. Type for example bbc.com'); url.focus(); return; }
        u = a; n = n || new URL(a).hostname.replace(/^www\./, '');
      }
      if (!n) { name.focus(); return; }
      // The icon belongs to the name, so it follows when the tile is renamed
      if (newIcon === undefined && f.name && n !== f.name && icons[f.name.toLowerCase()]) { fetch(icons[f.name.toLowerCase()]).then(r => r.blob()).then(b => { f.newIcon = b; }); }
      if (newIcon !== undefined) f.newIcon = newIcon;
      f.name = n; f.target = u; answer = true; dlg.close();
    };
    const iconButton = button(T('Choose icon'), async () => { const [b] = await pickFiles('image/*'); if (b) try { newIcon = await shrink(b, 256, 'image/png'); iconButton.textContent = T('Icon chosen'); } catch { fail.textContent = T('The file cannot be used as an icon.'); } }, 'v');
    const defaultButton = button(T('Default icon'), () => { newIcon = null; defaultButton.textContent = T('Default chosen'); });
    dialog('', el('h1', { textContent: T(f.name ? 'Edit shortcut' : f.type === 'news' ? 'News or sport' : 'Add website') }),
      el('label', { textContent: T('Name') }, name), hasAddress ? el('label', { textContent: T(f.type === 'news' ? 'Address of the RSS feed' : 'Address, for example bbc.com') }, url) : '', fail,
      el('div', { className: 'footer' }, f.type === 'news' ? '' : iconButton, icons[f.name.toLowerCase()] ? defaultButton : '', button(T('Cancel'), () => dlg.close()), button(T('Save'), submit, 'primary')));
    dlg.onkeydown = e => { if (e.key === 'Enter' && e.target.tagName === 'INPUT') { e.preventDefault(); submit(); } };
    dlg.addEventListener('close', () => { dlg.onkeydown = null; ok(answer); }, { once: true });
    name.focus();
  });
}
async function editGroup(g, draft) {
  const available = draft ? draft.available : [...(g ? g.children : []), ...tiles.filter(f => !f.children && f.type !== 'news')];
  const chosen = new Set(draft ? draft.chosen : g ? g.children : []);
  const name = el('input', { type: 'text', value: draft ? draft.name : g ? g.name : T('Favourites') }), fail = el('p', {});
  const answer = await new Promise(ok => {
    let s = null;
    const list = available.map(f => { const c = el('input', { type: 'checkbox', checked: chosen.has(f) }); c.onchange = () => { if (c.checked && chosen.size >= MAX) c.checked = false; else c.checked ? chosen.add(f) : chosen.delete(f); }; return el('label', {}, c, f.name); });
    dialog('', el('h1', { textContent: T(g ? 'Edit collected tile' : 'Collect favourites in one tile') }), el('label', { textContent: T('Name') }, name), T('Tick up to {0}', MAX), el('div', { className: 'options' }, ...list), fail,
      el('div', { className: 'footer' }, button(T('New website'), () => { if (chosen.size >= MAX) { fail.textContent = T('There is no room for more.'); return; } s = 'new'; dlg.close(); }, 'v'), button(T('Cancel'), () => dlg.close()),
        button(T('Save'), () => { if (!name.value.trim()) name.focus(); else if (chosen.size < 2) fail.textContent = T('Choose at least two.'); else { s = 'save'; dlg.close(); } }, 'primary')));
    dlg.addEventListener('close', () => ok(s), { once: true });
  });
  if (answer === 'new') { const f = { type: 'web', name: '', target: '' }; if (await editTile(f)) { available.push(f); chosen.add(f); } return editGroup(g, { available, chosen, name: name.value }); }
  if (answer !== 'save') return;
  const children = available.filter(f => chosen.has(f));
  if (!g) { g = { type: 'group', target: '-', children: [] }; const i = tiles.findIndex(f => chosen.has(f)); tiles.splice(i < 0 ? tiles.length : i, 0, g); }
  tiles.splice(tiles.indexOf(g) + 1, 0, ...g.children.filter(b => !chosen.has(b)));
  tiles = tiles.filter(f => !chosen.has(f)); g.name = name.value.trim(); g.children = children;
}
async function chooseLanguage() { const v = await choose(T('Choose a language'), [['English', 'en'], ...Object.keys(LANGUAGES).map(k => [LANGUAGES[k].English, k])]); if (v) { settings.language = v; useLanguage(); pictureKey = ''; background(); } render(); }

async function lock() { try { await saveAll(); } catch { await tell(T('The change could not be saved.')); return; } editing = false; render(); background(); }
function openEditing() { if (editing || dlg.open) return; editing = true; render(); }
async function startOver() {
  loadAll(); editing = false; pictureStart = Date.now(); pictureKey = ''; scrollTo(0, 0); await loadIcons(); render(); background(); loadNews();
}

// ---------- news ----------
async function loadNews() {
  try { news = { ...JSON.parse(load('news') || '{}'), ...news }; } catch { }
  await Promise.all(tiles.filter(f => f.type === 'news').map(async f => {
    try { const r = await fetch('api/news?feed=' + encodeURIComponent(f.target)); if (!r.ok) throw 0; const n = (await r.json()).filter(x => safe(x.link)); if (!n.length) throw 0; news[f.target] = n; }
    catch { if (!news[f.target]) news[f.target] = null; }
  }));
  save('news', JSON.stringify(Object.fromEntries(Object.entries(news).filter(x => x[1] && tiles.some(f => f.target === x[0])))));
  if (!dlg.open) render();
}

// ---------- background ----------
let place = null;
let shift = 0;     // moved when Next pictures is pressed; the new ones stay for a full 15 minutes
const quarter = () => Math.floor((Date.now() + shift) / 900000), time = t => Math.floor(t / 3600000);
async function shrink(blob, max, type = 'image/jpeg') {
  const b = await createImageBitmap(blob, { imageOrientation: 'from-image' }), k = Math.min(1, max / Math.max(b.width, b.height));
  const c = el('canvas', { width: Math.max(1, b.width * k), height: Math.max(1, b.height * k) }); c.getContext('2d').drawImage(b, 0, 0, c.width, c.height);
  return new Promise((ok, fail) => c.toBlob(x => x ? ok(x) : fail(), type, .88));
}
function nextPicture() { shift += 900000 - (Date.now() + shift) % 900000; background(); }
async function chooseBackground() {
  const v = await choose(T('What should the background be?'), [[T('Choose one or more pictures'), 'pictures'], [T('Many pictures, 10 at a time'), 'collage'], [T('Places around the world'), 'places'], [T('Remove my pictures'), 'remove']]);
  if (!v) return;
  if (v === 'places') settings.background = v;
  else {
    let pairs = [];
    if (v !== 'remove') {
      const f = (await pickFiles('image/*', true)).sort((a, b) => a.name.localeCompare(b.name)).slice(0, 400);
      if (!f.length) return;
      if (v === 'collage') for (let i = f.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [f[i], f[j]] = [f[j], f[i]]; }     // shuffled, as in the Windows version
      for (const x of f) try { pairs.push([String(pairs.length).padStart(3, '0'), await shrink(x, v === 'collage' ? 900 : 2560)]); } catch { }
      if (!pairs.length) { await tell(T('The pictures could not be used.')); return; }
    }
    try { await replaceStore('pictures', pairs); } catch { await tell(T('There is no room for that many pictures in the browser.')); return; }
    settings.background = v === 'collage' ? v : 'pictures'; navigator.storage?.persist?.();
  }
  save('settings', JSON.stringify({ ...JSON.parse(load('settings') || '{}'), background: settings.background }));
  pictureStart = Date.now(); pictureKey = ''; render(); background();
}
let pictureUrl = null;
function setPicture(url, owned) { const g = pictureUrl; $('#backdrop').replaceChildren(); $('#backdrop').style.backgroundImage = url ? `url("${url}")` : ''; pictureUrl = owned ? url : null; if (g) URL.revokeObjectURL(g); }
async function background() {
  const n = settings.background === 'pictures' ? time(Date.now()) - time(pictureStart) : quarter(), key = [settings.background, n, innerWidth > innerHeight].join();
  if (key === pictureKey) return;
  pictureKey = key;
  if (settings.background === 'places') {
    let l = []; try { l = JSON.parse(load('places') || '[]'); } catch { }
    if (!l.length || Date.now() - (+load('placesTime') || 0) > 6 * 3600000) try {
      const r = await fetch('api/places?language=' + lang), fresh = r.ok ? await r.json() : [];
      if (fresh.length) { l = [...fresh, ...l.filter(o => !fresh.some(x => x.wide === o.wide))].slice(0, 24); save('places', JSON.stringify(l)); save('placesTime', Date.now()); }
    } catch { }
    if (pictureKey !== key) return;
    const s = l.length ? l[n % l.length] : null, url = s && safe(innerWidth > innerHeight ? s.wide : s.tall || s.wide);
    place = s; showPlace();
    if (!url) { setPicture(null); pictureKey = ''; return; }
    const i = new Image(); i.onload = () => { if (pictureKey === key) setPicture(url); }; i.src = url;
    return;
  }
  place = null; showPlace();
  const b = await all('pictures');
  if (pictureKey !== key) return;
  if (!b.length) { setPicture(null); return; }
  if (settings.background === 'pictures') { setPicture(URL.createObjectURL(b[n % b.length][1]), true); return; }
  await collage(b.map(x => x[1]), n, key);
}
// Same layout as in the Windows version: two rows of five, with room for the clock and tiles
async function collage(b, page, key) {
  const wide = innerWidth > innerHeight, count = Math.min(10, b.length), W = wide ? 1920 : 1080, H = wide ? 1080 : 1920, top = H * .108, bottom = wide ? H * .21 : H * .3, g = 12;
  const rows = count < 4 ? 1 : wide ? 2 : 5, cols = Math.ceil(count / rows), w = (W - g * (cols + 1)) / cols, h = (H - top - bottom - g * (rows + 1)) / rows;
  const c = el('canvas', { width: W, height: H }), x = c.getContext('2d');
  for (let i = 0; i < count; i++) {
    let m; try { m = await createImageBitmap(b[(page * 10 + i) % b.length]); } catch { continue; }
    if (!i) { x.filter = 'blur(60px) brightness(.5)'; x.drawImage(m, -100, -100, W + 200, H + 200); x.filter = 'none'; }
    const r = Math.floor(i / cols), inRow = Math.min(cols, count - r * cols), px = (W - inRow * w - (inRow - 1) * g) / 2 + i % cols * (w + g), py = top + g + r * (h + g), k = Math.max(w / m.width, h / m.height);
    x.save(); x.beginPath(); x.roundRect(px, py, w, h, 14); x.clip(); x.drawImage(m, px - (m.width * k - w) / 2, py - (m.height * k - h) * .3, m.width * k, m.height * k); x.restore(); m.close();
  }
  if (pictureKey === key) { setPicture(null); $('#backdrop').append(c); }
}
function showPlace() {
  const s = $('#place'); s.hidden = !place || editing; if (!place) return;
  s.children[0].textContent = place.title; s.children[1].textContent = T('Click here to read more'); s.children[2].textContent = place.credit;
  s.onclick = () => openTile({ type: 'web', target: new URL('api/story?language=' + lang + '&title=' + encodeURIComponent(place.title), location.href).href });
}

// ---------- backup ----------
async function backup() {
  const v = await choose(T('Backup'), [[T('Save a backup'), 'save'], [T('Restore a backup'), 'load'], [T('Go back to an earlier version'), 'copy']]);
  try {
    if (v === 'save') {
      await saveAll();
      const u = async b => new Uint8Array(await b.arrayBuffer()), t = s => new TextEncoder().encode(s), f = {
        'shortcuts.txt': t(write(tiles)),
        'settings.txt': t(`tile.size=${settings.size}\r\nview.dark=${+settings.dark}\r\nview.full=1\r\nview.language=${settings.language}\r\nview.background=${settings.background === 'places' ? 'spotlight:' : ''}\r\nweb=${settings.background}\r\n`)
      };
      for (const [k, b] of await all('pictures')) f[`Backgrounds/${k}.jpg`] = await u(b);
      for (const [k, b] of await all('icons')) f[`Icons/${k.replace(/[\\/:*?"<>|]/g, '_')}.png`] = await u(b);
      const a = el('a', { href: URL.createObjectURL(Zip.write(f)), download: `EasyDesktop backup ${new Date().toISOString().slice(0, 10)}.zip` }); a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 60000);
    }
    if (v === 'load') {
      const [file] = await pickFiles('.zip,.txt,application/zip,text/plain'); if (!file) return;
      const buf = await file.arrayBuffer(), zip = new Uint8Array(buf)[0] === 80, f = zip ? await Zip.read(buf) : { 'shortcuts.txt': new Uint8Array(buf) }, old = { 'shortcuts.txt': 'genveje.txt', 'settings.txt': 'indstillinger.txt', Backgrounds: 'Baggrunde', Icons: 'Ikoner' }, text = n => (f[n] ||= f[old[n]]) ? new TextDecoder().decode(f[n]) : '';
      const l = read(text('shortcuts.txt')); if (!l) { await tell(T('The file is not a backup from EasyDesktop.')); return; }
      if (!await ask(T('Replace what is here now with the backup?'))) return;
      if (zip) {
        const m = (folder, type) => Object.keys(f).filter(k => [folder, old[folder]].includes(k.split('/')[0]) && /^[^/]+\/[^/]+$/.test(k)).sort().map(k => [k.split('/')[1].replace(/\.\w+$/, '').toLowerCase(), new Blob([f[k]], { type })]);
        await replaceStore('pictures', m('Backgrounds', 'image/jpeg')); await replaceStore('icons', m('Icons', 'image/png')); navigator.storage?.persist?.();
        const i = Object.fromEntries(text('settings.txt').split(/\r?\n/).map(x => x.split(/=(.*)/s).slice(0, 2)));
        const tongue = i['view.language'] ?? i.sprog;
        settings = { language: tongue === 'en' || LANGUAGES[tongue] ? tongue : '', size: Math.min(2, Math.max(0, +(i['tile.size'] ?? i.stoerrelse ?? 1) || 0)), dark: (i['view.dark'] ?? i.moerk) === '1', background: (i['view.background'] ?? i.mappe) === 'spotlight:' ? 'places' : i.web === 'collage' ? 'collage' : 'pictures' };
        useLanguage();
      }
      tiles = l; await saveAll(); pictureStart = Date.now(); pictureKey = ''; render(); background(); loadNews();
    }
    if (v === 'copy') {
      const k = copies(), i = await choose(T('Choose an earlier version'), k.map((x, n) => [new Date(x.time).toLocaleString(lang === 'en' ? 'en-GB' : lang, { dateStyle: 'long', timeStyle: 'short' }) + T(' ({0} shortcuts)', flat(read(x.list) || []).length), n + 1]));
      if (i) { tiles = read(k[i - 1].list) || tiles; render(); loadNews(); }
    }
  } catch { await tell(T('It did not work.')); }
}

// ---------- start ----------
let holdTimer = 0;
const clock = $('#clock');
clock.addEventListener('pointerdown', () => { holdTimer = setTimeout(openEditing, 3000); });
for (const h of ['pointerup', 'pointerleave', 'pointercancel']) clock.addEventListener(h, () => clearTimeout(holdTimer));
addEventListener('contextmenu', e => { if (e.target.tagName !== 'INPUT') e.preventDefault(); });
addEventListener('dragstart', e => e.preventDefault());
addEventListener('keydown', e => { if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 't') { e.preventDefault(); openEditing(); } });
addEventListener('resize', () => background());
addEventListener('visibilitychange', () => { if (!document.hidden) { updateClock(); background(); } });
setInterval(() => { updateClock(); background(); }, 5000);
setInterval(loadNews, 600000);
(async () => {
  editing = load('shortcuts') === null && !copies().length;     // the first time there is something to set up
  loadAll(); await loadIcons(); render(); background(); loadNews();
  if ('serviceWorker' in navigator && location.protocol.startsWith('http')) navigator.serviceWorker.register('sw.js').catch(() => { });
})();
