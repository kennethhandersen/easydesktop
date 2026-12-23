// Finder en hjemmesides logo og sender browseren videre til det. Selve billedet går ikke gennem os.
import { fejl, offentlig, tekst, afkod } from '../_faelles.js';

export function findIkon(t, side) {
  const l = [...t.matchAll(/<link\b[^>]*>/gi)].map(([x]) => {
    const a = n => afkod((new RegExp(`\\s${n}\\s*=\\s*(?:"([^"]*)"|'([^']*)'|([^\\s>]+))`, 'i').exec(x) || []).slice(1).find(Boolean) || '');
    const rel = a('rel').toLowerCase(), href = a('href');
    if (!href || !rel.includes('icon') || rel.includes('mask')) return null;
    try { return { u: new URL(href, side).href, n: /svg/.test(href + a('type')) ? 500 : parseInt(a('sizes')) || (rel.includes('apple') ? 180 : 32) }; } catch { return null; }
  }).filter(x => x && offentlig(x.u)).sort((a, b) => b.n - a.n);
  return l.length ? l[0].u : new URL('/favicon.ico', side).href;
}

export async function onRequestGet({ request }) {
  const u = offentlig(new URL(request.url).searchParams.get('side'));
  if (!u) return fejl(400);
  let til = new URL('/favicon.ico', u).href;
  try { const { t, url } = await tekst(u, 400000); til = findIkon(t, url); } catch { }
  return new Response(null, { status: 302, headers: { location: til.replace(/^http:/, 'https:'), 'cache-control': 'public, max-age=604800' } });
}
