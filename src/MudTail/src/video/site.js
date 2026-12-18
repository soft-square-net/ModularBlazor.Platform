// MudTail Video, site edition (mudtail.video.site.js): for server-rendered public pages that do not load MudTail, such
// as Module.Site's post pages. It turns every [data-mud~="video"] into the player, ads included:
//   <div data-mud="video" data-src="…" data-title="…">
//     <video src="…" controls data-mud-fallback></video>                 shown until the player is there (and without JS)
//     <script type="application/json">{"adPlan": { … }}</script>          optional options, over the data attributes
//   </div>
//   <script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.video.site.js"></script>
// Its styles go in through a constructed stylesheet, which a strict style-src CSP allows (no inline <style>).

import { createVideoPlayer } from './player.js';
import { VIDEO_PLAYER_CSS, VIDEO_TOKENS } from './styles.js';
import { VIDEO_PLAYER_AR } from './messages.ar.js';
import { playerOptions, removeFallback } from './options.js';

// The page has no MudTail theme, so the theme variables the tokens point at get values of their own.
const THEME = ':root{--mud-palette-primary:#1976d2;--mud-palette-warning:#ffb300;--mud-default-borderradius:8px}';

function addStyles(doc) {
  const tokens = Object.entries(VIDEO_TOKENS)
    .map(([name, value]) => `--mud-${name}:${typeof value === 'string' ? value : value.light};`).join('');
  // :where() has no specificity, so a page that sets these variables wins.
  const css = `${THEME.replace(':root', ':where(:root)')}:where(:root){${tokens}}${VIDEO_PLAYER_CSS}`;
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

function translator(lang) {
  const texts = lang?.toLowerCase().startsWith('ar') ? VIDEO_PLAYER_AR : {};
  return (key, params, fallback) => (texts[key] ?? fallback ?? key).replace(/\{(\w+)\}/g, (_, n) => params?.[n] ?? '');
}

function start() {
  if (window.mudVideoSite) return;
  const elements = [...document.querySelectorAll('[data-mud~="video"]')];
  if (!elements.length) return;
  window.mudVideoSite = true;
  addStyles(document);
  for (const el of elements) {
    try {
      const options = playerOptions(el);
      if (!options.src) continue;
      const t = translator(el.closest('[lang]')?.getAttribute('lang'));
      const emit = (name, payload) => el.dispatchEvent(new CustomEvent(`video:${name}`, { detail: payload, bubbles: true }));
      el.mudVideo = createVideoPlayer(el, options, emit, { t });
      removeFallback(el);
    } catch (e) {
      console.warn('[MudTail Video] the page keeps the browser’s own player', e);
    }
  }
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start, { once: true });
else start();
