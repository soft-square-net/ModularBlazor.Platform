// MudTail XR: one scene node → one Three.js object. The object returns at once; files (models, images, panel drawings)
// arrive into it later, unless it was disposed meanwhile.

import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { OBJLoader } from 'three/addons/loaders/OBJLoader.js';
import { STLLoader } from 'three/addons/loaders/STLLoader.js';
import { MeshoptDecoder } from 'three/addons/libs/meshopt_decoder.module.js';
import { resolveRef } from '../schema.js';
import { isSafeAssetUrl } from '../safety.js';
import { panelCanvas, textCanvas } from './textures.js';

const RAD = Math.PI / 180;
/** Node properties that move an object without rebuilding it. */
export const TRANSFORM_KEYS = ['position', 'rotation', 'scale', 'visible', 'name', 'action', 'parent'];

export function applyTransform(object, node) {
  object.position.fromArray(node.position);
  object.rotation.set(node.rotation[0] * RAD, node.rotation[1] * RAD, node.rotation[2] * RAD);
  object.scale.fromArray(node.scale);
  object.visible = node.visible;
  object.name = node.name;
  object.userData.action = node.action;
}

/** Frees the geometry, materials and textures under an object (stops at child nodes, which free their own). */
export function disposeObject(object) {
  object.userData.disposed = true;
  object.traverse((o) => {
    o.geometry?.dispose();
    for (const material of [o.material].flat()) {
      if (!material) continue;
      for (const value of Object.values(material)) if (value?.isTexture) value.dispose();
      material.dispose();
    }
  });
}

function canvasTexture(canvas) {
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  return texture;
}

const flat = (width, height, map, options = {}) => new THREE.Mesh(
  new THREE.PlaneGeometry(width, height),
  new THREE.MeshBasicMaterial({ map, transparent: true, side: THREE.DoubleSide, toneMapped: false, ...options }),
);

const standard = (node) => new THREE.MeshStandardMaterial({
  color: node.color, metalness: node.metalness, roughness: node.roughness, opacity: node.opacity,
  transparent: node.opacity < 1, side: node.type === 'plane' ? THREE.DoubleSide : THREE.FrontSide,
});

const PRIMITIVES = {
  box: () => new THREE.BoxGeometry(1, 1, 1),
  sphere: () => new THREE.SphereGeometry(0.5, 48, 32),
  plane: () => new THREE.PlaneGeometry(1, 1),
  cylinder: () => new THREE.CylinderGeometry(0.5, 0.5, 1, 48),
};

/** Centres a loaded model on its own origin, standing on it, with its largest side `fit` units (0 = as authored). */
function fitModel(model, fit) {
  if (!fit) return;
  const box = new THREE.Box3().setFromObject(model);
  if (box.isEmpty()) return;
  const size = box.getSize(new THREE.Vector3());
  const scale = fit / (Math.max(size.x, size.y, size.z) || 1);
  const center = box.getCenter(new THREE.Vector3());
  model.scale.multiplyScalar(scale);
  model.position.sub(center).multiplyScalar(scale);
  model.position.y += (size.y * scale) / 2;
}

async function loadModel(url, format) {
  if (format === 'obj') return { scene: await new OBJLoader().loadAsync(url) };
  if (format === 'stl') {
    const geometry = await new STLLoader().loadAsync(url);
    geometry.computeVertexNormals();
    return { scene: new THREE.Mesh(geometry, new THREE.MeshStandardMaterial({ color: '#b0bec5', metalness: 0.2, roughness: 0.5 })) };
  }
  const loader = new GLTFLoader();
  loader.setMeshoptDecoder(MeshoptDecoder);
  return loader.loadAsync(url);
}

function hotspot(node) {
  const group = new THREE.Group();
  const r = node.size;
  const overlay = { toneMapped: false, depthTest: false, transparent: true };
  const dot = new THREE.Mesh(new THREE.CircleGeometry(r * 0.42, 32), new THREE.MeshBasicMaterial({ color: node.color, ...overlay }));
  const ring = new THREE.Mesh(new THREE.RingGeometry(r * 0.62, r * 0.8, 40), new THREE.MeshBasicMaterial({ color: '#ffffff', side: THREE.DoubleSide, ...overlay }));
  const target = new THREE.Mesh(new THREE.CircleGeometry(r * 1.1, 24), new THREE.MeshBasicMaterial({ opacity: 0, depthWrite: false, ...overlay }));
  const badge = new THREE.Group();
  badge.add(target, dot, ring);
  dot.renderOrder = ring.renderOrder = 10;
  badge.userData.billboard = true;
  badge.userData.pulse = ring;
  group.add(badge);
  if (node.label) {
    const label = textCanvas({ text: node.label, color: '#ffffff', background: 'rgba(17,24,39,.82)', size: r * 0.62 });
    const mesh = flat(label.width, label.height, canvasTexture(label.canvas), { depthTest: false });
    mesh.position.y = -r * 1.35 - label.height / 2 + r * 0.4;
    mesh.renderOrder = 11;
    badge.add(mesh);
  }
  return group;
}

/**
 * ctx: { project, onLoad(node, object), onError(node, error), track(promise) }.
 * Returns a Group (userData.nodeId) holding the node's own content in userData.content.
 */
export function buildNode(node, ctx) {
  const object = new THREE.Group();
  object.userData.nodeId = node.id;
  const content = new THREE.Group();
  content.userData.ownerId = node.id;
  object.userData.content = content;
  object.add(content);
  applyTransform(object, node);
  const gone = () => content.userData.disposed;
  const later = (work) => ctx.track(work.then(() => { if (!gone()) ctx.onLoad(node, object); }).catch((error) => { if (!gone()) ctx.onError(node, error); }));
  const url = () => {
    const value = resolveRef(ctx.project, node.src);
    if (!isSafeAssetUrl(value)) throw new Error(value ? 'This address is not allowed.' : 'No file chosen.');
    return value;
  };
  const placeholder = (w = 1, h = 1) => new THREE.Mesh(new THREE.BoxGeometry(w, h, 0.05), new THREE.MeshBasicMaterial({ color: '#64748b', wireframe: true }));

  if (PRIMITIVES[node.type]) {
    const mesh = new THREE.Mesh(PRIMITIVES[node.type](), standard(node));
    mesh.castShadow = node.opacity > 0.5;
    mesh.receiveShadow = true;
    content.add(mesh);
  } else if (node.type === 'text') {
    const t = textCanvas(node);
    content.add(flat(t.width, t.height, canvasTexture(t.canvas)));
    content.userData.billboard = node.billboard;
  } else if (node.type === 'hotspot') {
    content.add(hotspot(node));
  } else if (node.type === 'panel') {
    content.userData.billboard = node.billboard;
    later(panelCanvas(node).then((canvas) => { if (!gone()) content.add(flat(node.width, node.height, canvasTexture(canvas))); }));
  } else if (node.type === 'image') {
    const hold = placeholder(node.width, node.width * 0.66);
    content.add(hold);
    later((async () => {
      const texture = await new THREE.TextureLoader().loadAsync(url());
      if (gone()) return texture.dispose();
      texture.colorSpace = THREE.SRGBColorSpace;
      const { width = 1, height = 1 } = texture.image;
      content.remove(hold);
      disposeObject(hold);
      content.add(flat(node.width, node.width * (height / width), texture, { side: node.doubleSided ? THREE.DoubleSide : THREE.FrontSide }));
      return null;
    })());
  } else if (node.type === 'model') {
    const hold = placeholder();
    content.add(hold);
    later((async () => {
      const loaded = await loadModel(url(), node.format);
      content.remove(hold);
      disposeObject(hold);
      if (gone()) return disposeObject(loaded.scene);
      loaded.scene.traverse((o) => { if (o.isMesh) { o.castShadow = true; o.receiveShadow = true; } });
      fitModel(loaded.scene, node.fit);
      content.add(loaded.scene);
      if (loaded.animations?.length) {
        const mixer = new THREE.AnimationMixer(loaded.scene);
        for (const clip of loaded.animations) mixer.clipAction(clip).play();
        content.userData.mixer = mixer;
      }
      return null;
    })());
  }
  return object;
}
