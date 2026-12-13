// MudTail XR: the standalone player inside an exported page (dist/mudtail.xr.embed.js, one classic script with Three.js
// in it, no MudTail). It reads the scene from <script type="application/json" id="xr-scene">.

import { createXrPlayer } from './player.js';
import * as viewer from './engine/viewer.js';
import { XR_EMBED_CSS } from './styles.js';
import { XR_PLAYER_AR } from './messages.ar.js';

const root = document.getElementById('xr-root');
const options = JSON.parse(root.dataset.options || '{}');
const arabic = String(options.lang ?? '').startsWith('ar');
const t = (key, params, fallback) => String((arabic && XR_PLAYER_AR[key]) || (fallback ?? key)).replace(/\{(\w+)\}/g, (_, n) => params?.[n] ?? '');

const style = document.createElement('style');
style.textContent = XR_EMBED_CSS;
document.head.append(style);

window.mudXr = createXrPlayer(root, { scene: JSON.parse(document.getElementById('xr-scene').textContent), lazy: false }, () => {}, {
  t, loadViewer: () => Promise.resolve(viewer),
});
