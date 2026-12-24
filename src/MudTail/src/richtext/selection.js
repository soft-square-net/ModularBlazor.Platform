// What the editor's link commands act on, read from a ProseMirror state. Pure functions, no DOM, so they run in tests.

/** The link at the selection: { from, to, href }, or null. */
export function linkAt(state) {
  const { from, to, empty, $from } = state.selection;
  const { link } = state.schema.marks;
  if (!empty) {
    let href = null;
    state.doc.nodesBetween(from, to, (node) => {
      const mark = link.isInSet(node.marks);
      if (mark && href === null) href = mark.attrs.href;
    });
    return href === null ? null : { from, to, href };
  }
  const parent = $from.parent;
  const start = $from.start();
  const at = $from.parentOffset;
  const runs = [];
  parent.forEach((node, offset) => {
    runs.push({ from: start + offset, to: start + offset + node.nodeSize, mark: link.isInSet(node.marks) });
  });
  const index = runs.findIndex((r) => r.mark && r.from - start <= at && at <= r.to - start);
  if (index < 0) return null;
  const href = runs[index].mark.attrs.href;
  let first = index;
  let last = index;
  while (first > 0 && runs[first - 1].mark?.attrs.href === href) first--;
  while (last < runs.length - 1 && runs[last + 1].mark?.attrs.href === href) last++;
  return { from: runs[first].from, to: runs[last].to, href };
}

/** What a keyword link goes on: the selected words without the spaces around them, the link at the caret, or the caret. */
export function keywordTarget(state) {
  const { empty, from, to, $from, $to } = state.selection;
  if (empty) {
    const link = linkAt(state);
    return link ? { from: link.from, to: link.to } : { from, to };
  }
  // A double click takes the space after the word too: it is not part of the link.
  if (!$from.sameParent($to) || !$from.parent.isTextblock) return { from, to };
  const words = state.doc.textBetween(from, to, ' ', '\ufffc');
  const start = words.length - words.trimStart().length;
  const end = words.length - words.trimEnd().length;
  return start + end < words.length ? { from: from + start, to: to - end } : { from, to: from };
}

/** The words of a range, as a search takes them: one line, single spaces. */
export const wordsOf = (doc, { from, to }) => doc.textBetween(from, to, ' ', ' ').replace(/\s+/g, ' ').trim();
