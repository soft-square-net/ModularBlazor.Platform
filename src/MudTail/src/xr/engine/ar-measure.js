// MudTail XR: the AR session that measures a room. It draws a ring where the phone points at the floor, a dot and a line
// for each corner tapped, and reports what it has; the page draws the words and buttons over the camera.

import * as THREE from 'three';
import { createMeasurement } from '../building/measure.js';

export function phoneRenderer() {
  const renderer = new THREE.WebGLRenderer({ alpha: true, antialias: true });
  renderer.xr.enabled = true;
  renderer.xr.setReferenceSpaceType('local-floor');
  return renderer;
}

/**
 * Runs on a session already granted. onState({ count, corners, ceiling, aiming, note }) when something changes;
 * onEnd(result) once, with { corners, ceiling } or null when cancelled or fewer than three corners were tapped.
 * Returns { undo(), done(), cancel() }.
 */
export async function startMeasure({ session, onState, onEnd, createRenderer = phoneRenderer }) {
  const measurement = createMeasurement();
  const renderer = createRenderer();
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera();
  const paint = new THREE.MeshBasicMaterial({ color: 0xffd54f });
  const ring = new THREE.Mesh(new THREE.RingGeometry(0.05, 0.07, 32).rotateX(-Math.PI / 2), paint);
  const dot = new THREE.SphereGeometry(0.025, 16, 8);
  const dots = new THREE.Group();
  const outline = new THREE.Line(new THREE.BufferGeometry(), new THREE.LineBasicMaterial({ color: 0xffd54f }));
  outline.frustumCulled = false;
  ring.visible = false;
  scene.add(ring, dots, outline);

  let source = null;
  let aim = null;
  let eye = null;
  let forward = null;
  let note = '';
  let cancelled = false;
  let ended = false;
  let last = '';

  const report = () => {
    const state = { count: measurement.corners.length, corners: measurement.corners, ceiling: measurement.ceiling, aiming: !!aim, note };
    const key = JSON.stringify(state);
    if (key !== last) { last = key; onState?.(state); }
  };

  function redraw() {
    dots.clear();
    const points = measurement.points.map((p) => new THREE.Vector3().fromArray(p));
    for (const p of points) {
      const mark = new THREE.Mesh(dot, paint);
      mark.position.copy(p);
      dots.add(mark);
    }
    outline.geometry.dispose();
    outline.geometry = new THREE.BufferGeometry().setFromPoints(points.length > 2 ? [...points, points[0]] : points);
  }

  const select = () => {
    note = '';
    if (measurement.corners.length > 2 && forward?.[1] > 0.1) {
      if (!measurement.aimCeiling(eye, forward)) note = 'ceiling';
    } else if (aim) {
      if (measurement.addCorner(aim) === 'raised') note = 'raised';
      redraw();
    }
    report();
  };

  const end = () => {
    if (ended) return;
    ended = true;
    renderer.setAnimationLoop(null);
    source?.cancel?.();
    dot.dispose();
    ring.geometry.dispose();
    outline.geometry.dispose();
    renderer.dispose();
    const { corners, ceiling } = measurement;
    onEnd?.(cancelled || corners.length < 3 ? null : { corners, ceiling });
  };
  const stop = () => session.end().catch(() => {});

  session.addEventListener('end', end, { once: true });
  session.addEventListener('select', select);
  try {
    const space = await session.requestReferenceSpace('viewer');
    source = await session.requestHitTestSource({ space });
    await renderer.xr.setSession(session);
  } catch (error) {
    cancelled = true;
    await stop();
    end();
    throw error;
  }

  renderer.setAnimationLoop((time, frame) => {
    if (!frame) return;
    const reference = renderer.xr.getReferenceSpace();
    const hit = frame.getHitTestResults(source)[0]?.getPose(reference)?.transform.matrix;
    // Only surfaces facing up: a wall or a ceiling is not a place for a floor corner.
    aim = hit && hit[5] > 0.9 ? [hit[12], hit[13], hit[14]] : null;
    const view = frame.getViewerPose(reference)?.transform.matrix;
    if (view) { eye = [view[12], view[13], view[14]]; forward = [-view[8], -view[9], -view[10]]; }
    ring.visible = !!aim;
    if (aim) ring.position.fromArray(aim);
    report();
    renderer.render(scene, camera);
  });
  report();

  return {
    undo() { note = ''; measurement.undo(); redraw(); report(); },
    done: stop,
    cancel() { cancelled = true; stop(); },
  };
}
