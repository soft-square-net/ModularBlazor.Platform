// MudTail XR: the 3D view of a scene document: rendering, the environment, getting around (orbit, walk, fly, look with
// mouse, keyboard, touch and gamepad), picking, and WebXR (VR with controllers and teleport, AR with hit-test
// placement). The player and the Designer both sit on it; the toolbar and panels are theirs.

import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { resolveRef } from '../schema.js';
import { sceneOf } from '../model.js';
import { keysToInput, moveStep, readGamepad, snapTurn, teleportArc } from '../movement.js';
import { isSafeAssetUrl } from '../safety.js';
import { buildBuilding } from './building.js';
import { TRANSFORM_KEYS, applyTransform, buildNode, disposeObject } from './builders.js';
import { textCanvas } from './textures.js';

const RAD = Math.PI / 180;
const MOVE_CODES = new Set(['KeyW', 'KeyA', 'KeyS', 'KeyD', 'KeyQ', 'KeyE', 'KeyC', 'Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'ShiftLeft', 'ShiftRight']);

const contentKey = (node) => JSON.stringify(node, (k, v) => (TRANSFORM_KEYS.includes(k) && k !== 'name' ? undefined : v));

/**
 * options: { keyTarget, overlay, editing, onEvent(name, payload) }.
 * Throws when the browser has no WebGL.
 */
export function createViewer(host, { keyTarget = host, overlay = null, editing = false, onEvent = () => {} } = {}) {
  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(globalThis.devicePixelRatio || 1, 2));
  renderer.shadowMap.enabled = true;
  renderer.toneMapping = THREE.NeutralToneMapping;
  renderer.xr.enabled = true;
  const canvas = renderer.domElement;
  canvas.className = 'mud-xr__canvas';
  canvas.setAttribute('aria-hidden', 'true');
  host.prepend(canvas);

  const scene = new THREE.Scene();
  const rig = new THREE.Group();
  const camera = new THREE.PerspectiveCamera(60, 16 / 9, 0.05, 2000);
  camera.rotation.order = 'YXZ';
  rig.add(camera);
  const contentRoot = new THREE.Group();
  const envRoot = new THREE.Group();
  scene.add(rig, contentRoot, envRoot);

  const hemi = new THREE.HemisphereLight('#ffffff', '#56606b', 1);
  const sun = new THREE.DirectionalLight('#ffffff', 2);
  sun.shadow.mapSize.set(1024, 1024);
  sun.shadow.camera.left = sun.shadow.camera.bottom = -15;
  sun.shadow.camera.right = sun.shadow.camera.top = 15;
  sun.shadow.normalBias = 0.02;
  envRoot.add(hemi, sun);

  const pmrem = new THREE.PMREMGenerator(renderer);
  const room = new RoomEnvironment();
  const roomMap = pmrem.fromScene(room, 0.04).texture;
  room.dispose?.();
  pmrem.dispose();

  const orbit = new OrbitControls(camera, canvas);
  orbit.enableDamping = true;
  orbit.maxPolarAngle = Math.PI * 0.495;

  const entries = new Map(); // nodeId -> { object, key }
  const pending = new Set();
  const disposers = [];
  const listen = (el, type, fn, options) => { el.addEventListener(type, fn, options); disposers.push(() => el.removeEventListener(type, fn, options)); };

  let project = null;
  let current = null; // the scene being shown
  let mode = 'orbit';
  let ground = null;
  let panorama = null;
  let envKey = '';
  let disposed = false;
  let floorY = 0; // height of the floor being walked on
  let editingNow = editing;
  let suppressPick = false;
  let navigationEnabled = true;
  const frameHooks = new Set();

  // ───────── environment ─────────

  function setPanorama(texture) {
    panorama?.dispose();
    panorama = texture;
  }

  function background() {
    const env = current.environment;
    scene.background = panorama ?? new THREE.Color(env.background);
    scene.backgroundRotation.set(0, env.panoramaRotation * RAD, 0);
    scene.environment = panorama ?? roomMap;
    scene.environmentRotation.set(0, panorama ? env.panoramaRotation * RAD : 0, 0);
    scene.environmentIntensity = panorama ? 0.8 : 0.35;
  }

  function applyEnvironment() {
    const env = current.environment;
    const url = resolveRef(project, env.panorama);
    const key = JSON.stringify([env, url.length, url.slice(0, 80), url.slice(-40)]);
    if (key === envKey) return;
    envKey = key;
    renderer.toneMappingExposure = env.exposure;

    if (ground) { envRoot.remove(ground); disposeObject(ground); ground = null; }
    if (env.ground.visible) {
      ground = new THREE.Group();
      const disc = new THREE.Mesh(new THREE.CircleGeometry(env.ground.size / 2, 64), new THREE.MeshStandardMaterial({ color: env.ground.color, roughness: 0.95 }));
      disc.rotation.x = -Math.PI / 2;
      disc.position.y = -0.002;
      disc.receiveShadow = true;
      ground.add(disc);
      if (env.ground.grid) {
        const size = Math.floor(env.ground.size * 0.7);
        const grid = new THREE.GridHelper(size, Math.max(1, size), '#90a4ae', '#607d8b');
        grid.material.transparent = true;
        grid.material.opacity = 0.35;
        ground.add(grid);
      }
      envRoot.add(ground);
    }

    hemi.color.set(env.ambient.color);
    hemi.intensity = env.ambient.intensity;
    sun.color.set(env.sun.color);
    sun.intensity = env.sun.intensity;
    sun.castShadow = env.sun.shadows;
    const az = env.sun.azimuth * RAD;
    const el = env.sun.elevation * RAD;
    sun.position.set(Math.sin(az) * Math.cos(el) * 20, Math.sin(el) * 20, Math.cos(az) * Math.cos(el) * 20);

    if (!url || !isSafeAssetUrl(url)) setPanorama(null);
    else if (panorama?.userData.url !== url) {
      setPanorama(null);
      const wanted = envKey;
      track(new THREE.TextureLoader().loadAsync(url).then((texture) => {
        if (disposed || wanted !== envKey) return texture.dispose();
        texture.mapping = THREE.EquirectangularReflectionMapping;
        texture.colorSpace = THREE.SRGBColorSpace;
        texture.userData.url = url;
        setPanorama(texture);
        if (!renderer.xr.isPresenting || xrKind !== 'ar') background();
        return null;
      }).catch(() => onEvent('error', { code: 'panorama', message: 'The panorama could not be loaded.' })));
    }
    background();
  }

  // ───────── building ─────────

  let building = null; // the Three.js group of the scene's building
  let buildingKey = '';
  let levelId = null; // show floors up to this one (null: all)

  function dropBuilding() {
    if (!building) return;
    disposeObject(building);
    building.removeFromParent();
    building = null;
    buildingKey = '';
  }

  /** Hides the floors above the chosen one and returns the height of the floor to stand on. */
  function showLevels() {
    let floor = 0;
    let above = false;
    for (const group of building?.children ?? []) {
      group.visible = !above;
      if (group.userData.levelId === levelId) { floor = group.userData.floor; above = true; }
    }
    return floor;
  }

  function syncBuilding() {
    const data = current.building;
    // The traced drawing is not part of the 3D view, and its data URL would make a long key.
    const key = data ? JSON.stringify(data, (k, v) => (k === 'underlay' ? undefined : v)) : '';
    if (key === buildingKey) return;
    dropBuilding();
    if (!data) return;
    building = buildBuilding(data, { resolve: (ref) => resolveRef(project, ref) });
    buildingKey = key;
    contentRoot.add(building);
    floorY = showLevels();
  }

  function setLevel(id) {
    levelId = id;
    floorY = showLevels();
    if (mode === 'walk' && current) camera.position.y = floorY + current.camera.eyeHeight;
  }

  // ───────── nodes ─────────

  function track(promise) {
    pending.add(promise);
    promise.finally(() => pending.delete(promise));
    return promise;
  }

  const buildContext = () => ({
    project,
    track,
    onLoad: (node) => onEvent('nodeloaded', { nodeId: node.id }),
    onError: (node, error) => onEvent('error', { code: 'load', nodeId: node.id, name: node.name, message: `${node.name}: ${error?.message ?? 'could not be loaded'}` }),
  });

  function dropContent(entry) {
    const content = entry.object.userData.content;
    disposeObject(content);
    entry.object.remove(content);
  }

  function clearNodes() {
    for (const entry of entries.values()) { dropContent(entry); entry.object.removeFromParent(); }
    entries.clear();
  }

  function syncNodes() {
    const wanted = new Set(current.nodes.map((n) => n.id));
    for (const node of current.nodes) {
      const key = contentKey(node);
      const entry = entries.get(node.id);
      if (!entry) entries.set(node.id, { object: buildNode(node, buildContext()), key });
      else if (entry.key !== key) {
        dropContent(entry);
        const fresh = buildNode(node, buildContext());
        entry.object.userData.content = fresh.userData.content;
        entry.object.add(fresh.userData.content);
        entry.key = key;
      }
    }
    for (const node of current.nodes) {
      const { object } = entries.get(node.id);
      applyTransform(object, node);
      const parent = (node.parent && entries.get(node.parent)?.object) || contentRoot;
      if (object.parent !== parent) parent.add(object);
    }
    for (const [id, entry] of entries) {
      if (wanted.has(id)) continue;
      dropContent(entry);
      entry.object.removeFromParent();
      entries.delete(id);
    }
  }

  /** Shows a scene of a document. A different scene also moves the camera to that scene's start. */
  function sync(nextProject, sceneId, { resetCamera } = {}) {
    project = nextProject;
    const next = sceneOf(project, sceneId);
    const changed = current?.id !== next.id;
    if (changed) { clearNodes(); dropBuilding(); hideCard(); levelId = null; floorY = 0; }
    current = next;
    applyEnvironment();
    syncBuilding();
    syncNodes();
    if (resetCamera ?? changed) resetView();
  }

  // ───────── camera and movement ─────────

  const keys = new Set();
  const stick = { x: 0, y: 0 };
  let padState = {};
  let turnArmed = true;

  function lookFrom(position, target) {
    camera.position.fromArray(position);
    camera.lookAt(new THREE.Vector3().fromArray(target));
    orbit.target.fromArray(target);
  }

  function setMode(next) {
    mode = next;
    keys.clear();
    orbit.enabled = mode === 'orbit' && navigationEnabled;
    if (mode === 'orbit') {
      const forward = camera.getWorldDirection(new THREE.Vector3());
      const distance = Math.max(2, camera.position.distanceTo(new THREE.Vector3().fromArray(current?.camera.target ?? [0, 1, 0])));
      orbit.target.copy(camera.position).addScaledVector(forward, distance);
      orbit.update();
    } else if (mode === 'walk' && current) {
      camera.position.y = floorY + current.camera.eyeHeight;
      camera.rotation.z = 0;
    }
    stickEl.hidden = !(mode === 'walk' || mode === 'fly') || !navigationEnabled;
    onEvent('mode', { mode });
  }

  function resetView() {
    const view = current.camera;
    camera.fov = 60;
    camera.updateProjectionMatrix();
    lookFrom(view.position, view.target);
    setMode(view.mode);
  }

  /** Moves the viewer to a point on the floor (a teleport action). */
  function teleport(position) {
    if (renderer.xr.isPresenting) {
      const head = camera.getWorldPosition(new THREE.Vector3());
      rig.position.x += position[0] - head.x;
      rig.position.z += position[2] - head.z;
      rig.position.y = position[1] + floorOffset;
      return;
    }
    const delta = new THREE.Vector3(position[0] - camera.position.x, position[1] + current.camera.eyeHeight - camera.position.y, position[2] - camera.position.z);
    camera.position.add(delta);
    orbit.target.add(delta);
  }

  function move(input, dt) {
    const speed = (current.camera.speed) * (input.run ? 2.2 : 1);
    camera.position.add(new THREE.Vector3().fromArray(moveStep(input, { yaw: camera.rotation.y, pitch: camera.rotation.x, speed, dt, mode })));
    if (mode === 'walk') camera.position.y = floorY + current.camera.eyeHeight;
  }

  function turn(dYaw, dPitch) {
    camera.rotation.y += dYaw;
    camera.rotation.x = Math.max(-1.5, Math.min(1.5, camera.rotation.x + dPitch));
  }

  function desktopFrame(dt) {
    const pad = [...(globalThis.navigator?.getGamepads?.() ?? [])].find(Boolean);
    const gp = pad && !editingNow ? readGamepad(pad) : null;
    if (gp) {
      for (const [name, down] of Object.entries(gp.buttons)) {
        if (down && !padState[name]) {
          if (name === 'activate') activateAtCentre();
          else if (name === 'reset') resetView();
          else onEvent('pad', { button: name });
        }
      }
      padState = gp.buttons;
    }
    if (mode === 'orbit') {
      if (gp && (gp.lookX || gp.lookY || gp.forward)) {
        const offset = camera.position.clone().sub(orbit.target);
        const s = new THREE.Spherical().setFromVector3(offset);
        s.theta -= gp.lookX * dt * 2;
        s.phi = Math.max(0.05, Math.min(orbit.maxPolarAngle, s.phi - gp.lookY * dt * 1.5));
        s.radius = Math.max(0.3, s.radius * (1 - gp.forward * dt));
        camera.position.copy(orbit.target).add(offset.setFromSpherical(s));
      }
      orbit.update();
      return;
    }
    if (gp) turn(-gp.lookX * dt * 2.2, -gp.lookY * dt * 1.6);
    if (mode === 'look' || !navigationEnabled) return;
    const k = keysToInput(keys);
    const input = {
      forward: k.forward + (-stick.y) + (gp?.forward ?? 0),
      strafe: k.strafe + stick.x + (gp?.strafe ?? 0),
      up: k.up,
      run: k.run,
    };
    if (input.forward || input.strafe || input.up) move(input, dt);
  }

  // ───────── picking ─────────

  const raycaster = new THREE.Raycaster();

  function nodeIdOf(object) {
    for (let o = object; o && o !== contentRoot; o = o.parent) if (o.userData.nodeId) return o.userData.nodeId;
    return null;
  }

  const shown = (object) => { for (let o = object; o; o = o.parent) if (!o.visible) return false; return true; };

  /** The nearest node along the current ray; hotspots are drawn on top, so they win over what is in front of them. */
  function intersect() {
    const hits = raycaster.intersectObject(contentRoot, true).filter((h) => h.object.isMesh && shown(h.object));
    const found = hits.map((h) => ({ nodeId: nodeIdOf(h.object), point: h.point, distance: h.distance })).filter((h) => h.nodeId);
    return found.find((h) => current.nodes.find((n) => n.id === h.nodeId)?.type === 'hotspot') ?? found[0] ?? null;
  }

  /** What activating a node does: its action, or (for a panel) opening it as readable HTML. */
  const actionOf = (nodeId) => {
    const node = current?.nodes.find((n) => n.id === nodeId);
    return node?.action ?? (node?.type === 'panel' ? { type: 'panel' } : null);
  };

  function rayFromPointer(event) {
    const rect = canvas.getBoundingClientRect();
    const point = new THREE.Vector2(((event.clientX - rect.left) / rect.width) * 2 - 1, -((event.clientY - rect.top) / rect.height) * 2 + 1);
    camera.updateMatrixWorld();
    raycaster.setFromCamera(point, camera);
  }

  function activate(nodeId) {
    const node = current.nodes.find((n) => n.id === nodeId);
    const action = actionOf(nodeId);
    if (action) onEvent('activate', { node, action });
  }

  function activateAtCentre() {
    camera.updateMatrixWorld();
    raycaster.setFromCamera(new THREE.Vector2(0, 0), camera);
    const hit = intersect();
    if (hit) activate(hit.nodeId);
  }

  /** The world point under the pointer (on a node or the floor), or 5 units along the ray. */
  function pointAt(event) {
    rayFromPointer(event);
    const hit = intersect();
    const solid = building && raycaster.intersectObject(building, true).find((h) => shown(h.object));
    if (solid && (!hit || solid.distance < hit.distance)) return solid.point.toArray();
    if (hit) return hit.point.toArray();
    const floor = raycaster.ray.intersectPlane(new THREE.Plane(new THREE.Vector3(0, 1, 0), 0), new THREE.Vector3());
    if (floor && current.environment.ground.visible && floor.distanceTo(camera.position) < 40) return floor.toArray();
    return raycaster.ray.at(5, new THREE.Vector3()).toArray();
  }

  let down = null;
  listen(canvas, 'pointerdown', (e) => {
    keyTarget.focus?.({ preventScroll: true });
    if (e.button !== 0) return;
    down = { x: e.clientX, y: e.clientY, lastX: e.clientX, lastY: e.clientY, moved: false, id: e.pointerId };
    if (mode !== 'orbit') canvas.setPointerCapture?.(e.pointerId);
  });
  listen(canvas, 'pointermove', (e) => {
    if (down && down.id === e.pointerId) {
      if (Math.hypot(e.clientX - down.x, e.clientY - down.y) > 6) down.moved = true;
      if (mode !== 'orbit' && navigationEnabled && down.moved) {
        const k = 0.0028 * (camera.fov / 60);
        turn((e.clientX - down.lastX) * k, (e.clientY - down.lastY) * k);
      }
      down.lastX = e.clientX;
      down.lastY = e.clientY;
      return;
    }
    if (!current || editingNow || e.pointerType === 'touch') return;
    rayFromPointer(e);
    const hit = intersect();
    canvas.style.cursor = hit && actionOf(hit.nodeId) ? 'pointer' : '';
  });
  listen(canvas, 'pointerup', (e) => {
    const start = down;
    down = null;
    if (!start || start.moved || suppressPick || !current) return;
    rayFromPointer(e);
    const hit = intersect();
    if (editingNow) onEvent('pick', { nodeId: hit?.nodeId ?? null, event: e });
    else if (hit) activate(hit.nodeId);
  });
  listen(canvas, 'pointercancel', () => { down = null; });
  listen(canvas, 'wheel', (e) => {
    if (mode === 'orbit' || !navigationEnabled) return;
    e.preventDefault();
    camera.fov = Math.max(25, Math.min(85, camera.fov + Math.sign(e.deltaY) * 3));
    camera.updateProjectionMatrix();
  }, { passive: false });

  listen(keyTarget, 'keydown', (e) => {
    if (e.ctrlKey || e.metaKey || e.altKey || e.target.closest?.('input, textarea, select, button')) return;
    if (mode === 'orbit' || !MOVE_CODES.has(e.code) || !navigationEnabled) return;
    keys.add(e.code);
    e.preventDefault();
  });
  listen(keyTarget, 'keyup', (e) => keys.delete(e.code));
  listen(keyTarget, 'focusout', (e) => { if (!keyTarget.contains(e.relatedTarget)) keys.clear(); });
  listen(window, 'blur', () => keys.clear());

  // The touch joystick (walk and fly).
  const stickEl = document.createElement('div');
  stickEl.className = 'mud-xr__stick';
  stickEl.setAttribute('aria-hidden', 'true');
  stickEl.hidden = true;
  stickEl.innerHTML = '<span></span>';
  host.append(stickEl);
  const moveStick = (e) => {
    const rect = stickEl.getBoundingClientRect();
    const radius = rect.width / 2;
    let x = (e.clientX - rect.left - radius) / radius;
    let y = (e.clientY - rect.top - radius) / radius;
    const length = Math.hypot(x, y);
    if (length > 1) { x /= length; y /= length; }
    stick.x = x;
    stick.y = y;
    stickEl.firstChild.style.transform = `translate(${x * radius * 0.6}px, ${y * radius * 0.6}px)`;
  };
  const releaseStick = () => { stick.x = stick.y = 0; stickEl.firstChild.style.transform = ''; };
  listen(stickEl, 'pointerdown', (e) => { stickEl.setPointerCapture(e.pointerId); moveStick(e); e.preventDefault(); });
  listen(stickEl, 'pointermove', (e) => { if (stickEl.hasPointerCapture(e.pointerId)) moveStick(e); });
  listen(stickEl, 'pointerup', releaseStick);
  listen(stickEl, 'pointercancel', releaseStick);

  // ───────── info card (the headset's popup) ─────────

  let card = null;
  function hideCard() {
    if (!card) return false;
    scene.remove(card);
    disposeObject(card);
    card = null;
    return true;
  }

  function showCard({ title = '', text = '' }) {
    hideCard();
    const drawn = textCanvas({ text: [title, text].filter(Boolean).join('\n\n'), color: '#111827', background: '#ffffff', size: 0.06 });
    const texture = new THREE.CanvasTexture(drawn.canvas);
    texture.colorSpace = THREE.SRGBColorSpace;
    card = new THREE.Mesh(new THREE.PlaneGeometry(drawn.width, drawn.height), new THREE.MeshBasicMaterial({ map: texture, toneMapped: false, depthTest: false }));
    card.renderOrder = 20;
    const head = camera.getWorldPosition(new THREE.Vector3());
    const forward = camera.getWorldDirection(new THREE.Vector3()).setY(0).normalize();
    card.position.copy(head).addScaledVector(forward, 1.4);
    card.lookAt(head);
    scene.add(card);
  }

  // ───────── WebXR ─────────

  let xrKind = null;
  let session = null;
  let floorOffset = 0;
  let hitSource = null;
  let placed = true;
  let saved = null;

  const reticle = new THREE.Mesh(new THREE.RingGeometry(0.08, 0.1, 40).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: '#ffffff' }));
  reticle.matrixAutoUpdate = false;
  reticle.visible = false;
  scene.add(reticle);

  const arcGeometry = new THREE.BufferGeometry();
  const arc = new THREE.Line(arcGeometry, new THREE.LineBasicMaterial({ color: '#40c4ff' }));
  const landing = new THREE.Mesh(new THREE.RingGeometry(0.2, 0.26, 40).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: '#40c4ff' }));
  arc.visible = landing.visible = false;
  arc.frustumCulled = false;
  scene.add(arc, landing);
  let landingPoint = null;

  function controllerRay(controller) {
    controller.updateMatrixWorld();
    raycaster.ray.origin.setFromMatrixPosition(controller.matrixWorld);
    raycaster.ray.direction.set(0, 0, -1).applyQuaternion(controller.getWorldQuaternion(new THREE.Quaternion()));
  }

  const controllers = [0, 1].map((i) => {
    const controller = renderer.xr.getController(i);
    const line = new THREE.Line(new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3(0, 0, -5)]), new THREE.LineBasicMaterial({ transparent: true, opacity: 0.6 }));
    line.visible = false;
    controller.add(line);
    rig.add(controller);
    listen3(controller, 'connected', (e) => { line.visible = e.data.targetRayMode === 'tracked-pointer'; });
    listen3(controller, 'disconnected', () => { line.visible = false; controller.userData.selecting = false; });
    listen3(controller, 'selectstart', () => { controller.userData.selecting = true; });
    listen3(controller, 'selectend', () => {
      if (!controller.userData.selecting) return;
      controller.userData.selecting = false;
      xrSelect(controller);
    });
    return controller;
  });

  function listen3(target, type, fn) {
    target.addEventListener(type, fn);
    disposers.push(() => target.removeEventListener(type, fn));
  }

  function xrSelect(controller) {
    if (!current) return;
    if (xrKind === 'ar' && !placed) { if (reticle.visible) place(new THREE.Vector3().setFromMatrixPosition(reticle.matrix)); return; }
    if (hideCard()) return;
    controllerRay(controller);
    const hit = intersect();
    if (hit && actionOf(hit.nodeId) && actionOf(hit.nodeId).type !== 'panel') activate(hit.nodeId);
    else if (xrKind === 'vr' && landingPoint) teleport(landingPoint);
    arc.visible = landing.visible = false;
    landingPoint = null;
  }

  /** AR: puts the scene's content on a real surface, shrunk to fit a room when it is large. */
  function place(point) {
    contentRoot.position.set(0, 0, 0);
    contentRoot.scale.setScalar(1);
    contentRoot.updateMatrixWorld(true);
    const box = new THREE.Box3().setFromObject(contentRoot);
    const size = box.isEmpty() ? new THREE.Vector3(1, 1, 1) : box.getSize(new THREE.Vector3());
    const scale = Math.min(1, 1.2 / Math.max(size.x, size.z, 0.01));
    const center = box.isEmpty() ? new THREE.Vector3() : box.getCenter(new THREE.Vector3());
    contentRoot.scale.setScalar(scale);
    contentRoot.position.set(point.x - center.x * scale, point.y, point.z - center.z * scale);
    contentRoot.visible = true;
    placed = true;
    reticle.visible = false;
    onEvent('placed', { scale });
  }

  async function supports(kind) {
    try { return !!(await globalThis.navigator?.xr?.isSessionSupported(`immersive-${kind}`)); } catch { return false; }
  }

  async function startXR(kind) {
    if (session) return;
    const init = { optionalFeatures: ['local-floor', 'bounded-floor', 'hand-tracking', 'hit-test'] };
    if (kind === 'ar' && overlay) { init.optionalFeatures.push('dom-overlay'); init.domOverlay = { root: overlay }; }
    session = await navigator.xr.requestSession(`immersive-${kind}`, init);
    xrKind = kind;
    saved = { position: camera.position.clone(), quaternion: camera.quaternion.clone(), target: orbit.target.clone(), mode };
    orbit.enabled = false;
    stickEl.hidden = true;
    const hasFloor = !session.enabledFeatures || session.enabledFeatures.includes('local-floor');
    renderer.xr.setReferenceSpaceType(hasFloor ? 'local-floor' : 'local');
    floorOffset = hasFloor ? 0 : current.camera.eyeHeight;
    const yaw = camera.rotation.y;
    rig.position.set(camera.position.x, floorOffset, camera.position.z);
    rig.rotation.set(0, yaw, 0);
    camera.position.set(0, 0, 0);
    camera.rotation.set(0, 0, 0);
    session.addEventListener('end', endedXR, { once: true });
    try {
      await renderer.xr.setSession(session);
    } catch (error) {
      await session.end().catch(() => {});
      throw error;
    }
    if (kind === 'ar') {
      rig.position.set(0, floorOffset, 0);
      rig.rotation.set(0, 0, 0);
      scene.background = null;
      envRoot.children.forEach((c) => { if (c === ground) c.visible = false; });
      placed = false;
      contentRoot.visible = false;
      try {
        const space = await session.requestReferenceSpace('viewer');
        hitSource = await session.requestHitTestSource({ space });
      } catch { place(new THREE.Vector3(0, 0, -1.5)); }
    }
    startLoop();
    onEvent('xr', { kind, active: true });
  }

  function endedXR() {
    const kind = xrKind;
    session = null;
    xrKind = null;
    hitSource?.cancel?.();
    hitSource = null;
    placed = true;
    reticle.visible = arc.visible = landing.visible = false;
    hideCard();
    rig.position.set(0, 0, 0);
    rig.rotation.set(0, 0, 0);
    contentRoot.position.set(0, 0, 0);
    contentRoot.scale.setScalar(1);
    contentRoot.visible = true;
    if (disposed) return;
    if (ground) ground.visible = true;
    background();
    camera.position.copy(saved.position);
    camera.quaternion.copy(saved.quaternion);
    orbit.target.copy(saved.target);
    mode = saved.mode;
    orbit.enabled = mode === 'orbit';
    stickEl.hidden = !(mode === 'walk' || mode === 'fly');
    resize();
    onEvent('xr', { kind, active: false });
  }

  function xrFrame(dt, frame) {
    if (xrKind === 'ar') {
      if (!placed && hitSource && frame) {
        const result = frame.getHitTestResults(hitSource)[0];
        const pose = result?.getPose(renderer.xr.getReferenceSpace());
        reticle.visible = !!pose;
        if (pose) {
          reticle.matrix.fromArray(pose.transform.matrix);
          reticle.matrix.premultiply(rig.matrixWorld);
        }
      }
      return;
    }
    for (const source of session.inputSources) {
      const axes = source.gamepad?.axes;
      if (!axes) continue;
      const x = axes[2] ?? axes[0] ?? 0;
      const y = axes[3] ?? axes[1] ?? 0;
      if (source.handedness === 'left') {
        const input = readGamepad({ axes: [x, y] });
        if (input.forward || input.strafe) {
          const look = camera.getWorldDirection(new THREE.Vector3());
          const yaw = Math.atan2(-look.x, -look.z);
          rig.position.add(new THREE.Vector3().fromArray(moveStep(input, { yaw, speed: current.camera.speed, dt, mode: 'walk' })));
        }
      } else {
        const result = snapTurn(x, turnArmed);
        turnArmed = result.armed;
        if (result.turn) {
          const head = camera.getWorldPosition(new THREE.Vector3());
          const angle = -result.turn * 30 * RAD;
          rig.position.sub(head).applyAxisAngle(new THREE.Vector3(0, 1, 0), angle).add(head);
          rig.rotation.y += angle;
        }
      }
    }
    const aiming = controllers.find((c) => c.userData.selecting);
    arc.visible = landing.visible = false;
    landingPoint = null;
    if (!aiming) return;
    controllerRay(aiming);
    const over = intersect();
    if (over && actionOf(over.nodeId)) return;
    const result = teleportArc(raycaster.ray.origin.toArray(), raycaster.ray.direction.toArray(), { floor: rig.position.y - floorOffset });
    arcGeometry.setFromPoints(result.points.map((p) => new THREE.Vector3().fromArray(p)));
    arc.visible = true;
    if (result.hit) {
      landingPoint = result.hit;
      landing.position.fromArray(result.hit);
      landing.visible = true;
    }
  }

  // ───────── loop and size ─────────

  const clock = new THREE.Timer();
  const facing = new THREE.Quaternion();
  const parentQuaternion = new THREE.Quaternion();
  let elapsed = 0;
  let visible = true;
  let running = false;

  function frame(time, xr) {
    clock.update(time);
    const dt = Math.min(0.1, clock.getDelta());
    elapsed += dt;
    if (current) {
      if (renderer.xr.isPresenting) xrFrame(dt, xr);
      else desktopFrame(dt);
      camera.getWorldQuaternion(facing);
      const still = globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
      contentRoot.traverse((o) => {
        if (o.userData.billboard) o.quaternion.copy(o.parent.getWorldQuaternion(parentQuaternion).invert().multiply(facing));
        if (o.userData.pulse) o.userData.pulse.scale.setScalar(still ? 1 : 1 + Math.sin(elapsed * 3) * 0.08);
        o.userData.mixer?.update(dt);
      });
    }
    for (const hook of frameHooks) hook(dt);
    renderer.render(scene, camera);
  }

  function startLoop() {
    if (running || disposed) return;
    running = true;
    clock.reset();
    renderer.setAnimationLoop(frame);
  }

  function stopLoop() {
    running = false;
    renderer.setAnimationLoop(null);
  }

  function resize() {
    if (renderer.xr.isPresenting) return;
    const width = host.clientWidth;
    const height = host.clientHeight;
    if (!width || !height) return;
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
    renderer.render(scene, camera);
  }

  const resizer = new ResizeObserver(resize);
  resizer.observe(host);
  // A player scrolled out of view does not draw.
  const watcher = new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting;
    if (visible) startLoop(); else if (!renderer.xr.isPresenting) stopLoop();
  });
  watcher.observe(host);
  resize();
  startLoop();

  return {
    canvas,
    scene,
    camera,
    orbit,
    get mode() { return mode; },
    get sceneId() { return current?.id ?? null; },
    get presenting() { return renderer.xr.isPresenting; },
    sync,
    setMode,
    setLevel,
    resetView: () => current && resetView(),
    teleport,
    showCard,
    activate,
    activateAtCentre,
    pointAt,
    supports,
    startXR,
    endXR: () => session?.end(),
    objectFor: (nodeId) => entries.get(nodeId)?.object ?? null,
    /** The camera as a scene's start view. */
    pose() {
      const forward = camera.getWorldDirection(new THREE.Vector3());
      const target = mode === 'orbit' ? orbit.target : camera.position.clone().addScaledVector(forward, 4);
      const round = (v) => v.toArray().map((n) => Math.round(n * 1000) / 1000);
      return { position: round(camera.position), target: round(target), mode };
    },
    /** A point in front of the camera, for adding things where they can be seen. */
    dropPoint() {
      const point = mode === 'orbit' ? orbit.target.clone() : camera.position.clone().addScaledVector(camera.getWorldDirection(new THREE.Vector3()), 3);
      return point.toArray().map((n) => Math.round(n * 100) / 100);
    },
    /** Frames a node in the view. */
    focus(nodeId) {
      const object = entries.get(nodeId)?.object;
      if (!object) return;
      const box = new THREE.Box3().setFromObject(object);
      const center = box.isEmpty() ? object.getWorldPosition(new THREE.Vector3()) : box.getCenter(new THREE.Vector3());
      const size = box.isEmpty() ? 1 : Math.max(1, box.getSize(new THREE.Vector3()).length());
      const back = camera.position.clone().sub(center).normalize();
      camera.position.copy(center).addScaledVector(back, size * 1.8);
      camera.lookAt(center);
      orbit.target.copy(center);
    },
    setEditing(value) {
      editingNow = value;
      canvas.style.cursor = '';
    },
    set suppressPick(value) { suppressPick = value; },
    setNavigation(value) {
      navigationEnabled = value;
      orbit.enabled = value && mode === 'orbit';
    },
    onFrame(hook) { frameHooks.add(hook); return () => frameHooks.delete(hook); },
    /** Resolves when the files asked for so far have arrived (or failed). */
    whenIdle: () => Promise.allSettled([...pending]).then(() => {}),
    dispose() {
      if (disposed) return;
      disposed = true;
      session?.end().catch(() => {});
      stopLoop();
      resizer.disconnect();
      watcher.disconnect();
      while (disposers.length) disposers.pop()();
      orbit.dispose();
      clearNodes();
      dropBuilding();
      if (ground) disposeObject(ground);
      setPanorama(null);
      roomMap.dispose();
      for (const o of [reticle, arc, landing, ...controllers]) disposeObject(o);
      sun.shadow.map?.dispose();
      renderer.dispose();
      renderer.forceContextLoss();
      canvas.remove();
      stickEl.remove();
    },
  };
}
