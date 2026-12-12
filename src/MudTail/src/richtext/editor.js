// The rich text editor behind MudRichText (MudRichText.js) and the 'richtext' plugin (plugin.js): the platform's one rich
// text editor, on ProseMirror (MIT). It takes its texts and icons from whoever binds it. It edits the sanitized HTML that rich text
// values are stored as, limited to Content's tag set (html.js), in two levels:
//   basic: bold, italic, underline (Ctrl+U) and line breaks; headings, lists, quotes and links already in the value stay
//          as they are (a change that would alter them is refused, as the server would refuse it)
//   full:  also links, headings h2-h4, bulleted and numbered lists, quotes
//   none:  read only
// options.images adds an image slot (full level only): <img src alt> with a safe address. It is off by default, because
// Content's tag set has no images and its server sanitizer drops them.
// The server's sanitizer stays the security boundary: this only keeps the editor from offering or writing more.
//
//   const editor = new MudRichText({ value, level: 'full', ariaLabel: 'Body', onChange: (html) => … });
//   host.appendChild(editor.getElement());
//
// Keyboard: Ctrl+B / I / U, Ctrl+K (link), Ctrl+Alt+2/3/4 (headings), Ctrl+Alt+0 (paragraph), Ctrl+Shift+8 / 7
// (lists), Ctrl+] / Ctrl+[ (indent / outdent a list item), Shift+Enter (line break), Ctrl+Z / Ctrl+Y; Alt+F10 moves to
// the toolbar, where the arrow keys move between buttons (mirrored right to left) and Escape goes back to the text.

import { EditorState, Plugin, TextSelection } from 'prosemirror-state';
import { EditorView } from 'prosemirror-view';
import { DOMParser as ProseParser, Fragment, Slice } from 'prosemirror-model';
import { baseKeymap, toggleMark, setBlockType, wrapIn, lift } from 'prosemirror-commands';
import { keymap } from 'prosemirror-keymap';
import { history, undo, redo } from 'prosemirror-history';
import { wrapInList, splitListItem, liftListItem, sinkListItem } from 'prosemirror-schema-list';
import { schema, imageSchema } from './schema.js';
import { toHtml, formatting, sameFormatting, normalizeLevel, normalizeHref, normalizeSrc } from './html.js';

let uid = 0;

// ───────────── state helpers ─────────────

function markActive(state, type) {
  const { from, $from, to, empty } = state.selection;
  if (empty) return !!type.isInSet(state.storedMarks || $from.marks());
  return state.doc.rangeHasMark(from, to, type);
}

function ancestor(state, type) {
  const { $from } = state.selection;
  for (let d = $from.depth; d > 0; d--) if ($from.node(d).type === type) return $from.node(d);
  return null;
}

/** The innermost list the selection is in, or null. */
function innerList(state) {
  const { $from } = state.selection;
  const { bullet_list: bulletList, ordered_list: orderedList } = state.schema.nodes;
  for (let d = $from.depth; d > 0; d--) {
    const type = $from.node(d).type;
    if (type === bulletList || type === orderedList) return type;
  }
  return null;
}

const headingActive = (state, level) => state.selection.$from.parent.type === state.schema.nodes.heading && state.selection.$from.parent.attrs.level === level;

/** The link at the selection: { from, to, href }, or null. */
function linkAt(state) {
  const { from, to, empty, $from } = state.selection;
  const { link } = state.schema.marks;
  if (!empty) {
    let href = null;
    state.doc.nodesBetween(from, to, (node) => {
      const mark = link.isInSet(node.marks);
      if (mark && href === null) href = mark.attrs.href;
    });
    return href === null ? null : { from, to, href };
  }
  const parent = $from.parent;
  const start = $from.start();
  const at = $from.parentOffset;
  const runs = [];
  parent.forEach((node, offset) => {
    runs.push({ from: start + offset, to: start + offset + node.nodeSize, mark: link.isInSet(node.marks) });
  });
  const index = runs.findIndex((r) => r.mark && r.from - start <= at && at <= r.to - start);
  if (index < 0) return null;
  const href = runs[index].mark.attrs.href;
  let first = index;
  let last = index;
  while (first > 0 && runs[first - 1].mark?.attrs.href === href) first--;
  while (last < runs.length - 1 && runs[last + 1].mark?.attrs.href === href) last++;
  return { from: runs[first].from, to: runs[last].to, href };
}

// ───────────── commands ─────────────

const insertBreak = (state, dispatch) => {
  if (dispatch) dispatch(state.tr.replaceSelectionWith(state.schema.nodes.hard_break.create()).scrollIntoView());
  return true;
};

const toggleHeading = (level) => (state, dispatch) =>
  headingActive(state, level) ? setBlockType(state.schema.nodes.paragraph)(state, dispatch) : setBlockType(state.schema.nodes.heading, { level })(state, dispatch);

const toggleList = (type) => (state, dispatch) => {
  const listItem = state.schema.nodes.list_item;
  const current = innerList(state);
  if (current === type) return liftListItem(listItem)(state, dispatch);
  if (current) {
    // Another kind of list: change that list's kind in place.
    const { $from } = state.selection;
    for (let d = $from.depth; d > 0; d--) {
      if ($from.node(d).type === current) {
        if (dispatch) dispatch(state.tr.setNodeMarkup($from.before(d), type));
        return true;
      }
    }
  }
  return wrapInList(type)(state, dispatch);
};

const toggleQuote = (state, dispatch) => {
  const { blockquote } = state.schema.nodes;
  return ancestor(state, blockquote) ? lift(state, dispatch) : wrapIn(blockquote)(state, dispatch);
};

/** Pasted or dropped content at the basic level: its blocks as paragraphs, without links. */
function basicSlice(slice, { nodes: { paragraph }, marks: { link } }) {
  const paragraphs = [];
  const inline = (content) => {
    const nodes = [];
    content.forEach((node) => {
      if (node.type.name !== 'image') nodes.push(node.isText ? node.mark(link.removeFromSet(node.marks)) : node);
    });
    return Fragment.fromArray(nodes);
  };
  const walk = (fragment) => fragment.forEach((node) => {
    if (node.isTextblock) paragraphs.push(paragraph.create(null, inline(node.content)));
    else if (!node.isInline) walk(node.content);
  });
  walk(slice.content);
  if (paragraphs.length === 0) return slice;
  return new Slice(Fragment.fromArray(paragraphs), Math.min(slice.openStart, 1), Math.min(slice.openEnd, 1));
}

/** HTML into a document, through an inert document (nothing in it runs or loads), dropping what the schema has not. */
export function parseHtml(html, target = schema) {
  const doc = new window.DOMParser().parseFromString(`<!doctype html><body>${html ?? ''}</body>`, 'text/html');
  return ProseParser.fromSchema(target).parse(doc.body);
}

// ───────────── the editor ─────────────

export class RichTextEditor {
  /**
   * @param {object} options
   * @param {string} [options.value]       the HTML to edit
   * @param {'basic'|'full'|'none'} [options.level='full']  what the caller may change (E1b's rich text rights)
   * @param {boolean} [options.readOnly]
   * @param {string} [options.ariaLabel]   the text's accessible name
   * @param {string} [options.placeholder]
   * @param {'ltr'|'rtl'|'auto'} [options.dir='auto']
   * @param {string} [options.minHeight]   CSS length (default 8em)
   * @param {string} [options.maxHeight]   CSS length; longer text scrolls
   * @param {number} [options.debounce=300] ms of quiet before onChange
   * @param {(html: string) => void} [options.onChange]
   * @param {boolean} [options.images]     adds the image slot: <img src alt>, safe addresses only (full level)
   * @param {(request: {requestId: string}) => void} [options.onPickImage]  the host's media library; answer with
   *   completePick(requestId, { url, alt }). Without it, the editor asks for the address itself.
   * @param {{t: Function, icon: (key: string, size: number) => string}} deps  texts and toolbar icons
   */
  constructor(options = {}, deps) {
    this.options = { debounce: 300, dir: 'auto', ...options };
    this.t = deps.t;
    this.icon = deps.icon;
    this.schema = options.images ? imageSchema : schema;
    this.level = normalizeLevel(options.level ?? 'full');
    this.readOnly = !!options.readOnly || this.level === 'none';
    this.id = `mud-richtext-${++uid}`;
    this._timer = null;
    this._buttons = [];

    const el = document.createElement('div');
    el.className = 'mud-richtext';
    if (this.options.minHeight) el.style.setProperty('--mud-richtext-min-height', this.options.minHeight);
    if (this.options.maxHeight) el.style.setProperty('--mud-richtext-max-height', this.options.maxHeight);
    this.el = el;

    this.toolbar = document.createElement('div');
    this.toolbar.className = 'mud-richtext__toolbar';
    this.toolbar.setAttribute('role', 'toolbar');
    this.toolbar.setAttribute('aria-label', this.t('richtext.toolbar', {}, 'Formatting'));
    this.toolbar.setAttribute('aria-controls', this.id);
    this.toolbar.addEventListener('keydown', (e) => this._toolbarKey(e));
    // A click on a button keeps the text's selection (the button does not take the focus from it).
    this.toolbar.addEventListener('mousedown', (e) => { if (e.target.closest('button')) e.preventDefault(); });
    el.appendChild(this.toolbar);

    this._buildLinkForm();
    this._buildImageForm();

    const body = document.createElement('div');
    body.className = 'mud-richtext__body';
    el.appendChild(body);

    this.status = document.createElement('div');
    this.status.className = 'mud-richtext__status';
    this.status.setAttribute('role', 'status');
    this.status.setAttribute('aria-live', 'polite');
    el.appendChild(this.status);

    this.view = new EditorView(body, {
      state: this._state(this._parse(this.options.value)),
      editable: () => !this.readOnly,
      dispatchTransaction: (tr) => this._dispatch(tr),
      handleDOMEvents: {
        blur: () => { this._flush(); return false; },
      },
    });
    this._kept = formatting(this.getValue());
    this._lastSent = this.getValue();
    this._buildToolbar();
    this._sync();
  }

  getElement() { return this.el; }

  /** The text as HTML, in the level's tag set ("" when empty). */
  getValue() { return toHtml(this.view.state.doc.toJSON()); }

  /** Replaces the text (from the host; no change event). */
  setValue(html) {
    if ((html ?? '') === this.getValue()) return;
    this.view.updateState(this._state(this._parse(html)));
    this._kept = formatting(this.getValue());
    this._lastSent = this.getValue();
    this._sync();
  }

  setLevel(level) {
    this.level = normalizeLevel(level);
    this.readOnly = !!this.options.readOnly || this.level === 'none';
    this.view.updateState(this._state(this.view.state.doc));
    this._kept = formatting(this.getValue());
    this._buildToolbar();
    this._sync();
  }

  setReadOnly(readOnly) {
    this.options.readOnly = !!readOnly;
    this.setLevel(this.level);
  }

  focus() { this.view.focus(); }

  /** Sends a pending change now (onChange), for hosts about to read or submit the value. */
  flush() { this._flush(); }

  /** Inserts an image at the selection. False when images are off, the level is below full or the address is unsafe. */
  insertImage(url, alt = '') {
    const src = normalizeSrc(url);
    if (!src || !this.options.images || this.readOnly || this.level !== 'full') return false;
    const image = this.view.state.schema.nodes.image.create({ src, alt: String(alt ?? '') });
    this._dispatch(this.view.state.tr.replaceSelectionWith(image, false).scrollIntoView());
    return true;
  }

  /** The host's answer to onPickImage: { url, alt }, or null when the user gave up. */
  completePick(requestId, media) {
    if (requestId !== this._pick) return false;
    this._pick = null;
    const done = !!media?.url && this.insertImage(media.url, media.alt);
    this.view.focus();
    return done;
  }

  dispose() {
    this._flush();
    clearTimeout(this._timer);
    this.view.destroy();
    this.el.remove();
  }

  // ───────────── internals ─────────────

  _parse(html) { return parseHtml(html ?? '', this.schema); }

  _state(doc) {
    const { strong, em, u } = this.schema.marks;
    const { paragraph, bullet_list: bulletList, ordered_list: orderedList, list_item: listItem } = this.schema.nodes;
    const full = this.level === 'full';
    const keys = {
      'Mod-z': undo, 'Mod-y': redo, 'Shift-Mod-z': redo,
      'Mod-b': toggleMark(strong), 'Mod-i': toggleMark(em), 'Mod-u': toggleMark(u),
      'Shift-Enter': insertBreak, 'Mod-Enter': insertBreak,
      'Alt-F10': () => { this._focusToolbar(); return true; },
    };
    if (full) {
      Object.assign(keys, {
        Enter: splitListItem(listItem),
        'Mod-[': liftListItem(listItem), 'Mod-]': sinkListItem(listItem),
        'Mod-k': () => { this._openLink(); return true; },
        'Mod-Alt-0': setBlockType(paragraph),
        'Mod-Alt-2': toggleHeading(2), 'Mod-Alt-3': toggleHeading(3), 'Mod-Alt-4': toggleHeading(4),
        'Shift-Mod-8': toggleList(bulletList), 'Shift-Mod-7': toggleList(orderedList),
      });
    }
    const self = this;
    return EditorState.create({
      doc,
      plugins: [
        history(),
        keymap(keys),
        keymap(baseKeymap),
        new Plugin({
          props: {
            attributes: (state) => ({
              id: self.id,
              class: `mud-richtext__content${state.doc.childCount === 1 && state.doc.firstChild.isTextblock && state.doc.firstChild.content.size === 0 ? ' is-empty' : ''}`,
              role: 'textbox',
              'aria-multiline': 'true',
              'aria-label': self.options.ariaLabel ?? self.t('richtext.label', {}, 'Rich text'),
              'aria-readonly': String(self.readOnly),
              'data-placeholder': self.options.placeholder ?? '',
              dir: self.options.dir ?? 'auto',
            }),
            // Basic: pasted or dropped formatting comes in as paragraphs with bold, italic and underline only.
            transformPasted: (slice) => (self.level === 'basic' ? basicSlice(slice, self.schema) : slice),
          },
          // Basic: a change that would alter the headings, lists, quotes or links of the value is refused, as the
          // server would refuse it (Content's RichTextHtml.Formatting).
          filterTransaction: (tr) => {
            if (self.level !== 'basic' || !tr.docChanged) return true;
            const ok = sameFormatting(formatting(toHtml(tr.doc.toJSON())), self._kept ?? []);
            if (!ok) self._say(this.t('richtext.refused', {}, 'Headings, lists, quotes and links stay as they are: changing them needs the full rich text right.'));
            return ok;
          },
        }),
      ],
    });
  }

  _dispatch(tr) {
    const state = this.view.state.apply(tr);
    this.view.updateState(state);
    this._sync();
    if (tr.docChanged) {
      clearTimeout(this._timer);
      this._timer = setTimeout(() => this._flush(), this.options.debounce);
    }
  }

  _flush() {
    clearTimeout(this._timer);
    this._timer = null;
    const html = this.getValue();
    if (html === this._lastSent) return;
    this._lastSent = html;
    this.options.onChange?.(html);
  }

  _say(text) {
    this.status.textContent = text;
    clearTimeout(this._sayTimer);
    this._sayTimer = setTimeout(() => { this.status.textContent = ''; }, 6000);
  }

  _buildToolbar() {
    this.toolbar.replaceChildren();
    this._buttons = [];
    this.el.dataset.level = this.level;
    this.el.classList.toggle('mud-richtext--readonly', this.readOnly);
    this.toolbar.hidden = this.readOnly;
    if (this.readOnly) return;
    const full = this.level === 'full';
    const { strong, em } = this.schema.marks;
    const { blockquote, bullet_list: bulletList, ordered_list: orderedList } = this.schema.nodes;
    const groups = [
      [
        { key: 'bold', icon: 'Bold', label: this.t('richtext.bold', {}, 'Bold (Ctrl+B)'), run: toggleMark(strong), active: (s) => markActive(s, strong) },
        { key: 'italic', icon: 'Italic', label: this.t('richtext.italic', {}, 'Italic (Ctrl+I)'), run: toggleMark(em), active: (s) => markActive(s, em) },
        full && { key: 'link', icon: 'Link', label: this.t('richtext.link', {}, 'Link (Ctrl+K)'), run: () => { this._openLink(); return true; }, active: (s) => !!linkAt(s) },
        full && this.options.images && { key: 'image', icon: 'Image', label: this.t('richtext.image', {}, 'Image'), run: () => { this._openImage(); return true; } },
      ],
      full && [
        { key: 'h2', icon: 'H2', label: this.t('richtext.h2', {}, 'Heading 2'), run: toggleHeading(2), active: (s) => headingActive(s, 2) },
        { key: 'h3', icon: 'H3', label: this.t('richtext.h3', {}, 'Heading 3'), run: toggleHeading(3), active: (s) => headingActive(s, 3) },
        { key: 'h4', icon: 'H4', label: this.t('richtext.h4', {}, 'Heading 4'), run: toggleHeading(4), active: (s) => headingActive(s, 4) },
      ],
      full && [
        { key: 'bullets', icon: 'Bullets', label: this.t('richtext.bullets', {}, 'Bulleted list'), run: toggleList(bulletList), active: (s) => innerList(s) === bulletList },
        { key: 'numbers', icon: 'Numbers', label: this.t('richtext.numbers', {}, 'Numbered list'), run: toggleList(orderedList), active: (s) => innerList(s) === orderedList },
        { key: 'quote', icon: 'Quote', label: this.t('richtext.quote', {}, 'Quote'), run: toggleQuote, active: (s) => !!ancestor(s, blockquote) },
      ],
      [
        { key: 'undo', icon: 'Undo', label: this.t('richtext.undo', {}, 'Undo (Ctrl+Z)'), run: undo },
        { key: 'redo', icon: 'Redo', label: this.t('richtext.redo', {}, 'Redo (Ctrl+Y)'), run: redo },
      ],
    ].filter(Boolean);

    for (const group of groups) {
      const wrap = document.createElement('div');
      wrap.className = 'mud-richtext__group';
      wrap.setAttribute('role', 'group');
      for (const spec of group.filter(Boolean)) {
        const b = document.createElement('button');
        b.type = 'button';
        b.className = 'mud-richtext__button';
        b.dataset.command = spec.key;
        b.title = spec.label;
        b.setAttribute('aria-label', spec.label);
        if (spec.active) b.setAttribute('aria-pressed', 'false');
        b.tabIndex = -1;
        b.innerHTML = this.icon(spec.icon, 16);
        b.addEventListener('click', () => {
          if (b.getAttribute('aria-disabled') === 'true') return;
          spec.run(this.view.state, (tr) => this._dispatch(tr), this.view);
          if (spec.key !== 'link' && spec.key !== 'image') this.view.focus();
        });
        wrap.appendChild(b);
        this._buttons.push({ b, spec });
      }
      this.toolbar.appendChild(wrap);
    }
    if (this._buttons.length) this._buttons[0].b.tabIndex = 0;
  }

  _sync() {
    const state = this.view.state;
    for (const { b, spec } of this._buttons) {
      if (spec.active) b.setAttribute('aria-pressed', String(!!spec.active(state)));
      const can = spec.key === 'link' || spec.key === 'image' ? true : !!spec.run(state, undefined, this.view);
      b.setAttribute('aria-disabled', String(!can));
    }
  }

  _focusToolbar() {
    const current = this._buttons.find(({ b }) => b.tabIndex === 0) ?? this._buttons[0];
    current?.b.focus();
  }

  _toolbarKey(e) {
    if (!e.target.closest?.('.mud-richtext__button')) return;
    const list = this._buttons.map(({ b }) => b);
    const at = list.indexOf(e.target);
    if (at < 0) return;
    const rtl = getComputedStyle(this.toolbar).direction === 'rtl';
    let next = null;
    if (e.key === 'ArrowRight') next = rtl ? at - 1 : at + 1;
    else if (e.key === 'ArrowLeft') next = rtl ? at + 1 : at - 1;
    else if (e.key === 'Home') next = 0;
    else if (e.key === 'End') next = list.length - 1;
    else if (e.key === 'Escape') { e.preventDefault(); this.view.focus(); return; }
    if (next === null) return;
    e.preventDefault();
    next = (next + list.length) % list.length;
    list.forEach((b, i) => { b.tabIndex = i === next ? 0 : -1; });
    list[next].focus();
  }

  _buildLinkForm() {
    const form = document.createElement('div');
    form.className = 'mud-richtext__linkform';
    form.hidden = true;
    form.setAttribute('role', 'group');
    form.setAttribute('aria-label', this.t('richtext.linkAddress', {}, 'Link address'));

    const input = document.createElement('input');
    input.type = 'url';
    input.dir = 'ltr';
    input.className = 'mud-richtext__linkinput';
    input.placeholder = 'https://';
    input.setAttribute('aria-label', this.t('richtext.linkAddress', {}, 'Link address'));
    input.addEventListener('keydown', (e) => {
      if (e.key === 'Enter') { e.preventDefault(); this._applyLink(); }
      else if (e.key === 'Escape') { e.preventDefault(); this._closeLink(); }
    });

    const button = (icon, label, onClick) => this._formButton(icon, label, onClick);
    this._linkRemove = button('Unlink', this.t('richtext.unlink', {}, 'Remove link'), () => this._removeLink());
    form.append(
      input,
      button('Apply', this.t('richtext.apply', {}, 'Apply'), () => this._applyLink()),
      this._linkRemove,
      button('Cancel', this.t('richtext.cancel', {}, 'Cancel'), () => this._closeLink()),
    );
    this.linkForm = form;
    this.linkInput = input;
    this.el.appendChild(form);
  }

  _formButton(icon, label, onClick) {
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'mud-richtext__button';
    b.title = label;
    b.setAttribute('aria-label', label);
    b.innerHTML = this.icon(icon, 16);
    b.addEventListener('click', onClick);
    return b;
  }

  // ───────────── images ─────────────

  _buildImageForm() {
    const form = document.createElement('div');
    form.className = 'mud-richtext__linkform';
    form.hidden = true;
    form.setAttribute('role', 'group');
    form.setAttribute('aria-label', this.t('richtext.image', {}, 'Image'));
    const field = (type, label, placeholder, dir) => {
      const input = document.createElement('input');
      input.type = type;
      input.dir = dir;
      input.className = 'mud-richtext__linkinput';
      input.placeholder = placeholder;
      input.setAttribute('aria-label', label);
      input.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') { e.preventDefault(); this._applyImage(); }
        else if (e.key === 'Escape') { e.preventDefault(); this._closeImage(); }
      });
      return input;
    };
    const altLabel = this.t('richtext.imageAlt', {}, 'Image description');
    this.imageInput = field('text', this.t('richtext.imageAddress', {}, 'Image address'), 'https://', 'ltr');
    this.imageAltInput = field('text', altLabel, altLabel, 'auto');
    form.append(
      this.imageInput,
      this.imageAltInput,
      this._formButton('Apply', this.t('richtext.apply', {}, 'Apply'), () => this._applyImage()),
      this._formButton('Cancel', this.t('richtext.cancel', {}, 'Cancel'), () => this._closeImage()),
    );
    this.imageForm = form;
    this.el.appendChild(form);
  }

  _openImage() {
    if (this.readOnly || this.level !== 'full' || !this.options.images) return;
    if (this.options.onPickImage) {
      this._pick = `${this.id}-pick-${++uid}`;
      this.options.onPickImage({ requestId: this._pick });
      return;
    }
    if (!this.linkForm.hidden) this._closeLink();
    this.imageInput.value = '';
    this.imageAltInput.value = '';
    this.imageForm.hidden = false;
    this.imageInput.focus();
  }

  _closeImage() {
    this.imageForm.hidden = true;
    this.view.focus();
  }

  _applyImage() {
    if (!this.insertImage(this.imageInput.value, this.imageAltInput.value)) {
      this._say(this.t('richtext.badImage', {}, 'Enter a web address (https://…) or a path on this site.'));
      this.imageInput.focus();
      return;
    }
    this._closeImage();
  }

  // ───────────── links ─────────────

  _openLink() {
    if (this.readOnly || this.level !== 'full') return;
    this.imageForm.hidden = true;
    const current = linkAt(this.view.state);
    this._linkTarget = current ?? { from: this.view.state.selection.from, to: this.view.state.selection.to, href: null };
    this.linkInput.value = current?.href ?? '';
    this._linkRemove.hidden = !current;
    this.linkForm.hidden = false;
    this.linkInput.focus();
    this.linkInput.select();
  }

  _closeLink() {
    this.linkForm.hidden = true;
    this._linkTarget = null;
    this.view.focus();
  }

  _applyLink() {
    const { link } = this.schema.marks;
    const target = this._linkTarget;
    if (!target) return this._closeLink();
    const href = normalizeHref(this.linkInput.value);
    if (!href) {
      this._say(this.t('richtext.badLink', {}, 'Enter a web address (https://…), an email address or a path on this site.'));
      this.linkInput.focus();
      return;
    }
    let tr = this.view.state.tr;
    if (target.from === target.to) {
      // Nothing selected: the address becomes the linked words.
      tr = tr.insert(target.from, this.schema.text(href, [link.create({ href })]));
      tr = tr.setSelection(TextSelection.create(tr.doc, target.from + href.length));
    } else {
      tr = tr.removeMark(target.from, target.to, link).addMark(target.from, target.to, link.create({ href }));
    }
    this._dispatch(tr);
    this._closeLink();
  }

  _removeLink() {
    const { link } = this.schema.marks;
    const target = this._linkTarget;
    if (target && target.from !== target.to) this._dispatch(this.view.state.tr.removeMark(target.from, target.to, link));
    this._closeLink();
  }
}
