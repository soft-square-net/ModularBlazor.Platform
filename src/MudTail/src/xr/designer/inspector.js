// MudTail XR Designer: the property panel as markup, and what a changed field does to the document. No state of its own.
// Every input has data-k, the path it edits: node fields ("position.0", "color", "action.target"), scene fields
// ("scene.title", "env.sun.azimuth", "camera.mode") and the document's ("project.title", "project.start").

import { CAMERA_MODES, ACTION_TYPES, MODEL_FORMATS, resolveRef } from '../schema.js';
import { button, esc, typeName } from '../ui.js';

const row = (label, control) => `<label class="mud-xrd__row"><span>${esc(label)}</span>${control}</label>`;
const text = (k, v, extra = '') => `<input class="mud-xr__input" type="text" data-k="${k}" value="${esc(v)}" ${extra}>`;
const area = (k, v, rows = 4, extra = '') => `<textarea class="mud-xr__input" data-k="${k}" rows="${rows}" ${extra}>${esc(v)}</textarea>`;
const number = (k, v, step = 0.1, min = '', max = '') => `<input class="mud-xr__input" type="number" data-k="${k}" data-num value="${esc(v)}" step="${step}" min="${min}" max="${max}">`;
const range = (k, v, min, max, step) => `<input type="range" data-k="${k}" data-num value="${esc(v)}" min="${min}" max="${max}" step="${step}">`;
const color = (k, v) => `<input type="color" data-k="${k}" value="${esc(v)}">`;
const check = (k, v) => `<input type="checkbox" data-k="${k}" ${v ? 'checked' : ''}>`;
const select = (k, v, options) => `<select class="mud-xr__select" data-k="${k}">${options.map(([value, label]) => `<option value="${esc(value)}" ${value === v ? 'selected' : ''}>${esc(label)}</option>`).join('')}</select>`;
const vector = (k, v, step, label) => `<fieldset class="mud-xrd__vec"><legend>${esc(label)}</legend>${['X', 'Y', 'Z'].map((axis, i) => `<label><span>${axis}</span>${number(`${k}.${i}`, v[i], step)}</label>`).join('')}</fieldset>`;
const section = (title, body) => `<section class="mud-xrd__section"><h3>${esc(title)}</h3>${body}</section>`;

const fileLabel = (project, ref) => {
  if (!ref) return '';
  if (ref.startsWith('asset:')) {
    const asset = project.assets.find((a) => a.id === ref.slice(6));
    return asset ? asset.name : ref;
  }
  return ref;
};

/** A file reference: a URL can be typed; an imported file shows its name. */
function fileField(t, project, k, ref, kind, mediaPicker) {
  const embedded = ref?.startsWith('asset:') && resolveRef(project, ref).startsWith('data:');
  const shownValue = ref?.startsWith('asset:') ? fileLabel(project, ref) : ref;
  return `${row(t('xr.field.file', {}, 'File or URL'), text(k, shownValue, `dir="ltr" data-ref="${esc(ref)}" ${embedded ? 'readonly' : ''} placeholder="https://…"`))}
    <div class="mud-xrd__actions">
      ${button(`choose:${kind}`, 'upload', t('xr.choose', {}, 'Choose file'), { extra: `data-target="${k}"` })}
      ${mediaPicker ? button(`media:${kind}`, 'image', t('xr.library', {}, 'From library'), { extra: `data-target="${k}"` }) : ''}
      ${ref ? button('clearfile', 'trash', t('xr.clear', {}, 'Clear'), { extra: `data-target="${k}"` }) : ''}
    </div>`;
}

function actionFields(t, project, node) {
  const action = node.action ?? { type: 'none' };
  const names = {
    none: t('xr.action.none', {}, 'Nothing'), scene: t('xr.action.scene', {}, 'Go to a scene'), info: t('xr.action.info', {}, 'Show information'),
    url: t('xr.action.url', {}, 'Open a link'), teleport: t('xr.action.teleport', {}, 'Move the viewer'),
  };
  let more = '';
  if (action.type === 'scene') more = row(t('xr.scene', {}, 'Scene'), select('action.target', action.target, [['', '—'], ...project.scenes.map((s) => [s.id, s.title])]));
  else if (action.type === 'info') more = row(t('xr.field.title', {}, 'Title'), text('action.title', action.title, 'dir="auto"')) + row(t('xr.field.text', {}, 'Text'), area('action.text', action.text, 4, 'dir="auto"'));
  else if (action.type === 'url') more = row(t('xr.field.url', {}, 'Address'), text('action.url', action.url, 'dir="ltr" placeholder="https://…"'));
  else if (action.type === 'teleport') more = vector('action.position', action.position, 0.5, t('xr.field.destination', {}, 'Destination')) + button('here', 'walk', t('xr.useHere', {}, 'Use the view’s centre'));
  return section(t('xr.section.action', {}, 'When activated'), row(t('xr.field.action', {}, 'Action'), select('action.type', action.type, ACTION_TYPES.map((a) => [a, names[a]]))) + more);
}

function parentOptions(t, scene, node) {
  const under = new Set([node.id]);
  for (let grew = true; grew;) {
    grew = false;
    for (const n of scene.nodes) if (under.has(n.parent) && !under.has(n.id)) { under.add(n.id); grew = true; }
  }
  return [['', t('xr.parent.root', {}, 'Scene')], ...scene.nodes.filter((n) => !under.has(n.id)).map((n) => [n.id, n.name])];
}

export function nodeInspector(t, project, scene, node, { mediaPicker } = {}) {
  let own = '';
  if (['box', 'sphere', 'plane', 'cylinder'].includes(node.type)) {
    own = row(t('xr.field.color', {}, 'Colour'), color('color', node.color))
      + row(t('xr.field.metalness', {}, 'Metalness'), range('metalness', node.metalness, 0, 1, 0.05))
      + row(t('xr.field.roughness', {}, 'Roughness'), range('roughness', node.roughness, 0, 1, 0.05))
      + row(t('xr.field.opacity', {}, 'Opacity'), range('opacity', node.opacity, 0.05, 1, 0.05));
  } else if (node.type === 'model') {
    own = fileField(t, project, 'src', node.src, 'model', mediaPicker)
      + row(t('xr.field.format', {}, 'Format'), select('format', node.format, MODEL_FORMATS.map((f) => [f, f.toUpperCase()])))
      + row(t('xr.field.fit', {}, 'Fit to size (0 = as authored)'), number('fit', node.fit, 0.25, 0));
  } else if (node.type === 'image') {
    own = fileField(t, project, 'src', node.src, 'image', mediaPicker)
      + row(t('xr.field.width', {}, 'Width'), number('width', node.width, 0.1, 0.05))
      + row(t('xr.field.doubleSided', {}, 'Both sides'), check('doubleSided', node.doubleSided))
      + (node.src ? button('aspano', 'sphere', t('xr.usePanorama', {}, 'Use as 360° panorama')) : '');
  } else if (node.type === 'text') {
    own = row(t('xr.field.text', {}, 'Text'), area('text', node.text, 3, 'dir="auto"'))
      + row(t('xr.field.letterHeight', {}, 'Letter height'), number('size', node.size, 0.05, 0.02))
      + row(t('xr.field.color', {}, 'Colour'), color('color', node.color))
      + row(t('xr.field.backed', {}, 'Background'), check('backed', !!node.background))
      + (node.background ? row(t('xr.field.background', {}, 'Background colour'), color('background', node.background)) : '')
      + row(t('xr.field.billboard', {}, 'Face the viewer'), check('billboard', node.billboard));
  } else if (node.type === 'panel') {
    own = row('HTML', area('html', node.html, 8, 'dir="auto" spellcheck="false"'))
      + row(t('xr.field.width', {}, 'Width'), number('width', node.width, 0.1, 0.1))
      + row(t('xr.field.height', {}, 'Height'), number('height', node.height, 0.1, 0.1))
      + row(t('xr.field.color', {}, 'Colour'), color('color', node.color))
      + row(t('xr.field.background', {}, 'Background colour'), color('background', node.background || '#ffffff'))
      + row(t('xr.field.billboard', {}, 'Face the viewer'), check('billboard', node.billboard));
  } else if (node.type === 'hotspot') {
    own = row(t('xr.field.label', {}, 'Label'), text('label', node.label, 'dir="auto"'))
      + row(t('xr.field.size', {}, 'Size'), number('size', node.size, 0.05, 0.05))
      + row(t('xr.field.color', {}, 'Colour'), color('color', node.color));
  }
  return section(t('xr.section.object', {}, 'Object'),
      row(t('xr.field.name', {}, 'Name'), text('name', node.name, 'dir="auto"'))
      + row(t('xr.field.visible', {}, 'Visible'), check('visible', node.visible))
      + row(t('xr.field.parent', {}, 'Inside'), select('parent', node.parent ?? '', parentOptions(t, scene, node))))
    + section(t('xr.section.transform', {}, 'Transform'),
      vector('position', node.position, 0.1, t('xr.field.position', {}, 'Position'))
      + vector('rotation', node.rotation, 5, t('xr.field.rotation', {}, 'Rotation (°)'))
      + vector('scale', node.scale, 0.1, t('xr.field.scale', {}, 'Scale')))
    + (own ? section(typeName(t, node.type), own) : '')
    + actionFields(t, project, node)
    + `<div class="mud-xrd__actions">${button('duplicate', 'copy', t('xr.duplicate', {}, 'Duplicate'))}${button('delete', 'trash', t('xr.delete', {}, 'Delete'))}</div>`;
}

export function sceneInspector(t, project, scene, { mediaPicker } = {}) {
  const env = scene.environment;
  const modes = { orbit: t('xr.mode.orbit', {}, 'Orbit'), walk: t('xr.mode.walk', {}, 'Walk'), fly: t('xr.mode.fly', {}, 'Fly'), look: t('xr.mode.look', {}, 'Look around') };
  return section(t('xr.section.document', {}, 'Document'),
      row(t('xr.field.title', {}, 'Title'), text('project.title', project.title, 'dir="auto"')))
    + section(t('xr.scene', {}, 'Scene'),
      row(t('xr.field.name', {}, 'Name'), text('scene.title', scene.title, 'dir="auto"'))
      + row(t('xr.field.start', {}, 'Opens first'), check('project.start', project.start === scene.id))
      + `<div class="mud-xrd__actions">${button('duplicateScene', 'copy', t('xr.duplicate', {}, 'Duplicate'))}${project.scenes.length > 1 ? button('deleteScene', 'trash', t('xr.delete', {}, 'Delete')) : ''}</div>`)
    + section(t('xr.section.camera', {}, 'Camera'),
      row(t('xr.field.mode', {}, 'Moves by'), select('camera.mode', scene.camera.mode, CAMERA_MODES.map((m) => [m, modes[m]])))
      + row(t('xr.field.eyeHeight', {}, 'Eye height'), number('camera.eyeHeight', scene.camera.eyeHeight, 0.1, 0.1))
      + row(t('xr.field.speed', {}, 'Speed'), number('camera.speed', scene.camera.speed, 0.5, 0.1))
      + button('useView', 'look', t('xr.useView', {}, 'Start from this view')))
    + section(t('xr.section.sky', {}, 'Sky'),
      row(t('xr.field.background', {}, 'Background colour'), color('env.background', env.background))
      + `<p class="mud-xrd__hint">${esc(t('xr.panoramaHint', {}, '360° panorama (equirectangular, 2:1)'))}</p>`
      + fileField(t, project, 'env.panorama', env.panorama, 'panorama', mediaPicker)
      + row(t('xr.field.panoramaRotation', {}, 'Turn the panorama (°)'), range('env.panoramaRotation', env.panoramaRotation, -180, 180, 1)))
    + section(t('xr.section.ground', {}, 'Ground'),
      row(t('xr.field.visible', {}, 'Visible'), check('env.ground.visible', env.ground.visible))
      + row(t('xr.field.color', {}, 'Colour'), color('env.ground.color', env.ground.color))
      + row(t('xr.field.size', {}, 'Size'), number('env.ground.size', env.ground.size, 5, 1))
      + row(t('xr.field.grid', {}, 'Grid'), check('env.ground.grid', env.ground.grid)))
    + section(t('xr.section.light', {}, 'Lighting'),
      row(t('xr.field.exposure', {}, 'Exposure'), range('env.exposure', env.exposure, 0.1, 3, 0.05))
      + row(t('xr.field.ambient', {}, 'Ambient light'), range('env.ambient.intensity', env.ambient.intensity, 0, 4, 0.1))
      + row(t('xr.field.ambientColor', {}, 'Ambient colour'), color('env.ambient.color', env.ambient.color))
      + row(t('xr.field.sun', {}, 'Sun'), range('env.sun.intensity', env.sun.intensity, 0, 8, 0.1))
      + row(t('xr.field.sunColor', {}, 'Sun colour'), color('env.sun.color', env.sun.color))
      + row(t('xr.field.azimuth', {}, 'Sun direction (°)'), range('env.sun.azimuth', env.sun.azimuth, -180, 180, 1))
      + row(t('xr.field.elevation', {}, 'Sun height (°)'), range('env.sun.elevation', env.sun.elevation, 0, 90, 1))
      + row(t('xr.field.shadows', {}, 'Shadows'), check('env.sun.shadows', env.sun.shadows)));
}

const nest = (path, value) => path.reduceRight((inner, key) => ({ [key]: inner }), value);

/**
 * What a changed field means: { node: patch } for the selected node, { scene: patch } for the scene, or
 * { project: patch }. `node` is the selected node, needed to edit one number of a vector or one field of its action.
 */
export function fieldPatch(key, value, { node, scene } = {}) {
  const [head, ...rest] = key.split('.');
  if (head === 'project') return rest[0] === 'start' ? { project: value ? { start: scene.id } : {} } : { project: { [rest[0]]: value } };
  if (head === 'scene') return { scene: { [rest[0]]: value } };
  if (head === 'camera') return { scene: { camera: { [rest[0]]: value } } };
  if (head === 'env') return { scene: { environment: nest(rest, value) } };
  if (head === 'action') {
    const action = { ...(node.action ?? {}) };
    if (rest[0] === 'position') {
      action.position = [...(action.position ?? [0, 0, 0])];
      action.position[rest[1]] = value;
    } else action[rest[0]] = value;
    return { node: { action } };
  }
  if (['position', 'rotation', 'scale'].includes(head)) {
    const vec = [...node[head]];
    vec[rest[0]] = value;
    return { node: { [head]: vec } };
  }
  if (head === 'backed') return { node: { background: value ? '#111827' : '' } };
  if (head === 'parent') return { node: { parent: value || null } };
  return { node: { [head]: value } };
}
