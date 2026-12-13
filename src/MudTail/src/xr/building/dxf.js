// MudTail XR: reads an ASCII DXF drawing into plain polylines. Only what a floor plan needs: lines, polylines (with
// their arcs), arcs, circles and blocks. Coordinates stay in the drawing's own units, with Y up.

const MAX_SHAPES = 100000;
const UNITS = { 1: 0.0254, 2: 0.3048, 4: 0.001, 5: 0.01, 6: 1 }; // $INSUNITS → metres
const CODEPAGES = { ANSI_1250: 'windows-1250', ANSI_1251: 'windows-1251', ANSI_1252: 'windows-1252', ANSI_1256: 'windows-1256' };

const failure = (code) => Object.assign(new Error(code), { code });

/** The file's text. Throws { code: 'dwg' | 'binary' } for what cannot be read. */
export function decodeDxf(buffer) {
  const bytes = new Uint8Array(buffer);
  const head = new TextDecoder('latin1').decode(bytes.subarray(0, 22));
  if (head.startsWith('AC10')) throw failure('dwg');
  if (head.startsWith('AutoCAD Binary DXF')) throw failure('binary');
  const start = new TextDecoder('latin1').decode(bytes.subarray(0, 4096));
  // Since AutoCAD 2007 the text is UTF-8; older files use a Windows code page named in the header.
  const version = /\$ACADVER\s+1\s+(AC\d{4})/.exec(start)?.[1] ?? '';
  const page = /\$DWGCODEPAGE\s+3\s+(\S+)/.exec(start)?.[1]?.toUpperCase();
  return new TextDecoder(version && version < 'AC1021' ? CODEPAGES[page] ?? 'windows-1252' : 'utf-8').decode(bytes);
}

const unescape = (s) => s.replace(/\\U\+([0-9a-fA-F]{4})/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)));

/** [code, value] pairs, grouped into records that each start at code 0. */
function records(text) {
  const lines = text.split(/\r\n|\r|\n/);
  const out = [];
  let current = null;
  for (let i = 0; i + 1 < lines.length; i += 2) {
    const code = parseInt(lines[i], 10);
    const value = lines[i + 1].trim();
    if (code === 0) out.push(current = { type: value, pairs: [] });
    else current?.pairs.push([code, value]);
  }
  return out;
}

const valueOf = (record, code) => record.pairs.find((p) => p[0] === code)?.[1];
const numberOf = (record, code, fallback = 0) => {
  const n = Number(valueOf(record, code));
  return Number.isFinite(n) ? n : fallback;
};

/** Points along an arc from angle `from`, turning `sweep` radians (positive: counter-clockwise). */
function arcPoints([cx, cy], radius, from, sweep) {
  const steps = Math.max(2, Math.ceil(Math.abs(sweep) / (Math.PI / 12)));
  return Array.from({ length: steps + 1 }, (_, i) => {
    const a = from + (sweep * i) / steps;
    return [cx + radius * Math.cos(a), cy + radius * Math.sin(a)];
  });
}

/** The points between a and b of a polyline segment that bulges (bulge = tan of a quarter of the arc's angle). */
function bulged(a, b, bulge) {
  if (!bulge) return [b];
  const chord = Math.hypot(b[0] - a[0], b[1] - a[1]);
  if (!chord) return [b];
  const sweep = 4 * Math.atan(bulge);
  const radius = chord / (2 * Math.sin(Math.abs(sweep) / 2));
  const h = radius * Math.cos(sweep / 2) * Math.sign(bulge);
  const centre = [(a[0] + b[0]) / 2 - ((b[1] - a[1]) / chord) * h, (a[1] + b[1]) / 2 + ((b[0] - a[0]) / chord) * h];
  return arcPoints(centre, radius, Math.atan2(a[1] - centre[1], a[0] - centre[0]), sweep).slice(1);
}

function polyline(vertices, closed) {
  if (vertices.length < 2) return null;
  const points = [vertices[0].point];
  const count = closed ? vertices.length : vertices.length - 1;
  for (let i = 0; i < count; i++) points.push(...bulged(vertices[i].point, vertices[(i + 1) % vertices.length].point, vertices[i].bulge));
  return points;
}

/** The points of one drawing record, or null when it is not a line-like thing. */
function outline(record, vertices) {
  if (record.type === 'LINE') return [[numberOf(record, 10), numberOf(record, 20)], [numberOf(record, 11), numberOf(record, 21)]];
  const flags = numberOf(record, 70);
  if (record.type === 'LWPOLYLINE') {
    const list = [];
    for (const [code, value] of record.pairs) {
      if (code === 10) list.push({ point: [Number(value), 0], bulge: 0 });
      else if (code === 20 && list.length) list.at(-1).point[1] = Number(value);
      else if (code === 42 && list.length) list.at(-1).bulge = Number(value);
    }
    return polyline(list, flags & 1);
  }
  if (record.type === 'POLYLINE') return flags & 80 ? null : polyline(vertices, flags & 1); // not a mesh
  const centre = [numberOf(record, 10), numberOf(record, 20)];
  const radius = numberOf(record, 40);
  if (radius <= 0) return null;
  if (record.type === 'CIRCLE') return arcPoints(centre, radius, 0, Math.PI * 2);
  if (record.type === 'ARC') {
    const from = (numberOf(record, 50) * Math.PI) / 180;
    let sweep = (numberOf(record, 51) * Math.PI) / 180 - from;
    while (sweep <= 0) sweep += Math.PI * 2;
    return arcPoints(centre, radius, from, sweep);
  }
  return null;
}

/** Records of a section or block, with a polyline's vertices gathered onto it. */
function entities(list) {
  const out = [];
  for (let i = 0; i < list.length; i++) {
    const record = list[i];
    const vertices = [];
    if (record.type === 'POLYLINE') {
      while (list[i + 1]?.type === 'VERTEX') {
        const v = list[++i];
        vertices.push({ point: [numberOf(v, 10), numberOf(v, 20)], bulge: numberOf(v, 42) });
      }
    }
    if (numberOf(record, 67) !== 1) out.push({ record, vertices }); // 67 = 1 is the paper (print) layout
  }
  return out;
}

/**
 * text → { metresPerUnit (0 when the file does not say), shapes: [{ layer, points, part }] }.
 * `part` groups what came from one inserted block: { id, name }, else null.
 */
export function parseDxf(text) {
  const list = records(text);
  if (!list.some((r) => r.type === 'SECTION')) throw failure('not-dxf');
  const blocks = new Map();
  let top = [];
  let metresPerUnit = 0;
  for (let i = 0; i < list.length; i++) {
    if (list[i].type !== 'SECTION') continue;
    const name = valueOf(list[i], 2);
    let end = i + 1;
    while (end < list.length && list[end].type !== 'ENDSEC') end++;
    if (name === 'HEADER') {
      const pairs = list[i].pairs;
      const at = pairs.findIndex(([code, value]) => code === 9 && value === '$INSUNITS');
      if (at >= 0) metresPerUnit = UNITS[Number(pairs.slice(at + 1).find(([code]) => code === 70)?.[1])] ?? 0;
    } else if (name === 'ENTITIES') top = list.slice(i + 1, end);
    else if (name === 'BLOCKS') {
      let block = null;
      for (const record of list.slice(i + 1, end)) {
        if (record.type === 'BLOCK') block = { name: valueOf(record, 2) ?? '', base: [numberOf(record, 10), numberOf(record, 20)], records: [] };
        else if (record.type === 'ENDBLK') { if (block) blocks.set(block.name, block); block = null; }
        else block?.records.push(record);
      }
    }
    i = end;
  }

  const shapes = [];
  let parts = 0;
  const walk = (items, place, layer, part, depth) => {
    for (const { record, vertices } of entities(items)) {
      if (shapes.length >= MAX_SHAPES) return;
      const own = unescape(valueOf(record, 8) ?? '0');
      const name = own === '0' && layer ? layer : own; // layer 0 inside a block takes the insert's layer
      const flip = numberOf(record, 230, 1) < 0 && record.type !== 'LINE' ? -1 : 1; // a mirrored object
      if (record.type === 'INSERT') {
        const block = blocks.get(valueOf(record, 2));
        if (!block || depth >= 4) continue;
        const angle = (numberOf(record, 50) * Math.PI) / 180;
        const sx = numberOf(record, 41, 1);
        const sy = numberOf(record, 42, 1);
        const at = [numberOf(record, 10), numberOf(record, 20)];
        const inner = ([x, y]) => {
          const dx = (x - block.base[0]) * sx;
          const dy = (y - block.base[1]) * sy;
          return place([(at[0] + dx * Math.cos(angle) - dy * Math.sin(angle)) * flip, at[1] + dx * Math.sin(angle) + dy * Math.cos(angle)]);
        };
        walk(block.records, inner, name, part ?? { id: ++parts, name: unescape(block.name) }, depth + 1);
        continue;
      }
      const points = outline(record, vertices)?.map(([x, y]) => place([x * flip, y]));
      if (points?.every((p) => Number.isFinite(p[0]) && Number.isFinite(p[1]))) shapes.push({ layer: name, points, part });
    }
  };
  walk(top, (p) => p, '', null, 0);
  return { metresPerUnit, shapes };
}
