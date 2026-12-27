// The graph layout: a left-to-right (right-to-left in RTL) tidy tree of cards, no DOM. Every object or array that is
// open becomes a card: a header (its key and size) and one row per member (key and value; a member that is itself a
// card has its edge start at its row). Only open cards are laid out, and a card lists at most `shown` members at a time,
// so the work is proportional to what is on screen, not to the size of the document.
//
// layoutGraph(model, { open, shown, measure, rtl, … }) → { cards, edges, bounds, truncated, byId }
//   card  { id, index, parent (card index or -1), level, x, y, w, h, header, summary, rows }
//   row   { id, key, text, kind, container, open, y (inside the card), more (hidden members) }
//   edge  { from, to, x1, y1, x2, y2, d }

export const GRAPH_DEFAULTS = Object.freeze({
  rowHeight: 22,
  headerHeight: 28,
  padX: 10,
  padY: 6,
  colGap: 72,
  rowGap: 14,
  minWidth: 140,
  maxWidth: 420,
  maxRows: 40,
  maxCards: 20_000,
  maxText: 48,
});

const summaryOf = (node) => (node.kind === 'array' ? `[${node.children.length}]` : `{${node.children.length}}`);

const cut = (text, max) => {
  if (text.length <= max) return text;
  const chars = Array.from(text);
  return chars.length <= max ? text : `${chars.slice(0, max).join('')}…`;
};

function memberText(node, maxText) {
  if (node.children) return summaryOf(node);
  return node.kind === 'string' ? `"${cut(node.value, maxText)}"` : node.value;
}

/** Lays the open cards out. `measure(text, bold)` returns a width in pixels (the caller measures with the real font). */
export function layoutGraph(model, options) {
  const o = { ...GRAPH_DEFAULTS, ...options };
  const open = options.open ?? new Set();
  const shown = options.shown ?? new Map();
  const nodes = model.nodes;
  const cards = [];
  const byId = new Map();
  let truncated = false;

  const root = nodes[model.root];
  if (!root) return { cards, edges: [], bounds: { x: 0, y: 0, w: 0, h: 0 }, truncated, byId };

  // 1. which cards exist, in document order (a stack keeps it iterative)
  const stack = [{ id: root.id, parent: -1, row: -1 }];
  while (stack.length) {
    const { id, parent, row: rowIndex } = stack.pop();
    if (cards.length >= o.maxCards) { truncated = true; continue; }
    const node = nodes[id];
    const index = cards.length;
    const card = { id, index, parent, rowIndex, level: parent === -1 ? 0 : cards[parent].level + 1, x: 0, y: 0, w: 0, h: 0, header: '', summary: '', rows: [], kids: [] };
    cards.push(card);
    byId.set(id, card);
    if (parent !== -1) cards[parent].kids.push(index);

    card.header = node.parent === -1 ? '$' : typeof node.key === 'number' ? `[${node.key}]` : String(node.key);
    if (!node.children) {
      card.rows.push({ id, key: '', text: memberText(node, o.maxText), kind: node.kind, container: false, open: false, y: 0, more: 0 });
      continue;
    }
    card.summary = summaryOf(node);
    const limit = Math.min(node.children.length, shown.get(id) ?? o.maxRows);
    const childCards = [];
    for (let i = 0; i < limit; i += 1) {
      const child = nodes[node.children[i]];
      const container = Boolean(child.children?.length);
      const isOpen = container && open.has(child.id);
      card.rows.push({
        id: child.id,
        key: typeof child.key === 'number' ? String(child.key) : cut(String(child.key), o.maxText),
        text: memberText(child, o.maxText),
        kind: child.kind,
        container,
        open: isOpen,
        y: 0,
        more: 0,
      });
      if (isOpen) childCards.push({ id: child.id, row: i });
    }
    if (node.children.length > limit) card.rows.push({ id, key: '', text: '', kind: 'more', container: false, open: false, y: 0, more: node.children.length - limit });
    // pushed in reverse so the first member is laid out first
    for (let i = childCards.length - 1; i >= 0; i -= 1) stack.push({ id: childCards[i].id, parent: index, row: childCards[i].row });
  }

  // 2. sizes
  for (const card of cards) {
    let widest = o.measure(card.header, true) + (card.summary ? o.measure(card.summary, false) + o.padX : 0);
    card.rows.forEach((row, i) => {
      row.y = o.headerHeight + o.padY / 2 + i * o.rowHeight;
      const label = row.kind === 'more' ? String(row.more) : `${row.key}${row.key ? ' : ' : ''}${row.text}`;
      widest = Math.max(widest, o.measure(label, false) + (row.container ? 14 : 0));
    });
    card.w = Math.min(o.maxWidth, Math.max(o.minWidth, Math.ceil(widest + o.padX * 2)));
    card.h = o.headerHeight + card.rows.length * o.rowHeight + o.padY;
  }

  // 3. heights of the subtrees (children always have a higher index than their parent, so one backward pass)
  const sub = new Array(cards.length).fill(0);
  for (let i = cards.length - 1; i >= 0; i -= 1) {
    const card = cards[i];
    let total = 0;
    for (const k of card.kids) total += sub[k];
    if (card.kids.length) total += o.rowGap * (card.kids.length - 1);
    card.kidsHeight = total;
    sub[i] = Math.max(card.h, total);
  }

  // 4. positions, forward
  const slot = new Array(cards.length).fill(0);
  const levelWidth = [];
  for (const card of cards) levelWidth[card.level] = Math.max(levelWidth[card.level] ?? 0, card.w);
  const levelX = [];
  let x = 0;
  for (let l = 0; l < levelWidth.length; l += 1) { levelX[l] = x; x += levelWidth[l] + o.colGap; }

  for (const card of cards) {
    const i = card.index;
    card.y = slot[i] + (sub[i] - card.h) / 2;
    let top = slot[i] + (sub[i] - card.kidsHeight) / 2;
    for (const k of card.kids) { slot[k] = top; top += sub[k] + o.rowGap; }
    card.x = o.rtl ? -(levelX[card.level] + card.w) : levelX[card.level];
  }

  // 5. edges, from the member's row to the middle of the child's header
  const edges = [];
  for (const card of cards) {
    if (card.parent === -1) continue;
    const parent = cards[card.parent];
    const row = parent.rows[card.rowIndex];
    const x1 = o.rtl ? parent.x : parent.x + parent.w;
    const y1 = parent.y + row.y + o.rowHeight / 2;
    const x2 = o.rtl ? card.x + card.w : card.x;
    const y2 = card.y + o.headerHeight / 2;
    const dx = (x2 - x1) / 2;
    edges.push({ from: parent.index, to: card.index, x1, y1, x2, y2, d: `M${x1} ${y1}C${x1 + dx} ${y1} ${x2 - dx} ${y2} ${x2} ${y2}` });
  }

  let minX = Infinity; let minY = Infinity; let maxX = -Infinity; let maxY = -Infinity;
  for (const c of cards) { minX = Math.min(minX, c.x); minY = Math.min(minY, c.y); maxX = Math.max(maxX, c.x + c.w); maxY = Math.max(maxY, c.y + c.h); }
  return { cards, edges, bounds: { x: minX, y: minY, w: maxX - minX, h: maxY - minY }, truncated, byId };
}

/** The cards (and edges) that touch a rectangle in graph coordinates: what is worth drawing. */
export function cardsInRect(layout, rect) {
  const { x, y, w, h } = rect;
  const cards = layout.cards.filter((c) => c.x < x + w && c.x + c.w > x && c.y < y + h && c.y + c.h > y);
  const edges = layout.edges.filter((e) => Math.min(e.x1, e.x2) < x + w && Math.max(e.x1, e.x2) > x && Math.min(e.y1, e.y2) < y + h && Math.max(e.y1, e.y2) > y);
  return { cards, edges };
}

/** The scale and offset that fit `bounds` in a view of `width` x `height` with a margin. */
export function fitTransform(bounds, width, height, { margin = 24, maxScale = 1.5, minScale = 0.02 } = {}) {
  if (!bounds.w || !bounds.h || !width || !height) return { scale: 1, tx: width / 2, ty: height / 2 };
  const scale = Math.max(minScale, Math.min(maxScale, (width - margin * 2) / bounds.w, (height - margin * 2) / bounds.h));
  return { scale, tx: (width - bounds.w * scale) / 2 - bounds.x * scale, ty: (height - bounds.h * scale) / 2 - bounds.y * scale };
}

/** Zoom by `factor` keeping the graph point under (px, py) in place. */
export function zoomAt(t, factor, px, py, { minScale = 0.02, maxScale = 4 } = {}) {
  const scale = Math.max(minScale, Math.min(maxScale, t.scale * factor));
  const k = scale / t.scale;
  return { scale, tx: px - (px - t.tx) * k, ty: py - (py - t.ty) * k };
}
