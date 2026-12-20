import test from 'node:test';
import assert from 'node:assert/strict';
import { validatePlugin } from '../core/plugin-tokens.js';
import { taskCalendar } from './plugin-core.js';
import {
  normalizeItem, normalizeItems, coversDay, segmentOnDay, itemsOnDay, itemsByDay, layoutDay, shiftMinutes, shiftPeriods,
  shiftConflicts, inDays, monthWeeks, weekDays, formatMinutes, normalizeUnits,
} from './model.js';

const shift = (over) => normalizeItem({ kind: 'shift', assignee: 'Layla', ...over }, 0);
const group = (over) => normalizeItem({ kind: 'shift', ...over }, 0);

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

test('a flat shift is a group of one shift, so a night shift covers both days with its part on each', () => {
  const night = shift({ id: 'n', start: '2026-12-20T22:00', end: '2026-12-21T06:00' });
  assert.equal(night.periods.length, 1);
  assert.equal(night.periods[0].id, 'n');
  assert.equal(coversDay(night, '2026-12-20'), true);
  assert.equal(coversDay(night, '2026-12-21'), true);
  assert.equal(coversDay(night, '2026-12-22'), false);
  assert.deepEqual(segmentOnDay(night, '2026-12-20'), { startMin: 22 * 60, endMin: 1440 });
  assert.deepEqual(segmentOnDay(night, '2026-12-21'), { startMin: 0, endMin: 6 * 60 });
  assert.equal(segmentOnDay(night, '2026-12-22'), null);
});

test('a shift group holds its shifts; the group spans from the first shift to the last', () => {
  const morning = group({ id: 'morning', title: 'Morning', shifts: [
    { id: 'm1', start: '2026-12-20T08:00', end: '2026-12-20T14:00', assignee: 'Layla' },
    { id: 'm2', start: '2026-12-20T14:15', end: '2026-12-20T20:30', assignee: 'Dalia' },
  ] });
  assert.equal(morning.kind, 'shift');
  assert.deepEqual(morning.periods.map((p) => p.id), ['m1', 'm2']);
  assert.equal(morning.startMin, 8 * 60);
  assert.equal(morning.endMin, 20 * 60 + 30);
  assert.equal(morning.start, '2026-12-20T08:00');
  assert.equal(morning.end, '2026-12-20T20:30');
  assert.deepEqual(morning.periods.map((p) => p.assignee), ['Layla', 'Dalia']);
});

test('shifts in a group sort by start, default their title and person to the group, and keep units', () => {
  const g = group({ id: 'g', title: 'Front desk', assignee: 'Omar', shifts: [
    { id: 'late', start: '2026-12-20T14:00', end: '2026-12-20T22:00' },
    { id: 'early', start: '2026-12-20T06:00', end: '2026-12-20T14:00', assignee: 'Layla', units: [{ id: 'till1', title: 'Till 1' }, { title: '' }] },
  ] });
  assert.deepEqual(g.periods.map((p) => p.id), ['early', 'late']);
  assert.equal(g.periods[0].title, 'Front desk');
  assert.equal(g.periods[1].assignee, 'Omar');
  assert.deepEqual(g.periods[0].units.map((u) => u.title), ['Till 1']);
});

test('a group drops shifts with no valid time, and a group with no valid shift is dropped', () => {
  const g = group({ id: 'g', title: 'Mixed', shifts: [{ start: 'nope' }, { start: '2026-12-20', end: '2026-12-21' }, { start: '2026-12-20T09:00', end: '2026-12-20T10:00' }] });
  assert.equal(g.periods.length, 1);
  assert.equal(group({ title: 'Empty', shifts: [] }), null);
  assert.equal(group({ title: 'Bad', shifts: [{ start: 'x' }] }), null);
});

test('itemsOnDay lists all-day first, then by start, shift groups before tasks at the same time', () => {
  const items = normalizeItems([
    { id: 'late', kind: 'task', title: 'Late', start: '2026-12-20T15:00' },
    { id: 'pay', kind: 'task', title: 'Pay', start: '2026-12-20' },
    { id: 'early', kind: 'shift', title: 'Early', start: '2026-12-20T06:00', end: '2026-12-20T14:00', assignee: 'Omar' },
    { id: 'same', kind: 'task', title: 'Same', start: '2026-12-20T06:00' },
  ]);
  assert.deepEqual(itemsOnDay(items, '2026-12-20').map((i) => i.id), ['pay', 'early', 'same', 'late']);
  assert.deepEqual(Object.keys(itemsByDay(items, ['2026-12-20', '2026-12-21'])), ['2026-12-20', '2026-12-21']);
});

test('layoutDay puts overlapping groups in separate columns and gives them a shared width', () => {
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

test('shiftMinutes counts shift time only, across every shift in every group', () => {
  const items = normalizeItems([
    { kind: 'shift', start: '2026-12-20T22:00', end: '2026-12-21T06:00', assignee: 'L' },
    { kind: 'shift', start: '2026-12-20T06:00', end: '2026-12-20T14:00', assignee: 'O' },
    { kind: 'task', start: '2026-12-20T09:00', end: '2026-12-20T20:00' },
  ]);
  assert.equal(shiftMinutes(items, ['2026-12-20', '2026-12-21']), 120 + 480 + 360);
  assert.equal(shiftMinutes(items, ['2026-12-21']), 360);
});

test('a Morning group of 08:00–14:00 and 14:15–20:30 counts 375 + 360 minutes of shift time', () => {
  const items = normalizeItems([{ id: 'morning', kind: 'shift', title: 'Morning', shifts: [
    { id: 'm1', start: '2026-12-20T08:00', end: '2026-12-20T14:00', assignee: 'Layla' },
    { id: 'm2', start: '2026-12-20T14:15', end: '2026-12-20T20:30', assignee: 'Dalia' },
  ] }]);
  assert.equal(shiftMinutes(items, ['2026-12-20']), 360 + 375);
  assert.deepEqual(shiftPeriods(items).map((p) => p.id), ['m1', 'm2']);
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

test('shiftConflicts compares shifts across groups, by shift id', () => {
  const items = normalizeItems([
    { id: 'morning', kind: 'shift', title: 'Morning', shifts: [
      { id: 'm1', start: '2026-12-20T08:00', end: '2026-12-20T14:00', assignee: 'Layla' },
      { id: 'm2', start: '2026-12-20T14:15', end: '2026-12-20T20:30', assignee: 'Dalia' },
    ] },
    { id: 'warehouse', kind: 'shift', title: 'Warehouse', shifts: [
      { id: 'w1', start: '2026-12-20T18:00', end: '2026-12-20T22:00', assignee: 'Dalia' },
    ] },
  ]);
  assert.deepEqual(shiftConflicts(items), [{ a: 'm2', b: 'w1' }]);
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

test('units inside a shift: a unit without a title is dropped, the rest get ids', () => {
  const night = group({ id: 'n', title: 'Night', shifts: [{ id: 's', start: '2026-12-20T22:00', end: '2026-12-21T06:00', units: [
    { id: 'gate', title: 'Main gate', assignee: 'Omar' }, { title: 'Patrol' }, { id: 'blank', title: '' }, null,
  ] }] });
  assert.deepEqual(night.periods[0].units.map((u) => u.title), ['Main gate', 'Patrol']);
  assert.equal(night.periods[0].units[0].id, 'gate');
  assert.equal(night.periods[0].units[1].id, 'unit-1');
  assert.equal(night.periods[0].units[1].assignee, '');
});

test('normalizeUnits accepts nothing useful and returns an empty list', () => {
  assert.deepEqual(normalizeUnits(undefined), []);
  assert.deepEqual(normalizeUnits('till 1'), []);
  assert.deepEqual(normalizeUnits([{ title: 'Till 1' }]).map((u) => u.title), ['Till 1']);
});
