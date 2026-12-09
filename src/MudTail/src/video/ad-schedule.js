// MudTail Video: the ad plan and its scheduler. Pure logic (no DOM, no <video>), so the player, the editor's preview
// and the tests all use the same rules for when an ad break is due.
//
// An ad plan is the JSON the editor saves next to a video (and the .NET side stores and serves):
//
//   {
//     "type": "mudtail-ad-plan", "version": 1,
//     "breaks": [
//       { "id": "pre",  "offset": "start",          "ads": [ … ] },                        // pre-roll
//       { "id": "mid1", "offset": 95,               "ads": [ … ] },                        // mid-roll at 1:35
//       { "id": "mid2", "offset": "50%",            "ads": [ … ] },                        // mid-roll halfway
//       { "id": "ovl1", "offset": "00:02:10", "kind": "overlay", "duration": 15, "ads": [ … ] }, // overlay for 15 s
//       { "id": "post", "offset": "end",            "ads": [ … ] }                         // post-roll
//     ]
//   }
//
// offset: "start" | "end" | seconds | "hh:mm:ss(.mmm)" | "mm:ss" | "NN%" (of the content's duration).
// kind:   "linear" (default: the content pauses while the ad plays) or "overlay" (shown over playing content).
// The ads themselves (image, gif, video, html, vast) are not interpreted here; see the design doc.

export const AD_PLAN_TYPE = 'mudtail-ad-plan';
export const AD_PLAN_VERSION = 1;

const KINDS = new Set(['linear', 'overlay']);

/**
 * Playback policy when the plan has no `policy` block. The Ads Server writes its settings (site > section > video)
 * into every plan, so these only apply to hand-written plans. Seconds.
 */
export const DEFAULT_POLICY = Object.freeze({ minGap: 120, skipAfter: 5, maxNonSkippable: 30, maxPodLength: 90, seek: 'last' });

/** Parses an offset to seconds, or 'start' / 'end'. Percentages need the duration; returns null when it is unknown. */
export function parseOffset(offset, duration = NaN) {
  if (offset === 'start' || offset === 0) return 'start';
  if (offset === 'end') return 'end';
  if (typeof offset === 'number') return Number.isFinite(offset) && offset >= 0 ? offset : undefined;
  if (typeof offset !== 'string') return undefined;
  const s = offset.trim();
  const pct = /^(\d+(?:\.\d+)?)%$/.exec(s);
  if (pct) {
    const p = Number(pct[1]);
    if (p > 100) return undefined;
    if (p === 0) return 'start';
    if (p === 100) return 'end';
    return Number.isFinite(duration) && duration > 0 ? (duration * p) / 100 : null;
  }
  const clock = /^(?:(\d+):)?(\d{1,2}):(\d{1,2}(?:\.\d+)?)$/.exec(s);
  if (clock) return Number(clock[1] ?? 0) * 3600 + Number(clock[2]) * 60 + Number(clock[3]);
  if (/^\d+(?:\.\d+)?$/.test(s)) return Number(s);
  return undefined;
}

/**
 * Checks a plan and resolves each break against the content's duration (NaN or Infinity for live streams).
 * Returns { breaks, errors }: breaks sorted by time, each { id, kind, position: 'pre'|'mid'|'post', at, end, ads, … }.
 * A break that cannot be placed yet (a percentage before the duration is known) is left out and reported in `pending`.
 */
export function resolvePlan(plan, duration = NaN) {
  const errors = [];
  const pending = [];
  const breaks = [];
  if (!plan || typeof plan !== 'object' || !Array.isArray(plan.breaks)) {
    return { breaks, pending, errors: ['an ad plan is { breaks: [ … ] }'] };
  }
  const live = !Number.isFinite(duration);
  const ids = new Set();
  plan.breaks.forEach((b, i) => {
    const id = String(b?.id ?? `break-${i + 1}`);
    if (ids.has(id)) { errors.push(`break "${id}": the id is used twice`); return; }
    ids.add(id);
    const kind = b?.kind ?? 'linear';
    if (!KINDS.has(kind)) { errors.push(`break "${id}": kind "${kind}" is not linear or overlay`); return; }
    if (!Array.isArray(b.ads) || b.ads.length === 0) { errors.push(`break "${id}": it has no ads`); return; }
    const at = parseOffset(b.offset ?? 'start', duration);
    if (at === undefined) { errors.push(`break "${id}": offset "${b.offset}" is not start, end, seconds, hh:mm:ss or NN%`); return; }
    if (at === null) { pending.push(id); return; }
    if (at === 'end' && live) { errors.push(`break "${id}": a live stream has no end, so it cannot have a post-roll`); return; }
    if (kind === 'overlay' && (at === 'start' || at === 'end')) { errors.push(`break "${id}": an overlay needs a time inside the video, not ${at}`); return; }
    let seconds = at === 'start' ? 0 : at === 'end' ? duration : at;
    if (!live && seconds > duration) { errors.push(`break "${id}": ${seconds}s is after the end (${duration}s)`); return; }
    const position = at === 'start' ? 'pre' : at === 'end' ? 'post' : 'mid';
    const length = kind === 'overlay' ? Number(b.duration ?? 10) : 0;
    if (kind === 'overlay' && !(length > 0)) { errors.push(`break "${id}": an overlay needs a duration in seconds`); return; }
    breaks.push({ ...b, id, kind, position, at: seconds, end: seconds + length, ads: b.ads });
  });
  breaks.sort((a, b) => a.at - b.at || rank(a) - rank(b));
  return { breaks, pending, errors };
}

const rank = (b) => (b.position === 'pre' ? 0 : b.position === 'post' ? 2 : 1);

/**
 * Decides, as playback moves, which breaks are due. The player calls update(time) on every timeupdate and seek,
 * and ended() when the content ends; it plays what comes back and calls played(id) once a break is done (or
 * failed: a failed break counts as played, so a broken ad never blocks the video).
 *
 * options.seek: what to do when the viewer jumps forward over unplayed mid-rolls
 *   'last' (default): play only the last one jumped over, then continue at the seek target ("snap back" lite)
 *   'all': play every one jumped over;  'none': play none of them
 * options.minGap: seconds of content between two linear breaks (frequency cap inside one video).
 * Both default to the plan's `policy` block, then to DEFAULT_POLICY (seek 'last', minGap 120); an option wins.
 *
 * update() returns { linear: [break…] to play now (in order), overlaysOn: [break…], overlaysOff: [id…] }.
 */
export function createScheduler(plan, options = {}) {
  const policy = { ...DEFAULT_POLICY, ...(plan?.policy ?? {}) };
  let { duration = NaN } = options;
  const seek = options.seek ?? policy.seek;
  const minGap = options.minGap ?? policy.minGap;
  let resolved = resolvePlan(plan, duration);
  const done = new Set();
  const showing = new Set();
  let last = 0; // content time of the previous update
  let lastLinearAt = -Infinity;
  let started = false;

  const linearDue = (from, to, seeking) => {
    const crossed = resolved.breaks.filter((b) => b.kind === 'linear' && b.position === 'mid' && !done.has(b.id) && b.at > from && b.at <= to);
    if (!crossed.length) return [];
    if (seeking && seek === 'none') { crossed.forEach((b) => done.add(b.id)); return []; }
    let due = seeking && seek === 'last' ? [crossed[crossed.length - 1]] : crossed;
    if (seeking && seek === 'last') crossed.slice(0, -1).forEach((b) => done.add(b.id));
    if (minGap > 0) {
      let prev = lastLinearAt;
      due = due.filter((b) => {
        if (b.at - prev >= minGap) { prev = b.at; return true; }
        done.add(b.id); // too close to the previous break: dropped, not postponed
        return false;
      });
    }
    return due;
  };

  return {
    get breaks() { return resolved.breaks; },
    get errors() { return resolved.errors; },
    /** The effective policy (plan policy over defaults, with seek and minGap as actually used). */
    get policy() { return { ...policy, seek, minGap }; },
    /** Call when the content's duration becomes known (loadedmetadata), so percentage offsets can be placed. */
    setDuration(d) { duration = d; resolved = resolvePlan(plan, d); },
    /** The pre-roll(s), once, before the content starts. */
    start() {
      if (started) return [];
      started = true;
      return resolved.breaks.filter((b) => b.position === 'pre' && !done.has(b.id));
    },
    update(time, { seeking = false } = {}) {
      const out = { linear: [], overlaysOn: [], overlaysOff: [] };
      if (time > last) out.linear = linearDue(last, time, seeking);
      last = time;
      for (const b of resolved.breaks) {
        if (b.kind !== 'overlay') continue;
        const inside = time >= b.at && time < b.end && !done.has(b.id);
        if (inside && !showing.has(b.id)) { showing.add(b.id); out.overlaysOn.push(b); }
        else if (!inside && showing.has(b.id)) { showing.delete(b.id); out.overlaysOff.push(b.id); }
      }
      return out;
    },
    /** The post-roll(s), once, when the content has ended. */
    ended() {
      return resolved.breaks.filter((b) => b.position === 'post' && !done.has(b.id));
    },
    /** Marks a break done (played, skipped, closed or failed): it never comes back in this session. */
    played(id) {
      done.add(id);
      const b = resolved.breaks.find((x) => x.id === id);
      if (b?.kind === 'linear') lastLinearAt = b.at;
      if (showing.delete(id)) return [id];
      return [];
    },
    isDone: (id) => done.has(id),
    reset() { done.clear(); showing.clear(); last = 0; lastLinearAt = -Infinity; started = false; },
  };
}
