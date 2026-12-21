// MudTail Animator: page-slider helpers. Pure functions (no DOM, no GSAP), shared by the player, the tests and, later, a
// server-side renderer that must produce the same fallback markup.
//
//   layerSlideIndex(scene, layer)   which slide (label) a layer belongs to, by when its first clip starts
//   slideSummaries(scene)           per slide: name, texts, images (what a crawler / no-JS reader should get)
//   fallbackHtml(scene)             real, escaped HTML for those summaries: <ol class="mud-anim-fallback">
//   resolveDirection(setting, dir)  'ltr' | 'rtl' from a setting ('auto' follows the page direction)

import { sortedLabels, resolveLayerProps } from './scene.js';
import { isSafeUrl } from './sanitize.js';

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

/** 'ltr' | 'rtl'. `setting` is 'auto' | 'ltr' | 'rtl'; `pageDir` is the page's computed direction. */
export function resolveDirection(setting, pageDir) {
  if (setting === 'rtl' || setting === 'ltr') return setting;
  return pageDir === 'rtl' ? 'rtl' : 'ltr';
}

/** The slide a layer belongs to: the last label at or before its first clip (layers with no clips: slide 0). */
export function layerSlideIndex(scene, layer) {
  const labels = sortedLabels(scene);
  if (!labels.length) return 0;
  const starts = (layer.clips ?? []).map((c) => c.start).filter((n) => Number.isFinite(n));
  if (!starts.length) return 0;
  const first = Math.min(...starts);
  let index = 0;
  for (let i = 0; i < labels.length; i++) if (labels[i].time <= first + 1e-6) index = i;
  return index;
}

/** What each slide says and shows, in reading order (largest text first = the heading). */
export function slideSummaries(scene) {
  const labels = sortedLabels(scene);
  const slides = (labels.length ? labels : [{ name: scene.name, time: 0 }]).map((l) => ({ name: l.name, texts: [], images: [], links: [] }));
  const view = scene.views[0].id;
  const assetSrc = (props) => (props.assetId ? scene.assets.find((a) => a.id === props.assetId)?.src : '') || props.src || '';
  for (const layer of scene.layers) {
    if (layer.hidden || (layer.kind !== 'text' && layer.kind !== 'image' && layer.kind !== 'html')) continue;
    const props = resolveLayerProps(scene, layer, view);
    const slide = slides[Math.min(layerSlideIndex(scene, layer), slides.length - 1)];
    if (layer.kind === 'html') {
      // Only links count: <a href="…">text</a> (what the Animator's button layers and sliderToScene produce).
      for (const m of String(props.html ?? '').matchAll(/<a\s[^>]*?href="([^"]*)"[^>]*>([\s\S]*?)<\/a>/gi)) {
        const href = m[1].replace(/&amp;/g, '&');
        const text = m[2].replace(/<[^>]*>/g, '').replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>').trim();
        if (text && href && href !== '#' && isSafeUrl(href) && !/^data:/i.test(href)) slide.links.push({ href, text });
      }
    } else if (layer.kind === 'text') {
      const text = String(props.text ?? '').trim();
      if (text) slide.texts.push({ text, size: props.fontSize ?? 0 });
    } else {
      const src = assetSrc(props);
      if (src && isSafeUrl(src) && !/^data:/i.test(src)) slide.images.push({ src, alt: props.alt ?? '' });
    }
  }
  for (const s of slides) s.texts.sort((a, b) => b.size - a.size);
  return slides;
}

/**
 * The server-rendered / no-JS markup of a slider: an ordered list, one item per slide, heading + paragraphs + images.
 * The player removes it once it is ready and puts it back if it cannot start.
 */
export function fallbackHtml(scene, { label = scene.name, lang = '' } = {}) {
  const items = slideSummaries(scene).map((s, i) => {
    const [head, ...rest] = s.texts;
    const body = [
      head ? `<h3>${esc(head.text)}</h3>` : '',
      ...rest.map((t) => `<p>${esc(t.text)}</p>`),
      ...s.links.map((l) => `<p><a href="${esc(l.href)}">${esc(l.text)}</a></p>`),
      ...s.images.map((im) => `<img src="${esc(im.src)}" alt="${esc(im.alt)}" loading="${i === 0 ? 'eager' : 'lazy'}" decoding="async">`),
    ].join('');
    return `<li>${body}</li>`;
  });
  return `<ol class="mud-anim-fallback" aria-label="${esc(label)}"${lang ? ` lang="${esc(lang)}"` : ''}>${items.join('')}</ol>`;
}
