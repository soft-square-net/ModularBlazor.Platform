// The viewer component: a toolbar (search, expand and collapse), the tree, a status line and the details of the
// selected node (its path, copy buttons). It takes the data as a value or as JSON text; invalid or too large JSON is
// reported (event "error" / "limit" and a message) and the last good document stays on screen.
//
//   const viewer = createComponent('json-diagram', host, { text, expandDepth: 2 }, (name, payload) => {});
//   viewer.setData(textOrValue);   viewer.search('احمد');   viewer.select('$.items[3].name');   viewer.copyPath();

import { parseJson, buildModel, statsOf, pathOf, resolvePath, idsToDepth, expandableIds, searchModel, serializeNode, truncateText, JsonSyntaxError, JsonLimitError } from './model.js';
import { createTree } from './tree.js';
import { createGraph } from './graph.js';
import { locate, indicesOf, repairJson } from './source.js';
import { buildSvg, svgToPng, readColors, ExportLimitError } from './export.js';
import { JSON_EN } from './messages.js';

let instances = 0;

const el = (tag, className, text) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
};

async function writeClipboard(text) {
  try {
    if (navigator.clipboard?.writeText) { await navigator.clipboard.writeText(text); return true; }
  } catch { /* fall through to the old way */ }
  const area = el('textarea');
  area.value = text;
  area.setAttribute('readonly', '');
  area.style.cssText = 'position:fixed;inset-block-start:0;opacity:0';
  document.body.append(area);
  area.select();
  let ok = false;
  try { ok = document.execCommand('copy'); } catch { ok = false; }
  area.remove();
  return ok;
}

export function createJsonViewer(host, options, emit, ctx) {
  const uid = `mud-json-${++instances}`;
  const tr = (key, params = {}, fallback) => ctx.t(`json.${key}`, params, fallback ?? JSON_EN[`json.${key}`]);
  const limits = { maxBytes: options.maxBytes, maxDepth: options.maxDepth, maxNodes: options.maxNodes };
  const expandDepth = Number.isFinite(options.expandDepth) ? options.expandDepth : 2;
  const detailMax = 400;

  const root = el('div', 'mud-json');
  root.id = uid;
  root.setAttribute('role', 'region');
  root.setAttribute('aria-label', options.label ?? tr('label'));
  if (options.direction === 'rtl' || options.direction === 'ltr') root.dir = options.direction;
  if (options.height) root.style.setProperty('--json-height', typeof options.height === 'number' ? `${options.height}px` : String(options.height));

  // toolbar
  const toolbar = el('div', 'mud-json__toolbar');
  const search = el('input', 'mud-json__search');
  search.type = 'search';
  search.placeholder = tr('searchPlaceholder');
  search.setAttribute('aria-label', tr('search'));
  search.autocomplete = 'off';
  search.spellcheck = false;
  search.dir = 'auto';
  const count = el('span', 'mud-json__count');
  count.setAttribute('aria-live', 'polite');
  const button = (label, glyph) => {
    const b = el('button', 'mud-json__btn', glyph ?? label);
    b.type = 'button';
    if (glyph) b.setAttribute('aria-label', label);
    b.title = label;
    return b;
  };
  const prev = button(tr('previous'), '▲');
  const next = button(tr('next'), '▼');
  const expandAll = button(tr('expandAll'));
  const collapseAll = button(tr('collapseAll'));
  const viewTree = button(tr('viewTree'));
  const viewGraph = button(tr('viewGraph'));
  viewTree.classList.add('mud-json__btn--tab');
  viewGraph.classList.add('mud-json__btn--tab');
  const views = el('div', 'mud-json__views');
  views.setAttribute('role', 'group');
  views.setAttribute('aria-label', tr('views'));
  views.append(viewTree, viewGraph);
  const exportSvgBtn = button(tr('exportSvg'));
  const exportPngBtn = button(tr('exportPng'));
  const exportBar = el('div', 'mud-json__exports');
  exportBar.hidden = true; // only the diagram has something to export
  exportBar.append(exportSvgBtn, exportPngBtn);
  toolbar.append(views, search, count, prev, next, expandAll, collapseAll, exportBar);

  // status + details
  const status = el('div', 'mud-json__status');
  status.setAttribute('role', 'status');
  const alert = el('div', 'mud-json__alert');
  alert.setAttribute('role', 'alert');
  alert.hidden = true;
  const detail = el('div', 'mud-json__detail');
  const pathLabel = el('span', 'mud-json__detail-label', tr('path'));
  const pathText = el('bdi', 'mud-json__path');
  pathText.dir = 'ltr'; // a path is code: $.items[3].name reads left to right even beside Arabic text
  const valueText = el('bdi', 'mud-json__detail-value');
  const copyPath = button(tr('copyPath'));
  const copySubtree = button(tr('copySubtree'));
  const detailLine = el('div', 'mud-json__detail-line');
  detailLine.append(pathLabel, pathText);
  const detailActions = el('div', 'mud-json__detail-actions');
  detailActions.append(copyPath, copySubtree);
  detail.append(detailLine, valueText, detailActions);

  const tree = createTree(root, {
    tr,
    emit: (name, payload) => (name === 'select' ? onSelect(payload.id) : emit(name, payload)),
    maxStringLength: options.maxStringLength,
    showArrayLengths: options.showArrayLengths,
  });
  root.insertBefore(toolbar, tree.element);
  root.append(alert, detail, status);
  host.append(root);

  let model = null;
  let source = null; // the text of the document when it came as text (for locate)
  let graph = null; // made the first time the diagram is shown
  let graphStale = true; // the graph has not got the current document yet
  let view = 'tree';
  let matches = [];
  let at = -1; // index into matches
  let disposed = false;
  let timer = 0;

  const flash = (message) => { status.textContent = message; };
  const nodeInfo = (id) => {
    const node = model.nodes[id];
    return { id, path: pathOf(model, id), kind: node.kind, value: node.children ? undefined : node.value, count: node.children?.length };
  };

  function onSelect(id) {
    if (!model) return;
    const info = nodeInfo(id);
    pathText.textContent = info.path;
    const node = model.nodes[id];
    if (node.children) valueText.textContent = tr(node.kind, { count: node.children.length });
    else {
      const raw = node.kind === 'string' ? node.value : node.value;
      const { text, truncated } = truncateText(raw, detailMax);
      valueText.textContent = (node.kind === 'string' ? `"${text}"` : text) + (truncated ? tr('moreChars', { count: raw.length - text.length }) : '');
    }
    detail.classList.add('mud-json__detail--has');
    copyPath.disabled = false;
    copySubtree.disabled = false;
    graph?.setSelected(id);
    emit('select', info);
  }

  function clearDetail() {
    pathText.textContent = '';
    valueText.textContent = tr('nothingSelected');
    detail.classList.remove('mud-json__detail--has');
    copyPath.disabled = true;
    copySubtree.disabled = true;
  }

  function showAlert(message) {
    alert.textContent = message ?? '';
    alert.hidden = !message;
  }

  function setData(input) {
    let next;
    let repairedNow = false;
    let text = typeof input === 'string' ? input : null;
    try {
      try {
        next = text !== null ? parseJson(text, limits) : buildModel(input, limits);
      } catch (error) {
        // repair: try again with the usual mistakes fixed; the original error is the one shown if that fails too
        if (!(error instanceof JsonSyntaxError) || !options.repair) throw error;
        const fixed = repairJson(text);
        if (!fixed.changed) throw error;
        try { next = parseJson(fixed.text, limits); } catch { throw error; }
        text = fixed.text;
        repairedNow = true;
        flash(tr('repaired', { fixes: fixed.fixes.join(', ') }));
        emit('repair', { fixes: fixed.fixes, text: fixed.text });
      }
    } catch (error) {
      if (error instanceof JsonSyntaxError) {
        showAlert(tr('error', { reason: `${error.reason} (${error.line}:${error.column})` }));
        emit('error', { message: error.message, reason: error.reason, line: error.line, column: error.column, offset: error.offset });
      } else if (error instanceof JsonLimitError) {
        showAlert(tr(`limit.${error.limit}`, { max: error.max.toLocaleString(root.lang || undefined) }));
        emit('limit', { limit: error.limit, max: error.max });
      } else throw error;
      return false;
    }
    showAlert(null);
    model = next;
    source = text;
    matches = [];
    at = -1;
    search.value = '';
    count.textContent = '';
    tree.setModel(model, { expand: idsToDepth(model, expandDepth) });
    graphStale = true;
    if (view === 'graph') showGraph();
    clearDetail();
    syncExports();
    const stats = statsOf(model);
    if (!repairedNow) flash(tr('stats', stats));
    emit('ready', stats);
    return true;
  }

  // ───────── search ─────────

  function runSearch(query) {
    if (!model) return 0;
    matches = searchModel(model, query);
    if (!matches.length) {
      at = -1;
      tree.setMatches([], -1);
      graph?.setMatches([], -1);
      count.textContent = query.trim() ? tr('noMatches') : '';
    } else {
      // Open the way to the first matches so they are on screen; the rest open as the user steps to them.
      const open = tree.expandedIds();
      for (const id of matches.slice(0, 500)) for (let p = model.nodes[id].parent; p !== -1; p = model.nodes[p].parent) open.add(p);
      tree.setExpanded(open);
      at = 0;
      tree.setMatches(matches, matches[0]);
      tree.revealNode(matches[0]);
      if (graph && !graphStale) { graph.setMatches(matches, matches[0]); if (view === 'graph') graph.setCurrentMatch(matches[0]); }
      count.textContent = tr('matches', { current: 1, count: matches.length });
    }
    emit('search', { query, count: matches.length });
    return matches.length;
  }

  function step(delta) {
    if (!matches.length) return;
    at = (at + delta + matches.length) % matches.length;
    const id = matches[at];
    tree.revealNode(id);
    tree.setCurrentMatch(id);
    tree.select(id);
    if (graph && !graphStale) graph.setCurrentMatch(id, { center: view === 'graph' });
    count.textContent = tr('matches', { current: at + 1, count: matches.length });
  }

  search.addEventListener('input', () => {
    clearTimeout(timer);
    timer = setTimeout(() => runSearch(search.value), 150);
  });
  search.addEventListener('keydown', (event) => {
    if (event.key === 'Enter') { event.preventDefault(); clearTimeout(timer); if (search.value && !matches.length) runSearch(search.value); else step(event.shiftKey ? -1 : 1); }
    if (event.key === 'Escape' && search.value) { search.value = ''; runSearch(''); event.stopPropagation(); }
  });
  prev.addEventListener('click', () => step(-1));
  next.addEventListener('click', () => step(1));
  expandAll.addEventListener('click', () => api.expandAll());
  collapseAll.addEventListener('click', () => api.collapseAll());
  copyPath.addEventListener('click', () => api.copyPath());
  copySubtree.addEventListener('click', () => api.copySubtree());

  // ───────── views ─────────

  function showGraph() {
    if (!model) return;
    if (!graph) {
      graph = createGraph(root, {
        tr,
        emit: (name, payload) => {
          if (name === 'select') { tree.revealNode(payload.id); tree.select(payload.id); } // the tree reports it on, as for a click there
          else if (name === 'limit') { flash(tr('limit.graph', { max: payload.max.toLocaleString(root.lang || undefined) })); emit(name, payload); } else emit(name, payload);
        },
        maxCards: options.maxGraphNodes,
        maxRows: options.maxRows,
      });
      root.insertBefore(graph.element, alert);
    }
    if (graphStale) {
      graph.setModel(model, { open: idsToDepth(model, expandDepth + 1) });
      graphStale = false;
      if (matches.length) graph.setMatches(matches, at >= 0 ? matches[at] : -1);
      if (tree.selectedId() !== -1) graph.setSelected(tree.selectedId(), { center: true });
    } else {
      graph.refresh();
      if (tree.selectedId() !== -1) graph.setSelected(tree.selectedId(), { center: true }); else graph.fit();
    }
  }

  function setView(next) {
    if (next !== 'tree' && next !== 'graph') return false;
    view = next;
    tree.element.hidden = next !== 'tree';
    if (graph) graph.element.hidden = next !== 'graph';
    if (next === 'graph') showGraph();
    syncExports();
    viewTree.setAttribute('aria-pressed', String(next === 'tree'));
    viewGraph.setAttribute('aria-pressed', String(next === 'graph'));
    emit('view', { view: next });
    return true;
  }
  viewTree.addEventListener('click', () => setView('tree'));
  viewGraph.addEventListener('click', () => setView('graph'));

  // ───────── export and source ─────────

  function syncExports() { exportBar.hidden = view !== 'graph' || !model; }

  const fileName = (ext) => `${options.fileName ?? 'diagram'}.${ext}`;

  function pictureOf() {
    if (!model) return null;
    const wasHidden = !graph || graph.element.hidden;
    showGraph();
    if (wasHidden && view !== 'graph') graph.element.hidden = true; // made for the picture only
    const layout = graph.getLayout();
    if (!layout || !layout.cards.length) return null;
    return buildSvg(layout, {
      rtl: graph.isRtl(),
      colors: readColors(root),
      fontFamily: getComputedStyle(root).fontFamily,
      title: options.label ?? tr('label'),
      background: options.exportBackground !== false,
      labels: { more: (count) => tr('more', { count }) },
    });
  }

  function download(blob, name) {
    const url = URL.createObjectURL(blob);
    const a = el('a');
    a.href = url;
    a.download = name;
    document.body.append(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
  }

  async function exportPicture(format, { scale = 2, save = false } = {}) {
    const picture = pictureOf();
    if (!picture) return null;
    try {
      const blob = format === 'png'
        ? await svgToPng(picture.svg, picture.width, picture.height, scale)
        : new Blob([picture.svg], { type: 'image/svg+xml;charset=utf-8' });
      if (save) download(blob, fileName(format));
      flash(tr(save ? 'exportSaved' : 'exportMade', { name: fileName(format), size: Math.max(1, Math.round(blob.size / 1024)).toLocaleString(root.lang || undefined) }));
      emit('export', { format, bytes: blob.size, width: picture.width, height: picture.height, saved: save });
      return blob;
    } catch (error) {
      if (error instanceof ExportLimitError) { flash(tr('exportTooLarge')); emit('limit', { limit: 'export', width: error.width, height: error.height }); return null; }
      flash(tr('exportFailed'));
      emit('error', { message: error.message, reason: 'export' });
      return null;
    }
  }
  exportSvgBtn.addEventListener('click', () => exportPicture('svg', { save: true }));
  exportPngBtn.addEventListener('click', () => exportPicture('png', { save: true }));

  /** Where a node is in the source text: { start, end, line, column, endLine, endColumn } or null (no text, or a value). */
  function locateNode(path) {
    const id = idFor(path);
    if (id < 0 || source === null) return null;
    return locate(source, indicesOf(model, id));
  }

  // ───────── copy ─────────

  async function copy(what, text) {
    const ok = await writeClipboard(text);
    flash(ok ? tr('copied', { what: what === 'path' ? tr('path') : tr('copySubtree') }) : tr('copyFailed'));
    emit('copy', { what, ok, length: text.length });
    return ok;
  }

  const idFor = (path) => {
    if (!model) return -1;
    if (path === undefined || path === null) return tree.selectedId();
    return resolvePath(model, path);
  };

  const api = {
    element: root,
    setData,
    getStats: () => (model ? statsOf(model) : { nodes: 0, depth: 0 }),
    setView,
    getView: () => view,
    fit() { if (view === 'graph') graph?.fit(); },
    zoom(factor) { if (view === 'graph') graph?.zoomBy(factor); },
    expandAll() { if (!model) return; if (view === 'graph') graph.setOpen(expandableIds(model)); else tree.setExpanded(expandableIds(model)); },
    collapseAll() { if (!model) return; if (view === 'graph') graph.setOpen([]); else tree.setExpanded([]); },
    expandToDepth(depth) { if (!model) return; if (view === 'graph') graph.setOpen(idsToDepth(model, depth + 1)); else tree.setExpanded(idsToDepth(model, depth)); },
    expandTo(path) { const id = idFor(path); if (id < 0) return false; tree.revealNode(id); return true; },
    select(path) {
      const id = resolvePath(model ?? { nodes: [], root: 0 }, path);
      if (id < 0) return false;
      tree.revealNode(id);
      tree.select(id);
      return true;
    },
    search: runSearch,
    nextMatch: () => step(1),
    previousMatch: () => step(-1),
    getPath() { const id = idFor(); return id < 0 ? null : pathOf(model, id); },
    copyPath(path) { const id = idFor(path); return id < 0 ? Promise.resolve(false) : copy('path', pathOf(model, id)); },
    copySubtree(path) { const id = idFor(path); return id < 0 ? Promise.resolve(false) : copy('subtree', serializeNode(model, id, 2)); },
    exportSvg() { return pictureOf()?.svg ?? null; },
    exportPng: (scale = 2) => exportPicture('png', { scale }),
    exportBlob: (format = 'svg', scale = 2) => exportPicture(format === 'png' ? 'png' : 'svg', { scale }),
    saveAs: (format = 'svg', scale = 2) => exportPicture(format === 'png' ? 'png' : 'svg', { scale, save: true }),
    locate: locateNode,
    getText: () => source,
    getSubtree(path, indent = 2) { const id = idFor(path); return id < 0 ? null : serializeNode(model, id, indent); },
    focus: () => tree.focus(),
    dispose() {
      if (disposed) return;
      disposed = true;
      clearTimeout(timer);
      tree.dispose();
      graph?.dispose();
      root.remove();
    },
  };

  clearDetail();
  viewTree.setAttribute('aria-pressed', 'true');
  viewGraph.setAttribute('aria-pressed', 'false');
  if (options.data !== undefined) setData(options.data);
  else if (options.text !== undefined) setData(options.text);
  else flash(tr('empty'));
  if (options.view === 'graph') setView('graph');
  return api;
}
