---
title: JSON Diagram Viewer
description: "Show JSON as a searchable tree and as an interactive diagram with Bezier edges, zoom, pan and a minimap; export to SVG or PNG. A MudTail plugin."
sidebar:
  order: 24
---

The `json-diagram` plugin (`src/MudTail/src/json-diagram/`) takes JSON, as text or as a value, and shows it two ways:
a collapsible **tree** and a **diagram** of cards joined by curved edges. Both share the selection and the search.
Search folds Arabic spelling (marks, tatweel, alef forms, Arabic-Indic digits). Labels are English and Arabic and the
whole viewer works right to left. It has no runtime dependencies and does not import Monaco.

:::note
The plugin is JavaScript only. There is no Blazor component for it yet.
:::

## JavaScript

```js
import { use, createComponent } from 'mudtail';
import jsonDiagram from 'mudtail/json-diagram';   // or loadPlugin('./mudtail.json-diagram.js')

use(jsonDiagram);
const viewer = createComponent('json-diagram', host, { text: '{"name":"أحمد","tags":[1,2]}', view: 'graph' },
  (name, payload) => console.log(name, payload));

viewer.search('احمد');          // finds "أحمد"
viewer.select('$.tags[1]');
await viewer.saveAs('png');     // downloads diagram.png
```

| Option | Meaning |
| --- | --- |
| `text`, `data` | The document as JSON text or as a value |
| `view` | `'tree'` (default) or `'graph'` |
| `expandDepth` | Levels open at first (2) |
| `maxBytes`, `maxDepth`, `maxNodes` | Limits: 5 MB, 200 levels, 200 000 nodes |
| `maxRows`, `maxGraphNodes` | Members a diagram card lists before "N more" (40), and the card limit (20 000) |
| `repair` | `true`: invalid text is retried with the usual mistakes fixed (see below) |
| `fileName`, `direction`, `height`, `label` | Name of saved pictures, `'rtl'`/`'ltr'`, size, accessible name |

- **Methods:** `setData`, `setView`, `getView`, `fit`, `zoom(factor)`, `expandAll`, `collapseAll`, `expandToDepth`,
  `expandTo(path)`, `select(path)`, `search(text)`, `nextMatch`, `previousMatch`, `getPath`, `copyPath`, `copySubtree`,
  `getSubtree(path)`, `getStats`, `locate(path)`, `getText`, `exportSvg()`, `exportPng(scale)`, `saveAs('svg' | 'png')`,
  `dispose`.
- **Events:** `ready`, `select`, `toggle`, `search`, `view`, `copy`, `export`, `repair`, `error`, `limit`.
- Paths are JSONPath style (`$.items[3].name`) and always read left to right, also beside Arabic text.
- Large documents: the tree draws only the rows on screen; the diagram draws only the cards in view and stops at the
  card limit with a message (`limit` event) so you can use the tree or search.
- Invalid or too large JSON raises `error` or `limit`, shows a message, and **keeps the last good document**.

## Export

`exportSvg()` returns a stand-alone SVG of every open card (not only the ones in view). Colours follow the current
theme, text stays selectable, and right-to-left mirrors it. `exportPng(scale)` returns a Blob; a picture larger than
16 384 pixels on a side or 100 million pixels is refused with a message and a `limit` event (`limit: 'export'`).
Fonts are not embedded, so a PNG may use a system font.

## Beside an editor

`locate(path)` gives the range of a node in the original text, so a host can select it in its editor:

```js
const range = viewer.locate('$.tags[1]');   // { start, end, line, column, endLine, endColumn } or null
```

It returns `null` when the data was passed as a value, not text. The demo (`demo/json-diagram.html`) is the split view:
a `MudMonaco` editor feeds the viewer after a short pause, and selecting a node selects its text.

`repairJson(text)` (also exported) fixes comments, trailing commas, single or curly quotes, bare keys, `True`/`None`/
`undefined`, `+1` and `.5`, a BOM, a key with no value, and a missing closing bracket. It only rewrites text; the
result is parsed as usual. It cannot guess a missing comma or a wrong value, so check what it made.

## Limits

- Parsing runs on the main thread.
- A change of text rebuilds the view (collapse state and zoom reset).
- Search highlights the row, not the letters. Parser error reasons are in English.
- Touch pinch is written but has not been tried on a real touch screen. Screen readers, Firefox and Safari are not
  checked. The diagram is one image for assistive technology; the tree is its text outline.
