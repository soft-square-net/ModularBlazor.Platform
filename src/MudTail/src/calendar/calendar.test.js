import test from 'node:test';
import assert from 'node:assert/strict';
import { validatePlugin } from '../core/plugin-tokens.js';
import { calendar } from './plugin-core.js';
import {
  toDate, toISO, toMonthISO, addMonths, startOfWeek, endOfWeek, monthGrid, moveFocus, applySelection,
  inSelection, rangeDays, selectionFromValue, orderRange, EMPTY_SELECTION,
} from './model.js';

test('toDate accepts real calendar days only, and toISO round-trips them', () => {
  assert.equal(toISO('2026-12-16'), '2026-12-16');
  assert.equal(toISO(toDate('2028-02-29')), '2028-02-29');
  assert.equal(toDate('2026-02-31'), null, 'no rollover into March');
  assert.equal(toDate('16/12/2026'), null);
  assert.equal(toDate('not a date'), null);
  assert.equal(toMonthISO('2026-12-16'), '2026-12');
});

test('addMonths keeps the day, or clamps it to the end of a shorter month', () => {
  assert.equal(toISO(addMonths('2026-01-31', 1)), '2026-02-28');
  assert.equal(toISO(addMonths('2028-01-31', 1)), '2028-02-29');
  assert.equal(toISO(addMonths('2028-02-29', 1)), '2028-03-29');
  assert.equal(toISO(addMonths('2026-03-31', -1)), '2026-02-28');
  assert.equal(toISO(addMonths('2026-12-16', -12)), '2025-12-16');
});

test('startOfWeek and endOfWeek follow firstDay', () => {
  // 2026-12-16 is a Wednesday.
  assert.equal(toISO(startOfWeek('2026-12-16', 0)), '2026-12-13');
  assert.equal(toISO(endOfWeek('2026-12-16', 0)), '2026-12-19');
  assert.equal(toISO(startOfWeek('2026-12-16', 1)), '2026-12-14');
  assert.equal(toISO(endOfWeek('2026-12-16', 1)), '2026-12-20');
});

test('monthGrid is always six weeks of seven days and marks the month and today', () => {
  const grid = monthGrid('2026-12-16', { firstDay: 0, today: '2026-12-16' });
  assert.equal(grid.month, '2026-12');
  assert.equal(grid.weeks.length, 6);
  assert.ok(grid.weeks.every((w) => w.length === 7));
  const cells = grid.weeks.flat();
  assert.equal(cells[0].iso, '2026-11-29', 'Sunday on or before the 1st');
  assert.equal(cells.filter((c) => c.inMonth).length, 31);
  assert.equal(cells.filter((c) => c.isToday).length, 1);
  assert.equal(cells.find((c) => c.isToday).iso, '2026-12-16');
});

test('monthGrid honours firstDay and still gives six weeks for a short month', () => {
  const monday = monthGrid('2026-02-01', { firstDay: 1 });
  assert.equal(monday.weeks[0][0].iso, '2026-01-26');
  assert.equal(monday.weeks.length, 6);
  const feb = monthGrid('2026-02-10', { firstDay: 0 });
  assert.equal(feb.weeks.flat().filter((c) => c.inMonth).length, 28);
});

test('moveFocus: arrows step by day and week, swapped for right-to-left', () => {
  assert.equal(toISO(moveFocus('2026-12-16', 'ArrowRight')), '2026-12-17');
  assert.equal(toISO(moveFocus('2026-12-16', 'ArrowLeft')), '2026-12-15');
  assert.equal(toISO(moveFocus('2026-12-16', 'ArrowDown')), '2026-12-23');
  assert.equal(toISO(moveFocus('2026-12-16', 'ArrowUp')), '2026-12-09');
  assert.equal(toISO(moveFocus('2026-12-16', 'ArrowLeft', { rtl: true })), '2026-12-17');
  assert.equal(toISO(moveFocus('2026-12-16', 'ArrowRight', { rtl: true })), '2026-12-15');
});

test('moveFocus: Home and End go to the first and last day of the week', () => {
  assert.equal(toISO(moveFocus('2026-12-16', 'Home', { firstDay: 0 })), '2026-12-13');
  assert.equal(toISO(moveFocus('2026-12-16', 'End', { firstDay: 0 })), '2026-12-19');
});

test('moveFocus: PageUp and PageDown move by month, or by year with Shift', () => {
  assert.equal(toISO(moveFocus('2026-12-16', 'PageDown')), '2027-01-16');
  assert.equal(toISO(moveFocus('2026-12-16', 'PageUp')), '2026-11-16');
  assert.equal(toISO(moveFocus('2026-12-16', 'PageDown', { shift: true })), '2027-12-16');
  assert.equal(toISO(moveFocus('2026-03-31', 'PageDown')), '2026-04-30');
});

test('moveFocus returns null for keys it does not handle', () => {
  assert.equal(moveFocus('2026-12-16', 'a'), null);
  assert.equal(moveFocus('2026-12-16', 'Tab'), null);
});

test('single mode: picking a day replaces the selection', () => {
  const first = applySelection(EMPTY_SELECTION, '2026-12-16', 'single');
  assert.deepEqual(first, { start: '2026-12-16', end: '2026-12-16' });
  assert.deepEqual(applySelection(first, '2026-12-20', 'single'), { start: '2026-12-20', end: '2026-12-20' });
});

test('range mode: the first pick opens a range, the second closes it in either order', () => {
  const open = applySelection(EMPTY_SELECTION, '2026-12-20', 'range');
  assert.deepEqual(open, { start: '2026-12-20', end: null });
  assert.deepEqual(applySelection(open, '2026-12-18', 'range'), { start: '2026-12-18', end: '2026-12-20' });
  assert.deepEqual(applySelection(open, '2026-12-20', 'range'), { start: '2026-12-20', end: '2026-12-20' }, 'same day is a one-day range');
});

test('range mode: a pick after a finished range starts a new one', () => {
  const done = { start: '2026-12-18', end: '2026-12-20' };
  assert.deepEqual(applySelection(done, '2027-01-02', 'range'), { start: '2027-01-02', end: null });
});

test('inSelection is inclusive; an open range holds only its start', () => {
  const range = { start: '2026-12-18', end: '2026-12-20' };
  assert.equal(inSelection(range, '2026-12-18'), true);
  assert.equal(inSelection(range, '2026-12-19'), true);
  assert.equal(inSelection(range, '2026-12-20'), true);
  assert.equal(inSelection(range, '2026-12-21'), false);
  assert.equal(inSelection({ start: '2026-12-18', end: null }, '2026-12-18'), true);
  assert.equal(inSelection({ start: '2026-12-18', end: null }, '2026-12-19'), false);
  assert.equal(inSelection(EMPTY_SELECTION, '2026-12-18'), false);
});

test('rangeDays counts both ends; an open range has none', () => {
  assert.equal(rangeDays({ start: '2026-12-18', end: '2026-12-20' }), 3);
  assert.equal(rangeDays({ start: '2026-12-18', end: '2026-12-18' }), 1);
  assert.equal(rangeDays({ start: '2026-12-18', end: null }), 0);
  assert.equal(rangeDays({ start: '2026-02-28', end: '2026-03-01' }), 2);
});

test('selectionFromValue drops invalid dates and orders a range', () => {
  assert.deepEqual(selectionFromValue('2026-12-16', 'single'), { start: '2026-12-16', end: '2026-12-16' });
  assert.deepEqual(selectionFromValue('nope', 'single'), EMPTY_SELECTION);
  assert.deepEqual(selectionFromValue({ start: '2026-12-20', end: '2026-12-18' }, 'range'), { start: '2026-12-18', end: '2026-12-20' });
  assert.deepEqual(selectionFromValue({ start: '2026-12-20' }, 'range'), { start: '2026-12-20', end: null });
  assert.deepEqual(selectionFromValue({ start: 'x', end: '2026-12-20' }, 'range'), EMPTY_SELECTION);
});

test('orderRange sorts two days', () => {
  assert.deepEqual(orderRange('2026-12-20', '2026-12-18'), { start: '2026-12-18', end: '2026-12-20' });
});

test('the plugin definition is valid and its tokens use the calendar prefix', () => {
  const def = validatePlugin(calendar);
  assert.equal(def.name, 'calendar');
  assert.equal(typeof def.setup, 'function');
  assert.ok(Object.keys(def.tokens).every((key) => key.startsWith('calendar-')));
  assert.ok(Object.keys(def.components).includes('calendar'));
});
