// MudTail XR: the player. A scene document in a 3D view with orbit / walk / fly / look, hotspots that jump between
// scenes, and VR and AR where the browser has WebXR. Three.js loads only when a player comes near the screen.
//
//   createXrPlayer(host, options, emit, deps) → handle
//
// options:
//   scene        the scene document (object or JSON text)    sceneSrc   or a URL that serves it
//   sceneId      the scene to open (default: the document's start)
//   controls     true (default): the toolbar                 xr         true (default): offer VR / AR
//   openLinks    true (default): a link hotspot opens a new tab; false leaves it to the 'link' event
//   lazy         true (default): load Three.js and the files when the player nears the viewport
// Events (emit): ready, scenechange { sceneId, title }, activate { nodeId, action }, link { url },
//   xr { kind, active }, error { message }.

import { normalizeProject, resolveRef, CAMERA_MODES } from './schema.js';
import { sceneOf } from './model.js';
import { isSafeLinkUrl, sanitizeHtml } from './safety.js';
import { button, esc, translator, viewerError } from './ui.js';

/** Makes a fetched document's relative file addresses relative to where the document came from. */
export function rebaseRefs(project, baseUrl) {
  const rebase = (ref) => (!ref || ref.startsWith('asset:') || /^[a-z][a-z0-9+.-]*:/i.test(ref) ? ref : new URL(ref, baseUrl).href);
  return {
    ...project,
    assets: project.assets.map((a) => ({ ...a, src: rebase(a.src) })),
    scenes: project.scenes.map((s) => ({
      ...s,
      environment: { ...s.environment, panorama: rebase(s.environment.panorama) },
      nodes: s.nodes.map((n) => (n.src ? { ...n, src: rebase(n.src) } : n)),
      ...(s.building ? { building: { ...s.building, levels: s.building.levels.map((l) => (l.underlay ? { ...l, underlay: { ...l.underlay, src: rebase(l.underlay.src) } } : l)) } } : {}),
    })),
  };
}

export function createXrPlayer(host, options = {}, emit = () => {}, deps = {}) {
  const t = translator(deps);
  const opts = { controls: true, xr: true, openLinks: true, lazy: true, ...options };
  const disposers = [];
  const on = (el, type, fn, o) => { el.addEventListener(type, fn, o); disposers.push(() => el.removeEventListener(type, fn, o)); };

  const modeLabel = { orbit: t('xr.mode.orbit', {}, 'Orbit'), walk: t('xr.mode.walk', {}, 'Walk'), fly: t('xr.mode.fly', {}, 'Fly'), look: t('xr.mode.look', {}, 'Look around') };

  const root = document.createElement('div');
  root.className = 'mud-xr mud-xr--player';
  root.tabIndex = 0;
  root.setAttribute('role', 'group');
  root.setAttribute('aria-label', t('xr.label', {}, '3D and XR player. Drag to look, W A S D or arrows to move in walk and fly modes.'));
  root.innerHTML = `
    <div class="mud-xr__stage"></div>
    <div class="mud-xr__overlay">
      <div class="mud-xr__top">
        <strong class="mud-xr__title"></strong>
        <label class="mud-xr__field" hidden><span class="mud-xr__sr">${esc(t('xr.scene', {}, 'Scene'))}</span><select data-scenes class="mud-xr__select"></select></label>
        <label class="mud-xr__field" hidden><span class="mud-xr__sr">${esc(t('xr.floor', {}, 'Floor'))}</span><select data-floors class="mud-xr__select"></select></label>
        <span class="mud-xr__spacer"></span>
        <label class="mud-xr__field" hidden><span class="mud-xr__sr">${esc(t('xr.goto', {}, 'Hotspots'))}</span><select data-spots class="mud-xr__select"></select></label>
      </div>
      <div class="mud-xr__card" role="dialog" aria-modal="false" hidden>
        <div class="mud-xr__card-head"><strong></strong>${button('close', 'close', t('xr.close', {}, 'Close'), { iconOnly: true })}</div>
        <div class="mud-xr__card-body"></div>
      </div>
      <div class="mud-xr__message" role="status"></div>
      <div class="mud-xr__bar" role="toolbar" aria-label="${esc(t('xr.controls', {}, 'View controls'))}">
        <span class="mud-xr__group" data-modes>${CAMERA_MODES.map((m) => button(`mode:${m}`, m, modeLabel[m], { iconOnly: true, extra: 'aria-pressed="false"' })).join('')}</span>
        ${button('reset', 'reset', t('xr.reset', {}, 'Reset view'), { iconOnly: true })}
        ${button('fullscreen', 'fullscreen', t('xr.fullscreen', {}, 'Full screen'), { iconOnly: true })}
        <span class="mud-xr__spacer"></span>
        ${button('vr', null, t('xr.enterVr', {}, 'Enter VR'), { extra: 'hidden' })}
        ${button('ar', null, t('xr.enterAr', {}, 'View in AR'), { extra: 'hidden' })}
        ${button('exit', 'close', t('xr.exit', {}, 'Exit'), { extra: 'hidden' })}
      </div>
    </div>
    <div class="mud-xr__fade" hidden></div>`;
  if (!opts.controls) root.querySelector('.mud-xr__overlay').classList.add('is-bare');
  host.append(root);

  const $ = (sel) => root.querySelector(sel);
  const stage = $('.mud-xr__stage');
  const overlay = $('.mud-xr__overlay');
  const card = $('.mud-xr__card');
  const message = $('.mud-xr__message');
  const scenes = $('[data-scenes]');
  const spots = $('[data-spots]');
  const floors = $('[data-floors]');

  let viewer = null;
  let project = null;
  let sceneId = null;
  let disposed = false;

  const say = (text, kind = '') => { message.textContent = text; message.dataset.kind = kind; };
  const fail = (text) => { say(text, 'error'); emit('error', { message: text }); };

  function paintMode(mode) {
    for (const b of root.querySelectorAll('[data-modes] [data-act]')) b.setAttribute('aria-pressed', String(b.dataset.act === `mode:${mode}`));
  }

  function paintScene() {
    const scene = sceneOf(project, sceneId);
    $('.mud-xr__title').textContent = project.title;
    scenes.innerHTML = project.scenes.map((s) => `<option value="${esc(s.id)}" ${s.id === scene.id ? 'selected' : ''}>${esc(s.title)}</option>`).join('');
    scenes.closest('label').hidden = project.scenes.length < 2;
    const levels = scene.building?.levels ?? [];
    floors.innerHTML = `<option value="">${esc(t('xr.allFloors', {}, 'All floors'))}</option>${levels.map((l) => `<option value="${esc(l.id)}">${esc(l.name)}</option>`).join('')}`;
    floors.closest('label').hidden = levels.length < 2;
    // Hotspots as a list too, so they can be used from the keyboard and a screen reader.
    const actionable = scene.nodes.filter((n) => n.visible && (n.action || n.type === 'panel'));
    spots.innerHTML = `<option value="">${esc(t('xr.goto', {}, 'Hotspots'))} (${actionable.length})</option>${actionable.map((n) => `<option value="${esc(n.id)}">${esc(n.label || n.name)}</option>`).join('')}`;
    spots.closest('label').hidden = !actionable.length;
  }

  function closeCard() {
    if (card.hidden) return false;
    card.hidden = true;
    card.querySelector('.mud-xr__card-body').replaceChildren();
    root.focus({ preventScroll: true });
    return true;
  }

  function openCard(title, fill) {
    card.hidden = false;
    card.querySelector('strong').textContent = title;
    card.setAttribute('aria-label', title);
    fill(card.querySelector('.mud-xr__card-body'));
    card.querySelector('button').focus({ preventScroll: true });
  }

  function gotoScene(id) {
    if (!viewer || !project.scenes.some((s) => s.id === id)) return false;
    closeCard();
    sceneId = id;
    const fade = $('.mud-xr__fade');
    fade.hidden = false;
    viewer.sync(project, id);
    paintScene();
    viewer.whenIdle().then(() => { fade.hidden = true; });
    const { title } = sceneOf(project, id);
    say(t('xr.arrived', { title }, 'Scene: {title}'), 'quiet');
    emit('scenechange', { sceneId: id, title });
    return true;
  }

  function perform({ node, action }) {
    emit('activate', { nodeId: node.id, action });
    if (action.type === 'scene') gotoScene(action.target);
    else if (action.type === 'teleport') viewer.teleport(action.position);
    else if (action.type === 'info') {
      if (viewer.presenting) viewer.showCard(action);
      else openCard(action.title || node.name, (body) => { body.textContent = action.text; body.style.whiteSpace = 'pre-line'; });
    } else if (action.type === 'panel') {
      if (!viewer.presenting) openCard(node.name, (body) => { body.style.whiteSpace = ''; body.innerHTML = sanitizeHtml(node.html); });
    } else if (action.type === 'url' && isSafeLinkUrl(action.url)) {
      emit('link', { url: action.url });
      if (opts.openLinks && !viewer.presenting) globalThis.open(action.url, '_blank', 'noopener,noreferrer');
    }
  }

  function step(delta) {
    const i = project.scenes.findIndex((s) => s.id === sceneId);
    gotoScene(project.scenes[(i + delta + project.scenes.length) % project.scenes.length].id);
  }

  function onViewer(name, payload) {
    if (name === 'activate') perform(payload);
    else if (name === 'mode') paintMode(payload.mode);
    else if (name === 'error') { say(viewerError(t, payload), 'error'); emit('error', payload); }
    else if (name === 'pad') { if (payload.button === 'nextScene') step(1); else if (payload.button === 'prevScene') step(-1); else if (payload.button === 'back') closeCard(); }
    else if (name === 'placed') say('', '');
    else if (name === 'xr') {
      $('[data-act="exit"]').hidden = !payload.active;
      $('[data-modes]').hidden = payload.active;
      say(payload.active && payload.kind === 'ar' ? t('xr.placeHint', {}, 'Point at a surface, then tap to place the scene.') : '', 'quiet');
      emit('xr', payload);
    }
  }

  async function readProject(input) {
    if (input.scene !== undefined) return normalizeProject(input.scene);
    if (!input.sceneSrc) throw new Error('No scene: pass scene or sceneSrc.');
    const url = new URL(input.sceneSrc, document.baseURI).href;
    const res = await fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } });
    if (!res.ok) throw new Error(`scene ${res.status}`);
    return rebaseRefs(normalizeProject(await res.json()), url);
  }

  async function start() {
    say(t('xr.loading', {}, 'Loading the 3D view…'));
    let engine;
    [engine, project] = await Promise.all([deps.loadViewer ? deps.loadViewer() : import('./engine/viewer.js'), readProject(opts)]);
    if (disposed) return;
    try {
      viewer = engine.createViewer(stage, { keyTarget: root, overlay, onEvent: onViewer });
    } catch (error) {
      console.warn('[MudTail XR]', error);
      throw new Error(t('xr.noWebgl', {}, 'This browser cannot show 3D (WebGL is not available).'));
    }
    sceneId = sceneOf(project, opts.sceneId ?? project.start).id;
    viewer.sync(project, sceneId);
    paintScene();
    say('');
    if (opts.xr) {
      const [vr, ar] = await Promise.all([viewer.supports('vr'), viewer.supports('ar')]);
      if (disposed) return;
      $('[data-act="vr"]').hidden = !vr;
      $('[data-act="ar"]').hidden = !ar;
    }
    await viewer.whenIdle();
    if (!disposed) emit('ready', { sceneId, scenes: project.scenes.map((s) => ({ id: s.id, title: s.title })) });
  }

  // Load now, or once the player is near the screen.
  let begin;
  const ready = new Promise((resolve, reject) => {
    begin = () => { begin = null; start().then(resolve, (error) => { if (!disposed) fail(error.message); reject(error); }); };
  });
  ready.catch(() => {});
  if (opts.lazy && globalThis.IntersectionObserver) {
    const near = new IntersectionObserver(([entry]) => { if (entry.isIntersecting) { near.disconnect(); begin?.(); } }, { rootMargin: '200px' });
    near.observe(root);
    disposers.push(() => near.disconnect());
  } else begin();

  const enter = (kind) => viewer?.startXR(kind).catch((error) => fail(t('xr.startFailed', { message: error.message }, 'Could not start the XR session: {message}')));

  function toggleFullscreen() {
    if (document.fullscreenElement) document.exitFullscreen?.();
    else root.requestFullscreen?.();
  }

  on(root, 'click', (e) => {
    const act = e.target.closest('[data-act]')?.dataset.act;
    if (!act) return;
    if (act === 'close') closeCard();
    else if (act === 'fullscreen') toggleFullscreen();
    else if (!viewer) return;
    else if (act.startsWith('mode:')) viewer.setMode(act.slice(5));
    else if (act === 'reset') viewer.resetView();
    else if (act === 'vr' || act === 'ar') enter(act);
    else if (act === 'exit') viewer.endXR();
  });
  on(scenes, 'change', () => gotoScene(scenes.value));
  on(floors, 'change', () => viewer?.setLevel(floors.value || null));
  on(spots, 'change', () => { if (spots.value) viewer.activate(spots.value); spots.value = ''; });
  on(root, 'keydown', (e) => {
    if (e.ctrlKey || e.metaKey || e.altKey || e.target.closest('input, textarea, select')) return;
    if (e.key === 'Escape' && closeCard()) return e.preventDefault();
    if (!viewer || e.target.closest('button')) return undefined;
    const act = { KeyR: () => viewer.resetView(), KeyF: toggleFullscreen, Enter: () => viewer.activateAtCentre(), BracketRight: () => step(1), BracketLeft: () => step(-1) }[e.code];
    if (act) { e.preventDefault(); act(); }
    return undefined;
  });

  return {
    ready,
    gotoScene: (id) => ready.then(() => gotoScene(id)),
    setMode: (mode) => ready.then(() => viewer.setMode(mode)),
    resetView: () => viewer?.resetView(),
    /** Shows a building up to this floor and stands the walker on it (null: all floors). */
    setLevel: (levelId) => ready.then(() => { floors.value = levelId ?? ''; viewer.setLevel(levelId); }),
    activate: (nodeId) => viewer?.activate(nodeId),
    /** Replaces the document: { scene } or { sceneSrc }, and optionally sceneId. */
    load: (next) => ready.catch(() => {}).then(async () => {
      const loaded = await readProject(next);
      if (disposed || !viewer) return;
      closeCard();
      project = loaded;
      sceneId = sceneOf(project, next.sceneId ?? project.start).id;
      viewer.sync(project, sceneId, { resetCamera: true });
      paintScene();
      say('');
    }),
    getScene: () => project,
    getState: () => ({ sceneId, mode: viewer?.mode ?? null, presenting: viewer?.presenting ?? false, fileUrl: (ref) => resolveRef(project, ref) }),
    enterVR: () => enter('vr'),
    enterAR: () => enter('ar'),
    exitXR: () => viewer?.endXR(),
    dispose() {
      if (disposed) return;
      disposed = true;
      while (disposers.length) disposers.pop()();
      viewer?.dispose();
      root.remove();
    },
  };
}
