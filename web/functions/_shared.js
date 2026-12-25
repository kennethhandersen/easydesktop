// Shared by the small helpers that fetch things a browser may not fetch from other sites itself.
export const json = (o, seconds) => new Response(JSON.stringify(o), { headers: { 'content-type': 'application/json; charset=utf-8', 'cache-control': `public, max-age=${seconds}` } });
export const fail = status => new Response('', { status });

// Only ordinary public addresses: http(s), a real domain name, no login or special ports
export function publicUrl(s) {
  try {
    const u = new URL(s);
    if (!/^https?:$/.test(u.protocol) || u.port || u.username || u.password) return null;
    if (!/^([a-z0-9-]+\.)+[a-z][a-z0-9-]+$/i.test(u.hostname) || /\.(local|internal|localhost|lan|home|arpa)$/i.test(u.hostname)) return null;
    return u;
  } catch { return null; }
}

export async function fetchText(u, max = 1500000) {
  const r = await fetch(u, { headers: { 'user-agent': 'Mozilla/5.0 (compatible; EasyDesktop)', accept: '*/*' }, signal: AbortSignal.timeout(8000) });
  if (!r.ok || !r.body) throw new Error('status ' + r.status);
  const l = r.body.getReader(), parts = []; let n = 0;
  for (;;) { const { done, value } = await l.read(); if (done) break; parts.push(value); n += value.length; if (n >= max) { l.cancel(); break; } }
  const b = new Uint8Array(n); let p = 0; for (const d of parts) { b.set(d, p); p += d.length; }
  const start = new TextDecoder('latin1').decode(b.subarray(0, 300));
  const charset = (/charset=["']?([\w-]+)/i.exec(r.headers.get('content-type') || '') || /encoding=["']([\w-]+)/i.exec(start) || [])[1] || 'utf-8';
  let t; try { t = new TextDecoder(charset).decode(b); } catch { t = new TextDecoder().decode(b); }
  return { t, url: r.url || String(u) };
}

const NAMES = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: ' ', aelig: 'æ', oslash: 'ø', aring: 'å', AElig: 'Æ', Oslash: 'Ø', Aring: 'Å' };
export const decode = s => s.replace(/&(#x[0-9a-f]+|#\d+|\w+);/gi, (h, k) => {
  if (k[0] !== '#') return NAMES[k] ?? h;
  const n = /^#x/i.test(k) ? parseInt(k.slice(2), 16) : parseInt(k.slice(1), 10);
  return n > 0 && n <= 0x10ffff ? String.fromCodePoint(n) : '';
});
