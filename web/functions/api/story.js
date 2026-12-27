// Leads to the Wikipedia article about a place, in the user's language or in English. Without one, to Bing.
// Same rules as Spotlight.Story in the Windows version.
import { fetchText } from '../_shared.js';

const words = s => s.toLowerCase().match(/[\p{L}\p{Nd}]+/gu) || [];

export async function story(title, language, get = async u => (await fetchText(u)).t) {
  const first = title.split(',')[0].trim(), own = words(first).filter(w => !w.startsWith('national')).sort((a, b) => b.length - a.length)[0];
  if (own) for (const l of new Set([language, 'en'])) for (const q of new Set([title, first])) {
    try {
      const site = `https://${l}.wikipedia.org/`;
      const hits = JSON.parse(await get(`${site}w/api.php?action=query&list=search&format=json&srlimit=5&srprop=&srsearch=${encodeURIComponent(q)}`)).query.search;
      const hit = hits.find(h => words(h.title).some(w => w === own || (w.length > 5 && own.startsWith(w))));
      if (hit) return `${site}?curid=${Number(hit.pageid)}`;
    } catch { }
  }
  return 'https://www.bing.com/search?q=' + encodeURIComponent(title);
}

export async function onRequestGet({ request }) {
  const p = new URL(request.url).searchParams, l = p.get('language');
  return Response.redirect(await story((p.get('title') || '').slice(0, 200), ['da', 'de'].includes(l) ? l : 'en'), 302);
}
