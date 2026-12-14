import { test } from 'node:test';
import assert from 'node:assert/strict';
import * as pdfjs from 'pdfjs-dist/legacy/build/pdf.mjs';
import { toPlan, wallsFrom } from './cad.js';
import { metresPerPoint, parsePdf, pdfLayers, scaleIn } from './pdf-lines.js';

/** Metres at 1:100 → points. */
const pt = (m) => ((m * 10) / 25.4) * 72;
const rect = (x, y, w, h) => `${pt(x)} ${pt(y)} ${pt(w)} ${pt(h)} re S`;

function pdfOf(content, { resources = '', catalog = '', objects = [] } = {}) {
  const all = [`<< /Type /Catalog /Pages 2 0 R ${catalog} >>`, '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 220] /Contents 4 0 R /Resources << ${resources} >> >>`,
    `<< /Length ${content.length} >>\nstream\n${content}\nendstream`, ...objects];
  let out = '%PDF-1.6\n';
  const offsets = all.map((body, i) => { const at = out.length; out += `${i + 1} 0 obj\n${body}\nendobj\n`; return at; });
  const table = out.length;
  out += `xref\n0 ${all.length + 1}\n0000000000 65535 f \n${offsets.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}`;
  out += `trailer\n<< /Size ${all.length + 1} /Root 1 0 R >>\nstartxref\n${table}\n%%EOF`;
  return new TextEncoder().encode(out);
}

const room = `${rect(1, 1, 6, 4)}\n${rect(1.2, 1.2, 5.6, 3.6)}`;

test('the walls of a vector PDF page: heaviest lines, at the scale on the sheet', async () => {
  const content = `q 1.4 w\n${room}\nQ q 0.25 w ${rect(2, 2, 1, 0.6)} Q\n1 g 0 0 300 220 re f\n0.1 w 2 2 296 216 re S\nBT /F1 8 Tf 10 8 Td (Ground floor  1:100) Tj ET`;
  const parsed = await parsePdf(pdfOf(content, { resources: '/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>' }), pdfjs);
  assert.equal(parsed.scale, 100);
  const layers = pdfLayers(parsed.shapes);
  assert.deepEqual(layers.map((l) => l.role).sort(), ['other', 'wall']);
  const plan = toPlan(parsed.shapes.filter((s) => layers.find((l) => l.name === s.layer).role === 'wall'), metresPerPoint(parsed.scale));
  assert.ok(Math.abs(plan.width - 6) < 0.01 && Math.abs(plan.depth - 4) < 0.01, `${plan.width} × ${plan.depth}`);
  const { walls } = wallsFrom(plan.shapes, layers);
  assert.equal(walls.length, 4);
  assert.ok(walls.every((w) => Math.abs(w.thickness - 0.2) < 0.01));
});

test('the layers of a PDF keep their names, and lines turn with the page', async () => {
  const content = `/OC /L1 BDC 0.5 w ${room} EMC\n2 w ${pt(1)} ${pt(1)} m ${pt(2)} ${pt(1)} l S`;
  const data = pdfOf(content, { resources: '/Properties << /L1 5 0 R >>', catalog: '/OCProperties << /OCGs [5 0 R] /D << >> >>', objects: ['<< /Type /OCG /Name (A-WALL) >>'] });
  const parsed = await parsePdf(data, pdfjs);
  const layers = pdfLayers(parsed.shapes);
  assert.equal(layers.find((l) => l.name === 'A-WALL').role, 'wall');
  assert.equal(layers.find((l) => l.name !== 'A-WALL').role, 'other');
});

test('the scale written on a sheet', () => {
  assert.equal(scaleIn('Plan 1 : 50, detail 1:20, again 1:50'), 50);
  assert.equal(scaleIn('no scale here'), 100);
});
