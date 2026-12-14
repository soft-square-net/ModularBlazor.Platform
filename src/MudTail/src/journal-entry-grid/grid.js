// The Journal Entry Grid: a block of records in the style of an Oracle Forms tabular form. One row per journal line,
// a marker on the current record, a message line, and the keyboard for everything:
//
//   Tab / Shift+Tab         next / previous field (the browser's own order, so the focus is never trapped)
//   Enter, ↓ / ↑            the same field on the next / previous row; Enter on the last row adds one
//   Page Up, Page Down      one block of rows up / down (also Ctrl+↑ / Ctrl+↓)
//   Insert, Ctrl+Delete     a new row under the current one / delete the current row
//   F9 or Alt+↓             the list of accounts
//   Ctrl+S                  save
//
// It is a real <table> of real inputs, each named by its column and its line, so screen readers announce
// "Debit, Line 3". It takes nothing from MudTail's modules: texts, icons and number formats come from the context.

import {
  FIELDS, normalizeRow, isBlank, parseAmount, separatorsFor, findAccount, filterAccounts,
  validateRow, validateEntry, totals, commandFor, targetRow,
} from './model.js';
import { JOURNAL_EN } from './messages.js';

const AMOUNTS = new Set(['debit', 'credit']);
const COLUMNS = { line: 'line', account: 'account', name: 'accountName', description: 'description', debit: 'debit', credit: 'credit' };
const DEFAULT_PAGE = 8;
const LOV_PAGE = 8;
let instances = 0;

const create = (tag, className, attributes = {}) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  for (const [name, value] of Object.entries(attributes)) if (value !== null && value !== undefined) node.setAttribute(name, value);
  return node;
};

export function createJournalGrid(host, options, emit, ctx) {
  const { mudtail } = ctx;
  const uid = `mud-journal-${++instances}`;
  const decimals = Math.min(8, Math.max(0, Math.trunc(Number(options.decimals ?? 2)) || 0));
  const tr = (key, params = {}) => ctx.t(`journal.${key}`, params, JOURNAL_EN[`journal.${key}`]);
  const icon = (name, size = 16) => mudtail.getIconSvg(`journal-${name}`, size);

  let accounts = Array.isArray(options.accounts) ? options.accounts.slice() : null; // null: codes are not checked
  let page = pageSize(options.pageSize);
  let readOnly = Boolean(options.readOnly);
  let posting = false; // the rules that only apply to posting show once Post was pressed
  let dirty = false;
  let current = 0;
  let field = 'account'; // the column the cursor is in, kept while moving between rows
  let separators;
  let rows = []; // [{ data, tr, inputs, errors, found, … }]
  let wasBalanced = false;
  let lov = null; // the open list of accounts: { dialog, row }
  let els;

  const root = create('section', 'mud-journal');

  // ───────── formatting ─────────

  const amountText = (value) => mudtail.formatNumber(value, { minimumFractionDigits: decimals, maximumFractionDigits: decimals });
  const numberText = (value) => mudtail.formatNumber(value, { useGrouping: false });
  /** An amount while it is edited: plain digits and the locale's decimal sign, no grouping. */
  const editText = (value) => (value === null ? '' : value.toFixed(decimals).replace('.', separators.decimal));
  const errorText = (code) => tr(`error.${code}`, { decimals: numberText(decimals) });
  const problemText = (index, code) => tr('problem', { line: numberText(index + 1), error: errorText(code) });

  function balanceText(sums) {
    if (sums.balanced) return tr('balanced');
    if (!sums.debit && !sums.credit) return tr('noAmounts');
    return tr(sums.difference > 0 ? 'debitOver' : 'creditOver', { amount: amountText(Math.abs(sums.difference)) });
  }

  // ───────── the frame ─────────

  /** Draws everything for these rows; also after a language change, when every text and number changes. */
  function build(source) {
    const focused = root.contains(document.activeElement);
    const label = options.label ?? tr('label');
    closeLov(false);
    separators = separatorsFor(mudtail.intlLocale());
    root.replaceChildren();
    root.setAttribute('aria-label', label);
    root.style.setProperty('--journal-rows', page);

    const toolbar = create('div', 'mud-journal__toolbar', { role: 'group', 'aria-label': label });
    const button = (command, keys = null, variant = 'outlined') => {
      const b = mudtail.createMudButton({ variant, size: 'small', text: escapeHtml(tr(command)), icon: icon(command), onClick: () => run(command) });
      b.dataset.command = command;
      if (keys) { b.setAttribute('aria-keyshortcuts', keys); b.title = `${tr(command)} (${keys.replace('Control', 'Ctrl')})`; }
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
    for (const [name, key] of Object.entries(COLUMNS)) {
      const th = create('th', `mud-journal__col mud-journal__col--${name}`, { scope: 'col', id: `${uid}-${name}` });
      th.textContent = tr(key);
      headRow.appendChild(th);
    }
    head.appendChild(headRow);
    const body = create('tbody');
    const foot = create('tfoot');
    const footRow = create('tr');
    const footLabel = create('th', 'mud-journal__totals-label', { scope: 'row', colspan: '4' });
    footLabel.textContent = tr('totals');
    const debit = create('td', 'mud-journal__total');
    const credit = create('td', 'mud-journal__total');
    footRow.append(footLabel, debit, credit);
    foot.appendChild(footRow);
    table.append(head, body, foot);
    viewport.appendChild(table);

    const balance = create('div', 'mud-journal__balance');
    balance.innerHTML = `<span class="mud-journal__balance-icon" aria-hidden="true"></span><span class="mud-journal__balance-text"></span>
      <span class="mud-journal__difference">${escapeHtml(tr('difference'))} <bdi class="mud-journal__difference-value" dir="ltr"></bdi></span>`;

    const status = create('div', 'mud-journal__status');
    const message = create('p', 'mud-journal__message', { role: 'status' });
    const record = create('p', 'mud-journal__record');
    status.append(message, record);
    const live = create('p', 'mud-sr-only', { role: 'status' }); // the balance, said when it changes sides

    els = { buttons, body, debit, credit, balance, message, record, live };
    root.append(toolbar, viewport, balance, status, live);

    rows = source.map(makeRow);
    if (!rows.length && !readOnly) rows.push(makeRow(normalizeRow()));
    body.append(...rows.map((r) => r.tr));
    current = Math.max(0, Math.min(current, rows.length - 1));
    renumber();
    rows.forEach(showRow);
    showCurrent();
    wasBalanced = showTotals().balanced;
    showReadOnly();
    if (focused) focusCell(current);
  }

  // ───────── rows ─────────

  function makeRow(values) {
    const row = { data: values, inputs: {}, errors: {}, found: [] };
    row.tr = create('tr', 'mud-journal__row');
    row.tr.mudJournalRow = row;
    const line = create('th', 'mud-journal__line', { scope: 'row' });
    row.label = create('span', 'mud-journal__number');
    row.lineText = create('span', 'mud-sr-only');
    row.number = create('span');
    row.label.append(row.lineText, row.number);
    row.lock = create('span', 'mud-journal__lock');
    line.append(create('span', 'mud-journal__marker', { 'aria-hidden': 'true' }), row.label, row.lock);

    const cell = (name) => {
      const td = create('td', `mud-journal__cell mud-journal__cell--${name}`);
      const input = create('input', 'mud-journal__input', { type: 'text', autocomplete: 'off', spellcheck: name === 'description' ? null : 'false' });
      input.dataset.field = name;
      if (AMOUNTS.has(name)) input.inputMode = 'decimal';
      if (name !== 'description') input.dir = 'ltr'; // codes and amounts read left to right in Arabic too
      const error = create('span', 'mud-sr-only');
      td.append(input, error);
      row.inputs[name] = input;
      row.errors[name] = error;
      return td;
    };
    const account = cell('account');
    row.lov = create('button', 'mud-journal__lov-button', { type: 'button', tabindex: '-1' }); // keyboard: F9 in the field
    row.lov.innerHTML = icon('lookup', 14);
    account.appendChild(row.lov);
    row.name = create('td', 'mud-journal__cell mud-journal__cell--name');
    row.tr.append(line, account, row.name, cell('description'), cell('debit'), cell('credit'));
    return row;
  }

  function renumber() {
    rows.forEach((row, i) => {
      const number = numberText(i + 1);
      row.label.id = `${uid}-line-${i}`;
      row.lineText.textContent = `${tr('line')} `;
      row.number.textContent = number;
      row.lov.setAttribute('aria-label', `${tr('lookup')}, ${tr('line')} ${number}`);
      for (const name of FIELDS) {
        row.inputs[name].setAttribute('aria-labelledby', `${uid}-${name} ${row.label.id}`);
        row.errors[name].id = `${uid}-error-${i}-${name}`;
        if (row.inputs[name].hasAttribute('aria-describedby')) row.inputs[name].setAttribute('aria-describedby', row.errors[name].id);
      }
    });
  }

  const editable = (row) => !readOnly && !row.data.locked;

  /** Shows a row's values, account name, lock and problems. The field being typed in keeps its text. */
  function showRow(row) {
    const { data: d } = row;
    for (const name of FIELDS) {
      const input = row.inputs[name];
      input.readOnly = !editable(row);
      if (input === document.activeElement && editable(row)) continue;
      input.value = AMOUNTS.has(name) ? (d.typed[name] ?? (d[name] === null ? '' : amountText(d[name]))) : d[name];
    }
    row.name.textContent = accounts ? findAccount(accounts, d.account)?.name ?? '' : d.accountName;
    row.name.title = row.name.textContent;
    row.lov.hidden = !editable(row) || !accounts;
    row.tr.classList.toggle('mud-journal__row--locked', d.locked);
    row.lock.innerHTML = d.locked ? `${icon('lock', 13)}<span class="mud-sr-only">${escapeHtml(tr('locked'))}</span>` : '';

    row.found = validateRow(d, { accounts, posting });
    for (const name of FIELDS) {
      const problem = row.found.find((e) => e.field === name);
      const input = row.inputs[name];
      const text = problem ? errorText(problem.code) : '';
      row.errors[name].textContent = text;
      input.title = text;
      if (problem) {
        input.setAttribute('aria-invalid', 'true');
        input.setAttribute('aria-describedby', row.errors[name].id);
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

  /** Delete and the list of accounts depend on the current row. */
  function showRowButtons() {
    const open = Boolean(rows[current]) && editable(rows[current]);
    els.buttons.delete.disabled = !open;
    els.buttons.lookup.disabled = !open || !accounts;
  }

  function showReadOnly() {
    root.classList.toggle('mud-journal--readonly', readOnly);
    for (const name of ['insert', 'save', 'post']) if (els.buttons[name]) els.buttons[name].disabled = readOnly;
    showRowButtons();
  }

  function showTotals() {
    const sums = totals(data(), { decimals });
    const state = sums.balanced ? 'balanced' : sums.debit || sums.credit ? 'unbalanced' : 'empty';
    const part = (name) => els.balance.querySelector(`.mud-journal__${name}`);
    els.debit.textContent = amountText(sums.debit);
    els.credit.textContent = amountText(sums.credit);
    if (els.balance.dataset.state !== state) part('balance-icon').innerHTML = state === 'empty' ? '' : icon(state, 18);
    els.balance.dataset.state = state;
    part('balance-text').textContent = balanceText(sums);
    part('difference-value').textContent = amountText(Math.abs(sums.difference));
    return sums;
  }

  /** Tells screen readers about the balance once an amount is finished, not on every key. */
  function announceBalance() {
    const sums = totals(data(), { decimals });
    if (sums.balanced !== wasBalanced) els.live.textContent = balanceText(sums);
    wasBalanced = sums.balanced;
  }

  function say(text, tone = 'info') {
    els.message.replaceChildren(text); // a new text node, so the same message is read out again
    els.message.dataset.tone = tone;
  }

  /** The current row's first problem on the message line, else the first one anywhere, else nothing. */
  function showProblem() {
    const index = rows[current]?.found.length ? current : rows.findIndex((r) => r.found.length);
    if (index >= 0) say(problemText(index, rows[index].found[0].code), 'error');
    else say('');
  }

  // ───────── data ─────────

  const data = () => rows.map((r) => r.data);

  /** The rows as plain data for events and getRows(), without the blank ones. */
  function output() {
    return data().filter((d) => !isBlank(d)).map((d) => {
      const account = accounts && findAccount(accounts, d.account);
      return {
        id: d.id,
        account: account ? String(account.code) : d.account, // as the list writes it, whatever digits were typed
        accountName: account ? account.name : d.accountName,
        description: d.description,
        debit: d.debit,
        credit: d.credit,
        locked: d.locked,
      };
    });
  }

  const payload = () => ({ rows: output(), totals: totals(data(), { decimals }) });

  function changed() {
    dirty = true;
    showTotals();
    emit('change', payload());
  }

  function setField(row, name, text) {
    const { data: d } = row;
    if (AMOUNTS.has(name)) {
      const { value, error } = parseAmount(text, { decimals, separators });
      d[name] = value || null;
      delete d.invalid[name];
      delete d.typed[name];
      if (error) { d.invalid[name] = error; d.typed[name] = text; }
    } else if (name === 'account') {
      d.account = text.trim();
      d.accountName = '';
    } else {
      d[name] = text;
    }
    showRow(row);
    // A mistake just put right leaves the message line at once; a new one waits until the field is finished.
    if (els.message.dataset.tone === 'error' && !row.found.length) showProblem();
    changed();
  }

  // ───────── moving, adding and deleting ─────────

  function focusCell(index, name = field) {
    if (!rows[index]) return;
    field = name;
    const input = rows[index].inputs[name];
    // Focus alone centres a far row and cuts its neighbours in half; the nearest edge keeps whole rows in view.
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
    const row = makeRow(normalizeRow(values, { decimals }));
    const index = Math.max(0, Math.min(at, rows.length));
    els.body.insertBefore(row.tr, rows[index]?.tr ?? null);
    rows.splice(index, 0, row);
    if (index <= current && rows.length > 1) current += 1; // the cursor stays on its row until it is moved
    renumber();
    showRow(row);
    showCurrent();
    return index;
  }

  function removeRow(index) {
    const focused = els.body.contains(document.activeElement);
    const [removed] = rows.splice(index, 1);
    if (!rows.length) {
      rows.push(makeRow(normalizeRow()));
      els.body.appendChild(rows[0].tr);
      showRow(rows[0]);
    }
    if (index < current) current -= 1;
    current = Math.min(current, rows.length - 1);
    renumber();
    if (focused) focusCell(current); // before the row goes: removing the focused input would leave the focus nowhere
    removed.tr.remove();
    showCurrent();
    changed();
    announceBalance();
  }

  // ───────── commands ─────────

  function run(command) {
    const row = rows[current];
    switch (command) {
      case 'up': case 'down': case 'enter': case 'pageUp': case 'pageDown': {
        const target = targetRow(command, current, rows.length, page);
        if (target !== current) focusCell(target);
        else if (command === 'enter' && !readOnly && row && !isBlank(row.data)) run('insert');
        else say(tr(command === 'up' || command === 'pageUp' ? 'firstRow' : 'lastRow'));
        return;
      }
      case 'insert': {
        if (readOnly) { say(tr('readOnly'), 'warning'); return; }
        const index = insertRow(current + 1);
        focusCell(index, 'account');
        say(tr('inserted', { line: numberText(index + 1) }));
        return;
      }
      case 'delete': {
        if (!canChange(row)) return;
        const line = numberText(current + 1);
        focusCell(current); // from the toolbar too: the cursor goes on in the grid
        removeRow(current);
        say(tr('deleted', { line }));
        return;
      }
      case 'lookup':
        if (accounts && canChange(row)) openLov(row);
        return;
      case 'save': save(); return;
      case 'post': post(); return;
      default:
    }
  }

  /** True when the row can be changed; otherwise the message line says why not. */
  function canChange(row) {
    if (readOnly) { say(tr('readOnly'), 'warning'); return false; }
    if (row?.data.locked) { say(tr('rowLocked', { line: numberText(current + 1) }), 'warning'); return false; }
    return Boolean(row);
  }

  /** Checks the entry. With a problem it goes to the first one, says it, raises 'invalid' and returns null. */
  function check(forPosting) {
    if (readOnly) { say(tr('readOnly'), 'warning'); return null; }
    posting = forPosting;
    rows.forEach(showRow);
    const result = validateEntry(data(), { accounts, decimals, posting });
    if (!result.totals.lines) { say(tr('empty'), 'warning'); return null; }
    if (result.valid && (!forPosting || result.canPost)) return result;
    const refused = tr(forPosting ? 'notPosted' : 'notSaved');
    const [first] = result.errors;
    if (first) focusCell(first.row, first.field);
    say(`${refused} ${first ? problemText(first.row, first.code) : balanceText(result.totals)}`, 'error');
    emit('invalid', { errors: result.errors, totals: result.totals });
    return null;
  }

  // Save takes an entry that does not balance yet (a draft); Post does not.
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

  // ───────── the list of accounts ─────────

  function openLov(row) {
    closeLov(false);
    const dialog = create('dialog', 'mud-journal__lov', { 'aria-labelledby': `${uid}-lov-title` });
    const label = escapeHtml(tr('lov.find'));
    dialog.innerHTML = `
      <h2 class="mud-journal__lov-title" id="${uid}-lov-title">${escapeHtml(tr('lov.title'))}</h2>
      <input type="text" class="mud-journal__lov-find" role="combobox" autocomplete="off" spellcheck="false" aria-expanded="true"
        aria-autocomplete="list" aria-controls="${uid}-lov-list" aria-label="${label}" placeholder="${label}">
      <ul class="mud-journal__lov-list" role="listbox" id="${uid}-lov-list" aria-label="${escapeHtml(tr('lov.title'))}"></ul>
      <p class="mud-journal__lov-count" role="status"></p>
      <div class="mud-journal__lov-actions"></div>`;
    const find = dialog.querySelector('input');
    const list = dialog.querySelector('ul');
    const count = dialog.querySelector('.mud-journal__lov-count');
    let matches = [];
    let active = 0;

    const mark = (index) => {
      active = Math.max(0, Math.min(index, matches.length - 1));
      [...list.children].forEach((li, i) => li.setAttribute('aria-selected', String(i === active)));
      const chosen = list.children[active];
      if (chosen) {
        find.setAttribute('aria-activedescendant', chosen.id);
        chosen.scrollIntoView({ block: 'nearest' });
      } else {
        find.removeAttribute('aria-activedescendant');
      }
    };
    const search = () => {
      matches = filterAccounts(accounts, find.value);
      list.replaceChildren(...matches.map((account, i) => {
        const li = create('li', 'mud-journal__lov-option', { role: 'option', id: `${uid}-lov-${i}` });
        const code = create('span', 'mud-journal__lov-code', { dir: 'ltr' });
        code.textContent = account.code;
        const name = create('span', 'mud-journal__lov-name');
        name.textContent = account.name;
        li.append(code, ' ', name);
        return li;
      }));
      count.textContent = matches.length ? tr('lov.count', { count: matches.length }) : tr('lov.none');
      mark(0);
    };
    const choose = () => {
      const account = matches[active];
      if (!account) return;
      closeLov(true);
      row.inputs.account.value = account.code; // it has the focus, so showRow leaves its text alone
      setField(row, 'account', String(account.code));
      showProblem();
    };
    const button = (key, variant, onClick) => mudtail.createMudButton({ variant, size: 'small', text: escapeHtml(tr(key)), onClick });
    dialog.querySelector('.mud-journal__lov-actions').append(
      button('lov.cancel', 'text', () => closeLov(true)),
      button('lov.ok', 'filled', choose),
    );

    find.addEventListener('input', search);
    list.addEventListener('mousedown', (e) => e.preventDefault()); // the find field keeps the focus
    list.addEventListener('click', (e) => {
      const index = [...list.children].indexOf(e.target.closest('li'));
      if (index >= 0) mark(index);
    });
    list.addEventListener('dblclick', (e) => { if (e.target.closest('li')) choose(); });
    dialog.addEventListener('cancel', (e) => { e.preventDefault(); closeLov(true); });
    dialog.addEventListener('keydown', (e) => {
      e.stopPropagation(); // these are not the grid's keys
      const command = commandFor(e);
      if (command === 'save') e.preventDefault(); // not the browser's "save page"
      if (e.target !== find) return;
      const to = { up: active - 1, down: active + 1, pageUp: active - LOV_PAGE, pageDown: active + LOV_PAGE }[command];
      if (to !== undefined) { e.preventDefault(); mark(to); }
      if (command === 'enter') { e.preventDefault(); choose(); }
    });

    const account = findAccount(accounts, row.data.account);
    find.value = account ? '' : row.data.account; // a code that is not in the list starts the search
    lov = { dialog, row };
    root.appendChild(dialog);
    dialog.showModal();
    search();
    if (account) mark(matches.indexOf(account));
    find.focus();
    find.select();
  }

  function closeLov(refocus) {
    if (!lov) return;
    const { dialog, row } = lov;
    lov = null;
    dialog.close();
    dialog.remove();
    if (refocus) focusCell(rows.indexOf(row), 'account');
  }

  // ───────── events ─────────

  const cellOf = (target) => {
    const row = target.closest?.('.mud-journal__row')?.mudJournalRow;
    return row ? { row, index: rows.indexOf(row), name: target.dataset?.field } : null;
  };

  root.addEventListener('focusin', (e) => {
    const cell = cellOf(e.target);
    if (!cell?.name) return;
    field = cell.name;
    setCurrent(cell.index);
    if (!AMOUNTS.has(cell.name)) return;
    const { data: d } = cell.row;
    if (editable(cell.row) && !d.typed[cell.name]) e.target.value = editText(d[cell.name]);
    e.target.select(); // typing replaces the amount
  });

  root.addEventListener('focusout', (e) => {
    const cell = cellOf(e.target);
    if (!cell?.name || cell.index < 0) return;
    queueMicrotask(() => showRow(cell.row)); // once the focus has left: the amount, formatted
    if (AMOUNTS.has(cell.name)) announceBalance();
  });

  root.addEventListener('input', (e) => {
    const cell = cellOf(e.target);
    if (cell?.name && editable(cell.row)) setField(cell.row, cell.name, e.target.value);
  });

  // The message waits until the field is finished: half an account code is not a mistake yet.
  root.addEventListener('change', (e) => { if (cellOf(e.target)?.name) showProblem(); });

  root.addEventListener('click', (e) => {
    const cell = cellOf(e.target);
    if (!cell || cell.name) return;
    if (e.target.closest('.mud-journal__lov-button')) { focusCell(cell.index, 'account'); run('lookup'); return; }
    focusCell(cell.index); // a click beside the fields makes the row current
  });

  root.addEventListener('keydown', (e) => {
    const command = commandFor(e);
    // On a toolbar button, Enter and the arrows are the button's own; only Ctrl+S works everywhere in the grid.
    if (!command || (!cellOf(e.target)?.name && command !== 'save')) return;
    e.preventDefault();
    const once = command === 'save' || command === 'insert' || command === 'delete';
    if (!(e.repeat && once)) run(command);
  });

  // ───────── start, and the handle ─────────

  build((options.rows ?? []).map((r) => normalizeRow(r, { decimals })));
  host?.appendChild(root);
  const offLocale = ctx.on('locale', () => build(data()));

  return {
    getElement: () => root,
    /** The rows as data, without the blank ones. Amounts are numbers or null. */
    getRows: output,
    /** Replaces the rows (a saved entry, or [] for a new one). They count as saved. */
    setRows(list) {
      current = 0;
      posting = false;
      dirty = false;
      build((list ?? []).map((r) => normalizeRow(r, { decimals })));
    },
    /** Adds a row at an index (default: the end). Returns its index, or null in a read-only entry. */
    addRow(values = {}, index = rows.length) {
      if (readOnly) return null;
      const at = insertRow(index ?? rows.length, values ?? {});
      changed();
      return at;
    },
    /** Deletes a row. False for a locked row, a read-only entry or an index that does not exist. */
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
    setAccounts(list) {
      closeLov(false);
      accounts = Array.isArray(list) ? list.slice() : null;
      rows.forEach(showRow);
      showRowButtons();
    },
    setPageSize(size) { page = pageSize(size); root.style.setProperty('--journal-rows', page); },
    focusRow(index, name = 'account') { focusCell(index, FIELDS.includes(name) ? name : 'account'); },
    currentRow: () => current,
    /** { valid, errors, totals, canPost } by the posting rules, without changing what is on screen. */
    validate: () => validateEntry(data(), { accounts, decimals, posting: true }),
    totals: () => totals(data(), { decimals }),
    isDirty: () => dirty,
    /** Ctrl+S and the Post button. True when 'save' / 'post' was raised, false when the entry was refused. */
    save,
    post,
    /** Call these when your server has answered. A posted entry becomes read-only. */
    markSaved(text = null) { dirty = false; say(text ?? tr('saved'), 'success'); },
    markPosted(text = null) { dirty = false; setReadOnly(true); say(text ?? tr('posted'), 'success'); },
    /** The message line, e.g. a server's refusal. tone: 'info', 'success', 'warning' or 'error'. */
    setMessage: (text, tone = 'info') => say(String(text ?? ''), tone),
    dispose() { closeLov(false); offLocale(); root.remove(); },
  };
}

function pageSize(value) {
  const size = Math.trunc(Number(value ?? DEFAULT_PAGE));
  return size >= 1 && size <= 100 ? size : DEFAULT_PAGE;
}

function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
