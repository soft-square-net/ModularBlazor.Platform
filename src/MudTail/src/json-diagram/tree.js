// The tree view: a WAI-ARIA tree of the visible rows, drawn in a window (only the rows on screen exist), so a document
// of tens of thousands of nodes scrolls as smoothly as a small one. The focus stays on the tree element and
// aria-activedescendant names the current row, the pattern for a virtualised tree. Left and Right swap in right-to-left.
// Everything shown is set with textContent, never as HTML.

import { visibleRows, truncateText } from './model.js';

const OVERSCAN = 6;
const FALLBACK_ROW = 28;

const el = (tag, className, text) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
};

/**
 * createTree(host, { tr, emit, maxStringLength, showArrayLengths })
 * Returns { setModel, setExpanded, expandedIds, toggle, select, revealNode, setMatches, setCurrentMatch, refresh, dispose, … }.
 */
export function createTree(host, options) {
  const { tr, emit } = options;
  const maxString = options.maxStringLength ?? 80;
  const showLengths = options.showArrayLengths !== false;
  const uid = `mud-json-tree-${++createTree.count}`;

  const view = el('div', 'mud-json__tree');
  view.setAttribute('role', 'tree');
  view.setAttribute('aria-label', tr('tree', {}, 'JSON tree'));
  view.tabIndex = 0;
  const spacer = el('div', 'mud-json__spacer');
  view.append(spacer);
  host.append(view);

  let model = null;
  let expanded = new Set();
  let rows = [];
  let rowOf = new Map(); // node id → row index
  let rowHeight = FALLBACK_ROW;
  let activeId = -1;
  let selectedId = -1;
  let matches = new Set();
  let currentMatch = -1;
  const live = new Map(); // node id → row element, for the rows drawn now
  let frame = 0;
  let disposed = false;

  const rtl = () => getComputedStyle(view).direction === 'rtl';

  function measureRow() {
    const probe = el('div', 'mud-json__row', 'M');
    probe.style.visibility = 'hidden';
    probe.style.position = 'absolute';
    view.append(probe);
    const h = probe.getBoundingClientRect().height;
    probe.remove();
    if (h > 8) rowHeight = h;
  }

  function rebuildRows() {
    rows = model ? visibleRows(model, expanded) : [];
    rowOf = new Map();
    for (let i = 0; i < rows.length; i += 1) rowOf.set(rows[i], i);
    spacer.style.blockSize = `${rows.length * rowHeight}px`;
  }

  function valueText(node) {
    if (node.kind === 'string') {
      const { text, truncated } = truncateText(node.value, maxString);
      return { text: `"${text}"${truncated ? '…' : ''}`, title: truncated ? node.value : null };
    }
    return { text: node.value, title: null };
  }

  function rowElement(id, index) {
    const node = model.nodes[id];
    const row = el('div', 'mud-json__row');
    row.id = `${uid}-${id}`;
    row.setAttribute('role', 'treeitem');
    row.dataset.id = String(id);
    row.setAttribute('aria-level', String(node.depth + 1));
    if (node.parent !== -1) {
      row.setAttribute('aria-posinset', String(node.index + 1));
      row.setAttribute('aria-setsize', String(model.nodes[node.parent].children.length));
    }
    row.style.insetBlockStart = `${index * rowHeight}px`;
    row.style.blockSize = `${rowHeight}px`;
    row.style.setProperty('--depth', String(node.depth));

    const open = node.children?.length > 0;
    const twist = el('span', open ? 'mud-json__twist' : 'mud-json__twist mud-json__twist--leaf');
    twist.setAttribute('aria-hidden', 'true');
    row.append(twist);

    if (node.parent !== -1) {
      const key = el('bdi', typeof node.key === 'number' ? 'mud-json__key mud-json__key--index' : 'mud-json__key', String(node.key));
      row.append(key, el('span', 'mud-json__colon', ':'));
    }
    if (node.children) {
      const count = node.children.length;
      const summary = node.kind === 'array' ? (showLengths ? `[${count}]` : '[ ]') : (showLengths ? `{${count}}` : '{ }');
      const span = el('span', 'mud-json__sum', summary);
      span.setAttribute('aria-label', tr(node.kind, { count }, node.kind === 'array' ? 'array, {count} items' : 'object, {count} keys'));
      row.append(span);
    } else {
      const { text, title } = valueText(node);
      const v = el('bdi', `mud-json__v mud-json__v--${node.kind}`, text);
      if (title) v.title = title;
      row.append(v);
    }
    paint(row, id);
    return row;
  }

  function paint(row, id) {
    const node = model.nodes[id];
    if (node.children?.length) row.setAttribute('aria-expanded', String(expanded.has(id)));
    else row.removeAttribute('aria-expanded');
    row.setAttribute('aria-selected', String(id === selectedId));
    row.classList.toggle('mud-json__row--selected', id === selectedId);
    row.classList.toggle('mud-json__row--active', id === activeId);
    row.classList.toggle('mud-json__row--match', matches.has(id));
    row.classList.toggle('mud-json__row--current', id === currentMatch);
  }

  function render() {
    frame = 0;
    if (disposed || !model) return;
    const top = view.scrollTop;
    const first = Math.max(0, Math.floor(top / rowHeight) - OVERSCAN);
    const last = Math.min(rows.length - 1, Math.ceil((top + view.clientHeight) / rowHeight) + OVERSCAN);
    const want = new Set();
    for (let i = first; i <= last; i += 1) want.add(rows[i]);
    for (const [id, row] of live) if (!want.has(id)) { row.remove(); live.delete(id); }
    for (let i = first; i <= last; i += 1) {
      const id = rows[i];
      if (!live.has(id)) { const row = rowElement(id, i); live.set(id, row); spacer.append(row); }
    }
    if (activeId !== -1 && live.has(activeId)) view.setAttribute('aria-activedescendant', live.get(activeId).id);
    else view.removeAttribute('aria-activedescendant');
  }

  const schedule = () => { if (!frame && !disposed) frame = requestAnimationFrame(render); };

  /** Draws everything again (after the rows changed); `keep` keeps the scroll position. */
  function refresh() {
    for (const row of live.values()) row.remove();
    live.clear();
    rebuildRows();
    render();
  }

  function repaint() { for (const [id, row] of live) paint(row, id); }

  function scrollToRow(index) {
    const top = index * rowHeight;
    if (top < view.scrollTop) view.scrollTop = top;
    else if (top + rowHeight > view.scrollTop + view.clientHeight) view.scrollTop = top + rowHeight - view.clientHeight;
    render();
  }

  function setActive(id, { scroll = true } = {}) {
    activeId = id;
    if (scroll && rowOf.has(id)) scrollToRow(rowOf.get(id)); else render();
    repaint();
  }

  function select(id, { focus = false } = {}) {
    if (!model || id < 0 || id >= model.nodes.length) return;
    selectedId = id;
    setActive(id);
    if (focus) view.focus({ preventScroll: true });
    emit('select', { id });
  }

  function toggle(id, open) {
    const node = model.nodes[id];
    if (!node?.children?.length) return;
    const want = open ?? !expanded.has(id);
    if (want === expanded.has(id)) return;
    if (want) expanded.add(id); else {
      expanded.delete(id);
      // Hiding the rows that held the active or selected node moves them up to the container.
      if (activeId > id && activeId < node.end) activeId = id;
      if (selectedId > id && selectedId < node.end) { selectedId = id; emit('select', { id }); }
    }
    refresh();
    repaint();
    emit('toggle', { id, expanded: want });
  }

  /** Opens every container above a node so its row exists. */
  function revealNode(id) {
    let changed = false;
    for (let p = model.nodes[id].parent; p !== -1; p = model.nodes[p].parent) if (!expanded.has(p)) { expanded.add(p); changed = true; }
    if (changed) refresh();
    if (rowOf.has(id)) scrollToRow(rowOf.get(id));
  }

  // ───────── input ─────────

  view.addEventListener('scroll', schedule, { passive: true });

  view.addEventListener('click', (event) => {
    const row = event.target.closest?.('.mud-json__row');
    if (!row || !model) return;
    const id = Number(row.dataset.id);
    select(id, { focus: true });
    if (event.target.closest('.mud-json__twist') && !event.target.closest('.mud-json__twist--leaf')) toggle(id);
  });
  view.addEventListener('dblclick', (event) => {
    const row = event.target.closest?.('.mud-json__row');
    if (row && model) toggle(Number(row.dataset.id));
  });

  view.addEventListener('focus', () => {
    if (model && activeId === -1 && rows.length) setActive(selectedId !== -1 ? selectedId : rows[0], { scroll: false });
  });

  view.addEventListener('keydown', (event) => {
    if (!model || !rows.length || event.altKey || event.ctrlKey || event.metaKey) return;
    const index = rowOf.has(activeId) ? rowOf.get(activeId) : 0;
    const node = model.nodes[rows[index]];
    const forward = rtl() ? 'ArrowLeft' : 'ArrowRight';
    const back = rtl() ? 'ArrowRight' : 'ArrowLeft';
    const go = (i) => { const id = rows[Math.max(0, Math.min(rows.length - 1, i))]; select(id); };
    switch (event.key) {
      case 'ArrowDown': go(index + 1); break;
      case 'ArrowUp': go(index - 1); break;
      case 'PageDown': go(index + Math.max(1, Math.floor(view.clientHeight / rowHeight) - 1)); break;
      case 'PageUp': go(index - Math.max(1, Math.floor(view.clientHeight / rowHeight) - 1)); break;
      case 'Home': go(0); break;
      case 'End': go(rows.length - 1); break;
      case forward:
        if (node.children?.length && !expanded.has(node.id)) toggle(node.id, true);
        else if (node.children?.length) go(index + 1);
        break;
      case back:
        if (node.children?.length && expanded.has(node.id)) toggle(node.id, false);
        else if (node.parent !== -1) select(node.parent);
        break;
      case 'Enter':
      case ' ':
        select(node.id);
        toggle(node.id);
        break;
      case '*':
        for (let i = node.id; i < node.end; i += 1) if (model.nodes[i].children?.length) expanded.add(i);
        refresh();
        repaint();
        break;
      default: return;
    }
    event.preventDefault();
  });

  const resize = typeof ResizeObserver === 'function' ? new ResizeObserver(() => { measureRow(); rebuildRows(); schedule(); }) : null;
  resize?.observe(view);

  return {
    element: view,
    setModel(next, { expand } = {}) {
      model = next;
      expanded = expand ?? new Set();
      selectedId = -1;
      activeId = -1;
      matches = new Set();
      currentMatch = -1;
      measureRow();
      view.scrollTop = 0;
      refresh();
      view.setAttribute('aria-busy', 'false');
    },
    setExpanded(ids) { expanded = new Set(ids); refresh(); repaint(); },
    expandedIds: () => expanded,
    toggle,
    select,
    revealNode,
    selectedId: () => selectedId,
    setMatches(ids, current = -1) {
      matches = new Set(ids);
      currentMatch = current;
      repaint();
    },
    setCurrentMatch(id) {
      currentMatch = id;
      repaint();
    },
    refresh() { refresh(); repaint(); },
    rowCount: () => rows.length,
    renderedCount: () => live.size,
    focus: () => view.focus(),
    dispose() {
      disposed = true;
      if (frame) cancelAnimationFrame(frame);
      resize?.disconnect();
      view.remove();
      live.clear();
    },
  };
}
createTree.count = 0;
