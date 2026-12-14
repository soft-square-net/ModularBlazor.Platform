// MudTail XR: the 2D floor-plan editor. An SVG seen from above: trace a drawing, draw walls, put doors and windows on
// them, name rooms, group them into apartments and furnish them, and build a room from a 360° photo or by measuring it with a phone's AR. It never changes a building itself: every edit goes to onChange,
// and render() shows whatever comes back, so the Designer's undo works here too.

import { button, esc, translator } from '../ui.js';
import { distance, placedOpenings, projectOnSegment, samePoint, snapPoint, inFace, polygonArea, wallJoints, wallPieces } from './geometry.js';
import { UNIT_SIZES, drawingImage, layersOf, toPlan, unitOf, wallsFrom } from './cad.js';
import { decodeDxf, parseDxf } from './dxf.js';
import { CATALOG, CATEGORIES, MATERIALS, catalogItem, furnitureAt, partsOf, snapToWall } from './furniture.js';
import * as model from './model.js';
import { faces, pictureLines, unwrapWall } from './photo-wall.js';
import { parseRoomPlan } from './roomplan.js';
import { arSupported, requestArSession } from './measure.js';
import { CAMERA_HEIGHT, ceilingHeight, floorPoint, middle, missingSides, moveTo, onWallLine, openingFrom, openingPoints, project, quarterTurn, snapOutline, straighten, wallLine, wallPoint } from './panorama.js';
import { readUnderlay, isPdf, loadPdfjs } from './underlay.js';
import { metresPerPoint, parsePdf, pdfLayers } from './pdf-lines.js';

const TOOLS = [['select', 'Select', 'V'], ['wall', 'Wall', 'W'], ['door', 'Door', 'D'], ['window', 'Window', 'N'], ['furniture', 'Furniture', 'F'], ['scale', 'Set scale', 'K']];
const r = (v) => Math.round(v * 1000) / 1000;
const pointsAttr = (points) => points.map(([x, z]) => `${r(x)},${r(z)}`).join(' ');

/** A piece seen from above, around its own middle: its parts from the lowest to the highest. */
function symbol(placed) {
  const color = placed.color ?? catalogItem(placed.item).color;
  return partsOf(placed).slice().sort((a, b) => (a.y + a.h) - (b.y + b.h)).map((part) => {
    const fill = part.material === 'main' ? color : MATERIALS[part.material];
    const alpha = part.material === 'glass' ? ' fill-opacity=".6"' : '';
    return part.shape === 'cylinder'
      ? `<circle cx="${r(part.x)}" cy="${r(part.z)}" r="${r(part.w / 2)}" fill="${esc(fill)}"${alpha}/>`
      : `<rect x="${r(part.x - part.w / 2)}" y="${r(part.z - part.d / 2)}" width="${r(part.w)}" height="${r(part.d)}" fill="${esc(fill)}"${alpha}/>`;
  }).join('');
}

/** A catalogue piece at its own size. */
function fresh(item) {
  const [width, depth, height] = catalogItem(item).size;
  return { item, width, depth, height };
}

/**
 * deps: { t, onChange(building, { key, asset }), onLevel(levelId), resolve(ref) → url, say(text, kind),
 *         xr?, loadMeasure? (for tests) }.
 * asset: { src, name } of a drawing to add to the document; onChange then gets the building with underlay.src = 'asset:?'.
 */
export function createPlanEditor(container, deps) {
  const t = translator(deps);
  const disposers = [];
  const on = (el, type, fn, o) => { el.addEventListener(type, fn, o); disposers.push(() => el.removeEventListener(type, fn, o)); };
  const say = (text, kind = '') => deps.say?.(text, kind);
  const toolName = (id, label) => t(`xr.plan.tool.${id}`, {}, label);

  container.innerHTML = `
    <div class="mud-xrp__bar" role="toolbar" aria-label="${esc(t('xr.plan.tools', {}, 'Floor plan tools'))}">
      ${TOOLS.map(([id, label, key]) => button(`plan:${id}`, null, toolName(id, label), { extra: `aria-pressed="${id === 'wall'}" title="${esc(toolName(id, label))} (${key})"` })).join('')}
      <span class="mud-xr__spacer"></span>
      ${button('plan:fit', null, t('xr.plan.fit', {}, 'Fit'))}
      ${button('plan:drawing', 'upload', t('xr.plan.drawing', {}, 'Open drawing'))}
      ${button('plan:photo', 'upload', t('xr.plan.photo', {}, 'Room from 360° photo'))}
      <span data-ar-start hidden>${button('plan:measure', null, t('xr.plan.measure', {}, 'Measure with AR'))}</span>
    </div>
    <div class="mud-xrp__work">
      <svg class="mud-xrp__canvas" direction="ltr" role="application" tabindex="0" aria-label="${esc(t('xr.plan.label', {}, 'Floor plan. Choose a tool, then click to draw.'))}"></svg>
      <div class="mud-xrp__props" data-props></div>
    </div>
    <p class="mud-xrp__hint" data-hint></p>
    <input type="file" data-drawing accept="image/*,application/pdf,.pdf,.dxf,.dwg,.json" hidden>
    <input type="file" data-photo accept="image/*" hidden>
    <div class="mud-xrp__ar" data-ar hidden>
      <p data-ar-text aria-live="polite"></p>
      <div class="mud-xrp__row">${button('plan:arUndo', null, t('xr.plan.undoPoint', {}, 'Remove point'))}${button('plan:arDone', null, t('xr.plan.place', {}, 'Make the room'))}${button('plan:arCancel', null, t('xr.plan.cadCancel', {}, 'Cancel'))}</div>
    </div>
    <div class="mud-xrp__ar" data-ar-place hidden>
      <p data-ar-place-text aria-live="polite"></p>
      <div class="mud-xrp__row">${button('plan:arTurn', null, t('xr.plan.ar.turn', {}, 'Turn'))}${button('plan:arLeave', null, t('xr.plan.ar.leave', {}, 'Done'))}</div>
    </div>`;
  const svg = container.querySelector('.mud-xrp__canvas'); // the buttons have svg icons too
  const props = container.querySelector('[data-props]');
  const hint = container.querySelector('[data-hint]');
  const fileInput = container.querySelector('[data-drawing]');
  const photoInput = container.querySelector('[data-photo]');
  const arOverlay = container.querySelector('[data-ar]');
  const xr = deps.xr ?? globalThis.navigator?.xr;
  let measuring = null; // the AR session's controls while it runs
  const placeOverlay = container.querySelector('[data-ar-place]');
  let showing = null; // the same, while a piece of furniture is shown in the room
  let arPossible = false;
  let wallPhotos = false; // keep pictures of the walls from the 360° photo
  let pictures = []; // those of the room being made: [{ wall, src, height }]

  let building = model.emptyBuilding();
  let levelId = building.levels[0].id;
  let tool = 'wall';
  let selected = null; // { type: 'wall' | 'opening' | 'room', id?, at? }
  let chain = null; // the corner the next wall starts from
  let cursor = null;
  let drag = null;
  let scalePoints = [];
  let thickness = model.WALL_THICKNESS;
  let choice = CATALOG[0].id; // the piece the furniture tool places
  let turn = 0; // its rotation when no wall turns it
  let cad = null; // an opened CAD drawing waiting to be imported: { name, parsed, unit, layers, plan, found }
  let photo = null; // a 360° photo being traced: { url, corners: [[u, v]], ceiling, marking: null | 'door' | 'window', openings: [{ type, a, b }], first }
  let placing = null; // a room waiting to be put on the plan: { outline, ceiling, openings }
  let cameraHeight = CAMERA_HEIGHT;
  let square = true;
  let pdf = null; // { file, pages, page } of the last opened PDF
  let view = { x: -2, y: -2, perPixel: 0.02 }; // the plan point at the top left and metres per pixel
  let fitted = false;

  const level = () => model.levelOf(building, levelId);
  const size = () => ({ width: svg.clientWidth || 600, height: svg.clientHeight || 400 });
  const furniture = () => level().furniture ?? [];
  const chosen = () => (selected?.type === 'furniture' ? furniture().find((f) => f.id === selected.id) : null);
  const pieceName = (id) => t(`xr.furniture.${id}`, {}, catalogItem(id).label);

  /** Where a piece goes when its middle is put at `p`: against a nearby wall unless `free`. */
  const settle = (placed, p, free) => (free ? { position: p.map(r), rotation: placed.rotation ?? turn }
    : snapToWall({ ...placed, position: p, rotation: placed.rotation ?? turn }, level().walls));
  const ghost = (e) => ({ ...fresh(choice), ...settle(fresh(choice), planPoint(e), e.shiftKey) });
  const drawPiece = (placed, cls = '') => `<g class="mud-xrp__piece ${cls}" transform="translate(${r(placed.position[0])} ${r(placed.position[1])}) rotate(${r(placed.rotation)})" >${symbol(placed)}<rect class="mud-xrp__outline" x="${r(-placed.width / 2)}" y="${r(-placed.depth / 2)}" width="${r(placed.width)}" height="${r(placed.depth)}"/></g>`;

  function change(next, options) {
    if (next === building) return;
    deps.onChange(next, options ?? {});
  }

  // ───────── drawing ─────────

  function grid(px) {
    const { width, height } = size();
    const step = view.perPixel > 0.05 ? 5 : 1;
    const x1 = view.x + width * px;
    const y1 = view.y + height * px;
    let lines = '';
    for (let x = Math.ceil(view.x / step) * step; x <= x1; x += step) lines += `M${r(x)} ${r(view.y)}V${r(y1)}`;
    for (let y = Math.ceil(view.y / step) * step; y <= y1; y += step) lines += `M${r(view.x)} ${r(y)}H${r(x1)}`;
    return `<path class="mud-xrp__grid" d="${lines}" stroke-width="${px}"/>`;
  }

  const text = (p, content, px, cls = '') => `<text class="mud-xrp__text ${cls}" x="${r(p[0])}" y="${r(p[1])}" font-size="${r(12 * px)}" stroke-width="${r(3 * px)}" text-anchor="middle" dominant-baseline="middle">${esc(content)}</text>`;
  const metres = (v) => t('xr.plan.metres', { value: v.toFixed(2) }, '{value} m');
  const squareMetres = (v) => t('xr.plan.sqm', { value: v.toFixed(1) }, '{value} m²');

  function draw() {
    const px = view.perPixel;
    const { width, height } = size();
    svg.setAttribute('viewBox', `${r(view.x)} ${r(view.y)} ${r(width * px)} ${r(height * px)}`);
    if (cad) { svg.innerHTML = grid(px) + cadPreview(px); return; }
    if (photo) { svg.innerHTML = photoView(px); return; }
    const current = level();
    const parts = [];

    const u = current.underlay;
    if (u?.visible) parts.push(`<image href="${esc(deps.resolve(u.src))}" x="${u.position[0]}" y="${u.position[1]}" width="${u.width}" height="${r(u.width * u.aspect)}" opacity="${u.opacity}" preserveAspectRatio="none"/>`);
    parts.push(grid(px));

    // The floor below, faintly, to draw this one over it.
    const index = building.levels.indexOf(current);
    if (index > 0) parts.push(`<path class="mud-xrp__below" stroke-width="${r(px * 1.5)}" d="${building.levels[index - 1].walls.map((w) => `M${w.a.join(' ')}L${w.b.join(' ')}`).join('')}"/>`);

    const rooms = model.roomsOf(current);
    const colors = new Map(building.apartments.map((a) => [a.id, a.color]));
    rooms.forEach((room, i) => {
      const path = [room.points, ...room.holes].map((ring) => `M${ring.map((p) => p.join(' ')).join('L')}Z`).join('');
      const picked = selected?.type === 'room' && inFace(selected.at, room);
      parts.push(`<path class="mud-xrp__room${picked ? ' is-selected' : ''}" data-room="${i}" fill-rule="evenodd" d="${path}" ${room.apartment ? `style="fill:${colors.get(room.apartment)}"` : ''}/>`);
    });

    const joints = wallJoints(current.walls);
    for (const wall of current.walls) {
      const picked = selected?.type === 'wall' && selected.id === wall.id;
      for (const piece of wallPieces(wall, joints.get(wall.id), current.openings, current.height)) {
        if (piece.y0 === 0 && piece.y1 > 0.5) parts.push(`<polygon class="mud-xrp__wall${picked ? ' is-selected' : ''}" points="${pointsAttr(piece.polygon)}"/>`);
      }
      const length = distance(wall.a, wall.b);
      const d = [(wall.b[0] - wall.a[0]) / length, (wall.b[1] - wall.a[1]) / length];
      const n = [-d[1], d[0]];
      const at = (s, side = 0) => [wall.a[0] + d[0] * s + n[0] * side, wall.a[1] + d[1] * s + n[1] * side];
      for (const o of placedOpenings(wall, current.openings, current.height)) {
        const half = wall.thickness / 2;
        const cls = `mud-xrp__opening is-${o.type}${selected?.type === 'opening' && selected.id === o.id ? ' is-selected' : ''}`;
        parts.push(`<polygon class="${cls}" stroke-width="${r(px * 1.5)}" points="${pointsAttr([at(o.from, half), at(o.to, half), at(o.to, -half), at(o.from, -half)])}"/>`);
        // A door shows its swing, a window its pane.
        if (o.type === 'door') {
          const w = o.to - o.from;
          parts.push(`<path class="mud-xrp__swing" stroke-width="${r(px)}" d="M${at(o.from, half).map(r).join(' ')}L${at(o.from, half + w).map(r).join(' ')}A${r(w)} ${r(w)} 0 0 0 ${at(o.to, half).map(r).join(' ')}"/>`);
        } else parts.push(`<path class="mud-xrp__swing" stroke-width="${r(px)}" d="M${at(o.from).map(r).join(' ')}L${at(o.to).map(r).join(' ')}"/>`);
      }
      if (picked || length / px > 60) parts.push(text(at(length / 2, -wall.thickness / 2 - 9 * px), metres(length), px * 0.85, 'is-dim'));
    }
    // Low pieces first, so that what stands on a rug is drawn over it.
    for (const placed of [...(current.furniture ?? [])].sort((a, b) => a.height - b.height)) parts.push(drawPiece(placed, selected?.type === 'furniture' && selected.id === placed.id ? 'is-selected' : ''));
    if (tool === 'furniture' && cursor?.item && !drag) parts.push(drawPiece(cursor, 'is-ghost'));
    if (tool === 'select') {
      for (const wall of current.walls) for (const end of [wall.a, wall.b]) parts.push(`<circle class="mud-xrp__corner" cx="${end[0]}" cy="${end[1]}" r="${r(px * 4)}" stroke-width="${r(px)}"/>`);
    }
    for (const room of rooms) {
      const small = Math.sqrt(room.area) / px < 60;
      if (room.name && !small) parts.push(text([room.label[0], room.label[1] - 8 * px], room.name, px));
      parts.push(text([room.label[0], room.label[1] + (room.name && !small ? 8 * px : 0)], squareMetres(room.netArea), px * 0.9, 'is-dim'));
    }

    if (tool === 'wall' && cursor) {
      if (chain) parts.push(`<path class="mud-xrp__ghost" stroke-width="${thickness}" d="M${chain.join(' ')}L${cursor.point.join(' ')}"/>`, text([(chain[0] + cursor.point[0]) / 2, (chain[1] + cursor.point[1]) / 2 - 14 * px], metres(distance(chain, cursor.point)), px));
      parts.push(`<circle class="mud-xrp__snap is-${cursor.kind}" cx="${r(cursor.point[0])}" cy="${r(cursor.point[1])}" r="${r(px * 5)}" stroke-width="${r(px * 2)}"/>`);
    }
    if (tool === 'scale' && scalePoints.length) {
      const end = scalePoints[1] ?? cursor?.point ?? scalePoints[0];
      parts.push(`<path class="mud-xrp__measure" stroke-width="${r(px * 2)}" d="M${scalePoints[0].join(' ')}L${end.join(' ')}"/>`);
      for (const p of [scalePoints[0], end]) parts.push(`<circle class="mud-xrp__snap" cx="${p[0]}" cy="${p[1]}" r="${r(px * 4)}" stroke-width="${r(px * 2)}"/>`);
    }
    if (placing) parts.push(`<path class="mud-xrp__ghost" stroke-width="${thickness}" d="M${placing.outline.map((q) => q.join(' ')).join('L')}Z"/>`);
    svg.innerHTML = parts.join('');
    svg.dataset.tool = tool;
  }

  // ───────── properties ─────────

  const field = (label, key, value, attrs = '') => `<label class="mud-xrp__field"><span>${esc(label)}</span><input class="mud-xr__input" data-plan="${key}" value="${esc(value)}" ${attrs}></label>`;
  const number = (label, key, value, step = 0.05) => field(label, key, r(value), `type="number" step="${step}" min="0"`);

  function pieceProps(placed) {
    return `<h3>${esc(pieceName(placed.item))}</h3>
      ${number(t('xr.plan.width', {}, 'Width (m)'), 'furniture.width', placed.width)}
      ${number(t('xr.plan.depth', {}, 'Depth (m)'), 'furniture.depth', placed.depth)}
      ${number(t('xr.plan.height', {}, 'Height (m)'), 'furniture.height', placed.height)}
      ${number(t('xr.plan.rotation', {}, 'Rotation (°)'), 'furniture.rotation', placed.rotation, 15)}
      ${field(t('xr.field.color', {}, 'Colour'), 'furniture.color', placed.color ?? catalogItem(placed.item).color, 'type="color"')}
      <div class="mud-xrp__row">${button('plan:turn', null, t('xr.plan.turn', {}, 'Turn 90°'))}${button('plan:duplicate', null, t('xr.duplicate', {}, 'Duplicate'))}${button('plan:delete', 'trash', t('xr.plan.delete', {}, 'Delete'), { iconOnly: true })}</div>${arButton()}`;
  }

  // ───────── CAD drawings ─────────

  const ROLES = () => [['wall', t('xr.plan.role.wall', {}, 'Walls')], ['door', t('xr.plan.role.door', {}, 'Doors')], ['window', t('xr.plan.role.window', {}, 'Windows')],
    ['other', t('xr.plan.role.other', {}, 'Drawing only')], ['hide', t('xr.plan.role.hide', {}, 'Hide')]];

  /** The drawing in metres and the walls found in it, after the unit or a layer's use changed. */
  function readCad() {
    const hidden = new Set(cad.layers.filter((l) => l.role === 'hide').map((l) => l.name));
    cad.plan = toPlan(cad.parsed.shapes.filter((s) => !hidden.has(s.layer)), cad.scale ? metresPerPoint(cad.scale) : cad.unit);
    try {
      cad.found = wallsFrom(cad.plan.shapes, cad.layers);
      say('');
    } catch (error) {
      if (error.code !== 'too-big') throw error;
      cad.found = { walls: [], openings: [] };
      say(t('xr.plan.cadTooBig', {}, 'Too many lines to find walls in. Keep only the wall layer as Walls.'), 'error');
    }
  }

  function cadPreview(px) {
    const roles = new Map(cad.layers.map((l) => [l.name, l.role]));
    const paths = {};
    for (const s of cad.plan.shapes) {
      const role = roles.get(s.layer);
      paths[role] = `${paths[role] ?? ''}M${s.points.map((p) => p.join(' ')).join('L')}`;
    }
    const lines = Object.entries(paths).map(([role, d]) => `<path class="mud-xrp__cad is-${role}" stroke-width="${r(px)}" d="${d}"/>`).join('');
    const walls = cad.found.walls.map((w) => `<path class="mud-xrp__found" stroke-width="${w.thickness}" d="M${w.a.join(' ')}L${w.b.join(' ')}"/>`).join('');
    const openings = cad.found.openings.map((o) => {
      const { a, b } = cad.found.walls[o.wall];
      const length = distance(a, b);
      const at = (s) => [r(a[0] + ((b[0] - a[0]) / length) * s), r(a[1] + ((b[1] - a[1]) / length) * s)].join(' ');
      return `<path class="mud-xrp__found is-${o.type}" stroke-width="${cad.found.walls[o.wall].thickness}" d="M${at(o.offset - o.width / 2)}L${at(o.offset + o.width / 2)}"/>`;
    }).join('');
    return walls + openings + lines;
  }

  function cadProps() {
    const found = cad.found;
    const count = (type) => found.openings.filter((o) => o.type === type).length;
    const roles = ROLES();
    return `<h3>${esc(t('xr.plan.cad', {}, 'CAD drawing'))}</h3>
      ${cad.scale
        ? number(t('xr.plan.pdfScale', {}, 'Drawing scale 1:'), 'cad.scale', cad.scale, 10)
        : `<label class="mud-xrp__field"><span>${esc(t('xr.plan.unit', {}, 'Drawing unit'))}</span><select class="mud-xr__select" data-plan="cad.unit">${Object.keys(UNIT_SIZES).map((u) => `<option ${u === cad.unit ? 'selected' : ''}>${u}</option>`).join('')}</select></label>`}
      <p class="mud-xrp__note">${esc(t('xr.plan.cadSize', { width: cad.plan.width.toFixed(1), depth: cad.plan.depth.toFixed(1) }, 'Size: {width} × {depth} m'))}<br>${esc(t('xr.plan.cadFound', { walls: found.walls.length, doors: count('door'), windows: count('window') }, 'Walls: {walls} · doors: {doors} · windows: {windows}'))}</p>
      <div class="mud-xrp__row">${button('plan:cadImport', null, t('xr.plan.cadImport', {}, 'Import'))}${button('plan:cadCancel', null, t('xr.plan.cadCancel', {}, 'Cancel'))}</div>
      <h3>${esc(t('xr.plan.layers', {}, 'Layers'))}</h3>
      ${cad.layers.map((l, i) => `<label class="mud-xrp__field"><span dir="auto">${esc(l.name)} (${l.count})</span><select class="mud-xr__select" data-plan="cad.layer.${i}">${roles.map(([id, label]) => `<option value="${id}" ${id === l.role ? 'selected' : ''}>${esc(label)}</option>`).join('')}</select></label>`).join('')}`;
  }

  async function openCad(file) {
    say(t('xr.reading', {}, 'Reading files…'));
    try {
      const parsed = parseDxf(decodeDxf(await file.arrayBuffer()));
      if (!parsed.shapes.length) throw Object.assign(new Error('empty'), { code: 'empty' });
      cad = { name: file.name, parsed, unit: unitOf(parsed), layers: layersOf(parsed.shapes) };
      selected = null;
      chain = null;
      readCad();
      fit();
      paint();
    } catch (error) {
      cad = null;
      console.warn('[MudTail XR]', error);
      say(error.code === 'dwg' || error.code === 'binary'
        ? t('xr.plan.cadFormat', { name: file.name }, '{name}: save the drawing as an ASCII DXF file and open that.')
        : t('xr.plan.cadBad', { name: file.name }, '{name} has no drawing that could be read.'), 'error');
    }
  }

  /** The walls drawn on the opened PDF's page, previewed like a CAD drawing. */
  async function pdfWalls() {
    const { file, page } = pdf;
    say(t('xr.reading', {}, 'Reading files…'));
    try {
      const parsed = await parsePdf(new Uint8Array(await file.arrayBuffer()), await loadPdfjs(), page);
      if (!parsed.shapes.length) { say(t('xr.plan.pdfNoLines', {}, 'This page has no drawn lines (it may be a scan). Trace the walls over it.'), 'error'); return; }
      cad = { name: file.name, parsed, scale: parsed.scale, layers: pdfLayers(parsed.shapes) };
      selected = null;
      chain = null;
      readCad();
      say(t('xr.plan.pdfCheck', {}, 'Check the drawing scale and which lines are walls, then import.'));
      fit();
      paint();
    } catch (error) {
      cad = null;
      console.warn('[MudTail XR]', error);
      say(t('xr.plan.cadBad', { name: file.name }, '{name} has no drawing that could be read.'), 'error');
    }
  }

  function closeCad() {
    cad = null;
    say('');
    fit();
    paint();
  }

  function importCad() {
    const { found, name, plan } = cad;
    const image = drawingImage(plan);
    let next = model.importWalls(building, levelId, found);
    next = model.updateLevel(next, levelId, { underlay: { src: 'asset:?', position: [0, 0], width: r(plan.width), aspect: image.aspect, opacity: 0.5, visible: true } });
    cad = null;
    pdf = null;
    change(next, { asset: { src: image.src, name } });
    fit();
    setTool('select');
    say(found.walls.length
      ? t('xr.plan.cadDone', {}, 'Imported. Check the walls against the drawing; gaps without a door or window are left open.')
      : t('xr.plan.cadNoWalls', {}, 'The drawing is in place. Trace the walls over it.'));
  }

  // ───────── a room from a 360° photo ─────────

  // The photo is shown flat, one unit a degree: 360 across, 180 down.
  const floorOf = () => photo.corners.map((c) => floorPoint(c, cameraHeight));

  /** The doors and windows marked so far that sit on one wall of the outline as it is now. */
  const openingsOf = (floor) => photo.openings.map((o) => openingFrom(o.type, o.a, o.b, floor, cameraHeight)).filter(Boolean);

  function photoView(px) {
    const floor = floorOf();
    const at = ([u, v]) => [r(u * 360), r(v * 180)];
    /** A straight line of the room as it bends across the photo. */
    const line = (a, b, ya, yb) => {
      let d = '';
      let last = null;
      for (let i = 0; i <= 32; i++) {
        const k = i / 32;
        const [u, v] = project([a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k], ya + (yb - ya) * k, cameraHeight);
        d += `${last === null || Math.abs(u - last) > 0.5 ? 'M' : 'L'}${at([u, v]).join(' ')}`;
        last = u;
      }
      return d;
    };
    let d = '';
    floor.forEach((a, i) => {
      if (i < floor.length - 1) d += line(a, floor[i + 1], 0, 0);
      else if (floor.length > 2) d += line(a, floor[0], 0, 0);
      if (photo.ceiling) d += line(a, a, 0, photo.ceiling) + (floor.length > 2 ? line(a, floor[(i + 1) % floor.length], photo.ceiling, photo.ceiling) : '');
    });
    let holes = '';
    for (const o of openingsOf(floor)) {
      const [a, b] = [floor[o.wall], floor[(o.wall + 1) % floor.length]];
      const half = o.width / 2 / Math.hypot(b[0] - a[0], b[1] - a[1]);
      const [p, q] = [o.along - half, o.along + half].map((k) => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k]);
      holes += line(p, q, o.sill, o.sill) + line(q, q, o.sill, o.sill + o.height) + line(q, p, o.sill + o.height, o.sill + o.height) + line(p, p, o.sill + o.height, o.sill);
    }
    const first = photo.first ? `<circle class="mud-xrp__snap is-end" cx="${at(photo.first)[0]}" cy="${at(photo.first)[1]}" r="${r(px * 4)}" stroke-width="${r(px * 2)}"/>` : '';
    return `<image href="${esc(photo.url)}" x="0" y="0" width="360" height="180" preserveAspectRatio="none"/>
      <path class="mud-xrp__horizon" stroke-width="${r(px)}" d="M0 90H360"/>
      <path class="mud-xrp__trace" stroke-width="${r(px * 2)}" d="${d}"/>
      <path class="mud-xrp__hole" stroke-width="${r(px * 2)}" d="${holes}"/>${first}
      ${photo.corners.map((c, i) => { const [x, y] = at(c); return `<circle class="mud-xrp__snap" cx="${x}" cy="${y}" r="${r(px * 5)}" stroke-width="${r(px * 2)}"/>${text([x, y + 14 * px], String(i + 1), px)}`; }).join('')}`;
  }

  function photoProps() {
    const floor = floorOf();
    let size = '';
    if (floor.length > 2) {
      const flat = straighten(floor, square);
      const extent = (axis) => Math.max(...flat.map((q) => q[axis])) - Math.min(...flat.map((q) => q[axis]));
      size = `${extent(0).toFixed(2)} × ${metres(extent(1))} · ${squareMetres(Math.abs(polygonArea(flat)))}`;
    }
    return `<h3>${esc(t('xr.plan.photoTitle', {}, '360° photo'))}</h3>
      ${number(t('xr.plan.cameraHeight', {}, 'Camera height (m)'), 'photo.height', cameraHeight)}
      <label class="mud-xrp__check"><input type="checkbox" data-plan="photo.square" ${square ? 'checked' : ''}> ${esc(t('xr.plan.square', {}, 'Square corners'))}</label>
      <p class="mud-xrp__note">${esc(t('xr.plan.corners', { count: floor.length }, 'Floor corners: {count}'))}<br>${esc(size)}<br>${esc(photo.ceiling ? t('xr.plan.ceilingIs', { value: photo.ceiling.toFixed(2) }, 'Ceiling: {value} m') : t('xr.plan.ceilingAsk', {}, 'Ceiling: click above a corner (optional)'))}</p>
      <label class="mud-xrp__check"><input type="checkbox" data-plan="photo.walls" ${wallPhotos ? 'checked' : ''}> ${esc(t('xr.plan.wallPhotos', {}, 'Keep the photo on the walls'))}</label>
      <p class="mud-xrp__note">${esc(t('xr.plan.marked', { count: openingsOf(floor).length }, 'Doors and windows: {count}'))}</p>
      <div class="mud-xrp__row">${['door', 'window'].map((kind) => button(`plan:photo:${kind}`, null, kind === 'door' ? toolName('door', 'Door') : toolName('window', 'Window'), { extra: `aria-pressed="${photo.marking === kind}" ${floor.length > 2 ? '' : 'disabled'}` })).join('')}</div>
      <div class="mud-xrp__row">${button('plan:photoPlace', null, t('xr.plan.place', {}, 'Make the room'), { extra: floor.length > 2 ? '' : 'disabled' })}${button('plan:photoBack', null, t('xr.plan.undoPoint', {}, 'Remove point'), { extra: floor.length || photo.first ? '' : 'disabled' })}${button('plan:photoCancel', null, t('xr.plan.cadCancel', {}, 'Cancel'))}</div>`;
  }

  const placingProps = () => `<h3>${esc(t('xr.plan.placeTitle', {}, 'Place the room'))}</h3>
    <div class="mud-xrp__row">${button('plan:turnRoom', null, t('xr.plan.turn', {}, 'Turn 90°'))}${button('plan:photoCancel', null, t('xr.plan.cadCancel', {}, 'Cancel'))}</div>`;

  function endPhoto() {
    if (photo) URL.revokeObjectURL(photo.url);
    photo = null;
    placing = null;
  }

  function closePhoto() {
    endPhoto();
    say('');
    fit();
    paint();
  }

  async function openPhoto(file) {
    say(t('xr.reading', {}, 'Reading files…'));
    const url = URL.createObjectURL(file);
    try {
      const image = new Image();
      image.src = url;
      await image.decode();
      if (Math.abs(image.naturalWidth / image.naturalHeight - 2) > 0.15) throw new Error('not-360');
      endPhoto();
      cad = null;
      selected = null;
      chain = null;
      photo = { url, image, corners: [], ceiling: null, marking: null, openings: [], first: null };
      say('');
      fit();
      paint();
    } catch (error) {
      URL.revokeObjectURL(url);
      console.warn('[MudTail XR]', error);
      say(t('xr.plan.not360', { name: file.name }, '{name} is not a 360° photo (twice as wide as it is high).'), 'error');
    }
  }

  function photoClick(p) {
    const at = [p[0] / 360, p[1] / 180];
    if (at.some((v) => v < 0 || v > 1)) return;
    if (photo.marking) { markOpening(at); return; }
    if (floorPoint(at, cameraHeight)) { photo.corners.push(at); say(''); }
    else {
      const ceiling = ceilingHeight(at, floorOf(), cameraHeight);
      if (ceiling) { photo.ceiling = ceiling; say(''); }
      else say(t('xr.plan.belowHorizon', {}, 'Click where a wall meets the floor, below the middle line.'), 'error');
    }
    paint();
  }

  /** Two clicks, on opposite corners of a door or window. */
  function markOpening(at) {
    const floor = floorOf();
    say('');
    if (!photo.first) {
      if (wallPoint(at, floor, cameraHeight)) photo.first = at;
    } else {
      if (openingFrom(photo.marking, photo.first, at, floor, cameraHeight)) photo.openings.push({ type: photo.marking, a: photo.first, b: at });
      else say(t('xr.plan.sameWall', {}, 'Click two opposite corners of one door or window, on the same wall.'), 'error');
      photo.first = null;
    }
    paint();
  }

  function photoBack() {
    if (photo.first) photo.first = null;
    else if (photo.marking && photo.openings.length) photo.openings.pop();
    else {
      photo.corners.pop();
      if (photo.corners.length < 3) photo.marking = null;
    }
    paint();
  }

  const settled = (outline, p, free) => { const moved = moveTo(outline, p); return free ? moved : snapOutline(moved, level().walls); };

  /** Adds the walls of a room, leaving out what is already there; an empty floor also takes its ceiling height. */
  /** The walls of the traced room seen straight on, as JPEG data URLs. */
  function cutWalls(floor, tall) {
    const source = document.createElement('canvas');
    source.width = Math.min(4096, photo.image.naturalWidth);
    source.height = Math.round(source.width / 2);
    const paintOn = source.getContext('2d', { willReadFrequently: true });
    paintOn.drawImage(photo.image, 0, 0, source.width, source.height);
    const pixels = paintOn.getImageData(0, 0, source.width, source.height);
    return faces(floor).map(([a, b], wall) => {
      const cut = unwrapWall(pixels, a, b, tall, cameraHeight);
      const canvas = document.createElement('canvas');
      canvas.width = cut.width;
      canvas.height = cut.height;
      canvas.getContext('2d').putImageData(new ImageData(cut.data, cut.width, cut.height), 0, 0);
      return { wall, height: tall, src: canvas.toDataURL('image/jpeg', 0.82) };
    });
  }

  function addRoom(outline, ceiling, openings = []) {
    const current = level();
    let next = model.importWalls(building, levelId, { walls: missingSides(outline, current.walls).map((side) => ({ ...side, thickness })), openings: [] });
    if (ceiling && !current.walls.length) next = model.updateLevel(next, levelId, { height: ceiling });
    next = model.addOpenings(next, levelId, openingPoints(openings, outline));
    const lines = pictureLines(outline, thickness);
    next = model.addPhotos(next, levelId, pictures.map((p, n) => ({ ...lines[p.wall], height: p.height, src: `asset:?${n}` })));
    const assets = pictures.map((p, n) => ({ name: `wall-${n + 1}.jpg`, src: p.src }));
    endPhoto();
    pictures = [];
    change(next, { assets });
    setTool('select');
    say(openings.length ? t('xr.plan.roomMarked', {}, 'Room added with its doors and windows. Drag corners to correct it.')
      : t('xr.plan.roomDone', {}, 'Room added. Add its doors and windows, and drag corners to correct it.'));
  }

  /** A room measured on the floor (its inside corners): added at once on an empty floor, else put on the plan. */
  function roomFrom(corners, ceiling, marked = []) {
    const inside = straighten(corners, square);
    const outline = wallLine(inside, thickness);
    const openings = onWallLine(marked, inside, outline);
    if (!level().walls.length) { addRoom(outline, ceiling, openings); fit(); draw(); return; }
    endPhoto();
    const box = model.buildingBounds(building);
    placing = { outline: moveTo(outline, [box.max[0] + 3, middle([box.min, box.max])[1]]), ceiling, openings };
    say('');
    fit();
    paint();
  }

  function makeRoom() {
    const floor = floorOf();
    pictures = wallPhotos ? cutWalls(floor, photo.ceiling ?? level().height) : [];
    roomFrom(floor, photo.ceiling, openingsOf(floor));
  }

  // ───────── a RoomPlan scan ─────────

  async function openRoomPlan(file) {
    say(t('xr.reading', {}, 'Reading files…'));
    let found = null;
    try { found = parseRoomPlan(JSON.parse(await file.text()), thickness); } catch (error) { console.warn('[MudTail XR]', error); }
    if (!found) { say(t('xr.plan.notRoomPlan', { name: file.name }, '{name} is not a RoomPlan scan.'), 'error'); return; }
    let next = building;
    let id = levelId;
    // A scan has its own measurements, so it gets a floor of its own unless this one is empty.
    if (level().walls.length || furniture().length) ({ building: next, id } = model.addLevel(next, `${t('xr.plan.floor', {}, 'Floor')} ${next.levels.length + 1}`));
    next = model.importWalls(next, id, { walls: found.walls.map((w) => ({ ...w, thickness })), openings: [] });
    next = model.updateLevel(next, id, { height: found.height });
    next = model.addOpenings(next, id, found.openings, thickness / 2 + 0.1);
    for (const item of found.furniture) ({ building: next } = model.addFurniture(next, id, item));
    endPhoto();
    cad = null;
    selected = null;
    chain = null;
    levelId = id;
    deps.onLevel?.(id);
    fitted = false;
    change(next);
    setTool('select');
    fit();
    paint();
    say(t('xr.plan.scanDone', { walls: found.walls.length, pieces: found.furniture.length }, 'Scan added: {walls} walls, {pieces} pieces of furniture. Check them against the room.'));
  }

  // ───────── furniture in the room, with AR ─────────

  async function showInRoom() {
    if (showing || measuring) return;
    const picked = chosen() ?? fresh(choice);
    const text = placeOverlay.querySelector('[data-ar-place-text]');
    const state = ({ aiming, placed }) => {
      text.textContent = placed ? t('xr.plan.ar.moveIt', {}, 'Tap the floor to move it.')
        : aiming ? t('xr.plan.ar.putIt', {}, 'Tap to put it here.') : t('xr.plan.ar.look', {}, 'Move the phone slowly over the floor.');
    };
    placeOverlay.hidden = false;
    state({ aiming: false, placed: false });
    let session = null;
    try {
      session = await requestArSession(placeOverlay, xr); // first: it has to come straight from the click
      const { startPlace } = await (deps.loadPlace ? deps.loadPlace() : import('../engine/ar-place.js'));
      showing = await startPlace({ session, piece: picked, onState: state, onEnd: () => { showing = null; placeOverlay.hidden = true; } });
    } catch (error) {
      console.warn('[MudTail XR]', error);
      session?.end().catch(() => {});
      placeOverlay.hidden = true;
      say(t('xr.plan.ar.failed', {}, 'AR could not start on this device.'), 'error');
    }
  }

  // ───────── measuring with AR ─────────

  function arText({ count, corners, ceiling, aiming, note }) {
    const lines = [count < 3 ? (aiming ? t('xr.plan.ar.tap', {}, 'Point at a floor corner and tap.') : t('xr.plan.ar.look', {}, 'Move the phone slowly over the floor.'))
      : t('xr.plan.ar.more', {}, 'Tap the next corner. To measure the ceiling, aim at a top corner and tap.')];
    if (note === 'raised') lines.push(t('xr.plan.ar.raised', {}, 'That point is not on the floor.'));
    if (note === 'ceiling') lines.push(t('xr.plan.ar.ceiling', {}, 'Aim at the corner where two walls meet the ceiling.'));
    let size = t('xr.plan.corners', { count }, 'Floor corners: {count}');
    if (count > 2) {
      const flat = straighten(corners, square);
      size += ` · ${squareMetres(Math.abs(polygonArea(flat)))}`;
    }
    if (ceiling) size += ` · ${t('xr.plan.ceilingIs', { value: ceiling.toFixed(2) }, 'Ceiling: {value} m')}`;
    arOverlay.querySelector('[data-ar-text]').textContent = [...lines, size].join('\n');
    arOverlay.querySelector('[data-act="plan:arDone"]').disabled = count < 3;
    arOverlay.querySelector('[data-act="plan:arUndo"]').disabled = !count;
  }

  async function measure() {
    if (measuring) return;
    arOverlay.hidden = false;
    arText({ count: 0, corners: [], ceiling: null, aiming: false, note: '' });
    let session = null;
    try {
      session = await requestArSession(arOverlay, xr); // first: it has to come straight from the click
      const { startMeasure } = await (deps.loadMeasure ? deps.loadMeasure() : import('../engine/ar-measure.js'));
      endPhoto();
      cad = null;
      selected = null;
      chain = null;
      say('');
      paint();
      measuring = await startMeasure({
        session,
        onState: arText,
        onEnd: (result) => {
          measuring = null;
          arOverlay.hidden = true;
          if (result) roomFrom(result.corners, result.ceiling);
        },
      });
    } catch (error) {
      console.warn('[MudTail XR]', error);
      session?.end().catch(() => {});
      arOverlay.hidden = true;
      say(t('xr.plan.ar.failed', {}, 'AR could not start on this device.'), 'error');
    }
  }

  function turnRoom() {
    placing.outline = quarterTurn(placing.outline);
    draw();
  }

  const arButton = () => (arPossible ? button('plan:showAr', null, t('xr.plan.showAr', {}, 'See it in my room')) : '');

  function catalogue() {
    return arButton() + CATEGORIES.map(([category, label]) => `<h3>${esc(t(`xr.furniture.category.${category}`, {}, label))}</h3><div class="mud-xrp__items">${CATALOG.filter((c) => c.category === category).map((c) => {
      const [width, depth] = c.size;
      return `<button type="button" class="mud-xrp__item" data-act="plan:item:${c.id}" data-plan="item.${c.id}" aria-pressed="${c.id === choice}"><svg viewBox="${r(-width / 2)} ${r(-depth / 2)} ${r(width)} ${r(depth)}" aria-hidden="true">${symbol(fresh(c.id))}</svg><span>${esc(pieceName(c.id))}</span></button>`;
    }).join('')}</div>`).join('');
  }

  function drawProps() {
    const current = level();
    const focusKey = props.contains(document.activeElement) ? document.activeElement.dataset.plan : null;
    const scroll = props.scrollTop;
    let html = '';
    const wall = selected?.type === 'wall' && current.walls.find((w) => w.id === selected.id);
    const opening = selected?.type === 'opening' && current.openings.find((o) => o.id === selected.id);
    const room = selected?.type === 'room' && model.roomsOf(current).find((x) => inFace(selected.at, x));
    const placed = chosen();
    if (cad) {
      html = cadProps();
    } else if (photo) {
      html = photoProps();
    } else if (placing) {
      html = placingProps();
    } else if (placed || tool === 'furniture') {
      html = `${placed ? pieceProps(placed) : ''}${tool === 'furniture' ? catalogue() : ''}`;
    } else if (wall) {
      html = `<h3>${esc(t('xr.plan.wall', {}, 'Wall'))}</h3>${number(t('xr.plan.length', {}, 'Length (m)'), 'wall.length', distance(wall.a, wall.b))}${number(t('xr.plan.thickness', {}, 'Thickness (m)'), 'wall.thickness', wall.thickness, 0.01)}${button('plan:delete', 'trash', t('xr.plan.delete', {}, 'Delete'))}`;
    } else if (opening) {
      html = `<h3>${esc(opening.type === 'door' ? toolName('door', 'Door') : toolName('window', 'Window'))}</h3>${number(t('xr.plan.width', {}, 'Width (m)'), 'opening.width', opening.width)}${number(t('xr.plan.height', {}, 'Height (m)'), 'opening.height', opening.height)}${opening.type === 'window' ? number(t('xr.plan.sill', {}, 'Sill height (m)'), 'opening.sill', opening.sill) : ''}${button('plan:delete', 'trash', t('xr.plan.delete', {}, 'Delete'))}`;
    } else if (room) {
      html = `<h3>${esc(t('xr.plan.room', {}, 'Room'))} · ${esc(squareMetres(room.netArea))}</h3>${field(t('xr.plan.name', {}, 'Name'), 'room.name', room.name, 'dir="auto" maxlength="100"')}
        <label class="mud-xrp__field"><span>${esc(t('xr.plan.apartment', {}, 'Apartment'))}</span><select class="mud-xr__select" data-plan="room.apartment">
          <option value="">${esc(t('xr.plan.none', {}, 'None'))}</option>${building.apartments.map((a) => `<option value="${esc(a.id)}" ${a.id === room.apartment ? 'selected' : ''}>${esc(a.name)}</option>`).join('')}
          <option value="+">+ ${esc(t('xr.plan.newApartment', {}, 'New apartment'))}</option></select></label>`;
    } else {
      const u = current.underlay;
      const totals = model.apartmentTotals(building);
      html = `<h3>${esc(t('xr.floor', {}, 'Floor'))}</h3>
        <select class="mud-xr__select" data-plan="level" aria-label="${esc(t('xr.floor', {}, 'Floor'))}">${building.levels.map((l) => `<option value="${esc(l.id)}" ${l.id === current.id ? 'selected' : ''}>${esc(l.name)}</option>`).join('')}</select>
        ${field(t('xr.plan.name', {}, 'Name'), 'level.name', current.name, 'dir="auto" maxlength="100"')}
        ${number(t('xr.plan.ceiling', {}, 'Wall height (m)'), 'level.height', current.height, 0.1)}
        <div class="mud-xrp__row">${button('plan:addLevel', null, t('xr.plan.addFloor', {}, 'Add floor'))}${button('plan:copyLevel', null, t('xr.plan.copyFloor', {}, 'Copy floor'))}${building.levels.length > 1 ? button('plan:removeLevel', 'trash', t('xr.plan.delete', {}, 'Delete'), { iconOnly: true }) : ''}</div>
        ${tool === 'wall' ? number(t('xr.plan.newThickness', {}, 'New wall thickness (m)'), 'thickness', thickness, 0.01) : ''}
        ${u ? `<h3>${esc(t('xr.plan.underlay', {}, 'Drawing'))}</h3>
          <label class="mud-xrp__check"><input type="checkbox" data-plan="underlay.visible" ${u.visible ? 'checked' : ''}> ${esc(t('xr.plan.show', {}, 'Show'))}</label>
          ${field(t('xr.plan.opacity', {}, 'Opacity'), 'underlay.opacity', u.opacity, 'type="range" min="0.05" max="1" step="0.05"')}
          ${number(t('xr.plan.drawingWidth', {}, 'Drawing width (m)'), 'underlay.width', u.width, 0.1)}
          ${pdf?.pages > 1 ? number(t('xr.plan.page', { pages: pdf.pages }, 'Page (of {pages})'), 'page', pdf.page, 1) : ''}
          ${pdf ? button('plan:pdfWalls', null, t('xr.plan.pdfWalls', {}, 'Find walls in this PDF')) : ''}
          ${button('plan:removeDrawing', 'trash', t('xr.plan.removeDrawing', {}, 'Remove drawing'))}` : ''}
        ${current.photos?.length ? button('plan:removePhotos', 'trash', t('xr.plan.removePhotos', {}, 'Remove wall photos')) : ''}
        ${building.apartments.length ? `<h3>${esc(t('xr.plan.apartments', {}, 'Apartments'))}</h3><ul class="mud-xrp__list">${building.apartments.map((a) => {
          const total = totals.get(a.id);
          return `<li><i style="background:${a.color}"></i><input class="mud-xr__input" dir="auto" data-plan="apartment.${esc(a.id)}" value="${esc(a.name)}" aria-label="${esc(t('xr.plan.name', {}, 'Name'))}"><small>${esc(t('xr.plan.roomCount', { count: total.rooms }, 'Rooms: {count}'))} · ${esc(squareMetres(total.area))}</small>${button(`plan:removeApartment:${a.id}`, 'trash', t('xr.plan.delete', {}, 'Delete'), { iconOnly: true })}</li>`;
        }).join('')}</ul>` : ''}`;
    }
    props.innerHTML = html;
    props.scrollTop = scroll;
    if (focusKey) props.querySelector(`[data-plan="${focusKey}"]`)?.focus({ preventScroll: true });
    hint.textContent = cad ? t('xr.plan.hint.cad', {}, 'Say which layers are walls, doors and windows, then import.')
      : photo?.marking ? t('xr.plan.hint.opening', {}, 'Click two opposite corners of each door or window. Press the button again to go back to the floor corners.')
      : photo ? t('xr.plan.hint.photo', {}, 'Go round the room: click each corner where the walls meet the floor. Drag to look around, scroll to zoom.')
      : placing ? t('xr.plan.hint.place', {}, 'Move the room and click to put it down. It lines up with the walls already there (Shift: place freely). R turns it.') : {
      select: t('xr.plan.hint.select', {}, 'Click a room, wall, door or window. Drag a corner to move it. Drag the background to pan, scroll to zoom.'),
      wall: t('xr.plan.hint.wall', {}, 'Click to place corners. Double-click or Esc ends the wall.'),
      door: t('xr.plan.hint.opening', {}, 'Click on a wall.'),
      window: t('xr.plan.hint.opening', {}, 'Click on a wall.'),
      furniture: t('xr.plan.hint.furniture', {}, 'Pick a piece, then click in a room. Its back turns to a nearby wall (Shift: place freely). R turns it.'),
      scale: t('xr.plan.hint.scale', {}, 'Click both ends of something whose length you know.'),
    }[tool];
  }

  const paint = () => { draw(); drawProps(); };

  function fit() {
    const box = model.buildingBounds(building);
    const u = level().underlay;
    const points = [];
    if (cad) points.push([0, 0], [cad.plan.width, cad.plan.depth]);
    else if (photo) points.push([0, 0], [360, 180]);
    else {
      if (placing) points.push(...placing.outline);
      if (box) points.push(box.min, box.max);
      if (u) points.push(u.position, [u.position[0] + u.width, u.position[1] + u.width * u.aspect]);
    }
    if (!points.length) points.push([-1, -1], [11, 8]);
    const xs = points.map((p) => p[0]);
    const zs = points.map((p) => p[1]);
    const { width, height } = size();
    const perPixel = Math.max((Math.max(...xs) - Math.min(...xs)) / width, (Math.max(...zs) - Math.min(...zs)) / height, 0.002) * 1.15;
    view = { perPixel, x: (Math.min(...xs) + Math.max(...xs) - width * perPixel) / 2, y: (Math.min(...zs) + Math.max(...zs) - height * perPixel) / 2 };
  }

  function setTool(next) {
    if (next === 'scale' && !level().underlay) { say(t('xr.plan.noDrawing', {}, 'Open a drawing first.'), 'error'); return; }
    tool = next;
    cad = null;
    endPhoto();
    chain = null;
    cursor = null;
    scalePoints = [];
    if (next !== 'select') selected = null;
    for (const [id] of TOOLS) container.querySelector(`[data-act="plan:${id}"]`).setAttribute('aria-pressed', String(id === next));
    say('');
    paint();
  }

  // ───────── pointer ─────────

  const planPoint = (e) => {
    const box = svg.getBoundingClientRect();
    return [view.x + (e.clientX - box.left) * view.perPixel, view.y + (e.clientY - box.top) * view.perPixel];
  };
  const snapped = (e, from = chain, walls = level().walls) => snapPoint(planPoint(e), walls, { from: e.shiftKey ? null : from, reach: view.perPixel * 10, angles: !e.shiftKey });

  function pick(p) {
    const current = level();
    const reach = view.perPixel * 8;
    for (const wall of current.walls) {
      const hit = projectOnSegment(p, wall.a, wall.b);
      if (hit.distance > Math.max(reach, wall.thickness / 2)) continue;
      const along = hit.t * distance(wall.a, wall.b);
      const opening = placedOpenings(wall, current.openings, current.height).find((o) => along >= o.from && along <= o.to);
      return opening ? { type: 'opening', id: opening.id, wall: wall.id } : { type: 'wall', id: wall.id };
    }
    return model.roomsOf(current).some((room) => inFace(p, room)) ? { type: 'room', at: p } : null;
  }

  on(svg, 'pointerdown', (e) => {
    svg.focus({ preventScroll: true });
    const p = planPoint(e);
    if (photo || placing) {
      if (e.button === 0) drag = { type: 'click', x: e.clientX, y: e.clientY };
      else drag = { type: 'pan', x: e.clientX, y: e.clientY };
    } else if (e.button === 1 || e.button === 2 || (cad && e.button === 0)) drag = { type: 'pan', x: e.clientX, y: e.clientY };
    else if (e.button !== 0) return;
    else if (tool === 'furniture' || tool === 'select') {
      const corner = tool === 'select' ? level().walls.flatMap((w) => [w.a, w.b]).find((c) => distance(c, p) <= view.perPixel * 9) : null;
      // While placing, a rug does not stop what goes on it.
      const placed = corner ? null : furnitureAt(furniture(), p, { flat: tool === 'select' });
      const hit = corner || placed || tool !== 'select' ? null : pick(p);
      if (placed) {
        selected = { type: 'furniture', id: placed.id };
        drag = { type: 'furniture', id: placed.id, grab: [p[0] - placed.position[0], p[1] - placed.position[1]], x: e.clientX, y: e.clientY };
        paint();
      } else if (tool === 'furniture') drag = { type: 'click', x: e.clientX, y: e.clientY };
      else if (corner) drag = { type: 'corner', from: [...corner], start: building, x: e.clientX, y: e.clientY };
      else if (hit?.type === 'opening') { selected = hit; drag = { type: 'opening', hit, x: e.clientX, y: e.clientY }; paint(); }
      else drag = { type: 'pan', x: e.clientX, y: e.clientY, hit };
    } else drag = { type: 'click', x: e.clientX, y: e.clientY };
    e.preventDefault();
    svg.setPointerCapture?.(e.pointerId);
  });

  on(svg, 'pointermove', (e) => {
    if (drag && Math.hypot(e.clientX - drag.x, e.clientY - drag.y) > 4) drag.moved = true;
    if (drag?.type === 'pan' || (drag?.type === 'click' && drag.moved)) {
      if (!drag.moved) return;
      view.x -= (e.clientX - (drag.lx ?? drag.x)) * view.perPixel;
      view.y -= (e.clientY - (drag.ly ?? drag.y)) * view.perPixel;
      drag.lx = e.clientX;
      drag.ly = e.clientY;
      drag.panned = true;
      draw();
    } else if (placing) {
      placing.outline = settled(placing.outline, planPoint(e), e.shiftKey);
      draw();
    } else if (photo) {
      return;
    } else if (drag?.type === 'corner' && drag.moved) {
      const walls = model.levelOf(drag.start, levelId).walls.filter((w) => !samePoint(w.a, drag.from) && !samePoint(w.b, drag.from));
      const next = model.moveCorner(drag.start, levelId, drag.from, snapped(e, null, walls).point);
      change(next, { key: `corner:${drag.from}` });
    } else if (drag?.type === 'furniture' && drag.moved) {
      const placed = furniture().find((f) => f.id === drag.id);
      if (!placed) return;
      const p = planPoint(e);
      change(model.updateFurniture(building, levelId, drag.id, settle(placed, [p[0] - drag.grab[0], p[1] - drag.grab[1]], e.shiftKey)), { key: `furniture:${drag.id}` });
    } else if (drag?.type === 'opening' && drag.moved) {
      const wall = level().walls.find((w) => w.id === drag.hit.wall);
      const { t: along } = projectOnSegment(planPoint(e), wall.a, wall.b);
      change(model.updateOpening(building, levelId, drag.hit.id, { offset: r(along * distance(wall.a, wall.b)) }), { key: `opening:${drag.hit.id}` });
    } else if (!cad && (tool === 'wall' || tool === 'scale' || tool === 'furniture')) {
      cursor = tool === 'wall' ? snapped(e) : tool === 'furniture' ? ghost(e) : { point: planPoint(e).map(r), kind: 'free' };
      draw();
    }
  });

  on(svg, 'pointerup', (e) => {
    const was = drag;
    drag = null;
    if (!was || was.panned || cad) return;
    const p = planPoint(e);
    if (photo || placing) {
      if (was.type !== 'click') return;
      if (photo) photoClick(p);
      else addRoom(settled(placing.outline, p, e.shiftKey), placing.ceiling, placing.openings);
      return;
    }
    if (tool === 'select') {
      if (was.type === 'pan') { selected = was.hit ?? null; paint(); }
      return;
    }
    if (was.type !== 'click') return;
    if (tool === 'furniture') {
      const added = model.addFurniture(building, levelId, ghost(e));
      cursor = null;
      selected = { type: 'furniture', id: added.id };
      change(added.building);
    } else if (tool === 'wall') {
      const { point } = snapped(e);
      if (chain && distance(chain, point) > 0.02) {
        const closes = level().walls.some((w) => samePoint(w.a, point) || samePoint(w.b, point));
        const from = chain;
        chain = closes ? null : point;
        change(model.addWall(building, levelId, from, point, thickness));
      } else if (!chain) chain = point;
      draw();
    } else if (tool === 'door' || tool === 'window') {
      const added = model.addOpening(building, levelId, tool, p, Math.max(view.perPixel * 12, 0.3));
      if (!added.id) say(t('xr.plan.hint.opening', {}, 'Click on a wall.'), 'error');
      else { say(''); change(added.building); }
    } else if (tool === 'scale') {
      scalePoints = scalePoints.length === 1 ? [scalePoints[0], p.map(r)] : [p.map(r)];
      draw();
      if (scalePoints.length === 2) askLength();
    }
  });

  /** After two points: how long that really is, and the drawing is resized to match (around the first point). */
  function askLength() {
    const measured = distance(...scalePoints);
    props.innerHTML = `<h3>${esc(toolName('scale', 'Set scale'))}</h3>${number(t('xr.plan.realLength', {}, 'Real length (m)'), 'scale', measured, 0.01)}`;
    const input = props.querySelector('input');
    input.focus();
    input.select();
  }

  function applyScale(real) {
    const u = level().underlay;
    const measured = scalePoints.length === 2 ? distance(...scalePoints) : 0;
    if (!u || !(real > 0) || !(measured > 0)) return;
    const k = real / measured;
    const [ax, az] = scalePoints[0];
    const next = model.updateLevel(building, levelId, { underlay: { ...u, width: r(u.width * k), position: [r(ax - (ax - u.position[0]) * k), r(az - (az - u.position[1]) * k)] } });
    tool = 'wall';
    change(next);
    fit();
    setTool('wall');
    say(t('xr.plan.scaled', {}, 'Scale set. Draw the walls over the drawing.'));
  }

  on(svg, 'dblclick', () => { chain = null; draw(); });
  on(svg, 'contextmenu', (e) => e.preventDefault());
  on(svg, 'pointerleave', () => { if (!drag) { cursor = null; draw(); } });
  on(svg, 'wheel', (e) => {
    e.preventDefault();
    const at = planPoint(e);
    const next = Math.min(1, Math.max(0.001, view.perPixel * Math.exp(e.deltaY * 0.0015)));
    const k = next / view.perPixel;
    view = { perPixel: next, x: at[0] - (at[0] - view.x) * k, y: at[1] - (at[1] - view.y) * k };
    draw();
  }, { passive: false });

  // ───────── buttons, fields, keys ─────────

  function remove() {
    if (selected?.type === 'wall') change(model.removeWall(building, levelId, selected.id));
    else if (selected?.type === 'opening') change(model.removeOpening(building, levelId, selected.id));
    else if (selected?.type === 'furniture') change(model.removeFurniture(building, levelId, selected.id));
    else return;
    selected = null;
    paint();
  }

  /** Turns the selected piece a quarter, or the one about to be placed. */
  function rotate() {
    const placed = chosen();
    if (placed) change(model.updateFurniture(building, levelId, placed.id, { rotation: placed.rotation + 90 }));
    else {
      turn = (turn + 90) % 360;
      if (cursor?.item) cursor = { ...cursor, rotation: turn };
      draw();
    }
  }

  function duplicate() {
    const placed = chosen();
    if (!placed) return;
    const { id, position, ...copy } = placed;
    const added = model.addFurniture(building, levelId, { ...copy, position: [r(position[0] + 0.3), r(position[1] + 0.3)] });
    selected = { type: 'furniture', id: added.id };
    change(added.building);
  }

  function goLevel(id) {
    cad = null;
    endPhoto();
    levelId = id;
    selected = null;
    chain = null;
    paint();
    deps.onLevel?.(id);
  }

  const floorName = () => t('xr.plan.floorName', { number: building.levels.length + 1 }, 'Floor {number}');

  async function openDrawing(file, page = 1) {
    if (/\.(dxf|dwg)$/i.test(file.name)) { await openCad(file); return; }
    if (/\.json$/i.test(file.name)) { await openRoomPlan(file); return; }
    say(t('xr.reading', {}, 'Reading files…'));
    try {
      const result = await readUnderlay(file, page);
      pdf = isPdf(file) ? { file, pages: result.pages, page: result.page } : null;
      const old = level().underlay;
      const next = model.updateLevel(building, levelId, { underlay: { src: 'asset:?', position: old?.position ?? [0, 0], width: old?.width ?? (result.metres ? r(result.metres * 100) : 15), aspect: result.aspect, opacity: 0.6, visible: true } });
      change(next, { asset: { src: result.src, name: file.name } });
      fit();
      setTool('scale');
      say(t('xr.plan.setScaleNow', {}, 'Now set the scale: click both ends of a known length.'));
    } catch (error) {
      console.warn('[MudTail XR]', error);
      say(t('xr.plan.badDrawing', { name: file.name }, '{name} could not be opened. Use a picture or a PDF.'), 'error');
    }
  }

  on(container, 'click', (e) => {
    const act = e.target.closest('[data-act^="plan:"]')?.dataset.act.slice(5);
    if (!act) return;
    if (TOOLS.some(([id]) => id === act)) setTool(act);
    else if (act === 'fit') { fit(); draw(); }
    else if (act === 'drawing') { fileInput.value = ''; fileInput.click(); }
    else if (act === 'delete') remove();
    else if (act === 'turn') rotate();
    else if (act === 'photo') { photoInput.value = ''; photoInput.click(); }
    else if (act === 'photoBack') photoBack();
    else if (act.startsWith('photo:')) { const kind = act.slice(6); photo.marking = photo.marking === kind ? null : kind; photo.first = null; paint(); }
    else if (act === 'photoPlace') makeRoom();
    else if (act === 'photoCancel') closePhoto();
    else if (act === 'turnRoom') turnRoom();
    else if (act === 'measure') measure();
    else if (act === 'arUndo') measuring?.undo();
    else if (act === 'arDone') measuring?.done();
    else if (act === 'arCancel') measuring?.cancel();
    else if (act === 'showAr') showInRoom();
    else if (act === 'arTurn') showing?.turn();
    else if (act === 'arLeave') showing?.done();
    else if (act === 'removePhotos') change(model.removePhotos(building, levelId));
    else if (act === 'cadImport') importCad();
    else if (act === 'pdfWalls') pdfWalls();
    else if (act === 'cadCancel') closeCad();
    else if (act === 'duplicate') duplicate();
    else if (act.startsWith('item:')) { choice = act.slice(5); selected = null; paint(); }
    else if (act === 'addLevel' || act === 'copyLevel') {
      const added = model.addLevel(building, floorName(), act === 'copyLevel' ? levelId : null);
      change(added.building);
      goLevel(added.id);
    } else if (act === 'removeLevel') {
      const next = model.removeLevel(building, levelId);
      change(next);
      goLevel(next.levels[0].id);
    } else if (act === 'removeDrawing') { pdf = null; change(model.updateLevel(building, levelId, { underlay: null })); }
    else if (act.startsWith('removeApartment:')) change(model.removeApartment(building, act.slice(16)));
  });

  on(props, 'input', (e) => {
    if (e.target.dataset.plan === 'underlay.opacity') change(model.updateLevel(building, levelId, { underlay: { ...level().underlay, opacity: Number(e.target.value) } }), { key: 'underlay.opacity' });
  });
  on(props, 'change', (e) => {
    const key = e.target.dataset.plan;
    if (!key) return;
    const value = e.target.value;
    const amount = Number(value);
    const [what, name] = key.split('.');
    if (key === 'level') goLevel(value);
    else if (key === 'thickness') { if (amount > 0) thickness = Math.min(1.5, Math.max(0.04, amount)); }
    else if (key === 'scale') applyScale(amount);
    else if (key === 'page') { if (pdf) openDrawing(pdf.file, amount); }
    else if (key === 'wall.length') change(model.setWallLength(building, levelId, selected.id, amount));
    else if (key === 'photo.height') { if (amount > 0.2) { cameraHeight = Math.min(10, amount); photo.ceiling = null; } paint(); }
    else if (key === 'photo.square') { square = e.target.checked; paint(); }
    else if (key === 'photo.walls') { wallPhotos = e.target.checked; }
    else if (what === 'cad') {
      if (name === 'unit') cad.unit = value;
      else if (name === 'scale') cad.scale = Math.min(5000, Math.max(1, Number(value) || cad.scale));
      else cad.layers[Number(key.split('.')[2])].role = value;
      readCad();
      if (name === 'unit') fit();
      paint();
    } else if (what === 'furniture') change(model.updateFurniture(building, levelId, selected.id, { [name]: name === 'color' ? value : amount }));
    else if (what === 'wall') change(model.updateWall(building, levelId, selected.id, { [name]: amount }));
    else if (what === 'opening') change(model.updateOpening(building, levelId, selected.id, { [name]: amount }));
    else if (what === 'level') change(model.updateLevel(building, levelId, { [name]: name === 'height' ? amount : value }));
    else if (what === 'underlay') { if (name !== 'opacity') change(model.updateLevel(building, levelId, { underlay: { ...level().underlay, [name]: name === 'visible' ? e.target.checked : amount } })); }
    else if (what === 'apartment') change(model.updateApartment(building, name, { name: value }));
    else if (key === 'room.name') change(model.setRoom(building, levelId, selected.at, { name: value }));
    else if (key === 'room.apartment') {
      let next = building;
      let id = value || null;
      if (value === '+') ({ building: next, id } = model.addApartment(building, t('xr.plan.apartmentName', { number: building.apartments.length + 1 }, 'Apartment {number}')));
      change(model.setRoom(next, levelId, selected.at, { apartment: id }));
    }
  });
  on(fileInput, 'change', () => { if (fileInput.files[0]) openDrawing(fileInput.files[0]); });
  on(photoInput, 'change', () => { if (photoInput.files[0]) openPhoto(photoInput.files[0]); });
  // A tap on a button over the camera must not also mark a corner.
  for (const overlay of [arOverlay, placeOverlay]) on(overlay, 'beforexrselect', (e) => { if (e.target.closest?.('button')) e.preventDefault(); });
  arSupported(xr).then((yes) => { arPossible = yes; container.querySelector('[data-ar-start]').hidden = !yes; if (yes) paint(); });
  on(svg, 'dragover', (e) => e.preventDefault());
  on(svg, 'drop', (e) => { e.preventDefault(); if (e.dataTransfer.files[0]) openDrawing(e.dataTransfer.files[0]); });

  on(container, 'keydown', (e) => {
    if (e.ctrlKey || e.metaKey || e.altKey || e.target.closest('input, textarea, select')) return;
    const found = TOOLS.find(([, , key]) => e.code === `Key${key}`);
    let run = null;
    if (found) run = () => setTool(found[0]);
    else if (e.code === 'Delete' || e.code === 'Backspace') run = remove;
    else if (e.code === 'KeyR' && (tool === 'furniture' || selected?.type === 'furniture')) run = rotate;
    else if (e.code === 'Escape' && cad) run = closeCad;
    else if (e.code === 'Escape' && (photo || placing)) run = closePhoto;
    else if (photo && (e.code === 'Backspace' || e.code === 'Delete')) run = photoBack;
    else if (placing && e.code === 'KeyR') run = turnRoom;
    else if (e.code === 'Escape') run = () => { if (chain || scalePoints.length) { chain = null; scalePoints = []; } else selected = null; paint(); };
    if (!run) return;
    e.preventDefault();
    e.stopPropagation(); // the Designer has its own shortcuts
    run();
  });

  const resizer = new ResizeObserver(() => {
    if (!svg.clientWidth) return;
    if (!fitted) { fitted = true; fit(); }
    draw();
  });
  resizer.observe(svg);

  return {
    /** Shows a building (after every change, undo and redo). */
    render(next) {
      building = next ?? model.emptyBuilding();
      if (!building.levels.some((l) => l.id === levelId)) levelId = building.levels[0].id;
      paint();
    },
    get levelId() { return levelId; },
    fit: () => { fit(); draw(); },
    setTool,
    dispose() {
      resizer.disconnect();
      measuring?.cancel();
      showing?.done();
      endPhoto();
      while (disposers.length) disposers.pop()();
      container.replaceChildren();
    },
  };
}
