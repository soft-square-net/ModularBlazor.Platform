// MudTail XR Designer: makes a scene document. Import models, images and HTML, add shapes, text, panels and hotspots,
// move / rotate / scale them, set the sky and lights, link scenes, undo and redo, save the JSON and export a
// one-file player.
//
//   createXrDesigner(host, options, emit, deps) → handle
//
// options:
//   scene | sceneSrc   the document to edit (none = an empty one)       sceneId  the scene to open
//   mediaPicker        true: show "From library", which emits 'pickmedia'; answer with completePick()
//   download           true (default): Save and Export also download the file
//   embedScript        the text of mudtail.xr.embed.js (string or async function), or
//   embedUrl           where to fetch it (default: next to the plugin's own file)
// Events (emit): ready, change { dirty }, save { json }, export { html, failed }, pickmedia { requestId, kind }, error.

import { createPlanEditor } from '../building/plan-editor.js';
import * as buildings from '../building/model.js';
import { emptyProject, resolveRef, normalizeProject, validateProject, newId } from '../schema.js';
import * as model from '../model.js';
import { buildEmbedHtml, inlineAssets } from '../export.js';
import { button, esc, icon, translator, typeName, viewerError } from '../ui.js';
import { rebaseRefs } from '../player.js';
import { fieldPatch, nodeInspector, sceneInspector } from './inspector.js';
import { ACCEPT, download, readFiles } from './files.js';

const ADDABLE = ['box', 'sphere', 'plane', 'cylinder', 'text', 'panel', 'hotspot', 'image', 'model', 'group'];
const TOOLS = [['translate', 'move', 'Move', 'T'], ['rotate', 'rotate', 'Rotate', 'R'], ['scale', 'scale', 'Scale', 'S']];

export function createXrDesigner(host, options = {}, emit = () => {}, deps = {}) {
  const t = translator(deps);
  const opts = { download: true, ...options };
  const disposers = [];
  const on = (el, type, fn, o) => { el.addEventListener(type, fn, o); disposers.push(() => el.removeEventListener(type, fn, o)); };

  const root = document.createElement('div');
  root.className = 'mud-xr mud-xrd';
  root.tabIndex = 0;
  root.setAttribute('role', 'group');
  root.setAttribute('aria-label', t('xr.designer.label', {}, '3D scene designer'));
  root.innerHTML = `
    <div class="mud-xrd__toolbar" role="toolbar" aria-label="${esc(t('xr.designer.tools', {}, 'Designer tools'))}">
      <select class="mud-xr__select" data-add aria-label="${esc(t('xr.add', {}, 'Add'))}">
        <option value="">+ ${esc(t('xr.add', {}, 'Add'))}…</option>${ADDABLE.map((type) => `<option value="${type}">${esc(typeName(t, type))}</option>`).join('')}
      </select>
      ${button('import', 'upload', t('xr.import', {}, 'Import'))}
      ${button('plan', 'plan', t('xr.floorPlan', {}, 'Floor plan'), { extra: 'aria-pressed="false"' })}
      <span class="mud-xrd__sep"></span>
      ${TOOLS.map(([mode, name, label, key]) => button(`tool:${mode}`, name, `${t(`xr.tool.${mode}`, {}, label)} (${key})`, { iconOnly: true, extra: `aria-pressed="${mode === 'translate'}"` })).join('')}
      <label class="mud-xrd__snap"><input type="checkbox" data-snap> <span>${esc(t('xr.snap', {}, 'Snap'))}</span></label>
      <span class="mud-xrd__sep"></span>
      ${button('undo', 'undo', t('xr.undo', {}, 'Undo'), { iconOnly: true })}
      ${button('redo', 'redo', t('xr.redo', {}, 'Redo'), { iconOnly: true })}
      <span class="mud-xr__spacer"></span>
      ${button('preview', 'play', t('xr.preview', {}, 'Preview'), { extra: 'aria-pressed="false"' })}
      ${button('open', 'open', t('xr.open', {}, 'Open'))}
      ${button('save', 'download', t('xr.save', {}, 'Save'))}
      ${button('export', 'export', t('xr.export', {}, 'Export player'))}
    </div>
    <div class="mud-xrd__main">
      <aside class="mud-xrd__side" data-panel="tree" aria-label="${esc(t('xr.outline', {}, 'Scenes and objects'))}">
        <div class="mud-xrd__head"><h3>${esc(t('xr.scenes', {}, 'Scenes'))}</h3>${button('addScene', 'plus', t('xr.addScene', {}, 'Add scene'), { iconOnly: true })}</div>
        <ul class="mud-xrd__list" data-scene-list></ul>
        <div class="mud-xrd__head"><h3>${esc(t('xr.objects', {}, 'Objects'))}</h3></div>
        <ul class="mud-xrd__list mud-xrd__tree" data-tree></ul>
      </aside>
      <section class="mud-xrp" data-plan-host aria-label="${esc(t('xr.floorPlan', {}, 'Floor plan'))}" hidden></section>
      <div class="mud-xrd__view">
        <div class="mud-xr__stage"></div>
        <div class="mud-xrd__preview-note" hidden></div>
        <div class="mud-xr__card" role="dialog" hidden><div class="mud-xr__card-head"><strong></strong>${button('closeCard', 'close', t('xr.close', {}, 'Close'), { iconOnly: true })}</div><div class="mud-xr__card-body" dir="auto"></div></div>
      </div>
      <aside class="mud-xrd__side" data-panel="inspector" aria-label="${esc(t('xr.properties', {}, 'Properties'))}"></aside>
    </div>
    <div class="mud-xrd__status"><span role="status" data-status></span><details data-problems hidden><summary></summary><ul></ul></details></div>
    <input type="file" data-file hidden>`;
  host.append(root);

  const $ = (sel) => root.querySelector(sel);
  const stage = $('.mud-xr__stage');
  const inspectorEl = $('[data-panel="inspector"]');
  const fileInput = $('[data-file]');
  const card = $('.mud-xr__card');

  let history = null;
  let savedDoc = null;
  let viewer = null;
  let gizmo = null;
  let sceneId = null;
  let selected = null;
  let previewing = false;
  let placing = false;
  let disposed = false;
  let plan = null; // the floor-plan editor while it is open
  const framing = new Set(); // scenes whose start view still follows the plan being drawn
  let filePurpose = null; // { kind, target } while a file dialog is open
  const picks = new Map();

  const project = () => history.present;
  const scene = () => model.sceneOf(project(), sceneId);
  const node = () => (selected ? model.nodeOf(project(), sceneId, selected) : null);
  const say = (text, kind = '') => { const el = $('[data-status]'); el.textContent = text; el.dataset.kind = kind; };
  const fail = (text) => { say(text, 'error'); emit('error', { message: text }); };
  const isDirty = () => !!history && history.present !== savedDoc;

  // ───────── rendering the panels ─────────

  function renderTree() {
    $('[data-scene-list]').innerHTML = project().scenes.map((s) => `<li><button type="button" class="mud-xrd__item" data-scene="${esc(s.id)}" aria-current="${s.id === sceneId}"><span dir="auto">${esc(s.title)}</span>${s.id === project().start ? `<small>${esc(t('xr.start', {}, 'start'))}</small>` : ''}</button></li>`).join('');
    const nodes = scene().nodes;
    const branch = (parent, depth) => nodes.filter((n) => n.parent === parent).map((n) => `<li><button type="button" class="mud-xrd__item" data-node="${esc(n.id)}" aria-current="${n.id === selected}" style="padding-inline-start:${0.5 + depth}rem">${icon(n.type)}<span dir="auto">${esc(n.name)}</span>${n.action ? '<small>↗</small>' : ''}</button></li>${branch(n.id, depth + 1)}`).join('');
    $('[data-tree]').innerHTML = branch(null, 0) || `<li class="mud-xrd__hint">${esc(t('xr.emptyScene', {}, 'Nothing here yet. Add an object or drop files on the view.'))}</li>`;
  }

  function renderInspector() {
    const current = node();
    const scroll = inspectorEl.scrollTop;
    const focusKey = inspectorEl.contains(document.activeElement) ? document.activeElement.dataset.k : null;
    inspectorEl.innerHTML = current
      ? nodeInspector(t, project(), scene(), current, opts)
      : sceneInspector(t, project(), scene(), opts);
    inspectorEl.scrollTop = scroll;
    if (focusKey) inspectorEl.querySelector(`[data-k="${focusKey}"]`)?.focus({ preventScroll: true });
  }

  function renderStatus() {
    $('[data-act="undo"]').disabled = !history.canUndo || previewing;
    $('[data-act="redo"]').disabled = !history.canRedo || previewing;
    const problems = validateProject(project());
    const box = $('[data-problems]');
    box.hidden = !problems.length;
    box.querySelector('summary').textContent = t('xr.problems', { count: problems.length }, 'Problems: {count}');
    box.querySelector('ul').innerHTML = problems.map((p, i) => `<li data-level="${p.level}"><button type="button" data-problem="${i}">${esc(p.message)}</button></li>`).join('');
    box.problems = problems;
  }

  function attachGizmo() {
    if (!gizmo) return;
    if (selected && !previewing) gizmo.attach(selected); else gizmo.detach();
  }

  /** Draws the current document: the view, the panels, the handles. */
  function refresh({ inspector = true } = {}) {
    if (!model.sceneOf(project(), sceneId) || !project().scenes.some((s) => s.id === sceneId)) sceneId = project().start;
    if (selected && !node()) selected = null;
    const changedScene = viewer.sceneId !== sceneId;
    viewer.sync(project(), sceneId);
    if (changedScene && !previewing && viewer.mode !== 'look') viewer.setMode('orbit');
    renderTree();
    if (inspector) renderInspector();
    renderStatus();
    attachGizmo();
    plan?.render(scene().building);
  }

  function commit(next, { key = null, inspector = true } = {}) {
    if (next === project()) return;
    history.push(next, key);
    refresh({ inspector });
    emit('change', { dirty: isDirty() });
  }

  function select(id) {
    selected = id && model.nodeOf(project(), sceneId, id) ? id : null;
    renderTree();
    renderInspector();
    attachGizmo();
  }

  function openScene(id) {
    sceneId = id;
    selected = null;
    refresh();
    if (plan) viewer.setLevel(plan.levelId);
  }

  // ───────── floor plan ─────────

  function setPlan(open) {
    if (!!plan === open) return;
    const host = $('[data-plan-host]');
    root.classList.toggle('is-plan', open);
    host.hidden = !open;
    $('[data-act="plan"]').setAttribute('aria-pressed', String(open));
    if (!open) {
      plan.dispose();
      plan = null;
      viewer.setLevel(null);
      say('');
      return;
    }
    select(null);
    plan = createPlanEditor(host, { t: deps.t, say, onLevel: (id) => viewer.setLevel(id), resolve: (ref) => resolveRef(project(), ref), onChange: changeBuilding });
    plan.render(scene().building);
    viewer.setMode('orbit');
    viewer.setLevel(plan.levelId);
  }

  /** An edit from the floor plan. asset: a drawing to add to the document, standing for underlay.src "asset:?". */
  function changeBuilding(building, { key = null, asset = null, assets = [] } = {}) {
    let next = project();
    // Wall pictures: the nth stands for photos' src "asset:?n".
    assets.forEach((picture, n) => {
      const added = model.addAsset(next, { kind: 'image', name: picture.name, src: picture.src });
      next = added.project;
      building = { ...building, levels: building.levels.map((l) => (l.photos ? { ...l, photos: l.photos.map((p) => (p.src === `asset:?${n}` ? { ...p, src: added.ref } : p)) } : l)) };
    });
    if (asset) {
      const added = model.addAsset(next, { kind: 'image', name: asset.name, src: asset.src });
      next = added.project;
      building = { ...building, levels: building.levels.map((l) => (l.underlay?.src === 'asset:?' ? { ...l, underlay: { ...l.underlay, src: added.ref } } : l)) };
    }
    const current = model.sceneOf(next, sceneId);
    // A plan started from nothing also gives the scene a starting view that keeps the whole building in sight.
    if (!current.building?.levels.some((l) => l.walls.length) && current.camera.mode !== 'look') framing.add(sceneId);
    const view = framing.has(sceneId) ? buildings.overview(building) : null;
    commit(model.updateScene(next, sceneId, { building, ...(view ? { camera: view } : {}) }), { key: key && `plan:${key}`, inspector: false });
    if (view) viewer.resetView();
  }

  // ───────── editing ─────────

  function addNode(type, extra = {}) {
    const [x, y, z] = viewer.dropPoint();
    const height = { box: 0.5, sphere: 0.5, cylinder: 0.5, plane: 1, text: 1.5, panel: 1.5, hotspot: 1.4, image: 1.2 }[type] ?? 0;
    const flat = scene().camera.mode === 'look';
    const { project: next, id } = model.addNode(project(), sceneId, { type, name: typeName(t, type), position: [x, flat ? y : height, z], ...extra });
    selected = id;
    commit(next);
    return id;
  }

  const patchNode = (id, patch, key) => commit(model.updateNode(project(), sceneId, id, patch), { key, inspector: false });

  function applyField(input, live) {
    const key = input.dataset.k;
    let value = input.type === 'checkbox' ? input.checked : input.value;
    if (input.dataset.num !== undefined) {
      if (value === '' || !Number.isFinite(Number(value))) return;
      value = Number(value);
    }
    if (input.dataset.ref !== undefined) {
      if (input.readOnly) return;
      return setRef(key, value.trim());
    }
    const patch = fieldPatch(key, value, { node: node(), scene: scene() });
    // A change that shows other fields redraws the panel; typing and sliding do not.
    const inspector = !live && ['action.type', 'backed', 'parent', 'scene.title'].includes(key);
    const coalesce = `${selected ?? sceneId}:${key}`;
    if (patch.node) commit(model.updateNode(project(), sceneId, selected, patch.node), { key: coalesce, inspector });
    else if (patch.scene) {
      commit(model.updateScene(project(), sceneId, patch.scene), { key: coalesce, inspector });
      if (key === 'camera.mode') viewer.setMode(value === 'look' ? 'look' : 'orbit');
    } else if (patch.project && Object.keys(patch.project).length) commit({ ...project(), ...patch.project }, { key: coalesce, inspector });
  }

  /** Points a node's src or the scene's panorama at a URL or asset reference. */
  function setRef(target, ref, format) {
    if (target === 'env.panorama') commit(model.updateScene(project(), sceneId, { environment: { panorama: ref } }));
    else commit(model.updateNode(project(), sceneId, selected, { src: ref, ...(format ? { format } : {}) }));
  }

  function addFile(item, target) {
    const kind = target === 'env.panorama' ? 'panorama' : item.kind;
    const { project: next, ref } = model.addAsset(project(), { kind, name: item.name, src: item.src, ...(item.format ? { format: item.format } : {}) });
    return { next, ref };
  }

  async function importFiles(files, target = null) {
    say(t('xr.reading', {}, 'Reading files…'));
    const { items, problems } = await readFiles(files);
    if (disposed) return;
    const messages = {
      gltfMissing: (p) => t('xr.err.gltf', p, '{name}: also choose the files it uses: {files}'),
      unsupported: (p) => t('xr.err.type', p, '{name}: this kind of file is not supported.'),
      unreadable: (p) => t('xr.err.read', p, '{name} could not be read.'),
      large: (p) => t('xr.err.large', p, '{name} is large; the scene file will be large too.'),
    };
    say(problems.map((p) => messages[p.code](p)).join(' '), problems.length ? 'error' : '');
    let offset = 0;
    for (const item of items) {
      if (target) {
        const wanted = target === 'env.panorama' || node()?.type === 'image' ? 'image' : 'model';
        if (item.kind !== wanted) continue;
        const { next, ref } = addFile(item, target);
        history.push(next);
        setRef(target, ref, item.format);
        return;
      }
      if (item.kind === 'scene') { loadDocument(item.text); return; }
      if (item.kind === 'panel') { addNode('panel', { name: item.name, html: item.html }); continue; }
      const { next, ref } = addFile(item);
      history.push(next);
      const id = addNode(item.kind, { name: item.name, src: ref, ...(item.format ? { format: item.format } : {}) });
      if (offset) patchNode(id, { position: [node().position[0] + offset, node().position[1], node().position[2]] });
      offset += 2.2;
    }
  }

  function chooseFile(accept, purpose, multiple) {
    filePurpose = purpose;
    fileInput.accept = accept;
    fileInput.multiple = multiple;
    fileInput.value = '';
    fileInput.click();
  }

  function loadDocument(input) {
    let next;
    try { next = normalizeProject(input); } catch (error) { return fail(error.message); }
    selected = null;
    sceneId = next.start;
    history.push(next);
    refresh();
    emit('change', { dirty: isDirty() });
    say(t('xr.opened', {}, 'Scene opened. Undo brings back the previous one.'));
    return undefined;
  }

  // ───────── save and export ─────────

  const fileName = (ext) => `${project().title.replace(/[\\/:*?"<>|]+/g, '-').trim() || 'scene'}.${ext}`;

  function save() {
    const doc = model.pruneAssets(project());
    const json = JSON.stringify(doc, null, 2);
    savedDoc = project();
    emit('save', { json });
    if (opts.download) download(fileName('xr.json'), json, 'application/json');
    say(t('xr.saved', {}, 'Saved.'));
    emit('change', { dirty: false });
    return { json, problems: validateProject(doc) };
  }

  async function embedScript() {
    if (typeof opts.embedScript === 'function') return opts.embedScript();
    if (opts.embedScript) return opts.embedScript;
    const url = opts.embedUrl ?? deps.embedUrl;
    if (!url) throw new Error(t('xr.err.noEmbed', {}, 'The player script for export is not set (embedUrl).'));
    const res = await fetch(url);
    if (!res.ok) throw new Error(`${res.status} ${url}`);
    return res.text();
  }

  async function exportEmbed() {
    say(t('xr.exporting', {}, 'Building the player page…'));
    try {
      const { project: inlined, failed } = await inlineAssets(model.pruneAssets(model.withoutUnderlays(project())));
      const html = buildEmbedHtml({
        project: inlined, script: await embedScript(),
        lang: document.documentElement.lang || 'en', dir: getComputedStyle(root).direction,
      });
      emit('export', { html, failed });
      if (opts.download) download(fileName('html'), html, 'text/html');
      say(failed.length ? t('xr.exportedSome', { count: failed.length }, 'Exported, but {count} file(s) could not be put inside and still load from their address.') : t('xr.exported', {}, 'Exported a one-file player.'), failed.length ? 'error' : '');
      return html;
    } catch (error) {
      fail(t('xr.err.export', { message: error.message }, 'Export failed: {message}'));
      return null;
    }
  }

  // ───────── preview ─────────

  function setPreview(value) {
    previewing = value;
    placing = false;
    if (value) setPlan(false);
    card.hidden = true;
    root.classList.toggle('is-preview', value);
    $('[data-act="preview"]').setAttribute('aria-pressed', String(value));
    viewer.setEditing(!value);
    if (value) { gizmo.detach(); viewer.sync(project(), sceneId, { resetCamera: true }); } else {
      viewer.sync(project(), sceneId);
      if (scene().camera.mode !== 'look') viewer.setMode('orbit');
      attachGizmo();
    }
    const note = $('.mud-xrd__preview-note');
    note.hidden = !value;
    note.textContent = t('xr.previewing', {}, 'Preview: activate hotspots; editing is off.');
    renderStatus();
  }

  function perform({ node: hit, action }) {
    if (action.type === 'scene' && project().scenes.some((s) => s.id === action.target)) { sceneId = action.target; selected = null; viewer.sync(project(), sceneId, { resetCamera: true }); renderTree(); }
    else if (action.type === 'teleport') viewer.teleport(action.position);
    else if (action.type === 'info') showCard(action.title || hit.name, action.text);
    else if (action.type === 'url') say(t('xr.previewLink', { url: action.url }, 'Would open: {url}'));
    else if (action.type === 'panel') showCard(hit.name, '');
  }

  function showCard(title, body) {
    card.hidden = false;
    card.querySelector('strong').textContent = title;
    card.querySelector('.mud-xr__card-body').textContent = body;
  }

  function onViewer(name, payload) {
    if (name === 'pick') {
      if (placing) {
        placing = false;
        const position = viewer.pointAt(payload.event).map((n) => Math.round(n * 100) / 100);
        addNode('hotspot', { position: [position[0], Math.max(position[1], scene().environment.ground.visible ? 0.4 : position[1]), position[2]] });
        say('');
      } else select(payload.nodeId);
    } else if (name === 'activate') perform(payload);
    else if (name === 'nodeloaded') attachGizmo();
    else if (name === 'error') say(viewerError(t, payload), 'error');
  }

  // ───────── events ─────────

  on(root, 'click', (e) => {
    const sceneButton = e.target.closest('[data-scene]');
    if (sceneButton) return openScene(sceneButton.dataset.scene);
    const nodeButton = e.target.closest('[data-node]');
    if (nodeButton) { select(nodeButton.dataset.node); if (e.detail === 2) viewer.focus(selected); return undefined; }
    const problem = e.target.closest('[data-problem]');
    if (problem) {
      const p = $('[data-problems]').problems[Number(problem.dataset.problem)];
      sceneId = p.sceneId;
      selected = p.nodeId ?? null;
      return refresh();
    }
    const el = e.target.closest('[data-act]');
    if (!el || !viewer) return undefined;
    const act = el.dataset.act;
    if (act === 'closeCard') card.hidden = true;
    else if (act === 'preview') setPreview(!previewing);
    else if (act === 'save') save();
    else if (act === 'export') exportEmbed();
    else if (previewing) return undefined;
    else if (act === 'plan') setPlan(!plan);
    else if (act === 'import') chooseFile(ACCEPT.any, null, true);
    else if (act === 'open') chooseFile(ACCEPT.scene, null, false);
    else if (act === 'undo') undo();
    else if (act === 'redo') redo();
    else if (act.startsWith('tool:')) setTool(act.slice(5));
    else if (act === 'addScene') { const { project: next, id } = model.addScene(project()); history.push(next); openScene(id); emit('change', { dirty: true }); }
    else if (act === 'duplicateScene') { const { project: next, id } = model.duplicateScene(project(), sceneId); history.push(next); openScene(id); emit('change', { dirty: true }); }
    else if (act === 'deleteScene') { commit(model.removeScene(project(), sceneId)); }
    else if (act === 'duplicate') duplicate();
    else if (act === 'delete') remove();
    else if (act === 'useView') {
      const pose = viewer.pose();
      framing.delete(sceneId);
      commit(model.updateScene(project(), sceneId, { camera: { position: pose.position, target: pose.target } }));
      say(t('xr.viewSet', {}, 'The scene now starts from this view.'));
    } else if (act === 'here') patchNode(selected, { action: { type: 'teleport', position: viewer.dropPoint().map((v, i) => (i === 1 ? 0 : v)) } }), renderInspector();
    else if (act === 'clearfile') setRef(el.dataset.target, '');
    else if (act === 'aspano') {
      const source = node().src;
      const next = model.updateScene(project(), sceneId, { environment: { panorama: source, ground: { visible: false } }, camera: { mode: 'look', position: [0, 1.6, 0], target: [0, 1.6, -1] } });
      commit(model.removeNode(next, sceneId, selected));
      viewer.sync(project(), sceneId, { resetCamera: true });
    } else if (act.startsWith('choose:')) {
      const kind = act.slice(7);
      chooseFile(ACCEPT[kind], { target: el.dataset.target }, kind === 'model');
    } else if (act.startsWith('media:')) {
      const requestId = newId('pick');
      picks.set(requestId, { target: el.dataset.target, nodeId: selected, sceneId });
      emit('pickmedia', { requestId, kind: act.slice(6) });
    }
    return undefined;
  });

  on($('[data-add]'), 'change', (e) => {
    const type = e.target.value;
    e.target.value = '';
    if (!type || previewing || !viewer) return;
    if (type === 'hotspot') { placing = true; select(null); say(t('xr.placeHotspot', {}, 'Click in the view to place the hotspot (Esc cancels).')); } else addNode(type);
  });
  on($('[data-snap]'), 'change', (e) => { if (gizmo) gizmo.snap = e.target.checked; });
  on(inspectorEl, 'input', (e) => { if (e.target.dataset.k && (e.target.type === 'range' || e.target.type === 'color')) applyField(e.target, true); });
  on(inspectorEl, 'change', (e) => { if (e.target.dataset.k) applyField(e.target, false); });
  on(fileInput, 'change', () => {
    const purpose = filePurpose;
    filePurpose = null;
    if (fileInput.files.length) importFiles(fileInput.files, purpose?.target ?? null);
  });
  on(stage, 'dragover', (e) => { if (!previewing) e.preventDefault(); });
  on(stage, 'drop', (e) => {
    if (previewing || !viewer) return;
    e.preventDefault();
    if (e.dataTransfer.files.length) importFiles(e.dataTransfer.files);
  });

  function setTool(mode) {
    gizmo?.setMode(mode);
    for (const [name] of TOOLS) $(`[data-act="tool:${name}"]`).setAttribute('aria-pressed', String(name === mode));
  }
  function undo() { history.undo(); refresh(); emit('change', { dirty: isDirty() }); }
  function redo() { history.redo(); refresh(); emit('change', { dirty: isDirty() }); }
  function duplicate() {
    if (!selected) return;
    const { project: next, id } = model.duplicateNode(project(), sceneId, selected);
    selected = id;
    commit(next);
  }
  function remove() {
    if (!selected) return;
    const id = selected;
    selected = null;
    commit(model.removeNode(project(), sceneId, id));
    root.focus({ preventScroll: true });
  }

  on(root, 'keydown', (e) => {
    if (!viewer || e.target.closest('input, textarea, select')) return;
    const ctrl = e.ctrlKey || e.metaKey;
    let run = null;
    if (ctrl && e.code === 'KeyS') run = save;
    else if (previewing) run = e.key === 'Escape' ? () => setPreview(false) : null;
    else if (ctrl && e.code === 'KeyZ') run = e.shiftKey ? redo : undo;
    else if (ctrl && e.code === 'KeyY') run = redo;
    else if (ctrl && e.code === 'KeyD') run = duplicate;
    else if (ctrl || e.altKey) return;
    else if (e.code === 'Delete' || e.code === 'Backspace') run = remove;
    else if (e.code === 'Escape') run = () => { placing = false; say(''); select(null); };
    else if (e.code === 'KeyT') run = () => setTool('translate');
    else if (e.code === 'KeyR') run = () => setTool('rotate');
    else if (e.code === 'KeyS') run = () => setTool('scale');
    else if (e.code === 'KeyF' && selected) run = () => viewer.focus(selected);
    if (run) { e.preventDefault(); run(); }
  });

  // ───────── start ─────────

  async function start() {
    say(t('xr.loading', {}, 'Loading the 3D view…'));
    const [engine, gizmoModule, doc] = await Promise.all([
      deps.loadViewer ? deps.loadViewer() : import('../engine/viewer.js'),
      deps.loadGizmo ? deps.loadGizmo() : import('../engine/gizmo.js'),
      readInput(opts),
    ]);
    if (disposed) return;
    try {
      viewer = engine.createViewer(stage, { keyTarget: stage, editing: true, onEvent: onViewer });
    } catch (error) {
      console.warn('[MudTail XR]', error);
      throw new Error(t('xr.noWebgl', {}, 'This browser cannot show 3D (WebGL is not available).'));
    }
    gizmo = gizmoModule.createGizmo(viewer, { onChange: (id, transform) => { patchNode(id, transform); renderInspector(); } });
    history = model.createHistory(doc);
    savedDoc = doc;
    sceneId = model.sceneOf(doc, opts.sceneId ?? doc.start).id;
    refresh();
    say('');
    emit('ready', { sceneId });
  }

  async function readInput(input) {
    if (input.scene !== undefined && input.scene !== null) return normalizeProject(input.scene);
    if (!input.sceneSrc) return emptyProject(t('xr.untitled', {}, 'Untitled'));
    const url = new URL(input.sceneSrc, document.baseURI).href;
    const res = await fetch(url, { credentials: 'same-origin' });
    if (!res.ok) throw new Error(`scene ${res.status}`);
    return rebaseRefs(normalizeProject(await res.json()), url);
  }

  stage.tabIndex = -1;
  const ready = start().catch((error) => { if (!disposed) fail(error.message); throw error; });
  ready.catch(() => {});

  return {
    ready,
    getScene: () => (history ? model.pruneAssets(project()) : null),
    getSceneJson: () => (history ? JSON.stringify(model.pruneAssets(project())) : null),
    setScene: (input) => ready.then(() => loadDocument(input)),
    save: () => ready.then(save),
    exportEmbed: () => ready.then(exportEmbed),
    undo: () => history && undo(),
    redo: () => history && redo(),
    isDirty,
    select: (id) => ready.then(() => select(id)),
    openScene: (id) => ready.then(() => openScene(id)),
    addNode: (type, extra) => ready.then(() => addNode(type, extra)),
    importFiles: (files) => ready.then(() => importFiles(files)),
    preview: (value = true) => ready.then(() => setPreview(value)),
    /** Opens or closes the floor-plan editor. */
    floorPlan: (open = true) => ready.then(() => setPlan(open)),
    /** The host's answer to 'pickmedia': { url, name?, format? }, or null when nothing was chosen. */
    completePick(requestId, media) {
      const pick = picks.get(requestId);
      picks.delete(requestId);
      if (!pick || !media?.url) return false;
      sceneId = pick.sceneId;
      selected = pick.nodeId;
      const item = { kind: pick.target === 'env.panorama' || node()?.type === 'image' ? 'image' : 'model', name: media.name ?? media.url.split('/').pop(), src: media.url, format: media.format };
      const { next, ref } = addFile(item, pick.target);
      history.push(next);
      setRef(pick.target, ref, media.format);
      return true;
    },
    dispose() {
      if (disposed) return;
      disposed = true;
      while (disposers.length) disposers.pop()();
      plan?.dispose();
      gizmo?.dispose();
      viewer?.dispose();
      root.remove();
    },
  };
}
