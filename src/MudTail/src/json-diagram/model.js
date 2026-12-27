// The JSON document model: a flat list of nodes in document order, built either from JSON text (parseJson: numbers keep
// the digits as written, duplicate keys are kept, "__proto__" is an ordinary key) or from a JavaScript value
// (buildModel). No DOM, no eval, no recursion deeper than the depth limit, so tools and tests can use it as it is.
//
// A node is { id, parent, key, index, kind, value, children, depth, end }:
//   kind      'object' | 'array' | 'string' | 'number' | 'boolean' | 'null'
//   key       the member name (objects) or the index (arrays); null for the root
//   value     the text of a string; the source text of a number; 'true' / 'false' / 'null'; null for containers
//   children  ids of the members for containers (empty array when empty), null for the rest
//   index     position among its siblings
//   end       the id after its last descendant, so a subtree is the ids [id, end)

export const DEFAULT_LIMITS = Object.freeze({ maxBytes: 5 * 1024 * 1024, maxDepth: 200, maxNodes: 200_000 });

export class JsonSyntaxError extends Error {
  constructor(message, offset, text) {
    const { line, column } = lineColumn(text, offset);
    super(`${message} (line ${line}, column ${column})`);
    this.name = 'JsonSyntaxError';
    this.reason = message;
    this.offset = offset;
    this.line = line;
    this.column = column;
  }
}

export class JsonLimitError extends Error {
  /** @param {'bytes'|'depth'|'nodes'} limit */
  constructor(limit, max) {
    super(`The JSON is over the ${limit} limit (${max})`);
    this.name = 'JsonLimitError';
    this.limit = limit;
    this.max = max;
  }
}

export function lineColumn(text, offset) {
  let line = 1;
  let last = -1;
  const end = Math.min(offset, text.length);
  for (let i = text.indexOf('\n'); i !== -1 && i < end; i = text.indexOf('\n', i + 1)) { line += 1; last = i; }
  return { line, column: end - last };
}

const limitsFor = (options) => ({ ...DEFAULT_LIMITS, ...Object.fromEntries(Object.entries(options ?? {}).filter(([, v]) => Number.isFinite(v))) });

const byteLength = (text) => (typeof TextEncoder === 'function' ? new TextEncoder().encode(text).length : text.length * 3);

function makeNode(model, parent, key, index, kind, value, depth, limits) {
  if (model.nodes.length >= limits.maxNodes) throw new JsonLimitError('nodes', limits.maxNodes);
  const node = { id: model.nodes.length, parent, key, index, kind, value, children: kind === 'object' || kind === 'array' ? [] : null, depth, end: 0 };
  model.nodes.push(node);
  if (parent !== -1) model.nodes[parent].children.push(node.id);
  return node;
}

// ───────── from text ─────────

const NUMBER = /-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?/y;

/** Parses JSON text into a model. Throws JsonSyntaxError (with line and column) or JsonLimitError. */
export function parseJson(input, options = {}) {
  const limits = limitsFor(options);
  let text = String(input);
  if (text.length > limits.maxBytes || byteLength(text) > limits.maxBytes) throw new JsonLimitError('bytes', limits.maxBytes);
  if (text.charCodeAt(0) === 0xfeff) text = text.slice(1);
  const model = { nodes: [], root: 0 };
  let pos = 0;

  const fail = (message, at = pos) => { throw new JsonSyntaxError(message, at, text); };
  const skip = () => {
    for (;;) {
      const c = text.charCodeAt(pos);
      if (c === 0x20 || c === 0x0a || c === 0x0d || c === 0x09) pos += 1; else return;
    }
  };

  function readString() {
    const start = pos; // at the opening quote
    pos += 1;
    let escaped = false;
    for (;;) {
      if (pos >= text.length) fail('Unterminated string', start);
      const c = text.charCodeAt(pos);
      if (c === 0x22) break;
      if (c < 0x20) fail('Control character in string', pos);
      if (c === 0x5c) { escaped = true; pos += 2; } else pos += 1;
    }
    const raw = text.slice(start, pos + 1);
    pos += 1;
    if (!escaped) return raw.slice(1, -1);
    try { return JSON.parse(raw); } catch { return fail('Bad escape in string', start); }
  }

  function readValue(parent, key, index, depth) {
    skip();
    if (pos >= text.length) fail('Unexpected end of JSON');
    if (depth > limits.maxDepth) throw new JsonLimitError('depth', limits.maxDepth);
    const c = text[pos];
    if (c === '{') {
      const node = makeNode(model, parent, key, index, 'object', null, depth, limits);
      pos += 1;
      skip();
      if (text[pos] === '}') pos += 1;
      else {
        for (let i = 0; ; i += 1) {
          skip();
          if (text[pos] !== '"') fail('Expected a property name in double quotes');
          const name = readString();
          skip();
          if (text[pos] !== ':') fail("Expected ':' after the property name");
          pos += 1;
          readValue(node.id, name, i, depth + 1);
          skip();
          if (text[pos] === ',') { pos += 1; continue; }
          if (text[pos] === '}') { pos += 1; break; }
          fail("Expected ',' or '}'");
        }
      }
      node.end = model.nodes.length;
      return;
    }
    if (c === '[') {
      const node = makeNode(model, parent, key, index, 'array', null, depth, limits);
      pos += 1;
      skip();
      if (text[pos] === ']') pos += 1;
      else {
        for (let i = 0; ; i += 1) {
          readValue(node.id, i, i, depth + 1);
          skip();
          if (text[pos] === ',') { pos += 1; continue; }
          if (text[pos] === ']') { pos += 1; break; }
          fail("Expected ',' or ']'");
        }
      }
      node.end = model.nodes.length;
      return;
    }
    let node;
    if (c === '"') node = makeNode(model, parent, key, index, 'string', readString(), depth, limits);
    else if (c === '-' || (c >= '0' && c <= '9')) {
      NUMBER.lastIndex = pos;
      const m = NUMBER.exec(text);
      if (!m) fail('Bad number');
      pos += m[0].length;
      node = makeNode(model, parent, key, index, 'number', m[0], depth, limits);
    } else if (text.startsWith('true', pos)) { pos += 4; node = makeNode(model, parent, key, index, 'boolean', 'true', depth, limits); }
    else if (text.startsWith('false', pos)) { pos += 5; node = makeNode(model, parent, key, index, 'boolean', 'false', depth, limits); }
    else if (text.startsWith('null', pos)) { pos += 4; node = makeNode(model, parent, key, index, 'null', 'null', depth, limits); }
    else fail(`Unexpected character ${JSON.stringify(c)}`);
    node.end = model.nodes.length;
  }

  readValue(-1, null, 0, 0);
  skip();
  if (pos < text.length) fail('Unexpected data after the JSON value');
  return model;
}

// ───────── from a value ─────────

/** Builds a model from a JavaScript value (what JSON.parse returns, or any plain data). Numbers lose digits beyond double precision. */
export function buildModel(value, options = {}) {
  const limits = limitsFor(options);
  const model = { nodes: [], root: 0 };
  const seen = new Set(); // containers on the current path: a cycle is a depth error, not a hang
  const walk = (parent, key, index, v, depth) => {
    if (depth > limits.maxDepth) throw new JsonLimitError('depth', limits.maxDepth);
    if (v && typeof v === 'object' && typeof v.toJSON === 'function') v = v.toJSON();
    let node;
    if (v && typeof v === 'object') {
      if (seen.has(v)) throw new JsonLimitError('depth', limits.maxDepth);
      seen.add(v);
      const isArray = Array.isArray(v);
      node = makeNode(model, parent, key, index, isArray ? 'array' : 'object', null, depth, limits);
      if (isArray) for (let i = 0; i < v.length; i += 1) walk(node.id, i, i, v[i], depth + 1);
      else {
        let i = 0;
        for (const name of Object.keys(v)) {
          const member = v[name];
          if (member === undefined || typeof member === 'function' || typeof member === 'symbol') continue;
          walk(node.id, name, i, member, depth + 1);
          i += 1;
        }
      }
      seen.delete(v);
    } else if (typeof v === 'string') node = makeNode(model, parent, key, index, 'string', v, depth, limits);
    else if (typeof v === 'number' && Number.isFinite(v)) node = makeNode(model, parent, key, index, 'number', String(v), depth, limits);
    else if (typeof v === 'bigint') node = makeNode(model, parent, key, index, 'number', String(v), depth, limits);
    else if (typeof v === 'boolean') node = makeNode(model, parent, key, index, 'boolean', String(v), depth, limits);
    else node = makeNode(model, parent, key, index, 'null', 'null', depth, limits);
    node.end = model.nodes.length;
  };
  walk(-1, null, 0, value, 0);
  return model;
}

/** How many nodes and how deep. */
export function statsOf(model) {
  let depth = 0;
  for (const node of model.nodes) if (node.depth > depth) depth = node.depth;
  return { nodes: model.nodes.length, depth };
}

// ───────── paths ─────────

const DOT_NAME = /^[\p{L}_$][\p{L}\p{N}_$]*$/u;

/** One path step: .name for plain names (Arabic included), ["any name"] for the rest, [3] for an index. */
export function formatSegment(key) {
  if (typeof key === 'number') return `[${key}]`;
  return DOT_NAME.test(key) ? `.${key}` : `[${JSON.stringify(key)}]`;
}

/** The JSONPath of a node: $.items[3].name */
export function pathOf(model, id) {
  const parts = [];
  for (let node = model.nodes[id]; node && node.parent !== -1; node = model.nodes[node.parent]) parts.push(formatSegment(node.key));
  return `$${parts.reverse().join('')}`;
}

/** The node a path names (the form pathOf writes), or -1. */
export function resolvePath(model, path) {
  const text = String(path ?? '').trim();
  if (!text.startsWith('$')) return -1;
  let node = model.nodes[model.root];
  let pos = 1;
  while (pos < text.length) {
    if (!node || !node.children) return -1;
    let name;
    if (text[pos] === '.') {
      const m = /^[\p{L}\p{N}_$]+/u.exec(text.slice(pos + 1));
      if (!m) return -1;
      name = m[0];
      pos += 1 + m[0].length;
    } else if (text[pos] === '[') {
      if (text[pos + 1] === '"') {
        let end = pos + 2;
        while (end < text.length && text[end] !== '"') end += text[end] === '\\' ? 2 : 1;
        if (text[end + 1] !== ']') return -1;
        try { name = JSON.parse(text.slice(pos + 1, end + 1)); } catch { return -1; }
        pos = end + 2;
      } else {
        const close = text.indexOf(']', pos);
        const digits = close === -1 ? '' : text.slice(pos + 1, close);
        if (!/^\d+$/.test(digits)) return -1;
        name = Number(digits);
        pos = close + 1;
      }
    } else return -1;
    const next = node.children.map((c) => model.nodes[c]).find((child) => (node.kind === 'array' ? child.key === name : String(child.key) === String(name)));
    if (!next) return -1;
    node = next;
  }
  return node.id;
}

export function ancestorsOf(model, id) {
  const list = [];
  for (let p = model.nodes[id]?.parent; p !== undefined && p !== -1; p = model.nodes[p].parent) list.push(p);
  return list.reverse();
}

// ───────── what is on screen ─────────

export const isContainer = (node) => node.kind === 'object' || node.kind === 'array';

/** Ids of every container that has members (what "expand all" opens). */
export function expandableIds(model) {
  const ids = new Set();
  for (const node of model.nodes) if (node.children?.length) ids.add(node.id);
  return ids;
}

/** Ids of the containers shallower than `depth`: depth 1 opens the root only. */
export function idsToDepth(model, depth) {
  const ids = new Set();
  for (const node of model.nodes) if (node.children?.length && node.depth < depth) ids.add(node.id);
  return ids;
}

/** The visible rows, in order: ids, skipping what a collapsed container holds. O(visible rows). */
export function visibleRows(model, expanded) {
  const rows = [];
  const nodes = model.nodes;
  for (let i = 0; i < nodes.length;) {
    rows.push(i);
    const node = nodes[i];
    i = node.children?.length && !expanded.has(i) ? node.end : i + 1;
  }
  return rows;
}

// ───────── search ─────────

/** Text for comparing: case, Arabic marks, letter variants and Arabic-Indic digits do not matter. */
export function fold(text) {
  return String(text)
    .toLowerCase()
    .replace(/[\u064B-\u065F\u0670\u0640]/g, '')
    .replace(/[أإآٱ]/g, 'ا')
    .replace(/ى/g, 'ي')
    .replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x660))
    .replace(/[۰-۹]/g, (d) => String(d.charCodeAt(0) - 0x6f0));
}

/** Ids of the nodes whose key or value contains the text, in document order. */
export function searchModel(model, query, { keys = true, values = true, limit = 10_000 } = {}) {
  const needle = fold(String(query ?? '').trim());
  if (!needle) return [];
  const found = [];
  for (const node of model.nodes) {
    const keyHit = keys && node.parent !== -1 && typeof node.key === 'string' && fold(node.key).includes(needle);
    const valueHit = values && node.value !== null && fold(node.value).includes(needle);
    if (keyHit || valueHit) { found.push(node.id); if (found.length >= limit) break; }
  }
  return found;
}

// ───────── text out ─────────

/** The JSON text of a subtree, numbers as they were written. */
export function serializeNode(model, id, indent = 2) {
  const out = [];
  const pad = (n) => (indent ? `\n${' '.repeat(indent * n)}` : '');
  const write = (node, level) => {
    if (!node.children) { out.push(node.kind === 'string' ? JSON.stringify(node.value) : node.value); return; }
    const [open, close] = node.kind === 'array' ? ['[', ']'] : ['{', '}'];
    if (!node.children.length) { out.push(open + close); return; }
    out.push(open);
    node.children.forEach((childId, i) => {
      const child = model.nodes[childId];
      out.push((i ? ',' : '') + pad(level + 1));
      if (node.kind === 'object') out.push(`${JSON.stringify(child.key)}:${indent ? ' ' : ''}`);
      write(child, level + 1);
    });
    out.push(pad(level) + close);
  };
  write(model.nodes[id], 0);
  return out.join('');
}

// ───────── display ─────────

const segmenter = typeof Intl !== 'undefined' && Intl.Segmenter ? new Intl.Segmenter(undefined, { granularity: 'grapheme' }) : null;

/** Cuts a text to `max` characters as a person counts them (letters with their marks, emoji whole). */
export function truncateText(text, max) {
  if (text.length <= max) return { text, truncated: false };
  const chars = segmenter ? Array.from(segmenter.segment(text), (s) => s.segment) : Array.from(text);
  if (chars.length <= max) return { text, truncated: false };
  return { text: chars.slice(0, max).join(''), truncated: true };
}
