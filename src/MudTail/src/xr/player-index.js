// MudTail XR, player-only package entry ('mudtail/xr/player'): the player-only plugin plus the scene helpers a page may
// need. The Designer is in 'mudtail/xr'.

export { default, XR_VERSION } from './player-plugin.js';
export { XR_SCENE_TYPE, XR_SCENE_VERSION, emptyProject, normalizeProject, validateProject } from './schema.js';
export { createXrPlayer } from './player.js';
