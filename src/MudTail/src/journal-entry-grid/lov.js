// The list of values both grids open with F9: a modal dialog with a find field and a list, driven from the keyboard.
// It does not know what the items are beyond { code, name }; the grid decides what choosing one means.

import { commandFor, filterAccounts, findAccount } from './model.js';

const LOV_PAGE = 8;

const create = (tag, className, attributes = {}) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  for (const [name, value] of Object.entries(attributes)) if (value !== null && value !== undefined) node.setAttribute(name, value);
  return node;
};

export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}

/**
 * Opens the list inside `root`. text(name, params) gives the dialog's texts: lov.title, lov.find, lov.none, lov.count,
 * lov.ok and lov.cancel. `typed` is the code in the field now: a code that is in the list is marked, any other starts
 * the search. onChoose(item) runs after the dialog has closed; onClose(refocus) after any closing, refocus telling the
 * grid to put the cursor back. Returns { close(refocus) }.
 */
export function openLov({ root, uid, mudtail, text, items, typed, onChoose, onClose }) {
  const dialog = create('dialog', 'mud-journal__lov', { 'aria-labelledby': `${uid}-lov-title` });
  const label = escapeHtml(text('lov.find'));
  dialog.innerHTML = `
      <h2 class="mud-journal__lov-title" id="${uid}-lov-title">${escapeHtml(text('lov.title'))}</h2>
      <input type="text" class="mud-journal__lov-find" role="combobox" autocomplete="off" spellcheck="false" aria-expanded="true"
        aria-autocomplete="list" aria-controls="${uid}-lov-list" aria-label="${label}" placeholder="${label}">
      <ul class="mud-journal__lov-list" role="listbox" id="${uid}-lov-list" aria-label="${escapeHtml(text('lov.title'))}"></ul>
      <p class="mud-journal__lov-count" role="status"></p>
      <div class="mud-journal__lov-actions"></div>`;
  const find = dialog.querySelector('input');
  const list = dialog.querySelector('ul');
  const count = dialog.querySelector('.mud-journal__lov-count');
  let matches = [];
  let active = 0;
  let closed = false;

  const close = (refocus) => {
    if (closed) return;
    closed = true;
    dialog.close();
    dialog.remove();
    onClose?.(refocus);
  };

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
    matches = filterAccounts(items, find.value);
    list.replaceChildren(...matches.map((item, i) => {
      const li = create('li', 'mud-journal__lov-option', { role: 'option', id: `${uid}-lov-${i}` });
      const code = create('span', 'mud-journal__lov-code', { dir: 'ltr' });
      code.textContent = item.code;
      const name = create('span', 'mud-journal__lov-name');
      name.textContent = item.name;
      li.append(code, ' ', name);
      return li;
    }));
    count.textContent = matches.length ? text('lov.count', { count: matches.length }) : text('lov.none');
    mark(0);
  };
  const choose = () => {
    const item = matches[active];
    if (!item) return;
    close(true);
    onChoose(item);
  };
  const button = (key, variant, onClick) => mudtail.createMudButton({ variant, size: 'small', text: escapeHtml(text(key)), onClick });
  dialog.querySelector('.mud-journal__lov-actions').append(
    button('lov.cancel', 'text', () => close(true)),
    button('lov.ok', 'filled', choose),
  );

  find.addEventListener('input', search);
  list.addEventListener('mousedown', (e) => e.preventDefault()); // the find field keeps the focus
  list.addEventListener('click', (e) => {
    const index = [...list.children].indexOf(e.target.closest('li'));
    if (index >= 0) mark(index);
  });
  list.addEventListener('dblclick', (e) => { if (e.target.closest('li')) choose(); });
  dialog.addEventListener('cancel', (e) => { e.preventDefault(); close(true); });
  dialog.addEventListener('keydown', (e) => {
    e.stopPropagation(); // these are not the grid's keys
    const command = commandFor(e);
    if (command === 'save') e.preventDefault(); // not the browser's "save page"
    if (e.target !== find) return;
    const to = { up: active - 1, down: active + 1, pageUp: active - LOV_PAGE, pageDown: active + LOV_PAGE }[command];
    if (to !== undefined) { e.preventDefault(); mark(to); }
    if (command === 'enter') { e.preventDefault(); choose(); }
  });

  const known = findAccount(items, typed);
  find.value = known ? '' : typed ?? '';
  root.appendChild(dialog);
  dialog.showModal();
  search();
  if (known) mark(matches.indexOf(known));
  find.focus();
  find.select();
  return { close };
}
