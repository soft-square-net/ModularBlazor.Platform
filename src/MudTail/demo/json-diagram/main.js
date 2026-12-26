// MudTail JSON Diagram Viewer demo: paste, load a file, pick a sample (small, Arabic, edge cases, 50 000 nodes).
import '../i18n/index.js'; // first: sets the language (and direction) before anything renders
import '../../src/styles/mudtail.scss';
import '../styles/demo.css';
import { initTheme, use, createComponent } from 'mudtail';
import jsonDiagram from 'mudtail/json-diagram';
import { languageButton } from '../i18n/index.js';
import { SAMPLES, bigSample } from './sample.js';

initTheme();
use(jsonDiagram);

const root = document.getElementById('root');
root.innerHTML = `
  <header class="flex items-center gap-3 px-4 py-3 border-b" style="border-color:var(--mud-palette-lines-default);background:var(--mud-palette-surface)">
    <strong class="text-lg" data-i18n>MudTail JSON Diagram Viewer</strong>
    <span class="flex-1"></span>
    <span data-lang></span>
  </header>
  <main class="mx-auto p-4" style="max-width:1200px">
    <div class="flex flex-wrap items-center gap-2 mb-3" data-samples></div>
    <textarea data-text rows="6" spellcheck="false" dir="auto" class="w-full font-mono text-sm p-2" style="border:1px solid var(--mud-palette-lines-inputs);border-radius:var(--mud-default-borderradius);background:var(--mud-palette-surface);color:var(--mud-palette-text-primary)" aria-label="JSON text"></textarea>
    <div class="flex gap-2 my-2"><button type="button" data-apply class="mud-btn" data-i18n>Show</button><label class="mud-btn" style="cursor:pointer"><span data-i18n>Open file</span><input type="file" accept=".json,application/json" data-file hidden></label></div>
    <div data-host data-no-i18n></div>
    <ol data-log class="text-xs font-mono" style="max-height:120px;overflow:auto;color:var(--mud-palette-text-secondary)"></ol>
  </main>`;
root.querySelector('[data-lang]').append(languageButton('mud-btn'));

const log = root.querySelector('[data-log]');
const write = (name, payload) => {
  const li = document.createElement('li');
  li.textContent = `${new Date().toLocaleTimeString()}  ${name}  ${JSON.stringify(payload)}`;
  log.prepend(li);
  while (log.children.length > 30) log.lastChild.remove();
};

const viewer = createComponent('json-diagram', root.querySelector('[data-host]'), {}, write);
const textarea = root.querySelector('[data-text]');
const show = (text) => viewer.setData(text);

const bar = root.querySelector('[data-samples]');
const addSample = (label, build) => {
  const b = document.createElement('button');
  b.type = 'button';
  b.className = 'mud-btn';
  b.textContent = label;
  b.dataset.noI18n = '';
  b.addEventListener('click', () => {
    const text = build();
    textarea.value = text.length > 200_000 ? '' : text;
    show(text);
  });
  bar.append(b);
  return b;
};
for (const [key, sample] of Object.entries(SAMPLES)) {
  addSample(sample.label, () => sample.text ?? JSON.stringify(sample.data, null, 2)).dataset.sample = key;
}
addSample('50 000 nodes', () => JSON.stringify(bigSample())).dataset.sample = 'big';

root.querySelector('[data-apply]').addEventListener('click', () => show(textarea.value));
root.querySelector('[data-file]').addEventListener('change', async (e) => {
  const file = e.target.files?.[0];
  if (!file) return;
  const text = await file.text();
  textarea.value = text.length > 200_000 ? '' : text;
  show(text);
});

bar.querySelector('[data-sample="fruits"]').click();
