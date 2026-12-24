// The pictures of the real app for the desktop's Screenshots window, dark in every language. A picture in
// assets/screens/<name>-<lang>-dark.png (2600 x 1880, as --screenshot --shot-scale 2 renders the window) is used as soon
// as it is there; until then the README's English one of docs/screenshots stands in.
import { getImage } from 'astro:assets';
import type { ImageMetadata } from 'astro';
import type { Lang } from '../i18n/index.ts';
import type { Screen } from '../desktop/Desktop.svelte';

const own = import.meta.glob<{ default: ImageMetadata }>('../assets/screens/*-dark.png', { eager: true });
const readme = import.meta.glob<{ default: ImageMetadata }>('../../../docs/screenshots/*-dark.png', { eager: true });
const names: Screen['id'][] = ['overview', 'tweaks', 'search', 'system-info'];

export function screens(lang: Lang): Promise<Screen[]> {
  return Promise.all(
    names.map(async (id) => {
      const picture = (own[`../assets/screens/${id}-${lang}-dark.png`] ?? own[`../assets/screens/${id}-en-dark.png`] ?? readme[`../../../docs/screenshots/${id}-en-dark.png`])?.default;
      if (!picture) throw new Error(`No picture of ${id} for the Screenshots window`);
      const widths = [1000, 1300, 2000].filter((width) => width <= picture.width);
      const image = await getImage({ src: picture, format: 'webp', quality: 90, widths, width: 1000 });
      return { id, src: image.src, srcset: image.srcSet.attribute, full: picture.src, width: picture.width, height: picture.height };
    }),
  );
}
