// The rich text editor behind MudRichText (MudRichText.js) and the 'richtext' plugin (plugin.js): the platform's one rich
// text editor, on ProseMirror (MIT). It takes its texts and icons from whoever binds it. It edits the sanitized HTML that rich text
// values are stored as, limited to Content's tag set (html.js), in two levels:
//   basic: bold, italic, underline (Ctrl+U) and line breaks; headings, lists, quotes and links already in the value stay
//          as they are (a change that would alter them is refused, as the server would refuse it)
//   full:  also links, headings h2-h4, bulleted and numbered lists, quotes
//   none:  read only
// options.images adds an image slot (full level only): <img src alt> with a safe address. It is off by default, because
// Content's tag set has no images and its server sanitizer drops them.
// options.onPickKeyword adds the keyword link button (full level only): the host shows its keyword search, opened with the
// selected words, and answers with the picked keyword's address. The editor knows nothing about keywords but that.
// The server's sanitizer stays the security boundary: this only keeps the editor from offering or writing more.
//
//   const editor = new MudRichText({ value, level: 'full', ariaLabel: 'Body', onChange: (html) => … });
//   host.appendChild(editor.getElement());
//
// Keyboard: Ctrl+B / I / U, Ctrl+K (link), Ctrl+Shift+K (keyword link), Ctrl+Alt+2/3/4 (headings), Ctrl+Alt+0 (paragraph), Ctrl+Shift+8 / 7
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
import { linkAt, keywordTarget, wordsOf } from './selection.js';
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
   * @param {(request: {requestId: string, text: string}) => void} [options.onPickKeyword]  adds the keyword link button
   *   (full level): the host's keyword search, opened with the selected words (text; '' when nothing is selected). Answer
   *   with completePick(requestId, { url, text }), or null when the user gave up. text is the keyword's name, written
   *   only when no words were selected.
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

  /** Shows or hides the keyword link button: the host's keyword search came or went (onPickKeyword stays the one given). */
  setKeywordPicker(on) {
    if (!!on === this._keywords()) return;
    this.options.keywordPicker = !!on;
    this._buildToolbar();
    this._sync();
  }

  /** The host's answer to onPickImage ({ url, alt }) or onPickKeyword ({ url, text }); null when the user gave up. */
  completePick(requestId, picked) {
    const pick = this._pick;
    if (!pick || requestId !== pick.id) return false;
    this._pick = null;
    const done = !!picked?.url && (pick.target ? this._linkKeyword(pick, picked) : this.insertImage(picked.url, picked.alt));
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
        'Shift-Mod-k': () => this._pickKeyword(),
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
      // The words a keyword is being picked for move with what is written around them.
      const target = this._pick?.target;
      if (target) this._pick.target = { from: tr.mapping.map(target.from, 1), to: tr.mapping.map(target.to, -1) };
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
        full && { key: 'link', icon: 'Link', label: this.t('richtext.link', {}, 'Link (Ctrl+K)'), run: () => { this._openLink(); return true; }, active: (s) => !!linkAt(s), asks: true },
        full && this._keywords() && { key: 'keyword', icon: 'Keyword', label: this.t('richtext.keyword', {}, 'Keyword link (Ctrl+Shift+K)'), run: () => this._pickKeyword(), asks: true, popup: 'dialog' },
        full && this.options.images && { key: 'image', icon: 'Image', label: this.t('richtext.image', {}, 'Image'), run: () => { this._openImage(); return true; }, asks: true },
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
        if (spec.popup) b.setAttribute('aria-haspopup', spec.popup);
        b.tabIndex = -1;
        b.innerHTML = this.icon(spec.icon, 16);
        b.addEventListener('click', () => {
          if (b.getAttribute('aria-disabled') === 'true') return;
          spec.run(this.view.state, (tr) => this._dispatch(tr), this.view);
          if (!spec.asks) this.view.focus(); // the others ask for something first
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
      const can = spec.asks ? true : !!spec.run(state, undefined, this.view);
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
      this._pick = { id: `${this.id}-pick-${++uid}` };
      this.options.onPickImage({ requestId: this._pick.id });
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
    const target = this._linkTarget;
    if (!target) return this._closeLink();
    const href = normalizeHref(this.linkInput.value);
    if (!href) {
      this._say(this.t('richtext.badLink', {}, 'Enter a web address (https://…), an email address or a path on this site.'));
      this.linkInput.focus();
      return;
    }
    this._setLink(target, href, href); // nothing selected: the address becomes the linked words
    this._closeLink();
  }

  /** Links a range, or writes `words` linked where the range is empty. */
  _setLink({ from, to }, href, words) {
    const { link } = this.schema.marks;
    let tr = this.view.state.tr;
    if (from === to) {
      tr = tr.insert(from, this.schema.text(words, [link.create({ href })]));
      tr = tr.setSelection(TextSelection.create(tr.doc, from + words.length));
    } else {
      tr = tr.removeMark(from, to, link).addMark(from, to, link.create({ href }));
    }
    this._dispatch(tr);
  }

  _removeLink() {
    const { link } = this.schema.marks;
    const target = this._linkTarget;
    if (target && target.from !== target.to) this._dispatch(this.view.state.tr.removeMark(target.from, target.to, link));
    this._closeLink();
  }

  // ───────────── keyword links ─────────────

  /** Whether the keyword link button is offered: the host has a keyword search, and has not turned it off since. */
  _keywords() { return !!this.options.onPickKeyword && this.options.keywordPicker !== false; }

  /** Asks the host for a keyword for the selected words. The text keeps its selection meanwhile. */
  _pickKeyword() {
    if (this.readOnly || this.level !== 'full' || !this._keywords()) return false;
    this.linkForm.hidden = true;
    this.imageForm.hidden = true;
    const target = keywordTarget(this.view.state);
    const text = wordsOf(this.view.state.doc, target);
    this._pick = { id: `${this.id}-pick-${++uid}`, target, text };
    this.options.onPickKeyword({ requestId: this._pick.id, text });
    return true;
  }

  /** The picked keyword's link on the words it was picked for. False when they are gone or the address is no link. */
  _linkKeyword({ target, text }, { url, text: name }) {
    const href = normalizeHref(url);
    const words = String(name ?? '').trim();
    const { doc } = this.view.state;
    const there = !this.readOnly && this.level === 'full' && target.from <= target.to && target.to <= doc.content.size
      && wordsOf(doc, target) === text;
    if (!href || !there || (target.from === target.to && !words)) {
      this._say(this.t('richtext.keywordFailed', {}, 'The keyword link could not be added. Select the words and try again.'));
      return false;
    }
    this._setLink(target, href, words);
    return true;
  }
}
