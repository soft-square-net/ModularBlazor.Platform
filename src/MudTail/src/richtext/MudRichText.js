// MudRichText: the editor (editor.js) bound to MudTail's own texts and icons. The MudTail plugin (plugin.js) binds the
// same editor to the host's, through its plugin context. Usage and options: see editor.js.

import { t } from '../core/i18n.js';
import { registerIcons, getIconSvg } from '../core/icons.js';
import { RichTextEditor } from './editor.js';
import { RICHTEXT_ICONS } from './icons.js';

export { parseHtml } from './editor.js';

const named = (key) => `rt${key}`;
registerIcons(Object.fromEntries(Object.entries(RICHTEXT_ICONS).map(([key, icon]) => [named(key), icon])));

const deps = { t, icon: (key, size) => getIconSvg(named(key), size) };

export class MudRichText extends RichTextEditor {
  constructor(options = {}) {
    super(options, deps);
  }
}
