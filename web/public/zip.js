// Small zip reader and writer, so backup files can be moved between the Windows version and the web version.
'use strict';
const Zip = {
  async read(buf) {
    const v = new DataView(buf), u = new Uint8Array(buf), out = {};
    let e = buf.byteLength - 22;
    while (e >= 0 && v.getUint32(e, true) !== 0x06054b50) e--;
    if (e < 0) throw new Error('zip');
    let n = v.getUint16(e + 10, true), p = v.getUint32(e + 16, true);
    for (; n > 0; n--) {
      if (v.getUint32(p, true) !== 0x02014b50) throw new Error('zip');
      const how = v.getUint16(p + 10, true), size = v.getUint32(p + 20, true), full = v.getUint32(p + 24, true), nl = v.getUint16(p + 28, true), at = v.getUint32(p + 42, true);
      const name = new TextDecoder().decode(u.subarray(p + 46, p + 46 + nl)).replace(/\\/g, '/');
      p += 46 + nl + v.getUint16(p + 30, true) + v.getUint16(p + 32, true);
      if (full > 60e6) throw new Error('zip');
      const start = at + 30 + v.getUint16(at + 26, true) + v.getUint16(at + 28, true), data = u.slice(start, start + size);
      if (how === 0) out[name] = data;
      else if (how === 8) out[name] = new Uint8Array(await new Response(new Blob([data]).stream().pipeThrough(new DecompressionStream('deflate-raw'))).arrayBuffer());
    }
    return out;
  },
  crc(d) {
    let c, r = ~0;
    if (!Zip.t) Zip.t = Array.from({ length: 256 }, (_, i) => { c = i; for (let k = 0; k < 8; k++) c = c & 1 ? c >>> 1 ^ 0xedb88320 : c >>> 1; return c >>> 0; });
    for (const b of d) r = r >>> 8 ^ Zip.t[(r ^ b) & 255];
    return ~r >>> 0;
  },
  write(files) {
    const parts = [], dir = []; let at = 0;
    for (const [name, d] of Object.entries(files)) {
      const n = new TextEncoder().encode(name), h = new DataView(new ArrayBuffer(26)), crc = Zip.crc(d);
      h.setUint16(0, 20, true); h.setUint16(2, 0x800, true); h.setUint16(8, 0x5b97, true);      // not compressed, fixed date
      h.setUint32(10, crc, true); h.setUint32(14, d.length, true); h.setUint32(18, d.length, true); h.setUint16(22, n.length, true);
      const src = h;
      parts.push(new Uint8Array([80, 75, 3, 4]), new Uint8Array(h.buffer), n, d);
      // the same details again in the table of contents
      const c = new DataView(new ArrayBuffer(46));
      c.setUint32(0, 0x02014b50, true); c.setUint16(4, 20, true);
      for (let i = 0; i < 26; i += 2) c.setUint16(6 + i, src.getUint16(i, true), true);
      c.setUint32(42, at, true);
      dir.push(new Uint8Array(c.buffer), n);
      at += 30 + n.length + d.length;
    }
    const size = dir.reduce((a, b) => a + b.length, 0), e = new DataView(new ArrayBuffer(22)), n = dir.length / 2;
    e.setUint32(0, 0x06054b50, true); e.setUint16(8, n, true); e.setUint16(10, n, true); e.setUint32(12, size, true); e.setUint32(16, at, true);
    return new Blob([...parts, ...dir, new Uint8Array(e.buffer)], { type: 'application/zip' });
  }
};
