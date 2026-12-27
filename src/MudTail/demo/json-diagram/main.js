// MudTail JSON Diagram Viewer demo: paste, load a file, pick a sample (small, Arabic, edge cases, 50 000 nodes).
import '../i18n/index.js'; // first: sets the language (and direction) before anything renders
import '../../src/styles/mudtail.scss';
import '../styles/demo.css';
import './split.css';
import { initTheme, use, createComponent, MudMonaco } from 'mudtail';
import jsonDiagram, { repairJson } from 'mudtail/json-diagram';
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
    <div class="flex flex-wrap items-center gap-2 mb-2">
      <button type="button" data-format class="mud-btn" data-i18n>Format</button>
      <button type="button" data-repair class="mud-btn" data-i18n>Repair</button>
      <label class="mud-btn" style="cursor:pointer"><span data-i18n>Open file</span><input type="file" accept=".json,application/json" data-file hidden></label>
      <span data-problem class="text-sm" role="status" data-no-i18n></span>
    </div>
    <div class="json-split">
      <div data-editor class="json-split__editor" dir="ltr" lang="en" data-no-i18n></div>
      <div data-host class="json-split__viewer" data-no-i18n></div>
    </div>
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

const viewer = createComponent('json-diagram', root.querySelector('[data-host]'), { fileName: 'json-diagram' }, (name, payload) => {
  write(name, payload);
  if (name === 'error' && payload.line) problem.textContent = `${payload.reason} (${payload.line}:${payload.column})`;
  else if (name === 'ready') problem.textContent = '';
  else if (name === 'select') jumpToSource(payload.path);
});
const problem = root.querySelector('[data-problem]');

// The editor is Monaco (a plain text box when Monaco cannot load). It feeds the viewer after a short pause; a mistake
// keeps the last good diagram and shows the line and column. The diagram feeds back: selecting a node selects its text.
const BIG = 200_000; // above this the demo leaves the editor empty (the 50 000-node sample is 2 MB of text)
let editorText = '';
const editor = new MudMonaco({
  value: '',
  language: 'json',
  languages: false,
  ariaLabel: 'JSON text',
  minimap: false,
  debounce: 250,
  onChange: (text) => { editorText = text; viewer.setData(text); },
});
root.querySelector('[data-editor]').append(editor.el);
editor.ready.then((monaco) => write('editor', { monaco }));

function jumpToSource(path) {
  const range = viewer.locate(path);
  if (!range || viewer.getText() !== editor.getValue()) return;
  const ed = editor.editor;
  if (ed) {
    const model = ed.getModel();
    const from = model.getPositionAt(range.start);
    const to = model.getPositionAt(range.end);
    const selection = { startLineNumber: from.lineNumber, startColumn: from.column, endLineNumber: to.lineNumber, endColumn: to.column };
    ed.setSelection(selection);
    ed.revealRangeInCenterIfOutsideViewport(selection);
  } else if (editor.textarea) editor.textarea.setSelectionRange(range.start, range.end);
}

const show = (text) => {
  editorText = text;
  editor.setValue(text.length > BIG ? '' : text);
  problem.textContent = text.length > BIG ? 'The text is too large to show in the editor.' : '';
  viewer.setData(text);
};
const bar = root.querySelector('[data-samples]');
const addSample = (label, build) => {
  const b = document.createElement('button');
  b.type = 'button';
  b.className = 'mud-btn';
  b.textContent = label;
  b.dataset.noI18n = '';
  b.addEventListener('click', () => {
    show(build());
  });
  bar.append(b);
  return b;
};
for (const [key, sample] of Object.entries(SAMPLES)) {
  addSample(sample.label, () => sample.text ?? JSON.stringify(sample.data, null, 2)).dataset.sample = key;
}
addSample('50 000 nodes', () => JSON.stringify(bigSample())).dataset.sample = 'big';

root.querySelector('[data-format]').addEventListener('click', () => {
  const text = viewer.getSubtree('$');
  if (text !== null) { editor.setValue(text); editorText = text; viewer.setData(text); } // the viewer's own text: big numbers keep their digits
});
root.querySelector('[data-repair]').addEventListener('click', () => {
  const fixed = repairJson(editor.getValue());
  if (!fixed.changed) { problem.textContent = 'Nothing to repair.'; return; }
  editor.setValue(fixed.text);
  editorText = fixed.text;
  problem.textContent = viewer.setData(fixed.text) ? `Repaired: ${fixed.fixes.join(', ')}` : 'The text could not be repaired.';
});
root.querySelector('[data-file]').addEventListener('change', async (e) => {
  const file = e.target.files?.[0];
  if (file) show(await file.text());
});

bar.querySelector('[data-sample="fruits"]').click();
