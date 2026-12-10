// MudTail Video, player-only edition: for public sites. Same plugin name ('video'), same video-player component,
// data-mud="video" behaviour and API as the full edition, without the ad-break editor. Install one edition per page.
//
//   import { use } from 'mudtail';  import video from 'mudtail/video/player';  use(video);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.video.player.js");

import { VIDEO_PLAYER_CSS, VIDEO_TOKENS } from './styles.js';
import { VIDEO_PLAYER_AR } from './messages.ar.js';
import { VIDEO_VERSION, playerComponent, videoBehavior, videoApi } from './plugin-core.js';

export { VIDEO_VERSION };

export default {
  name: 'video',
  version: VIDEO_VERSION,
  description: 'Video player with self-served ads (pre/mid/post-roll, overlays, pods) for MudTail sites.',
  requires: { mudtail: '^0.1.0' },
  tokens: VIDEO_TOKENS,
  styles: VIDEO_PLAYER_CSS,
  messages: { ar: VIDEO_PLAYER_AR },
  components: { 'video-player': playerComponent },
  behaviors: { video: videoBehavior },
  setup: (ctx) => videoApi(ctx, 'player'),
};
