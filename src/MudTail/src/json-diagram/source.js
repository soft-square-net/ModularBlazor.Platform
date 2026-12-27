// Working on the JSON *text* (no DOM): where a node sits in the source, and a repair for the usual mistakes.
//
//   locate(text, indices)  → { start, end, line, column, endLine, endColumn } of the member at that child-index chain
//   repairJson(text)       → { text, fixes: [...], changed }   comments, trailing commas, 'single quotes', bare keys,
//                            True/None/undefined, a missing closing bracket. It only rewrites text; the caller parses it.

import { lineColumn } from './model.js';

const isSpace = (c) => c === 32 || c === 9 || c === 10 || c === 13 || c === 0xfeff;

function skipSpace(text, i) {
  while (i < text.length && isSpace(text.charCodeAt(i))) i++;
  return i;
}

function skipString(text, i) {
  i++;
  while (i < text.length) {
    const c = text[i];
    if (c === '\\') i += 2;
    else if (c === '"') return i + 1;
    else i++;
  }
  return i;
}

function skipValue(text, i) {
  i = skipSpace(text, i);
  const c = text[i];
  if (c === '"') return skipString(text, i);
  if (c === '{' || c === '[') {
    let depth = 0;
    while (i < text.length) {
      const d = text[i];
      if (d === '"') { i = skipString(text, i); continue; }
      if (d === '{' || d === '[') depth++;
      else if (d === '}' || d === ']') { depth--; if (depth === 0) return i + 1; }
      i++;
    }
    return i;
  }
  while (i < text.length && !isSpace(text.charCodeAt(i)) && !',]}'.includes(text[i])) i++;
  return i;
}

/**
 * Where the member that `indices` names starts and ends in `text`. `indices` is the position of each step among its
 * siblings (a model node's `index`, root to leaf), so duplicate keys are told apart. An object member starts at its key.
 * Returns null when the text does not have that shape.
 */
export function locate(text, indices) {
  let pos = skipSpace(text, 0);
  if (!indices.length) return range(text, pos, skipValue(text, pos));
  let start = pos;
  let end = pos;
  for (let step = 0; step < indices.length; step++) {
    const open = text[pos];
    if (open !== '{' && open !== '[') return null;
    const isObject = open === '{';
    pos = skipSpace(text, pos + 1);
    let found = false;
    for (let n = 0; pos < text.length && text[pos] !== '}' && text[pos] !== ']'; n++) {
      const memberStart = pos;
      if (isObject) {
        if (text[pos] !== '"') return null;
        pos = skipSpace(text, skipString(text, pos));
        if (text[pos] !== ':') return null;
        pos = skipSpace(text, pos + 1);
      }
      if (n === indices[step]) {
        start = memberStart;
        end = skipValue(text, pos);
        found = true;
        break;
      }
      pos = skipSpace(text, skipValue(text, pos));
      if (text[pos] === ',') pos = skipSpace(text, pos + 1);
    }
    if (!found) return null;
    if (step < indices.length - 1) {
      // go on inside the value of the member just found
      pos = isObject ? skipSpace(text, skipString(text, start)) : start;
      if (isObject) pos = skipSpace(text, pos + 1);
    }
  }
  return range(text, start, end);
}

function range(text, start, end) {
  const a = lineColumn(text, start);
  const b = lineColumn(text, end);
  return { start, end, line: a.line, column: a.column, endLine: b.line, endColumn: b.column };
}

/** The chain of child indices from the root to a node, for locate(). */
export function indicesOf(model, id) {
  const list = [];
  for (let node = model.nodes[id]; node && node.parent !== -1; node = model.nodes[node.parent]) list.push(node.index);
  return list.reverse();
}

// ───────── repair ─────────

const LITERALS = { true: 'true', false: 'false', null: 'null', True: 'true', False: 'false', None: 'null', undefined: 'null', NaN: 'null', Infinity: 'null' };
const QUOTES = { '"': '"', "'": "'", '“': '”', '‘': '’' };

export function repairJson(input) {
  const text = String(input ?? '');
  const fixes = new Set();
  const out = [];
  const stack = [];
  let i = 0;
  if (text.charCodeAt(0) === 0xfeff) { fixes.add('bom'); i = 1; }

  const significant = (from = out.length - 1) => { for (let k = from; k >= 0; k--) if (out[k].trim()) return k; return -1; };
  const lastSignificant = () => significant();
  // inside an object, a key with no value after it (the text stopped, or a stray quote) is dropped, with the comma before it
  const dropDanglingKey = () => {
    if (stack[stack.length - 1] !== '}') return;
    const k = significant();
    if (k < 0 || !out[k].startsWith('"')) return;
    const before = significant(k - 1);
    if (before < 0 || (out[before] !== ',' && out[before] !== '{')) return;
    out.length = k;
    fixes.add('danglingKey');
  };

  while (i < text.length) {
    const c = text[i];
    if (isSpace(text.charCodeAt(i))) { out.push(c); i++; continue; }
    if (c === '/' && text[i + 1] === '/') { fixes.add('comments'); while (i < text.length && text[i] !== '\n') i++; continue; }
    if (c === '/' && text[i + 1] === '*') {
      fixes.add('comments');
      const close = text.indexOf('*/', i + 2);
      i = close < 0 ? text.length : close + 2;
      continue;
    }
    if (c in QUOTES) {
      const close = QUOTES[c];
      i++;
      let body = '';
      while (i < text.length && text[i] !== close) {
        if (text[i] === '\\' && i + 1 < text.length) {
          const n = text[i + 1];
          body += n === "'" ? "'" : text.slice(i, i + 2);
          i += 2;
        } else if (text[i] === '"') { body += '\\"'; i++; }
        else if (text[i] === '\n') { body += '\\n'; fixes.add('newlines'); i++; }
        else if (text[i] === '\r') i++;
        else body += text[i++];
      }
      i++;
      if (c !== '"') fixes.add('quotes');
      out.push(`"${body}"`);
      continue;
    }
    if (c === '{' || c === '[') { stack.push(c === '{' ? '}' : ']'); out.push(c); i++; continue; }
    if (c === '}' || c === ']') {
      dropDanglingKey();
      const k = lastSignificant();
      if (k >= 0 && out[k] === ',') { out.splice(k, 1); fixes.add('trailingComma'); }
      if (stack.length) stack.pop();
      out.push(c);
      i++;
      continue;
    }
    if (c === ',' || c === ':') { out.push(c); i++; continue; }
    // a bare word or a number
    let j = i;
    while (j < text.length && !isSpace(text.charCodeAt(j)) && !',:]}{["\'“‘'.includes(text[j]) && !(text[j] === '/' && (text[j + 1] === '/' || text[j + 1] === '*'))) j++;
    const word = text.slice(i, j);
    i = j;
    if (/^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$/.test(word)) {
      let n = word;
      if (n[0] === '+') { n = n.slice(1); fixes.add('numbers'); }
      if (/^-?\./.test(n)) { n = n.replace('.', '0.'); fixes.add('numbers'); }
      if (/\.$/.test(n)) { n = n.slice(0, -1); fixes.add('numbers'); }
      out.push(n);
    } else if (word in LITERALS) {
      if (LITERALS[word] !== word) fixes.add('literals');
      out.push(LITERALS[word]);
    } else {
      // a bare word: a key when a colon follows, else a string
      const after = skipSpace(text, i);
      fixes.add(text[after] === ':' ? 'bareKeys' : 'bareWords');
      out.push(JSON.stringify(word));
    }
  }
  // a document that stops early: close what is open (and drop a dangling comma)
  if (stack.length) {
    fixes.add('closers');
    dropDanglingKey();
    const k = lastSignificant();
    if (k >= 0 && (out[k] === ',' || out[k] === ':')) { if (out[k] === ':') out.push('null'); else out.splice(k, 1); }
    while (stack.length) out.push(stack.pop());
  }
  const result = out.join('');
  return { text: result, fixes: [...fixes], changed: result !== text };
}
