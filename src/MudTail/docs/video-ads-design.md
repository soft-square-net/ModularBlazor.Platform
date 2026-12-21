# MudTail Video: player, editor and in-playback ads (design)

Status: proposal, 2026-12-09, revised the same day with the user's decisions (§0). Nothing here is wired into
MudTail's builds or the Blazor interop yet. The only code is the ad scheduler prototype in `src/video/ad-schedule.js`
(with tests).

## 0. Decisions (user, 2026-12-09)

| Question | Decision | Consequence in this design |
| --- | --- | --- |
| Self-served or network | **Both** | The Ads Server decides per break: a self-served creative or a network tag (VAST/IMA). §15 |
| Where ad data lives | **A new Ads Server module** | Campaigns, creatives, rules, plans, capping and reports live there. §15 |
| Ads module naming | **`ModularBlazor.Modules.Ads.<Module Name>`** (global rule) | The Ads Server is `ModularBlazor.Modules.Ads.Server`; any later ads module (for example reporting or network adapters) uses the same prefix |
| Who places breaks | **Rules per section, and editors per video** | Section rules generate the plan. Per-video edits override it. §15.3 |
| Video sources | MP4, HLS and DASH, **live streams too** | HLS (hls.js) and DASH (dash.js) adapters in M1, loaded lazily; live ad breaks in §16 |
| Video hosting | **Hybrid (C)** | FFmpeg HLS packaging job in Media for VOD; self-hosted MediaMTX for everyday live; managed live per stream for big events. §17.3 |
| Managed live vendor (big events only) | **Not chosen yet** | The design does not depend on one: §16.4 lists what it must support. L1 runs on MediaMTX with the operator button |
| Skip delay, longest non-skippable ad, gap between breaks | **Settings, not constants**; the gap defaults to **2 minutes** | `policy` block in the plan, from the module's settings. §3 |
| Autoplay on article pages | **Lazy muted autoplay** | Starts muted when the player scrolls into view; never loads before. §11 |
| Audience and consent | **Global, EU and UK included** | An IAB TCF v2.3 CMP is required. Third-party and capping need consent. §11 |
| Frequency capping | **Per viewer, across videos** | A first-party, consent-gated viewer key, capped on the server. §15.4 |
| Arabic labels | To be confirmed by an Arabic editor | Still open (§13) |
| Editor's home | **Its own admin page** | In the Ads Server module's admin UI, not in the Content Designer. §15.5 |
| Google demand (vital goal) | **Serve Google AdSense / Ad Manager ads with header bidding and minimum-price control** | GAM with AdSense backfill, Prebid.js + our Prebid Server, CPM floors. §18 |
| House campaign pricing | **CPM or flat-rate sponsorship only; no CPC** | Sponsorships always win their booked breaks; CPM campaigns compete in the auction. §15.2, §18.4 |
| Geo pricing | **Floors and house prices per country tier**; Saudi Arabia is its own tier | Tiers: Saudi Arabia, Kuwait, UAE, Egypt, USA, Other Gulf, Europe, Rest of world. §18.3 |
| Currency | **Entry in USD or local currency (SAR, AED, EGP, KWD); USD is the auction currency** | Anchor: USD for floors, local for house prices; daily conversion. §18.3 |
| Floors at launch | **Measure first** (2–4 weeks with a low protective floor), then set per tier with approval | §18.3 |
| Prebid Server | **Self-hosted from the start (G2), PBS-Go, production in a Gulf cloud region** | §18.2 |
| Display ads on the sites | **In scope, not only video** | Slot types, section rules, a per-article ads-off switch; display comes first in the Google track. §18.11 |
| Priority order | **Sponsorship first; house CPM campaigns compete on price; in listed countries house campaigns always win** | `houseAlwaysWinsCountries` is a stored admin setting, starting with Egypt. §15.2, §18.4 |
| Floor sync | **The Ads Server owns the floor table and syncs it to GAM through the API** | No hand-edited GAM floors; drift is flagged. §18.3 |
| Exchange rates | **SAR and AED fixed at their USD pegs; KWD and EGP from one daily exchange-rate API (free tier)** | Last known rate on failure; admin override; also the Prebid currency file. §18.3 |
| Accounts | **AdSense and GAM exist; no Ad Exchange yet** | Apply for AdX: refresh declarations need it. §18.1, §18.12 |
| Traffic | **About 8 M page views a month; video views unknown** | Free GAM is enough for display; the player's own reporting measures video views before G4. §18.12 |
| Ad networks | **None signed yet; house campaigns only** | G1 launches without SSPs; Prebid (G2) starts with 2–3 signed SSPs. The user contacts Google, SSPs and Amazon. §18.12 |
| CMP | **Google's free Privacy & messaging CMP to start** | Check Arabic/RTL, AMP and US-state messages before launch. §18.12 |
| Amazon | **Apply (UAM, and ask about TAM)** | §18.2 |
| Live with Google | **DAI is a goal** | Needs Ad Manager 360 Advanced; G7. §16.3, §18.8 |
| AMP | **The sites serve AMP pages** | G5 is needed. §18.8 |
| Ad blockers | **Google's recovery message, measured in Draft first** | Desktop only. §18.12 |
| Display refresh | **Every 30 s, at most 3 refreshes per slot, in view only** | No AdSense on refreshed requests; never sponsorships or video. §18.11 |

## 1. Goal and shape

A MudTail plugin, `video`, for the news, sports and art sites:

- **Player:** plays a video (MP4, HLS or DASH through lazy adapters) with MudTail-styled controls and captions.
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
  The default is **120 s**, and it comes from the plan's `policy` block (below). An explicit scheduler option wins.
- Live streams (`duration` = Infinity): percentages stay pending, and a post-roll is an error. Mid-rolls in live
  streams do not come from the plan at all: they come from cues in the stream (§16).

**Policy.** These values are settings in the Ads Server module, not constants in the player. The server writes them
into every plan it serves, and the player only reads them:

```json
"policy": { "minGap": 120, "skipAfter": 5, "maxNonSkippable": 30, "maxPodLength": 90, "seek": "last" }
```

| Key | Default | Meaning |
| --- | --- | --- |
| `minGap` | 120 s | Least content time between two linear breaks |
| `skipAfter` | 5 s | Skip button appears this long into a skippable ad (an ad's own `skipAfter` wins) |
| `maxNonSkippable` | 30 s | Longer non-skippable creatives are refused when saving and when serving |
| `maxPodLength` | 90 s | A pod is cut after this much ad time; the rest of its ads are dropped |
| `seek` | `last` | Seek-over policy (above) |

Settings can be overridden per section (sports may differ from news) and per video. Precedence: video > section >
site.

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

Overlay layout: `place: 'bottom' | 'top' | 'start' | 'end' | 'corner-end'` with logical names, so RTL flips them
(`place`, not `position`: the resolved break already uses `position` for pre/mid/post).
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
- **Streaming (decided: MP4, HLS and DASH):** a small source-adapter interface (`attach(video, src)`, `levels`,
  `setLevel`, `dispose`) with three implementations, each a lazy chunk:
  - `mp4`: plain `<video src>`, no extra code.
  - `hls`: native HLS where the browser has it (Safari, iOS); `hls.js` elsewhere, loaded only for `.m3u8`.
  - `dash`: `dash.js`, loaded only for `.mpd`. DASH does not play natively anywhere, and iOS Safari supports neither
    MSE-based player well, so sites should also publish HLS for iPhones.
  hls.js (~70 KB gz) and dash.js (~200 KB gz) are only fetched when such a source plays. The ad renderers stay on
  progressive MP4/WebM creatives; ads are not streamed.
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
   flushed every 10 s and on `pagehide`. The Ads Server stores counts per creative, break, day and country tier.

For Google and header-bidding demand, two more feeds join these (§18.6): **Prebid analytics** (every bid, timeout,
win and floor applied, posted to the Ads Server) and a nightly **GAM report pull** through the Ad Manager REST API.
One dashboard shows all three.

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
- **Decided: lazy muted autoplay on article pages** (`autoplay: 'lazy-muted'`). Until the player is near the
  viewport (IntersectionObserver, `rootMargin: 200px`), only the poster is shown: no video, plan or ad requests.
  When at least 50 % of it is visible, it fetches the plan and starts muted. It pauses when scrolled out (below 20 %
  visible), and does not restart a finished video.
- The pre-roll therefore usually plays muted, with an "Unmute" button. Its impression is flagged `muted: true`, and
  the Ads Server should only pick creatives marked "suitable for muted start" (or with captions) for such breaks.
  Network tags get the matching signal (IMA `setAdWillPlayMuted(true)`, VAST `[PLAYERSTATE]`/`[CLICKTYPE]` macros).
- A click or tap anywhere on a muted player unmutes it, rather than opening the ad. The click-through is a separate
  "Visit advertiser" button, so the first tap is never an accidental ad click.
- Reduced motion or Data Saver (`navigator.connection.saveData`) turns autoplay off; the poster and a play button
  show instead.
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
  counts of our own ads are sent (`impression` and `click`, with the ad's id and nothing else), and third-party breaks are skipped. With `personalised: false`, IMA requests
  non-personalised ads (`npa=1`).
- **Google's rules:** for EEA, UK and Swiss traffic Google requires a **Google-certified** CMP using TCF and listing
  Google (vendor 755). TCF v2.3 has been mandatory for TC strings created since 1 March 2026. A missing or invalid
  string gets only "Limited Ads". Prebid reads the same signal through its `consentManagementTcf`, `tcfControl` and
  `consentManagementGpp` modules. Whether Prebid.js supports TCF v2.3 is not yet verified; check before choosing
  the CMP.
- **Decided: the sites serve everyone, EU and UK included.** So a TCF v2.3 CMP (consent banner) on every site is a
  prerequisite for network ads, and consent is checked even outside the EU (one code path, simplest to defend). The
  CMP is the site's job. The player reads its signal through the standard `__tcfapi` call (and `__gpp` for US
  states), and passes the string on to the Ads Server and to network tags (`gdpr`, `gdpr_consent`, `[GDPRCONSENT]`).
- **Per-viewer capping (decided) needs an identifier.** It uses a random first-party viewer key (§15.4), set only
  after consent for TCF purpose 1 (store/access on a device). Without it, capping falls back to the current page
  session, and network ads are non-personalised. **User ids (G2.5 H3, decided 2026-12-09, replacing the earlier rule that
  no user id is ever sent):** SharedID, ID5 and UID2 may be sent to bidders only with a personalised TCF decision
  (purposes 1, 3 and 4; or outside GDPR) *and* consent for the provider's vendor, the latter enforced by Prebid's `tcfControl`; each provider has its own admin switch
  and is off by default. A raw email is never sent: UID2 sends a hashed email to the UID2 operator and an opaque token to
  bidders. No id is set from account data (no user id, email or account id of ours is ever sent to a network). SharedID is
  first-party; ID5 (and The Trade Desk for UID2) are third parties, so the privacy policy must list them.
- Retention of ad event logs needs a decision (suggested: raw events 30 days, aggregates 13 months, viewer cap
  counters expire with their window, at most 30 days).

**Other risks.**
- **Creative security:** HTML ads run only in sandboxed iframes, click URLs are validated, and SVG creatives are
  rendered as `<img>` (not inline).
- **CORS:** editor thumbnails and VAST fetches need CORS headers from media hosts.
- **Performance:** ad video decoding plus content decoding on low-end phones. Only one is playing at a time.
- **Live streams:** see §16. The risks there are cue timing, everyone's break starting at the same instant, and
  ad blockers (client-side live ads are as blockable as VOD ones).
- **Measurement disputes:** without OMID, third-party buyers may not trust the numbers.

## 12. Milestones (revised after the decisions)

The decisions add a backend module and network demand, so the work splits into a MudTail track and an Ads Server
track that meet at the plan contract. M1 stays free of third-party code.

**M1: self-served ads end to end.**
1. MudTail `video` plugin, player edition: MP4, HLS and DASH adapters (lazy), poster, WebVTT captions, controls,
   keyboard, RTL, tokens, Arabic messages, reduced motion, lazy muted autoplay.
2. Ad plan + scheduler (prototype done) wired in, with the `policy` block: pre, mid, post and overlay; image, GIF and
   video creatives; pods; skip and close; "Ad x of y"; progress markers.
3. Ads Server module, minimal: creatives (from Media), campaigns with flights, **section rules**, the plan endpoint
   (`GET /api/ads/plan?video=…&section=…`), settings with the policy defaults, and event ingest with daily
   aggregates. Per-viewer capping without consent falls back to session capping.
4. Demo page, unit tests (scheduler, runner with a fake clock, rule engine), and one Blazor news layout using it.

**M2: the editor and per-video plans.** The admin page in the Ads Server module (§15.5), per-video overrides,
preview, validation, HTML ads, and reports pages. Per-viewer capping across videos with the consented viewer key.

**M3: network demand.** Now planned in detail as phases G0–G7 (§18.8): Google Ad Manager with AdSense backfill,
Prebid.js plus our own Prebid Server, the house bidder, CPM floors per country tier, and video through Prebid video,
GAM and the IMA SDK. Generic VAST 4.x/VMAP parsing stays for other networks.

**L1: live, client-side (after M1, alongside M2).** Cues from HLS/DASH metadata and the operator's "Go to break"
button; pods fitted to the break with a slate; join pre-roll; return to the live edge; prefetched live pods (§16).

**L2: live, server-side (with or after M3).** An SSAI provider stitches ads into the stream; the player only reads
ad markers (§16.3).

**Later:** OMID verification, SIMID interactive ads.

## 13. Open questions (still to decide)

1. **Live streaming setup (not chosen yet, 2026-12-09):** pick the encoder or streaming service against the checklist
   in §16.4. Also still open: who presses "break" in the control room, and whether rights-holder rules forbid
   replacing breaks in some streams (common in sports).
2. ~~Google demand and header bidding~~ **Answered 2026-12-09**, see §18.12.
3. ~~Which CMP?~~ **Decided 2026-12-09: Google's free Privacy & messaging CMP** (Google-certified, TCF v2.3, vendor
   755). It must exist before G0 and before the viewer key. A paid vendor only if cross-domain consent or full
   banner control is needed later.
4. **Arabic labels:** an Arabic editor still has to confirm the §8 texts (for example إعلان vs إعلان ممول). This is
   your action.
5. **Retention:** raw events 30 days, aggregates 13 months, cap counters at most 30 days: confirm or change.
6. **Settings defaults besides the gap:** skip after 5 s, non-skippable at most 30 s, pod at most 90 s: confirm or
   change.
7. **Cap rules:** how many ads per viewer per hour/day by default (suggest 6 per hour, 20 per day), and per campaign?
8. **Rule engine scope:** plain conditions (section, video length, tags, category) in M1, or Elsa workflows for
   rules as well? Suggest plain rules in M1.

## 14. What is built (MudTail side of M1 and M2, 2026-12-10)

The `video` plugin exists in `src/video/`, in two editions built like the Animator's:

| Build | File | Size (gzip) |
| --- | --- | --- |
| player | `dist/mudtail.video.player.js` (`npm run build:video`) | 16 KB |
| full (player + editor) | `dist/mudtail.video.js` | 24 KB |
| lazy chunks | `chunks/video-hls.light-*.js` (hls.js light), `chunks/video-dash.all.min-*.js` (dash.js) | 128 KB, 270 KB |

- **Player** (`player.js`): MP4, HLS (hls.js light where MSE exists, native HLS on iPhone) and DASH (dash.js), loaded
  only for their source types; poster; WebVTT captions in our own caption box; controls with ad markers; keyboard
  (§7, arrows swap in RTL); full screen; live badge; lazy source attach and lazy muted autoplay (IntersectionObserver,
  half on screen); the scheduler wired in (pre/mid/post, overlays, seek policies, `minGap`); `playBreak()` for the live
  "Go to break" button; Arabic texts; reduced motion.
- **Ads** (`ads/`): image, GIF (static frame under reduced motion, `srcVideo` alternative), video (quartiles) and
  sandboxed HTML renderers with load timeouts; pods with "Ad 1 of 2 · 0:12", a skip button that counts down
  (`aria-disabled`, focus moves to it only if focus was in the player), "Visit advertiser"; overlays with close (×,
  Esc); `planPod` applies flights, weighted rotation (`slot` + `weight`), the non-skippable limit and the pod
  length; beacons with VAST macros and batched first-party reporting (`reportUrl`), both behind the consent gate,
  except the impressions and clicks of the Ads Server's own ads (ids like `video:12`), counted without consent and
  without cookies so that a campaign stops at its goal (2026-12-21).
- **Editor** (`editor/`): load a video, timeline with draggable breaks (arrow keys too), add pre/mid/overlay/post,
  inspector for every break and ad field, media picker through `pickmedia` / `completePick`, validation that blocks
  saving (alt text, sources, safe URLs, non-skippable limit, pod length, overlay types), undo/redo, preview in the
  real player with tracking off, `save` event with the plan JSON.
- **Demo:** `demo/video.html` (`npm run dev`, then `/video.html`; `?kind=hls|dash|mp4`, `?tab=editor`).
- **Tests:** `node --test src/video/*.test.js`: 27 pass (scheduler, live cues, pod planning, macros, sources, the
  editor model and validation, the two editions).
- **Google ads, G4's player half (2026-12-21):** ad type `ima` (`ads/ima.js`) plays a VAST tag through Google's IMA SDK,
  with consent only. The SDK is fetched as the player nears the screen: on a first visit it took about 6 s here, most
  of the 8 s limit. `fallbackOnly` ads stand in for no fill, a blocker, no consent or a late answer, so an `auction`
  break is an `ima` ad followed by the house ad (§15.2, step 4). Previews show a placeholder, never an ad request.
  Seen in Chromium with Google's public test tags: impression, quartiles, click-pause, resume, skip and no fill.
  The Ads Server's plan endpoint marks the breaks and builds the tag (its README, "Ads in videos (G4)"); Module.Site
  gives published players the plan's address, the report's address and the CMP's answer.
  **Still open in G4:** Prebid video (`buildVideoUrl`) and GAM video units.
- **Not yet:** VMAP, timeline thumbnails (need CORS on the media host), quality menu (the adapters
  expose `levels`), the Blazor Razor wrappers, Prebid video, SIMID/OMID, and anything server-side (the Ads Server's
  plan endpoint and event ingest are in its own repository). Checked in the in-app browser (Chromium) only: Safari,
  iOS and Firefox are untested, and the Arabic ad labels still need an Arabic editor's review.

## 15. The Ads Server module

A new platform module, `ModularBlazor.Modules.Ads.Server` (its own repo), with an API, admin pages and
a store. MudTail stays a client library; it never decides which ad to show.

### 15.1 Data

| Entity | Main fields |
| --- | --- |
| Advertiser | name, contact, status |
| Campaign | advertiser, flight (start/end), priority, budget/goal (impressions), sections, targeting, caps |
| Creative | type (image, gif, video, html, vast, ima), media reference (Media module), alt text, captions, duration, skippable, muted-suitable, click URL, approval state |
| Campaign pricing | model (`cpm` or `sponsorship`; no CPC, §18.4), CPM per country tier in the tier's currency, or flat price per period |
| Network source | kind (vast, vmap, ima, **gam**: VAST tag template with `cust_params` and Prebid keys), tag URL template, priority, sections, timeout |
| Country tier | name, ISO country codes, entry currency, single-country overrides (§18.3) |
| Floor rule | site > section > format > size > device > country tier → CPM floor (entered value, currency, USD value), mode (hard / target), audit log |
| Bidder config | SSP, on/off per site, params, client or server side; generates the Prebid config, PBS stored requests and ads.txt lines |
| GAM mapping | network code, ad-unit map, key-value names, Prebid line-item set |
| Exchange rate | currency, USD rate, day, source, flagged moves |
| Section rule | section, conditions (video length, category, tags), breaks to add (pre, mid at time or %, post, overlay), policy overrides |
| Video plan override | video id, edited breaks, locked flag (rules no longer change it), policy overrides |
| Settings | site policy defaults (§3), privacy and retention, network on/off |
| Event aggregate | day, creative, campaign, section, break position, event, count, muted count |
| Viewer cap counter | viewer key (hashed), campaign or global, window, count, expiry |

### 15.2 Serving a plan (decisioning)

`GET /api/ads/plan?video={id}&section={key}&duration={s}` with the consent string and, when consented, the viewer
key, returns the plan JSON the player reads.
1. **Layout:** the video's override if it is locked; otherwise the section rules (most specific match), with the
   video's edits applied on top. Policy = video > section > site settings.
2. **Sponsored breaks first:** if a **flat-rate sponsorship** has booked this break (section, position, period),
   its creative fills it with no auction. The break is marked `sponsor`.
3. **Countries where house campaigns always win:** if the viewer's country is in `houseAlwaysWinsCountries`
   (a stored admin setting, starting with Egypt) and an eligible house CPM campaign matches, it fills the break
   with no auction (marked `house`). Networks and Google fill only what is left.
4. **Everything else is an auction:** the break is marked `auction`. The player runs Prebid video (with our
   **house bidder** for CPM campaigns, §18.5), builds the GAM VAST tag and plays it through IMA. GAM's unified
   auction then picks the best of house CPM bids, SSP bids and Google demand, above the floors (§18.3). Without
   consent for network ads, or with network ads off, an `auction` break falls back to the best eligible house CPM
   campaign. If there is none, the break is dropped.
5. The response is cacheable per section, duration and country tier when no viewer key is involved; with a viewer key it is
   `private, no-store`.

**Changed 2026-12-09 (from the Ads module research):** "self-served always wins" now applies only to sold
sponsorships. CPM house campaigns compete in the auction at their real CPM. Otherwise a 0.30 USD house ad would
beat a 3.00 USD Google bid. Eligibility still applies to house bids (flight, targeting, caps, approval,
muted-suitable).

### 15.3 Rules per section and edits per video (decided: both)

- An editor defines rules per section, for example "Sports, videos over 3 min: pre-roll; mid-roll at 50 %; overlay at
  00:30 for 15 s".
- The per-video editor (§15.5) opens the rule-generated layout. Changes are saved as an override for that video.
  "Reset to section rules" drops the override.
- A **locked** override ignores later rule changes; an unlocked one is re-merged, and the editor shows what the
  rules changed.
- Rules only place breaks. Which ad fills them is decided at serving time (§15.2), so a video's layout never names a
  campaign unless an editor pins one ("this break is sold to X").

### 15.4 Per-viewer capping across videos (decided)

- **Viewer key:** a random 128-bit id in a first-party cookie (`mt_av`: `HttpOnly`, `Secure`, `SameSite=Lax`,
  30 days). The Ads Server sets it on a plan response only when the request carries a TC string with consent for
  TCF purpose 1, and deletes it when consent is withdrawn. Scripts never read it, it is not linked to the user's
  account, and it is never sent to networks.
- The server stores counters by a salted hash of the key, per campaign and global, per window (hour, day, flight),
  and expires them with the window.
- At serving time, campaigns over their cap are skipped. The player reports `impression` events with the key, which
  increment the counters.
- Without consent: no key, counters per page session in the player only (the scheduler's `played` set plus a
  session count), and network ads are non-personalised.
- Signed-in viewers are treated the same (no account link), so the cap does not need the Identity service.

### 15.5 The admin page (decided: its own page)

A route in the Ads Server module's admin area (for example `/admin/ads/videos/{id}/breaks`), not inside the Content
Designer. It hosts the MudTail `video-editor` component (the full plugin edition):
- Loads the video from Media and the current layout from `GET /api/ads/videos/{id}/layout` (rules plus override).
- Timeline, inspector, preview with tracking off, validation against the same policy settings.
- Pin a campaign or creative to a break, or leave it to decisioning.
- Save → `PUT /api/ads/videos/{id}/layout`. Permissions: `Ads.Layouts.Edit`, `Ads.Campaigns.Manage`,
  `Ads.Settings.Manage`, `Ads.Reports.View`.
- Other admin pages: campaigns, creatives (with approval), section rules, network sources, settings, reports.

## 16. Live streams (decided: yes)

In a live stream there is no timeline to place breaks on in advance. A break happens when the programme goes to
one: half-time, a pause in a press conference, a planned commercial slot. So live breaks are **cue-driven**, while
everything else (renderers, Ads Server decisioning, capping, reporting, accessibility) is shared with VOD.

### 16.1 Where cues come from

| Source | Carried as | Notes |
| --- | --- | --- |
| Encoder / production switcher (preferred) | SCTE-35 markers, in HLS as `#EXT-X-DATERANGE … SCTE35-OUT=…, PLANNED-DURATION=90` (or the older `#EXT-X-CUE-OUT:90` / `#EXT-X-CUE-IN`); in DASH as an `EventStream` or `emsg` box with `urn:scte:scte35:2013:*` | Frame-accurate and in the stream itself, so every viewer sees it at the same point in the programme, whatever their delay. |
| Operator button in the Ads Server ("Go to break, 90 s") | A cue pushed over the platform's realtime channel (SignalR), stamped with the stream's `PROGRAM-DATE-TIME` | For streams whose encoder cannot insert SCTE-35. The player holds the cue until its own playback clock reaches that time, because viewers are 5–30 s behind real time. |
| Schedule (planned slots) | The Ads Server turns a schedule into cues | For programmes with fixed commercial slots. |

The player reads cues with the HLS/DASH adapters (hls.js and dash.js both expose these events; native Safari HLS
exposes DATERANGE through `TextTrack` cues of kind `metadata`). `live-cues.js` parses the playlist forms.

### 16.2 Client-side live ads (L1, recommended first)

On a cue:
1. **Fit the pod to the break.** At join (and again every few minutes) the player asks the Ads Server for ranked
   **live pods** for this stream, so the cue itself triggers no request. When a cue arrives, `liveBreak()` fits the
   ranked ads into the time left in the break (a late joiner gets only the remaining time) and fills the rest with a
   **slate** (a house promo or a "back shortly" card, set per stream). A pod never overruns the break.
2. **Play it over the stream.** The content keeps playing underneath, muted and hidden, so the player stays at the live
   edge. When the cue ends (or `SCTE35-IN` / `CUE-IN` arrives early), the ad stops, even mid-creative, and the
   programme is shown again. A shortened ad is reported as `skip` with reason `break-ended`, not as `complete`.
3. **No seeking into ads, and no replays.** In a DVR window, seeking back over a past break plays the programme (or
   the stream's own break content), not a new pod.
4. **Join pre-roll.** Joining a live stream may play one pre-roll (setting `livePreroll`, default on, at most 15 s),
   then jump to the live edge. A join during a break goes straight into the break's remaining time.
5. **Overlays on live** come from an operator button or a cue class (for example a sponsor's logo during a replay).

Settings added to the policy for live: `livePreroll`, `livePrerollMax` (15 s), `liveMinUseful` (5 s: less than this
left, show the slate only), `slate` (creative id per stream), and `liveReplacement` (on/off per stream, for rights
rules).

**Scale.** Every viewer reaches a break within the same few seconds. Prefetched pods avoid a request spike at the
cue; impression beacons are batched and sent with 0–5 s random jitter; creatives are served from the CDN with long
cache lifetimes; and the Ads Server's cap counters take batched increments.

**Limits of the client-side approach:** ad blockers remove it, like VOD ads; switching from stream to ad video can
show a short black frame on weak devices; and smart TVs and casting (AirPlay, Chromecast) play the raw stream, so
those viewers see the programme's own break content instead of our ads.

### 16.3 Server-side ad insertion (L2)

A stitching service replaces the break's segments in each viewer's playlist with ad segments, so the ad *is* the
stream. Options: Google Ad Manager **Dynamic Ad Insertion** (pairs with a Google network, but needs the paid
**Ad Manager 360 Advanced** contract), **AWS Elemental MediaTailor** (the route without 360; it can call GAM or our
Ads Server as its ad decision server), or similar services from CDNs and streaming vendors.
- **Gains:** seamless switch, hard for ad blockers to remove, and it works on TVs, casting and native iOS players.
- **Costs:** paid per stream hour or per ad, a vendor dependency, a playlist per viewer (more CDN work), and
  self-served creatives must be transcoded into the stream's renditions in advance.
- **Player role:** it does not render ads. It reads the ad markers the stitcher leaves in the playlist to show "Ad 1
  of 2", disable seeking, announce the break to screen readers, and (for providers that use client-side tracking)
  send the beacons. The Ads Server acts as the ad decision server the stitcher calls, so campaigns, rules, capping
  and reports stay in one place.

**Recommendation:** L1 first, because it reuses everything from M1 and needs only cue markers from the encoder. Move
to L2 when live network demand matters (networks often expect SSAI for live) or when TV and casting viewers count.
The cue and pod model is the same in both, so L1 work is not thrown away.

### 16.4 Choosing the live encoder or streaming service (not chosen yet)

The player and the Ads Server do not depend on a particular vendor, because they only read standard HLS/DASH and
standard cue markers. Whatever is chosen should meet this checklist:

| Need | Why | Must / should |
| --- | --- | --- |
| HLS output (fMP4 or TS), optionally DASH as well | The player's adapters; native playback on iPhones needs HLS | Must |
| SCTE-35 break markers in the output, as `#EXT-X-DATERANGE` (preferred) or `#EXT-X-CUE-OUT/IN` | Frame-accurate live breaks (§16.1) | Must for L1 at full quality; without it L1 uses the operator button only |
| A way to trigger a break: a hardware switcher, an API call, or a button in its console | So the Ads Server's "Go to break" button can also put the marker into the stream | Should |
| `#EXT-X-PROGRAM-DATE-TIME` in the playlists | Lines up operator cues and reports with the programme | Must |
| A DVR window (for example 1–2 hours) and an archive to VOD after the event | Rewind during the event; the recording becomes a normal video with VOD ad breaks | Should |
| Low-latency HLS (LL-HLS) | Lower delay for sport; it needs the cue handling to work with partial segments | Optional |
| Works with a server-side ad insertion service (Google DAI, AWS MediaTailor, …) | The L2 step (§16.3) | Should |
| Delivery through the CDN the sites already use, with token-protected URLs | Cost, and protecting rights-restricted streams | Should |
| Arabic captions: 608/708 or WebVTT caption tracks in the output | Accessibility on live (§7); live captions usually come from a captioning service or speech-to-text | Should |

Typical families to compare when the time comes: a managed cloud pipeline (for example AWS Elemental MediaLive with
MediaPackage), a streaming server you host (for example Wowza or Nimble), or a CDN or video platform's own live
service. All of them can produce HLS with SCTE-35 in principle, but the exact marker format, trigger API and costs
must be checked per product before choosing.

**What can start before the choice:** the VOD milestones (M1, M2) do not need it. L1 can be built and tested with a
local test stream that has DATERANGE markers (for example produced with FFmpeg plus a small playlist rewriter in the
demo) and with the operator button, then pointed at the real encoder once it is chosen.

## 17. Hosting the video: platform storage, managed services or self-hosting

Today the Media module stores a video as a file in the Storage module's blob store (`MediaKind.Video`), with no
transcoding or HLS packaging. VOD and live need different things, so they are compared separately.

### 17.1 The options

| | A. Platform storage + managed live | B. Fully self-hosted | C. Hybrid (recommended) |
| --- | --- | --- | --- |
| VOD | Media/Storage keeps the MP4; a cloud transcoder (for example AWS MediaConvert) makes the HLS/DASH renditions | Media/Storage keeps the MP4; our own FFmpeg worker makes HLS renditions | Same as B |
| Live | A managed live pipeline (for example AWS MediaLive + MediaPackage, or a video platform's live service) | MediaMTX takes the stream in (RTMP/SRT/WebRTC) and serves HLS; FFmpeg makes the quality ladder; our playlist rewriter adds break markers | B for everyday live (press conferences, studio shows); A for big events when needed (major matches) |
| Delivery | CDN in front of both | CDN in front of both | CDN in front of both |

### 17.2 Comparison

| Criterion | A. Managed | B. Self-hosted | C. Hybrid |
| --- | --- | --- | --- |
| Running cost | Pay per minute transcoded and per channel-hour live, plus egress | Servers (CPU, or GPU for live transcoding) and storage only, plus egress | Low day to day; managed cost only for big events |
| CDN egress (the largest cost at scale) | Same in all three | Same | Same |
| Operations work | Low: the vendor runs encoders, failover, scaling | High: patching, monitoring, failover, 24/7 on-call for live | Medium: VOD worker is easy (batch jobs, retries); live is self-run only for smaller events |
| Reliability for live | Vendor SLA, redundant pipelines | Only as good as our setup; a single MediaMTX box is a single point of failure | Critical events can go to the managed path |
| Live ad markers (SCTE-35) | Built in (MediaLive/MediaPackage write `DATERANGE`) | Not confirmed in MediaMTX: our playlist rewriter adds `DATERANGE` when the operator presses "break" | Both paths produce the same markers, so the player and Ads Server see no difference |
| Server-side ad insertion (L2) | Works directly with MediaTailor or Google DAI | Possible: those services accept any HLS with `DATERANGE` markers | Same as B, plus native for big events |
| Latency | Standard HLS; LL-HLS depends on the service | MediaMTX serves LL-HLS and WebRTC (very low latency) | Low-latency option for studio shows |
| Quality ladder (several resolutions) | Automatic | Needs FFmpeg transcoding: MediaMTX itself only relays the stream (it does not transcode) | Same as B for everyday live |
| Data control and privacy | Video passes through the vendor's cloud and region | Everything stays on our servers and region | Mostly ours |
| Vendor lock-in | High (APIs, pricing, formats) | None (open source: MediaMTX MIT, FFmpeg LGPL/GPL) | Low; the managed path is an add-on |
| Time to first live stream | Fast (configure a channel) | Slower (build the worker, rewriter, monitoring) | Medium: VOD first, live reuses the worker |
| Fit with the platform | External APIs to wrap | A natural `Module.Media` job and a small live service in Aspire | Both |

**Owncast** was left out as a component: it is a complete streaming site (its own page, chat, one stream per
install), so it would duplicate the news and sports sites instead of feeding them.

### 17.3 Decision (user, 2026-12-09): C, the hybrid, in this order

1. **VOD packaging inside the platform (with M1).** Add a Media job: on upload of a video, FFmpeg makes an HLS
   ladder (for example 1080p/720p/480p/360p, fMP4 segments) plus a poster and thumbnails, stored in Storage next to
   the original and served through the CDN. The MP4 stays as the fallback and the download. This is batch work, so
   it is cheap and needs no 24/7 operations. It also gives the ad editor its timeline thumbnails.
2. **Self-hosted live with MediaMTX (L1).** One MediaMTX service plus an FFmpeg quality ladder, run in Aspire
   locally and as a container in production, behind the CDN. The Ads Server's operator button drives the playlist
   rewriter, which writes `DATERANGE` break markers, so L1 works without a special encoder. Run two instances for
   failover before the first important event.
3. **Managed live for major events (when needed).** If a match needs a vendor SLA, very high audiences, or a rights
   holder demands it, use a managed pipeline for that event. The player, the markers and the Ads Server stay the
   same, so this is a configuration choice per stream, not a second build.
4. **Server-side ad insertion (L2)** later, on either path, because both produce the same markers.

**Why C:**
- It keeps the everyday cost low, and the earlier map research showed you prefer free options where possible.
- Videos and viewer data stay in the platform.
- It avoids lock-in, but still offers a paid managed path for the few events where reliability matters most.

**The main risk:** self-hosted live needs someone to watch it during broadcasts. If nobody can, start live on the
managed path (A) and move everyday shows to MediaMTX later.

## 18. Google demand, header bidding and price floors

Serving Google AdSense / Google Ad Manager ads, with header bidding and control of minimum prices, is a **vital
goal**. This section folds in the Ads module research of 2026-12-09, which has the full sources. The research is in
the notes of session `ads-module-research` (`ads-module-research.md`). Facts marked *unverified* there still need
checking with Google or the vendors.

### 18.1 Ad server: Google Ad Manager, with AdSense as backfill

| | AdSense alone | Google Ad Manager (free) | Ad Manager 360 |
| --- | --- | --- | --- |
| Header bidding | No | Yes (Prebid line items) | Yes, plus yield groups (banner on web only) |
| Our campaigns in the same auction | No | Yes | Yes |
| Price floors | None | Unified pricing rules (CPM), target CPM | Same, plus optimized floors |
| In-stream video | AdSense for video: needs > 40 % video content and > 2 M video impressions/month | Video ad units, VAST for IMA; free cap **800,000 video impressions/month** | Paid per impression, no cap |
| Live server-side insertion (DAI) | No | No | Only with **360 Advanced** |

**Decision: use GAM (free tier) as the ad server**, with AdSense linked so that it competes through dynamic
allocation. GAM needs an AdSense account to sign up anyway. Apply for Ad Exchange (AdX), directly or through an MCM
partner (*unverified* which path is open to us). Move to 360 only when the 800 k video cap, DAI or volume make it
pay. House ads served through GAM count towards the free limits too.

### 18.2 Header bidding: Prebid.js with our own Prebid Server

- **Prebid.js** runs in the browser inside a lazy MudTail chunk, built with only the modules we use (consent, floors,
  analytics, GAM video, the `prebidServer` adapter, and the bidders that must run in the browser). The winning bid
  reaches GAM as key-values (`hb_pb`, `hb_bidder`, `hb_cache_id`), matched by Prebid line items. Those compete in
  GAM's unified first-price auction with AdX and AdSense.
- **Prebid Server (PBS-Go), self-hosted from G2**: most bidders are called from our server, which keeps browser
  code and requests small on phones. It is the only way to header-bid on AMP pages. Its timeout sits 200–300 ms
  below the Prebid.js timeout. Prebid Cache (for video and AMP) runs beside it. Two instances run behind the load
  balancer, with monitoring. Production is in a **Gulf cloud region (UAE or Saudi Arabia)**; locally PBS runs as a
  Go container in Aspire.
- **User ID modules (G2.5 H3):** the Prebid build includes `userId`, `sharedIdSystem`, `id5IdSystem` and `uid2IdSystem`.
  The page config's `prebid.userIds` lists only the providers the admin enabled, and only those get `userSync.userIds`
  (Prebid starts only configured modules, so bidders receive no other source). Storage lasts at most 30 days. Consent rule and
  privacy-policy duties: §11 (consent bullets). UID2's client-side integration needs a reader identity from a sign-up
  that does not exist yet, so it is wired but does nothing until then.
- **Latency check per SSP:** an SSP whose bidding endpoint is only in Europe or the US adds a round trip to every
  auction from the Gulf. Ask each SSP where its endpoints are before signing, and drop or give a longer timeout to
  far-away bidders.
- **Price granularity:** custom buckets, fine where bids cluster and nothing below the floor. GAM allows 450 line
  items per order. Line items are generated through the GAM API, or with Prebid's Line Item Manager at first.
- **Timeouts (starting values, tuned from analytics):** 800 ms display, 1000 ms video pre-roll (the poster shows
  meanwhile), failsafe 3000 ms (then call GAM without bids).
- **Bidders to test** (no published data on Arabic/MENA performance, so test): Index Exchange, Magnite, PubMatic,
  OpenX and Criteo, plus Amazon (TAM/UAM) if invited. Start with 3–5 and cut those that never win.
- **Google Open Bidding** can run beside Prebid inside GAM (no page code, Google takes a share). It is optional.

### 18.3 Price floors: CPM only, per country tier, measured first

- **Floors are CPM everywhere.** GAM unified pricing rules and the Prebid Floors module both set minimum CPMs.
  GAM floors compare against the **net** bid, after Google's share. Neither GAM, AdSense nor Prebid has a CPC
  floor.
- **One source of truth:** the Ads Server owns the floor table and publishes it to the Prebid Floors module
  (a dynamic floors endpoint, also used by PBS) and to GAM's pricing rules **through the GAM API (decided)**.
  GAM floors are not edited by hand; the Ads Server flags any drift between GAM and its table. Prebid floors stay at or below GAM floors for the same slot, so Prebid never drops a bid GAM would take.
- **Country tiers (decided):** Saudi Arabia, Kuwait, UAE, Egypt, USA, Other Gulf (QA, BH, OM), Europe and Rest of
  world. Single countries can be overridden. Unknown and VPN traffic falls into Rest of world. Each floor rule
  (section × format × size × device) has a value per tier. GAM's limits (200 rules, 5 floors per rule) are why
  floors use tiers and not single countries.
- **Country lookup on our server:** the floors endpoint reads the viewer's country (CDN geo header or a self-hosted
  GeoIP database) and returns only that tier's table. The browser never needs to know its country.
- **Currency (decided):** prices are entered in USD or in the tier's currency (SAR, AED, EGP, KWD). USD is the
  auction currency, because a GAM network has one currency and Prebid compares bids in one. Rates update daily.
  The **anchor** is USD for floors and local currency for house prices. A daily move above a set percentage is
  flagged for approval. The admin page shows both figures ("EGP 25.00 ≈ USD 0.50, rate of …"). **Rate source (decided):** SAR and AED are fixed at their
  USD pegs (3.75 and 3.6725), changed only by an admin; KWD and EGP come once a day from one exchange-rate API on
  its free tier (vendor, limits and licence confirmed when building). On failure the last known rate stays, and an
  admin can override any rate. The Ads Server publishes the same table as Prebid's currency file
  (`conversionRateFile`), so floors, house prices and bid conversion use the same numbers.
- **Measure first (decided):** launch with only a low protective floor (the same in every tier) and full bid
  reporting for 2–4 weeks. Then set each tier's floor from the data: keep most of the fill, never above the median
  winning bid, and show the expected fill lost. Raise floors one step at a time, judged by revenue per 1,000 page
  views. The admin page suggests; a person approves every change. Re-check monthly, and around Ramadan, Q4 and big
  sports events.
- **Floor settings** (per site, overridable per section → format → size → device → tier): `floorCpm`, `floorMode`
  (`hard` | `target`), `targetCpm` (GAM only), entry currency and anchor, `rateSource`, `rateAlertPercent`,
  `geoSource`, `defaultTier`, `bidderTimeoutMs`, `pbsTimeoutMs`, `failsafeMs`, `bidders[]` and
  `deals.enforceFloor`. Every change is kept in an audit log. A "bids below floor" report shows what each floor costs.

### 18.4 House campaign pricing (decided: CPM or sponsorship, no CPC)

| Model | Advertiser pays | In the auction | Minimum price |
| --- | --- | --- | --- |
| **CPM** | Per 1,000 impressions, per country tier, in the tier's currency | Bids its CPM through the house bidder | Minimum CPM per tier, set after measuring |
| **Flat-rate sponsorship** | A fixed price per period (for example a section's pre-roll for a week) | Does not bid; always wins its booked breaks or slots | Agreed per deal |

**Priority (decided):** sponsorships first; then CPM house campaigns compete on price; but in the countries listed
in `houseAlwaysWinsCountries` (a stored setting on the settings admin page, permission `Ads.Settings.Manage`,
starting with `["EG"]`, every change logged) a matching CPM house campaign wins without an auction. This applies to
video breaks and display slots alike.

CPC selling is removed, and not planned for later. Clicks and click rates are still counted and reported for
every campaign, but they do not affect price or the auction.

### 18.5 The house bidder

The Ads Server answers as a Prebid bidder (`bidderCode: "house"`): a small custom Prebid.js adapter plus a PBS
adapter. For an `auction` slot or break, it returns the best eligible CPM campaign's real CPM (converted to USD) and
its creative (banner HTML or VAST). GAM line items for `hb_bidder=house` let it compete with SSPs and Google above
the same floors. House bids must be honest: no inflated prices. Capping, pacing and targeting stay in the Ads Server.

**Built for display slots (G3c, MudTail):** the `house` bidder is a Prebid module of our own
(`src/ads/prebid/house/houseBidAdapter.js`, copied into the Prebid tree by `build:prebid`). It makes **no network call**: the
plugin has the Ads Server's house reply (`bid: { cpm, currency: "USD", creative }` on a `bid` slot) and hands it over on
`window.__mudtailHouseBids[adUnitCode]`; the adapter answers from that, with the banner HTML built from one fixed template (escaped
values, no advertiser HTML, no script). Prebid's price floors, currency and TCF checks apply as for every bidder. Video breaks
(this section's VAST path) are not part of G3c.

**Built for display slots (G3d, MudTail):** refresh (decision 12) is `src/ads/refresh.js`, off unless the page config has
`refresh: { seconds (30-300), max (1-5) }` plus `refresh: true` on each slot the server allows. Waiting time counts only while the slot is half in view, the tab visible and the window
focused; the previous ad must have been viewable; bid outcomes only (never sponsor, house, direct deal, closed or empty slots); consent is read
again before each refresh; each refresh is a new Prebid auction without the house bidder. Details in the README, "Ad refresh (G3d)".

### 18.6 What goes where

- **MudTail `ads` plugin (new, display):** loads GPT and Prebid.js lazily, defines slots with reserved sizes (no
  layout shift), runs the auction when a slot nears the viewport (GPT lazy load), and treats a Blazor route change as
  a new page view (it destroys and redefines the slots). It is gated by consent.
- **MudTail `video` plugin:** an IMA renderer for `auction` breaks. Prebid video produces the GAM VAST URL
  (`buildVideoUrl`), and IMA plays it with `setAdWillAutoPlay`/`setAdWillPlayMuted`, `plcmt` and `vpmute` set.
  Google's video ads are always rendered by IMA, never re-hosted in our own renderer.
- **Ads Server:** country tiers, floors, exchange rates, the bidder config (which generates the Prebid config, PBS
  stored requests and ads.txt), the GAM mapping, the house bidder endpoint, the floors endpoint, Prebid analytics
  ingest, and a nightly GAM report pull through the Ad Manager REST API (a service account).
- **Ops:** PBS and Prebid Cache containers (in Aspire locally, in a Gulf region in production), and an `ads.txt` per
  site generated by the Ads Server.

### 18.7 Policies and risks specific to Google

- **Video placement:** declare `plcmt`. Only one player may autoplay in view. An ad must not autoplay until 50 % of
  the player is visible (our lazy muted autoplay already waits for 50 %). Controls must stay usable.
- **Refresh:** only when declared in GAM, at least 30 s for timed refresh. AdSense demand may never auto-refresh.
  Blazor route changes count as page views; confirm this with Google.
- **Ad code:** Google's code (GPT, AdSense, IMA) is never modified or wrapped beyond what Google documents.
- **Invalid traffic:** no incentivised clicks. The "tap unmutes, it does not click" rule in §11 helps.
- **ads.txt / sellers.json:** Google's line and every SSP's line on each site; ads.txt 1.1 fields
  (`OWNERDOMAIN`, `MANAGERDOMAIN`).
- **Ad blockers:** GPT, Prebid and IMA are blocked by common lists. Google's ad-blocking recovery message is free but
  works on desktop only.
- **Core Web Vitals:** ads load after the content and never block Blazor's start-up. Slot sizes are reserved, and
  INP and LCP are measured before and after.

### 18.8 Phases (Google track)

| Phase | Ads Server | MudTail | Accounts and operations |
| --- | --- | --- | --- |
| G0 Prerequisites | GAM network code, ad-unit map, ads.txt generator | — | AdSense and GAM accounts, Google-certified TCF v2.3 CMP, ads.txt on every site |
| G1 GAM display (§18.11) | Slot types and section rules, per-article ads-off switch, house display creatives; country tiers; low protective floors synced to GAM by API | `ads` plugin: GPT, lazy slots, route handling, consent | AdSense linked (dynamic allocation); apply for AdX/MCM |
| G2 Prebid + our PBS | Bidder config → Prebid config and PBS stored requests; floors endpoint; Prebid analytics; line items | Prebid.js build with `prebidServer` | SSP contracts (incl. calls from our PBS); PBS and Prebid Cache in a Gulf region. **The 2–4 week floor measurement starts here** |
| G3 House bidder + refresh | Sponsorship vs CPM campaigns; `house` endpoint; `houseAlwaysWinsCountries`; refresh settings | `house` Prebid adapter; in-view timed refresh (`refresh=1` key-value) | GAM line items for `hb_bidder=house`; refresh declared in GAM (needs AdX) |
| G4 Video + IMA | Breaks marked `sponsor`/`auction`; Prebid video; GAM video units | `video` plugin: IMA renderer, Prebid video | Watch the 800 k free video cap |
| G5 AMP | AMP stored requests in PBS | — (AMP `rtc-config` points at our PBS) | — |
| G6 Reports and floors | GAM report pull; one dashboard; bid distribution and suggested floors per tier | — | Report service account |
| G7 GAM 360 + DAI (decided goal) | Live pods through IMA (L1) first; the Ads Server as the ad source behind DAI (L2) | Live IMA breaks; DAI stream playback | Ad Manager 360 Advanced contract (start talks early); DAI stream specs in the §16.4 checklist |

The self-served VOD milestone (M1) needs none of this, so both tracks can run side by side.

### 18.9 Costs and requirements on your side

- Google accounts: AdSense, GAM (Google may decline small sites), and AdX directly or through MCM. GAM 360 is a
  negotiated contract.
- Free GAM limits: 800 k video impressions per month, and non-video limits that differ by region.
- A Google-certified CMP: Google's Privacy & messaging is free.
- SSP accounts and contracts, some of which need approval for calls from our own PBS. Each pays out separately, with
  its own tax forms.
- Amazon: by invitation only; UAM takes 10 % of third-party demand.
- Hosting and monitoring of PBS and Prebid Cache.
- A privacy policy that lists the vendors.

### 18.10 Open questions (Google track)

All answered on 2026-12-09 (§18.12). Nothing in the Google track is blocked on a decision.

### 18.11 Display ads on the sites (decided: in scope)

Display ads are a first-class part of the Ads Server, not only video. With about 8 M page views a month and unknown
video views, display is likely the larger revenue source, so it comes first in the Google track (G1–G3).

| Slot type | Where | Typical sizes | Notes |
| --- | --- | --- | --- |
| Top banner | Under the header | 728×90, 970×90, 970×250 desktop; 320×50, 320×100 mobile | Height reserved (no layout shift) |
| Sidebar | Article and section pages, desktop | 300×250, 300×600 | May stick within the sidebar |
| In-article | Between paragraphs | 300×250, 336×280, fluid native | Every N paragraphs (setting), never first or last |
| In-feed native | Article lists | Fluid / native | Labelled «إعلان» (to confirm with an Arabic editor) |
| Mobile sticky anchor | Bottom of the screen | 320×50 | Under 30 % of the screen, closable |
| Homepage takeover / skin | Homepage, e.g. match days | Custom | Flat-rate sponsorship only |
| Interstitial | Between page views | Full screen | Off by default; only Google's own formats that follow the Better Ads Standards |

- **Same rules as video:** sponsorship first, house CPM on price, `houseAlwaysWinsCountries` (Egypt); the same
  floors per tier × format × size × device; the same auction (GPT + Prebid through our PBS + Amazon + `house` → GAM).
- **Section rules and an off switch:** editors choose which slot types are on per section (some sections may have
  none) and the in-article spacing. A per-article switch turns all ads off for sensitive news.
- **House display creatives:** image, GIF, HTML5 (sandboxed iframe) and native (title, image, sponsor, link), stored
  in the Ads Server and Media.
- **Refresh (decided):** display slots only, every **30 s**, at most **3** refreshes per slot per page view, only when
  the slot is ≥ 50 % in view on a visible tab. Refreshed requests carry `refresh=1` so AdSense is kept out of them
  (AdSense policy); they are filled by Prebid, Amazon, AdX and house campaigns. Never sponsorships, takeovers or
  video. The refresh must be declared in GAM, which needs an active AdX account; until then, refresh only with house
  and Prebid demand, or keep it off. Settings: `refreshEnabled`, `refreshSeconds` (default 30, never below),
  `refreshMax` (default 3).
- **Empty or blocked slots collapse**; the page never shows a blank box or breaks.
- **RTL:** slots mirror with the layout (the sidebar moves to the left in Arabic).
- **Policies:** Better Ads Standards (no pop-ups, no countdown prestitials, sticky ads under 30 % of the screen,
  mobile ad density under 30 %); Google's placement rules (ads must not look like content or navigation, nor sit
  where they invite accidental clicks).
- **House ads in the browser (G3b):** with a `house` block in the page config the plugin asks the Ads Server once per page
  view (batched, 400 ms) which slots a sponsorship or house campaign fills, draws those itself (`ads/house.js`: image or native
  card, no GPT, no Prebid, no consent wait), and counts `shown` (half in view) and `click` with a beacon; the click link goes
  straight to the advertiser. Details and the `auction` consent flag: README, "House ads (G3b)".
- **Where it lives:** MudTail `ads` plugin (one `ad-slot` component for every slot type, configured by data); named
  slot positions as contribution points in the site layouts; slot types, section rules and reports in the Ads
  Server. AMP pages get display slots through `amp-ad` with RTC to our PBS (G5).

### 18.12 Answers and decisions (user, 2026-12-09)

1. **Traffic:** about 8 M page views a month, so free GAM is enough for display. Video views are unknown; the
   player's own first-party reporting (M1) measures them, and they are checked against the free GAM video limit
   (800 k/month) before Google video demand (G4) is switched on.
2. **Accounts:** AdSense and GAM exist; no AdX. Without AdX, Google demand in GAM is AdSense backfill only. Apply for
   AdX (directly or through an MCM partner): refresh declarations need it.
3. **Priority:** sponsorship first; house CPM campaigns compete on price; `houseAlwaysWinsCountries` (Egypt to
   start) is a stored, admin-editable setting (§18.4).
4. **Floor sync:** the Ads Server owns the single floor table and syncs it to GAM through the API (§18.3).
5. **Exchange rates:** SAR/AED pegs, KWD/EGP from a daily free-tier API (§18.3).
6. **Ad networks:** none signed yet. G1 (GAM + AdSense + house) launches without SSPs; Prebid (G2) starts when 2–3
   SSPs are signed. **The user contacts Google, the SSPs and Amazon personally**, and asks:
   - Google: AdX (or MCM); a 360 Advanced + DAI quote; how to keep AdSense out of refreshed requests; DAI stream
     specs; whether the 800 k video limit applies in the region; Arabic/RTL and AMP support of the CMP.
   - SSPs (Index Exchange, Magnite, PubMatic, OpenX, Criteo): ads.txt lines; demand in Egypt, Saudi Arabia, Kuwait,
     UAE; brand safety for Arabic content; a bidding endpoint near the Gulf; permission to be called from our PBS;
     video and AMP support.
   - Amazon: UAM, and whether TAM is possible; MENA demand; fee; running beside Prebid.
7. **CMP:** Google's free Privacy & messaging CMP to start (certified, TCF v2.3 kept current, in the existing
   accounts, also runs the ad-block message). Switch to a paid vendor only for cross-domain consent, full banner
   control, or detailed consent analytics.
8. **Amazon:** apply. UAM is the likely entry at this size (10 % fee on third-party demand); ask about TAM.
9. **Live with Google:** DAI is a goal. It needs Ad Manager 360 Advanced (G7); until then live L1 uses IMA on free GAM.
10. **AMP:** the sites serve AMP pages, so G5 is needed.
11. **Ad blockers:** add Google's ad-blocking tag and keep the message in Draft for 2–4 weeks to measure the block
    rate; publish it (desktop only) if the rate is meaningful.
12. **Refresh:** every 30 s, at most 3 per slot, display only (§18.11).
