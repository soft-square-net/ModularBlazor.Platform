// MudTail XR: a building → Three.js: one group per level with floors, walls, door frames, windows and
// furniture. No ceilings, so the
// plan can be seen from above.

import * as THREE from 'three';
import { MATERIALS, catalogItem, partsOf } from '../building/furniture.js';
import { distance, placedOpenings, wallJoints, wallPieces } from '../building/geometry.js';
import { picturePieces } from '../building/photo-wall.js';
import { elevations, roomsOf } from '../building/model.js';

const UP = -Math.PI / 2;

const shapeOf = (points) => new THREE.Shape(points.map(([x, z]) => new THREE.Vector2(x, -z)));

function prism(polygon, y0, y1) {
  const geometry = new THREE.ExtrudeGeometry(shapeOf(polygon), { depth: y1 - y0, bevelEnabled: false });
  geometry.rotateX(UP);
  geometry.translate(0, y0, 0);
  return geometry;
}

function add(group, geometry, material, shadows = true) {
  const mesh = new THREE.Mesh(geometry, material);
  mesh.castShadow = mesh.receiveShadow = shadows;
  group.add(mesh);
  return mesh;
}

/** A box lying along a wall: `from`…`to` metres from the wall's start, `depth` across it. */
function alongWall(wall, from, to, y0, y1, depth) {
  const length = distance(wall.a, wall.b);
  const d = [(wall.b[0] - wall.a[0]) / length, (wall.b[1] - wall.a[1]) / length];
  const geometry = new THREE.BoxGeometry(to - from, y1 - y0, depth);
  geometry.rotateY(-Math.atan2(d[1], d[0]));
  geometry.translate(wall.a[0] + d[0] * (from + to) / 2, (y0 + y1) / 2, wall.a[1] + d[1] * (from + to) / 2);
  return geometry;
}

const standard = (color, extra = {}) => new THREE.MeshStandardMaterial({ color, roughness: 0.85, metalness: 0, ...extra });

/** A piece of furniture as a group at its plan place; `paint(name)` gives the material of a part. */
export function buildPiece(placed, paint = (name) => standard(MATERIALS[name] ?? name, name === 'glass' ? { transparent: true, opacity: 0.3, depthWrite: false } : {})) {
  const piece = new THREE.Group();
  piece.userData.furnitureId = placed.id;
  piece.position.set(placed.position[0], 0, placed.position[1]);
  piece.rotation.y = -THREE.MathUtils.degToRad(placed.rotation); // the plan turns clockwise
  const color = placed.color ?? catalogItem(placed.item).color;
  for (const part of partsOf(placed)) {
    const geometry = part.shape === 'cylinder' ? new THREE.CylinderGeometry(part.w / 2, part.w / 2, part.h, 24) : new THREE.BoxGeometry(part.w, part.h, part.d);
    geometry.translate(part.x, part.y + part.h / 2, part.z);
    add(piece, geometry, paint(part.material === 'main' ? color : part.material), part.material !== 'glass');
  }
  return piece;
}

/** The parts of a wall's picture as flat faces looking into the room. */
function pictureGeometry(picture, pieces) {
  const length = distance(picture.a, picture.b);
  const d = [(picture.b[0] - picture.a[0]) / length, (picture.b[1] - picture.a[1]) / length];
  const positions = [];
  const uvs = [];
  for (const { from, to, y0, y1 } of pieces) {
    for (const [x, y] of [[from, y0], [to, y0], [to, y1], [from, y0], [to, y1], [from, y1]]) {
      positions.push(picture.a[0] + d[0] * x, y, picture.a[1] + d[1] * x);
      uvs.push(x / length, y / picture.height);
    }
  }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
  geometry.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
  return geometry;
}

/** Returns a Group whose children are the levels (userData.levelId, userData.floor = height of the floor). */
export function buildBuilding(building, { resolve } = {}) {
  const root = new THREE.Group();
  const heights = elevations(building);
  const material = standard;
  const walls = material('#e9e6e1');
  const floor = material('#b8a488', { side: THREE.DoubleSide });
  const frame = material('#8d6e63', { roughness: 0.6 });
  const glass = material('#9fd3f5', { transparent: true, opacity: 0.3, roughness: 0.1, depthWrite: false });
  const tints = new Map(building.apartments.map((a) => [a.id, material(new THREE.Color('#b8a488').lerp(new THREE.Color(a.color), 0.35), { side: THREE.DoubleSide })]));

  // One material per colour, shared by every piece that uses it.
  const paints = new Map([['glass', glass]]);
  const paint = (name) => {
    if (!paints.has(name)) paints.set(name, material(MATERIALS[name] ?? name, { roughness: name === 'metal' ? 0.45 : 0.8 }));
    return paints.get(name);
  };

  for (const level of building.levels) {
    const group = new THREE.Group();
    group.userData.levelId = level.id;
    group.userData.floor = heights.get(level.id);
    group.position.y = group.userData.floor;
    root.add(group);

    for (const room of roomsOf(level)) {
      const shape = shapeOf(room.points);
      shape.holes = room.holes.map((h) => new THREE.Path(h.map(([x, z]) => new THREE.Vector2(x, -z))));
      const geometry = new THREE.ShapeGeometry(shape);
      geometry.rotateX(UP);
      geometry.translate(0, 0.012, 0); // above the ground and its grid
      add(group, geometry, tints.get(room.apartment) ?? floor).castShadow = false;
    }

    const joints = wallJoints(level.walls);
    for (const wall of level.walls) {
      for (const piece of wallPieces(wall, joints.get(wall.id), level.openings, level.height)) add(group, prism(piece.polygon, piece.y0, piece.y1), walls);
      for (const o of placedOpenings(wall, level.openings, level.height)) {
        const bar = 0.05;
        const top = o.sill + o.height;
        const depth = wall.thickness + 0.02;
        add(group, alongWall(wall, o.from, o.from + bar, o.sill, top, depth), frame);
        add(group, alongWall(wall, o.to - bar, o.to, o.sill, top, depth), frame);
        add(group, alongWall(wall, o.from + bar, o.to - bar, top - bar, top, depth), frame);
        if (o.type === 'window') {
          add(group, alongWall(wall, o.from + bar, o.to - bar, o.sill, o.sill + bar, depth), frame);
          add(group, alongWall(wall, o.from + bar, o.to - bar, o.sill + bar, top - bar, 0.02), glass, false);
        }
      }
    }
    for (const placed of level.furniture ?? []) group.add(buildPiece(placed, paint));
    for (const picture of level.photos ?? []) {
      const url = resolve?.(picture.src);
      const pieces = url ? picturePieces(picture, level) : [];
      if (!pieces.length) continue;
      const map = new THREE.TextureLoader().load(url);
      map.colorSpace = THREE.SRGBColorSpace;
      // The photo already holds the room's light.
      add(group, pictureGeometry(picture, pieces), new THREE.MeshBasicMaterial({ map, toneMapped: false }), false);
    }
  }
  return root;
}
