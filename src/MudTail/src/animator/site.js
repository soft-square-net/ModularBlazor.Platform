// MudTail page slider, site edition (mudtail.slider.site.js): for server-rendered public pages that do not load MudTail,
// such as Module.Site's home and section pages. It turns every [data-mud="page-slider"] (the list a Widgets slider emits)
// into the animated slider; without it, or without JS, the page keeps the plain list.
//   <section data-mud="page-slider" data-hold="6" data-direction="auto"><ol class="mud-anim-fallback">…</ol></section>
//   <script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.slider.site.js"></script>
// GSAP core is bundled; its plugins load as chunks beside this file, only the ones the slider needs (Observer, Flip).
// Its styles go in through a constructed stylesheet, which a strict style-src CSP allows (no inline <style>).

import gsap from 'gsap';
import { ANIMATOR_PLAYER_CSS } from './styles.js';
import { ANIMATOR_AR } from './messages.ar.js';
import { ANIMATOR_ICONS } from './studio/icons.js';
import { depsFor, playerComponentFactory, pageSliderBehaviorFactory } from './plugin-core.js';
import { lazyPlugins, ensurePlugins } from './gsap-plugins-lazy.js';

// The page has no MudTail theme: the variables the player CSS uses get values of their own (a page that sets them wins).
const THEME = ':where(:root){--mud-palette-primary:#1976d2;--mud-palette-primary-rgb:25 118 210;--mud-palette-primary-contrast:#fff;'
  + '--mud-palette-surface:#fff;--mud-palette-background:#fff;--mud-palette-text-primary:#212121;--mud-palette-text-secondary:#616161;'
  + '--mud-palette-lines-default:#e0e0e0;--mud-palette-lines-inputs:#bdbdbd;--mud-palette-error:#d32f2f;--mud-palette-warning:#ffb300;}';

function addStyles(doc) {
  const css = THEME + ANIMATOR_PLAYER_CSS;
  try {
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(css);
    doc.adoptedStyleSheets = [...doc.adoptedStyleSheets, sheet];
  } catch {
    const style = doc.createElement('style');
    style.textContent = css;
    doc.head.appendChild(style);
  }
}

const getIconSvg = (name, size = 18) => ANIMATOR_ICONS[name]
  ? `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${ANIMATOR_ICONS[name]}</svg>`
  : null;

function translator(lang) {
  const texts = lang?.toLowerCase().startsWith('ar') ? ANIMATOR_AR : {};
  return (key, params, fallback) => (texts[key] ?? fallback ?? key).replace(/\{(\w+)\}/g, (_, n) => params?.[n] ?? '');
}

function start() {
  if (window.mudSliderSite) return;
  const elements = [...document.querySelectorAll('[data-mud~="page-slider"]')];
  if (!elements.length) return;
  window.mudSliderSite = true;
  addStyles(document);
  const plugins = lazyPlugins(gsap);
  const ctxFor = (el) => ({ gsap, t: translator(el.closest('[lang]')?.getAttribute('lang') ?? document.documentElement.lang), mudtail: { getIconSvg, hasIcon: (n) => !!ANIMATOR_ICONS[n] } });
  const component = playerComponentFactory((ctx) => depsFor(ctx, plugins, (names) => ensurePlugins(gsap, names)));
  const behavior = pageSliderBehaviorFactory(component);
  for (const el of elements) {
    try { behavior(el, ctxFor(el)); } catch (e) { console.warn('[MudTail slider] the page keeps the plain list', e); }
  }
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start, { once: true });
else start();
