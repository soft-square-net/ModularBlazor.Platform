// MudTail Animator: reads a server-rendered slider list (the markup fallbackHtml produces, or any <ol> of the same shape)
// back into a page-slider document. This is how a widget that can only emit HTML (no script, no inline JSON) becomes a
// slider: <section data-mud="page-slider" data-hold="6"><ol class="mud-anim-fallback"><li><h3/><p/><a/><img/></li>…</ol></section>

import { createSlider, createSlide, sliderToScene } from './slider-doc.js';
import { isSafeUrl } from './sanitize.js';

const safe = (u) => (u && isSafeUrl(u) && !/^data:/i.test(u) ? u : '');

/** A slider document from the list inside `root` (null when there is no list or it has no items). */
export function sliderFromList(root, { hold = 0, direction = 'auto', name } = {}) {
  const list = root.querySelector(':scope > .mud-anim-fallback, :scope > ol');
  if (!list) return null;
  const doc = createSlider({ name: name || list.getAttribute('aria-label') || 'Slider', hold, direction });
  for (const li of list.querySelectorAll(':scope > li')) {
    const title = li.querySelector('h1,h2,h3,h4')?.textContent.trim() || '';
    const text = [...li.querySelectorAll('p')].filter((p) => !p.querySelector('a')).map((p) => p.textContent.trim()).filter(Boolean).join(' ');
    const a = li.querySelector('a[href]');
    const img = li.querySelector('img');
    const imageSrc = safe(img?.getAttribute('src') || img?.getAttribute('data-src'));
    if (!title && !text && !imageSrc) continue;
    doc.slides.push(createSlide('simple', {
      title, text,
      ...(imageSrc ? { image: { src: imageSrc, alt: img.getAttribute('alt') || '' } } : {}),
      ...(a && safe(a.getAttribute('href')) ? { href: a.getAttribute('href'), linkText: a.textContent.trim() } : {}),
    }));
  }
  return doc.slides.length ? doc : null;
}

/** The scene for that list, in the page's direction. */
export function sceneFromList(root, options = {}) {
  const doc = sliderFromList(root, options);
  if (!doc) return null;
  const scene = sliderToScene(doc);
  scene.settings.controls = true;
  return scene;
}
