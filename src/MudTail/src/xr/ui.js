// MudTail XR: what the player and the Designer share for their DOM: icons, the translator fallback and escaping.

const ICONS = {
  orbit: '<circle cx="12" cy="12" r="3"/><ellipse cx="12" cy="12" rx="10" ry="4.5"/>',
  walk: '<circle cx="13" cy="4.5" r="1.8"/><path d="m9 21 2.5-5.5L14 18v3M7.500 12l2.500-4 3-.5 2 3.500 3 1M11.500 8l-1 6"/>',
  fly: '<path d="M21 3 3 10.5l7 2.5 2.500 7z"/>',
  look: '<path d="M2.5 12S6 5.500 12 5.500 21.500 12 21.500 12 18 18.500 12 18.500 2.500 12 2.500 12z"/><circle cx="12" cy="12" r="2.500"/>',
  reset: '<path d="M4 4v6h6M4.500 10a8 8 0 1 1-.5 5"/>',
  fullscreen: '<path d="M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"/>',
  close: '<path d="m6 6 12 12M18 6 6 18"/>',
  box: '<path d="m12 3 8 4.500v9L12 21l-8-4.500v-9zM4 7.500l8 4.500 8-4.500M12 12v9"/>',
  sphere: '<circle cx="12" cy="12" r="9"/><path d="M3 12c0 2.200 4 4 9 4s9-1.800 9-4"/>',
  plane: '<path d="M3 16 8 8h13l-5 8z"/>',
  cylinder: '<ellipse cx="12" cy="5.500" rx="7" ry="2.500"/><path d="M5 5.500v13c0 1.400 3.100 2.500 7 2.500s7-1.100 7-2.500v-13"/>',
  text: '<path d="M5 6V4h14v2M12 4v16M9 20h6"/>',
  panel: '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18M7 13h10M7 16h6"/>',
  hotspot: '<circle cx="12" cy="12" r="3"/><circle cx="12" cy="12" r="8.500"/>',
  group: '<path d="M3 6h6l2 2h10v11H3z"/>',
  model: '<path d="m12 3 8 4.500v9L12 21l-8-4.500v-9z"/><circle cx="12" cy="12" r="2"/>',
  image: '<rect x="3" y="5" width="18" height="14" rx="2"/><circle cx="8.500" cy="10" r="1.500"/><path d="m4 18 5-5 4 4 3-3 5 5"/>',
  upload: '<path d="M12 16V4m-5 5 5-5 5 5M4 17v3h16v-3"/>',
  download: '<path d="M12 4v12m-5-5 5 5 5-5M4 17v3h16v-3"/>',
  open: '<path d="M3 7h6l2 2h10M3 7v12h15l3-8H7l-3 8"/>',
  export: '<path d="M14 4h6v6M20 4l-8 8M18 14v5H5V6h5"/>',
  undo: '<path d="M9 7 4 12l5 5M4 12h10a6 6 0 0 1 6 6"/>',
  redo: '<path d="m15 7 5 5-5 5M20 12H10a6 6 0 0 0-6 6"/>',
  move: '<path d="M12 3v18M3 12h18M9 6l3-3 3 3M9 18l3 3 3-3M6 9l-3 3 3 3M18 9l3 3-3 3"/>',
  rotate: '<path d="M20 12a8 8 0 1 1-2.500-5.800M20 3v4h-4"/>',
  scale: '<path d="M4 20 20 4M14 4h6v6M10 20H4v-6"/>',
  play: '<path d="M7 4.500v15l12.500-7.500z"/>',
  stop: '<rect x="6" y="6" width="12" height="12" rx="1"/>',
  plan: '<path d="M3 4h18v16H3zM11 4v7H3M11 15v5M15 11h6"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  copy: '<rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15V5a1 1 0 0 1 1-1h10"/>',
  trash: '<path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13"/>',
};

export const icon = (name) => `<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${ICONS[name] ?? ''}</svg>`;

const TYPE_NAMES = { box: 'Cube', sphere: 'Sphere', plane: 'Plane', cylinder: 'Cylinder', text: 'Text', panel: 'HTML panel', hotspot: 'Hotspot', image: 'Image', model: '3D model', group: 'Group' };
export const typeName = (t, type) => t(`xr.type.${type}`, {}, TYPE_NAMES[type]);

/** MudTail's t(), or a stand-in that fills in the English default (the standalone embed). */
export const translator = (deps) => deps.t ?? ((key, params, fallback) => String(fallback ?? key).replace(/\{(\w+)\}/g, (_, n) => params?.[n] ?? ''));

export const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);

/** The viewer's errors in the page's language (the event keeps the technical message). */
export const viewerError = (t, { code, name, message }) => (code === 'panorama' ? t('xr.err.panorama', {}, message) : code === 'load' ? t('xr.err.load', { name }, '{name} could not be loaded.') : message);

/** A button with an icon and, unless iconOnly, its label. */
export const button = (action, iconName, label, { iconOnly = false, extra = '' } = {}) =>
  `<button type="button" class="mud-xr__btn" data-act="${action}" ${iconOnly ? `aria-label="${esc(label)}" title="${esc(label)}"` : ''} ${extra}>${iconName ? icon(iconName) : ''}${iconOnly ? '' : `<span>${esc(label)}</span>`}</button>`;
