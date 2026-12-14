// MudTail XR: the lines of a vector PDF page, in the shape the CAD import takes: polylines in points, Y up, each on a
// "layer". That is the PDF's own layer when it kept them, else how the line is drawn (width and colour), since walls are
// usually the heaviest lines. A scanned page has no lines.

import { UNIT_SIZES, layersOf } from './cad.js';

/** Metres on the ground for one point of paper, at a scale of 1:`scale`. */
export const metresPerPoint = (scale) => (UNIT_SIZES.in / 72) * scale;

const MAX_SHAPES = 100000;
const CURVE_STEPS = 8;

const times = (m, n) => [
  m[0] * n[0] + m[2] * n[1], m[1] * n[0] + m[3] * n[1],
  m[0] * n[2] + m[2] * n[3], m[1] * n[2] + m[3] * n[3],
  m[0] * n[4] + m[2] * n[5] + m[4], m[1] * n[4] + m[3] * n[5] + m[5],
];
const apply = (m, x, y) => [m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]];

/** pdf.js path data (0 move, 1 line, 2 curve, 3 quadratic, 4 close) as polylines. */
function polylines(data, matrix) {
  const out = [];
  let line = [];
  let start = [0, 0];
  let at = [0, 0];
  const flush = () => { if (line.length > 1) out.push(line); line = []; };
  const to = (p) => { if (!line.length) line.push(apply(matrix, ...at)); line.push(apply(matrix, ...p)); };
  for (let i = 0; i < data.length;) {
    const op = data[i++];
    if (op === 0) { flush(); at = start = [data[i++], data[i++]]; }
    else if (op === 1) { const p = [data[i++], data[i++]]; to(p); at = p; }
    else if (op === 2 || op === 3) {
      const points = [at];
      for (let n = op === 2 ? 3 : 2; n > 0; n--) points.push([data[i++], data[i++]]);
      for (let s = 1; s <= CURVE_STEPS; s++) {
        // De Casteljau: halve the control polygon until one point is left.
        const t = s / CURVE_STEPS;
        let p = points;
        while (p.length > 1) p = p.slice(1).map((b, k) => [p[k][0] + (b[0] - p[k][0]) * t, p[k][1] + (b[1] - p[k][1]) * t]);
        to(p[0]);
      }
      at = points.at(-1);
    } else if (op === 4) { to(start); at = start; flush(); }
    else break;
  }
  flush();
  return out;
}

const isWhite = (color) => /^#f[a-f]f[a-f]f[a-f]$/i.test(color);

/**
 * An operator list → [{ layer, points, width, filled }]. `transform` takes page space to what is wanted, `layerName(id)`
 * names a PDF layer and `page` [width, height] lets the sheet's own frame be left out.
 */
export function shapesFrom({ fnArray, argsArray }, OPS, { transform = [1, 0, 0, 1, 0, 0], layerName = () => null, page = null } = {}) {
  const strokes = new Set([OPS.stroke, OPS.closeStroke]);
  const fills = new Set([OPS.fill, OPS.eoFill]);
  const both = new Set([OPS.fillStroke, OPS.eoFillStroke, OPS.closeFillStroke, OPS.closeEOFillStroke]);
  let state = { matrix: transform, width: 1, stroke: '#000000', fill: '#000000' };
  const saved = [];
  const marked = [];
  const shapes = [];
  const save = () => saved.push({ ...state });
  const restore = () => { state = saved.pop() ?? state; };
  const isFrame = (points) => {
    if (!page) return false;
    const xs = points.map((p) => p[0]);
    const ys = points.map((p) => p[1]);
    return points.length >= 4 && Math.max(...xs) - Math.min(...xs) > page[0] * 0.8 && Math.max(...ys) - Math.min(...ys) > page[1] * 0.8;
  };

  for (let i = 0; i < fnArray.length && shapes.length < MAX_SHAPES; i++) {
    const fn = fnArray[i];
    const args = argsArray[i];
    if (fn === OPS.save) save();
    else if (fn === OPS.restore) restore();
    else if (fn === OPS.transform) state.matrix = times(state.matrix, args);
    else if (fn === OPS.paintFormXObjectBegin) { save(); if (args?.[0]) state.matrix = times(state.matrix, args[0]); }
    else if (fn === OPS.paintFormXObjectEnd) restore();
    else if (fn === OPS.setLineWidth) state.width = args[0];
    else if (fn === OPS.setGState) { for (const [key, value] of args[0] ?? []) if (key === 'LW') state.width = value; }
    else if (fn === OPS.setStrokeRGBColor) state.stroke = args[0];
    else if (fn === OPS.setFillRGBColor) state.fill = args[0];
    else if (fn === OPS.beginMarkedContent) marked.push(null);
    else if (fn === OPS.beginMarkedContentProps) marked.push(args[0] === 'OC' && args[1]?.id ? layerName(args[1].id) : null);
    else if (fn === OPS.endMarkedContent) marked.pop();
    else if (fn === OPS.constructPath) {
      const [paint, [data]] = args;
      const stroked = strokes.has(paint) || both.has(paint);
      const filled = !stroked && fills.has(paint) && !isWhite(state.fill);
      if (!data || (!stroked && !filled) || (stroked && isWhite(state.stroke))) continue;
      const m = state.matrix;
      const width = stroked ? state.width * Math.sqrt(Math.abs(m[0] * m[3] - m[1] * m[2])) : 0;
      const named = marked.findLast(Boolean);
      const layer = named ?? (stroked ? `${((width * 25.4) / 72).toFixed(2)} mm ${state.stroke}` : `■ ${state.fill}`);
      for (const points of polylines(data, m)) if (!isFrame(points)) shapes.push({ layer, points, width, filled, named: !!named });
    }
  }
  return shapes;
}

/** The layers with a first guess at which are walls: by name, else the heaviest lines there are a fair amount of. */
export function pdfLayers(shapes) {
  const layers = layersOf(shapes);
  if (layers.some((l) => l.role === 'wall')) return layers;
  const length = (points) => points.slice(1).reduce((sum, p, i) => sum + Math.hypot(p[0] - points[i][0], p[1] - points[i][1]), 0);
  const styles = new Map();
  for (const shape of shapes) {
    if (shape.named || shape.filled) continue;
    const style = styles.get(shape.layer) ?? { width: shape.width, length: 0 };
    style.length += length(shape.points);
    styles.set(shape.layer, style);
  }
  const total = [...styles.values()].reduce((sum, s) => sum + s.length, 0);
  const fair = [...styles.values()].filter((s) => s.length > total * 0.15);
  const heavy = Math.max(...fair.map((s) => s.width), 0);
  // Walls drawn as solid areas with thin outlines, or not outlined at all.
  const solid = !heavy && !styles.size;
  for (const layer of layers) {
    const style = styles.get(layer.name);
    if (layer.role === 'other' && (solid || (style && style.width >= heavy * 0.9 && style.width <= heavy * 1.5))) layer.role = 'wall';
  }
  return layers;
}

/** The scale written on the sheet ("1:100"), the most frequent one; 100 when there is none. */
export function scaleIn(text) {
  const seen = new Map();
  for (const [, n] of text.matchAll(/\b1\s*[:/]\s*(\d{2,4})\b/g)) seen.set(Number(n), (seen.get(Number(n)) ?? 0) + 1);
  return [...seen].sort((a, b) => b[1] - a[1])[0]?.[0] ?? 100;
}

/** One page of a PDF → { shapes, scale, pages, page }. */
export async function parsePdf(data, pdfjs, page = 1) {
  const task = pdfjs.getDocument({ data, isEvalSupported: false });
  try {
    const doc = await task.promise;
    const number = Math.min(doc.numPages, Math.max(1, page));
    const sheet = await doc.getPage(number);
    const view = sheet.getViewport({ scale: 1 }); // turns the page the way it is shown, Y down
    const [a, b, c, d, e, f] = view.transform;
    const layers = await doc.getOptionalContentConfig();
    const shapes = shapesFrom(await sheet.getOperatorList(), pdfjs.OPS, {
      transform: [a, -b, c, -d, e, -f],
      layerName: (id) => layers?.getGroup(id)?.name ?? null,
      page: [view.width, view.height],
    });
    const text = (await sheet.getTextContent()).items.map((item) => item.str ?? '').join(' ');
    return { shapes, scale: scaleIn(text), pages: doc.numPages, page: number };
  } finally {
    await task.destroy();
  }
}
