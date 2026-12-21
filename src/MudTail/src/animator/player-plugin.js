// MudTail Animator, player-only edition: for sites that play scenes made in the Studio but never edit them.
// Same plugin name ('animator'), same animator-player component, data-mud="animator-scene" behaviour and scene API
// (createPlayer, parseScene, validateScene, serializeScene) as the full plugin, without the Studio, its templates,
// presets and GSDevTools. Install one edition per page.
//
//   import { use } from 'mudtail';  import animator from 'mudtail/animator/player';  use(animator);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.animator.player.js");

import { ANIMATOR_PLAYER_CSS } from './styles.js';
import { ANIMATOR_AR } from './messages.ar.js';
import { ANIMATOR_VERSION, PLAYER_ICONS, depsFor, playerComponentFactory, sceneBehaviorFactory, pageSliderBehaviorFactory, playerApi } from './plugin-core.js';
import { lazyPlugins, ensurePlugins } from './gsap-plugins-lazy.js';

export { ANIMATOR_VERSION };

// GSAP plugins load on demand (each its own chunk next to this file), only those the scene uses.
const lazyDeps = (ctx) => depsFor(ctx, lazyPlugins(ctx.gsap), (names) => ensurePlugins(ctx.gsap, names));
const playerComponent = playerComponentFactory(lazyDeps);

const animatorPlayer = {
  name: 'animator',
  version: ANIMATOR_VERSION,
  description: 'GSAP Animator player: plays Animator Studio scenes (slideshows, cartoons, HTML motion) in MudTail sites.',
  requires: { mudtail: '^0.1.0' },
  styles: ANIMATOR_PLAYER_CSS,
  icons: PLAYER_ICONS,
  messages: { ar: Object.fromEntries(Object.entries(ANIMATOR_AR).filter(([k]) => k.startsWith('animator.player.'))) },
  components: { 'animator-player': playerComponent },
  behaviors: { 'animator-scene': sceneBehaviorFactory(playerComponent), 'page-slider': pageSliderBehaviorFactory(playerComponent) },
  setup: (ctx) => playerApi(ctx, lazyDeps(ctx), 'player'),
};

export default animatorPlayer;
