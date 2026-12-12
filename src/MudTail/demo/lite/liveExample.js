// Live examples for the MudTail Lite tutorial. The demo itself runs on the full MudTail, so an example placed straight
// in the page would be styled by it and prove nothing. Each one is therefore an iframe that loads only Lite:
//   - css-*.html   the markup and the named Lite stylesheets, in a sandbox where scripts cannot run at all
//   - js-*.html + js-*.js   lite-frame.html, which runs the example's own file: the code shown is the code executed
import { localizeTree } from '../i18n/index.js';

const html = import.meta.glob('./examples/*.html', { query: '?raw', import: 'default', eager: true });
const js = import.meta.glob('./examples/*.js', { query: '?raw', import: 'default', eager: true });
// The stylesheets as text, for the script-free examples.
const CSS = {
  'mudtail/mudtail.lite.css': () => import('mudtail/mudtail.lite.css?inline'),
  'mudtail/lite/plugins/appbar.css': () => import('mudtail/lite/plugins/appbar.css?inline'),
};

const indent = (text) => text.trim().split('\n').map((l) => (l ? `  ${l}` : l)).join('\n');

/** The names in an example's import statements: what its frame loads. */
const importsOf = (code) => [...code.matchAll(/^import (?:[^'"]*? from )?'([^']+)'/gm)].map((m) => m[1]);

/** Keeps a frame as tall as its content, in the demo's theme, and (in Arabic) translated like the rest of the demo. */
function connect(frame, { minHeight, applyTheme }) {
  const { body } = frame.contentDocument;
  const fit = () => { frame.style.blockSize = `${Math.max(minHeight, Math.ceil(body.getBoundingClientRect().height))}px`; };
  const size = new ResizeObserver(fit);
  size.observe(body);
  localizeTree(body);
  const texts = new MutationObserver((changes) => changes.forEach((c) => c.addedNodes.forEach(localizeTree)));
  texts.observe(body, { childList: true, subtree: true });
  window.addEventListener('mud-theme-changed', applyTheme);
  return () => { size.disconnect(); texts.disconnect(); window.removeEventListener('mud-theme-changed', applyTheme); };
}

function shell(el, title, files) {
  el.classList.add('cp-preview--frame');
  const list = document.createElement('p');
  list.className = 'cp-frame__files';
  list.innerHTML = `<span>Loaded here:</span> ${files.map((f) => `<code>${f}</code>`).join(' ')}`;
  const frame = document.createElement('iframe');
  frame.className = 'cp-frame';
  frame.title = title;
  el.append(list, frame);
  return frame;
}

/** An example that is only markup and Lite stylesheets. */
export function cssExample({ id, title, styles = ['mudtail/mudtail.lite.css'], minHeight = 0, ...rest }) {
  const markup = html[`./examples/${id}.html`];
  return {
    title,
    language: 'HTML / Razor',
    code: markup,
    ...rest,
    mount(el) {
      const frame = shell(el, title, styles);
      frame.setAttribute('sandbox', 'allow-same-origin'); // no allow-scripts: the stylesheet does all of it
      let stop = null;
      let gone = false;
      const applyTheme = () => {
        const from = document.documentElement;
        const to = frame.contentDocument.documentElement;
        to.style.cssText = from.style.cssText; // the palette and radius chosen in the Theme Studio
        to.toggleAttribute('data-theme', false);
        if (from.dataset.theme) to.dataset.theme = from.dataset.theme;
      };
      frame.addEventListener('load', () => {
        if (gone || !frame.contentDocument?.querySelector('style')) return; // the first about:blank
        stop?.();
        applyTheme();
        stop = connect(frame, { minHeight, applyTheme });
      });
      Promise.all(styles.map((name) => CSS[name]())).then((sheets) => {
        if (gone) return;
        const { lang, dir } = document.documentElement;
        frame.srcdoc = `<!doctype html><html lang="${lang}" dir="${dir || 'ltr'}"><head><meta charset="utf-8"><style>${sheets.map((s) => s.default).join('\n')}</style></head><body style="padding:24px">${markup}</body></html>`;
      });
      return () => { gone = true; stop?.(); };
    },
  };
}

/** An example with JavaScript: the files in examples/ are run by lite-frame.html and shown as one page. */
export function jsExample({ id, title, minHeight = 0, ...rest }) {
  const script = js[`./examples/${id}.js`];
  return {
    title,
    language: 'HTML + JavaScript',
    code: `${html[`./examples/${id}.html`].trim()}\n\n<script type="module">\n${indent(script)}\n</script>`,
    ...rest,
    mount(el) {
      const frame = shell(el, title, importsOf(script));
      let stop = null;
      let gone = false;
      frame.addEventListener('load', async () => {
        const live = frame.contentWindow?.liteFrame;
        if (!live) return;
        await live.ready;
        if (gone) return;
        stop = connect(frame, { minHeight, applyTheme: (e) => live.setTheme(e.detail) });
      });
      frame.src = `./lite-frame.html?example=${id}`;
      return () => { gone = true; stop?.(); };
    },
  };
}
