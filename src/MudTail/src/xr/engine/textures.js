// MudTail XR: text and HTML drawn to canvases, so they show in the 3D scene and inside a headset (where there is no DOM).

import { sanitizeHtml } from '../safety.js';

const PX_PER_UNIT = 400;
const MAX = 2048;
const isRtl = (text) => /^[^A-Za-z\u0590-\u08FF\uFB1D-\uFEFC]*[\u0590-\u08FF\uFB1D-\uFEFC]/.test(text);

function wrapLines(ctx, text, maxWidth) {
  const lines = [];
  for (const paragraph of String(text).split('\n')) {
    let line = '';
    for (const word of paragraph.split(/\s+/)) {
      const next = line ? `${line} ${word}` : word;
      if (line && ctx.measureText(next).width > maxWidth) { lines.push(line); line = word; } else line = next;
    }
    lines.push(line);
  }
  return lines;
}

/** A canvas with the text on it; world = { width, height } keeps the glyph height at `size` units. */
export function textCanvas({ text, color, background, size }) {
  const font = 96;
  const pad = font * 0.35;
  const canvas = document.createElement('canvas');
  const ctx = canvas.getContext('2d');
  const face = `600 ${font}px system-ui, "Segoe UI", Tahoma, sans-serif`;
  ctx.font = face;
  const lines = wrapLines(ctx, text || ' ', MAX - pad * 2);
  canvas.width = Math.ceil(Math.min(MAX, Math.max(...lines.map((l) => ctx.measureText(l).width), font * 0.5) + pad * 2));
  canvas.height = Math.ceil(Math.min(MAX, lines.length * font * 1.3 + pad * 2));
  const c = canvas.getContext('2d');
  if (background) { c.fillStyle = background; c.fillRect(0, 0, canvas.width, canvas.height); }
  c.font = face;
  c.fillStyle = color;
  c.textAlign = 'center';
  c.textBaseline = 'middle';
  c.direction = isRtl(text) ? 'rtl' : 'ltr';
  if (!background) { c.shadowColor = 'rgba(0,0,0,.55)'; c.shadowBlur = font / 12; }
  lines.forEach((line, i) => c.fillText(line, canvas.width / 2, pad + font * 1.3 * (i + 0.5)));
  const unit = size / font;
  return { canvas, width: canvas.width * unit, height: canvas.height * unit };
}

function loadImage(src) {
  return new Promise((resolve, reject) => {
    const image = new Image();
    image.onload = () => resolve(image);
    image.onerror = () => reject(new Error('image failed'));
    image.src = src;
  });
}

const PANEL_CSS = 'h1{font-size:2em;margin:.2em 0 .4em}h2{font-size:1.6em;margin:.2em 0 .4em}h3{font-size:1.3em;margin:.2em 0 .4em}' +
  'p,ul,ol,table{margin:.4em 0}img{max-width:100%;height:auto}a{color:#2563eb}table{border-collapse:collapse}td,th{border:1px solid #cbd5e1;padding:.2em .5em}';

/** The panel's HTML as XHTML inside an SVG <foreignObject>. */
function panelSvg(node, width, height) {
  const holder = document.implementation.createHTMLDocument('');
  const box = holder.createElement('div');
  box.innerHTML = sanitizeHtml(node.html);
  const rtl = isRtl(box.textContent);
  box.setAttribute('dir', rtl ? 'rtl' : 'ltr');
  box.setAttribute('style', `box-sizing:border-box;width:${width / 2}px;height:${height / 2}px;overflow:hidden;padding:18px 22px;background:${node.background || 'transparent'};color:${node.color};font:18px/1.45 system-ui,"Segoe UI",Tahoma,sans-serif;text-align:start`);
  const style = holder.createElement('style');
  style.textContent = PANEL_CSS;
  box.prepend(style);
  const xhtml = new XMLSerializer().serializeToString(box);
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width / 2} ${height / 2}"><foreignObject width="${width / 2}" height="${height / 2}">${xhtml}</foreignObject></svg>`;
}

/** Text only, for browsers that will not let a drawn <foreignObject> be read back (Safari). */
function plainPanel(canvas, node) {
  const c = canvas.getContext('2d');
  c.clearRect(0, 0, canvas.width, canvas.height);
  if (node.background) { c.fillStyle = node.background; c.fillRect(0, 0, canvas.width, canvas.height); }
  const doc = new DOMParser().parseFromString(sanitizeHtml(node.html).replace(/<\/(p|div|h\d|li|tr)>|<br\s*\/?>/gi, '$&\n'), 'text/html');
  const text = doc.body.textContent.replace(/[ \t]+/g, ' ').replace(/\n\s*\n+/g, '\n').trim();
  const font = 36;
  const rtl = isRtl(text);
  c.font = `${font}px system-ui, "Segoe UI", Tahoma, sans-serif`;
  c.fillStyle = node.color;
  c.direction = rtl ? 'rtl' : 'ltr';
  c.textAlign = 'start';
  c.textBaseline = 'top';
  wrapLines(c, text, canvas.width - 80).forEach((line, i) => c.fillText(line, rtl ? canvas.width - 40 : 40, 36 + i * font * 1.4));
}

export async function panelCanvas(node) {
  const scale = Math.min(1, MAX / (Math.max(node.width, node.height) * PX_PER_UNIT));
  const width = Math.max(64, Math.round(node.width * PX_PER_UNIT * scale));
  const height = Math.max(64, Math.round(node.height * PX_PER_UNIT * scale));
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  try {
    // A data: URL, not a blob: URL, which would taint the canvas. Images inside must be data URLs to show.
    const image = await loadImage(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(panelSvg(node, width, height))}`);
    const c = canvas.getContext('2d');
    c.drawImage(image, 0, 0, width, height);
    c.getImageData(0, 0, 1, 1); // throws when the canvas is tainted
    return canvas;
  } catch {
    const fallback = document.createElement('canvas');
    fallback.width = width;
    fallback.height = height;
    plainPanel(fallback, node);
    return fallback;
  }
}
