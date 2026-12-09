# MudTail Video: player, editor and in-playback ads (design)

Status: proposal, 2026-12-09. Nothing here is wired into MudTail's builds or the Blazor interop yet. The only code is
the ad scheduler prototype in `src/video/ad-schedule.js` (with tests).

## 1. Goal and shape

A MudTail plugin, `video`, for the news, sports and art sites:

- **Player:** plays a video (MP4, or HLS through an optional adapter) with MudTail-styled controls and captions.
  It shows ads inside playback: pre-roll, mid-roll, post-roll and overlays. Ads can be images, GIFs, videos, HTML
  cards, or VAST tags.
- **Editor:** a back-office tool to place ad breaks on a video's timeline, pick the creatives, preview the result and
  save an **ad plan** (JSON). It does not cut or encode video. Trimming and transcoding stay server-side.

It follows the Animator's pattern exactly: one plugin name, two editions, built against `ctx.mudtail`/`ctx.gsap` so
the same file works bundled or through `loadPlugin(url)`.

| Edition | File | Registers |
| --- | --- | --- |
| player | `dist/mudtail.video.player.js` | component `video-player`, behaviour `data-mud="video"`, API `getPlugin('video')` |
| full | `dist/mudtail.video.js` | the above plus component `video-editor` and the editor API |

Public sites load only the player edition. Admin pages load the full one. Install one edition per page, like the
Animator.

```
src/video/
  plugin-core.js     shared: component and behaviour factories, API (like animator/plugin-core.js)
  plugin.js          full edition (player + editor)
  player-plugin.js   player-only edition
  ad-schedule.js     ad plan + scheduler (pure, tested)          ← prototype exists
  player.js          <video> wrapper, controls, captions, keyboard
  ads/
    runner.js        plays one break: creatives in order, skip/close, timeouts, reports events
    image.js gif.js video.js html.js    one renderer per format (lazy imports)
    vast.js          VAST 4.x parser + wrapper resolution (lazy, optional)
    ima.js           optional Google IMA adapter (lazy, loads Google's SDK only when chosen)
    tracking.js      impression/quartile/click beacons, consent gate, batching
  editor/
    Editor.js timeline.js inspector.js preview.js
  styles.js tokens.js messages.ar.js
```

## 2. Responsibilities

**Player**
- Own one `<video playsinline>` for content, and one ad layer above it (a sibling, not inside the video element).
- Drive the scheduler from `loadedmetadata`, `timeupdate`, `seeking`/`seeked` and `ended`. Pause content for linear
  breaks, restore time and mute state afterwards.
- Show controls, captions, a progress bar with ad markers (yellow ticks, like YouTube), and an "Ad 1 of 2 · 0:12"
  badge during breaks.
- Apply the playback rules: autoplay policy, reduced motion, keyboard, RTL.
- Report events: to the page (`emit`), to .NET (`OnMudEvent`), and to tracking endpoints (subject to consent).
- Never let an ad break the video. Every creative has a load timeout (default 5 s for media, 8 s for VAST including
  wrappers). On failure the break is marked played and content resumes.

**Editor**
- Load a video (URL), read its duration, and show a timeline with thumbnails (sampled through a canvas from the same
  `<video>`, which needs CORS on the media host).
- Add, drag and delete breaks: pre, mid (at a time or %), post, overlay (with a window). Snap to scene markers,
  chapters and keyframes if the server supplies them.
- Inspector per break: kind, offset, ads (ordered pod), skip offset, overlay position/size, click-through URL, alt text.
- Pick creatives from the platform's media library. The editor takes an `onPickMedia` callback, so Blazor supplies the
  picker: MudTail does not know the Media module.
- Preview: plays the plan with the real player in a preview mode (`tracking: false`, so no beacons are sent).
- Validate with `resolvePlan`, show problems inline, and emit `save` with the plan JSON. Undo/redo works like the
  Animator Studio.

## 3. Ad slots

Defined in the ad plan (see the header of `ad-schedule.js`):

| Slot | Plan | Behaviour |
| --- | --- | --- |
| Pre-roll | `offset: "start"` | Before first frame. Needs a user gesture or muted autoplay (see §11). |
| Mid-roll | `offset: 95`, `"01:35"`, `"50%"` | Content pauses, break plays, content resumes at the same time. `%` waits for duration. |
| Post-roll | `offset: "end"` | After `ended`. Not allowed for live streams. |
| Overlay | `kind: "overlay"`, `offset`, `duration` | Non-linear: shown over playing content for the window. Closable. Not at start/end. |
| Pod | `ads: [a, b, c]` | Several creatives in one break, played in order; "Ad 2 of 3". |

Scheduler rules (implemented and tested):
- Each break plays at most once per page session. A failed, skipped or closed break counts as played.
- **Seeking forward** over unplayed mid-rolls: `seek: 'last'` (default) plays only the last one crossed, `'all'`
  plays all of them, `'none'` plays none. Seeking back never replays.
- `minGap`: drops a linear break that comes within N seconds of the previous one (a frequency cap inside one video).
- Live streams (`duration` = Infinity): percentages stay pending, and a post-roll is an error.

**External sources.** A break's `ads` may hold a `vast` entry (a VAST tag URL). A whole plan may also come from a
**VMAP** document (the IAB's standard for ad-break schedules). A `vmapToPlan()` helper (M3, not written) would map
VMAP onto the same plan, so ad servers that speak VMAP plug in without another code path.

## 4. Formats and rendering

All renderers draw into the ad layer `div.mud-video__ad` over the content. The content `<video>` is never swapped.

| `type` | Fields | Rendering |
| --- | --- | --- |
| `image` | `src`, `alt`, `duration` (s, default 5), `fit` | `<img decoding="async">`, `object-fit`. Timer for duration. |
| `gif` | `src`, `alt`, `duration` | As image. When `prefers-reduced-motion` is set, show `poster`/the first frame (if `poster` given) or a static frame. An animated `webp`/`mp4` alternative (`srcVideo`) is preferred when present, because it is lighter. |
| `video` | `sources: [{src,type}]`, `poster`, `skipAfter` | A second `<video playsinline>` in the ad layer. Its own volume follows the content's mute state. Quartile events come from `timeupdate`. |
| `html` | `html` (sanitised) or `src` (URL) | Sandboxed `<iframe sandbox="allow-scripts allow-popups" srcdoc|src>`. Same-origin access is never granted. For rich sponsor cards. |
| `vast` | `tag` (URL), `timeout` | `vast.js` fetches and unwraps (max 5 wrappers), picks the best `MediaFile` (mp4/webm, bitrate ≤ the connection's), then renders as `video`, or as `image`/`html` for NonLinear and Companion ads. VPAID is rejected (deprecated by the IAB). SIMID is a later phase. |
| `ima` | `tag` | Hands the break to Google IMA (§5). Only when the site picks Google as its network. |

Common fields for all ads: `id`, `clickUrl`, `label` ("Sponsored", localised), `advertiser`, `skipAfter`
(seconds, `null` = not skippable, overlays are always closable), `tracking` (§6), `weight` (to rotate between
alternatives), and `startAt`/`endAt` dates (flight).

Overlay layout: `position: 'bottom' | 'top' | 'start' | 'end' | 'corner-end'` with logical names, so RTL flips them.
`size: 'banner' | 'square'`. Overlays stay above the control bar's safe area and never cover the captions.

## 5. Loading and the plugin loader

- The plugin is not in `mudtail.blazor.js`. Pages load it on first use:
  `loadPlugin('./_content/<Layout>/mudtail.video.player.js')`, like the Animator. It is about 20–30 KB gz
  (estimate).
- Inside the plugin, every ad renderer is a dynamic `import()`. A page with only image ads never downloads `vast.js`
  or `ima.js`. Vite builds these as chunks next to the plugin file, and the plugin resolves them with
  `new URL('./chunks/…', import.meta.url)`, because runtime-loaded plugins cannot rely on the page's base.
- **Plan and creatives:** the player gets `adPlan` (object) or `adPlanSrc` (URL). Creative media are fetched only
  shortly before a break: at `at − preload` seconds (default 5 s) the runner preloads the next break's first creative
  (`<link rel=preload>` for images, `preload="auto"` on a hidden ad video, or a VAST fetch). It never preloads at page
  load. This saves data for viewers who never reach the break.
- **IMA** (optional): `ima.js` injects `https://imasdk.googleapis.com/js/sdkloader/ima3.js` only when a break of type
  `ima` is due, or when the plan says `network: 'ima'`. The SDK is not bundled, because Google requires it to be
  loaded from their URL.
- **HLS:** the content player uses native HLS where it exists (Safari). Elsewhere it uses an optional `hls.js`
  adapter, loaded through `ctx.mudtail.load`-style lazy import only when the source is `.m3u8`.
- `areas` vs plugin: keep it a plugin, not a `load('video')` area. Areas are for MudTail's own big components, and
  ads are product-specific. The plugin can still call `ctx.mudtail.loadPack` for its CSS.

## 6. Impressions and clicks

Events (one vocabulary, from VAST, so self-served and VAST ads report alike):

`breakStart`, `breakEnd`, `impression` (first frame shown, for images when ≥ 50 % visible for 1 s, as in the MRC
display rule), `start`, `firstQuartile`, `midpoint`, `thirdQuartile`, `complete`, `skip`, `close` (overlay),
`click`, `mute`/`unmute`, `pause`/`resume`, `error` (VAST error codes where they apply).

Each event goes three ways:
1. `emit('ad', { event, breakId, adId, position, time, … })` → the page, or `OnMudEvent("ad", …)` in .NET.
2. **Beacons** defined on the ad (`tracking: { impression: [url…], complete: [url…], click: [url…] }`) or in its
   VAST. These are sent with `navigator.sendBeacon`, falling back to `fetch(keepalive)` or an image pixel, with
   macros expanded: `[TIMESTAMP]`, `[CACHEBUSTING]`, `[ADPLAYHEAD]`, `[ERRORCODE]`.
3. **First-party reporting** (self-served ads): one configurable endpoint (`reportUrl`). Events are batched and
   flushed every 10 s and on `pagehide`. The platform stores counts per creative, break and day. This is a small
   backend piece, likely in the existing Media or a new Ads module (open question).

Visibility uses IntersectionObserver. An impression is not counted while the player is off screen or the tab is
hidden. Clicks open `clickUrl` in a new tab (`noopener`) and pause the ad. The click beacon fires before the
navigation, and the URL is validated (http/https only).

Viewability and verification for third-party demand (OMID): out of scope for v1. VAST `AdVerifications` are ignored
and reported, and a later phase can add the OM SDK.

## 7. Accessibility

- **Keyboard:** the player is a group with a toolbar. Space/K plays or pauses, ←/→ seek 5 s (they swap in RTL), J/L
  seek 10 s, M mutes, C toggles captions, F toggles fullscreen, Home/End jump. During a linear ad, seeking is
  disabled; Tab reaches "Skip ad" once it is enabled, and "Visit advertiser".
- **Skip and close:** "Skip ad" is a real `<button>` that counts down ("Skip in 5", using `aria-disabled`, not
  `disabled`, so it stays focusable and is announced). Overlays have a close button (×, 44×44 px target) with
  `aria-label` "Close ad". Esc closes an overlay.
- **Announcements:** a polite `aria-live` region announces "Advertisement, 15 seconds" at break start, and "Video
  resumes" at the end. The ad layer has `role="region"` with `aria-label` "Advertisement". Focus moves to the skip
  button only if focus was inside the player.
- **Captions:** content tracks use `<track kind="captions">` (WebVTT), rendered in MudTail's own caption box (not
  native), so they can be styled and placed above overlays. Video ads take captions from VAST `ClosedCaptionFiles` or
  from an `ad.captions` VTT. Image and GIF ads require `alt`, and the editor blocks saving without it.
- **Reduced motion:** no GSAP entrance animations (fade only, or none). GIF ads show their static frame. Muted
  autoplay of ad videos is off. The countdown is updated as text with no animation.
- **Never trap:** a non-skippable ad longer than 30 s is rejected by the editor (configurable). Pausing during an ad
  is always allowed (WCAG 2.2.2).

## 8. RTL and Arabic

- The layout uses logical properties (`inset-inline-start`, `margin-inline-end`). The progress bar and seek keys
  follow `dir` (in Arabic, time flows from right to left like the rest of the UI, matching YouTube's RTL behaviour).
  The video image itself is never mirrored.
- Time and counts use `ctx.mudtail` numerals (`latn`/`arab` setting from `init`).
- Messages go through `t()` with keys `video.*` and `video.ad.*`. The Arabic file ships with the plugin
  (`messages.ar.js`), with proposed texts: إعلان (Ad), إعلان ١ من ٢, تخطي الإعلان (Skip ad), تخطٍ خلال ٥
  (Skip in 5), زيارة المعلن (Visit advertiser), إغلاق الإعلان (Close ad), برعاية (Sponsored), يُستأنف الفيديو
  (Video resumes), الترجمة (Captions). These need review by an Arabic editor.
- IMA, if used, needs `setLocale('ar')` before its AdsLoader is created. The player passes the current locale and
  recreates the loader on a `locale` change between videos.

## 9. Theming

Tokens through the plugin's `tokens` key. Colours default to MudTail palette variables, so the default layout's
branding carries over:

| Token | Default |
| --- | --- |
| `video-bg` | `#000` |
| `video-controls-bg` | `color-mix(in oklab, #000 60%, transparent)` |
| `video-accent` | `var(--mud-palette-primary)` (progress, focus ring) |
| `video-ad-marker` | `var(--mud-palette-warning)` |
| `video-ad-badge-bg` / `-fg` | `var(--mud-palette-warning)` / `#111` |
| `video-skip-bg` / `-fg` | `rgba(0,0,0,.75)` / `#fff` |
| `video-caption-bg` | `rgba(0,0,0,.75)` |
| `video-radius` | `var(--mud-default-borderradius)` (`tailwind: 'radius'`) |

Styles live in `@layer components` with class prefix `mud-video`. `npx mudtail-plugin-css` generates Tailwind
utilities (`bg-video-accent`, …) for sites that restyle controls. Dark mode needs nothing extra: a player is dark in
both themes. Only the editor follows the theme.

## 10. Blazor WASM interop

Same shape as every MudTail plugin component, through the Default layout's shared runtime:

```csharp
var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/Layouts.Default/mudtail.video.player.js");

_player = await mud.InvokeAsync<IJSObjectReference>("create", "video-player", host, new {
    src = Video.Url, poster = Video.Poster, captions = Video.Tracks,      // [{ src, srclang, label, default }]
    adPlanSrc = $"/api/videos/{Video.Id}/ad-plan", autoplay = "muted",   // "none" | "muted" | "sound"
    reportUrl = "/api/ads/events", consent = Consent.Ads,                // see §11
}, DotNetObjectReference.Create(this));

[JSInvokable] public Task OnMudEvent(string name, JsonElement payload) => name switch {
    "ad" => Analytics.Ad(payload), "ended" => NextVideo(), "error" => Log(payload), _ => Task.CompletedTask };

await _player.InvokeVoidAsync("setConsent", new { ads = true, personalised = false });
await _player.InvokeVoidAsync("dispose");   // DisposeAsync
```

Handle methods: `play`, `pause`, `seek(t)`, `mute(bool)`, `setSource({src, adPlan})`, `setConsent`, `skipAd`,
`getState()` → `{ time, duration, paused, inAd, breakId }`. The editor handle: `getPlan`, `setPlan`, `setVideo`,
`save`, `undo`, `redo`, `isDirty`. It emits `save`, `change` and `pickmedia` (with a request id; .NET answers with
`completePick(requestId, media)`, the same request/response pattern MudDataTable uses).

A thin Razor wrapper (`<MudVideoPlayer>`, `<MudVideoAdEditor>`) is worth adding in the Layouts.Default RCL once the
JS API settles, not before. Typed C# records for the ad plan (`AdPlan`, `AdBreak`, `AdCreative`) live in a contracts
package, so the server validates the same schema as `resolvePlan`.

Static (server-rendered or Razor) pages can use the behaviour instead:
`<div data-mud="video" data-src="…" data-ad-plan-src="…"></div>`.

## 11. Risks

**Autoplay policies.** Chrome allows muted autoplay always, and sound only after a user interaction or enough media
engagement. Safari plays only muted, inline, on-screen video, and Low Power Mode can block even that.
- The player calls `play()` and catches the rejection. It falls back to muted, then to a big play button.
- A pre-roll with sound therefore needs a click first. Click-to-play is the design default. With `autoplay: 'muted'`,
  the pre-roll plays muted with an "Unmute" button, and the impression is flagged `muted: true` (advertisers price
  these differently).
- `playsinline` is always set. Ads never start while the player is off screen.

**Ad blockers.** Blockers match URL patterns (`/ads/`, `ad.`, `doubleclick`, `imasdk`), class names (`.ad`,
`.advert`) and known ad hosts.
- Self-served creatives from first-party paths with neutral names (`/media/…`, class `mud-video__promo`) mostly
  survive. Third-party VAST and IMA are usually blocked.
- Whatever happens, a blocked ad must degrade to "no ad", never to a broken player. Hence the timeouts and the "failed
  counts as played" rule.
- Deliberately disguising ads to beat blockers is not recommended. It conflicts with the "Sponsored" labelling the
  design requires, and with blockers' acceptable-ads programs.
- An optional `adblock` event lets the site show a polite message.

**Privacy of ad tracking.**
- Self-served first-party counting (no cookies, no user id, aggregate counts) is the low-risk default.
- Third-party beacons, VAST and IMA set cookies and fingerprint. In the EU/UK they need prior consent (GDPR and
  ePrivacy), and Google requires an IAB TCF string (v2.3 for strings made since 1 March 2026).
- The player has a **consent gate**: `consent: { ads, personalised, tcString }`. With `ads: false`, only first-party
  aggregate events are sent, and third-party breaks are skipped. With `personalised: false`, IMA requests
  non-personalised ads (`npa=1`).
- The CMP (consent banner) is the site's job. The player only reads its signal.
- No ad request carries personal data from the platform. No user ids are put into tag URLs, which matches the
  platform's privacy rule.
- Retention of first-party ad event logs needs a decision (suggest 13 months aggregated, raw events 30 days).

**Other risks.**
- **Creative security:** HTML ads run only in sandboxed iframes, click URLs are validated, and SVG creatives are
  rendered as `<img>` (not inline).
- **CORS:** editor thumbnails and VAST fetches need CORS headers from media hosts.
- **Performance:** ad video decoding plus content decoding on low-end phones. Only one is playing at a time.
- **Live streams:** server-side ad insertion (SSAI) is a different architecture. This design is client-side only.
- **Measurement disputes:** without OMID, third-party buyers may not trust the numbers.

## 12. Recommended first milestone (M1)

**Self-served ads in the player-only edition, with no third-party code.**
1. `video-player` component and `data-mud="video"` behaviour: MP4, poster, WebVTT captions, MudTail controls,
   keyboard, RTL, tokens, Arabic messages, reduced motion, autoplay fallbacks.
2. Ad plan + scheduler (done as prototype) wired in: pre, mid, post and overlay; image, GIF and video creatives;
   pods; skip and close; "Ad x of y" badge; progress markers.
3. Events: `emit`/`OnMudEvent`, plus first-party batched `reportUrl`. Ad-supplied beacon URLs are supported but off
   unless `consent.ads`.
4. Demo page `demo/video.html`, unit tests for the scheduler and runner (fake clock), and a Blazor sample in one
   layout.
5. README section and a `docs/` page on the Astro site.

Not in M1: the editor (M2), VAST/VMAP (M3), IMA (M3, only if chosen), HTML ads (M2), OMID/SIMID, HLS adapter
(M2), backend reporting store (in parallel, needs the module decision).

M2: the editor (timeline, inspector, media picker callback, preview, validation, save) plus the C# plan contract and
an API to store plans per video. M3: VAST 4.x/VMAP, consent/TCF wiring, optional IMA adapter.

## 13. Open questions for the user

1. **Self-served, ad network, or both?** Self-served only (direct sponsors, house promos) keeps M1 small and private.
   If a network is wanted, which one: Google Ad Manager/AdSense for video via IMA, or another SSP that delivers VAST?
2. **Where does the ad data live?** A new `Module.Ads` (campaigns, creatives, flights, reports), or extend the Media
   module and the Content Designer? This decides who owns plans and reporting.
3. **Who places breaks?** Editors per video in the editor, rules per section ("every sports video > 3 min gets a
   mid-roll at 50 %"), or both? Rules suggest a server-side plan generator, and maybe Elsa workflows.
4. **Video sources:** MP4 only, or HLS/DASH from a streaming service? Any live streams (which would point at SSAI)?
5. **Skip and length policy:** the default skip offset (5 s?), maximum non-skippable length, and the cap per video
   (`minGap`)?
6. **Muted autoplay** on article pages, or click-to-play only?
7. **Consent:** which CMP do the sites use, and do the sites serve EU/UK visitors (TCF needed)?
8. **Reporting needs:** are counts per creative/day enough, or is per-viewer frequency capping across videos wanted
   (that needs an identifier, so consent)?
9. **Arabic texts:** confirm the labels in §8 with an editor (إعلان vs إعلان ممول, etc.).
10. **The editor's home:** inside the Content Designer Studio as a panel, or a standalone admin page?

## 14. The prototype

`src/video/ad-schedule.js` + `ad-schedule.test.js` (9 tests, `node --test`):
- **Covers:** the ad plan format, offset parsing (start, end, seconds, clocks, %), validation with readable errors,
  ordering, pre/mid/post/overlay resolution, late duration, live streams, seek policies, `minGap`, and overlay windows.
- **Does not cover:** any DOM, the player, renderers, tracking, the editor, the plugin wrapper, build entries, or
  Blazor. It is not exported from MudTail's entry or built into any bundle yet.
