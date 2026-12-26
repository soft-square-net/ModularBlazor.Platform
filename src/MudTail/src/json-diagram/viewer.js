// The viewer component (J0: the shell). It owns a root element, takes the data (a value or JSON text), and reports
// what it holds. The tree (J1) and the graph (J2) are drawn into this root.

let instances = 0;

export function createJsonViewer(host, options, emit, ctx) {
  const uid = `mud-json-${++instances}`;
  const tr = (key, params = {}, fallback) => ctx.t(`json.${key}`, params, fallback);
  const root = document.createElement('div');
  root.className = 'mud-json';
  root.id = uid;
  root.setAttribute('role', 'region');
  root.setAttribute('aria-label', tr('label', {}, 'JSON viewer'));
  if (options.direction === 'rtl' || options.direction === 'ltr') root.dir = options.direction;
  host.appendChild(root);

  let stats = { nodes: 0, depth: 0 };
  let disposed = false;

  function measure(value, depth = 0, seen = new WeakSet()) {
    let nodes = 1;
    let deepest = depth;
    if (value && typeof value === 'object') {
      if (seen.has(value) || depth > 200) return { nodes, depth: deepest };
      seen.add(value);
      for (const child of Array.isArray(value) ? value : Object.values(value)) {
        const m = measure(child, depth + 1, seen);
        nodes += m.nodes;
        deepest = Math.max(deepest, m.depth);
      }
    }
    return { nodes, depth: deepest };
  }

  function setData(input) {
    let value = input;
    if (typeof input === 'string') {
      try { value = JSON.parse(input); } catch (error) { emit('error', { message: String(error.message) }); return false; }
    }
    stats = measure(value);
    root.textContent = value === undefined ? tr('empty', {}, 'No JSON to show.') : tr('stats', stats, '{nodes} nodes, depth {depth}');
    emit('ready', { ...stats });
    return true;
  }

  if (options.data !== undefined) setData(options.data);
  else if (options.text !== undefined) setData(options.text);
  else root.textContent = tr('empty', {}, 'No JSON to show.');

  return {
    element: root,
    setData,
    getStats: () => ({ ...stats }),
    dispose() {
      if (disposed) return;
      disposed = true;
      root.remove();
    },
  };
}
