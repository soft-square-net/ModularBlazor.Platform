---
title: Video player with ads
description: "MudTail's video plugin: a player for MP4, HLS and DASH with self-served ads, and the editor that places ad breaks on a video."
sidebar:
  order: 17
---

The `video` plugin (`src/MudTail/src/video/`) adds two components: `video-player` plays a video with its **ad plan**,
and `video-ad-editor` places ad breaks on a video's timeline and saves that plan. The editor does not cut or encode
video. MudTail does not decide which ad to show: it plays the plan it is given.

## Editions

| Import | Built file (`npm run build:video`) | Holds |
| --- | --- | --- |
| `mudtail/video/player` | `mudtail.video.player.js` | The player, for public pages |
| `mudtail/video` | `mudtail.video.js` | The player and the editor, for admin pages |

A third build, `mudtail.video.site.js` (`mudtail/video/site`), is for server-written pages with no Blazor and no
MudTail stylesheet: added as a module script, it turns every `data-mud="video"` element on the page into the player,
with the element's data attributes and its inline `<script type="application/json">` as options, and removes a
`<video data-mud-fallback>` the server wrote inside for readers without scripts.

Both register the plugin `video`, so install one per page. hls.js is fetched only for `.m3u8` sources (where Media
Source Extensions are missing, native HLS is used) and dash.js only for `.mpd` sources.

## Player

```js
import { use, createComponent } from 'mudtail';
import video from 'mudtail/video/player';

use(video);
const player = createComponent('video-player', document.querySelector('#player'), {
  src: 'https://cdn.example.com/v/123/master.m3u8',   // MP4, .m3u8 (HLS) or .mpd (DASH)
  poster: '/v/123/poster.jpg',
  captions: [{ src: '/v/123/ar.vtt', srclang: 'ar', label: 'العربية', default: true }],
  adPlanSrc: '/api/ads/plan?video=123&section=sports',  // or adPlan: { breaks: [ … ] }
  autoplay: 'muted',
  reportUrl: '/api/ads/events', consent: { ads: false },
}, {
  ad: (e) => console.log(e.event, e.breakId, e.adId),
});
```

The URLs are examples: MudTail has no server side for plans or reports.

Server-rendered and Razor markup can use the behaviour instead (it needs `autoInit()`):

```html
<div data-mud="video" data-src="https://cdn.example.com/v/123/master.m3u8" data-title="Match highlights"
     data-ad-plan-src="/api/ads/plan?video=123" data-autoplay="muted" data-report-url="/api/ads/events"></div>
```

Its events bubble from the element as `video:ad`, `video:ended` and so on.

| Option | Meaning |
| --- | --- |
| `src` | A URL, `{ src, type }`, or a list of them |
| `adPlan`, `adPlanSrc` | The plan, or a URL that returns it (204 or 404 means no ads) |
| `autoplay` | `'none'` (default), `'muted'` (starts when half on screen, pauses when scrolled away), `'sound'` |
| `lazy` | Default `true`: the source is attached when the player nears the viewport |
| `poster`, `title`, `captions`, `loop`, `startAt`, `controls` | Captions are WebVTT tracks |
| `reportUrl`, `videoId`, `consent`, `tracking` | Reporting and ad beacons, only with `consent.ads` (except the [counts of our own ads](#counting-our-own-ads)); `tracking: false` turns both off. Google ads need `consent.ads` too |
| `policy` | In the player only `minGap` and `seek` are taken from here; the other rules come from the plan |

**Methods:** `play`, `pause`, `toggle`, `seek`, `mute`, `skipAd`, `playBreak({ ads })`, `setConsent`, `setSource`,
`getState`, `dispose`. **Events:** `ready`, `play`, `pause`, `ended`, `error` and `ad`. **Keys:** Space or K, arrows
(5 seconds, swapped in right-to-left), J and L (10 seconds), M, C, F, Home and End.

## The ad plan

```js
{
  type: 'mudtail-ad-plan', version: 1,
  policy: { minGap: 120, skipAfter: 5, maxNonSkippable: 30, maxPodLength: 90, seek: 'last' },
  breaks: [
    { id: 'pre', offset: 'start', ads: [
      { id: 'img1', type: 'image', src: '/ads/a.svg', alt: 'Sponsor', duration: 5, skipAfter: 3,
        clickUrl: 'https://advertiser.example/' },
    ] },
    { id: 'ovl', kind: 'overlay', offset: 25, duration: 12, place: 'bottom', size: 'banner', ads: [ … ] },
    { id: 'mid', offset: '00:45', ads: [ … ] },
    { id: 'post', offset: 'end', ads: [ … ] },
  ],
}
```

- `offset` is `start`, `end`, seconds, `mm:ss`, `hh:mm:ss` or `NN%`. A live stream cannot have a post-roll.
- Ad `type` is `image`, `gif`, `video`, `html` (shown in a sandboxed iframe) or `ima` (see below). Overlays cannot be
  `video` or `ima`.
- `skipAfter: null` makes an ad non-skippable. `startAt` / `endAt` set a flight; ads sharing a `slot` rotate by
  `weight`.
- The values in `policy` above are the defaults, in seconds. `seek` (`last`, `all`, `none`) says what plays after a
  jump over mid-rolls.
- A creative that fails or does not load in time is skipped, so a broken ad does not block the video.
- `fallbackOnly: true` makes an ad play only when the ad before it could not be shown.

### Google ads (IMA)

```js
{ id: 'pre', offset: 'start', ads: [
  { id: 'g', type: 'ima', tagUrl: 'https://pubads.g.doubleclick.net/gampad/ads?iu=/1234/video&output=vast&…&correlator=[CACHEBUSTING]' },
  { id: 'house', type: 'image', fallbackOnly: true, src: '/ads/house.webp', alt: 'Subscribe', duration: 5 },
] }
```

An `ima` ad asks Google Ad Manager, or any network that gives a VAST tag URL, for the ad, and plays the answer with
Google's IMA SDK. One tag may answer with several ads.

- **Consent:** without `consent.ads` nothing is loaded from Google, and the fallback plays.
- **Loading:** the SDK comes from `imasdk.googleapis.com`, only for a plan with an `ima` ad, as the player nears the
  screen. The page's Content-Security-Policy must allow Google's ad scripts, frames, images and media.
- **Look:** IMA draws its own countdown and skip button. `skipAfter`, `clickUrl` and `label` have no effect, and
  neither do the plan's limits on pod length and non-skippable ads: set those in Ad Manager.
- **Failure:** no ad, an ad blocker or no answer within 8 seconds (`timeout`, in milliseconds) moves on to the
  fallback, then to the video.
- **Preview:** the editor's preview shows a placeholder and never asks Google for an ad.
- A tag must return one break. VMAP, which places its own breaks, is not supported.

### Counting our own ads

The Ads Server's plan names its own ads `{slot type}:{creative}`, such as `video:12`. Their `impression` and `click` go to
`reportUrl` even without consent, so a campaign stops at its goal whatever viewers answer. Such an entry is only
`{ "event": "impression", "adId": "video:12" }`, sent without cookies or a referrer. Every other event, every other ad and
the beacons in `tracking` still wait for `consent.ads`. When consent is withdrawn, what was not sent yet is cut down to these
counts.

## Editor

```js
import video from 'mudtail/video';
use(video);
const editor = createComponent('video-ad-editor', host, {
  video: '/v/123/master.m3u8', plan: savedPlan, policy: siteSettings, mediaPicker: true,
}, {
  save: ({ json }) => fetch('/api/ads/videos/123/plan', { method: 'PUT', body: json,
    headers: { 'Content-Type': 'application/json' } }),
  pickmedia: ({ requestId, accept }) => openMediaLibrary(accept).then((m) => editor.completePick(requestId, m)),
});
```

It has a timeline with draggable breaks, an inspector, undo and redo, and **Preview** in the real player with tracking
off. Saving is blocked while the problems list is not empty (missing alt text or source, unsafe click URL, the
non-skippable and pod-length limits). `save` returns the problems.

## Blazor

There is no Razor component. `UI.MudTail` ships the plugin (the player and the editor, fetched on first use), and the
site build at `/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.video.site.js`. Load the plugin, then create the
component:

```csharp
var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "UI.MudTail");
await mud.InvokeVoidAsync("ensurePlugin", "video");
player = await mud.InvokeAsync<IJSObjectReference>("create", "video-player", host,
    new { src = Video.Url, autoplay = "muted" }, DotNetObjectReference.Create(this));   // OnMudEvent
```

Call `await player.InvokeVoidAsync("dispose")` when the page goes.

## Try it

`npm run dev` in `src/MudTail`, then `/video.html` (`?kind=hls`, `dash` or `mp4`; `?ads=google` for Google's
test ads; `?tab=editor`), or
**Components ▸ Plugins ▸ Video & ads** in the demo.

## Limits

- Not built: VMAP, header bidding for video (Prebid), Google ads in live streams, timeline thumbnails, a quality menu, Razor components.
- Checked in Chromium only. Safari, iOS and Firefox are untested.
- Google ads were tried with Google's public test tags only, not with a real Ad Manager network.
- Neither the loading through `UI.MudTail` nor the site build has been tried inside a running host.
- The Arabic ad labels still need review by an Arabic editor.
- The [Ads Server](/ads-server/video-ads/) serves video ad plans; not tried with a real Ad Manager network.
