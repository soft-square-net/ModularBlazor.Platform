import { test } from 'node:test';
import assert from 'node:assert/strict';
import { toHtml, formatting, sameFormatting, normalizeLevel, normalizeHref, isSafeHref, LEVEL_TAGS } from './html.js';

const text = (t, marks) => (marks ? { type: 'text', text: t, marks } : { type: 'text', text: t });
const p = (...content) => ({ type: 'paragraph', content });
const doc = (...content) => ({ type: 'doc', content });

test('an empty document is an empty value', () => {
  assert.equal(toHtml(doc({ type: 'paragraph' })), '');
  assert.equal(toHtml(doc()), '');
});

test('marks nest in one order and share their runs', () => {
  const html = toHtml(doc(p(
    text('a '),
    text('bold ', [{ type: 'strong' }]),
    text('both', [{ type: 'em' }, { type: 'strong' }]),
    text(' u', [{ type: 'u' }]),
  )));
  assert.equal(html, '<p>a <strong>bold <em>both</em></strong><u> u</u></p>');
});

test('text and addresses are encoded, and only href is written', () => {
  const html = toHtml(doc(p(text('<b> & "x"', [{ type: 'link', attrs: { href: 'https://e.com/?a=1&b="2"' } }]))));
  assert.equal(html, '<p><a href="https://e.com/?a=1&amp;b=&quot;2&quot;">&lt;b&gt; &amp; "x"</a></p>');
});

test('the full structures: headings, lists (tight items), quotes, breaks', () => {
  const html = toHtml(doc(
    { type: 'heading', attrs: { level: 3 }, content: [text('Title')] },
    { type: 'heading', attrs: { level: 1 }, content: [text('Clamped')] },
    { type: 'bullet_list', content: [{ type: 'list_item', content: [p(text('one'))] }, { type: 'list_item', content: [p(text('two')), p(text('more'))] }] },
    { type: 'ordered_list', content: [{ type: 'list_item', content: [p(text('first'))] }] },
    { type: 'blockquote', content: [p(text('said'), { type: 'hard_break' }, text('it'))] },
  ));
  assert.equal(html,
    '<h3>Title</h3><h2>Clamped</h2><ul><li>one</li><li><p>two</p><p>more</p></li></ul><ol><li>first</li></ol>'
    + '<blockquote><p>said<br>it</p></blockquote>');
});

test('the writer uses only the full level tag set', () => {
  const html = toHtml(doc(
    { type: 'heading', attrs: { level: 2 }, content: [text('x', [{ type: 'link', attrs: { href: '/a' } }])] },
    { type: 'blockquote', content: [{ type: 'ordered_list', content: [{ type: 'list_item', content: [p(text('y', [{ type: 'u' }, { type: 'em' }, { type: 'strong' }]))] }] }] },
  ));
  const tags = new Set([...html.matchAll(/<\/?([a-z0-9]+)/g)].map((m) => m[1]));
  for (const tag of tags) assert.ok(LEVEL_TAGS.full.includes(tag), tag);
});

test('formatting lists what a basic caller must keep, as Content does', () => {
  assert.deepEqual(formatting('<p>Plain <b>bold</b> <i>it</i><br></p>'), []);
  assert.deepEqual(formatting('<h2>Title</h2><ul><li>one</li></ul><p><a href="https://e.com">x</a></p>'),
    ['h2', '/h2', 'ul', 'li', '/li', '/ul', 'a https://e.com', '/a']);
  assert.deepEqual(formatting('<h3></h3><p><a href="javascript:x">y</a></p>'), ['h3 (empty)', '/h3', 'a ', '/a']);
});

test('words and basic marks may change at the basic level; structure may not', () => {
  const before = formatting('<h2>Old title</h2><p>Some words</p>');
  assert.ok(sameFormatting(before, formatting('<h2>New <strong>title</strong></h2><p>Other <em>words</em></p>')));
  assert.ok(!sameFormatting(before, formatting('<h3>Old title</h3><p>Some words</p>')));
  assert.ok(!sameFormatting(before, formatting('<h2></h2><p>Some words</p>')));
  assert.ok(!sameFormatting(before, formatting('<h2>Old title</h2><p><a href="/x">Some</a> words</p>')));
});

test('levels: anything unknown is none', () => {
  assert.equal(normalizeLevel('Full'), 'full');
  assert.equal(normalizeLevel('basic'), 'basic');
  assert.equal(normalizeLevel('admin'), 'none');
  assert.equal(normalizeLevel(null), 'none');
});

test('link addresses: safe ones kept, typed ones completed, others refused', () => {
  for (const ok of ['https://e.com', 'http://e.com/a?b', 'mailto:a@e.com', '/news/1', '#top']) assert.ok(isSafeHref(ok), ok);
  for (const bad of ['javascript:alert(1)', '//evil.com', 'data:text/html,x', 'vbscript:x', 'https://e .com', '']) assert.ok(!isSafeHref(bad), bad);
  assert.equal(normalizeHref(' example.com/a '), 'https://example.com/a');
  assert.equal(normalizeHref('someone@example.com'), 'mailto:someone@example.com');
  assert.equal(normalizeHref('javascript:alert(1)'), null);
  assert.equal(normalizeHref('   '), null);
});
