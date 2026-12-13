import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import full from './plugin.js';
import player from './player-plugin.js';
import { XR_CSS, XR_PLAYER_CSS } from './styles.js';
import { XR_PLAYER_AR, XR_AR } from './messages.ar.js';
import { emptyProject, normalizeProject, resolveRef, validateProject } from './schema.js';
import * as model from './model.js';
import { deadzone, moveStep, keysToInput, readGamepad, snapTurn, teleportArc } from './movement.js';
import { isSafeAssetUrl, isSafeLinkUrl } from './safety.js';
import { buildEmbedHtml, inlineAssets, inlineGltf } from './export.js';
import { rebaseRefs } from './player.js';
import { fieldPatch } from './designer/inspector.js';
import { readFiles } from './designer/files.js';

const near = (a, b, eps = 1e-9) => assert.ok(a.every((v, i) => Math.abs(v - b[i]) < eps), `${a} != ${b}`);

test('the two editions are one plugin; the player edition has no Designer', () => {
  assert.equal(player.name, 'xr');
  assert.equal(full.name, player.name);
  assert.deepEqual(Object.keys(player.components), ['xr-player']);
  assert.deepEqual(Object.keys(full.components).sort(), ['xr-designer', 'xr-player']);
  assert.ok(XR_CSS.startsWith(XR_PLAYER_CSS));
  assert.ok(!player.styles.includes('.mud-xrd'));
});

test('Three.js is only ever imported dynamically by the plugin', () => {
  for (const file of ['plugin.js', 'plugin-core.js', 'player-plugin.js', 'player.js', 'designer/designer.js', 'building/plan-editor.js', 'building/underlay.js', 'model.js', 'schema.js', 'export.js']) {
    const source = readFileSync(new URL(file, import.meta.url), 'utf8');
    assert.doesNotMatch(source, /^import[^\n]*['"](three|[./]+engine\/)/m, file);
  }
});

test('every text key the components use has Arabic', () => {
  const read = (file) => readFileSync(new URL(file, import.meta.url), 'utf8');
  const keys = (source) => [...source.matchAll(/\bt\('(xr\.[\w.]+)'/g)].map((m) => m[1]);
  for (const key of keys(read('player.js'))) assert.ok(XR_PLAYER_AR[key], key);
  for (const key of keys(read('designer/designer.js') + read('designer/inspector.js') + read('building/plan-editor.js'))) assert.ok(XR_AR[key], key);
});

test('a scene document is completed, limited and checked', () => {
  const doc = normalizeProject({
    scenes: [{ id: 'a', nodes: [
      { id: 'x', type: 'box', opacity: 9, color: 'javascript:1', position: [1, 'no', 3], extra: '<script>' },
      { id: 'x', type: 'nonsense', parent: 'missing' },
      { id: 'h', type: 'hotspot', action: { type: 'scene', target: 'nowhere' } },
    ] }],
    start: 'missing',
  });
  const [box, other, spot] = doc.scenes[0].nodes;
  assert.equal(doc.start, 'a');
  assert.equal(box.opacity, 1);
  assert.equal(box.color, '#90caf9');
  assert.deepEqual(box.position, [1, 0, 3]);
  assert.equal(box.extra, undefined);
  assert.notEqual(other.id, 'x');
  assert.equal(other.type, 'group');
  assert.equal(other.parent, null);
  assert.equal(spot.action.target, 'nowhere');
  assert.deepEqual(validateProject(doc).map((p) => p.level), ['error']);
  assert.deepEqual(normalizeProject(JSON.stringify(doc)), doc);
  assert.throws(() => normalizeProject({ type: 'other' }), /Not an XR scene/);
  assert.throws(() => normalizeProject({ type: 'mudtail-xr-scene', version: 2 }), /newer player/);
});

test('parents that make a loop are dropped', () => {
  const doc = normalizeProject({ scenes: [{ nodes: [{ id: 'a', type: 'group', parent: 'b' }, { id: 'b', type: 'group', parent: 'a' }] }] });
  assert.ok(doc.scenes[0].nodes.some((n) => n.parent === null));
});

test('edits make new documents, share assets, and undo and redo', () => {
  let doc = emptyProject();
  const sceneId = doc.scenes[0].id;
  const asset = model.addAsset(doc, { kind: 'image', name: 'a.png', src: 'data:image/png;base64,AA==' });
  doc = asset.project;
  assert.equal(model.addAsset(doc, { kind: 'image', name: 'again.png', src: 'data:image/png;base64,AA==' }).ref, asset.ref);
  const history = model.createHistory(doc, { now: () => 0 });
  const parent = model.addNode(history.present, sceneId, { type: 'group' });
  history.push(parent.project);
  const child = model.addNode(history.present, sceneId, { type: 'image', src: asset.ref, parent: parent.id });
  history.push(child.project);
  assert.equal(child.project.assets[0], doc.assets[0]);
  assert.equal(doc.scenes[0].nodes.length, 0);
  assert.equal(model.reparentNode(history.present, sceneId, parent.id, child.id), history.present);
  const copy = model.duplicateNode(history.present, sceneId, parent.id);
  assert.equal(model.sceneOf(copy.project, sceneId).nodes.length, 4);
  history.push(model.removeNode(history.present, sceneId, parent.id));
  assert.equal(model.sceneOf(history.present, sceneId).nodes.length, 0);
  assert.equal(model.pruneAssets(history.present).assets.length, 0);
  assert.equal(history.undo().scenes[0].nodes.length, 2);
  assert.equal(history.redo().scenes[0].nodes.length, 0);
});

test('quick changes of one field are one undo step', () => {
  let time = 0;
  const history = model.createHistory(0, { now: () => time });
  history.push(1, 'k'); time = 100; history.push(2, 'k'); time = 2000; history.push(3, 'k');
  assert.equal(history.undo(), 2);
  assert.equal(history.undo(), 0);
  assert.equal(history.canUndo, false);
});

test('scenes are added, copied and removed, but never the last one', () => {
  const doc = emptyProject();
  assert.equal(model.removeScene(doc, doc.start), doc);
  const added = model.addScene(doc, { title: 'Two' });
  const removed = model.removeScene(added.project, doc.start);
  assert.equal(removed.start, added.id);
  assert.equal(model.duplicateScene(removed, added.id).project.scenes.length, 2);
});

test('the inspector turns a field into a patch', () => {
  const node = { position: [0, 0, 0], action: { type: 'teleport', position: [1, 2, 3] } };
  assert.deepEqual(fieldPatch('position.1', 5, { node }), { node: { position: [0, 5, 0] } });
  assert.deepEqual(fieldPatch('action.position.2', 9, { node }).node.action.position, [1, 2, 9]);
  assert.deepEqual(fieldPatch('env.sun.azimuth', 10, {}), { scene: { environment: { sun: { azimuth: 10 } } } });
  assert.deepEqual(fieldPatch('project.start', true, { scene: { id: 's1' } }), { project: { start: 's1' } });
  const doc = emptyProject();
  const sun = model.updateScene(doc, doc.start, { environment: { sun: { azimuth: 10 } } }).scenes[0].environment.sun;
  assert.equal(sun.azimuth, 10);
  assert.equal(sun.intensity, doc.scenes[0].environment.sun.intensity);
});

test('movement: dead zone, walking and flying, keys, gamepad, snap turns', () => {
  assert.equal(deadzone(0.1), 0);
  assert.equal(deadzone(-1), -1);
  near(moveStep({ forward: 1 }, { speed: 1, dt: 1 }), [0, 0, -1]);
  near(moveStep({ strafe: 1 }, { speed: 1, dt: 1, yaw: Math.PI / 2 }), [0, 0, -1], 1e-6);
  near(moveStep({ forward: 1 }, { speed: 1, dt: 1, pitch: Math.PI / 2, mode: 'fly' }), [0, 1, 0], 1e-6);
  assert.equal(moveStep({ forward: 1 }, { speed: 1, dt: 1, pitch: 1 })[1], 0);
  assert.ok(Math.abs(Math.hypot(...moveStep({ forward: 1, strafe: 1 }, { speed: 1, dt: 1 })) - 1) < 1e-9);
  assert.deepEqual(keysToInput(new Set(['KeyW', 'KeyD'])), { forward: 1, strafe: 1, up: 0, run: false });
  assert.equal(readGamepad({ axes: [0, -1, 0, 0], buttons: [{ pressed: true }] }).forward, 1);
  assert.deepEqual(snapTurn(0.9, true), { turn: 1, armed: false });
  assert.deepEqual(snapTurn(0.9, false), { turn: 0, armed: false });
  assert.deepEqual(snapTurn(0, false), { turn: 0, armed: true });
});

test('the teleport arc lands on the floor, or nowhere when aimed up', () => {
  const down = teleportArc([0, 1.5, 0], [0, -0.3, -1]);
  assert.ok(down.hit && down.hit[1] === 0 && down.hit[2] < 0);
  assert.equal(teleportArc([0, 1.5, 0], [0, 1, 0], { maxTime: 0.5 }).hit, null);
});

test('only safe addresses are read or opened', () => {
  for (const url of ['a.glb', '/x/y.png', 'https://a.example/m.glb', 'data:image/png;base64,AA==', 'data:model/gltf-binary;base64,AA==', 'blob:https://a/1']) assert.ok(isSafeAssetUrl(url), url);
  for (const url of ['', 'javascript:alert(1)', ' Java\tScript:alert(1)', 'data:text/html,<b>', 'file:///c:/x']) assert.ok(!isSafeAssetUrl(url), url);
  assert.ok(isSafeLinkUrl('mailto:a@example.com'));
  for (const url of ['javascript:x', 'data:text/html,x', 'vbscript:x']) assert.ok(!isSafeLinkUrl(url), url);
});

test('a .gltf is made one file, and says what is missing', async () => {
  const { json, missing } = await inlineGltf({ buffers: [{ uri: 'a.bin' }], images: [{ uri: 'gone.png' }] }, async (uri) => (uri === 'a.bin' ? new Uint8Array([1, 2]) : null));
  assert.equal(json.buffers[0].uri, 'data:application/octet-stream;base64,AQI=');
  assert.deepEqual(missing, ['gone.png']);
});

test('chosen files become scene items', async () => {
  const file = (name, text) => Object.assign(new Blob([text]), { name });
  const { items, problems } = await readFiles([
    file('scene.gltf', JSON.stringify({ buffers: [{ uri: 'scene.bin' }] })), file('scene.bin', 'ab'),
    file('a.png', 'x'), file('p.html', '<p>hi</p>'), file('notes.pdf', 'x'),
  ]);
  assert.deepEqual(items.map((i) => i.kind), ['model', 'image', 'panel']);
  assert.ok(items[0].src.startsWith('data:model/gltf+json;base64,'));
  assert.deepEqual(problems, [{ code: 'unsupported', name: 'notes.pdf' }]);
});

test('export puts files inside the page and cannot be broken out of', async () => {
  const doc = normalizeProject({ title: '</title><script>', assets: [{ id: 'm', kind: 'model', format: 'glb', src: 'm.glb' }],
    scenes: [{ environment: { panorama: 'gone.png' }, nodes: [{ type: 'model', src: 'asset:m' }, { type: 'text', text: '</script><!--' }] }] });
  const fetchImpl = async (url) => (url.endsWith('m.glb') ? { ok: true, arrayBuffer: async () => new Uint8Array([7]).buffer } : { ok: false, status: 404 });
  const { project, failed } = await inlineAssets(doc, { fetchImpl, baseUrl: 'https://a.example/' });
  assert.equal(project.assets[0].src, 'data:model/gltf-binary;base64,Bw==');
  assert.deepEqual(failed, ['gone.png']);
  assert.equal(doc.assets[0].src, 'm.glb');
  const html = buildEmbedHtml({ project, script: 'var a="</script>";', lang: 'ar', dir: 'rtl' });
  assert.equal(html.match(/<\/script>/g).length, 2);
  assert.ok(html.includes('<html lang="ar" dir="rtl">'));
  const json = html.slice(html.indexOf('id="xr-scene">') + 14, html.indexOf('</script>'));
  assert.equal(JSON.parse(json).title, '</title><script>');
});

test('relative files of a fetched scene are relative to the scene', () => {
  const doc = rebaseRefs(normalizeProject({ assets: [{ id: 'a', kind: 'image', src: 'img/a.png' }], scenes: [{ environment: { panorama: 'asset:a' } }] }), 'https://a.example/scenes/1.json');
  assert.equal(doc.assets[0].src, 'https://a.example/scenes/img/a.png');
  assert.equal(resolveRef(doc, doc.scenes[0].environment.panorama), doc.assets[0].src);
});
