import test from 'node:test';
import assert from 'node:assert/strict';
import { validatePlugin } from '../core/plugin-tokens.js';
import taskCalendar from './plugin.js';
import {
  normalizeItem, normalizeItems, coversDay, segmentOnDay, itemsOnDay, itemsByDay, layoutDay, shiftMinutes,
  shiftConflicts, inDays, monthWeeks, weekDays, formatMinutes, normalizeUnits,
} from './model.js';

const shift = (over) => normalizeItem({ kind: 'shift', assignee: 'Layla', ...over }, 0);

test('a task with a date only is all day; a timed item keeps its minutes', () => {
  const pay = normalizeItem({ id: 'p', title: 'Payroll', start: '2026-12-20' });
  assert.equal(pay.kind, 'task');
  assert.equal(pay.allDay, true);
  assert.equal(pay.startMin, null);
  const call = normalizeItem({ id: 'c', title: 'Call', start: '2026-12-20T09:30', end: '2026-12-20T10:15' });
  assert.equal(call.allDay, false);
  assert.equal(call.startMin, 9 * 60 + 30);
  assert.equal(call.endMin, 10 * 60 + 15);
});

test('invalid items are dropped; unknown kinds become tasks', () => {
  assert.equal(normalizeItem({ title: 'no start' }), null);
  assert.equal(normalizeItem({ start: '2026-02-31' }), null);
  assert.equal(normalizeItem({ start: '2026-12-20T25:00' }), null);
  assert.equal(normalizeItem({ start: '2026-12-20', kind: 'meeting' }).kind, 'task');
  assert.equal(normalizeItems([{ start: 'x' }, { start: '2026-12-20' }]).length, 1);
});

test('a timed item without an end lasts an hour; an end before the start is cut to zero length', () => {
  const a = normalizeItem({ start: '2026-12-20T08:00' });
  assert.equal(a.endMin, 9 * 60);
  const b = normalizeItem({ start: '2026-12-20T12:00', end: '2026-12-20T10:00' });
  assert.equal(b.endMin, 12 * 60);
});

test('a night shift covers both days, with its part on each', () => {
  const night = shift({ id: 'n', start: '2026-12-20T22:00', end: '2026-12-21T06:00' });
  assert.equal(coversDay(night, '2026-12-20'), true);
  assert.equal(coversDay(night, '2026-12-21'), true);
  assert.equal(coversDay(night, '2026-12-22'), false);
  assert.deepEqual(segmentOnDay(night, '2026-12-20'), { startMin: 22 * 60, endMin: 1440 });
  assert.deepEqual(segmentOnDay(night, '2026-12-21'), { startMin: 0, endMin: 6 * 60 });
  assert.equal(segmentOnDay(night, '2026-12-22'), null);
});

test('itemsOnDay lists all-day first, then by start, shifts before tasks at the same time', () => {
  const items = normalizeItems([
    { id: 'late', kind: 'task', title: 'Late', start: '2026-12-20T15:00' },
    { id: 'pay', kind: 'task', title: 'Pay', start: '2026-12-20' },
    { id: 'early', kind: 'shift', title: 'Early', start: '2026-12-20T06:00', end: '2026-12-20T14:00', assignee: 'Omar' },
    { id: 'same', kind: 'task', title: 'Same', start: '2026-12-20T06:00' },
  ]);
  assert.deepEqual(itemsOnDay(items, '2026-12-20').map((i) => i.id), ['pay', 'early', 'same', 'late']);
  assert.deepEqual(Object.keys(itemsByDay(items, ['2026-12-20', '2026-12-21'])), ['2026-12-20', '2026-12-21']);
});

test('layoutDay puts overlapping items in separate columns and gives them a shared width', () => {
  const items = normalizeItems([
    { id: 'a', kind: 'shift', start: '2026-12-20T08:00', end: '2026-12-20T12:00', assignee: 'A' },
    { id: 'b', kind: 'shift', start: '2026-12-20T10:00', end: '2026-12-20T14:00', assignee: 'B' },
    { id: 'c', kind: 'shift', start: '2026-12-20T13:00', end: '2026-12-20T15:00', assignee: 'C' },
  ]);
  const placed = Object.fromEntries(layoutDay(items, '2026-12-20').map((s) => [s.item.id, s]));
  assert.equal(placed.a.column, 0);
  assert.equal(placed.b.column, 1);
  assert.equal(placed.c.column, 0, 'reuses a column once it is free');
  assert.equal(placed.a.columns, 2);
  assert.equal(placed.b.columns, 2);
});

test('layoutDay leaves all-day items out', () => {
  const items = normalizeItems([{ start: '2026-12-20' }]);
  assert.deepEqual(layoutDay(items, '2026-12-20'), []);
});

test('shiftMinutes counts shift time only, split across the days in view', () => {
  const items = normalizeItems([
    { kind: 'shift', start: '2026-12-20T22:00', end: '2026-12-21T06:00', assignee: 'L' },
    { kind: 'shift', start: '2026-12-20T06:00', end: '2026-12-20T14:00', assignee: 'O' },
    { kind: 'task', start: '2026-12-20T09:00', end: '2026-12-20T20:00' },
  ]);
  assert.equal(shiftMinutes(items, ['2026-12-20', '2026-12-21']), 120 + 480 + 360);
  assert.equal(shiftMinutes(items, ['2026-12-21']), 360);
});

test('shiftConflicts finds double-booked shifts for one person only; back-to-back is fine', () => {
  const items = normalizeItems([
    { id: '1', kind: 'shift', start: '2026-12-20T08:00', end: '2026-12-20T16:00', assignee: 'Layla' },
    { id: '2', kind: 'shift', start: '2026-12-20T15:00', end: '2026-12-20T23:00', assignee: 'Layla' },
    { id: '3', kind: 'shift', start: '2026-12-20T16:00', end: '2026-12-20T20:00', assignee: 'Layla' },
    { id: '4', kind: 'shift', start: '2026-12-20T09:00', end: '2026-12-20T10:00', assignee: 'Omar' },
    { id: '5', kind: 'task', start: '2026-12-20T09:00', end: '2026-12-20T10:00', assignee: 'Layla' },
  ]);
  assert.deepEqual(shiftConflicts(items), [{ a: '1', b: '2' }, { a: '2', b: '3' }]); // 1 ends where 3 starts: no clash
});

test('inDays keeps items that touch the range, including a night shift from the day before', () => {
  const night = shift({ id: 'n', start: '2026-12-19T22:00', end: '2026-12-20T06:00' });
  assert.equal(inDays(night, '2026-12-20', '2026-12-26'), true);
  assert.equal(inDays(night, '2026-12-21', '2026-12-26'), false);
});

test('monthWeeks gives six weeks starting on firstDay; weekDays gives seven', () => {
  const weeks = monthWeeks('2026-12-16', 0);
  assert.equal(weeks.length, 6);
  assert.equal(weeks[0][0], '2026-11-29');
  assert.equal(weeks.flat().length, 42);
  assert.equal(monthWeeks('2026-12-16', 6)[0][0], '2026-11-28');
  assert.deepEqual(weekDays('2026-12-16', 0), ['2026-12-13', '2026-12-14', '2026-12-15', '2026-12-16', '2026-12-17', '2026-12-18', '2026-12-19']);
});

test('formatMinutes shows HH:MM', () => {
  assert.equal(formatMinutes(0), '00:00');
  assert.equal(formatMinutes(22 * 60 + 5), '22:05');
});

test('the plugin definition is valid and its tokens use the tcal prefix', () => {
  const def = validatePlugin(taskCalendar);
  assert.equal(def.name, 'task-calendar');
  assert.ok(Object.keys(def.components).includes('task-calendar'));
  assert.ok(Object.keys(def.tokens).every((k) => k.startsWith('tcal-')));
});

test('a shift keeps its units; units without a title are dropped, the rest get ids', () => {
  const night = shift({ id: 'n', start: '2026-12-20T22:00', end: '2026-12-21T06:00', units: [
    { id: 'gate', title: 'Main gate', assignee: 'Omar' }, { title: 'Patrol' }, { id: 'blank', title: '' }, null,
  ] });
  assert.deepEqual(night.units.map((u) => u.title), ['Main gate', 'Patrol']);
  assert.equal(night.units[0].id, 'gate');
  assert.equal(night.units[1].id, 'unit-1');
  assert.equal(night.units[1].assignee, '');
});

test('normalizeUnits accepts nothing useful and returns an empty list', () => {
  assert.deepEqual(normalizeUnits(undefined), []);
  assert.deepEqual(normalizeUnits('till 1'), []);
  assert.deepEqual(normalizeUnits([{ title: 'Till 1' }]).map((u) => u.title), ['Till 1']);
});
