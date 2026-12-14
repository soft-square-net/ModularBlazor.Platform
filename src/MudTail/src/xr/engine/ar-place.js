// MudTail XR: a piece of furniture at its real size in the room, through a phone's AR. Tap the floor to put it there.

import * as THREE from 'three';
import { phoneRenderer } from './ar-measure.js';
import { buildPiece } from './building.js';

/** Runs on a session already granted. onState({ aiming, placed }); onEnd() once. Returns { turn(), done() }. */
export async function startPlace({ session, piece, onState, onEnd, createRenderer = phoneRenderer }) {
  const renderer = createRenderer();
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera();
  const ring = new THREE.Mesh(new THREE.RingGeometry(0.08, 0.1, 32).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: 0xffd54f }));
  const model = buildPiece({ ...piece, position: [0, 0], rotation: 0 });
  const light = new THREE.HemisphereLight(0xffffff, 0x666666, 2.2);
  ring.visible = model.visible = false;
  scene.add(light, ring, model);

  let source = null;
  let aim = null;
  let eye = null;
  let ended = false;
  let last = '';
  const report = () => {
    const state = { aiming: !!aim, placed: model.visible };
    const key = JSON.stringify(state);
    if (key !== last) { last = key; onState?.(state); }
  };

  const select = () => {
    if (!aim) return;
    model.position.fromArray(aim);
    // Its front (+z) towards whoever placed it.
    if (eye && !model.visible) model.rotation.y = Math.atan2(eye[0] - aim[0], eye[2] - aim[2]);
    model.visible = true;
    report();
  };

  const end = () => {
    if (ended) return;
    ended = true;
    renderer.setAnimationLoop(null);
    source?.cancel?.();
    scene.traverse((o) => { o.geometry?.dispose(); o.material?.dispose(); });
    renderer.dispose();
    onEnd?.();
  };
  const stop = () => session.end().catch(() => {});

  session.addEventListener('end', end, { once: true });
  session.addEventListener('select', select);
  try {
    const space = await session.requestReferenceSpace('viewer');
    source = await session.requestHitTestSource({ space });
    await renderer.xr.setSession(session);
  } catch (error) {
    await stop();
    end();
    throw error;
  }

  renderer.setAnimationLoop((time, frame) => {
    if (!frame) return;
    const reference = renderer.xr.getReferenceSpace();
    const hit = frame.getHitTestResults(source)[0]?.getPose(reference)?.transform.matrix;
    aim = hit && hit[5] > 0.9 ? [hit[12], hit[13], hit[14]] : null;
    const view = frame.getViewerPose(reference)?.transform.matrix;
    if (view) eye = [view[12], view[13], view[14]];
    ring.visible = !!aim;
    if (aim) ring.position.fromArray(aim);
    report();
    renderer.render(scene, camera);
  });
  report();

  return { turn() { model.rotation.y += Math.PI / 4; }, done: stop, model };
}
