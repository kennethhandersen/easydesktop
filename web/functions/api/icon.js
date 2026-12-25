// Finds a website's logo and sends the browser on to it. The picture itself does not go through us.
import { fail, publicUrl, fetchText, decode } from '../_shared.js';

export function findIcon(t, site) {
  const l = [...t.matchAll(/<link\b[^>]*>/gi)].map(([x]) => {
    const a = n => decode((new RegExp(`\\s${n}\\s*=\\s*(?:"([^"]*)"|'([^']*)'|([^\\s>]+))`, 'i').exec(x) || []).slice(1).find(Boolean) || '');
    const rel = a('rel').toLowerCase(), href = a('href');
    if (!href || !rel.includes('icon') || rel.includes('mask')) return null;
    try { return { u: new URL(href, site).href, n: /svg/.test(href + a('type')) ? 500 : parseInt(a('sizes')) || (rel.includes('apple') ? 180 : 32) }; } catch { return null; }
  }).filter(x => x && publicUrl(x.u)).sort((a, b) => b.n - a.n);
  return l.length ? l[0].u : new URL('/favicon.ico', site).href;
}

export async function onRequestGet({ request }) {
  const u = publicUrl(new URL(request.url).searchParams.get('site'));
  if (!u) return fail(400);
  let to = new URL('/favicon.ico', u).href;
  try { const { t, url } = await fetchText(u, 400000); to = findIcon(t, url); } catch { }
  return new Response(null, { status: 302, headers: { location: to.replace(/^http:/, 'https:'), 'cache-control': 'public, max-age=604800' } });
}
