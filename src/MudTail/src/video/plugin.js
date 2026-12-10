// MudTail Video: the full plugin (player + ad-break editor), for admin pages. Install it and MudTail gains
//   components  video-player       plays a video with its ad plan
//               video-ad-editor    places ad breaks on a video's timeline and saves the ad plan
//   behaviour   data-mud="video"   the player in server-rendered or Razor markup
//   API         getPlugin('video'): createPlayer, createEditor, resolvePlan, validatePlan, emptyPlan …
//
//   import { use } from 'mudtail';  import video from 'mudtail/video';  use(video);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.video.js");

import { VIDEO_CSS, VIDEO_TOKENS } from './styles.js';
import { VIDEO_AR } from './messages.ar.js';
import { createVideoAdEditor } from './editor/editor.js';
import { emptyPlan, validatePlan } from './editor/model.js';
import { VIDEO_VERSION, depsFor, playerComponent, videoBehavior, videoApi } from './plugin-core.js';

export { VIDEO_VERSION };

function editorComponent(host, options, emit, ctx) {
  return createVideoAdEditor(host, options ?? {}, emit, depsFor(ctx));
}

export default {
  name: 'video',
  version: VIDEO_VERSION,
  description: 'Video player with self-served ads, and the editor that places ad breaks on a video.',
  requires: { mudtail: '^0.1.0' },
  tokens: VIDEO_TOKENS,
  styles: VIDEO_CSS,
  messages: { ar: VIDEO_AR },
  components: { 'video-player': playerComponent, 'video-ad-editor': editorComponent },
  behaviors: { video: videoBehavior },
  setup: (ctx) => videoApi(ctx, 'full', {
    createEditor: (host, options = {}, onEvent = null) => ctx.handle(createVideoAdEditor(host, options, ctx.emitter(onEvent), depsFor(ctx))),
    validatePlan: (plan, duration = NaN, policy = {}) => validatePlan(plan, duration, policy),
    emptyPlan,
  }),
};
