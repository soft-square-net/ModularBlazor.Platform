// The 'richtext' plugin without its stylesheet (plugin.js adds it), so tests can import it in Node. It takes nothing
// from MudTail's modules: texts and icons come from the plugin context, so it works bundled or through loadPlugin, and
// follows the host's locale.

import { RichTextEditor, parseHtml } from './editor.js';
import { schema, imageSchema } from './schema.js';
import { toHtml, normalizeHref, isSafeHref, normalizeSrc, isSafeSrc, LEVEL_TAGS } from './html.js';
import { RICHTEXT_ICONS } from './icons.js';

export const RICHTEXT_VERSION = '1.0.0';

const iconName = (key) => `richtext-${key}`;
const ICONS = Object.fromEntries(Object.entries(RICHTEXT_ICONS).map(([key, icon]) => [iconName(key), icon]));

const depsFor = (ctx) => ({ t: ctx.t, icon: (key, size) => ctx.mudtail.getIconSvg(iconName(key), size) });

/** HTML as the editor would write it: only the tags of its set, safe addresses, no other attributes. Needs a DOM. */
export function sanitizeHtml(html, { images = false } = {}) {
  return toHtml(parseHtml(html, images ? imageSchema : schema).toJSON());
}

/** An editor in `host` (appended to it). emit(name, payload) gets 'change', 'ready', 'pickimage' and 'pickkeyword'. */
export function createEditorIn(host, options, emit, ctx) {
  const editor = new RichTextEditor({
    ...options,
    onChange: (html) => emit('change', html),
    // options.imagePicker: the host opens its media library on 'pickimage' and answers with completePick().
    onPickImage: options.images && options.imagePicker ? (request) => emit('pickimage', request) : undefined,
    // options.keywordPicker: the keyword link button. The host shows its keyword search on 'pickkeyword' ({ requestId, text })
    // and answers with completePick(requestId, { url, text }).
    onPickKeyword: options.keywordPicker ? (request) => emit('pickkeyword', request) : undefined,
  }, depsFor(ctx));
  host?.appendChild(editor.getElement());
  const handle = {
    getElement: () => editor.getElement(),
    getValue: () => editor.getValue(),
    setValue: (html) => editor.setValue(html ?? ''),
    setLevel: (level) => editor.setLevel(level),
    setReadOnly: (readOnly) => editor.setReadOnly(!!readOnly),
    insertImage: (url, alt) => editor.insertImage(url, alt),
    completePick: (requestId, picked) => editor.completePick(requestId, picked),
    flush: () => editor.flush(),
    focus: () => editor.focus(),
    dispose: () => editor.dispose(),
  };
  emit('ready', true);
  return handle;
}

export function richTextComponent(host, options, emit, ctx) {
  return createEditorIn(host, options ?? {}, emit, ctx);
}

/**
 * data-mud="richtext": <div data-mud="richtext" data-level="full" data-images="true"><textarea name="body">…</textarea></div>.
 * With a textarea inside, the editor takes its value and writes changes back to it (a plain form posts them; without
 * JavaScript the textarea stays). Without one, the element's own HTML is the value. Events: "richtext:change" (detail:
 * the HTML), "richtext:ready", "richtext:pickimage", "richtext:pickkeyword". The element gets the handle as el.mudRichText.
 */
export function richTextBehavior(el, ctx) {
  const d = el.dataset;
  const area = el.querySelector(':scope > textarea');
  const original = area ? null : el.innerHTML;
  const options = {
    value: area ? area.value : original.trim(),
    level: d.level ?? 'full',
    placeholder: d.placeholder ?? area?.placeholder ?? '',
    ariaLabel: d.ariaLabel ?? area?.labels?.[0]?.textContent.trim() ?? area?.getAttribute('aria-label') ?? undefined,
    dir: d.dir ?? 'auto',
    minHeight: d.minHeight,
    maxHeight: d.maxHeight,
    readOnly: d.readonly === 'true' || !!area?.readOnly || !!area?.disabled,
    images: d.images === 'true',
    imagePicker: d.imagePicker === 'true',
    keywordPicker: d.keywordPicker === 'true',
  };
  if (!area) el.replaceChildren();
  const emit = (name, payload) => {
    if (name === 'change' && area) {
      area.value = payload;
      area.dispatchEvent(new Event('input', { bubbles: true }));
    }
    el.dispatchEvent(new CustomEvent(`richtext:${name}`, { detail: payload, bubbles: true }));
  };
  const handle = createEditorIn(el, options, emit, ctx);
  if (area) area.hidden = true;
  // A submit may come before the editor's debounce ends.
  const form = area?.form;
  const beforeSubmit = () => handle.flush();
  form?.addEventListener('submit', beforeSubmit, true);
  el.mudRichText = handle;
  const dispose = handle.dispose;
  handle.dispose = () => {
    form?.removeEventListener('submit', beforeSubmit, true);
    delete el.mudRichText;
    dispose();
    if (area) area.hidden = false;
    else el.innerHTML = original;
  };
  return handle;
}

export const definition = {
  name: 'richtext',
  version: RICHTEXT_VERSION,
  description: 'WYSIWYG rich text editor (ProseMirror): formatting, headings, lists, links, an optional image slot, right to left, clean HTML.',
  requires: { mudtail: '^0.1.0' },
  icons: ICONS,
  components: { 'rich-text': richTextComponent },
  behaviors: { richtext: richTextBehavior },
  setup: (ctx) => ({
    version: RICHTEXT_VERSION,
    levels: LEVEL_TAGS,
    create: (host, options = {}, onEvent = null) => ctx.handle(createEditorIn(host, options, ctx.emitter(onEvent), ctx)),
    sanitize: sanitizeHtml,
    normalizeHref,
    isSafeHref,
    normalizeSrc,
    isSafeSrc,
  }),
};
