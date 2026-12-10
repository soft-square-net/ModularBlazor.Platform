// MudTail Video: source adapters. One small interface over the three ways a video arrives:
//
//   attach(video, src) → adapter { kind, levels, setLevel(i), dispose() }
//
//   mp4   plain <video src> (also webm/ogg and anything else the browser plays itself)
//   hls   hls.js where Media Source Extensions exist (loaded only for .m3u8), else native HLS (iPhone Safari).
//         Not native first: Chrome now answers "maybe" to canPlayType('application/vnd.apple.mpegurl') in builds
//         that then fail to play the stream.
//   dash  dash.js, loaded only for .mpd (no browser plays DASH natively)
//
// hls.js and dash.js are dynamic imports, so a page that only plays MP4 never downloads them.

/** 'hls' | 'dash' | 'mp4' from an explicit type or the URL's extension. */
export function sourceKind(src, type = '') {
  const t = String(type).toLowerCase();
  if (t.includes('mpegurl') || t === 'hls') return 'hls';
  if (t.includes('dash') || t === 'dash') return 'dash';
  if (t) return 'mp4';
  const path = String(src ?? '').split(/[?#]/)[0].toLowerCase();
  if (path.endsWith('.m3u8')) return 'hls';
  if (path.endsWith('.mpd')) return 'dash';
  return 'mp4';
}

/** Normalises options.src: a URL string, { src, type } or a list of them (the first playable one wins). */
export function pickSource(src, canPlay = () => true) {
  const list = (Array.isArray(src) ? src : [src]).filter(Boolean).map((s) => (typeof s === 'string' ? { src: s } : s));
  return list.find((s) => sourceKind(s.src, s.type) !== 'mp4' || !s.type || canPlay(s.type)) ?? list[0] ?? null;
}

const hasMse = () => typeof window !== 'undefined' && !!(window.MediaSource || window.ManagedMediaSource);

/** Attaches a source to a <video>. Resolves with the adapter once the source is set (not when it can play). */
export async function attachSource(video, source, { onLevels = null, onError = null } = {}) {
  const s = typeof source === 'string' ? { src: source } : source;
  const kind = sourceKind(s?.src, s?.type);
  if (kind === 'hls' && hasMse()) {
    const { default: Hls } = await import('hls.js/light'); // no DRM, alt audio or in-stream subtitles: captions come from options.captions
    if (Hls.isSupported()) {
      const hls = new Hls({ capLevelToPlayerSize: true });
      hls.on(Hls.Events.MANIFEST_PARSED, () => onLevels?.(hls.levels.map((l, i) => ({ index: i, height: l.height, bitrate: l.bitrate }))));
      hls.on(Hls.Events.ERROR, (_e, data) => { if (data?.fatal) onError?.({ code: 'hls', message: data.details }); });
      hls.loadSource(s.src);
      hls.attachMedia(video);
      return {
        kind, hls,
        get levels() { return hls.levels.map((l, i) => ({ index: i, height: l.height, bitrate: l.bitrate })); },
        setLevel: (i) => { hls.currentLevel = i; },
        dispose: () => hls.destroy(),
      };
    }
  }
  if (kind === 'dash') {
    const dashjs = await import('dashjs');
    const player = (dashjs.MediaPlayer ?? dashjs.default.MediaPlayer)().create();
    player.initialize(video, s.src, false);
    player.on('error', (e) => onError?.({ code: 'dash', message: String(e?.error?.message ?? e?.error ?? 'error') }));
    return {
      kind, player,
      get levels() { return (player.getBitrateInfoListFor?.('video') ?? []).map((l, i) => ({ index: i, height: l.height, bitrate: l.bitrate })); },
      setLevel: () => {},
      dispose: () => player.reset(),
    };
  }
  video.src = s.src;
  return { kind: kind === 'hls' ? 'hls-native' : 'mp4', levels: [], setLevel: () => {}, dispose: () => { video.removeAttribute('src'); video.load(); } };
}
