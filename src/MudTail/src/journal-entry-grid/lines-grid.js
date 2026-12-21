// The Document Lines Grid: the Journal Entry Grid's block of records for invoices, bills, orders and stock moves. The same
// keyboard, the same checks as you type, exact sums, and a locked or read-only state; the columns are the page's.
//
//   Tab / Shift+Tab         next / previous field            Insert, Ctrl+Delete   a new row / delete the row
//   Enter, ↓ / ↑            the same field on the next / previous row; Enter on the last row adds one
//   Page Up, Page Down      one block of rows (also Ctrl+↑ / Ctrl+↓)
//   F9 or Alt+↓             the list of the column's codes (items, tax codes, units)       Ctrl+S   save
//
// Net, tax and total come from the columns' roles (see lines-model.js) and are calculated line by line, never typed.

import { commandFor, targetRow, separatorsFor, findAccount } from './model.js';
import {
  normalizeColumns, normalizeLine, emptyLine, isBlankLine, isNumeric, parseCell, scaledText, fromScaled,
  lineAmounts, totalCell, validateLine, validateDocument, documentTotals, lineOutput,
} from './lines-model.js';
import { openLov, escapeHtml } from './lov.js';
import { JOURNAL_EN, LINES_EN } from './messages.js';

const DEFAULT_PAGE = 8;
let instances = 0;

const create = (tag, className, attributes = {}) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  for (const [name, value] of Object.entries(attributes)) if (value !== null && value !== undefined) node.setAttribute(name, value);
  return node;
};

export function createLinesGrid(host, options, emit, ctx) {
  const { mudtail } = ctx;
  const uid = `mud-lines-${++instances}`;
  const decimals = Math.min(8, Math.max(0, Math.trunc(Number(options.decimals ?? 2)) || 0));
  const columns = normalizeColumns(options.columns, { decimals });
  const fallback = { ...JOURNAL_EN, ...LINES_EN };
  const tr = (key, params = {}) => ctx.t(`journal.${key}`, params, fallback[`journal.${key}`]);
  const own = (key, params = {}) => ctx.t(`lines.${key}`, params, LINES_EN[`lines.${key}`]);
  const icon = (name, size = 16) => mudtail.getIconSvg(`journal-${name}`, size);
  const inputColumns = columns.filter((c) => c.type !== 'total');
  const firstTotal = columns.findIndex((c) => c.type === 'total');

  let lists = options.lists && typeof options.lists === 'object' ? { ...options.lists } : {};
  let page = pageSize(options.pageSize);
  let readOnly = Boolean(options.readOnly);
  let posting = false; // the rules that only apply to posting show once Post was pressed
  let dirty = false;
  let current = 0;
  let field = inputColumns[0].key; // the column the cursor is in, kept while moving between rows
  let separators;
  let rows = [];
  let lov = null;
  let els;

  const root = create('section', 'mud-journal mud-journal--lines');

  const column = (key) => columns.find((c) => c.key === key);
  const listOf = (c) => (c.list ? lists[c.list] ?? null : null);

  // ───────── formatting ─────────

  const numberText = (value) => mudtail.formatNumber(value, { useGrouping: false });
  const fixed = (value, places) => mudtail.formatNumber(value, { minimumFractionDigits: places, maximumFractionDigits: places });
  const amountText = (value) => fixed(value, decimals);
  const editText = (n, c) => (n === null ? '' : scaledText(n, c.decimals).replace('.', separators.decimal));
  const errorText = (code, c) => (['number', 'decimals', 'negative', 'tooLarge'].includes(code)
    ? tr(`error.${code}`, { decimals: numberText(c?.decimals ?? decimals) })
    : own(`error.${code}`));
  const problemText = (index, problem) => tr('problem', { line: numberText(index + 1), error: errorText(problem.code, column(problem.key)) });

  // ───────── the frame ─────────

  function build(source) {
    const focused = root.contains(document.activeElement);
    const label = options.label ?? own('label');
    closeLov(false);
    separators = separatorsFor(mudtail.intlLocale());
    root.replaceChildren();
    root.setAttribute('aria-label', label);
    root.style.setProperty('--journal-rows', page);

    const toolbar = create('div', 'mud-journal__toolbar', { role: 'group', 'aria-label': label });
    const button = (command, keys = null, variant = 'outlined') => {
      const name = command === 'lookup' ? own('lookup') : tr(command); // a list of items, tax codes or units, not only accounts
      const b = mudtail.createMudButton({ variant, size: 'small', text: escapeHtml(name), icon: icon(command), onClick: () => run(command) });
      b.dataset.command = command;
      if (keys) { b.setAttribute('aria-keyshortcuts', keys); b.title = `${name} (${keys.replace('Control', 'Ctrl')})`; }
      toolbar.appendChild(b);
      return b;
    };
    const buttons = {
      insert: button('insert', 'Insert'),
      delete: button('delete', 'Control+Delete'),
      lookup: button('lookup', 'F9'),
      save: button('save', 'Control+S', 'filled'),
    };
    if (options.posting !== false) buttons.post = button('post');

    const viewport = create('div', 'mud-journal__viewport');
    const table = create('table', 'mud-journal__table', { 'aria-label': label });
    const head = create('thead');
    const headRow = create('tr');
    const heading = (name, text, c = null) => {
      const th = create('th', `mud-journal__col mud-journal__col--${name}`, { scope: 'col', id: `${uid}-${name}` });
      th.textContent = text;
      if (c?.width) th.style.inlineSize = `calc(var(--mud-journal-unit, 4px) * ${c.width})`;
      if (c && (isNumeric(c) || c.type === 'total')) th.classList.add('mud-journal__col--amount');
      headRow.appendChild(th);
    };
    heading('line', tr('line'));
    for (const c of columns) {
      heading(c.key, c.title, c);
      if (c.showName) heading(`${c.key}-name`, own('name'));
    }
    head.appendChild(headRow);

    const body = create('tbody');
    const foot = create('tfoot');
    const footRow = create('tr');
    const span = firstTotal < 0 ? headRow.children.length : [...headRow.children].findIndex((th) => th.id === `${uid}-${columns[firstTotal].key}`);
    const footLabel = create('th', 'mud-journal__totals-label', { scope: 'row', colspan: String(span) });
    footLabel.textContent = tr('totals');
    footRow.appendChild(footLabel);
    const sums = {};
    columns.forEach((c, i) => {
      if (i < firstTotal || firstTotal < 0) return;
      const td = create('td', 'mud-journal__total');
      sums[c.key] = td;
      footRow.appendChild(td);
    });
    foot.appendChild(footRow);
    table.append(head, body, foot);
    viewport.appendChild(table);

    const summary = create('div', 'mud-journal__balance mud-journal__summary', { role: 'group', 'aria-label': own('total') });
    const part = (name) => {
      const span2 = create('span', 'mud-journal__sum');
      span2.append(`${own(name)} `, create('bdi', 'mud-journal__sum-value', { dir: 'ltr' }));
      summary.appendChild(span2);
      return span2.querySelector('bdi');
    };
    const summaryValues = { net: part('net'), tax: part('tax'), total: part('total') };

    const status = create('div', 'mud-journal__status');
    const message = create('p', 'mud-journal__message', { role: 'status' });
    const record = create('p', 'mud-journal__record');
    status.append(message, record);

    els = { buttons, body, sums, summaryValues, message, record };
    root.append(toolbar, viewport, summary, status);

    rows = source.map(makeRow);
    if (!rows.length && !readOnly) rows.push(makeRow(emptyLine(columns)));
    body.append(...rows.map((r) => r.tr));
    current = Math.max(0, Math.min(current, rows.length - 1));
    renumber();
    rows.forEach(showRow);
    showCurrent();
    showTotals();
    showReadOnly();
    if (focused) focusCell(current);
  }

  // ───────── rows ─────────

  function makeRow(values) {
    const row = { data: values, inputs: {}, errors: {}, cellsOf: {}, found: [] };
    row.tr = create('tr', 'mud-journal__row');
    row.tr.mudJournalRow = row;
    const line = create('th', 'mud-journal__line', { scope: 'row' });
    row.label = create('span', 'mud-journal__number');
    row.lineText = create('span', 'mud-sr-only');
    row.number = create('span');
    row.label.append(row.lineText, row.number);
    row.lock = create('span', 'mud-journal__lock');
    line.append(create('span', 'mud-journal__marker', { 'aria-hidden': 'true' }), row.label, row.lock);
    row.tr.appendChild(line);

    row.names = {};
    row.lovs = {};
    for (const c of columns) {
      if (c.type === 'total') {
        const td = create('td', 'mud-journal__cell mud-journal__cell--computed');
        td.dir = 'ltr';
        row.cellsOf[c.key] = td;
        row.tr.appendChild(td);
        continue;
      }
      const td = create('td', `mud-journal__cell mud-journal__cell--${c.type}`);
      const input = create('input', 'mud-journal__input', { type: 'text', autocomplete: 'off', spellcheck: c.type === 'text' ? null : 'false' });
      input.dataset.field = c.key;
      if (isNumeric(c)) input.inputMode = 'decimal';
      if (c.type !== 'text') input.dir = 'ltr'; // codes and numbers read left to right in Arabic too
      const error = create('span', 'mud-sr-only');
      td.append(input, error);
      if (c.type === 'code' && c.list) {
        const button = create('button', 'mud-journal__lov-button', { type: 'button', tabindex: '-1' }); // keyboard: F9 in the field
        button.innerHTML = icon('lookup', 14);
        button.dataset.field = c.key;
        td.appendChild(button);
        row.lovs[c.key] = button;
      }
      row.inputs[c.key] = input;
      row.errors[c.key] = error;
      row.tr.appendChild(td);
      if (c.showName) {
        row.names[c.key] = create('td', 'mud-journal__cell mud-journal__cell--name');
        row.tr.appendChild(row.names[c.key]);
      }
    }
    return row;
  }

  function renumber() {
    rows.forEach((row, i) => {
      const number = numberText(i + 1);
      row.label.id = `${uid}-line-${i}`;
      row.lineText.textContent = `${tr('line')} `;
      row.number.textContent = number;
      for (const [key, b] of Object.entries(row.lovs)) b.setAttribute('aria-label', `${own('lookup')} ${column(key).title}, ${tr('line')} ${number}`);
      for (const c of inputColumns) {
        row.inputs[c.key].setAttribute('aria-labelledby', `${uid}-${c.key} ${row.label.id}`);
        row.errors[c.key].id = `${uid}-error-${i}-${c.key}`;
        if (row.inputs[c.key].hasAttribute('aria-describedby')) row.inputs[c.key].setAttribute('aria-describedby', row.errors[c.key].id);
      }
    });
  }

  const editable = (row) => !readOnly && !row.data.locked;

  function showRow(row) {
    const { data: d } = row;
    for (const c of inputColumns) {
      const input = row.inputs[c.key];
      input.readOnly = !editable(row);
      if (input === document.activeElement && editable(row)) continue;
      if (isNumeric(c)) input.value = d.typed[c.key] ?? (d.cells[c.key] ? fixed(fromScaled(d.cells[c.key], c.decimals), c.decimals) : '');
      else input.value = d.cells[c.key];
      if (row.lovs[c.key]) row.lovs[c.key].hidden = !editable(row) || !listOf(c);
      if (row.names[c.key]) {
        const item = listOf(c) ? findAccount(listOf(c), d.cells[c.key]) : null;
        row.names[c.key].textContent = item?.name ?? '';
        row.names[c.key].title = row.names[c.key].textContent;
      }
    }
    const amounts = lineAmounts(d, columns, lists);
    for (const c of columns.filter((x) => x.type === 'total')) {
      const n = isBlankLine(d, columns) ? null : totalCell(c, amounts);
      row.cellsOf[c.key].textContent = n === null || n === undefined ? '' : amountText(fromScaled(n, decimals));
    }
    row.tr.classList.toggle('mud-journal__row--locked', d.locked);
    row.lock.innerHTML = d.locked ? `${icon('lock', 13)}<span class="mud-sr-only">${escapeHtml(tr('locked'))}</span>` : '';

    row.found = validateLine(d, columns, { lists, posting });
    for (const c of inputColumns) {
      const problem = row.found.find((e) => e.key === c.key);
      const input = row.inputs[c.key];
      const text = problem ? errorText(problem.code, c) : '';
      row.errors[c.key].textContent = text;
      input.title = text;
      if (problem) {
        input.setAttribute('aria-invalid', 'true');
        input.setAttribute('aria-describedby', row.errors[c.key].id);
      } else {
        input.removeAttribute('aria-invalid');
        input.removeAttribute('aria-describedby');
      }
    }
  }

  function showCurrent() {
    rows.forEach((row, i) => {
      if (i === current) row.tr.setAttribute('aria-current', 'true');
      else row.tr.removeAttribute('aria-current');
    });
    els.record.textContent = tr('record', { current: numberText(rows.length ? current + 1 : 0), count: numberText(rows.length) });
    showRowButtons();
  }

  const codeColumn = () => (column(field)?.type === 'code' && column(field).list ? column(field) : null);

  function showRowButtons() {
    const open = Boolean(rows[current]) && editable(rows[current]);
    els.buttons.delete.disabled = !open;
    els.buttons.lookup.disabled = !open || !codeColumn() || !listOf(codeColumn());
  }

  function showReadOnly() {
    root.classList.toggle('mud-journal--readonly', readOnly);
    for (const name of ['insert', 'save', 'post']) if (els.buttons[name]) els.buttons[name].disabled = readOnly;
    showRowButtons();
  }

  function showTotals() {
    const sums = documentTotals(data(), columns, { lists, decimals });
    els.summaryValues.net.textContent = amountText(sums.net);
    els.summaryValues.tax.textContent = amountText(sums.tax);
    els.summaryValues.total.textContent = amountText(sums.total);
    for (const c of columns) {
      if (els.sums[c.key]) els.sums[c.key].textContent = amountText(c.of === 'tax' ? sums.tax : c.of === 'gross' ? sums.total : sums.net);
    }
    return sums;
  }

  function say(text, tone = 'info') {
    els.message.replaceChildren(text); // a new text node, so the same message is read out again
    els.message.dataset.tone = tone;
  }

  function showProblem() {
    const index = rows[current]?.found.length ? current : rows.findIndex((r) => r.found.length);
    if (index >= 0) say(problemText(index, rows[index].found[0]), 'error');
    else say('');
  }

  // ───────── data ─────────

  const data = () => rows.map((r) => r.data);
  const output = () => data().filter((d) => !isBlankLine(d, columns)).map((d) => lineOutput(d, columns, { lists, decimals }));
  const payload = () => ({ rows: output(), totals: documentTotals(data(), columns, { lists, decimals }) });

  function changed() {
    dirty = true;
    showTotals();
    emit('change', payload());
  }

  /** What choosing an item copies into the line's empty columns: fill: { description: 'name', price: 'price' }. */
  function applyFill(row, c) {
    const item = listOf(c) ? findAccount(listOf(c), row.data.cells[c.key]) : null;
    if (!item) return;
    for (const [target, property] of Object.entries(c.fill)) {
      const t = column(target);
      const value = item[property];
      if (!t || t.type === 'total' || value === null || value === undefined || value === '') continue;
      const empty = isNumeric(t) ? !row.data.cells[target] && !row.data.invalid[target] : !String(row.data.cells[target] ?? '').trim();
      if (!empty) continue;
      if (isNumeric(t)) {
        const { n, error } = parseCell(t, String(value), { decimal: '.', group: '' });
        if (!error) row.data.cells[target] = n || null;
      } else {
        row.data.cells[target] = String(value);
      }
    }
  }

  function setField(row, key, text) {
    const c = column(key);
    const { data: d } = row;
    if (isNumeric(c)) {
      const { n, error } = parseCell(c, text, separators);
      d.cells[key] = n || null;
      delete d.invalid[key];
      delete d.typed[key];
      if (error) { d.invalid[key] = error; d.typed[key] = text; }
    } else {
      d.cells[key] = c.type === 'code' ? text.trim() : text;
      if (c.type === 'code') applyFill(row, c);
    }
    showRow(row);
    if (els.message.dataset.tone === 'error' && !row.found.length) showProblem();
    changed();
  }

  // ───────── moving, adding and deleting ─────────

  function focusCell(index, key = field) {
    if (!rows[index]) return;
    field = key;
    const input = rows[index].inputs[key];
    input.focus({ preventScroll: true });
    input.closest('td').scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }

  function setCurrent(index) {
    if (index === current) return;
    current = index;
    showCurrent();
    showProblem();
    emit('navigate', { index });
  }

  function insertRow(at, values = {}) {
    const row = makeRow(normalizeLine(values, columns));
    const index = Math.max(0, Math.min(at, rows.length));
    els.body.insertBefore(row.tr, rows[index]?.tr ?? null);
    rows.splice(index, 0, row);
    if (index <= current && rows.length > 1) current += 1;
    renumber();
    showRow(row);
    showCurrent();
    return index;
  }

  function removeRow(index) {
    const focused = els.body.contains(document.activeElement);
    const [removed] = rows.splice(index, 1);
    if (!rows.length) {
      rows.push(makeRow(emptyLine(columns)));
      els.body.appendChild(rows[0].tr);
      showRow(rows[0]);
    }
    if (index < current) current -= 1;
    current = Math.min(current, rows.length - 1);
    renumber();
    if (focused) focusCell(current);
    removed.tr.remove();
    showCurrent();
    changed();
  }

  // ───────── commands ─────────

  function run(command) {
    const row = rows[current];
    switch (command) {
      case 'up': case 'down': case 'enter': case 'pageUp': case 'pageDown': {
        const target = targetRow(command, current, rows.length, page);
        if (target !== current) focusCell(target);
        else if (command === 'enter' && !readOnly && row && !isBlankLine(row.data, columns)) run('insert');
        else say(tr(command === 'up' || command === 'pageUp' ? 'firstRow' : 'lastRow'));
        return;
      }
      case 'insert': {
        if (readOnly) { say(own('readOnly'), 'warning'); return; }
        const index = insertRow(current + 1);
        focusCell(index, inputColumns[0].key);
        say(tr('inserted', { line: numberText(index + 1) }));
        return;
      }
      case 'delete': {
        if (!canChange(row)) return;
        const line = numberText(current + 1);
        focusCell(current);
        removeRow(current);
        say(tr('deleted', { line }));
        return;
      }
      case 'lookup': {
        const c = codeColumn();
        if (c && listOf(c) && canChange(row)) openList(row, c);
        return;
      }
      case 'save': save(); return;
      case 'post': post(); return;
      default:
    }
  }

  function canChange(row) {
    if (readOnly) { say(own('readOnly'), 'warning'); return false; }
    if (row?.data.locked) { say(tr('rowLocked', { line: numberText(current + 1) }), 'warning'); return false; }
    return Boolean(row);
  }

  function check(forPosting) {
    if (readOnly) { say(own('readOnly'), 'warning'); return null; }
    posting = forPosting;
    rows.forEach(showRow);
    const result = validateDocument(data(), columns, { lists, decimals, posting });
    if (!result.totals.lines) { say(own('empty'), 'warning'); return null; }
    if (result.valid) return result;
    const refused = own(forPosting ? 'notPosted' : 'notSaved');
    const [first] = result.errors;
    focusCell(first.row, first.key);
    say(`${refused} ${problemText(first.row, first)}`, 'error');
    emit('invalid', { errors: result.errors.map((e) => ({ row: e.row, field: e.key, code: e.code })), totals: result.totals });
    return null;
  }

  function save() {
    if (!check(false)) return false;
    say(tr('saving'));
    emit('save', payload());
    return true;
  }

  function post() {
    if (!check(true)) return false;
    say(tr('posting'));
    emit('post', payload());
    return true;
  }

  function setReadOnly(value) {
    readOnly = Boolean(value);
    if (readOnly) closeLov(false);
    rows.forEach(showRow);
    showReadOnly();
  }

  // ───────── the list of codes ─────────

  function openList(row, c) {
    closeLov(false);
    lov = {
      row,
      handle: openLov({
        root, uid, mudtail, items: listOf(c), typed: row.data.cells[c.key],
        text: (key, params) => (key === 'lov.ok' || key === 'lov.cancel' ? tr(key, params) : own(key, params)),
        onClose: (refocus) => {
          lov = null;
          if (refocus) focusCell(rows.indexOf(row), c.key);
        },
        onChoose: (item) => {
          row.inputs[c.key].value = item.code;
          setField(row, c.key, String(item.code));
          showProblem();
        },
      }),
    };
  }

  function closeLov(refocus) {
    lov?.handle.close(refocus);
  }

  // ───────── events ─────────

  const cellOf = (target) => {
    const row = target.closest?.('.mud-journal__row')?.mudJournalRow;
    return row ? { row, index: rows.indexOf(row), key: target.dataset?.field } : null;
  };

  root.addEventListener('focusin', (e) => {
    const cell = cellOf(e.target);
    if (!cell?.key || !column(cell.key)) return;
    field = cell.key;
    setCurrent(cell.index);
    showRowButtons();
    const c = column(cell.key);
    if (!isNumeric(c)) return;
    const { data: d } = cell.row;
    if (editable(cell.row) && !d.typed[cell.key]) e.target.value = editText(d.cells[cell.key], c);
    e.target.select(); // typing replaces the number
  });

  root.addEventListener('focusout', (e) => {
    const cell = cellOf(e.target);
    if (!cell?.key || cell.index < 0) return;
    queueMicrotask(() => showRow(cell.row)); // once the focus has left: the number, formatted
  });

  root.addEventListener('input', (e) => {
    const cell = cellOf(e.target);
    if (cell?.key && column(cell.key) && editable(cell.row)) setField(cell.row, cell.key, e.target.value);
  });

  root.addEventListener('change', (e) => { if (cellOf(e.target)?.key) showProblem(); });

  root.addEventListener('click', (e) => {
    const cell = cellOf(e.target);
    if (!cell || cell.key) return;
    const button = e.target.closest('.mud-journal__lov-button');
    if (button) { focusCell(cell.index, button.dataset.field); run('lookup'); return; }
    focusCell(cell.index);
  });

  root.addEventListener('keydown', (e) => {
    const command = commandFor(e);
    if (!command || (!cellOf(e.target)?.key && command !== 'save')) return;
    e.preventDefault();
    const once = command === 'save' || command === 'insert' || command === 'delete';
    if (!(e.repeat && once)) run(command);
  });

  // ───────── start, and the handle ─────────

  build((options.rows ?? []).map((r) => normalizeLine(r, columns)));
  host?.appendChild(root);
  const offLocale = ctx.on('locale', () => build(data()));

  return {
    getElement: () => root,
    /** The lines as data, without the blank ones: { id, locked, values: { key: text }, net, tax, total }. */
    getRows: output,
    /** Replaces the lines (a saved document, or [] for a new one). They count as saved. */
    setRows(list) {
      current = 0;
      posting = false;
      dirty = false;
      build((list ?? []).map((r) => normalizeLine(r, columns)));
    },
    addRow(values = {}, index = rows.length) {
      if (readOnly) return null;
      const at = insertRow(index ?? rows.length, values ?? {});
      changed();
      return at;
    },
    deleteRow(index) {
      if (!rows[index] || !editable(rows[index])) return false;
      removeRow(index);
      return true;
    },
    lockRow(index, locked = true) {
      if (!rows[index]) return;
      rows[index].data.locked = Boolean(locked);
      showRow(rows[index]);
      showRowButtons();
    },
    setReadOnly,
    /** Replaces the lists the code columns choose from: { items: [{ code, name, price, … }], … }. */
    setLists(next) {
      closeLov(false);
      lists = next && typeof next === 'object' ? { ...next } : {};
      rows.forEach(showRow);
      showTotals();
      showRowButtons();
    },
    setPageSize(size) { page = pageSize(size); root.style.setProperty('--journal-rows', page); },
    focusRow(index, key = inputColumns[0].key) { focusCell(index, inputColumns.some((c) => c.key === key) ? key : inputColumns[0].key); },
    currentRow: () => current,
    validate: () => validateDocument(data(), columns, { lists, decimals, posting: true }),
    totals: () => documentTotals(data(), columns, { lists, decimals }),
    isDirty: () => dirty,
    save,
    post,
    markSaved(text = null) { dirty = false; say(text ?? tr('saved'), 'success'); },
    markPosted(text = null) { dirty = false; setReadOnly(true); say(text ?? tr('posted'), 'success'); },
    setMessage: (text, tone = 'info') => say(String(text ?? ''), tone),
    dispose() { closeLov(false); offLocale(); root.remove(); },
  };
}

function pageSize(value) {
  const size = Math.trunc(Number(value ?? DEFAULT_PAGE));
  return size >= 1 && size <= 100 ? size : DEFAULT_PAGE;
}
