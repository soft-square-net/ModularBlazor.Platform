// MudTail XR: the full plugin (player + scene Designer). Install it and MudTail gains
//   components  xr-player      a 3D / VR / AR view of a scene document
//               xr-designer    makes and edits scene documents
//   behaviour   data-mud="xr"  the player in server-rendered or Razor markup
//   API         getPlugin('xr'): createPlayer, createDesigner, emptyScene, normalizeScene, validateScene
//
//   import { use } from 'mudtail';  import xr from 'mudtail/xr';  use(xr);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.xr.js");

import { XR_CSS, XR_TOKENS } from './styles.js';
import { XR_AR } from './messages.ar.js';
import { createXrDesigner } from './designer/designer.js';
import { XR_VERSION, depsFor, playerComponent, xrBehavior, xrApi } from './plugin-core.js';

export { XR_VERSION };

// The one-file player that "Export player" puts into a page is published next to this file. The name is in a variable so
// the build does not try to inline it.
const EMBED_FILE = './mudtail.xr.embed.js';
const designerDeps = (ctx) => ({ ...depsFor(ctx), embedUrl: new URL(EMBED_FILE, import.meta.url).href });

function designerComponent(host, options, emit, ctx) {
  return createXrDesigner(host, options ?? {}, emit, designerDeps(ctx));
}

export default {
  name: 'xr',
  version: XR_VERSION,
  description: '3D, VR and AR scene player, and the Designer that makes the scenes.',
  requires: { mudtail: '^0.1.0' },
  tokens: XR_TOKENS,
  styles: XR_CSS,
  messages: { ar: XR_AR },
  components: { 'xr-player': playerComponent, 'xr-designer': designerComponent },
  behaviors: { xr: xrBehavior },
  setup: (ctx) => xrApi(ctx, 'full', {
    createDesigner: (host, options = {}, onEvent = null) => ctx.handle(createXrDesigner(host, options, ctx.emitter(onEvent), designerDeps(ctx))),
  }),
};
