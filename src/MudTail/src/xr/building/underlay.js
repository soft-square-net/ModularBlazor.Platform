// MudTail XR: a drawing to trace over. A picture or one page of a PDF becomes a JPEG data URL. PDF.js (Apache-2.0) is
// fetched only when a PDF is opened.

const MAX_SIDE = 3000;

export const isPdf = (file) => file.type === 'application/pdf' || /\.pdf$/i.test(file.name);

export async function loadPdfjs() {
  // The worker is loaded on the page too, so no separate worker address has to be set up by the host.
  const [pdfjs, worker] = await Promise.all([import('pdfjs-dist/legacy/build/pdf.mjs'), import('pdfjs-dist/legacy/build/pdf.worker.mjs')]);
  globalThis.pdfjsWorker ??= worker;
  return pdfjs;
}

function toResult(canvas) {
  return { src: canvas.toDataURL('image/jpeg', 0.85), aspect: canvas.height / canvas.width };
}

function canvasOf(width, height) {
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(width));
  canvas.height = Math.max(1, Math.round(height));
  const context = canvas.getContext('2d');
  context.fillStyle = '#fff';
  context.fillRect(0, 0, canvas.width, canvas.height);
  return { canvas, context };
}

/**
 * file → { src, aspect (height / width), pages, page, metres }. metres is the paper width of a PDF page in metres
 * (0 for pictures): a starting size until the scale is set.
 */
export async function readUnderlay(file, page = 1) {
  if (!isPdf(file)) {
    const image = await createImageBitmap(file);
    const scale = Math.min(1, MAX_SIDE / Math.max(image.width, image.height));
    const { canvas, context } = canvasOf(image.width * scale, image.height * scale);
    context.drawImage(image, 0, 0, canvas.width, canvas.height);
    image.close();
    return { ...toResult(canvas), pages: 1, page: 1, metres: 0 };
  }
  const pdfjs = await loadPdfjs();
  const task = pdfjs.getDocument({ data: new Uint8Array(await file.arrayBuffer()), isEvalSupported: false });
  try {
    const doc = await task.promise;
    const number = Math.min(doc.numPages, Math.max(1, page));
    const sheet = await doc.getPage(number);
    const base = sheet.getViewport({ scale: 1 });
    const viewport = sheet.getViewport({ scale: Math.min(4, MAX_SIDE / Math.max(base.width, base.height)) });
    const { canvas, context } = canvasOf(viewport.width, viewport.height);
    await sheet.render({ canvasContext: context, viewport, canvas }).promise;
    return { ...toResult(canvas), pages: doc.numPages, page: number, metres: base.width * (0.0254 / 72) };
  } finally {
    await task.destroy();
  }
}
