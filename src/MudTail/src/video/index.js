// MudTail Video: the package entry ('mudtail/video'). The default export is the full plugin (player + editor); the
// named exports are the plan format and helpers, for tools that read or write ad plans.

export { default, VIDEO_VERSION } from './plugin.js';
export { AD_PLAN_TYPE, AD_PLAN_VERSION, DEFAULT_POLICY, parseOffset, resolvePlan, createScheduler } from './ad-schedule.js';
export { cueFromPlaylistLine, fitPod, liveBreak } from './live-cues.js';
export { planPod, skipOffset } from './ads/runner.js';
export { AD_EVENTS, expandMacros } from './ads/tracking.js';
export { sourceKind } from './sources.js';
export { createVideoPlayer, formatClock } from './player.js';
export { createVideoAdEditor } from './editor/editor.js';
export {
  AD_TYPES, emptyPlan, normalizePlan, addBreak, updateBreak, removeBreak, addAd, updateAd, removeAd, moveAd, validatePlan, createHistory,
} from './editor/model.js';
