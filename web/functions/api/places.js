// Places around the world: the pictures from Windows spotlight. Microsoft's service is not documented and may change.
import { json, fail, fetchText } from '../_shared.js';

export function readPlaces(t) {
  return JSON.parse(t).batchrsp.items.flatMap(i => {
    try {
      const a = JSON.parse(i.item).ad, link = a.ctaUri.replace('microsoft-edge:', ''), q = new URL(link).searchParams.get('q');
      if (![a.landscapeImage.asset, link].every(x => x.startsWith('https://'))) return [];
      return [{ wide: a.landscapeImage.asset, tall: a.portraitImage?.asset || '', title: q || (a.iconHoverText || '').split(/[\r\n]/)[0], credit: a.copyright || '', link }];
    } catch { return []; }
  });
}

export async function onRequestGet({ request }) {
  const s = { da: ['DK', 'da-DK'], de: ['DE', 'de-DE'] }[new URL(request.url).searchParams.get('language')] || ['GB', 'en-GB'];
  try { return json(readPlaces((await fetchText(`https://fd.api.iris.microsoft.com/v4/api/selection?&placement=88000820&bcnt=4&fmt=json&country=${s[0]}&locale=${s[1]}`)).t), 3600); } catch { return fail(502); }
}
