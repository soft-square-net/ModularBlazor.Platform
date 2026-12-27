// The graph view: the cards of layout.js drawn as inline SVG, with zoom and pan (wheel, drag, pinch, keys), a minimap
// and only the cards that touch the view in the page (a document with thousands of open cards stays smooth). Text is
// measured with the real font on a canvas, so Arabic widths (shaping, joined letters) are right. Everything shown is
// set with textContent or setAttribute, never as HTML. In right-to-left the layout is mirrored and the text anchors swap.

import { layoutGraph, cardsInRect, fitTransform, zoomAt, GRAPH_DEFAULTS } from './layout.js';

const NS = 'http://www.w3.org/2000/svg';
const FAR = 0.3; // below this scale the cards are plain blocks (no rows, no text)
const MINIMAP = { w: 168, h: 112 };

const svg = (tag, attrs = {}, text) => {
  const node = document.createElementNS(NS, tag);
  for (const [k, v] of Object.entries(attrs)) node.setAttribute(k, String(v));
  if (text !== undefined) node.textContent = text;
  return node;
};
const html = (tag, className, text) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
};

/** createGraph(host, { tr, emit, maxCards, maxRows }) → the graph view's handle. */
export function createGraph(host, options) {
  const { tr, emit } = options;
  const maxCards = options.maxCards ?? GRAPH_DEFAULTS.maxCards;
  const maxRows = options.maxRows ?? GRAPH_DEFAULTS.maxRows;

  const wrap = html('div', 'mud-json__graph');
  wrap.tabIndex = 0;
  const canvas = svg('svg', { class: 'mud-json__svg', role: 'img', 'aria-label': tr('graph', { nodes: 0 }, 'JSON diagram') });
  const edgesLayer = svg('g', { class: 'mud-json__edges' });
  const cardsLayer = svg('g', { class: 'mud-json__cards' });
  const world = svg('g', { class: 'mud-json__world' });
  world.append(edgesLayer, cardsLayer);
  canvas.append(world);

  const controls = html('div', 'mud-json__zoom');
  const button = (label, glyph) => {
    const b = html('button', 'mud-json__btn mud-json__btn--icon', glyph);
    b.type = 'button';
    b.setAttribute('aria-label', label);
    b.title = label;
    return b;
  };
  const zoomIn = button(tr('zoomIn'), '+');
  const zoomOut = button(tr('zoomOut'), '−');
  const fitBtn = button(tr('fit'), '⤢');
  controls.append(zoomIn, zoomOut, fitBtn);
  const mini = html('canvas', 'mud-json__minimap');
  mini.width = MINIMAP.w;
  mini.height = MINIMAP.h;
  mini.setAttribute('aria-hidden', 'true');
  wrap.append(canvas, controls, mini);
  host.append(wrap);

  let model = null;
  let layout = null;
  let open = new Set();
  let shown = new Map();
  let t = { scale: 1, tx: 0, ty: 0 };
  let W = 0;
  let H = 0;
  let selectedId = -1;
  let matches = new Set();
  let currentMatch = -1;
  let far = false;
  let frame = 0;
  let disposed = false;
  let measureCtx = null;
  const widths = new Map();
  const live = new Map(); // card id → <g>
  const liveEdges = new Map(); // child card id → <path>

  const rtl = () => getComputedStyle(wrap).direction === 'rtl';

  // ───────── measuring ─────────

  function measureSetup() {
    const style = getComputedStyle(wrap);
    const size = parseFloat(style.fontSize) || 13;
    measureCtx = measureCtx ?? document.createElement('canvas').getContext('2d');
    measureCtx.fontKerning = 'normal';
    return { family: style.fontFamily, size };
  }
  function makeMeasure() {
    const { family, size } = measureSetup();
    widths.clear();
    return (text, bold) => {
      const key = (bold ? 'b' : 'n') + text;
      let w = widths.get(key);
      if (w === undefined) {
        measureCtx.font = `${bold ? 600 : 400} ${size}px ${family}`;
        w = measureCtx.measureText(text).width;
        widths.set(key, w);
      }
      return w;
    };
  }

  // ───────── layout and drawing ─────────

  function relayout() {
    if (!model) return;
    layout = layoutGraph(model, { open, shown, measure: makeMeasure(), rtl: rtl(), maxCards, maxRows });
    if (layout.truncated) emit('limit', { limit: 'graph', max: maxCards });
    for (const g of live.values()) g.remove();
    for (const p of liveEdges.values()) p.remove();
    live.clear();
    liveEdges.clear();
    canvas.setAttribute('aria-label', tr('graph', { nodes: model.nodes.length }, 'JSON diagram'));
    draw();
  }

  function cardElement(card) {
    const g = svg('g', { class: 'mud-json__card', 'data-id': card.id, transform: `translate(${card.x} ${card.y})` });
    const node = model.nodes[card.id];
    g.classList.toggle('mud-json__card--root', node.parent === -1);
    g.append(svg('rect', { class: 'mud-json__card-bg', width: card.w, height: card.h, rx: 6 }));
    if (far) return g;
    const r = rtl();
    const pad = GRAPH_DEFAULTS.padX;
    const startX = r ? card.w - pad : pad; // the inline start edge of the card, in card coordinates
    const endX = r ? pad : card.w - pad;
    const dir = r ? 'rtl' : 'ltr';
    // SVG's text-anchor follows the text's own direction (start = the right edge of an rtl text), so the anchor is
    // worked out from the physical edge the text sits on and the direction it is written in.
    // Numbers, true/false/null and the {n} and [n] sizes are code: they read left to right, braces unmirrored, even on an Arabic page.
    const text = (cls, x, y, edge, value, code = false) => {
      const textDir = code ? 'ltr' : dir;
      const anchor = edge === 'middle' ? 'middle' : (edge === 'left') === (textDir === 'ltr') ? 'start' : 'end';
      return svg('text', { class: code ? `${cls} mud-json__code` : cls, x, y, 'text-anchor': anchor, direction: textDir }, value);
    };
    const startEdge = r ? 'right' : 'left';
    const endEdge = r ? 'left' : 'right';
    g.append(svg('rect', { class: 'mud-json__card-head', width: card.w, height: GRAPH_DEFAULTS.headerHeight, rx: 6 }));
    g.append(text('mud-json__card-title', startX, GRAPH_DEFAULTS.headerHeight / 2 + 4.5, startEdge, card.header));
    if (card.summary) g.append(text('mud-json__card-sum', endX, GRAPH_DEFAULTS.headerHeight / 2 + 4.5, endEdge, card.summary, true));
    for (const row of card.rows) {
      const rowG = svg('g', { class: `mud-json__grow mud-json__grow--${row.kind}`, 'data-row': row.id, transform: `translate(0 ${row.y})` });
      if (row.kind === 'more') rowG.dataset.more = '1';
      rowG.append(svg('rect', { class: 'mud-json__grow-bg', width: card.w, height: GRAPH_DEFAULTS.rowHeight }));
      const mid = GRAPH_DEFAULTS.rowHeight / 2 + 4.5;
      if (row.kind === 'more') {
        rowG.append(text('mud-json__grow-more', card.w / 2, mid, 'middle', tr('more', { count: row.more }, '{count} more')));
      } else {
        if (row.key) rowG.append(text('mud-json__grow-key', startX, mid, startEdge, row.key));
        rowG.append(text(`mud-json__grow-val mud-json__grow-val--${row.kind}`, row.key ? endX : startX, mid, row.key ? endEdge : startEdge, row.text, row.kind !== 'string'));
        if (row.container) {
          // the port: a dot on the card's inline end, filled when the member's own card is open
          rowG.append(svg('circle', { class: `mud-json__port${row.open ? ' mud-json__port--open' : ''}`, cx: r ? 0 : card.w, cy: GRAPH_DEFAULTS.rowHeight / 2, r: 4.5 }));
        }
      }
      paintRow(rowG, row.id);
      g.append(rowG);
    }
    return g;
  }

  function paintRow(rowG, id) {
    rowG.classList.toggle('mud-json__grow--selected', id === selectedId);
    rowG.classList.toggle('mud-json__grow--match', matches.has(id));
    rowG.classList.toggle('mud-json__grow--current', id === currentMatch);
  }
  function paintAll() { for (const g of live.values()) for (const rowG of g.querySelectorAll('[data-row]')) paintRow(rowG, Number(rowG.dataset.row)); }

  function draw() {
    frame = 0;
    if (disposed || !layout) return;
    const nowFar = t.scale < FAR;
    if (nowFar !== far) { far = nowFar; for (const g of live.values()) g.remove(); live.clear(); }
    world.setAttribute('transform', `translate(${t.tx} ${t.ty}) scale(${t.scale})`);
    const m = 120 / t.scale;
    const rect = { x: -t.tx / t.scale - m, y: -t.ty / t.scale - m, w: W / t.scale + m * 2, h: H / t.scale + m * 2 };
    const { cards, edges } = cardsInRect(layout, rect);
    const wantCards = new Set(cards.map((c) => c.id));
    for (const [id, g] of live) if (!wantCards.has(id)) { g.remove(); live.delete(id); }
    for (const c of cards) if (!live.has(c.id)) { const g = cardElement(c); live.set(c.id, g); cardsLayer.append(g); }
    const wantEdges = new Set(edges.map((e) => layout.cards[e.to].id));
    for (const [id, p] of liveEdges) if (!wantEdges.has(id)) { p.remove(); liveEdges.delete(id); }
    for (const e of edges) {
      const id = layout.cards[e.to].id;
      if (!liveEdges.has(id)) { const p = svg('path', { class: 'mud-json__edge', d: e.d }); liveEdges.set(id, p); edgesLayer.append(p); }
    }
    drawMinimap(rect);
  }
  const schedule = () => { if (!frame && !disposed) frame = requestAnimationFrame(draw); };

  function drawMinimap(rect) {
    const c = mini.getContext('2d');
    c.clearRect(0, 0, MINIMAP.w, MINIMAP.h);
    if (!layout.cards.length) return;
    const b = layout.bounds;
    const s = Math.min((MINIMAP.w - 8) / Math.max(b.w, 1), (MINIMAP.h - 8) / Math.max(b.h, 1));
    const ox = (MINIMAP.w - b.w * s) / 2 - b.x * s;
    const oy = (MINIMAP.h - b.h * s) / 2 - b.y * s;
    const style = getComputedStyle(wrap);
    const ink = style.getPropertyValue('--json-mini-card').trim() || '#888';
    const accent = style.getPropertyValue('--json-mini-view').trim() || '#1976d2';
    c.fillStyle = ink;
    const step = Math.max(1, Math.floor(layout.cards.length / 4000)); // a sample is enough to show the shape
    for (let i = 0; i < layout.cards.length; i += step) {
      const k = layout.cards[i];
      c.fillRect(k.x * s + ox, k.y * s + oy, Math.max(1.5, k.w * s), Math.max(1.5, k.h * s));
    }
    c.strokeStyle = accent;
    c.lineWidth = 1.5;
    const v = { x: (rect.x + 120 / t.scale) * s + ox, y: (rect.y + 120 / t.scale) * s + oy, w: (W / t.scale) * s, h: (H / t.scale) * s };
    c.strokeRect(v.x, v.y, v.w, v.h);
    mini.dataset.scale = String(s);
    mini.dataset.ox = String(ox);
    mini.dataset.oy = String(oy);
  }

  // ───────── view ─────────

  const setT = (next) => { t = next; schedule(); };
  const center = () => ({ x: W / 2, y: H / 2 });

  function fit() {
    if (!layout) return;
    W = wrap.clientWidth; H = wrap.clientHeight;
    setT(fitTransform(layout.bounds, W, H));
  }

  function centerOnPoint(x, y, scale = t.scale) {
    setT({ scale, tx: W / 2 - x * scale, ty: H / 2 - y * scale });
  }

  /** Centers the view on a node's row (or its card). */
  function centerOn(id) {
    if (!layout) return false;
    const node = model.nodes[id];
    const own = layout.byId.get(id);
    const card = own ?? layout.byId.get(node.parent);
    if (!card) return false;
    const row = own ? null : card.rows.find((r) => r.id === id);
    centerOnPoint(card.x + card.w / 2, card.y + (row ? row.y + GRAPH_DEFAULTS.rowHeight / 2 : card.h / 2), Math.max(t.scale, 0.8));
    return true;
  }

  /** Opens the way to a node: its ancestors' cards, and the page of members it is on. Returns true when the layout changed. */
  function reveal(id) {
    const node = model.nodes[id];
    if (node.parent === -1) return false;
    let changed = false;
    const ensureShown = (n) => {
      const p = model.nodes[n].parent;
      if (p === -1) return;
      const need = model.nodes[n].index + 1;
      if (need > (shown.get(p) ?? maxRows)) { shown.set(p, need); changed = true; }
    };
    ensureShown(id);
    for (let p = node.parent; p !== -1 && model.nodes[p].parent !== -1; p = model.nodes[p].parent) {
      if (!open.has(p)) { open.add(p); changed = true; }
      ensureShown(p);
    }
    if (changed) relayout();
    return changed;
  }

  // ───────── input ─────────

  const pointers = new Map();
  let dragged = false;
  let last = null;

  wrap.addEventListener('pointerdown', (e) => {
    if (e.target.closest('.mud-json__zoom, .mud-json__minimap')) return;
    pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    wrap.setPointerCapture?.(e.pointerId);
    dragged = false;
    last = { x: e.clientX, y: e.clientY };
    wrap.classList.add('mud-json__graph--grab');
  });
  wrap.addEventListener('pointermove', (e) => {
    if (!pointers.has(e.pointerId)) return;
    const before = [...pointers.values()];
    pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    const rectBox = wrap.getBoundingClientRect();
    if (pointers.size === 2 && before.length === 2) {
      const [a0, b0] = before;
      const [a1, b1] = [...pointers.values()];
      const d0 = Math.hypot(a0.x - b0.x, a0.y - b0.y) || 1;
      const d1 = Math.hypot(a1.x - b1.x, a1.y - b1.y);
      const cx = (a1.x + b1.x) / 2 - rectBox.left;
      const cy = (a1.y + b1.y) / 2 - rectBox.top;
      const moved = { x: (a1.x + b1.x) / 2 - (a0.x + b0.x) / 2, y: (a1.y + b1.y) / 2 - (a0.y + b0.y) / 2 };
      const z = zoomAt(t, d1 / d0, cx, cy);
      setT({ ...z, tx: z.tx + moved.x, ty: z.ty + moved.y });
      dragged = true;
    } else if (pointers.size === 1 && last) {
      const dx = e.clientX - last.x;
      const dy = e.clientY - last.y;
      if (dragged || Math.hypot(dx, dy) > 4) { dragged = true; setT({ ...t, tx: t.tx + dx, ty: t.ty + dy }); last = { x: e.clientX, y: e.clientY }; }
    }
  });
  const release = (e) => { pointers.delete(e.pointerId); wrap.classList.remove('mud-json__graph--grab'); last = pointers.size === 1 ? { ...[...pointers.values()][0] } : null; };
  wrap.addEventListener('pointerup', release);
  wrap.addEventListener('pointercancel', release);

  wrap.addEventListener('wheel', (e) => {
    e.preventDefault();
    const box = wrap.getBoundingClientRect();
    setT(zoomAt(t, Math.exp(-e.deltaY * (e.ctrlKey ? 0.01 : 0.0015)), e.clientX - box.left, e.clientY - box.top));
  }, { passive: false });

  wrap.addEventListener('click', (e) => {
    if (dragged) { dragged = false; return; }
    const rowG = e.target.closest?.('[data-row]');
    if (!rowG || !model) return;
    const id = Number(rowG.dataset.row);
    if (rowG.dataset.more) { shown.set(id, (shown.get(id) ?? maxRows) + maxRows); relayout(); return; }
    const node = model.nodes[id];
    if (node.children?.length) { toggle(id); }
    selectedId = id;
    paintAll();
    emit('select', { id });
    wrap.focus({ preventScroll: true });
  });

  wrap.addEventListener('dblclick', (e) => { if (!e.target.closest('[data-row]')) fit(); });

  wrap.addEventListener('keydown', (e) => {
    if (e.altKey || e.ctrlKey || e.metaKey) return;
    const step = 80;
    switch (e.key) {
      case 'ArrowLeft': setT({ ...t, tx: t.tx + step }); break;
      case 'ArrowRight': setT({ ...t, tx: t.tx - step }); break;
      case 'ArrowUp': setT({ ...t, ty: t.ty + step }); break;
      case 'ArrowDown': setT({ ...t, ty: t.ty - step }); break;
      case '+': case '=': setT(zoomAt(t, 1.25, center().x, center().y)); break;
      case '-': case '_': setT(zoomAt(t, 0.8, center().x, center().y)); break;
      case '0': fit(); break;
      case 'Enter': case ' ': if (selectedId !== -1 && model.nodes[selectedId].children?.length) toggle(selectedId); break;
      default: return;
    }
    e.preventDefault();
  });

  zoomIn.addEventListener('click', () => setT(zoomAt(t, 1.25, center().x, center().y)));
  zoomOut.addEventListener('click', () => setT(zoomAt(t, 0.8, center().x, center().y)));
  fitBtn.addEventListener('click', fit);

  function minimapGo(e) {
    if (!layout) return;
    const box = mini.getBoundingClientRect();
    const s = Number(mini.dataset.scale);
    if (!s) return;
    const x = ((e.clientX - box.left) * (MINIMAP.w / box.width) - Number(mini.dataset.ox)) / s;
    const y = ((e.clientY - box.top) * (MINIMAP.h / box.height) - Number(mini.dataset.oy)) / s;
    centerOnPoint(x, y);
  }
  let miniDown = false;
  mini.addEventListener('pointerdown', (e) => { miniDown = true; mini.setPointerCapture?.(e.pointerId); minimapGo(e); e.stopPropagation(); });
  mini.addEventListener('pointermove', (e) => { if (miniDown) minimapGo(e); });
  mini.addEventListener('pointerup', () => { miniDown = false; });

  const resize = typeof ResizeObserver === 'function' ? new ResizeObserver(() => {
    const first = W === 0 && wrap.clientWidth > 0;
    W = wrap.clientWidth; H = wrap.clientHeight;
    if (first && layout) fit(); else schedule();
  }) : null;
  resize?.observe(wrap);

  function toggle(id, want) {
    const node = model?.nodes[id];
    if (!node?.children?.length || node.parent === -1) return;
    const next = want ?? !open.has(id);
    if (next === open.has(id)) return;
    if (next) open.add(id); else open.delete(id);
    relayout();
    emit('toggle', { id, expanded: next });
  }

  return {
    element: wrap,
    setModel(next, { open: initial } = {}) {
      model = next;
      open = new Set(initial ?? []);
      shown = new Map();
      selectedId = -1;
      matches = new Set();
      currentMatch = -1;
      W = wrap.clientWidth; H = wrap.clientHeight;
      relayout();
      fit();
    },
    openIds: () => open,
    getLayout: () => layout,
    isRtl: () => rtl(),
    setOpen(ids) { open = new Set(ids); relayout(); },
    toggle,
    setSelected(id, { center: doCenter = false } = {}) {
      selectedId = id;
      if (id !== -1 && model) { const changed = reveal(id); if (!changed) paintAll(); if (doCenter) centerOn(id); } else paintAll();
      paintAll();
    },
    setMatches(ids, current = -1) { matches = new Set(ids); currentMatch = current; paintAll(); },
    setCurrentMatch(id, { center: doCenter = true } = {}) {
      currentMatch = id;
      if (id !== -1 && model) { reveal(id); if (doCenter) centerOn(id); }
      paintAll();
    },
    revealNode(id) { if (model) reveal(id); },
    centerOn,
    fit,
    zoomBy(f) { setT(zoomAt(t, f, center().x, center().y)); },
    refresh() { W = wrap.clientWidth; H = wrap.clientHeight; relayout(); },
    getTransform: () => ({ ...t }),
    cardCount: () => (layout ? layout.cards.length : 0),
    renderedCount: () => live.size,
    isTruncated: () => Boolean(layout?.truncated),
    focus: () => wrap.focus(),
    dispose() {
      disposed = true;
      if (frame) cancelAnimationFrame(frame);
      resize?.disconnect();
      wrap.remove();
      live.clear();
      liveEdges.clear();
    },
  };
}
