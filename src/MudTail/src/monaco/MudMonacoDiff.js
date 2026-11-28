// MudMonacoDiff: Monaco's diff editor, side by side or inline, for JSON and raw text (revision diffs, field versions).
// It shares MudMonaco's loading (the 'monaco' chunk on first use, self-hosted workers, never a CDN) and its theme.
//
//   const diff = new MudMonacoDiff({ original, modified, language: 'json', originalLabel: 'v3', modifiedLabel: 'v4' });
//   host.appendChild(diff.getElement());
//   await diff.ready;        // true: Monaco runs; false: the plain fallback stayed (a unified diff, read-only)
//
// Monaco has limited right-to-left support (no bidirectional caret or selection), so the panes are always
// left-to-right, in Arabic pages too; the toolbar around them is localised and mirrors. A structured, localised diff
// (a revision's fields side by side) is the caller's own view, with this as its "Raw" tab.
import { t } from '../core/i18n.js';
import { getIconSvg } from '../core/icons.js';
import { loadMonaco } from './MudMonaco.js';
import { normalizeLanguage } from './languages.js';
import { diffLines, changeRanges, fromMonacoChanges } from './lineDiff.js';

let seq = 0;

export class MudMonacoDiff {
  /**
   * @param {object} [options]
   * @param {string} [options.original]       the older text (always read-only)
   * @param {string} [options.modified]       the newer text
   * @param {string} [options.language]       'json' | 'html' | … (see LANGUAGES); default 'plaintext'
   * @param {boolean} [options.inline]        true: one column with removed and added lines; default false (side by side)
   * @param {boolean} [options.readOnly]      the modified side too; default true
   * @param {string} [options.originalLabel]  e.g. 'Version 3'
   * @param {string} [options.modifiedLabel]
   * @param {boolean} [options.toolbar]       the view switch, previous / next change and the count; default true
   * @param {boolean} [options.ignoreTrimWhitespace] default true
   * @param {boolean} [options.wordWrap]      default false
   * @param {string} [options.ariaLabel]
   * @param {boolean} [options.monaco]        false: stay on the fallback (tests)
   * @param {number} [options.debounce]       ms before onChange after typing stops (default 200)
   * @param {(value: string) => void} [options.onChange]   the modified side was edited (readOnly: false)
   * @param {(changes: object[]) => void} [options.onDiff] the diff was computed: the change ranges
   */
  constructor(options = {}) {
    this.options = options;
    this._id = ++seq;
    this._original = String(options.original ?? '');
    this._modified = String(options.modified ?? '');
    this._language = normalizeLanguage(options.language ?? 'plaintext');
    this._inline = !!options.inline;
    this._readOnly = options.readOnly !== false;
    this._changes = changeRanges(diffLines(this._original, this._modified));
    this._timer = 0;
    this.diff = null;
    this._build();
    this.ready = options.monaco === false ? Promise.resolve(false) : this._start();
  }

  // ── DOM ──

  _build() {
    const el = document.createElement('div');
    el.className = 'mud-monaco mud-monaco-diff';
    el.setAttribute('role', 'group');
    el.setAttribute('aria-label', this.options.ariaLabel ?? t('monaco.diff.label', {}, 'Compare changes'));
    this.el = el;

    if (this.options.toolbar !== false) {
      const bar = document.createElement('div');
      bar.className = 'mud-monaco__bar mud-monaco-diff__bar';
      bar.setAttribute('role', 'toolbar');
      bar.setAttribute('aria-label', t('monaco.diff.view', {}, 'View'));

      const view = document.createElement('div');
      view.className = 'mud-monaco-diff__view';
      view.setAttribute('role', 'group');
      view.setAttribute('aria-label', t('monaco.diff.view', {}, 'View'));
      this._sideBtn = this._button('sideBySide', t('monaco.diff.sideBySide', {}, 'Side by side'), () => this.setInline(false), true);
      this._inlineBtn = this._button('inline', t('monaco.diff.inline', {}, 'Inline'), () => this.setInline(true), true);
      view.append(this._sideBtn, this._inlineBtn);

      const prev = this._button('chevronUp', t('monaco.diff.previous', {}, 'Previous change'), () => this.previous());
      const next = this._button('chevronDown', t('monaco.diff.next', {}, 'Next change'), () => this.next());
      this._count = document.createElement('span');
      this._count.className = 'mud-monaco-diff__count';
      this._count.setAttribute('aria-live', 'polite');

      bar.append(view, prev, next, this._count);
      el.appendChild(bar);
    }

    // The labels sit over their panes, so they are left-to-right like the panes.
    const labels = document.createElement('div');
    labels.className = 'mud-monaco-diff__labels';
    labels.dir = 'ltr';
    this._labelOriginal = document.createElement('bdi');
    this._labelModified = document.createElement('bdi');
    labels.append(this._labelOriginal, this._labelModified);
    el.appendChild(labels);
    this._labels = labels;
    this.setLabels(this.options.originalLabel, this.options.modifiedLabel);

    const body = document.createElement('div');
    body.className = 'mud-monaco__body';
    body.dir = 'ltr';
    el.appendChild(body);
    this.body = body;

    this._renderFallback();
    this._syncChrome();
  }

  _button(icon, label, onClick, toggle = false) {
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'mud-monaco-diff__button';
    b.title = label;
    b.setAttribute('aria-label', label);
    if (toggle) b.setAttribute('aria-pressed', 'false');
    b.innerHTML = getIconSvg(icon, 15);
    if (toggle) { // the view switch shows its words too
      const text = document.createElement('span');
      text.textContent = label;
      b.appendChild(text);
    }
    b.addEventListener('click', onClick);
    return b;
  }

  _syncChrome() {
    this._sideBtn?.setAttribute('aria-pressed', String(!this._inline));
    this._inlineBtn?.setAttribute('aria-pressed', String(this._inline));
    this.el.classList.toggle('mud-monaco-diff--inline', this._inline);
    if (this._count) {
      const count = this._changes.length;
      this._count.textContent = t('monaco.diff.changes', { count }, count === 1 ? '1 change' : `${count} changes`);
    }
  }

  /** The fallback: a read-only unified diff (also what shows while Monaco loads). */
  _renderFallback() {
    if (this.diff) return;
    let pre = this.body.querySelector('.mud-monaco-diff__fallback');
    if (!pre) {
      pre = document.createElement('pre');
      pre.className = 'mud-monaco-diff__fallback';
      pre.tabIndex = 0;
      pre.setAttribute('aria-label', this.options.ariaLabel ?? t('monaco.diff.label', {}, 'Compare changes'));
      this.body.appendChild(pre);
    }
    const lines = diffLines(this._original, this._modified);
    pre.replaceChildren(...lines.map((l) => {
      const row = document.createElement('span');
      row.className = `mud-monaco-diff__line mud-monaco-diff__line--${l.type}`;
      row.textContent = `${l.type === 'added' ? '+' : l.type === 'removed' ? '-' : ' '} ${l.text}\n`;
      return row;
    }));
  }

  getElement() { return this.el; }

  // ── Monaco ──

  async _start() {
    let monaco;
    try {
      monaco = await loadMonaco();
    } catch (e) {
      console.warn('[MudMonacoDiff] Monaco could not be loaded; the plain diff stays', e);
      this.el.classList.add('mud-monaco--fallback');
      return false;
    }
    if (this._disposed) return false;
    this.monaco = monaco;
    const ext = this._language === 'json' ? 'json' : 'txt';
    this._models = {
      original: monaco.editor.createModel(this._original, this._language, monaco.Uri.parse(`inmemory://mudtail/diff-${this._id}-a.${ext}`)),
      modified: monaco.editor.createModel(this._modified, this._language, monaco.Uri.parse(`inmemory://mudtail/diff-${this._id}-b.${ext}`)),
    };
    const host = document.createElement('div');
    host.className = 'mud-monaco__editor';
    this.body.appendChild(host);
    this.diff = monaco.editor.createDiffEditor(host, {
      theme: 'mudtail',
      automaticLayout: true,
      renderSideBySide: !this._inline,
      useInlineViewWhenSpaceIsLimited: false, // the view switch decides, so the labels always match the panes
      readOnly: this._readOnly,
      originalEditable: false,
      ignoreTrimWhitespace: this.options.ignoreTrimWhitespace ?? true,
      renderIndicators: true,
      minimap: { enabled: false },
      wordWrap: this.options.wordWrap ? 'on' : 'off',
      fontSize: this.options.fontSize ?? 13,
      fontFamily: 'ui-monospace, "Cascadia Code", "Cascadia Mono", Consolas, "SF Mono", monospace',
      scrollBeyondLastLine: false,
      originalAriaLabel: this.options.originalLabel ?? t('monaco.diff.original', {}, 'Original'),
      modifiedAriaLabel: this.options.modifiedLabel ?? t('monaco.diff.modified', {}, 'Modified'),
    });
    this.diff.setModel(this._models);
    this.diff.onDidUpdateDiff(() => {
      this._changes = fromMonacoChanges(this.diff.getLineChanges());
      this._syncChrome();
      this.options.onDiff?.(this.getChanges());
    });
    this._models.modified.onDidChangeContent(() => {
      this._modified = this._models.modified.getValue();
      if (this._silent) return;
      clearTimeout(this._timer);
      const flush = () => this.options.onChange?.(this._modified);
      const ms = this.options.debounce ?? 200;
      if (ms <= 0) flush();
      else this._timer = setTimeout(flush, ms);
    });
    this.body.querySelector('.mud-monaco-diff__fallback')?.remove();
    this.el.classList.add('mud-monaco--ready');
    return true;
  }

  // ── API ──

  getOriginal() { return this._original; }

  getModified() { return this._models ? this._models.modified.getValue() : this._modified; }

  setOriginal(text) {
    this._original = String(text ?? '');
    if (this._models) this._models.original.setValue(this._original);
    else this._recompute();
  }

  /** Replaces the modified side. It does not raise onChange. */
  setModified(text) {
    this._modified = String(text ?? '');
    if (this._models) {
      this._silent = true;
      this._models.modified.setValue(this._modified);
      this._silent = false;
    } else this._recompute();
  }

  /** Both sides at once (one diff computation). */
  setTexts(original, modified) {
    this._original = String(original ?? '');
    this._modified = String(modified ?? '');
    if (this._models) {
      this._models.original.setValue(this._original);
      this._silent = true;
      this._models.modified.setValue(this._modified);
      this._silent = false;
    } else this._recompute();
  }

  _recompute() {
    this._changes = changeRanges(diffLines(this._original, this._modified));
    this._renderFallback();
    this._syncChrome();
  }

  getLanguage() { return this._language; }

  setLanguage(id) {
    this._language = normalizeLanguage(id);
    if (this._models && this.monaco) {
      this.monaco.editor.setModelLanguage(this._models.original, this._language);
      this.monaco.editor.setModelLanguage(this._models.modified, this._language);
    }
    return this._language;
  }

  isInline() { return this._inline; }

  /** true: inline (one column); false: side by side. */
  setInline(inline) {
    this._inline = !!inline;
    this.diff?.updateOptions({ renderSideBySide: !this._inline });
    this._syncChrome();
  }

  setReadOnly(readOnly) {
    this._readOnly = !!readOnly;
    this.diff?.updateOptions({ readOnly: this._readOnly });
  }

  setLabels(original, modified) {
    this._labelOriginal.textContent = original ?? t('monaco.diff.original', {}, 'Original');
    this._labelModified.textContent = modified ?? t('monaco.diff.modified', {}, 'Modified');
  }

  /** The changes: [{ originalStart, originalEnd, modifiedStart, modifiedEnd }] (an End of 0: nothing on that side). */
  getChanges() {
    return this._changes.map((c) => ({ ...c }));
  }

  next() {
    if (this.diff) {
      this.diff.goToDiff('next');
      this.diff.getModifiedEditor().focus();
    }
  }

  previous() {
    if (this.diff) {
      this.diff.goToDiff('previous');
      this.diff.getModifiedEditor().focus();
    }
  }

  focus() {
    if (this.diff) this.diff.getModifiedEditor().focus();
    else this.body.querySelector('.mud-monaco-diff__fallback')?.focus();
  }

  layout() { this.diff?.layout(); }

  /** Disposes the editor and returns the modified text. */
  dispose() {
    if (this._disposed) return this._modified;
    this._disposed = true;
    const value = this.getModified();
    clearTimeout(this._timer);
    this.diff?.dispose();
    this._models?.original.dispose();
    this._models?.modified.dispose();
    this.el.remove();
    return value;
  }
}
