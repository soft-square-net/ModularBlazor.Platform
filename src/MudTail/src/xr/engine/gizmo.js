// MudTail XR: the Designer's move / rotate / scale handles and the box around the selection. Kept apart from the viewer
// so the player does not carry TransformControls.

import * as THREE from 'three';
import { TransformControls } from 'three/addons/controls/TransformControls.js';

const DEG = 180 / Math.PI;
const round = (v) => Math.round(v * 1000) / 1000;

export function createGizmo(viewer, { onChange }) {
  const controls = new TransformControls(viewer.camera, viewer.canvas);
  controls.setSize(0.85);
  const helper = controls.getHelper();
  viewer.scene.add(helper);
  const box = new THREE.BoxHelper(undefined, 0x40c4ff);
  box.visible = false;
  viewer.scene.add(box);
  let selected = null;

  controls.addEventListener('dragging-changed', (e) => {
    viewer.orbit.enabled = !e.value && viewer.mode === 'orbit';
    // The pointerup that ends a drag must not count as a click in the view.
    if (e.value) viewer.suppressPick = true;
    else setTimeout(() => { viewer.suppressPick = false; }, 0);
  });
  controls.addEventListener('mouseUp', () => {
    const o = controls.object;
    if (!o || !selected) return;
    onChange(selected, {
      position: o.position.toArray().map(round),
      rotation: [round(o.rotation.x * DEG), round(o.rotation.y * DEG), round(o.rotation.z * DEG)],
      scale: o.scale.toArray().map(round),
    });
  });

  const stop = viewer.onFrame(() => { if (box.visible) box.update(); });

  function detach() {
    selected = null;
    controls.detach();
    box.visible = false;
  }

  return {
    attach(nodeId, { locked = false } = {}) {
      const object = nodeId && viewer.objectFor(nodeId);
      if (!object) return detach();
      selected = nodeId;
      if (locked) controls.detach(); else controls.attach(object);
      box.setFromObject(object);
      box.visible = true;
      return undefined;
    },
    detach,
    setMode: (mode) => controls.setMode(mode),
    set snap(on) {
      controls.setTranslationSnap(on ? 0.25 : null);
      controls.setRotationSnap(on ? THREE.MathUtils.degToRad(15) : null);
      controls.setScaleSnap(on ? 0.1 : null);
    },
    dispose() {
      stop();
      detach();
      viewer.scene.remove(helper, box);
      controls.dispose();
      box.geometry.dispose();
      box.material.dispose();
    },
  };
}
