// MudTail XR, player-only edition: for public sites. Same plugin name ('xr'), same xr-player component, data-mud="xr"
// behaviour and API as the full edition, without the Designer. Install one edition per page.
//
//   import { use } from 'mudtail';  import xr from 'mudtail/xr/player';  use(xr);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.xr.player.js");

import { XR_PLAYER_CSS, XR_TOKENS } from './styles.js';
import { XR_PLAYER_AR } from './messages.ar.js';
import { XR_VERSION, playerComponent, xrBehavior, xrApi } from './plugin-core.js';

export { XR_VERSION };

export default {
  name: 'xr',
  version: XR_VERSION,
  description: '3D, VR and AR scene player for MudTail sites.',
  requires: { mudtail: '^0.1.0' },
  tokens: XR_TOKENS,
  styles: XR_PLAYER_CSS,
  messages: { ar: XR_PLAYER_AR },
  components: { 'xr-player': playerComponent },
  behaviors: { xr: xrBehavior },
  setup: (ctx) => xrApi(ctx, 'player'),
};
