// One live example of the MudTail Lite tutorial, in a document of its own (lite-frame.html?example=<id>, shown in an
// iframe by liveExample.js). It must never import 'mudtail', the full stylesheet or the demo's styles: everything the
// example looks like and does comes from the Lite files its own code imports.
import { initTheme, setLocale, updateTheme } from 'mudtail/lite';

const markup = import.meta.glob('./examples/js-*.html', { query: '?raw', import: 'default' });
const scripts = import.meta.glob('./examples/js-*.js');

// The frame shares the demo's localStorage. An example may read it (so it starts in the demo's theme), but what it
// saves stays in this frame: trying a colour here must not change the demo.
const saved = new Map();
const read = Storage.prototype.getItem;
Storage.prototype.getItem = function getItem(key) { return saved.has(key) ? saved.get(key) : read.call(this, key); };
Storage.prototype.setItem = function setItem(key, value) { saved.set(key, String(value)); };

async function start() {
  const id = new URLSearchParams(location.search).get('example');
  const html = markup[`./examples/${id}.html`];
  const script = scripts[`./examples/${id}.js`];
  if (!html || !script) throw new Error(`MudTail Lite tutorial: no example "${id}"`);
  initTheme();
  setLocale(window.parent.document.documentElement.lang || 'en');
  document.body.innerHTML = await html();
  await script();
}

// For the tutorial page: when the example is up, and the demo's theme switch.
window.liteFrame = { ready: start(), setTheme: updateTheme };
