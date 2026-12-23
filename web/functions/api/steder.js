// Steder fra hele verden: billederne fra Windows-spotlight. Microsofts tjeneste er ikke dokumenteret og kan ændre sig.
import { json, fejl, tekst } from '../_faelles.js';

export function læsSteder(t) {
  return JSON.parse(t).batchrsp.items.flatMap(i => {
    try {
      const a = JSON.parse(i.item).ad, link = a.ctaUri.replace('microsoft-edge:', ''), q = new URL(link).searchParams.get('q');
      if (![a.landscapeImage.asset, link].every(x => x.startsWith('https://'))) return [];
      return [{ bred: a.landscapeImage.asset, høj: a.portraitImage?.asset || '', titel: q || (a.iconHoverText || '').split(/[\r\n]/)[0], foto: a.copyright || '', link }];
    } catch { return []; }
  });
}

export async function onRequestGet({ request }) {
  const s = { da: ['DK', 'da-DK'], de: ['DE', 'de-DE'] }[new URL(request.url).searchParams.get('sprog')] || ['GB', 'en-GB'];
  try { return json(læsSteder((await tekst(`https://fd.api.iris.microsoft.com/v4/api/selection?&placement=88000820&bcnt=4&fmt=json&country=${s[0]}&locale=${s[1]}`)).t), 3600); } catch { return fejl(502); }
}
