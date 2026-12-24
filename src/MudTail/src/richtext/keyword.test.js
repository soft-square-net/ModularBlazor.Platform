import { test } from 'node:test';
import assert from 'node:assert/strict';
import { EditorState, TextSelection } from 'prosemirror-state';
import { RichTextEditor } from './editor.js';
import { schema } from './schema.js';
import { toHtml } from './html.js';
import { keywordTarget, wordsOf } from './selection.js';
import arabic from '../locales/ar.js';

const { paragraph } = schema.nodes;
const { link } = schema.marks;
const words = (text, href) => schema.text(text, href ? [link.create({ href })] : []);
const docOf = (...paragraphs) => schema.node('doc', null, paragraphs.map((p) => paragraph.create(null, p)));

/** An editor's keyword part without a DOM: a state in place of the view, and what it asked and said. */
function editorOn(doc, from, to, { level = 'full', readOnly = false, picker = true } = {}) {
  const editor = Object.create(RichTextEditor.prototype);
  const asked = [];
  const said = [];
  Object.assign(editor, {
    id: 'e', schema, level, readOnly, _buttons: [], _pick: null, linkForm: {}, imageForm: {}, focused: 0,
    options: { debounce: 0, onPickKeyword: (r) => asked.push(r), keywordPicker: picker },
    t: (key, args, text) => text,
    _say: (text) => said.push(text),
    _flush: () => {},
  });
  editor.view = {
    state: EditorState.create({ doc, selection: TextSelection.create(doc, from, to) }),
    updateState(state) { this.state = state; },
    focus: () => { editor.focused++; },
  };
  return { editor, asked, said, html: () => toHtml(editor.view.state.doc.toJSON()) };
}

test('the words of a double click are taken without the space after them', () => {
  const doc = docOf(words('From Alexandria at noon'));
  const { state } = editorOn(doc, 6, 17).editor.view;
  const target = keywordTarget(state);
  assert.deepEqual(target, { from: 6, to: 16 });
  assert.equal(wordsOf(doc, target), 'Alexandria');
});

test('the selected words become a link to the picked keyword', () => {
  const { editor, asked, html } = editorOn(docOf(words('افتتح ميناء الإسكندرية اليوم')), 7, 23);
  assert.equal(editor._pickKeyword(), true);
  assert.equal(asked[0].text, 'ميناء الإسكندرية');
  assert.equal(editor.completePick(asked[0].requestId, { url: '/tags/1', text: 'الإسكندرية' }), true);
  assert.equal(html(), '<p>افتتح <a href="/tags/1">ميناء الإسكندرية</a> اليوم</p>');
  assert.equal(editor.focused, 1);
});

test('giving up changes nothing and keeps the selection', () => {
  const { editor, asked, html, said } = editorOn(docOf(words('From Alexandria')), 6, 16);
  editor._pickKeyword();
  assert.equal(editor.completePick(asked[0].requestId, null), false);
  assert.equal(html(), '<p>From Alexandria</p>');
  assert.deepEqual([editor.view.state.selection.from, editor.view.state.selection.to], [6, 16]);
  assert.deepEqual(said, []);
  assert.equal(editor.completePick(asked[0].requestId, { url: '/tags/1' }), false, 'a request is answered once');
});

test('at a link, the keyword replaces its address; in plain text, the name is written', () => {
  const linked = editorOn(docOf([words('From '), words('Alexandria', 'https://old.example')]), 9, 9);
  linked.editor._pickKeyword();
  assert.equal(linked.asked[0].text, 'Alexandria');
  linked.editor.completePick(linked.asked[0].requestId, { url: '/tags/1', text: 'x' });
  assert.equal(linked.html(), '<p>From <a href="/tags/1">Alexandria</a></p>');

  const plain = editorOn(docOf(words('From ')), 6, 6);
  plain.editor._pickKeyword();
  assert.equal(plain.asked[0].text, '');
  plain.editor.completePick(plain.asked[0].requestId, { url: '/tags/1', text: 'Alexandria' });
  assert.equal(plain.html(), '<p>From <a href="/tags/1">Alexandria</a></p>');
});

test('words that moved are still linked; words that are gone are not', () => {
  const moved = editorOn(docOf(words('From Alexandria')), 6, 16);
  moved.editor._pickKeyword();
  moved.editor._dispatch(moved.editor.view.state.tr.insertText('Now: ', 1));
  moved.editor.completePick(moved.asked[0].requestId, { url: '/tags/1' });
  assert.equal(moved.html(), '<p>Now: From <a href="/tags/1">Alexandria</a></p>');
  clearTimeout(moved.editor._timer);

  const gone = editorOn(docOf(words('From Alexandria')), 6, 16);
  gone.editor._pickKeyword();
  gone.editor.view.state = EditorState.create({ doc: docOf(words('Another text')) });
  assert.equal(gone.editor.completePick(gone.asked[0].requestId, { url: '/tags/1' }), false);
  assert.equal(gone.html(), '<p>Another text</p>');
  assert.equal(gone.said.length, 1);
});

test('an unsafe address is no link', () => {
  const { editor, asked, html, said } = editorOn(docOf(words('Alexandria')), 1, 11);
  editor._pickKeyword();
  assert.equal(editor.completePick(asked[0].requestId, { url: 'javascript:alert(1)' }), false);
  assert.equal(html(), '<p>Alexandria</p>');
  assert.equal(said.length, 1);
});

test('without the full right, or without a keyword search, nothing is asked', () => {
  for (const options of [{ level: 'basic' }, { readOnly: true }, { picker: false }]) {
    const { editor, asked } = editorOn(docOf(words('Alexandria')), 1, 11, options);
    assert.equal(editor._pickKeyword(), false);
    assert.deepEqual(asked, []);
  }
});

test('the keyword texts have Arabic', () => {
  for (const key of ['richtext.keyword', 'richtext.keywordFailed']) assert.ok(arabic[key], key);
});
