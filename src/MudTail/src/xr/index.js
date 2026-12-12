// MudTail XR: the package entry ('mudtail/xr'). The default export is the full plugin (player + Designer); the named
// exports are the scene format and helpers, for tools that read or write scenes.

export { default, XR_VERSION } from './plugin.js';
export { XR_SCENE_TYPE, XR_SCENE_VERSION, NODE_TYPES, CAMERA_MODES, ACTION_TYPES, emptyProject, normalizeProject, validateProject } from './schema.js';
export { buildEmbedHtml, inlineAssets, inlineGltf } from './export.js';
export { createXrPlayer } from './player.js';
export { createXrDesigner } from './designer/designer.js';
