// A small line diff (longest common subsequence), without Monaco: MudMonacoDiff's fallback view when Monaco can't load,
// and its change list before Monaco has computed one. Monaco's own diff (better, with character changes) takes over
// once it runs. Unit-tested in lineDiff.test.js.

/** Above this many line pairs the LCS table is too big: the diff becomes "everything changed". */
export const MAX_CELLS = 4_000_000;

export function splitLines(text) {
  const s = String(text ?? '');
  return s === '' ? [] : s.replace(/\r\n?/g, '\n').split('\n');
}

/**
 * The lines of a unified diff: [{ type: 'same' | 'removed' | 'added', text, original?, modified? }] where original /
 * modified are 1-based line numbers on each side.
 */
export function diffLines(originalText, modifiedText) {
  const a = splitLines(originalText);
  const b = splitLines(modifiedText);
  // Common head and tail first: most edits are small, and this keeps the table small.
  let head = 0;
  while (head < a.length && head < b.length && a[head] === b[head]) head++;
  let tail = 0;
  while (tail < a.length - head && tail < b.length - head && a[a.length - 1 - tail] === b[b.length - 1 - tail]) tail++;
  const am = a.slice(head, a.length - tail);
  const bm = b.slice(head, b.length - tail);

  const out = [];
  for (let i = 0; i < head; i++) out.push({ type: 'same', text: a[i], original: i + 1, modified: i + 1 });

  if ((am.length + 1) * (bm.length + 1) > MAX_CELLS) {
    am.forEach((text, i) => out.push({ type: 'removed', text, original: head + i + 1 }));
    bm.forEach((text, i) => out.push({ type: 'added', text, modified: head + i + 1 }));
  } else {
    // lcs[i][j]: the LCS length of am[i…] and bm[j…], as one flat array.
    const w = bm.length + 1;
    const lcs = new Uint32Array((am.length + 1) * w);
    for (let i = am.length - 1; i >= 0; i--) {
      for (let j = bm.length - 1; j >= 0; j--) {
        lcs[i * w + j] = am[i] === bm[j] ? lcs[(i + 1) * w + j + 1] + 1 : Math.max(lcs[(i + 1) * w + j], lcs[i * w + j + 1]);
      }
    }
    let i = 0;
    let j = 0;
    while (i < am.length || j < bm.length) {
      if (i < am.length && j < bm.length && am[i] === bm[j]) {
        out.push({ type: 'same', text: am[i], original: head + i + 1, modified: head + j + 1 });
        i++; j++;
      } else if (j < bm.length && (i === am.length || lcs[i * w + j + 1] > lcs[(i + 1) * w + j])) {
        out.push({ type: 'added', text: bm[j], modified: head + j + 1 });
        j++;
      } else {
        out.push({ type: 'removed', text: am[i], original: head + i + 1 });
        i++;
      }
    }
  }

  for (let k = 0; k < tail; k++) {
    const ai = a.length - tail + k;
    const bi = b.length - tail + k;
    out.push({ type: 'same', text: a[ai], original: ai + 1, modified: bi + 1 });
  }
  return out;
}

/**
 * The changes as line ranges, in Monaco's shape: [{ originalStart, originalEnd, modifiedStart, modifiedEnd }].
 * A pure insertion has originalEnd 0 (originalStart is the line before it); a pure deletion has modifiedEnd 0.
 */
export function changeRanges(lines) {
  const ranges = [];
  let cur = null;
  let lastOriginal = 0;
  let lastModified = 0;
  for (const line of lines) {
    if (line.type === 'same') {
      if (cur) ranges.push(cur);
      cur = null;
      lastOriginal = line.original;
      lastModified = line.modified;
      continue;
    }
    if (!cur) cur = { originalStart: lastOriginal, originalEnd: 0, modifiedStart: lastModified, modifiedEnd: 0 };
    if (line.type === 'removed') {
      if (!cur.originalEnd) cur.originalStart = line.original;
      cur.originalEnd = line.original;
      lastOriginal = line.original;
    } else {
      if (!cur.modifiedEnd) cur.modifiedStart = line.modified;
      cur.modifiedEnd = line.modified;
      lastModified = line.modified;
    }
  }
  if (cur) ranges.push(cur);
  return ranges;
}

/** Monaco's ILineChange[] in the same shape as changeRanges. */
export function fromMonacoChanges(changes) {
  return (changes ?? []).map((c) => ({
    originalStart: c.originalStartLineNumber,
    originalEnd: c.originalEndLineNumber,
    modifiedStart: c.modifiedStartLineNumber,
    modifiedEnd: c.modifiedEndLineNumber,
  }));
}
