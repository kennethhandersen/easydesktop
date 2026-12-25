// The ten newest headlines from an RSS or Atom feed
import { json, fail, publicUrl, fetchText, decode } from '../_shared.js';

const field = (x, name) => { const m = new RegExp(`<(?:\\w+:)?${name}\\b[^>]*>([\\s\\S]*?)</(?:\\w+:)?${name}>`, 'i').exec(x); return m ? m[1].replace(/<!\[CDATA\[([\s\S]*?)\]\]>/g, '$1').trim() : ''; };

export function readFeed(t, site) {
  return [...t.matchAll(/<(item|entry)\b[\s\S]*?<\/\1>/gi)].map(([x]) => {
    const title = decode(decode(field(x, 'title')).replace(/<[^>]+>/g, '')).replace(/\s+/g, ' ').trim();
    const atom = [...x.matchAll(/<link\b([^>]*?)\/?>/gi)].map(m => m[1]).filter(a => /href=/.test(a) && (!/rel=/.test(a) || /rel=["']alternate/.test(a)))[0];
    let link = ''; try { link = new URL(decode(field(x, 'link') || (atom ? /href=["']([^"']+)/.exec(atom)[1] : '')), site).href; } catch { }
    const time = Date.parse(field(x, 'pubDate') || field(x, 'published') || field(x, 'updated') || field(x, 'date')) || 0;
    return { title, link, time };
  }).filter(n => n.title && /^https?:/.test(n.link)).sort((a, b) => b.time - a.time).slice(0, 10).map(({ title, link }) => ({ title, link }));
}

export async function onRequestGet({ request }) {
  const u = publicUrl(new URL(request.url).searchParams.get('feed'));
  if (!u) return fail(400);
  try { const { t, url } = await fetchText(u); return json(readFeed(t, url), 300); } catch { return fail(502); }
}
