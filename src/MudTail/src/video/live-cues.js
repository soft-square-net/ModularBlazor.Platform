// MudTail Video: ad breaks in live streams. Pure logic (no DOM), shared by the player and the tests.
//
// In a live stream an ad break is not at a fixed time: the production side marks it in the stream (SCTE-35 from the
// encoder, carried in HLS as #EXT-X-DATERANGE or #EXT-X-CUE-OUT/IN), or an operator presses "Go to break" in the
// Ads Server, which pushes the same cue shape. The player turns each cue into a break and fills it with a pod that
// fits the time the break lasts; what is left over shows a slate.
//
// A cue: { id, start (ms since epoch, on the stream's PROGRAM-DATE-TIME clock), duration (s), source }.

/** Parses the attribute list of an HLS tag: ID="x",START-DATE="…",PLANNED-DURATION=30 → { ID: 'x', … }. */
export function parseAttributes(text) {
  const out = {};
  const re = /([A-Z0-9-]+)=("([^"]*)"|[^,]*)/g;
  let m;
  while ((m = re.exec(text))) out[m[1]] = m[3] !== undefined ? m[3] : m[2];
  return out;
}

/**
 * Reads one HLS playlist line that marks an ad break. Returns a cue, { end: id } for a break's end, or null.
 * Supports #EXT-X-DATERANGE with SCTE35-OUT / SCTE35-IN (RFC 8216) and the older #EXT-X-CUE-OUT:<seconds> /
 * #EXT-X-CUE-IN (which carry no date, so `now` from PROGRAM-DATE-TIME is used).
 */
export function cueFromPlaylistLine(line, { now = NaN } = {}) {
  const s = String(line).trim();
  if (s.startsWith('#EXT-X-DATERANGE:')) {
    const a = parseAttributes(s.slice('#EXT-X-DATERANGE:'.length));
    const start = Date.parse(a['START-DATE']);
    if (!a.ID || Number.isNaN(start)) return null;
    if (a['SCTE35-IN'] !== undefined && a['SCTE35-OUT'] === undefined) return { end: a.ID, at: start };
    if (a['SCTE35-OUT'] === undefined && !/^ad|break/i.test(a.CLASS ?? '')) return null; // not an ad break
    const duration = Number(a.DURATION ?? a['PLANNED-DURATION']);
    if (!(duration > 0)) return null;
    return { id: a.ID, start, duration, source: 'daterange' };
  }
  const out = /^#EXT-X-CUE-OUT(?::(?:DURATION=)?([\d.]+))?/.exec(s);
  if (out) {
    const duration = Number(out[1]);
    if (!(duration > 0) || Number.isNaN(now)) return null;
    return { id: `cue-${Math.round(now)}`, start: now, duration, source: 'cue-out' };
  }
  if (s.startsWith('#EXT-X-CUE-IN')) return { end: '*', at: now };
  return null;
}

/**
 * Picks the ads that fit in `seconds`, in the order given (the Ads Server already ranked them), skipping any that
 * do not fit, and reports the time left for the slate. Ads without a known duration are skipped: in a live break
 * a pod must not overrun the return to the programme.
 * Returns { ads, used, slate } (seconds).
 */
export function fitPod(ads, seconds, { minSlate = 0 } = {}) {
  const picked = [];
  let used = 0;
  const budget = Math.max(0, seconds - minSlate);
  for (const ad of ads ?? []) {
    const d = Number(ad?.duration);
    if (!(d > 0) || used + d > budget + 1e-6) continue;
    picked.push(ad);
    used += d;
  }
  return { ads: picked, used, slate: Math.max(0, seconds - used) };
}

/**
 * Turns a cue into a break the ad runner can play, for a viewer whose stream clock reads `now` (ms). A viewer who
 * joins mid-break gets only the remaining time; a cue that has ended, or has under `minUseful` seconds left,
 * gives null (the viewer simply watches the slate or the programme).
 */
export function liveBreak(cue, now, ads, { minUseful = 5, minSlate = 0 } = {}) {
  if (!cue || !(cue.duration > 0)) return null;
  const elapsed = Math.max(0, (now - cue.start) / 1000);
  const remaining = cue.duration - elapsed;
  if (remaining < minUseful) return null;
  const pod = fitPod(ads, remaining, { minSlate });
  return { id: cue.id, kind: 'linear', position: 'live', at: cue.start, remaining, endsAt: cue.start + cue.duration * 1000, ...pod };
}
