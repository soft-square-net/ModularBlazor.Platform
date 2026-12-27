// Export of the diagram as a stand-alone SVG (and, in a browser, a PNG made from it). The SVG is built from the layout,
// not copied from the screen, so it holds every open card (not only the ones in view), needs no stylesheet and opens
// in any viewer. Colours arrive already resolved (see readColors); text is plain <text> so it stays selectable.

import { GRAPH_DEFAULTS } from './layout.js';

export class ExportLimitError extends Error {
  constructor(width, height) {
    super(`The picture would be ${width} x ${height} pixels, more than a browser can draw.`);
    this.name = 'ExportLimitError';
    this.width = width;
    this.height = height;
  }
}

export const MAX_SIDE = 16384;
export const MAX_PIXELS = 100_000_000;

const escapeXml = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
const num = (n) => Math.round(n * 100) / 100;

export const DEFAULT_COLORS = Object.freeze({
  background: '#ffffff',
  card: '#ffffff',
  head: '#e6e3f7',
  headRoot: '#cfc8f2',
  line: '#c9c9c9',
  edge: '#8c8c8c',
  text: '#1f1f1f',
  muted: '#6b6b6b',
  accent: '#594ae2',
  string: '#2e7d32',
  number: '#b45309',
  boolean: '#7b1fa2',
  null: '#546e7a',
});

/**
 * The SVG text for a layout (what layoutGraph returns).
 * options: { rtl, colors, fontFamily, fontSize, padding, background (false → transparent), title, labels: { more(count) } }
 * Returns { svg, width, height }; an empty layout gives a small empty picture.
 */
export function buildSvg(layout, options = {}) {
  const rtl = Boolean(options.rtl);
  const c = { ...DEFAULT_COLORS, ...options.colors };
  const font = options.fontFamily ?? 'system-ui, "Segoe UI", Tahoma, sans-serif';
  const size = options.fontSize ?? 13;
  const pad = options.padding ?? 24;
  const more = options.labels?.more ?? ((n) => `… ${n} more`);
  const { x: bx, y: by, w: bw, h: bh } = layout.bounds;
  const width = Math.max(1, Math.ceil(bw + pad * 2));
  const height = Math.max(1, Math.ceil(bh + pad * 2));
  const dir = rtl ? 'rtl' : 'ltr';
  const px = GRAPH_DEFAULTS.padX;

  const parts = [];
  parts.push(`<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}" direction="${dir}" font-family="${escapeXml(font)}" font-size="${size}">`);
  if (options.title) parts.push(`<title>${escapeXml(options.title)}</title>`);
  if (options.background !== false) parts.push(`<rect width="${width}" height="${height}" fill="${c.background}"/>`);
  parts.push(`<g transform="translate(${num(pad - bx)} ${num(pad - by)})">`);

  parts.push(`<g fill="none" stroke="${c.edge}" stroke-width="1.5">`);
  for (const e of layout.edges) parts.push(`<path d="${e.d}"/>`);
  parts.push('</g>');

  // SVG's text-anchor follows the text's own direction, so it is worked out from the physical edge and the direction.
  const text = (x, y, edge, value, { fill, code = false, bold = false, italic = false }) => {
    const textDir = code ? 'ltr' : dir;
    const anchor = edge === 'middle' ? 'middle' : (edge === 'left') === (textDir === 'ltr') ? 'start' : 'end';
    const extra = `${bold ? ' font-weight="600"' : ''}${italic ? ' font-style="italic"' : ''}`;
    return `<text x="${num(x)}" y="${num(y)}" text-anchor="${anchor}" direction="${textDir}" unicode-bidi="${code ? 'isolate' : 'plaintext'}" fill="${fill}"${extra}>${escapeXml(value)}</text>`;
  };

  const startEdge = rtl ? 'right' : 'left';
  const endEdge = rtl ? 'left' : 'right';
  const fillFor = (kind) => (kind === 'string' ? c.string : kind === 'number' ? c.number : kind === 'boolean' ? c.boolean : kind === 'null' ? c.null : c.muted);

  for (const card of layout.cards) {
    const head = card.index === 0 || card.parent === -1;
    parts.push(`<g transform="translate(${num(card.x)} ${num(card.y)})">`);
    parts.push(`<rect width="${num(card.w)}" height="${num(card.h)}" rx="6" fill="${c.card}" stroke="${c.line}"/>`);
    parts.push(`<path d="M0 ${GRAPH_DEFAULTS.headerHeight}V6a6 6 0 0 1 6-6h${num(card.w - 12)}a6 6 0 0 1 6 6v${GRAPH_DEFAULTS.headerHeight - 6}z" fill="${head ? c.headRoot : c.head}"/>`);
    const startX = rtl ? card.w - px : px;
    const endX = rtl ? px : card.w - px;
    const headY = GRAPH_DEFAULTS.headerHeight / 2 + 4.5;
    parts.push(text(startX, headY, startEdge, card.header, { fill: c.text, bold: true }));
    if (card.summary) parts.push(text(endX, headY, endEdge, card.summary, { fill: c.muted, code: true }));
    card.rows.forEach((row, i) => {
      const mid = GRAPH_DEFAULTS.headerHeight + i * GRAPH_DEFAULTS.rowHeight + GRAPH_DEFAULTS.rowHeight / 2 + 4.5;
      if (row.kind === 'more') {
        parts.push(text(card.w / 2, mid, 'middle', more(row.more), { fill: c.muted }));
        return;
      }
      if (row.key) parts.push(text(startX, mid, startEdge, row.key, { fill: c.text, bold: true }));
      const code = row.kind !== 'string';
      parts.push(text(row.key ? endX : startX, mid, row.key ? endEdge : startEdge, row.text, { fill: fillFor(row.kind), code, italic: row.kind === 'null' }));
    });
    parts.push('</g>');
  }
  parts.push(`<g fill="${c.card}" stroke="${c.accent}" stroke-width="1.5">`);
  for (const e of layout.edges) parts.push(`<circle cx="${num(e.x1)}" cy="${num(e.y1)}" r="3.5"/>`);
  parts.push('</g>');
  parts.push('</g></svg>');
  return { svg: parts.join(''), width, height };
}

/** The size a PNG of the picture would have at `scale`, checked against what a canvas can hold. */
export function pngSize(width, height, scale = 2) {
  const w = Math.ceil(width * scale);
  const h = Math.ceil(height * scale);
  if (w > MAX_SIDE || h > MAX_SIDE || w * h > MAX_PIXELS) throw new ExportLimitError(w, h);
  return { width: w, height: h };
}

/** Draws the SVG text onto a canvas and returns a PNG Blob (browser only). */
export async function svgToPng(svg, width, height, scale = 2) {
  const size = pngSize(width, height, scale);
  const url = URL.createObjectURL(new Blob([svg], { type: 'image/svg+xml;charset=utf-8' }));
  try {
    const image = new Image();
    image.decoding = 'async';
    await new Promise((resolve, reject) => { image.onload = resolve; image.onerror = () => reject(new Error('The picture could not be drawn.')); image.src = url; });
    const canvas = document.createElement('canvas');
    canvas.width = size.width;
    canvas.height = size.height;
    canvas.getContext('2d').drawImage(image, 0, 0, size.width, size.height);
    return await new Promise((resolve, reject) => canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('The PNG could not be made.'))), 'image/png'));
  } finally {
    URL.revokeObjectURL(url);
  }
}

/** Turns any CSS colour (including color-mix and var results) into rgb() through a 1-pixel canvas. */
export function resolveColor(value, fallback) {
  try {
    const ctx = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
    ctx.canvas.width = ctx.canvas.height = 1;
    ctx.fillStyle = '#000';
    ctx.fillStyle = value;
    const probe = ctx.fillStyle;
    ctx.clearRect(0, 0, 1, 1);
    ctx.fillStyle = probe;
    ctx.fillRect(0, 0, 1, 1);
    const [r, g, b, a] = ctx.getImageData(0, 0, 1, 1).data;
    return a === 255 ? `rgb(${r},${g},${b})` : `rgba(${r},${g},${b},${num(a / 255)})`;
  } catch {
    return fallback;
  }
}

const parseRgb = (s) => (/rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)/.exec(s) ?? []).slice(1, 4).map(Number);
/** `pct` percent of `a` over `b`, as rgb(). */
export function mix(a, b, pct) {
  const x = parseRgb(a);
  const y = parseRgb(b);
  if (x.length !== 3 || y.length !== 3) return b;
  const k = pct / 100;
  return `rgb(${x.map((v, i) => Math.round(v * k + y[i] * (1 - k))).join(',')})`;
}

/** The export colours as the element shows them now (theme, dark mode, tokens). */
export function readColors(element) {
  const style = getComputedStyle(element);
  const get = (name, fallback) => resolveColor(style.getPropertyValue(name).trim() || fallback, fallback);
  const surface = get('--mud-palette-surface', DEFAULT_COLORS.card);
  const text = get('--mud-palette-text-primary', DEFAULT_COLORS.text);
  const primary = get('--mud-palette-primary', DEFAULT_COLORS.accent);
  return {
    background: surface,
    card: surface,
    head: mix(primary, surface, 16),
    headRoot: mix(primary, surface, 32),
    line: get('--mud-palette-lines-default', DEFAULT_COLORS.line),
    edge: mix(text, surface, 38),
    text,
    muted: mix(text, surface, 62),
    accent: primary,
    string: get('--mud-json-string', DEFAULT_COLORS.string),
    number: get('--mud-json-number', DEFAULT_COLORS.number),
    boolean: get('--mud-json-boolean', DEFAULT_COLORS.boolean),
    null: get('--mud-json-null', DEFAULT_COLORS.null),
  };
}
