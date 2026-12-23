// De ti nyeste overskrifter fra et RSS- eller Atom-feed
import { json, fejl, offentlig, tekst, afkod } from '../_faelles.js';

const felt = (x, navn) => { const m = new RegExp(`<(?:\\w+:)?${navn}\\b[^>]*>([\\s\\S]*?)</(?:\\w+:)?${navn}>`, 'i').exec(x); return m ? m[1].replace(/<!\[CDATA\[([\s\S]*?)\]\]>/g, '$1').trim() : ''; };

export function læsFeed(t, side) {
  return [...t.matchAll(/<(item|entry)\b[\s\S]*?<\/\1>/gi)].map(([x]) => {
    const titel = afkod(afkod(felt(x, 'title')).replace(/<[^>]+>/g, '')).replace(/\s+/g, ' ').trim();
    const atom = [...x.matchAll(/<link\b([^>]*?)\/?>/gi)].map(m => m[1]).filter(a => /href=/.test(a) && (!/rel=/.test(a) || /rel=["']alternate/.test(a)))[0];
    let link = ''; try { link = new URL(afkod(felt(x, 'link') || (atom ? /href=["']([^"']+)/.exec(atom)[1] : '')), side).href; } catch { }
    const tid = Date.parse(felt(x, 'pubDate') || felt(x, 'published') || felt(x, 'updated') || felt(x, 'date')) || 0;
    return { titel, link, tid };
  }).filter(n => n.titel && /^https?:/.test(n.link)).sort((a, b) => b.tid - a.tid).slice(0, 10).map(({ titel, link }) => ({ titel, link }));
}

export async function onRequestGet({ request }) {
  const u = offentlig(new URL(request.url).searchParams.get('feed'));
  if (!u) return fejl(400);
  try { const { t, url } = await tekst(u); return json(læsFeed(t, url), 300); } catch { return fejl(502); }
}
