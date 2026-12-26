// The 'json-diagram' plugin without its stylesheet (plugin.js adds it), so a page that links the stylesheet itself and
// the tests can import it. It takes nothing from MudTail's modules: texts and icons come from the plugin context, so the
// same code works bundled or through loadPlugin.

import { createJsonViewer } from './viewer.js';
import { JSON_AR } from './messages.js';

export const JSON_DIAGRAM_VERSION = '0.1.0';

export const jsonDiagram = {
  name: 'json-diagram',
  version: JSON_DIAGRAM_VERSION,
  description: 'Shows JSON as an interactive tree and diagram: collapse, search, copy a path or a subtree. Arabic and right-to-left ready.',
  requires: { mudtail: '^0.1.0' },
  // Colours a theme may change (light and dark); sizes are plain values.
  tokens: {
    'json-string': { light: '#2e7d32', dark: '#81c784', tailwind: false },
    'json-number': { light: '#b45309', dark: '#ffb74d', tailwind: false },
    'json-boolean': { light: '#7b1fa2', dark: '#ce93d8', tailwind: false },
    'json-null': { light: '#546e7a', dark: '#90a4ae', tailwind: false },
    'json-row-height': { value: '1.75rem', tailwind: false },
  },
  messages: { ar: JSON_AR },
  components: { 'json-diagram': createJsonViewer },
  setup: (ctx) => ({
    version: JSON_DIAGRAM_VERSION,
    create: (host, options = {}, onEvent = null) => ctx.handle(createJsonViewer(host, options ?? {}, ctx.emitter(onEvent), ctx)),
  }),
};
