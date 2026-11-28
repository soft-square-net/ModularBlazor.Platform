import test from 'node:test';
import assert from 'node:assert/strict';
import {
  cardsIn, normalizeCard, initialsOf, moveCard, addCard, wipOver, shiftsFor, appendMessage, dueState,
  DEFAULT_COLUMNS, DEMO_CARDS, DEMO_SHIFTS,
} from './kanban.plugin.js';

const board = () => [
  normalizeCard({ id: 'a', column: 'ideas', title: 'A' }),
  normalizeCard({ id: 'b', column: 'progress', title: 'B' }),
  normalizeCard({ id: 'c', column: 'progress', title: 'C' }),
  normalizeCard({ id: 'd', column: 'progress', title: 'D' }),
];
const order = (cards, column) => cardsIn(cards, column).map((c) => c.id);

test('normalizeCard fills every field and makes initials from names', () => {
  const card = normalizeCard({ column: 'qc', title: 'T', assignees: [{ name: 'Layla Hassan' }] });
  assert.equal(card.id, 'card-0');
  assert.equal(card.description, '');
  assert.deepEqual(card.labels, []);
  assert.equal(card.done, false);
  assert.equal(card.assignees[0].initials, 'LH');
  assert.equal(card.due, null);
});

test('initialsOf takes the first two words only', () => {
  assert.equal(initialsOf('  dalia  mostafa ahmed '), 'DM');
  assert.equal(initialsOf(''), '');
});

test('moveCard into another column appends by default', () => {
  const r = moveCard(board(), 'a', 'progress');
  assert.deepEqual(order(r.cards, 'progress'), ['b', 'c', 'd', 'a']);
  assert.equal(r.from, 'ideas');
  assert.equal(r.to, 'progress');
  assert.equal(r.index, 3);
  assert.equal(cardsIn(r.cards, 'ideas').length, 0);
});

test('moveCard inserts at an index inside the target column', () => {
  const r = moveCard(board(), 'a', 'progress', 1);
  assert.deepEqual(order(r.cards, 'progress'), ['b', 'a', 'c', 'd']);
});

test('moveCard reorders within the same column', () => {
  const r = moveCard(board(), 'd', 'progress', 0);
  assert.deepEqual(order(r.cards, 'progress'), ['d', 'b', 'c']);
  assert.equal(r.from, 'progress');
});

test('moveCard clamps an index past the end and ignores unknown ids', () => {
  assert.deepEqual(order(moveCard(board(), 'a', 'progress', 99).cards, 'progress'), ['b', 'c', 'd', 'a']);
  const unknown = moveCard(board(), 'zzz', 'qc');
  assert.equal(unknown.index, -1);
  assert.equal(unknown.from, null);
});

test('moveCard into an empty column places the card after the others', () => {
  const r = moveCard(board(), 'b', 'done', 0);
  assert.equal(r.cards[r.cards.length - 1].id, 'b');
  assert.equal(r.cards[r.cards.length - 1].column, 'done');
});

test('moveCard does not mutate the input', () => {
  const before = board();
  moveCard(before, 'a', 'progress');
  assert.equal(before[0].column, 'ideas');
});

test('addCard appends a normalised card', () => {
  const next = addCard(board(), 'ideas', 'New', 'n1');
  assert.equal(next.length, 5);
  assert.equal(next[4].id, 'n1');
  assert.equal(next[4].title, 'New');
});

test('wipOver is true only past a limit', () => {
  const cards = board();
  assert.equal(wipOver(cards, 'progress', 3), false);
  assert.equal(wipOver(cards, 'progress', 2), true);
  assert.equal(wipOver(cards, 'progress', undefined), false);
});

test('shiftsFor returns each shift a member belongs to, as separate groups', () => {
  assert.deepEqual(shiftsFor(DEMO_SHIFTS, 'layla').map((s) => s.id), ['morning', 'evening']);
  assert.deepEqual(shiftsFor(DEMO_SHIFTS, 'nobody'), []);
});

test('appendMessage adds to one shift and leaves the others', () => {
  const logs = { morning: [{ text: 'a' }], evening: [] };
  const next = appendMessage(logs, 'evening', { text: 'b' });
  assert.equal(next.evening.length, 1);
  assert.equal(next.morning, logs.morning);
  assert.equal(logs.evening.length, 0);
});

test('dueState reads overdue, today and planned, and ignores done cards', () => {
  const now = new Date(2026, 10, 28, 12).getTime();
  assert.equal(dueState(new Date(2026, 10, 27, 12).toISOString(), now), 'overdue');
  assert.equal(dueState(new Date(2026, 10, 28, 20).toISOString(), now), 'today');
  assert.equal(dueState(new Date(2026, 11, 3, 12).toISOString(), now), 'planned');
  assert.equal(dueState(new Date(2026, 10, 27).toISOString(), now, true), null);
  assert.equal(dueState(null, now), null);
});

test('the demo data is consistent: every card is in a known column and every shift has members', () => {
  const columns = new Set(DEFAULT_COLUMNS.map((c) => c.id));
  for (const card of DEMO_CARDS) assert.ok(columns.has(card.column), card.id);
  for (const shift of DEMO_SHIFTS) assert.ok(shift.memberIds.length > 0, shift.id);
});
